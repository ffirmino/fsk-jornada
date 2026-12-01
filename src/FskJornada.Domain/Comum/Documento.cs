namespace FskJornada.Domain.Comum;

/// <summary>Validação e normalização de CPF e CNPJ (guardados só com dígitos).</summary>
public static class Documento
{
    public static string SomenteDigitos(string? valor) =>
        new((valor ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    public static bool CpfValido(string? valor)
    {
        var d = SomenteDigitos(valor);
        if (d.Length != 11 || d.Distinct().Count() == 1) return false;
        return DigitoCpf(d, 9) == d[9] - '0' && DigitoCpf(d, 10) == d[10] - '0';
    }

    public static bool CnpjValido(string? valor)
    {
        var d = SomenteDigitos(valor);
        if (d.Length != 14 || d.Distinct().Count() == 1) return false;
        int[] p1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        int[] p2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        return DigitoCnpj(d, p1) == d[12] - '0' && DigitoCnpj(d, p2) == d[13] - '0';
    }

    public static string Cpf(string? valor) =>
        CpfValido(valor) ? SomenteDigitos(valor) : throw new DomainException("CPF inválido.", "cpf_invalido");

    public static string Cnpj(string? valor) =>
        CnpjValido(valor) ? SomenteDigitos(valor) : throw new DomainException("CNPJ inválido.", "cnpj_invalido");

    private static int DigitoCpf(string d, int tamanho)
    {
        var soma = 0;
        for (var i = 0; i < tamanho; i++) soma += (d[i] - '0') * (tamanho + 1 - i);
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    private static int DigitoCnpj(string d, int[] pesos)
    {
        var soma = 0;
        for (var i = 0; i < pesos.Length; i++) soma += (d[i] - '0') * pesos[i];
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }
}
