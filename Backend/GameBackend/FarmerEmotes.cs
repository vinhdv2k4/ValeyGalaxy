/// <summary>
/// Farmer.EMOTES and GetEmoteFavorites: the 22 emotes a farmer can do and the eight on their emote menu. The emote
/// itself goes to the others through the presence sync (WorldSessionEndpoints), one every half second at most.
/// </summary>
public static class FarmerEmotes
{
    internal static readonly string[] All =
    [
        "happy", "sad", "heart", "exclamation", "note", "sleep", "game", "question", "x", "pause", "blush", "angry",
        "yes", "no", "sick", "laugh", "surprised", "hi", "taunt", "uh", "music", "jar"
    ];

    internal static readonly string[] Favorites = ["question", "heart", "yes", "happy", "pause", "sad", "no", "angry"];

    /// <summary>The action name of an emote in the presence sync; its item id is the emote's name.</summary>
    internal const string Action = "Emote";
    internal static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);

    internal static bool Exists(string? name) => name != null && All.Contains(name, StringComparer.Ordinal);

    internal static string[] FavoritesOf(PlayerProgress progress) =>
        progress.EmoteFavorites is { Length: 8 } saved && saved.All(Exists) ? saved : Favorites;

    /// <summary>EmoteSelector.receiveLeftClick: an emote put on one of the eight places.</summary>
    internal static string? SetFavorite(PlayerProgress progress, int index, string? emote)
    {
        if (index is < 0 or >= 8 || !Exists(emote)) return "Biểu cảm không hợp lệ.";
        var chosen = (string[])FavoritesOf(progress).Clone();
        chosen[index] = emote!;
        progress.EmoteFavorites = chosen;
        return null;
    }

    /// <summary>An emote right after another is held back: the others keep seeing the last action until it is due.</summary>
    internal static WorldPlayerPresence Limit(WorldPlayerPresence next, WorldPlayerPresence? last)
    {
        if (next.ActionName != Action) return next with { LastEmoteUtc = last?.LastEmoteUtc ?? default };
        if (last == null || next.LastSeenUtc - last.LastEmoteUtc >= Interval && next.ActionSeq != last.ActionSeq) return next with { LastEmoteUtc = next.LastSeenUtc };
        if (next.ActionSeq == last.ActionSeq) return next with { LastEmoteUtc = last.LastEmoteUtc };
        return next with
        {
            ActionSeq = last.ActionSeq, ActionName = last.ActionName, ActionItemId = last.ActionItemId,
            ActionFacingX = last.ActionFacingX, ActionFacingY = last.ActionFacingY, LastEmoteUtc = last.LastEmoteUtc
        };
    }
}

public record EmoteFavoriteRequest(Guid RequestId, int Index, string? Emote);
