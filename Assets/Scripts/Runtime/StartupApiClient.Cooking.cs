using System;
using System.Collections;

/// <summary>The kitchen: cooking a recipe, opening the fridge, watching The Queen of Sauce.</summary>
public sealed partial class StartupApiClient
{
    internal IEnumerator Cook(string recipeName, int amount, string station, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/cook", new CookBody
            { requestId = Guid.NewGuid().ToString(), recipeName = recipeName, amount = amount, hold = true, station = station }, done);

    internal IEnumerator CraftItem(string recipeName, int amount, string station, bool stow,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/craft", new CraftItemBody
        {
            requestId = Guid.NewGuid().ToString(), recipeName = recipeName, amount = amount, hold = true, station = station,
            stow = stow
        }, done);

    /// <summary>The item on the cursor: "click", "take", "attach" or "shift" on a bag slot, "equip" on a target, "trash", "drop" or "stow".</summary>
    internal IEnumerator MoveHeldItem(string action, int slot, bool half, string target, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/held", new HeldBody
            { requestId = Guid.NewGuid().ToString(), action = action, slot = slot, half = half, target = target }, done);

    internal IEnumerator OpenMiniFridge(string objectId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/objects/mini-fridge", new MiniFridgeBody
            { requestId = Guid.NewGuid().ToString(), objectId = objectId }, done);

    internal IEnumerator ReadRecipeLetter(string npc, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/recipe-letter", new RecipeLetterBody { requestId = Guid.NewGuid().ToString(), npc = npc }, done);

    public IEnumerator OpenFridge(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/fridge", new KitchenBody { requestId = Guid.NewGuid().ToString() }, done);

    public IEnumerator WatchQueenOfSauce(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/cooking/queen-of-sauce", new KitchenBody { requestId = Guid.NewGuid().ToString() }, done);

    [Serializable] private sealed class CookBody
    {
        public string requestId, recipeName, station;
        public int amount;
        public bool hold;
    }

    [Serializable] private sealed class CraftItemBody
    {
        public string requestId, recipeName, station;
        public int amount;
        public bool hold, stow;
    }

    [Serializable] private sealed class HeldBody
    {
        public string requestId, action, target;
        public int slot;
        public bool half;
    }

    [Serializable] private sealed class MiniFridgeBody { public string requestId, objectId; }
    [Serializable] private sealed class RecipeLetterBody { public string requestId, npc; }

    [Serializable] private sealed class KitchenBody
    {
        public string requestId;
    }
}
