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

    public static readonly IReadOnlyList<string> Todas =
    [
        PontoRegistrar, EspelhoProprio, EspelhoEquipe, EspelhoTodos, AjusteSolicitar, AjusteAprovar,
        AjusteHomologar, PeriodoFechar, CadastrosLer, CadastrosGerenciar, UsuariosGerenciar,
        EmpresaConfigurar, AuditoriaLer, Calculadoras,
    ];

    private static readonly Dictionary<Perfil, string[]> PorPerfil = new()
    {
        [Perfil.Operador] = [PontoRegistrar, EspelhoProprio, AjusteSolicitar, Calculadoras],
        [Perfil.Coordenador] = [PontoRegistrar, EspelhoProprio, EspelhoEquipe, AjusteSolicitar, AjusteAprovar, CadastrosLer, Calculadoras],
        [Perfil.RH] = [PontoRegistrar, EspelhoProprio, EspelhoEquipe, EspelhoTodos, AjusteSolicitar, AjusteAprovar,
                       AjusteHomologar, PeriodoFechar, CadastrosLer, CadastrosGerenciar, AuditoriaLer, Calculadoras],
        [Perfil.Admin] = [PontoRegistrar, EspelhoProprio, CadastrosLer, CadastrosGerenciar, UsuariosGerenciar,
                          EmpresaConfigurar, AuditoriaLer, Calculadoras],
    };

    public static IReadOnlySet<string> De(IEnumerable<Perfil> perfis) =>
        perfis.SelectMany(p => PorPerfil.GetValueOrDefault(p, [])).ToHashSet();
}
