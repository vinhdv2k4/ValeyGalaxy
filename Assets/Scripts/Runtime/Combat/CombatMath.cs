using System;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// The arguments GameLocation.damageMonster is called with for one melee hit: the damage range,
/// knockback, added precision (as Monster.takeDamage receives it, addedPrecision / 10) and crits.
/// </summary>
internal readonly struct MeleeHit
{
    internal readonly int MinDamage, MaxDamage;
    internal readonly float Knockback, CritChance, CritMultiplier;
    internal readonly double Precision;
    /// <summary>damageMonster: the Galaxy Sword in hand leaves a sparkle (TAS 362) on every monster it reaches.</summary>
    internal readonly bool GalaxySword;

    private MeleeHit(int minDamage, int maxDamage, float knockback, double precision, float critChance,
        float critMultiplier, bool galaxySword = false)
    {
        MinDamage = minDamage;
        MaxDamage = Math.Max(minDamage, maxDamage);
        Knockback = knockback;
        Precision = precision;
        CritChance = critChance;
        CritMultiplier = critMultiplier;
        GalaxySword = galaxySword;
    }

    /// <summary>
    /// MeleeWeapon.DoDamage: the weapon's numbers scaled by the rings' modifiers (Ruby Ring and
    /// Iridium Band damage, Amethyst knockback, Topaz precision, Aquamarine crit chance, Jade crit
    /// power); daggers crit a little more often.
    /// </summary>
    internal static MeleeHit Swing(MeleeWeaponData weapon, RingModifiers rings)
    {
        if (weapon == null) return new MeleeHit(1, 1, 1f, 0, 0.02f, 3f);
        float critChance = weapon.critChance;
        if (weapon.weaponType == MeleeWeaponType.Dagger) critChance = (critChance + 0.005f) * 1.12f;
        return new MeleeHit((int)(weapon.minDamage * (1f + rings.Attack)), (int)(weapon.maxDamage * (1f + rings.Attack)),
            weapon.knockback * (1f + rings.Knockback), weapon.addedPrecision * (1f + rings.Precision) / 10.0,
            critChance * (1f + rings.CritChance), weapon.critMultiplier * (1f + rings.CritPower),
            weapon.itemId == "weapon_4");
    }

    /// <summary>
    /// BasicProjectile.behaviorOnCollisionWithMonster: damageMonster(box, damage, damage + 1, false, who),
    /// that is knockback 1, no added precision, no crit chance, multiplier 1.
    /// </summary>
    internal static MeleeHit Projectile(int damage) => new(damage, damage + 1, 1f, 0, 0f, 1f);

    /// <summary>MeleeWeapon.triggerClubFunction: the club's own damage, knockback 1.5, precision 100 (never misses), no crits.</summary>
    internal static MeleeHit ClubSmash(MeleeWeaponData weapon) =>
        new(weapon != null ? weapon.minDamage : 1, weapon != null ? weapon.maxDamage : 1, 1.5f, 10.0, 0f, 1f);

    /// <summary>
    /// Monster.handleParried: damageMonster(box, damage / 2, damage / 2 + 1, false, knockback 0 (the
    /// monster's own velocity), precision 0, crit 0, multiplier 0, no invincibility).
    /// </summary>
    internal static MeleeHit Parry(int blockedDamage) =>
        new(blockedDamage / 2, blockedDamage / 2 + 1, 0f, 0, 0f, 0f);
}

/// <summary>The original's combat arithmetic, both ways.</summary>
internal static class CombatMath
{
    // Combat professions (LevelUpMenu ids): Fighter, Scout, Brute, Desperado.
    private const int Fighter = 24, Scout = 25, Brute = 26, Desperado = 29;

    /// <summary>
    /// GameLocation.damageMonster for one hit: a roll between the hit's min and max, a critical
    /// hit at its crit chance (+50% for Scouts, + luck), multiplied by its crit multiplier (x2 more
    /// for Desperados), plus three per point of attack, then +10% for Fighters and +15% for Brutes.
    /// </summary>
    internal static int WeaponHit(in MeleeHit hit, int attack, int luckLevel, int[] professions, out bool crit)
    {
        float critChance = hit.CritChance;
        if (Has(professions, Scout)) critChance += critChance * 0.5f;
        int roll = Random.Range(hit.MinDamage, hit.MaxDamage + 1);
        crit = critChance > 0f && Random.value < (double)critChance + luckLevel * ((double)critChance / 40.0);
        int amount = Math.Max(1, (crit ? (int)((double)roll * hit.CritMultiplier) : roll) + attack * 3);
        // In double like the original: 1.1f widened is 1.10000002384186, so 10 becomes Ceiling(11.0000002) = 12.
        if (Has(professions, Fighter)) amount = (int)Math.Ceiling(amount * 1.10000002384186);
        if (Has(professions, Brute)) amount = (int)Math.Ceiling(amount * 1.14999997615814);
        if (crit && Has(professions, Desperado)) amount *= 2;
        return amount;
    }

