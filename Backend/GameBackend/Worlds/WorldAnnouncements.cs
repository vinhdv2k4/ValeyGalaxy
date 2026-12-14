using System.Collections.Concurrent;

/// <summary>A message every farmer online sees once (Multiplayer.globalChatInfoMessage).</summary>
public sealed record WorldAnnouncement(long Id, string Text, DateTime AtUtc);

/// <summary>
/// Multiplayer.globalChatInfoMessage without a chat box: recent messages ride along with every
/// presence reply for 30 seconds, and each client shows those it has not shown yet.
/// </summary>
public static class WorldAnnouncements
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);
    private static readonly ConcurrentQueue<WorldAnnouncement> Messages = new();
    private static long nextId = DateTime.UtcNow.Ticks;

    public static void Post(string text)
    {
        Messages.Enqueue(new WorldAnnouncement(Interlocked.Increment(ref nextId), text, DateTime.UtcNow));
        Trim();
    }

    public static WorldAnnouncement[] Recent()
    {
        Trim();
        var cutoff = DateTime.UtcNow - Lifetime;
        return Messages.Where(message => message.AtUtc >= cutoff).ToArray();
    }

    private static void Trim()
    {
        var cutoff = DateTime.UtcNow - Lifetime;
        while (Messages.TryPeek(out var oldest) && oldest.AtUtc < cutoff) Messages.TryDequeue(out _);
    }
}
