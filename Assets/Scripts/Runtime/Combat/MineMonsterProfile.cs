using UnityEngine;

/// <summary>
/// Which Data/Monsters entry a mine monster uses and how its constructor adjusts it for the floor
/// (GreenSlime, Bat, Bug, BigSlime, MetalHead constructors in the original): the stats, the sheet a
/// variant swaps in, and the tint.
/// </summary>
internal sealed class MineMonsterProfile
{
    public string DataName;
    public int HealthMultiplier = 1, DamageMultiplier = 1, ExperienceMultiplier = 1;
    /// <summary>Health set outright (the Armored Bug's 150) instead of multiplied.</summary>
    public int HealthOverride;
    /// <summary>Resources/Monsters/Sheets/{Sheet} replaces the prefab's sheet, same layout.</summary>
    public string Sheet;
    public Color? Tint;
    /// <summary>The tint is used as it is (MetalHead), not shifted per channel (slimes).</summary>
    public bool TintFixed;
    /// <summary>RockGolem's floor scaling, applied after the multipliers ((int)(value * scale)).</summary>
    public float HealthScale = 1f, DamageScale = 1f;
    /// <summary>Bug.isArmoredBug: weapons glance off; only Bug Killer swords and bombs... here, nothing but bombs.</summary>
    public bool Armored;

    internal static bool IsSkullCavern(int floor) => floor > 120 && floor < 77377;

    internal static MineMonsterProfile For(string kind, int floor)
    {
        bool skull = IsSkullCavern(floor);
        // MineShaft.getMineArea: 0, 10, 40, 80, or 121 for the Skull Cavern.
        int area = skull ? 121 : floor >= 80 ? 80 : floor >= 40 ? 40 : floor >= 10 ? 10 : 0;
        switch (kind)
        {
            case "GreenSlime":
                if (skull) return new MineMonsterProfile { DataName = "Sludge", HealthMultiplier = 2, Tint = new Color32(138, 43, 226, 255) };
                return new MineMonsterProfile { DataName = floor < 40 ? "Green Slime" : floor < 80 ? "Frost Jelly" : "Sludge" };
            case "RedSlime":
                return new MineMonsterProfile { DataName = "Sludge", HealthMultiplier = skull ? 2 : 1 };
            case "Bat":
                // Bat(position, 77377): the quarry's Haunted Skull, Lava Bat stats and no drops.
                if (floor == 77377) return new MineMonsterProfile { DataName = "Lava Bat", Sheet = "Haunted Skull" };
                // Bat(level): Frost Bats at 40-79, Lava Bats at 80-170, Iridium Bats from 171.
                if (floor >= 171 && floor < 77377) return new MineMonsterProfile { DataName = "Iridium Bat", Sheet = "Iridium Bat" };
                if (floor >= 80 && floor < 77377) return new MineMonsterProfile { DataName = "Lava Bat", Sheet = "Lava Bat" };
                return new MineMonsterProfile { DataName = floor >= 40 ? "Frost Bat" : "Bat" };
            case "FrostBat": return new MineMonsterProfile { DataName = "Frost Bat" };
            case "Bug":
                // Bug(position, areaType 121): the Armored Bug, 150 health and double damage.
                return skull
                    ? new MineMonsterProfile { DataName = "Bug", HealthOverride = 150, DamageMultiplier = 2, Sheet = "Armored Bug", Armored = true }
                    : new MineMonsterProfile { DataName = "Bug" };
            case "MetalHead":
                // MetalHead(tile, mineArea): Turquoise and double health at 40, triple health at 80.
                return new MineMonsterProfile { DataName = "Metal Head", HealthMultiplier = area == 80 ? 3 : area == 40 ? 2 : 1,
                    Tint = area == 40 ? new Color32(64, 224, 208, 255) : null, TintFixed = true };
            case "BigSlime":
                // BigSlime(position, mineArea): 40 x2 health, 80 x3 health x2 damage, 121 x4 health x3 damage.
                return area switch
                {
                    121 => new MineMonsterProfile { DataName = "Big Slime", HealthMultiplier = 4, DamageMultiplier = 3, ExperienceMultiplier = 3, Tint = new Color32(138, 43, 226, 255) },
                    80 => new MineMonsterProfile { DataName = "Big Slime", HealthMultiplier = 3, DamageMultiplier = 2, ExperienceMultiplier = 3, Tint = Color.red },
                    40 => new MineMonsterProfile { DataName = "Big Slime", HealthMultiplier = 2, ExperienceMultiplier = 2, Tint = new Color32(64, 224, 208, 255) },
                    _ => new MineMonsterProfile { DataName = "Big Slime", Tint = Color.green }
                };
            case "CarbonGhost": return new MineMonsterProfile { DataName = "Carbon Ghost", Sheet = "Carbon Ghost" };
            case "IridiumCrab": return new MineMonsterProfile { DataName = "Iridium Crab", Sheet = "Iridium Crab" };
            case "RockGolem":
                // RockGolem(position, mine): below 80 double damage and 2.5x health, below 40 1.5x and 1.75x.
                return new MineMonsterProfile { DataName = "Stone Golem",
                    HealthScale = floor > 80 ? 2.5f : floor > 40 ? 1.75f : 1f, DamageScale = floor > 80 ? 2f : floor > 40 ? 1.5f : 1f };
            case "DustSpirit": return new MineMonsterProfile { DataName = "Dust Spirit" };
            case "RockCrab": return new MineMonsterProfile { DataName = "Rock Crab" };
            case "LavaCrab": return new MineMonsterProfile { DataName = "Lava Crab" };
            case "ShadowBrute": return new MineMonsterProfile { DataName = "Shadow Brute" };
            case "ShadowShaman": return new MineMonsterProfile { DataName = "Shadow Shaman" };
            case "SquidKid": return new MineMonsterProfile { DataName = "Squid Kid" };
            case "PepperRex": return new MineMonsterProfile { DataName = "Pepper Rex" };
            default: return new MineMonsterProfile { DataName = kind };
        }
    }
}
