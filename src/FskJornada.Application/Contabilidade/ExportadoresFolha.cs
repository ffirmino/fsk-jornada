using System.Globalization;
using System.Text;
using FskJornada.Application.Relatorios;
using FskJornada.Domain.Contabilidade;

namespace FskJornada.Application.Contabilidade;

/// <summary>Arquivo de importação de eventos gerado para o sistema de folha do escritório.</summary>
public sealed record ArquivoEventos(string Nome, byte[] Conteudo, int Lancamentos, IReadOnlyList<string> Avisos);

/// <summary>
/// Um exportador por sistema de folha (Strategy). Recebe a folha do mês já apurada e a configuração do
/// escritório (códigos de rubrica, formato das horas) e devolve o arquivo que o sistema importa.
/// Para acrescentar um sistema (Fortes, Alterdata, Questor…), basta uma nova implementação.
/// </summary>
public interface IExportadorFolha
{
    SistemaFolha Sistema { get; }
    ArquivoEventos Gerar(FolhaDto folha, ConfiguracaoContabilidade cfg);
}

/// <summary>Quantidade de cada evento na linha da folha e se é hora (minutos) ou dia.</summary>
public static class EventosDaFolha
{
    public static readonly IReadOnlyList<(EventoFolha Evento, string Nome, bool Horas)> Todos =
    [
        (EventoFolha.HoraExtra50, "Horas extras 50%", true),
        (EventoFolha.HoraExtra100, "Horas extras 100%", true),
        (EventoFolha.AdicionalNoturno, "Adicional noturno (horas fictas)", true),
        (EventoFolha.FaltasDias, "Faltas (dias)", false),
        (EventoFolha.FaltasHoras, "Faltas (horas)", true),
        (EventoFolha.Atrasos, "Atrasos", true),
        (EventoFolha.DsrPerdidos, "DSR perdido (dias)", false),
        (EventoFolha.BancoPagar, "Banco de horas: pagar", true),
        (EventoFolha.BancoDescontar, "Banco de horas: descontar", true),
    ];

    public static int Quantidade(LinhaFolha l, EventoFolha e) => e switch
    {
        EventoFolha.HoraExtra50 => l.HoraExtra50,
        EventoFolha.HoraExtra100 => l.HoraExtra100,
        EventoFolha.AdicionalNoturno => l.Noturno,
        EventoFolha.FaltasDias => l.FaltasDias,
        EventoFolha.FaltasHoras => l.FaltasHoras,
        EventoFolha.Atrasos => l.Atrasos,
        EventoFolha.DsrPerdidos => l.DsrPerdidos,
        EventoFolha.BancoPagar => l.BancoPagar,
        EventoFolha.BancoDescontar => l.BancoDescontar,
        _ => 0,
    };

    public static string Horas(int minutos) => $"{minutos / 60}:{minutos % 60:00}";
}

/// <summary>CSV genérico (;) com um lançamento por linha: serve para qualquer escritório importar ou digitar.</summary>
public sealed class ExportadorGenerico : IExportadorFolha
{
    public SistemaFolha Sistema => SistemaFolha.Generico;

    public ArquivoEventos Gerar(FolhaDto folha, ConfiguracaoContabilidade cfg)
    {
        var rubricas = cfg.MapaRubricas;
        var sb = new StringBuilder("Matrícula;CPF;Colaborador;Evento;Rubrica;Quantidade;Unidade;Minutos\r\n");
        var n = 0;
        foreach (var l in folha.Linhas)
            foreach (var (e, nome, horas) in EventosDaFolha.Todos)
            {
                var q = EventosDaFolha.Quantidade(l, e);
                if (q == 0) continue;
                sb.Append(Csv(l.Matricula)).Append(';').Append(l.Cpf).Append(';').Append(Csv(l.Colaborador)).Append(';').Append(nome).Append(';')
                  .Append(Csv(rubricas.GetValueOrDefault(e))).Append(';').Append(horas ? EventosDaFolha.Horas(q) : q.ToString(CultureInfo.InvariantCulture))
                  .Append(';').Append(horas ? "horas" : "dias").Append(';').Append(horas ? q : 0).Append("\r\n");
                n++;
            }
        return new ArquivoEventos($"eventos-{folha.Competencia}.csv", [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())], n, []);
    }

    private static string Csv(string? s) => s is null ? "" : s.Contains(';') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}

