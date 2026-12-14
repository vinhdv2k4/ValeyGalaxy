using System;
using UnityEngine;

/// <summary>
/// AnimalHouse.resetSharedState: on entering a coop or barn whose incubator egg is ready, the egg
/// hatches with a message ("…/message/animalNaming") and the farmer names the baby like a bought
/// animal; if the building is full a message says so once per visit
/// (Strings\Locations:AnimalHouse_Incubator_HouseFull). The Strings file is not in the project,
/// so the lines are written here.
/// </summary>
internal sealed class IncubatorHatchPrompt : MonoBehaviour
{
    private enum Step { Idle, Message, Naming, Sending }

    private const float CheckSeconds = 0.5f;
    private GameLocation map;
    private Step step;
    private string objectId;
    private bool fullShown, declined;
    private float nextCheck;

    internal static void Attach(GameLocation location)
    {
        if (location == null || location.GetComponent<IncubatorHatchPrompt>() != null) return;
        location.gameObject.AddComponent<IncubatorHatchPrompt>().map = location;
    }

    /// <summary>Strings\Locations:AnimalHouse_Incubator_Hatch_*.</summary>
    private static string HatchMessage(string egg) => egg switch
    {
        "object_107" => "Quả trứng khủng long đã nở!",
        "object_289" => "Quả trứng đà điểu đã nở!",
        "object_305" => "Quả trứng hư không đã nở!",
        "object_442" => "Quả trứng vịt đã nở!",
        "object_928" => "Quả trứng vàng đã nở!",
        _ => "Quả trứng đã nở!"
    };

    private void Update()
    {
        if (map == null || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + CheckSeconds;
        bool here = LocationManager.Instance?.CurrentLocation == map;
        if (!here)
        {
            // A new visit shows the messages again.
            fullShown = declined = false;
            if (step != Step.Sending) step = Step.Idle;
            return;
        }
        var online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        if (online?.Snapshot == null) return;
        switch (step)
        {
            case Step.Idle:
                if (!declined && !NpcConversation.IsOpen) TryStart(online);
                break;
            case Step.Message:
                if (NpcConversation.IsOpen) break;
                step = Step.Naming;
                NpcConversation.ShowTextEntry("Đặt tên cho vật nuôi:", RandomName.Next(), name => Submit(online, name));
                break;
            case Step.Naming:
                // Closed without a name: ask again on the next visit.
                if (!NpcConversation.IsOpen) { step = Step.Idle; declined = true; }
                break;
        }
    }

    private void TryStart(OnlineGameState online)
    {
        var snapshot = online.Snapshot;
        string buildingId = FarmRanchAssets.BuildingId(map.LocationName);
        OnlineRanchHome home = buildingId == null ? null : Array.Find(snapshot.ranchHomes ?? Array.Empty<OnlineRanchHome>(),
            item => item.id == buildingId);
        if (home == null) return;
        long now = (long)snapshot.gameDay * 1440 + PlacedObjectsView.MinuteOfDay();
        OnlinePlacedObject ready = Array.Find(snapshot.placedObjects ?? Array.Empty<OnlinePlacedObject>(), item =>
            item.location == map.LocationName && CoopEquipmentView.IsIncubator(item.itemId) &&
            !string.IsNullOrEmpty(item.variant) && now >= item.readyAt);
        if (ready == null) return;
        int animals = 0;
        foreach (OnlineRanchAnimal animal in snapshot.ranchAnimals ?? Array.Empty<OnlineRanchAnimal>())
            if (animal.home == home.id) animals++;
        if (animals >= home.capacity)
        {
            if (fullShown) return;
            fullShown = true;
            NpcConversation.ShowNotice("Chuồng đã đầy nên trứng trong máy ấp chưa thể nở.");
            return;
        }
        objectId = ready.id;
        step = Step.Message;
        NpcConversation.ShowNotice(HatchMessage(ready.variant));
    }

    private void Submit(OnlineGameState online, string name)
    {
        step = Step.Sending;
        online.HatchEgg(objectId, name, error =>
        {
            step = Step.Idle;
            if (error != null)
            {
                // A taken name: the next check asks again (Idle shows the message once more).
                NpcConversation.ShowNotice(error);
            }
        });
    }
}
