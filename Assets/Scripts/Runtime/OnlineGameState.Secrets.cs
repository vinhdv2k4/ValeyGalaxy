using System;

/// <summary>Requests for the valley's secrets (SecretsView); each one is sent from where the farmer stands.</summary>
public sealed partial class OnlineGameState
{
    internal void CheckTrashCan(int can, string witness, Action<string> done) =>
        SendSecret(api?.CheckTrashCan(can, witness, (snapshot, error) => { ApplyResult(snapshot, error); done(error); }), done);

    internal void ForgetProfessions(int skill, Action<string> done) =>
        SendSecret(api?.ForgetProfessions(skill, (snapshot, error) => { ApplyResult(snapshot, error); done(error); }), done);

    internal void TakeGalaxySword(int slot, Action<string> done) =>
        SendSecret(api?.TakeGalaxySword(slot, (snapshot, error) => { ApplyResult(snapshot, error); done(error); }), done);

    internal void FeedCannoli(int slot, Action<string> done) =>
        SendSecret(api?.FeedCannoli(slot, (snapshot, error) => { ApplyResult(snapshot, error); done(error); }), done);

    private void SendSecret(System.Collections.IEnumerator request, Action<string> done)
    {
        if (request == null || Snapshot == null) { done("Chưa đăng nhập."); return; }
        StartCoroutine(AtCurrentSpot(request));
    }

    /// <summary>A one-time secret already found ("galaxySword", "CF_Statue").</summary>
    internal bool HasFoundSecret(string flag) => Snapshot?.secretFlags != null && Array.IndexOf(Snapshot.secretFlags, flag) >= 0;
}
