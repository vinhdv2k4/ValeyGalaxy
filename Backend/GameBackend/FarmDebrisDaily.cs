using DailyEvents;

/// <summary>
/// Farm.DayUpdate's daily debris, after the month-start part in FarmDebris.cs:
/// spawnWeedsAndStones(summer ? 30 : 20) growing from old weeds, stones and twigs (not in winter),
/// spawnWeeds(false) sowing grass patches, and HandleGrassGrowth's growWeedGrass(1) (not in winter).
/// </summary>
public static partial class GameStateEndpoints
{
    /// <summary>The farm's overnight debris for the morning of <paramref name="day"/>.</summary>
    private static void FarmDailyDebris(GameDb db, StateDocument doc, int day, bool newMonth)
    {
        if (FarmDebrisTiles.Value.Tiles.Count == 0) return;
        var date = new FarmDate(day);
        var random = new Random(doc.UserId.GetHashCode() ^ day * 7177);
        bool raining = FarmWeather.IsRain(WeatherForDay(doc.UserId, day));
        if (date.Season != "winter")
            SpawnFromOldWeeds(db, doc, random, date.Season == "summer" ? 30 : 20, raining, date.DayOfSeason == 1, day);
        // Grass.dayUpdate: outside winter each patch under four blades gains 1-3.
        if (date.Season != "winter")
            foreach (var grass in doc.Progress.FarmDebris.Where(debris => debris.Kind == "grass" && debris.Stage < 4))
                grass.Stage = Math.Clamp(grass.Stage + random.Next(1, 4), 0, 4);
        SpawnFarmGrass(db, doc, random, date);
        if (newMonth) FarmNewMonthDebris(db, doc, day);
        if (date.Season != "winter") GrowWeedGrass(db, doc, random, 1);
    }

