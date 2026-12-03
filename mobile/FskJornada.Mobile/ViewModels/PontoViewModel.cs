using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FskJornada.Mobile.Modelos;
using FskJornada.Mobile.Servicos;

namespace FskJornada.Mobile.ViewModels;

/// <summary>Uma linha da lista "hoje": marcação já registrada no servidor ou ainda na fila do celular.</summary>
public sealed record ItemMarcacao(string Hora, string Tipo, string Detalhe, bool Pendente, bool Alerta);

/// <summary>
/// Tela principal. Bater o ponto: (1) confirma o dono com digital/rosto/bloqueio de tela, (2) lê o GPS,
/// (3) envia. Sem internet, guarda na fila e mostra "aguardando envio".
/// </summary>
public partial class PontoViewModel(
    ApiCliente api, Sessao sessao, FilaOffline fila, Sincronizador sincronizador, Localizacao localizacao, Cofre cofre,
    IBiometria biometria) : Base
{
    private static readonly CultureInfo Br = new("pt-BR");

    [ObservableProperty] public partial string Relogio { get; set; } = DateTime.Now.ToString("HH:mm:ss");
    [ObservableProperty] public partial string Data { get; set; } = Hoje();
    [ObservableProperty] public partial string Saudacao { get; set; } = "Olá!";
    [ObservableProperty] public partial string? Jornada { get; set; }
    [ObservableProperty] public partial string ProximoTipo { get; set; } = "Entrada";
    [ObservableProperty] public partial string? Aviso { get; set; }
    [ObservableProperty] public partial string? Comprovante { get; set; }
    [ObservableProperty] public partial bool Online { get; set; } = Sincronizador.Online;
    [ObservableProperty] public partial int Pendentes { get; set; }
    [ObservableProperty] public partial bool Atualizando { get; set; }

    public ObservableCollection<ItemMarcacao> Marcacoes { get; } = [];

    private const string ChaveModoSelfie = "modo_selfie";
    /// <summary>Desligada, Opcional ou Obrigatoria (definido pela empresa).</summary>
    private string ModoSelfie { get; set; } = Preferences.Default.Get(ChaveModoSelfie, "Desligada");

    public string TextoBotao => $"Registrar {ProximoTipo.ToLower(Br)}";
    public string TextoPendentes => Pendentes == 1 ? "1 marcação aguardando internet" : $"{Pendentes} marcações aguardando internet";

    partial void OnProximoTipoChanged(string value) => OnPropertyChanged(nameof(TextoBotao));
    partial void OnPendentesChanged(int value) => OnPropertyChanged(nameof(TextoPendentes));

    /// <summary>Chamado pela tela a cada segundo.</summary>
    public void Tick()
    {
        Relogio = DateTime.Now.ToString("HH:mm:ss");
        Online = Sincronizador.Online;
    }

    /// <summary>Ao abrir a tela: manda a fila (se der) e recarrega o dia.</summary>
    [RelayCommand]
    public async Task AtualizarAsync()
    {
        Atualizando = true;
        try
        {
            var envio = await sincronizador.SincronizarAsync();
            if (envio.Recusadas > 0)
                Aviso = $"{envio.Recusadas} marcação(ões) offline foram recusadas. Veja em Conta e peça ajuste ao RH.";
            await CarregarAsync();
        }
        finally { Atualizando = false; }
    }

    private async Task CarregarAsync()
    {
        Data = Hoje();
        var usuario = await cofre.UsuarioAsync();
        var pendentes = usuario is { } u ? await fila.AguardandoAsync(u) : [];
        Pendentes = pendentes.Count;

        var eu = sessao.Usuario ?? await sessao.CarregarAsync();
        if (eu is not null) Saudacao = $"Olá, {eu.Nome.Split(' ')[0]}!";

        var itens = new List<(DateTime Quando, ItemMarcacao Item)>();
        try
        {
            var hoje = await api.HojeAsync();
            Jornada = hoje.HorarioPrevisto is null ? hoje.Jornada : $"{hoje.Jornada} · {hoje.HorarioPrevisto}";
            ProximoTipo = hoje.ProximoTipo;
            ModoSelfie = hoje.Selfie;
            Preferences.Default.Set(ChaveModoSelfie, hoje.Selfie); // sem rede, vale o último modo conhecido
            foreach (var m in hoje.Marcacoes)
            {
                var hora = TimeOnly.ParseExact(m.Hora, "HH:mm", CultureInfo.InvariantCulture);
                itens.Add((DateTime.Today.Add(hora.ToTimeSpan()), new ItemMarcacao(m.Hora, m.Tipo, Detalhe(m), false,
                    m.ForaCerca == true || m.GpsSimulado == true)));
            }
            Erro = null;
        }
        catch (SessaoExpirada) { await IrParaLoginAsync(); return; }
        catch (SemConexao) { Erro = null; } // sem rede: mostra só o que está no celular
        catch (ErroApi e) { Erro = e.Message; }

        // As da fila entram na lista com a hora do celular, marcadas como "aguardando envio".
        foreach (var p in pendentes.Where(p => p.Hora.ToLocalTime().Date == DateTime.Today))
        {
            var local = p.Hora.ToLocalTime().DateTime;
            itens.Add((local, new ItemMarcacao(local.ToString("HH:mm"), "Aguardando envio", "feita sem internet", true, false)));
        }

        Marcacoes.Clear();
        foreach (var (_, item) in itens.OrderBy(i => i.Quando)) Marcacoes.Add(item);
    }

    [RelayCommand]
    private async Task BaterPontoAsync()
    {
        if (Ocupado) return;
        Ocupado = true;
        Erro = null;
        Comprovante = null;
        Aviso = null;
        try
        {
            // 1. Quem está com o celular é o dono? (se o aparelho não tem bloqueio de tela, segue sem)
            bool? biometriaOk = null;
            string? autenticador = null;
            if (biometria.Disponivel)
            {
                var b = await biometria.ConfirmarAsync("Registrar ponto", $"{ProximoTipo} às {DateTime.Now:HH:mm}");
                if (b.Situacao == SituacaoBiometria.Cancelada) return;
                biometriaOk = b.Situacao == SituacaoBiometria.Confirmada;
                autenticador = b.Autenticador;
                if (biometriaOk != true)
                {
                    Erro = b.Mensagem ?? "Não foi possível confirmar sua identidade.";
                    return;
                }
            }

            // 2. Selfie, quando a empresa pede (opcional: dá para pular; obrigatória: sem foto não marca).
            string? selfie = null;
            if (ModoSelfie != "Desligada")
            {
                var (foto, erro) = await SelfieAsync(ModoSelfie == "Obrigatoria");
                if (erro is not null) { Erro = erro; return; }
                selfie = foto;
            }

            // 3. Onde. Sem permissão ou sem GPS, marca assim mesmo e avisa.
            var hora = DateTimeOffset.Now;
            var leitura = await localizacao.LerAsync();
            var pos = leitura.Posicao;
            var marcacao = new NovaMarcacao(pos?.Latitude, pos?.Longitude, pos?.PrecisaoM, hora, false,
                biometriaOk, autenticador, pos?.Simulada, selfie);
            var chave = Guid.CreateVersion7();

            // 4. Envia; sem internet (ou servidor fora), vai para a fila com a hora do celular.
            if (Sincronizador.Online)
            {
                try
                {
                    var comp = await api.MarcarAsync(marcacao, await sessao.TokenDispositivoAsync(), chave);
                    Comprovante = $"{comp.Tipo} registrada às {comp.DataHora:HH:mm} · NSR {comp.Nsr}" + (comp.Selfie ? " · com selfie" : "") +
                                  (comp.ForaCerca == true ? $"\nFora da cerca ({Distancia(comp.DistanciaM)}): o coordenador vai ver o alerta." : "");
                    Aviso = Juntar(leitura.Aviso, pos?.Simulada == true ? "O celular indicou localização simulada; isso fica registrado." : null);
                    await CarregarAsync();
                    return;
                }
                catch (SemConexao) { /* cai para a fila abaixo */ }
            }

            await GuardarOfflineAsync(chave, hora, pos, biometriaOk, autenticador, selfie);
            Comprovante = $"Sem internet: marcação guardada às {hora:HH:mm}.\nEla será enviada sozinha quando a conexão voltar.";
            Aviso = leitura.Aviso;
            await CarregarAsync();
        }
        catch (SessaoExpirada) { await IrParaLoginAsync(); }
        catch (ErroApi e)
        {
            Erro = e.Message;
            if (e.Codigo == "dispositivo_nao_autorizado")
            {
                await sessao.EsquecerDispositivoAsync();
                Erro += " Saia e entre de novo para autorizar este celular.";
            }
        }
        catch (Exception e) { Erro = Mensagem(e); }
        finally { Ocupado = false; }
    }

    private async Task GuardarOfflineAsync(Guid chave, DateTimeOffset hora, Posicao? pos, bool? biometriaOk, string? autenticador, string? selfie)
    {
        var usuario = await cofre.UsuarioAsync() ?? throw new SessaoExpirada();
        await fila.AdicionarAsync(new MarcacaoPendente
        {
            Id = chave,
            UsuarioId = usuario,
            HoraUtcTicks = hora.UtcTicks,
            Latitude = pos is null ? null : (double)pos.Latitude,
            Longitude = pos is null ? null : (double)pos.Longitude,
            PrecisaoM = pos?.PrecisaoM,
            BiometriaOk = biometriaOk,
            Autenticador = autenticador,
            GpsSimulado = pos?.Simulada,
            Selfie = selfie,
            Status = StatusPendente.Aguardando,
        });
    }

    /// <summary>Abre a câmera para a selfie: foto pequena (até 640 px, JPEG 70%, ~50 KB) já na orientação certa.
    /// Cancelar: na opcional segue sem foto; na obrigatória não marca.</summary>
    private static async Task<(string? Foto, string? Erro)> SelfieAsync(bool obrigatoria)
    {
        const string exige = "A empresa exige a selfie para registrar o ponto.";
        try
        {
            if (!MediaPicker.Default.IsCaptureSupported)
                return obrigatoria ? (null, "Este celular não tem câmera disponível. " + exige) : (null, null);
            if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted)
                return obrigatoria ? (null, "Libere a câmera para o FSK Jornada em Configurações. " + exige) : (null, null);
            var foto = await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions
            {
                Title = "Selfie do ponto", MaximumWidth = 640, MaximumHeight = 640, CompressionQuality = 70, RotateImage = true,
            });
            if (foto is null) return obrigatoria ? (null, exige) : (null, null);
            await using var s = await foto.OpenReadAsync();
            using var m = new MemoryStream();
            await s.CopyToAsync(m);
            if (m.Length > 400 * 1024) return (null, "A selfie ficou grande demais. Tente de novo.");
            return (Convert.ToBase64String(m.ToArray()), null);
        }
        catch (Exception ex)
        {
            return obrigatoria ? (null, $"Não foi possível usar a câmera: {ex.Message}") : (null, null);
        }
    }

    private static string Detalhe(MarcacaoDoDia m)
    {
        var partes = new List<string> { m.Origem switch { "Android" => "celular", "Extensao" => "extensão", "Portal" => "portal", _ => m.Origem } };
        if (m.ForaCerca == true) partes.Add($"fora da cerca ({Distancia(m.DistanciaM)})");
        if (m.Offline) partes.Add("feita sem internet");
        if (m.GpsSimulado == true) partes.Add("localização simulada");
        if (m.Selfie) partes.Add("com selfie");
        return string.Join(" · ", partes);
    }

    /// <summary>"850 m" ou "10,4 km": metro a metro só faz sentido perto da cerca.</summary>
    private static string Distancia(int? metros) => metros switch
    {
        null => "distância desconhecida",
        < 1000 => $"{metros} m",
        < 100_000 => (metros.Value / 1000.0).ToString("0.#", Br) + " km",
        _ => (metros.Value / 1000.0).ToString("N0", Br) + " km",
    };

    private static string? Juntar(params string?[] textos) =>
        textos.Any(t => t is not null) ? string.Join("\n", textos.Where(t => t is not null)) : null;

    private static string Hoje()
    {
        var t = DateTime.Today.ToString("dddd, d 'de' MMMM", Br);
        return char.ToUpper(t[0], Br) + t[1..];
    }
}
