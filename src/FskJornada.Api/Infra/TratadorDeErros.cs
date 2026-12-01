using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Comum;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Api.Infra;

/// <summary>Converte exceções conhecidas em ProblemDetails (RFC 9457) com um "codigo" estável
/// que o portal usa para mensagens. O resto vira 500 sem vazar detalhes.</summary>
public sealed class TratadorDeErros(IProblemDetailsService problemDetails, ILogger<TratadorDeErros> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        var (status, titulo, codigo) = ex switch
        {
            DomainException { Codigo: "nao_encontrado" } d => (StatusCodes.Status404NotFound, d.Message, d.Codigo),
            DomainException d => (StatusCodes.Status422UnprocessableEntity, d.Message, d.Codigo),
            AcessoNegadoException a => (a.Status, a.Message, a.Codigo),
            TenantNaoInformadoException => (StatusCodes.Status400BadRequest, ex.Message, "tenant_nao_informado"),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict,
                "O registro foi alterado por outra pessoa. Recarregue e tente de novo.", "conflito_concorrencia"),
            _ => (0, string.Empty, string.Empty),
        };
        if (status == 0)
        {
            log.LogError(ex, "Erro não tratado em {Path}", http.Request.Path);
            return false;
        }

        http.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = ex,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = titulo,
                Extensions = { ["codigo"] = codigo },
            },
        });
    }
}
