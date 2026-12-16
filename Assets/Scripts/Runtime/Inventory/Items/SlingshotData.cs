using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A slingshot (Slingshot, Master Slingshot, Galaxy Slingshot): held in the hand like a weapon,
/// pulled back while the use button is held and released to shoot a piece of ammo from the bag.
/// </summary>
public sealed class SlingshotData : ItemData
{
    /// <summary>Slingshot.GetAmmoDamage multiplier: 1 for the Slingshot, 2 Master, 4 Galaxy.</summary>
    public int damageMultiplier = 1;

    private static readonly Dictionary<string, (string Name, int Multiplier)> Kinds = new()
    {
        ["weapon_32"] = ("Slingshot", 1),
        ["weapon_33"] = ("Master Slingshot", 2),
        ["weapon_34"] = ("Galaxy Slingshot", 4)
    };

    // Damage per piece of ammo (Slingshot.PerformFire, 1.5: Radioactive Ore is not ammo), cheapest first.
    internal static readonly (string ItemId, int Damage)[] Ammo =
    {
        ("wood", 2), ("stone", 5), ("copper_ore", 10), ("coal", 15), ("iron_ore", 20),
        ("object_441", 20), ("gold_ore", 30), ("object_386", 50)
    };

    internal static bool IsSlingshot(string id) => id != null && Kinds.ContainsKey(id);

    internal static SlingshotData Create(string id)
    {
        if (!Kinds.TryGetValue(id, out var kind)) return null;
        var item = CreateInstance<SlingshotData>();
        item.itemId = id;
        item.displayName = ItemNames.Get(id) ?? kind.Name;
        item.maxStackSize = 1;
        item.kind = PlayerItemKind.Material;
        item.damageMultiplier = kind.Multiplier;
        item.icon = CreateAtlasSprite(Resources.Load<NpcCatalog>("NpcCatalog")?.weaponsAtlas, int.Parse(id.Substring(7)));
        return item;
    }

    /// <summary>Sát thương cơ bản của một viên đạn; trứng, trái cây, rau củ và mọi thứ khác là 1.</summary>
    internal static int AmmoDamage(string itemId)
    {
        foreach (var ammo in Ammo) if (ammo.ItemId == itemId) return ammo.Damage;
        return ProduceDamage;
    }

    private const int ProduceDamage = 1;
}
