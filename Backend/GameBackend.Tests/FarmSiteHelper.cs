/// <summary>
/// The Riverland farm starts with its own trees, weeds, stones, twigs and stumps (the map's Paths markers),
/// which stand in a building's way like in BuildableGameLocation.isBuildable. Tests that build on a spot
/// first cut them, as the farmer would.
/// </summary>
internal static class FarmSiteHelper
{
    /// <summary>Cuts the map's own debris on map tiles (x, y)-(x + width - 1, y + height - 1).</summary>
    public static void ClearMapDebris(PlayerProgress progress, int x, int y, int width, int height)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "FarmDebrisTiles.txt");
        foreach (string line in File.ReadAllLines(path))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts[0] is not ("maptree" or "mapsmall" or "mapclump")) continue;
            var values = parts.Skip(1).Select(int.Parse).ToArray();
            // A stump, log or boulder covers 2x2 tiles from its top-left marker.
            int reach = parts[0] == "mapclump" ? 1 : 0;
            for (int i = 0; i + 1 < values.Length; i += 2)
            {
                int tileX = values[i], tileY = values[i + 1];
                if (tileX + reach < x || tileX >= x + width || tileY + reach < y || tileY >= y + height) continue;
                string kind = parts[0] switch { "maptree" => "tree", "mapclump" => "boulder", _ => "stone" };
                // Natural resource rows sit one above the map row; a cut tree's stump is gone too.
                progress.NaturalResources[$"Farm:{tileX}:{tileY - 1}"] =
                    new NaturalResourceState("Farm", tileX, tileY - 1, kind, false, int.MaxValue, int.MaxValue);
            }
        }
    }
}
