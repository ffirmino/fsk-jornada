using FskJornada.Api.Infra;
using FskJornada.Application.Plataforma;
using FskJornada.Domain.Core;
using Microsoft.Extensions.Caching.Memory;

namespace FskJornada.Api.Endpoints;

/// <summary>Painel da plataforma (FSK): empresas, teste, ativação, suspensão e cancelamento.</summary>
public static class PlataformaEndpoints
{
    public static RouteGroupBuilder MapPlataforma(this RouteGroupBuilder api)
    {
        var p = api.MapGroup("/plataforma").WithTags("Plataforma").RequireAuthorization(Permissoes.SistemaAdministrar);
        p.MapGet("/empresas", async (AssinaturasCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.PainelAsync(ct)))
            .WithSummary("Empresas com situação da assinatura, dias de teste, colaboradores ativos e valor mensal");
        p.MapPost("/empresas", async (NovaEmpresa cmd, AssinaturasCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.CriarEmpresaAsync(cmd, ct)))
            .WithSummary("Cria a empresa em teste (60 dias por padrão) e convida o primeiro administrador");
        p.MapGet("/empresas/{id:guid}/historico", async (Guid id, AssinaturasCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.HistoricoAsync(id, ct)));

        p.MapPost("/empresas/{id:guid}/teste", async (Guid id, DiasTeste cmd, AssinaturasCasosDeUso uc, IMemoryCache c, CancellationToken ct) =>
            Limpar(c, id, await uc.IniciarTesteAsync(id, cmd, ct))).WithSummary("Inicia (ou recomeça) o período de teste");
        p.MapPost("/empresas/{id:guid}/estender", async (Guid id, DiasTeste cmd, AssinaturasCasosDeUso uc, IMemoryCache c, CancellationToken ct) =>
            Limpar(c, id, await uc.EstenderTesteAsync(id, cmd, ct))).WithSummary("Mais dias de teste");
        p.MapPost("/empresas/{id:guid}/ativar", async (Guid id, AtivarPlano cmd, AssinaturasCasosDeUso uc, IMemoryCache c, CancellationToken ct) =>
            Limpar(c, id, await uc.AtivarAsync(id, cmd, ct))).WithSummary("Ativa o plano (preço combinado opcional)");
        p.MapPost("/empresas/{id:guid}/suspender", async (Guid id, MotivoAssinatura cmd, AssinaturasCasosDeUso uc, IMemoryCache c, CancellationToken ct) =>
            Limpar(c, id, await uc.SuspenderAsync(id, cmd, ct))).WithSummary("Só leitura (o ponto continua)");
        p.MapPost("/empresas/{id:guid}/reativar", async (Guid id, AssinaturasCasosDeUso uc, IMemoryCache c, CancellationToken ct) =>
            Limpar(c, id, await uc.ReativarAsync(id, ct)));
        p.MapPost("/empresas/{id:guid}/cancelar", async (Guid id, MotivoAssinatura cmd, AssinaturasCasosDeUso uc, IMemoryCache c, CancellationToken ct) =>
            Limpar(c, id, await uc.CancelarAsync(id, cmd, ct))).WithSummary("Cancela: ninguém entra; os dados ficam guardados");

        api.MapGet("/assinatura", async (AssinaturasCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.MinhaAsync(ct)))
            .WithTags("Plataforma").RequireAuthorization().WithSummary("Situação da assinatura da própria empresa (aviso de teste e bloqueio)");
        return api;
    }

    private static Microsoft.AspNetCore.Http.HttpResults.Ok<EmpresaPlataformaDto> Limpar(IMemoryCache cache, Guid id, EmpresaPlataformaDto dto)
    {
        cache.Remove(BloqueioAssinatura.Chave(id));
        return TypedResults.Ok(dto);
    }
}
