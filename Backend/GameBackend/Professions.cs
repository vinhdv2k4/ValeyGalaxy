using System.Globalization;

/// <summary>
/// Skill professions (LevelUpMenu: skill * 6 + 0/1 at level 5, + 2/3 or 4/5 at level 10) and the sale
/// bonuses they give (Object.getPriceAfterMultipliers).
/// </summary>
public static partial class GameStateEndpoints
{
    private static void MapProfessions(WebApplication app)
    {
        app.MapPost("/api/game/profession", async (HttpRequest request, ProfessionRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ChooseProfession(doc, input)));
        app.MapPost("/api/game/levelup", async (HttpRequest request, LevelUpRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => FinishLevelUp(doc, input)));
    }

    /// <summary>
    /// LevelUpMenu.okButtonClicked: the night's screen for a level is closed (RemoveLevelFromLevelList).
    /// Levels 5 and 10 close only by choosing a profession.
    /// </summary>
    private static string? FinishLevelUp(StateDocument doc, LevelUpRequest input)
    {
        var pending = new PendingLevel(input.Skill, input.Level);
        // Already closed (a retried request): nothing to do.
        if (!doc.Progress.NewLevels.Contains(pending)) return null;
        if (input.Level is 5 or 10) return "Hãy chọn một nghề để tiếp tục.";
        doc.Progress.NewLevels.RemoveAll(level => level == pending);
        return null;
    }

    private static string? ChooseProfession(StateDocument doc, ProfessionRequest input)
    {
        if (input.Skill is < 0 or > 4 || input.Level is not (5 or 10)) return "Nghề không hợp lệ.";
        if (GameProgression.LevelFromExperience(doc.SkillExperience[input.Skill]) < input.Level)
            return "Bạn chưa đạt cấp này.";
        var chosen = doc.Progress.Professions;
        int first = input.Skill * 6;
        int[] options;
        if (input.Level == 5) options = [first, first + 1];
        else if (chosen.Contains(first)) options = [first + 2, first + 3];
        else if (chosen.Contains(first + 1)) options = [first + 4, first + 5];
        else return "Hãy chọn nghề cấp 5 trước.";
        // A retried or repeated choice for the same level is a no-op; a different one is refused.
        if (options.Any(chosen.Contains)) return chosen.Contains(input.Profession) ? null : "Bạn đã chọn nghề cho cấp này.";
        if (!options.Contains(input.Profession)) return "Nghề không hợp lệ.";
        chosen.Add(input.Profession);
        // LevelUpMenu: picking a profession closes that level's screen.
        doc.Progress.NewLevels.RemoveAll(level => level.Skill == input.Skill && level.Level == input.Level);
        return null;
    }

    // Object.getPriceAfterMultipliers' Rancher test also matches by English name: Mayonnaise (306, 307, 308,
    // 807), Cheese (424, 426 and the Cheese Cauli. dish 197), Cloth (428), Wool (440).
    private static readonly HashSet<int> RancherByName = [197, 306, 307, 308, 424, 426, 428, 440, 807];
    // Fruit (-79) that is only ever spawned forage (isSpawnedObject), which gets no Tiller bonus: Coconut,
    // Cactus Fruit, Spice Berry, Wild Plum, Crystal Fruit. Bush berries (Salmonberry, Blackberry) are not spawned.
    private static readonly HashSet<int> SpawnedFruit = [88, 90, 396, 406, 414];

    /// <summary>Data/ObjectInformation's category of an object index (0 when unknown).</summary>
    private static int ObjectCategoryOf(int index) =>
        index >= 0 && GameObjectData.TryGet(index, out var info) ? info.Category : 0;

    /// <summary>The Data/ObjectInformation index behind an item id, or -1.</summary>
    internal static int ObjectIndex(string itemId, IItemCatalog catalog)
    {
        string id = itemId;
        int cut = id.IndexOfAny(['@', '#']);
        if (cut > 0) id = id[..cut];
        foreach (string prefix in new[] { "object_", "fish_" })
            if (id.StartsWith(prefix, StringComparison.Ordinal) &&
                int.TryParse(id.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
                return parsed;
        return catalog.TryGet(id, out var item) ? item.ObjectIndex : -1;
    }

    /// <summary>
    /// Object.getPriceAfterMultipliers for this farmer's professions, by Data/ObjectInformation category:
    /// Rancher x1.2 (-5 eggs, -6 milk, -18 animal goods and the name matches), Tiller x1.1 (-75, -80, -79 not
    /// spawned), Artisan x1.4 (-26), Fisher x1.25 or Angler x1.5 (-4), Tapper x1.25 (-27), Blacksmith x1.5
    /// (bars 334-337 and 910), Gemologist x1.3 (-2 gems, -12 minerals). Forester changes nothing there.
    /// </summary>
    private static float ProfessionPriceMultiplier(StateDocument doc, string itemId, IItemCatalog catalog)
    {
        var professions = doc.Progress.Professions;
        if (professions.Count == 0) return 1f;
        int index = ObjectIndex(itemId, catalog);
        int category = ObjectCategoryOf(index);
        if (category == 0 && index < 0 && catalog.TryGet(itemId, out var item) && item.Category == "Fish") category = -4;
        float multiplier = 1f;
        if (professions.Contains(0) && (RancherByName.Contains(index) || category is -5 or -6 or -18))
            multiplier *= 1.2f;
        if (professions.Contains(1) && (category is -75 or -80 || category == -79 && !SpawnedFruit.Contains(index)))
            multiplier *= 1.1f;
        if (professions.Contains(4) && category == -26) multiplier *= 1.4f;
        if (professions.Contains(6) && category == -4) multiplier *= professions.Contains(8) ? 1.5f : 1.25f;
        if (professions.Contains(15) && category == -27) multiplier *= 1.25f;
        if (professions.Contains(20) && index is >= 334 and <= 337 or 910) multiplier *= 1.5f;
        if (professions.Contains(23) && category is -2 or -12) multiplier *= 1.3f;
        return multiplier;
    }

    /// <summary>Object.sellToStorePrice: profession bonuses, truncated like the original; Cranberry Seeds (493) sell at half.</summary>
    private static int SalePrice(StateDocument doc, ItemDefinition item, IItemCatalog catalog)
    {
        float price = item.SellPrice * ProfessionPriceMultiplier(doc, item.Id, catalog);
        int index = ObjectIndex(item.Id, catalog);
        if (index == 493) price /= 2f;
        // Object.getPriceAfterMultipliers: with "Bear's Knowledge" Salmonberries and Blackberries sell for three times as much.
        if (index is 296 or 410 && doc.Progress.Milestones.Seen.Contains(BearEvent)) price *= 3f;
        // Anything worth something sells for at least 1g.
        return price > 0f ? (int)Math.Max(1f, price) : 0;
    }
}

public sealed record ProfessionRequest(Guid RequestId, int Skill, int Level, int Profession);
public sealed record LevelUpRequest(Guid RequestId, int Skill, int Level);
