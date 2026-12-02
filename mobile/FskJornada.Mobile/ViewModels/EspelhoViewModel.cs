using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FskJornada.Mobile.Modelos;
using FskJornada.Mobile.Servicos;

namespace FskJornada.Mobile.ViewModels;

public sealed record LinhaDia(string Dia, string Semana, string Marcacoes, string Trabalhado, string Saldo, bool SaldoNegativo,
                              string? Observacao, bool Alerta, bool Hoje);

/// <summary>Meu espelho do mês: totais no topo e um dia por linha. Mesma conta do portal (vem pronta da API).</summary>
public partial class EspelhoViewModel(ApiCliente api) : Base
{
    private static readonly CultureInfo Br = new("pt-BR");
    private DateOnly _mes = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    [ObservableProperty] public partial string Titulo { get; set; } = "";
    [ObservableProperty] public partial string Periodo { get; set; } = "";
    [ObservableProperty] public partial string Trabalhadas { get; set; } = "—";
    [ObservableProperty] public partial string Previstas { get; set; } = "—";
    [ObservableProperty] public partial string Saldo { get; set; } = "—";
    [ObservableProperty] public partial bool SaldoNegativo { get; set; }
    [ObservableProperty] public partial string HorasExtras { get; set; } = "—";
    [ObservableProperty] public partial string Pendencias { get; set; } = "";
    [ObservableProperty] public partial bool PodeAvancar { get; set; }

    // Aceite do espelho fechado
    [ObservableProperty] public partial bool AceiteVisivel { get; set; }
    [ObservableProperty] public partial string AceiteTitulo { get; set; } = "";
    [ObservableProperty] public partial string AceiteTexto { get; set; } = "";
    [ObservableProperty] public partial bool AceitePodeResponder { get; set; }
    [ObservableProperty] public partial bool AceitePodeContestar { get; set; }

    public ObservableCollection<LinhaDia> Dias { get; } = [];

    [RelayCommand]
    public async Task CarregarAsync()
    {
        Ocupado = true;
        Erro = null;
        Titulo = Capitalizar(_mes.ToString("MMMM 'de' yyyy", Br));
        PodeAvancar = _mes < new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        try
        {
            var e = await api.EspelhoAsync(_mes.ToString("yyyy-MM"));
            Periodo = $"{e.De:dd/MM} a {e.Ate:dd/MM}";
            var t = e.Totais;
            Trabalhadas = t is null ? "—" : Hm(t.MinutosTrabalhados);
            Previstas = t is null ? "—" : Hm(t.MinutosPrevistos);
            Saldo = t is null ? "—" : (t.Saldo > 0 ? "+" : "") + Hm(t.Saldo);
            SaldoNegativo = t?.Saldo < 0;
            HorasExtras = t is null ? "—" : Hm(t.HeUtil + t.HeDescanso);
            Pendencias = t is null ? "" : string.Join(" · ", new[]
            {
                t.DiasInconsistentes > 0 ? $"{t.DiasInconsistentes} dia(s) com marcação faltando" : null,
                t.FaltasDias > 0 ? $"{t.FaltasDias} falta(s)" : null,
                t.Atrasos > 0 ? $"atrasos {Hm(t.Atrasos)}" : null,
            }.Where(x => x is not null));
            if (e.SemJornada) Pendencias = "Você ainda não tem jornada cadastrada: fale com o RH.";

            MostrarAceite(await api.AceiteAsync(_mes.ToString("yyyy-MM")));

            Dias.Clear();
            foreach (var d in e.Dias.Where(d => d.Data <= DateOnly.FromDateTime(DateTime.Today)).OrderByDescending(d => d.Data))
                Dias.Add(Linha(d));
        }
        catch (SessaoExpirada) { await IrParaLoginAsync(); }
        catch (Exception ex) { Erro = Mensagem(ex); }
        finally { Ocupado = false; }
    }

