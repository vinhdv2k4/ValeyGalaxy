/// <summary>One stack from an opened chest: what it held and how much fitted in the bag.</summary>
public sealed record TreasureItem(string ItemId, int Amount, int Kept);

/// <summary>The opened fishing chest, returned once with the snapshot of the claim.</summary>
public sealed record FishingTreasureResult(TreasureItem[] Items);

/// <summary>
/// Decides whether a fishing attempt carries a chest and turns its loot into catalog items.
/// The rules stay free of storage and catalog details; the endpoints stay free of the rules.
/// </summary>
public sealed class FishingTreasureService(IFishingTreasureRules rules, IRandomSource random, IItemCatalog catalog)
{
    public bool RollsTreasure(PlayerProgress progress, double dailyLuck = 0, string? bait = null, string? tackle = null) =>
        random.NextDouble() < rules.TreasureChance(new(progress.FishCaught.Count, progress.Professions, dailyLuck, bait, tackle));

    /// <summary>The chest's stacks as catalog items; loot the catalog does not know is left out.</summary>
    public IReadOnlyList<(ItemDefinition Item, int Amount)> Open(TreasureLootContext context)
    {
        var items = new List<(ItemDefinition, int)>();
        foreach (var loot in rules.RollLoot(context, random))
            if (loot.Amount > 0 && TryResolve(loot, out var item))
                items.Add((item, loot.Amount));
        return items;
    }

    private bool TryResolve(TreasureLoot loot, out ItemDefinition item)
    {
        string index = loot.Index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return loot.Kind switch
        {
            TreasureLootKind.Weapon => catalog.TryGet("weapon_" + index, out item),
            TreasureLootKind.Boots => catalog.TryGet("boot_" + index, out item),
            _ => catalog.TryGetObject(loot.Index, out item)
        };
    }
}
