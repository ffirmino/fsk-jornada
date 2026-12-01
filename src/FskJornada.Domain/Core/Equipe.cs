using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Core;

/// <summary>Equipe em árvore: o coordenador enxerga a sua e as de baixo.</summary>
public class Equipe : EntidadeDoTenant
{
    private Equipe() { }

    public Equipe(string nome, Guid? equipePaiId = null)
    {
        Nome = Garantir.Texto(nome, "Nome");
        EquipePaiId = equipePaiId;
    }

    public string Nome { get; private set; } = null!;
    public Guid? EquipePaiId { get; private set; }
    public Guid? GestorColaboradorId { get; private set; }
    public bool Ativo { get; private set; } = true;

    public void DefinirGestor(Guid? colaboradorId) => GestorColaboradorId = colaboradorId;
    public void Renomear(string nome) => Nome = Garantir.Texto(nome, "Nome", 120);
    public void Desativar() => Ativo = false;
    public void Reativar() => Ativo = true;

    public void MoverPara(Guid? equipePaiId)
    {
        if (equipePaiId == Id) throw new DomainException("Uma equipe não pode ser pai de si mesma.", "hierarquia_invalida");
        EquipePaiId = equipePaiId;
    }
}
