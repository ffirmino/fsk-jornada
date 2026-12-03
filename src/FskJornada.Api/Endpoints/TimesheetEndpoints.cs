using FskJornada.Application.Timesheet;
using FskJornada.Domain.Core;

namespace FskJornada.Api.Endpoints;

public sealed record CopiarDia(DateOnly De, DateOnly Para);

public static class TimesheetEndpoints
{
    public static RouteGroupBuilder MapTimesheet(this RouteGroupBuilder api)
    {
        var cli = api.MapGroup("/clientes").WithTags("Timesheet");
        cli.MapGet("/", async (TimesheetCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ClientesAsync(ct)))
            .RequireAuthorization(Permissoes.ProjetosGerenciar);
        cli.MapPost("/", async (SalvarCliente cmd, TimesheetCasosDeUso uc, CancellationToken ct) =>
            {
                var r = await uc.SalvarClienteAsync(null, cmd, ct);
                return TypedResults.Created($"/api/v1/clientes/{r.Id}", r);
            })
            .RequireAuthorization(Permissoes.ProjetosGerenciar);
        cli.MapPut("/{id:guid}", async (Guid id, SalvarCliente cmd, TimesheetCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.SalvarClienteAsync(id, cmd, ct)))
            .RequireAuthorization(Permissoes.ProjetosGerenciar);

        var proj = api.MapGroup("/projetos").WithTags("Timesheet");
        proj.MapGet("/", async (bool? ativos, TimesheetCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ProjetosAsync(ativos ?? true, ct)))
            .RequireAuthorization(Permissoes.TimesheetLancar).WithSummary("Projetos para lançar (ativos=false traz também os inativos)");
        proj.MapPost("/", async (SalvarProjeto cmd, TimesheetCasosDeUso uc, CancellationToken ct) =>
            {
                var r = await uc.SalvarProjetoAsync(null, cmd, ct);
                return TypedResults.Created($"/api/v1/projetos/{r.Id}", r);
            })
            .RequireAuthorization(Permissoes.ProjetosGerenciar);
        proj.MapPut("/{id:guid}", async (Guid id, SalvarProjeto cmd, TimesheetCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.SalvarProjetoAsync(id, cmd, ct)))
            .RequireAuthorization(Permissoes.ProjetosGerenciar);

        var ts = api.MapGroup("/timesheet").WithTags("Timesheet");
        ts.MapGet("/", async (Guid? colaboradorId, string? competencia, TimesheetCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.MesAsync(colaboradorId, competencia, EspelhoEndpoints.Escopo(http.User), ct)))
            .RequireAuthorization(Permissoes.TimesheetLancar)
            .WithSummary("Mês com trabalhado (espelho) × lançado por dia; colaboradorId = outra pessoa no seu escopo de espelho");
        ts.MapPost("/lancamentos", async (SalvarLancamento cmd, TimesheetCasosDeUso uc, CancellationToken ct) =>
            {
                var r = await uc.LancarAsync(cmd, ct);
                return TypedResults.Created($"/api/v1/timesheet/lancamentos/{r.Id}", r);
            })
            .RequireAuthorization(Permissoes.TimesheetLancar);
        ts.MapPut("/lancamentos/{id:guid}", async (Guid id, SalvarLancamento cmd, TimesheetCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.AlterarAsync(id, cmd, ct)))
            .RequireAuthorization(Permissoes.TimesheetLancar);
        ts.MapDelete("/lancamentos/{id:guid}", async (Guid id, TimesheetCasosDeUso uc, CancellationToken ct) =>
            {
                await uc.ExcluirAsync(id, ct);
                return TypedResults.NoContent();
            })
            .RequireAuthorization(Permissoes.TimesheetLancar);
        ts.MapPost("/copiar-dia", async (CopiarDia c, TimesheetCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.CopiarDiaAsync(c.De, c.Para, ct)))
            .RequireAuthorization(Permissoes.TimesheetLancar).WithSummary("Repete os lançamentos de um dia em outro dia vazio");
        ts.MapGet("/relatorio", async (string? competencia, Guid? clienteId, TimesheetCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.RelatorioAsync(competencia, clienteId, ct)))
            .RequireAuthorization(Permissoes.ProjetosGerenciar).WithSummary("Horas por projeto e conciliação por pessoa no mês");
        ts.MapGet("/relatorio.csv", async (string? competencia, Guid? clienteId, TimesheetCasosDeUso uc, CancellationToken ct) =>
            {
                var (conteudo, nome) = await uc.CsvAsync(competencia, clienteId, ct);
                return TypedResults.File(conteudo, "text/csv; charset=utf-8", nome);
            })
            .RequireAuthorization(Permissoes.ProjetosGerenciar).WithSummary("Lançamentos do mês em CSV (abre no Excel)");
        return api;
    }
}
