/// <summary>Everything GameLocation.getFish reads when a fish bites.</summary>
/// <param name="Location">The map the farmer fishes on (a mine floor is its number, e.g. "20").</param>
/// <param name="BobberX">Bobber tile.</param>
/// <param name="PlayerX">The farmer's own tile (who.getTileLocation()).</param>
/// <param name="WaterDepth">FishingRod.clearWaterDistance (0-5), +1 in a fish splash spot.</param>
/// <param name="TimeOfDay">Game1.timeOfDay (600-2600).</param>
/// <param name="Season">0 spring .. 3 winter.</param>
/// <param name="Raining">Rain over the farm today (Game1.IsRainingHere is worked out per map here).</param>
/// <param name="RodLevel">FishingRod.upgradeLevel (1 = Training Rod).</param>
/// <param name="FishCaught">Farmer.fishCaught keys (object indices as text).</param>
/// <param name="Flags">Farmer.mailReceived flags.</param>
public sealed record FishChoiceContext(string Location, int BobberX, int BobberY, int PlayerX, int PlayerY,
    int WaterDepth, int TimeOfDay, int Season, bool Raining, int FishingLevel, int RodLevel, string? Bait,
    string? Tackle, IReadOnlyCollection<string> FishCaught, IReadOnlyCollection<string> Flags,
    double DailyLuck = 0, bool HoldsVoidMayonnaise = false);

/// <summary>
/// What bit: a bag item id, whether it comes up without the bobber bar (trash, algae, furniture...), and a
/// mail flag the catch sets (the one-time Iridium Krobus). NothingBit: getFish found no fish and gave trash instead.
/// </summary>
public sealed record FishChoice(string ItemId, bool Pulled, string? SetFlag = null, bool NothingBit = false);

/// <summary>
/// The server's GameLocation.getFish (1.5) with the location overrides of this remake's maps: Town (Angler,
/// the fountain corner), Forest (Glacierfish, river/pond zones, Iridium Krobus), Mountain (Legend), Beach
/// (Crimsonfish, magic-bait deep-sea fish), Sewer (Mutant Carp), Desert/Woods/Railroad furniture, Witch's Swamp
/// (Void Mayonnaise), mine floors (MineShaft.getFish) and BeachNightMarket (= Beach). The Submarine has its
/// own table (NightMarketShops.SubmarineCatch); Fish Ponds are fished through /api/game/fish-pond.
/// </summary>
public static class FishChooser
{
    public const string MagicBait = FishingGear.MagicBait;
    private const string CuriosityLure = FishingGear.CuriosityLure;

    /// <summary>Maps where Game1.IsRainingHere can be true (outdoors, not the Desert).</summary>
    private static readonly HashSet<string> RainyMaps = new(StringComparer.Ordinal)
    {
        "Farm", "Town", "Forest", "Mountain", "Beach", "BeachNightMarket", "Woods", "Railroad", "BusStop",
        "Backwoods", "Summit", "WitchSwamp"
    };

    /// <summary>Legendary fish (FishingRod.isFishBossFish): five times the experience.</summary>
    public static bool IsLegendary(int index) => index is 159 or 160 or 163 or 682 or 775;

    /// <summary>The legendary's shown name (ObjectInformation field 4, as in Resources/Data/ItemNames.json).</summary>
    public static string LegendaryName(int index) => index switch
    {
        159 => "Crimsonfish",
        160 => "Angler",
        163 => "Legend",
        682 => "Mutant Carp",
        775 => "Glacierfish",
        _ => "Fish #" + index
    };

    /// <param name="exists">Whether the bag item id is in the item catalog; missing items are never offered.</param>
    public static FishChoice Choose(FishChoiceContext c, IRandomSource random, Func<string, bool> exists)
    {
        var pick = ChooseIndex(c, random, exists);
        if (pick.Furniture)
            return new FishChoice(FurnitureId(pick.Index), true, pick.Flag);
        string id = ItemFor(pick.Index);
        if (!exists(id)) id = ItemFor(random.Next(167, 173));
        return new FishChoice(id, !IsBobberBarCatch(pick.Index), pick.Flag, pick.NothingBit);
    }

    /// <summary>
    /// FishingRod.DoFunction: algae, seaweed, trash (category -20), anything outside Data/Fish and furniture come
    /// up at once; real fish go through the bobber bar.
    /// </summary>
    public static bool IsBobberBarCatch(int index) =>
        index is not (152 or 153 or 157 or 797 or 79 or 73 or 842 or 890) and not (>= 820 and <= 828) and
        not (>= 167 and <= 172) && FishTable.IsMinigameFish(index);

    /// <summary>A minigame fish is "fish_N"; everything else is the object of that index.</summary>
    public static string ItemFor(int index) =>
        IsBobberBarCatch(index) ? "fish_" + index : ObjectItemIds.ForIndex(index);

