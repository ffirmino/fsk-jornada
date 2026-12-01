using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Calculo;

public enum StatusProposta { Pendente = 1, Aplicada = 2, Descartada = 3 }

/// <summary>
/// Atualização de tabela legal esperando conferência humana. Vem do monitor (fonte externa) ou é
/// cadastrada à mão pelo administrador do sistema. Nada vai para o cálculo sem passar por aqui.
/// </summary>
public class PropostaTabelaLegal : Entidade
{
    private PropostaTabelaLegal() { }

    public PropostaTabelaLegal(TipoTabelaLegal tipo, DateOnly vigenciaInicio, string dados, string fonte, string origem, string? diferencas)
    {
        Tipo = tipo;
        VigenciaInicio = vigenciaInicio;
        Dados = Garantir.Texto(dados, "Dados", 100_000);
        Fonte = Garantir.Texto(fonte, "Fonte", 300);
        Origem = Garantir.Texto(origem, "Origem", 200);
        Diferencas = diferencas;
        Status = StatusProposta.Pendente;
    }

    public TipoTabelaLegal Tipo { get; private set; }
    public DateOnly VigenciaInicio { get; private set; }
    public string Dados { get; private set; } = null!;
    public string Fonte { get; private set; } = null!;
    /// <summary>"Fonte externa: URL" ou "Cadastro manual".</summary>
    public string Origem { get; private set; } = null!;
    /// <summary>Resumo do que muda em relação à tabela vigente (ou "Tabela nova").</summary>
    public string? Diferencas { get; private set; }
    public StatusProposta Status { get; private set; }
    public Guid? DecididaPor { get; private set; }
    public DateTimeOffset? DecididaEm { get; private set; }
    public string? Motivo { get; private set; }

    public void Aplicar(Guid usuario, DateTimeOffset agora)
    {
        Exigir();
        Status = StatusProposta.Aplicada;
        DecididaPor = usuario;
        DecididaEm = agora;
    }

    public void Descartar(Guid usuario, string? motivo, DateTimeOffset agora)
    {
        Exigir();
        Status = StatusProposta.Descartada;
        DecididaPor = usuario;
        DecididaEm = agora;
        Motivo = string.IsNullOrWhiteSpace(motivo) ? null : Garantir.Texto(motivo, "Motivo", 500);
    }

    private void Exigir()
    {
        if (Status != StatusProposta.Pendente) throw new DomainException("Esta proposta já foi decidida.", "proposta_decidida");
    }
}
