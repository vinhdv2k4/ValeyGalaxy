/// <summary>The farmer's fishing rod: its tier and what is attached to it.</summary>
public sealed class FishingRodState
{
    /// <summary>FishingRod.upgradeLevel: 0 Bamboo Pole, 1 Training Rod, 2 Fiberglass Rod, 3 Iridium Rod.</summary>
    public int UpgradeLevel { get; set; }
    public StackEntry? Bait { get; set; }
    public TackleState? Tackle { get; set; }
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

    private static readonly HashSet<string> Baits = [Bait, MagnetBait, WildBait, MagicBait];
    private static readonly HashSet<string> Tackles =
        [Spinner, DressedSpinner, BarbedHook, LeadBobber, TreasureHunter, TrapBobber, CorkBobber];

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
        var stock = new Dictionary<string, int> { ["object_219"] = 250, ["fishing_rod"] = 500 };
        if (fishingLevel >= 2) stock[Bait] = 5;
        if (fishingLevel >= 6) { stock[Spinner] = 500; stock[TrapBobber] = 500; stock[LeadBobber] = 200; }
        if (fishingLevel >= 7) { stock[TreasureHunter] = 750; stock[CorkBobber] = 750; }
        if (fishingLevel >= 8) { stock[DressedSpinner] = 1000; stock[BarbedHook] = 1000; }
        if (fishingLevel >= 9) stock[MagnetBait] = 1000;
        foreach (var offer in Rods)
            if (fishingLevel >= offer.FishingLevel && rod.UpgradeLevel < offer.Level) stock[offer.Id] = offer.Price;
        return stock;
    }

    /// <summary>Uses one bait and one tackle wear for a hooked fish (FishingRod.doneFishing).</summary>
    public static FishingGearUse UseForOneFish(FishingRodState rod)
    {
        string? bait = rod.Bait?.ItemId, tackle = rod.Tackle?.ItemId;
        if (rod.Bait != null && --rod.Bait.Amount <= 0) rod.Bait = null;
        bool broke = false;
        if (rod.Tackle != null && ++rod.Tackle.Uses >= MaxTackleUses)
        {
            rod.Tackle = null;
            broke = true;
        }
        return new FishingGearUse(bait, tackle, broke);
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
