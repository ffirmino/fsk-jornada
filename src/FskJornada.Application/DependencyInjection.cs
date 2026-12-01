using FskJornada.Application.Autenticacao;
using FskJornada.Application.Cadastros;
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
        return services;
    }
}
