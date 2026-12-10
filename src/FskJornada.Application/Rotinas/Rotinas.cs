using System.Text.Json;
using FskJornada.Application.Abstracoes;
using FskJornada.Application.Administracao;
using FskJornada.Application.Comum;
using FskJornada.Application.Ponto;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FskJornada.Application.Rotinas;

/// <summary>Base das rotinas: percorre as empresas ativas, cada uma num escopo próprio com a empresa
/// assumida (o RLS do banco continua valendo). Falha numa empresa não impede as outras.</summary>
public abstract class RotinaPorEmpresa(IServiceScopeFactory escopos, ILogger log)
{
    /// <summary>Usuário técnico das rotinas (aparece como autor na auditoria).</summary>
    public static readonly Guid UsuarioSistema = Guid.Empty;

    protected async Task ParaCadaEmpresaAsync(Func<IServiceProvider, Tenant, Task> acao, CancellationToken ct)
    {
        List<Tenant> empresas;
        using (var s = escopos.CreateScope())
            empresas = await s.ServiceProvider.GetRequiredService<IJornadaDbContext>().Tenants.AsNoTracking().Where(t => t.Ativo).ToListAsync(ct);

        foreach (var empresa in empresas)
        {
            using var escopo = escopos.CreateScope();
            escopo.ServiceProvider.GetRequiredService<IContextoSessao>().Assumir(UsuarioSistema, empresa.Id);
            try { await acao(escopo.ServiceProvider, empresa); }
            catch (Exception e) when (!ct.IsCancellationRequested) { log.LogError(e, "Rotina {Rotina} falhou na empresa {Empresa}", GetType().Name, empresa.Id); }
        }
    }

    protected static async Task<List<Usuario>> UsuariosComPerfilAsync(IJornadaDbContext db, Guid tenantId, Perfil[] perfis, CancellationToken ct)
    {
        var vinculos = await db.UsuariosTenants.AsNoTracking().Where(v => v.TenantId == tenantId && v.Ativo).ToListAsync(ct);
        var ids = vinculos.Where(v => v.Perfis.Any(perfis.Contains)).Select(v => v.UsuarioId).ToList();
        return await db.Usuarios.AsNoTracking().Where(u => ids.Contains(u.Id) && u.Ativo).ToListAsync(ct);
    }

    protected async Task EnviarAsync(IEnviadorEmail email, MensagemEmail m, CancellationToken ct)
    {
        try { await email.EnviarAsync(m, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested) { log.LogWarning(e, "Falha ao enviar e-mail da rotina para {Para}", m.Para); }
    }

    protected static DateOnly HojeEm(Tenant t, IRelogio relogio) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(relogio.Agora.UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById(t.FusoHorario)));
}

