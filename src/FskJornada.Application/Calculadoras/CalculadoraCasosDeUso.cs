using FskJornada.Application.Abstracoes;
using FskJornada.Calculo.Tributario;
using FskJornada.Domain.Calculo;
using FskJornada.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Calculadoras;

public sealed record TabelaInfo(TipoTabelaLegal Tipo, DateOnly VigenciaInicio, string Fonte);

public sealed record TabelasDto(DateOnly Referencia, IReadOnlyList<TabelaInfo> Tabelas, TabelasVigentes Valores);

public sealed record SimulacaoPjDto(ResultadoPj Resultado, TabelasDto Tabelas);
public sealed record SimulacaoCltDto(ResultadoClt Resultado, TabelasDto Tabelas);
public sealed record SimulacaoCooperadoDto(ResultadoCooperado Resultado, TabelasDto Tabelas);
public sealed record ComparativoDto(ResultadoComparativo Resultado, TabelasDto Tabelas);

public sealed record SimulacaoSalvaDto(Guid Id, TipoSimulacao Tipo, string Nome, System.Text.Json.JsonElement Entrada, DateTimeOffset CriadoEm, DateTimeOffset? AtualizadoEm);
public sealed record SalvarSimulacaoRequest(TipoSimulacao Tipo, string Nome, System.Text.Json.JsonElement Entrada);

