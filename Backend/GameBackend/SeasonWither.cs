public static partial class GameStateEndpoints
{
    /// <summary>
    /// The admin calendar jump skips the night, but landing in another season must still leave
    /// the farm as the original's season change does (Crop.newDay / Farm season change): every
    /// crop outside the greenhouse that cannot grow in any of its seasons withers and stays as a dead
    /// crop, and empty tilled ground mostly turns back into plain ground.
    /// </summary>
    private static void WitherForNewSeason(GameDb db, StateDocument doc, int fromDay, int toDay)
    {
        string season = new DailyEvents.FarmDate(toDay).Season;
        if (new DailyEvents.FarmDate(fromDay).Season == season) return;
        var cropTiles = new HashSet<int>();
        var crops = db.FarmCropStates.Where(c => c.UserId == doc.UserId).ToList();
        SeasonUpdateFertilizer(doc, crops, season);
        foreach (var crop in crops)
        {
            bool greenhouse = InGreenhouse(crop.TileX, crop.TileY);
            if (!greenhouse && !crop.IsDead && DiesOutdoors(crop.HarvestItemId, season)) crop.IsDead = true;
            // HoeDirt.dayUpdate in winter: the crop is gone, the soil stays.
            if (!greenhouse && DestroyedByWinter(crop.HarvestItemId, season))
            {
                crop.IsWatered = false;
                DestroyCrop(db, doc, crop);
                continue;
            }
            cropTiles.Add(FarmTileKey(crop.TileX, crop.TileY));
            if (crop.IsDead) crop.IsWatered = false;
        }
        ClearEmptyDirtOnNewMonth(doc, cropTiles, toDay);
        // HandleGrassGrowth's day-1 debris, which the skipped mornings would have brought.
        FarmNewMonthDebris(db, doc, toDay);
    }

    /// <summary>
    /// GameLocation.HandleGrassGrowth (dayOfMonth 1, Farm): each HoeDirt without a crop is removed
    /// with an 80% chance; soil holding a crop (withered ones too) and the greenhouse's beds stay.
    /// </summary>
    private static void ClearEmptyDirtOnNewMonth(StateDocument doc, HashSet<int> cropTiles, int day)
    {
        var random = new Random(doc.UserId.GetHashCode() ^ day * 7349);
        foreach (var pair in doc.Progress.FarmSoil.OrderBy(pair => pair.Key).ToArray())
            if (!cropTiles.Contains(pair.Key) && !InGreenhouse(pair.Value.TileX, pair.Value.TileY) &&
                random.NextDouble() < 0.8)
                doc.Progress.FarmSoil.Remove(pair.Key);
    }
}
