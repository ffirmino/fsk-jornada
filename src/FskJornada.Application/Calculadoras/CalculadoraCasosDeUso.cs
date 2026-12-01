using FskJornada.Application.Abstracoes;
using FskJornada.Calculo.Tributario;
using FskJornada.Domain.Calculo;
using FskJornada.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Calculadoras;

public sealed record TabelaInfo(TipoTabelaLegal Tipo, DateOnly VigenciaInicio, string Fonte);

public sealed record TabelasDto(DateOnly Referencia, IReadOnlyList<TabelaInfo> Tabelas, TabelasVigentes Valores);

public sealed record SimulacaoPjDto(ResultadoPj Resultado, TabelasDto Tabelas);

/// <summary>Calculadoras tributárias. As tabelas vêm do banco pela vigência da data de referência (padrão: hoje).</summary>
public sealed class CalculadoraCasosDeUso(IJornadaDbContext db, IRelogio relogio)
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
        var usadas = new[] { inss, irrf, iii, v, par };

        var valores = new TabelasVigentes(JsonTabelas.Ler<TabelaInss>(inss.Dados), JsonTabelas.Ler<TabelaIrrf>(irrf.Dados),
            JsonTabelas.Ler<TabelaSimples>(iii.Dados), JsonTabelas.Ler<TabelaSimples>(v.Dados), JsonTabelas.Ler<ParametrosPj>(par.Dados),
            usadas.Select(t => t.Fonte).ToList());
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
        var inss = tabelas.Tabelas.First(t => t.Tipo == TipoTabelaLegal.Inss);
        if (inss.VigenciaInicio.Year < tabelas.Referencia.Year)
            resultado = resultado with { Avisos = [$"Usando INSS e salário mínimo de {inss.VigenciaInicio.Year}: a tabela de {tabelas.Referencia.Year} ainda não foi cadastrada.", .. resultado.Avisos] };
        return new SimulacaoPjDto(resultado, tabelas);
    }
}
