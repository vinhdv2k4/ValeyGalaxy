/// <summary>CraftingRecipe.getNameFromIndex for ingredients that stand for a category ("-5" = any egg, ...).</summary>
internal static class RecipeCategories
{
    internal static bool IsCategory(string token) => token.StartsWith('-');

    internal static string Label(string token) => token switch
    {
        "-1" => "Bất kỳ món nào",
        "-2" => "Khoáng vật bất kỳ",
        "-3" => "Rau củ bất kỳ",
        "-4" => "Cá bất kỳ",
        "-5" => "Trứng bất kỳ",
        "-6" => "Sữa bất kỳ",
        "-777" => "Hạt giống hoang dã (bất kỳ)",
        _ => "???"
    };
}
