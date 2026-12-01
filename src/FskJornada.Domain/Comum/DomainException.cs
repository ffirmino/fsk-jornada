namespace FskJornada.Domain.Comum;

/// <summary>Regra de negócio violada. A API devolve 422 com a mensagem.</summary>
public class DomainException(string mensagem, string codigo = "regra_negocio") : Exception(mensagem)
{
    public string Codigo { get; } = codigo;
}

public static class Garantir
{
    public static string Texto(string? valor, string campo, int max = 200)
    {
        if (string.IsNullOrWhiteSpace(valor))
            throw new DomainException($"{campo} é obrigatório.", "campo_obrigatorio");
        var t = valor.Trim();
        if (t.Length > max)
            throw new DomainException($"{campo} aceita no máximo {max} caracteres.", "campo_tamanho");
        return t;
    }
}
