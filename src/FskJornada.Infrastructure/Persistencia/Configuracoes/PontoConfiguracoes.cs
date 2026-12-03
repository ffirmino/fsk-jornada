using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FskJornada.Infrastructure.Persistencia.Configuracoes;

internal sealed class JornadaConfig : IEntityTypeConfiguration<Jornada>
{
    public void Configure(EntityTypeBuilder<Jornada> b)
    {
        b.ToTable("jornada", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Nome).HasMaxLength(120).IsRequired();
        b.Property(x => x.ModoHoraExtra).HasConversion<string>().HasMaxLength(20);
        // Os 7 dias ficam numa coluna jsonb: sempre lidos e gravados juntos com a jornada.
        b.OwnsMany(x => x.Dias, d =>
        {
            d.ToJson("dias");
            d.Property(x => x.DiaSemana).HasConversion<string>();
        });
    }
}

internal sealed class FeriadoConfig : IEntityTypeConfiguration<Feriado>
{
    public void Configure(EntityTypeBuilder<Feriado> b)
    {
        b.ToTable("feriado", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Descricao).HasMaxLength(120).IsRequired();
        b.Property(x => x.Abrangencia).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.Data });
        b.HasOne<Domain.Core.Estabelecimento>().WithMany().HasForeignKey(x => x.EstabelecimentoId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class MarcacaoConfig : IEntityTypeConfiguration<Marcacao>
{
    public void Configure(EntityTypeBuilder<Marcacao> b)
    {
        b.ToTable("marcacao", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Ignore(x => x.DataHoraLocal);
        b.Property(x => x.Fuso).HasMaxLength(64).IsRequired();
        b.Property(x => x.Origem).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Ip).HasMaxLength(45);
        b.Property(x => x.Hostname).HasMaxLength(120);
        b.Property(x => x.Autenticador).HasMaxLength(30);
        b.Property(x => x.SelfieHash).HasMaxLength(64);
        b.Property(x => x.Offline).HasDefaultValue(false);
        b.Property(x => x.UserAgent).HasMaxLength(500);
        b.Property(x => x.Latitude).HasPrecision(9, 6);
        b.Property(x => x.Longitude).HasPrecision(9, 6);
        b.Property(x => x.HashAnterior).IsRequired();
        b.Property(x => x.Hash).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Nsr }).IsUnique();
        b.HasIndex(x => new { x.ColaboradorId, x.DataHoraUtc });
        b.HasIndex(x => new { x.ColaboradorId, x.ChaveIdempotencia }).IsUnique().HasFilter("chave_idempotencia IS NOT NULL");
        b.HasOne<Domain.Core.Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Domain.Core.Dispositivo>().WithMany().HasForeignKey(x => x.DispositivoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DispositivoConfig : IEntityTypeConfiguration<Domain.Core.Dispositivo>
{
    public void Configure(EntityTypeBuilder<Domain.Core.Dispositivo> b)
    {
        b.ToTable("dispositivo", Schemas.Core);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Nome).HasMaxLength(120).IsRequired();
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.ColaboradorId);
        b.HasOne<Domain.Core.Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MotivoAjusteConfig : IEntityTypeConfiguration<MotivoAjuste>
{
    public void Configure(EntityTypeBuilder<MotivoAjuste> b)
    {
        b.ToTable("motivo_ajuste", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Descricao).HasMaxLength(120).IsRequired();
        b.Property(x => x.TiposPermitidos).HasConversion<int>();
    }
}

internal sealed class AjusteConfig : IEntityTypeConfiguration<Ajuste>
{
    public void Configure(EntityTypeBuilder<Ajuste> b)
    {
        b.ToTable("ajuste", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.DataHoraProposta).HasColumnType("timestamp without time zone");
        b.Property(x => x.Justificativa).HasMaxLength(1000).IsRequired();
        b.Property(x => x.ComentarioDecisao).HasMaxLength(1000);
        b.Property(x => x.AnexoNome).HasMaxLength(200);
        b.Property(x => x.AnexoTipo).HasMaxLength(100);
        b.Property(x => x.AnexoCaminho).HasMaxLength(300);
        b.Property(x => x.AnexoHash).HasMaxLength(64);
        b.Ignore(x => x.Vigente);
        b.Ignore(x => x.Aberto);
        b.Ignore(x => x.TemAnexo);
        b.Ignore(x => x.AbonoMinutos);
        b.HasIndex(x => new { x.ColaboradorId, x.DataReferencia });
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasOne<Domain.Core.Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MotivoAjuste>().WithMany().HasForeignKey(x => x.MotivoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Marcacao>().WithMany().HasForeignKey(x => x.MarcacaoId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Eventos).WithOne().HasForeignKey(x => x.AjusteId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Eventos).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class AjusteEventoConfig : IEntityTypeConfiguration<AjusteEvento>
{
    public void Configure(EntityTypeBuilder<AjusteEvento> b)
    {
        b.ToTable("ajuste_evento", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.DeStatus).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ParaStatus).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Acao).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Perfil).HasMaxLength(40).IsRequired();
        b.Property(x => x.Ip).HasMaxLength(45);
        b.Property(x => x.Comentario).HasMaxLength(1000);
        b.HasIndex(x => x.AjusteId);
    }
}

internal sealed class PeriodoApuracaoConfig : IEntityTypeConfiguration<PeriodoApuracao>
{
    public void Configure(EntityTypeBuilder<PeriodoApuracao> b)
    {
        b.ToTable("periodo_apuracao", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.HashFechamento).HasMaxLength(64);
        b.Property(x => x.MotivoReabertura).HasMaxLength(500);
        b.Ignore(x => x.AceitaSolicitacao);
        b.Ignore(x => x.AceitaDecisao);
        b.HasIndex(x => new { x.TenantId, x.Competencia }).IsUnique();
    }
}

internal sealed class EspelhoFechadoConfig : IEntityTypeConfiguration<EspelhoFechado>
{
    public void Configure(EntityTypeBuilder<EspelhoFechado> b)
    {
        b.ToTable("espelho_fechado", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Dados).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.Hash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => new { x.PeriodoId, x.NumeroFechamento, x.ColaboradorId }).IsUnique();
        b.HasOne<PeriodoApuracao>().WithMany().HasForeignKey(x => x.PeriodoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Domain.Core.Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TabelaLegalConfig : IEntityTypeConfiguration<Domain.Calculo.TabelaLegal>
{
    public void Configure(EntityTypeBuilder<Domain.Calculo.TabelaLegal> b)
    {
        b.ToTable("tabela_legal", Schemas.Calculo);
        ConfiguracaoBase.Entidade(b);
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Dados).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.Fonte).HasMaxLength(300).IsRequired();
        b.HasIndex(x => new { x.Tipo, x.VigenciaInicio }).IsUnique();
    }
}

internal sealed class PropostaTabelaLegalConfig : IEntityTypeConfiguration<Domain.Calculo.PropostaTabelaLegal>
{
    public void Configure(EntityTypeBuilder<Domain.Calculo.PropostaTabelaLegal> b)
    {
        b.ToTable("proposta_tabela_legal", Schemas.Calculo);
        ConfiguracaoBase.Entidade(b);
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Dados).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.Fonte).HasMaxLength(300).IsRequired();
        b.Property(x => x.Origem).HasMaxLength(200).IsRequired();
        b.Property(x => x.Diferencas).HasMaxLength(4000);
        b.Property(x => x.Motivo).HasMaxLength(500);
        b.HasIndex(x => x.Status);
    }
}

