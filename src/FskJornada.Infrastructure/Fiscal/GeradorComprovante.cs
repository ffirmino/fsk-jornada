using System.Globalization;
using System.Reflection;
using FskJornada.Application.Abstracoes;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Signatures;

namespace FskJornada.Infrastructure.Fiscal;

/// <summary>
/// Comprovante de Registro de Ponto do Trabalhador (art. 79 da Portaria 671) em PDF A6, assinado em PAdES:
/// a assinatura CMS fica dentro do próprio PDF, sobre o ByteRange do arquivo.
/// </summary>
internal sealed class GeradorComprovante(AssinadorDigital assinador) : IGeradorComprovante
{
    static GeradorComprovante() => FontesEmbutidas.Registrar();

    public async Task<byte[]> GerarAsync(DadosComprovante d, CancellationToken ct)
    {
        var doc = new PdfDocument();
        doc.Info.Title = "Comprovante de Registro de Ponto do Trabalhador";
        doc.Info.Author = d.Programa;
        doc.Info.Creator = d.Programa;
        var pagina = doc.AddPage();
        pagina.Width = XUnit.FromMillimeter(105);
        pagina.Height = XUnit.FromMillimeter(148);

        var fuso = TimeZoneInfo.FindSystemTimeZoneById(d.Fuso);
        var quando = TimeZoneInfo.ConvertTime(d.DataHora, fuso);
        var gravado = TimeZoneInfo.ConvertTime(d.Gravacao, fuso);
        var br = CultureInfo.GetCultureInfo("pt-BR");

        using (var g = XGraphics.FromPdfPage(pagina))
        {
            var titulo = new XFont(FontesEmbutidas.Sans, 10.5, XFontStyleEx.Bold);
            var rotulo = new XFont(FontesEmbutidas.Sans, 6.5, XFontStyleEx.Bold);
            var texto = new XFont(FontesEmbutidas.Sans, 8.5, XFontStyleEx.Regular);
            var grande = new XFont(FontesEmbutidas.Sans, 20, XFontStyleEx.Bold);
            var mono = new XFont(FontesEmbutidas.Mono, 7.2, XFontStyleEx.Regular);
            var cinza = new XSolidBrush(XColor.FromArgb(90, 98, 104));
            double x = 18, largura = pagina.Width.Point - 36, y = 26;

            g.DrawString("COMPROVANTE DE REGISTRO DE", titulo, XBrushes.Black, new XRect(x, y, largura, 12), XStringFormats.TopCenter);
            g.DrawString("PONTO DO TRABALHADOR", titulo, XBrushes.Black, new XRect(x, y + 13, largura, 12), XStringFormats.TopCenter);
            y += 34;
            g.DrawLine(new XPen(XColors.Black, 0.6), x, y, x + largura, y);
            y += 8;

            void Campo(string r, string v)
            {
                g.DrawString(r.ToUpperInvariant(), rotulo, cinza, x, y + 6);
                y += 8;
                foreach (var linha in Quebrar(g, v, texto, largura))
                {
                    g.DrawString(linha, texto, XBrushes.Black, x, y + 8);
                    y += 10.5;
                }
                y += 3;
            }

            Campo("Empregador", d.Empregador);
            Campo(Digitos(d.DocumentoEmpregador).Length == 11 ? "CPF" : "CNPJ", Documento(d.DocumentoEmpregador)
                + (string.IsNullOrWhiteSpace(d.CaepfOuCno) ? "" : "   ·   CAEPF/CNO " + d.CaepfOuCno));
            Campo("Local da prestação de serviço", d.Local);
            Campo("REP-P · registro no INPI", (string.IsNullOrWhiteSpace(d.NumeroInpi) ? "(a registrar)" : d.NumeroInpi) + "   ·   " + d.Programa);
            Campo("Trabalhador", d.Trabalhador);
            Campo("CPF", Documento(d.Cpf));

            y += 2;
            g.DrawString(quando.ToString("HH:mm", br), grande, XBrushes.Black, new XRect(x, y, largura, 24), XStringFormats.TopCenter);
            y += 25;
            g.DrawString(quando.ToString("dddd, dd 'de' MMMM 'de' yyyy", br) + "  ·  " + Offset(quando.Offset), texto, XBrushes.Black,
                new XRect(x, y, largura, 11), XStringFormats.TopCenter);
            y += 16;

            Campo("NSR", d.Nsr.ToString("000000000", CultureInfo.InvariantCulture)
                + (d.Offline ? "   ·   registrada sem internet, gravada em " + gravado.ToString("dd/MM/yyyy HH:mm", br) : ""));
            g.DrawString("CÓDIGO HASH (SHA-256)", rotulo, cinza, x, y + 6);
            y += 9;
            g.DrawString(d.Hash[..32], mono, XBrushes.Black, x, y + 7);
            g.DrawString(d.Hash[32..], mono, XBrushes.Black, x, y + 16);
        }

        var opcoes = new DigitalSignatureOptions
        {
            Reason = "Comprovante de Registro de Ponto do Trabalhador",
            Location = d.Local,
            AppName = d.Programa,
            ContactInfo = d.Empregador,
            PageIndex = 0,
            // Retângulo da assinatura em coordenadas do PDF (origem embaixo, à esquerda).
            Rectangle = new XRect(18, 16, pagina.Width.Point - 36, 44),
            AppearanceHandler = new AparenciaAssinatura(assinador.Certificado.GetNameInfo(
                System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false), DateTimeOffset.UtcNow, fuso),
        };
        DigitalSignatureHandler.ForDocument(doc, new AssinanteCms(assinador), opcoes);
        using var ms = new MemoryStream();
        await doc.SaveAsync(ms);
        ct.ThrowIfCancellationRequested();
        return ms.ToArray();
    }

