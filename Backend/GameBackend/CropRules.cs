using DailyEvents;

/// <summary>
/// Crop.cs and HoeDirt.cs (1.5) rules for the server's crop records, read from the Data/Crops
/// entries kept in DailyEvents/Calendar.json ("crops").
/// </summary>
public static partial class GameStateEndpoints
{
    private static readonly Lazy<Dictionary<string, DailyEventCrop>> CropsByHarvest = new(() =>
    {
        var byHarvest = new Dictionary<string, DailyEventCrop>(StringComparer.Ordinal);
        foreach (var crop in EventCalendar.Value.Crops) byHarvest.TryAdd(crop.harvest, crop);
        return byHarvest;
    });

    /// <summary>The Data/Crops entry of a seed, under its named id or its "object_N" id.</summary>
    internal static DailyEventCrop? CropForSeed(string seedId)
    {
        var crop = EventCalendar.Value.FindCrop(seedId);
        if (crop != null) return crop;
        int index = ObjectItemIds.IndexOf(seedId);
        return index < 0 ? null : EventCalendar.Value.FindCrop(ObjectItemIds.ForIndex(index));
    }

    /// <summary>The Data/Crops entry of a planted crop, found by what it gives.</summary>
    internal static DailyEventCrop? CropForHarvest(string harvestItemId)
    {
        if (CropsByHarvest.Value.TryGetValue(harvestItemId, out var crop)) return crop;
        int index = ObjectItemIds.IndexOf(harvestItemId);
        return index < 0 ? null : CropsByHarvest.Value.GetValueOrDefault(ObjectItemIds.ForIndex(index));
    }

    /// <summary>Crop.phaseDays without the final 99999 phase, as Data/Crops lists them.</summary>
    private static int[]? CropPhases(string harvestItemId) => CropForHarvest(harvestItemId)?.phases;

    /// <summary>Every season a crop grows in (Crop.seasonsToGrowIn), or null for a crop with no season rule.</summary>
    internal static string[]? CropSeasons(string harvestItemId) => CropForHarvest(harvestItemId)?.Seasons;

    /// <summary>Crop.newDay: true while the crop can live in <paramref name="season"/>.</summary>
    internal static bool GrowsIn(string harvestItemId, string season) =>
        CropSeasons(harvestItemId) is not { } seasons || seasons.Contains(season);

    internal static string? CropSeason(string harvestItemId) => CropSeasons(harvestItemId)?[0];

    /// <summary>
    /// Crop.newDay: outdoors a crop dies when the season is not one of its own, and a Cactus
    /// (harvest 90) dies outdoors whatever the season.
    /// </summary>
    internal static bool DiesOutdoors(string harvestItemId, string season) =>
        !GrowsIn(harvestItemId, season) || ObjectItemIds.IndexOf(harvestItemId) == 90;

    /// <summary>
    /// HoeDirt.dayUpdate: in winter, outdoors, every crop that is not a wild seed, Fiber (771) or
    /// Qi Fruit (889) is destroyed after its newDay: the soil stays, the crop (dead or not) is gone.
    /// </summary>
    internal static bool DestroyedByWinter(string harvestItemId, string season) =>
        season == "winter" && ObjectItemIds.IndexOf(harvestItemId) is not (771 or 889);

    /// <summary>Mixed Seeds' crop as a seed id (see <see cref="CropMath.MixedSeedIndex"/>).</summary>
    internal static string? MixedSeedCrop(string season, Random random) =>
        CropMath.MixedSeedIndex(season, random) is int index and >= 0 ? ObjectItemIds.ForIndex(index) : null;

    private static int[] SpeedUpPhases(int[] phases, float speed) => CropMath.SpeedUpPhases(phases, speed);
    private static int EffectiveDays(int[] phases) => CropMath.EffectiveDays(phases);
    private static int[] PhasesFor(int[] phases, int daysToGrow) => CropMath.PhasesFor(phases, daysToGrow);

    private static (int DaysToGrow, int GrowthDays) SpeedUpGrowingCrop(int[] phases, int daysToGrow, int growthDays,
        string fertilizer, bool agriculturist) =>
        CropMath.SpeedUpGrowingCrop(phases, daysToGrow, growthDays, GrowthSpeed(fertilizer, agriculturist));

