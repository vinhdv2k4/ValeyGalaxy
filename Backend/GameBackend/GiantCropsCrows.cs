using Microsoft.EntityFrameworkCore;

/// <summary>A giant crop on the Farm: a 3x3 clump whose top-left crop tile is (X, Y).</summary>
public sealed record GiantCropState(Guid Id, string HarvestItemId, int X, int Y, float Health = 3f);

/// <summary>Giant crops, the crows of the morning and how many crows each scarecrow scared.</summary>
public sealed class FarmPestState
{
    public List<GiantCropState> GiantCrops { get; set; } = new();
    /// <summary>Object.SpecialVariable of a scarecrow: crows it scared off, by placed object id.</summary>
    public Dictionary<Guid, int> ScarecrowCrows { get; set; } = new();
    /// <summary>The morning the crows last came and the crop tiles they ate.</summary>
    public int CrowDay { get; set; }
    public List<FarmTileRef> CrowTiles { get; set; } = new();
    /// <summary>
    /// Counts of scarecrows picked up, by item id, until one of them is put down again (the
    /// original Object keeps SpecialVariable in the bag). Last picked up, first put down.
    /// </summary>
    public Dictionary<string, List<int>> CarriedScarecrowCrows { get; set; } = new();
    /// <summary>The morning the "RarecrowSociety" letter came (0: not yet), and whether it was read.</summary>
    public int RarecrowLetterDay { get; set; }
    public bool RarecrowLetterRead { get; set; }
}

public sealed record GiantCropChopRequest(Guid RequestId, string? GiantCropId);
public sealed record ScarecrowCount(Guid ObjectId, int Crows);
/// <summary>Snapshot view: giant crops, today's crows (crop tiles) and the scarecrows' counts.</summary>
public sealed record FarmPestStatus(GiantCropState[] GiantCrops, FarmTileRef[] Crows, ScarecrowCount[] Scarecrows,
    bool RarecrowLetter = false);
public sealed record RarecrowLetterRequest(Guid RequestId);

/// <summary>
/// The rules of Crop.newDay's giant crops and Farm.addCrows, kept free of the database so
/// they can be checked directly.
/// </summary>
public static class FarmPestRules
{
    /// <summary>Crop.newDay: OneTimeRandom.GetDouble(...) &lt; 0.01 for each fully grown crop.</summary>
    public const double GiantCropChance = 0.01;
    /// <summary>GiantCrop: health 3, the axe takes upgradeLevel / 2 + 1 per swing.</summary>
    public const float GiantCropHealth = 3f;

    /// <summary>Cauliflower (190), Melon (254) and Pumpkin (276) can grow giant.</summary>
    public static bool IsGiantKind(string harvestItemId) =>
        harvestItemId is "cauliflower" or "object_190" or "object_254" or "object_276";

    /// <summary>GiantCrop.which: 0 cauliflower, 1 melon, 2 pumpkin (the sprite column).</summary>
    public static int Which(string harvestItemId) => harvestItemId switch
    {
        "object_254" => 1,
        "object_276" => 2,
        _ => 0
    };

    /// <summary>
    /// Crop.newDay on the Farm: a crop that is fully grown after tonight's growth rolls the 1%
    /// chance; when the eight crops around it are the same crop, the nine merge into one giant
    /// crop whose top-left tile is (x - 1, y - 1). Returns the giant crops and the merged crops.
    /// </summary>
    public static List<(GiantCropState Giant, List<FarmCropState> Merged)> FormGiantCrops(
        IReadOnlyList<FarmCropState> farmCrops, Func<FarmCropState, bool> grownTonight, Func<int, int, double> roll)
    {
        var result = new List<(GiantCropState, List<FarmCropState>)>();
        var at = new Dictionary<(int, int), FarmCropState>();
        foreach (var crop in farmCrops) at[(crop.TileX, crop.TileY)] = crop;
        var merged = new HashSet<FarmCropState>();
        foreach (var crop in farmCrops)
        {
            if (merged.Contains(crop) || crop.IsDead || !IsGiantKind(crop.HarvestItemId) || !grownTonight(crop) ||
                roll(crop.TileX, crop.TileY) >= GiantCropChance) continue;
            var square = new List<FarmCropState>();
            for (int x = crop.TileX - 1; x <= crop.TileX + 1; x++)
            for (int y = crop.TileY - 1; y <= crop.TileY + 1; y++)
                if (at.TryGetValue((x, y), out var other) && !merged.Contains(other) && !other.IsDead &&
                    other.HarvestItemId == crop.HarvestItemId)
                    square.Add(other);
            if (square.Count != 9) continue;
            foreach (var other in square) merged.Add(other);
            result.Add((new GiantCropState(Guid.NewGuid(), crop.HarvestItemId, crop.TileX - 1, crop.TileY - 1,
                GiantCropHealth), square));
        }
        return result;
    }