    private static IEnumerable<string> Quebrar(XGraphics g, string texto, XFont fonte, double largura)
    {
        var atual = "";
        foreach (var palavra in (texto ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var teste = atual.Length == 0 ? palavra : atual + " " + palavra;
            if (g.MeasureString(teste, fonte).Width > largura && atual.Length > 0) { yield return atual; atual = palavra; }
            else atual = teste;
        }
        yield return atual.Length == 0 ? "—" : atual;
    }

    private static string Digitos(string s) => new(s.Where(char.IsAsciiDigit).ToArray());

    private static string Documento(string s)
    {
        var d = Digitos(s);
        return d.Length switch
        {
            11 => $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}",
            14 => $"{d[..2]}.{d[2..5]}.{d[5..8]}/{d[8..12]}-{d[12..]}",
            _ => s,
        };
    }

    private static string Offset(TimeSpan o) => "UTC" + (o < TimeSpan.Zero ? "-" : "+") + o.Duration().ToString(@"hh\:mm", CultureInfo.InvariantCulture);

    /// <summary>Selo visível da assinatura, em português.</summary>
    private sealed class AparenciaAssinatura(string titular, DateTimeOffset quando, TimeZoneInfo fuso)
        : PdfSharp.Pdf.Annotations.IAnnotationAppearanceHandler
    {
        public void DrawAppearance(XGraphics g, XRect r)
        {
            var negrito = new XFont(FontesEmbutidas.Sans, 6.8, XFontStyleEx.Bold);
            var fonte = new XFont(FontesEmbutidas.Sans, 6.3, XFontStyleEx.Regular);
            var cor = XColor.FromArgb(31, 77, 69);
            // O gráfico já é o próprio selo: coordenadas a partir de 0,0.
            g.DrawRectangle(new XPen(cor, 0.7), new XSolidBrush(XColor.FromArgb(240, 246, 244)), 0.5, 0.5, r.Width - 1, r.Height - 1);
            const double x = 6;
            g.DrawString("Documento assinado digitalmente", negrito, new XSolidBrush(cor), x, 11);
            g.DrawString(titular, fonte, XBrushes.Black, x, 21);
            g.DrawString("Em " + TimeZoneInfo.ConvertTime(quando, fuso).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)
                         + " · PAdES · SHA-256", fonte, XBrushes.Black, x, 30);
            g.DrawString("Confira em qualquer leitor de PDF (painel de assinaturas).", fonte, XBrushes.Gray, x, 39);
        }
    }

    /// <summary>Entrega ao PDFsharp a assinatura CMS feita pelo nosso assinador.</summary>
    private sealed class AssinanteCms(AssinadorDigital assinador) : IDigitalSigner
    {
        private int? _tamanho;
        public string CertificateName => assinador.Certificado.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false);

        public Task<int> GetSignatureSizeAsync()
        {
            // Mede uma assinatura real e deixa folga para o horário e variações de codificação.
            _tamanho ??= assinador.AssinarDestacado([0]).Length + 512;
            return Task.FromResult(_tamanho.Value);
        }

        public async Task<byte[]> GetSignatureAsync(Stream stream)
        {
            // O stream do ByteRange só lê tudo de uma vez (offset 0, tamanho = Length); não aceita Seek.
            var dados = new byte[stream.Length];
            var lidos = stream.Read(dados, 0, dados.Length);
            if (lidos != dados.Length) throw new InvalidOperationException("Leitura incompleta do PDF para assinar.");
            await Task.CompletedTask;
            return assinador.AssinarDestacado(dados);
        }
    }
}

/// <summary>Fontes dentro do assembly (Liberation, licença SIL OFL 1.1): o PDF sai igual em qualquer servidor.</summary>
internal sealed class FontesEmbutidas : IFontResolver
{
    public const string Sans = "FSK Sans";
    public const string Mono = "FSK Mono";
    private static readonly object Trava = new();
    private static bool _registrado;

    public static void Registrar()
    {
        lock (Trava)
        {
            if (_registrado) return;
            if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.FontResolver = new FontesEmbutidas();
            _registrado = true;
        }
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) =>
        familyName == Mono ? new FontResolverInfo("LiberationMono-Regular")
        : new FontResolverInfo(bold ? "LiberationSans-Bold" : "LiberationSans-Regular");

    public byte[]? GetFont(string faceName)
    {
        var asm = Assembly.GetExecutingAssembly();
        var nome = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(faceName + ".ttf", StringComparison.Ordinal));
        if (nome is null) return null;
        using var s = asm.GetManifestResourceStream(nome)!;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }
}
