public static partial class GameStateEndpoints
{
    private static void MapNaturalResources(WebApplication app)
    {
        app.MapPost("/api/game/resources/clear", async (HttpRequest request,
            NaturalResourceRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (string.IsNullOrWhiteSpace(input.Location) || input.Location.Length > 64 ||
                    !input.Location.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or ' ') ||
                    int.TryParse(input.Location, out _) ||
                    input.TileX is < 0 or > 512 || input.TileY is < 0 or > 512 ||
                    input.Kind is not ("tree" or "grass" or "weed" or "stone" or "twig" or "meteorite") ||
                    input.Stump && input.Kind != "tree")
                    return "Ô cây cỏ không hợp lệ.";
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, input.Location, input.TileX, input.TileY, 4f))
                    return "Hãy lại gần hơn.";
                // Debris spawned at the start of a month (FarmDebris.cs) is cleared for good.
                string? debrisError = ClearFarmDebris(doc, input, out bool wasDebris);
                if (wasDebris)
                {
                    if (debrisError == null) CutGrassForHay(doc, input);
                    return debrisError;
                }
                if (input.Kind is "stone" or "twig" or "meteorite") return "Ô cây cỏ không hợp lệ.";

                string key = $"{input.Location}:{input.TileX}:{input.TileY}";
                var changes = doc.Progress.NaturalResources;
                var previous = changes.GetValueOrDefault(key);
                if (previous != null && previous.Kind != input.Kind)
                    return GameErrors.VegetationChanged;
                bool mature = previous == null || !previous.Stump && doc.GameDay >= previous.RegrowDay;
                bool canClear = input.Kind != "tree" ? mature :
                    previous != null && (previous.Stump || doc.GameDay >= previous.SaplingDay);
                if (input.Stump ? !mature : !canClear)
                    return GameErrors.VegetationChanged;

                int saplingDay = 0, regrowDay = 0;
                if (!input.Stump)
                {
                    regrowDay = NextGrowingDay(doc.GameDay, input.Kind switch { "grass" => 3, "weed" => 7, _ => 14 });
                    if (input.Kind == "tree") saplingDay = NextGrowingDay(doc.GameDay, 7);
                }
                changes[key] = new(input.Location, input.TileX, input.TileY, input.Kind,
                    input.Stump, saplingDay, regrowDay);
                CutGrassForHay(doc, input);
                return null;
            }));
    }

    /// <summary>
    /// Grass.performToolAction: grass cut down by a scythe (anywhere, not only on the farm) sends one
    /// hay to the farm's silos at 50% (75% with the Golden Scythe, 53) when Farm.tryToAddHay finds room.
    /// Swords, bombs and other tools give none.
    /// </summary>
    private static void CutGrassForHay(StateDocument doc, NaturalResourceRequest input)
    {
        if (input.Kind != "grass" || HayChance(input.Tool) is not double chance) return;
        if (!doc.Inventory.Any(stack => stack.ItemId == input.Tool)) return;
        if (doc.Progress.PiecesOfHay >= HayCapacity(doc)) return;
        if (HayRoll(doc.UserId, doc.GameDay, input.TileX, input.TileY, chance))
            doc.Progress.PiecesOfHay++;
    }

    /// <summary>The hay roll, seeded like the original (game id + x * 1000 + y * 11), plus the day.</summary>
    public static bool HayRoll(Guid userId, int day, int x, int y, double chance) =>
        new Random(unchecked(userId.GetHashCode() / 2 + x * 1000 + y * 11 + day)).NextDouble() < chance;

    /// <summary>The chance of hay for the blade that cut the grass, or null when it is not a scythe.</summary>
    public static double? HayChance(string? tool) => tool switch
    {
        "scythe" or "weapon_47" => 0.5,
        "weapon_53" => 0.75,
        _ => null
    };

    private static int NextGrowingDay(int day, int remaining)
    {
        while (remaining > 0 && day < int.MaxValue)
        {
            day++;
            if ((day - 1) % 112 < 84) remaining--;
        }
        return day;
    }
}

public sealed record NaturalResourceRequest(Guid RequestId, string? Location, int TileX, int TileY,
    string? Kind, bool Stump, string? Tool = null);
public sealed record NaturalResourceState(string Location, int TileX, int TileY, string Kind,
    bool Stump, int SaplingDay, int RegrowDay);
