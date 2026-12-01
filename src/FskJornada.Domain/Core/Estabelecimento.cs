using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Core;

/// <summary>Local de trabalho: documento do empregador (exigido no AFD) e cerca de geolocalização.</summary>
public class Estabelecimento : EntidadeDoTenant
{
    private Estabelecimento() { }

    public Estabelecimento(string nome, TipoDocumentoEstabelecimento tipoDocumento, string documento)
    {
        Nome = Garantir.Texto(nome, "Nome");
        TipoDocumento = tipoDocumento;
        Documento = tipoDocumento switch
        {
            TipoDocumentoEstabelecimento.Cnpj => Comum.Documento.Cnpj(documento),
            TipoDocumentoEstabelecimento.Cpf => Comum.Documento.Cpf(documento),
            _ => Garantir.Texto(Comum.Documento.SomenteDigitos(documento), "Documento", 14),
        };
    }

    public string Nome { get; private set; } = null!;
    public TipoDocumentoEstabelecimento TipoDocumento { get; private set; }
    public string Documento { get; private set; } = null!;
    public string? Endereco { get; private set; }
    public decimal? Latitude { get; private set; }
    public decimal? Longitude { get; private set; }
    public int RaioMetros { get; private set; } = 200;
    public bool Ativo { get; private set; } = true;

    public void Renomear(string nome) => Nome = Garantir.Texto(nome, "Nome");
    public void Desativar() => Ativo = false;
    public void Reativar() => Ativo = true;
    public void RemoverCerca() => (Latitude, Longitude) = (null, null);

    public void DefinirEndereco(string? endereco) =>
        Endereco = string.IsNullOrWhiteSpace(endereco) ? null : Garantir.Texto(endereco, "Endereço", 300);

    public void DefinirCerca(decimal latitude, decimal longitude, int raioMetros)
    {
        if (latitude is < -90 or > 90 || longitude is < -180 or > 180)
            throw new DomainException("Coordenadas inválidas.", "coordenada_invalida");
        if (raioMetros is < 20 or > 5000)
            throw new DomainException("O raio da cerca deve ficar entre 20 e 5000 metros.", "raio_invalido");
        (Latitude, Longitude, RaioMetros) = (latitude, longitude, raioMetros);
    }
}
