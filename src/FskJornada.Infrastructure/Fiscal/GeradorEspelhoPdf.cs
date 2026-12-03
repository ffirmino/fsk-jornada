using System.Globalization;
using FskJornada.Application.Abstracoes;
using FskJornada.Application.Ponto;
using FskJornada.Calculo.Ponto;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Signatures;

namespace FskJornada.Infrastructure.Fiscal;

/// <summary>
/// Espelho de ponto em PDF (A4 deitado, uma página por pessoa) com o que o art. 84 da Portaria 671 pede:
/// empregador, trabalhador (nome, CPF, admissão, cargo), horário contratual, marcações com o tratamento
/// (incluída / desconsiderada), horas e ocorrências do dia, totais e o fechamento. Assinado em PAdES.
/// </summary>
internal sealed class GeradorEspelhoPdf(AssinadorDigital assinador) : IGeradorEspelhoPdf
{
    static GeradorEspelhoPdf() => FontesEmbutidas.Registrar();

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly XColor Escuro = XColor.FromArgb(31, 77, 69);
    private static readonly XColor Suave = XColor.FromArgb(95, 105, 110);
    private static readonly XColor Linha = XColor.FromArgb(220, 226, 224);

    public async Task<byte[]> GerarAsync(IReadOnlyList<EspelhoDto> espelhos, CancellationToken ct)
    {
        var doc = new PdfDocument();
        doc.Info.Title = "Espelhos de ponto" + (espelhos.Count > 0 ? " — " + espelhos[0].Competencia : "");
        doc.Info.Creator = "FSK Jornada";
        foreach (var e in espelhos) Pagina(doc, e);
        if (espelhos.Count == 0) doc.AddPage();

        DigitalSignatureHandler.ForDocument(doc, new AssinanteCmsEspelho(assinador), new DigitalSignatureOptions
        {
            Reason = "Espelhos de ponto do período",
            AppName = "FSK Jornada",
            PageIndex = 0,
            Rectangle = new XRect(0, 0, 0, 0), // assinatura invisível: o PDF inteiro fica assinado
        });
        using var ms = new MemoryStream();
        await doc.SaveAsync(ms);
        ct.ThrowIfCancellationRequested();
        return ms.ToArray();
    }