/// <summary>Calculadoras tributárias. As tabelas vêm do banco pela vigência da data de referência (padrão: hoje).</summary>
public sealed class CalculadoraCasosDeUso(IJornadaDbContext db, IRelogio relogio, IContextoExecucao contexto)
{
    public async Task<TabelasDto> TabelasAsync(DateOnly? data, CancellationToken ct)
    {
        var referencia = data ?? DateOnly.FromDateTime(relogio.Agora.UtcDateTime.AddHours(-3));
        var todas = await db.TabelasLegais.AsNoTracking()
            .Where(t => t.VigenciaInicio <= referencia && (t.VigenciaFim == null || t.VigenciaFim >= referencia))
            .ToListAsync(ct);
        var vigentes = todas.GroupBy(t => t.Tipo).ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.VigenciaInicio).First());

        TabelaLegal Pegar(TipoTabelaLegal tipo) => vigentes.GetValueOrDefault(tipo)
            ?? throw new DomainException($"Não há tabela de {tipo} vigente em {referencia:dd/MM/yyyy}.", "tabela_ausente");

        var inss = Pegar(TipoTabelaLegal.Inss);
        var irrf = Pegar(TipoTabelaLegal.Irrf);
        var iii = Pegar(TipoTabelaLegal.SimplesAnexoIII);
        var v = Pegar(TipoTabelaLegal.SimplesAnexoV);
        var par = Pegar(TipoTabelaLegal.ParametrosPj);
        var trab = Pegar(TipoTabelaLegal.ParametrosTrabalho);
        var usadas = new[] { inss, irrf, iii, v, par, trab };

        var valores = new TabelasVigentes(JsonTabelas.Ler<TabelaInss>(inss.Dados), JsonTabelas.Ler<TabelaIrrf>(irrf.Dados),
            JsonTabelas.Ler<TabelaSimples>(iii.Dados), JsonTabelas.Ler<TabelaSimples>(v.Dados), JsonTabelas.Ler<ParametrosPj>(par.Dados),
            JsonTabelas.Ler<ParametrosTrabalho>(trab.Dados), usadas.Select(t => t.Fonte).ToList());
        return new TabelasDto(referencia, usadas.Select(t => new TabelaInfo(t.Tipo, t.VigenciaInicio, t.Fonte)).ToList(), valores);
    }

    public async Task<SimulacaoPjDto> SimularPjAsync(EntradaPj e, DateOnly? data, CancellationToken ct)
    {
        if (e.FaturamentoMensal is <= 0 or > 10_000_000) throw new DomainException("Informe um faturamento mensal entre R$ 0,01 e R$ 10 milhões.", "faturamento_invalido");
        if (e.ProLabore is < 0 || e.ProLabore > e.FaturamentoMensal) throw new DomainException("O pró-labore precisa ficar entre zero e o faturamento.", "pro_labore_invalido");
        if (e.Dependentes is < 0 or > 20) throw new DomainException("Dependentes: de 0 a 20.", "dependentes_invalido");
        if (e.FolhaFuncionariosMensal < 0 || e.OutrasDespesasMensais < 0 || e.Rbt12 is < 0)
            throw new DomainException("Valores não podem ser negativos.", "valor_negativo");

        var tabelas = await TabelasAsync(data, ct);
        var resultado = CalculadoraPj.Calcular(e, tabelas.Valores);
        return new SimulacaoPjDto(resultado with { Avisos = [.. AvisoAno(tabelas), .. resultado.Avisos] }, tabelas);
    }

    public async Task<SimulacaoCltDto> SimularCltAsync(EntradaClt e, DateOnly? data, CancellationToken ct)
    {
        ValidarClt(e);
        var tabelas = await TabelasAsync(data, ct);
        var r = CalculadoraClt.Calcular(e, tabelas.Valores);
        return new SimulacaoCltDto(r with { Avisos = [.. AvisoAno(tabelas), .. r.Avisos] }, tabelas);
    }

    public async Task<SimulacaoCooperadoDto> SimularCooperadoAsync(EntradaCooperado e, DateOnly? data, CancellationToken ct)
    {
        ValidarCooperado(e);
        var tabelas = await TabelasAsync(data, ct);
        var r = CalculadoraCooperado.Calcular(e, tabelas.Valores);
        return new SimulacaoCooperadoDto(r with { Avisos = [.. AvisoAno(tabelas), .. r.Avisos] }, tabelas);
    }

    public async Task<ComparativoDto> CompararAsync(EntradaComparativo e, DateOnly? data, CancellationToken ct)
    {
        if (e.Clt is null) throw new DomainException("Informe os dados do CLT.", "clt_obrigatorio");
        ValidarClt(e.Clt);
        if (e.FaturamentoPj is < 0 or > 10_000_000 || e.ProducaoCooperado is < 0 or > 10_000_000)
            throw new DomainException("Faturamento e produção: entre zero e R$ 10 milhões.", "valor_invalido");
        if (e.DespesasPj < 0) throw new DomainException("Despesas não podem ser negativas.", "valor_negativo");
        if (e.MesesPj is < 1 or > 12 || e.MesesCooperado is < 1 or > 12) throw new DomainException("Meses no ano: de 1 a 12.", "meses_invalido");
        if (e.TaxaCooperativa is < 0 or >= 1) throw new DomainException("Taxa da cooperativa: de 0% a 99%.", "taxa_invalida");
        var tabelas = await TabelasAsync(data, ct);
        var r = Comparativo.Calcular(e, tabelas.Valores);
        return new ComparativoDto(r with { Avisos = [.. AvisoAno(tabelas), .. r.Avisos] }, tabelas);
    }

    // ---------- Simulações salvas (cada pessoa vê só as suas) ----------

    public async Task<IReadOnlyList<SimulacaoSalvaDto>> ListarAsync(TipoSimulacao? tipo, CancellationToken ct)
    {
        var usuario = Usuario();
        var lista = await db.Simulacoes.AsNoTracking()
            .Where(s => s.UsuarioId == usuario && (tipo == null || s.Tipo == tipo))
            .OrderByDescending(s => s.AtualizadoEm ?? s.CriadoEm).Take(200).ToListAsync(ct);
        return lista.Select(Dto).ToList();
    }

    public async Task<SimulacaoSalvaDto> SalvarAsync(SalvarSimulacaoRequest r, Guid? id, CancellationToken ct)
    {
        var usuario = Usuario();
        var entrada = ValidarEntrada(r.Tipo, r.Entrada);
        Simulacao s;
        if (id is { } existente)
        {
            s = await db.Simulacoes.FirstOrDefaultAsync(x => x.Id == existente && x.UsuarioId == usuario, ct)
                ?? throw new DomainException("Simulação não encontrada.", "nao_encontrado");
            if (s.Tipo != r.Tipo) throw new DomainException("Não dá para trocar o tipo de uma simulação salva.", "tipo_invalido");
            s.Renomear(r.Nome?.Trim() ?? "");
            s.AtualizarEntrada(entrada);
        }
        else
        {
            if (await db.Simulacoes.CountAsync(x => x.UsuarioId == usuario, ct) >= 200)
                throw new DomainException("Limite de 200 simulações salvas. Apague algumas antes.", "limite_simulacoes");
            s = new Simulacao(usuario, r.Tipo, r.Nome?.Trim() ?? "", entrada);
            db.Simulacoes.Add(s);
        }
        await db.SaveChangesAsync(ct);
        return Dto(s);
    }

    public async Task ExcluirAsync(Guid id, CancellationToken ct)
    {
        var usuario = Usuario();
        var s = await db.Simulacoes.FirstOrDefaultAsync(x => x.Id == id && x.UsuarioId == usuario, ct)
            ?? throw new DomainException("Simulação não encontrada.", "nao_encontrado");
        db.Simulacoes.Remove(s);
        await db.SaveChangesAsync(ct);
    }

    private Guid Usuario() => contexto.UsuarioId ?? throw new DomainException("Sessão sem usuário.", "sem_usuario");

    private static SimulacaoSalvaDto Dto(Simulacao s) =>
        new(s.Id, s.Tipo, s.Nome, System.Text.Json.JsonDocument.Parse(s.Entrada).RootElement.Clone(), s.CriadoEm, s.AtualizadoEm);

    private static readonly System.Text.Json.JsonSerializerOptions JsonEntrada =
        new(System.Text.Json.JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static T Ler<T>(string json) => System.Text.Json.JsonSerializer.Deserialize<T>(json, JsonEntrada)
                                            ?? throw new DomainException("Entrada da simulação inválida.", "entrada_invalida");
    private static string Escrever<T>(T valor) => System.Text.Json.JsonSerializer.Serialize(valor, JsonEntrada);

    /// <summary>Confere que a entrada é do tipo certo e passa nas mesmas regras da simulação; devolve o JSON canônico.</summary>
    private static string ValidarEntrada(TipoSimulacao tipo, System.Text.Json.JsonElement entrada)
    {
        if (entrada.ValueKind != System.Text.Json.JsonValueKind.Object) throw new DomainException("Entrada da simulação inválida.", "entrada_invalida");
        var json = entrada.GetRawText();
        try
        {
            switch (tipo)
            {
                case TipoSimulacao.Pj:
                    var pj = Ler<EntradaPj>(json);
                    if (pj.FaturamentoMensal <= 0) throw new DomainException("Informe o faturamento.", "entrada_invalida");
                    return Escrever(pj);
                case TipoSimulacao.Clt:
                    var clt = Ler<EntradaClt>(json);
                    ValidarClt(clt);
                    return Escrever(clt);
                case TipoSimulacao.Cooperado:
                    var c = Ler<EntradaCooperado>(json);
                    ValidarCooperado(c);
                    return Escrever(c);
                case TipoSimulacao.Comparativo:
                    var cmp = Ler<EntradaComparativo>(json);
                    if (cmp.Clt is null) throw new DomainException("Informe os dados do CLT.", "entrada_invalida");
                    ValidarClt(cmp.Clt);
                    return Escrever(cmp);
                default:
                    throw new DomainException("Tipo de simulação inválido.", "tipo_invalido");
            }
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or NotSupportedException)
        {
            throw new DomainException("Entrada da simulação inválida.", "entrada_invalida");
        }
    }

    private static void ValidarClt(EntradaClt e)
    {
        if (e.Salario is <= 0 or > 1_000_000) throw new DomainException("Informe um salário entre R$ 0,01 e R$ 1 milhão.", "salario_invalido");
        if (e.Dependentes is < 0 or > 20) throw new DomainException("Dependentes: de 0 a 20.", "dependentes_invalido");
        if (e.HorasExtras50 < 0 || e.HorasExtras100 < 0 || e.HorasNoturnas < 0 || e.HorasExtras50 + e.HorasExtras100 + e.HorasNoturnas > 300)
            throw new DomainException("Horas extras e noturnas: entre 0 e 300 no mês.", "horas_invalidas");
        if (e.DivisorHoras is < 100 or > 240 || e.DiasUteis is < 1 or > 31 || e.DiasDescanso is < 0 or > 15)
            throw new DomainException("Divisor (100–240), dias úteis (1–31) ou de descanso (0–15) inválidos.", "dias_invalidos");
        if (e.ValeTransporteCusto < 0 || e.BeneficiosEmpresa < 0 || e.OutrosDescontos < 0)
            throw new DomainException("Valores não podem ser negativos.", "valor_negativo");
        if (e.Rat is < 0 or > 0.03m || e.Fap is < 0.5m or > 2m || e.Terceiros is < 0 or > 0.2m)
            throw new DomainException("RAT de 0 a 3%, FAP de 0,5 a 2,0 e terceiros de 0 a 20%.", "encargos_invalidos");
        if (!Enum.IsDefined(e.Regime)) throw new DomainException("Regime do empregador inválido.", "regime_invalido");
    }

    private static void ValidarCooperado(EntradaCooperado e)
    {
        if (e.Producao is <= 0 or > 10_000_000) throw new DomainException("Informe uma produção entre R$ 0,01 e R$ 10 milhões.", "producao_invalida");
        if (e.TaxaAdministrativa is < 0 or >= 1 || e.Fundos is < 0 or >= 1 || e.TaxaAdministrativa + e.Fundos >= 1)
            throw new DomainException("Taxa e fundos: percentuais que somem menos de 100%.", "taxa_invalida");
        if (e.Dependentes is < 0 or > 20) throw new DomainException("Dependentes: de 0 a 20.", "dependentes_invalido");
        if (e.MesesNoAno is < 1 or > 12) throw new DomainException("Meses no ano: de 1 a 12.", "meses_invalido");
        if (e.OutrosDescontos < 0) throw new DomainException("Valores não podem ser negativos.", "valor_negativo");
    }

    private static string[] AvisoAno(TabelasDto t)
    {
        var inss = t.Tabelas.First(x => x.Tipo == TipoTabelaLegal.Inss);
        return inss.VigenciaInicio.Year < t.Referencia.Year
            ? [$"Usando INSS e salário mínimo de {inss.VigenciaInicio.Year}: a tabela de {t.Referencia.Year} ainda não foi cadastrada."]
            : [];
    }
}
