using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Core;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Autenticacao;

public sealed record Login(string Email, string Senha, Guid? TenantId = null);

public sealed record EmpresaDisponivel(Guid Id, string Nome);

public sealed record SessaoEmitida(
    string AccessToken, DateTimeOffset AccessExpiraEm,
    string RefreshToken, DateTimeOffset RefreshExpiraEm,
    Guid TenantId, IReadOnlyList<EmpresaDisponivel> Empresas);

public sealed record TemaDto(string? Primaria, string? Destaque);

public sealed record Eu(
    Guid UsuarioId, string Nome, string Email, Guid? ColaboradorId,
    EmpresaDisponivel EmpresaAtiva, TemaDto TemaEmpresa, string? TemaPreferido,
    IReadOnlyList<Perfil> Perfis, IReadOnlyList<string> Permissoes,
    IReadOnlyList<EmpresaDisponivel> Empresas);

public sealed class AutenticacaoCasosDeUso(
    IJornadaDbContext db, IContextoSessao sessao, IHasherSenha hasher, IEmissorTokens tokens, IRelogio relogio)
{
    private static readonly AcessoNegadoException CredenciaisInvalidas =
        new("E-mail ou senha inválidos.", "credenciais_invalidas");

    private static AcessoNegadoException RefreshInvalido() =>
        new("Sessão expirada. Entre novamente.", "sessao_expirada");

    public async Task<SessaoEmitida> LoginAsync(Login cmd, CancellationToken ct)
    {
        var agora = relogio.Agora;
        var email = (cmd.Email ?? string.Empty).Trim().ToLowerInvariant();
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Email == email, ct);

        if (usuario?.SenhaHash is null || !usuario.Ativo)
        {
            hasher.Gerar(cmd.Senha ?? string.Empty); // gasta o mesmo tempo de um login real: não revela se o e-mail existe
            throw CredenciaisInvalidas;
        }

        sessao.Assumir(usuario.Id, null);
        if (usuario.EstaBloqueado(agora))
            throw new AcessoNegadoException("Conta bloqueada por excesso de tentativas. Tente em 15 minutos.", "conta_bloqueada", 423);

        if (!hasher.Verificar(usuario.SenhaHash, cmd.Senha ?? string.Empty))
        {
            // UPDATE atômico no banco: tentativas simultâneas somam certo e não conflitam entre si.
            var limite = Usuario.MaxTentativas;
            var bloqueio = agora.Add(Usuario.TempoBloqueio);
            await db.Usuarios.Where(u => u.Id == usuario.Id).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.BloqueadoAte, u => u.TentativasFalhas + 1 >= limite ? bloqueio : u.BloqueadoAte)
                .SetProperty(u => u.TentativasFalhas, u => u.TentativasFalhas + 1 >= limite ? 0 : u.TentativasFalhas + 1), ct);
            throw CredenciaisInvalidas;
        }

        var empresas = await EmpresasDoUsuarioAsync(usuario.Id, ct);
        if (empresas.Count == 0)
            throw new AcessoNegadoException("Seu usuário não está ativo em nenhuma empresa.", "sem_empresa", 403);

        var tenantId = cmd.TenantId is { } pedido && empresas.Any(e => e.Id == pedido) ? pedido : empresas[0].Id;
        // Logins simultâneos do mesmo usuário (dois aparelhos) não podem conflitar na concorrência otimista.
        await db.Usuarios.Where(u => u.Id == usuario.Id).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.UltimoLoginEm, agora)
            .SetProperty(u => u.TentativasFalhas, 0)
            .SetProperty(u => u.BloqueadoAte, (DateTimeOffset?)null), ct);
        return await EmitirSessaoAsync(usuario, tenantId, empresas, Guid.CreateVersion7(), ct);
    }

    public async Task<SessaoEmitida> RenovarAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) throw RefreshInvalido();
        var agora = relogio.Agora;
        var hash = tokens.Hash(refreshToken);
        var atual = await db.RefreshTokens.FirstOrDefaultAsync(r => r.TokenHash == hash, ct) ?? throw RefreshInvalido();

        if (!atual.Ativo(agora))
        {
            // Token já trocado ou revogado sendo reapresentado: possível roubo. Derruba a sessão inteira.
            if (atual.UsadoEm is not null || atual.RevogadoEm is not null)
            {
                await RevogarFamiliaAsync(atual.FamiliaId, agora, ct);
                await db.SaveChangesAsync(ct);
            }
            throw RefreshInvalido();
        }

        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == atual.UsuarioId, ct);
        sessao.Assumir(atual.UsuarioId, null);
        var empresas = await EmpresasDoUsuarioAsync(atual.UsuarioId, ct);
        if (usuario is not { Ativo: true } || usuario.EstaBloqueado(agora) || empresas.All(e => e.Id != atual.TenantId))
        {
            atual.Revogar(agora);
            await db.SaveChangesAsync(ct);
            throw RefreshInvalido();
        }

        atual.MarcarUsado(agora);
        return await EmitirSessaoAsync(usuario, atual.TenantId, empresas, atual.FamiliaId, ct);
    }

    public async Task SairAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;
        var hash = tokens.Hash(refreshToken);
        var atual = await db.RefreshTokens.FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
        if (atual is null) return;
        await RevogarFamiliaAsync(atual.FamiliaId, relogio.Agora, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SessaoEmitida> TrocarEmpresaAsync(Guid tenantId, string? refreshAtual, CancellationToken ct)
    {
        var usuarioId = sessao.UsuarioId ?? throw new AcessoNegadoException("Não autenticado.", "nao_autenticado");
        var usuario = await db.Usuarios.FirstAsync(u => u.Id == usuarioId, ct);
        var empresas = await EmpresasDoUsuarioAsync(usuarioId, ct);
        if (empresas.All(e => e.Id != tenantId))
            throw new AcessoNegadoException("Você não tem acesso a essa empresa.", "empresa_sem_acesso", 403);

        await SairAsync(refreshAtual, ct);
        return await EmitirSessaoAsync(usuario, tenantId, empresas, Guid.CreateVersion7(), ct);
    }

    public async Task<Eu> EuAsync(CancellationToken ct)
    {
        var usuarioId = sessao.UsuarioId ?? throw new AcessoNegadoException("Não autenticado.", "nao_autenticado");
        var tenantId = sessao.TenantId ?? throw new AcessoNegadoException("Não autenticado.", "nao_autenticado");

        var usuario = await db.Usuarios.AsNoTracking().FirstAsync(u => u.Id == usuarioId, ct);
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId, ct);
        var vinculo = await db.UsuariosTenants.AsNoTracking()
            .FirstOrDefaultAsync(v => v.UsuarioId == usuarioId && v.TenantId == tenantId && v.Ativo, ct)
            ?? throw new AcessoNegadoException("Seu acesso a esta empresa foi removido.", "empresa_sem_acesso", 403);

        return new Eu(usuario.Id, usuario.Nome, usuario.Email, vinculo.ColaboradorId,
            new EmpresaDisponivel(tenant.Id, tenant.NomeExibicao),
            new TemaDto(tenant.TemaPrimaria, tenant.TemaDestaque), usuario.TemaPreferido,
            vinculo.Perfis, Permissoes.De(vinculo.Perfis, usuario.EhSuperAdmin).Order().ToList(),
            await EmpresasDoUsuarioAsync(usuarioId, ct));
    }

    public async Task DefinirTemaPreferidoAsync(string? tema, CancellationToken ct)
    {
        var usuarioId = sessao.UsuarioId ?? throw new AcessoNegadoException("Não autenticado.", "nao_autenticado");
        var usuario = await db.Usuarios.FirstAsync(u => u.Id == usuarioId, ct);
        usuario.DefinirTemaPreferido(tema);
        await db.SaveChangesAsync(ct);
    }

    private async Task<SessaoEmitida> EmitirSessaoAsync(
        Usuario usuario, Guid tenantId, IReadOnlyList<EmpresaDisponivel> empresas, Guid familiaId, CancellationToken ct)
    {
        sessao.Assumir(usuario.Id, tenantId);
        var vinculo = await db.UsuariosTenants.AsNoTracking()
            .FirstAsync(v => v.UsuarioId == usuario.Id && v.TenantId == tenantId, ct);

        var agora = relogio.Agora;
        var acesso = tokens.EmitirAcesso(usuario, tenantId, vinculo.Perfis, vinculo.ColaboradorId);
        var refresh = tokens.NovoRefresh();
        var expira = agora.Add(tokens.ValidadeRefresh);
        db.RefreshTokens.Add(new RefreshToken(usuario.Id, tenantId, tokens.Hash(refresh), familiaId,
            agora, expira, sessao.Ip, sessao.UserAgent));
        await db.SaveChangesAsync(ct);

        return new SessaoEmitida(acesso.Token, acesso.ExpiraEm, refresh, expira, tenantId, empresas);
    }

    private async Task<List<EmpresaDisponivel>> EmpresasDoUsuarioAsync(Guid usuarioId, CancellationToken ct) =>
        await (from v in db.UsuariosTenants
               join t in db.Tenants on v.TenantId equals t.Id
               where v.UsuarioId == usuarioId && v.Ativo && t.Ativo
               orderby t.NomeFantasia ?? t.RazaoSocial
               select new EmpresaDisponivel(t.Id, t.NomeFantasia ?? t.RazaoSocial)).ToListAsync(ct);

    private async Task RevogarFamiliaAsync(Guid familiaId, DateTimeOffset agora, CancellationToken ct)
    {
        var ativos = await db.RefreshTokens.Where(r => r.FamiliaId == familiaId && r.RevogadoEm == null).ToListAsync(ct);
        ativos.ForEach(r => r.Revogar(agora));
    }
}
