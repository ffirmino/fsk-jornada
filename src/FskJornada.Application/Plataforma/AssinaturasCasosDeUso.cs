using FskJornada.Application.Abstracoes;
using FskJornada.Application.Convites;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FskJornada.Application.Plataforma;

public sealed record EmpresaPlataformaDto(
    Guid Id, string RazaoSocial, string? NomeFantasia, string Cnpj, bool Ativa, DateTimeOffset CriadaEm,
    SituacaoAssinatura? Situacao, PlanoAssinatura? Plano, DateOnly? TesteInicio, DateOnly? TesteFim, int DiasRestantes, bool TesteVencido,
    bool Bloqueada, string? Motivo, decimal? PrecoColaborador, decimal? ValorMinimo, decimal ValorMensal,
    int ColaboradoresAtivos, int Usuarios, DateTimeOffset? UltimoAcesso);

public sealed record PainelPlataformaDto(
    IReadOnlyList<EmpresaPlataformaDto> Empresas, int EmTeste, int TesteVencendo, int Ativas, int Suspensas, int Canceladas,
    int ColaboradoresAtivos, decimal ReceitaMensal, IReadOnlyList<PrecoPlano> Tabela);

public sealed record PrecoPlano(PlanoAssinatura Plano, string Nome, decimal PrecoColaborador, decimal ValorMinimo);

public sealed record NovaEmpresa(string RazaoSocial, string Cnpj, string? NomeFantasia, string NomeAdmin, string EmailAdmin,
                                 PlanoAssinatura Plano, int? DiasTeste);

public sealed record ResultadoNovaEmpresa(EmpresaPlataformaDto Empresa, string? LinkConvite, bool EmailEnviado);

public sealed record DiasTeste(int Dias);
public sealed record AtivarPlano(PlanoAssinatura Plano, decimal? PrecoColaborador, decimal? ValorMinimo);
public sealed record MotivoAssinatura(string Motivo);

public sealed record EventoAssinaturaDto(DateTimeOffset Em, string Tipo, string Descricao, string? Por);

/// <summary>O que a própria empresa vê: o aviso do teste e o bloqueio.</summary>
public sealed record MinhaAssinaturaDto(
    bool Controlada, SituacaoAssinatura? Situacao, PlanoAssinatura? Plano, string? NomePlano, DateOnly? TesteFim, int DiasRestantes,
    bool Bloqueada, string? Motivo);

/// <summary>
/// Painel da plataforma (FSK): empresas, teste de 60 dias, ativação, suspensão e cancelamento. As contagens de
/// colaboradores rodam empresa por empresa, assumindo cada uma (o RLS isola as tabelas).
/// </summary>
public sealed class AssinaturasCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IRelogio relogio, IServiceScopeFactory escopos)
{
    public static readonly IReadOnlyList<PrecoPlano> Tabela =
    [
        new(PlanoAssinatura.Ponto, "Ponto", 6m, 79m),
        new(PlanoAssinatura.Gestao, "Ponto + Gestão", 9m, 129m),
        new(PlanoAssinatura.Consultoria, "Consultoria", 12m, 199m),
    ];

    public static string NomePlano(PlanoAssinatura p) => Tabela.First(t => t.Plano == p).Nome;

    // ---------- Painel ----------

    public async Task<PainelPlataformaDto> PainelAsync(CancellationToken ct)
    {
        var tenants = await db.Tenants.AsNoTracking().OrderBy(t => t.RazaoSocial).ToListAsync(ct);
        var assinaturas = await db.Assinaturas.AsNoTracking().ToDictionaryAsync(a => a.TenantId, ct);
        var lista = new List<EmpresaPlataformaDto>();
        foreach (var t in tenants)
            lista.Add(await DtoAsync(t, assinaturas.GetValueOrDefault(t.Id), ct));

        var hoje = Hoje();
        return new PainelPlataformaDto(lista,
            lista.Count(e => e.Situacao == SituacaoAssinatura.Teste && !e.TesteVencido),
            lista.Count(e => e.Situacao == SituacaoAssinatura.Teste && (e.TesteVencido || e.DiasRestantes <= 7)),
            lista.Count(e => e.Situacao == SituacaoAssinatura.Ativa || e.Situacao is null),
            lista.Count(e => e.Situacao == SituacaoAssinatura.Suspensa),
            lista.Count(e => e.Situacao == SituacaoAssinatura.Cancelada),
            lista.Where(e => e.Ativa).Sum(e => e.ColaboradoresAtivos),
            lista.Where(e => e.Situacao == SituacaoAssinatura.Ativa).Sum(e => e.ValorMensal),
            Tabela);
    }

