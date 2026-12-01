using FskJornada.Application.Abstracoes;
using Microsoft.AspNetCore.Identity;

namespace FskJornada.Infrastructure.Seguranca;

/// <summary>PBKDF2-HMAC-SHA512 com 100 mil iterações (formato v3 do ASP.NET Core Identity).
/// Hashes antigos com parâmetros mais fracos continuam válidos.</summary>
public sealed class HasherSenha : IHasherSenha
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object Usuario = new();

    public string Gerar(string senha) => Hasher.HashPassword(Usuario, senha);

    public bool Verificar(string hash, string senha)
    {
        try
        {
            return Hasher.VerifyHashedPassword(Usuario, hash, senha) != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
