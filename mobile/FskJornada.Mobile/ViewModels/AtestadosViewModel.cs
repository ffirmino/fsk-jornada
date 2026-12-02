using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FskJornada.Mobile.Modelos;
using FskJornada.Mobile.Servicos;

namespace FskJornada.Mobile.ViewModels;

public sealed record ItemAtestado(Guid Id, string Titulo, string Periodo, string Status, Color CorStatus, string? Detalhe, bool PodeCancelar);

/// <summary>
/// Atestados: o colaborador tira a foto do atestado (ou escolhe da galeria / um PDF) e envia ao RH.
/// A câmera já devolve a foto girada e reduzida (até 1800 px, JPEG 80%): fica em poucas centenas de KB.
/// </summary>
public partial class AtestadosViewModel(ApiCliente api) : Base
{
    private const long Limite = 5 * 1024 * 1024;
    private static readonly MediaPickerOptions OpcoesFoto = new()
    {
        Title = "Foto do atestado", MaximumWidth = 1800, MaximumHeight = 1800, CompressionQuality = 80, RotateImage = true,
    };

    private byte[]? _arquivo;
    private string _tipoArquivo = "image/jpeg";

    public ObservableCollection<ItemAtestado> Itens { get; } = [];
    public bool SemItens => Itens.Count == 0;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Comparecimento), nameof(RotuloInicio))]
    public partial bool Afastamento { get; set; } = true;
    public bool Comparecimento => !Afastamento;
    public string RotuloInicio => Afastamento ? "Primeiro dia" : "Dia";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Dias))]
    public partial DateTime? Inicio { get; set; } = DateTime.Today;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Dias))]
    public partial DateTime? Fim { get; set; } = DateTime.Today;

    [ObservableProperty] public partial TimeSpan? HoraInicio { get; set; } = new(9, 0, 0);
    [ObservableProperty] public partial TimeSpan? HoraFim { get; set; } = new(11, 0, 0);
    [ObservableProperty] public partial string? Observacao { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemArquivo), nameof(SemArquivo), nameof(TemFoto))]
    public partial string? ArquivoNome { get; set; }
    [ObservableProperty] public partial ImageSource? Previa { get; set; }
    [ObservableProperty] public partial string? Aviso { get; set; }

    public bool TemArquivo => ArquivoNome is not null;
    public bool SemArquivo => ArquivoNome is null;
    public bool TemFoto => TemArquivo && _tipoArquivo.StartsWith("image/");
    public string Dias => Inicio is { } i && Fim is { } f && f >= i ? $"{(f - i).Days + 1} dia(s)" : "—";
    public DateTime Hoje => DateTime.Today;

    partial void OnInicioChanged(DateTime? value)
    {
        if (value is { } v && (Fim is not { } f || f < v)) Fim = v;
    }

    [RelayCommand] private void TipoAfastamento() => Afastamento = true;
    [RelayCommand] private void TipoComparecimento() => Afastamento = false;

    [RelayCommand]
    public async Task CarregarAsync()
    {
        Erro = null;
        try
        {
            var lista = await api.MeusAtestadosAsync();
            Itens.Clear();
            foreach (var a in lista) Itens.Add(Item(a));
            OnPropertyChanged(nameof(SemItens));
        }
        catch (SessaoExpirada) { await IrParaLoginAsync(); }
        catch (Exception ex) { Erro = Mensagem(ex); }
    }

    [RelayCommand]
    private async Task TirarFotoAsync()
    {
        Erro = null;
        try
        {
            if (!MediaPicker.Default.IsCaptureSupported) { Erro = "Este celular não tem câmera disponível. Use a galeria."; return; }
            if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted)
            {
                Erro = "Sem permissão para a câmera. Libere em Configurações > Apps > FSK Jornada.";
                return;
            }
            if (await MediaPicker.Default.CapturePhotoAsync(OpcoesFoto) is { } foto) await UsarAsync(foto, "image/jpeg");
        }
        catch (Exception ex) { Erro = $"Não foi possível usar a câmera: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task EscolherFotoAsync()
    {
        Erro = null;
        try
        {
            var fotos = await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions
            {
                Title = OpcoesFoto.Title, SelectionLimit = 1, MaximumWidth = 1800, MaximumHeight = 1800, CompressionQuality = 80, RotateImage = true,
            });
            if (fotos?.FirstOrDefault() is { } foto) await UsarAsync(foto, foto.ContentType?.StartsWith("image/png") == true ? "image/png" : "image/jpeg");
        }
        catch (Exception ex) { Erro = $"Não foi possível abrir a galeria: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task EscolherPdfAsync()
    {
        Erro = null;
        try
        {
            var r = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "PDF do atestado", FileTypes = FilePickerFileType.Pdf });
            if (r is not null) await UsarAsync(r, "application/pdf");
        }
        catch (Exception ex) { Erro = $"Não foi possível abrir o arquivo: {ex.Message}"; }
    }

    private async Task UsarAsync(FileResult arquivo, string tipo)
    {
        await using var s = await arquivo.OpenReadAsync();
        using var m = new MemoryStream();
        await s.CopyToAsync(m);
        if (m.Length > Limite) { Erro = "O arquivo passa de 5 MB. Tire uma foto em vez de enviar o PDF."; return; }
        _arquivo = m.ToArray();
        _tipoArquivo = tipo;
        var extensao = tipo switch { "application/pdf" => ".pdf", "image/png" => ".png", _ => ".jpg" };
        ArquivoNome = Path.GetFileNameWithoutExtension(arquivo.FileName) is { Length: > 0 } n && tipo == "application/pdf"
            ? n + extensao : $"atestado-{DateTime.Now:yyyyMMdd-HHmm}{extensao}";
        var bytes = _arquivo;
        Previa = tipo.StartsWith("image/") ? ImageSource.FromStream(() => new MemoryStream(bytes)) : null;
        OnPropertyChanged(nameof(TemFoto));
    }

    [RelayCommand]
    private void RemoverArquivo()
    {
        _arquivo = null;
        ArquivoNome = null;
        Previa = null;
    }

    [RelayCommand]
    private async Task EnviarAsync()
    {
        Erro = null;
        Aviso = null;
        if (_arquivo is null || ArquivoNome is null) { Erro = "Tire a foto do atestado (ou escolha o arquivo)."; return; }
        if (Inicio is not { } ini) { Erro = "Informe o dia."; return; }
        var fim = Afastamento ? Fim ?? ini : ini;
        if (Comparecimento && (HoraInicio is not { } hi || HoraFim is not { } hf || hf <= hi))
        {
            Erro = "Informe o horário de início e de fim do comparecimento.";
            return;
        }

        var novo = new NovoAtestado(Afastamento ? "Afastamento" : "Comparecimento", DateOnly.FromDateTime(ini), DateOnly.FromDateTime(fim),
            Comparecimento ? TimeOnly.FromTimeSpan(HoraInicio!.Value) : null, Comparecimento ? TimeOnly.FromTimeSpan(HoraFim!.Value) : null,
            Observacao);
        Ocupado = true;
        try
        {
            await api.EnviarAtestadoAsync(novo, _arquivo, ArquivoNome, _tipoArquivo);
            RemoverArquivo();
            Observacao = null;
            Inicio = Fim = DateTime.Today;
            Aviso = "Atestado enviado ao RH. Você recebe um e-mail quando for analisado.";
            await CarregarAsync();
        }
        catch (SessaoExpirada) { await IrParaLoginAsync(); }
        catch (Exception ex) { Erro = Mensagem(ex); }
        finally { Ocupado = false; }
    }

    [RelayCommand]
    private async Task CancelarAsync(ItemAtestado item)
    {
        if (!await Shell.Current.DisplayAlertAsync("Cancelar envio", $"Cancelar o atestado de {item.Periodo}?", "Cancelar envio", "Voltar")) return;
        Ocupado = true;
        try { await api.CancelarAtestadoAsync(item.Id); await CarregarAsync(); }
        catch (SessaoExpirada) { await IrParaLoginAsync(); }
        catch (Exception ex) { Erro = Mensagem(ex); }
        finally { Ocupado = false; }
    }

    private static ItemAtestado Item(AtestadoApp a)
    {
        var periodo = a.Tipo == "Comparecimento"
            ? $"{a.Inicio:dd/MM/yyyy}, {a.HoraInicio:HH\\:mm} às {a.HoraFim:HH\\:mm}"
            : a.Dias == 1 ? $"{a.Inicio:dd/MM/yyyy}" : $"{a.Inicio:dd/MM} a {a.Fim:dd/MM/yyyy} · {a.Dias} dias";
        var (status, cor) = a.Status switch
        {
            "Aceito" => ("Aceito", Cor("Sucesso")),
            "Recusado" => ("Recusado", Cor("Perigo")),
            "Cancelado" => ("Cancelado", Cor("TextoSuave")),
            _ => ("Com o RH", Cor("DestaqueForte")),
        };
        return new ItemAtestado(a.Id, a.Tipo == "Comparecimento" ? "Declaração de comparecimento" : "Atestado médico", periodo, status, cor,
            a.MotivoDecisao is { } m ? $"RH: {m}" : $"Enviado em {a.EnviadoEm.ToLocalTime():dd/MM/yyyy HH:mm}", a.PodeCancelar);
    }

    private static Color Cor(string chave) =>
        Application.Current?.Resources.TryGetValue(chave, out var c) == true && c is Color cor ? cor : Colors.Gray;
}
