using FskJornada.Application.Autenticacao;
using FskJornada.Application.Cadastros;
using FskJornada.Application.Convites;
using FskJornada.Application.Ponto;
using FskJornada.Application.Estabelecimentos;
using Microsoft.Extensions.DependencyInjection;

namespace FskJornada.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddAplicacao(this IServiceCollection services)
    {
        services.AddScoped<AutenticacaoCasosDeUso>();
        services.AddScoped<EstabelecimentoCasosDeUso>();
        services.AddScoped<EmpresaCasosDeUso>();
        services.AddScoped<UsuarioCasosDeUso>();
        services.AddScoped<EquipeCasosDeUso>();
        services.AddScoped<ColaboradorCasosDeUso>();
        services.AddScoped<JornadaCasosDeUso>();
        services.AddScoped<FeriadoCasosDeUso>();
        services.AddScoped<ConviteCasosDeUso>();
        services.AddScoped<Autenticacao.RedefinicaoSenhaCasosDeUso>();
        services.AddScoped<MarcacaoCasosDeUso>();
        services.AddScoped<EscopoColaboradores>();
        services.AddScoped<EspelhoCasosDeUso>();
        services.AddScoped<AjusteCasosDeUso>();
        services.AddScoped<PeriodoCasosDeUso>();
        services.AddScoped<AtestadoCasosDeUso>();
        services.AddScoped<AvaliacaoAtestado>();
        services.AddScoped<AceiteCasosDeUso>();
        services.AddScoped<SelfieCasosDeUso>();
        services.AddScoped<BancoHorasCasosDeUso>();
        services.AddScoped<Relatorios.RelatoriosCasosDeUso>();
        services.AddScoped<Fiscal.FiscalCasosDeUso>();
        services.AddScoped<Plataforma.AssinaturasCasosDeUso>();
        services.AddTransient<Rotinas.RotinaAssinaturas>();
        services.AddScoped<Contabilidade.ContabilidadeCasosDeUso>();
        services.AddScoped<Contabilidade.GeradorPacoteContabilidade>();
        services.AddSingleton<Contabilidade.ExecutorPacoteContabilidade>();
        services.AddSingleton<Contabilidade.IExportadorFolha, Contabilidade.ExportadorGenerico>();
        services.AddSingleton<Contabilidade.IExportadorFolha, Contabilidade.ExportadorDominio>();
        services.AddScoped<Timesheet.TimesheetCasosDeUso>();
        services.AddSingleton<ExecutorAvaliacaoAtestado>();
        services.AddScoped<Calculadoras.CalculadoraCasosDeUso>();
        services.AddScoped<Administracao.TabelasLegaisCasosDeUso>();
        services.AddTransient<Rotinas.RotinaVerificacaoCadeia>();
        services.AddTransient<Rotinas.RotinaLembretes>();
        services.AddTransient<Rotinas.RotinaExpurgoSelfies>();
        services.AddTransient<Rotinas.RotinaBancoHoras>();
        services.AddTransient<Rotinas.RotinaTabelasLegais>();
        return services;
    }
}
