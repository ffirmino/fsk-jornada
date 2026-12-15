using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FskJornada.Mobile.Servicos;

namespace FskJornada.Mobile.ViewModels;

public partial class LoginViewModel(Sessao sessao, Configuracao config, Sincronizador sincronizador, ApiCliente api) : Base
{
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(EntrarCommand))]
    public partial string Email { get; set; } = "";

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(EntrarCommand))]
    public partial string Senha { get; set; } = "";

    [ObservableProperty]
    public partial string EnderecoApi { get; set; } = config.EnderecoApi;

    [ObservableProperty]
    public partial bool MostrarServidor { get; set; }

    /// <summary>Olhinho do campo de senha: true mostra o texto digitado.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(OcultarSenha), nameof(IconeSenha), nameof(DescricaoIconeSenha))]
    public partial bool SenhaVisivel { get; set; }

    public bool OcultarSenha => !SenhaVisivel;
    public string IconeSenha => SenhaVisivel ? "olho_fechado.png" : "olho.png";
    public string DescricaoIconeSenha => SenhaVisivel ? "Ocultar senha" : "Mostrar senha";

    [RelayCommand]
    private void AlternarSenha() => SenhaVisivel = !SenhaVisivel;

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
            SenhaVisivel = false;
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

    /// <summary>Mensagem de sucesso do "Esqueci minha senha" (a de erro usa <see cref="Base.Erro"/>).</summary>
    [ObservableProperty]
    public partial string? Aviso { get; set; }

    /// <summary>Usa o e-mail digitado acima: manda o link para criar a senha nova, que abre no navegador.</summary>
    [RelayCommand]
    private async Task EsqueciSenhaAsync()
    {
        Erro = null;
        Aviso = null;
        var email = Email.Trim();
        if (!email.Contains('@'))
        {
            Erro = "Digite seu e-mail no campo acima e toque de novo em \"Esqueci minha senha\".";
            return;
        }
        Ocupado = true;
        try
        {
            config.EnderecoApi = EnderecoApi;
            await api.EsqueciSenhaAsync(email);
            Aviso = $"Se {email} estiver cadastrado, enviamos um link para criar uma senha nova. Ele vale por 1 hora; abra no celular ou no computador.";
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
        }
    }

    [RelayCommand]
    private void AlternarServidor() => MostrarServidor = !MostrarServidor;
}
