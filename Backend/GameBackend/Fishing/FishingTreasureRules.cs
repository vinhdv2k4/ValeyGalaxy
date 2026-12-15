/// <summary>What a fishing treasure chest holds, in the game's own terms.</summary>
public enum TreasureLootKind { Object, Weapon, Boots }

/// <summary>One stack from a fishing treasure chest, before it is matched to a catalog item.</summary>
public sealed record TreasureLoot(TreasureLootKind Kind, int Index, int Amount);

/// <summary>What decides whether a hooked fish brings a treasure chest.</summary>
/// <param name="Bait">Attached bait item id (Magnet Bait doubles the base chance).</param>
/// <param name="Tackle">Attached tackle item id (the Treasure Hunter adds a third).</param>
public sealed record TreasureChanceContext(int FishSpeciesCaught, IReadOnlySet<int> Professions,
    double DailyLuck = 0, string? Bait = null, string? Tackle = null);

/// <summary>What decides the contents of a treasure chest.</summary>
/// <param name="ClearWaterDistance">FishingRod.clearWaterDistance: open water between bobber and shore (0-5).</param>
/// <param name="Season">0 spring ... 3 winter.</param>
/// <param name="SpecialItemsFound">Weapons the farmer already fished up (Neptune's Glaive, Broken Trident).</param>
/// <param name="KnowsWildBait">The Wild Bait crafting recipe is known.</param>
/// <param name="HasFoundArtifacts">Farmer.archaeologyFound is not empty.</param>
/// <param name="CanFindLostBook">Fewer than 21 lost books found, and the lost book letter has arrived.</param>
/// <param name="CaughtDouble">The fish came up two at a time (Wild Bait).</param>
public sealed record TreasureLootContext(int ClearWaterDistance, int FishingLevel, int Season, bool AtBeach,
    IReadOnlySet<int> SpecialItemsFound, double DailyLuck = 0, bool KnowsWildBait = false,
    bool HasFoundArtifacts = false, bool CanFindLostBook = false, bool CaughtDouble = false);

/// <summary>The rules of fishing treasure chests.</summary>
public interface IFishingTreasureRules
{
    /// <summary>The chance (0-1) that a chest appears in the fishing minigame.</summary>
    double TreasureChance(TreasureChanceContext context);

    /// <summary>The contents of a chest the farmer reeled in.</summary>
    IReadOnlyList<TreasureLoot> RollLoot(TreasureLootContext context, IRandomSource random);
}

/// <summary>
/// FishingRod.baseChanceForTreasure and FishingRod.openTreasureMenuEndFunction. Luck buffs and
/// Qi's special orders, which the game does not have, count as absent.
/// </summary>
public sealed class StardewFishingTreasureRules : IFishingTreasureRules
{
    public const double BaseChance = 0.15;
    private const int PirateProfession = 9;
    private const int NeptunesGlaive = 14, BrokenTrident = 51;
    private const int MaxPasses = 12;

    public double TreasureChance(TreasureChanceContext context)
    {
        // Chests only start appearing once two kinds of fish have been caught.
        if (context.FishSpeciesCaught <= 1) return 0;
        return BaseChance + context.DailyLuck / 2.0 +
            (context.Bait == FishingGear.MagnetBait ? BaseChance : 0) +
            (context.Tackle == FishingGear.TreasureHunter ? BaseChance / 3.0 : 0) +
            (context.Professions.Contains(PirateProfession) ? BaseChance : 0);
    }

    public IReadOnlyList<TreasureLoot> RollLoot(TreasureLootContext context, IRandomSource random)
    {
        var loot = new List<TreasureLoot>();
        int distance = Math.Clamp(context.ClearWaterDistance, 0, 5);
        // Each pass adds one more stack, with 40% of the previous pass's chance (capped, so a
        // degenerate random source cannot loop forever).
        double chance = 1;
        for (int pass = 0; pass < MaxPasses && random.NextDouble() <= chance; pass++, chance *= 0.4)
        {
            if (context.Season == 0 && !context.AtBeach && random.NextDouble() < 0.1)
                loot.Add(Item(273, random.Next(2, 6) + (random.NextDouble() < 0.25 ? 5 : 0)));
            // A Wild Bait double catch: half the passes add 2 (or 4) Wild Bait.
            if (context.CaughtDouble && random.NextDouble() < 0.5)
                loot.Add(Item(774, 2 + (random.NextDouble() < 0.25 ? 2 : 0)));
            switch (random.Next(0, 4))
            {
                case 0: AddResources(loot, distance, random); break;
                case 1: AddTackleAndBait(loot, context, distance, random); break;
                case 2: AddBooksAndArtifacts(loot, context, random); break;
                default: AddValuables(loot, context, distance, random); break;
            }
        }
        if (loot.Count == 0) loot.Add(Item(685, random.Next(1, 4) * 5));
        return loot;
    }

    private static void AddTackleAndBait(List<TreasureLoot> loot, TreasureLootContext context, int distance,
        IRandomSource random)
    {
        if (distance >= 4 && random.NextDouble() < 0.1 && context.FishingLevel >= 6)
            loot.Add(Item(687, 1)); // Dressed Spinner
        else if (random.NextDouble() < 0.25 && context.KnowsWildBait)
            loot.Add(Item(774, 5 + (random.NextDouble() < 0.25 ? 5 : 0)));
        else
            loot.Add(Item(685, context.FishingLevel >= 6 ? 1 : 10));
    }

