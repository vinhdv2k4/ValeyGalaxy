/// <summary>
/// Bee House honey flavour and Lightning Rod (Object.checkForAction, Utility.findCloseFlower,
/// Utility.performLightningUpdate). Every other machine is in Machines.cs.
/// </summary>
public static partial class GameStateEndpoints
{
    private const string BeeHouseId = "big_craftable_10";
    private const string LightningRodId = "big_craftable_9";
    private const string HoneyId = "object_340";
    private const string BatteryPackId = "object_787";

    /// <summary>
    /// checkForAction("Bee House"): the honey takes its flavour, at collection, from the nearest fully
    /// grown flower within 5 tiles (Utility.findCloseFlower); price = 100 + 2 x the flower's price.
    /// </summary>
    private static void FlavourHoney(StateDocument doc, PlacedObject placed, int minute, IItemCatalog catalog, GameDb db)
    {
        if (placed.Output != HoneyId || placed.Location != "Farm" || GameMinute(doc, minute) < placed.ReadyAt) return;
        string? flower = CloseFlower(doc, db, catalog, placed.X, placed.Y - 1, 5);
        if (flower == null) return;
        int index = doc.Progress.PlacedObjects.IndexOf(placed);
        doc.Progress.PlacedObjects[index] = placed with { Output = $"{HoneyId}#{flower}" };
    }

    /// <summary>Utility.findCloseFlower: breadth-first over tiles within a Manhattan range.</summary>
    private static string? CloseFlower(StateDocument doc, GameDb db, IItemCatalog catalog, int startX, int startY, int range)
    {
        var crops = db.FarmCropStates.Where(crop => crop.UserId == doc.UserId).AsEnumerable()
            .Where(crop => !InGreenhouse(crop.TileX, crop.TileY))
            .GroupBy(crop => (crop.TileX, crop.TileY)).ToDictionary(group => group.Key, group => group.First());
        var queue = new Queue<(int X, int Y)>();
        var seen = new HashSet<(int X, int Y)>();
        queue.Enqueue((startX, startY));
        while (queue.Count > 0)
        {
            var tile = queue.Dequeue();
            if (crops.TryGetValue(tile, out var crop) && FlowerInBloom(doc, crop, catalog, out string? flower))
                return flower;
            foreach (var next in new[] { (tile.X - 1, tile.Y), (tile.X + 1, tile.Y), (tile.X, tile.Y + 1), (tile.X, tile.Y - 1) })
                if (!seen.Contains(next) && Math.Abs(next.Item1 - startX) + Math.Abs(next.Item2 - startY) <= range)
                    queue.Enqueue(next);
            seen.Add(tile);
        }
        return null;
    }

    private static bool FlowerInBloom(StateDocument doc, FarmCropState crop, IItemCatalog catalog, out string? flower)
    {
        flower = null;
        if (crop.IsDead || !catalog.TryGet(RecipeIngredients.BaseId(crop.HarvestItemId), out var item)) return false;
        int index = GameObjectData.IndexOf(item);
        if (index < 0 || !GameObjectData.TryGet(index, out var info) || info.Category != -80) return false;
        bool grown = crop.DaysToGrow > 0
            ? crop.GrowthDays >= crop.DaysToGrow
            : crop.ReadyGameDay > 0 && doc.GameDay >= crop.ReadyGameDay;
        if (grown) flower = item.Id;
        return grown;
    }

    /// <summary>
    /// Utility.performLightningUpdate: two tries at a random lightning rod on the Farm; an empty one is
    /// charged and holds a Battery Pack when <paramref name="readyAt"/> comes, and the strike ends there.
    /// </summary>
    private static bool TryChargeLightningRod(StateDocument doc, long readyAt, Random random)
    {
        var placed = doc.Progress.PlacedObjects;
        var rods = Enumerable.Range(0, placed.Count)
            .Where(i => placed[i].ItemId == LightningRodId && placed[i].Location == "Farm").ToList();
        if (rods.Count == 0) return false;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            int index = rods[random.Next(rods.Count)];
            if (placed[index].Output != null) continue;
            placed[index] = placed[index] with { Output = BatteryPackId, OutputCount = 1, ReadyAt = readyAt };
            return true;
        }
        return false;
    }

    /// <summary>The Farm's tilled tiles (HoeDirt terrain features) and the crop on each, if any.</summary>
    private static List<(int X, int Y, FarmCropState? Crop)> LightningHoeDirt(GameDb db, StateDocument doc)
    {
        var crops = db.FarmCropStates.Where(crop => crop.UserId == doc.UserId).AsEnumerable()
            .Where(crop => !InGreenhouse(crop.TileX, crop.TileY))
            .GroupBy(crop => (crop.TileX, crop.TileY)).ToDictionary(group => group.Key, group => group.First());
        var tiles = doc.Progress.FarmSoil.Values.Where(soil => !InGreenhouse(soil.TileX, soil.TileY))
            .Select(soil => (soil.TileX, soil.TileY)).Union(crops.Keys).Distinct()
            .OrderBy(tile => tile.Item1).ThenBy(tile => tile.Item2);
        return tiles.Select(tile => (tile.Item1, tile.Item2, crops.GetValueOrDefault(tile))).ToList();
    }

    /// <summary>HoeDirt.performToolAction(null, 50): lightning kills the crop (Crop.Kill), the soil stays.</summary>
    private static void StrikeHoeDirt(GameDb db, StateDocument doc, (int X, int Y, FarmCropState? Crop) tile)
    {
        if (tile.Crop != null && !tile.Crop.IsDead) tile.Crop.IsDead = true;
    }
}
