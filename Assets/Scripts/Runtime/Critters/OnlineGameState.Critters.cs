using System.Collections;

/// <summary>What ambient critters shake loose (AmbientCritters): the server decides and drops it on the ground.</summary>
public sealed partial class OnlineGameState
{
    /// <summary>A squirrel shook the grown tree at the tile (Tree.shake); refusals are silent.</summary>
    internal void CritterTreeShake(string location, int x, int y, int treeType)
    {
        if (api == null || Snapshot == null) return;
        StartCoroutine(CritterTreeShakeWithPresence(location, x, y, treeType));
    }

    // The server checks the farmer is in sight of the tree: push the position first.
    private IEnumerator CritterTreeShakeWithPresence(string location, int x, int y, int treeType)
    {
        yield return PushPresence();
        yield return api.CritterTreeShake(location, x, y, treeType, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
        });
    }
}
