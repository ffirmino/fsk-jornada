using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Core;

/// <summary>Login global (um e-mail). O acesso a cada empresa vem de <see cref="UsuarioTenant"/>.</summary>
public class Usuario : Entidade
{
    private Usuario() { }

    public Usuario(string nome, string email)
    {
        Nome = Garantir.Texto(nome, "Nome");
        Email = NormalizarEmail(email);
    }

    public string Nome { get; private set; } = null!;
    public string Email { get; private set; } = null!;

    [NaoAuditar]
    public string? SenhaHash { get; private set; }

    public bool EhSuperAdmin { get; private set; }
    public bool Ativo { get; private set; } = true;
    public DateTimeOffset? UltimoLoginEm { get; private set; }
    public DateTimeOffset? BloqueadoAte { get; private set; }
    public int TentativasFalhas { get; private set; }

    /// <summary>Tema escolhido pelo próprio usuário (ex.: "floresta", "escuro").</summary>
    public string? TemaPreferido { get; private set; }

    public const int MaxTentativas = 5;
    public static readonly TimeSpan TempoBloqueio = TimeSpan.FromMinutes(15);

    public void DefinirSenhaHash(string hash) => SenhaHash = Garantir.Texto(hash, "Hash de senha", 500);

    /// <summary>Senha nova pelo link de redefinição: também libera um bloqueio por tentativas.</summary>
    public void RedefinirSenha(string hash)
    {
        DefinirSenhaHash(hash);
        TentativasFalhas = 0;
        BloqueadoAte = null;
    }

    public bool EstaBloqueado(DateTimeOffset agora) => BloqueadoAte is { } ate && ate > agora;

    /// <summary>Conta a falha; na 5ª seguida bloqueia por 15 minutos.</summary>
    public void RegistrarFalhaLogin(DateTimeOffset agora)
    {
        TentativasFalhas++;
        if (TentativasFalhas >= MaxTentativas)
        {
            BloqueadoAte = agora.Add(TempoBloqueio);
            TentativasFalhas = 0;
        }
    }

    public void RegistrarLogin(DateTimeOffset agora)
    {
        UltimoLoginEm = agora;
        TentativasFalhas = 0;
        BloqueadoAte = null;
    }

    public void Renomear(string nome) => Nome = Garantir.Texto(nome, "Nome");
    public void DefinirTemaPreferido(string? tema) => TemaPreferido = string.IsNullOrWhiteSpace(tema) ? null : tema.Trim();
    public void TornarSuperAdmin() => EhSuperAdmin = true;

    public static string NormalizarEmail(string? email)
    {
        var e = Garantir.Texto(email, "E-mail", 254).ToLowerInvariant();
        if (!e.Contains('@') || e.StartsWith('@') || e.EndsWith('@'))
            throw new DomainException("E-mail inválido.", "email_invalido");
        return e;
    }
}

/// <summary>Vínculo do usuário com uma empresa: perfis e colaborador correspondente.</summary>
public class UsuarioTenant
{
    private UsuarioTenant() { }

    public UsuarioTenant(Guid usuarioId, Guid tenantId, IEnumerable<Perfil> perfis, Guid? colaboradorId = null)
    {
        UsuarioId = usuarioId;
        TenantId = tenantId;
        DefinirPerfis(perfis);
        ColaboradorId = colaboradorId;
    }

    public Guid UsuarioId { get; private set; }
    public Guid TenantId { get; private set; }
    public List<Perfil> Perfis { get; private set; } = [];
    public Guid? ColaboradorId { get; private set; }
    public bool Ativo { get; private set; } = true;

    public void Desativar() => Ativo = false;
    public void Reativar() => Ativo = true;
    public void VincularColaborador(Guid? colaboradorId) => ColaboradorId = colaboradorId;

    public void DefinirPerfis(IEnumerable<Perfil> perfis)
    {
        var lista = perfis.Distinct().Order().ToList();
        if (lista.Count == 0) throw new DomainException("Informe ao menos um perfil.", "perfil_obrigatorio");
        Perfis = lista;
    }
}
