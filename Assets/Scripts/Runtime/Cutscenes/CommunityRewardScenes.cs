using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The night events shown while the farmer sleeps, before they wake (Utility.pickFarmEvent): the
/// server picks at most one a night and sends it with the morning's state.
/// <list type="bullet">
/// <item>A change of the world (WorldChangeEvent): what a restored room gave, made by the Junimos or by Joja's builders;
/// the movie theater; the lightning that cracks the abandoned JojaMart open. The place is shown as it was before: the
/// farmer sees the work done in the morning.</item>
/// <item>The crop fairy (FairyEvent), won on the leaderboard: she flies over the farm and the crops
/// under her ripen.</item>
/// </list>
/// A repair stays hidden until its reward has arrived and, on the night it arrives, until the scene is over.
/// </summary>
internal sealed class CommunityRewardScenes : MonoBehaviour
{
    internal const string Greenhouse = "greenhouse", Bus = "bus", MinecartScene = "minecarts",
        Bridge = "bridge", Boulder = "boulder", Theater = "theater", Lightning = "lightning";

    private static readonly Dictionary<string, string> Rooms = new(StringComparer.Ordinal)
        { [Greenhouse] = "pantry", [Bus] = "vault", [MinecartScene] = "boiler", [Bridge] = "crafts", [Boulder] = "fish" };

    // Cursors: Joja's builders (five frames of hammering, in green and in red), the one who carries, the foreman with his
    // papers, the drill, the wheelbarrow of stones, the crate; and the Junimos' spirit.
    private static readonly RectInt GreenBuilder = new(288, 1349, 19, 28), RedBuilder = new(288, 1377, 19, 28), Porter = new(288, 1406, 22, 26),
        Foreman = new(390, 1405, 18, 32), Driller = new(387, 1340, 17, 37), Loader = new(383, 1378, 28, 27), Rubble = new(358, 1415, 31, 20),
        Crate = new(335, 1410, 21, 21), Spirit = new(294, 1432, 16, 16), Bolt = new(644, 1078, 37, 57), Smoke = new(372, 1956, 10, 10);
    private static readonly Color LightCyan = new Color32(224, 255, 255, 255), HotPink = new Color32(255, 105, 180, 255),
        Pink = new Color32(255, 192, 203, 255), LightBlue = new Color32(173, 216, 230, 255), Yellow = new(1f, 1f, 0f);
    // A LightSource's colour is what stays dark: DarkGoldenrod and DarkCyan leave these.
    private static readonly Color Magic = new Color32(71, 121, 244, 255), Red = new Color32(255, 116, 116, 255);
    // The crop fairy in Cursors: four 16x16 wing frames.
    private static readonly RectInt FairyFrame = new(16, 592, 16, 16);

    private const float FadeSeconds = 0.5f;
    // The hour the night events are lit as (midnight).
    private const int NightTime = 2400;
    private const int SceneMs = 8000, LightningMs = 11000, BlackMs = 1500;

    private static CommunityRewardScenes runner;
    // Repairs held back while their night scene is still to show them.
    private static readonly HashSet<string> held = new(StringComparer.Ordinal);
    private static int shownNight, shownFairy;
    private bool playing;

    private static OnlineGameState Online => LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();

    /// <summary>True while a night scene plays.</summary>
    internal static bool IsPlaying => runner != null && runner.playing;

    /// <summary>A Community Center room's reward has arrived (the morning after the room was restored).</summary>
    internal static bool RewardArrived(string room)
    {
        var rooms = Online?.Snapshot?.milestones?.rooms;
        if (rooms == null) return false;
        foreach (var entry in rooms)
            if (entry != null && entry.id == room) return entry.rewardArrived;
        return false;
    }

    /// <summary>A repair is visible once its reward has arrived and no night scene is about to show it.</summary>
    internal static bool IsRevealed(string sceneId) =>
        Rooms.TryGetValue(sceneId, out string room) && !held.Contains(sceneId) && RewardArrived(room);

    /// <summary>The night's scene for it is still on.</summary>
    internal static bool IsHeld(string sceneId) => held.Contains(sceneId);

    private static CommunityRewardScenes Runner()
    {
        if (runner != null) return runner;
        var go = new GameObject("NightEvents");
        DontDestroyOnLoad(go);
        return runner = go.AddComponent<CommunityRewardScenes>();
    }

