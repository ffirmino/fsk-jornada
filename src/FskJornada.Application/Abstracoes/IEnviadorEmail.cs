namespace FskJornada.Application.Abstracoes;

public sealed record MensagemEmail(string Para, string NomePara, string Assunto, string Html, string Texto);

public interface IEnviadorEmail
{
    Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct);
}

/// <summary>Endereço público do portal, usado para montar links (convite, redefinir senha).</summary>
public interface IConfiguracaoPortal
{
    string UrlBase { get; }
}

/// <summary>Onde ficam os anexos (atestados etc.). Em dev, uma pasta local; em produção, um bucket.</summary>
public interface IArmazenamentoArquivos
{
    /// <summary>Grava e devolve o caminho relativo.</summary>
    Task<string> SalvarAsync(string caminhoRelativo, Stream conteudo, CancellationToken ct);
    Task<Stream?> AbrirAsync(string caminhoRelativo, CancellationToken ct);
}

/// <summary>Fonte externa de tabelas legais (arquivo JSON no formato do FSK Jornada). Null = não configurada.</summary>
public interface IFonteTabelasLegais
{
    string? Endereco { get; }
    Task<string?> BaixarAsync(CancellationToken ct);
}

public sealed record RotinaDto(string Id, string Nome, string Cron, DateTimeOffset? UltimaExecucao, string? UltimoEstado, DateTimeOffset? Proxima);

/// <summary>Rotinas agendadas (Hangfire). Sem Hangfire (testes), lista vazia.</summary>
public interface IPainelRotinas
{
    IReadOnlyList<RotinaDto> Listar();
    void Executar(string id);
}
