using DailyEvents;

/// <summary>
/// Daily forage pickups: the spots come from the
/// shared ForageSpawns generator, so the server knows what lies where without trusting the client.
/// </summary>
public static partial class GameStateEndpoints
{
    internal static readonly Lazy<Dictionary<string, (int X, int Y)[]>> ForageTiles = new(() =>
        ForageSpawns.ParseTiles(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "ForageTiles.txt"))));

    private static void MapForage(WebApplication app)
    {
        app.MapPost("/api/game/forage/pick", async (HttpRequest request, ForagePickRequest input, GameDb db,
            IItemCatalog items) =>
            await Change(request, db, input.RequestId, doc => PickForage(doc, input, items)));
        app.MapPost("/api/game/artifact-spot/dig", async (HttpRequest request, ForagePickRequest input, GameDb db,
            IItemCatalog items) =>
            await Change(request, db, input.RequestId, doc => DigArtifactSpot(doc, input, items)));
    }

    /// <summary>
    /// Hoeing an artifact spot (Object 590), GameLocation.digUpArtifactSpot in its order: the map's
    /// artifacts (their per-map chances are not in the repo: one roll of 35% stands for them), then a
    /// lost book at 20% anywhere but the Farm (Mixed Seeds once all 21 are found), which replaces the
    /// artifact. With neither: in winter 50% a Snow Yam (40%) or Winter Root (not in the Desert); in
    /// spring 1/16 Rice Shoots x2-5 (not in the Desert or on the Beach); otherwise the map's list
    /// (Data/Locations, not in the repo: Clay or Mixed Seeds, 1-3 of them). Seeded like the original:
    /// x * 2000 + y + id / 2 + day.
    /// </summary>
    private static string? DigArtifactSpot(StateDocument doc, ForagePickRequest input, IItemCatalog items)
    {
        string location = input.Location ?? "";
        if (!ForageSpawns.IsArtifactSpot(ForageTiles.Value, location, doc.GameDay, input.X, input.Y))
            return "Ở đây không có gì để đào.";
        if (!WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, location, input.X + 0.5f, 0.5f - input.Y, 2.5f))
            return "Hãy đến gần hơn.";
        string prefix = doc.GameDay + "/";
        doc.Progress.ArtifactSpotsDug.RemoveWhere(key => !key.StartsWith(prefix, StringComparison.Ordinal));
        string key = $"{prefix}{location}/{input.X}/{input.Y}";
        if (doc.Progress.ArtifactSpotsDug.Contains(key)) return null;

        var (itemId, amount, totem) = ArtifactSpotFind(doc.UserId, doc.GameDay, location, input.X, input.Y,
            doc.Progress.LostBooksFound);
        if (itemId == "object_770") itemId = items.TryGetObject(770, out var seeds) ? seeds.Id : "mixed_seeds";

        if (itemId == LostBookId)
            // A lost book goes straight to the library: no room in the bag needed.
            doc.Progress.LostBooksFound = Math.Min(LostBooks, doc.Progress.LostBooksFound + 1);
        else
        {
            string? error = GrantEventItem(doc, items, itemId, amount);
            if (error != null) return error;
        }
        if (totem != null)
        {
            string? error = GrantEventItem(doc, items, totem, 1);
            if (error != null) return error;
        }
        doc.Progress.ArtifactSpotsDug.Add(key);
        doc.ArtifactDig = new ArtifactDigResult(itemId, amount);
        return null;
    }

    /// <summary>
    /// What an artifact spot gives (see DigArtifactSpot): an item id and how many, and a Warp Totem
    /// that may come up with the clay. An artifact or lost book also gives Luck XP (gainExperience(5, 25)),
    /// which Farmer.gainExperience ignores in 1.5.
    /// </summary>
    public static (string ItemId, int Amount, string? Totem) ArtifactSpotFind(Guid userId, int day, string location,
        int x, int y, int lostBooksFound)
    {
        var random = new Random(unchecked(x * 2000 + y + userId.GetHashCode() / 2 + day));
        // The rolls the original makes with Game1.random (not seeded by the spot).
        var gameRandom = new Random(unchecked(x * 7919 + y * 31 + userId.GetHashCode() + day * 104729));
        string? itemId = null;
        if (random.NextDouble() < 0.35 && ForageSpawns.ArtifactsOf(location) is { Length: > 0 } artifacts)
            itemId = "object_" + artifacts[random.Next(artifacts.Length)];
        if (random.NextDouble() < 0.2 && location != "Farm")
            itemId = lostBooksFound >= LostBooks ? "object_770" : LostBookId;
        if (itemId != null) return (itemId, 1, null);
        int season = (Math.Max(1, day) - 1) / 28 % 4;
        if (season == 3 && random.NextDouble() < 0.5 && location != "Desert")
            return (random.NextDouble() < 0.4 ? "object_416" : "object_412", 1, null);
        if (season == 0 && random.NextDouble() < 1.0 / 16.0 && location is not ("Desert" or "Beach"))
            return ("object_273", random.Next(2, 6), null);
        // Gunther's bones (881, 20%) need the "guntherBones" mail or his special order, and clay a 11%
        // secret note once the Magnifying Glass is found: neither exists here.
        bool clay = random.NextDouble() < 0.55;
        // Clay after the first month: 10% of one Warp Totem (Farm 688, Mountains 689, Beach 690) as well.
        string? totem = clay && day > 28 && gameRandom.NextDouble() < 0.1 ? "object_" + (688 + gameRandom.Next(3)) : null;
        return (clay ? "object_330" : "object_770", random.Next(1, 4), totem);
    }

    private static string? PickForage(StateDocument doc, ForagePickRequest input, IItemCatalog items)
    {
        string location = input.Location ?? "";
        string? itemId = ForageSpawns.At(ForageTiles.Value, location, doc.GameDay, input.X, input.Y);
        if (itemId == null) return "Không có gì để hái ở đây.";
        // Tile centres are (x + 0.5, 0.5 - y) in world units, as on the client.
        if (!WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, location, input.X + 0.5f, 0.5f - input.Y, 2.5f))
            return "Hãy đến gần hơn.";
        string prefix = doc.GameDay + "/";
        // Only today's pickups are kept.
        doc.Progress.ForagePicked.RemoveWhere(key => !key.StartsWith(prefix, StringComparison.Ordinal));
        string key = $"{prefix}{location}/{input.X}/{input.Y}";
        if (doc.Progress.ForagePicked.Contains(key)) return null;

        var (quality, amount) = ForageQualityAndAmount(doc, input.X, input.Y);
        string? error = GrantEventItem(doc, items, WithQuality(itemId, quality), amount);
        if (error != null) return error;
        doc.Progress.ForagePicked.Add(key);
        // The Gatherer's second item gives its own 7 experience.
        GainExperience(doc, 2, 7 * amount);
        return null;
    }
    /// <summary>
    /// GameLocation.checkAction on a spawned forage object: the Botanist always iridium, else gold at
    /// Foraging / 30, silver at Foraging / 15; the Gatherer a 20% chance of a second one.
    /// </summary>
    private static (int Quality, int Amount) ForageQualityAndAmount(StateDocument doc, int x, int y)
    {
        var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, x, y));
        int foraging = GameProgression.LevelFromExperience(doc.SkillExperience[2]);
        int quality = doc.Progress.Professions.Contains(16) ? 4
            : random.NextDouble() < foraging / 30.0 ? 2
            : random.NextDouble() < foraging / 15.0 ? 1 : 0;
        int amount = doc.Progress.Professions.Contains(13) && random.NextDouble() < 0.2 ? 2 : 1;
        return (quality, amount);
    }
}

public sealed record ForagePickRequest(Guid RequestId, string? Location, int X, int Y);
/// <summary>What an artifact spot gave up (a lost book goes to the library, not the bag).</summary>
public sealed record ArtifactDigResult(string ItemId, int Amount);
