/// <summary>Something waiting in the farm cave: a mushroom in a box, or fruit the bats left.</summary>
public sealed record CaveItem(int X, int Y, string ItemId);

/// <summary>
/// The farm cave Demetrius fits out (FarmCave): six Mushroom Boxes that each grow one mushroom
/// overnight while empty, or fruit bats that leave fruit about the floor every morning.
/// </summary>
public static partial class GameStateEndpoints
{
    // FarmCave.setUpMushroomHouse.
    internal static readonly (int X, int Y)[] MushroomBoxes = { (4, 5), (6, 5), (8, 5), (4, 7), (6, 7), (8, 7) };

    /// <summary>
    /// The FarmCave map's open floor (Back tiles with nothing on the Buildings layer), inside the
    /// area FarmCave.DayUpdate drops fruit in (x 1-10, y 1-9).
    /// </summary>
    private static bool IsCaveFloor(int x, int y) =>
        y == 4 ? x is >= 4 and <= 8 : y is >= 5 and <= 9 && x is >= 2 and <= 10;

    /// <summary>A mushroom box or something lying there.</summary>
    private static bool CaveTileTaken(MilestoneProgress milestones, int x, int y) =>
        milestones.Cave == "mushrooms" && MushroomBoxes.Contains((x, y)) ||
        milestones.CaveItems.Any(item => item.X == x && item.Y == y);

    /// <summary>The morning after the choice and every morning after it.</summary>
    private static void CaveMorning(StateDocument doc, int day)
    {
        var progress = doc.Progress.Milestones;
        if (progress.Cave.Length == 0) return;
        var random = new Random(HashCode.Combine(doc.UserId, day, 0x5CA7E));
        if (progress.Cave == "mushrooms")
        {
            // Object.DayUpdate for a Mushroom Box (128): an empty box grows one.
            foreach (var (x, y) in MushroomBoxes)
            {
                if (progress.CaveItems.Any(item => item.X == x && item.Y == y)) continue;
                string mushroom = random.NextDouble() >= 0.025
                    ? random.NextDouble() >= 0.075
                        ? random.NextDouble() >= 0.09
                            ? random.NextDouble() >= 0.15 ? "object_404" : "object_420"
                            : "object_257"
                        : "object_281"
                    : "object_422";
                progress.CaveItems.Add(new CaveItem(x, y, mushroom));
            }
            return;
        }
        // FarmCave.DayUpdate with the fruit bats: while a 66% roll holds, one fruit on a clear
        // random tile; they stay until picked up.
        while (random.NextDouble() < 0.66)
        {
            int index = random.Next(5);
            string fruit = index switch
            {
                0 => "object_296", // Salmonberry
                1 => "object_396", // Spice Berry
                2 => "object_406", // Wild Plum
                3 => "object_410", // Blackberry
                _ => random.NextDouble() < 0.1 ? "object_613" : "object_" + random.Next(634, 639)
            };
            int x = random.Next(1, 11), y = random.Next(1, 10);
            if (IsCaveFloor(x, y) && !CaveTileTaken(progress, x, y) &&
                !doc.Progress.PlacedObjects.Any(item => item.Location == CaveLocation && item.X == x && item.Y == y))
                progress.CaveItems.Add(new CaveItem(x, y, fruit));
        }
    }

    /// <summary>
    /// Picking up what lies on one tile of the cave (Id "x,y"): a mushroom out of its box or a
    /// fruit off the floor, within arm's reach.
    /// </summary>
    private static string? HarvestCave(StateDocument doc, MilestoneRequest input, IItemCatalog items)
    {
        var progress = doc.Progress.Milestones;
        if (input.Location != "FarmCave" || progress.Cave.Length == 0)
            return "Hãy vào hang đã cải tạo để thu hoạch.";
        string[] parts = (input.Id ?? "").Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int x) || !int.TryParse(parts[1], out int y))
            return "Ô không hợp lệ.";
        if (!WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, "FarmCave", x + 0.5f, 0.5f - y, 2.5f))
            return "Hãy lại gần hơn.";
        var item = progress.CaveItems.Find(entry => entry.X == x && entry.Y == y);
        // Already picked (a repeated request): nothing more to give.
        if (item == null) return null;
        if (progress.Cave == "mushrooms")
        {
            // A machine's output: no quality roll and no experience.
            string? taken = GrantEventItem(doc, items, item.ItemId);
            if (taken != null) return taken;
        }
        else
        {
            // The bats' fruit is spawned forage (IsSpawnedObject), picked as forage is in
            // GameLocation.checkAction: Botanist iridium, else gold at Foraging / 30 and silver
            // at Foraging / 15; Gatherer a 20% chance of two; 7 Foraging experience.
            var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, x, y, item.ItemId));
            int foraging = GameProgression.LevelFromExperience(doc.SkillExperience[2]);
            int quality = doc.Progress.Professions.Contains(16) ? 4
                : random.NextDouble() < foraging / 30.0 ? 2
                : random.NextDouble() < foraging / 15.0 ? 1 : 0;
            int amount = doc.Progress.Professions.Contains(13) && random.NextDouble() < 0.2 ? 2 : 1;
            string? taken = GrantEventItem(doc, items, WithQuality(item.ItemId, quality), amount);
            if (taken != null) return taken;
            GainExperience(doc, 2, 7 * amount);
        }
        progress.CaveItems.Remove(item);
        progress.CaveHarvestDay = doc.GameDay;
        return null;
    }
}