    private static void AddBooksAndArtifacts(List<TreasureLoot> loot, TreasureLootContext context,
        IRandomSource random)
    {
        if (random.NextDouble() < 0.1 && context.CanFindLostBook)
            loot.Add(Item(102, 1)); // Lost Book
        else if (!context.HasFoundArtifacts)
            loot.Add(Item(382, random.Next(1, 3)));
        else if (random.NextDouble() < 0.25 && context.FishingLevel > 1)
            loot.Add(Item(random.Next(585, 588), 1)); // Skeletal parts
        else if (random.NextDouble() < 0.5 && context.FishingLevel > 1)
            loot.Add(Item(random.Next(103, 120), 1)); // Artifacts
        else
            loot.Add(Item(535, 1)); // Geode
    }

    // Ores, wood, stone and coal; the further out, the better the ore.
    private static void AddResources(List<TreasureLoot> loot, int distance, IRandomSource random)
    {
        if (distance >= 5 && random.NextDouble() < 0.03)
        {
            loot.Add(Item(386, random.Next(1, 3)));
            return;
        }
        var choices = new List<int>();
        if (distance >= 4) choices.Add(384);
        if (distance >= 3 && (choices.Count == 0 || random.NextDouble() < 0.6)) choices.Add(380);
        if (choices.Count == 0 || random.NextDouble() < 0.6) choices.Add(378);
        if (choices.Count == 0 || random.NextDouble() < 0.6) choices.Add(388);
        if (choices.Count == 0 || random.NextDouble() < 0.6) choices.Add(390);
        choices.Add(382);
        int amount = random.Next(2, 7) * (random.NextDouble() < 0.05 ? 2 : 1);
        if (random.NextDouble() < 0.05) amount *= 2;
        loot.Add(Item(choices[random.Next(0, choices.Count)], amount));
    }

    private static void AddValuables(List<TreasureLoot> loot, TreasureLootContext context, int distance,
        IRandomSource random)
    {
        switch (random.Next(0, 3))
        {
            case 0: // Geodes
                int geode = distance >= 4 ? 537 + (random.NextDouble() < 0.4 ? random.Next(-2, 0) : 0)
                    : distance >= 3 ? 536 + (random.NextDouble() < 0.4 ? -1 : 0) : 535;
                int geodes = random.Next(1, 4);
                if (random.NextDouble() < 0.05) geodes *= 2;
                loot.Add(Item(geode, geodes));
                break;
            case 1: // Gems
                if (context.FishingLevel < 2)
                {
                    loot.Add(Item(382, random.Next(1, 4)));
                    break;
                }
                int gem = distance >= 4 ? (random.NextDouble() < 0.3 ? 82 : random.NextDouble() < 0.5 ? 64 : 60)
                    : distance >= 3 ? (random.NextDouble() < 0.3 ? 84 : random.NextDouble() < 0.5 ? 70 : 62)
                    : (random.NextDouble() < 0.3 ? 86 : random.NextDouble() < 0.5 ? 66 : 68);
                loot.Add(Item(gem, random.Next(1, 3)));
                if (random.NextDouble() < 0.028 * (distance / 5.0)) loot.Add(Item(72, 1));
                if (random.NextDouble() < 0.05) loot[^1] = loot[^1] with { Amount = loot[^1].Amount * 2 };
                break;
            default: // Rare finds
                if (context.FishingLevel < 2)
                {
                    loot.Add(Item(770, random.Next(1, 4)));
                    break;
                }
                AddRareFinds(loot, context, distance, random);
                break;
        }
    }

    private static void AddRareFinds(List<TreasureLoot> loot, TreasureLootContext context, int distance,
        IRandomSource random)
    {
        double luck = (1.0 + context.DailyLuck) * (distance / 5.0);
        if (random.NextDouble() < 0.05 * luck && !context.SpecialItemsFound.Contains(NeptunesGlaive))
            loot.Add(new(TreasureLootKind.Weapon, NeptunesGlaive, 1));
        if (random.NextDouble() < 0.05 * luck && !context.SpecialItemsFound.Contains(BrokenTrident))
            loot.Add(new(TreasureLootKind.Weapon, BrokenTrident, 1));
        if (random.NextDouble() < 0.07 * luck)
            loot.Add(random.Next(0, 3) switch
            {
                0 => Item(516, 1), // Small Glow Ring
                1 => Item(518, 1), // Small Magnet Ring
                _ => Item(random.Next(529, 535), 1)
            });
        if (random.NextDouble() < 0.02 * luck) loot.Add(Item(166, 1));   // Treasure Chest
        if (context.FishingLevel > 5 && random.NextDouble() < 0.001 * luck) loot.Add(Item(74, 1));
        if (random.NextDouble() < 0.01 * luck) loot.Add(Item(127, 1));   // Strange Doll (yellow)
        if (random.NextDouble() < 0.01 * luck) loot.Add(Item(126, 1));   // Strange Doll (green)
        if (random.NextDouble() < 0.01 * luck) loot.Add(Item(527, 1));   // Iridium Band
        if (random.NextDouble() < 0.01 * luck)
            loot.Add(new(TreasureLootKind.Boots, random.Next(504, 514), 1));
        // As in the original: a chest holding a single stack at this point also gets a diamond.
        if (loot.Count == 1) loot.Add(Item(72, 1));
    }

    private static TreasureLoot Item(int index, int amount) => new(TreasureLootKind.Object, index, amount);
}