    private static void Pagina(PdfDocument doc, EspelhoDto e)
    {
        var p = doc.AddPage();
        p.Size = PageSize.A4;
        p.Orientation = PageOrientation.Landscape;
        using var g = XGraphics.FromPdfPage(p);
        var titulo = new XFont(FontesEmbutidas.Sans, 12, XFontStyleEx.Bold);
        var rot = new XFont(FontesEmbutidas.Sans, 6, XFontStyleEx.Bold);
        var txt = new XFont(FontesEmbutidas.Sans, 7.5, XFontStyleEx.Regular);
        var neg = new XFont(FontesEmbutidas.Sans, 7.5, XFontStyleEx.Bold);
        var peq = new XFont(FontesEmbutidas.Sans, 6.6, XFontStyleEx.Regular);
        var suave = new XSolidBrush(Suave);
        double m = 28, w = p.Width.Point - 2 * m, y = 26;
        var c = e.Colaborador;

        g.DrawString("ESPELHO DE PONTO", titulo, new XSolidBrush(Escuro), m, y + 10);
        var periodo = $"{e.De:dd/MM/yyyy} a {e.Ate:dd/MM/yyyy}";
        g.DrawString(periodo, neg, XBrushes.Black, new XRect(m, y, w, 12), XStringFormats.TopRight);
        y += 20;

        void Campo(double x, string r, string v, double largura)
        {
            g.DrawString(r.ToUpperInvariant(), rot, suave, x, y + 6);
            g.DrawString(Cortar(g, v, txt, largura - 6), txt, XBrushes.Black, x, y + 15);
        }
        Campo(m, "Empregador", c.Empresa, 300);
        Campo(m + 300, "CNPJ", Documento(c.Cnpj), 110);
        Campo(m + 410, "Estabelecimento", c.Estabelecimento, 200);
        Campo(m + 610, "Horário contratual", c.Jornada ?? "—", w - 610);
        y += 20;
        Campo(m, "Trabalhador", c.Nome, 300);
        Campo(m + 300, "CPF", Documento(c.Cpf), 110);
        Campo(m + 410, "Admissão", c.Admissao.ToString("dd/MM/yyyy", Br), 80);
        Campo(m + 490, "Matrícula", c.Matricula ?? "—", 120);
        Campo(m + 610, "Cargo", c.Cargo ?? "—", w - 610);
        y += 24;

        // Colunas
        double[] larg = [44, 92, 214, 52, 52, 48, 60, 50, 0];
        larg[^1] = w - larg.Take(larg.Length - 1).Sum();
        string[] cab = ["Dia", "Previsto", "Marcações", "Trabalhado", "Extras", "Noturno", "Falta/atraso", "Saldo", "Ocorrências"];
        g.DrawRectangle(new XSolidBrush(Escuro), m, y, w, 13);
        var x0 = m;
        for (var i = 0; i < cab.Length; i++)
        {
            g.DrawString(cab[i].ToUpperInvariant(), rot, XBrushes.White, new XRect(x0 + 3, y + 3.5, larg[i] - 6, 8), i is >= 3 and <= 7 ? XStringFormats.TopRight : XStringFormats.TopLeft);
            x0 += larg[i];
        }
        y += 13;

        if (e.SemJornada)
        {
            g.DrawString("Sem jornada vinculada: não há como apurar este período.", txt, XBrushes.Black, m + 4, y + 14);
            y += 20;
        }

        var alt = 11.6;
        var listra = new XSolidBrush(XColor.FromArgb(246, 248, 247));
        var n = 0;
        foreach (var d in e.Dias)
        {
            if (n++ % 2 == 1) g.DrawRectangle(listra, m, y, w, alt);
            var cel = new string[]
            {
                d.Data.ToString("dd ", Br) + d.Data.ToString("ddd", Br).TrimEnd('.'),
                Previsto(d),
                string.Join("  ", d.Marcacoes.OrderBy(x => x.Local).Select(Marcacao)),
                H(d.MinutosTrabalhados), H(d.HeUtil + d.HeDescanso), H(d.NoturnoFicto), H(d.Falta + d.Atraso), Saldo(d.Saldo),
                string.Join("; ", d.Ocorrencias.Select(o => o.Descricao)),
            };
            x0 = m;
            for (var i = 0; i < cel.Length; i++)
            {
                var f = i == 0 ? neg : i == 8 ? peq : txt;
                g.DrawString(Cortar(g, cel[i], f, larg[i] - 6), f, i == 7 && d.Saldo < 0 ? XBrushes.DarkRed : XBrushes.Black,
                    new XRect(x0 + 3, y + 2.2, larg[i] - 6, alt), i is >= 3 and <= 7 ? XStringFormats.TopRight : XStringFormats.TopLeft);
                x0 += larg[i];
            }
            y += alt;
        }
        g.DrawLine(new XPen(Linha, 0.6), m, y, m + w, y);
        y += 8;

        if (e.Totais is { } t)
        {
            var totais = new (string, string)[]
            {
                ("Previsto", H(t.MinutosPrevistos)), ("Trabalhado", H(t.MinutosTrabalhados)), ($"Extras {t.PercHeUtil}%", H(t.HeUtil)),
                ($"Extras {t.PercHeDescanso}%", H(t.HeDescanso)), ("Noturno (ficto)", H(t.NoturnoFicto)), ("Faltas", $"{t.FaltasDias} d · {H(t.FaltasMinutos)}"),
                ("Atrasos", H(t.Atrasos)), ("DSR perdidos", t.DsrPerdidos.ToString(Br)), ("Abonos", H(t.Abonos)), ("Saldo", Saldo(t.Saldo)),
            };
            var lw = w / totais.Length;
            for (var i = 0; i < totais.Length; i++)
            {
                g.DrawString(totais[i].Item1.ToUpperInvariant(), rot, suave, m + i * lw, y + 6);
                g.DrawString(totais[i].Item2 == "" ? "0h00" : totais[i].Item2, neg, XBrushes.Black, m + i * lw, y + 16);
            }
            y += 24;
        }

        var rodape = e.Periodo.Status.ToString() == "Fechado"
            ? $"Período fechado em {e.Periodo.FechadoEm?.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy HH:mm} · fechamento nº {e.Periodo.NumeroFechamento} · hash {e.Periodo.HashFechamento?[..16]}…"
            : "Período em aberto: números sujeitos a ajuste.";
        g.DrawString(rodape + "   Legenda: i = incluída por ajuste · (x) = desconsiderada por ajuste · * = sem internet", peq, suave, m, y + 4);

        var ya = p.Height.Point - 34;
        var pen = new XPen(XColors.Black, 0.5);
        g.DrawLine(pen, m, ya, m + 240, ya);
        g.DrawLine(pen, m + w - 240, ya, m + w, ya);
        g.DrawString("Assinatura do empregado", peq, suave, m, ya + 9);
        g.DrawString("Assinatura do empregador", peq, suave, m + w - 240, ya + 9);
        g.DrawString($"Gerado em {e.GeradoEm.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy HH:mm} · FSK Jornada", peq, suave,
            new XRect(m, ya + 2, w, 10), XStringFormats.TopCenter);
    }

