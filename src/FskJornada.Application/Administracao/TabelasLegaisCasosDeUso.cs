using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FskJornada.Application.Abstracoes;
using FskJornada.Calculo.Tributario;
using FskJornada.Domain.Calculo;
using FskJornada.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Administracao;

public sealed record TabelaLegalDto(Guid Id, TipoTabelaLegal Tipo, DateOnly VigenciaInicio, string Fonte, JsonElement Dados, DateTimeOffset CriadoEm);

public sealed record PropostaDto(Guid Id, TipoTabelaLegal Tipo, DateOnly VigenciaInicio, string Fonte, string Origem, string? Diferencas,
                                 StatusProposta Status, JsonElement Dados, DateTimeOffset CriadaEm, DateTimeOffset? DecididaEm, string? Motivo);

public sealed record PainelTabelasDto(IReadOnlyList<TabelaLegalDto> Vigencias, IReadOnlyList<PropostaDto> Propostas,
                                      IReadOnlyList<string> Alertas, string? FonteExterna);

public sealed record NovaProposta(TipoTabelaLegal Tipo, DateOnly VigenciaInicio, string Fonte, JsonElement Dados);

public sealed record CasoConferencia(string Caso, decimal? Atual, decimal Proposto);

/// <summary>Arquivo publicado pela FSK com as tabelas (o mesmo formato que a fonte externa deve servir).</summary>
public sealed record ArquivoTabelas(int Versao, IReadOnlyList<ItemArquivoTabelas> Tabelas);
public sealed record ItemArquivoTabelas(TipoTabelaLegal Tipo, DateOnly VigenciaInicio, string Fonte, JsonElement Dados);

/// <summary>
/// Tabelas legais: nada entra no cálculo sem passar por uma proposta conferida por um administrador do
/// sistema. Propostas vêm do cadastro manual ou do monitor diário da fonte externa.
/// </summary>
public sealed class TabelasLegaisCasosDeUso(IJornadaDbContext db, IContextoExecucao contexto, IRelogio relogio, IFonteTabelasLegais fonte)
{
    public async Task<PainelTabelasDto> PainelAsync(CancellationToken ct)
    {
        var vigencias = await db.TabelasLegais.AsNoTracking().OrderBy(t => t.Tipo).ThenByDescending(t => t.VigenciaInicio).ToListAsync(ct);
        var propostas = await db.PropostasTabelas.AsNoTracking()
            .OrderBy(p => p.Status).ThenByDescending(p => p.CriadoEm).Take(50).ToListAsync(ct);
        return new PainelTabelasDto(
            vigencias.Select(t => new TabelaLegalDto(t.Id, t.Tipo, t.VigenciaInicio, t.Fonte, Json(t.Dados), t.CriadoEm)).ToList(),
            propostas.Select(Dto).ToList(), await AlertasAsync(ct), fonte.Endereco);
    }

    /// <summary>Tabelas que já deviam ter sido trocadas. Hoje só o INSS (e o salário mínimo dentro dele) muda todo janeiro.</summary>
    public async Task<IReadOnlyList<string>> AlertasAsync(CancellationToken ct)
    {
        var hoje = Hoje();
        var alertas = new List<string>();
        if (hoje.Month > 1 || hoje.Day >= 15)
        {
            var ultimaInss = await db.TabelasLegais.AsNoTracking().Where(t => t.Tipo == TipoTabelaLegal.Inss)
                .MaxAsync(t => (DateOnly?)t.VigenciaInicio, ct);
            if (ultimaInss is null || ultimaInss.Value.Year < hoje.Year)
                alertas.Add($"Não há tabela de INSS/salário mínimo de {hoje.Year}: os cálculos estão usando valores de {ultimaInss?.Year.ToString() ?? "nenhum ano"}.");
        }
        var pendentes = await db.PropostasTabelas.CountAsync(p => p.Status == StatusProposta.Pendente, ct);
        if (pendentes > 0) alertas.Add($"{pendentes} {(pendentes == 1 ? "proposta aguarda" : "propostas aguardam")} conferência.");
        return alertas;
    }