internal sealed class SimulacaoConfig : IEntityTypeConfiguration<Domain.Calculo.Simulacao>
{
    public void Configure(EntityTypeBuilder<Domain.Calculo.Simulacao> b)
    {
        b.ToTable("simulacao", Schemas.Calculo);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Nome).HasMaxLength(120).IsRequired();
        b.Property(x => x.Entrada).HasColumnType("jsonb").IsRequired();
        b.HasIndex(x => new { x.TenantId, x.UsuarioId, x.Tipo });
    }
}

internal sealed class VerificacaoCadeiaConfig : IEntityTypeConfiguration<VerificacaoCadeia>
{
    public void Configure(EntityTypeBuilder<VerificacaoCadeia> b)
    {
        b.ToTable("verificacao_cadeia", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Falhas).HasColumnType("jsonb").IsRequired();
        b.Ignore(x => x.Integra);
        b.HasIndex(x => new { x.TenantId, x.ExecutadaEm });
    }
}

internal sealed class AtestadoConfig : IEntityTypeConfiguration<Atestado>
{
    public void Configure(EntityTypeBuilder<Atestado> b)
    {
        b.ToTable("atestado", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ResultadoIa).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.MedicoNome).HasMaxLength(150);
        b.Property(x => x.Crm).HasMaxLength(20);
        b.Property(x => x.Observacao).HasMaxLength(500);
        b.Property(x => x.ArquivoNome).HasMaxLength(200).IsRequired();
        b.Property(x => x.ArquivoTipo).HasMaxLength(100).IsRequired();
        b.Property(x => x.ArquivoCaminho).HasMaxLength(300).IsRequired();
        b.Property(x => x.ArquivoHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.MotivoDecisao).HasMaxLength(500);
        b.Property(x => x.AnaliseIa).HasColumnType("jsonb");
        b.Property(x => x.ModeloIa).HasMaxLength(60);
        b.Ignore(x => x.Dias);
        b.Ignore(x => x.MinutosComparecimento);
        b.HasIndex(x => new { x.ColaboradorId, x.Inicio });
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasOne<Domain.Core.Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AceiteEspelhoConfig : IEntityTypeConfiguration<AceiteEspelho>
{
    public void Configure(EntityTypeBuilder<AceiteEspelho> b)
    {
        b.ToTable("aceite_espelho", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Situacao).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.HashEspelho).HasMaxLength(64).IsRequired();
        b.Property(x => x.Motivo).HasMaxLength(1000);
        b.Property(x => x.Ip).HasMaxLength(45);
        b.Property(x => x.Origem).HasMaxLength(20).IsRequired();
        b.HasIndex(x => new { x.PeriodoId, x.NumeroFechamento, x.ColaboradorId }).IsUnique();
        b.HasOne<PeriodoApuracao>().WithMany().HasForeignKey(x => x.PeriodoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Domain.Core.Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SelfieMarcacaoConfig : IEntityTypeConfiguration<SelfieMarcacao>
{
    public void Configure(EntityTypeBuilder<SelfieMarcacao> b)
    {
        b.ToTable("selfie_marcacao", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Caminho).HasMaxLength(300).IsRequired();
        b.Property(x => x.Hash).HasMaxLength(64).IsRequired();
        b.Ignore(x => x.Disponivel);
        b.HasIndex(x => x.MarcacaoId).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.CriadaEm }).HasFilter("expurgada_em IS NULL");
        b.HasOne<Marcacao>().WithMany().HasForeignKey(x => x.MarcacaoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AcessoSelfieConfig : IEntityTypeConfiguration<AcessoSelfie>
{
    public void Configure(EntityTypeBuilder<AcessoSelfie> b)
    {
        b.ToTable("acesso_selfie", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Ip).HasMaxLength(45);
        b.HasIndex(x => x.SelfieId);
        b.HasOne<SelfieMarcacao>().WithMany().HasForeignKey(x => x.SelfieId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MovimentoBancoConfig : IEntityTypeConfiguration<MovimentoBanco>
{
    public void Configure(EntityTypeBuilder<MovimentoBanco> b)
    {
        b.ToTable("movimento_banco", Schemas.Ponto);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Descricao).HasMaxLength(300).IsRequired();
        b.Property(x => x.CompetenciaFolha).HasMaxLength(7);
        b.HasIndex(x => new { x.ColaboradorId, x.Data });
        // Uma apuração por pessoa e período (refechar atualiza a mesma linha).
        b.HasIndex(x => new { x.PeriodoId, x.ColaboradorId }).IsUnique().HasFilter("tipo = 'Apuracao'");
        b.HasOne<Domain.Core.Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MarcacaoAfdConfig : IEntityTypeConfiguration<MarcacaoAfd>
{
    public void Configure(EntityTypeBuilder<MarcacaoAfd> b)
    {
        b.ToTable("marcacao_afd", Schemas.Ponto);
        b.HasKey(x => x.MarcacaoId);
        b.Property(x => x.MarcacaoId).ValueGeneratedNever();
        b.Property(x => x.Campos).HasMaxLength(RegistroAfd7.TamanhoSemHash).IsFixedLength().IsRequired();
        b.Property(x => x.Hash).HasMaxLength(64).IsFixedLength().IsRequired();
        b.Ignore(x => x.Linha);
        b.HasIndex(x => new { x.TenantId, x.Nsr }).IsUnique();
        b.HasOne<Marcacao>().WithOne().HasForeignKey<MarcacaoAfd>(x => x.MarcacaoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Domain.Core.Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
