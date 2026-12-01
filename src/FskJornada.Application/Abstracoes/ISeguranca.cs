using FskJornada.Domain.Core;

namespace FskJornada.Application.Abstracoes;

public interface IHasherSenha
{
    string Gerar(string senha);
    bool Verificar(string hash, string senha);
}

public sealed record TokenAcesso(string Token, DateTimeOffset ExpiraEm);

public interface IEmissorTokens
{
    TimeSpan ValidadeRefresh { get; }
    TokenAcesso EmitirAcesso(Usuario usuario, Guid tenantId, IReadOnlyCollection<Perfil> perfis, Guid? colaboradorId);

    /// <summary>Token opaco de 256 bits; só o hash vai para o banco.</summary>
    string NovoRefresh();
    string Hash(string refreshToken);
}

/// <summary>Falha de autenticação/autorização com código estável para o portal.</summary>
public sealed class AcessoNegadoException(string mensagem, string codigo, int status = 401) : Exception(mensagem)
{
    public string Codigo { get; } = codigo;
    public int Status { get; } = status;
}

public static class PoliticaSenha
{
    public static void Validar(string? senha)
    {
        if (senha is null || senha.Length < 8 || !senha.Any(char.IsLetter) || !senha.Any(char.IsDigit))
            throw new Domain.Comum.DomainException(
                "A senha precisa de ao menos 8 caracteres, com letras e números.", "senha_fraca");
    }
}
