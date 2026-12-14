using System;
using System.Collections;

/// <summary>Coop and barn equipment requests (see CoopEquipmentView).</summary>
public sealed partial class OnlineGameState
{
    internal void Incubate(string objectId, string itemId, Action<string> done) =>
        CoopRequest(api?.Incubate(objectId, itemId, PlacedObjectsView.MinuteOfDay(), Finish(done)), done);

    internal void HatchEgg(string objectId, string name, Action<string> done) =>
        CoopRequest(api?.Hatch(objectId, name, PlacedObjectsView.MinuteOfDay(), Finish(done)), done);

    internal void FillHopper(string buildingId, int amount, Action<string> done) =>
        CoopRequest(api?.FillHopper(buildingId, amount, Finish(done)), done);

    /// <summary>Makes sure the grabber's chest exists on the server, then opens it in the chest menu.</summary>
    internal void OpenAutoGrabber(string objectId, Action<string> done) =>
        CoopRequest(api?.OpenAutoGrabber(objectId, (snapshot, error) =>
        {
            if (error == null)
            {
                ApplyResult(snapshot, null);
                chests?.OpenRoomChest(objectId);
            }
            done?.Invoke(error);
        }), done);

    private Action<OnlineGameSnapshot, string> Finish(Action<string> done) => (snapshot, error) =>
    {
        if (error == null) ApplyResult(snapshot, null);
        done?.Invoke(error);
    };

    private void CoopRequest(IEnumerator request, Action<string> done)
    {
        if (request == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(request);
    }
}
