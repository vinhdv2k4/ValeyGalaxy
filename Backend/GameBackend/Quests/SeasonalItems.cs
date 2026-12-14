/// <summary>Utility.possibleCropsAtThisTime and Utility.getRandomItemFromSeason (forQuest).</summary>
public static class SeasonalItems
{
    public static List<int> PossibleCrops(QuestContext context, bool firstWeek)
    {
        List<int> early, all;
        switch (context.Season)
        {
            case "spring":
                early = [24, 192];
                if (context.Year > 1) early.Add(250);
                if (context.CcVault) early.Add(248);
                all = [190, 188];
                if (context.CcVault) all.Add(252);
                all.AddRange(early);
                break;
            case "summer":
                early = [264, 262, 260];
                all = [254, 256];
                if (context.Year > 1) early.Add(266);
                if (context.CcVault) all.AddRange([258, 268]);
                all.AddRange(early);
                break;
            case "fall":
                early = [272, 278];
                all = [270, 276, 280];
                if (context.Year > 1) all.Add(274);
                if (context.CcVault)
                {
                    early.Add(284);
                    all.Add(282);
                }
                all.AddRange(early);
                break;
            default:
                return [];
        }
        return firstWeek ? early : all;
    }

    /// <summary>
    /// A random item for a quest: the season's goods, plus (six times in ten, per recipe) the dishes
    /// whose every ingredient field is already on the list, a crop of the season, or a category.
    /// </summary>
    public static int RandomItemFromSeason(QuestContext context, int seedAddition)
    {
        var random = new Random(context.Seed + context.DaysPlayed + seedAddition);
        var items = new List<int> { 68, 66, 78, 80, 86, 152, 167, 153, 420 };
        if (context.DeepestMineLevel > 40) items.AddRange([62, 70, 72, 84, 422]);
        if (context.DeepestMineLevel > 80) items.AddRange([64, 60, 82]);
        if (context.CcVault) items.AddRange([88, 90, 164, 165]);
        if (context.KnowsFurnace) items.AddRange([334, 335, 336, 338]);
        items.AddRange(context.Season switch
        {
            "spring" => new[] { 16, 18, 20, 22, 129, 131, 132, 136, 137, 142, 143, 145, 147, 148, 152, 167, 267 },
            "summer" => new[] { 128, 130, 132, 136, 138, 142, 144, 145, 146, 149, 150, 155, 396, 398, 402, 267 },
            "fall" => new[] { 404, 406, 408, 410, 129, 131, 132, 136, 137, 139, 140, 142, 143, 148, 150, 154, 155, 269 },
            _ => new[] { 412, 414, 416, 418, 130, 131, 132, 136, 140, 141, 144, 146, 147, 150, 151, 154, 269 }
        });
        foreach (var recipe in context.CookingRecipes)
        {
            if (random.NextDouble() < 0.4) continue;
            var crops = PossibleCrops(context, context.DayOfMonth <= 7);
            // The original checks every number in the ingredient field, amounts included.
            bool cookable = recipe.IngredientFields.All(value =>
                items.Contains(value) || value < 0 && value != -5 && value != -6 || crops.Contains(value));
            if (cookable) items.Add(recipe.Output);
        }
        return items[random.Next(items.Count)];
    }
}
