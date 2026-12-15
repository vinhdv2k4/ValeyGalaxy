/// <summary>
/// What falls when an ambient critter shakes something (the critters themselves are drawn by each
/// client only, as in the original): a squirrel that climbs a grown tree runs Tree.performUseAction
/// -> Tree.shake, which drops the tree's seed if it has one today; a rabbit diving into a bush runs
/// Bush.shake, handled with the berry forage rules in DailyEventEndpoints ("critter_forage").
/// Both land on the ground by the tree or bush (FruitTreeDrops) for the farmer to pick up.
/// </summary>
public static partial class GameStateEndpoints
{
    /// <summary>A critter only reacts to a farmer it can see: 12 tiles (Squirrel's character check) plus a margin.</summary>
    internal const float CritterSightRadius = 14f;

    private static void MapCritterShakes(WebApplication app)
    {
        app.MapPost("/api/game/critters/tree-shake", async (HttpRequest request, CritterTreeShakeRequest input,
            GameDb db) => await Change(request, db, input.RequestId, doc => ShakeWildTree(doc, input, byFarmer: false)));
        // Tree.performUseAction (the action button) and Tree.performToolAction (an axe blow) both run
        // Tree.shake on a grown tree: the farmer has to be at the tree.
        app.MapPost("/api/game/trees/shake", async (HttpRequest request, CritterTreeShakeRequest input,
            GameDb db) => await Change(request, db, input.RequestId, doc => ShakeWildTree(doc, input, byFarmer: true)));
    }

    /// <summary>How far from a tree's tile the farmer who shook it may stand (a reach of one tile, plus lag).</summary>
    internal const float TreeShakeReach = 3f;

    internal static bool IsNearCritterTile(Guid userId, string location, int x, int y) =>
        WorldSessionEndpoints.IsPlayerNearPosition(userId, location, x + 0.5f, 0.5f - y, CritterSightRadius);

    /// <summary>
    /// Tree.shake for a grown tree, by a squirrel or by the farmer: if it has a seed today (Tree.dayUpdate gives every grown tree
    /// hasSeed at 5% a day) the seed drops (createObjectDebris) and hasSeed is gone until tomorrow.
    /// Seeds by Tree.treeType: 1 Acorn (309), 2 Maple Seed (310, Hazelnut 408 from fall 14), 3 Pine Cone (311).
    /// The original drops seeds when shaken in multiplayer whatever the Foraging level, as in this game.
    /// A tapped tree is not shaken at all (Tree.performUseAction skips a tree with a tapper).
    /// </summary>
    private static string? ShakeWildTree(StateDocument doc, CritterTreeShakeRequest input, bool byFarmer)
    {
        string location = input.Location ?? "";
        if (location.Length is 0 or > 64 || !location.All(c => char.IsLetterOrDigit(c) || c is '_' or '-') ||
            input.X is < 0 or > 512 || input.Y is < 0 or > 512 || input.TreeType is < 1 or > 3)
            return "Cây không hợp lệ.";
        if (byFarmer ? !WorldSessionEndpoints.IsPlayerNear(doc.UserId, location, input.X, input.Y, TreeShakeReach)
                : !IsNearCritterTile(doc.UserId, location, input.X, input.Y))
            return "Bạn ở quá xa cái cây.";

        string key = $"{location}:{input.X}:{input.Y}";
        // A felled tree, a stump or a regrowing sapling has no seed to drop.
        if (doc.Progress.NaturalResources.TryGetValue(key, out var change) &&
            (change.Kind != "tree" || change.Stump || doc.GameDay < change.RegrowDay))
            return null;
        // A wild farm tree (FarmDebris) shakes a seed only once grown, never as a stump.
        if (location == "Farm" && doc.Progress.FarmDebris.Find(debris => debris.X == input.X && debris.Y == input.Y)
                is { } debris && (debris.Kind != "tree" || debris.Stump || debris.Stage < 5))
            return null;
        if (doc.Progress.PlacedObjects.Any(item => item.Location == location && item.X == input.X && item.Y == input.Y &&
                item.ItemId is "big_craftable_105" or "big_craftable_264"))
            return null;

        var shaken = doc.Progress.TreeSeedsShaken ??= new();
        foreach (string old in shaken.Where(pair => pair.Value != doc.GameDay).Select(pair => pair.Key).ToList())
            shaken.Remove(old);
        if (!shaken.TryAdd(key, doc.GameDay)) return null;
        if (!TreeHasSeed(doc.UserId, doc.GameDay, key)) return null;

        int dayOfMonth = (doc.GameDay - 1) % 28 + 1;
        string seed = input.TreeType switch
        {
            1 => "object_309",
            2 when Season(doc.GameDay) == 2 && dayOfMonth >= 14 => "object_408",
            2 => "object_310",
            _ => "object_311"
        };
        Drop(doc, location, input.X, input.Y, seed, 1);
        return null;
    }

    /// <summary>Tree.dayUpdate: hasSeed at 5% each morning, the same roll all day for that tree.</summary>
    public static bool TreeHasSeed(Guid userId, int day, string treeKey)
    {
        uint hash = 2166136261u;
        foreach (byte b in userId.ToByteArray()) hash = (hash ^ b) * 16777619u;
        foreach (char c in treeKey) hash = (hash ^ c) * 16777619u;
        hash = (hash ^ (uint)day) * 16777619u;
        hash ^= hash >> 15;
        hash *= 2246822519u;
        hash ^= hash >> 13;
        return hash % 10000 < 500;
    }
}

public sealed record CritterTreeShakeRequest(Guid RequestId, string? Location, int X, int Y, int TreeType);
