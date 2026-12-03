using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Ponto;

public sealed record RegistrarDispositivo(string Nome, TipoDispositivo Tipo);
public sealed record DispositivoRegistrado(Guid Id, string Token);
public sealed record DispositivoDto(Guid Id, string Nome, TipoDispositivo Tipo, DateTimeOffset CriadoEm, DateTimeOffset? UltimoUsoEm, bool Ativo);

/// <summary>Offline (só app Android): a marcação foi feita sem rede; vale <paramref name="HoraDispositivo"/>, dentro dos limites.</summary>
public sealed record RegistrarMarcacao(decimal? Latitude, decimal? Longitude, int? PrecisaoM, string? Hostname, DateTimeOffset? HoraDispositivo,
                                       bool Offline = false, bool? BiometriaOk = null, string? Autenticador = null, bool? GpsSimulado = null,
                                       string? Selfie = null);

public sealed record Comprovante(
    Guid Id, long Nsr, DateTime DataHora, string Fuso, string Tipo, string Hash, TipoDispositivo Origem,
    bool? ForaCerca, int? DistanciaM, string? Estabelecimento, string Empresa, string Colaborador, bool Selfie = false);

public sealed record MarcacaoDoDia(Guid Id, long Nsr, string Hora, string Tipo, TipoDispositivo Origem, bool? ForaCerca, int? DistanciaM,
                                   bool Offline = false, bool? GpsSimulado = null, bool Selfie = false);

public sealed record MarcacoesDeHoje(
    DateOnly Data, string? Jornada, string? HorarioPrevisto, int MinutosPrevistos, IReadOnlyList<MarcacaoDoDia> Marcacoes,
    string ProximoTipo, bool TemColaborador, ModoSelfie Selfie = ModoSelfie.Desligada);

public sealed record MarcacaoDto(Guid Id, long Nsr, DateTime DataHora, TipoDispositivo Origem, string? Dispositivo, string? Ip,
                                 string? Hostname, decimal? Latitude, decimal? Longitude, int? PrecisaoM, bool? ForaCerca, int? DistanciaM, string Hash,
                                 bool Offline = false, DateTime? RecebidaEm = null, bool? BiometriaOk = null, string? Autenticador = null, bool? GpsSimulado = null,
                                 bool Selfie = false);

public sealed record ResultadoCadeia(Guid ColaboradorId, int Total, bool Integra, long? PrimeiroNsrInvalido, string? Motivo);

/// <summary>Intervalo mínimo entre duas marcações do mesmo colaborador (padrão 60 s): evita duplo
/// clique e repetição acidental. Configurável em Ponto:IntervaloMinimoSegundos.</summary>
/// <summary>OfflineMaxHoras: marcação offline mais velha que isso é recusada (vira ajuste).</summary>
public sealed record OpcoesPonto(int IntervaloMinimoSegundos = 60, int OfflineMaxHoras = 72);

