#nullable disable
using System;

/// <summary>Why a machine turned an item down; everything but Ignored is shown as a red message.</summary>
internal enum MachineRefusal
{
    None, Ignored, NeedsCoal, NeedsFiveOre, NeedsFiveBeans, NeedsTenWood, NeedsHundredSlime, NeedsFiveBones,
    CannotDeconstruct
}

/// <summary>The held stack as the machines see it: Data/ObjectInformation index, category, quality, size.</summary>
internal struct MachineInput
{
    internal int Index, Category, Quality, Stack;
    /// <summary>Coal anywhere in the bag (Farmer.getTallyOfObject).</summary>
    internal int Coal;
    /// <summary>Object.preservedParentSheetIndex: the fish a Roe comes from.</summary>
    internal int PreservedFrom;
    internal bool BigCraftable;
    /// <summary>Object.GetDeconstructorOutput finds something for it.</summary>
    internal bool Deconstructs;
}

/// <summary>What a machine makes: object index, amount, quality, and how the name and price derive from the input.</summary>
internal struct MachineProduct
{
    internal int Index, Count, Quality;
    /// <summary>Wine, juice, jelly, pickles, honey or aged roe of the item put in.</summary>
    internal bool Preserves;
}

/// <summary>
/// Object.performObjectDropInAction (1.5) for every machine that turns an item into another: what it
/// takes, how much, what comes out and how long it works. Pure C#: the server decides with it and the
/// client uses the same rules to know whether a click does anything.
/// Casks, incubators for animals and the Crystalarium's gem live with their own rules.
/// </summary>
internal static class MachineRules
{
    internal const int LightningRod = 9, BeeHouse = 10, Keg = 12, Furnace = 13, PreservesJar = 15, CheesePress = 16, Loom = 17,
        OilMaker = 19, RecyclingMachine = 20, Crystalarium = 21, MayonnaiseMachine = 24, SeedMaker = 25, BoneMill = 90,
        Tapper = 105, CharcoalKiln = 114, SodaMachine = 117, EndlessFortune = 127, MushroomBox = 128, WormBin = 154,
        SlimeIncubator = 156, SlimeEggPress = 158, StatueOfPerfection = 160, GeodeCrusher = 182, WoodChipper = 211,
        SolarPanel = 231, CoffeeMaker = 246, HeavyTapper = 264, Deconstructor = 265, TruePerfection = 280;
    internal const int FairyDust = 872, Coal = 382, Roe = 812;

    // ── Time ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>Minutes the clock runs in a day: 6:00 to 26:00.</summary>
    internal const int DayStart = 360, DayEnd = 1560;
    /// <summary>
    /// Utility.CalculateMinutesUntilMorning: the night from 2:00 to 6:00 counts 400 minutes, so a machine
    /// gets 1600 minutes out of every day, however early the farmer goes to bed.
    /// </summary>
    internal const int NightMinutes = 400, MachineDay = DayEnd - DayStart + NightMinutes;

    /// <summary>
    /// When a machine started on <paramref name="day"/> at <paramref name="minute"/> (minutes since midnight) is done,
    /// as day x 1440 + minute of the day. One that finishes during the night is ready at 6:00.
    /// </summary>
    internal static long ReadyAt(int day, int minute, long minutes)
    {
        long total = Math.Min(Math.Max(minute, DayStart), DayEnd) - DayStart + minutes;
        long readyDay = day + total / MachineDay, rest = total % MachineDay;
        if (rest > DayEnd - DayStart) { readyDay++; rest = 0; }
        return readyDay * 1440 + DayStart + rest;
    }

    /// <summary>Utility.CalculateMinutesUntilMorning(timeOfDay, mornings): ready at 6:00 that many days on.</summary>
    internal static long ReadyAtMorning(int day, int mornings) => (long)(day + mornings) * 1440 + DayStart;

    // ── What goes in ─────────────────────────────────────────────────────────────────────────