    public async Task<PropostaDto> ProporAsync(NovaProposta p, CancellationToken ct)
    {
        var proposta = await CriarPropostaAsync(p.Tipo, p.VigenciaInicio, p.Fonte, p.Dados.GetRawText(), "Cadastro manual", ct)
                       ?? throw new DomainException("Já existe uma tabela igual para esta vigência (ou uma proposta pendente igual).", "sem_mudanca");
        await db.SaveChangesAsync(ct);
        return Dto(proposta);
    }

    /// <summary>Casos fixos calculados com a tabela vigente e com a proposta, lado a lado.</summary>
    public async Task<IReadOnlyList<CasoConferencia>> ConferenciaAsync(Guid id, CancellationToken ct)
    {
        var p = await db.PropostasTabelas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrada();
        var atual = await VigentesAsync(p.VigenciaInicio, ct);
        var proposta = Substituir(atual, p.Tipo, p.Dados);
        var casos = new List<CasoConferencia>();

        void Caso(string nome, Func<TabelasVigentes, decimal> conta) =>
            casos.Add(new CasoConferencia(nome, atual is null ? null : conta(atual), conta(proposta!)));

        switch (p.Tipo)
        {
            case TipoTabelaLegal.Inss:
                Caso("Salário mínimo", t => t.Inss.SalarioMinimo);
                Caso("Teto", t => t.Inss.Teto);
                Caso("INSS de empregado com R$ 3.000", t => Previdencia.InssEmpregado(3000, t.Inss));
                Caso("INSS de empregado no teto", t => Previdencia.InssEmpregado(t.Inss.Teto, t.Inss));
                Caso("INSS do sócio com pró-labore de R$ 10.000", t => Math.Round(Math.Min(10000, t.Inss.Teto) * t.Inss.AliquotaContribuinteIndividual, 2));
                break;
            case TipoTabelaLegal.Irrf:
                foreach (var r in new[] { 3000m, 5000m, 6000m, 7350m, 10000m })
                    Caso($"IRRF de R$ {r:N0} (desconto simplificado)", t => CalculadoraPj.Irrf(r, 0, 0, t.Irrf).Imposto);
                break;
            case TipoTabelaLegal.ParametrosTrabalho:
                Caso("Custo anual de CLT com R$ 5.000 no Simples", t => CalculadoraClt.Calcular(new EntradaClt(5000), t).Anual.CustoEmpresa);
                Caso("Custo anual de CLT com R$ 5.000 no Lucro Presumido",
                    t => CalculadoraClt.Calcular(new EntradaClt(5000, Regime: RegimeEmpregador.LucroPresumidoOuReal), t).Anual.CustoEmpresa);
                Caso("FGTS anual de CLT com R$ 5.000", t => CalculadoraClt.Calcular(new EntradaClt(5000), t).Anual.Fgts);
                Caso("Líquido de cooperado com produção de R$ 10.000", t => CalculadoraCooperado.Calcular(new EntradaCooperado(10000), t).Liquido);
                break;
            default:
                foreach (var f in new[] { 10000m, 20000m, 60000m, 150000m })
                    Caso($"No bolso com faturamento de R$ {f:N0} e pró-labore ideal", t => CalculadoraPj.Calcular(new EntradaPj(f), t).Ideal.LiquidoTotal);
                break;
        }
        return casos;
    }

    public async Task<PropostaDto> AplicarAsync(Guid id, CancellationToken ct)
    {
        var p = await db.PropostasTabelas.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrada();
        var existente = await db.TabelasLegais.FirstOrDefaultAsync(t => t.Tipo == p.Tipo && t.VigenciaInicio == p.VigenciaInicio, ct);
        if (existente is null) db.TabelasLegais.Add(new TabelaLegal(p.Tipo, p.VigenciaInicio, p.Dados, p.Fonte));
        else existente.Corrigir(p.Dados, p.Fonte);
        p.Aplicar(Usuario(), relogio.Agora);
        await db.SaveChangesAsync(ct);
        return Dto(p);
    }

    public async Task<PropostaDto> DescartarAsync(Guid id, string? motivo, CancellationToken ct)
    {
        var p = await db.PropostasTabelas.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrada();
        p.Descartar(Usuario(), motivo, relogio.Agora);
        await db.SaveChangesAsync(ct);
        return Dto(p);
    }

