namespace FskJornada.Mobile.Servicos;

/// <summary>
/// Tokens no SecureStorage (no Android: Keystore + EncryptedSharedPreferences). O access token também fica
/// em memória para não ler o armazenamento a cada chamada. O token do dispositivo é por usuário: se outra
/// pessoa entrar neste celular, ela registra o próprio.
/// </summary>
public sealed class Cofre
{
    private const string ChaveAccess = "access_token", ChaveRefresh = "refresh_token", ChaveUsuario = "usuario_id";
    private string? _access;

    public async Task<string?> AccessAsync() => _access ??= await Ler(ChaveAccess);
    public Task<string?> RefreshAsync() => Ler(ChaveRefresh);

    public async Task GuardarSessaoAsync(string access, string refresh)
    {
        _access = access;
        await SecureStorage.Default.SetAsync(ChaveAccess, access);
        await SecureStorage.Default.SetAsync(ChaveRefresh, refresh);
    }

    public async Task<Guid?> UsuarioAsync() => Guid.TryParse(await Ler(ChaveUsuario), out var g) ? g : null;
    public Task GuardarUsuarioAsync(Guid usuarioId) => SecureStorage.Default.SetAsync(ChaveUsuario, usuarioId.ToString());

    public Task<string?> DispositivoAsync(Guid usuarioId) => Ler("dispositivo_" + usuarioId.ToString("N"));
    public Task GuardarDispositivoAsync(Guid usuarioId, string token) => SecureStorage.Default.SetAsync("dispositivo_" + usuarioId.ToString("N"), token);
    public void EsquecerDispositivo(Guid usuarioId) => SecureStorage.Default.Remove("dispositivo_" + usuarioId.ToString("N"));

    /// <summary>Sai da conta: apaga a sessão, mas mantém o token do dispositivo (o celular continua autorizado).</summary>
    public void LimparSessao()
    {
        _access = null;
        SecureStorage.Default.Remove(ChaveAccess);
        SecureStorage.Default.Remove(ChaveRefresh);
        SecureStorage.Default.Remove(ChaveUsuario);
    }

    private static async Task<string?> Ler(string chave)
    {
        try { return await SecureStorage.Default.GetAsync(chave); }
        catch { return null; } // Keystore corrompido (ex.: app restaurado em outro aparelho): trata como sem sessão.
    }
}
