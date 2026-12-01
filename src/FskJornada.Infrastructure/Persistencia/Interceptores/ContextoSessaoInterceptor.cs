using System.Data.Common;
using FskJornada.Application.Abstracoes;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace FskJornada.Infrastructure.Persistencia.Interceptores;

/// <summary>A cada conexão aberta, grava a empresa e o usuário ativos em variáveis de sessão do
/// PostgreSQL. As policies de RLS leem app.tenant_id; sem empresa, nenhuma linha de tenant aparece.</summary>
public sealed class ContextoSessaoInterceptor(IContextoExecucao contexto) : DbConnectionInterceptor
{
    private const string Sql =
        "SELECT set_config('app.tenant_id', @tenant, false), set_config('app.usuario_id', @usuario, false)";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var cmd = Montar(connection);
        cmd.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var cmd = Montar(connection);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand Montar(DbConnection connection)
    {
        var cmd = connection.CreateCommand();
        cmd.CommandText = Sql;
        // Sempre sobrescreve: a conexão pode vir do pool com o valor de outra requisição.
        cmd.Parameters.Add(new NpgsqlParameter("tenant", contexto.TenantId?.ToString() ?? string.Empty));
        cmd.Parameters.Add(new NpgsqlParameter("usuario", contexto.UsuarioId?.ToString() ?? string.Empty));
        return cmd;
    }
}
