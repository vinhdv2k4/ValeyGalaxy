using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// A TemporaryAnimatedSprite of a map, with the original's own numbers: positions in map pixels (64 to a tile, from the
/// map's top-left corner), speeds in pixels a tick. It lies above the Front layer unless given a sorting order.
/// </summary>
internal sealed class WorldSprite : MonoBehaviour
{
    internal Vector2 Position, Motion, Acceleration;
    internal float FrameMs = 100f, DelayMs, Scale = 4f, ScaleChange, ScaleChangeChange, RotationChange, Alpha = 1f, AlphaFade, AlphaFadeFade;
    /// <summary>xStopCoordinate: where its sideways motion ends.</summary>
    internal float StopX = float.NaN;
    /// <summary>yStopCoordinate of something falling, and reachedStopCoordinate with the speed it had.</summary>
    internal float StopY = float.NaN;
    internal Action<float> Landed;
    /// <summary>shakeIntensity, in pixels.</summary>
    internal float Shake;
    /// <summary>xPeriodic / yPeriodic: a sway of the range's pixels in the time of a loop.</summary>
    internal Vector2 PeriodicRange, PeriodicMs;
    internal int Frames = 1, Loops = 1;
    internal Color Tint = Color.white;
    internal bool Flipped;
    /// <summary>pingPong: the frames run back again in place of starting over.</summary>
    internal bool PingPong;
    internal int SortingOrder = WorldSortOrder.LayerFront + 20;
    /// <summary>lightRadius, of the sconce light 32 pixels into the sprite; none at 0.</summary>
    internal float LightRadius;
    /// <summary>lightcolor, taken off the darkness; Color.White becomes (0, 65, 128) in the original.</summary>
    internal Color LightColor = new Color32(0, 65, 128, 255);
    internal Action Started;

    private SpriteRenderer body;
    private Texture2D sheet;
    private Sprite[] cut;
    private RectInt source;
    private WorldLightSource glow;
    private Vector3 corner;
    private float ageMs, turned;
    private bool shown;

    /// <summary>
    /// <paramref name="source"/> is the first frame, in pixels from the sheet's top-left corner. The caller sets the rest
    /// of the fields before the next frame.
    /// </summary>
    internal static WorldSprite Add(GameLocation map, Texture2D sheet, RectInt source, Vector2 position)
    {
        if (map == null || sheet == null) return null;
        var go = new GameObject("World sprite");
        go.transform.SetParent(map.transform, false);
        var sprite = go.AddComponent<WorldSprite>();
        sprite.Position = position;
        sprite.source = source;
        sprite.corner = Corner(map);
        sprite.body = go.AddComponent<SpriteRenderer>();
        sprite.body.enabled = false;
        sprite.sheet = sheet;
        return sprite;
    }

    /// <summary>A row of TileSheets/animations: eight frames of 64 pixels, drawn as they are.</summary>
    internal static WorldSprite AddRow(GameLocation map, int row, Vector2 position)
    {
        var sprite = Add(map, SheetAnimation.Sheet, new RectInt(0, row * 64, 64, 64), position);
        if (sprite == null) return null;
        sprite.Frames = 8;
        sprite.Scale = 1f;
        return sprite;
    }

    /// <summary>The world position of the map's pixel (0, 0).</summary>
    internal static Vector3 Corner(GameLocation map) => map.TileCenter(0, 0) + new Vector3(-0.5f, 0.5f, 0f);

    /// <summary>Farmer.Position on the map, the top-left corner of the tile the farmer stands in.</summary>
    internal static Vector2 FarmerPosition(GameLocation map, CharacterMotor motor)
    {
        Vector3 stands = motor.StandingPosition - Corner(map);
        return new Vector2(stands.x, -stands.y) * 64f - new Vector2(32f, 16f);
    }

    private void Update()
    {
        float elapsed = Time.unscaledDeltaTime * 1000f;
        if (DelayMs > 0f)
        {
            DelayMs -= elapsed;
            if (DelayMs > 0f) return;
        }
        if (!shown) Show();
        ageMs += elapsed;
        float ticks = elapsed * 60f / 1000f;
        int step = Mathf.FloorToInt(ageMs / FrameMs);
        Alpha -= AlphaFade * ticks;
        AlphaFade -= AlphaFadeFade * ticks;
        ScaleChange += ScaleChangeChange * ticks;
        Scale += ScaleChange * ticks;
        if (step >= Frames * Loops || Alpha <= 0f || Scale <= 0f)
        {
            Destroy(gameObject);
            return;
        }
        Position += Motion * ticks;
        Motion += Acceleration * ticks;
        if (Mathf.Abs(Position.x - StopX) <= Mathf.Abs(Motion.x * Mathf.Max(1f, ticks)))
        {
            Motion.x = Acceleration.x = 0f;
            StopX = float.NaN;
        }
        if (Motion.y > 0f && Position.y >= StopY - Motion.y)
        {
            float fell = Motion.y;
            Motion.y = Acceleration.y = RotationChange = 0f;
            StopY = float.NaN;
            Landed?.Invoke(fell);
        }
        turned += RotationChange * ticks;
        int frame = PingPong && Frames > 1 ? step % (2 * Frames - 2) : step % Frames;
        body.sprite = cut[frame < Frames ? frame : 2 * Frames - 2 - frame];
        body.color = new Color(Tint.r, Tint.g, Tint.b, Tint.a * Mathf.Clamp01(Alpha));
        var sway = new Vector2(Sway(PeriodicRange.x, PeriodicMs.x), -Sway(PeriodicRange.y, PeriodicMs.y));
        if (Shake > 0f) sway += new Vector2(UnityEngine.Random.Range(-Shake, Shake), UnityEngine.Random.Range(-Shake, Shake));
        Vector2 center = Position + sway + new Vector2(source.width, source.height) * (Scale / 2f);
        transform.position = corner + new Vector3(center.x, -center.y, 0f) / 64f;
        transform.rotation = Quaternion.Euler(0f, 0f, -turned * Mathf.Rad2Deg);
        transform.localScale = new Vector3(Scale, Scale, 1f);
        if (glow == null) return;
        glow.transform.position = corner + new Vector3(Position.x + sway.x + 32f, -Position.y - sway.y - 32f, 0f) / 64f;
    }

