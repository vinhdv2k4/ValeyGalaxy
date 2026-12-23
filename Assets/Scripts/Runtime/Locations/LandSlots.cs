/// <summary>
/// Where a farmer's land areas are kept (shared by the Unity client and the server). Every area won or unlocked takes one of
/// the farmer's slots and is its own map, "Land_1" to "Land_10". Crops, tilled soil and buildings of all of them live beside
/// the farm's, stored at the map tile shifted into the slot's own range: no farm map comes near, and none reaches the
/// Greenhouse's range (<see cref="GreenhouseSoil"/>), so two areas never share a tile.
/// </summary>
public static class LandSlots
{
    public const string Prefix = "Land_";
    public const int Count = 10;

    // Five ranges side by side, two rows. A land map is at most this big.
    public const int Width = 100, Height = 80;
    private const int Columns = 5, Top = 100;

    public static string Location(int slot) => Prefix + slot;

    /// <summary>The slot of a land map's name, or 0.</summary>
    public static int SlotOf(string location) =>
        location != null && location.StartsWith(Prefix, System.StringComparison.Ordinal) &&
        int.TryParse(location.Substring(Prefix.Length), out int slot) && slot >= 1 && slot <= Count &&
        location == Location(slot) ? slot : 0;

    public static bool IsLand(string location) => SlotOf(location) > 0;

    /// <summary>Open farm ground: the starter farm or an area.</summary>
    public static bool IsFarmland(string location) => location == "Farm" || IsLand(location);

    /// <summary>The slot a stored tile belongs to, or 0 (the farm, the greenhouse).</summary>
    public static int SlotAt(int x, int y)
    {
        if (x < 0 || y < Top || x >= Columns * Width) return 0;
        int slot = (y - Top) / Height * Columns + x / Width + 1;
        return slot <= Count ? slot : 0;
    }

    /// <summary>What to add to a map tile of the slot to get its stored tile (0 for the farm).</summary>
    public static int OffsetX(int slot) => slot < 1 ? 0 : (slot - 1) % Columns * Width;
    public static int OffsetY(int slot) => slot < 1 ? 0 : Top + (slot - 1) / Columns * Height;
}
