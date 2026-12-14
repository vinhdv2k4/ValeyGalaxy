using System;

/// <summary>Kitchen requests: cooking, the fridge and the Queen of Sauce recipe of the week.</summary>
public sealed partial class OnlineGameState
{
    /// <summary>Cooks one dish of a known recipe; done gets the error, or null.</summary>
    internal void Cook(string recipeName, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.Cook(recipeName, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>Makes sure the fridge exists on the server, then opens it in the chest menu.</summary>
    internal void OpenFridge(Action<string> done = null)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.OpenFridge((snapshot, error) =>
        {
            if (error == null)
            {
                ApplyResult(snapshot, null);
                chests?.OpenFridge(Snapshot?.cooking?.fridgeId);
            }
            done?.Invoke(error);
        }));
    }

    /// <summary>TV.getWeeklyRecipe: the farmer learns today's recipe; done gets the error, or null.</summary>
    internal void WatchQueenOfSauce(Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.WatchQueenOfSauce((snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }
}

/// <summary>Mirror of the server's CookingStatus.</summary>
[Serializable]
public sealed class OnlineCookingStatus
{
    public string[] known;
    public OnlineCollectionCount[] cooked;
    public string fridgeId;
    public string tvRecipe;

    public bool Knows(string recipe) => known != null && Array.IndexOf(known, recipe) >= 0;

    public int TimesCooked(int dish)
    {
        if (cooked == null) return 0;
        string key = dish.ToString();
        foreach (var entry in cooked) if (entry != null && entry.itemId == key) return entry.amount;
        return 0;
    }
}
