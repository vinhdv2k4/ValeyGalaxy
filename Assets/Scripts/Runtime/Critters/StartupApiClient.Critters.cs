using System;
using System.Collections;

/// <summary>Critter endpoints: the seed a squirrel shakes from a tree.</summary>
public sealed partial class StartupApiClient
{
    [Serializable] private sealed class CritterTreeShakeBody { public string requestId, location; public int x, y, treeType; }

    internal IEnumerator CritterTreeShake(string location, int x, int y, int treeType,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/critters/tree-shake", new CritterTreeShakeBody
        {
            requestId = Guid.NewGuid().ToString(), location = location, x = x, y = y, treeType = treeType
        }, done);

    /// <summary>The farmer's own Tree.shake: the seed the tree has today, if any.</summary>
    internal IEnumerator TreeShake(string location, int x, int y, int treeType,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/trees/shake", new CritterTreeShakeBody
        {
            requestId = Guid.NewGuid().ToString(), location = location, x = x, y = y, treeType = treeType
        }, done);
}