/// <summary>Todo dia: refaz a conta da cadeia de hashes de todas as marcações de cada empresa. Se algum elo
/// não confere (marcação apagada ou alterada por fora da aplicação), avisa Admin e RH na hora.</summary>
public sealed class RotinaVerificacaoCadeia(IServiceScopeFactory escopos, ILogger<RotinaVerificacaoCadeia> log) : RotinaPorEmpresa(escopos, log)
{
    public Task ExecutarAsync(CancellationToken ct) => ParaCadaEmpresaAsync(async (sp, empresa) =>
    {
        var db = sp.GetRequiredService<IJornadaDbContext>();
        var marcacoes = sp.GetRequiredService<MarcacaoCasosDeUso>();
        var relogio = sp.GetRequiredService<IRelogio>();

        var colaboradores = await db.Marcacoes.AsNoTracking().Select(m => m.ColaboradorId).Distinct().ToListAsync(ct);
        var falhas = new List<object>();
        long total = 0;
        foreach (var c in colaboradores)
        {
            var r = await marcacoes.VerificarCadeiaAsync(c, ct);
            total += r.Total;
            if (!r.Integra) falhas.Add(new { colaboradorId = c, nsr = r.PrimeiroNsrInvalido, motivo = r.Motivo });
        }

        db.VerificacoesCadeia.Add(new VerificacaoCadeia(relogio.Agora, colaboradores.Count, total, JsonSerializer.Serialize(falhas), falhas.Count));
        await db.SaveChangesAsync(ct);
        if (falhas.Count == 0) return;

        log.LogCritical("Cadeia de marcações quebrada na empresa {Empresa}: {Falhas} colaborador(es)", empresa.Id, falhas.Count);
        var email = sp.GetRequiredService<IEnviadorEmail>();
        foreach (var u in await UsuariosComPerfilAsync(db, empresa.Id, [Perfil.Admin, Perfil.RH], ct))
            await EnviarAsync(email, new MensagemEmail(u.Email, u.Nome, "URGENTE: marcações de ponto alteradas fora do sistema",
                ModeloEmail.Moldura(empresa, $"""
                    <p>Olá, {ModeloEmail.H(u.Nome)}!</p>
                    <p>A verificação diária encontrou <b>{falhas.Count} {(falhas.Count == 1 ? "colaborador" : "colaboradores")}</b> com a cadeia de
                    marcações quebrada em {ModeloEmail.H(empresa.NomeExibicao)}: há marcação apagada ou alterada diretamente no banco de dados.</p>
                    <p>Isso não acontece pelo uso normal do sistema. Preserve o banco como está e acione o suporte da FSK.</p>
                    """),
                $"A verificação diária encontrou {falhas.Count} cadeia(s) de marcações quebrada(s) em {empresa.NomeExibicao}. Acione o suporte."), ct);
    }, ct);
}

/// <summary>Dias úteis: lembra o gestor dos ajustes parados e o RH dos períodos terminados e não fechados.</summary>
public sealed class RotinaLembretes(IServiceScopeFactory escopos, ILogger<RotinaLembretes> log, IConfiguracaoPortal portal) : RotinaPorEmpresa(escopos, log)
{
    public Task ExecutarAsync(CancellationToken ct) => ExecutarAsync(diasAjuste: 2, diasPeriodo: 5, ct);

