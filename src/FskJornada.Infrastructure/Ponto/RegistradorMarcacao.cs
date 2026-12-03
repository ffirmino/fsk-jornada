using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Ponto;
using FskJornada.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace FskJornada.Infrastructure.Ponto;

/// <summary>
/// Tudo numa transação curta:
/// 1. lock consultivo pelo colaborador — duas marcações dele nunca leem o mesmo "último hash";
/// 2. próximo NSR da empresa em ponto.nsr_controle (UPSERT com RETURNING, serializado pela linha);
/// 3. hash anterior = hash da última marcação do colaborador;
/// 4. insere, grava o registro do AFD (hash encadeado por empresa) e confirma. Se algo falhar, o NSR reservado volta junto com o rollback.
/// </summary>
internal sealed class RegistradorMarcacao(JornadaDbContext db) : IRegistradorMarcacao
{
    public async Task<Marcacao> RegistrarAsync(Guid tenantId, Guid colaboradorId, Func<long, byte[]?, Marcacao> criar, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        var npgTx = (NpgsqlTransaction)tx.GetDbTransaction();

        await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@c, 7))", conn, npgTx))
        {
            lockCmd.Parameters.AddWithValue("c", colaboradorId.ToString());
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        long nsr;
        await using (var nsrCmd = new NpgsqlCommand("""
            INSERT INTO ponto.nsr_controle (tenant_id, ultimo) VALUES (@t, 1)
            ON CONFLICT (tenant_id) DO UPDATE SET ultimo = ponto.nsr_controle.ultimo + 1
            RETURNING ultimo
            """, conn, npgTx))
        {
            nsrCmd.Parameters.AddWithValue("t", tenantId);
            nsr = (long)(await nsrCmd.ExecuteScalarAsync(ct))!;
        }

        var anterior = await db.Marcacoes.AsNoTracking()
            .Where(m => m.ColaboradorId == colaboradorId).OrderByDescending(m => m.Nsr)
            .Select(m => m.Hash).FirstOrDefaultAsync(ct);

        var marcacao = criar(nsr, anterior);
        db.Marcacoes.Add(marcacao);
        await db.SaveChangesAsync(ct);
        // Registro tipo 7 do AFD com o hash encadeado, sob a mesma trava do NSR.
        await CadeiaAfd.CompletarNaTransacaoAsync(db, tenantId, ct);
        await tx.CommitAsync(ct);
        return marcacao;
    }
}