    /// <summary>Object.IsScarecrow: the Scarecrow, the eight Rarecrows and the Deluxe Scarecrow.</summary>
    public static bool IsScarecrow(string itemId) =>
        itemId is "big_craftable_8" or "big_craftable_110" or "big_craftable_113" or "big_craftable_126" or
            "big_craftable_136" or "big_craftable_137" or "big_craftable_138" or "big_craftable_139" or
            "big_craftable_140" or "big_craftable_167";

    /// <summary>Object.GetRadiusForScarecrow: 17 for the Deluxe Scarecrow, 9 otherwise.</summary>
    public static int ScarecrowRadius(string itemId) => itemId == "big_craftable_167" ? 17 : 9;

    /// <summary>
    /// Farm.addCrows: Math.Min(4, crops / 16) crows, each coming with a 30% chance. A crow picks
    /// one of the farm's terrain features at random, up to ten times, until it lands on a crop past
    /// its second phase. A scarecrow closer than its radius scares it off (and counts it);
    /// otherwise the crop is eaten. <paramref name="features"/> is the number of terrain features
    /// that are not crops (empty soil, trees, grass); scarecrows are on map rows (crop row + 1).
    /// </summary>
    public static (List<FarmCropState> Eaten, List<Guid> Scared) AddCrows(IReadOnlyList<FarmCropState> farmCrops,
        int otherFeatures, IReadOnlyList<PlacedObject> scarecrows, Func<FarmCropState, bool> pastSecondPhase, Random random)
    {
        var eaten = new List<FarmCropState>();
        var scared = new List<Guid>();
        int crows = Math.Min(4, farmCrops.Count / 16);
        int features = farmCrops.Count + Math.Max(0, otherFeatures);
        for (int i = 0; i < crows; i++)
        {
            if (random.NextDouble() >= 0.3) continue;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                int pick = random.Next(features);
                if (pick >= farmCrops.Count) continue;
                var crop = farmCrops[pick];
                if (eaten.Contains(crop) || !pastSecondPhase(crop)) continue;
                var guard = scarecrows.FirstOrDefault(placed =>
                {
                    double dx = placed.X - crop.TileX, dy = placed.Y - 1 - crop.TileY;
                    return Math.Sqrt(dx * dx + dy * dy) < ScarecrowRadius(placed.ItemId);
                });
                if (guard != null) scared.Add(guard.Id);
                else eaten.Add(crop);
                break;
            }
        }
        return (eaten, scared);
    }

    /// <summary>
    /// Crop.currentPhase &gt; 1: the crop has passed its first two phases (phaseDays[0] + [1]),
    /// scaled when Speed-Gro shortened it. A regrowing crop that was harvested is fully grown.
    /// </summary>
    public static bool PastSecondPhase(FarmCropState crop, int growthDays, int[]? phases)
    {
        if (crop.HasHarvested) return true;
        if (phases == null || phases.Length < 2) phases = [1, 1, 1, 1];
        int total = phases.Sum();
        int threshold = phases[0] + phases[1];
        if (crop.DaysToGrow > 0 && crop.DaysToGrow < total)
            threshold = Math.Max(1, (int)Math.Round(threshold * crop.DaysToGrow / (double)total));
        return growthDays >= threshold;
    }

    /// <summary>GiantCrop.performToolAction in multiplayer: Random(x * 1000 + y).Next(15, 22) crops.</summary>
    public static int GiantCropDrop(GiantCropState giant) => new Random(giant.X * 1000 + giant.Y).Next(15, 22);
}

