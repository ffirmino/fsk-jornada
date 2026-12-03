using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;

namespace FskJornada.Domain.Ponto;

/// <summary>Dados coletados no momento da marcação (cliente + servidor).</summary>
/// <remarks>Do app (bloco 9): <paramref name="Offline"/> = feita sem rede e enviada depois (vale a hora do aparelho);
/// <paramref name="BiometriaOk"/> e <paramref name="Autenticador"/> = o celular confirmou o dono (nenhum dado biométrico vem junto);
/// <paramref name="GpsSimulado"/> = o Android marcou a posição como vinda de app de localização falsa.</remarks>
public sealed record ColetaMarcacao(
    TipoDispositivo Origem, Guid DispositivoId, string? Ip, string? Hostname, string? UserAgent,
    decimal? Latitude, decimal? Longitude, int? PrecisaoM, DateTimeOffset? HoraDispositivo, Guid? ChaveIdempotencia,
    bool Offline = false, bool? BiometriaOk = null, string? Autenticador = null, bool? GpsSimulado = null, string? SelfieHash = null);

/// <summary>Marcação de ponto: um fato imutável. Não tem tipo (entrada/saída) gravado: a ordem no
/// espelho decide. Cada marcação carrega o hash da anterior do mesmo colaborador, formando uma
/// cadeia: alterar ou apagar qualquer elo quebra todos os seguintes.</summary>
public class Marcacao : EntidadeDoTenant
{
    public static readonly byte[] HashInicial = new byte[32];

    private Marcacao() { }

    private Marcacao(Guid tenantId, Guid colaboradorId, long nsr, DateTimeOffset dataHoraUtc, string fuso, ColetaMarcacao c,
                     bool? foraCerca, int? distanciaM, byte[] hashAnterior, DateTimeOffset? recebidaEm)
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
        HoraDispositivo = c.HoraDispositivo?.ToUniversalTime(); // timestamptz no PostgreSQL só aceita UTC
        ChaveIdempotencia = c.ChaveIdempotencia;
        ForaCerca = foraCerca;
        DistanciaM = distanciaM;
        Offline = c.Offline;
        RecebidaEm = c.Offline ? recebidaEm : null;
        BiometriaOk = c.BiometriaOk;
        Autenticador = string.IsNullOrWhiteSpace(c.Autenticador) ? null : c.Autenticador.Trim()[..Math.Min(c.Autenticador.Trim().Length, 30)];
        GpsSimulado = c.GpsSimulado;
        SelfieHash = c.SelfieHash;
        HashAnterior = hashAnterior;
        Hash = CalcularHash();
    }

    /// <summary>Monta a marcação já encadeada. A hora é truncada em microssegundos, a precisão do
    /// timestamptz, para o hash recalculado a partir do banco bater. Offline: <paramref name="agoraUtc"/> é a hora
    /// do aparelho (já validada) e <paramref name="recebidaEm"/> a hora em que o servidor recebeu.</summary>
    public static Marcacao Registrar(Guid tenantId, Guid colaboradorId, long nsr, DateTimeOffset agoraUtc, string fuso,
                                     ColetaMarcacao coleta, bool? foraCerca, int? distanciaM, byte[]? hashAnterior,
                                     DateTimeOffset? recebidaEm = null)
    {
        if (nsr <= 0) throw new DomainException("NSR inválido.", "nsr_invalido");
        if (coleta.Latitude is < -90 or > 90 || coleta.Longitude is < -180 or > 180)
            throw new DomainException("Coordenadas inválidas.", "coordenada_invalida");
        var utc = agoraUtc.ToUniversalTime();
        utc = new DateTimeOffset(utc.Ticks - utc.Ticks % 10, TimeSpan.Zero);
        if (coleta.Offline && recebidaEm is null) throw new DomainException("Marcação offline sem hora de recebimento.", "offline_sem_recebimento");
        var recebida = recebidaEm is { } r ? new DateTimeOffset(r.UtcTicks - r.UtcTicks % 10, TimeSpan.Zero) : (DateTimeOffset?)null;
        return new Marcacao(tenantId, colaboradorId, nsr, utc, fuso, coleta, foraCerca, distanciaM, hashAnterior ?? HashInicial, recebida);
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
    public bool Offline { get; private set; }
    /// <summary>Só nas offline: quando o servidor recebeu (a hora oficial é a do aparelho, validada).</summary>
    public DateTimeOffset? RecebidaEm { get; private set; }
    public bool? BiometriaOk { get; private set; }
    public string? Autenticador { get; private set; }
    public bool? GpsSimulado { get; private set; }
    /// <summary>SHA-256 (hex) da selfie tirada no app. Fica na cadeia mesmo depois que a foto é apagada pela retenção.</summary>
    public string? SelfieHash { get; private set; }
    public byte[] HashAnterior { get; private set; } = [];
    public byte[] Hash { get; private set; } = [];

    public DateTime DataHoraLocal => TimeZoneInfo.ConvertTimeFromUtc(DataHoraUtc.UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById(Fuso));

    /// <summary>SHA-256 da forma canônica: ordem fixa, UTC ISO-8601, decimais com ponto.</summary>
    public byte[] CalcularHash() => SHA256.HashData(Encoding.UTF8.GetBytes(Canonico()));

    public bool HashConfere(byte[] hashAnteriorEsperado) =>
        HashAnterior.AsSpan().SequenceEqual(hashAnteriorEsperado) && Hash.AsSpan().SequenceEqual(CalcularHash());

    /// <summary>Os campos do app só entram quando existem, para os hashes das marcações antigas continuarem iguais.</summary>
    private string Canonico()
    {
        var c = CanonicoSemSelfie();
        return SelfieHash is null ? c : c + "|sel:" + SelfieHash; // a selfie entrou no bloco 11: só acrescenta quando existe
    }

    private string CanonicoSemSelfie()
    {
        var basico = string.Join('|',
            Convert.ToHexStringLower(HashAnterior), TenantId.ToString("N"), ColaboradorId.ToString("N"),
            Nsr.ToString(CultureInfo.InvariantCulture),
            DataHoraUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", CultureInfo.InvariantCulture),
            Origem.ToString(), DispositivoId.ToString("N"), Ip ?? "",
            Latitude?.ToString("0.000000", CultureInfo.InvariantCulture) ?? "",
            Longitude?.ToString("0.000000", CultureInfo.InvariantCulture) ?? "");
        if (!Offline && BiometriaOk is null && Autenticador is null && GpsSimulado is null) return basico;
        return string.Join('|', basico,
            Offline ? "off:" + RecebidaEm!.Value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", CultureInfo.InvariantCulture) : "on",
            "bio:" + (BiometriaOk is { } b ? (b ? "1" : "0") : ""), "aut:" + Autenticador,
            "gps:" + (GpsSimulado is { } g ? (g ? "falso" : "ok") : ""));
    }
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