    public async Task<IReadOnlyList<EventoAssinaturaDto>> HistoricoAsync(Guid tenantId, CancellationToken ct)
    {
        var eventos = await db.EventosAssinatura.AsNoTracking().Where(e => e.TenantId == tenantId).OrderByDescending(e => e.Em).Take(100).ToListAsync(ct);
        var ids = eventos.Where(e => e.Por is not null).Select(e => e.Por!.Value).Distinct().ToList();
        var nomes = await db.Usuarios.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
        return eventos.Select(e => new EventoAssinaturaDto(e.Em, e.Tipo, e.Descricao,
            e.Por is { } p ? nomes.GetValueOrDefault(p) ?? "Sistema" : "Sistema")).ToList();
    }

    // ---------- Nova empresa ----------

    /// <summary>Cria a empresa em teste e convida o primeiro administrador (Admin + RH).</summary>
    public async Task<ResultadoNovaEmpresa> CriarEmpresaAsync(NovaEmpresa cmd, CancellationToken ct)
    {
        var cnpj = Documento.SomenteDigitos(cmd.Cnpj);
        if (await db.Tenants.AnyAsync(t => t.Cnpj == cnpj, ct))
            throw new DomainException("Já existe uma empresa com este CNPJ.", "cnpj_duplicado");
        var tenant = new Tenant(cmd.RazaoSocial, cmd.Cnpj, string.IsNullOrWhiteSpace(cmd.NomeFantasia) ? null : cmd.NomeFantasia.Trim());
        var dias = cmd.DiasTeste ?? Assinatura.DiasTestePadrao;
        var assinatura = Assinatura.NovoTeste(tenant.Id, cmd.Plano, Hoje(), dias);
        db.Tenants.Add(tenant);
        db.Assinaturas.Add(assinatura);
        Registrar(tenant.Id, "Criada", $"Empresa criada em teste de {dias} dias ({NomePlano(cmd.Plano)}), até {assinatura.TesteFim:dd/MM/yyyy}.");
        await db.SaveChangesAsync(ct);

        // O convite é da empresa nova: roda num escopo com ela assumida.
        ResultadoConvite convite;
        using (var escopo = escopos.CreateScope())
        {
            escopo.ServiceProvider.GetRequiredService<IContextoSessao>().Assumir(contexto.UsuarioId ?? Guid.Empty, tenant.Id);
            convite = await escopo.ServiceProvider.GetRequiredService<ConviteCasosDeUso>()
                .ConvidarAsync(new Convidar(cmd.NomeAdmin, cmd.EmailAdmin, [Perfil.Admin, Perfil.RH], null), ct);
        }
        return new ResultadoNovaEmpresa(await DtoAsync(tenant, assinatura, ct), convite.Link, convite.EmailEnviado);
    }

    // ---------- Ações ----------

    /// <summary>Empresa anterior ao controle de assinaturas: passa a ser controlada, em teste.</summary>
    public Task<EmpresaPlataformaDto> IniciarTesteAsync(Guid tenantId, DiasTeste cmd, CancellationToken ct) =>
        AlterarAsync(tenantId, criarSeFaltar: true, (a, t) =>
        {
            if (a.Situacao != SituacaoAssinatura.Teste || a.TesteInicio != Hoje()) a.ReiniciarTeste(Hoje(), cmd.Dias);
            t.Reativar();
            return ("Teste", $"Teste de {cmd.Dias} dias, até {a.TesteFim:dd/MM/yyyy}.");
        }, cmd.Dias, ct);

    public Task<EmpresaPlataformaDto> EstenderTesteAsync(Guid tenantId, DiasTeste cmd, CancellationToken ct) =>
        AlterarAsync(tenantId, criarSeFaltar: false, (a, _) =>
        {
            a.EstenderTeste(cmd.Dias, Hoje());
            return ("Teste estendido", $"Mais {cmd.Dias} dias de teste, até {a.TesteFim:dd/MM/yyyy}.");
        }, null, ct);

    public Task<EmpresaPlataformaDto> AtivarAsync(Guid tenantId, AtivarPlano cmd, CancellationToken ct) =>
        AlterarAsync(tenantId, criarSeFaltar: true, (a, t) =>
        {
            a.Ativar(cmd.Plano, cmd.PrecoColaborador, cmd.ValorMinimo, relogio.Agora);
            t.Reativar();
            var preco = cmd.PrecoColaborador is { } p ? $", R$ {p:N2} por colaborador" : "";
            var minimo = cmd.ValorMinimo is { } m ? $", mínimo R$ {m:N2}" : "";
            return ("Ativada", $"Plano {NomePlano(cmd.Plano)} ativado{preco}{minimo}.");
        }, null, ct);

    public Task<EmpresaPlataformaDto> SuspenderAsync(Guid tenantId, MotivoAssinatura cmd, CancellationToken ct) =>
        AlterarAsync(tenantId, criarSeFaltar: true, (a, _) =>
        {
            a.Suspender(cmd.Motivo, relogio.Agora);
            return ("Suspensa", $"Suspensa (só leitura): {cmd.Motivo.Trim()}");
        }, null, ct);

