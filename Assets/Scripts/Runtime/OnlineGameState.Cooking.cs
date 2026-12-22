using System;

/// <summary>Kitchen requests: cooking, the fridge and the Queen of Sauce recipe of the week.</summary>
public sealed partial class OnlineGameState
{
    /// <summary>Cooks a known recipe onto the cursor, in the kitchen or at a Cookout Kit; done gets the error, or null.</summary>
    internal void Cook(string recipeName, int amount, string station, Action<string> done) =>
        CoopRequest(api?.Cook(recipeName, amount, station, Finish(done)), done);

    /// <summary>Crafts a known recipe onto the cursor, with the chests around a Workbench when one is in use.</summary>
    internal void Craft(string recipeName, int amount, string station, bool stow, Action<string> done) =>
        CoopRequest(api?.CraftItem(recipeName, amount, station, stow, Finish(done)), done);

    internal void MoveHeldItem(string action, int slot, bool half, Action<string> done, string target = null) =>
        CoopRequest(api?.MoveHeldItem(action, slot, half, target, Finish(done)), done);

    /// <summary>LetterViewerMenu: the recipe in a villager's letter is learned as it is read.</summary>
    internal void ReadRecipeLetter(string npc, Action<string> done) =>
        CoopRequest(api?.ReadRecipeLetter(npc, Finish(done)), done);

    /// <summary>Makes sure the Mini-Fridge's chest exists on the server, then opens it in the chest menu.</summary>
    internal void OpenMiniFridge(string objectId, Action<string> done) =>
        CoopRequest(api?.OpenMiniFridge(objectId, (snapshot, error) =>
        {
            if (error == null)
            {
                ApplyResult(snapshot, null);
                chests?.OpenRoomChest(objectId, "doorCreak");
            }
            done?.Invoke(error);
        }), done);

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
    /// <summary>Villagers whose recipe letter waits in the mailbox ("Emily", or "KrobusCrafting").</summary>
    public string[] letters;

    public bool Knows(string recipe) => known != null && Array.IndexOf(known, recipe) >= 0;

    public int TimesCooked(int dish)
    {
        if (cooked == null) return 0;
        string key = dish.ToString();
        foreach (var entry in cooked) if (entry != null && entry.itemId == key) return entry.amount;
        return 0;
    }
}

/// <summary>Mirror of the server's CraftingStatus.</summary>
[Serializable]
public sealed class OnlineCraftingStatus
{
    public string[] known;
    public OnlineCollectionCount[] made;
    public OnlineStack held;

    /// <summary>CraftingPage.heldItem, or null.</summary>
    internal OnlineStack Held => held != null && held.amount > 0 && !string.IsNullOrEmpty(held.itemId) ? held : null;

    /// <summary>Farmer.craftingRecipes[name]: items made of the recipe.</summary>
    internal int TimesMade(string recipe) =>
        Array.Find(made ?? Array.Empty<OnlineCollectionCount>(), entry => entry?.itemId == recipe)?.amount ?? 0;
}
