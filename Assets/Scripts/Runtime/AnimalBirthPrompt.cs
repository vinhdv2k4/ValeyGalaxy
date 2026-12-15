using UnityEngine;

/// <summary>
/// AnimalBirthEvent (Utility.pickPersonalFarmEvent, picked on the server: FarmAnimals.AnimalBirthNight):
/// "During the night, {parent} gave birth to a baby {type}!" then the NamingMenu for the baby. The
/// birth waits in the snapshot (pendingBirth) until the farmer names it; closing the box asks again later.
/// </summary>
internal sealed class AnimalBirthPrompt : MonoBehaviour
{
    private static AnimalBirthPrompt instance;
    private float nextPoll;
    private string announced;
    private bool pending;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        var go = new GameObject("AnimalBirthPrompt");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<AnimalBirthPrompt>();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextPoll) return;
        nextPoll = Time.unscaledTime + 0.5f;
        if (pending || NpcConversation.IsOpen) return;
        var online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        var birth = online?.Snapshot?.pendingBirth;
        if (birth == null || string.IsNullOrEmpty(birth.parent))
        {
            announced = null;
            return;
        }
        string key = birth.parent + ":" + birth.day;
        if (announced != key)
        {
            announced = key;
            OnlineRanchAnimal parent = FarmRanchView.Latest(birth.parent);
            string species = FarmRanchAssets.Species(parent?.species)?.name ?? "vật nuôi";
            NpcConversation.ShowNotice($"Trong đêm, {parent?.name ?? "vật nuôi của bạn"} đã sinh một bé {species.ToLowerInvariant()}!");
            return;
        }
        NpcConversation.ShowTextEntry("Đặt tên cho vật nuôi:", RandomName.Next(), name =>
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0) return;
            pending = true;
            online.NameNewborn(name, error =>
            {
                pending = false;
                if (error != null)
                {
                    NpcConversation.ShowNotice(error);
                }
            });
        });
    }
}
