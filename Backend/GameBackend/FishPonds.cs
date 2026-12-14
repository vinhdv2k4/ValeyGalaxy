using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// What lives in one Fish Pond (Buildings/FishPond.cs), keyed by the pond building's id in
/// <see cref="PlayerProgress.FishPonds"/>. Null fish is fishType -1 (never stocked, or emptied).
/// </summary>
public sealed class FishPondState
{
    /// <summary>FishPond.fishType as a bag item id ("fish_142", "object_393"); kept when the last fish is fished out.</summary>
    public string? Fish { get; set; }
    /// <summary>Building.currentOccupants.</summary>
    public int Population { get; set; }
    /// <summary>Building.maxOccupants (FishPond.UpdateMaximumOccupancy).</summary>
    public int MaxOccupants { get; set; }
    public int LastUnlockedGate { get; set; }
    public int DaysSinceSpawn { get; set; }
    public bool HasSpawnedFish { get; set; }
    /// <summary>FishPond.output: the item waiting in the bucket.</summary>
    public string? Output { get; set; }
    public int OutputAmount { get; set; }
    /// <summary>FishPond.neededItem / neededItemCount: the population-gate request.</summary>
    public string? NeededItem { get; set; }
    public int NeededCount { get; set; } = -1;
    public bool HasCompletedRequest { get; set; }
    public int SeedOffset { get; set; }
    /// <summary>FishPond.nettingStyle 0-3 (3 = no netting).</summary>
    public int NettingStyle { get; set; }
    /// <summary>FishPond.sign: a Wood/Stone/Dark Sign set on the pond, showing the fish and their number.</summary>
    public string? Sign { get; set; }
    /// <summary>FishPond.overrideWaterColor (r, g, b); null is Color.White, the plain pond water.</summary>
    public int[]? WaterColor { get; set; }
}

/// <summary>A pond as the client sees it.</summary>
public sealed record FishPondStatus(Guid Id, string? Fish, int Population, int MaxOccupants, int LastUnlockedGate,
    int DaysSinceSpawn, int SpawnTime, bool HasSpawnedFish, string? Output, int OutputAmount, string? NeededItem,
    int NeededCount, bool HasCompletedRequest, bool HasUnresolvedNeeds, int SeedOffset, int NettingStyle,
    string? Sign, int[]? WaterColor);

public sealed record FishPondRequest(Guid RequestId, string? BuildingId, int Slot = -1, string? ItemId = null);

/// <summary>Hooking a pond fish: the attempt reeled in with /api/game/fish/catch, or an item pulled out at once.</summary>
public sealed record FishPondCatchResponse(GameSnapshot Snapshot, Guid AttemptId, string FishItemId, int Size,
    bool Pulled, bool Treasure);

/// <summary>One FishPondReward of Data/FishPondData (ItemID as a bag item, MinQuantity, MaxQuantity, Chance, RequiredPopulation).</summary>
internal sealed record FishPondReward(string Item, int Min, int Max, double Chance, int RequiredPopulation);

/// <summary>
/// One entry of Data/FishPondData: the first entry whose RequiredTags the fish has is its data
/// (FishPond.GetFishPondData). Tags are written here as the object indices they stand for.
/// </summary>
internal sealed record FishPondDataEntry(string Tags, Func<int, bool> Matches, int SpawnTime,
    Dictionary<int, (int Index, int Min, int Max)[]> Gates, Func<string, FishPondReward[]> Produce);

/// <summary>
/// The Fish Pond's data. Data/FishPondData.json is stripped in this repository (every entry is "{}"), so the
/// list below rebuilds the 1.5 file in its own shape. Confidence, by part:
/// - CERTAIN (FishPond.cs): the rules that read the data (first matching entry, SpawnTime -1 = price rule
///   at most 30g 1 day / 80g 2 / 120g 3 / 250g 4 / else 5, gate requests "id min max" picked at random,
///   produce checked in order with the first passing entry given, daily chance Lerp(15%, 95%, population / 10),
///   Roe as a ColoredObject worth 30g + half the fish), the legal fish (category -4 or Coral/Sea Urchin,
///   never fish_legendary) and the water colours.
/// - CONFIDENT: every 1.5 entry has SpawnTime -1; population gates at 4, 6, 8 and 10 (capacity 3, 5, 7, 9,
///   then 10: the quests at 3, 5, 7 and 9 fish); Squid and Midnight Squid give Squid Ink instead of roe;
///   Coral and Sea Urchin ponds give more of themselves; Sturgeon roe is ordinary roe (Caviar comes from
///   the Preserves Jar); algae and seaweed are not pond fish.
/// - RECONSTRUCTED from memory, not checked against the file: the item lists of each gate and their counts,
///   the extra-roe chances in a fuller pond, and the rare extras of the special fish (Lava Eel, Ice Pip,
///   Stonefish, Void Salmon, Slimejack, Blobfish/Spook Fish, Super Cucumber, the island fish).
/// </summary>
internal static class FishPondRules
{
    internal const string Kind = "FishPond";
    internal const int MaximumOccupancy = 10;
    /// <summary>FishPond.HARVEST_BASE_EXP / HARVEST_OUTPUT_EXP_MULTIPLIER / QUEST_BASE_EXP / QUEST_SPAWNRATE_EXP_MULTIPIER.</summary>
    internal const int HarvestBaseExp = 10, QuestBaseExp = 20;
    internal const float HarvestOutputExpMultiplier = 0.04f, QuestSpawnRateExpMultiplier = 5f;
    internal const string Roe = "object_812", SquidInk = "object_814", Coral = "object_393", SeaUrchin = "object_397";

