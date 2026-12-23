using System;

/// <summary>The Wizard's magical buildings, the Magic Ink and the totems (see WizardMagic).</summary>
public sealed partial class OnlineGameState
{
    internal void BuildWizardBuilding(string kind, int x, int y, Action<string> done) =>
        SendWizard(done, callback => api.BuildWizardBuilding(kind, StoredX(x), StoredY(y), callback));

    internal void PickUpMagicInk(Action<string> done) => SendWizard(done, callback => api.PickUpMagicInk(callback));

    internal void UseTotem(int slot, string itemId, Action<string> done) =>
        SendWizard(done, callback => api.UseTotem(slot, itemId, callback));

    private void SendWizard(Action<string> done,
        Func<Action<OnlineGameSnapshot, string>, System.Collections.IEnumerator> request)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(request((snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }
}
