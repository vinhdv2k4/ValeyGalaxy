using DailyEvents;

/// <summary>A weed, stone, twig, grass patch or wild tree that Farm.spawnWeedsAndStones put on the farm.</summary>
public sealed class FarmDebrisState
{
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>"weed", "stone", "twig", "grass" or "tree".</summary>
    public string Kind { get; set; } = "";
    /// <summary>Object index (weeds 674-786, stones 343/450, twigs 294/295) or wild tree type 1-3.</summary>
    public int Index { get; set; }
    /// <summary>Tree.growthStage (0 seed .. 5 mature) or Grass.numberOfWeeds.</summary>
    public int Stage { get; set; }
    public bool Stump { get; set; }
}

/// <summary>
/// GameLocation.HandleGrassGrowth on the farm, day 1 of every month: spawnWeedsAndStones(20,
/// spawnFromOldWeeds: false) and, on spring 1 after the first day, spawnWeedsAndStones(40) and
/// spawnWeedsAndStones(40, weedsOnly) plus 15 grass patches grown by growWeedGrass(40). Nothing
/// spawns in winter. Debris only lands on free diggable farm tiles (FarmDebrisTiles.txt: no water,
/// buildings, NoSpawn, wood floor or map marker tiles) that hold no soil, crop, object, chest, farm
/// building, fruit tree or other debris. Wild trees grow by Tree.dayUpdate (20% a day, not in winter).
/// </summary>
public static partial class GameStateEndpoints
{
    /// <summary>
    /// FarmDebrisTiles.txt: Tiles for spawnWeedsAndStones (NoSpawn absent, not wood), Grass for
    /// spawnWeeds (NoSpawn not Grass/All/True), Spread for growWeedGrass and the new-year grass
    /// (NoSpawn absent), MarkerGrass for the map's own grass (Paths index 22). Build is the map part of
    /// BuildableGameLocation.isBuildable; MapBush, MapTree, MapSmall and MapClump are the Paths markers a
    /// building cannot stand on until they are gone (map rows).
    /// </summary>
    private sealed record FarmTileSets(int Width, int Height, HashSet<(int X, int Y)> Tiles,
        HashSet<(int X, int Y)> Grass, HashSet<(int X, int Y)> Spread, List<(int X, int Y)> MarkerGrass)
    {
        public HashSet<(int X, int Y)> Build { get; } = [];
        public HashSet<(int X, int Y)> MapBush { get; } = [];
        public HashSet<(int X, int Y)> MapTree { get; } = [];
        public HashSet<(int X, int Y)> MapSmall { get; } = [];
        public HashSet<(int X, int Y)> MapClump { get; } = [];

        public void Deconstruct(out int width, out int height, out HashSet<(int X, int Y)> tiles)
        {
            width = Width;
            height = Height;
            tiles = Tiles;
        }
    }

