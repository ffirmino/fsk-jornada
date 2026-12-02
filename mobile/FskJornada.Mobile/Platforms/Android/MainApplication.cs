using Android.App;
using Android.Runtime;

namespace FskJornada.Mobile;

/// <summary>
/// Ponto de entrada no Android. Em Debug, libera HTTP sem TLS para falar com a API local
/// (http://10.0.2.2:5180 no emulador); em Release só HTTPS.
/// </summary>
#if DEBUG
[Application(UsesCleartextTraffic = true)]
#else
[Application]
#endif
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
