using System;
using System.Collections.Generic;

/// <summary>What the farmer wears, as the server reports it.</summary>
[Serializable]
public sealed class OnlineEquipment
{
    public string leftRing, rightRing, boots, hat;
}

/// <summary>The four equipment slots of the inventory page (InventoryPage.equipmentIcons).</summary>
internal enum EquipmentSlot { LeftRing, RightRing, Boots, Hat }

/// <summary>Which items fit which slot, and the slot names the server uses.</summary>
internal static class EquipmentSlots
{
    // Data/ObjectInformation entries of type "Ring".
    private static readonly HashSet<int> Rings = new()
    {
        516, 517, 518, 519, 520, 521, 522, 523, 524, 525, 526, 527, 528, 529, 530, 531, 532, 533, 534,
        801, 810, 811, 839, 859, 860, 861, 862, 863, 880, 887, 888
    };

    internal static string Key(EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.LeftRing => "leftRing",
        EquipmentSlot.RightRing => "rightRing",
        EquipmentSlot.Boots => "boots",
        _ => "hat"
    };

    internal static int RingIndex(string itemId) =>
        itemId != null && itemId.StartsWith("object_", StringComparison.Ordinal) &&
        int.TryParse(itemId.Substring(7), out int index) && Rings.Contains(index) ? index : 0;

    internal static bool Fits(EquipmentSlot slot, string itemId) => itemId != null && slot switch
    {
        EquipmentSlot.LeftRing or EquipmentSlot.RightRing => RingIndex(itemId) != 0,
        EquipmentSlot.Boots => itemId.StartsWith("boot_", StringComparison.Ordinal),
        _ => itemId.StartsWith("hat_", StringComparison.Ordinal)
    };

    internal static string Worn(OnlineEquipment equipment, EquipmentSlot slot) => equipment == null ? null : slot switch
    {
        EquipmentSlot.LeftRing => equipment.leftRing,
        EquipmentSlot.RightRing => equipment.rightRing,
        EquipmentSlot.Boots => equipment.boots,
        _ => equipment.hat
    };

    /// <summary>Hover text of an empty slot (InventoryPage equipment hover names).</summary>
    internal static string EmptyLabel(EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.Boots => "Giày",
        EquipmentSlot.Hat => "Mũ",
        _ => "Nhẫn"
    };
}

/// <summary>The combat modifiers rings give (Farmer.attackIncreaseModifier and the rest).</summary>
internal readonly struct RingModifiers
{
    internal readonly float Attack, Knockback, Precision, CritChance, CritPower, WeaponSpeed;
    internal readonly int Luck;

    internal RingModifiers(float Attack, float Knockback, float Precision, float CritChance,
        float CritPower, float WeaponSpeed, int Luck)
    {
        this.Attack = Attack;
        this.Knockback = Knockback;
        this.Precision = Precision;
        this.CritChance = CritChance;
        this.CritPower = CritPower;
        this.WeaponSpeed = WeaponSpeed;
        this.Luck = Luck;
    }
}

/// <summary>
/// What worn equipment does (Ring.onEquip, Boots.onEquip): glow rings light the farmer, magnet
/// rings widen the pickup radius, boots and the Crabshell Ring add defense.
/// </summary>
internal static class EquipmentEffects
{
    // Boots.json: defense and immunity by boots index.
    private static readonly Dictionary<int, (int Defense, int Immunity)> Boots = new()
    {
        [504] = (1, 0), [505] = (0, 1), [506] = (1, 1), [507] = (2, 0), [508] = (3, 0), [509] = (2, 1),
        [510] = (1, 2), [511] = (4, 2), [512] = (3, 3), [513] = (1, 6), [514] = (4, 4), [515] = (2, 2),
        [804] = (4, 4), [806] = (2, 1), [853] = (6, 5), [854] = (5, 8), [855] = (7, 0), [878] = (3, 5)
    };

    // Boots.json: indexInColorSheet by boots index.
    private static readonly Dictionary<int, int> BootColors = new()
    {
        [504] = 0, [505] = 1, [506] = 2, [507] = 3, [508] = 4, [509] = 5, [510] = 6, [511] = 7, [512] = 8, [513] = 9,
        [514] = 10, [515] = 11, [804] = 13, [806] = 14, [853] = 15, [854] = 16, [855] = 17, [878] = 18
    };

