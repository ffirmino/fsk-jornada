using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Text;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class FiscalTests(BancoFixture banco)
{
    private static int _seq;

    [Fact]
    public async Task Afd_aej_e_comprovante_saem_no_leiaute_e_assinados()
    {
        var (pessoa, disp, _) = await FuncionarioAsync();
        var m1 = await Ler(await Marcar(pessoa, disp));
        await Task.Delay(1100);
        var m2 = await Ler(await Marcar(pessoa, disp));
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);

        // Situação: sem certificado configurado, avisa que é de teste.
        var sit = await Ler(await rh.GetAsync("/api/v1/fiscal/situacao"));
        Assert.True(sit.GetProperty("certificado").GetProperty("teste").GetBoolean());
        Assert.NotEmpty(sit.GetProperty("pendencias").EnumerateArray());

        // AFD de hoje: zip com o .txt e o .p7s que confere com o .txt.
        var hoje = DateTime.UtcNow.AddHours(-3).ToString("yyyy-MM-dd");
        var r = await rh.GetAsync($"/api/v1/fiscal/afd?de={hoje}&ate={hoje}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var (txt, p7s) = Abrir(await r.Content.ReadAsByteArrayAsync(), "AFD");
        Assert.EndsWith("REP_P.txt", txt.Nome);
        var cms = new SignedCms(new ContentInfo(txt.Bytes), detached: true);
        cms.Decode(p7s);
        cms.CheckSignature(verifySignatureOnly: true);
        Assert.Contains(cms.SignerInfos[0].SignedAttributes.Cast<CryptographicAttributeObject>(), a => a.Oid.Value == "1.2.840.113549.1.9.16.2.47");

        var linhas = Encoding.Latin1.GetString(txt.Bytes).Split("\r\n");
        Assert.Equal(302, linhas[0].Length);
        var regs = linhas.Where(l => l.Length == 137 && l[9] == '7').ToList();
        var nsr1 = m1.GetProperty("nsr").GetInt64();
        var nsr2 = m2.GetProperty("nsr").GetInt64();
        var l1 = Assert.Single(regs, l => long.Parse(l[..9]) == nsr1);
        var l2 = Assert.Single(regs, l => long.Parse(l[..9]) == nsr2);
        // Cadeia: o hash é o SHA-256 dos campos 1 a 7 com o hash do registro anterior da empresa.
        if (nsr2 == nsr1 + 1)
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.Latin1.GetBytes(l2[..73] + l1[73..]))), l2[73..]);
        for (var i = 1; i < regs.Count; i++)
            if (long.Parse(regs[i][..9]) == long.Parse(regs[i - 1][..9]) + 1)
                Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.Latin1.GetBytes(regs[i][..73] + regs[i - 1][73..]))), regs[i][73..]);
        var trailer = linhas.Single(l => l.StartsWith("999999999"));
        Assert.Equal(regs.Count, int.Parse(trailer[54..63]));
        Assert.StartsWith("ASSINATURA_DIGITAL_EM_ARQUIVO_P7S", linhas[^2]);
        Assert.Equal("", linhas[^1]);

        await Erro(rh.GetAsync("/api/v1/fiscal/afd?de=2026-12-10&ate=2026-12-01"), "periodo_invalido");
        Assert.Equal(HttpStatusCode.Forbidden, (await pessoa.GetAsync($"/api/v1/fiscal/afd?de={hoje}&ate={hoje}")).StatusCode);

        // AEJ da competência: começa no 01, termina no 99 e na assinatura; .p7s confere.
        var ra = await rh.GetAsync("/api/v1/fiscal/aej");
        Assert.Equal(HttpStatusCode.OK, ra.StatusCode);
        var (aej, aejP7s) = Abrir(await ra.Content.ReadAsByteArrayAsync(), "AEJ");
        var cmsA = new SignedCms(new ContentInfo(aej.Bytes), detached: true);
        cmsA.Decode(aejP7s);
        cmsA.CheckSignature(verifySignatureOnly: true);
        var la = Encoding.Latin1.GetString(aej.Bytes).Split("\r\n");
        Assert.StartsWith("01|1|", la[0]);
        Assert.StartsWith("02|1|3|", la[1]);
        var tr = la.Single(l => l.StartsWith("99|")).Split('|');
        Assert.Equal(la.Count(l => l.StartsWith("05|")).ToString(), tr[5]);
        Assert.Equal(la.Count(l => l.StartsWith("03|")).ToString(), tr[3]);
        Assert.StartsWith("ASSINATURA_DIGITAL_EM_ARQUIVO_P7S", la[^2]);

        // Comprovante da própria marcação: PDF com assinatura embutida (ByteRange).
        var id = m2.GetProperty("id").GetGuid();
        var rc = await pessoa.GetAsync($"/api/v1/marcacoes/{id}/comprovante.pdf");
        Assert.True(rc.IsSuccessStatusCode, await rc.Content.ReadAsStringAsync());
        Assert.Equal("application/pdf", rc.Content.Headers.ContentType!.MediaType);
        var pdf = Encoding.Latin1.GetString(await rc.Content.ReadAsByteArrayAsync());
        Assert.StartsWith("%PDF-", pdf);
        Assert.Contains("/ByteRange", pdf);
        Assert.Contains("/Sig", pdf);

        // Outro colaborador não baixa o comprovante de quem ele não gere.
        var (outro, _, _) = await FuncionarioAsync();
        Assert.False((await outro.GetAsync($"/api/v1/marcacoes/{id}/comprovante.pdf")).IsSuccessStatusCode);
    }

    private static ((string Nome, byte[] Bytes) Txt, byte[] P7s) Abrir(byte[] zip, string prefixo)
    {
        using var z = new ZipArchive(new MemoryStream(zip));
        var txt = z.Entries.Single(e => e.Name.EndsWith(".txt"));
        var p7s = z.Entries.Single(e => e.Name == txt.Name + ".p7s");
        Assert.StartsWith(prefixo, txt.Name);
        return ((txt.Name, Bytes(txt)), Bytes(p7s));
    }

    private static byte[] Bytes(ZipArchiveEntry e)
    {
        using var s = e.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private async Task<(HttpClient Cliente, string Dispositivo, Guid ColaboradorId)> FuncionarioAsync()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var n = Interlocked.Increment(ref _seq);
        var estab = await Ler(await admin.PostAsJsonAsync("/api/v1/estabelecimentos", new
        {
            nome = $"Fiscal {n}", tipoDocumento = "Cnpj", documento = "11222333000181",
            latitude = -23.564224m, longitude = -46.652857m, raioMetros = 150,
        }));
        var colab = await Ler(await admin.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome = $"Fiscal {n}", cpf = Cpf(), estabelecimentoId = estab.GetProperty("id").GetGuid(),
            tipoVinculo = "CLT", dataAdmissao = "2026-01-05",
        }));
        var email = $"fiscal{n}.{Guid.NewGuid():N}@teste.local";
        await Ler(await admin.PostAsJsonAsync("/api/v1/usuarios", new
        {
            nome = $"Fiscal {n}", email, senhaInicial = "Marcar2026", perfis = new[] { "Operador" },
            colaboradorId = colab.GetProperty("id").GetGuid(),
        }));
        var login = await Ler(await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, senha = "Marcar2026" }));
        var cliente = banco.ClienteCom(login.GetProperty("accessToken").GetString()!);
        var disp = await Ler(await cliente.PostAsJsonAsync("/api/v1/dispositivos", new { nome = "Chrome de teste", tipo = "Extensao" }));
        return (cliente, disp.GetProperty("token").GetString()!, colab.GetProperty("id").GetGuid());
    }

    private static Task<HttpResponseMessage> Marcar(HttpClient c, string dispositivo)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/marcacoes")
        {
            Content = JsonContent.Create(new { latitude = -23.5643m, longitude = -46.6529m, precisaoM = 20, hostname = "NB-FISCAL" }),
        };
        req.Headers.Add("X-Dispositivo-Token", dispositivo);
        return c.SendAsync(req);
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task Erro(Task<HttpResponseMessage> t, string codigo)
    {
        var r = await t;
        Assert.False(r.IsSuccessStatusCode);
        Assert.Equal(codigo, JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("codigo").GetString());
    }

    private static string Cpf()
    {
        var d = new int[11];
        var r = Random.Shared;
        for (var i = 0; i < 9; i++) d[i] = r.Next(10);
        d[0] = 1 + r.Next(9);
        for (var t = 9; t < 11; t++)
        {
            var soma = 0;
            for (var i = 0; i < t; i++) soma += d[i] * (t + 1 - i);
            var resto = soma % 11;
            d[t] = resto < 2 ? 0 : 11 - resto;
        }
        return string.Concat(d);
    }
}
