using System;
using System.Collections;

/// <summary>Giant crop requests (FarmPestView).</summary>
public sealed partial class OnlineGameState
{
    internal void ChopGiantCrop(string giantCropId, Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Bạn cần đăng nhập."); return; }
        StartCoroutine(ChopGiantCropWithPresence(giantCropId, done));
    }

    // The server checks the farmer stands by the clump: push the position first.
    private IEnumerator ChopGiantCropWithPresence(string giantCropId, Action<string> done)
    {
        yield return PushPresence();
        yield return api.ChopGiantCrop(giantCropId, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done(error);
        });
    }

    internal void ReadRarecrowLetter(Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.ReadRarecrowLetter((snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done(error);
        }));
    }
}
