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
                    input.Kind is not ("tree" or "grass" or "weed" or "stone" or "twig" or "meteorite" or
                        "stump" or "log" or "boulder") ||
                    input.Stump && input.Kind != "tree")
                    return "Ô cây cỏ không hợp lệ.";
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, input.Location, input.TileX, input.TileY, 4f))
                    return "Hãy lại gần hơn.";
                // Debris spawned at the start of a month (FarmDebris.cs) is cleared for good.
                string? debrisError = ClearFarmDebris(doc, input, out bool wasDebris, out int debrisStage);
                if (wasDebris)
                {
                    if (debrisError == null)
                    {
                        CutGrassForHay(doc, input);
                        GainClearingExperience(doc, input.Kind!, debrisStage);
                        BreakStoneForCoal(doc, input);
                        DropNoteFromClearing(doc, input, debrisStage);
                    }
                    return debrisError;
                }
                if (input.Kind == "meteorite") return "Ô cây cỏ không hợp lệ.";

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
                // What was hit: a grown tree that falls (5), its stump (-1) or a regrowing sapling (2).
                int stage = input.Stump ? 5 : previous is { Stump: true } ? -1 : 2;

                int saplingDay = 0, regrowDay = 0;
                if (!input.Stump)
                {
                    // The map's stones, twigs and resource clumps (Paths 16-21) never come back.
                    regrowDay = input.Kind is "stone" or "twig" or "stump" or "log" or "boulder" ? int.MaxValue
                        : NextGrowingDay(doc.GameDay, input.Kind switch { "grass" => 3, "weed" => 7, _ => 14 });
                    if (input.Kind == "tree") saplingDay = NextGrowingDay(doc.GameDay, 7);
                }
                changes[key] = new(input.Location, input.TileX, input.TileY, input.Kind,
                    input.Stump, saplingDay, regrowDay);
                CutGrassForHay(doc, input);
                GainClearingExperience(doc, input.Kind, stage);
                BreakStoneForCoal(doc, input);
                DropNoteFromClearing(doc, input, stage);
                return null;
            }));
    }

    /// <summary>
    /// The experience of clearing something (the drops themselves give none):
    /// Tree.performTreeFall Foraging 12 when a grown tree falls and 1 for its stump (saplings, bushes
    /// and seeds none); ResourceClump stump/log Foraging 25 (boulder none);
    /// GameLocation.breakStone Mining 1 for a farm stone (Object.cutWeed, twigs and grass give none).
    /// <paramref name="stage"/> is 5 for a falling tree, -1 for a stump, otherwise the growth stage.
    /// </summary>
    public static int ClearingExperience(string kind, int stage, out int skill)
    {
        skill = kind == "stone" ? 3 : 2;
        return kind switch
        {
            "tree" => stage >= 5 ? 12 : stage == -1 ? 1 : 0,
            "stump" or "log" => 25,
            "stone" => 1,
            _ => 0
        };
    }

    private static void GainClearingExperience(StateDocument doc, string kind, int stage)
    {
        int amount = ClearingExperience(kind, stage, out int skill);
        if (amount > 0) GainExperience(doc, skill, amount);
    }

    /// <summary>
    /// GameLocation.breakStone outdoors for a plain stone: with bonus = DailyLuck / 2 + MiningLevel * 0.005
    /// + LuckLevel * 0.001, the Prospector (21) rolls 5% x (1 + bonus) for a Coal, then everyone rolls
    /// 5% x (1 + bonus) for a Coal and 5 Mining experience. The server rolls (seeded like the original:
    /// x * 1000 + y + day + the farmer's id / 2), so the experience cannot be asked for, and the coal lands
    /// by the stone (FruitTreeDrops) for the farmer to pick up. Buff luck (LuckLevel) is not known here.
    /// </summary>
    private static void BreakStoneForCoal(StateDocument doc, NaturalResourceRequest input)
    {
        if (input.Kind != "stone") return;
        double bonus = LuckOf(doc) / 2.0 +
                       GameProgression.LevelFromExperience(doc.SkillExperience[3]) * 0.005;
        var (coal, experience) = StoneCoalRolls(doc.UserId, doc.GameDay, input.TileX, input.TileY, bonus,
            HasProfession(doc, 21));
        if (coal > 0) Drop(doc, input.Location!, input.TileX, input.TileY, "coal", coal);
        if (experience) GainExperience(doc, 3, 5);
    }

    /// <summary>breakStone's two coal rolls: how many Coal fall and whether the second (experience) roll hit.</summary>
    public static (int Coal, bool Experience) StoneCoalRolls(Guid userId, int day, int x, int y, double bonus,
        bool prospector)
    {
        var random = new Random(unchecked(x * 1000 + y + day + userId.GetHashCode() / 2));
        int coal = 0;
        if (prospector && random.NextDouble() < 0.05 * (1.0 + bonus)) coal++;
        bool experience = random.NextDouble() < 0.05 * (1.0 + bonus);
        if (experience) coal++;
        return (coal, experience);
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
