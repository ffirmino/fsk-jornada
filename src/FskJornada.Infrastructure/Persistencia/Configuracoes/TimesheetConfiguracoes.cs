using FskJornada.Domain.Core;
using FskJornada.Domain.Timesheet;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FskJornada.Infrastructure.Persistencia.Configuracoes;

internal sealed class ClienteConfig : IEntityTypeConfiguration<Cliente>
{
    public void Configure(EntityTypeBuilder<Cliente> b)
    {
        b.ToTable("cliente", Schemas.Timesheet);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Nome).HasMaxLength(120).IsRequired();
        b.Property(x => x.Documento).HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.Nome }).IsUnique();
    }
}

internal sealed class ProjetoConfig : IEntityTypeConfiguration<Projeto>
{
    public void Configure(EntityTypeBuilder<Projeto> b)
    {
        b.ToTable("projeto", Schemas.Timesheet);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Nome).HasMaxLength(120).IsRequired();
        b.Property(x => x.Codigo).HasMaxLength(30);
        b.HasIndex(x => new { x.ClienteId, x.Nome }).IsUnique();
        b.HasOne<Cliente>().WithMany().HasForeignKey(x => x.ClienteId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LancamentoHorasConfig : IEntityTypeConfiguration<LancamentoHoras>
{
    public void Configure(EntityTypeBuilder<LancamentoHoras> b)
    {
        b.ToTable("lancamento_horas", Schemas.Timesheet, t =>
            t.HasCheckConstraint("ck_lancamento_minutos", "minutos BETWEEN 1 AND 1440"));
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Narrativa).HasMaxLength(2000).IsRequired();
        b.HasIndex(x => new { x.ColaboradorId, x.Data });
        b.HasIndex(x => new { x.TenantId, x.ProjetoId, x.Data });
        b.HasOne<Projeto>().WithMany().HasForeignKey(x => x.ProjetoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
    }
}
