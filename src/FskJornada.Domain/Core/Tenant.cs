using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Core;

/// <summary>Empresa cliente da plataforma. Tudo o que é de negócio pendura num tenant.</summary>
public class Tenant : Entidade
{
    private Tenant() { }

    public Tenant(string razaoSocial, string cnpj, string? nomeFantasia = null,
                  RegimeTributario regime = RegimeTributario.SimplesNacional)
    {
        RazaoSocial = Garantir.Texto(razaoSocial, "Razão social");
        Cnpj = Documento.Cnpj(cnpj);
        NomeFantasia = string.IsNullOrWhiteSpace(nomeFantasia) ? null : nomeFantasia.Trim();
        RegimeTributario = regime;
    }

    public string RazaoSocial { get; private set; } = null!;
    public string? NomeFantasia { get; private set; }
    public string Cnpj { get; private set; } = null!;
    public string FusoHorario { get; private set; } = "America/Sao_Paulo";
    public RegimeTributario RegimeTributario { get; private set; }
    public bool ExigeHomologacaoIndividual { get; private set; }
    /// <summary>Dia em que o período de apuração começa (1 = mês civil; 21 = 21 a 20).</summary>
    public int DiaInicioPeriodo { get; private set; } = 1;

    /// <summary>Tema da empresa (cores em hex). Nulo = tema padrão do portal.</summary>
    public string? TemaPrimaria { get; private set; }
    public string? TemaDestaque { get; private set; }
    public bool Ativo { get; private set; } = true;

    /// <summary>Atestados enviados passam pela leitura da IA (precisa constar na política de privacidade da empresa).</summary>
    public bool ValidarAtestadoComIa { get; private set; }

    public void ConfigurarAtestados(bool validarComIa) => ValidarAtestadoComIa = validarComIa;

    /// <summary>Selfie na marcação pelo app (o portal e a extensão não pedem).</summary>
    public ModoSelfie SelfieModo { get; private set; } = ModoSelfie.Desligada;
    /// <summary>Dias que a foto fica guardada; depois a rotina apaga o arquivo (o hash continua na marcação).</summary>
    public int SelfieRetencaoDias { get; private set; } = 90;

    /// <summary>Banco de horas: o saldo mensal de quem é CLT vai para o banco em vez de ser pago como extra.</summary>
    public bool BancoHorasAtivo { get; private set; }
    /// <summary>Prazo de compensação: até 6 meses por acordo individual escrito, até 12 por acordo/convenção coletiva.</summary>
    public int BancoHorasPrazoMeses { get; private set; } = 6;

    public void ConfigurarBancoHoras(bool ativo, int prazoMeses)
    {
        if (prazoMeses is < 1 or > 12)
            throw new DomainException("O prazo de compensação vai de 1 a 12 meses (CLT, art. 59).", "banco_prazo_invalido");
        BancoHorasAtivo = ativo;
        BancoHorasPrazoMeses = prazoMeses;
    }

    public void ConfigurarSelfie(ModoSelfie modo, int retencaoDias)
    {
        if (!Enum.IsDefined(modo)) throw new DomainException("Modo de selfie inválido.", "selfie_modo_invalido");
        if (retencaoDias is < 30 or > 1825)
            throw new DomainException("A retenção das selfies vai de 30 a 1825 dias (5 anos).", "selfie_retencao_invalida");
        SelfieModo = modo;
        SelfieRetencaoDias = retencaoDias;
    }

    public void ConfigurarApuracao(int diaInicioPeriodo, bool exigeHomologacaoIndividual)
    {
        if (diaInicioPeriodo is < 1 or > 28)
            throw new DomainException("O dia de início do período vai de 1 a 28.", "dia_inicio_invalido");
        DiaInicioPeriodo = diaInicioPeriodo;
        ExigeHomologacaoIndividual = exigeHomologacaoIndividual;
    }

    public void DefinirTema(string? primaria, string? destaque)
    {
        TemaPrimaria = Cor.Hex(primaria);
        TemaDestaque = Cor.Hex(destaque);
    }

    public void Desativar() => Ativo = false;

    public void Reativar() => Ativo = true;

    public void AtualizarDados(string? nomeFantasia, string fusoHorario, RegimeTributario regime, bool exigeHomologacaoIndividual)
    {
        NomeFantasia = string.IsNullOrWhiteSpace(nomeFantasia) ? null : Garantir.Texto(nomeFantasia, "Nome fantasia");
        FusoHorario = FusoValido(fusoHorario);
        RegimeTributario = regime;
        ExigeHomologacaoIndividual = exigeHomologacaoIndividual;
    }

    public string NomeExibicao => NomeFantasia ?? RazaoSocial;

    private static string FusoValido(string fuso)
    {
        var f = Garantir.Texto(fuso, "Fuso horário", 64);
        return TimeZoneInfo.TryFindSystemTimeZoneById(f, out _)
            ? f
            : throw new DomainException($"Fuso horário desconhecido: {f}.", "fuso_invalido");
    }
}

public static class Cor
{
    /// <summary>Aceita #RGB ou #RRGGBB; nulo/vazio limpa a cor.</summary>
    public static string? Hex(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var v = valor.Trim();
        var ok = v.Length is 4 or 7 && v[0] == '#' && v[1..].All(Uri.IsHexDigit);
        return ok ? v.ToLowerInvariant() : throw new DomainException($"Cor inválida: {valor}.", "cor_invalida");
    }
}

public enum ModoSelfie { Desligada = 0, Opcional = 1, Obrigatoria = 2 }
