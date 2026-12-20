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
        }).Where(entry => entry.Item1.Output >= 0).ToArray();
    });

    /// <summary>Every entry of Data/CookingRecipes, in file order; 1.6's Moss Soup (no item number) is none of them.</summary>
    public static IReadOnlyList<CookingRecipe> Every => All.Value.Select(entry => entry.Recipe).ToArray();

    /// <summary>The villagers who mail recipes ("f Name Hearts").</summary>
    public static IReadOnlyList<string> Friends => FriendEntries.Value.Select(entry => entry.Npc).Distinct().ToArray();

    /// <summary>A villager's recipes and the hearts they ask for, in file order.</summary>
    public static IEnumerable<(string Recipe, int Hearts)> FriendRecipes(string npc) =>
        FriendEntries.Value.Where(entry => entry.Npc == npc).Select(entry => (entry.Recipe, entry.Hearts));

    private static readonly Lazy<(string Npc, string Recipe, int Hearts)[]> FriendEntries = new(() => All.Value
        .Select(entry => (entry.Recipe, Parts: entry.Condition.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
        .Where(entry => entry.Parts.Length > 2 && entry.Parts[0] == "f" && int.TryParse(entry.Parts[2], out _))
        .Select(entry => (entry.Parts[1], entry.Recipe.Name, int.Parse(entry.Parts[2]))).ToArray());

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
