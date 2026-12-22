using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// The two who fly over the farm at night (Events/FairyEvent.cs, Events/WitchEvent.cs), played over the black screen before
/// waking and ending black again. Everything is in map pixels and milliseconds as there; neither says a word about it.
/// </summary>
internal static class FarmNightFlyers
{
    private const int NightTime = 2400;
    // WitchEvent.setUp: ambientLight (200, 190, 40), the darkness taken from the picture.
    private static readonly Color WitchNight = new(55f / 255f, 65f / 255f, 215f / 255f);

    private sealed class Flyer
    {
        internal GameLocation Farm;
        internal Vector2 At;
        internal float Left, Right, Top;
        internal SpriteRenderer Body;
        private Vector3 corner;

        internal Flyer(GameLocation farm, float lightRadius)
        {
            Farm = farm;
            corner = WorldSprite.Corner(farm);
            Body = new GameObject("Night flyer").AddComponent<SpriteRenderer>();
            Body.transform.SetParent(farm.transform, false);
            Body.sortingOrder = WorldSortOrder.LayerFront + 40;
            var glow = WorldLightingController.CreateFurnitureLight(Body.transform, "Night flyer light", Color.white, MapLightingData.LightRadius(4) * lightRadius);
            glow.transform.localPosition = new Vector3(0.5f, -0.5f, 0f);
            glow.intensity = WorldLightingController.AmbientDarkness;
            Camera view = Camera.main;
            if (view == null) return;
            Vector3 low = (view.ViewportToWorldPoint(Vector3.zero) - corner) * 64f, high = (view.ViewportToWorldPoint(Vector3.one) - corner) * 64f;
            (Left, Right, Top) = (low.x, high.x, -high.y);
        }

