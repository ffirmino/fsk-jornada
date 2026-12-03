using FskJornada.Domain.Ponto;

namespace FskJornada.Domain.Tests;

public class Portaria671Tests
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private static readonly IdentificacaoRep Rep = new("12345", "12345678000199", "FSK IT", "contato@fsk.local", "FSK Jornada", "1.0");
    private static readonly EmpregadorArquivo Emp = new("11.222.333/0001-81", "Empresa Ltda");

    [Fact]
    public void Crc16_kermit_bate_com_o_exemplo_do_anexo() => Assert.Equal("2189", Portaria671.Crc16Kermit("123456789"));

    [Fact]
    public void DataHora_tem_24_posicoes_com_segundos_zerados_e_fuso()
    {
        var dh = Portaria671.DataHora(new DateTimeOffset(2026, 12, 3, 11, 5, 42, TimeSpan.Zero), SaoPaulo);
        Assert.Equal("2026-12-03T08:05:00-0300", dh);
        Assert.Equal(24, dh.Length);
    }

    [Fact]
    public void Registro7_tem_137_posicoes_e_hash_encadeado()
    {
        var t = new DateTimeOffset(2026, 12, 3, 11, 0, 0, TimeSpan.Zero);
        var c1 = RegistroAfd7.Campos(1, t, "123.456.789-09", t, TipoColetor.AplicativoMobile, false, SaoPaulo);
        var c2 = RegistroAfd7.Campos(2, t.AddHours(4), "12345678909", t.AddHours(5), TipoColetor.Navegador, true, SaoPaulo);
        Assert.Equal("0000000017" + "2026-12-03T08:00:00-0300" + "012345678909", c1[..46]);
        Assert.EndsWith("010", c1);
        Assert.EndsWith("021", c2);
        var h1 = RegistroAfd7.Hash(c1, null);
        var h2 = RegistroAfd7.Hash(c2, h1);
        Assert.Equal(64, h1.Length);
        Assert.Equal(137, (c2 + h2).Length);
        Assert.NotEqual(h2, RegistroAfd7.Hash(c2, null)); // o anterior entra no cálculo
    }

    [Fact]
    public void Afd_tem_cabecalho_302_trailer_64_e_assinatura_100()
    {
        var t = new DateTimeOffset(2026, 12, 3, 11, 0, 0, TimeSpan.Zero);
        var c = RegistroAfd7.Campos(7, t, "12345678909", t, TipoColetor.AplicativoMobile, false, SaoPaulo);
        var bytes = Afd.Montar(Emp, Rep, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), t, SaoPaulo, [c + RegistroAfd7.Hash(c, null)]);
        var linhas = Portaria671.Latin1.GetString(bytes).Split("\r\n");
        Assert.Equal(5, linhas.Length); // cabeçalho, 1 marcação, trailer, assinatura e o vazio depois do último CR LF
        Assert.Equal(302, linhas[0].Length);
        Assert.Equal("000000000" + "1" + "1" + "11222333000181", linhas[0][..25]);
        Assert.Equal("00000000000012345", linhas[0][189..206]);
        Assert.Equal("004", linhas[0][250..253]);
        Assert.Equal(Portaria671.Crc16Kermit(linhas[0][..298]), linhas[0][298..]);
        Assert.Equal(137, linhas[1].Length);
        Assert.Equal("999999999" + new string('0', 45) + "0000000019", linhas[2]);
        Assert.Equal(100, linhas[3].Length);
        Assert.StartsWith(Portaria671.AssinaturaP7s, linhas[3]);
        Assert.Equal("AFD0000000000001234511222333000181REP_P.txt", Afd.NomeArquivo(Rep, Emp));
    }

    [Fact]
    public void Aej_separa_por_pipe_e_conta_no_trailer()
    {
        var t = new DateTimeOffset(2026, 12, 3, 11, 0, 0, TimeSpan.Zero);
        var aej = new Aej().Cabecalho(Emp, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), t, SaoPaulo).Rep(1, Rep)
            .Vinculo(1, "123.456.789-09", "Ana | Teste")
            .HorarioContratual("0800-1200-1300-1700", 480, [(new TimeOnly(8, 0), new TimeOnly(12, 0)), (new TimeOnly(13, 0), new TimeOnly(17, 0))])
            .Marcacao(1, t, SaoPaulo, 1, 'E', 1, 'O', "0800-1200-1300-1700", null)
            .Marcacao(1, t.AddHours(4), SaoPaulo, null, 'S', 1, 'I', null, "Esqueceu de marcar")
            .Ausencia(1, 3, new DateOnly(2026, 12, 4), 30, 1)
            .Programa(Rep);
        var l = Portaria671.Latin1.GetString(aej.Concluir()).Split("\r\n");
        Assert.Equal("01|1|11222333000181|||Empresa Ltda|2026-12-01|2026-12-31|2026-12-03T08:00:00-0300|002", l[0]);
        Assert.Equal("02|1|3|00000000000012345", l[1]);
        Assert.Equal("03|1|12345678909|Ana   Teste", l[2]);
        Assert.Equal("04|0800-1200-1300-1700|480|0800|1200|1300|1700", l[3]);
        Assert.Equal("05|1|2026-12-03T08:00:00-0300|1|E|001|O|0800-1200-1300-1700|", l[4]);
        Assert.Equal("05|1|2026-12-03T12:00:00-0300||S|001|I||Esqueceu de marcar", l[5]);
        Assert.Equal("07|1|3|2026-12-04|30|1", l[6]);
        Assert.Equal("08|FSK Jornada|1.0|1|12345678000199|FSK IT|contato@fsk.local", l[7]);
        Assert.Equal("99|1|1|1|1|2|0|1|1", l[8]);
        Assert.Equal(100, l[9].Length);
    }
}
