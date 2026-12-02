using FskJornada.Mobile.ViewModels;

namespace FskJornada.Mobile.Paginas;

public partial class ContaPage : ContentPage
{
    private readonly ContaViewModel _vm;

    public ContaPage(ContaViewModel vm)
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
