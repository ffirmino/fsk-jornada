using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;

namespace FskJornada.Domain.Ponto;

/// <summary>Dados coletados no momento da marcação (cliente + servidor).</summary>
public sealed record ColetaMarcacao(
    TipoDispositivo Origem, Guid DispositivoId, string? Ip, string? Hostname, string? UserAgent,
    decimal? Latitude, decimal? Longitude, int? PrecisaoM, DateTimeOffset? HoraDispositivo, Guid? ChaveIdempotencia);

/// <summary>Marcação de ponto: um fato imutável. Não tem tipo (entrada/saída) gravado: a ordem no
/// espelho decide. Cada marcação carrega o hash da anterior do mesmo colaborador, formando uma
/// cadeia: alterar ou apagar qualquer elo quebra todos os seguintes.</summary>
public class Marcacao : EntidadeDoTenant
{
    public static readonly byte[] HashInicial = new byte[32];

    private Marcacao() { }

    private Marcacao(Guid tenantId, Guid colaboradorId, long nsr, DateTimeOffset dataHoraUtc, string fuso, ColetaMarcacao c,
                     bool? foraCerca, int? distanciaM, byte[] hashAnterior)
    {
        TenantId = tenantId;
        ColaboradorId = colaboradorId;
        Nsr = nsr;
        DataHoraUtc = dataHoraUtc;
        Fuso = fuso;
        Origem = c.Origem;
        DispositivoId = c.DispositivoId;
        Ip = c.Ip;
        Hostname = string.IsNullOrWhiteSpace(c.Hostname) ? null : c.Hostname.Trim()[..Math.Min(c.Hostname.Trim().Length, 120)];
        UserAgent = c.UserAgent;
        Latitude = c.Latitude is { } la ? Math.Round(la, 6) : null;
        Longitude = c.Longitude is { } lo ? Math.Round(lo, 6) : null;
        PrecisaoM = c.PrecisaoM;
        HoraDispositivo = c.HoraDispositivo;
        ChaveIdempotencia = c.ChaveIdempotencia;
        ForaCerca = foraCerca;
        DistanciaM = distanciaM;
        HashAnterior = hashAnterior;
        Hash = CalcularHash();
    }

    /// <summary>Monta a marcação já encadeada. A hora é truncada em microssegundos, a precisão do
    /// timestamptz, para o hash recalculado a partir do banco bater.</summary>
    public static Marcacao Registrar(Guid tenantId, Guid colaboradorId, long nsr, DateTimeOffset agoraUtc, string fuso,
                                     ColetaMarcacao coleta, bool? foraCerca, int? distanciaM, byte[]? hashAnterior)
    {
        if (nsr <= 0) throw new DomainException("NSR inválido.", "nsr_invalido");
        if (coleta.Latitude is < -90 or > 90 || coleta.Longitude is < -180 or > 180)
            throw new DomainException("Coordenadas inválidas.", "coordenada_invalida");
        var utc = agoraUtc.ToUniversalTime();
        utc = new DateTimeOffset(utc.Ticks - utc.Ticks % 10, TimeSpan.Zero);
        return new Marcacao(tenantId, colaboradorId, nsr, utc, fuso, coleta, foraCerca, distanciaM, hashAnterior ?? HashInicial);
    }

    public Guid ColaboradorId { get; private set; }
    /// <summary>Número sequencial do registro na empresa (exigido no AFD da Portaria 671).</summary>
    public long Nsr { get; private set; }
    public DateTimeOffset DataHoraUtc { get; private set; }
    public string Fuso { get; private set; } = null!;
    public TipoDispositivo Origem { get; private set; }
    public Guid DispositivoId { get; private set; }
    public string? Ip { get; private set; }
    public string? Hostname { get; private set; }
    public string? UserAgent { get; private set; }
    public decimal? Latitude { get; private set; }
    public decimal? Longitude { get; private set; }
    public int? PrecisaoM { get; private set; }
    public bool? ForaCerca { get; private set; }
    public int? DistanciaM { get; private set; }
    public DateTimeOffset? HoraDispositivo { get; private set; }
    public Guid? ChaveIdempotencia { get; private set; }
    public byte[] HashAnterior { get; private set; } = [];
    public byte[] Hash { get; private set; } = [];

    public DateTime DataHoraLocal => TimeZoneInfo.ConvertTimeFromUtc(DataHoraUtc.UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById(Fuso));

    /// <summary>SHA-256 da forma canônica: ordem fixa, UTC ISO-8601, decimais com ponto.</summary>
    public byte[] CalcularHash() => SHA256.HashData(Encoding.UTF8.GetBytes(Canonico()));

    public bool HashConfere(byte[] hashAnteriorEsperado) =>
        HashAnterior.AsSpan().SequenceEqual(hashAnteriorEsperado) && Hash.AsSpan().SequenceEqual(CalcularHash());

    private string Canonico() => string.Join('|',
        Convert.ToHexStringLower(HashAnterior), TenantId.ToString("N"), ColaboradorId.ToString("N"),
        Nsr.ToString(CultureInfo.InvariantCulture),
        DataHoraUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", CultureInfo.InvariantCulture),
        Origem.ToString(), DispositivoId.ToString("N"), Ip ?? "",
        Latitude?.ToString("0.000000", CultureInfo.InvariantCulture) ?? "",
        Longitude?.ToString("0.000000", CultureInfo.InvariantCulture) ?? "");
}

public static class Geo
{
    /// <summary>Distância em metros entre dois pontos (fórmula de haversine).</summary>
    public static double DistanciaMetros(decimal lat1, decimal lon1, decimal lat2, decimal lon2)
    {
        const double R = 6_371_000;
        double Rad(decimal g) => (double)g * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}
