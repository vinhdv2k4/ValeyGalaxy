using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Willy's fish shop goods (Utility.getFishShopStock): bait, tackle and rod upgrades, whose
/// stock and prices come from the server by fishing level.
/// </summary>
public sealed partial class NpcShop
{
    private static readonly Dictionary<string, string> FishShopNames = new(StringComparer.Ordinal)
    {
        ["object_219"] = "Trout Soup", ["object_685"] = "Bait", ["object_703"] = "Magnet",
        ["object_774"] = "Wild Bait", ["object_686"] = "Spinner", ["object_687"] = "Dressed Spinner",
        ["object_691"] = "Barbed Hook", ["object_692"] = "Lead Bobber", ["object_693"] = "Treasure Hunter",
        ["object_694"] = "Trap Bobber", ["object_695"] = "Cork Bobber"
    };

    /// <summary>Rod upgrades: name and FishingRod.IndexOfMenuItemView (8 + upgrade level).</summary>
    private static readonly Dictionary<string, (string Name, int Icon)> FishShopRods = new(StringComparer.Ordinal)
    {
        ["rod_training"] = ("Cần câu tập", 9),
        ["rod_fiberglass"] = ("Fiberglass Rod", 10),
        ["rod_iridium"] = ("Iridium Rod", 11)
    };

    /// <summary>A rod upgrade is not a bag item; buying it refreshes Willy's stock instead.</summary>
    private static bool IsRodUpgrade(string id) => id != null && FishShopRods.ContainsKey(id);

    private static ItemData ResolveFishShopItem(string id)
    {
        Sprite icon;
        string name;
        if (FishShopRods.TryGetValue(id, out var rod))
        {
            icon = ItemData.CreateAtlasSprite(Resources.Load<NpcCatalog>("NpcCatalog")?.toolsAtlas, rod.Icon);
            name = rod.Name;
        }
        else if (FishShopNames.TryGetValue(id, out name) && int.TryParse(id[7..], out int index))
        {
            springObjectsTexture ??= Resources.Load<Texture2D>("Maps/springobjects");
            icon = ItemData.CreateAtlasSprite(springObjectsTexture, index);
        }
        else return null;
        var item = ScriptableObject.CreateInstance<ItemData>();
        item.itemId = id;
        item.displayName = name;
        item.description = name;
        item.icon = icon;
        item.maxStackSize = IsRodUpgrade(id) ? 1 : 999;
        item.kind = PlayerItemKind.Material;
        return item;
    }
}