    /// <summary>Farmer.changeShoeColor: the row of shoeColors the boots <paramref name="itemId"/> paint the shoes with.</summary>
    internal static int ShoeColor(string itemId) =>
        itemId != null && itemId.StartsWith("boot_", StringComparison.Ordinal) &&
        int.TryParse(itemId.Substring(5), out int index) && BootColors.TryGetValue(index, out int row) ? row : FarmerLook.BareShoes;

    /// <summary>Boots.defenseBonus and immunityBonus of boots <paramref name="itemId"/> (zeros for anything else).</summary>
    internal static (int Defense, int Immunity) BootsStats(string itemId) =>
        itemId != null && itemId.StartsWith("boot_", StringComparison.Ordinal) &&
        int.TryParse(itemId.Substring(5), out int index) && Boots.TryGetValue(index, out var stats) ? stats : (0, 0);

    /// <summary>Farmer.immunity: the boots' immunity (Boots.onEquip) and +4 per Immunity Band.</summary>
    internal static int ImmunityBonus(OnlineEquipment equipment) =>
        BootsStats(equipment?.boots).Immunity + 4 * RingCount(equipment, 887);

    /// <summary>Magnetic radius in pixels: Small Magnet 64, Magnet / Iridium Band / Glowstone 128.</summary>
    internal static int MagnetBonus(OnlineEquipment equipment) =>
        RingMagnet(EquipmentSlots.RingIndex(equipment?.leftRing)) + RingMagnet(EquipmentSlots.RingIndex(equipment?.rightRing));

    internal static int DefenseBonus(OnlineEquipment equipment)
    {
        int defense = 0;
        if (equipment?.boots != null && equipment.boots.StartsWith("boot_", StringComparison.Ordinal) &&
            int.TryParse(equipment.boots.Substring(5), out int boots) && Boots.TryGetValue(boots, out var stats))
            defense += stats.Defense;
        if (EquipmentSlots.RingIndex(equipment?.leftRing) == 810) defense += 5;
        if (EquipmentSlots.RingIndex(equipment?.rightRing) == 810) defense += 5;
        return defense;
    }

    /// <summary>The glow ring ids worn in each hand (0 for none), for the farmer's light.</summary>
    internal static (int Left, int Right) GlowRings(OnlineEquipment equipment) =>
        (WorldLightingController.LightRingId(equipment?.leftRing), WorldLightingController.LightRingId(equipment?.rightRing));

    /// <summary>How many of the worn rings are <paramref name="ring"/> (two of a kind stack, as in the original).</summary>
    internal static int RingCount(OnlineEquipment equipment, int ring) =>
        (EquipmentSlots.RingIndex(equipment?.leftRing) == ring ? 1 : 0) +
        (EquipmentSlots.RingIndex(equipment?.rightRing) == ring ? 1 : 0);

    /// <summary>
    /// Ring.onEquip's Farmer modifiers: attackIncrease (Ruby Ring, Iridium Band), knockback (Amethyst),
    /// weaponPrecision (Topaz), critChance (Aquamarine), critPower (Jade), weaponSpeed (Emerald), each
    /// +10% per ring, and the Lucky Ring's +1 luck.
    /// </summary>
    internal static RingModifiers Modifiers(OnlineEquipment equipment) => new(
        Attack: 0.1f * (RingCount(equipment, 534) + RingCount(equipment, 527)),
        Knockback: 0.1f * RingCount(equipment, 529),
        Precision: 0.1f * RingCount(equipment, 530),
        CritChance: 0.1f * RingCount(equipment, 531),
        CritPower: 0.1f * RingCount(equipment, 532),
        WeaponSpeed: 0.1f * RingCount(equipment, 533),
        Luck: RingCount(equipment, 859));

    private static int RingMagnet(int ring) => ring switch
    {
        518 => 64,
        519 or 527 or 888 => 128,
        _ => 0
    };
}
