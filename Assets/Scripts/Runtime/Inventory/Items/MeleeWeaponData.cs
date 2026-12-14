using UnityEngine;

/// <summary>
/// Melee weapon types:
/// 0 = Sword, 1 = Dagger, 2 = Club/Hammer, 3 = Defensive Sword / Scythe.
/// </summary>
public enum MeleeWeaponType
{
    Sword = 0,
    Dagger = 1,
    Club = 2,
    DefenseSword = 3
}

/// <summary>
/// OOP & SOLID: Represents melee weapons (Swords, Scythes, Daggers, Clubs).
/// Inherits from ToolData ('public class MeleeWeapon : Tool').
/// Encapsulates weapon types, damage ranges, attack speeds, knockback, and critical strike attributes.
/// </summary>
[CreateAssetMenu(fileName = "NewMeleeWeapon", menuName = "Stardew/Inventory/Melee Weapon Data")]
public class MeleeWeaponData : ToolData
{
    [Header("Melee Weapon Properties (MeleeWeapon : Tool)")]
    public MeleeWeaponType weaponType = MeleeWeaponType.Sword;
    public int minDamage = 2;
    public int maxDamage = 5;
    public float knockback = 1f;
    public float speed = 0f;
    public float critChance = 0.02f;
    public float critMultiplier = 3f;
    public int addedDefense = 0;
    /// <summary>MeleeWeapon.addedPrecision: lowers a monster's chance to dodge.</summary>
    public int addedPrecision = 0;
    /// <summary>MeleeWeapon.addedAreaOfEffect: pixels the swing's area grows on every side.</summary>
    public int addedAreaOfEffect = 0;

    internal static MeleeWeaponData Create(string id, string name, Sprite icon, MeleeWeaponType type)
    {
        var weapon = CreateInstance<MeleeWeaponData>();
        weapon.itemId = id;
        weapon.displayName = name;
        weapon.icon = icon;
        // The icon is centred for menus; in the hand the blade turns about its hilt, the source
        // origin (1, 15) that every swing pose is measured from (pixel 1, 1 from the bottom), as
        // the imported Sword_Held/Scythe_Held sprites are pivoted.
        weapon.heldSprite = icon != null && icon.texture != null
            ? AtlasSprites.Get(icon.texture, icon.rect, new Vector2(1f / 16f, 1f / 16f), icon.pixelsPerUnit) ?? icon
            : icon;
        weapon.maxStackSize = 1;
        weapon.kind = PlayerItemKind.Sword;
        weapon.weaponType = type;
        weapon.hasUseAnimation = true;
        weapon.useAnimation = FarmerAnimationAction.SwordSwipe;
        weapon.staminaCost = 0;
        WeaponStats.ApplyTo(weapon);
        return weapon;
    }

    protected override void Reset()
    {
        base.Reset();
        kind = PlayerItemKind.Sword;
        useAnimation = FarmerAnimationAction.SwordSwipe;
        staminaCost = 0f; // Swords do not consume stamina
    }

    public bool IsScythe()
    {
        return itemId.ToLower().Contains("scythe") || displayName.ToLower().Contains("liềm");
    }
}

/// <summary>
/// Data/Weapons (Resources/Data/Weapons.json, read from the game's content): each weapon's damage,
/// knockback, speed, precision, defense, type, area and crits, by weapon index.
/// </summary>
internal static class WeaponStats
{
    [System.Serializable]
    private sealed class Entry
    {
        public string name;
        public int minDamage, maxDamage, speed, precision, defense, type, areaOfEffect;
        public float knockback, critChance, critMultiplier;
    }

    private static System.Collections.Generic.Dictionary<string, Entry> entries;

    /// <summary>True when Data/Weapons has the weapon <paramref name="itemId"/> (weapon_N).</summary>
    internal static bool Has(string itemId) => Find(itemId) != null;

    /// <summary>
    /// Sets the weapon's stats from its data entry. Type 0 and 3 are both swords
    /// (MeleeWeapon.RecalculateAppliedForges turns 0 into 3).
    /// </summary>
    internal static void ApplyTo(MeleeWeaponData weapon)
    {
        Entry entry = Find(weapon != null ? weapon.itemId : null);
        if (entry == null) return;
        weapon.minDamage = entry.minDamage;
        weapon.maxDamage = System.Math.Max(entry.minDamage, entry.maxDamage);
        weapon.knockback = entry.knockback;
        weapon.speed = entry.speed;
        weapon.addedPrecision = entry.precision;
        weapon.addedDefense = entry.defense;
        weapon.addedAreaOfEffect = entry.areaOfEffect;
        weapon.critChance = entry.critChance;
        weapon.critMultiplier = entry.critMultiplier;
        weapon.weaponType = entry.type switch
        {
            1 => MeleeWeaponType.Dagger,
            2 => MeleeWeaponType.Club,
            _ => MeleeWeaponType.Sword
        };
    }

    private static Entry Find(string itemId)
    {
        if (string.IsNullOrEmpty(itemId) || !itemId.StartsWith("weapon_", System.StringComparison.Ordinal)) return null;
        if (entries == null)
        {
            entries = new System.Collections.Generic.Dictionary<string, Entry>();
            var asset = Resources.Load<TextAsset>("Data/Weapons");
            if (asset != null) Parse(asset.text);
            else Debug.LogWarning("[WeaponStats] Resources/Data/Weapons.json is missing.");
        }
        return entries.TryGetValue(itemId.Substring(7), out var entry) ? entry : null;
    }

    // One "id": { ... } entry per line, as the file is written.
    private static void Parse(string json)
    {
        foreach (string line in json.Split('\n'))
        {
            int colon = line.IndexOf("\": {", System.StringComparison.Ordinal);
            int open = line.IndexOf('"');
            if (open < 0 || colon <= open) continue;
            string id = line.Substring(open + 1, colon - open - 1);
            string body = line.Substring(colon + 3).TrimEnd(',', ' ', '\r');
            var entry = JsonUtility.FromJson<Entry>(body);
            if (entry != null) entries[id] = entry;
        }
    }
}
