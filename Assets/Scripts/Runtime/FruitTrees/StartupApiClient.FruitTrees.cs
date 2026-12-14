using System;
using System.Collections;

/// <summary>Fruit tree endpoints: plant a sapling, shake a tree, chop it.</summary>
public sealed partial class StartupApiClient
{
    [Serializable] private sealed class FruitTreeBody { public string requestId, location, itemId, tool; public int x, y; }

    internal IEnumerator FruitTree(string action, string location, int x, int y, string itemId, string tool,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/fruit-trees/" + action, new FruitTreeBody
        {
            requestId = Guid.NewGuid().ToString(), location = location, x = x, y = y, itemId = itemId, tool = tool
        }, done);
}
