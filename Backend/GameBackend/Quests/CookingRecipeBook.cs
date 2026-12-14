using System.Text.Json;

/// <summary>A Data/CookingRecipes entry: what goes in (field 0, read as the original reads it) and the dish.</summary>
public sealed record CookingRecipe(string Name, int[] IngredientFields, int Output);

/// <summary>
/// Farmer.cookingRecipes as far as the server can tell: Fried Egg from the start, the recipes a
/// skill level teaches ("s Skill N", LevelUpMenu) and the ones a villager mails at N hearts
/// ("f Name N"). Recipes from the Queen of Sauce ("l N") and elsewhere ("null") are not learned here.
/// </summary>
public static class CookingRecipeBook
{
    private static readonly string[] SkillNames = { "Farming", "Fishing", "Foraging", "Mining", "Combat", "Luck" };

    private static readonly Lazy<(CookingRecipe Recipe, string Condition)[]> All = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "CookingRecipes.json");
        if (!File.Exists(path)) return [];
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();
        return data.Select(pair =>
        {
            string[] fields = pair.Value.Split('/');
            int[] ingredients = fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(value => int.TryParse(value, out int number) ? number : 0).ToArray();
            int output = int.TryParse(fields.Length > 2 ? fields[2].Split(' ')[0] : "", out int dish) ? dish : -1;
            return (new CookingRecipe(pair.Key, ingredients, output), fields.Length > 3 ? fields[3] : "null");
        }).ToArray();
    });

    /// <summary>Every entry of Data/CookingRecipes, in file order.</summary>
    public static IReadOnlyList<CookingRecipe> Every => All.Value.Select(entry => entry.Recipe).ToArray();

    /// <param name="skillLevel">Level of a skill by index (Farming 0 ... Luck 5).</param>
    /// <param name="friendship">Friendship points with a villager.</param>
    public static IReadOnlyList<CookingRecipe> Known(Func<int, int> skillLevel, Func<string, int> friendship) =>
        All.Value.Where(entry => Knows(entry.Condition, skillLevel, friendship)).Select(entry => entry.Recipe).ToArray();

    private static bool Knows(string condition, Func<int, int> skillLevel, Func<string, int> friendship)
    {
        string[] parts = condition.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        return parts[0] switch
        {
            "default" => true,
            "s" when parts.Length > 2 && int.TryParse(parts[2], out int level) =>
                Array.IndexOf(SkillNames, parts[1]) is int skill and >= 0 && skillLevel(skill) >= level,
            "f" when parts.Length > 2 && int.TryParse(parts[2], out int hearts) => friendship(parts[1]) >= hearts * 250,
            _ => false
        };
    }
}