    private static string Marcacao(MarcacaoApurada m)
    {
        var h = m.Local.ToString("HH:mm", Br);
        return m.Origem switch
        {
            OrigemMarcacao.Incluida => h + "i",
            OrigemMarcacao.Desconsiderada => "(" + h + "x)",
            _ => m.Offline ? h + "*" : h,
        };
    }

    private static string Previsto(DiaApurado d) => d.Previsto is { } p
        ? p.TemIntervalo ? $"{p.Entrada:HH\\:mm}–{p.Saida:HH\\:mm} int. {p.SaidaIntervalo:HH\\:mm}" : $"{p.Entrada:HH\\:mm}–{p.Saida:HH\\:mm}"
        : d.Feriado ?? d.Tipo switch { TipoDia.Dsr => "DSR", TipoDia.Folga => "Folga", TipoDia.Feriado => "Feriado", _ => "" };

    private static string H(int min) => min == 0 ? "" : $"{min / 60}h{min % 60:00}";
    private static string Saldo(int min) => min == 0 ? "" : (min > 0 ? "+" : "−") + H(Math.Abs(min));

    private static string Cortar(XGraphics g, string s, XFont f, double largura)
    {
        if (string.IsNullOrEmpty(s) || g.MeasureString(s, f).Width <= largura) return s ?? "";
        while (s.Length > 1 && g.MeasureString(s + "…", f).Width > largura) s = s[..^1];
        return s + "…";
    }

    private static string Documento(string s)
    {
        var d = new string(s.Where(char.IsAsciiDigit).ToArray());
        return d.Length switch
        {
            11 => $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}",
            14 => $"{d[..2]}.{d[2..5]}.{d[5..8]}/{d[8..12]}-{d[12..]}",
            _ => s,
        };
    }

    private sealed class AssinanteCmsEspelho(AssinadorDigital assinador) : IDigitalSigner
    {
        private int? _tamanho;
        public string CertificateName => assinador.Certificado.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false);
        public Task<int> GetSignatureSizeAsync() => Task.FromResult(_tamanho ??= assinador.AssinarDestacado([0]).Length + 512);

        public Task<byte[]> GetSignatureAsync(Stream stream)
        {
            var dados = new byte[stream.Length];
            if (stream.Read(dados, 0, dados.Length) != dados.Length) throw new InvalidOperationException("Leitura incompleta do PDF para assinar.");
            return Task.FromResult(assinador.AssinarDestacado(dados));
        }
    }
}
