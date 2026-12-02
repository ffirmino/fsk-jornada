using FskJornada.Mobile.ViewModels;

namespace FskJornada.Mobile.Paginas;

public partial class PontoPage : ContentPage
{
    private readonly PontoViewModel _vm;
    private readonly IDispatcherTimer _relogio;

    public PontoPage(PontoViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
        _relogio = Dispatcher.CreateTimer();
        _relogio.Interval = TimeSpan.FromSeconds(1);
        _relogio.Tick += (_, _) => _vm.Tick();
    }

    /// <summary>Cada vez que a aba aparece: relógio andando e dados do dia atualizados.</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _relogio.Start();
        await _vm.AtualizarAsync();
    }

    protected override void OnDisappearing()
    {
        _relogio.Stop();
        base.OnDisappearing();
    }
}
