using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The night events shown while the farmer sleeps, before they wake (Utility.pickFarmEvent): the
/// server picks at most one a night and sends it with the morning's state.
/// <list type="bullet">
/// <item>A Community Center repair (WorldChangeEvent): restoring a room mails its reward for
/// tomorrow, and that night the view goes to the spot where it is repaired, by the room's
/// Junimos (or by Joja's builders for a Joja member). Pantry: the greenhouse; Vault: the bus;
/// Boiler Room: the minecart in town; Crafts Room: the bridge to the quarry; Fish Tank: the
/// glittering boulder.</item>
/// <item>The crop fairy (FairyEvent), won on the leaderboard: she flies over the farm and the crops
/// under her ripen.</item>
/// </list>
/// A repair stays hidden until its reward has arrived and, on the night it arrives, until the scene
/// has shown it.
/// </summary>
internal sealed class CommunityRewardScenes : MonoBehaviour
{
    internal const string Greenhouse = "greenhouse", Bus = "bus", MinecartScene = "minecarts",
        Bridge = "bridge", Boulder = "boulder";

    private enum Work { Rebuild, Hammer, Shatter }

    private sealed class Scene
    {
        public string Id, Room, Location, Message, JojaMessage;
        public Vector2Int Focus;
        public RectInt Area;
        public int Tint;
        public Work Work;
    }

    // Junimo colours by room, as in the room restore: Pantry, Crafts, Fish Tank, Boiler, Vault.
    private static readonly Color[] RoomTints =
    {
        new Color32(50, 205, 50, 255), new Color32(255, 165, 0, 255), new Color32(64, 224, 208, 255),
        new Color32(210, 180, 140, 255), new Color32(255, 215, 0, 255)
    };

    private static readonly Scene[] Scenes =
    {
        new()
        {
            Id = Greenhouse, Room = "pantry", Location = "Farm", Focus = new Vector2Int(28, 13),
            Area = new RectInt(24, 15, 9, 2), Tint = 0, Work = Work.Rebuild,
            Message = "Đêm qua các Junimo đã dựng lại nhà kính trên nông trại!",
            JojaMessage = "Đêm qua đội thi công Joja đã sửa lại nhà kính trên nông trại."
        },
        new()
        {
            Id = Bus, Room = "vault", Location = "BusStop", Focus = new Vector2Int(25, 9),
            Area = new RectInt(20, 10, 10, 2), Tint = 4, Work = Work.Hammer,
            Message = "Đêm qua các Junimo đã sửa xe buýt! Giờ có thể mua vé đi Sa mạc Calico.",
            JojaMessage = "Đêm qua đội thi công Joja đã sửa xe buýt. Giờ có thể đi Sa mạc Calico."
        },
        new()
        {
            Id = MinecartScene, Room = "boiler", Location = "Town", Focus = new Vector2Int(105, 79),
            Area = new RectInt(102, 80, 7, 2), Tint = 3, Work = Work.Hammer,
            Message = "Đêm qua các Junimo đã sửa xe goòng! Giờ có thể đi tắt giữa thị trấn, trạm xe buýt, hầm mỏ và mỏ đá.",
            JojaMessage = "Đêm qua đội thi công Joja đã sửa xe goòng. Giờ có thể đi tắt bằng xe goòng."
        },
        new()
        {
            Id = Bridge, Room = "crafts", Location = "Mountain", Focus = new Vector2Int(96, 27),
            Area = new RectInt(92, 25, 8, 4), Tint = 1, Work = Work.Hammer,
            Message = "Đêm qua các Junimo đã dọn đá và sửa cây cầu sang mỏ đá!",
            JojaMessage = "Đêm qua đội thi công Joja đã sửa cây cầu sang mỏ đá."
        },
        new()
        {
            Id = Boulder, Room = "fish", Location = "Mountain", Focus = new Vector2Int(48, 6),
            Area = new RectInt(44, 6, 9, 2), Tint = 2, Work = Work.Shatter,
            Message = "Đêm qua phép màu của các Junimo đã làm tảng đá lấp lánh vỡ tan!",
            JojaMessage = "Đêm qua đội thi công Joja đã phá tảng đá lấp lánh bằng thuốc nổ."
        }
    };

