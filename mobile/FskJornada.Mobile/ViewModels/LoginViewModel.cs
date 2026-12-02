using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FskJornada.Mobile.Servicos;

namespace FskJornada.Mobile.ViewModels;

public partial class LoginViewModel(Sessao sessao, Configuracao config, Sincronizador sincronizador) : Base
{
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(EntrarCommand))]
    public partial string Email { get; set; } = "";

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(EntrarCommand))]
    public partial string Senha { get; set; } = "";

    [ObservableProperty]
    public partial string EnderecoApi { get; set; } = config.EnderecoApi;

    [ObservableProperty]
    public partial bool MostrarServidor { get; set; }

    public string Versao => "Versão " + Configuracao.Versao;

    private bool PodeEntrar() => Email.Contains('@') && Senha.Length > 0 && !Ocupado;

    [RelayCommand(CanExecute = nameof(PodeEntrar))]
    private async Task EntrarAsync()
    {
        Erro = null;
        Ocupado = true;
        EntrarCommand.NotifyCanExecuteChanged();
        try
        {
            config.EnderecoApi = EnderecoApi;
            EnderecoApi = config.EnderecoApi;
            await sessao.EntrarAsync(Email, Senha);
            Senha = "";
            await Shell.Current.GoToAsync("//app/ponto");
            _ = sincronizador.SincronizarAsync();
        }
        catch (SemConexao)
        {
            Erro = $"Não consegui falar com o servidor ({config.EnderecoApi}). Confira a internet e o endereço.";
        }
        catch (Exception e)
        {
            Erro = Mensagem(e);
        }
        finally
        {
            Ocupado = false;
            EntrarCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand]
    private void AlternarServidor() => MostrarServidor = !MostrarServidor;
}