    /// <summary>Lê o arquivo da fonte externa e cria propostas para o que for novo ou diferente. Devolve quantas criou.</summary>
    public async Task<(int Criadas, IReadOnlyList<string> Erros)> ProcessarArquivoAsync(string json, string origem, CancellationToken ct)
    {
        ArquivoTabelas? arquivo;
        try { arquivo = JsonSerializer.Deserialize<ArquivoTabelas>(json, Opcoes); }
        catch (JsonException e) { return (0, [$"Arquivo inválido: {e.Message}"]); }
        if (arquivo is null || arquivo.Versao != 1) return (0, ["Arquivo sem \"versao\": 1."]);

        var criadas = 0;
        var erros = new List<string>();
        foreach (var item in arquivo.Tabelas)
        {
            try
            {
                if (await CriarPropostaAsync(item.Tipo, item.VigenciaInicio, item.Fonte, item.Dados.GetRawText(), origem, ct) is not null) criadas++;
            }
            catch (DomainException e) { erros.Add($"{item.Tipo} {item.VigenciaInicio:dd/MM/yyyy}: {e.Message}"); }
        }
        await db.SaveChangesAsync(ct);
        return (criadas, erros);
    }

    /// <summary>Exporta as vigências no formato do arquivo da fonte (para publicar num gist/repositório).</summary>
    public async Task<ArquivoTabelas> ExportarAsync(CancellationToken ct)
    {
        var todas = await db.TabelasLegais.AsNoTracking().OrderBy(t => t.Tipo).ThenBy(t => t.VigenciaInicio).ToListAsync(ct);
        return new ArquivoTabelas(1, todas.Select(t => new ItemArquivoTabelas(t.Tipo, t.VigenciaInicio, t.Fonte, Json(t.Dados))).ToList());
    }

    public Task<string?> BaixarFonteAsync(CancellationToken ct) => fonte.BaixarAsync(ct);
    public string? EnderecoFonte => fonte.Endereco;

    // ---------- Núcleo ----------

    private async Task<PropostaTabelaLegal?> CriarPropostaAsync(TipoTabelaLegal tipo, DateOnly vigencia, string fonteLegal, string dados, string origem, CancellationToken ct)
    {
        var canonico = Validar(tipo, dados);
        var existente = await db.TabelasLegais.AsNoTracking().FirstOrDefaultAsync(t => t.Tipo == tipo && t.VigenciaInicio == vigencia, ct);
        if (existente is not null && Igual(existente.Dados, canonico)) return null;

        var pendentes = await db.PropostasTabelas.AsNoTracking()
            .Where(p => p.Tipo == tipo && p.VigenciaInicio == vigencia && p.Status != StatusProposta.Aplicada).ToListAsync(ct);
        // Não repete o que já está esperando nem o que alguém já descartou com o mesmo conteúdo.
        if (pendentes.Any(p => Igual(p.Dados, canonico))) return null;

        var referencia = existente ?? await db.TabelasLegais.AsNoTracking()
            .Where(t => t.Tipo == tipo && t.VigenciaInicio < vigencia).OrderByDescending(t => t.VigenciaInicio).FirstOrDefaultAsync(ct);
        var diferencas = referencia is null ? "Tabela nova (não há vigência anterior)."
            : (existente is not null ? "Correção da mesma vigência: " : $"Em relação à vigência de {referencia.VigenciaInicio:dd/MM/yyyy}: ")
              + Diferencas(referencia.Dados, canonico);

        var p = new PropostaTabelaLegal(tipo, vigencia, canonico, fonteLegal, origem, diferencas);
        db.PropostasTabelas.Add(p);
        return p;
    }

