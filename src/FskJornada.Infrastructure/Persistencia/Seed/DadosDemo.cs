using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using FskJornada.Infrastructure.Persistencia.Interceptores;
using System.Security.Cryptography;
using FskJornada.Infrastructure.Ponto;
using FskJornada.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Infrastructure.Persistencia.Seed;

/// <summary>Cria uma empresa de demonstração com usuários de cada perfil, só em Development e só
/// se o banco estiver sem empresas. Roda com o usuário dono (fsk_owner).</summary>
public static class DadosDemo
{
    public const string Senha = "Fsk@2026";

    public const string CnpjDemo = "11222333000181";

    public static async Task CriarSeVazioAsync(string connDono, CancellationToken ct = default)
    {
        await CriarBaseAsync(connDono, ct);
        await ComplementarJornadasAsync(connDono, ct);
        await ComplementarMarcacoesAsync(connDono, ct);
        await ComplementarAjustesAsync(connDono, ct);
        await ComplementarTimesheetAsync(connDono, ct);
        await AbrirAsync(connDono, null, async db =>
        {
            // Bloco 7: a Ana Admin também administra o sistema (tabelas legais e rotinas) na demo.
            var ana = await db.Usuarios.FirstOrDefaultAsync(u => u.Email == "admin@fsk.local" && !u.EhSuperAdmin, ct);
            ana?.TornarSuperAdmin();
            return await db.SaveChangesAsync(ct);
        });
    }

    /// <summary>Bloco 5: motivos padrão e dois pedidos do Otávio esperando o coordenador — a marcação que
    /// faltou no dia ímpar e o atestado da falta (ainda sem anexo). Uma vez só.</summary>
    private static async Task ComplementarAjustesAsync(string connDono, CancellationToken ct)
    {
        var tenantId = await AbrirAsync(connDono, null, async db =>
            await db.Tenants.Where(t => t.Cnpj == CnpjDemo).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct));
        if (tenantId is not { } id) return;

