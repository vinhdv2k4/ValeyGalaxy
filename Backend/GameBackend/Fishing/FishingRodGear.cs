/// <summary>The farmer's fishing rod: its tier and what is attached to it.</summary>
public sealed class FishingRodState
{
    /// <summary>FishingRod.upgradeLevel: 0 Bamboo Pole, 1 Training Rod, 2 Fiberglass Rod, 3 Iridium Rod.</summary>
    public int UpgradeLevel { get; set; }
    public StackEntry? Bait { get; set; }
    public TackleState? Tackle { get; set; }

    /// <summary>The wear (Object.uses) of tackle taken off again: a stack in the bag has no place for it.</summary>
    public Dictionary<string, List<int>> TakenOffWear { get; set; } = new();

    /// <summary>Puts one tackle on; when a worn one of its kind is about, it is taken to be the most worn.</summary>
    public void PutOnTackle(string itemId)
    {
        int uses = 0;
        if (TakenOffWear.TryGetValue(itemId, out var worn) && worn.Count > 0)
        {
            uses = worn.Max();
            worn.Remove(uses);
        }
        Tackle = new TackleState { ItemId = itemId, Uses = uses };
    }

    /// <summary>Takes the tackle off, keeping its wear in mind; null when there is none.</summary>
    public StackEntry? TakeOffTackle()
    {
        if (Tackle == null) return null;
        var stack = new StackEntry { Slot = -1, ItemId = Tackle.ItemId, Amount = 1 };
        if (Tackle.Uses > 0)
        {
            if (!TakenOffWear.TryGetValue(Tackle.ItemId, out var worn)) TakenOffWear[Tackle.ItemId] = worn = new();
            worn.Add(Tackle.Uses);
        }
        Tackle = null;
        return stack;
    }

    /// <summary>Wear goes with its tackle: no more of it is kept than there are pieces left.</summary>
    public void ForgetWear(Func<string, int> owned)
    {
        foreach (var (itemId, worn) in TakenOffWear.ToList())
        {
            int count = owned(itemId);
            if (worn.Count > count) worn.RemoveRange(count, worn.Count - count);
            if (worn.Count == 0) TakenOffWear.Remove(itemId);
        }
    }
}

/// <summary>An attached tackle and how many fish it has been used on.</summary>
public sealed class TackleState
{
    public string ItemId { get; set; } = "";
    public int Uses { get; set; }
}

/// <summary>What one hooked fish used up, as reported to the client.</summary>
public sealed record FishingGearUse(string? Bait, string? Tackle, bool TackleBroke);

/// <summary>
/// The rules of rods, bait and tackle (FishingRod.attachments, Utility.getFishShopStock): the
/// Fiberglass Rod holds bait, the Iridium Rod bait and tackle; one bait is used per hooked fish
/// and a tackle wears out after 20.
/// </summary>
public static class FishingGear
{
    public const int Bamboo = 0, Training = 1, Fiberglass = 2, Iridium = 3;
    public const int MaxTackleUses = 20;

    public const string Bait = "object_685", MagnetBait = "object_703", WildBait = "object_774";
    public const string Spinner = "object_686", DressedSpinner = "object_687", BarbedHook = "object_691",
        LeadBobber = "object_692", TreasureHunter = "object_693", TrapBobber = "object_694", CorkBobber = "object_695";

    /// <summary>Magic Bait (908): any fish of the map in any season, time or weather (GameLocation.getFish).</summary>
    public const string MagicBait = "object_908";

    /// <summary>Curiosity Lure (856, getFish) and Quality Bobber (877, BobberBar: one quality step better).</summary>
    public const string CuriosityLure = "object_856", QualityBobber = "object_877";

    private static readonly HashSet<string> Baits = [Bait, MagnetBait, WildBait, MagicBait];
    private static readonly HashSet<string> Tackles =
        [Spinner, DressedSpinner, BarbedHook, LeadBobber, TreasureHunter, TrapBobber, CorkBobber, CuriosityLure, QualityBobber];

    public static bool IsBait(string itemId) => Baits.Contains(itemId);
    public static bool IsTackle(string itemId) => Tackles.Contains(itemId);
    public static bool HoldsBait(FishingRodState rod) => rod.UpgradeLevel >= Fiberglass;
    public static bool HoldsTackle(FishingRodState rod) => rod.UpgradeLevel >= Iridium;

    /// <summary>Rods Willy sells as upgrades of the farmer's rod: id, upgrade level, price, fishing level.</summary>
    public static readonly (string Id, int Level, int Price, int FishingLevel)[] Rods =
    [
        // FishingRod(1) at 25g: no attachments, a bigger bar below fishing 5, no quality, smallest size.
        ("rod_training", Training, 25, 0),
        ("rod_fiberglass", Fiberglass, 1800, 2),
        ("rod_iridium", Iridium, 7500, 6)
    ];

