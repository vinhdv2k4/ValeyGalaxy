using DailyEvents;

/// <summary>An artifact spot (Object 590) in the ground of a map (map tile).</summary>
public sealed record ArtifactSpot(string Location, int X, int Y);

/// <summary>
/// Artifact spots and the hoe: GameLocation.spawnObjects puts the spots out each morning and they stay until
/// dug (or gone, 15% a night); digUpArtifactSpot and checkForBuriedItem say what comes out of the ground.
/// Off the farm a hoed tile is plain ground again the next morning (GameLocation.DayUpdate).
/// </summary>
public static partial class GameStateEndpoints
{
    internal static readonly Lazy<Dictionary<string, ForageSpawns.DigMap>> DigMaps = new(() =>
        ForageSpawns.ParseDigTiles(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "DigTiles.txt"))));

    /// <summary>The outdoor maps whose ground holds spots (Game1.locations with outdoors ground to dig).</summary>
    internal static readonly string[] ArtifactSpotMaps =
        { "Farm", "Town", "BusStop", "Forest", "Mountain", "Railroad", "Backwoods", "Woods", "Beach", "Desert" };

    // Data/ObjectInformation, field 6 of each "Arch" object in index order: its chance in each map's spots.
    // The project's copy of the 1.6 data leaves these out; they are an earlier version's (see PARITY.md 21).
    private static readonly (int Index, (string Location, double Chance)[] Places)[] ArtifactPlaces =
    {
        (100, [("Town", .04)]),
        (101, [("Mountain", .02), ("Forest", .02), ("BusStop", .02)]),
        (103, [("Mountain", .04), ("Forest", .03), ("BusStop", .03), ("Town", .01)]),
        (104, [("Forest", .01)]),
        (105, [("Mountain", .02), ("Town", .01), ("Forest", .02)]),
        (106, [("Beach", .02), ("Town", .008), ("Forest", .01)]),
        (107, [("Mountain", .008)]),
        (109, [("Forest", .01), ("Mountain", .008)]),
        (110, [("Town", .05)]),
        (111, [("Farm", .1)]),
        (112, [("Mountain", .05)]),
        (113, [("Farm", .1)]),
        (114, [("Forest", .01), ("Mountain", .01)]),
        (115, [("Mountain", .03), ("Forest", .03), ("BusStop", .04)]),
        (116, [("Beach", .1)]),
        (117, [("Beach", .05)]),
        (118, [("Beach", .1)]),
        (119, [("Mountain", .01), ("Forest", .01), ("Town", .005)]),
        (120, [("Mountain", .05), ("Forest", .05), ("BusStop", .05)]),
        (123, [("BusStop", .01), ("Forest", .01), ("Town", .005)]),
        (124, [("Desert", .04)]),
        (125, [("Desert", .08)]),
        (126, [("Farm", .001), ("Town", .001), ("Mountain", .001), ("Forest", .001), ("BusStop", .001), ("Beach", .001)]),
        (127, [("Farm", .001), ("Town", .001), ("Mountain", .001), ("Forest", .001), ("BusStop", .001), ("Beach", .001)]),
        (579, [("Town", .01)]),
        (580, [("Forest", .01)]),
        (581, [("Mountain", .01)]),
        (582, [("Beach", .01)]),
        (583, [("Farm", .01)]),
        (584, [("BusStop", .01)]),
        (586, [("Beach", .03)]),
        (587, [("Forest", .01), ("Mountain", .01)]),
        (588, [("Desert", .1), ("Beach", .01), ("Forest", .01)]),
        (589, [("Beach", .03), ("Mountain", .03), ("Forest", .03)])
    };

    // Data/Locations, field 8: what else a map's spots give (index, chance), the first that comes up.
    // Not in the project's data either (see PARITY.md 21).
    private static readonly Dictionary<string, (int Index, double Chance)[]> GroundItems = new(StringComparer.Ordinal)
    {
        ["Farm"] = [(382, .05), (770, .1), (390, .25), (330, 1)],
        ["Desert"] = [(390, .25), (330, 1)],
        ["BusStop"] = [(584, .08), (378, .15), (102, .15), (390, .25), (330, 1)],
        ["Forest"] = [(378, .08), (579, .1), (588, .1), (102, .15), (390, .25), (330, 1)],
        ["Town"] = [(378, .2), (110, .2), (583, .1), (102, .2), (390, .25), (330, 1)],
        ["Mountain"] = [(382, .06), (581, .1), (378, .1), (102, .15), (390, .25), (330, 1)],
        ["Backwoods"] = [(382, .06), (582, .1), (378, .1), (102, .15), (390, .25), (330, 1)],
        ["Railroad"] = [(580, .1), (378, .15), (102, .19), (390, .25), (330, 1)],
        ["Beach"] = [(384, .08), (589, .09), (102, .15), (390, .25), (330, 1)],
        ["Woods"] = [(390, .25), (330, 1)]
    };

    private static void MapArtifactSpots(WebApplication app) =>
        app.MapPost("/api/game/ground/hoe", async (HttpRequest request, GroundHoeRequest input, GameDb db,
            IItemCatalog items) =>
            await Change(request, db, input.RequestId, doc => HoeGround(doc, input, items)));

    /// <summary>
    /// Hoe.DoFunction off the farm: on each tile of the swing an artifact spot is dug up (Object.performToolAction,
    /// which hoes the tile as well), and free Diggable ground is hoed, once a day, for what lies buried there.
    /// Everything found falls on the ground; a lost book goes to the library.
    /// </summary>
    private static string? HoeGround(StateDocument doc, GroundHoeRequest input, IItemCatalog items)
    {
        string location = input.Location ?? "";
        if (location == "Farm" || !DigMaps.Value.TryGetValue(location, out var map)) return "Không thể cuốc ở đây.";
        int tier = ToolTier(doc, "hoe", "Hoe");
        if (tier < 0) return "Bạn không mang dụng cụ phù hợp.";
        if (input.Power < 0 || input.Power > tier) return "Dụng cụ chưa được nâng cấp đủ để gồng lực này.";
        if (input.Tiles == null || input.Tiles.Length == 0 || input.Tiles.Length > AreaTileCount[input.Power] ||
            input.Tiles.Distinct().Count() != input.Tiles.Length)
            return "Vùng tác động không hợp lệ.";
        float reach = 2.5f + AreaForwardReach[input.Power];
        if (input.Tiles.Any(tile => !WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, location,
                tile.TileX + 0.5f, 0.5f - tile.TileY, reach)))
            return "Hãy đến gần hơn.";
        string prefix = doc.GameDay + "/";
        doc.Progress.GroundHoed.RemoveWhere(key => !key.StartsWith(prefix, StringComparison.Ordinal));
        foreach (var (x, y) in input.Tiles)
        {
            string key = $"{prefix}{location}/{x}/{y}";
            bool spot = DigUpArtifactSpot(doc, location, x, y, items);
            if (!map.CanHoe(x, y) || GroundTaken(doc, location, x, y) || !doc.Progress.GroundHoed.Add(key)) continue;
            // The spot's own tile is only made HoeDirt: nothing buried is looked for.
            if (spot) continue;
            if (BuriedTreasure(doc, location, x, y) is string treasure)
            {
                Drop(doc, location, x, y, treasure, 1);
                continue;
            }
            string? buried = BuriedItem(doc.UserId, doc.GameDay, location, x, y, doc.Progress.DirtHoed);
            doc.Progress.DirtHoed++;
            if (buried != null) Drop(doc, location, x, y, buried, 1);
        }
        return null;
    }

    /// <summary>GameLocation.isTileOccupied for what the farmer can leave on a map off the farm, and the day's forage.</summary>
    private static bool GroundTaken(StateDocument doc, string location, int x, int y) =>
        doc.Progress.PlacedObjects.Any(item => item.Location == location && item.X == x && item.Y == y) ||
        doc.Chests.Any(chest => chest.Location == location && chest.TileX == x && chest.TileY + 1 == y) ||
        doc.Progress.FruitTrees.Any(tree => tree.Location == location && tree.X == x && tree.Y == y) ||
        ForageSpawns.At(ForageTiles.Value, location, doc.GameDay, x, y) != null &&
        !doc.Progress.ForagePicked.Contains($"{doc.GameDay}/{location}/{x}/{y}");

    /// <summary>GameLocation.checkForBuriedItem outdoors off the farm: winter roots at 8% (not in the Desert), else clay at 3%.</summary>
    public static string? BuriedItem(Guid userId, int day, string location, int x, int y, int dirtHoed)
    {
        var random = new Random(unchecked(x * 2000 + y * 77 + userId.GetHashCode() / 2 + day + dirtHoed));
        if (Season(day) == 3 && location != "Desert" && random.NextDouble() < 0.08)
            return random.NextDouble() < 0.5 ? "object_412" : "object_416";
        return random.NextDouble() < 0.03 ? "object_330" : null;
    }

    /// <summary>
    /// Object.performToolAction for a hoe on object 590: takes the spot out of the ground and drops what it holds.
    /// False when no spot is there.
    /// </summary>
    private static bool DigUpArtifactSpot(StateDocument doc, string location, int x, int y, IItemCatalog items)
    {
        if (!doc.Progress.ArtifactSpots.Remove(new ArtifactSpot(location, x, y))) return false;
        var (itemId, amount, totem) = ArtifactSpotFind(doc.UserId, doc.GameDay, location, x, y, doc.Progress.LostBooksFound,
            // Bone Fragments for Gunther: during his order and once his letter has come.
            doc.Progress.SpecialOrders?.Active.Any(order => order.Key == "Gunther") == true ||
            doc.Progress.Milestones.MailReceived(SpecialOrders.GuntherBones, doc.GameDay)
                ? bones => Drop(doc, location, x, y, "object_" + SpecialOrders.BoneFragment, bones) : null);
        // Clay may come with a secret note, and then with no totem.
        string? note = itemId == "object_330" ? FindSecretNote(doc, 0.11) : null;
        if (itemId == LostBookId) FindLostBooks(doc, 1);
        else
        {
            if (ObjectItemIds.IndexOf(itemId) is int index and >= 0 && items.TryGetObject(index, out var item)) itemId = item.Id;
            Drop(doc, location, x, y, itemId, amount);
        }
        if (note != null) Drop(doc, location, x, y, note, 1);
        else if (totem != null) Drop(doc, location, x, y, totem, 1);
        return true;
    }

    /// <summary>
    /// GameLocation.digUpArtifactSpot in its order: each artifact of the map rolls its own chance, the first that
    /// comes up; then a lost book at 20% anywhere but the Farm (Mixed Seeds once all 21 are found), which replaces
    /// the artifact. With neither: in winter 50% a Snow Yam (40%) or Winter Root (not in the Desert); in spring 1/16
    /// Rice Shoots x2-5 (not in the Desert or on the Beach); otherwise the map's list (Data/Locations).
    /// Seeded like the original: x * 2000 + y + id / 2 + day. The third value is the Warp Totem that may come with clay.
    /// An artifact or lost book also gives Luck XP (gainExperience(5, 25)), which Farmer.gainExperience ignores in 1.5.
    /// </summary>
    public static (string ItemId, int Amount, string? Totem) ArtifactSpotFind(Guid userId, int day, string location,
        int x, int y, int lostBooksFound, Action<int>? dropBones = null)
    {
        var random = new Random(unchecked(x * 2000 + y + userId.GetHashCode() / 2 + day));
        // The rolls the original makes with Game1.random (not seeded by the spot).
        var gameRandom = new Random(unchecked(x * 7919 + y * 31 + userId.GetHashCode() + day * 104729));
        string Book() => lostBooksFound >= LostBooks ? "object_770" : LostBookId;
        string? itemId = null;
        foreach (var (index, places) in ArtifactPlaces)
        {
            foreach (var place in places)
                if (place.Location == location && random.NextDouble() < place.Chance) { itemId = "object_" + index; break; }
            if (itemId != null) break;
        }
        if (random.NextDouble() < 0.2 && location != "Farm") itemId = Book();
        if (itemId != null) return (itemId, 1, null);
        int season = Season(day);
        if (season == 3 && random.NextDouble() < 0.5 && location != "Desert")
            return (random.NextDouble() < 0.4 ? "object_416" : "object_412", 1, null);
        if (season == 0 && random.NextDouble() < 1.0 / 16.0 && location is not ("Desert" or "Beach"))
            return ("object_273", random.Next(2, 6), null);
        // Gunther's bones (881, 20%), beside whatever else the spot holds.
        if (dropBones != null && gameRandom.NextDouble() <= 0.2) dropBones(random.Next(2, 6));
        foreach (var (index, chance) in GroundItems.GetValueOrDefault(location, []))
        {
            if (random.NextDouble() > chance) continue;
            if (index == 102) return (Book(), 1, null);
            if (GameObjectData.TryGet(index, out var info) && info.IsArtifact) return ("object_" + index, 1, null);
            // Clay after the first month: 10% of one Warp Totem (Farm 688, Mountains 689, Beach 690) as well.
            string? totem = index == 330 && day > 28 && gameRandom.NextDouble() < 0.1 ? "object_" + (688 + gameRandom.Next(3)) : null;
            return ("object_" + index, random.Next(1, 4), totem);
        }
        return ("object_330", random.Next(1, 4), null);
    }

    /// <summary>
    /// A save from before the spots were kept (and a new one) starts with those of the first days: spawnObjects
    /// when the maps load, on day 1 of a month and twice on the first three mornings. Made again the same way
    /// until the save is written.
    /// </summary>
    private static void AdoptArtifactSpots(StateDocument doc)
    {
        if (doc.Progress.ArtifactSpotsReady) return;
        doc.Progress.ArtifactSpotsReady = true;
        foreach (string location in ArtifactSpotMaps)
            for (int round = 0; round < 4; round++) SpawnArtifactSpots(doc, location, round);
    }

    /// <summary>
    /// GameLocation.DayUpdate for the spots: spawnObjects once, twice more on every seventh day off the farm,
    /// once more on day 1 of a month and once more on the first three days. seasonUpdate first takes the spots
    /// that are not on Diggable ground (winter's, in the grass) away.
    /// </summary>
    private static void ArtifactSpotsMorning(StateDocument doc, bool seasonChanged)
    {
        int day = doc.GameDay, dayOfMonth = new FarmDate(day).DayOfSeason;
        if (seasonChanged)
            doc.Progress.ArtifactSpots.RemoveAll(spot => !DigMaps.Value.TryGetValue(spot.Location, out var map) || !map.CanHoe(spot.X, spot.Y));
        // The day's forage lies where ForageSpawns says: a spot never shares its tile.
        doc.Progress.ArtifactSpots.RemoveAll(spot => ForageSpawns.At(ForageTiles.Value, spot.Location, day, spot.X, spot.Y) != null);
        foreach (string location in ArtifactSpotMaps)
        {
            int rounds = 1 + (dayOfMonth % 7 == 0 && location != "Farm" ? 2 : 0) + (dayOfMonth == 1 ? 1 : 0) + (day < 4 ? 1 : 0);
            for (int round = 0; round < rounds; round++) SpawnArtifactSpots(doc, location, round);
        }
    }

    /// <summary>
    /// GameLocation.spawnObjects, the part for object 590: each spot is gone at 15%; with one left on the Farm or
    /// two elsewhere (five in winter) no more come; else tiles of the whole map are tried, the chance of another
    /// try falling by a quarter each time (plus a tenth in winter).
    /// </summary>
    private static void SpawnArtifactSpots(StateDocument doc, string location, int round)
    {
        if (!DigMaps.Value.TryGetValue(location, out var map)) return;
        var random = new Random(unchecked(doc.UserId.GetHashCode() / 2 + doc.GameDay * 7919 +
            Array.IndexOf(ArtifactSpotMaps, location) * 104729 + round * 15485863));
        var spots = doc.Progress.ArtifactSpots;
        bool winter = Season(doc.GameDay) == 3;
        spots.RemoveAll(spot => spot.Location == location && random.NextDouble() < 0.15);
        int count = spots.Count(spot => spot.Location == location);
        if (count > (location == "Farm" ? 0 : 1) && (!winter || count > 4)) return;
        double chance = 1;
        while (random.NextDouble() < chance)
        {
            int x = random.Next(map.Width), y = random.Next(map.Height);
            if (map.CanHoldSpot(x, y, winter) && SpotTileFree(doc, location, x, y))
            {
                // The far north-east of the forest is behind the farm's cliff.
                if (location == "Forest" && x >= 93 && y <= 22) continue;
                spots.Add(new ArtifactSpot(location, x, y));
            }
            chance *= 0.75;
            if (winter) chance += 0.1;
        }
    }

    private static bool SpotTileFree(StateDocument doc, string location, int x, int y) =>
        !doc.Progress.ArtifactSpots.Contains(new ArtifactSpot(location, x, y)) &&
        (location == "Farm" ? FarmTileFree(null, doc, x, y, [(x, y)]) : !GroundTaken(doc, location, x, y));
}

/// <summary>A swing of the hoe off the farm: its charge and the map tiles it covers.</summary>
public sealed record GroundHoeRequest(Guid RequestId, string? Location, int Power, FarmTileRef[]? Tiles);
