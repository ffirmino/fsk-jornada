using System.Net;
using FskJornada.Domain.Core;

namespace FskJornada.Application.Comum;

/// <summary>Moldura HTML comum dos e-mails, com as cores da empresa (ou as da FSK, quando não há empresa).</summary>
internal static class ModeloEmail
{
    private const string PrimariaPadrao = "#1f4d45";
    private const string DestaquePadrao = "#d4a62a";

    public static string Moldura(Tenant empresa, string corpo) => Moldura(empresa.TemaPrimaria, corpo);

    /// <summary>E-mails que não são de uma empresa, como a troca de senha.</summary>
    public static string Moldura(string corpo) => Moldura((string?)null, corpo);

    public static string Botao(Tenant empresa, string link, string texto) => Botao(empresa.TemaDestaque, link, texto);

    public static string Botao(string link, string texto) => Botao((string?)null, link, texto);

    public static string H(string s) => WebUtility.HtmlEncode(s);

    private static string Moldura(string? primaria, string corpo) => $"""
        <div style="font-family:Segoe UI,Arial,sans-serif;background:#eef3f1;padding:32px">
          <div style="max-width:520px;margin:0 auto;background:#fff;border-radius:20px;overflow:hidden">
            <div style="background:{primaria ?? PrimariaPadrao};color:#fff;padding:22px 28px;font-weight:700;font-size:18px">FSK Jornada</div>
            <div style="padding:24px 28px;color:#1d2a2e;font-size:15px;line-height:1.5">{corpo}</div>
          </div>
        </div>
        """;

    private static string Botao(string? destaque, string link, string texto) =>
        $"""<p style="margin:24px 0"><a href="{H(link)}" style="background:{destaque ?? DestaquePadrao};color:#1d2a2e;text-decoration:none;font-weight:700;padding:12px 24px;border-radius:999px;display:inline-block">{texto}</a></p>""";
}