public static partial class GameStateEndpoints
{
    // Crops.json is stripped: the 1.5 phases of the four starter crops (the rest are in DailyEvents).
    private static readonly Dictionary<string, int[]> StarterCropPhases = new()
    {
        ["parsnip"] = [1, 1, 1, 1], ["potato"] = [1, 1, 1, 2, 1], ["green_bean"] = [1, 1, 1, 3, 4],
        ["cauliflower"] = [1, 2, 4, 4, 1]
    };

    private static int[]? CropPhases(string harvestItemId) =>
        StarterCropPhases.TryGetValue(harvestItemId, out var phases) ? phases
            : EventCalendar.Value.Crops.FirstOrDefault(crop => crop.harvest == harvestItemId)?.phases;

    private static FarmPestState Pests(StateDocument doc) => doc.Progress.FarmPests ??= new();

    private static FarmPestStatus FarmPestSnapshot(StateDocument doc)
    {
        var pests = Pests(doc);
        return new FarmPestStatus(pests.GiantCrops.ToArray(),
            pests.CrowDay == doc.GameDay ? pests.CrowTiles.ToArray() : [],
            pests.ScarecrowCrows.Select(pair => new ScarecrowCount(pair.Key, pair.Value)).ToArray(),
            pests.RarecrowLetterDay > 0 && !pests.RarecrowLetterRead && doc.GameDay >= pests.RarecrowLetterDay);
    }

    /// <summary>A tile (crop coordinates) under a giant crop.</summary>
    private static bool UnderGiantCrop(StateDocument doc, int x, int y) =>
        Pests(doc).GiantCrops.Any(giant => x >= giant.X && x < giant.X + 3 && y >= giant.Y && y < giant.Y + 3);