    public Task<EmpresaPlataformaDto> ReativarAsync(Guid tenantId, CancellationToken ct) =>
        AlterarAsync(tenantId, criarSeFaltar: false, (a, t) =>
        {
            a.Reativar(Hoje());
            t.Reativar();
            return ("Reativada", a.Situacao == SituacaoAssinatura.Teste ? $"Reativada em teste até {a.TesteFim:dd/MM/yyyy}." : "Reativada.");
        }, null, ct);

    public Task<EmpresaPlataformaDto> CancelarAsync(Guid tenantId, MotivoAssinatura cmd, CancellationToken ct) =>
        AlterarAsync(tenantId, criarSeFaltar: true, (a, t) =>
        {
            if (t.Id == contexto.TenantId) throw new DomainException("Você não pode cancelar a empresa em que está conectado.", "empresa_propria");
            a.Cancelar(cmd.Motivo, relogio.Agora);
            t.Desativar();
            return ("Cancelada", $"Cancelada (sem acesso; dados guardados): {cmd.Motivo.Trim()}");
        }, null, ct);

    // ---------- Própria empresa ----------

    public async Task<MinhaAssinaturaDto> MinhaAsync(CancellationToken ct)
    {
        var tid = contexto.TenantId ?? throw new TenantNaoInformadoException();
        var a = await db.Assinaturas.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tid, ct);
        if (a is null) return new MinhaAssinaturaDto(false, null, null, null, null, 0, false, null);
        var hoje = Hoje();
        return new MinhaAssinaturaDto(true, a.Situacao, a.Plano, NomePlano(a.Plano), a.Situacao == SituacaoAssinatura.Teste ? a.TesteFim : null,
            a.DiasRestantesTeste(hoje), a.Bloqueada(hoje), a.Motivo);
    }

    // ---------- Apoio ----------

    private async Task<EmpresaPlataformaDto> AlterarAsync(Guid tenantId, bool criarSeFaltar,
        Func<Assinatura, Tenant, (string Tipo, string Descricao)> acao, int? diasNovo, CancellationToken ct)
    {
        var t = await db.Tenants.FirstOrDefaultAsync(x => x.Id == tenantId, ct) ?? throw new DomainException("Empresa não encontrada.", "nao_encontrado");
        var a = await db.Assinaturas.FirstOrDefaultAsync(x => x.TenantId == tenantId, ct);
        if (a is null)
        {
            if (!criarSeFaltar) throw new DomainException("Esta empresa ainda não tem assinatura: inicie um teste ou ative um plano.", "sem_assinatura");
            a = Assinatura.NovoTeste(tenantId, PlanoAssinatura.Gestao, Hoje(), diasNovo ?? Assinatura.DiasTestePadrao);
            db.Assinaturas.Add(a);
        }
        var (tipo, descricao) = acao(a, t);
        Registrar(tenantId, tipo, descricao);
        await db.SaveChangesAsync(ct);
        return await DtoAsync(t, a, ct);
    }

    private void Registrar(Guid tenantId, string tipo, string descricao) =>
        db.EventosAssinatura.Add(new EventoAssinatura(tenantId, relogio.Agora, tipo, descricao, contexto.UsuarioId));

    private async Task<EmpresaPlataformaDto> DtoAsync(Tenant t, Assinatura? a, CancellationToken ct)
    {
        int colaboradores, usuarios;
        DateTimeOffset? ultimo;
        using (var escopo = escopos.CreateScope())
        {
            escopo.ServiceProvider.GetRequiredService<IContextoSessao>().Assumir(contexto.UsuarioId ?? Guid.Empty, t.Id);
            var d = escopo.ServiceProvider.GetRequiredService<IJornadaDbContext>();
            colaboradores = await d.Colaboradores.AsNoTracking().CountAsync(c => c.Ativo, ct);
            var ids = await d.UsuariosTenants.AsNoTracking().Where(v => v.TenantId == t.Id && v.Ativo).Select(v => v.UsuarioId).ToListAsync(ct);
            usuarios = ids.Count;
            ultimo = await d.Usuarios.AsNoTracking().Where(u => ids.Contains(u.Id)).MaxAsync(u => u.UltimoLoginEm, ct);
        }
        var hoje = Hoje();
        var valor = 0m;
        if (a is not null)
        {
            var tabela = Tabela.First(p => p.Plano == a.Plano);
            valor = Math.Max(colaboradores * (a.PrecoColaborador ?? tabela.PrecoColaborador), a.ValorMinimo ?? tabela.ValorMinimo);
        }
        return new EmpresaPlataformaDto(t.Id, t.RazaoSocial, t.NomeFantasia, t.Cnpj, t.Ativo, t.CriadoEm,
            a?.Situacao, a?.Plano, a?.TesteInicio, a?.TesteFim, a?.DiasRestantesTeste(hoje) ?? 0, a?.TesteVencido(hoje) ?? false,
            a?.Bloqueada(hoje) ?? false, a?.Motivo, a?.PrecoColaborador, a?.ValorMinimo, valor, colaboradores, usuarios, ultimo);
    }

    private DateOnly Hoje() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(relogio.Agora.UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")));
}
