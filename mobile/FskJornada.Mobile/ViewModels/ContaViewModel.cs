using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FskJornada.Mobile.Servicos;

namespace FskJornada.Mobile.ViewModels;

public sealed record ItemRecusada(string Quando, string Motivo);

/// <summary>Conta: quem está logado, servidor, fila offline (enviar agora, recusadas) e sair.</summary>
public partial class ContaViewModel(Sessao sessao, Configuracao config, FilaOffline fila, Sincronizador sincronizador, Cofre cofre) : Base
{
    [ObservableProperty] public partial string Nome { get; set; } = "";
    [ObservableProperty] public partial string Email { get; set; } = "";
    [ObservableProperty] public partial string Empresa { get; set; } = "";
    [ObservableProperty] public partial int Pendentes { get; set; }
    [ObservableProperty] public partial string? Resultado { get; set; }

    public string Servidor => config.EnderecoApi;
    public string Versao => Configuracao.Versao;
    public ObservableCollection<ItemRecusada> Recusadas { get; } = [];
    public bool TemRecusadas => Recusadas.Count > 0;

    [RelayCommand]
    public async Task CarregarAsync()
    {
        var eu = sessao.Usuario ?? await sessao.CarregarAsync();
        Nome = eu?.Nome ?? "";
        Email = eu?.Email ?? "";
        Empresa = eu?.EmpresaAtiva.Nome ?? "";
        if (await cofre.UsuarioAsync() is not { } u) return;
        Pendentes = (await fila.AguardandoAsync(u)).Count;
        Recusadas.Clear();
        foreach (var r in await fila.RecusadasAsync(u))
            Recusadas.Add(new ItemRecusada(r.Hora.ToLocalTime().ToString("dd/MM HH:mm"), r.Mensagem ?? "Recusada pelo servidor."));
        OnPropertyChanged(nameof(TemRecusadas));
    }

    [RelayCommand]
    private async Task EnviarAgoraAsync()
    {
        Ocupado = true;
        try
        {
            var r = await sincronizador.SincronizarAsync();
            Resultado = r.SemConexao && r.Enviadas == 0 ? "Ainda sem conexão com o servidor."
                : $"{r.Enviadas} enviada(s)" + (r.Recusadas > 0 ? $", {r.Recusadas} recusada(s)" : "") + ".";
            await CarregarAsync();
        }
        finally { Ocupado = false; }
    }

    [RelayCommand]
    private async Task LimparRecusadasAsync()
    {
        if (await cofre.UsuarioAsync() is { } u) await fila.LimparRecusadasAsync(u);
        await CarregarAsync();
    }

    [RelayCommand]
    private async Task SairAsync()
    {
        var aviso = Pendentes > 0
            ? $"Há {Pendentes} marcação(ões) ainda não enviadas. Elas ficam guardadas e sobem quando você entrar de novo. Sair mesmo assim?"
            : "Sair da sua conta neste celular?";
        if (Shell.Current.CurrentPage is not { } pagina || !await pagina.DisplayAlertAsync("Sair", aviso, "Sair", "Cancelar")) return;
        await sessao.SairAsync();
        await Shell.Current.GoToAsync("//login");
    }
}
