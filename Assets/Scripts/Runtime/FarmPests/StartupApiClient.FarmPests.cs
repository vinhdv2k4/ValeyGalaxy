using System;
using System.Collections;

/// <summary>Giant crop endpoint: one axe swing at a giant crop.</summary>
public sealed partial class StartupApiClient
{
    [Serializable] private sealed class GiantCropChopBody { public string requestId, giantCropId; }

    internal IEnumerator ChopGiantCrop(string giantCropId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/farm/giant-crop/chop", new GiantCropChopBody
            { requestId = Guid.NewGuid().ToString(), giantCropId = giantCropId }, done);

    [Serializable] private sealed class RarecrowLetterBody { public string requestId; }

    internal IEnumerator ReadRarecrowLetter(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/farm/rarecrow-letter/read", new RarecrowLetterBody { requestId = Guid.NewGuid().ToString() }, done);
}
