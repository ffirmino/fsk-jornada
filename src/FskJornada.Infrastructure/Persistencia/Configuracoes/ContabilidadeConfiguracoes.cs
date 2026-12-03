using FskJornada.Domain.Contabilidade;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FskJornada.Infrastructure.Persistencia.Configuracoes;

internal sealed class ConfiguracaoContabilidadeConfig : IEntityTypeConfiguration<ConfiguracaoContabilidade>
{
    public void Configure(EntityTypeBuilder<ConfiguracaoContabilidade> b)
    {
        b.ToTable("contabilidade_config", Schemas.Core);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("ux_contabilidade_config_tenant");
        b.Property(x => x.Escritorio).HasMaxLength(150).IsRequired();
        b.Property(x => x.Emails).HasMaxLength(1300).IsRequired();
        b.Property(x => x.Sistema).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.FormatoHoras).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CodigoEmpresa).HasMaxLength(20);
        b.Property(x => x.Rubricas).HasColumnType("jsonb").IsRequired();
        b.Ignore(x => x.ListaEmails);
        b.Ignore(x => x.MapaRubricas);
    }
}

internal sealed class EnvioContabilidadeConfig : IEntityTypeConfiguration<EnvioContabilidade>
{
    public void Configure(EntityTypeBuilder<EnvioContabilidade> b)
    {
        b.ToTable("envio_contabilidade", Schemas.Core);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Competencia).HasMaxLength(7).IsRequired();
        b.Property(x => x.Empresa).HasMaxLength(200).IsRequired();
        b.Property(x => x.Escritorio).HasMaxLength(150).IsRequired();
        b.Property(x => x.Destinatarios).HasMaxLength(1300).IsRequired();
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Erro).HasMaxLength(500);
        b.Property(x => x.ArquivoCaminho).HasMaxLength(300);
        b.Property(x => x.ArquivoHash).HasMaxLength(64);
        b.Property(x => x.Conteudo).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.ConfirmadoPor).HasMaxLength(120);
        b.HasIndex(x => new { x.TenantId, x.Competencia });
    }
}

internal sealed class DownloadPacoteConfig : IEntityTypeConfiguration<DownloadPacote>
{
    public void Configure(EntityTypeBuilder<DownloadPacote> b)
    {
        b.ToTable("download_pacote", Schemas.Core);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Ip).HasMaxLength(64);
        b.Property(x => x.UserAgent).HasMaxLength(300);
        b.HasIndex(x => x.EnvioId);
        b.HasOne<EnvioContabilidade>().WithMany().HasForeignKey(x => x.EnvioId).OnDelete(DeleteBehavior.Cascade);
    }
}
