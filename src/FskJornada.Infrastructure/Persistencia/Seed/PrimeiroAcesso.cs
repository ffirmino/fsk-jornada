using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using FskJornada.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore;
using FskJornada.Infrastructure.Persistencia.Interceptores;
using Microsoft.Extensions.Configuration;

namespace FskJornada.Infrastructure.Persistencia.Seed;

/// <summary>
/// Produção: com o banco vazio e a seção "PrimeiroAcesso" configurada, cria a primeira empresa e o usuário
/// administrador (Admin + RH + administrador do sistema). Depois disso não faz mais nada; pode remover as variáveis.
/// </summary>
public static class PrimeiroAcesso
{
    public static async Task CriarSeVazioAsync(string connDono, IConfiguration config, CancellationToken ct = default)
    {
        var s = config.GetSection("PrimeiroAcesso");
        var empresa = s["Empresa"];
        var cnpj = s["Cnpj"];
        var nome = s["AdminNome"];
        var email = s["AdminEmail"];
        var senha = s["AdminSenha"];
        if (string.IsNullOrWhiteSpace(empresa) || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(senha)) return;

        PoliticaSenha.Validar(senha);
        var tenant = new Tenant(empresa, cnpj ?? throw new InvalidOperationException("PrimeiroAcesso:Cnpj não configurado."));
        var contexto = new ContextoDaEmpresa(tenant.Id);
        var options = new DbContextOptionsBuilder<JornadaDbContext>();
        DependencyInjection.Configurar(options, connDono);
        options.AddInterceptors(new ContextoSessaoInterceptor(contexto), new AuditoriaInterceptor(contexto, new RelogioSistema()));
        await using var db = new JornadaDbContext(options.Options, contexto);
        if (await db.Tenants.IgnoreQueryFilters().AnyAsync(ct)) return;

        var usuario = new Usuario(nome ?? "Administrador", email);
        usuario.DefinirSenhaHash(new HasherSenha().Gerar(senha));
        usuario.TornarSuperAdmin();
        db.Tenants.Add(tenant);
        db.Usuarios.Add(usuario);
        db.UsuariosTenants.Add(new UsuarioTenant(usuario.Id, tenant.Id, [Perfil.Admin, Perfil.RH]));
        db.Jornadas.Add(Jornada.Comercial());
        db.MotivosAjuste.AddRange(MotivoAjuste.Padrao());
        await db.SaveChangesAsync(ct);
    }

    private sealed class ContextoDaEmpresa(Guid tenantId) : IContextoExecucao
    {
        public Guid? TenantId => tenantId;
        public Guid? UsuarioId => null;
        public string? Ip => null;
        public string? UserAgent => "primeiro-acesso";
        public string? CorrelationId => null;
    }
}
