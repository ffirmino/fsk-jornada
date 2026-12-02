namespace FskJornada.Mobile.Servicos;

/// <summary>A API respondeu com erro de regra (4xx). A mensagem já vem pronta para mostrar.</summary>
public sealed class ErroApi(string mensagem, string? codigo, int status) : Exception(mensagem)
{
    public string? Codigo { get; } = codigo;
    public int Status { get; } = status;
    /// <summary>Recusa definitiva (regra de negócio): reenviar não adianta.</summary>
    public bool Definitivo => Status is 400 or 409 or 422;
}

/// <summary>Sem internet, servidor fora do ar ou tempo esgotado.</summary>
public sealed class SemConexao(Exception? interna = null) : Exception("Sem conexão com o servidor.", interna);

/// <summary>Refresh token vencido ou revogado: precisa entrar de novo.</summary>
public sealed class SessaoExpirada() : Exception("Sua sessão expirou. Entre novamente.");
