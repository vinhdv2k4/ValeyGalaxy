using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

/// <summary>
/// A database transaction for a game write. On SQLite (self-host, one server process) writers also
/// queue in this process first: SQLite lets one writer in at a time and makes the others poll for
/// the lock, which under 8 farmers acting at once left some actions waiting ~0.5-1 s. A FIFO queue
/// hands the lock over as soon as it is free. PostgreSQL needs no queue.
/// </summary>
public sealed class GameTransaction : IAsyncDisposable
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.Ordinal);
    // A stuck holder must never block the server for good: past this wait, go on and let SQLite's
    // own busy timeout arbitrate.
    private static readonly TimeSpan GateWait = TimeSpan.FromSeconds(20);

    private readonly IDbContextTransaction inner;
    private SemaphoreSlim? gate;

    private GameTransaction(IDbContextTransaction inner, SemaphoreSlim? gate)
    {
        this.inner = inner;
        this.gate = gate;
    }

    public static async Task<GameTransaction> BeginAsync(GameDb db)
    {
        SemaphoreSlim? gate = null;
        if (db.Database.IsSqlite())
        {
            var candidate = Gates.GetOrAdd(db.Database.GetConnectionString() ?? "", _ => new SemaphoreSlim(1, 1));
            if (await candidate.WaitAsync(GateWait)) gate = candidate;
        }
        try { return new GameTransaction(await db.Database.BeginTransactionAsync(), gate); }
        catch
        {
            gate?.Release();
            throw;
        }
    }

    /// <summary>Commits, and lets the next writer in at once (the reply is still being built).</summary>
    public async Task CommitAsync()
    {
        await inner.CommitAsync();
        Interlocked.Exchange(ref gate, null)?.Release();
    }

    public Task RollbackAsync() => inner.RollbackAsync();

    public async ValueTask DisposeAsync()
    {
        try { await inner.DisposeAsync(); }
        finally { Interlocked.Exchange(ref gate, null)?.Release(); }
    }
}

public static class GameTransactionExtensions
{
    public static Task<GameTransaction> BeginGameTransactionAsync(this GameDb db) => GameTransaction.BeginAsync(db);
}
