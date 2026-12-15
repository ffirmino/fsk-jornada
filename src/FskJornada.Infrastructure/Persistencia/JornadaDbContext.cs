using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Auditoria;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Infrastructure.Persistencia;

public class JornadaDbContext(DbContextOptions<JornadaDbContext> options, IContextoExecucao? contexto = null)
    : DbContext(options), IJornadaDbContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<UsuarioTenant> UsuariosTenants => Set<UsuarioTenant>();
    public DbSet<Estabelecimento> Estabelecimentos => Set<Estabelecimento>();
    public DbSet<Equipe> Equipes => Set<Equipe>();
    public DbSet<Colaborador> Colaboradores => Set<Colaborador>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Convite> Convites => Set<Convite>();
    public DbSet<Jornada> Jornadas => Set<Jornada>();
    public DbSet<Feriado> Feriados => Set<Feriado>();
    public DbSet<Dispositivo> Dispositivos => Set<Dispositivo>();
    public DbSet<Marcacao> Marcacoes => Set<Marcacao>();
    public DbSet<MotivoAjuste> MotivosAjuste => Set<MotivoAjuste>();
    public DbSet<Ajuste> Ajustes => Set<Ajuste>();
    public DbSet<AjusteEvento> AjustesEventos => Set<AjusteEvento>();
    public DbSet<PeriodoApuracao> Periodos => Set<PeriodoApuracao>();
    public DbSet<EspelhoFechado> EspelhosFechados => Set<EspelhoFechado>();
    public DbSet<Atestado> Atestados => Set<Atestado>();
    public DbSet<AceiteEspelho> AceitesEspelho => Set<AceiteEspelho>();
    public DbSet<SelfieMarcacao> Selfies => Set<SelfieMarcacao>();
    public DbSet<AcessoSelfie> AcessosSelfie => Set<AcessoSelfie>();
    public DbSet<MarcacaoAfd> MarcacoesAfd => Set<MarcacaoAfd>();
    public DbSet<Assinatura> Assinaturas => Set<Assinatura>();
    public DbSet<EventoAssinatura> EventosAssinatura => Set<EventoAssinatura>();
    public DbSet<RedefinicaoSenha> RedefinicoesSenha => Set<RedefinicaoSenha>();
    public DbSet<Domain.Contabilidade.ConfiguracaoContabilidade> ConfiguracoesContabilidade => Set<Domain.Contabilidade.ConfiguracaoContabilidade>();
    public DbSet<Domain.Contabilidade.EnvioContabilidade> EnviosContabilidade => Set<Domain.Contabilidade.EnvioContabilidade>();
    public DbSet<Domain.Contabilidade.DownloadPacote> DownloadsPacote => Set<Domain.Contabilidade.DownloadPacote>();
    public DbSet<MovimentoBanco> MovimentosBanco => Set<MovimentoBanco>();
    public DbSet<Domain.Timesheet.Cliente> Clientes => Set<Domain.Timesheet.Cliente>();
    public DbSet<Domain.Timesheet.Projeto> Projetos => Set<Domain.Timesheet.Projeto>();
    public DbSet<Domain.Timesheet.LancamentoHoras> LancamentosHoras => Set<Domain.Timesheet.LancamentoHoras>();
    public DbSet<Domain.Calculo.TabelaLegal> TabelasLegais => Set<Domain.Calculo.TabelaLegal>();
    public DbSet<Domain.Calculo.PropostaTabelaLegal> PropostasTabelas => Set<Domain.Calculo.PropostaTabelaLegal>();
    public DbSet<VerificacaoCadeia> VerificacoesCadeia => Set<VerificacaoCadeia>();
    public DbSet<Domain.Calculo.Simulacao> Simulacoes => Set<Domain.Calculo.Simulacao>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    /// <summary>Empresa ativa; lida a cada consulta pelo filtro global.</summary>
    public Guid? TenantAtual => contexto?.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(JornadaDbContext).Assembly);

        // Primeira barreira: toda entidade de tenant só enxerga a empresa ativa.
        // A segunda barreira é o RLS do PostgreSQL (migration SegurancaRls).
        foreach (var tipo in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(EntidadeDoTenant).IsAssignableFrom(t.ClrType) && t.BaseType is null))
        {
            typeof(JornadaDbContext)
                .GetMethod(nameof(AplicarFiltroTenant), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .MakeGenericMethod(tipo.ClrType)
                .Invoke(this, [modelBuilder]);
        }
    }

    private void AplicarFiltroTenant<T>(ModelBuilder modelBuilder) where T : EntidadeDoTenant =>
        modelBuilder.Entity<T>().HasQueryFilter(e => e.TenantId == TenantAtual);
}