    /// <summary>Machines that take an item and give another back later.</summary>
    internal static bool TakesItems(int machine) => machine is Keg or Furnace or PreservesJar or CheesePress or Loom or
        OilMaker or RecyclingMachine or Crystalarium or MayonnaiseMachine or SeedMaker or BoneMill or CharcoalKiln or
        SlimeIncubator or SlimeEggPress or GeodeCrusher or WoodChipper or Deconstructor;

    /// <summary>
    /// Whether an idle machine takes the held stack, in the order the game checks: a Furnace asks for coal first and for
    /// five of anything next, the Kiln for ten wood whatever is held. <paramref name="uses"/> is what it takes of the stack.
    /// </summary>
    internal static MachineRefusal Check(int machine, MachineInput item, out int uses)
    {
        uses = 1;
        if (item.BigCraftable && machine != Deconstructor) return MachineRefusal.Ignored;
        switch (machine)
        {
            case Keg:
                if (item.Index == 433)
                {
                    uses = 5;
                    return item.Stack < 5 ? MachineRefusal.NeedsFiveBeans : MachineRefusal.None;
                }
                return Takes(item.Index is 262 or 304 or 340 or 815 || item.Category is -79 or -75);
            case PreservesJar:
                return Takes(item.Category is -79 or -75 || item.Index is Roe or 829);
            case CheesePress:
                return Takes(item.Index is 184 or 186 or 436 or 438);
            case MayonnaiseMachine:
                return Takes(item.Index is 107 or 174 or 176 or 180 or 182 or 289 or 305 or 442 or 928);
            case Loom:
                return Takes(item.Index == 440);
            case OilMaker:
                return Takes(item.Index is 270 or 421 or 430 or 431);
            case SeedMaker:
                return Takes(SeedOf(item.Index) >= 0);
            case Crystalarium:
                return Takes(item.Category is -2 or -12 && item.Index != 74);
            case RecyclingMachine:
                return Takes(item.Index is >= 168 and <= 172);
            case Furnace:
                if (item.Coal < 1) return MachineRefusal.NeedsCoal;
                if (item.Stack < 5 && item.Index is not (80 or 82 or 330 or 458)) return MachineRefusal.NeedsFiveOre;
                uses = item.Index is 80 or 82 or 458 ? 1 : 5;
                return Takes(item.Index is 80 or 82 or 378 or 380 or 384 or 386 or 458 or 909);
            case GeodeCrusher:
                if (item.Coal < 1) return MachineRefusal.NeedsCoal;
                return Takes(item.Index is 535 or 536 or 537 or 749);
            case CharcoalKiln:
                uses = 10;
                return item.Index != 388 || item.Stack < 10 ? MachineRefusal.NeedsTenWood : MachineRefusal.None;
            case SlimeEggPress:
                uses = 100;
                return item.Index != 766 || item.Stack < 100 ? MachineRefusal.NeedsHundredSlime : MachineRefusal.None;
            case SlimeIncubator:
                return Takes(IsSlimeEgg(item.Index));
            case BoneMill:
                if (item.Index == 881) uses = 5;
                else if (item.Index is not (>= 579 and <= 589 or >= 820 and <= 828)) return MachineRefusal.Ignored;
                return item.Stack < uses ? MachineRefusal.NeedsFiveBones : MachineRefusal.None;
            case WoodChipper:
                return Takes(item.Index is 169 or 709);
            case Deconstructor:
                return item.Deconstructs ? MachineRefusal.None : MachineRefusal.CannotDeconstruct;
            default:
                return MachineRefusal.Ignored;
        }
    }

    private static MachineRefusal Takes(bool accepted) => accepted ? MachineRefusal.None : MachineRefusal.Ignored;

    /// <summary>Data/Crops, seed and harvest pairs in file order: the Seed Maker gives the first seed whose crop is the item.</summary>
    private static readonly int[] CropSeeds =
    {
        472, 24, 473, 188, 474, 190, 475, 192, 476, 248, 477, 250, 478, 252, 479, 254, 480, 256, 481, 258, 482, 260,
        483, 262, 484, 264, 485, 266, 486, 268, 487, 270, 488, 272, 489, 274, 490, 276, 491, 278, 492, 280, 493, 282,
        494, 284, 495, 16, 496, 396, 497, 404, 498, 412, 499, 454, 301, 398, 302, 304, 425, 595, 427, 591, 429, 597,
        431, 421, 453, 376, 455, 593, 745, 400, 802, 90, 299, 300, 273, 271, 347, 417, 831, 830, 833, 832, 890, 889
    };

