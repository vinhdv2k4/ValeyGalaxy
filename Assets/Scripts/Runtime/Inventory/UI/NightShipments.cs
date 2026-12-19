using System;
using System.Collections.Generic;

/// <summary>What ShippingMenu.parseItems makes of the bin: equal stacks joined and sorted into categories.</summary>
internal static class NightShipments
{
    internal sealed class Line
    {
        internal ItemData Item;
        internal string Id;
        internal int Quantity;
        internal int UnitPrice;
        internal long Value => (long)Quantity * UnitPrice;
    }

    private const int MaxStack = 999;

    /// <summary>
    /// Utility.consolidateStacks: each stack goes into the next equal one further on until it is full, so the joined
    /// stack stands where the last of them was. The server's price is part of being equal.
    /// </summary>
    internal static List<Line> Consolidate(OnlineShippingEntry[] entries, Func<string, ItemData> resolve)
    {
        var lines = new List<Line>();
        foreach (var entry in entries ?? Array.Empty<OnlineShippingEntry>())
            if (entry != null && entry.amount > 0 && entry.unitPrice >= 0 && !string.IsNullOrEmpty(entry.itemId))
                lines.Add(new Line { Id = entry.itemId, Quantity = entry.amount, UnitPrice = entry.unitPrice });
        for (int i = 0; i < lines.Count; i++)
            for (int j = i + 1; j < lines.Count && lines[i].Quantity > 0; j++)
            {
                if (lines[j].Id != lines[i].Id || lines[j].UnitPrice != lines[i].UnitPrice) continue;
                int moved = Math.Min(lines[i].Quantity, Math.Max(0, MaxStack - lines[j].Quantity));
                lines[j].Quantity += moved;
                lines[i].Quantity -= moved;
            }
        lines.RemoveAll(line => line.Quantity <= 0);
        foreach (var line in lines) line.Item = resolve?.Invoke(line.Id);
        return lines;
    }

    /// <summary>ShippingMenu.getCategoryIndexForObject: 0 farming, 1 foraging, 2 fishing, 3 mining, 4 other.</summary>
    internal static int Category(string id)
    {
        var (index, category) = ItemCatalogInfo.ObjectOf(id);
        if (index is 296 or 396 or 402 or 406 or 410 or 414 or 418) return 1;
        return category switch
        {
            -81 or -27 or -23 => 1,
            -80 or -79 or -75 or -26 or -14 or -6 or -5 => 0,
            -20 or -4 => 2,
            -15 or -12 or -2 => 3,
            _ => 4
        };
    }

    /// <summary>Object.isAnimalProduct: the farming row clucks instead of rustling.</summary>
    internal static bool IsAnimalProduct(string id)
    {
        var (index, category) = ItemCatalogInfo.ObjectOf(id);
        return category is -18 or -5 or -6 || index == 430;
    }
}
