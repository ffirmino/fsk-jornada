using FskJornada.Application.Ponto;
using FskJornada.Application.Relatorios;
using FskJornada.Domain.Core;

namespace FskJornada.Api.Endpoints;

public static class RelatorioEndpoints
{
    public static RouteGroupBuilder MapRelatoriosEBanco(this RouteGroupBuilder api)
    {
        var rel = api.MapGroup("/relatorios").WithTags("Relatórios").RequireAuthorization(Permissoes.PeriodoFechar);
        rel.MapGet("/folha", async (string? competencia, RelatoriosCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.FolhaAsync(competencia, ct)))
            .WithSummary("Resumo da folha do mês por pessoa (HE 50/100, noturno, faltas, atrasos, DSR, abonos, banco)");
        rel.MapGet("/folha.csv", async (string? competencia, RelatoriosCasosDeUso uc, CancellationToken ct) =>
        {
            var (c, n) = await uc.FolhaCsvAsync(competencia, ct);
            return TypedResults.File(c, "text/csv; charset=utf-8", n);
        });
        rel.MapGet("/ocorrencias", async (string? competencia, RelatoriosCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.OcorrenciasAsync(competencia, ct)));
        rel.MapGet("/ocorrencias.csv", async (string? competencia, RelatoriosCasosDeUso uc, CancellationToken ct) =>
        {
            var (c, n) = await uc.OcorrenciasCsvAsync(competencia, ct);
            return TypedResults.File(c, "text/csv; charset=utf-8", n);
        });

        var banco = api.MapGroup("/banco-horas").WithTags("Banco de horas");
        banco.MapGet("/", async (Guid? colaboradorId, BancoHorasCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.ExtratoAsync(colaboradorId, EspelhoEndpoints.Escopo(http.User), ct)))
            .RequireAuthorization(Permissoes.EspelhoProprio).WithSummary("Extrato do banco (o próprio, ou de alguém no seu escopo de espelho)");
        banco.MapGet("/painel", async (BancoHorasCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.PainelAsync(ct)))
            .RequireAuthorization(Permissoes.PeriodoFechar).WithSummary("Saldos de todos, a vencer em 30 dias, próximo vencimento");
        banco.MapPost("/lancamentos", async (LancarBanco cmd, BancoHorasCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.LancarAsync(cmd, ct)))
            .RequireAuthorization(Permissoes.PeriodoFechar).WithSummary("Pagamento, Desconto ou Ajuste (minutos; ajuste aceita negativo)");
        banco.MapGet("/configuracao", async (BancoHorasCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ConfiguracaoAsync(ct)))
            .RequireAuthorization(Permissoes.EspelhoProprio);
        banco.MapPut("/configuracao", async (ConfiguracaoBancoDto cmd, BancoHorasCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ConfigurarAsync(cmd, ct)))
            .RequireAuthorization(Permissoes.PeriodoFechar).WithSummary("Liga o banco e define o prazo de compensação (1 a 12 meses)");
        return api;
    }
}