    /// <summary>Context tag fish_legendary (Data/ObjectContextTags), 1.5's five legends and their sons.</summary>
    private static readonly HashSet<int> Legendary = [159, 160, 163, 682, 775, 898, 899, 900, 901, 902];
    /// <summary>Seaweed, Green Algae and White Algae are caught like fish but are not pond fish.</summary>
    private static readonly HashSet<int> Algae = [152, 153, 157];
    /// <summary>fish_ocean (the Beach, the island's sea and the submarine).</summary>
    private static readonly HashSet<int> Ocean =
        [128, 129, 130, 131, 146, 147, 148, 149, 150, 151, 154, 155, 267, 701, 705, 708, 798, 799, 800, 836, 837];
    /// <summary>fish_crab_pot (Data/Fish "trap").</summary>
    internal static readonly HashSet<int> CrabPot = [372, 715, 716, 717, 718, 719, 720, 721, 722, 723];
    /// <summary>The mines (Ghostfish, Stonefish, Ice Pip, Lava Eel), the desert and the witch's swamp.</summary>
    private static readonly HashSet<int> Underground = [156, 158, 161, 162, 164, 165, 795, 796];

    // ── Population gates (gate positions CONFIDENT; item lists RECONSTRUCTED) ────────────────
    private static readonly Dictionary<int, (int Index, int Min, int Max)[]> FreshGates = new()
    {
        [4] = [(92, 10, 20), (330, 5, 10), (771, 10, 20), (684, 5, 10), (378, 5, 10)],
        [6] = [(334, 2, 4), (380, 5, 10), (382, 5, 10), (80, 2, 4), (86, 2, 3), (153, 5, 10)],
        [8] = [(335, 2, 3), (338, 2, 4), (70, 1, 2), (157, 5, 10), (390, 30, 50)],
        [10] = [(336, 1, 2), (72, 1, 1), (709, 5, 10)],
    };
    private static readonly Dictionary<int, (int Index, int Min, int Max)[]> OceanGates = new()
    {
        [4] = [(152, 5, 10), (393, 1, 3), (397, 1, 2), (372, 2, 3), (92, 10, 20)],
        [6] = [(334, 2, 4), (382, 5, 10), (62, 1, 2), (392, 1, 1), (80, 2, 4)],
        [8] = [(335, 2, 3), (338, 2, 4), (60, 1, 1), (719, 3, 5)],
        [10] = [(336, 1, 2), (72, 1, 1), (797, 1, 1)],
    };
    private static readonly Dictionary<int, (int Index, int Min, int Max)[]> MineGates = new()
    {
        [4] = [(382, 5, 10), (684, 10, 20), (378, 5, 10), (766, 10, 20)],
        [6] = [(334, 2, 4), (82, 1, 2), (84, 1, 2), (86, 2, 3), (767, 5, 10)],
        [8] = [(335, 2, 3), (386, 2, 5), (768, 2, 4), (769, 2, 4)],
        [10] = [(336, 1, 2), (72, 1, 1), (337, 1, 1)],
    };
    private static readonly Dictionary<int, (int Index, int Min, int Max)[]> CrabPotGates = new()
    {
        [4] = [(685, 10, 20), (152, 3, 5), (153, 3, 5), (771, 10, 20)],
        [6] = [(378, 5, 10), (334, 2, 4), (382, 5, 10)],
        [8] = [(335, 2, 3), (338, 2, 4), (685, 30, 50)],
        [10] = [(336, 1, 2), (72, 1, 1)],
    };

    // ── Produced items (which item each fish gives CONFIDENT; tiers and extras RECONSTRUCTED) ─
    private static FishPondReward[] Tiers(string item) =>
        [new(item, 3, 3, 0.1, 10), new(item, 2, 2, 0.15, 7), new(item, 1, 1, 1.0, 0)];
    private static FishPondReward[] RoeTiers(string fish) => Tiers(Roe + "#" + fish);
    private static FishPondReward[] RoeWithExtra(string fish, int extra, int population, double chance) =>
        [new("object_" + extra, 1, 1, chance, population), .. RoeTiers(fish)];