    /// <summary>Utility.getFishShopStock (crab pots are not in the game yet).</summary>
    public static Dictionary<string, int> ShopStock(FishingRodState rod, int fishingLevel)
    {
        var stock = new Dictionary<string, int> { ["object_219"] = 250 };
        if (fishingLevel >= 2) stock[Bait] = 5;
        if (fishingLevel >= 6) { stock[Spinner] = 500; stock[TrapBobber] = 500; stock[LeadBobber] = 200; }
        if (fishingLevel >= 7) { stock[TreasureHunter] = 750; stock[CorkBobber] = 750; }
        if (fishingLevel >= 8) { stock[BarbedHook] = 1000; stock[DressedSpinner] = 1000; }
        if (fishingLevel >= 9) stock[MagnetBait] = 1000;
        stock["fishing_rod"] = 500;
        foreach (var offer in Rods)
            if (fishingLevel >= offer.FishingLevel && rod.UpgradeLevel < offer.Level) stock[offer.Id] = offer.Price;
        return stock;
    }

    /// <summary>
    /// FishingRod.doDoneFishing(consumeBaitAndTackle): every hooked catch uses one bait; the tackle wears by one
    /// only when the catch was not junk (lastCatchWasJunk: trash, algae, furniture... pulled up at once).
    /// </summary>
    public static FishingGearUse UseForOneFish(FishingRodState rod, bool junk = false)
    {
        string? bait = rod.Bait?.ItemId, tackle = rod.Tackle?.ItemId;
        if (rod.Bait != null && --rod.Bait.Amount <= 0) rod.Bait = null;
        bool broke = false;
        if (!junk && rod.Tackle != null && ++rod.Tackle.Uses >= MaxTackleUses)
        {
            rod.Tackle = null;
            broke = true;
        }
        return new FishingGearUse(bait, tackle, broke);
    }

    /// <summary>
    /// FishingRod.startMinigameEndFunction and BobberBar's constructor: the fish's size and quality before the
    /// minigame. <paramref name="clearWaterDistance"/> is without the splash-spot bonus.
    /// </summary>
    public static (int Size, int Quality) RollSizeAndQuality(int minSize, int maxSize, int clearWaterDistance,
        int fishingLevel, string? tackle, bool trainingRod, IRandomSource random)
    {
        float distance = 1f * (clearWaterDistance / 5f);
        int low = 1 + fishingLevel / 2;
        float roll = distance * (random.Next(low, Math.Max(6, low)) / 5f);
        float fraction = Math.Max(0f, Math.Min(1f, roll * (float)(1.0 + random.Next(-10, 11) / 100.0)));
        int size = (int)(minSize + (double)(maxSize - minSize) * fraction) + 1;
        int quality = fraction < 0.33 ? 0 : fraction < 0.66 ? 1 : 2;
        if (tackle == QualityBobber && ++quality > 2) quality = 4;
        // BobberBar: the Training Rod's fish is always normal quality. (Its size line sets the constructor's
        // parameter, not the field, so the size stays as rolled.)
        if (trainingRod) quality = 0;
        return (size, quality);
    }

    /// <summary>FishingRod.doPullFishFromWater: a perfect catch lifts silver to gold and gold to iridium.</summary>
    public static int QualityAfterCatch(int quality, bool perfect) =>
        perfect && quality >= 2 ? 4 : perfect && quality >= 1 ? 2 : quality;

    /// <summary>
    /// FishingRod.doPullFishFromWater: max(1, (quality + 1) * 3 + difficulty / 3), +120% with the treasure,
    /// then +140% when perfect, x5 for a legendary. The quality is the minigame's (before the perfect lift).
    /// </summary>
    public static int CatchExperience(int quality, int difficulty, bool treasureCaught, bool perfect, bool legendary)
    {
        int experience = Math.Max(1, (quality + 1) * 3 + difficulty / 3);
        if (treasureCaught) experience += (int)(experience * 1.20000004768372);
        if (perfect) experience += (int)(experience * 1.39999997615814);
        if (legendary) experience *= 5;
        return experience;
    }
}

/// <summary>Farmer.DailyLuck: a per-farmer, per-day roll in [-0.1, 0.1], the same every time it is asked.</summary>
public static class DailyLuck
{
    public static double For(Guid userId, int day)
    {
        Span<byte> input = stackalloc byte[20];
        userId.TryWriteBytes(input);
        BitConverter.TryWriteBytes(input[16..], day);
        Span<byte> hash = stackalloc byte[32];
        System.Security.Cryptography.SHA256.HashData(input, hash);
        int roll = (int)(BitConverter.ToUInt32(hash) % 201) - 100; // r.Next(-100, 101)
        return Math.Min(0.1, roll / 1000.0);
    }
}
