using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// The random night events of Utility.pickFarmEvent (the server picks one, Secrets.cs), played while
/// the screen is still black before waking; each ends black again so waking fades in as usual.
/// <list type="bullet">
/// <item>SoundInTheNightEvent: in the dark, a sound after 1.5 s ("Meteorite", "owl", "UFO" or the earthquake's
/// "thunder_small") and at 7 s a line about it. What it left (the meteorite, the Stone Owl, the Strange Capsule) is on
/// the farm.</item>
/// <item>WitchEvent: FarmNightFlyers.Witch; a Void Egg is in the coop.</item>
/// </list>
/// The crop fairy plays through CommunityRewardScenes (she also sets the fairy visit).
/// </summary>
internal sealed class FarmNightEvents : MonoBehaviour
{
    private static FarmNightEvents runner;
    private static int shownDay;

    private static OnlineGameState Online => LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();

    private static FarmNightEvents Runner()
    {
        if (runner != null) return runner;
        var go = new GameObject("FarmNightEvents");
        DontDestroyOnLoad(go);
        return runner = go.AddComponent<FarmNightEvents>();
    }

    /// <summary>Plays the morning's random night event once, if there is one.</summary>
    internal static IEnumerator PlayTonight()
    {
        var snapshot = Online?.Snapshot;
        var night = snapshot?.farmEvent;
        if (night == null || night.day != snapshot.gameDay || night.day <= 0 || shownDay == night.day) yield break;
        shownDay = night.day;
        switch (night.kind)
        {
            case "meteorite":
                yield return Runner().SoundInTheNight("Meteorite", "Đêm qua có một vật gì đó từ trên trời rơi xuống nông trại.");
                break;
            case "owl":
                // SoundInTheNightEvent(3): the hoot alone, no message.
                yield return Runner().SoundInTheNight("owl", null);
                break;
            case "capsule":
                yield return Runner().SoundInTheNight("UFO", "Đêm qua bạn nghe thấy một âm thanh rất lạ...");
                break;
            case "witch":
                yield return FarmNightFlyers.Witch(new Vector2Int(night.tileX, night.tileY));
                break;
            case "earthquake":
                yield return Runner().SoundInTheNight("thunder_small",
                    DailyEventAssets.Calendar.Find("earthquake")?.body ?? "Đêm qua có một trận động đất...");
                break;
        }
    }

    /// <summary>Admin panel: fades out and plays the night event just given (fairy included), then fades back in.</summary>
    internal static void Preview(MonoBehaviour host)
    {
        if (host != null) host.StartCoroutine(PreviewRoutine());
    }

    private static IEnumerator PreviewRoutine()
    {
        var locations = LocationManager.Instance;
        if (locations == null) yield break;
        yield return Fade(locations, 0f, 1f);
        shownDay = 0;
        yield return CommunityRewardScenes.PlayTonight();
        yield return Fade(locations, 1f, 0f);
        locations.SetCutsceneFade(0f, Color.black);
    }

    /// <summary>SoundInTheNightEvent.tickUpdate: the sound at 1.5 s, the words at 7 s; without any the night ends there.</summary>
    private IEnumerator SoundInTheNight(string cue, string message)
    {
        GameAudio.PlayMusic("none");
        yield return Wait(1.5f);
        GameAudio.Play(cue);
        yield return Wait(5.5f);
        if (message == null) yield break;
        NpcConversation.ShowNotice(message);
        while (NpcConversation.IsOpen) yield return null;
    }

    private static IEnumerator Fade(LocationManager locations, float from, float to)
    {
        for (float t = 0f; t < 0.5f; t += Time.unscaledDeltaTime)
        {
            locations.SetCutsceneFade(Mathf.Lerp(from, to, t / 0.5f), Color.black);
            yield return null;
        }
        locations.SetCutsceneFade(to, Color.black);
    }

    private static IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
    }
}