public sealed class MarcacaoCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IEmissorTokens tokens, IRegistradorMarcacao registrador, IRelogio relogio,
    OpcoesPonto opcoes, IArmazenamentoArquivos arquivos, IProtetorArquivos protetor)
{
    private static readonly DomainException DispositivoInvalido =
        new("Este dispositivo não está autorizado. Entre de novo para registrá-lo.", "dispositivo_nao_autorizado");

    // ---------- Dispositivos ----------

    public async Task<DispositivoRegistrado> RegistrarDispositivoAsync(RegistrarDispositivo cmd, CancellationToken ct)
    {
        var colaboradorId = await ColaboradorDoUsuarioAsync(ct);
        var token = tokens.NovoRefresh();
        var d = new Dispositivo(colaboradorId, cmd.Tipo, cmd.Nome, tokens.Hash(token), relogio.Agora);
        db.Dispositivos.Add(d);
        await db.SaveChangesAsync(ct);
        return new DispositivoRegistrado(d.Id, token);
    }

    public async Task<IReadOnlyList<DispositivoDto>> MeusDispositivosAsync(CancellationToken ct)
    {
        var colaboradorId = await ColaboradorDoUsuarioAsync(ct);
        return await db.Dispositivos.AsNoTracking().Where(d => d.ColaboradorId == colaboradorId)
            .OrderByDescending(d => d.RevogadoEm == null).ThenByDescending(d => d.UltimoUsoEm)
            .Select(d => new DispositivoDto(d.Id, d.Nome, d.Tipo, d.CriadoEm, d.UltimoUsoEm, d.RevogadoEm == null))
            .ToListAsync(ct);
    }

    /// <summary>O próprio dono revoga; quem gerencia cadastros revoga de qualquer colaborador.</summary>
    public async Task RevogarDispositivoAsync(Guid id, bool podeGerenciarTodos, CancellationToken ct)
    {
        var d = await db.Dispositivos.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new DomainException("Dispositivo não encontrado.", "nao_encontrado");
        if (!podeGerenciarTodos && d.ColaboradorId != await ColaboradorDoUsuarioAsync(ct))
            throw new AcessoNegadoException("Só o dono ou o RH revoga este dispositivo.", "sem_permissao", 403);
        d.Revogar(relogio.Agora);
        await db.SaveChangesAsync(ct);
    }

    // ---------- Marcação ----------

    public async Task<Comprovante> RegistrarAsync(string? tokenDispositivo, Guid? chaveIdempotencia, RegistrarMarcacao cmd, CancellationToken ct)
    {
        var tenantId = contexto.TenantId ?? throw new TenantNaoInformadoException();
        var colaboradorId = await ColaboradorDoUsuarioAsync(ct);
        if (string.IsNullOrWhiteSpace(tokenDispositivo)) throw DispositivoInvalido;
        var hashToken = tokens.Hash(tokenDispositivo);
        var dispositivo = await db.Dispositivos.FirstOrDefaultAsync(d => d.TokenHash == hashToken, ct);
        if (dispositivo is not { Ativo: true } || dispositivo.ColaboradorId != colaboradorId) throw DispositivoInvalido;

        // Repetição da mesma requisição (rede instável, duplo envio): devolve o comprovante original.
        if (chaveIdempotencia is { } chave)
        {
            var existente = await db.Marcacoes.AsNoTracking()
                .FirstOrDefaultAsync(m => m.ColaboradorId == colaboradorId && m.ChaveIdempotencia == chave, ct);
            if (existente is not null) return await ComprovanteAsync(existente, ct);
        }

        var colaborador = await db.Colaboradores.AsNoTracking().FirstAsync(c => c.Id == colaboradorId, ct);
        if (!colaborador.Ativo) throw new DomainException("Colaborador desligado não registra ponto.", "colaborador_inativo");
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId, ct);

        var agora = relogio.Agora;
        var quando = agora;
        if (cmd.Offline)
        {
            // Sem rede: vale a hora do aparelho, com limites. Só o app marca offline (portal e extensão precisam de rede).
            if (dispositivo.Tipo != TipoDispositivo.Android)
                throw new DomainException("Só o app do celular registra marcações offline.", "offline_nao_permitido");
            // O celular manda com o fuso dele (-03:00); o banco só aceita UTC.
            quando = (cmd.HoraDispositivo ?? throw new DomainException("Marcação offline sem a hora do aparelho.", "offline_sem_hora")).ToUniversalTime();
            if (quando > agora.AddMinutes(2))
                throw new DomainException("A hora do celular está adiantada. Acerte o relógio do aparelho.", "offline_hora_futura");
            if (agora - quando > TimeSpan.FromHours(opcoes.OfflineMaxHoras))
                throw new DomainException($"Marcação offline com mais de {opcoes.OfflineMaxHoras} horas. Peça um ajuste de ponto.", "offline_antiga");
            var fusoTenant = TimeZoneInfo.FindSystemTimeZoneById(tenant.FusoHorario);
            var dataLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(quando.UtcDateTime, fusoTenant));
            var comp = PeriodoApuracao.CompetenciaDe(dataLocal, tenant.DiaInicioPeriodo);
            var periodo = await db.Periodos.AsNoTracking().FirstOrDefaultAsync(p => p.Competencia == comp, ct);
            if (periodo is { Status: StatusPeriodo.Fechado })
                throw new DomainException("O período dessa marcação já foi fechado. Peça um ajuste de ponto.", "periodo_fechado");
            var janela = TimeSpan.FromSeconds(Math.Max(opcoes.IntervaloMinimoSegundos, 60));
            if (await db.Marcacoes.AnyAsync(m => m.ColaboradorId == colaboradorId && m.DataHoraUtc > quando - janela && m.DataHoraUtc < quando + janela, ct))
                throw new DomainException("Já existe uma marcação nesse horário.", "marcacao_repetida");
        }
        else
        {
            var ultima = await db.Marcacoes.AsNoTracking().Where(m => m.ColaboradorId == colaboradorId)
                .OrderByDescending(m => m.DataHoraUtc).Select(m => (DateTimeOffset?)m.DataHoraUtc).FirstOrDefaultAsync(ct);
            if (ultima is { } u && (agora - u).Duration() < TimeSpan.FromSeconds(opcoes.IntervaloMinimoSegundos))
                throw new DomainException("Você acabou de registrar o ponto. Aguarde um minuto para marcar de novo.", "marcacao_repetida");
        }

        // Cerca: não bloqueia, só registra a distância e o alerta (o coordenador vê no espelho).
        var estab = await db.Estabelecimentos.AsNoTracking().FirstAsync(e => e.Id == colaborador.EstabelecimentoId, ct);
        bool? fora = null;
        int? distancia = null;
        if (cmd.Latitude is { } lat && cmd.Longitude is { } lon && estab.Latitude is { } eLat && estab.Longitude is { } eLon)
        {
            var dist = Geo.DistanciaMetros(lat, lon, eLat, eLon);
            distancia = (int)Math.Round(dist);
            fora = dist - Math.Min(cmd.PrecisaoM ?? 0, 500) > estab.RaioMetros;
        }

        // Biometria, GPS simulado e selfie só valem vindos do app; o portal e a extensão não sabem disso.
        var doApp = dispositivo.Tipo == TipoDispositivo.Android;
        var selfie = doApp ? Selfie(cmd.Selfie, tenant.SelfieModo) : null;
        string? selfieHash = null, caminhoSelfie = null;
        if (selfie is not null)
        {
            selfieHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(selfie));
            caminhoSelfie = $"{tenantId:N}/selfies/{quando.UtcDateTime:yyyy-MM}/{Guid.NewGuid():N}.bin";
            await arquivos.SalvarAsync(caminhoSelfie, new MemoryStream(protetor.Cifrar(selfie)), ct);
        }
        var coleta = new ColetaMarcacao(dispositivo.Tipo, dispositivo.Id, contexto.Ip, cmd.Hostname, contexto.UserAgent,
            cmd.Latitude, cmd.Longitude, cmd.PrecisaoM, cmd.HoraDispositivo, chaveIdempotencia,
            cmd.Offline, doApp ? cmd.BiometriaOk : null, doApp ? cmd.Autenticador : null, doApp ? cmd.GpsSimulado : null, selfieHash);
        var marcacao = await registrador.RegistrarAsync(tenantId, colaboradorId,
            (nsr, anterior) => Marcacao.Registrar(tenantId, colaboradorId, nsr, quando, tenant.FusoHorario, coleta, fora, distancia, anterior,
                cmd.Offline ? agora : null), ct);

        if (selfie is not null)
            db.Selfies.Add(new SelfieMarcacao(tenantId, marcacao.Id, colaboradorId, caminhoSelfie!, selfie.Length, selfieHash!, agora));
        var disp = await db.Dispositivos.FirstAsync(d => d.Id == dispositivo.Id, ct);
        disp.RegistrarUso(agora);
        await db.SaveChangesAsync(ct);
        return await ComprovanteAsync(marcacao, ct);
    }

    /// <summary>Selfie em Base64 (JPEG/PNG até 400 KB). Obrigatória: sem ela a marcação é recusada; opcional: segue sem.
    /// Sem a chave de cifra configurada não há onde guardar: obrigatória vira erro, opcional é ignorada.</summary>
    private byte[]? Selfie(string? base64, ModoSelfie modo)
    {
        if (modo == ModoSelfie.Desligada) return null;
        if (string.IsNullOrWhiteSpace(base64))
            return modo == ModoSelfie.Obrigatoria
                ? throw new DomainException("A empresa exige a selfie na marcação. Tire a foto e registre de novo.", "selfie_obrigatoria")
                : null;
        if (!protetor.Disponivel)
            return modo == ModoSelfie.Obrigatoria
                ? throw new DomainException("A selfie não está configurada no servidor. Avise o RH.", "selfie_indisponivel")
                : null;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(base64.Trim()); }
        catch (FormatException) { throw new DomainException("A selfie veio num formato inválido.", "selfie_formato"); }
        SelfieMarcacao.Validar(bytes);
        return bytes;
    }

    public async Task<MarcacoesDeHoje> HojeAsync(CancellationToken ct)
    {
        var tenantId = contexto.TenantId ?? throw new TenantNaoInformadoException();
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId, ct);
        var fuso = TimeZoneInfo.FindSystemTimeZoneById(tenant.FusoHorario);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(relogio.Agora.UtcDateTime, fuso));

        var colaboradorId = await ColaboradorDoUsuarioOuNuloAsync(ct);
        if (colaboradorId is null) return new MarcacoesDeHoje(hoje, null, null, 0, [], "Entrada", false);

        var (inicio, fim) = DiaEmUtc(hoje, fuso);
        var marcacoes = await db.Marcacoes.AsNoTracking()
            .Where(m => m.ColaboradorId == colaboradorId && m.DataHoraUtc >= inicio && m.DataHoraUtc < fim)
            .OrderBy(m => m.DataHoraUtc).ThenBy(m => m.Nsr).ToListAsync(ct);

        var colaborador = await db.Colaboradores.AsNoTracking().FirstAsync(c => c.Id == colaboradorId, ct);
        var jornada = colaborador.JornadaId is { } jid ? await db.Jornadas.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jid, ct) : null;
        var dia = jornada?.Dia(hoje.DayOfWeek);
        var nomes = NomesDoDia(dia);

        return new MarcacoesDeHoje(hoje, jornada?.Nome, Horario(dia), dia?.MinutosPrevistos ?? 0,
            marcacoes.Select((m, i) => new MarcacaoDoDia(m.Id, m.Nsr, m.DataHoraLocal.ToString("HH:mm"), Tipo(nomes, i), m.Origem, m.ForaCerca, m.DistanciaM, m.Offline, m.GpsSimulado,
                m.SelfieHash != null)).ToList(),
            Tipo(nomes, marcacoes.Count), true, protetor.Disponivel ? tenant.SelfieModo : ModoSelfie.Desligada);
    }

    public async Task<IReadOnlyList<MarcacaoDto>> ListarAsync(Guid colaboradorId, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        if (ate < de || ate.DayNumber - de.DayNumber > 62)
            throw new DomainException("Informe um período de até 62 dias.", "periodo_invalido");
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == contexto.TenantId, ct);
        var fuso = TimeZoneInfo.FindSystemTimeZoneById(tenant.FusoHorario);
        var inicio = DiaEmUtc(de, fuso).Inicio;
        var fim = DiaEmUtc(ate, fuso).Fim;
        var nomesDisp = await db.Dispositivos.AsNoTracking().Where(d => d.ColaboradorId == colaboradorId).ToDictionaryAsync(d => d.Id, d => d.Nome, ct);

        var lista = await db.Marcacoes.AsNoTracking()
            .Where(m => m.ColaboradorId == colaboradorId && m.DataHoraUtc >= inicio && m.DataHoraUtc < fim)
            .OrderBy(m => m.Nsr).ToListAsync(ct);
        return lista.Select(m => new MarcacaoDto(m.Id, m.Nsr, m.DataHoraLocal, m.Origem, nomesDisp.GetValueOrDefault(m.DispositivoId),
            m.Ip, m.Hostname, m.Latitude, m.Longitude, m.PrecisaoM, m.ForaCerca, m.DistanciaM, HashCurto(m.Hash),
            m.Offline, m.RecebidaEm is { } r ? TimeZoneInfo.ConvertTimeFromUtc(r.UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById(m.Fuso)) : null,
            m.BiometriaOk, m.Autenticador, m.GpsSimulado, m.SelfieHash != null)).ToList();
    }

    /// <summary>Recalcula a cadeia inteira do colaborador e aponta o primeiro elo que não confere.</summary>
    public async Task<ResultadoCadeia> VerificarCadeiaAsync(Guid colaboradorId, CancellationToken ct)
    {
        var lista = await db.Marcacoes.AsNoTracking().Where(m => m.ColaboradorId == colaboradorId).OrderBy(m => m.Nsr).ToListAsync(ct);
        var anterior = Marcacao.HashInicial;
        foreach (var m in lista)
        {
            if (!m.HashAnterior.AsSpan().SequenceEqual(anterior))
                return new ResultadoCadeia(colaboradorId, lista.Count, false, m.Nsr, "O elo anterior não confere: há marcação removida ou alterada antes desta.");
            if (!m.HashConfere(anterior))
                return new ResultadoCadeia(colaboradorId, lista.Count, false, m.Nsr, "Os dados desta marcação foram alterados depois do registro.");
            anterior = m.Hash;
        }
        return new ResultadoCadeia(colaboradorId, lista.Count, true, null, null);
    }

    // ---------- Apoio ----------

    private async Task<Comprovante> ComprovanteAsync(Marcacao m, CancellationToken ct)
    {
        var colaborador = await db.Colaboradores.AsNoTracking().FirstAsync(c => c.Id == m.ColaboradorId, ct);
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == m.TenantId, ct);
        var estab = await db.Estabelecimentos.AsNoTracking().Where(e => e.Id == colaborador.EstabelecimentoId).Select(e => e.Nome).FirstOrDefaultAsync(ct);
        var jornada = colaborador.JornadaId is { } jid ? await db.Jornadas.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jid, ct) : null;

        var local = m.DataHoraLocal;
        var (inicio, _) = DiaEmUtc(DateOnly.FromDateTime(local), TimeZoneInfo.FindSystemTimeZoneById(m.Fuso));
        var posicao = await db.Marcacoes.CountAsync(x => x.ColaboradorId == m.ColaboradorId && x.DataHoraUtc >= inicio
            && (x.DataHoraUtc < m.DataHoraUtc || (x.DataHoraUtc == m.DataHoraUtc && x.Nsr < m.Nsr)), ct);
        var tipo = Tipo(NomesDoDia(jornada?.Dia(local.DayOfWeek)), posicao);

        // O comprovante mostra o código hash do AFD (o mesmo do PDF assinado); sem ele, o hash interno da cadeia.
        var hashAfd = await db.MarcacoesAfd.AsNoTracking().Where(a => a.MarcacaoId == m.Id).Select(a => a.Hash).FirstOrDefaultAsync(ct);
        return new Comprovante(m.Id, m.Nsr, local, m.Fuso, tipo, hashAfd is null ? HashCurto(m.Hash) : hashAfd[..8] + "…" + hashAfd[^4..], m.Origem, m.ForaCerca, m.DistanciaM,
            estab, tenant.NomeExibicao, colaborador.Nome, m.SelfieHash != null);
    }

    private async Task<Guid> ColaboradorDoUsuarioAsync(CancellationToken ct) =>
        await ColaboradorDoUsuarioOuNuloAsync(ct)
        ?? throw new DomainException("Seu usuário não está ligado a um colaborador. Peça ao RH para fazer o vínculo.", "sem_colaborador");

    private async Task<Guid?> ColaboradorDoUsuarioOuNuloAsync(CancellationToken ct)
    {
        var usuarioId = contexto.UsuarioId ?? throw new AcessoNegadoException("Não autenticado.", "nao_autenticado");
        var tenantId = contexto.TenantId ?? throw new TenantNaoInformadoException();
        return await db.UsuariosTenants.AsNoTracking()
            .Where(v => v.UsuarioId == usuarioId && v.TenantId == tenantId && v.Ativo)
            .Select(v => v.ColaboradorId).FirstOrDefaultAsync(ct);
    }

    private static (DateTimeOffset Inicio, DateTimeOffset Fim) DiaEmUtc(DateOnly dia, TimeZoneInfo fuso)
    {
        DateTimeOffset Utc(DateOnly d) => new(TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(TimeOnly.MinValue), fuso), TimeSpan.Zero);
        return (Utc(dia), Utc(dia.AddDays(1)));
    }

    private static string[] NomesDoDia(JornadaDia? dia) =>
        dia is { EhFolga: false, TemIntervalo: false } ? ["Entrada", "Saída"] : ["Entrada", "Saída intervalo", "Retorno", "Saída"];

    private static string Tipo(string[] nomes, int posicao) => posicao < nomes.Length ? nomes[posicao] : "Marcação extra";

    private static string? Horario(JornadaDia? d) => d is null || d.EhFolga ? null
        : d.TemIntervalo ? $"{d.Entrada:HH\\:mm}–{d.SaidaAlmoco:HH\\:mm} · {d.RetornoAlmoco:HH\\:mm}–{d.Saida:HH\\:mm}"
        : $"{d.Entrada:HH\\:mm}–{d.Saida:HH\\:mm}";

    private static string HashCurto(byte[] h) => Convert.ToHexStringLower(h)[..8] + "…" + Convert.ToHexStringLower(h)[^4..];
}
