using SQLite;

namespace FskJornada.Mobile.Servicos;

public enum StatusPendente { Aguardando = 0, Recusada = 1 }

/// <summary>Marcação feita sem internet, guardada no SQLite do celular até ser enviada.</summary>
[Table("marcacao_pendente")]
public sealed class MarcacaoPendente
{
    /// <summary>Também é a Idempotency-Key: reenviar a mesma marcação nunca duplica no servidor.</summary>
    [PrimaryKey] public Guid Id { get; set; }
    [Indexed] public Guid UsuarioId { get; set; }
    /// <summary>Hora do celular em UTC (ticks), para ordenar e enviar.</summary>
    public long HoraUtcTicks { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public int? PrecisaoM { get; set; }
    public bool? BiometriaOk { get; set; }
    public string? Autenticador { get; set; }
    public bool? GpsSimulado { get; set; }
    /// <summary>Selfie em Base64 (JPEG pequeno), quando a empresa pede. Sai do celular junto com a marcação.</summary>
    public string? Selfie { get; set; }
    public StatusPendente Status { get; set; }
    public int Tentativas { get; set; }
    public string? Mensagem { get; set; }

    [Ignore] public DateTimeOffset Hora => new(HoraUtcTicks, TimeSpan.Zero);
}

/// <summary>
/// Fila offline. Arquivo em AppDataDirectory (privado do app). sqlite-net cria a tabela sozinho e
/// trata cada operação como uma transação curta.
/// </summary>
public sealed class FilaOffline
{
    private readonly SemaphoreSlim _abrir = new(1, 1);
    private SQLiteAsyncConnection? _db;

    public event EventHandler? Alterada;

    private async Task<SQLiteAsyncConnection> DbAsync()
    {
        if (_db is not null) return _db;
        await _abrir.WaitAsync();
        try
        {
            if (_db is null)
            {
                var caminho = Path.Combine(FileSystem.Current.AppDataDirectory, "fila.db3");
                var db = new SQLiteAsyncConnection(caminho, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
                await db.CreateTableAsync<MarcacaoPendente>();
                _db = db;
            }
            return _db;
        }
        finally { _abrir.Release(); }
    }

    public async Task AdicionarAsync(MarcacaoPendente m)
    {
        await (await DbAsync()).InsertAsync(m);
        Alterada?.Invoke(this, EventArgs.Empty);
    }

    public async Task<List<MarcacaoPendente>> AguardandoAsync(Guid usuarioId) =>
        await (await DbAsync()).Table<MarcacaoPendente>()
            .Where(m => m.UsuarioId == usuarioId && m.Status == StatusPendente.Aguardando)
            .OrderBy(m => m.HoraUtcTicks).ToListAsync();

    public async Task<List<MarcacaoPendente>> RecusadasAsync(Guid usuarioId) =>
        await (await DbAsync()).Table<MarcacaoPendente>()
            .Where(m => m.UsuarioId == usuarioId && m.Status == StatusPendente.Recusada)
            .OrderByDescending(m => m.HoraUtcTicks).ToListAsync();

    public async Task RemoverAsync(MarcacaoPendente m)
    {
        await (await DbAsync()).DeleteAsync(m);
        Alterada?.Invoke(this, EventArgs.Empty);
    }

    public async Task AtualizarAsync(MarcacaoPendente m)
    {
        await (await DbAsync()).UpdateAsync(m);
        Alterada?.Invoke(this, EventArgs.Empty);
    }

    public async Task LimparRecusadasAsync(Guid usuarioId)
    {
        await (await DbAsync()).ExecuteAsync("DELETE FROM marcacao_pendente WHERE UsuarioId = ? AND Status = ?", usuarioId, (int)StatusPendente.Recusada);
        Alterada?.Invoke(this, EventArgs.Empty);
    }
}
