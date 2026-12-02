namespace FskJornada.Mobile.Servicos;

public sealed record Posicao(decimal Latitude, decimal Longitude, int? PrecisaoM, bool Simulada);

/// <summary>Resultado de pedir a localização. <see cref="Aviso"/> explica por que veio vazia.</summary>
public sealed record LeituraLocalizacao(Posicao? Posicao, string? Aviso);

/// <summary>
/// GPS no momento da marcação. Pede a permissão "durante o uso" na primeira vez. Se a pessoa negar ou o
/// GPS não responder, a marcação segue sem localização (a API aceita e o coordenador vê no espelho).
/// </summary>
public sealed class Localizacao
{
    public async Task<LeituraLocalizacao> LerAsync(CancellationToken ct = default)
    {
        var permissao = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (permissao != PermissionStatus.Granted)
            permissao = await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<Permissions.LocationWhenInUse>);
        if (permissao != PermissionStatus.Granted)
            return new(null, "Localização negada: a marcação vai sem local. Libere em Configurações > Apps > FSK Jornada.");

        try
        {
            var local = await Geolocation.Default.GetLocationAsync(
                            new GeolocationRequest(GeolocationAccuracy.High, TimeSpan.FromSeconds(10)), ct)
                        ?? await Geolocation.Default.GetLastKnownLocationAsync();
            if (local is null) return new(null, "Não foi possível obter a localização.");
            return new(new Posicao(Math.Round((decimal)local.Latitude, 6), Math.Round((decimal)local.Longitude, 6),
                local.Accuracy is { } a ? (int)Math.Round(a) : null, local.IsFromMockProvider), null);
        }
        catch (FeatureNotEnabledException)
        {
            return new(null, "O GPS do celular está desligado: a marcação vai sem local.");
        }
        catch (Exception e) when (e is FeatureNotSupportedException or PermissionException or TaskCanceledException)
        {
            return new(null, "Não foi possível obter a localização.");
        }
    }
}