    /// <summary>
    /// Plays the night's event, if any, while the screen is still black before waking; it ends
    /// black again, so waking fades in as usual.
    /// </summary>
    internal static IEnumerator PlayTonight()
    {
        var snapshot = Online?.Snapshot;
        if (snapshot == null) yield break;
        var night = snapshot.nightEvent;
        if (night != null && night.day == snapshot.gameDay && shownNight != night.day)
        {
            shownNight = night.day;
            var tonight = night.scenes is { Length: > 0 } ? night.scenes : new[] { night.scene };
            foreach (string id in tonight) held.Add(id);
            try
            {
                foreach (string id in tonight) yield return Runner().PlayChange(id, night.joja);
            }
            finally
            {
                foreach (string id in tonight) held.Remove(id);
            }
        }
        var fairy = snapshot.fairyVisit;
        if (fairy != null && fairy.day == snapshot.gameDay && fairy.day > 0 && shownFairy != fairy.day)
        {
            shownFairy = fairy.day;
            yield return Runner().PlayFairy(fairy);
        }
        // The other random night events: the witch, a meteorite, an owl, a capsule (FarmNightEvents.cs).
        yield return FarmNightEvents.PlayTonight();
    }

    // ----- WorldChangeEvent -----

    private IEnumerator PlayChange(string id, bool joja)
    {
        (string Map, int X, int Y) place = id switch
        {
            Greenhouse => ("Farm", 28, 13),
            MinecartScene => ("Town", 105, 79),
            Bridge => ("Mountain", 95, 27),
            // Our bus stop's bus stands ten tiles further to the right.
            Bus => ("BusStop", 24, 8),
            Boulder => ("Mountain", 48, 5),
            Theater => joja ? ("Town", 52, 18) : ("Town", 95, 48),
            Lightning => ("Town", 95, 48),
            _ => default
        };
        var locations = LocationManager.Instance;
        Action restore = place.Map == null ? null : locations?.ShowCutaway(place.Map, hideFarmer: true);
        if (restore == null) yield break;
        playing = true;
        var location = locations.CurrentLocation;
        if (id == Greenhouse) FarmGreenhouse.Attach(location);
        TownCommunityCenterFacade.Attach(location);
        Transform focus = null;
        var lights = new List<UnityEngine.Rendering.Universal.Light2D>();
        try
        {
            bool storm = id == Lightning;
            WorldRainView.CutsceneRain = storm;
            WorldLightingController.SetCutsceneOutdoorTime(NightTime);
            GameAudio.PlayMusic(storm ? "rain" : "nightTime");
            Vector3 corner = WorldSprite.Corner(location);
            focus = Focus(locations, corner + new Vector3(place.X, -place.Y, 0f));
            void Light(float radius, Color color)
            {
                var light = WorldLightingController.CreateFurnitureLight(focus, "Night event light", color, MapLightingData.LightRadius(4) * radius);
                lights.Add(light);
            }
            (string Sound, int EveryMs) noise = joja ? JojaWork(id, location) : JunimoWork(id, location);
            if (!storm) Light(4f, joja ? Color.white : Magic);
            if (id == Boulder && !joja)
            {
                Light(1f, Color.white);
                Light(1f, Red);
            }

            // The picture clears while the time already runs.
            float soundMs = noise.EveryMs, flash = 0f;
            bool[] struck = new bool[3];
            float end = storm ? LightningMs : SceneMs;
            for (float ms = 0f, fade = 1f; ms < end || flash > 0f; ms += Time.unscaledDeltaTime * 1000f)
            {
                fade = Mathf.MoveTowards(fade, 0f, Time.unscaledDeltaTime / FadeSeconds);
                if (flash > 0f) flash -= 0.1f * 60f * Time.unscaledDeltaTime;
                locations.SetCutsceneFade(Mathf.Clamp01(Mathf.Max(fade, flash)), flash > fade ? Color.white : Color.black);
                foreach (var light in lights) light.intensity = WorldLightingController.AmbientDarkness;
                if (noise.Sound != null && (soundMs -= Time.unscaledDeltaTime * 1000f) <= 0f)
                {
                    GameAudio.Play(noise.Sound);
                    soundMs = noise.EveryMs;
                }
                if (storm)
                {
                    if (!struck[0] && ms >= 6000f)
                    {
                        struck[0] = true;
                        GameAudio.Play("thunder_small");
                        flash = 1f;
                    }
                    if (!struck[1] && ms >= 6050f)
                    {
                        struck[1] = true;
                        held.Remove(Lightning);
                        BreakMartDoor(location);
                    }
                    if (!struck[2] && ms >= 6300f)
                    {
                        struck[2] = true;
                        GameAudio.Play("boulderBreak");
                    }
                }
                yield return null;
            }
            // globalFadeToBlack(endEvent, 0.01f), then a second and a half of darkness.
            for (float fade = 0f; fade < 1f; fade += 0.01f * 60f * Time.unscaledDeltaTime)
            {
                locations.SetCutsceneFade(fade, Color.black);
                yield return null;
            }
            locations.SetCutsceneFade(1f, Color.black);
            GameAudio.PlayMusic("none");
            yield return Wait(BlackMs / 1000f);
        }
        finally
        {
            if (location != null)
                foreach (var sprite in location.GetComponentsInChildren<WorldSprite>(true)) Destroy(sprite.gameObject);
            if (focus != null) Destroy(focus.gameObject);
            locations.SetCutsceneFade(1f, Color.black);
            WorldLightingController.SetCutsceneOutdoorTime(null);
            WorldRainView.CutsceneRain = null;
            restore();
            playing = false;
        }
    }