    private float Sway(float range, float loop) => loop <= 0f ? 0f : range * Mathf.Sin(2f * Mathf.PI / loop * ageMs);

    private void Show()
    {
        shown = true;
        cut = new Sprite[Frames];
        // At 64 pixels to a unit a scale of 4 draws a 16-pixel frame over one tile.
        for (int i = 0; i < Frames; i++)
            cut[i] = AtlasSprites.FromTop(sheet, new RectInt(source.x + i * source.width, source.y, source.width, source.height),
                new Vector2(0.5f, 0.5f), 64f);
        body.sortingOrder = SortingOrder;
        body.flipX = Flipped;
        body.enabled = true;
        if (LightRadius > 0f)
        {
            glow = WorldLightSource.Create(transform.parent, "Light", 4, LightRadius, LightColor, Vector3.zero);
        }
        Started?.Invoke();
    }

    private void OnDestroy()
    {
        if (glow != null) Destroy(glow.gameObject);
    }

    // ── Utility ──────────────────────────────────────────────────────────────────────────────

    /// <summary>Utility.addSprinklesToLocation: one of two twinkles after the other, all over the tiles around a place.</summary>
    internal static void Sprinkle(GameLocation map, int x, int y, int wide, int high, int totalMs, int everyMs, Color color,
        bool towardCenter = false)
    {
        for (int i = 0; i < totalMs / everyMs; i++)
        {
            Vector2 at = Somewhere(x, y, wide, high);
            var twinkle = AddRow(map, UnityEngine.Random.Range(10, 12), at);
            if (twinkle == null) return;
            twinkle.Tint = color;
            twinkle.DelayMs = everyMs * i;
            Vector2 way = new Vector2(x, y) * 64f - at;
            if (towardCenter && way.sqrMagnitude > 0f) twinkle.Motion = way.normalized * (way.magnitude / 64f);
        }
    }

    /// <summary>Utility.addDirtPuffs.</summary>
    internal static void DirtPuffs(GameLocation map, int tileX, int tileY, int wide, int high)
    {
        for (int x = tileX; x < tileX + wide; x++)
            for (int y = tileY; y < tileY + high; y++)
                for (int i = 0; i <= 5; i++)
                {
                    bool last = i == 5;
                    var puff = AddRow(map, last ? 14 : UnityEngine.Random.value < 0.5f ? 46 : 12,
                        new Vector2(x * 64 + UnityEngine.Random.Range(-16, 32), y * 64 + UnityEngine.Random.Range(-16, 32)));
                    if (puff == null) return;
                    puff.Frames = 10;
                    puff.Flipped = UnityEngine.Random.value < 0.5f;
                    if (last) continue;
                    puff.DelayMs = Mathf.Max(0, UnityEngine.Random.Range(-200, 400));
                    puff.Motion = new Vector2(0f, -1f);
                    puff.FrameMs = UnityEngine.Random.Range(50, 80);
                }
    }

    /// <summary>Utility.addStarsAndSpirals.</summary>
    internal static void StarsAndSpirals(GameLocation map, int x, int y, int wide, int high, int totalMs, int everyMs, Color? color = null)
    {
        for (int i = 0; i < totalMs / everyMs; i++)
        {
            var star = Add(map, StardewUiAtlas.Cursors,
                UnityEngine.Random.value < 0.5f ? new RectInt(359, 1437, 14, 14) : new RectInt(377, 1438, 9, 9), Somewhere(x, y, wide, high));
            if (star == null) return;
            star.FrameMs = 999999f;
            star.Tint = color ?? Color.white;
            star.AlphaFade = 0.01f;
            star.PeriodicMs = new Vector2(UnityEngine.Random.Range(2000, 3000), 0f);
            star.PeriodicRange = new Vector2(UnityEngine.Random.Range(-64, 64), 0f);
            star.Motion = new Vector2(0f, -2f);
            star.RotationChange = Mathf.PI / UnityEngine.Random.Range(4, 64);
            star.DelayMs = everyMs * i;
            star.ScaleChange = 0.04f;
            star.ScaleChangeChange = -0.0008f;
        }
    }

    private static Vector2 Somewhere(int x, int y, int wide, int high) =>
        new Vector2(UnityEngine.Random.Range(x - wide / 2, x - wide / 2 + wide), UnityEngine.Random.Range(y - high / 2, y - high / 2 + high)) * 64f;
}