    // Joja's builders in Cursors: two rows of five 19x28 frames, one in green, one in red.
    private static readonly RectInt[] JojaBuilders = { new(288, 1349, 19, 28), new(288, 1377, 19, 28) };
    // The crop fairy in Cursors: four 16x16 wing frames.
    private static readonly RectInt FairyFrame = new(16, 592, 16, 16);

    private const float FadeSeconds = 0.5f;
    // The hour the night events are lit as (midnight).
    private const int NightTime = 2400;
    private const int JunimoCount = 6, BuilderCount = 3;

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
    internal static bool IsRevealed(string sceneId)
    {
        Scene scene = Array.Find(Scenes, entry => entry.Id == sceneId);
        return scene != null && !held.Contains(sceneId) && RewardArrived(scene.Room);
    }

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
            // Every room restored that day is repaired tonight: hold them all back, then show each.
            var tonight = new List<Scene>();
            foreach (string id in night.scenes != null && night.scenes.Length > 0 ? night.scenes : new[] { night.scene })
                if (Array.Find(Scenes, entry => entry.Id == id) is Scene scene && !tonight.Contains(scene))
                    tonight.Add(scene);
            foreach (var scene in tonight) held.Add(scene.Id);
            try
            {
                foreach (var scene in tonight)
                    yield return Runner().PlayRepair(scene, night.joja);
            }
            finally
            {
                foreach (var scene in tonight) held.Remove(scene.Id);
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

    // ----- A repair -----

    private IEnumerator PlayRepair(Scene scene, bool joja)
    {
        var locations = LocationManager.Instance;
        // The repair is shown happening: hide it until the reveal.
        held.Add(scene.Id);
        Action restore = locations?.ShowCutaway(scene.Location, hideFarmer: true);
        if (restore == null)
        {
            held.Remove(scene.Id);
            yield break;
        }
        playing = true;
        var location = locations.CurrentLocation;
        if (scene.Id == Greenhouse) FarmGreenhouse.Attach(location);
        var actors = new List<Actor>();
        Transform focus = null;
        try
        {
            GameAudio.PlayMusic("none");
            // It happens in the night: the map is lit as at midnight while it plays.
            WorldLightingController.SetCutsceneOutdoorTime(NightTime);
            focus = Focus(locations, location.TileCenter(scene.Focus.x, scene.Focus.y));
            // WorldChangeEvent lights the work site in the dark: a soft glow over the Junimos'
            // magic, a work lamp for Joja's night shift.
            var site = WorldLightingController.CreateFurnitureLight(focus, "Night event light",
                joja ? new Color(1f, 0.76f, 0.43f) : new Color(0.85f, 0.95f, 1f), joja ? 5f : 6.5f);
            site.transform.position = AreaCenter(location, scene.Area);
            site.intensity = joja ? 0.85f : 0.6f;
            yield return Fade(locations, 1f, 0f, Color.black);
            yield return Wait(0.5f);

            if (joja) yield return JojaWork(scene, location, actors);
            else yield return JunimoWork(scene, location, actors);

            // The reveal: a white glow for the Junimos' magic, a cut to black for Joja's crew.
            Color veil = joja ? Color.black : Color.white;
            if (!joja) GameAudio.Play("wand");
            yield return Veil(locations, 0f, 1f, veil, 0.8f, actors);
            if (scene.Work == Work.Shatter) MountainShortcuts.ShatterBoulder(location);
            held.Remove(scene.Id);
            yield return null; // the greenhouse and the bridge show their repair this frame
            if (joja) foreach (var actor in actors) actor.Hide();
            GameAudio.Play(scene.Work == Work.Shatter ? "boulderBreak" : joja ? "axchop" : "woodyHit");
            yield return Veil(locations, 1f, 0f, veil, 0.8f, actors);

            if (!joja)
            {
                GameAudio.PlayMusic("junimoStarSong");
                yield return Animate(actors, 1.2f);
                foreach (var actor in actors)
                {
                    Puff(actor.Position);
                    actor.Hide();
                    GameAudio.Play("dwop");
                    yield return Wait(0.12f);
                }
            }
            yield return Wait(0.6f);
            NpcConversation.ShowNotice(joja ? scene.JojaMessage : scene.Message);
            while (NpcConversation.IsOpen) yield return null;
            yield return Fade(locations, 0f, 1f, Color.black);
        }
        finally
        {
            held.Remove(scene.Id);
            foreach (var actor in actors) actor.Destroy();
            if (focus != null) Destroy(focus.gameObject);
            locations.SetCutsceneFade(1f, Color.black);
            WorldLightingController.SetCutsceneOutdoorTime(null);
            restore();
            playing = false;
        }
    }

    /// <summary>The room's Junimos pop in one by one and work: dancing, hammering or a spell.</summary>
    private IEnumerator JunimoWork(Scene scene, GameLocation location, List<Actor> actors)
    {
        Sprite[] frames = JunimoSprites.Frames(Resources.Load<MilestoneSprites>("Cutscenes/MilestoneSprites"));
        Color tint = RoomTints[Mathf.Clamp(scene.Tint, 0, RoomTints.Length - 1)];
        for (int i = 0; i < JunimoCount; i++)
        {
            Vector3 home = Spot(location, scene.Area, i, JunimoCount);
            Puff(home);
            GameAudio.Play("junimoMeep1");
            if (frames != null) actors.Add(Actor.Junimo(home, tint, frames, i));
            yield return Animate(actors, 0.2f);
        }
        float nextSound = 0f, nextSparkle = 0f;
        for (float elapsed = 0f; elapsed < 3f; elapsed += Time.unscaledDeltaTime)
        {
            if (elapsed >= nextSound)
            {
                nextSound = elapsed + (scene.Work == Work.Hammer ? 0.45f : 0.7f);
                GameAudio.Play(scene.Work switch
                {
                    Work.Hammer => UnityEngine.Random.value < 0.5f ? "hammer" : "crafting",
                    Work.Shatter => "junimoMeep1",
                    _ => UnityEngine.Random.value < 0.5f ? "dustMeep" : "junimoMeep1"
                });
            }
            if (elapsed >= nextSparkle)
            {
                nextSparkle = elapsed + 0.35f;
                Puff(location.TileCenter(UnityEngine.Random.Range(scene.Area.xMin, scene.Area.xMax),
                    UnityEngine.Random.Range(scene.Area.yMin - 3, scene.Area.yMax)));
            }
            foreach (var actor in actors) actor.Tick();
            yield return null;
        }
    }

    /// <summary>Joja's builders at work: hammering, sawing and a truck's worth of noise.</summary>
    private IEnumerator JojaWork(Scene scene, GameLocation location, List<Actor> actors)
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        for (int i = 0; i < BuilderCount && cursors != null; i++)
            actors.Add(Actor.Builder(Spot(location, scene.Area, i, BuilderCount), cursors, JojaBuilders[i % JojaBuilders.Length], i));
        float nextSound = 0f;
        for (float elapsed = 0f; elapsed < 3.5f; elapsed += Time.unscaledDeltaTime)
        {
            if (elapsed >= nextSound)
            {
                nextSound = elapsed + 0.4f;
                float roll = UnityEngine.Random.value;
                GameAudio.Play(roll < 0.4f ? "hammer" : roll < 0.7f ? "crafting" : roll < 0.9f ? "axchop" : "dirtyHit");
            }
            foreach (var actor in actors) actor.Tick();
            yield return null;
        }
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

    // ----- Actors and effects -----

    private sealed class Actor
    {
        private SpriteRenderer renderer;
        private Sprite[] frames;
        private Vector3 home;
        private float phase, fps;
        private int seed;
        private bool dancing;

        internal Vector3 Position => renderer != null ? renderer.transform.position : home;

        internal static Actor Junimo(Vector3 home, Color tint, Sprite[] sheet, int seed)
        {
            var actor = Create("Junimo", home, sheet[44], seed);
            actor.renderer.color = tint;
            // Junimos glow in the dark in their room's colour.
            var glow = WorldLightingController.CreateFurnitureLight(actor.renderer.transform, "Junimo glow",
                Color.Lerp(tint, Color.white, 0.35f), 1.8f);
            glow.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            glow.intensity = 0.8f;
            actor.frames = sheet;
            actor.dancing = true;
            return actor;
        }

        internal static Actor Builder(Vector3 home, Texture2D cursors, RectInt first, int seed)
        {
            var frames = new Sprite[5];
            for (int i = 0; i < frames.Length; i++)
                frames[i] = AtlasSprites.FromTop(cursors, new RectInt(first.x + i * first.width, first.y, first.width, first.height),
                    new Vector2(0.5f, 0.1f), 16f);
            var actor = Create("Joja builder", home, frames[0], seed);
            actor.frames = frames;
            actor.fps = 7f;
            actor.renderer.flipX = seed % 2 == 1;
            return actor;
        }

        private static Actor Create(string name, Vector3 home, Sprite first, int seed)
        {
            var go = new GameObject(name);
            go.transform.position = home;
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = first;
            renderer.sortingOrder = WorldSortOrder.LayerFront + 10;
            return new Actor { renderer = renderer, home = home, phase = UnityEngine.Random.value, seed = seed };
        }

        internal void Tick()
        {
            if (renderer == null || frames == null) return;
            float time = Time.unscaledTime;
            if (dancing)
            {
                renderer.sprite = frames[JunimoSprites.DanceFrame(time, seed)];
                renderer.flipX = ((int)(time * 2f) + seed) % 2 == 0;
                renderer.transform.position = home + Vector3.up * JunimoSprites.Hop(time, phase);
            }
            else renderer.sprite = frames[(Mathf.FloorToInt((time + phase) * fps)) % frames.Length];
        }

        internal void Hide()
        {
            if (renderer == null) return;
            renderer.enabled = false;
            foreach (var light in renderer.GetComponentsInChildren<UnityEngine.Rendering.Universal.Light2D>())
                light.enabled = false;
        }

        internal void Destroy()
        {
            if (renderer != null) UnityEngine.Object.Destroy(renderer.gameObject);
        }
    }

    /// <summary>Spread along the work area: the front row first, then the next.</summary>
    private static Vector3 Spot(GameLocation location, RectInt area, int index, int count)
    {
        int perRow = Mathf.Max(1, Mathf.CeilToInt(count / (float)Mathf.Max(1, area.height)));
        int row = index / perRow, column = index % perRow;
        float x = area.xMin + (column + 0.5f) * area.width / perRow;
        int y = area.yMin + Mathf.Min(row, area.height - 1);
        return location.TileCenter(Mathf.FloorToInt(x), y) + new Vector3(x - Mathf.Floor(x) - 0.5f, 0f, 0f);
    }

    private static Vector3 AreaCenter(GameLocation location, RectInt area) =>
        (location.TileCenter(area.xMin, area.yMin) + location.TileCenter(area.xMax - 1, area.yMax - 1)) * 0.5f;

    private static Transform Focus(LocationManager locations, Vector3 at)
    {
        var focus = new GameObject("Night event camera").transform;
        focus.position = at;
        locations.SetCutsceneCameraTarget(focus);
        locations.SnapCutsceneCamera();
        return focus;
    }

    private static IEnumerator Animate(List<Actor> actors, float seconds)
    {
        for (float elapsed = 0f; elapsed < seconds; elapsed += Time.unscaledDeltaTime)
        {
            foreach (var actor in actors) actor.Tick();
            yield return null;
        }
    }

    private static IEnumerator Veil(LocationManager locations, float from, float to, Color color, float seconds, List<Actor> actors)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            locations.SetCutsceneFade(Mathf.Lerp(from, to, t / seconds), color);
            foreach (var actor in actors) actor.Tick();
            yield return null;
        }
        locations.SetCutsceneFade(to, color);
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
