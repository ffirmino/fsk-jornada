using System.Net;
using FskJornada.Domain.Core;

namespace FskJornada.Application.Comum;

/// <summary>Moldura HTML comum dos e-mails, com as cores da empresa.</summary>
internal static class ModeloEmail
{
    public static string Moldura(Tenant empresa, string corpo) => $"""
        <div style="font-family:Segoe UI,Arial,sans-serif;background:#eef3f1;padding:32px">
          <div style="max-width:520px;margin:0 auto;background:#fff;border-radius:20px;overflow:hidden">
            <div style="background:{empresa.TemaPrimaria ?? "#1f4d45"};color:#fff;padding:22px 28px;font-weight:700;font-size:18px">FSK Jornada</div>
            <div style="padding:24px 28px;color:#1d2a2e;font-size:15px;line-height:1.5">{corpo}</div>
          </div>
        </div>
        """;

    public static string Botao(Tenant empresa, string link, string texto) =>
        $"""<p style="margin:24px 0"><a href="{H(link)}" style="background:{empresa.TemaDestaque ?? "#d4a62a"};color:#1d2a2e;text-decoration:none;font-weight:700;padding:12px 24px;border-radius:999px;display:inline-block">{texto}</a></p>""";

    public static string H(string s) => WebUtility.HtmlEncode(s);
}
