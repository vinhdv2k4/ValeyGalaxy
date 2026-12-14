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
    /// Hoeing an artifact spot (Object 590): one of the map's artifacts, a lost book once the farmer
    /// has found an artifact (until the library holds all 21), clay, or mixed seeds. The roll is
    /// fixed for the farmer, the day and the tile.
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

        var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, location, input.X, input.Y));
        double roll = random.NextDouble();
        string? itemId = null;
        int amount = 1;
        if (roll < 0.2 && doc.Progress.ArtifactsFound.Count > 0 && doc.Progress.LostBooksFound < LostBooks)
            itemId = LostBookId;
        else if (roll < 0.55 && ForageSpawns.ArtifactsOf(location) is { Length: > 0 } artifacts)
            itemId = "object_" + artifacts[random.Next(artifacts.Length)];
        else if (roll < 0.8)
        {
            itemId = "object_330"; // Clay
            amount = random.Next(1, 3);
        }
        else
        {
            itemId = items.TryGetObject(770, out var seeds) ? seeds.Id : "mixed_seeds";
            amount = random.Next(1, 4);
        }

        if (itemId == LostBookId)
            // A lost book goes straight to the library: no room in the bag needed.
            doc.Progress.LostBooksFound = Math.Min(LostBooks, doc.Progress.LostBooksFound + 1);
        else
        {
            string? error = GrantEventItem(doc, items, itemId, amount);
            if (error != null) return error;
        }
        doc.Progress.ArtifactSpotsDug.Add(key);
        doc.ArtifactDig = new ArtifactDigResult(itemId, amount);
        return null;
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

        // Object forage quality: Botanist always iridium, else gold at Foraging / 30, silver at Foraging / 15.
        var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, input.X, input.Y));
        int foraging = GameProgression.LevelFromExperience(doc.SkillExperience[2]);
        int quality = doc.Progress.Professions.Contains(16) ? 4
            : random.NextDouble() < foraging / 30.0 ? 2
            : random.NextDouble() < foraging / 15.0 ? 1 : 0;
        // Gatherer: a 20% chance of a second one.
        int amount = doc.Progress.Professions.Contains(13) && random.NextDouble() < 0.2 ? 2 : 1;
        string? error = GrantEventItem(doc, items, WithQuality(itemId, quality), amount);
        if (error != null) return error;
        doc.Progress.ForagePicked.Add(key);
        GainExperience(doc, 2, 7);
        return null;
    }
}

public sealed record ForagePickRequest(Guid RequestId, string? Location, int X, int Y);
/// <summary>What an artifact spot gave up (a lost book goes to the library, not the bag).</summary>
public sealed record ArtifactDigResult(string ItemId, int Amount);
