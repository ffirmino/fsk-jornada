using System.IO.Compression;
using FskJornada.Application.Abstracoes;
using FskJornada.Application.Ponto;
using FskJornada.Calculo.Ponto;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Fiscal;

/// <summary>Identificação do REP-P e do programa de tratamento (seção "Rep" da configuração).</summary>
public sealed class OpcoesRep
{
    /// <summary>Número do registro do programa no INPI (17 dígitos no AFD). Vazio enquanto não houver registro.</summary>
    public string NumeroInpi { get; set; } = "";
    public string DocumentoDesenvolvedor { get; set; } = "";
    public string NomeDesenvolvedor { get; set; } = "FSK IT";
    public string Email { get; set; } = "";
    public string NomePrograma { get; set; } = "FSK Jornada";
    public string Versao { get; set; } = "1.0";

    public IdentificacaoRep Identificacao() => new(NumeroInpi, DocumentoDesenvolvedor, NomeDesenvolvedor, Email, NomePrograma, Versao);
}

public sealed record SituacaoFiscalDto(
    CertificadoInfo Certificado, string? NumeroInpi, string Programa, string Versao, string? Desenvolvedor,
    IReadOnlyList<string> Pendencias, long Marcacoes, long? UltimoNsr);

public sealed record ArquivoFiscal(string Nome, string ContentType, byte[] Conteudo);