    private static string FurnitureId(int index) => "furniture_" + index;

    private readonly record struct Pick(int Index, bool Furniture = false, string? Flag = null, bool NothingBit = false);

    private static Pick ChooseIndex(FishChoiceContext c, IRandomSource random, Func<string, bool> exists)
    {
        bool magic = c.Bait == MagicBait;
        bool lure = c.Tackle == CuriosityLure;
        bool Caught(int id) => c.FishCaught.Contains(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        string season = SeasonName(c.Season);
        Pick? Furniture(int index, string? flag = null) =>
            exists(FurnitureId(index)) ? new Pick(index, true, flag) : null;

        switch (c.Location)
        {
            case "Town":
                if (c.BobberX < 30 && c.BobberY < 30)
                    return random.NextDouble() < 0.1 && Furniture(2427) is { } can ? can
                        : new Pick(random.NextDouble() < 0.5 ? 388 : 390);
                if (c.PlayerY < 15 && c.FishingLevel >= 3 && random.NextDouble() < 0.2 + (lure ? 0.05 : 0) &&
                    !Caught(160) && (season == "fall" || magic))
                    return new Pick(160);
                break;
            case "Forest":
                if (c.PlayerX == 58 && c.PlayerY == 87 && c.FishingLevel >= 6 && c.WaterDepth >= 3 &&
                    random.NextDouble() < 0.5 && !Caught(775) && (season == "winter" || magic))
                    return new Pick(775);
                if (c.BobberY > 108 && !c.Flags.Contains("caughtIridiumKrobus") &&
                    Furniture(2396, "caughtIridiumKrobus") is { } krobus)
                    return krobus;
                break;
            case "Mountain":
                if ((c.Raining || magic) && c.FishingLevel >= 10 && c.WaterDepth >= 4 &&
                    random.NextDouble() < 0.1 + (lure ? 0.1 : 0) && !Caught(163) && (season == "spring" || magic))
                    return new Pick(163);
                break;
            case "Beach":
            case "BeachNightMarket":
                if (c.PlayerX >= 82 && c.FishingLevel >= 5 && c.WaterDepth >= 3 &&
                    random.NextDouble() < 0.18 + (lure ? 0.07 : 0) && !Caught(159) && (season == "summer" || magic))
                    return new Pick(159);
                if (magic && c.BobberX < 12 && c.BobberY > 31 && c.WaterDepth >= 3 &&
                    random.NextDouble() < 0.1 + (lure ? 0.07 : 0) * 1.5)
                    return new Pick(798 + random.Next(0, 3));
                break;
            case "Sewer":
                if (random.NextDouble() < 0.1 + (lure ? 0.1 : 0) + (c.PlayerX <= 14 || c.PlayerY <= 42 ? 0 : 0.08) &&
                    !Caught(682))
                    return new Pick(682);
                break;
            case "Desert":
                if (c.BobberY > 55 && random.NextDouble() < 0.1 && Furniture(2334) is { } decal) return decal;
                break;
            case "Woods":
                if (random.NextDouble() < 0.08 && Furniture(2425) is { } basket) return basket;
                break;
            case "Railroad":
                // Railroad.getFish: the first catch here is always the spa painting (mail "gotSpaFishing").
                // (Caroline's necklace comes before it: GameStateEndpoints.NecklaceWaits.)
                if (!c.Flags.Contains("gotSpaFishing") && Furniture(2423, "gotSpaFishing") is { } first) return first;
                if (random.NextDouble() < 0.08 && Furniture(2423) is { } vista) return vista;
                break;
            case "WitchSwamp":
                // The goblin henchman quest does not exist, so he is never gone.
                if (!c.Flags.Contains("henchmanGone") && random.NextDouble() < 0.25 && !c.HoldsVoidMayonnaise)
                    return new Pick(308);
                break;
        }
        if (int.TryParse(c.Location, out int floor) && floor > 0)
            return MineFish(c, floor, random, exists);
        return BaseFish(c, c.Location == "BeachNightMarket" ? "Beach" : c.Location, random, exists);
    }

    /// <summary>MineShaft.getFish: Stonefish (floor 20), Ice Pip (60), Lava Eel (100), else the mine's lists.</summary>
    private static Pick MineFish(FishChoiceContext c, int floor, IRandomSource random, Func<string, bool> exists)
    {
        int area = floor >= 80 && floor <= 120 ? 80 : floor > 120 ? 121 : floor >= 40 ? 40 : floor > 10 ? 10 : 0;
        double chance = 1.0 + 0.4 * c.FishingLevel + c.WaterDepth * 0.1 + (c.Tackle == CuriosityLure ? 5.0 : 0.0);
        int bait = BaitIndex(c.Bait);
        int pick = -1;
        switch (area)
        {
            case 0 or 10:
                if (random.NextDouble() < 0.02 + 0.01 * (chance + (bait == 689 ? 3.0 : 0.0))) pick = 158;
                break;
            case 40:
                if (random.NextDouble() < 0.015 + 0.009 * (chance + (bait == 682 ? 3.0 : 0.0))) pick = 161;
                break;
            case 80:
                if (random.NextDouble() < 0.01 + 0.008 * (chance + (bait == 684 ? 3.0 : 0.0))) pick = 162;
                break;
        }
        if (pick != -1) return new Pick(pick);
        if (area == 80) return new Pick(random.Next(167, 173));
        return BaseFish(c, "UndergroundMine", random, exists);
    }

    /// <summary>GameLocation.getFish: the season list, shuffled, each fish rolled in turn; trash if none bites.</summary>
    private static Pick BaseFish(FishChoiceContext c, string key, IRandomSource random, Func<string, bool> exists)
    {
        int picked = -1;
        bool magic = c.Bait == MagicBait;
        if (FishLocations.TryGet(key, out var seasons))
        {
            string[] list = seasons[Math.Clamp(c.Season, 0, 3)].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (magic)
            {
                var all = new List<string>();
                foreach (string field in seasons)
                {
                    string[] parts = field.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length > 1) all.AddRange(parts);
                }
                list = all.ToArray();
            }
            var zones = new Dictionary<string, string>(StringComparer.Ordinal);
            if (list.Length > 1)
                for (int i = 0; i + 1 < list.Length; i += 2) zones[list[i]] = list[i + 1];
            string[] keys = zones.Keys.ToArray();
            Shuffle(keys, random);
            int playerZone = FishingZone(key, c.PlayerX, c.PlayerY);
            bool training = c.RodLevel == FishingGear.Training;
            foreach (string fishKey in keys)
            {
                int id = int.Parse(fishKey, System.Globalization.CultureInfo.InvariantCulture);
                if (!FishTable.TryGet(id, out var fish) || !exists(ItemFor(id))) continue;
                bool skip = true;
                int zone = int.Parse(zones[fishKey], System.Globalization.CultureInfo.InvariantCulture);
                if (zone == -1 || playerZone == zone)
                {
                    for (int t = 0; t + 1 < fish.Times.Length; t += 2)
                        if (c.TimeOfDay >= fish.Times[t] && c.TimeOfDay < fish.Times[t + 1]) { skip = false; break; }
                }
                bool rainingHere = c.Raining && RainyMaps.Contains(c.Location);
                if (fish.Weather == "rainy" && !rainingHere) skip = true;
                else if (fish.Weather == "sunny" && rainingHere) skip = true;
                if (magic) skip = false;
                if (fish.Difficulty >= 50 && training) skip = true;
                if (c.FishingLevel < fish.MinLevel) skip = true;
                if (skip) continue;

                double spawn = fish.SpawnMultiplier;
                double depthDrop = fish.DepthMultiplier * spawn;
                double chance = spawn - Math.Max(0, fish.MaxDepth - c.WaterDepth) * depthDrop + c.FishingLevel / 50.0;
                if (training) chance *= 1.1;
                chance = Math.Min(chance, 0.899999976158142);
                if (chance < 0.25 && c.Tackle == CuriosityLure)
                {
                    const double high = 0.25, low = 0.08;
                    chance = (high - low) / high * chance + (high - low) / 2.0;
                }
                if (random.NextDouble() <= chance) { picked = id; break; }
            }
        }
        bool nothingBit = picked == -1;
        if (nothingBit) picked = random.Next(167, 173);
        // The very first catch of a farmer is a Sunfish rather than algae, seaweed or trash.
        if (c.FishCaught.Count == 0 && picked >= 152) picked = 145;
        return new Pick(picked, NothingBit: nothingBit);
    }

    /// <summary>GameLocation.getFishingLocation: the Forest pond (north-west) is zone 1, its river zone 0.</summary>
    public static int FishingZone(string location, int tileX, int tileY) => location switch
    {
        "Forest" => tileX < 53 && tileY < 43 ? 1 : 0,
        _ => -1
    };

    private static int BaitIndex(string? bait) =>
        bait != null && bait.StartsWith("object_", StringComparison.Ordinal) &&
        int.TryParse(bait.AsSpan(7), out int index) ? index : -1;

    /// <summary>Utility.Shuffle (Fisher-Yates from the end).</summary>
    private static void Shuffle<T>(T[] list, IRandomSource random)
    {
        for (int n = list.Length; n > 1;)
        {
            n--;
            int k = random.Next(0, n + 1);
            (list[k], list[n]) = (list[n], list[k]);
        }
    }

    private static string SeasonName(int season) => ((season % 4 + 4) % 4) switch
    {
        0 => "spring",
        1 => "summer",
        2 => "fall",
        _ => "winter"
    };
}
