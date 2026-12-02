using FskJornada.Mobile.Modelos;

namespace FskJornada.Mobile.Servicos;

/// <summary>
/// Quem está usando o app. Entrar = login + conferir que o usuário é colaborador + autorizar este
/// celular como dispositivo de marcação (uma vez por usuário). O resultado fica no <see cref="Cofre"/>.
/// </summary>
public sealed class Sessao(ApiCliente api, Cofre cofre)
{
    public Eu? Usuario { get; private set; }

    /// <summary>Tem sessão guardada? (não chama a API: o app abre direto no ponto, até sem internet).</summary>
    public async Task<bool> TemSessaoAsync() => await cofre.RefreshAsync() is not null && await cofre.UsuarioAsync() is not null;

    public async Task EntrarAsync(string email, string senha, CancellationToken ct = default)
    {
        var s = await api.LoginAsync(email.Trim(), senha, ct);
        await cofre.GuardarSessaoAsync(s.AccessToken, s.RefreshToken);
        try
        {
            var eu = await api.EuAsync(ct);
            if (eu.ColaboradorId is null)
                throw new ErroApi("Seu usuário não está ligado a um colaborador. Peça ao RH para fazer o vínculo.", "sem_colaborador", 422);
            await cofre.GuardarUsuarioAsync(eu.UsuarioId);
            Usuario = eu;
            await GarantirDispositivoAsync(eu.UsuarioId, ct);
        }
        catch
        {
            await api.SairAsync(ct);
            cofre.LimparSessao();
            Usuario = null;
            throw;
        }
    }

    /// <summary>Atualiza nome e empresa (ao abrir o app). Sem rede, segue com o que tinha.</summary>
    public async Task<Eu?> CarregarAsync(CancellationToken ct = default)
    {
        try { Usuario = await api.EuAsync(ct); }
        catch (SemConexao) { }
        return Usuario;
    }

    public async Task<string> TokenDispositivoAsync()
    {
        var usuario = await cofre.UsuarioAsync() ?? throw new SessaoExpirada();
        return await cofre.DispositivoAsync(usuario) ?? throw new ErroApi("Este celular ainda não está autorizado. Entre de novo.", "dispositivo_nao_autorizado", 422);
    }

    /// <summary>O RH revogou o celular: esquece o token para registrar de novo no próximo login.</summary>
    public async Task EsquecerDispositivoAsync()
    {
        if (await cofre.UsuarioAsync() is { } u) cofre.EsquecerDispositivo(u);
    }

    public async Task SairAsync()
    {
        await api.SairAsync();
        cofre.LimparSessao();
        Usuario = null;
    }

    private async Task GarantirDispositivoAsync(Guid usuarioId, CancellationToken ct)
    {
        if (await cofre.DispositivoAsync(usuarioId) is not null) return;
        var nome = $"{DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}".Trim();
        var d = await api.RegistrarDispositivoAsync(string.IsNullOrWhiteSpace(nome) ? "Celular Android" : nome, ct);
        await cofre.GuardarDispositivoAsync(usuarioId, d.Token);
    }
}
