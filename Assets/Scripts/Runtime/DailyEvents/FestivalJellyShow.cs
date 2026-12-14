using UnityEngine;

/// <summary>
/// The Dance of the Moonlight Jellies (Event specificTemporarySprite "moonlightJellies"): forty
/// jellies from Maps/Festivals rise out of the sea at row 49, each after its own delay, drifting
/// side to side (xPeriodic) and stopping at its yStopCoordinate; frames ping-pong 0-1-2-1.
/// Pixel values are the original's world pixels (64 a tile).
/// </summary>
internal sealed class FestivalJellyShow : MonoBehaviour
{
    private readonly struct Jelly
    {
        public readonly int SourceX, SourceY, FrameMs, TileX, YStop, DelayMs, LoopMs;
        public readonly float RiseY, Range;

        public Jelly(int sourceX, int sourceY, int frameMs, int tileX, float riseY, int yStop, int delayMs, float range,
            int loopMs)
        {
            SourceX = sourceX; SourceY = sourceY; FrameMs = frameMs; TileX = tileX; RiseY = riseY; YStop = yStop;
            DelayMs = delayMs; Range = range; LoopMs = loopMs;
        }
    }

    // Event.cs "moonlightJellies": source, frame time, start column, rise per tick, stop, delay, sway.
    private static readonly Jelly[] Jellies =
    {
        new(256, 16, 250, 26, -1f, 2560, 10000, 16f, 3000),
        new(256, 16, 250, 29, -1f, 2560, 0, 16f, 3000),
        new(256, 16, 250, 31, -1f, 2624, 12000, 16f, 3000),
        new(256, 16, 250, 20, -1f, 1728, 14000, 16f, 3000),
        new(256, 16, 250, 17, -1f, 1856, 19500, 16f, 3000),
        new(256, 16, 250, 16, -1f, 2048, 20300, 16f, 3000),
        new(256, 16, 250, 17, -1f, 2496, 21500, 16f, 3000),
        new(256, 16, 250, 16, -1f, 2816, 22400, 16f, 3000),
        new(256, 16, 250, 12, -1f, 2688, 23200, 16f, 3000),
        new(256, 16, 250, 9, -1f, 2752, 24000, 16f, 3000),
        new(256, 16, 250, 18, -1f, 1920, 24600, 16f, 3000),
        new(256, 16, 250, 33, -1f, 2560, 25600, 16f, 3000),
        new(256, 16, 250, 36, -1f, 2496, 26900, 16f, 3000),
        new(304, 16, 200, 21, -1.5f, 2176, 28000, 10f, 2500),
        new(304, 16, 200, 20, -1.5f, 2240, 28500, 10f, 2500),
        new(304, 16, 200, 22, -1.5f, 2304, 28500, 10f, 2500),
        new(304, 16, 200, 33, -1.5f, 2752, 29000, 10f, 2500),
        new(304, 16, 200, 36, -1.5f, 2752, 30000, 10f, 2500),
        new(256, 32, 250, 28, -0.5f, 2432, 32000, 16f, 4000),
        new(256, 16, 250, 40, -1f, 2560, 10000, 16f, 3000),
        new(256, 16, 250, 42, -1f, 2752, 0, 16f, 3000),
        new(256, 16, 250, 43, -1f, 2624, 12000, 16f, 3000),
        new(256, 16, 250, 45, -1f, 2496, 14000, 16f, 3000),
        new(256, 16, 250, 46, -1f, 1856, 19500, 16f, 3000),
        new(256, 16, 250, 48, -1f, 2240, 20300, 16f, 3000),
        new(256, 16, 250, 49, -1f, 2560, 21500, 16f, 3000),
        new(256, 16, 250, 50, -1f, 1920, 22400, 16f, 3000),
        new(256, 16, 250, 51, -1f, 2112, 23200, 16f, 3000),
        new(256, 16, 250, 52, -1f, 2432, 24000, 16f, 3000),
        new(256, 16, 250, 53, -1f, 2240, 24600, 16f, 3000),
        new(256, 16, 250, 54, -1f, 1920, 25600, 16f, 3000),
        new(256, 16, 250, 55, -1f, 2560, 26900, 16f, 3000),
        new(256, 16, 250, 4, -1f, 1920, 24000, 16f, 3000),
        new(256, 16, 250, 5, -1f, 2560, 24600, 16f, 3000),
        new(256, 16, 250, 3, -1f, 2176, 25600, 16f, 3000),
        new(256, 16, 250, 6, -1f, 2368, 26900, 16f, 3000),
        new(256, 16, 250, 8, -1f, 2688, 26900, 16f, 3000),
        new(304, 16, 200, 50, -1.5f, 2688, 28500, 10f, 2500),
        new(304, 16, 200, 51, -1.5f, 2752, 28500, 10f, 2500),
        new(304, 16, 200, 52, -1.5f, 2816, 29000, 10f, 2500),
    };

