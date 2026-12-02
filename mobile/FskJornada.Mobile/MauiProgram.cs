using FskJornada.Mobile.Paginas;
using FskJornada.Mobile.Servicos;
using FskJornada.Mobile.ViewModels;
using Microsoft.Extensions.Logging;

namespace FskJornada.Mobile;

/// <summary>
/// Monta o app: fontes e a injeção de dependência (o mesmo IServiceCollection da API).
/// Serviços com estado (sessão, fila) são Singleton; telas e ViewModels são Transient e recebem
/// as dependências pelo construtor, inclusive quando o Shell cria a página.
/// </summary>
public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fontes =>
            {
                fontes.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fontes.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        var s = builder.Services;
        s.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
        s.AddSingleton<Configuracao>();
        s.AddSingleton<Cofre>();
        s.AddSingleton<ApiCliente>();
        s.AddSingleton<Sessao>();
        s.AddSingleton<FilaOffline>();
        s.AddSingleton<Sincronizador>();
        s.AddSingleton<Localizacao>();
#if ANDROID
        s.AddSingleton<IBiometria, BiometriaAndroid>();
#endif

        s.AddSingleton<AppShell>();
        s.AddTransient<LoginViewModel>().AddTransient<LoginPage>();
        s.AddTransient<PontoViewModel>().AddTransient<PontoPage>();
        s.AddTransient<EspelhoViewModel>().AddTransient<EspelhoPage>();
        s.AddTransient<AtestadosViewModel>().AddTransient<AtestadosPage>();
        s.AddTransient<ContaViewModel>().AddTransient<ContaPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}
