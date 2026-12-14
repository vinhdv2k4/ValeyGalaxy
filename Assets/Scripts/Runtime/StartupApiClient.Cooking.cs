using System;
using System.Collections;

/// <summary>The kitchen: cooking a recipe, opening the fridge, watching The Queen of Sauce.</summary>
public sealed partial class StartupApiClient
{
    public IEnumerator Cook(string recipeName, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/cook", new CookBody { requestId = Guid.NewGuid().ToString(), recipeName = recipeName }, done);

    public IEnumerator OpenFridge(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/fridge", new KitchenBody { requestId = Guid.NewGuid().ToString() }, done);

    public IEnumerator WatchQueenOfSauce(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/cooking/queen-of-sauce", new KitchenBody { requestId = Guid.NewGuid().ToString() }, done);

    [Serializable] private sealed class CookBody
    {
        public string requestId, recipeName;
    }

    [Serializable] private sealed class KitchenBody
    {
        public string requestId;
    }
}