    private const float TicksPerSecond = 60f, StartRow = 49f;
    private readonly SpriteRenderer[] renderers = new SpriteRenderer[Jellies.Length];
    private Sprite[][] frames;
    private GameLocation map;
    private float started;

    /// <summary>Starts the jellies on <paramref name="map"/> (once).</summary>
    internal static void StartAt(GameLocation map)
    {
        if (map == null || map.GetComponentInChildren<FestivalJellyShow>() != null) return;
        var texture = Resources.Load<FestivalPortraits>("DailyEvents/FestivalPortraits")?.FestivalTiles;
        if (texture == null || texture.width < 352 || texture.height < 48) return;
        var show = new GameObject("Moonlight Jellies");
        show.transform.SetParent(map.transform, false);
        show.AddComponent<FestivalJellyShow>().Initialize(map, texture);
    }

    private void Initialize(GameLocation map, Texture2D texture)
    {
        this.map = map;
        started = Time.time;
        frames = new Sprite[Jellies.Length][];
        for (int i = 0; i < Jellies.Length; i++)
        {
            var jelly = Jellies[i];
            frames[i] = new Sprite[3];
            for (int frame = 0; frame < 3; frame++)
                frames[i][frame] = AtlasSprites.FromTop(texture, jelly.SourceX + 16 * frame, jelly.SourceY, 16, 16,
                    new Vector2(0.5f, 0.5f));
            var go = new GameObject("Jelly " + i);
            go.transform.SetParent(transform, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.enabled = false;
            renderers[i] = renderer;
        }
    }

    private void Update()
    {
        float elapsedMs = (Time.time - started) * 1000f;
        for (int i = 0; i < Jellies.Length; i++)
        {
            var jelly = Jellies[i];
            var renderer = renderers[i];
            float alive = elapsedMs - jelly.DelayMs;
            renderer.enabled = alive >= 0f;
            if (alive < 0f) continue;
            // pingPong over three frames: 0 1 2 1 0 1 ...
            int step = Mathf.FloorToInt(alive / jelly.FrameMs) % 4;
            renderer.sprite = frames[i][step == 3 ? 1 : step];
            // Rises RiseY pixels a tick until its top reaches YStop, swaying Range pixels every LoopMs.
            float startY = StartRow * 64f;
            float y = Mathf.Max(jelly.YStop, startY + jelly.RiseY * alive / 1000f * TicksPerSecond);
            float x = jelly.TileX * 64f + jelly.Range * Mathf.Sin(2f * Mathf.PI / jelly.LoopMs * alive);
            // World pixels (top-left of a 64 px sprite) to the tile's centre.
            Vector3 origin = map.TileCenter(0, 0);
            renderer.transform.position = origin + new Vector3(x / 64f, -y / 64f, 0f);
            renderer.sortingOrder = WorldSortOrder.GetOrder(renderer.transform.position.y);
        }
    }
}