    /// <summary>Data/FishPondData in file order: specific fish first, then the habitat defaults.</summary>
    internal static readonly FishPondDataEntry[] Data =
    [
        new("item_coral", i => i == 393, -1, OceanGates, _ => [new(Coral, 1, 1, 1.0, 0)]),
        new("item_sea_urchin", i => i == 397, -1, OceanGates, _ => [new(SeaUrchin, 1, 1, 1.0, 0)]),
        new("item_squid, item_midnight_squid", i => i is 151 or 798, -1, OceanGates, _ => Tiers(SquidInk)),
        new("item_sturgeon", i => i == 698, -1, FreshGates, RoeTiers),
        new("item_lava_eel", i => i == 162, -1, MineGates, fish => RoeWithExtra(fish, 82, 9, 0.1)),
        new("item_ice_pip", i => i == 161, -1, MineGates, fish => RoeWithExtra(fish, 84, 9, 0.1)),
        new("item_stonefish", i => i == 158, -1, MineGates, fish => RoeWithExtra(fish, 86, 9, 0.1)),
        new("item_void_salmon", i => i == 795, -1, MineGates, fish => RoeWithExtra(fish, 769, 5, 0.15)),
        new("item_slimejack", i => i == 796, -1, MineGates, fish => RoeWithExtra(fish, 766, 5, 0.25)),
        new("item_blobfish, item_spook_fish", i => i is 800 or 799, -1, OceanGates, fish => RoeWithExtra(fish, 797, 10, 0.02)),
        new("item_super_cucumber", i => i == 155, -1, OceanGates, fish => RoeWithExtra(fish, 337, 10, 0.05)),
        new("item_lionfish, item_stingray, item_blue_discus", i => i is 837 or 836 or 838, -1, OceanGates,
            fish => RoeWithExtra(fish, 848, 9, 0.1)),
        new("fish_crab_pot", CrabPot.Contains, -1, CrabPotGates, RoeTiers),
        new("fish_ocean", Ocean.Contains, -1, OceanGates, RoeTiers),
        new("fish_mines, fish_desert, fish_swamp", Underground.Contains, -1, MineGates, RoeTiers),
        new("category_fish (freshwater)", _ => true, -1, FreshGates, RoeTiers),
    ];

    /// <summary>FishPond.GetFishPondData: the first entry whose tags the fish has.</summary>
    internal static FishPondDataEntry DataFor(string fish)
    {
        int index = IndexOf(fish);
        return Array.Find(Data, entry => entry.Matches(index))!;
    }

    internal static int IndexOf(string? itemId)
    {
        string id = RecipeIngredients.BaseId(itemId ?? "");
        string digits = id.StartsWith("fish_", StringComparison.Ordinal) ? id[5..]
            : id.StartsWith("object_", StringComparison.Ordinal) ? id[7..] : "";
        return int.TryParse(digits, out int index) ? index : -1;
    }

    /// <summary>Object.Category -4 (a catalog fish) or the Coral and Sea Urchin doAction names.</summary>
    internal static bool IsPondCandidate(string? itemId)
    {
        string id = RecipeIngredients.BaseId(itemId ?? "");
        return id.StartsWith("fish_", StringComparison.Ordinal) || id is Coral or SeaUrchin;
    }

    /// <summary>FishPond.isLegalFishForPonds.</summary>
    internal static bool IsLegal(string? itemId)
    {
        int index = IndexOf(itemId);
        return IsPondCandidate(itemId) && index > 0 && !Legendary.Contains(index) && !Algae.Contains(index);
    }

    internal static bool IsLegendary(string? itemId) => Legendary.Contains(IndexOf(itemId));

    /// <summary>The pond's fish as stored: the plain item without its quality.</summary>
    internal static string PondFish(string itemId) => RecipeIngredients.BaseId(itemId);

    /// <summary>GetFishPondData with SpawnTime -1: days between new fish from the fish's price.</summary>
    internal static int SpawnTime(int price) => price > 30 ? price > 80 ? price > 120 ? price > 250 ? 5 : 4 : 3 : 2 : 1;

    internal static Dictionary<int, (int Index, int Min, int Max)[]> Gates(string fish) => DataFor(fish).Gates;

    internal static FishPondReward[] Produce(string fish) => DataFor(fish).Produce(fish);

    /// <summary>FishPond.doFishSpecificWaterColoring.</summary>
    internal static int[]? WaterColor(FishPondState pond) => IndexOf(pond.Fish) switch
    {
        162 when pond.LastUnlockedGate >= 2 => [250, 30, 30],
        796 when pond.Population > 2 => [60, 255, 60],
        795 when pond.Population > 2 => [120, 20, 110],
        155 when pond.Population > 2 => [150, 100, 200],
        _ => null
    };

    /// <summary>FishPond.UpdateMaximumOccupancy.</summary>
    internal static void UpdateMaximumOccupancy(FishPondState pond)
    {
        if (pond.Fish == null) return;
        var gates = Gates(pond.Fish);
        for (int i = 1; i <= MaximumOccupancy; i++)
        {
            if (i <= pond.LastUnlockedGate) pond.MaxOccupants = i;
            else if (gates.ContainsKey(i)) break;
            else pond.MaxOccupants = i;
        }
    }

    internal static bool HasUnresolvedNeeds(FishPondState pond) =>
        pond.NeededItem != null && !pond.HasCompletedRequest && NextGate(pond) != null;