    public Task ExecutarAsync(int diasAjuste, int diasPeriodo, CancellationToken ct) => ParaCadaEmpresaAsync(async (sp, empresa) =>
    {
        var db = sp.GetRequiredService<IJornadaDbContext>();
        var relogio = sp.GetRequiredService<IRelogio>();
        var email = sp.GetRequiredService<IEnviadorEmail>();
        var ajustes = sp.GetRequiredService<AjusteCasosDeUso>();
        var hoje = HojeEm(empresa, relogio);
        var base_ = portal.UrlBase.TrimEnd('/');

        // 1. Ajustes com o gestor há mais de N dias: um e-mail por aprovador com a lista.
        var limite = relogio.Agora.AddDays(-diasAjuste);
        var parados = await db.Ajustes.AsNoTracking()
            .Where(a => a.Status == StatusAjuste.PendenteGestor && a.SolicitadoEm <= limite).OrderBy(a => a.SolicitadoEm).ToListAsync(ct);
        if (parados.Count > 0)
        {
            var colaboradores = await db.Colaboradores.AsNoTracking().Where(c => parados.Select(a => a.ColaboradorId).Contains(c.Id)).ToListAsync(ct);
            var porAprovador = new Dictionary<Guid, (Usuario Usuario, List<string> Itens)>();
            foreach (var c in colaboradores)
                foreach (var u in await ajustes.AprovadoresAsync(c, ct))
                {
                    if (!porAprovador.TryGetValue(u.Id, out var item)) porAprovador[u.Id] = item = (u, []);
                    item.Itens.AddRange(parados.Where(a => a.ColaboradorId == c.Id)
                        .Select(a => $"{c.Nome} — {a.DataReferencia:dd/MM}: {EspelhoCasosDeUso.Detalhe(a, null)}"));
                }
            foreach (var (u, itens) in porAprovador.Values)
                await EnviarAsync(email, new MensagemEmail(u.Email, u.Nome, $"{itens.Count} {(itens.Count == 1 ? "ajuste espera" : "ajustes esperam")} a sua aprovação",
                    ModeloEmail.Moldura(empresa, $"""
                        <p>Olá, {ModeloEmail.H(u.Nome)}!</p>
                        <p>Estes pedidos de ajuste estão parados há mais de {diasAjuste} dias:</p>
                        <ul>{string.Concat(itens.Select(i => $"<li>{ModeloEmail.H(i)}</li>"))}</ul>
                        {ModeloEmail.Botao(empresa, base_ + "/ajustes?caixa=aprovar", "Ver ajustes para aprovar")}
                        """),
                    string.Join("\n", itens)), ct);
        }

        // 2. Período anterior terminado e não fechado: avisa no N-ésimo dia e depois às segundas.
        var espelho = sp.GetRequiredService<EspelhoCasosDeUso>();
        var atual = await espelho.FaixaAsync(null, ct);
        var anterior = await espelho.FaixaAsync(atual.PrimeiroDiaCompetencia.AddMonths(-1).ToString("yyyy-MM"), ct);
        var periodo = await espelho.PeriodoAsync(anterior, ct);
        var dias = hoje.DayNumber - anterior.Ate.DayNumber;
        if (periodo is not { Status: StatusPeriodo.Fechado } && dias >= diasPeriodo && (dias == diasPeriodo || hoje.DayOfWeek == DayOfWeek.Monday))
        {
            var abertos = await db.Ajustes.CountAsync(a => a.DataReferencia >= anterior.De && a.DataReferencia <= anterior.Ate
                && (a.Status == StatusAjuste.PendenteGestor || a.Status == StatusAjuste.Aprovado), ct);
            foreach (var u in await UsuariosComPerfilAsync(db, empresa.Id, [Perfil.RH], ct))
                await EnviarAsync(email, new MensagemEmail(u.Email, u.Nome, $"Período {anterior.Competencia} ainda não foi fechado",
                    ModeloEmail.Moldura(empresa, $"""
                        <p>Olá, {ModeloEmail.H(u.Nome)}!</p>
                        <p>O período de {anterior.De:dd/MM} a {anterior.Ate:dd/MM/yyyy} terminou há {dias} dias e ainda não foi fechado
                        ({abertos} {(abertos == 1 ? "ajuste em aberto" : "ajustes em aberto")}).</p>
                        {ModeloEmail.Botao(empresa, base_ + "/fechamento", "Abrir o fechamento")}
                        """),
                    $"O período {anterior.Competencia} terminou há {dias} dias e não foi fechado."), ct);
        }

        // 3. Espelho fechado sem aceite: lembra o colaborador 3 dias depois do fechamento e depois às segundas.
        var fechados = await db.Periodos.AsNoTracking().Where(p => p.Status == StatusPeriodo.Fechado && p.FechadoEm != null)
            .OrderByDescending(p => p.Competencia).Take(3).ToListAsync(ct);
        foreach (var p in fechados)
        {
            var diasFechado = hoje.DayNumber - DateOnly.FromDateTime(p.FechadoEm!.Value.UtcDateTime).DayNumber;
            if (diasFechado < 3 || (diasFechado != 3 && hoje.DayOfWeek != DayOfWeek.Monday)) continue;
            var comFoto = await db.EspelhosFechados.AsNoTracking().Where(f => f.PeriodoId == p.Id && f.NumeroFechamento == p.NumeroFechamento)
                .Select(f => f.ColaboradorId).ToListAsync(ct);
            var aceitos = await db.AceitesEspelho.AsNoTracking()
                .Where(a => a.PeriodoId == p.Id && a.NumeroFechamento == p.NumeroFechamento && a.Situacao == SituacaoAceite.Aceito)
                .Select(a => a.ColaboradorId).ToListAsync(ct);
            var faltam = comFoto.Except(aceitos).ToList();
            if (faltam.Count == 0) continue;
            var faixaP = await espelho.FaixaAsync(p.Competencia.ToString("yyyy-MM"), ct);
            var vinculos = await db.UsuariosTenants.AsNoTracking()
                .Where(v => v.Ativo && v.ColaboradorId != null && faltam.Contains(v.ColaboradorId.Value)).Select(v => v.UsuarioId).ToListAsync(ct);
            foreach (var u in await db.Usuarios.AsNoTracking().Where(u => vinculos.Contains(u.Id) && u.Ativo).ToListAsync(ct))
                await EnviarAsync(email, new MensagemEmail(u.Email, u.Nome, $"Falta o seu aceite no espelho de {faixaP.Competencia}",
                    ModeloEmail.Moldura(empresa, $"""
                        <p>Olá, {ModeloEmail.H(u.Nome)}!</p>
                        <p>O espelho de ponto de {faixaP.De:dd/MM} a {faixaP.Ate:dd/MM/yyyy} está fechado e ainda espera a sua resposta.
                        Confira e diga se está de acordo (ou conteste).</p>
                        {ModeloEmail.Botao(empresa, base_ + "/espelho?competencia=" + faixaP.Competencia, "Conferir e dar o aceite")}
                        """),
                    $"O espelho de {faixaP.Competencia} espera o seu aceite: {base_}/espelho?competencia={faixaP.Competencia}"), ct);
        }
    }, ct);
}