    /// <summary>Confere a forma e os limites de cada tipo e devolve o JSON canônico (o mesmo que o cálculo lê).</summary>
    public static string Validar(TipoTabelaLegal tipo, string dados)
    {
        try
        {
            switch (tipo)
            {
                case TipoTabelaLegal.Inss:
                    var inss = JsonTabelas.Ler<TabelaInss>(dados);
                    Faixas(inss.FaixasEmpregado, ultimaSemLimite: false, "INSS");
                    Exigir(inss.SalarioMinimo > 0 && inss.Teto > inss.SalarioMinimo, "Salário mínimo e teto inválidos.");
                    Exigir(inss.AliquotaContribuinteIndividual is > 0 and < 0.3m, "Alíquota do contribuinte individual fora de 0–30%.");
                    Exigir(inss.FaixasEmpregado[^1].Ate == inss.Teto, "A última faixa do INSS precisa terminar no teto.");
                    return JsonTabelas.Serializar(inss);
                case TipoTabelaLegal.Irrf:
                    var irrf = JsonTabelas.Ler<TabelaIrrf>(dados);
                    Faixas(irrf.Faixas, ultimaSemLimite: true, "IRRF");
                    Exigir(irrf.DeducaoDependente > 0 && irrf.DescontoSimplificado > 0, "Deduções inválidas.");
                    Exigir(irrf.RedutorLimiteSuperior >= irrf.RedutorLimiteIsencao && irrf.RedutorFator >= 0, "Redutor inválido.");
                    return JsonTabelas.Serializar(irrf);
                case TipoTabelaLegal.SimplesAnexoIII or TipoTabelaLegal.SimplesAnexoV:
                    var s = JsonTabelas.Ler<TabelaSimples>(dados);
                    Exigir(s.Anexo == (tipo == TipoTabelaLegal.SimplesAnexoIII ? "III" : "V"), "O campo \"anexo\" não confere com o tipo.");
                    Faixas(s.Faixas, ultimaSemLimite: false, $"Anexo {s.Anexo}");
                    return JsonTabelas.Serializar(s);
                case TipoTabelaLegal.ParametrosTrabalho:
                    var w = JsonTabelas.Ler<ParametrosTrabalho>(dados);
                    decimal[] pcts = [w.Fgts, w.InssPatronal, w.RatPadrao, w.TerceirosPadrao, w.AliquotaCooperado, w.LimiteDescontoValeTransporte, w.AdicionalNoturno];
                    Exigir(pcts.All(x => x is >= 0 and < 1), "Percentuais do trabalho fora de 0–100% (use 0,08 para 8%).");
                    Exigir(w.FapPadrao is >= 0.5m and <= 2m, "FAP fora de 0,5 a 2,0.");
                    Exigir(w.Fgts > 0 && w.InssPatronal > 0 && w.AliquotaCooperado > 0, "FGTS, INSS patronal e alíquota do cooperado precisam ser positivos.");
                    return JsonTabelas.Serializar(w);
                default:
                    var p = JsonTabelas.Ler<ParametrosPj>(dados);
                    Exigir(p.FatorRMinimo is > 0 and < 1 && p.DividendosAliquota is >= 0 and < 1, "Percentuais fora de 0–100%.");
                    Exigir(p.DividendosLimiteMensal > 0 && p.IrpfmLimiteAnual > 0 && p.LimiteSimples > 0, "Limites precisam ser positivos.");
                    return JsonTabelas.Serializar(p);
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            throw new DomainException($"Dados da tabela {tipo} não estão no formato esperado: {e.Message}", "tabela_invalida");
        }
    }

    private static void Faixas(IReadOnlyList<FaixaProgressiva>? faixas, bool ultimaSemLimite, string nome)
    {
        Exigir(faixas is { Count: > 0 }, $"{nome}: informe as faixas.");
        decimal anterior = 0;
        for (var i = 0; i < faixas!.Count; i++)
        {
            var f = faixas[i];
            Exigir(f.Aliquota is >= 0 and < 1 && f.Deduzir >= 0, $"{nome}, faixa {i + 1}: alíquota (0 a 1) ou parcela a deduzir inválida.");
            var ultima = i == faixas.Count - 1;
            if (ultima && ultimaSemLimite) Exigir(f.Ate is null, $"{nome}: a última faixa não tem limite (\"ate\": null).");
            else
            {
                Exigir(f.Ate is { } a && a > anterior, $"{nome}, faixa {i + 1}: limite precisa ser maior que o da faixa anterior.");
                anterior = f.Ate!.Value;
            }
        }
    }

    private static void Exigir(bool condicao, string mensagem)
    {
        if (!condicao) throw new DomainException(mensagem, "tabela_invalida");
    }

    private async Task<TabelasVigentes?> VigentesAsync(DateOnly data, CancellationToken ct)
    {
        var todas = await db.TabelasLegais.AsNoTracking().Where(t => t.VigenciaInicio <= data).ToListAsync(ct);
        var v = todas.GroupBy(t => t.Tipo).ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.VigenciaInicio).First().Dados);
        if (v.Count < 6) return null;
        return new TabelasVigentes(JsonTabelas.Ler<TabelaInss>(v[TipoTabelaLegal.Inss]), JsonTabelas.Ler<TabelaIrrf>(v[TipoTabelaLegal.Irrf]),
            JsonTabelas.Ler<TabelaSimples>(v[TipoTabelaLegal.SimplesAnexoIII]), JsonTabelas.Ler<TabelaSimples>(v[TipoTabelaLegal.SimplesAnexoV]),
            JsonTabelas.Ler<ParametrosPj>(v[TipoTabelaLegal.ParametrosPj]), JsonTabelas.Ler<ParametrosTrabalho>(v[TipoTabelaLegal.ParametrosTrabalho]), []);
    }

    private static TabelasVigentes Substituir(TabelasVigentes? t, TipoTabelaLegal tipo, string dados)
    {
        var b = t ?? Tabelas2026.Todas(); // sem tabelas no banco: completa com as de 2026 só para a conferência
        return tipo switch
        {
            TipoTabelaLegal.Inss => b with { Inss = JsonTabelas.Ler<TabelaInss>(dados) },
            TipoTabelaLegal.Irrf => b with { Irrf = JsonTabelas.Ler<TabelaIrrf>(dados) },
            TipoTabelaLegal.SimplesAnexoIII => b with { AnexoIII = JsonTabelas.Ler<TabelaSimples>(dados) },
            TipoTabelaLegal.SimplesAnexoV => b with { AnexoV = JsonTabelas.Ler<TabelaSimples>(dados) },
            TipoTabelaLegal.ParametrosTrabalho => b with { Trabalho = JsonTabelas.Ler<ParametrosTrabalho>(dados) },
            _ => b with { Parametros = JsonTabelas.Ler<ParametrosPj>(dados) },
        };
    }


    /// <summary>Lista campo a campo o que mudou (no máximo 30 linhas).</summary>
    public static string Diferencas(string antes, string depois)
    {
        var a = Achatar(JsonNode.Parse(antes));
        var d = Achatar(JsonNode.Parse(depois));
        var linhas = d.Where(kv => !a.TryGetValue(kv.Key, out var v) || v != kv.Value)
            .Select(kv => $"{kv.Key}: {a.GetValueOrDefault(kv.Key) ?? "—"} → {kv.Value}")
            .Concat(a.Keys.Except(d.Keys).Select(k => $"{k}: {a[k]} → —"))
            .ToList();
        return linhas.Count == 0 ? "nenhuma mudança de valor" : string.Join("; ", linhas.Take(30)) + (linhas.Count > 30 ? $" (+{linhas.Count - 30})" : "");
    }

    private static Dictionary<string, string> Achatar(JsonNode? no, string prefixo = "")
    {
        var r = new Dictionary<string, string>();
        switch (no)
        {
            case JsonObject o:
                foreach (var (k, v) in o) foreach (var kv in Achatar(v, prefixo == "" ? k : $"{prefixo}.{k}")) r[kv.Key] = kv.Value;
                break;
            case JsonArray arr:
                for (var i = 0; i < arr.Count; i++) foreach (var kv in Achatar(arr[i], $"{prefixo}[{i + 1}]")) r[kv.Key] = kv.Value;
                break;
            default:
                // 1621.00 e 1621 são o mesmo valor: números entram normalizados para não poluir o diff.
                r[prefixo] = no is JsonValue jv && jv.TryGetValue<decimal>(out var n)
                    ? n.ToString("0.############", System.Globalization.CultureInfo.InvariantCulture)
                    : no?.ToJsonString() ?? "null";
                break;
        }
        return r;
    }

    private static bool Igual(string a, string b) => JsonNode.DeepEquals(JsonNode.Parse(a), JsonNode.Parse(b));

    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web)
    { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();

    private static PropostaDto Dto(PropostaTabelaLegal p) => new(p.Id, p.Tipo, p.VigenciaInicio, p.Fonte, p.Origem, p.Diferencas, p.Status,
        Json(p.Dados), p.CriadoEm, p.DecididaEm, p.Motivo);

    private Guid Usuario() => contexto.UsuarioId ?? throw new AcessoNegadoException("Não autenticado.", "nao_autenticado");
    private DateOnly Hoje() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(relogio.Agora.UtcDateTime,
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")));
    private static DomainException NaoEncontrada() => new("Proposta não encontrada.", "nao_encontrado");
}