/// <summary>
/// Arquivos para a fiscalização (Portaria 671): AFD do REP-P (marcações com o hash encadeado), AEJ do programa
/// de tratamento (o que o espelho apurou), ambos com o .p7s em CAdES; e o comprovante de cada marcação em PDF
/// assinado em PAdES.
/// </summary>
public sealed class FiscalCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IRelogio relogio, EscopoColaboradores escopo, EspelhoCasosDeUso espelho,
    ICadeiaAfd cadeia, IAssinadorDigital assinador, IGeradorComprovante comprovantes, OpcoesRep rep)
{
    private const int MaxDiasAfd = 366;

    public async Task<SituacaoFiscalDto> SituacaoAsync(CancellationToken ct)
    {
        var cert = assinador.Certificado;
        var pend = new List<string>();
        if (cert.Teste) pend.Add("Sem certificado digital configurado: os arquivos saem com um certificado de teste, que não vale para a fiscalização.");
        else if (!cert.IcpBrasil) pend.Add("O certificado configurado não é ICP-Brasil: a Portaria 671 exige assinatura qualificada.");
        if (!cert.Teste && cert.ValidoAte < relogio.Agora.AddDays(30)) pend.Add($"O certificado vence em {cert.ValidoAte:dd/MM/yyyy}.");
        if (Portaria671.Digitos(rep.NumeroInpi).Length == 0) pend.Add("O programa ainda não tem o número de registro no INPI: o AFD sai com zeros nesse campo.");
        if (Portaria671.Digitos(rep.DocumentoDesenvolvedor).Length is not (11 or 14)) pend.Add("Falta o CNPJ/CPF do desenvolvedor do REP-P (configuração Rep:DocumentoDesenvolvedor).");
        var qtd = await db.Marcacoes.LongCountAsync(ct);
        var ultimo = await db.Marcacoes.MaxAsync(m => (long?)m.Nsr, ct);
        return new SituacaoFiscalDto(cert, rep.NumeroInpi is { Length: > 0 } n ? n : null, rep.NomePrograma, rep.Versao,
            rep.NomeDesenvolvedor, pend, qtd, ultimo);
    }

    /// <summary>AFD das marcações entre as datas (inclusive), em .zip com o .txt e o .p7s.</summary>
    public async Task<ArquivoFiscal> AfdAsync(DateOnly de, DateOnly ate, CancellationToken ct)
    {
        if (ate < de) throw new DomainException("A data final é anterior à inicial.", "periodo_invalido");
        if (ate.DayNumber - de.DayNumber >= MaxDiasAfd) throw new DomainException("Gere o AFD em períodos de até um ano.", "periodo_longo");
        await cadeia.CompletarAsync(ct);

        var tenant = await TenantAsync(ct);
        var fuso = TimeZoneInfo.FindSystemTimeZoneById(tenant.FusoHorario);
        var inicio = Utc(de, fuso);
        var fim = Utc(ate.AddDays(1), fuso);
        var linhas = await (
            from a in db.MarcacoesAfd.AsNoTracking()
            join m in db.Marcacoes.AsNoTracking() on a.MarcacaoId equals m.Id
            where m.DataHoraUtc >= inicio && m.DataHoraUtc < fim
            orderby a.Nsr
            select a.Campos + a.Hash).ToListAsync(ct);

        var emp = new EmpregadorArquivo(tenant.Cnpj, tenant.RazaoSocial);
        var id = rep.Identificacao();
        var txt = Afd.Montar(emp, id, de, ate, relogio.Agora, fuso, linhas);
        var nome = Afd.NomeArquivo(id, emp);
        return Zip(Path.GetFileNameWithoutExtension(nome) + $"_{de:yyyyMMdd}_{ate:yyyyMMdd}.zip", nome, txt);
    }

    /// <summary>AEJ da competência: vínculos, horários contratuais, marcações tratadas, ausências e banco de horas.</summary>
    public async Task<ArquivoFiscal> AejAsync(string? competencia, CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(competencia, ct);
        var (colabs, espelhos, _) = await espelho.TodosAsync(faixa, ct);
        var tenant = faixa.Tenant;
        var fuso = faixa.Fuso;
        var id = rep.Identificacao();
        var movs = await db.MovimentosBanco.AsNoTracking()
            .Where(m => m.Tipo == TipoMovimentoBanco.Apuracao && m.Data >= faixa.De && m.Data <= faixa.Ate)
            .ToListAsync(ct);

        var aej = new Aej().Cabecalho(new EmpregadorArquivo(tenant.Cnpj, tenant.RazaoSocial), faixa.De, faixa.Ate, relogio.Agora, fuso).Rep(1, id);

        // Vínculos numerados na ordem; só quem tem algo no período.
        var vinculos = new List<(int Id, Domain.Core.Colaborador C, EspelhoDto E)>();
        foreach (var c in colabs)
        {
            var e = espelhos[c.Id];
            if (e.Dias.Count == 0) continue;
            vinculos.Add((vinculos.Count + 1, c, e));
        }
        foreach (var (v, c, _) in vinculos) aej.Vinculo(v, c.Cpf, c.Nome);

        var horarios = new Dictionary<string, (int Dur, List<(TimeOnly, TimeOnly)> Pares)>();
        foreach (var (_, _, e) in vinculos)
            foreach (var d in e.Dias.Where(d => d.Previsto is not null))
                horarios.TryAdd(CodigoHorario(d.Previsto!), (d.MinutosPrevistos, Pares(d.Previsto!)));
        foreach (var (cod, h) in horarios.OrderBy(h => h.Key, StringComparer.Ordinal)) aej.HorarioContratual(cod, h.Dur, h.Pares);

        foreach (var (v, _, e) in vinculos)
        {
            var motivos = e.Ajustes.ToDictionary(a => a.Id, a => a.Motivo);
            foreach (var d in e.Dias)
            {
                var i = 0;
                foreach (var m in d.Marcacoes.OrderBy(x => x.Local))
                {
                    var quando = new DateTimeOffset(m.Local, fuso.GetUtcOffset(m.Local));
                    var motivo = m.AjusteId is { } aj ? motivos.GetValueOrDefault(aj) ?? "Ajuste aprovado" : null;
                    if (!m.Conta)
                    {
                        aej.Marcacao(v, quando, fuso, 1, 'D', i / 2 + 1, 'O', null, motivo ?? "Desconsiderada por ajuste");
                        continue;
                    }
                    var entrada = i % 2 == 0;
                    var seq = i / 2 + 1;
                    var original = m.Origem == OrigemMarcacao.Original;
                    aej.Marcacao(v, quando, fuso, original ? 1 : null, entrada ? 'E' : 'S', seq, original ? 'O' : 'I',
                        entrada && seq == 1 && d.Previsto is not null ? CodigoHorario(d.Previsto) : null,
                        original ? null : motivo ?? "Incluída por ajuste");
                    i++;
                }
            }
        }

        foreach (var (v, c, _) in vinculos)
            if (!string.IsNullOrWhiteSpace(c.Matricula)) aej.MatriculaEsocial(v, c.Matricula);

        foreach (var (v, c, e) in vinculos)
        {
            foreach (var d in e.Dias)
            {
                if (d.Tipo == TipoDia.Dsr) aej.Ausencia(v, 1, d.Data);
                else if (d.Situacao == SituacaoDia.Falta) aej.Ausencia(v, 2, d.Data);
            }
            foreach (var m in movs.Where(m => m.ColaboradorId == c.Id && m.Minutos != 0))
                aej.Ausencia(v, 3, m.Data, Math.Abs(m.Minutos), m.Minutos > 0 ? 1 : 2);
        }

        aej.Programa(id);
        var bytes = aej.Concluir();
        var nome = $"AEJ_{Portaria671.Digitos(tenant.Cnpj)}_{faixa.Competencia.Replace("-", "")}.txt";
        return Zip(Path.ChangeExtension(nome, ".zip"), nome, bytes);
    }

    /// <summary>Comprovante da marcação em PDF assinado (PAdES).</summary>
    public async Task<ArquivoFiscal> ComprovanteAsync(Guid marcacaoId, EscopoEspelho nivel, CancellationToken ct)
    {
        var m = await db.Marcacoes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == marcacaoId, ct)
                ?? throw new DomainException("Marcação não encontrada.", "nao_encontrado");
        await escopo.GarantirAcessoAsync(m.ColaboradorId, nivel, ct);
        var afd = await db.MarcacoesAfd.AsNoTracking().FirstOrDefaultAsync(a => a.MarcacaoId == m.Id, ct);
        if (afd is null)
        {
            await cadeia.CompletarAsync(ct);
            afd = await db.MarcacoesAfd.AsNoTracking().FirstAsync(a => a.MarcacaoId == m.Id, ct);
        }
        var c = await db.Colaboradores.AsNoTracking().FirstAsync(x => x.Id == m.ColaboradorId, ct);
        var est = await db.Estabelecimentos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c.EstabelecimentoId, ct);
        var tenant = await TenantAsync(ct);
        var local = est is null ? tenant.NomeExibicao : string.IsNullOrWhiteSpace(est.Endereco) ? est.Nome : $"{est.Nome} — {est.Endereco}";
        var caepfCno = est is { TipoDocumento: Domain.Core.TipoDocumentoEstabelecimento.Caepf or Domain.Core.TipoDocumentoEstabelecimento.Cno } ? est.Documento : null;

        var pdf = await comprovantes.GerarAsync(new DadosComprovante(
            tenant.RazaoSocial, tenant.Cnpj, caepfCno, local, rep.NumeroInpi, rep.NomePrograma, c.Nome, c.Cpf,
            m.DataHoraUtc, m.RecebidaEm ?? m.DataHoraUtc, m.Fuso, m.Nsr, afd.Hash, m.Offline), ct);
        var nome = $"comprovante-{m.Nsr:000000000}-{TimeZoneInfo.ConvertTime(m.DataHoraUtc, TimeZoneInfo.FindSystemTimeZoneById(m.Fuso)):yyyyMMdd-HHmm}.pdf";
        return new ArquivoFiscal(nome, "application/pdf", pdf);
    }

    // ---------- Apoio ----------

    private async Task<Domain.Core.Tenant> TenantAsync(CancellationToken ct)
    {
        var tid = contexto.TenantId ?? throw new TenantNaoInformadoException();
        return await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tid, ct);
    }

    private ArquivoFiscal Zip(string nomeZip, string nomeTxt, byte[] txt)
    {
        var p7s = assinador.AssinarDestacado(txt);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Adicionar(zip, nomeTxt, txt);
            Adicionar(zip, nomeTxt + ".p7s", p7s);
        }
        return new ArquivoFiscal(nomeZip, "application/zip", ms.ToArray());
    }

    private static void Adicionar(ZipArchive zip, string nome, byte[] conteudo)
    {
        var e = zip.CreateEntry(nome, CompressionLevel.Optimal);
        using var s = e.Open();
        s.Write(conteudo);
    }

    private static DateTimeOffset Utc(DateOnly dia, TimeZoneInfo fuso)
    {
        var local = dia.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, fuso.GetUtcOffset(local)).ToUniversalTime();
    }

    private static string CodigoHorario(HorarioPrevisto h) =>
        h.TemIntervalo ? $"{h.Entrada:HHmm}-{h.SaidaIntervalo:HHmm}-{h.RetornoIntervalo:HHmm}-{h.Saida:HHmm}" : $"{h.Entrada:HHmm}-{h.Saida:HHmm}";

    private static List<(TimeOnly, TimeOnly)> Pares(HorarioPrevisto h) =>
        h.TemIntervalo ? [(h.Entrada, h.SaidaIntervalo!.Value), (h.RetornoIntervalo!.Value, h.Saida)] : [(h.Entrada, h.Saida)];
}
