using FskJornada.Mobile.ViewModels;

namespace FskJornada.Mobile.Paginas;

public partial class EspelhoPage : ContentPage
{
    private readonly EspelhoViewModel _vm;

    public EspelhoPage(EspelhoViewModel vm)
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