    private static WorldSprite Add(GameLocation map, RectInt source, float frameMs, int frames, float x, float y)
    {
        var sprite = WorldSprite.Add(map, StardewUiAtlas.Cursors, source, new Vector2(x, y));
        if (sprite == null) return null;
        sprite.FrameMs = frameMs;
        sprite.Frames = frames;
        sprite.Loops = 9999;
        sprite.SortingOrder = WorldSortOrder.LayerFront + 30;
        return sprite;
    }

    private static void AddSpirit(GameLocation map, float x, float y, float swayMs, Color color)
    {
        var spirit = Add(map, Spirit, 300f, 4, x, y);
        if (spirit == null) return;
        spirit.PeriodicMs = new Vector2(swayMs, 0f);
        spirit.PeriodicRange = new Vector2(16f, 0f);
        spirit.Tint = color;
        spirit.LightRadius = 1f;
        spirit.LightColor = Magic;
    }

    /// <summary>Joja's builders; returns the sound of the work and its interval.</summary>
    private static (string, int) JojaWork(string id, GameLocation map)
    {
        switch (id)
        {
            case Greenhouse:
                Add(map, GreenBuilder, 150f, 5, 25 * 64 + 8, 12 * 64 - 32);
                Add(map, RedBuilder, 140f, 5, 31 * 64 - 16, 11 * 64);
                Add(map, Foreman, 1000f, 2, 28 * 64 + 8, 9 * 64);
                return ("axchop", 560);
            case MinecartScene:
                Add(map, RedBuilder, 100f, 5, 6656, 5024);
                Add(map, Porter, 700f, 2, 6888, 5014);
                Add(map, Foreman, 1500f, 2, 6792, 4864);
                Add(map, Crate, 999f, 1, 6912, 5136);
                return ("clank", 500);
            case Bridge:
                if (Add(map, Loader, 400f, 2, 5504, 1632) is { } loader) loader.Motion = new Vector2(0.5f, 0f);
                Add(map, Porter, 350f, 2, 6272, 1632);
                Add(map, Rubble, 999f, 1, 5888, 1648);
                Add(map, Crate, 999f, 1, 6400, 1648);
                Add(map, Foreman, 1500f, 2, 5824, 1584);
                return ("axchop", 700);
            case Bus:
                Add(map, GreenBuilder, 150f, 5, 640 + 1216, 480);
                Add(map, RedBuilder, 140f, 5, 640 + 640, 512);
                Add(map, Foreman, 1500f, 2, 640 + 904, 192);
                return ("clank", 560);
            case Boulder:
                Add(map, RedBuilder, 100f, 5, 2880, 288);
                if (Add(map, Driller, 50f, 2, 3040, 160) is { } driller)
                {
                    driller.PeriodicMs = new Vector2(0f, 100f);
                    driller.PeriodicRange = new Vector2(0f, 2f);
                }
                Add(map, Crate, 999f, 1, 2816, 368);
                Add(map, Foreman, 1500f, 2, 3200, 368);
                return ("thudStep", 100);
            default:
                Add(map, GreenBuilder, 150f, 5, 3760, 1056);
                Add(map, RedBuilder, 140f, 5, 2948, 1088);
                Add(map, Foreman, 1000f, 2, 3144, 1280);
                return ("axchop", 560);
        }
    }

