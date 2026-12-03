using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Ponto;

public enum TipoMovimentoBanco
{
    /// <summary>Saldo do mês fechado (crédito ou débito). Um por pessoa e período; refechar atualiza.</summary>
    Apuracao = 1,
    /// <summary>RH paga horas do banco como extras na folha (débito).</summary>
    Pagamento = 2,
    /// <summary>RH desconta na folha horas devidas (zera parte de saldo negativo: crédito).</summary>
    Desconto = 3,
    /// <summary>Correção manual, com justificativa (crédito ou débito).</summary>
    Ajuste = 4,
    /// <summary>Crédito não compensado no prazo: sai do banco e vira hora extra a pagar (CLT, art. 59, §§ 2º e 5º).</summary>
    Vencimento = 5,
}

/// <summary>Um lançamento no banco de horas da pessoa. Minutos com sinal: positivo é crédito (horas a favor da pessoa).</summary>
public class MovimentoBanco : EntidadeDoTenant
{
    private MovimentoBanco() { }

    private MovimentoBanco(Guid colaboradorId, TipoMovimentoBanco tipo, DateOnly data, int minutos, string descricao,
                           string? competenciaFolha, DateOnly? vencimento, Guid? periodoId, Guid? lancadoPor, DateTimeOffset agora)
    {
        ColaboradorId = colaboradorId;
        Tipo = tipo;
        Data = data;
        Minutos = minutos;
        Descricao = descricao;
        CompetenciaFolha = competenciaFolha;
        Vencimento = vencimento;
        PeriodoId = periodoId;
        LancadoPor = lancadoPor;
        LancadoEm = agora;
    }

    public Guid ColaboradorId { get; private set; }
    public TipoMovimentoBanco Tipo { get; private set; }
    /// <summary>Data de referência (fim do período na apuração; dia do lançamento ou do vencimento nos demais).</summary>
    public DateOnly Data { get; private set; }
    public int Minutos { get; private set; }
    public string Descricao { get; private set; } = null!;
    /// <summary>Competência da folha em que o pagamento/desconto/vencimento entra (yyyy-MM).</summary>
    public string? CompetenciaFolha { get; private set; }
    /// <summary>Até quando o crédito da apuração pode ser compensado.</summary>
    public DateOnly? Vencimento { get; private set; }
    public Guid? PeriodoId { get; private set; }
    public Guid? LancadoPor { get; private set; }
    public DateTimeOffset LancadoEm { get; private set; }

    public static MovimentoBanco Apuracao(Guid colaboradorId, Guid periodoId, DateOnly fimPeriodo, string competencia, int saldo,
                                          int prazoMeses, DateTimeOffset agora) =>
        new(colaboradorId, TipoMovimentoBanco.Apuracao, fimPeriodo, saldo, $"Saldo do período {competencia}", null,
            saldo > 0 ? fimPeriodo.AddMonths(prazoMeses) : null, periodoId, null, agora);

    /// <summary>Período reaberto e fechado de novo: o saldo do mês é refeito.</summary>
    public void AtualizarApuracao(int saldo, DateOnly fimPeriodo, int prazoMeses, DateTimeOffset agora)
    {
        if (Tipo != TipoMovimentoBanco.Apuracao) throw new InvalidOperationException("Só a apuração é recalculada.");
        Minutos = saldo;
        Vencimento = saldo > 0 ? fimPeriodo.AddMonths(prazoMeses) : null;
        LancadoEm = agora;
    }

