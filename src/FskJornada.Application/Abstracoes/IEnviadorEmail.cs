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
    /// <summary>Apaga o arquivo (retenção LGPD). Arquivo que já não existe não é erro.</summary>
    Task ApagarAsync(string caminhoRelativo, CancellationToken ct);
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

/// <summary>Cifra arquivos sensíveis antes de irem para o storage (selfies). Sem chave configurada, <see cref="Disponivel"/> é falso
/// e a empresa não consegue ligar a selfie.</summary>
public interface IProtetorArquivos
{
    bool Disponivel { get; }
    byte[] Cifrar(byte[] conteudo);
    byte[] Decifrar(byte[] cifrado);
}
