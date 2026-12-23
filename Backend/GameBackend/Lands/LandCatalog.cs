using System.Text.Json;

/// <summary>What one kind of land gives (lands.json "traits").</summary>
/// <param name="KeepWaterPercent">Chance that a watered tile is still wet the next morning.</param>
/// <param name="ExtraCropPercent">Chance that a harvest gives one more.</param>
/// <param name="FeedsAnimals">Animals let out on a dry day feed themselves.</param>
public sealed record LandTrait(string Name, string Info, int KeepWaterPercent = 0, int ExtraCropPercent = 0, bool FeedsAnimals = false);

/// <summary>
/// One lot of lands.json: a rectangle (map tiles) of a map. "small-" lots are each farmer's to unlock for a fixed fee,
/// "auction-" lots have one owner in the whole world and start at <paramref name="Price"/>, "grand-" lots are sold in each
/// farmer's own autumn auction.
/// </summary>
public sealed record LandLot(string Id, string Name, string Place, string Map, int X, int Y, int Width, int Height,
    int Fertility, string[] Traits, int Price)
{
    public bool IsSmall => Id.StartsWith("small-", StringComparison.Ordinal);
    public bool IsGrand => Id.StartsWith("grand-", StringComparison.Ordinal);
}

public sealed record LandTable(int MaxAreas, int StarterTiles, int[] FertilityGoldPercent,
    Dictionary<string, LandTrait> Traits, LandLot[] Lots);

/// <summary>An area a farmer holds: the lot, the slot it lies in (LandSlots) and its parcel.</summary>
public sealed record HeldLand(int Slot, LandLot Lot, string ParcelId, string Name)
{
    public string Location => LandSlots.Location(Slot);
}

/// <summary>An area as the game draws it (snapshot.landAreas).</summary>
public sealed record LandAreaDto(int Slot, string Location, string LotId, string Name, string Map,
    int X, int Y, int Width, int Height, string Info);

/// <summary>The lots there are and their ground: lands.json, and LandTiles.txt made from it (tools/make_land_tiles.py).</summary>
public static class LandCatalog
{
    /// <summary>Ground characters of LandTiles.txt.</summary>
    public const char Soil = 'd', Floor = 'b', Gate = 'g', Water = 'w', Blocked = '.';
    private const string AuctionPrefix = "auction-";
    private static readonly string[] FertilityNames = ["Thường", "Màu mỡ", "Rất màu mỡ"];

