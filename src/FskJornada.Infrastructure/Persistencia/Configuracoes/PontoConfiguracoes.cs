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
