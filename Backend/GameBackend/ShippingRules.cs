using System.Globalization;

/// <summary>
/// The shipping bin's rules from Object.canBeShipped, Object.countsForShippedCollection and
/// Utility.hasFarmerShippedAllItems, by Data/ObjectInformation index.
/// </summary>
public static class ShippingRules
{
    /// <summary>The Farm's ShippingBin building: 2x1 tiles at (71, 14).</summary>
    private const int BinX = 71, BinY = 14;
    /// <summary>
    /// The held stack ships within 2 tiles of (71.5, 14); the rest is room for a farmer who walks on while
    /// the request travels (the client applies the exact rule).
    /// </summary>
    private const float BinReach = 4.5f;

    /// <summary>The farmer stands at the bin on the farm.</summary>
    internal static bool AtBin(Guid userId) =>
        WorldSessionEndpoints.IsPlayerNearPosition(userId, "Farm", BinX + 1f, -BinY - 0.5f, BinReach);

    /// <summary>
    /// The object index behind any item id ("wood", "object_348#object_258@2" and "fish_145@1" give 388, 348
    /// and 145), or -1.
    /// </summary>
    public static int IndexOf(string itemId)
    {
        int cut = itemId.IndexOfAny(['@', '#']);
        string id = cut > 0 ? itemId[..cut] : itemId;
        string digits = id.StartsWith("fish_", StringComparison.Ordinal) ? id[5..] : id;
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            ? index : ObjectItemIds.IndexOf(id);
    }

    /// <summary>
    /// Object.canBeShipped for a plain object: not a quest item, the Mermaid's Pendant (460) or Caroline's necklace (191: Object.questItem),
    /// 911 (canBeTrashed) or a Ring, which is no Object. A price of 0 does not matter (Hay ships for 0g). Null for items
    /// Data/ObjectInformation does not know.
    /// </summary>
    public static bool? CanShip(string itemId)
    {
        int index = IndexOf(itemId);
        if (index < 0 || !GameObjectData.TryGet(index, out var info)) return null;
        return info.Type is not ("Quest" or "Ring") && index is not (191 or 460 or 911);
    }

    /// <summary>
    /// Object.countsForShippedCollection: what Farmer.basicShipped remembers. No artifacts, no seeds, furniture,
    /// decorations, tackle, bait, trash, fertilizer, meat, minerals, gems, crafted goods, dishes or uncategorised
    /// things, but Coffee Beans (433) do.
    /// </summary>
    public static bool CountsForCollection(string itemId)
    {
        int index = IndexOf(itemId);
        return index >= 0 && GameObjectData.TryGet(index, out var info) && CountsForCollection(index, info);
    }

    private static bool CountsForCollection(int index, GameObjectInfo info) =>
        !info.IsArtifact && (index == 433 ||
        info.Category is not (-74 or -29 or -24 or -22 or -21 or -20 or -19 or -14 or -12 or -8 or -7 or -2 or 0 or -999) &&
        index is not (434 or 889 or 928));

    private static readonly Lazy<int[]> Collection = new(() => GameObjectData.All
        .Select(entry => (Index: int.TryParse(entry.Key, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            ? index : -1, Info: entry.Value))
        .Where(entry => entry.Index >= 0 && CountsForCollection(entry.Index, entry.Info) &&
            !entry.Info.Type.Contains("Fish", StringComparison.Ordinal) &&
            !entry.Info.Type.Contains("Mineral", StringComparison.Ordinal) &&
            !entry.Info.Type.Contains("Cooking", StringComparison.Ordinal))
        .Select(entry => entry.Index).Order().ToArray());

    /// <summary>The objects Utility.getFarmerItemsShippedPercent asks for (the collection's shipping tab).</summary>
    public static IReadOnlyList<int> FullCollection => Collection.Value;

    /// <summary>Utility.hasFarmerShippedAllItems: the "Full Shipment" achievement (34).</summary>
    public static bool ShippedEverything(PlayerProgress progress)
    {
        if (progress.BasicShipped.Count < FullCollection.Count || FullCollection.Count == 0) return false;
        var shipped = progress.BasicShipped.Where(entry => entry.Value > 0).Select(entry => IndexOf(entry.Key)).ToHashSet();
        return FullCollection.All(shipped.Contains);
    }
}