    /// <summary>The Junimos' magic, or the storm.</summary>
    private static (string, int) JunimoWork(string id, GameLocation map)
    {
        switch (id)
        {
            case Greenhouse:
                WorldSprite.Sprinkle(map, 28, 12, 7, 7, 15000, 150, LightCyan);
                WorldSprite.StarsAndSpirals(map, 28, 12, 7, 7, 15000, 150);
                AddSpirit(map, 28 * 64, 11 * 64, 2000f, Color.white);
                return ("junimoMeep1", 800);
            case MinecartScene:
                WorldSprite.Sprinkle(map, 106, 79, 6, 4, 15000, 350, LightCyan);
                WorldSprite.StarsAndSpirals(map, 106, 79, 6, 4, 15000, 350);
                AddSpirit(map, 6656, 5056, 2000f, Color.white);
                AddSpirit(map, 6912, 5056, 2300f, HotPink);
                return ("junimoMeep1", 800);
            case Bridge:
                WorldSprite.Sprinkle(map, 95, 27, 7, 4, 15000, 150, LightCyan);
                WorldSprite.StarsAndSpirals(map, 96, 27, 7, 4, 15000, 350);
                AddSpirit(map, 5824, 1648, 2000f, Color.white);
                AddSpirit(map, 6336, 1648, 2300f, Yellow);
                return ("junimoMeep1", 800);
            case Bus:
                WorldSprite.Sprinkle(map, 24, 8, 9, 4, 10000, 200, LightCyan, towardCenter: true);
                WorldSprite.StarsAndSpirals(map, 24, 8, 9, 4, 15000, 150);
                AddSpirit(map, 640 + 640, 640, 2000f, Color.white);
                AddSpirit(map, 640 + 768, 640, 2300f, Pink);
                AddSpirit(map, 640 + 896, 640, 2200f, Yellow);
                AddSpirit(map, 640 + 1024, 640, 2100f, LightBlue);
                return ("junimoMeep1", 500);
            case Boulder:
                WorldSprite.Sprinkle(map, 48, 5, 4, 4, 15000, 350, LightCyan);
                WorldSprite.StarsAndSpirals(map, 49, 5, 4, 4, 15000, 550);
                AddSpirit(map, 2880, 368, 2000f, Color.white);
                AddSpirit(map, 3200, 368, 2300f, Yellow);
                return ("junimoMeep1", 1000);
            case Theater:
                WorldSprite.Sprinkle(map, 95, 48, 7, 7, 15000, 150, LightCyan);
                WorldSprite.StarsAndSpirals(map, 95, 48, 7, 7, 15000, 150);
                AddSpirit(map, 6080, 2880, 2000f, Color.white);
                return ("junimoMeep1", 800);
            default:
                Vector2 foot = new(96 * 64, 50 * 64);
                for (float y = foot.y - Bolt.height * 4; y > -Bolt.height * 4; y -= Bolt.height * 4)
                {
                    var bolt = Add(map, Bolt, 9999f, 1, foot.x - Bolt.width * 2, y);
                    if (bolt == null) break;
                    bolt.Flipped = UnityEngine.Random.value < 0.5f;
                    bolt.AlphaFade = 0.025f;
                    bolt.DelayMs = 6200f;
                    bolt.LightRadius = 2f;
                }
                return (null, 0);
        }
    }

    /// <summary>obliterateJojaMartDoor: smoke and dust over the door the lightning cracks open.</summary>
    private static void BreakMartDoor(GameLocation map)
    {
        for (int i = 0; i < 16; i++)
        {
            var smoke = Add(map, Smoke, 99999f, 1, 96 * 64 + UnityEngine.Random.Range(-32, 64), 50 * 64);
            if (smoke == null) return;
            smoke.Alpha = 0.75f;
            smoke.AlphaFade = 0.002f;
            smoke.Tint = Color.gray;
            smoke.Motion = new Vector2(UnityEngine.Random.Range(-50, 50) / 100f, -0.5f + UnityEngine.Random.Range(-50, 50) / 100f);
            smoke.Scale = 3f;
            smoke.ScaleChange = 0.01f;
            smoke.RotationChange = UnityEngine.Random.Range(-5, 6) * Mathf.PI / 256f;
            smoke.DelayMs = i * 25f;
            smoke.SortingOrder += i;
        }
        WorldSprite.DirtPuffs(map, 95, 49, 2, 2);
    }

    // ----- The crop fairy -----

