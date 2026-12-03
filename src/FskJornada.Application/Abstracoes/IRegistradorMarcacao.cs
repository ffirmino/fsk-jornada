using FskJornada.Domain.Ponto;

namespace FskJornada.Application.Abstracoes;

/// <summary>Grava a marcação numa transação que serializa as marcações do mesmo colaborador,
/// reserva o próximo NSR da empresa e lê o hash anterior. A fábrica recebe (nsr, hashAnterior).</summary>
public interface IRegistradorMarcacao
{
    Task<Marcacao> RegistrarAsync(Guid tenantId, Guid colaboradorId, Func<long, byte[]?, Marcacao> criar, CancellationToken ct);
}

/// <summary>Garante que toda marcação da empresa tem o registro tipo 7 do AFD com o hash encadeado.</summary>
public interface ICadeiaAfd
{
    Task CompletarAsync(CancellationToken ct);
}
