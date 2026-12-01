using FskJornada.Domain.Auditoria;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FskJornada.Infrastructure.Persistencia.Configuracoes;

internal sealed class AuditLogConfig : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("audit_log", Schemas.Auditoria);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).UseIdentityAlwaysColumn();
        b.Property(x => x.Acao).HasMaxLength(20).IsRequired();
        b.Property(x => x.Entidade).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntidadeId).HasMaxLength(100).IsRequired();
        b.Property(x => x.Antes).HasColumnType("jsonb");
        b.Property(x => x.Depois).HasColumnType("jsonb");
        b.Property(x => x.Ip).HasMaxLength(45);
        b.Property(x => x.UserAgent).HasMaxLength(500);
        b.Property(x => x.CorrelationId).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.Entidade, x.EntidadeId });
        b.HasIndex(x => x.CriadoEm);
    }
}
