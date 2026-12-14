using UnityEngine;

/// <summary>
/// GameLocation.performTenMinuteUpdate's fish splash spot: every ten minutes an empty location
/// has a 50% chance to gain a spot 2-4 tiles from shore (two tries), and a spot has a 10% chance
/// to fade. The rolls are seeded by location, day and time, so every farmer on the same day and
/// time sees the same bubbles without a server round trip.
/// </summary>
internal static class FishSplashSchedule
{
    private const int FirstUpdate = 610;

    /// <summary>The splash tile at <paramref name="timeOfDay"/>, or null when there is none.</summary>
    internal static Vector2Int? SpotAt(IFishingWaterMap map, string location, int day, int timeOfDay)
    {
        if (map == null || map.Width <= 0 || map.Height <= 0) return null;
        Vector2Int? spot = null;
        int locationSeed = StableHash(location);
        for (int time = FirstUpdate; time <= timeOfDay; time = NextTenMinutes(time))
        {
            var random = new System.Random(unchecked(locationSeed * 31 + day * 2400 + time));
            if (spot == null)
            {
                if (random.NextDouble() >= 0.5) continue;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    int x = random.Next(0, map.Width), y = random.Next(0, map.Height);
                    if (!map.IsWater(x, y)) continue;
                    int distance = FishingWater.DistanceToLand(map, x, y);
                    if (distance > 1 && distance < 5) { spot = new Vector2Int(x, y); break; }
                }
            }
            else if (random.NextDouble() < 0.1) spot = null;
        }
        return spot;
    }

    private static int NextTenMinutes(int time) => time % 100 >= 50 ? time + 50 : time + 10;

    /// <summary>FNV-1a, stable across runs and platforms (string.GetHashCode is not).</summary>
    private static int StableHash(string text)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in text ?? string.Empty) hash = (hash ^ c) * 16777619;
            return (int)hash;
        }
    }
}
