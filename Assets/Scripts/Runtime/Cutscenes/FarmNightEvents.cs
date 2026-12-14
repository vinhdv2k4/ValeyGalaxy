using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// The random night events of Utility.pickFarmEvent (the server picks one, Secrets.cs), played while
/// the screen is still black before waking; each ends black again so waking fades in as usual.
/// <list type="bullet">
/// <item>SoundInTheNightEvent: in the dark, a sound after 1.5 s ("Meteorite", "owl" or "UFO") and a
/// line about it. What it left (the meteorite, the Stone Owl, the Strange Capsule) is on the farm.</item>
/// <item>WitchEvent: the farm at midnight, the witch flies in from the right to the coop, casts her
/// spell (75 lime and violet sparks, "debuffSpell"), cackles and flies off; a Void Egg is inside.</item>
/// </list>
/// The crop fairy plays through CommunityRewardScenes (she also sets the fairy visit).
/// </summary>
internal sealed class FarmNightEvents : MonoBehaviour
{
    // The witch in Cursors: two 34x29 frames, one under the other.
    private static readonly RectInt WitchFrame = new(277, 1886, 34, 29);
    private const int NightTime = 2400;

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
                yield return Runner().Witch(night);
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

    private IEnumerator SoundInTheNight(string cue, string message)
    {
        GameAudio.PlayMusic("none");
        yield return Wait(1.5f);
        GameAudio.Play(cue);
        yield return Wait(message == null ? 2.5f : 1f);
        if (message == null) yield break;
        NpcConversation.ShowNotice(message);
        while (NpcConversation.IsOpen) yield return null;
    }

    private IEnumerator Witch(OnlineFarmEvent night)
    {
        var locations = LocationManager.Instance;
        Action restore = locations?.ShowCutaway("Farm", hideFarmer: true);
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (restore == null || cursors == null)
        {
            restore?.Invoke();
            NpcConversation.ShowNotice("Đêm qua có một bóng đen bay ngang qua chuồng gà...");
            while (NpcConversation.IsOpen) yield return null;
            yield break;
        }
        var location = locations.CurrentLocation;
        Sprite[] frames =
        {
            AtlasSprites.FromTop(cursors, WitchFrame, new Vector2(0f, 1f), 16f),
            AtlasSprites.FromTop(cursors, new RectInt(WitchFrame.x, WitchFrame.y + 29, 34, 29), new Vector2(0f, 1f), 16f)
        };
        GameObject witch = null;
        Transform focus = null;
        try
        {
            WorldLightingController.SetCutsceneOutdoorTime(NightTime);
            // The view centres on the coop, three tiles above its top.
            Vector3 coop = location.TileCenter(night.tileX, night.tileY);
            focus = new GameObject("Witch camera").transform;
            focus.position = coop + new Vector3(2.5f, 3f, 0f);
            locations.SetCutsceneCameraTarget(focus);
            locations.SnapCutsceneCamera();
            GameAudio.PlayMusic("nightTime");
            yield return Fade(locations, 1f, 0f);

            witch = new GameObject("Witch");
            var renderer = witch.AddComponent<SpriteRenderer>();
            renderer.sprite = frames[0];
            renderer.sortingOrder = WorldSortOrder.LayerFront + 40;
            var glow = WorldLightingController.CreateFurnitureLight(witch.transform, "Witch light", new Color(0.8f, 1f, 0.4f), 2.5f);
            glow.transform.localPosition = new Vector3(1f, -1f, 0f);
            glow.intensity = 0.6f;
            // witchPosition: a screen to the right, one tile above the building; 0.4 px/ms is 6.25 tiles/s.
            float y = coop.y + 1f;
            float stopX = coop.x + 1.5f;
            Vector3 at = new(focus.position.x + 12f, y, 0f);
            witch.transform.position = at;
            float cackleAt = 3.2f;
            float t = 0f;
            for (; at.x > stopX; t += Time.unscaledDeltaTime)
            {
                if (t >= 2f) at.x -= 6.25f * Time.unscaledDeltaTime;
                at.y = y + Mathf.Cos(t * Mathf.PI * 1.95f) * 0.08f;
                witch.transform.position = at;
                if (t >= cackleAt && cackleAt > 0f) { GameAudio.Play("cacklingWitch"); cackleAt = -1f; }
                yield return null;
            }
            // She hovers: 2 s, the spell frame with sparks, 2 s, back, a cackle 2.5 s later.
            for (float hover = 0f; hover < 4f; hover += Time.unscaledDeltaTime)
            {
                if (hover >= 2f && renderer.sprite == frames[0] && hover < 2.1f)
                {
                    renderer.sprite = frames[1];
                    GameAudio.Play("debuffSpell");
                    for (int i = 0; i < 75; i++)
                        SheetAnimationEffect.Play(at + new Vector3(0.125f + UnityEngine.Random.Range(-0.4f, 0.4f), -1.25f, 0f), 10, 8, 0.05f,
                            UnityEngine.Random.value < 0.5f ? new Color(0.2f, 1f, 0.2f) : new Color(0.58f, 0f, 0.83f),
                            delaySeconds: i * 0.03f, scale: 0.5f);
                }
                at.y = y + Mathf.Cos((t + hover) * Mathf.PI * 1.95f) * 0.08f;
                witch.transform.position = at;
                yield return null;
            }
            renderer.sprite = frames[0];
            yield return Wait(2.5f);
            GameAudio.Play("cacklingWitch");
            yield return Wait(1f);
            // Off to the left, bobbing faster, until she is out of view.
            for (float leave = 0f; leave < 3.5f; leave += Time.unscaledDeltaTime)
            {
                at.x -= 6.25f * Time.unscaledDeltaTime;
                at.y = y + Mathf.Cos(leave * Mathf.PI * 3.9f) * 0.15f;
                witch.transform.position = at;
                yield return null;
            }
            GameAudio.PlayMusic("none");
            yield return Fade(locations, 0f, 1f);
            NpcConversation.ShowNotice("Đêm qua một mụ phù thủy đã bay ngang qua nông trại... Hình như bà ta đã để lại thứ gì đó trong chuồng gà.");
            while (NpcConversation.IsOpen) yield return null;
        }
        finally
        {
            if (witch != null) Destroy(witch);
            if (focus != null) Destroy(focus.gameObject);
            locations.SetCutsceneFade(1f, Color.black);
            WorldLightingController.SetCutsceneOutdoorTime(null);
            restore();
        }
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
