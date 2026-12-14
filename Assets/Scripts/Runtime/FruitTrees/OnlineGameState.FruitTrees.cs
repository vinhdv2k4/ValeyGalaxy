using System;
using System.Collections;

/// <summary>Fruit tree requests (FruitTreeView).</summary>
public sealed partial class OnlineGameState
{
    internal void FruitTreeAction(string action, string location, int x, int y, string itemId, string tool,
        Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Bạn cần đăng nhập."); return; }
        StartCoroutine(FruitTreeWithPresence(action, location, x, y, itemId, tool, done));
    }

    // The server checks the farmer stands by the tree: push the position first.
    private IEnumerator FruitTreeWithPresence(string action, string location, int x, int y, string itemId,
        string tool, Action<string> done)
    {
        yield return PushPresence();
        yield return api.FruitTree(action, location, x, y, itemId, tool, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done(error);
        });
    }
}
