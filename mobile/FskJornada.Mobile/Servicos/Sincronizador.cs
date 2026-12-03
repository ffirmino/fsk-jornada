using FskJornada.Mobile.Modelos;

namespace FskJornada.Mobile.Servicos;

public sealed record ResultadoSincronizacao(int Enviadas, int Recusadas, bool SemConexao);

/// <summary>
/// Envia a fila offline em ordem de hora. Roda quando a internet volta, quando o app volta para a frente
/// e depois de cada marcação. Recusa de regra (ex.: mais de 72 h, período fechado) sai da fila e fica em
/// "recusadas" para a pessoa pedir ajuste; falta de rede só interrompe e tenta de novo depois.
/// </summary>
public sealed class Sincronizador
{
    private readonly FilaOffline _fila;
    private readonly ApiCliente _api;
    private readonly Sessao _sessao;
    private readonly Cofre _cofre;
    private readonly SemaphoreSlim _rodando = new(1, 1);

    public Sincronizador(FilaOffline fila, ApiCliente api, Sessao sessao, Cofre cofre)
    {
        (_fila, _api, _sessao, _cofre) = (fila, api, sessao, cofre);
        Connectivity.Current.ConnectivityChanged += async (_, e) =>
        {
            if (e.NetworkAccess == NetworkAccess.Internet) await SincronizarAsync();
        };
    }

    public static bool Online => Connectivity.Current.NetworkAccess == NetworkAccess.Internet;

    public async Task<ResultadoSincronizacao> SincronizarAsync()
    {
        if (!Online) return new(0, 0, true);
        if (!await _rodando.WaitAsync(0)) return new(0, 0, false); // já está rodando
        int enviadas = 0, recusadas = 0;
        try
        {
            if (await _cofre.UsuarioAsync() is not { } usuario) return new(0, 0, false);
            foreach (var m in await _fila.AguardandoAsync(usuario))
            {
                try
                {
                    var token = await _sessao.TokenDispositivoAsync();
                    await _api.MarcarAsync(new NovaMarcacao(
                        (decimal?)m.Latitude, (decimal?)m.Longitude, m.PrecisaoM, m.Hora, Offline: true,
                        m.BiometriaOk, m.Autenticador, m.GpsSimulado, m.Selfie), token, m.Id);
                    await _fila.RemoverAsync(m);
                    enviadas++;
                }
                catch (ErroApi e) when (e.Definitivo)
                {
                    m.Status = StatusPendente.Recusada;
                    m.Mensagem = e.Message;
                    m.Tentativas++;
                    await _fila.AtualizarAsync(m);
                    recusadas++;
                    if (e.Codigo == "dispositivo_nao_autorizado") await _sessao.EsquecerDispositivoAsync();
                }
                catch (SemConexao)
                {
                    return new(enviadas, recusadas, true);
                }
                catch (SessaoExpirada)
                {
                    break; // fica na fila até a pessoa entrar de novo
                }
            }
            return new(enviadas, recusadas, false);
        }
        finally
        {
            _rodando.Release();
        }
    }
}
