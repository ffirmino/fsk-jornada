using System.Globalization;
using System.Text;
using FskJornada.Application.Abstracoes;
using FskJornada.Application.Ponto;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Relatorios;

/// <summary>Uma linha da folha: o que o DP precisa lançar para a pessoa na competência (tudo em minutos).</summary>
public sealed record LinhaFolha(
    Guid ColaboradorId, string Colaborador, string Cpf, string? Matricula, string? Cargo, string? Equipe, TipoVinculo Vinculo,
    int Trabalhado, int Previsto, int HoraExtra50, int HoraExtra100, int Noturno, int FaltasDias, int FaltasHoras, int Atrasos,
    int DsrPerdidos, int Abonos, int BancoCreditoMes, int BancoPagar, int BancoDescontar, int BancoSaldo, string? Aceite);

public sealed record FolhaDto(string Competencia, DateOnly De, DateOnly Ate, StatusPeriodo Status, DateTimeOffset? FechadoEm, bool BancoAtivo,
                              IReadOnlyList<LinhaFolha> Linhas, LinhaFolha Totais);

public sealed record LinhaOcorrencia(DateOnly Data, Guid ColaboradorId, string Colaborador, string? Equipe, string Codigo, string Descricao,
                                     bool Inconsistencia);
public sealed record ResumoOcorrencia(string Codigo, string Descricao, int Quantidade);
public sealed record OcorrenciasDto(string Competencia, IReadOnlyList<ResumoOcorrencia> Resumo,
                                    IReadOnlyList<LinhaOcorrencia> Itens);

/// <summary>
/// Relatórios do mês para o RH/DP: o resumo da folha (horas extras 50%/100%, noturno, faltas, atrasos, DSR, abonos e banco)
/// e as ocorrências do ponto. Período fechado usa a foto congelada; aberto, o cálculo do momento (prévia).
/// </summary>
public sealed class RelatoriosCasosDeUso(IJornadaDbContext db, EspelhoCasosDeUso espelho)
{
    public async Task<FolhaDto> FolhaAsync(string? competencia, CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(competencia, ct);
        var (colabs, espelhos, info) = await espelho.TodosAsync(faixa, ct);
        var equipes = await db.Equipes.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Nome, ct);
        var movs = (await db.MovimentosBanco.AsNoTracking().ToListAsync(ct)).ToLookup(m => m.ColaboradorId);
        var periodo = await espelho.PeriodoAsync(faixa, ct);
        var aceites = periodo is null ? new Dictionary<Guid, SituacaoAceite>()
            : await db.AceitesEspelho.AsNoTracking().Where(a => a.PeriodoId == periodo.Id && a.NumeroFechamento == periodo.NumeroFechamento)
                .ToDictionaryAsync(a => a.ColaboradorId, a => a.Situacao, ct);
        var banco = faixa.Tenant.BancoHorasAtivo;

        var linhas = colabs.Select(c =>
        {
            var t = espelhos[c.Id].Totais;
            var m = movs[c.Id].ToList();
            // Mês fechado: vale o que entrou no banco no fechamento (o banco pode ter sido ligado depois).
            var noBanco = info.Status == StatusPeriodo.Fechado
                ? periodo is not null && m.Any(x => x.Tipo == TipoMovimentoBanco.Apuracao && x.PeriodoId == periodo.Id)
                : banco && c.TipoVinculo == TipoVinculo.CLT;
            var doMes = m.Where(x => x.CompetenciaFolha == faixa.Competencia).ToList();
            var ateFim = ExtratoBanco.Calcular(m.Where(x => x.Data <= faixa.Ate), faixa.Ate.AddDays(1));
            return new LinhaFolha(c.Id, c.Nome, c.Cpf, c.Matricula, c.Cargo, c.EquipeId is { } e ? equipes.GetValueOrDefault(e) : null, c.TipoVinculo,
                t?.MinutosTrabalhados ?? 0, t?.MinutosPrevistos ?? 0,
                // Com banco de horas, a extra do mês vai para o banco; na folha entra só o que o banco pagou ou venceu.
                noBanco ? 0 : t?.HeUtil ?? 0, noBanco ? 0 : t?.HeDescanso ?? 0,
                // Faltas em horas e atrasos de quem está no banco já foram debitados nele; dias de falta e DSR seguem para a folha.
                t?.NoturnoFicto ?? 0, t?.FaltasDias ?? 0, noBanco ? 0 : t?.FaltasMinutos ?? 0, noBanco ? 0 : t?.Atrasos ?? 0,
                t?.DsrPerdidos ?? 0, t?.Abonos ?? 0,
                noBanco && t is not null ? BancoHorasCasosDeUso.SaldoDoMes(t) : 0,
                -doMes.Where(x => x.Tipo is TipoMovimentoBanco.Pagamento or TipoMovimentoBanco.Vencimento).Sum(x => x.Minutos),
                doMes.Where(x => x.Tipo == TipoMovimentoBanco.Desconto).Sum(x => x.Minutos),
                noBanco || m.Count > 0 ? ateFim.Saldo : 0,
                aceites.TryGetValue(c.Id, out var a) ? a.ToString() : info.Status == StatusPeriodo.Fechado ? "Pendente" : null);
        }).ToList();