    public static LandTable Table { get; } = Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "lands.json")));
    private static readonly Dictionary<string, string[]> Ground = ReadGround(
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "ContentData", "LandTiles.txt")), Table);

    public static LandLot[] SmallLots { get; } = Table.Lots.Where(lot => lot.IsSmall).ToArray();
    private static readonly LandLot[] AuctionLots = Table.Lots.Where(lot => !lot.IsSmall && !lot.IsGrand).ToArray();
    private static readonly LandLot[] GrandLots = Table.Lots.Where(lot => lot.IsGrand).ToArray();

    /// <summary>The rare lot of the autumn auction of a year (1, 2, ...).</summary>
    public static LandLot GrandLot(int year) => GrandLots[(Math.Max(1, year) - 1) % GrandLots.Length];

    /// <summary>How many areas a farmer may hold besides the starter farm.</summary>
    public static int MaxHeld => Table.MaxAreas - 1;

    internal static LandTable Parse(string json)
    {
        var table = JsonSerializer.Deserialize<LandTable>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true
        });
        if (table is not { FertilityGoldPercent.Length: 3, Traits: not null, Lots.Length: > 0 })
            throw new InvalidDataException("lands.json thiếu mục fertilityGoldPercent, traits hoặc lots.");
        if (table.MaxAreas < 1 || table.MaxAreas > LandSlots.Count + 1 || table.StarterTiles < 0 ||
            table.FertilityGoldPercent.Any(percent => percent is < 0 or > 100) ||
            table.Traits.Values.Any(trait => trait.KeepWaterPercent is < 0 or > 100 || trait.ExtraCropPercent is < 0 or > 100))
            throw new InvalidDataException("lands.json có số không hợp lệ.");
        if (table.Lots.Select(lot => lot.Id).Distinct().Count() != table.Lots.Length)
            throw new InvalidDataException("lands.json có hai lô trùng mã.");
        if (!table.Lots.Any(lot => lot.IsSmall) || !table.Lots.Any(lot => lot.IsGrand) || table.Lots.All(lot => lot.IsSmall || lot.IsGrand))
            throw new InvalidDataException("lands.json cần đủ lô small, auction và grand.");
        foreach (var lot in table.Lots)
            if (!lot.IsSmall && !lot.IsGrand && !lot.Id.StartsWith("auction-", StringComparison.Ordinal) || lot.X < 1 || lot.Y < 1 || lot.Width < 3 || lot.Height < 3 ||
                lot.X + lot.Width >= LandSlots.Width || lot.Y + lot.Height >= LandSlots.Height ||
                lot.Fertility is < 1 or > 3 || lot.Price < 1 || lot.Traits.Any(trait => !table.Traits.ContainsKey(trait)))
                throw new InvalidDataException($"lands.json: lô {lot.Id} không hợp lệ.");
        return table;
    }

    private static Dictionary<string, string[]> ReadGround(string[] lines, LandTable table)
    {
        var ground = new Dictionary<string, string[]>(StringComparer.Ordinal);
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith('@')) continue;
            string id = lines[i][1..lines[i].IndexOf(' ')];
            var lot = table.Lots.SingleOrDefault(lot => lot.Id == id);
            if (lot == null) continue;
            if (lines[i] != $"@{lot.Id} {lot.Map} {lot.X} {lot.Y} {lot.Width} {lot.Height}")
                throw new InvalidDataException($"LandTiles.txt không khớp lô {id}; hãy chạy lại tools/make_land_tiles.py.");
            ground[id] = lines.Skip(i + 1).Take(lot.Height).ToArray();
        }
        if (table.Lots.FirstOrDefault(lot => !ground.TryGetValue(lot.Id, out var rows) || rows.Length != lot.Height ||
                rows.Any(row => row.Length != lot.Width)) is { } missing)
            throw new InvalidDataException($"LandTiles.txt thiếu ô đất của lô {missing.Id}; hãy chạy lại tools/make_land_tiles.py.");
        return ground;
    }

    /// <summary>The ground of a map tile of the lot (map rows); anything outside its border is blocked.</summary>
    public static char GroundAt(LandLot lot, int mapX, int mapY)
    {
        int x = mapX - lot.X, y = mapY - lot.Y;
        return x < 0 || y < 0 || x >= lot.Width || y >= lot.Height ? Blocked : Ground[lot.Id][y][x];
    }

    public static int SoilTiles(LandLot lot) => Ground[lot.Id].Sum(row => row.Count(tile => tile == Soil));

    /// <summary>
    /// The lot of a parcel, or null. There are more auction parcels ("auction-001".. in the database) than auction lots:
    /// after the last lot they begin again, as further lots of the same kind.
    /// </summary>
    public static LandLot? LotOf(string parcelId) =>
        Table.Lots.FirstOrDefault(lot => (lot.IsSmall || lot.IsGrand) && lot.Id == parcelId) ??
        (AuctionNumber(parcelId) is int number ? AuctionLots[(number - 1) % AuctionLots.Length] : null);

    public static string NameOf(string parcelId, LandLot lot) =>
        AuctionNumber(parcelId) is int number && number > AuctionLots.Length
            ? $"{lot.Name} {(number - 1) / AuctionLots.Length + 1}" : lot.Name;

    internal static int? AuctionNumber(string parcelId) =>
        parcelId.StartsWith(AuctionPrefix, StringComparison.Ordinal) &&
        int.TryParse(parcelId.AsSpan(AuctionPrefix.Length), out int number) && number > 0 ? number : null;

    public static string FertilityName(LandLot lot) => FertilityNames[lot.Fertility - 1];

    /// <summary>"Màu mỡ (+5% cơ hội chất lượng Vàng). Gần nước: ..."</summary>
    public static string Describe(LandLot lot)
    {
        int gold = Table.FertilityGoldPercent[lot.Fertility - 1];
        string text = "Đất " + FertilityName(lot).ToLowerInvariant() + (gold > 0 ? $" (+{gold}% cơ hội chất lượng Vàng)" : "");
        foreach (string trait in lot.Traits) text += $". {Table.Traits[trait].Name}: {Table.Traits[trait].Info}";
        return text + ".";
    }
}
