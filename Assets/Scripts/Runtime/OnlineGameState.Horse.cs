using System;

/// <summary>The Stable's horse requests (see HorseWorld, HorseRider).</summary>
public sealed partial class OnlineGameState
{
    internal void NameHorse(string name, Action<string> done) =>
        SendHorse(done, callback => api.NameHorse(name, callback));

    internal void MountHorse(Action<string> done) => SendHorse(done, callback => api.MountHorse(callback));

    internal void DismountHorse(string location, float x, float y, int facing, Action<string> done) =>
        SendHorse(done, callback => api.DismountHorse(location, x, y, facing, callback));

    internal void HatHorse(int slot, Action<string> done) => SendHorse(done, callback => api.HatHorse(slot, callback));

    internal void FluteHorse(string location, int tileX, int tileY, Action<string> done) =>
        SendHorse(done, callback => api.FluteHorse(location, tileX, tileY, callback));

    private void SendHorse(Action<string> done,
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

/// <summary>GameSnapshot.Horse: the Stable's horse, where it stands (Unity world units) and who rides it.</summary>
[Serializable]
public sealed class OnlineHorse
{
    public bool exists, ridden;
    public string stableId, name, location, hat;
    public float x, y;
    public int facing;
}