    /// <summary>
    /// GameLocation.spawnWeedsAndStones(n) with spawnFromOldWeeds: each try picks a random object on
    /// the farm and a neighbouring tile; next to a stone or twig half the time a new stone or twig
    /// appears, next to a weed a weed of the season. The new debris may land on tilled soil (crop and
    /// all), on a floor, or on any placed object except a fence, a chest or a tapper, which it
    /// destroys; a grass patch or a tree on the tile stops the spreading for the night.
    /// </summary>
    private static void SpawnFromOldWeeds(GameDb db, StateDocument doc, Random random, int count, bool raining,
        bool firstOfMonth, int day)
    {
        if (HasGoldClock(doc)) return; // spawnWeedsAndStones: nothing on a farm with a Gold Clock.
        if (raining) count *= 2;
        if (firstOfMonth) count *= 5;
        // The farm's objects: debris, placed objects (floors are terrain features) and chests.
        var sources = doc.Progress.FarmDebris.Where(debris => debris.Kind is "weed" or "stone" or "twig")
            .Select(debris => (X: debris.X, Y: debris.Y, Name: debris.Kind))
            .Concat(doc.Progress.PlacedObjects.Where(item => item.Location == "Farm" && !IsFloor(item.ItemId))
                .Select(item => (X: item.X, Y: item.Y, Name: "object")))
            .Concat(doc.Chests.Where(chest => chest.Location == "Farm").Select(chest => (X: chest.TileX, Y: chest.TileY + 1, Name: "chest")))
            .ToList();
        if (sources.Count == 0) return;
        bool destroyed = false;
        for (int i = 0; i < count; i++)
        {
            int dx, dy;
            do { dx = random.Next(-1, 2); dy = random.Next(-1, 2); } while (dx == 0 && dy == 0);
            var source = sources[random.Next(sources.Count)];
            int x = source.X + dx, y = source.Y + dy;
            if (!FarmDebrisTiles.Value.Tiles.Contains((x, y))) continue;
            // A grass patch or tree (a terrain feature) is neither clear nor replaceable.
            if (doc.Progress.FarmDebris.Any(debris => debris.X == x && debris.Y == y && debris.Kind is "grass" or "tree"))
                continue;
            var placed = doc.Progress.PlacedObjects.Where(item => item.Location == "Farm" && item.X == x && item.Y == y).ToList();
            var stored = StoredCropTile("Farm", x, y);
            bool soil = doc.Progress.FarmSoil.ContainsKey(FarmTileKey(stored.X, stored.Y));
            bool chest = doc.Chests.Any(c => c.Location == "Farm" && c.TileX == x && c.TileY + 1 == y);
            bool fence = placed.Any(item => Artisan.Value.Fences.Any(f => f.Id == item.ItemId));
            bool tapper = placed.Any(item => item.ItemId is "big_craftable_105" or "big_craftable_264");
            var oldDebris = doc.Progress.FarmDebris.Find(debris => debris.X == x && debris.Y == y);
            bool clear = !soil && !chest && placed.Count == 0 && oldDebris == null &&
                         !InBuiltRanchPlot(doc, x, y - 1) && !UnderGiantCrop(doc, stored.X, stored.Y) &&
                         !doc.Progress.FruitTrees.Any(tree => tree.Location == "Farm" && tree.X == x && tree.Y == y);
            bool allowed = clear || (placed.Count > 0 || chest || oldDebris != null) && !tapper || soil;
            if (!allowed) continue;
            int index = -1;
            if (random.NextDouble() < 0.5 && source.Name is "stone" or "twig")
                index = random.NextDouble() >= 0.5 ? (random.NextDouble() < 0.5 ? 343 : 450) : (random.NextDouble() < 0.5 ? 294 : 295);
            else if (source.Name == "weed")
                index = WeedForSeason(random, new FarmDate(day).Season);
            if (index == -1) continue;
            if (chest || fence) continue;
            if (placed.Any(item => !IsFloor(item.ItemId))) destroyed = true;
            doc.Progress.PlacedObjects.RemoveAll(item => item.Location == "Farm" && item.X == x && item.Y == y && !IsFloor(item.ItemId));
            if (oldDebris != null) doc.Progress.FarmDebris.Remove(oldDebris);
            // HoeDirt or Flooring under it is torn up, crop included.
            bool floor = placed.Any(item => IsFloor(item.ItemId));
            if (soil || floor)
            {
                destroyed = true;
                doc.Progress.FarmSoil.Remove(FarmTileKey(stored.X, stored.Y));
                doc.Progress.PlacedObjects.RemoveAll(item => item.Location == "Farm" && item.X == x && item.Y == y);
                foreach (var crop in db.FarmCropStates.Where(c => c.UserId == doc.UserId && c.TileX == stored.X && c.TileY == stored.Y).ToList())
                    db.FarmCropStates.Remove(crop);
            }
            string kind = index is 343 or 450 ? "stone" : index is 294 or 295 ? "twig" : "weed";
            doc.Progress.FarmDebris.Add(new FarmDebrisState { X = x, Y = y, Kind = kind, Index = index });
        }
        // "Farm_WeedsDestruction": told once in the morning (after the first day).
        if (destroyed && day > 2) doc.Progress.WeedsDestroyedDay = day;
    }

    /// <summary>
    /// GameLocation.spawnWeeds(false) on the Farm: 5-11 rounds (x15 on spring 1) of up to three tries;
    /// a try is a grass patch (15%), a would-be weed object (35%, which ends the whole night's
    /// spawning one time in four) or nothing; grass only grows outside winter on a free diggable tile.
    /// </summary>
    private static void SpawnFarmGrass(GameDb db, StateDocument doc, Random random, FarmDate date)
    {
        int rounds = random.Next(5, 12);
        if (date.DayOfSeason == 1 && date.Season == "spring") rounds *= 15;
        var (width, height, _) = FarmDebrisTiles.Value;
        for (int round = 0; round < rounds; round++)
        {
            int tries = 0;
            while (tries < 3)
            {
                int x = random.Next(width), y = random.Next(height);
                bool grass = false, weedObject = false;
                if (random.NextDouble() < 0.15) grass = true;
                else if (random.NextDouble() < 0.35) weedObject = true;
                if (weedObject)
                {
                    if (random.NextDouble() < 0.25) return;
                    continue;
                }
                if (grass && date.Season != "winter" && FarmTileFree(db, doc, x, y, FarmDebrisTiles.Value.Grass))
                    doc.Progress.FarmDebris.Add(new FarmDebrisState { X = x, Y = y, Kind = "grass", Stage = random.Next(1, 3) });
                tries++;
            }
        }
    }
}
