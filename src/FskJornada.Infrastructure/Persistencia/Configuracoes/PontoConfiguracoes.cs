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
