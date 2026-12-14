using UnityEngine;

/// <summary>
/// The Queen of Sauce on the farmhouse TV (TV.getWeeklyRecipe): the server picks today's recipe
/// (Sunday's week or Wednesday's rerun) and the farmer learns it while the show plays.
/// </summary>
internal static class QueenOfSauceShow
{
    private static string recipe;
    private static bool knewIt;

    /// <summary>Called when the channel starts: remembers the recipe and learns it on the server.</summary>
    internal static void Tune()
    {
        var online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        var cooking = online?.Snapshot?.cooking;
        recipe = cooking?.tvRecipe;
        knewIt = recipe != null && cooking.Knows(recipe);
        if (recipe == null || online == null) return;
        online.WatchQueenOfSauce(error =>
        {
            if (error != null) Debug.LogWarning("Queen of Sauce: " + error);
        });
    }

    /// <summary>The episode's second dialogue: the recipe of the week, learned or already known.</summary>
    internal static string Episode()
    {
        if (recipe == null) return "Hôm nay không có chương trình mới. Hẹn gặp lại vào Chủ nhật!";
        var online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        string dish = FarmhouseKitchen.RecipeDisplayName(online, recipe);
        // TV.cs.13151 / 13153.
        return $"Hôm nay chúng ta sẽ cùng nấu món {dish}! " +
               (knewIt ? $"Bạn đã biết cách nấu {dish} rồi." : $"Bạn đã học được công thức {dish}!");
    }
}