    /// <summary>The seed the Seed Maker gets from a crop, or -1. Coffee beans (433) and fiber (771) are turned away.</summary>
    internal static int SeedOf(int harvest)
    {
        for (int i = 0; i < CropSeeds.Length; i += 2)
            if (CropSeeds[i + 1] == harvest) return CropSeeds[i];
        return -1;
    }

    internal static bool IsSlimeEgg(int index) => index is 413 or 437 or 439 or 680 or 857;

    /// <summary>Furnace and Geode Crusher: Farmer.ConsumeInventoryItem(382, 1).</summary>
    internal static bool BurnsCoal(int machine) => machine is Furnace or GeodeCrusher;

    /// <summary>The red message (Game1.showRedMessage) of a refusal, or null when the game says nothing.</summary>
    internal static string Message(MachineRefusal refusal) => refusal switch
    {
        MachineRefusal.NeedsCoal => "Cần 1 cục than.",                           // Object.cs.12772
        MachineRefusal.NeedsFiveOre => "Cần 5 quặng.",                           // Object.cs.12777
        MachineRefusal.NeedsFiveBeans => "Cần 5 hạt cà phê.",                    // Object.cs.12721
        MachineRefusal.NeedsTenWood => "Cần 10 khúc gỗ.",                        // Object.cs.12783
        MachineRefusal.NeedsHundredSlime => "Cần 100 chất nhờn.",                // Object.cs.12787
        MachineRefusal.NeedsFiveBones => "Cần 5 mảnh xương.",                    // bonemill_5
        MachineRefusal.CannotDeconstruct => "Không thể tháo rời vật phẩm này.",  // Deconstructor_fail
        _ => null
    };

    // ── What comes out ───────────────────────────────────────────────────────────────────────

    /// <summary>Minutes of work for an accepted item.</summary>
    internal static int Minutes(int machine, MachineInput item) => machine switch
    {
        Keg => item.Index switch
        {
            262 => 1750, 304 => 2250, 340 => 600, 433 => 120, 815 => 180, _ => item.Category == -79 ? 10000 : 6000
        },
        PreservesJar => item.Index == Roe && item.PreservedFrom == 698 ? 6000 : 4000,
        CheesePress => 200,
        MayonnaiseMachine => 180,
        Loom => 240,
        OilMaker => item.Index switch { 270 => 1000, 421 => 60, 430 => 360, _ => 3200 },
        SeedMaker => 20,
        Crystalarium => CrystalariumMinutes(item.Index),
        RecyclingMachine => 60,
        Furnace => item.Index switch { 378 => 30, 380 => 120, 384 => 300, 386 => 480, 458 => 10, 909 => 560, _ => 90 },
        GeodeCrusher => 60,
        CharcoalKiln => 30,
        SlimeEggPress => 1200,
        SlimeIncubator => 4000,
        BoneMill => 240,
        WoodChipper => 180,
        Deconstructor => 60,
        _ => 0
    };

    /// <summary>Object.getMinutesForCrystalarium: minutes per gem, 5000 for anything else.</summary>
    internal static int CrystalariumMinutes(int index) => index switch
    {
        60 => 3000, 62 => 2240, 64 => 3000, 66 => 1360, 68 => 1120, 70 => 2400,
        72 => 7200, 80 => 420, 82 => 1300, 84 => 1120, 86 => 800, _ => 5000
    };

