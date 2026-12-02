using FskJornada.Domain.Ponto;

namespace FskJornada.Application.Abstracoes;

/// <summary>Lê o atestado (PDF ou imagem) e devolve só os campos administrativos: período, médico, CRM,
/// assinatura. Nunca CID nem diagnóstico. Quem decide é o RH; a comparação é feita em código (AnaliseAtestado).</summary>
public interface IExtratorAtestado
{
    /// <summary>Falso quando a chave da IA não está configurada: o atestado fica "Indisponível" e o RH decide sem apoio.</summary>
    bool Disponivel { get; }
    string Modelo { get; }
    Task<ExtracaoAtestado> ExtrairAsync(byte[] conteudo, string tipoConteudo, CancellationToken ct);
}

/// <summary>Coloca a leitura do atestado para rodar fora da requisição (Hangfire); sem rotinas, roda na hora.</summary>
public interface IFilaAvaliacaoAtestado
{
    Task EnfileirarAsync(Guid tenantId, Guid atestadoId, CancellationToken ct);
}

/// <summary>Sem IA configurada (testes, instalações sem chave).</summary>
public sealed class SemExtratorAtestado : IExtratorAtestado
{
    public bool Disponivel => false;
    public string Modelo => "";
    public Task<ExtracaoAtestado> ExtrairAsync(byte[] conteudo, string tipoConteudo, CancellationToken ct) =>
        throw new InvalidOperationException("IA não configurada.");
}
