using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Core;
using FskJornada.Infrastructure.Persistencia.Interceptores;
using FskJornada.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Infrastructure.Persistencia.Seed;

/// <summary>Cria uma empresa de demonstração com usuários de cada perfil, só em Development e só
/// se o banco estiver sem empresas. Roda com o usuário dono (fsk_owner).</summary>
public static class DadosDemo
{
    public const string Senha = "Fsk@2026";

    public static async Task CriarSeVazioAsync(string connDono, CancellationToken ct = default)
    {
        var tenant = new Tenant("FSK Demo Serviços Ltda", "11222333000181", "FSK Demo");
        var contexto = new ContextoFixo(tenant.Id);
        var options = new DbContextOptionsBuilder<JornadaDbContext>();
        DependencyInjection.Configurar(options, connDono);
        options.AddInterceptors(new ContextoSessaoInterceptor(contexto), new AuditoriaInterceptor(contexto, new RelogioSistema()));

        await using var db = new JornadaDbContext(options.Options, contexto);
        if (await db.Tenants.IgnoreQueryFilters().AnyAsync(ct)) return;

        tenant.DefinirTema("#1f4d45", "#d4a62a");
        db.Tenants.Add(tenant);

        var matriz = new Estabelecimento("Matriz São Paulo", TipoDocumentoEstabelecimento.Cnpj, "11222333000181");
        matriz.DefinirEndereco("Av. Paulista, 1000 - São Paulo/SP");
        matriz.DefinirCerca(-23.564224m, -46.652857m, 200);
        db.Estabelecimentos.Add(matriz);

        var diretoria = new Equipe("Diretoria");
        var desenvolvimento = new Equipe("Desenvolvimento", diretoria.Id);
        var suporte = new Equipe("Suporte", diretoria.Id);
        db.Equipes.AddRange(diretoria, desenvolvimento, suporte);

        var hasher = new HasherSenha();
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        (string Nome, string Cpf, string Email, Perfil[] Perfis, Equipe Equipe, string Cargo)[] pessoas =
        [
            ("Ana Admin", "52998224725", "admin@fsk.local", [Perfil.Admin, Perfil.RH], diretoria, "Diretora"),
            ("Rita RH", "11144477735", "rh@fsk.local", [Perfil.RH], diretoria, "Analista de RH"),
            ("Carlos Coordenador", "39053344705", "coordenador@fsk.local", [Perfil.Coordenador], desenvolvimento, "Tech Lead"),
            ("Otávio Operador", "15350946056", "operador@fsk.local", [Perfil.Operador], desenvolvimento, "Desenvolvedor .NET"),
        ];

        Colaborador? gestorDev = null;
        foreach (var p in pessoas)
        {
            var colaborador = new Colaborador(p.Nome, p.Cpf, matriz.Id, TipoVinculo.CLT, hoje.AddYears(-1));
            colaborador.Atualizar(p.Nome, null, p.Cargo, matriz.Id, TipoVinculo.CLT, hoje.AddYears(-1));
            colaborador.AlocarEquipe(p.Equipe.Id);
            var usuario = new Usuario(p.Nome, p.Email);
            usuario.DefinirSenhaHash(hasher.Gerar(Senha));
            colaborador.VincularUsuario(usuario.Id);
            db.Colaboradores.Add(colaborador);
            db.Usuarios.Add(usuario);
            db.UsuariosTenants.Add(new UsuarioTenant(usuario.Id, tenant.Id, p.Perfis, colaborador.Id));
            if (p.Perfis.Contains(Perfil.Coordenador)) gestorDev = colaborador;
        }
        await db.SaveChangesAsync(ct);

        // Gestor em segundo passo: equipe → colaborador → equipe seria um ciclo no mesmo INSERT.
        desenvolvimento.DefinirGestor(gestorDev?.Id);
        await db.SaveChangesAsync(ct);
    }

    private sealed class ContextoFixo(Guid tenantId) : IContextoExecucao
    {
        public Guid? TenantId => tenantId;
        public Guid? UsuarioId => null;
        public string? Ip => null;
        public string? UserAgent => "seed";
        public string? CorrelationId => "dados-demo";
    }
}
