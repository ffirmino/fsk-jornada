using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using FskJornada.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace FskJornada.Infrastructure.Ponto;

/// <summary>
/// Cadeia do AFD (registro tipo 7): cada marcação ganha os campos 1 a 7 e o SHA-256 encadeado em NSR, por
/// empresa. Gravado numa tabela à parte, só de inclusão, na mesma transação que reserva o NSR. Marcações
/// anteriores a esta tabela entram na primeira vez que a cadeia é completada.
/// </summary>
internal sealed class CadeiaAfd(JornadaDbContext db, IContextoExecucao contexto) : ICadeiaAfd
{
    public async Task CompletarAsync(CancellationToken ct)
    {
        var tenantId = contexto.TenantId ?? throw new TenantNaoInformadoException();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        // Mesma trava do registrador: a linha da empresa em nsr_controle.
        await using (var cmd = new NpgsqlCommand("SELECT ultimo FROM ponto.nsr_controle WHERE tenant_id = @t FOR UPDATE", conn,
                         (NpgsqlTransaction)tx.GetDbTransaction()))
        {
            cmd.Parameters.AddWithValue("t", tenantId);
            await cmd.ExecuteScalarAsync(ct);
        }
        await CompletarNaTransacaoAsync(db, tenantId, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Precisa rodar com a linha da empresa em ponto.nsr_controle travada.</summary>
    internal static async Task CompletarNaTransacaoAsync(JornadaDbContext db, Guid tenantId, CancellationToken ct)
    {
        var pendentes = await (
            from m in db.Marcacoes.AsNoTracking()
            where m.TenantId == tenantId && !db.MarcacoesAfd.Any(a => a.MarcacaoId == m.Id)
            join c in db.Colaboradores.AsNoTracking() on m.ColaboradorId equals c.Id
            orderby m.Nsr
            select new { m.Id, m.Nsr, m.DataHoraUtc, m.RecebidaEm, m.Fuso, m.Origem, m.Offline, c.Cpf }).ToListAsync(ct);
        if (pendentes.Count == 0) return;

        var anterior = await db.MarcacoesAfd.AsNoTracking().Where(a => a.TenantId == tenantId)
            .OrderByDescending(a => a.Nsr).Select(a => new { a.Nsr, a.Hash }).FirstOrDefaultAsync(ct);
        if (anterior is not null && pendentes[0].Nsr < anterior.Nsr)
            throw new InvalidOperationException($"Cadeia do AFD fora de ordem: NSR {pendentes[0].Nsr} sem hash antes do NSR {anterior.Nsr}.");

        var hash = anterior?.Hash;
        foreach (var p in pendentes)
        {
            var fuso = TimeZoneInfo.FindSystemTimeZoneById(p.Fuso);
            var campos = RegistroAfd7.Campos(p.Nsr, p.DataHoraUtc, p.Cpf, p.RecebidaEm ?? p.DataHoraUtc, Coletor(p.Origem), p.Offline, fuso);
            hash = RegistroAfd7.Hash(campos, hash);
            db.MarcacoesAfd.Add(new MarcacaoAfd(tenantId, p.Id, p.Nsr, campos, hash));
        }
        await db.SaveChangesAsync(ct);
    }

    internal static TipoColetor Coletor(TipoDispositivo origem) => origem switch
    {
        TipoDispositivo.Android => TipoColetor.AplicativoMobile,
        TipoDispositivo.Extensao or TipoDispositivo.Portal => TipoColetor.Navegador,
        _ => TipoColetor.Outro,
    };
}