    /// <summary>Monster.takeDamage: resilience comes off every hit; a miss deals nothing (-1).</summary>
    internal static int MonsterTakes(int amount, int resilience, double missChance, double addedPrecision = 0)
    {
        int dealt = Math.Max(1, amount - resilience);
        return Random.value < missChance - missChance * addedPrecision ? -1 : dealt;
    }

    /// <summary>
    /// Farmer.takeDamage: the hit varies by an eighth either way; defense (boots, rings, the weapon's
    /// added defense) comes off, though high defense against a weak hit loses up to a fifth of itself.
    /// </summary>
    internal static int FarmerTakes(int damage, int defense)
    {
        RollFarmerHit(ref damage, ref defense);
        return Math.Max(1, damage - defense);
    }

    /// <summary>The varied hit and the defense left against it, before one comes off the other.</summary>
    internal static void RollFarmerHit(ref int damage, ref int defense)
    {
        damage += Random.Range(Math.Min(-1, -damage / 8), Math.Max(1, damage / 8));
        if (defense >= damage * 0.5) defense -= (int)(defense * Random.Range(0, 3) / 10.0);
    }

    private static bool Has(int[] professions, int id) => professions != null && Array.IndexOf(professions, id) >= 0;
}

/// <summary>Debris numbers: damage floats up from the monster (orange, yellow and bigger on a crit, "Miss").</summary>
internal sealed class DamageNumbers : MonoBehaviour
{
    private sealed class Entry
    {
        public Vector3 World;
        public string Text;
        public Color Color;
        public float Scale, Born;
    }

    private const float Lifetime = 0.9f;
    private static DamageNumbers instance;
    private readonly System.Collections.Generic.List<Entry> entries = new();

    internal static void Show(Vector3 world, int amount, bool crit)
    {
        // damageMonster: Debris("Miss", ..., Color.LightGray).
        if (amount == -1) Add(world, "Miss", new Color32(211, 211, 211, 255), 1f);
        else Add(world, amount.ToString(), crit ? Color.yellow : new Color32(255, 130, 0, 255), crit ? 1f + amount / 300f : 1f);
    }

    /// <summary>Số máu được hồi bay lên màu xanh lá (Debris màu Green của bản gốc).</summary>
    internal static void ShowHeal(Vector3 world, int amount) => Add(world, amount.ToString(), Color.green, 1f);

    private static void Add(Vector3 world, string text, Color color, float scale)
    {
        if (instance == null)
        {
            var host = new GameObject("Damage Numbers");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<DamageNumbers>();
        }
        instance.entries.Add(new Entry { World = world + Vector3.up * 0.6f, Text = text, Color = color, Scale = scale, Born = Time.time });
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        entries.RemoveAll(entry => Time.time - entry.Born > Lifetime);
        Camera camera = Camera.main;
        Texture2D font = StardewUiAtlas.FontBold;
        if (camera == null || font == null) return;
        Color previous = GUI.color;
        foreach (var entry in entries)
        {
            float age = (Time.time - entry.Born) / Lifetime;
            // Debris: hops up, then falls a little while fading.
            float rise = Mathf.Sin(age * Mathf.PI) * 0.5f + age * 0.3f;
            Vector3 screen = camera.WorldToScreenPoint(entry.World + Vector3.up * rise);
            if (screen.z < 0f) continue;
            float scale = 2f * entry.Scale;
            float width = NpcBitmapText.GetStringWidth(entry.Text, scale);
            GUI.color = new Color(entry.Color.r, entry.Color.g, entry.Color.b, 1f - Mathf.Max(0f, age - 0.6f) / 0.4f);
            NpcBitmapText.Draw(font, new Rect(screen.x - width / 2f, Screen.height - screen.y, width + 8f, 40f * scale), entry.Text, scale);
        }
        GUI.color = previous;
    }
}