    /// <summary>
    /// The product of an accepted item. The Geode Crusher (Utility.getTreasureFromGeode) and the Deconstructor
    /// (recipes) need game state and are made by the server.
    /// </summary>
    internal static MachineProduct Make(int machine, MachineInput item, Random random)
    {
        switch (machine)
        {
            case Keg:
                return item.Index switch
                {
                    262 => Of(346), 304 => Of(303), 340 => Of(459), 433 => Of(395), 815 => Of(614),
                    _ => Preserve(item.Category == -79 ? 348 : 350)
                };
            case PreservesJar:
                if (item.Index == Roe) return item.PreservedFrom == 698 ? Of(445) : Preserve(447);
                return Preserve(item.Category == -79 ? 344 : 342);
            case CheesePress:
                return Of(item.Index is 184 or 186 ? 424 : 426, 1, item.Index is 186 or 438 ? 2 : 0);
            case MayonnaiseMachine:
                return item.Index switch
                {
                    107 => Of(807), 305 => Of(308), 442 => Of(307),
                    289 => Of(306, 10, item.Quality), 928 => Of(306, 3, 2),
                    174 or 182 => Of(306, 1, 2), _ => Of(306)
                };
            case Loom:
            {
                double second = item.Quality switch { 0 => 0.0, 2 => 0.25, 4 => 0.5, _ => 0.1 };
                return Of(428, random.NextDouble() < second ? 2 : 1);
            }
            case OilMaker:
                return Of(item.Index == 430 ? 432 : 247);
            case SeedMaker:
            {
                int count = random.Next(1, 4);
                if (random.NextDouble() < 0.005) return Of(499);
                return random.NextDouble() < 0.02 ? Of(770, random.Next(1, 5)) : Of(SeedOf(item.Index), count);
            }
            case Crystalarium:
                return Of(item.Index);
            case RecyclingMachine:
                switch (item.Index)
                {
                    case 168:
                    {
                        int made = random.NextDouble() < 0.3 ? Coal : random.NextDouble() < 0.3 ? 380 : 390;
                        return Of(made, random.Next(1, 4));
                    }
                    case 169:
                    {
                        int made = random.NextDouble() < 0.25 ? Coal : 388;
                        return Of(made, random.Next(1, 4));
                    }
                    case 172: return random.NextDouble() < 0.1 ? Of(428) : Of(93, 3);
                    default: return Of(338);
                }
            case Furnace:
                return item.Index switch
                {
                    82 => Of(338, 3), 378 => Of(334), 380 => Of(335), 384 => Of(336), 386 => Of(337),
                    458 => Of(277), 909 => Of(910), _ => Of(338)
                };
            case CharcoalKiln:
                return Of(Coal);
            case SlimeEggPress:
                if (random.NextDouble() < 0.05) return Of(439);
                if (random.NextDouble() < 0.1) return Of(437);
                return Of(random.NextDouble() < 0.25 ? 413 : 680);
            case SlimeIncubator:
                return Of(item.Index);
            case BoneMill:
            {
                MachineProduct made = random.Next(4) switch { 0 => Of(466, 3), 1 => Of(465, 5), 2 => Of(369, 10), _ => Of(805, 5) };
                if (random.NextDouble() < 0.1) made.Count *= 2;
                return made;
            }
            case WoodChipper:
                if (item.Index == 169) return Of(388, random.Next(5, 10));
                if (random.NextDouble() < 0.02) return Of(random.Next(724, 727));
                return Of(388, random.NextDouble() < 0.1 ? random.Next(15, 21) : random.Next(5, 11));
            default:
                return default;
        }
    }

    private static MachineProduct Of(int index, int count = 1, int quality = 0) =>
        new MachineProduct { Index = index, Count = count, Quality = quality };

    private static MachineProduct Preserve(int index) => new MachineProduct { Index = index, Count = 1, Preserves = true };

    // ── Sprites ──────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Object.showNextIndex: the Furnace, Charcoal Kiln and Geode Crusher show their next sprite while they work; the
    /// Bee House, Loom, Mushroom Box and Wood Chipper while a product waits.
    /// </summary>
    internal static bool ShowsNextSprite(int machine, bool ready) => ready
        ? machine is BeeHouse or Loom or MushroomBox or WoodChipper
        : machine is Furnace or CharcoalKiln or GeodeCrusher or SlimeIncubator;

    /// <summary>Object.getScale: what swells and shrinks while minutesUntilReady runs.</summary>
    internal static bool Pulses(int machine) =>
        machine is not (BeeHouse or Tapper or HeavyTapper or 165 or SolarPanel or Loom);
}
