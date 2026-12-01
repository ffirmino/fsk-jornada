using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FskJornada.Infrastructure.Persistencia;

/// <summary>Usado só pelo `dotnet ef` (migrations). Conecta com o usuário dono do banco.</summary>
public sealed class JornadaDbContextFactory : IDesignTimeDbContextFactory<JornadaDbContext>
{
    public JornadaDbContext CreateDbContext(string[] args)
    {
        var conn = Environment.GetEnvironmentVariable("FSK_MIGRATIONS_CONN")
                   ?? "Host=127.0.0.1;Port=5433;Database=fsk_jornada;Username=fsk_owner;Password=fsk_owner_dev";
        var options = new DbContextOptionsBuilder<JornadaDbContext>();
        DependencyInjection.Configurar(options, conn);
        return new JornadaDbContext(options.Options);
    }
}
