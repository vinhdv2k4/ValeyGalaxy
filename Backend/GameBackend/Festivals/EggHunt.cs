using System.Collections.Concurrent;
using DailyEvents;

/// <summary>
/// The Egg Festival's egg hunt, kept on the server: the hunt's start (festivalTimer 52000 with the
/// farmers at the festival), every egg the farmer picks up (Event.checkAction on a Paths egg, which
/// must be near the farmer and inside the 52 seconds) and Event.eggHuntWinner: the best score wins
/// when it reaches 9 eggs alone, 6 with two farmers, 5 with three, 4 with four (12 with more), ties
/// all win. The first win brings the Straw Hat, later wins 1000g.
/// </summary>
public static partial class GameStateEndpoints
{
    private const float EggHuntSeconds = 52f, EggHuntGraceSeconds = 4f;

    // Town-EggFestival "Paths" layer egg tiles (the same list the client hides eggs on).
    internal static readonly HashSet<(int X, int Y)> FestivalEggTiles =
    [
        (2, 93), (5, 58), (6, 17), (6, 78), (15, 76), (16, 66), (18, 9), (18, 88), (21, 58), (23, 26), (23, 49),
        (24, 12), (26, 48), (32, 52), (38, 87), (38, 98), (41, 75), (45, 102), (47, 85), (50, 92), (52, 62),
        (53, 85), (54, 106), (56, 51), (56, 76), (63, 60), (65, 90), (66, 80), (70, 96), (74, 92), (79, 67),
        (95, 51)
    ];

    private sealed class EggHuntRun
    {
        public int Day;
        public DateTime StartedUtc;
        public int Farmers;
        public readonly HashSet<(int X, int Y)> Picked = [];
    }

    private static readonly ConcurrentDictionary<Guid, EggHuntRun> EggHunts = new();
    // Finished hunts of the last minutes, for comparing scores between farmers at the same festival.
    private static readonly ConcurrentDictionary<Guid, (DateTime At, int Score)> EggHuntScores = new();

    private static string? StartEggHunt(StateDocument doc, DailyEventDefinition entry)
    {
        EggHunts[doc.UserId] = new EggHuntRun
        {
            Day = doc.GameDay, StartedUtc = DateTime.UtcNow,
            Farmers = Math.Max(1, WorldSessionEndpoints.PlayersAtLocation(entry.map))
        };
        return null;
    }

    private static string? PickFestivalEgg(StateDocument doc, DailyEventDefinition entry, int x, int y)
    {
        if (!EggHunts.TryGetValue(doc.UserId, out var run) || run.Day != doc.GameDay)
            return "Cuộc săn trứng chưa bắt đầu.";
        if ((DateTime.UtcNow - run.StartedUtc).TotalSeconds > EggHuntSeconds + EggHuntGraceSeconds)
            return "Đã hết giờ săn trứng.";
        if (!FestivalEggTiles.Contains((x, y)) || !IsNearEventTile(doc.UserId, entry.map, x, y))
            return "Không có quả trứng nào ở đây.";
        lock (run) run.Picked.Add((x, y));
        return null;
    }

    private static int EggHuntWinningScore(int farmers) => farmers switch
    {
        1 => 9, 2 => 6, 3 => 5, 4 => 4, _ => 12
    };

    /// <summary>Event.eggHuntWinner with the eggs the server saw picked up (the client's count is not used).</summary>
    private static string? AwardEggHunt(StateDocument doc, DailyEventDefinition entry, IItemCatalog items)
    {
        if (!EggHunts.TryRemove(doc.UserId, out var run) || run.Day != doc.GameDay)
            return "Cuộc săn trứng chưa bắt đầu.";
        if ((DateTime.UtcNow - run.StartedUtc).TotalSeconds < EggHuntSeconds - EggHuntGraceSeconds)
            return "Cuộc săn trứng chưa kết thúc.";
        int eggs;
        lock (run) eggs = run.Picked.Count;
        var now = DateTime.UtcNow;
        foreach (var (user, old) in EggHuntScores)
            if (now - old.At > TimeSpan.FromMinutes(5)) EggHuntScores.TryRemove(user, out _);
        EggHuntScores[doc.UserId] = (now, eggs);
        int best = EggHuntScores.Where(pair => pair.Key != doc.UserId && now - pair.Value.At < TimeSpan.FromMinutes(2))
            .Select(pair => pair.Value.Score).DefaultIfEmpty(0).Max();
        var date = new FarmDate(doc.GameDay);
        string key = entry.Key(date);
        doc.Progress.FestivalScores[key] = eggs;
        if (eggs < EggHuntWinningScore(run.Farmers) || eggs < best) return null;
        doc.Progress.DailyEvents[key + "/won"] = doc.GameDay;
        const string firstWin = "egg_festival/prize";
        if (doc.Progress.DailyEvents.ContainsKey(firstWin))
        {
            doc.Money = Math.Min(MoneyLimit, doc.Money + 1000);
            return null;
        }
        string? error = GrantEventItem(doc, items, "hat_4");
        if (error == null) doc.Progress.DailyEvents[firstWin] = doc.GameDay;
        return error;
    }
}