    /// <summary>
    /// The Farm's night, run before the crops grow: Crop.newDay's giant crops (for the crops that
    /// will be fully grown after tonight's watering), then Farm.DayUpdate's addCrows on the crops
    /// as they will stand in the morning, and Farmer's "RarecrowSociety" letter.
    /// </summary>
    private static void GiantCropCrowMorning(StateDocument doc, GameDb db, int endedDay, int newDay)
    {
        var pests = Pests(doc);
        bool rainToday = DailyEvents.FarmWeather.IsRain(WeatherForDay(doc.UserId, endedDay));
        string newSeason = new DailyEvents.FarmDate(newDay).Season;
        var crops = db.FarmCropStates.Where(c => c.UserId == doc.UserId).ToList()
            .Where(c => !InGreenhouse(c.TileX, c.TileY)).OrderBy(c => c.TileY).ThenBy(c => c.TileX).ToList();
        bool Withers(FarmCropState crop) => !GrowsIn(crop.HarvestItemId, newSeason);
        bool Watered(FarmCropState crop) => crop.IsWatered || rainToday;
        int GrowthAfterTonight(FarmCropState crop) => !crop.IsDead && !Withers(crop) && Watered(crop) &&
            crop.DaysToGrow > 0 && !crop.HasHarvested && crop.GrowthDays < crop.DaysToGrow
                ? crop.GrowthDays + 1 : crop.GrowthDays;

        int seed = unchecked(doc.UserId.GetHashCode() * 397 ^ newDay);
        var formed = FarmPestRules.FormGiantCrops(crops,
            crop => !Withers(crop) && Watered(crop) && !crop.HasHarvested && crop.DaysToGrow > 0 &&
                    GrowthAfterTonight(crop) >= crop.DaysToGrow,
            (x, y) => new Random(unchecked(seed + x * 7919 + y * 104729)).NextDouble());
        foreach (var (giant, merged) in formed)
        {
            pests.GiantCrops.Add(giant);
            foreach (var crop in merged)
            {
                crops.Remove(crop);
                db.FarmCropStates.Remove(crop);
            }
        }

        int otherFeatures = doc.Progress.FarmSoil.Values.Count(soil => !InGreenhouse(soil.TileX, soil.TileY) &&
                                !crops.Any(crop => crop.TileX == soil.TileX && crop.TileY == soil.TileY)) +
                            doc.Progress.NaturalResources.Keys.Count(key => key.StartsWith("Farm:", StringComparison.Ordinal)) +
                            // Fruit trees are terrain features too: a crow landing on one simply tries again.
                            doc.Progress.FruitTrees.Count(tree => tree.Location == "Farm");
        var scarecrows = doc.Progress.PlacedObjects
            .Where(placed => placed.Location == "Farm" && FarmPestRules.IsScarecrow(placed.ItemId)).ToList();
        var (eaten, scared) = FarmPestRules.AddCrows(crops, otherFeatures, scarecrows,
            crop => FarmPestRules.PastSecondPhase(crop, GrowthAfterTonight(crop), CropPhases(crop.HarvestItemId)),
            new Random(unchecked(seed * 31 + 17)));
        foreach (Guid id in scared) pests.ScarecrowCrows[id] = pests.ScarecrowCrows.GetValueOrDefault(id) + 1;
        // HoeDirt.destroyCrop: the crop is gone, the tilled soil stays.
        foreach (var crop in eaten) db.FarmCropStates.Remove(crop);
        pests.CrowDay = newDay;
        pests.CrowTiles = eaten.Select(crop => new FarmTileRef(crop.TileX, crop.TileY)).ToList();
        foreach (Guid id in pests.ScarecrowCrows.Keys.ToArray())
            if (doc.Progress.PlacedObjects.All(placed => placed.Id != id)) pests.ScarecrowCrows.Remove(id);
        // Counts carried in the bag stay only for scarecrows still owned (sold or trashed ones are gone).
        foreach (var (itemId, counts) in pests.CarriedScarecrowCrows.ToArray())
        {
            int owned = doc.Inventory.Where(stack => stack.ItemId == itemId).Sum(stack => stack.Amount) +
                        doc.Chests.Sum(chest => chest.Slots.Where(stack => stack.ItemId == itemId).Sum(stack => stack.Amount));
            if (counts.Count > owned) counts.RemoveRange(0, counts.Count - owned);
            if (counts.Count == 0) pests.CarriedScarecrowCrows.Remove(itemId);
        }
        RarecrowSociety(doc, newDay);
    }

    private static readonly string[] Rarecrows =
        ["big_craftable_136", "big_craftable_137", "big_craftable_138", "big_craftable_139", "big_craftable_140",
         "big_craftable_126", "big_craftable_110", "big_craftable_113"];

    private const string DeluxeScarecrowRecipe = "Deluxe Scarecrow";

    /// <summary>
    /// Farmer.dayupdate: with all eight Rarecrows somewhere (bag, chests or placed), a 90.5% chance
    /// each morning that the "RarecrowSociety" letter comes; reading it teaches the Deluxe Scarecrow.
    /// </summary>
    private static void RarecrowSociety(StateDocument doc, int day)
    {
        var pests = Pests(doc);
        if (pests.RarecrowLetterDay > 0 || doc.Progress.LearnedShopRecipes.Contains(DeluxeScarecrowRecipe)) return;
        bool Exists(string id) => doc.Inventory.Any(stack => stack.ItemId == id) ||
                                  doc.Chests.Any(chest => chest.Slots.Any(stack => stack.ItemId == id)) ||
                                  doc.Progress.PlacedObjects.Any(placed => placed.ItemId == id);
        if (!Rarecrows.All(Exists)) return;
        if (new Random(unchecked(doc.UserId.GetHashCode() + day)).NextDouble() < 0.905)
            pests.RarecrowLetterDay = day;
    }

    /// <summary>The letter's "%item craftingRecipe Deluxe_Scarecrow %%": read, the recipe is learned.</summary>
    private static string? ReadRarecrowLetter(StateDocument doc)
    {
        var pests = Pests(doc);
        if (pests.RarecrowLetterDay <= 0 || pests.RarecrowLetterRead || doc.GameDay < pests.RarecrowLetterDay)
            return "Không có thư.";
        pests.RarecrowLetterRead = true;
        doc.Progress.LearnedShopRecipes.Add(DeluxeScarecrowRecipe);
        return null;
    }

