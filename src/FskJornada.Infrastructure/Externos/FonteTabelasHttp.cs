using FskJornada.Application.Abstracoes;

namespace FskJornada.Infrastructure.Externos;

/// <summary>Baixa o arquivo de tabelas legais publicado pela FSK (gist ou repositório público, por exemplo).
/// Sem URL configurada, a fonte fica desligada e só o cadastro manual alimenta as propostas.</summary>
internal sealed class FonteTabelasHttp(HttpClient http, string? url) : IFonteTabelasLegais
{
    public string? Endereco => string.IsNullOrWhiteSpace(url) ? null : url;

    public async Task<string?> BaixarAsync(CancellationToken ct)
    {
        if (Endereco is null) return null;
        using var resposta = await http.GetAsync(Endereco, ct);
        resposta.EnsureSuccessStatusCode();
        if (resposta.Content.Headers.ContentLength > 2_000_000) throw new InvalidOperationException("Arquivo de tabelas grande demais.");
        return await resposta.Content.ReadAsStringAsync(ct);
    }
}