    /// <summary>The fertilizer table's id ("object_368") of a fertilizer bought or crafted under either id.</summary>
    internal static string FertilizerKey(string itemId)
    {
        int index = ObjectItemIds.IndexOf(itemId);
        return index < 0 ? itemId : "object_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Speed-Gro kinds and the Agriculturist profession, summed in float like the original.</summary>
    private static float GrowthSpeed(string? fertilizer, bool agriculturist)
    {
        float speed = fertilizer != null && Artisan.Value.Fertilizers.Speed.TryGetValue(fertilizer, out double fast) ? (float)fast : 0f;
        if (agriculturist) speed += 0.1f;
        return speed;
    }

    /// <summary>Crop.currentPhase is still 0: nothing has come up yet.</summary>
    private static bool CropIsSeed(FarmCropState crop)
    {
        if (crop.HasHarvested) return false;
        var phases = CropPhases(crop.HarvestItemId);
        if (phases == null || crop.DaysToGrow <= 0) return crop.GrowthDays == 0;
        return crop.GrowthDays < Math.Max(1, PhasesFor(phases, crop.DaysToGrow)[0]);
    }

    /// <summary>What one harvest gives (Crop.harvest): the first item, the extra ones and a by-product.</summary>
    private sealed record CropYield(string First, string ExtraId, int Extra, string? Bonus, string ExperienceItem, bool Doubled);

    /// <summary>
    /// Crop.harvest with one Random, in the original's order: quality (Farming level and fertilizer),
    /// min/max harvest (+1 max every perLevel Farming levels), the extra-crop chance (capped at 0.9),
    /// then for crops picked by hand the double harvest (luck level 0 / 1500 + daily luck / 1200 +
    /// 0.0001). Fiber and Qi Fruit never have quality; a Sunflower also gives 0-2 Sunflower Seeds
    /// (the count is redrawn 1-3 and counts the flower); Wheat leaves Hay 40% of the time.
    /// </summary>
    private static CropYield RollCropHarvest(StateDocument doc, string harvestItemId, string? fertilizer, Random random,
        double landGold = 0)
    {
        var data = CropForHarvest(harvestItemId);
        int index = ObjectItemIds.IndexOf(harvestItemId);
        int quality = CropQuality(doc, fertilizer, random, landGold);
        int count = CropMath.HarvestCount(data, FarmingLevel(doc), LuckOf(doc), random, out bool doubled);
        if (index is 771 or 889) quality = 0;
        string extraId = harvestItemId, experienceItem = harvestItemId;
        if (index == 421)
        {
            extraId = experienceItem = ObjectItemIds.ForIndex(431);
            count = random.Next(1, 4);
        }
        string? byProduct = index == 262 && random.NextDouble() < 0.4 ? ObjectItemIds.ForIndex(178)
            : index == 771 && random.NextDouble() < 0.1 ? ObjectItemIds.ForIndex(770) : null;
        return new CropYield(WithQuality(harvestItemId, quality), extraId, count - 1, byProduct, experienceItem, doubled);
    }

    private static int FarmingLevel(StateDocument doc) => GameProgression.LevelFromExperience(doc.SkillExperience[0]);

    /// <summary>
    /// Game1.newSeason's seasonUpdate (before the night's dayUpdate): outside the greenhouse the
    /// fertilizer goes from soil with no crop, a dead crop or a crop that does not grow in the new season.
    /// </summary>
    private static void SeasonUpdateFertilizer(StateDocument doc, IEnumerable<FarmCropState> crops, string newSeason)
    {
        var keep = crops.Where(crop => !crop.IsDead && GrowsIn(crop.HarvestItemId, newSeason))
            .Select(crop => FarmTileKey(crop.TileX, crop.TileY)).ToHashSet();
        foreach (var (key, soil) in doc.Progress.FarmSoil.ToArray())
            if (soil.Fertilizer != null && !InGreenhouse(soil.TileX, soil.TileY) && !keep.Contains(key))
                doc.Progress.FarmSoil[key] = soil with { Fertilizer = null };
    }

    /// <summary>The soil a crop stands on, made if an old record has none (HoeDirt holds the crop).</summary>
    private static FarmSoilTile SoilUnder(StateDocument doc, FarmCropState crop) =>
        doc.Progress.FarmSoil.GetValueOrDefault(FarmTileKey(crop.TileX, crop.TileY)) ?? new(crop.TileX, crop.TileY);

    /// <summary>
    /// HoeDirt.destroyCrop: the crop goes, the tilled soil stays with its fertilizer and, when it was
    /// watered today, its water.
    /// </summary>
    private static void DestroyCrop(GameDb db, StateDocument doc, FarmCropState crop, bool keepWater = true)
    {
        var soil = SoilUnder(doc, crop);
        doc.Progress.FarmSoil[FarmTileKey(crop.TileX, crop.TileY)] = soil with
        {
            WateredDay = keepWater && crop.IsWatered ? doc.GameDay : soil.WateredDay
        };
        db.FarmCropStates.Remove(crop);
    }
}

/// <summary>The arithmetic of Crop.cs / HoeDirt.cs, free of the database so it can be checked directly.</summary>
public static class CropMath
{
    /// <summary>
    /// Crop.getRandomLowGradeCropForThisSeason for Mixed Seeds, by the world's season (in the
    /// greenhouse too): spring 472-475 with 473 turned into 472, summer Corn/Wheat/Hot Pepper/Radish,
    /// fall 487-490; winter picks one of the other seasons first.
    /// </summary>
    public static int MixedSeedIndex(string season, Random random)
    {
        if (season == "winter")
            season = random.NextDouble() < 0.33 ? "spring" : random.NextDouble() < 0.5 ? "summer" : "fall";
        int index = season switch
        {
            "spring" => random.Next(472, 476),
            "summer" => random.Next(4) switch { 0 => 487, 1 => 483, 2 => 482, _ => 484 },
            "fall" => random.Next(487, 491),
            _ => -1
        };
        if (index == 473) index--;
        return index;
    }

