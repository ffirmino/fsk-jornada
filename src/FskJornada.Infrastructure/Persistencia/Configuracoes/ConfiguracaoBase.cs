using FskJornada.Domain.Comum;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FskJornada.Infrastructure.Persistencia.Configuracoes;

internal static class Schemas
{
    public const string Core = "core";
    public const string Ponto = "ponto";
    public const string Timesheet = "timesheet";
    public const string Calculo = "calculo";
    public const string Auditoria = "auditoria";
}

internal static class ConfiguracaoBase
{
    public static void Entidade<T>(EntityTypeBuilder<T> b) where T : Entidade
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.CriadoEm).IsRequired();
        // Concorrência otimista: o Npgsql mapeia um uint RowVersion para a coluna de sistema xmin.
        b.Property<uint>("Versao").IsRowVersion();
    }

    public static void EntidadeDoTenant<T>(EntityTypeBuilder<T> b) where T : EntidadeDoTenant
    {
        Entidade(b);
        b.Property(x => x.TenantId).IsRequired();
        b.HasIndex(x => x.TenantId);
        b.HasOne<Domain.Core.Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
