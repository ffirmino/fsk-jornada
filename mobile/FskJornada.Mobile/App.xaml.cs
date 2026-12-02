using FskJornada.Mobile.Servicos;

namespace FskJornada.Mobile;

/// <summary>
/// Ciclo de vida do app. Ao abrir: vai direto para o ponto se já tem sessão (funciona até sem internet).
/// Ao voltar para a frente: tenta enviar a fila offline.
/// </summary>
public partial class App : Application
{
    private readonly AppShell _shell;
    private readonly Sessao _sessao;
    private readonly Sincronizador _sincronizador;

    public App(AppShell shell, Sessao sessao, Sincronizador sincronizador)
    {
        InitializeComponent();
        (_shell, _sessao, _sincronizador) = (shell, sessao, sincronizador);
        UserAppTheme = AppTheme.Light;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var janela = new Window(_shell) { Title = "FSK Jornada" };
        _shell.Loaded += AoCarregar;
        janela.Resumed += async (_, _) => await _sincronizador.SincronizarAsync();
        return janela;
    }

    /// <summary>Primeira tela: depende de ter sessão guardada. Roda uma vez, quando o Shell já está pronto.</summary>
    private async void AoCarregar(object? sender, EventArgs e)
    {
        _shell.Loaded -= AoCarregar;
        await _shell.GoToAsync(await _sessao.TemSessaoAsync() ? "//app/ponto" : "//login");
    }
}
