/// <summary>
/// Bee House honey flavour, Crystalarium, Lightning Rod and the winter rest of bee houses
/// (Object.performObjectDropInAction / checkForAction / DayUpdate, Utility.findCloseFlower,
/// Utility.performLightningUpdate). The Worm Bin is a plain producer in Artisan.json.
/// </summary>
public static partial class GameStateEndpoints
{
    private const string BeeHouseId = "big_craftable_10";
    private const string CrystalariumId = "big_craftable_21";
    private const string LightningRodId = "big_craftable_9";
    private const string HoneyId = "object_340";
    private const string BatteryPackId = "object_787";

    /// <summary>Object.getMinutesForCrystalarium: minutes per gem, 5000 for anything else.</summary>
    internal static int CrystalariumMinutes(int objectIndex) => objectIndex switch
    {
        60 => 3000, 62 => 2240, 64 => 3000, 66 => 1360, 68 => 1120, 70 => 2400,
        72 => 7200, 80 => 420, 82 => 1300, 84 => 1120, 86 => 800, _ => 5000
    };

    /// <summary>A gem (-2) or mineral (-12) other than the Prismatic Shard (74): what a Crystalarium takes.</summary>
    internal static bool CrystalariumAccepts(int objectIndex) =>
        objectIndex >= 0 && objectIndex != 74 && GameObjectData.TryGet(objectIndex, out var info) &&
        info.Category is -2 or -12;

    private static string? LoadWithMachinesA(StateDocument doc, ObjectActionRequest input, IItemCatalog catalog)
    {
        var placed = FindPlaced(doc, input.ObjectId);
        return placed?.ItemId == CrystalariumId ? LoadCrystalarium(doc, input, placed, catalog) : LoadMachine(doc, input);
    }

    /// <summary>Crystalarium drop-in: a new gem replaces the one being copied while it is not done yet.</summary>
    private static string? LoadCrystalarium(StateDocument doc, ObjectActionRequest input, PlacedObject placed,
        IItemCatalog catalog)
    {
        if (!NearObject(doc, placed.Location, placed.X, placed.Y)) return "Hãy lại gần máy.";
        if (!ValidMinute(input.Minute)) return "Thời gian không hợp lệ.";
        string held = input.ItemId ?? "";
        if (!catalog.TryGet(RecipeIngredients.BaseId(held), out var gem) ||
            !CrystalariumAccepts(GameObjectData.IndexOf(gem)))
            return "Máy chỉ nhân bản đá quý hoặc khoáng sản.";
        long now = GameMinute(doc, input.Minute);
        if (placed.Output != null && now >= placed.ReadyAt) return "Hãy lấy thành phẩm ra trước.";
        if (placed.Output == gem.Id) return "Máy đang nhân bản loại đá này.";
        if (!TakeItems(doc.Inventory, held, 1)) return "Bạn không còn vật phẩm này.";
        int index = doc.Progress.PlacedObjects.IndexOf(placed);
        doc.Progress.PlacedObjects[index] = placed with
        {
            Output = gem.Id, OutputCount = 1, ReadyAt = now + CrystalariumMinutes(GameObjectData.IndexOf(gem))
        };
        return null;
    }

    private static string? CollectWithMachinesA(StateDocument doc, ObjectActionRequest input, IItemCatalog catalog, GameDb db)
    {
        var placed = FindPlaced(doc, input.ObjectId);
        if (placed?.ItemId == BeeHouseId) FlavourHoney(doc, placed, input.Minute, catalog, db);
        string? error = CollectMachine(doc, input, catalog);
        // checkForAction: the Crystalarium keeps a copy of what it made and starts the next one.
        if (error == null && placed?.ItemId == CrystalariumId && placed.Output != null &&
            catalog.TryGet(placed.Output, out var gem))
        {
            int index = doc.Progress.PlacedObjects.FindIndex(item => item.Id == placed.Id);
            if (index >= 0)
                doc.Progress.PlacedObjects[index] = doc.Progress.PlacedObjects[index] with
                {
                    Output = gem.Id, OutputCount = 1,
                    ReadyAt = GameMinute(doc, input.Minute) + CrystalariumMinutes(GameObjectData.IndexOf(gem))
                };
        }
        return error;
    }

    /// <summary>Object.performToolAction: a Crystalarium knocked loose drops the gem it holds.</summary>
    private static string? EjectCrystalariumGem(StateDocument doc, ref PlacedObject placed, IItemCatalog catalog)
    {
        if (placed.ItemId != CrystalariumId || placed.Output == null) return null;
        if (!catalog.TryGet(placed.Output, out var gem) || !CanAdd(doc.Inventory, gem.Id, 1, gem.MaxStack, doc.BagSize))
            return "Túi đồ đã đầy.";
        Add(doc.Inventory, gem.Id, 1, gem.MaxStack, doc.BagSize);
        int index = doc.Progress.PlacedObjects.IndexOf(placed);
        placed = placed with { Output = null, ReadyAt = 0, OutputCount = 1 };
        doc.Progress.PlacedObjects[index] = placed;
        return null;
    }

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
    /// Object.DayUpdate(10): in winter a bee house holds nothing; the first spring morning it starts a
    /// new batch, ready four mornings later.
    /// </summary>
    private static void MachinesAMorning(StateDocument doc, int day)
    {
        if (Season(day) != 3) return;
        int springStart = (day - 1) / 28 * 28 + 28 + 1;
        var placed = doc.Progress.PlacedObjects;
        for (int i = 0; i < placed.Count; i++)
            if (placed[i].ItemId == BeeHouseId)
                placed[i] = placed[i] with { Output = HoneyId, OutputCount = 1, ReadyAt = (long)(springStart + 4) * 1440 + 360 };
    }

    /// <summary>
    /// Utility.performLightningUpdate: two tries at a random lightning rod on the Farm; an empty one is
    /// charged and holds a Battery Pack the next morning, and the strike ends there.
    /// </summary>
    private static bool TryChargeLightningRod(StateDocument doc, int day, Random random)
    {
        var placed = doc.Progress.PlacedObjects;
        var rods = Enumerable.Range(0, placed.Count)
            .Where(i => placed[i].ItemId == LightningRodId && placed[i].Location == "Farm").ToList();
        if (rods.Count == 0) return false;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            int index = rods[random.Next(rods.Count)];
            if (placed[index].Output != null) continue;
            placed[index] = placed[index] with { Output = BatteryPackId, OutputCount = 1, ReadyAt = (long)(day + 1) * 1440 + 360 };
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