        var tot = new LinhaFolha(Guid.Empty, "Total", "", null, null, null, TipoVinculo.CLT,
            linhas.Sum(l => l.Trabalhado), linhas.Sum(l => l.Previsto), linhas.Sum(l => l.HoraExtra50), linhas.Sum(l => l.HoraExtra100),
            linhas.Sum(l => l.Noturno), linhas.Sum(l => l.FaltasDias), linhas.Sum(l => l.FaltasHoras), linhas.Sum(l => l.Atrasos),
            linhas.Sum(l => l.DsrPerdidos), linhas.Sum(l => l.Abonos), linhas.Sum(l => l.BancoCreditoMes), linhas.Sum(l => l.BancoPagar),
            linhas.Sum(l => l.BancoDescontar), linhas.Sum(l => l.BancoSaldo), null);
        return new FolhaDto(faixa.Competencia, faixa.De, faixa.Ate, info.Status, info.FechadoEm, banco, linhas, tot);
    }

    public async Task<(byte[] Conteudo, string Nome)> FolhaCsvAsync(string? competencia, CancellationToken ct)
    {
        var f = await FolhaAsync(competencia, ct);
        var sb = new StringBuilder("Competência;Situação do período;Colaborador;CPF;Matrícula;Cargo;Equipe;Vínculo;Horas trabalhadas;Horas previstas;" +
                                   "HE 50%;HE 100%;Adicional noturno (h ficta);Faltas (dias);Faltas (horas);Atrasos;DSR perdidos (dias);Abonos;" +
                                   "Banco: saldo do mês;Banco: pagar;Banco: descontar;Banco: saldo final;Aceite do espelho\r\n");
        foreach (var l in f.Linhas)
            sb.AppendJoin(';', f.Competencia, f.Status == StatusPeriodo.Fechado ? "Fechado" : "Prévia (aberto)", Csv(l.Colaborador), Cpf(l.Cpf),
                    Csv(l.Matricula ?? ""), Csv(l.Cargo ?? ""), Csv(l.Equipe ?? ""), l.Vinculo, H(l.Trabalhado), H(l.Previsto), H(l.HoraExtra50),
                    H(l.HoraExtra100), H(l.Noturno), l.FaltasDias, H(l.FaltasHoras), H(l.Atrasos), l.DsrPerdidos, H(l.Abonos),
                    H(l.BancoCreditoMes), H(l.BancoPagar), H(l.BancoDescontar), H(l.BancoSaldo), l.Aceite ?? "")
              .Append("\r\n");
        return (Bom(sb), $"folha-{f.Competencia}.csv");
    }

    public async Task<OcorrenciasDto> OcorrenciasAsync(string? competencia, CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(competencia, ct);
        var (colabs, espelhos, _) = await espelho.TodosAsync(faixa, ct);
        var itens = colabs.SelectMany(c => espelhos[c.Id].Dias.SelectMany(d => d.Ocorrencias.Select(o =>
                new LinhaOcorrencia(d.Data, c.Id, c.Nome, espelhos[c.Id].Colaborador.Equipe, o.Codigo, o.Descricao, o.Inconsistencia))))
            .OrderBy(i => i.Data).ThenBy(i => i.Colaborador).ToList();
        var resumo = itens.GroupBy(i => i.Codigo).Select(g => new ResumoOcorrencia(g.Key, Rotulo(g.First().Descricao), g.Count())).OrderByDescending(x => x.Quantidade).ToList();
        return new OcorrenciasDto(faixa.Competencia, resumo, itens);
    }

    public async Task<(byte[] Conteudo, string Nome)> OcorrenciasCsvAsync(string? competencia, CancellationToken ct)
    {
        var o = await OcorrenciasAsync(competencia, ct);
        var sb = new StringBuilder("Data;Colaborador;Equipe;Código;Ocorrência;Impede o fechamento\r\n");
        foreach (var i in o.Itens)
            sb.AppendJoin(';', i.Data.ToString("dd/MM/yyyy"), Csv(i.Colaborador), Csv(i.Equipe ?? ""), i.Codigo, Csv(i.Descricao), i.Inconsistencia ? "Sim" : "Não")
              .Append("\r\n");
        return (Bom(sb), $"ocorrencias-{o.Competencia}.csv");
    }

    private static string Rotulo(string descricao)
    {
        var i = descricao.IndexOfAny([':', '(']);
        return i > 3 ? descricao[..i].Trim() : descricao;
    }

    /// <summary>Horas no formato do DP: 7:30 (negativo com sinal).</summary>
    internal static string H(int min) => $"{(min < 0 ? "-" : "")}{Math.Abs(min) / 60}:{Math.Abs(min) % 60:00}";
    private static string Cpf(string c) => c.Length == 11 ? $"{c[..3]}.{c[3..6]}.{c[6..9]}-{c[9..]}" : c;
    private static string Csv(string s) => s.Contains(';') || s.Contains('"') || s.Contains('\n') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    private static byte[] Bom(StringBuilder sb) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
}