        internal void Draw(RectInt source)
        {
            Body.sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, source, new Vector2(0f, 1f));
            Body.transform.position = corner + new Vector3(At.x, -At.y, 0f) / 64f;
        }
    }

    // TotalGameTime.Milliseconds: the part of the second.
    private static float Second => Time.unscaledTime * 1000f % 1000f;
    private static float Bob(float period) => Mathf.Cos(Second * Mathf.PI / period);

    /// <summary>The farm under the night sky, then <paramref name="scene"/>, then globalFadeToBlack.</summary>
    private static IEnumerator OverTheFarm(Vector2 look, float lightRadius, Color? ambient, Func<Flyer, IEnumerator> scene)
    {
        var locations = LocationManager.Instance;
        Action restore = locations?.ShowCutaway("Farm", hideFarmer: true);
        if (restore == null) yield break;
        Flyer flyer = null;
        Transform focus = null;
        try
        {
            GameLocation farm = locations.CurrentLocation;
            WorldLightingController.SetCutsceneOutdoorTime(NightTime);
            WorldLightingController.SetCutsceneAmbient(ambient);
            focus = new GameObject("Night event camera").transform;
            focus.position = WorldSprite.Corner(farm) + new Vector3(look.x, -look.y, 0f) / 64f;
            locations.SetCutsceneCameraTarget(focus);
            locations.SnapCutsceneCamera();
            GameAudio.PlayMusic("nightTime");
            yield return null; // the camera has come to rest
            flyer = new Flyer(farm, lightRadius);
            locations.SetCutsceneFade(0f, Color.black); // Game1.fadeClear
            yield return scene(flyer);
            GameAudio.PlayMusic("none");
            for (float fade = 0f; fade < 1f; fade += 0.02f * 60f * Time.unscaledDeltaTime)
            {
                locations.SetCutsceneFade(fade, Color.black);
                yield return null;
            }
        }
        finally
        {
            if (flyer?.Body != null) UnityEngine.Object.Destroy(flyer.Body.gameObject);
            if (focus != null) UnityEngine.Object.Destroy(focus.gameObject);
            locations.SetCutsceneFade(1f, Color.black);
            WorldLightingController.SetCutsceneAmbient(null);
            WorldLightingController.SetCutsceneOutdoorTime(null);
            restore();
        }
    }

    // ── The crop fairy ────────────────────────────────────────────────────────────────────────

    /// <summary><paramref name="tile"/> is the crop's square on the farm's map; <paramref name="plot"/> what grows there.</summary>
    internal static IEnumerator Fairy(Vector2Int tile, CropPlot plot) =>
        OverTheFarm(new Vector2(tile.x, tile.y) * 64f, 1f, null, flyer => FairyVisit(flyer, new Vector2(tile.x, tile.y) * 64f, plot));

    private static RectInt FairyFrame(int frame) => new(16 + frame * 16, 592, 16, 16);

    private static IEnumerator FairyVisit(Flyer fairy, Vector2 crop, CropPlot plot)
    {
        int frame = 0;
        fairy.At = new Vector2(fairy.Right + 128f, crop.y - 64f);
        for (float waited = 0f; fairy.At.x > crop.x + 32f; waited += Time.unscaledDeltaTime * 1000f)
        {
            if (waited >= 2000f)
            {
                fairy.At.x -= Time.unscaledDeltaTime * 100f;
                fairy.At.y += Bob(512f) * 60f * Time.unscaledDeltaTime;
                int now = Second % 500f <= 250f ? 0 : 1;
                if (now != frame && now == 1)
                {
                    GameAudio.Play("batFlap");
                    if (WorldSprite.AddRow(fairy.Farm, 11, fairy.At + new Vector2(32f, 0f)) is { } dust) dust.Tint = new Color32(128, 0, 128, 255);
                }
                frame = now;
            }
            fairy.Draw(FairyFrame(frame));
            yield return null;
        }
        frame = 1;
        bool back = false;
        for (int loops = 0; loops < 4;)
        {
            fairy.Draw(FairyFrame(frame));
            yield return Wait(250f);
            if (!back)
            {
                if (++frame != 3) continue;
                back = true;
                if (WorldSprite.AddRow(fairy.Farm, 10, fairy.At + new Vector2(-16f, 64f)) is { } spell) spell.Tint = new Color32(255, 182, 193, 255);
                GameAudio.Play("yoba");
                if (plot != null) plot.GrowOnePhase();
            }
            else if (--frame == 1)
            {
                back = false;
                loops++;
            }
        }
        int flaps = 0;
        for (float gone = 0f; fairy.At.y >= fairy.Top - 128f; gone += Time.unscaledDeltaTime * 1000f)
        {
            if (flaps < 10 && gone >= 4000f + flaps * 500f)
            {
                flaps++;
                GameAudio.Play("batFlap");
            }
            if (gone > 2000f)
            {
                fairy.At.x += Bob(256f) * 2f * 60f * Time.unscaledDeltaTime;
                fairy.At.y -= Time.unscaledDeltaTime * 200f;
            }
            fairy.Draw(FairyFrame(Second % 500f <= 250f ? 0 : 1));
            yield return null;
        }
    }

    // ── The witch ─────────────────────────────────────────────────────────────────────────────

    internal static IEnumerator Witch(Vector2Int coop) =>
        OverTheFarm(new Vector2(coop.x, coop.y - 3) * 64f, 2f, WitchNight, flyer => WitchVisit(flyer, new Vector2(coop.x, coop.y) * 64f));

    private static RectInt WitchFrame(int frame) => new(277, 1886 + frame * 29, 34, 29);

    private static IEnumerator WitchVisit(Flyer witch, Vector2 coop)
    {
        witch.At = new Vector2(witch.Right + 128f, coop.y - 64f);
        bool cackled = false;
        for (float waited = 0f; witch.At.x > coop.x + 96f; waited += Time.unscaledDeltaTime * 1000f)
        {
            if (!cackled && waited >= 3200f)
            {
                cackled = true;
                GameAudio.Play("cacklingWitch");
            }
            if (waited >= 2000f)
            {
                witch.At.x -= Time.unscaledDeltaTime * 400f;
                witch.At.y += Bob(512f) * 60f * Time.unscaledDeltaTime;
            }
            witch.Draw(WitchFrame(0));
            yield return null;
        }
        if (!cackled) GameAudio.Play("cacklingWitch");
        yield return Hover(witch, 0, 2000f);
        for (int i = 0; i < 75; i++)
        {
            var spark = WorldSprite.AddRow(witch.Farm, 10, witch.At + new Vector2(8f, 80f));
            if (spark == null) break;
            spark.Tint = UnityEngine.Random.value < 0.5f ? new Color32(0, 255, 0, 255) : new Color32(148, 0, 211, 255);
            spark.Motion = new Vector2(UnityEngine.Random.Range(-100, 100) / 100f, 1.5f);
            spark.AlphaFade = 0.015f;
            spark.DelayMs = i * 30f;
            spark.SortingOrder = WorldSortOrder.LayerFront + 41;
        }
        GameAudio.Play("debuffSpell");
        yield return Hover(witch, 1, 2000f);
        bool laughed = false;
        for (float gone = 0f; witch.At.x >= witch.Left - 128f || !laughed; gone += Time.unscaledDeltaTime * 1000f)
        {
            if (!laughed && gone >= 2500f)
            {
                laughed = true;
                GameAudio.Play("cacklingWitch");
            }
            if (gone > 1000f)
            {
                witch.At.y += Bob(256f) * 2f * 60f * Time.unscaledDeltaTime;
                witch.At.x -= Time.unscaledDeltaTime * 400f;
            }
            witch.Draw(WitchFrame(0));
            yield return null;
        }
    }

    private static IEnumerator Hover(Flyer witch, int frame, float ms)
    {
        for (float t = 0f; t < ms; t += Time.unscaledDeltaTime * 1000f)
        {
            witch.At.y += Bob(512f) * 60f * Time.unscaledDeltaTime;
            witch.Draw(WitchFrame(frame));
            yield return null;
        }
    }

    private static IEnumerator Wait(float ms)
    {
        for (float t = 0f; t < ms; t += Time.unscaledDeltaTime * 1000f) yield return null;
    }
}
