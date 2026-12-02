using FskJornada.Mobile.ViewModels;

namespace FskJornada.Mobile.Paginas;

public partial class AtestadosPage : ContentPage
{
    private readonly AtestadosViewModel _vm;

    public AtestadosPage(AtestadosViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.CarregarAsync();
    }
}
