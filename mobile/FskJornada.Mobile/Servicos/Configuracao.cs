namespace FskJornada.Mobile.Servicos;

/// <summary>
/// Endereço da API, guardado nas Preferences do aparelho (chave-valor simples, não secreto).
/// Em Debug o padrão é a API local: no emulador, 10.0.2.2 é o "localhost" do seu PC.
/// </summary>
public sealed class Configuracao
{
    private const string ChaveApi = "endereco_api";

#if DEBUG
    public const string EnderecoPadrao = "http://10.0.2.2:5180";
#else
    public const string EnderecoPadrao = "https://fsk-jornada-qrq4.onrender.com";
#endif

    public string EnderecoApi
    {
        get => Preferences.Default.Get(ChaveApi, EnderecoPadrao);
        set => Preferences.Default.Set(ChaveApi, Normalizar(value));
    }

    public static string Normalizar(string endereco)
    {
        var e = (endereco ?? "").Trim().TrimEnd('/');
        if (e.Length > 0 && !e.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !e.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            e = "https://" + e;
        return e;
    }

    public static string Versao => $"{AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})";
}