    [RelayCommand]
    private async Task AceitarAsync()
    {
        if (!await Shell.Current.DisplayAlertAsync("Aceite do espelho", $"Confirma que está de acordo com o espelho de {Titulo}?", "Estou de acordo", "Voltar"))
            return;
        await ResponderAsync(true, null);
    }

    [RelayCommand]
    private async Task ContestarAsync()
    {
        var motivo = await Shell.Current.DisplayPromptAsync("Contestar o espelho", "O que está errado? O RH recebe a sua mensagem.",
            "Enviar", "Voltar", "Ex.: faltou a hora extra do dia 10", maxLength: 1000);
        if (string.IsNullOrWhiteSpace(motivo)) return;
        await ResponderAsync(false, motivo.Trim());
    }

    private async Task ResponderAsync(bool deAcordo, string? motivo)
    {
        Ocupado = true;
        Erro = null;
        try { MostrarAceite(await api.ResponderAceiteAsync(_mes.ToString("yyyy-MM"), deAcordo, motivo)); }
        catch (SessaoExpirada) { await IrParaLoginAsync(); }
        catch (Exception ex) { Erro = Mensagem(ex); }
        finally { Ocupado = false; }
    }

    private void MostrarAceite(Aceite? a)
    {
        AceiteVisivel = a is not null;
        if (a is null) return;
        (AceiteTitulo, AceiteTexto) = a.Situacao switch
        {
            "Aceito" => ("Você deu o aceite", $"Em {a.RespondidoEm?.ToLocalTime():dd/MM/yyyy HH:mm}."),
            "Contestado" => ("Você contestou este espelho", $"“{a.Motivo}”. Depois de falar com o RH, você pode dar o aceite."),
            _ => ("Período fechado: confira e dê o aceite", "Veja as marcações e horas abaixo e responda."),
        };
        AceitePodeResponder = a.PodeResponder;
        AceitePodeContestar = a.PodeResponder && a.Situacao != "Contestado";
    }

    [RelayCommand]
    private async Task MesAnteriorAsync() { _mes = _mes.AddMonths(-1); await CarregarAsync(); }

    [RelayCommand]
    private async Task ProximoMesAsync() { if (PodeAvancar) { _mes = _mes.AddMonths(1); await CarregarAsync(); } }

    private static LinhaDia Linha(DiaEspelho d)
    {
        var marcacoes = d.Marcacoes.Count == 0 ? "—" : string.Join("  ", d.Marcacoes.Select(m =>
            m.Origem == "Desconsiderada" ? $"({m.Local:HH:mm})" : m.Local.ToString("HH:mm")));
        var obs = d.Feriado ?? d.Situacao switch
        {
            "Falta" => "Falta",
            "Inconsistente" => "Marcação faltando",
            "EmAndamento" => "Em andamento",
            "Abonado" => "Abonado",
            _ => d.Tipo is "Dsr" or "Folga" && d.Marcacoes.Count == 0 ? (d.Tipo == "Dsr" ? "Descanso" : "Folga") : null,
        };
        var alerta = d.Situacao is "Falta" or "Inconsistente" || d.Ocorrencias.Any(o => o.Inconsistencia || o.Codigo is "fora_cerca" or "gps_simulado");
        return new LinhaDia(d.Data.ToString("dd", Br), d.Data.ToString("ddd", Br).TrimEnd('.'), marcacoes,
            d.MinutosTrabalhados > 0 ? Hm(d.MinutosTrabalhados) : "", d.Saldo == 0 ? "" : (d.Saldo > 0 ? "+" : "") + Hm(d.Saldo),
            d.Saldo < 0, obs, alerta, d.Data == DateOnly.FromDateTime(DateTime.Today));
    }

    private static string Hm(int minutos)
    {
        var m = Math.Abs(minutos);
        return $"{(minutos < 0 ? "-" : "")}{m / 60}h{m % 60:00}";
    }

    private static string Capitalizar(string s) => s.Length == 0 ? s : char.ToUpper(s[0], Br) + s[1..];
}
