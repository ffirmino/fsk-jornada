namespace FskJornada.Domain.Core;

/// <summary>Permissões finas usadas nas policies da API e no menu do portal.
/// A regra vive aqui, num lugar só: perfil → permissões.</summary>
public static class Permissoes
{
    public const string PontoRegistrar = "ponto.registrar";
    public const string EspelhoProprio = "espelho.proprio";
    public const string EspelhoEquipe = "espelho.equipe";
    public const string EspelhoTodos = "espelho.todos";
    public const string AjusteSolicitar = "ajuste.solicitar";
    public const string AjusteAprovar = "ajuste.aprovar";
    public const string AjusteHomologar = "ajuste.homologar";
    public const string PeriodoFechar = "periodo.fechar";
    public const string CadastrosLer = "cadastros.ler";
    public const string CadastrosGerenciar = "cadastros.gerenciar";
    public const string UsuariosGerenciar = "usuarios.gerenciar";
    public const string EmpresaConfigurar = "empresa.configurar";
    public const string AuditoriaLer = "auditoria.ler";
    public const string Calculadoras = "calculadoras";
    /// <summary>Lançar as próprias horas por projeto (timesheet).</summary>
    public const string TimesheetLancar = "timesheet.lancar";
    /// <summary>Cadastrar clientes e projetos e ver o relatório de horas por projeto da empresa.</summary>
    public const string ProjetosGerenciar = "projetos.gerenciar";
    /// <summary>Administrador do sistema (FSK): tabelas legais e rotinas. Não vem de perfil, vem do usuário.</summary>
    public const string SistemaAdministrar = "sistema.administrar";

    public static readonly IReadOnlyList<string> Todas =
    [
        PontoRegistrar, EspelhoProprio, EspelhoEquipe, EspelhoTodos, AjusteSolicitar, AjusteAprovar,
        AjusteHomologar, PeriodoFechar, CadastrosLer, CadastrosGerenciar, UsuariosGerenciar,
        EmpresaConfigurar, AuditoriaLer, Calculadoras, TimesheetLancar, ProjetosGerenciar, SistemaAdministrar,
    ];

    private static readonly Dictionary<Perfil, string[]> PorPerfil = new()
    {
        [Perfil.Operador] = [PontoRegistrar, EspelhoProprio, AjusteSolicitar, Calculadoras, TimesheetLancar],
        [Perfil.Coordenador] = [PontoRegistrar, EspelhoProprio, EspelhoEquipe, AjusteSolicitar, AjusteAprovar, CadastrosLer, Calculadoras, TimesheetLancar],
        [Perfil.RH] = [PontoRegistrar, EspelhoProprio, EspelhoEquipe, EspelhoTodos, AjusteSolicitar, AjusteAprovar,
                       AjusteHomologar, PeriodoFechar, CadastrosLer, CadastrosGerenciar, AuditoriaLer, Calculadoras,
                       TimesheetLancar, ProjetosGerenciar],
        [Perfil.Admin] = [PontoRegistrar, EspelhoProprio, CadastrosLer, CadastrosGerenciar, UsuariosGerenciar,
                          EmpresaConfigurar, AuditoriaLer, Calculadoras, TimesheetLancar, ProjetosGerenciar],
    };

    public static IReadOnlySet<string> De(IEnumerable<Perfil> perfis) =>
        perfis.SelectMany(p => PorPerfil.GetValueOrDefault(p, [])).ToHashSet();

    public static IReadOnlySet<string> De(IEnumerable<Perfil> perfis, bool superAdmin)
    {
        var p = perfis.SelectMany(x => PorPerfil.GetValueOrDefault(x, [])).ToHashSet();
        if (superAdmin) p.Add(SistemaAdministrar);
        return p;
    }
}