    /// <summary>
    /// HoeDirt.applySpeedIncreases on Data/Crops phases: ceil(total * speed) days come off, one a
    /// phase in order, at most three passes, the first phase keeping one day.
    /// </summary>
    public static int[] SpeedUpPhases(int[] phases, float speed) =>
        RemoveDays(phases, speed <= 0f ? 0 : (int)Math.Ceiling((double)phases.Sum() * (double)speed));

    /// <summary>The removal order of applySpeedIncreases, stopped after <paramref name="remove"/> days.</summary>
    public static int[] RemoveDays(int[] phases, int remove)
    {
        var left = phases.ToArray();
        for (int pass = 0; remove > 0 && pass < 3; pass++)
            for (int i = 0; i < left.Length && remove > 0; i++)
                if (i > 0 || left[i] > 1)
                {
                    left[i]--;
                    remove--;
                }
        return left;
    }

    /// <summary>
    /// Nights a crop needs on its phases: Crop.newDay skips a phase of 0 or fewer days (one that
    /// applySpeedIncreases took below 1) without using a night.
    /// </summary>
    public static int EffectiveDays(int[] phases) => phases.Sum(days => Math.Max(0, days));

    /// <summary>The shortened phases a crop of <paramref name="daysToGrow"/> nights grows on.</summary>
    public static int[] PhasesFor(int[] phases, int daysToGrow)
    {
        for (int remove = 0; remove <= phases.Sum(); remove++)
        {
            var left = RemoveDays(phases, remove);
            if (EffectiveDays(left) <= daysToGrow) return left;
        }
        return phases;
    }

    /// <summary>
    /// Speed-Gro put on a crop that has started growing: applySpeedIncreases resets the phases to
    /// the shortened ones while the crop keeps its phase and its day in it. Returns the new total
    /// and the days grown on it, so that the nights left are those of the original: the rest of the
    /// current phase (at least one night) and the later phases.
    /// </summary>
    public static (int DaysToGrow, int GrowthDays) SpeedUpGrowingCrop(int[] phases, int daysToGrow, int growthDays,
        float speed)
    {
        var before = PhasesFor(phases, daysToGrow);
        var after = SpeedUpPhases(phases, speed);
        int total = Math.Max(1, EffectiveDays(after));
        if (growthDays >= EffectiveDays(before)) return (total, total);
        int phase = 0, day = growthDays;
        while (phase < before.Length && day >= Math.Max(0, before[phase])) day -= Math.Max(0, before[phase++]);
        int left = Math.Max(1, after[phase] - day);
        for (int i = phase + 1; i < after.Length; i++) left += Math.Max(0, after[i]);
        return (total, Math.Clamp(total - left, 0, total));
    }

    /// <summary>
    /// Crop.harvest's count after the quality rolls: min/max harvest (+1 max every perLevel Farming
    /// levels), the extra-crop chance (capped at 0.9), then for crops picked by hand the double
    /// harvest (luck level 0 / 1500 + daily luck / 1200 + 0.0001).
    /// </summary>
    public static int HarvestCount(DailyEventCrop? data, int farmingLevel, double dailyLuck, Random random) =>
        HarvestCount(data, farmingLevel, dailyLuck, random, out _);

    /// <summary>As above; <paramref name="doubled"/> is the luck roll that doubles it ("dwoop").</summary>
    public static int HarvestCount(DailyEventCrop? data, int farmingLevel, double dailyLuck, Random random, out bool doubled)
    {
        int count = 1;
        if (data != null)
        {
            if (data.minHarvest > 1 || data.maxHarvest > 1)
            {
                int bonus = data.perLevel > 0 ? farmingLevel / data.perLevel : 0;
                count = random.Next(data.minHarvest, Math.Max(data.minHarvest + 1, data.maxHarvest + 1 + bonus));
            }
            if (data.extraChance > 0)
                while (random.NextDouble() < Math.Min(0.9, data.extraChance)) count++;
        }
        doubled = data?.method != 1 && random.NextDouble() < dailyLuck / 1200.0 + 0.0001;
        if (doubled) count *= 2;
        return count;
    }
}