    private static readonly Lazy<FarmTileSets> FarmDebrisTiles = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "FarmDebrisTiles.txt");
        var sets = new FarmTileSets(0, 0, [], [], [], []);
        if (!File.Exists(path)) return sets;
        var lines = File.ReadAllLines(path).Where(line => line.Length > 0 && line[0] != '#').ToArray();
        if (lines.Length < 2) return sets;
        var size = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        sets = sets with { Width = int.Parse(size[0]), Height = int.Parse(size[1]) };
        foreach (string line in lines.Skip(1))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var values = parts.Skip(1).Select(int.Parse).ToArray();
            for (int i = 0; i + 1 < values.Length; i += 2)
            {
                var tile = (values[i], values[i + 1]);
                switch (parts[0])
                {
                    case "stones": sets.Tiles.Add(tile); break;
                    case "grass": sets.Grass.Add(tile); break;
                    case "spread": sets.Spread.Add(tile); break;
                    case "markergrass": sets.MarkerGrass.Add(tile); break;
                    case "build": sets.Build.Add(tile); break;
                    case "mapbush": sets.MapBush.Add(tile); break;
                    case "maptree": sets.MapTree.Add(tile); break;
                    case "mapsmall": sets.MapSmall.Add(tile); break;
                    case "mapclump": sets.MapClump.Add(tile); break;
                }
            }
        }
        return sets;
    });

    /// <summary>GameLocation.getWeedForSeason (with the original's " summer" slip: summer weeds are 674).</summary>
    private static int WeedForSeason(Random random, string season)
    {
        if (season == "spring") return random.NextDouble() < 0.33 ? 784 : random.NextDouble() >= 0.5 ? 675 : 674;
        if (season == "fall") return random.NextDouble() < 0.33 ? 786 : random.NextDouble() >= 0.5 ? 679 : 678;
        return 674;
    }

    /// <summary>A tile of <paramref name="rule"/> (Tiles by default) that nothing stands on.</summary>
    private static bool FarmTileFree(GameDb? db, StateDocument doc, int x, int y, HashSet<(int X, int Y)>? rule = null)
    {
        if (!(rule ?? FarmDebrisTiles.Value.Tiles).Contains((x, y))) return false;
        if (doc.Progress.FarmDebris.Any(debris => debris.X == x && debris.Y == y ||
                debris.Kind == "meteorite" && x - debris.X is 0 or 1 && y - debris.Y is 0 or 1)) return false;
        if (doc.Progress.ArtifactSpots.Contains(new ArtifactSpot("Farm", x, y))) return false;
        var stored = StoredCropTile("Farm", x, y);
        if (doc.Progress.FarmSoil.ContainsKey(FarmTileKey(stored.X, stored.Y))) return false;
        if (db != null) return !FruitTreeTileOccupied(db, doc, "Farm", x, y, null);
        return !doc.Progress.FruitTrees.Any(tree => tree.Location == "Farm" && tree.X == x && tree.Y == y) &&
               !doc.Progress.PlacedObjects.Any(item => item.Location == "Farm" && item.X == x && item.Y == y) &&
               !doc.Chests.Any(chest => chest.Location == "Farm" && chest.TileX == x && chest.TileY + 1 == y) &&
               !InBuiltRanchPlot(doc, x, y - 1);
    }

    /// <summary>
    /// The farm map's own grass (Paths index 22) joins the server's grass once, so growWeedGrass
    /// thickens and spreads it like any Grass: every marker patch that stands today (never cut, or
    /// grown back) becomes a four-blade FarmDebris grass; the client then stops drawing farm grass
    /// from the markers. Nothing is added on a tile that is already taken.
    /// </summary>
    private static void AdoptMarkerGrass(StateDocument doc)
    {
        if (doc.Progress.MarkerGrassAdopted) return;
        doc.Progress.MarkerGrassAdopted = true;
        if (new FarmDate(doc.GameDay).Season == "winter") return; // Grass.seasonUpdate: none survives winter
        foreach (var (x, y) in FarmDebrisTiles.Value.MarkerGrass)
        {
            // Natural resource rows sit one above the map row.
            if (doc.Progress.NaturalResources.TryGetValue($"Farm:{x}:{y - 1}", out var change) &&
                change.Kind == "grass" && doc.GameDay < change.RegrowDay) continue;
            if (!FarmTileFree(null, doc, x, y, [(x, y)])) continue;
            doc.Progress.FarmDebris.Add(new FarmDebrisState { X = x, Y = y, Kind = "grass", Stage = 4 });
        }
    }

    /// <summary>The farm's day-1 debris for the month that starts on <paramref name="day"/>.</summary>
    private static void FarmNewMonthDebris(GameDb db, StateDocument doc, int day)
    {
        var date = new FarmDate(day);
        // Grass.seasonUpdate: farm grass dies when winter starts.
        if (date.Season == "winter") doc.Progress.FarmDebris.RemoveAll(debris => debris.Kind == "grass");
        if (date.Season == "winter" || FarmDebrisTiles.Value.Tiles.Count == 0) return;
        var random = new Random(doc.UserId.GetHashCode() ^ day * 4099);
        bool raining = FarmWeather.IsRain(WeatherForDay(doc.UserId, day));
        SpawnWeedsAndStones(db, doc, random, date.Season, 20, false, raining);
        if (date.Season == "spring" && day > 1)
        {
            SpawnWeedsAndStones(db, doc, random, date.Season, 40, false, raining);
            SpawnWeedsAndStones(db, doc, random, date.Season, 40, true, raining);
            // SpawnRandomGrassOnNewYear: 15 tries for a Grass(1, 4), then growWeedGrass(40).
            var (width, height, _) = FarmDebrisTiles.Value;
            for (int i = 0; i < 15; i++)
            {
                int x = random.Next(width), y = random.Next(height);
                if (FarmTileFree(db, doc, x, y, FarmDebrisTiles.Value.Spread))
                    doc.Progress.FarmDebris.Add(new FarmDebrisState { X = x, Y = y, Kind = "grass", Stage = 4 });
            }
            GrowWeedGrass(db, doc, random, 40);
        }
    }

    /// <summary>GameLocation.spawnWeedsAndStones(numDebris, weedsOnly, spawnFromOldWeeds: false) on the Farm.</summary>
    private static void SpawnWeedsAndStones(GameDb db, StateDocument doc, Random random, string season, int count,
        bool weedsOnly, bool raining)
    {
        if (HasGoldClock(doc)) return; // spawnWeedsAndStones: nothing on a farm with a Gold Clock.
        if (raining) count *= 2;
        count *= 5; // dayOfMonth == 1
        var (width, height, _) = FarmDebrisTiles.Value;
        for (int i = 0; i < count; i++)
        {
            int x = random.Next(width), y = random.Next(height);
            if (!FarmTileFree(db, doc, x, y)) continue;
            int index = -1;
            if (random.NextDouble() < 0.5 && !weedsOnly)
                index = random.NextDouble() >= 0.5 ? (random.NextDouble() < 0.5 ? 343 : 450) : (random.NextDouble() < 0.5 ? 294 : 295);
            else index = WeedForSeason(random, season);
            if (random.NextDouble() < 0.05)
            {
                doc.Progress.FarmDebris.Add(new FarmDebrisState
                {
                    X = x, Y = y, Kind = "tree", Index = random.Next(3) + 1, Stage = random.Next(3)
                });
                continue;
            }
            string kind = index is 343 or 450 ? "stone" : index is 294 or 295 ? "twig" : "weed";
            doc.Progress.FarmDebris.Add(new FarmDebrisState { X = x, Y = y, Kind = kind, Index = index });
        }
    }

    /// <summary>GameLocation.growWeedGrass: grass thickens, and full patches spread to free neighbours.</summary>
    private static void GrowWeedGrass(GameDb db, StateDocument doc, Random random, int iterations)
    {
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            var grass = doc.Progress.FarmDebris.Where(debris => debris.Kind == "grass").ToArray();
            for (int i = grass.Length - 1; i >= 0; i--)
            {
                var patch = grass[i];
                if (random.NextDouble() >= 0.65) continue;
                if (patch.Stage < 4)
                {
                    patch.Stage = Math.Max(0, Math.Min(4, patch.Stage + random.Next(3)));
                    continue;
                }
                foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, 1), (0, -1) })
                    if (FarmTileFree(db, doc, patch.X + dx, patch.Y + dy, FarmDebrisTiles.Value.Spread) && random.NextDouble() < 0.25)
                        doc.Progress.FarmDebris.Add(new FarmDebrisState
                        {
                            X = patch.X + dx, Y = patch.Y + dy, Kind = "grass", Stage = random.Next(1, 3)
                        });
            }
        }
    }

    /// <summary>
    /// Tree.dayUpdate for the farm's wild trees: outside winter 20% a day to the next stage, except a
    /// stage-4 tree with a grown tree (a stump too: it keeps growthStage 5) on one of the eight tiles
    /// around it. Then, in any season, a grown tree or stump on the Farm drops a seed at 15%: a new
    /// stage-0 tree of its type on a free tile up to three tiles away.
    /// </summary>
    private static void FarmDebrisMorning(StateDocument doc, int day)
    {
        bool winter = new FarmDate(day).Season == "winter";
        var random = new Random(doc.UserId.GetHashCode() ^ day * 6151);
        var trees = doc.Progress.FarmDebris.Where(debris => debris.Kind == "tree").ToList();
        foreach (var tree in trees)
        {
            if (!winter && !tree.Stump && tree.Stage < 5 && !(tree.Stage == 4 && GrownTreeNextTo(doc, tree)) &&
                random.NextDouble() < 0.2)
                tree.Stage++;
            if (tree.Stage >= 5 && random.NextDouble() < 0.15)
            {
                int x = random.Next(-3, 4) + tree.X, y = random.Next(-3, 4) + tree.Y;
                if (FarmTileFree(null, doc, x, y, FarmDebrisTiles.Value.Spread))
                    doc.Progress.FarmDebris.Add(new FarmDebrisState { X = x, Y = y, Kind = "tree", Index = tree.Index });
            }
        }
    }

    /// <summary>A grown wild tree or stump whose tile is in the 3x3 square around <paramref name="tree"/>.</summary>
    private static bool GrownTreeNextTo(StateDocument doc, FarmDebrisState tree) =>
        doc.Progress.FarmDebris.Any(other => other != tree && other.Kind == "tree" && other.Stage >= 5 &&
            Math.Abs(other.X - tree.X) <= 1 && Math.Abs(other.Y - tree.Y) <= 1);

    /// <summary>
    /// Clearing farm debris: the kind must match; a mature tree falls to a stump first, anything
    /// else is gone for good. Returns null when there is no debris on that tile.
    /// </summary>
    private static string? ClearFarmDebris(StateDocument doc, NaturalResourceRequest input, out bool handled,
        out int stage)
    {
        handled = false;
        stage = 0;
        if (input.Location != "Farm") return null;
        var debris = doc.Progress.FarmDebris.Find(item => item.X == input.TileX && item.Y == input.TileY);
        if (debris == null) return null;
        handled = true;
        if (debris.Kind != input.Kind) return GameErrors.VegetationChanged;
        if (debris.Kind == "meteorite") return BreakMeteorite(doc, null, debris);
        // A falling tree counts as 5, its stump as -1, a younger tree by its stage (ClearingExperience).
        stage = debris.Kind != "tree" ? 0 : debris.Stump ? -1 : debris.Stage;
        if (debris.Kind == "tree" && debris.Stage >= 5 && !debris.Stump && input.Stump)
            debris.Stump = true;
        else
        {
            // Without the stump flag a grown tree is cut down whole: no fall experience.
            if (stage >= 5) stage = 0;
            doc.Progress.FarmDebris.Remove(debris);
        }
        return null;
    }
}
