using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Core;

public class Colaborador : EntidadeDoTenant
{
    private Colaborador() { }

    public Colaborador(string nome, string cpf, Guid estabelecimentoId, TipoVinculo vinculo, DateOnly dataAdmissao)
    {
        Nome = Garantir.Texto(nome, "Nome");
        Cpf = Documento.Cpf(cpf);
        EstabelecimentoId = estabelecimentoId;
        TipoVinculo = vinculo;
        DataAdmissao = dataAdmissao;
    }

    public string Nome { get; private set; } = null!;
    public string Cpf { get; private set; } = null!;
    public string? Matricula { get; private set; }
    public string? Cargo { get; private set; }
    public Guid EstabelecimentoId { get; private set; }
    public Guid? EquipeId { get; private set; }
    public Guid? UsuarioId { get; private set; }
    public Guid? JornadaId { get; private set; }
    public TipoVinculo TipoVinculo { get; private set; }
    public DateOnly DataAdmissao { get; private set; }
    public DateOnly? DataDesligamento { get; private set; }
    public bool Ativo { get; private set; } = true;

    public void AlocarEquipe(Guid? equipeId) => EquipeId = equipeId;
    public void DefinirJornada(Guid? jornadaId) => JornadaId = jornadaId;

    public void Atualizar(string nome, string? matricula, string? cargo, Guid estabelecimentoId, TipoVinculo vinculo, DateOnly dataAdmissao)
    {
        if (DataDesligamento is { } d && d < dataAdmissao)
            throw new DomainException("Admissão não pode ser depois do desligamento.", "data_invalida");
        Nome = Garantir.Texto(nome, "Nome");
        Matricula = string.IsNullOrWhiteSpace(matricula) ? null : Garantir.Texto(matricula, "Matrícula", 30);
        Cargo = string.IsNullOrWhiteSpace(cargo) ? null : Garantir.Texto(cargo, "Cargo", 120);
        EstabelecimentoId = estabelecimentoId;
        TipoVinculo = vinculo;
        DataAdmissao = dataAdmissao;
    }
    public void VincularUsuario(Guid? usuarioId) => UsuarioId = usuarioId;

    public void Desligar(DateOnly data)
    {
        if (data < DataAdmissao)
            throw new DomainException("Desligamento não pode ser antes da admissão.", "data_invalida");
        DataDesligamento = data;
        Ativo = false;
    }
}
