/// <summary>
/// A strike of today's storm (Utility.performLightningUpdate): the clock's time, and the tile of the lightning rod on the
/// Farm that takes it (X -1 when none does). StrikeFruitTrees settles the same rolls at the end of the day.
/// </summary>
public sealed record LightningStrike(int Time, int X, int Y);

public static partial class GameStateEndpoints
{
    /// <summary>The rolls of a strike: the same every time they are asked, also after the server starts again.</summary>
    private static int StrikeSeed(Guid userId, int day, int time)
    {
        Span<byte> bytes = stackalloc byte[16];
        userId.TryWriteBytes(bytes);
        return unchecked(((BitConverter.ToInt32(bytes) ^ BitConverter.ToInt32(bytes[8..])) * 31 + day) * 397 + time * 7919);
    }

    /// <summary>What the clients draw during a stormy day; empty on any other.</summary>
    private static LightningStrike[] StrikesOfToday(StateDocument doc)
    {
        if (WeatherOnDay(doc.UserId, doc.GameDay) != DailyEvents.FarmWeather.Storm) return [];
        double luck = LuckOf(doc);
        var rods = doc.Progress.PlacedObjects.Where(placed => placed.ItemId == LightningRodId && placed.Location == "Farm").ToList();
        var charged = rods.Select(rod => rod.Output != null).ToArray();
        var strikes = new List<LightningStrike>();
        for (int time = 610; time < 2400; time += time % 100 == 50 ? 50 : 10)
        {
            var random = new Random(StrikeSeed(doc.UserId, doc.GameDay, time));
            if (random.NextDouble() >= 0.125 + luck) continue;
            int hit = -1;
            for (int attempt = 0; attempt < 2 && rods.Count > 0 && hit < 0; attempt++)
            {
                int index = random.Next(rods.Count);
                if (charged[index]) continue;
                charged[index] = true;
                hit = index;
            }
            strikes.Add(hit < 0 ? new(time, -1, -1) : new(time, rods[hit].X, rods[hit].Y));
        }
        return strikes.ToArray();
    }
}