        await AbrirAsync(connDono, id, async db =>
        {
            if (!await db.MotivosAjuste.AnyAsync(ct))
            {
                db.MotivosAjuste.AddRange(MotivoAjuste.Padrao());
                await db.SaveChangesAsync(ct);
            }
            if (await db.Ajustes.AnyAsync(ct)) return 0;

            var otavio = await db.Colaboradores.FirstOrDefaultAsync(c => c.Cpf == CpfOperador, ct);
            var usuario = otavio is null ? null : await db.UsuariosTenants.Where(v => v.ColaboradorId == otavio.Id).Select(v => (Guid?)v.UsuarioId).FirstOrDefaultAsync(ct);
            if (otavio is null || usuario is not { } uid) return 0;

            var tenant = await db.Tenants.FirstAsync(t => t.Id == id, ct);
            var fuso = TimeZoneInfo.FindSystemTimeZoneById(tenant.FusoHorario);
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso));
            var de = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-1);
            var inicio = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(de.ToDateTime(TimeOnly.MinValue), fuso), TimeSpan.Zero);
            var fim = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(de.AddMonths(1).ToDateTime(TimeOnly.MinValue), fuso), TimeSpan.Zero);
            var marcacoes = (await db.Marcacoes.Where(m => m.ColaboradorId == otavio.Id && m.DataHoraUtc >= inicio && m.DataHoraUtc < fim).ToListAsync(ct))
                .GroupBy(m => DateOnly.FromDateTime(m.DataHoraLocal)).ToDictionary(g => g.Key, g => g.Count());
            var motivos = await db.MotivosAjuste.ToDictionaryAsync(m => m.Descricao, ct);
            var ator = new Ator(uid, "Operador", "127.0.0.1");
            var agora = DateTimeOffset.UtcNow;

            if (marcacoes.FirstOrDefault(x => x.Value == 3).Key is { } impar && impar != default)
                db.Ajustes.Add(Ajuste.Criar(otavio.Id, impar, TipoAjuste.Incluir, motivos["Esquecimento de marcação"],
                    "Esqueci de marcar a volta do almoço.", ator, agora, hoje, false, dataHoraProposta: impar.ToDateTime(new TimeOnly(13, 0))));

            var feriados = FeriadosNacionais.Do(de.Year).Select(f => f.Data).ToHashSet();
            var jornada = otavio.JornadaId is { } jid ? await db.Jornadas.FirstOrDefaultAsync(j => j.Id == jid, ct) : null;
            var falta = Enumerable.Range(0, DateTime.DaysInMonth(de.Year, de.Month)).Select(de.AddDays)
                .FirstOrDefault(d => d < hoje && jornada is not null && !jornada.Dia(d.DayOfWeek).EhFolga && !feriados.Contains(d) && !marcacoes.ContainsKey(d));
            if (falta != default)
                db.Ajustes.Add(Ajuste.Criar(otavio.Id, falta, TipoAjuste.Abonar, motivos["Atestado médico"],
                    "Estava com febre; vou anexar o atestado.", ator, agora, hoje, false));
            return await db.SaveChangesAsync(ct);
        });
    }

    /// <summary>Bloco 2b: jornada comercial para quem não tem e o aniversário de São Paulo.
    /// Idempotente: roda também em bancos criados antes deste bloco.</summary>
    private static async Task ComplementarJornadasAsync(string connDono, CancellationToken ct)
    {
        var tenantId = await AbrirAsync(connDono, null, async db =>
            await db.Tenants.Where(t => t.Cnpj == CnpjDemo).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct));
        if (tenantId is not { } id) return;

        await AbrirAsync(connDono, id, async db =>
        {
            if (await db.Jornadas.AnyAsync(ct)) return 0;
            var comercial = Jornada.Comercial();
            db.Jornadas.Add(comercial);
            foreach (var c in await db.Colaboradores.Where(c => c.JornadaId == null).ToListAsync(ct))
                c.DefinirJornada(comercial.Id);
            var matriz = await db.Estabelecimentos.OrderBy(e => e.CriadoEm).FirstOrDefaultAsync(ct);
            db.Feriados.Add(new Feriado(new DateOnly(2026, 1, 25), "Aniversário de São Paulo", AbrangenciaFeriado.Municipal, true, matriz?.Id));
            return await db.SaveChangesAsync(ct);
        });
    }

    /// <summary>Bloco 4: marcações do mês anterior para o espelho abrir com dados realistas (atrasos, HE,
    /// uma falta, marcação ímpar, fora da cerca, sábado trabalhado, intervalo curto). Passa pelo mesmo
    /// registrador da API: NSR e cadeia de hashes ficam válidos. Roda uma vez por pessoa e pula quem já tem marcação naquele mês.</summary>
    private static async Task ComplementarMarcacoesAsync(string connDono, CancellationToken ct)
    {
        var tenantId = await AbrirAsync(connDono, null, async db =>
            await db.Tenants.Where(t => t.Cnpj == CnpjDemo).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct));
        if (tenantId is not { } id) return;

        await AbrirAsync(connDono, id, async db =>
        {
            var tenant = await db.Tenants.FirstAsync(t => t.Id == id, ct);
            var fuso = TimeZoneInfo.FindSystemTimeZoneById(tenant.FusoHorario);
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso));
            var de = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-1);
            var ate = de.AddMonths(1).AddDays(-1);
            DateTimeOffset Utc(DateTime local) => new(TimeZoneInfo.ConvertTimeToUtc(local, fuso), TimeSpan.Zero);
            var (inicio, fim) = (Utc(de.ToDateTime(TimeOnly.MinValue)), Utc(ate.AddDays(1).ToDateTime(TimeOnly.MinValue)));

            var feriados = FeriadosNacionais.Do(de.Year).Select(f => f.Data).ToHashSet();
            foreach (var f in await db.Feriados.ToListAsync(ct))
                if (f.NoAno(de.Year) is { } d) feriados.Add(d);
            var jornadas = await db.Jornadas.ToDictionaryAsync(j => j.Id, ct);
            var matriz = await db.Estabelecimentos.OrderBy(e => e.CriadoEm).FirstAsync(ct);
            var registrador = new RegistradorMarcacao(db);
            var total = 0;

            foreach (var c in await db.Colaboradores.Where(c => c.Ativo && c.JornadaId != null).OrderBy(c => c.Nome).ToListAsync(ct))
            {
                if (await db.Dispositivos.AnyAsync(d => d.ColaboradorId == c.Id && d.Nome == "Dados demo", ct)) continue; // uma vez só
                if (await db.Marcacoes.AnyAsync(m => m.ColaboradorId == c.Id && m.DataHoraUtc >= inicio && m.DataHoraUtc < fim, ct)) continue;
                var jornada = jornadas[c.JornadaId!.Value];

                var disp = new Dispositivo(c.Id, TipoDispositivo.Portal, "Dados demo",
                    Convert.ToHexStringLower(SHA256.HashData(RandomNumberGenerator.GetBytes(32))), DateTimeOffset.UtcNow);
                db.Dispositivos.Add(disp);
                await db.SaveChangesAsync(ct);

                var util = 0;
                var sabado = false;
                for (var d = de; d <= ate && d < hoje; d = d.AddDays(1))
                {
                    var jd = jornada.Dia(d.DayOfWeek);
                    IEnumerable<(string Hora, bool Fora)> roteiro;
                    if (!jd.EhFolga && !feriados.Contains(d)) roteiro = Roteiro(c.Cpf, util++);
                    else if (d.DayOfWeek == DayOfWeek.Saturday && !sabado && c.Cpf == CpfOperador) { sabado = true; roteiro = [("09:00", false), ("13:00", false)]; }
                    else continue;

                    foreach (var (hora, fora) in roteiro)
                    {
                        var utc = Utc(d.ToDateTime(TimeOnly.Parse(hora)).AddSeconds((util * 17 + hora.Length) % 50));
                        var (lat, lon, dist) = fora ? (-23.5458m, -46.6333m, (int?)2300) : (matriz.Latitude, matriz.Longitude, (int?)12);
                        var coleta = new ColetaMarcacao(TipoDispositivo.Portal, disp.Id, "127.0.0.1", "DEMO", "dados-demo",
                            lat, lon, 15, utc, null);
                        await registrador.RegistrarAsync(id, c.Id, (nsr, anterior) =>
                            Marcacao.Registrar(id, c.Id, nsr, utc, tenant.FusoHorario, coleta, matriz.Latitude is null ? null : fora, dist, anterior), ct);
                        total++;
                    }
                }
            }
            return total;
        });
    }

    /// <summary>Bloco 12: dois clientes, três projetos e o mês passado do Otávio lançado (6h no Portal B2B e o resto em
    /// sustentação/reuniões), deixando alguns dias com sobra para a conciliação mostrar "falta lançar". Uma vez só.</summary>
    private static async Task ComplementarTimesheetAsync(string connDono, CancellationToken ct)
    {
        var tenantId = await AbrirAsync(connDono, null, async db =>
            await db.Tenants.Where(t => t.Cnpj == CnpjDemo).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct));
        if (tenantId is not { } id) return;

        await AbrirAsync(connDono, id, async db =>
        {
            if (await db.Clientes.AnyAsync(ct)) return 0;
            var acme = new Domain.Timesheet.Cliente("Acme Varejo", "45997418000153");
            var interno = new Domain.Timesheet.Cliente("FSK Demo (interno)", null);
            db.Clientes.AddRange(acme, interno);
            await db.SaveChangesAsync(ct);
            var portal = new Domain.Timesheet.Projeto(acme.Id, "Portal B2B", "OS-2041", true);
            var sustentacao = new Domain.Timesheet.Projeto(acme.Id, "Sustentação", "CT-118", true);
            var gestao = new Domain.Timesheet.Projeto(interno.Id, "Reuniões e gestão", null, false);
            db.Projetos.AddRange(portal, sustentacao, gestao);
            await db.SaveChangesAsync(ct);

            var otavio = await db.Colaboradores.FirstOrDefaultAsync(c => c.Cpf == CpfOperador, ct);
            var usuario = otavio is null ? null : await db.UsuariosTenants.Where(v => v.ColaboradorId == otavio.Id).Select(v => (Guid?)v.UsuarioId).FirstOrDefaultAsync(ct);
            if (otavio is null || usuario is not { } uid) return 0;

            var tenant = await db.Tenants.FirstAsync(t => t.Id == id, ct);
            var fuso = TimeZoneInfo.FindSystemTimeZoneById(tenant.FusoHorario);
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso));
            var de = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-1);
            var feriados = FeriadosNacionais.Do(de.Year).Select(f => f.Data).ToHashSet();
            string[] tarefas =
            [
                "Tela de pedidos: filtros por status e exportação para Excel",
                "Integração do catálogo com o ERP (sincronização de estoque)",
                "Correção do cálculo de frete no carrinho e testes automatizados",
                "Checkout: pagamento por Pix e e-mail de confirmação",
            ];
            var agora = DateTimeOffset.UtcNow;
            var n = 0;
            for (var d = de; d < de.AddMonths(1) && d < hoje; d = d.AddDays(1))
            {
                if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || feriados.Contains(d)) continue;
                n++;
                if (n % 7 == 0) continue; // alguns dias sem lançamento: a conciliação aponta
                db.LancamentosHoras.Add(new Domain.Timesheet.LancamentoHoras(otavio.Id, portal.Id, d, 360, tarefas[n % tarefas.Length], true, uid, agora, hoje));
                db.LancamentosHoras.Add(n % 3 == 0
                    ? new Domain.Timesheet.LancamentoHoras(otavio.Id, sustentacao.Id, d, 168, "Chamados de sustentação: erro no relatório de vendas", true, uid, agora, hoje)
                    : new Domain.Timesheet.LancamentoHoras(otavio.Id, gestao.Id, d, 150, "Daily, refinamento do backlog e alinhamento com o cliente", false, uid, agora, hoje));
            }
            return await db.SaveChangesAsync(ct);
        });
    }

    private const string CpfOperador = "15350946056";
    private const string CpfCoordenador = "39053344705";
    private const string CpfRh = "11144477735";

    /// <summary>O dia "i" (contando só os dias úteis) de cada pessoa da demo. Os demais dias variam poucos minutos.</summary>
    private static IEnumerable<(string Hora, bool Fora)> Roteiro(string cpf, int i)
    {
        (string, bool)[] Dia(params string[] h) => h.Select(x => (x, false)).ToArray();
        return (cpf, i) switch
        {
            (CpfOperador, 2) => Dia("08:25", "12:00", "13:00", "17:50"),                       // atraso
            (CpfOperador, 5) => Dia("07:57", "12:02", "13:00", "19:40"),                       // hora extra
            (CpfOperador, 8) => [],                                                           // falta
            (CpfOperador, 11) => [("08:01", true), ("12:00", true), ("13:02", true), ("17:49", true)], // home office: fora da cerca
            (CpfOperador, 14) => Dia("08:02", "12:01", "17:52"),                               // esqueceu o retorno
            (CpfOperador, 16) => Dia("07:59", "12:00", "13:00", "16:30"),                      // saída antecipada
            (CpfCoordenador, 6) => Dia("08:00", "12:00", "12:30", "17:18"),                    // intervalo de 30 min
            (CpfCoordenador, _) when i % 5 == 3 => Dia("08:00", "12:00", "13:00", "18:45"),    // HE
            (CpfRh, 9) => Dia("08:15", "12:00", "13:00", "17:48"),
            _ => Dia(Hm(7, 55 + i * 3 % 9), Hm(12, i % 3), Hm(12, 58 + i % 4), Hm(17, 46 + i * 7 % 6)),
        };
    }

    private static string Hm(int h, int m) => $"{h + m / 60:00}:{m % 60:00}";

    private static async Task<T> AbrirAsync<T>(string connDono, Guid? tenantId, Func<JornadaDbContext, Task<T>> acao)
    {
        var contexto = new ContextoFixo(tenantId);
        var options = new DbContextOptionsBuilder<JornadaDbContext>();
        DependencyInjection.Configurar(options, connDono);
        options.AddInterceptors(new ContextoSessaoInterceptor(contexto), new AuditoriaInterceptor(contexto, new RelogioSistema()));
        await using var db = new JornadaDbContext(options.Options, contexto);
        return await acao(db);
    }

    private static async Task CriarBaseAsync(string connDono, CancellationToken ct)
    {
        var tenant = new Tenant("FSK Demo Serviços Ltda", CnpjDemo, "FSK Demo");
        var contexto = new ContextoFixo(tenant.Id);
        var options = new DbContextOptionsBuilder<JornadaDbContext>();
        DependencyInjection.Configurar(options, connDono);
        options.AddInterceptors(new ContextoSessaoInterceptor(contexto), new AuditoriaInterceptor(contexto, new RelogioSistema()));

        await using var db = new JornadaDbContext(options.Options, contexto);
        if (await db.Tenants.IgnoreQueryFilters().AnyAsync(ct)) return;

        tenant.DefinirTema("#1f4d45", "#d4a62a");
        db.Tenants.Add(tenant);

        var matriz = new Estabelecimento("Matriz São Paulo", TipoDocumentoEstabelecimento.Cnpj, "11222333000181");
        matriz.DefinirEndereco("Av. Paulista, 1000 - São Paulo/SP");
        matriz.DefinirCerca(-23.564224m, -46.652857m, 200);
        db.Estabelecimentos.Add(matriz);

        var diretoria = new Equipe("Diretoria");
        var desenvolvimento = new Equipe("Desenvolvimento", diretoria.Id);
        var suporte = new Equipe("Suporte", diretoria.Id);
        db.Equipes.AddRange(diretoria, desenvolvimento, suporte);

        var hasher = new HasherSenha();
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        (string Nome, string Cpf, string Email, Perfil[] Perfis, Equipe Equipe, string Cargo)[] pessoas =
        [
            ("Ana Admin", "52998224725", "admin@fsk.local", [Perfil.Admin, Perfil.RH], diretoria, "Diretora"),
            ("Rita RH", "11144477735", "rh@fsk.local", [Perfil.RH], diretoria, "Analista de RH"),
            ("Carlos Coordenador", "39053344705", "coordenador@fsk.local", [Perfil.Coordenador], desenvolvimento, "Tech Lead"),
            ("Otávio Operador", "15350946056", "operador@fsk.local", [Perfil.Operador], desenvolvimento, "Desenvolvedor .NET"),
        ];

        Colaborador? gestorDev = null;
        foreach (var p in pessoas)
        {
            var colaborador = new Colaborador(p.Nome, p.Cpf, matriz.Id, TipoVinculo.CLT, hoje.AddYears(-1));
            colaborador.Atualizar(p.Nome, null, p.Cargo, matriz.Id, TipoVinculo.CLT, hoje.AddYears(-1));
            colaborador.AlocarEquipe(p.Equipe.Id);
            var usuario = new Usuario(p.Nome, p.Email);
            usuario.DefinirSenhaHash(hasher.Gerar(Senha));
            colaborador.VincularUsuario(usuario.Id);
            db.Colaboradores.Add(colaborador);
            db.Usuarios.Add(usuario);
            db.UsuariosTenants.Add(new UsuarioTenant(usuario.Id, tenant.Id, p.Perfis, colaborador.Id));
            if (p.Perfis.Contains(Perfil.Coordenador)) gestorDev = colaborador;
        }
        await db.SaveChangesAsync(ct);

        // Gestor em segundo passo: equipe → colaborador → equipe seria um ciclo no mesmo INSERT.
        desenvolvimento.DefinirGestor(gestorDev?.Id);
        await db.SaveChangesAsync(ct);
    }

    private sealed class ContextoFixo(Guid? tenantId) : IContextoExecucao
    {
        public Guid? TenantId => tenantId;
        public Guid? UsuarioId => null;
        public string? Ip => null;
        public string? UserAgent => "seed";
        public string? CorrelationId => "dados-demo";
    }
}
