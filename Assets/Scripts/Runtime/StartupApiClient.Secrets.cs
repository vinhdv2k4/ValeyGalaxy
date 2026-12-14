using System;
using System.Collections;

/// <summary>Trash cans, the Statue of Uncertainty, the Galaxy Sword and Old Master Cannoli (see SecretsView).</summary>
public sealed partial class StartupApiClient
{
    internal IEnumerator CheckTrashCan(int can, string witness, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/secrets/trash", new TrashBody
            { requestId = Guid.NewGuid().ToString(), can = can, witness = witness }, done);

    internal IEnumerator ForgetProfessions(int skill, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/secrets/dog-statue", new DogStatueBody { requestId = Guid.NewGuid().ToString(), skill = skill }, done);

    internal IEnumerator TakeGalaxySword(int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/secrets/galaxy-sword", new SecretItemBody { requestId = Guid.NewGuid().ToString(), slot = slot }, done);

    internal IEnumerator FeedCannoli(int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/secrets/cannoli", new SecretItemBody { requestId = Guid.NewGuid().ToString(), slot = slot }, done);

    [Serializable] private sealed class TrashBody { public string requestId, witness; public int can; }
    [Serializable] private sealed class DogStatueBody { public string requestId; public int skill; }
    [Serializable] private sealed class SecretItemBody { public string requestId; public int slot; }
}