    /// <summary>PlacedObjects.PickUpObject: the scarecrow's count goes into the bag with it.</summary>
    private static void CarryScarecrowCount(StateDocument doc, PlacedObject placed)
    {
        var pests = Pests(doc);
        if (!FarmPestRules.IsScarecrow(placed.ItemId) || !pests.ScarecrowCrows.Remove(placed.Id, out int crows) || crows <= 0)
            return;
        if (!pests.CarriedScarecrowCrows.TryGetValue(placed.ItemId, out var counts))
            pests.CarriedScarecrowCrows[placed.ItemId] = counts = new();
        counts.Add(crows);
    }

    /// <summary>PlacedObjects.PlaceObject: a scarecrow put down takes the last count picked up.</summary>
    private static void PlaceScarecrowCount(StateDocument doc, PlacedObject placed)
    {
        var pests = Pests(doc);
        if (!FarmPestRules.IsScarecrow(placed.ItemId) ||
            !pests.CarriedScarecrowCrows.TryGetValue(placed.ItemId, out var counts) || counts.Count == 0) return;
        pests.ScarecrowCrows[placed.Id] = counts[^1];
        counts.RemoveAt(counts.Count - 1);
        if (counts.Count == 0) pests.CarriedScarecrowCrows.Remove(placed.ItemId);
    }

    /// <summary>
    /// Utility.getDwarfShopStock (1.5): elixirs, bombs, Miner's Treat, Rarecrow #6 and the Stone
    /// Cairn. The Weathered Floor recipe (500g) is left out: recipes sell only at Robin's here.
    /// </summary>
    private static Dictionary<string, int> DwarfShopStock(IItemCatalog catalog)
    {
        var stock = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["object_773"] = 2000, ["object_772"] = 3000, ["object_286"] = 300, ["object_287"] = 600,
            ["object_288"] = 1000, ["object_243"] = 1000, ["big_craftable_138"] = 2500, ["big_craftable_32"] = 200
        };
        foreach (string id in stock.Keys.ToArray())
            if (!catalog.TryGet(id, out _)) stock.Remove(id);
        return stock;
    }

    private static void MapGiantCrops(WebApplication app)
    {
        app.MapPost("/api/game/farm/giant-crop/chop", async (HttpRequest request, GiantCropChopRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => ChopGiantCrop(doc, input, catalog)));
        app.MapPost("/api/game/farm/rarecrow-letter/read", async (HttpRequest request, RarecrowLetterRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, ReadRarecrowLetter));
    }

    /// <summary>
    /// GiantCrop.performToolAction: only an axe, health -= upgradeLevel / 2 + 1; at zero the clump
    /// breaks into 15-21 of its crop: what the bag cannot take falls on the ground (Debris), at the
    /// clump's middle tile (map row = crop row + 1), picked up like a fruit tree's drops.
    /// </summary>
    private static string? ChopGiantCrop(StateDocument doc, GiantCropChopRequest input, IItemCatalog catalog)
    {
        var pests = Pests(doc);
        var giant = Guid.TryParse(input.GiantCropId, out Guid id) ? pests.GiantCrops.FirstOrDefault(g => g.Id == id) : null;
        if (giant == null) return "Không tìm thấy cây khổng lồ.";
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Farm", giant.X + 1, giant.Y + 1, 3.5f))
            return "Hãy lại gần cây khổng lồ.";
        int tier = ToolTier(doc, "axe", "Axe");
        if (tier < 0) return "Cần một cây rìu.";
        float health = giant.Health - (tier / 2 + 1);
        int index = pests.GiantCrops.IndexOf(giant);
        if (health > 0f)
        {
            pests.GiantCrops[index] = giant with { Health = health };
            return null;
        }
        pests.GiantCrops.RemoveAt(index);
        GiveOrDrop(doc, catalog, "Farm", giant.X + 1, giant.Y + 2, giant.HarvestItemId, FarmPestRules.GiantCropDrop(giant));
        return null;
    }
}