/// <summary>Todo dia: compara com a fonte externa (se configurada) e cria propostas; avisa os administradores
/// do sistema quando há proposta nova ou tabela vencida (alerta de tabela vencida só às segundas).</summary>
public sealed class RotinaTabelasLegais(IServiceScopeFactory escopos, ILogger<RotinaTabelasLegais> log, IConfiguracaoPortal portal)
{
    public async Task<(int Criadas, IReadOnlyList<string> Erros)> ExecutarAsync(CancellationToken ct)
    {
        using var escopo = escopos.CreateScope();
        var sp = escopo.ServiceProvider;
        sp.GetRequiredService<IContextoSessao>().Assumir(RotinaPorEmpresa.UsuarioSistema, null);
        var uc = sp.GetRequiredService<TabelasLegaisCasosDeUso>();
        var relogio = sp.GetRequiredService<IRelogio>();

        var (criadas, erros) = (0, (IReadOnlyList<string>)[]);
        if (uc.EnderecoFonte is { } url)
        {
            try
            {
                var json = await uc.BaixarFonteAsync(ct);
                if (json is not null) (criadas, erros) = await uc.ProcessarArquivoAsync(json, $"Fonte externa: {url}", ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                erros = [$"Não foi possível ler a fonte externa: {e.Message}"];
                log.LogWarning(e, "Falha ao ler a fonte de tabelas legais {Url}", url);
            }
        }

        var alertas = await uc.AlertasAsync(ct);
        var segunda = relogio.Agora.ToOffset(TimeSpan.FromHours(-3)).DayOfWeek == DayOfWeek.Monday;
        if (criadas > 0 || erros.Count > 0 || (segunda && alertas.Count > 0))
        {
            var db = sp.GetRequiredService<IJornadaDbContext>();
            var email = sp.GetRequiredService<IEnviadorEmail>();
            var linhas = new List<string>();
            if (criadas > 0) linhas.Add($"{criadas} {(criadas == 1 ? "proposta nova" : "propostas novas")} de tabela legal para conferir.");
            linhas.AddRange(erros);
            linhas.AddRange(alertas);
            foreach (var u in await db.Usuarios.AsNoTracking().Where(u => u.EhSuperAdmin && u.Ativo).ToListAsync(ct))
            {
                try
                {
                    await email.EnviarAsync(new MensagemEmail(u.Email, u.Nome, "FSK Jornada: tabelas legais para conferir",
                        $"<p>Olá, {ModeloEmail.H(u.Nome)}!</p><ul>{string.Concat(linhas.Select(l => $"<li>{ModeloEmail.H(l)}</li>"))}</ul>" +
                        $"<p><a href=\"{ModeloEmail.H(portal.UrlBase.TrimEnd('/') + "/administracao")}\">Abrir a administração</a></p>",
                        string.Join("\n", linhas)), ct);
                }
                catch (Exception e) when (!ct.IsCancellationRequested) { log.LogWarning(e, "Falha ao avisar {Para}", u.Email); }
            }
        }
        return (criadas, erros);
    }
}

/// <summary>Expurgo das selfies (LGPD): apaga os arquivos mais velhos que a retenção de cada empresa.</summary>
public sealed class RotinaExpurgoSelfies(IServiceScopeFactory escopos, ILogger<RotinaExpurgoSelfies> log) : RotinaPorEmpresa(escopos, log)
{
    public Task ExecutarAsync(CancellationToken ct) => ParaCadaEmpresaAsync(async (sp, empresa) =>
    {
        var apagadas = await sp.GetRequiredService<Ponto.SelfieCasosDeUso>().ExpurgarAsync(ct);
        if (apagadas > 0) log.LogInformation("{Qtd} selfie(s) apagada(s) pela retenção na empresa {Empresa}", apagadas, empresa.Id);
    }, ct);
}

/// <summary>Banco de horas: baixa os créditos vencidos sem compensação (viram hora extra a pagar na folha).</summary>
public sealed class RotinaBancoHoras(IServiceScopeFactory escopos, ILogger<RotinaBancoHoras> log) : RotinaPorEmpresa(escopos, log)
{
    public Task ExecutarAsync(CancellationToken ct) => ParaCadaEmpresaAsync(async (sp, empresa) =>
    {
        var n = await sp.GetRequiredService<Ponto.BancoHorasCasosDeUso>().ProcessarVencimentosAsync(ct);
        if (n > 0) log.LogInformation("{Qtd} crédito(s) do banco de horas vencido(s) na empresa {Empresa}", n, empresa.Id);
    }, ct);
}

/// <summary>Todo dia: avisa Admin e RH das empresas em teste a 7 dias e a 1 dia do fim, e no dia seguinte ao fim
/// (quando o sistema passa a só leitura).</summary>
public sealed class RotinaAssinaturas(IServiceScopeFactory escopos, ILogger<RotinaAssinaturas> log) : RotinaPorEmpresa(escopos, log)
{
    public Task ExecutarAsync(CancellationToken ct) => ParaCadaEmpresaAsync(async (sp, empresa) =>
    {
        var db = sp.GetRequiredService<IJornadaDbContext>();
        var relogio = sp.GetRequiredService<IRelogio>();
        var a = await db.Assinaturas.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == empresa.Id, ct);
        if (a is not { Situacao: SituacaoAssinatura.Teste }) return;
        var hoje = HojeEm(empresa, relogio);
        var restantes = a.DiasRestantesTeste(hoje);
        string? assunto = restantes switch
        {
            7 => "Faltam 7 dias para o fim do teste do FSK Jornada",
            1 => "O teste do FSK Jornada termina hoje",
            _ when a.TesteFim == hoje.AddDays(-1) => "O teste do FSK Jornada terminou",
            _ => null,
        };
        if (assunto is null) return;
        var portal = sp.GetRequiredService<IConfiguracaoPortal>();
        var email = sp.GetRequiredService<IEnviadorEmail>();
        var texto = restantes > 0
            ? $"O período de teste de {empresa.NomeExibicao} vai até {a.TesteFim:dd/MM/yyyy}. Para continuar usando sem interrupção, fale com a FSK e ative o plano."
            : $"O período de teste de {empresa.NomeExibicao} terminou em {a.TesteFim:dd/MM/yyyy}. O ponto continua funcionando, mas o RH fica só com leitura até o plano ser ativado. Fale com a FSK para ativar.";
        foreach (var u in await UsuariosComPerfilAsync(db, empresa.Id, [Perfil.Admin, Perfil.RH], ct))
        {
            var corpo = $"<p>Olá, {ModeloEmail.H(u.Nome)}!</p><p>{ModeloEmail.H(texto)}</p>{ModeloEmail.Botao(empresa, portal.UrlBase, "Abrir o FSK Jornada")}";
            await EnviarAsync(email, new MensagemEmail(u.Email, u.Nome, assunto, ModeloEmail.Moldura(empresa, corpo), texto), ct);
        }
    }, ct);
}
