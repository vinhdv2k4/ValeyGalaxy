using Microsoft.EntityFrameworkCore;

/// <summary>
/// The land areas a farmer holds, and which map a stored crop, soil or building tile lies on. The starter farm, the
/// Greenhouse and every area (LandSlots) share one grid of stored tiles, each in its own range.
/// </summary>
public static partial class GameStateEndpoints
{
    private const string NotYourLand = "Bạn chưa sở hữu khu đất này.";
    /// <summary>What Robin builds on a land area; everything else belongs on the starter farm.</summary>
    private static readonly HashSet<string> LandBuildings = new(StringComparer.Ordinal) { "Coop", "Barn", "Silo", ShedKind };

    /// <summary>A stored tile's map and its tile there (the row stays a soil row or a map row, as it was given).</summary>
    private static (string Location, int X, int Y) PlaceOf(int x, int y)
    {
        if (InGreenhouse(x, y)) return (GreenhouseSoil.Location, GreenhouseSoil.ToMapX(x), GreenhouseSoil.ToMapY(y));
        int slot = LandSlots.SlotAt(x, y);
        return slot == 0 ? ("Farm", x, y) : (LandSlots.Location(slot), x - LandSlots.OffsetX(slot), y - LandSlots.OffsetY(slot));
    }

    /// <summary>A map tile's stored tile (the reverse of <see cref="PlaceOf"/>).</summary>
    private static (int X, int Y) StoredTile(string location, int x, int y)
    {
        if (location == GreenhouseSoil.Location) return (GreenhouseSoil.ToStoredX(x), GreenhouseSoil.ToStoredY(y));
        int slot = LandSlots.SlotOf(location);
        return (x + LandSlots.OffsetX(slot), y + LandSlots.OffsetY(slot));
    }

    /// <summary>A stored tile of the starter farm's own fields: not under glass and not on another area.</summary>
    private static bool OnStarterFarm(int x, int y) => !InGreenhouse(x, y) && LandSlots.SlotAt(x, y) == 0;

    /// <summary>Open farm ground: the starter farm and the farmer's areas.</summary>
    private static bool IsFarmland(string? location) => location == "Farm" || LandSlots.IsLand(location!);

    private static HeldLand? LandAt(StateDocument doc, int slot) => doc.Lands.Find(land => land.Slot == slot);

    /// <summary>The ground of a stored map-row tile on one of the farmer's areas; blocked when it is not theirs.</summary>
    private static char LandGround(StateDocument doc, int x, int mapRow)
    {
        int slot = LandSlots.SlotAt(x, mapRow);
        return LandAt(doc, slot) is { } land
            ? LandCatalog.GroundAt(land.Lot, x - LandSlots.OffsetX(slot), mapRow - LandSlots.OffsetY(slot)) : LandCatalog.Blocked;
    }

    private static IEnumerable<LandTrait> TraitsAt(StateDocument doc, int x, int y) =>
        LandAt(doc, LandSlots.SlotAt(x, y)) is { } land ? land.Lot.Traits.Select(trait => LandCatalog.Table.Traits[trait]) : [];

    /// <summary>Added to the chance of gold quality by the land's fertility.</summary>
    private static double LandGoldChance(StateDocument doc, int x, int y) =>
        LandAt(doc, LandSlots.SlotAt(x, y)) is { } land ? LandCatalog.Table.FertilityGoldPercent[land.Lot.Fertility - 1] / 100.0 : 0;

    private static double LandKeepsWater(StateDocument doc, int x, int y) =>
        TraitsAt(doc, x, y).Select(trait => trait.KeepWaterPercent).DefaultIfEmpty().Max() / 100.0;

    /// <summary>A building's stored tile, seen from the map it stands on.</summary>
    private static bool NearStored(StateDocument doc, int x, int y, float reach)
    {
        var place = PlaceOf(x, y);
        return WorldSessionEndpoints.IsPlayerNear(doc.UserId, place.Location, place.X, place.Y, reach);
    }

    internal static async Task<List<HeldLand>> HeldLands(GameDb db, Guid owner)
    {
        var rows = await db.TvLandHoldings.AsNoTracking().Where(holding => holding.OwnerId == owner && holding.Slot > 0)
            .OrderBy(holding => holding.Slot).Select(holding => new { holding.Slot, holding.ParcelId }).ToListAsync();
        var lands = new List<HeldLand>(rows.Count);
        foreach (var row in rows)
            if (LandCatalog.LotOf(row.ParcelId) is { } lot)
                lands.Add(new HeldLand(row.Slot, lot, row.ParcelId, LandCatalog.NameOf(row.ParcelId, lot)));
        return lands;
    }

    private static LandAreaDto[] LandAreaStatuses(StateDocument doc) => doc.Lands.Select(land =>
        new LandAreaDto(land.Slot, land.Location, land.Lot.Id, land.Name, land.Lot.Map, land.Lot.X, land.Lot.Y,
            land.Lot.Width, land.Lot.Height, LandCatalog.Describe(land.Lot))).ToArray();
}
