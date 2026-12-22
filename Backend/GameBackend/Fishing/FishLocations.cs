/// <summary>
/// The fish fields of Data/Locations (1.5): per location, four season lists (spring, summer, fall,
/// winter) of "fishId zone" pairs, zone -1 meaning anywhere on the map, otherwise the
/// GameLocation.getFishingLocation zone the farmer stands in (Forest: 0 river, 1 pond).
///
/// RECONSTRUCTED: Assets/Content/Data/Locations.json in this repository is stripped (every entry is "{}"),
/// so these lists are rebuilt from the 1.5 game (fish wiki locations) in the original's own shape:
/// - Which fish live where (river/lake/ocean/pond and special maps) is from memory of 1.5.
/// - The seasons of Town, Forest, Mountain and Beach fish follow field 6 of Data/Fish (Fish.json, in the
///   repo), so a fish only appears in the seasons its own data names.
/// - Woods, Sewer, BugLand, WitchSwamp, Desert and UndergroundMine list the same fish in every season.
/// Standard Farm, Railroad and every other map have no list: getFish falls back to trash.
/// </summary>
internal static class FishLocations
{
    private const string Spring = "spring", Summer = "summer", Fall = "fall", Winter = "winter";

    /// <summary>(fish index, zone) for each map; the season comes from Data/Fish unless the map is "all seasons".</summary>
    private static readonly Dictionary<string, (int Fish, int Zone)[]> SeasonalMaps = new(StringComparer.Ordinal)
    {
        // Town river.
        ["Town"] =
        [
            (137, -1), (132, -1), (143, -1), (145, -1), (153, -1), (706, -1), (138, -1), (144, -1),
            (139, -1), (140, -1), (699, -1), (141, -1), (707, -1)
        ],
        // Cindersap Forest: zone 0 is the river, zone 1 the pond in the north-west (Forest.getFishingLocation).
        ["Forest"] =
        [
            (137, 0), (132, 0), (143, 0), (145, 0), (706, 0), (138, 0), (139, 0), (699, 0), (704, 0),
            (702, 0), (707, 0), (153, -1), (144, -1), (140, -1), (141, -1), (269, 1)
        ],
        // Mountain lake.
        ["Mountain"] =
        [
            (136, -1), (142, -1), (138, -1), (140, -1), (141, -1), (702, -1), (698, -1), (700, -1),
            (269, -1), (707, -1), (153, -1)
        ],
        // The ocean.
        ["Beach"] =
        [
            (128, -1), (129, -1), (130, -1), (131, -1), (146, -1), (147, -1), (148, -1), (149, -1),
            (150, -1), (151, -1), (154, -1), (155, -1), (705, -1), (708, -1), (267, -1), (152, -1)
        ]
    };

    private static readonly Dictionary<string, int[]> AllSeasonMaps = new(StringComparer.Ordinal)
    {
        ["Woods"] = [734, 142, 143, 153],
        ["Sewer"] = [142, 157],
        ["BugLand"] = [796, 142, 157],
        ["WitchSwamp"] = [795, 143, 157],
        ["Desert"] = [164, 165],
        ["UndergroundMine"] = [156, 157]
    };

    private static readonly Lazy<Dictionary<string, string[]>> Lists = new(Build);

    /// <summary>The four season fields ("id zone id zone ..." or "-1"), as Data/Locations fields 4-7.</summary>
    internal static bool TryGet(string location, out string[] seasons) =>
        Lists.Value.TryGetValue(location, out seasons!);

    /// <summary>
    /// TV.getFishingInfo: the season's fish that do not bite all year, with where they are (getSanitizedFishingLocation: river,
    /// ocean, lake). Pages of four; what does not fill a page is left out, as in the original.
    /// </summary>
    internal static FishShowEntry[] Show(string season, Func<int, string> itemId)
    {
        int s = Array.IndexOf([Spring, Summer, Fall, Winter], season);
        var shown = new List<FishShowEntry>();
        foreach (var fish in FishTable.All)
        {
            if (fish.Seasons.Length == 4) continue;
            string[] places = new[] { "Town", "Beach", "Mountain", "Forest" }.Where(map => Lists.Value[map][s].Split(' ').Contains(fish.Id.ToString()))
                .Select(map => map switch { "Beach" => "ocean", "Mountain" => "lake", _ => "river" }).Distinct().ToArray();
            if (places.Length > 0) shown.Add(new FishShowEntry(itemId(fish.Id), fish.Times[0], fish.Times[1], fish.Weather, places));
        }
        return shown.Take(shown.Count / 4 * 4).ToArray();
    }

    private static Dictionary<string, string[]> Build()
    {
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string[] names = [Spring, Summer, Fall, Winter];
        foreach (var (map, fish) in SeasonalMaps)
        {
            var seasons = new string[4];
            for (int s = 0; s < 4; s++)
            {
                var pairs = fish.Where(entry => FishTable.TryGet(entry.Fish, out var data) &&
                        data.Seasons.Contains(names[s]))
                    .Select(entry => entry.Fish + " " + entry.Zone);
                string joined = string.Join(' ', pairs);
                seasons[s] = joined.Length == 0 ? "-1" : joined;
            }
            result[map] = seasons;
        }
        foreach (var (map, fish) in AllSeasonMaps)
        {
            string joined = string.Join(' ', fish.Select(id => id + " -1"));
            result[map] = [joined, joined, joined, joined];
        }
        return result;
    }
}

/// <summary>A line of the TV's fishing channel.</summary>
public sealed record FishShowEntry(string ItemId, int From, int To, string Weather, string[] Places);

/// <summary>One fish of Data/Fish (Fish.json): the fields getFish reads.</summary>
internal sealed record FishInfo(int Id, int Difficulty, string Motion, int MinSize, int MaxSize, int[] Times, string[] Seasons, string Weather,
    int MaxDepth, double SpawnMultiplier, double DepthMultiplier, int MinLevel);

/// <summary>Data/Fish as loaded from ContentData/Fish.json (crab-pot "trap" entries are not minigame fish).</summary>
internal static class FishTable
{
    private static readonly Lazy<Dictionary<int, FishInfo>> Fish = new(Load);

    internal static IEnumerable<FishInfo> All => Fish.Value.Values;

    internal static bool TryGet(int id, out FishInfo info) => Fish.Value.TryGetValue(id, out info!);

    /// <summary>A Data/Fish entry with a numeric difficulty: caught with the bobber bar (FishingRod.DoFunction).</summary>
    internal static bool IsMinigameFish(int id) => Fish.Value.ContainsKey(id);

    private static Dictionary<int, FishInfo> Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "Fish.json");
        var raw = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
            ?? new Dictionary<string, string>();
        var result = new Dictionary<int, FishInfo>();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var (key, value) in raw)
        {
            if (!int.TryParse(key, out int id)) continue;
            string[] f = value.Split('/');
            if (f.Length < 13 || !int.TryParse(f[1], out int difficulty)) continue; // "trap" = crab pot
            int[] times = f[5].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => int.Parse(t, inv)).ToArray();
            result[id] = new FishInfo(id, difficulty, f[2], int.Parse(f[3], inv), int.Parse(f[4], inv), times,
                f[6].Split(' ', StringSplitOptions.RemoveEmptyEntries), f[7],
                int.Parse(f[9], inv), double.Parse(f[10], inv), double.Parse(f[11], inv), int.Parse(f[12], inv));
        }
        return result;
    }
}
