using FskJornada.Domain.Core;

namespace FskJornada.Domain.Tests;

public class RedefinicaoSenhaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Link_vale_uma_vez_e_ate_expirar()
    {
        var r = new RedefinicaoSenha(Guid.NewGuid(), "hash", Agora, RedefinicaoSenha.ValidadePedido, null);
        Assert.True(r.Valido(Agora.AddMinutes(59)));
        Assert.False(r.Valido(Agora.AddHours(1)));      // venceu exatamente na hora
        r.Usar(Agora.AddMinutes(5));
        Assert.False(r.Valido(Agora.AddMinutes(6)));    // já usado

        var cancelado = new RedefinicaoSenha(Guid.NewGuid(), "hash2", Agora, RedefinicaoSenha.ValidadeAdministrador, Guid.NewGuid());
        Assert.True(cancelado.Valido(Agora.AddHours(23)));
        cancelado.Cancelar(Agora.AddMinutes(1));
        Assert.False(cancelado.Valido(Agora.AddMinutes(2)));
    }

    [Fact]
    public void Senha_nova_libera_o_bloqueio_por_tentativas()
    {
        var u = new Usuario("Fulano", "fulano@teste.local");
        u.DefinirSenhaHash("antigo");
        for (var i = 0; i < Usuario.MaxTentativas; i++) u.RegistrarFalhaLogin(Agora);
        Assert.True(u.EstaBloqueado(Agora));

        u.RedefinirSenha("novo");
        Assert.False(u.EstaBloqueado(Agora));
        Assert.Equal(0, u.TentativasFalhas);
        Assert.Equal("novo", u.SenhaHash);
    }
}
