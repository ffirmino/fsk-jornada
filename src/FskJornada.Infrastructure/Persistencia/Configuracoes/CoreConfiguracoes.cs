using FskJornada.Domain.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FskJornada.Infrastructure.Persistencia.Configuracoes;

internal sealed class TenantConfig : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("tenant", Schemas.Core);
        ConfiguracaoBase.Entidade(b);
        b.Property(x => x.RazaoSocial).HasMaxLength(200).IsRequired();
        b.Property(x => x.NomeFantasia).HasMaxLength(200);
        b.Property(x => x.Cnpj).HasMaxLength(14).IsRequired();
        b.HasIndex(x => x.Cnpj).IsUnique();
        b.Property(x => x.FusoHorario).HasMaxLength(64).IsRequired();
        b.Property(x => x.RegimeTributario).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.SelfieModo).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.TemaPrimaria).HasMaxLength(7);
        b.Property(x => x.TemaDestaque).HasMaxLength(7);
    }
}

internal sealed class UsuarioConfig : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> b)
    {
        b.ToTable("usuario", Schemas.Core);
        ConfiguracaoBase.Entidade(b);
        b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
        b.Property(x => x.Email).HasMaxLength(254).IsRequired();
        b.HasIndex(x => x.Email).IsUnique();
        b.Property(x => x.SenhaHash).HasMaxLength(500);
        b.Property(x => x.TemaPreferido).HasMaxLength(40);
    }
}

internal sealed class UsuarioTenantConfig : IEntityTypeConfiguration<UsuarioTenant>
{
    public void Configure(EntityTypeBuilder<UsuarioTenant> b)
    {
        b.ToTable("usuario_tenant", Schemas.Core);
        b.HasKey(x => new { x.UsuarioId, x.TenantId });
        b.PrimitiveCollection(x => x.Perfis).ElementType().HasConversion<string>();
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.TenantId);
    }
}

internal sealed class EstabelecimentoConfig : IEntityTypeConfiguration<Estabelecimento>
{
    public void Configure(EntityTypeBuilder<Estabelecimento> b)
    {
        b.ToTable("estabelecimento", Schemas.Core);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
        b.Property(x => x.TipoDocumento).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Documento).HasMaxLength(14).IsRequired();
        b.Property(x => x.Endereco).HasMaxLength(300);
        b.Property(x => x.Latitude).HasPrecision(9, 6);
        b.Property(x => x.Longitude).HasPrecision(9, 6);
    }
}

internal sealed class EquipeConfig : IEntityTypeConfiguration<Equipe>
{
    public void Configure(EntityTypeBuilder<Equipe> b)
    {
        b.ToTable("equipe", Schemas.Core);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Nome).HasMaxLength(120).IsRequired();
        b.HasOne<Equipe>().WithMany().HasForeignKey(x => x.EquipePaiId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.GestorColaboradorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ColaboradorConfig : IEntityTypeConfiguration<Colaborador>
{
    public void Configure(EntityTypeBuilder<Colaborador> b)
    {
        b.ToTable("colaborador", Schemas.Core);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
        b.Property(x => x.Cpf).HasMaxLength(11).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Cpf }).IsUnique();
        b.Property(x => x.Matricula).HasMaxLength(30);
        b.Property(x => x.Cargo).HasMaxLength(120);
        b.Property(x => x.TipoVinculo).HasConversion<string>().HasMaxLength(20);
        b.HasOne<Estabelecimento>().WithMany().HasForeignKey(x => x.EstabelecimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Equipe>().WithMany().HasForeignKey(x => x.EquipeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Domain.Ponto.Jornada>().WithMany().HasForeignKey(x => x.JornadaId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ConviteConfig : IEntityTypeConfiguration<Convite>
{
    public void Configure(EntityTypeBuilder<Convite> b)
    {
        b.ToTable("convite", Schemas.Core);
        ConfiguracaoBase.EntidadeDoTenant(b);
        b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
        b.Property(x => x.Email).HasMaxLength(254).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Email });
        b.PrimitiveCollection(x => x.Perfis).ElementType().HasConversion<string>();
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RedefinicaoSenhaConfig : IEntityTypeConfiguration<RedefinicaoSenha>
{
    public void Configure(EntityTypeBuilder<RedefinicaoSenha> b)
    {
        b.ToTable("redefinicao_senha", Schemas.Core);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => new { x.UsuarioId, x.CriadoEm });
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RefreshTokenConfig : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("refresh_token", Schemas.Core);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.FamiliaId);
        b.HasIndex(x => x.ExpiraEm);
        b.Property(x => x.Ip).HasMaxLength(45);
        b.Property(x => x.UserAgent).HasMaxLength(500);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Assinatura da empresa na plataforma: dado da FSK, sem RLS (o painel vê todas; a empresa só a própria, pelo código).</summary>
internal sealed class AssinaturaConfig : IEntityTypeConfiguration<Assinatura>
{
    public void Configure(EntityTypeBuilder<Assinatura> b)
    {
        b.ToTable("assinatura", Schemas.Core);
        ConfiguracaoBase.Entidade(b);
        b.HasIndex(x => x.TenantId).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Plano).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Situacao).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Motivo).HasMaxLength(300);
        b.Property(x => x.PrecoColaborador).HasPrecision(14, 2);
        b.Property(x => x.ValorMinimo).HasPrecision(14, 2);
    }
}

internal sealed class EventoAssinaturaConfig : IEntityTypeConfiguration<EventoAssinatura>
{
    public void Configure(EntityTypeBuilder<EventoAssinatura> b)
    {
        b.ToTable("assinatura_evento", Schemas.Core);
        ConfiguracaoBase.Entidade(b);
        b.HasIndex(x => new { x.TenantId, x.Em });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Tipo).HasMaxLength(40).IsRequired();
        b.Property(x => x.Descricao).HasMaxLength(500).IsRequired();
    }
}
