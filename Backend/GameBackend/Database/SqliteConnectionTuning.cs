using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

/// <summary>
/// Per-connection SQLite settings (self-host). SQLite keeps them per connection, so they are set
/// every time EF opens one from the pool.
/// <list type="bullet">
/// <item>busy_timeout: a writer that finds another one holding the lock waits inside SQLite (short
/// sleeps of 1-100 ms) instead of failing at once. Without it Microsoft.Data.Sqlite retries on its own
/// with long sleeps: with 8 farmers saving at once, some gameplay requests and heartbeats took ~1 s.</item>
/// <item>synchronous=NORMAL: in WAL mode a commit no longer waits for a disk flush (only checkpoints
/// do). The database cannot be corrupted by this; a power cut can lose the last moments of play.</item>
/// </list>
/// </summary>
public sealed class SqliteConnectionTuning : DbConnectionInterceptor
{
    private const string Pragmas = "PRAGMA busy_timeout=15000; PRAGMA synchronous=NORMAL;";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = connection.CreateCommand();
        command.CommandText = Pragmas;
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = Pragmas;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