    /// <summary>The population gate a full pond is waiting on, or null.</summary>
    internal static int? NextGate(FishPondState pond)
    {
        if (pond.Fish == null || pond.Population < pond.MaxOccupants) return null;
        int gate = pond.MaxOccupants + 1;
        if (gate <= pond.LastUnlockedGate || !Gates(pond.Fish).ContainsKey(gate)) return null;
        return gate;
    }

    /// <summary>A bag item answers a request for an object index (seaweed is "fish_152" when fished).</summary>
    internal static bool Matches(string? bagItem, string? wanted) =>
        bagItem != null && wanted != null && (RecipeIngredients.BaseId(bagItem) == wanted ||
            IndexOf(bagItem) == IndexOf(wanted) && IndexOf(wanted) > 0 &&
            !bagItem.Contains('#') && !wanted.Contains('#'));
}

public static partial class GameStateEndpoints
{
    private const string FishPondKind = FishPondRules.Kind;
    /// <summary>Wood, Stone and Dark Sign (big craftables 37-39): FishPond.performActiveObjectDropInAction.</summary>
    private static readonly HashSet<string> PondSigns = new(StringComparer.Ordinal)
        { "big_craftable_37", "big_craftable_38", "big_craftable_39" };
    private static readonly TimeSpan PondFishingCooldown = TimeSpan.FromSeconds(3);

    private static void MapFishPonds(WebApplication app)
    {
        app.MapPost("/api/game/fishpond/add", async (HttpRequest request, FishPondRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => AddFishToPond(doc, input, catalog)));
        app.MapPost("/api/game/fishpond/collect", async (HttpRequest request, FishPondRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => CollectPondOutput(doc, input, catalog)));
        app.MapPost("/api/game/fishpond/give", async (HttpRequest request, FishPondRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => GivePondItem(doc, input, catalog)));
        app.MapPost("/api/game/fishpond/sign", async (HttpRequest request, FishPondRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => SetPondSign(doc, input, catalog)));
        app.MapPost("/api/game/fishpond/unsign", async (HttpRequest request, FishPondRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => RemovePondSign(doc, input, catalog)));
        app.MapPost("/api/game/fishpond/netting", async (HttpRequest request, FishPondRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ChangePondNetting(doc, input)));
        app.MapPost("/api/game/fishpond/empty", async (HttpRequest request, FishPondRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => EmptyPond(doc, input)));
        app.MapPost("/api/game/fishpond/fish", FishInPond);
        app.MapPost("/api/game/fishpond/willy", async (HttpRequest request, FishPondRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => HearWillyCrabLine(doc, catalog)));
    }

    private static Dictionary<Guid, FishPondState> Ponds(StateDocument doc) => doc.Progress.FishPonds ??= new();

    private static FishPondState PondOf(StateDocument doc, RanchBuilding building)
    {
        var ponds = Ponds(doc);
        if (!ponds.TryGetValue(building.Id, out var pond))
            // FishPond.performActionOnConstruction: the netting style depends on where the pond stands.
            ponds[building.Id] = pond = new FishPondState { NettingStyle = (building.X / 3 + building.Y / 3) % 3 };
        return pond;
    }

