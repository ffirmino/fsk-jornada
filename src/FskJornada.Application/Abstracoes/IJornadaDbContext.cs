using FskJornada.Domain.Auditoria;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Abstracoes;

/// <summary>Porta de acesso a dados usada pelos casos de uso. As consultas já saem filtradas
/// pela empresa ativa (filtro global do EF + RLS no PostgreSQL).</summary>
public interface IJornadaDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<Usuario> Usuarios { get; }
    DbSet<UsuarioTenant> UsuariosTenants { get; }
    DbSet<Estabelecimento> Estabelecimentos { get; }
    DbSet<Equipe> Equipes { get; }
    DbSet<Colaborador> Colaboradores { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Convite> Convites { get; }
    DbSet<Jornada> Jornadas { get; }
    DbSet<Feriado> Feriados { get; }
    DbSet<Dispositivo> Dispositivos { get; }
    DbSet<Marcacao> Marcacoes { get; }
    DbSet<MotivoAjuste> MotivosAjuste { get; }
    DbSet<Ajuste> Ajustes { get; }
    DbSet<AjusteEvento> AjustesEventos { get; }
    DbSet<PeriodoApuracao> Periodos { get; }
    DbSet<EspelhoFechado> EspelhosFechados { get; }
    DbSet<Atestado> Atestados { get; }
    DbSet<AceiteEspelho> AceitesEspelho { get; }
    DbSet<SelfieMarcacao> Selfies { get; }
    DbSet<AcessoSelfie> AcessosSelfie { get; }
    DbSet<MarcacaoAfd> MarcacoesAfd { get; }
    DbSet<Assinatura> Assinaturas { get; }
    DbSet<EventoAssinatura> EventosAssinatura { get; }
    DbSet<RedefinicaoSenha> RedefinicoesSenha { get; }
    DbSet<Domain.Contabilidade.ConfiguracaoContabilidade> ConfiguracoesContabilidade { get; }
    DbSet<Domain.Contabilidade.EnvioContabilidade> EnviosContabilidade { get; }
    DbSet<Domain.Contabilidade.DownloadPacote> DownloadsPacote { get; }
    DbSet<MovimentoBanco> MovimentosBanco { get; }
    DbSet<Domain.Timesheet.Cliente> Clientes { get; }
    DbSet<Domain.Timesheet.Projeto> Projetos { get; }
    DbSet<Domain.Timesheet.LancamentoHoras> LancamentosHoras { get; }
    DbSet<Domain.Calculo.TabelaLegal> TabelasLegais { get; }
    DbSet<Domain.Calculo.PropostaTabelaLegal> PropostasTabelas { get; }
    DbSet<VerificacaoCadeia> VerificacoesCadeia { get; }
    DbSet<Domain.Calculo.Simulacao> Simulacoes { get; }
    DbSet<AuditLog> AuditLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
