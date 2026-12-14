using System;
using System.Collections;

/// <summary>The Wizard's magical buildings, the Magic Ink and the totems (see WizardMagic).</summary>
public sealed partial class StartupApiClient
{
    internal IEnumerator BuildWizardBuilding(string kind, int x, int y, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/wizard/build", new WizardBuildBody
            { requestId = Guid.NewGuid().ToString(), kind = kind, x = x, y = y }, done);

    internal IEnumerator PickUpMagicInk(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/wizard/magic-ink", new WizardBody { requestId = Guid.NewGuid().ToString() }, done);

    internal IEnumerator UseTotem(int slot, string itemId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/totem/use", new TotemBody { requestId = Guid.NewGuid().ToString(), slot = slot, itemId = itemId }, done);

    [Serializable] private sealed class WizardBuildBody { public string requestId, kind; public int x, y; }
    [Serializable] private sealed class WizardBody { public string requestId; }
    [Serializable] private sealed class TotemBody { public string requestId, itemId; public int slot; }
}