/// <summary>
/// Domínio Folha (Thomson Reuters): Utilitários › Importação › de Arquivo Texto › de Lançamentos.
/// Registro "10" de 48 posições: 10 + empregado(10) + competência AAAAMM + rubrica(9) + tipo do processo(2, 11 = mensal)
/// + valor(9, duas casas implícitas) + empresa(10). Horas como 10,30 (horas e minutos) ou 10,50 (decimal),
/// conforme o parâmetro "Lançamento de horas" da empresa no Domínio.
/// </summary>
public sealed class ExportadorDominio : IExportadorFolha
{
    public const string ProcessoMensal = "11";
    public SistemaFolha Sistema => SistemaFolha.Dominio;

    public ArquivoEventos Gerar(FolhaDto folha, ConfiguracaoContabilidade cfg)
    {
        var rubricas = cfg.MapaRubricas;
        var avisos = new List<string>();
        if (string.IsNullOrEmpty(cfg.CodigoEmpresa)) avisos.Add("Sem o código da empresa no Domínio: o campo Empresa saiu com zeros.");
        foreach (var (e, nome, _) in EventosDaFolha.Todos)
            if (!rubricas.ContainsKey(e) && folha.Linhas.Any(l => EventosDaFolha.Quantidade(l, e) != 0))
                avisos.Add($"{nome}: sem rubrica configurada, não entrou no arquivo.");

        var comp = folha.Competencia.Replace("-", "");
        var empresa = Num(cfg.CodigoEmpresa, 10);
        var sb = new StringBuilder();
        var n = 0;
        foreach (var l in folha.Linhas)
        {
            var codigo = new string((l.Matricula ?? "").Where(char.IsAsciiDigit).ToArray());
            if (codigo.Length is 0 or > 10)
            {
                if (EventosDaFolha.Todos.Any(t => rubricas.ContainsKey(t.Evento) && EventosDaFolha.Quantidade(l, t.Evento) != 0))
                    avisos.Add($"{l.Colaborador}: sem matrícula numérica (código do empregado no Domínio); não entrou no arquivo.");
                continue;
            }
            foreach (var (e, _, horas) in EventosDaFolha.Todos)
            {
                var q = EventosDaFolha.Quantidade(l, e);
                if (q == 0 || !rubricas.TryGetValue(e, out var rubrica)) continue;
                var valor = horas ? ValorHoras(q, cfg.FormatoHoras) : q * 100;
                sb.Append("10").Append(Num(codigo, 10)).Append(comp).Append(Num(rubrica, 9)).Append(ProcessoMensal)
                  .Append(Num(valor.ToString(CultureInfo.InvariantCulture), 9)).Append(empresa).Append("\r\n");
                n++;
            }
        }
        return new ArquivoEventos($"dominio-lancamentos-{folha.Competencia}.txt", Encoding.Latin1.GetBytes(sb.ToString()), n, avisos);
    }

    /// <summary>Valor com duas casas implícitas: 10h30 = 1030 (horas e minutos) ou 1050 (decimal).</summary>
    public static long ValorHoras(int minutos, FormatoHorasFolha formato) => formato == FormatoHorasFolha.Decimal
        ? (long)Math.Round(minutos * 100m / 60m, MidpointRounding.AwayFromZero)
        : minutos / 60 * 100L + minutos % 60;

    private static string Num(string? valor, int tamanho)
    {
        var d = new string((valor ?? "").Where(char.IsAsciiDigit).ToArray());
        return d.Length > tamanho ? d[^tamanho..] : d.PadLeft(tamanho, '0');
    }
}
