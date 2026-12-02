using AndroidX.Biometric;
using AndroidX.Core.Content;
using AndroidX.Fragment.App;
using FskJornada.Mobile.Servicos;

namespace FskJornada.Mobile;

/// <summary>
/// Biometria no Android com o BiometricPrompt do AndroidX: a mesma janela do sistema que os apps de banco usam.
/// Aceita biometria (digital, rosto) ou o bloqueio de tela do celular (PIN, padrão, senha) como alternativa.
/// </summary>
public sealed class BiometriaAndroid : IBiometria
{
    private const int Autenticadores = BiometricManager.Authenticators.BiometricWeak | BiometricManager.Authenticators.DeviceCredential;

    public bool Disponivel =>
        BiometricManager.From(Platform.AppContext).CanAuthenticate(Autenticadores) == BiometricManager.BiometricSuccess;

    public Task<ResultadoBiometria> ConfirmarAsync(string titulo, string subtitulo)
    {
        if (!Disponivel)
            return Task.FromResult(new ResultadoBiometria(SituacaoBiometria.Indisponivel,
                Mensagem: "O celular não tem bloqueio de tela nem biometria cadastrada."));
        if (Platform.CurrentActivity is not FragmentActivity activity)
            return Task.FromResult(new ResultadoBiometria(SituacaoBiometria.Erro, Mensagem: "Tela indisponível."));

        var resultado = new TaskCompletionSource<ResultadoBiometria>();
        MainThread.BeginInvokeOnMainThread(() =>
        {
            var prompt = new BiometricPrompt(activity, ContextCompat.GetMainExecutor(activity)!, new Retorno(resultado));
            var info = new BiometricPrompt.PromptInfo.Builder()
                .SetTitle(titulo)
                .SetSubtitle(subtitulo)
                .SetAllowedAuthenticators(Autenticadores)
                .Build();
            prompt.Authenticate(info);
        });
        return resultado.Task;
    }

    /// <summary>O Android avisa o resultado por callback; aqui ele vira o fim da Task.</summary>
    private sealed class Retorno(TaskCompletionSource<ResultadoBiometria> fim) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult result)
        {
            var tipo = result.AuthenticationType == BiometricPrompt.AuthenticationResultTypeDeviceCredential
                ? "credencial_aparelho" : "biometria";
            fim.TrySetResult(new ResultadoBiometria(SituacaoBiometria.Confirmada, tipo));
        }

        public override void OnAuthenticationError(int errorCode, Java.Lang.ICharSequence errString)
        {
            var cancelou = errorCode is BiometricPrompt.ErrorUserCanceled or BiometricPrompt.ErrorNegativeButton or BiometricPrompt.ErrorCanceled;
            fim.TrySetResult(new ResultadoBiometria(cancelou ? SituacaoBiometria.Cancelada : SituacaoBiometria.Erro, Mensagem: errString?.ToString()));
        }

        // Digital não reconhecida: o próprio sistema deixa tentar de novo, então não encerra aqui.
        public override void OnAuthenticationFailed() { }
    }
}