    public static MovimentoBanco Manual(Guid colaboradorId, TipoMovimentoBanco tipo, DateOnly data, int minutos, string motivo,
                                        string? competenciaFolha, Guid lancadoPor, DateTimeOffset agora)
    {
        var texto = Garantir.Texto(motivo, "Motivo", 300);
        switch (tipo)
        {
            case TipoMovimentoBanco.Pagamento when minutos <= 0:
            case TipoMovimentoBanco.Desconto when minutos <= 0:
                throw new DomainException("Informe quantas horas.", "minutos_invalidos");
            case TipoMovimentoBanco.Ajuste when minutos == 0:
                throw new DomainException("O ajuste precisa de horas (positivas ou negativas).", "minutos_invalidos");
            case TipoMovimentoBanco.Apuracao or TipoMovimentoBanco.Vencimento:
                throw new DomainException("Esse movimento é gerado pelo sistema.", "tipo_invalido");
        }
        if (Math.Abs(minutos) > 500 * 60) throw new DomainException("Valor alto demais para um lançamento.", "minutos_invalidos");
        if (tipo is TipoMovimentoBanco.Pagamento or TipoMovimentoBanco.Desconto && string.IsNullOrWhiteSpace(competenciaFolha))
            throw new DomainException("Informe a competência da folha.", "competencia_obrigatoria");
        var sinal = tipo == TipoMovimentoBanco.Pagamento ? -minutos : minutos;
        return new MovimentoBanco(colaboradorId, tipo, data, sinal, texto, competenciaFolha, null, null, lancadoPor, agora);
    }

    public static MovimentoBanco Vencido(Guid colaboradorId, DateOnly vencimento, int minutos, string competenciaOrigem, DateTimeOffset agora) =>
        new(colaboradorId, TipoMovimentoBanco.Vencimento, vencimento, -minutos,
            $"Crédito de {competenciaOrigem} não compensado no prazo: pagar como hora extra", vencimento.ToString("yyyy-MM"), null, null, null, agora);
}

/// <summary>Um crédito do banco ainda não consumido.</summary>
public sealed record CreditoAberto(Guid MovimentoId, string Origem, DateOnly Data, DateOnly? Vencimento, int Restante);

public sealed record SituacaoBanco(int Saldo, IReadOnlyList<CreditoAberto> Creditos, IReadOnlyList<CreditoAberto> Vencidos, int AVencer30Dias);

/// <summary>
/// Saldo e créditos em aberto por PEPS (primeiro que entra, primeiro que sai): cada débito consome os créditos mais antigos.
/// Crédito com vencimento já passado e ainda com resto é "vencido": a rotina transforma em movimento de vencimento.
/// </summary>
public static class ExtratoBanco
{
    public static SituacaoBanco Calcular(IEnumerable<MovimentoBanco> movimentos, DateOnly hoje)
    {
        var lista = movimentos.OrderBy(m => m.Data).ThenBy(m => m.Tipo == TipoMovimentoBanco.Apuracao ? 0 : 1).ThenBy(m => m.LancadoEm).ToList();
        var creditos = new List<(MovimentoBanco M, int Resto)>();
        var devendo = 0; // débito que não achou crédito (saldo negativo)
        foreach (var m in lista)
        {
            if (m.Minutos > 0)
            {
                var resto = m.Minutos;
                // Crédito novo primeiro quita o que a pessoa estava devendo.
                var quita = Math.Min(resto, devendo);
                devendo -= quita;
                resto -= quita;
                if (resto > 0) creditos.Add((m, resto));
                continue;
            }
            var falta = -m.Minutos;
            for (var i = 0; i < creditos.Count && falta > 0; i++)
            {
                var usa = Math.Min(creditos[i].Resto, falta);
                creditos[i] = (creditos[i].M, creditos[i].Resto - usa);
                falta -= usa;
            }
            creditos.RemoveAll(c => c.Resto == 0);
            devendo += falta;
        }
        var abertos = creditos.Select(c => new CreditoAberto(c.M.Id, c.M.Descricao, c.M.Data, c.M.Vencimento, c.Resto)).ToList();
        var vencidos = abertos.Where(c => c.Vencimento is { } v && v < hoje).ToList();
        var aVencer = abertos.Where(c => c.Vencimento is { } v && v >= hoje && v <= hoje.AddDays(30)).Sum(c => c.Restante);
        return new SituacaoBanco(abertos.Sum(c => c.Restante) - devendo, abertos, vencidos, aVencer);
    }
}