    private IEnumerator PlayFairy(OnlineFairyVisit visit)
    {
        var locations = LocationManager.Instance;
        Action restore = locations?.ShowCutaway("Farm", hideFarmer: true);
        if (restore == null)
        {
            NpcConversation.ShowNotice($"Đêm qua nàng tiên mùa màng đã ghé nông trại: {visit.crops} cây đã chín!");
            yield break;
        }
        playing = true;
        Texture2D cursors = StardewUiAtlas.Cursors;
        GameObject fairy = null;
        Transform focus = null;
        try
        {
            GameAudio.PlayMusic("none");
            WorldLightingController.SetCutsceneOutdoorTime(NightTime);
            // Farm crops are stored by the tile below their plot (CropPlot at x + 0.5, -y - 0.5).
            Vector3 over = new(visit.tileX + 0.5f, -visit.tileY - 0.5f, 0f);
            focus = Focus(locations, over);
            yield return Fade(locations, 1f, 0f, Color.black);

            fairy = new GameObject("Crop fairy");
            var renderer = fairy.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = WorldSortOrder.LayerFront + 30;
            var glow = WorldLightingController.CreateFurnitureLight(fairy.transform, "Fairy glow", new Color(1f, 0.85f, 0.95f), 3f);
            glow.intensity = 0.9f;
            Vector3 start = over + new Vector3(-9f, 6f, 0f), hover = over + Vector3.up * 1.5f;
            float nextFlap = 0f;
            // She flies in, circles the crops scattering light, then leaves.
            for (float t = 0f; t < 6.5f; t += Time.unscaledDeltaTime)
            {
                int frame = Mathf.FloorToInt(t * 8f) % 4;
                if (cursors != null)
                    renderer.sprite = AtlasSprites.FromTop(cursors,
                        new RectInt(FairyFrame.x + frame * 16, FairyFrame.y, 16, 16), new Vector2(0.5f, 0.5f), 16f);
                Vector3 at = t < 2f ? Vector3.Lerp(start, hover, Mathf.SmoothStep(0f, 1f, t / 2f))
                    : t < 5f ? hover + new Vector3(Mathf.Cos((t - 2f) * 2.1f) * 1.6f, Mathf.Sin((t - 2f) * 4.2f) * 0.5f, 0f)
                    : Vector3.Lerp(hover, hover + new Vector3(9f, 7f, 0f), (t - 5f) / 1.5f);
                renderer.flipX = t >= 5f;
                fairy.transform.position = at;
                if (t >= nextFlap)
                {
                    nextFlap = t + 0.5f;
                    GameAudio.Play("batFlap");
                    if (t > 2f && t < 5f) Puff(over + new Vector3(UnityEngine.Random.Range(-2f, 2f), UnityEngine.Random.Range(-2f, 2f), 0f));
                }
                if (t >= 3.5f && t - Time.unscaledDeltaTime < 3.5f)
                {
                    // The crops under her ripen.
                    GameAudio.Play("yoba");
                    Online?.RefreshFarmCropsNow();
                }
                yield return null;
            }
            NpcConversation.ShowNotice($"Đêm qua nàng tiên mùa màng đã ghé nông trại: {visit.crops} cây đã chín!");
            while (NpcConversation.IsOpen) yield return null;
            yield return Fade(locations, 0f, 1f, Color.black);
        }
        finally
        {
            if (fairy != null) Destroy(fairy);
            if (focus != null) Destroy(focus.gameObject);
            locations.SetCutsceneFade(1f, Color.black);
            WorldLightingController.SetCutsceneOutdoorTime(null);
            restore();
            playing = false;
        }
    }

    // ----- Effects -----

    private static Transform Focus(LocationManager locations, Vector3 at)
    {
        var focus = new GameObject("Night event camera").transform;
        focus.position = at;
        locations.SetCutsceneCameraTarget(focus);
        locations.SnapCutsceneCamera();
        return focus;
    }

    /// <summary>The Junimo puff (TileSheets/animations row 5: 8 frames of 64 px, 100 ms each).</summary>
    private void Puff(Vector3 at)
    {
        Texture2D sheet = Resources.Load<NpcCatalog>("NpcCatalog")?.animationsAtlas;
        if (sheet == null) return;
        var go = new GameObject("Night puff");
        go.transform.position = at;
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sortingOrder = WorldSortOrder.LayerFront + 20;
        StartCoroutine(PlayPuff(renderer, sheet));
    }

    private static IEnumerator PlayPuff(SpriteRenderer renderer, Texture2D sheet)
    {
        for (int frame = 0; frame < 8 && renderer != null; frame++)
        {
            renderer.sprite = AtlasSprites.FromTop(sheet, new RectInt(frame * 64, 5 * 64, 64, 64), new Vector2(0.5f, 0.5f), 64f);
            for (float t = 0f; t < 0.1f; t += Time.unscaledDeltaTime) yield return null;
        }
        if (renderer != null) Destroy(renderer.gameObject);
    }

    private static IEnumerator Fade(LocationManager locations, float from, float to, Color color)
    {
        for (float t = 0f; t < FadeSeconds; t += Time.unscaledDeltaTime)
        {
            locations.SetCutsceneFade(Mathf.Lerp(from, to, t / FadeSeconds), color);
            yield return null;
        }
        locations.SetCutsceneFade(to, color);
    }

    private static IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
    }
}
