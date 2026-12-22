using UnityEngine;

/// <summary>
/// One of Submarine's Background.tempSprites: a bubble, a fish or the sea floor drifting behind the windows until it reaches
/// its stop coordinate (removed then, or left lying there). Positions are map pixels, motion pixels a tick.
/// </summary>
internal sealed class SeaDrifter : MonoBehaviour
{
    private const int Behind = WorldSortOrder.LayerBack - 2;
    internal Vector2 Motion, Range;
    internal float LoopMs = 1500f, FrameMs = 100f, LifeMs = 20000f, StopX = float.NaN, StopY = float.NaN;
    internal int Frames = 1;
    internal bool PingPong, StaysAtStop;

    private Vector2 at;
    private Vector3 corner;
    private Sprite[] cut;
    private SpriteRenderer body;
    private float age;
    private bool stopped;

    internal static SeaDrifter Add(GameLocation map, Texture2D sheet, RectInt source, Vector2 at, int frames, Color color, int order = 0)
    {
        if (map == null || sheet == null) return null;
        var drifter = new GameObject("Sea").AddComponent<SeaDrifter>();
        drifter.transform.SetParent(map.transform, false);
        drifter.corner = WorldSprite.Corner(map);
        drifter.at = at;
        drifter.Frames = frames;
        drifter.cut = new Sprite[frames];
        for (int i = 0; i < frames; i++)
            drifter.cut[i] = AtlasSprites.FromTop(sheet, new RectInt(source.x + i * source.width, source.y, source.width, source.height), new Vector2(0f, 1f));
        drifter.body = drifter.gameObject.AddComponent<SpriteRenderer>();
        drifter.body.color = color;
        drifter.body.sortingOrder = Behind + order;
        drifter.Place();
        return drifter;
    }

    /// <summary>The submarine goes up: the floor sinks away.</summary>
    internal void Sink()
    {
        stopped = false;
        StaysAtStop = false;
        Motion = new Vector2(0f, 2f);
        Range.y = 0f;
        StopX = float.NaN;
        StopY = at.x > 320f ? 320f : 896f;
        if (at.y > StopY) Destroy(gameObject);
    }

    private void Update()
    {
        float ms = Time.deltaTime * 1000f, ticks = ms * 60f / 1000f;
        age += ms;
        if (!stopped)
        {
            Vector2 before = at;
            at += Motion * ticks;
            if (Crossed(before.x, at.x, StopX) || Crossed(before.y, at.y, StopY))
            {
                if (!StaysAtStop) { Destroy(gameObject); return; }
                stopped = true;
            }
        }
        if (!StaysAtStop && age > LifeMs) { Destroy(gameObject); return; }
        Place();
    }

    private static bool Crossed(float before, float now, float stop) => !float.IsNaN(stop) && before != now && (before - stop) * (now - stop) <= 0f;

    private void Place()
    {
        int step = (int)(age / FrameMs), frame = PingPong && Frames > 1 ? step % (2 * Frames - 2) : step % Frames;
        body.sprite = cut[frame < Frames ? frame : 2 * Frames - 2 - frame];
        float turn = Mathf.Sin(2f * Mathf.PI * age / LoopMs);
        transform.position = corner + new Vector3(at.x + Range.x * turn, -(at.y + Range.y * turn), 0f) / 64f;
    }
}
