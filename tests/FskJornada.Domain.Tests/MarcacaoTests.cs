using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;

namespace FskJornada.Domain.Tests;

public class MarcacaoTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7(), Colab = Guid.CreateVersion7(), Disp = Guid.CreateVersion7();

    private static ColetaMarcacao Coleta(decimal lat = -23.564224m) =>
        new(TipoDispositivo.Extensao, Disp, "10.0.0.5", "NB-FABIO", "Chrome", lat, -46.652857m, 15, null, null);

    private static Marcacao Nova(long nsr, byte[]? anterior, DateTimeOffset? quando = null, decimal lat = -23.564224m) =>
        Marcacao.Registrar(Tenant, Colab, nsr, quando ?? new DateTimeOffset(2026, 12, 1, 11, 2, 13, 456, TimeSpan.Zero).AddTicks(7),
            "America/Sao_Paulo", Coleta(lat), false, 10, anterior);

    [Fact]
    public void Hash_e_deterministico_e_depende_dos_dados()
    {
        var a = Nova(1, null);
        var b = Nova(1, null);
        var c = Nova(1, null, lat: -23.5m);
        Assert.Equal(a.Hash, b.Hash);
        Assert.NotEqual(a.Hash, c.Hash);
        Assert.Equal(32, a.Hash.Length);
    }

    [Fact]
    public void Selfie_entra_no_hash_so_quando_existe()
    {
        var quando = new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero);
        ColetaMarcacao App(string? selfie) =>
            new(TipoDispositivo.Android, Disp, "10.0.0.5", null, "okhttp", -23.564224m, -46.652857m, 15, quando, null, false, true, "pin", false, selfie);
        var sem = Marcacao.Registrar(Tenant, Colab, 1, quando, "America/Sao_Paulo", App(null), false, 10, null);
        var com = Marcacao.Registrar(Tenant, Colab, 1, quando, "America/Sao_Paulo", App(new string('a', 64)), false, 10, null);
        var outra = Marcacao.Registrar(Tenant, Colab, 1, quando, "America/Sao_Paulo", App(new string('b', 64)), false, 10, null);
        Assert.Null(sem.SelfieHash);
        Assert.NotEqual(sem.Hash, com.Hash);
        Assert.NotEqual(com.Hash, outra.Hash);
        Assert.True(com.HashConfere(Marcacao.HashInicial));
    }

    [Fact]
    public void Campos_do_app_entram_no_hash_sem_mudar_o_das_marcacoes_antigas()
    {
        var quando = new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero);
        var antiga = Nova(1, null, quando);
        // Hash de referência da forma canônica antiga: se mudar, as cadeias já gravadas quebrariam.
        Assert.Equal(antiga.CalcularHash(), Marcacao.Registrar(Tenant, Colab, 1, quando, "America/Sao_Paulo", Coleta(), false, 10, null).Hash);

        ColetaMarcacao App(bool offline, bool? bio, bool? gps) =>
            new(TipoDispositivo.Android, Disp, "10.0.0.5", null, "okhttp", -23.564224m, -46.652857m, 15, quando, null, offline, bio, "biometria_forte", gps);
        var recebida = quando.AddHours(3);
        var off = Marcacao.Registrar(Tenant, Colab, 1, quando, "America/Sao_Paulo", App(true, true, false), false, 10, null, recebida);
        var on = Marcacao.Registrar(Tenant, Colab, 1, quando, "America/Sao_Paulo", App(false, true, false), false, 10, null);
        var semBio = Marcacao.Registrar(Tenant, Colab, 1, quando, "America/Sao_Paulo", App(true, false, false), false, 10, null, recebida);

        Assert.True(off.Offline);
        Assert.Equal(recebida, off.RecebidaEm);
        Assert.Null(on.RecebidaEm);
        Assert.NotEqual(off.Hash, on.Hash);
        Assert.NotEqual(off.Hash, semBio.Hash);
        Assert.True(off.HashConfere(Marcacao.HashInicial));
        Assert.Throws<FskJornada.Domain.Comum.DomainException>(() =>
            Marcacao.Registrar(Tenant, Colab, 1, quando, "America/Sao_Paulo", App(true, true, false), false, 10, null));
    }

    [Fact]
    public void Primeira_marcacao_parte_do_hash_zerado_e_as_seguintes_encadeiam()
    {
        var m1 = Nova(1, null);
        var m2 = Nova(2, m1.Hash, new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero));
        Assert.Equal(Marcacao.HashInicial, m1.HashAnterior);
        Assert.Equal(m1.Hash, m2.HashAnterior);
        Assert.True(m2.HashConfere(m1.Hash));
        Assert.False(m2.HashConfere(Marcacao.HashInicial));
    }

    [Fact]
    public void Hora_e_truncada_em_microssegundos_como_no_postgresql()
    {
        var m = Nova(1, null);
        Assert.Equal(0, m.DataHoraUtc.Ticks % 10);
        Assert.Equal(TimeSpan.Zero, m.DataHoraUtc.Offset);
    }

    [Fact]
    public void Hora_local_usa_o_fuso_da_empresa() =>
        Assert.Equal(new DateTime(2026, 12, 1, 8, 2, 13, 456), new DateTime(Nova(1, null).DataHoraLocal.Ticks - Nova(1, null).DataHoraLocal.Ticks % TimeSpan.TicksPerMillisecond));

    [Fact]
    public void Distancia_por_haversine()
    {
        Assert.Equal(0, Geo.DistanciaMetros(-23.5m, -46.6m, -23.5m, -46.6m), 3);
        Assert.InRange(Geo.DistanciaMetros(-23.5m, -46.6m, -23.501m, -46.6m), 110, 112); // 0,001° de latitude ≈ 111 m
    }
}
