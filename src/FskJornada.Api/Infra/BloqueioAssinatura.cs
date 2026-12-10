using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FskJornada.Api.Infra;

/// <summary>
/// Empresa com teste vencido, suspensa ou cancelada fica só com leitura: qualquer gravação é recusada com 403
/// (codigo "assinatura_bloqueada"), menos o que o funcionário precisa para registrar o ponto (login, marcação,
/// dispositivo, aceite do espelho). O administrador da plataforma não é bloqueado. A situação fica 30 s em cache.
/// </summary>
public sealed class BloqueioAssinatura(RequestDelegate proximo, IMemoryCache cache)
{
    private static readonly string[] Liberados =
        ["/api/v1/auth/", "/api/v1/marcacoes", "/api/v1/dispositivos", "/api/v1/aceites", "/api/v1/pacotes", "/api/v1/convites/"];

    public static string Chave(Guid tenantId) => $"assinatura:{tenantId:N}";

    public async Task InvokeAsync(HttpContext http)
    {
        var caminho = http.Request.Path.Value ?? "";
        if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || HttpMethods.IsOptions(http.Request.Method)
            || !caminho.StartsWith("/api/v1/", StringComparison.OrdinalIgnoreCase)
            || http.User.Identity?.IsAuthenticated != true
            || http.User.HasClaim(ClaimsJornada.SuperAdmin, "1")
            || Liberados.Any(l => caminho.StartsWith(l, StringComparison.OrdinalIgnoreCase))
            || !Guid.TryParse(http.User.FindFirst(ClaimsJornada.Tenant)?.Value, out var tenantId))
        {
            await proximo(http);
            return;
        }

        var bloqueio = await cache.GetOrCreateAsync(Chave(tenantId), async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
            var db = http.RequestServices.GetRequiredService<IJornadaDbContext>();
            var a = await db.Assinaturas.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenantId, http.RequestAborted);
            if (a is null) return null;
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")));
            if (!a.Bloqueada(hoje)) return null;
            return a.Situacao switch
            {
                SituacaoAssinatura.Suspensa => "A assinatura desta empresa está suspensa: o sistema está só com leitura. O ponto continua funcionando. Fale com a FSK.",
                SituacaoAssinatura.Cancelada => "A assinatura desta empresa foi cancelada.",
                _ => $"O período de teste terminou em {a.TesteFim:dd/MM/yyyy}: o sistema está só com leitura até o plano ser ativado. O ponto continua funcionando.",
            };
        });

        if (bloqueio is null)
        {
            await proximo(http);
            return;
        }

        http.Response.StatusCode = StatusCodes.Status403Forbidden;
        await http.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = 403, Title = "Sistema só com leitura", Detail = bloqueio,
            Extensions = { ["codigo"] = "assinatura_bloqueada" },
        }, options: null, contentType: "application/problem+json");
    }
}
