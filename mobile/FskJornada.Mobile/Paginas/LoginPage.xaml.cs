using FskJornada.Mobile.ViewModels;

namespace FskJornada.Mobile.Paginas;

/// <summary>Code-behind mínimo: só liga a tela ao ViewModel (que chega pela injeção de dependência).</summary>
public partial class LoginPage : ContentPage
{
    public LoginPage(LoginViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