    private static (RanchBuilding? Building, FishPondState? Pond, string? Error) FindPond(StateDocument doc, string? buildingId)
    {
        var building = FinishedBuilding(doc, buildingId, FishPondKind);
        if (building == null) return (null, null, "Không tìm thấy ao cá.");
        // Building.doAction: the farmer stands at the pond (5x5) to use it.
        if (!WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, "Farm", building.X + 2.5f, 0.5f - (building.Y + 2), 4.5f))
            return (null, null, "Hãy đến gần ao cá.");
        return (building, PondOf(doc, building), null);
    }

    private static int PondPrice(string? fish, IItemCatalog catalog) =>
        fish != null && catalog.TryGet(fish, out var item) ? item.SellPrice : 0;

    private static int PondSpawnTime(string? fish, IItemCatalog catalog) => FishPondRules.SpawnTime(PondPrice(fish, catalog));

    private static StackEntry? HeldStack(StateDocument doc, FishPondRequest input)
    {
        var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
        return stack == null || stack.Amount < 1 || stack.ItemId != input.ItemId ? null : stack;
    }

    private static void TakeOne(StateDocument doc, StackEntry stack)
    {
        stack.Amount--;
        if (stack.Amount == 0) doc.Inventory.Remove(stack);
    }

    private static string ItemLabel(string? itemId, IItemCatalog catalog) =>
        itemId != null && catalog.TryGet(itemId, out var item) ? item.Name : itemId ?? "";

    /// <summary>FishPond.doAction with a fish (Category -4), Coral or Sea Urchin in hand: addFishToPond.</summary>
    private static string? AddFishToPond(StateDocument doc, FishPondRequest input, IItemCatalog catalog)
    {
        var (_, pond, error) = FindPond(doc, input.BuildingId);
        if (error != null) return error;
        var held = HeldStack(doc, input);
        if (held == null) return "Vật phẩm không còn trong túi.";
        string fish = FishPondRules.PondFish(held.ItemId);
        if (!FishPondRules.IsPondCandidate(fish)) return "Chỉ thả được cá vào ao.";
        string name = ItemLabel(fish, catalog);
        if (pond!.Fish != null)
        {
            // Strings\Buildings:CantPutInPonds / WrongFishType(Coral) / PondFull
            if (!FishPondRules.IsLegal(pond.Fish)) return $"Không thể thả {name} vào ao.";
            if (fish != pond.Fish)
                return fish is FishPondRules.Coral or FishPondRules.SeaUrchin
                    ? $"{name} không sống chung được với {ItemLabel(pond.Fish, catalog)}."
                    : $"{name} sẽ không hợp với {ItemLabel(pond.Fish, catalog)} trong ao này.";
            if (pond.Population >= pond.MaxOccupants) return "Ao đã đầy.";
        }
        else if (!FishPondRules.IsLegal(fish)) return $"Không thể thả {name} vào ao.";
        TakeOne(doc, held);
        if (pond.Population == 0)
        {
            pond.Fish = fish;
            FishPondRules.UpdateMaximumOccupancy(pond);
        }
        pond.Population++;
        return null;
    }

    /// <summary>FishPond.doAction: the bucket's item goes into the bag with fishing experience.</summary>
    private static string? CollectPondOutput(StateDocument doc, FishPondRequest input, IItemCatalog catalog)
    {
        var (_, pond, error) = FindPond(doc, input.BuildingId);
        if (error != null) return error;
        if (pond!.Output == null) return "Ao chưa có gì để lấy.";
        if (!catalog.TryGet(pond.Output, out var item)) { pond.Output = null; return "Vật phẩm trong ao không hợp lệ."; }
        int amount = Math.Max(1, pond.OutputAmount);
        // Strings\StringsFromCSFiles:Crop.cs.588
        if (!CanAdd(doc.Inventory, item.Id, amount, item.MaxStack, doc.BagSize)) return "Túi đồ đã đầy.";
        Add(doc.Inventory, item.Id, amount, item.MaxStack, doc.BagSize);
        GainExperience(doc, FishingSkill,
            (int)(item.SellPrice * FishPondRules.HarvestOutputExpMultiplier) + FishPondRules.HarvestBaseExp);
        pond.Output = null;
        pond.OutputAmount = 0;
        return null;
    }

    /// <summary>
    /// FishPond.doAction with the requested item in hand: one goes in per press; the last one resolves
    /// the request (ResolveNeeds): the next population gate opens and fishing experience is paid.
    /// </summary>
    private static string? GivePondItem(StateDocument doc, FishPondRequest input, IItemCatalog catalog)
    {
        var (_, pond, error) = FindPond(doc, input.BuildingId);
        if (error != null) return error;
        if (!FishPondRules.HasUnresolvedNeeds(pond!)) return "Đàn cá không cần gì lúc này.";
        var held = HeldStack(doc, input);
        if (held == null) return "Vật phẩm không còn trong túi.";
        if (!FishPondRules.Matches(held.ItemId, pond!.NeededItem)) return "Đàn cá không cần thứ này.";
        TakeOne(doc, held);
        pond.NeededCount--;
        if (pond.NeededCount > 0) return null;
        pond.NeededCount = -1;
        // ResolveNeeds
        pond.SeedOffset = RandomNumberGenerator.GetInt32(1000);
        pond.HasCompletedRequest = true;
        pond.LastUnlockedGate = pond.MaxOccupants + 1;
        FishPondRules.UpdateMaximumOccupancy(pond);
        pond.DaysSinceSpawn = 0;
        GainExperience(doc, FishingSkill, (int)(PondSpawnTime(pond.Fish, catalog) * FishPondRules.QuestSpawnRateExpMultiplier) +
            FishPondRules.QuestBaseExp);
        return null;
    }

    /// <summary>FishPond.performActiveObjectDropInAction: a sign in hand goes on the pond; the old one comes back.</summary>
    private static string? SetPondSign(StateDocument doc, FishPondRequest input, IItemCatalog catalog)
    {
        var (_, pond, error) = FindPond(doc, input.BuildingId);
        if (error != null) return error;
        var held = HeldStack(doc, input);
        if (held == null) return "Vật phẩm không còn trong túi.";
        string sign = RecipeIngredients.BaseId(held.ItemId);
        if (!PondSigns.Contains(sign)) return "Chỉ gắn được bảng hiệu lên ao.";
        if (pond!.Sign == sign) return "Ao đã có bảng hiệu này.";
        string? old = pond.Sign;
        TakeOne(doc, held);
        pond.Sign = sign;
        if (old != null && catalog.TryGet(old, out var oldItem))
        {
            if (!CanAdd(doc.Inventory, old, 1, oldItem.MaxStack, doc.BagSize)) return "Túi đồ đã đầy.";
            Add(doc.Inventory, old, 1, oldItem.MaxStack, doc.BagSize);
        }
        return null;
    }

    /// <summary>FishPond.performToolAction: an axe or pickaxe knocks the sign off.</summary>
    private static string? RemovePondSign(StateDocument doc, FishPondRequest input, IItemCatalog catalog)
    {
        var (_, pond, error) = FindPond(doc, input.BuildingId);
        if (error != null) return error;
        if (pond!.Sign == null) return "Ao không có bảng hiệu.";
        if (!catalog.TryGet(pond.Sign, out var item) || !CanAdd(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize))
            return "Túi đồ đã đầy.";
        Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
        pond.Sign = null;
        return null;
    }

    /// <summary>PondQueryMenu: the netting button cycles the four styles (the last is none).</summary>
    private static string? ChangePondNetting(StateDocument doc, FishPondRequest input)
    {
        var (_, pond, error) = FindPond(doc, input.BuildingId);
        if (error != null) return error;
        pond!.NettingStyle = (pond.NettingStyle + 1) % 4;
        return null;
    }

    /// <summary>PondQueryMenu "empty pond" (FishPond.ClearPond): every fish is let go; the pond starts over.</summary>
    private static string? EmptyPond(StateDocument doc, FishPondRequest input)
    {
        var (_, pond, error) = FindPond(doc, input.BuildingId);
        if (error != null) return error;
        ClearPond(pond!);
        return null;
    }

    private static void ClearPond(FishPondState pond)
    {
        pond.HasSpawnedFish = false;
        pond.Population = 0;
        pond.DaysSinceSpawn = 0;
        pond.NeededItem = null;
        pond.NeededCount = -1;
        pond.LastUnlockedGate = 0;
        pond.HasCompletedRequest = false;
        pond.Fish = null;
        pond.SeedOffset = RandomNumberGenerator.GetInt32(1000);
        pond.WaterColor = null;
    }

    /// <summary>
    /// FishingRod with the bobber in a pond (Farm.getFish -> FishPond.CatchFish): the fish bites after a
    /// second and leaves the pond when hooked. Fish go through the bobber bar; what has no minigame (crab-pot
    /// creatures, Coral, Sea Urchins, or trash from an empty pond) is pulled out at once. Bait and tackle are
    /// not used up (doneFishing(who, !fromFishPond)) and the catch is not counted in the collection.
    /// </summary>
    private static async Task<IResult> FishInPond(HttpRequest request, FishPondRequest input, GameDb db,
        IItemCatalog catalog, FishingTreasureService treasures)
    {
        var userId = await AuthTokens.ResolveUserId(request, db);
        if (userId == null) return Results.Unauthorized();
        if (input.RequestId == Guid.Empty) return Results.BadRequest(new ApiError("Thiếu mã yêu cầu."));
        await using var transaction = await db.BeginGameTransactionAsync();
        var state = await Load(db, userId.Value);
        var doc = Decode(state);
        if (!doc.Inventory.Any(s => s.ItemId == "fishing_rod" && s.Amount > 0))
            return Results.BadRequest(new ApiError("Cần có cần câu."));
        var (building, pond, error) = FindPond(doc, input.BuildingId);
        if (error != null) return Results.BadRequest(new ApiError(error));
        var now = DateTime.UtcNow;
        var latest = await db.FishingAttempts.AsNoTracking()
            .Where(a => a.UserId == userId).OrderByDescending(a => a.StartedUtc).FirstOrDefaultAsync();
        if (latest != null && latest.StartedUtc > now - PondFishingCooldown)
            return Results.BadRequest(new ApiError("Hãy đợi một chút rồi câu tiếp."));

        string caught;
        if (pond!.Population > 0 && pond.Fish != null)
        {
            pond.Population--;
            caught = pond.Fish;
        }
        else caught = ObjectItemIds.ForIndex(RandomNumberGenerator.GetInt32(167, 173)); // trash
        if (!catalog.TryGet(caught, out var item)) return Results.Json(new ApiError("Không rõ loại cá trong ao."), statusCode: StatusCodes.Status500InternalServerError);
        // Crab-pot creatures ("trap" in Data/Fish), Coral, Sea Urchins and trash have no bobber bar.
        bool pulled = !caught.StartsWith("fish_", StringComparison.Ordinal) || FishPondRules.CrabPot.Contains(FishPondRules.IndexOf(caught));
        var attempt = new FishingAttempt { Id = Guid.NewGuid(), UserId = userId.Value, FishItemId = caught,
            Size = RandomNumberGenerator.GetInt32(5, 51), StartedUtc = now };
        bool treasure = false;
        if (pulled)
        {
            if (!CanAdd(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize))
                return Results.BadRequest(new ApiError("Túi đồ đã đầy."));
            Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
            attempt.ClaimedUtc = now;
        }
        else
        {
            doc.Progress.FishPondAttempt = attempt.Id;
            var rod = doc.Progress.FishingRod;
            treasure = treasures.RollsTreasure(doc.Progress, DailyLuck.For(userId.Value, doc.GameDay), rod.Bait?.ItemId, rod.Tackle?.ItemId);
            if (treasure) db.FishingTreasures.Add(new FishingTreasure { AttemptId = attempt.Id, UserId = userId.Value });
        }
        db.FishingAttempts.Add(attempt);
        if (!await Persist(db, state, doc)) return Results.Conflict(new ApiError(GameErrors.StateChanged));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Results.Ok(new FishPondCatchResponse(Snapshot(doc, state.Version, catalog), attempt.Id, caught,
            attempt.Size, pulled, treasure));
    }


    /// <summary>Fish hooked in a pond are not counted (Farmer.caughtFish with from_fish_pond).</summary>
    private static bool CaughtInPond(StateDocument doc, Guid attemptId) => doc.Progress.FishPondAttempt == attemptId;

    /// <summary>FishPond.dayUpdate for every finished pond.</summary>
    private static void FishPondMorning(StateDocument doc, IItemCatalog catalog, int day)
    {
        var ponds = doc.Progress.FishPonds;
        if (ponds == null || ponds.Count == 0) return;
        foreach (var (id, pond) in ponds.ToArray())
        {
            var building = doc.Progress.RanchHomes.FirstOrDefault(home => home.Id == id && home.Kind == FishPondKind);
            if (building == null) { ponds.Remove(id); continue; }
            if (building.LevelOn(day) < 1) continue;
            PondDayUpdate(doc, building, pond, catalog, day);
        }
    }

    private static int PondSeed(StateDocument doc, int day, RanchBuilding building) =>
        unchecked(day + doc.UserId.GetHashCode() / 2 + building.X * 1000 + building.Y * 2000);

    private static void PondDayUpdate(StateDocument doc, RanchBuilding building, FishPondState pond, IItemCatalog catalog,
        int day, Random? random = null)
    {
        pond.HasSpawnedFish = false;
        if (pond.HasCompletedRequest)
        {
            pond.NeededItem = null;
            pond.NeededCount = -1;
            pond.HasCompletedRequest = false;
        }
        if (pond.Population <= 0 || pond.Fish == null) return;
        random ??= new Random(PondSeed(doc, day, building));
        if (random.NextDouble() < Lerp(0.15, 0.95, pond.Population / 10.0))
        {
            // GetFishProduce: the first listed item the pond is big and lucky enough for (none overwrites the bucket).
            pond.Output = null;
            pond.OutputAmount = 0;
            foreach (var reward in FishPondRules.Produce(pond.Fish))
            {
                if (pond.Population < reward.RequiredPopulation || random.NextDouble() > reward.Chance) continue;
                pond.Output = reward.Item;
                pond.OutputAmount = random.Next(reward.Min, reward.Max + 1);
                break;
            }
        }
        int spawnTime = PondSpawnTime(pond.Fish, catalog);
        pond.DaysSinceSpawn = Math.Min(pond.DaysSinceSpawn + 1, spawnTime);
        if (pond.DaysSinceSpawn >= spawnTime)
        {
            int? gate = FishPondRules.NextGate(pond);
            if (gate != null)
            {
                if (pond.NeededItem == null)
                {
                    // _GetNeededItemData: one of the gate's requests, seeded by the day and the pond's tile.
                    var needs = new Random(PondSeed(doc, day, building));
                    var options = FishPondRules.Gates(pond.Fish)[gate.Value];
                    var (index, min, max) = options[needs.Next(options.Length)];
                    pond.NeededItem = catalog.TryGet("fish_" + index, out _) ? "fish_" + index : ObjectItemIds.ForIndex(index);
                    pond.NeededCount = needs.Next(min, max + 1);
                }
            }
            else if (pond.Population < pond.MaxOccupants)
            {
                // SpawnFish
                pond.HasSpawnedFish = true;
                pond.DaysSinceSpawn = 0;
                pond.Population = Math.Min(pond.Population + 1, pond.MaxOccupants);
            }
        }
        // A full Crab pond: mail flag "FullCrabPond" and Willy's dialogue event for 14 days.
        if (pond.Population == FishPondRules.MaximumOccupancy && FishPondRules.IndexOf(pond.Fish) == 717 &&
            doc.Progress.FullCrabPondDay == null)
            doc.Progress.FullCrabPondDay = day;
        pond.WaterColor = FishPondRules.WaterColor(pond);
    }

    /// <summary>activeDialogueEvents["FullCrabPond"] = 14: Willy's line waits for two weeks.</summary>
    private static bool FullCrabPondPending(StateDocument doc) =>
        doc.Progress.FullCrabPondDay is int day && !doc.Progress.FullCrabPondHeard && doc.GameDay < day + 14;

    /// <summary>Willy's FullCrabPond dialogue ends with [797]: he hands over a Pearl.</summary>
    private static string? HearWillyCrabLine(StateDocument doc, IItemCatalog catalog)
    {
        if (!FullCrabPondPending(doc)) return "Willy không có gì để nói về ao cua.";
        if (!catalog.TryGetObject(797, out var pearl)) return "Không tìm thấy ngọc trai.";
        if (!CanAdd(doc.Inventory, pearl.Id, 1, pearl.MaxStack, doc.BagSize)) return "Túi đồ đã đầy.";
        Add(doc.Inventory, pearl.Id, 1, pearl.MaxStack, doc.BagSize);
        doc.Progress.FullCrabPondHeard = true;
        return null;
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    /// <summary>
    /// BluePrint materials (Farmer.hasItemInInventory(index, count)): an object index of any quality, so
    /// "fish_152" (fished) and "object_152" (the submarine) are both Seaweed.
    /// </summary>
    private static string MaterialKey(string itemId)
    {
        string id = RecipeIngredients.BaseId(itemId);
        if (id.Contains('#')) return id;
        int index = FishPondRules.IndexOf(id);
        return index > 0 ? "#" + index : id;
    }

    private static bool SameMaterial(string bagItem, string material) => MaterialKey(bagItem) == MaterialKey(material);

    private static void TakeMaterial(List<StackEntry> inventory, string material, int amount)
    {
        foreach (var stack in inventory.Where(stack => SameMaterial(stack.ItemId, material)).ToArray())
        {
            int taken = Math.Min(amount, stack.Amount);
            stack.Amount -= taken;
            amount -= taken;
            if (stack.Amount == 0) inventory.Remove(stack);
            if (amount == 0) break;
        }
    }

    private static FishPondStatus[] FishPondStatuses(StateDocument doc, IItemCatalog catalog)
    {
        var ponds = doc.Progress.FishPonds;
        return doc.Progress.RanchHomes.Where(home => home.Kind == FishPondKind)
            .Select(home =>
            {
                // A pond nobody has used yet: empty, with the netting it got on construction.
                var pond = ponds?.GetValueOrDefault(home.Id) ??
                    new FishPondState { NettingStyle = (home.X / 3 + home.Y / 3) % 3 };
                return new FishPondStatus(home.Id, pond.Fish, pond.Population, pond.MaxOccupants, pond.LastUnlockedGate,
                    pond.DaysSinceSpawn, pond.Fish == null ? 0 : PondSpawnTime(pond.Fish, catalog), pond.HasSpawnedFish,
                    pond.Output, pond.OutputAmount, pond.NeededItem, pond.NeededCount, pond.HasCompletedRequest,
                    FishPondRules.HasUnresolvedNeeds(pond), pond.SeedOffset, pond.NettingStyle, pond.Sign, pond.WaterColor);
            }).ToArray();
    }

    // ── Admin "Nông trại" tab ────────────────────────────────────────

    /// <summary>A finished pond whose top-left is two tiles left of and five above the farmer, optionally stocked.</summary>
    private static string? AdminFishPond(StateDocument doc, GameDb db, IItemCatalog catalog, int x, int y, string? fish, int count)
    {
        int left = x - 2, top = y - 5;
        string? site = RanchSiteError(doc, db, FishPondKind, left, top, Guid.Empty);
        if (site != null) return site;
        var building = new RanchBuilding(Guid.NewGuid(), FishPondKind, left, top, 0, 1, doc.GameDay);
        doc.Progress.RanchHomes.Add(building);
        ClearGrassUnder(doc, FishPondKind, left, top);
        var pond = PondOf(doc, building);
        if (string.IsNullOrEmpty(fish)) return null;
        if (!FishPondRules.IsLegal(fish) || !catalog.TryGet(fish, out _)) return "Loại cá này không thả được vào ao.";
        pond.Fish = FishPondRules.PondFish(fish);
        FishPondRules.UpdateMaximumOccupancy(pond);
        pond.Population = Math.Clamp(count, 1, pond.MaxOccupants);
        pond.WaterColor = FishPondRules.WaterColor(pond);
        return null;
    }

    /// <summary>Runs FishPond.dayUpdate <paramref name="days"/> times on every pond (a new seed each day).</summary>
    private static string? AdminFishPondDays(StateDocument doc, IItemCatalog catalog, int days)
    {
        var ponds = doc.Progress.FishPonds;
        if (ponds == null || ponds.Count == 0) return "Chưa có ao cá nào.";
        days = Math.Clamp(days, 1, 60);
        for (int i = 0; i < days; i++)
            foreach (var (id, pond) in ponds)
            {
                var building = doc.Progress.RanchHomes.FirstOrDefault(home => home.Id == id && home.Kind == FishPondKind);
                if (building == null || building.LevelOn(doc.GameDay) < 1) continue;
                PondDayUpdate(doc, building, pond, catalog, doc.GameDay, new Random(Environment.TickCount + i * 7919));
            }
        return null;
    }

    /// <summary>Every pond waiting on a request gets it answered, as if the farmer brought the items.</summary>
    private static string? AdminFishPondRequest(StateDocument doc, IItemCatalog catalog)
    {
        var ponds = doc.Progress.FishPonds;
        bool any = false;
        foreach (var pond in ponds?.Values ?? Enumerable.Empty<FishPondState>())
        {
            if (!FishPondRules.HasUnresolvedNeeds(pond)) continue;
            any = true;
            pond.NeededCount = -1;
            pond.HasCompletedRequest = true;
            pond.LastUnlockedGate = pond.MaxOccupants + 1;
            FishPondRules.UpdateMaximumOccupancy(pond);
            pond.DaysSinceSpawn = 0;
            GainExperience(doc, FishingSkill, (int)(PondSpawnTime(pond.Fish, catalog) * FishPondRules.QuestSpawnRateExpMultiplier) +
                FishPondRules.QuestBaseExp);
        }
        return any ? null : "Không có ao nào đang yêu cầu vật phẩm.";
    }
}
