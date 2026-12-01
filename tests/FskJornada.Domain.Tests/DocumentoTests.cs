using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;

namespace FskJornada.Domain.Tests;

public class DocumentoTests
{
    [Theory]
    [InlineData("529.982.247-25", true)]
    [InlineData("52998224725", true)]
    [InlineData("529.982.247-24", false)]
    [InlineData("111.111.111-11", false)]
    [InlineData("123", false)]
    [InlineData(null, false)]
    public void Valida_cpf(string? cpf, bool esperado) => Assert.Equal(esperado, Documento.CpfValido(cpf));

    [Theory]
    [InlineData("11.222.333/0001-81", true)]
    [InlineData("11444777000161", true)]
    [InlineData("11.222.333/0001-82", false)]
    [InlineData("00000000000000", false)]
    public void Valida_cnpj(string cnpj, bool esperado) => Assert.Equal(esperado, Documento.CnpjValido(cnpj));

    [Fact]
    public void Cnpj_invalido_vira_erro_de_negocio_com_codigo()
    {
        var ex = Assert.Throws<DomainException>(() => new Tenant("Empresa X", "11.222.333/0001-82"));
        Assert.Equal("cnpj_invalido", ex.Codigo);
    }

    [Fact]
    public void Tenant_guarda_cnpj_so_com_digitos() =>
        Assert.Equal("11222333000181", new Tenant("Empresa X", "11.222.333/0001-81").Cnpj);
}

public class RegrasCoreTests
{
    [Theory]
    [InlineData("#1F4D45", "#1f4d45")]
    [InlineData("#abc", "#abc")]
    [InlineData("", null)]
    public void Cor_hex_aceita_formatos_validos(string entrada, string? esperado) => Assert.Equal(esperado, Cor.Hex(entrada));

    [Theory]
    [InlineData("verde")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    public void Cor_hex_rejeita_formatos_invalidos(string entrada) => Assert.Throws<DomainException>(() => Cor.Hex(entrada));

    [Fact]
    public void Cerca_rejeita_raio_fora_da_faixa()
    {
        var e = new Estabelecimento("Matriz", TipoDocumentoEstabelecimento.Cnpj, "11222333000181");
        var ex = Assert.Throws<DomainException>(() => e.DefinirCerca(-23.55m, -46.63m, 10));
        Assert.Equal("raio_invalido", ex.Codigo);
    }

    [Fact]
    public void Vinculo_exige_ao_menos_um_perfil() =>
        Assert.Throws<DomainException>(() => new UsuarioTenant(Guid.CreateVersion7(), Guid.CreateVersion7(), []));

    [Fact]
    public void Perfis_duplicados_sao_unificados_e_ordenados()
    {
        var v = new UsuarioTenant(Guid.CreateVersion7(), Guid.CreateVersion7(), [Perfil.RH, Perfil.Operador, Perfil.RH]);
        Assert.Equal([Perfil.Operador, Perfil.RH], v.Perfis);
    }

    [Fact]
    public void Ids_sao_uuid_v7_e_crescem_no_tempo()
    {
        var a = new Equipe("A");
        Thread.Sleep(2);
        var b = new Equipe("B");
        Assert.Equal(7, a.Id.Version);
        Assert.True(a.Id.CompareTo(b.Id) < 0);
    }
}
