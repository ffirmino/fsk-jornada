using CommunityToolkit.Mvvm.ComponentModel;
using FskJornada.Mobile.Servicos;

namespace FskJornada.Mobile.ViewModels;

/// <summary>
/// Base dos ViewModels (padrão MVVM): a tela só faz binding nestas propriedades e comandos.
/// [ObservableProperty] gera a propriedade pública e o aviso de mudança (INotifyPropertyChanged) na compilação.
/// </summary>
public abstract partial class Base : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Livre))]
    public partial bool Ocupado { get; set; }

    [ObservableProperty]
    public partial string? Erro { get; set; }

    public bool Livre => !Ocupado;

    /// <summary>Sessão expirada em qualquer tela leva de volta ao login.</summary>
    protected static async Task IrParaLoginAsync() => await Shell.Current.GoToAsync("//login");

    protected static string Mensagem(Exception e) => e switch
    {
        ErroApi or SemConexao or SessaoExpirada => e.Message,
        _ => "Algo deu errado. Tente de novo.",
    };
}
