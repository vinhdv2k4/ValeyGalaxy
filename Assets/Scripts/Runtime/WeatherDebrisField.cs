using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// WeatherDebris: petals (0), green leaves (1), fall leaves (2) and flakes (3) in the wind, in pixels of the view, a step
/// a tick, drawn at 3x. The renderers are kept for the next day.
/// </summary>
internal sealed class WeatherDebrisField
{
    private const float PixelsPerTile = 64f;

    private struct Leaf
    {
        public Vector2 Position;
        public float Dx, Dy;
        public int Index, Direction, Timer, IntervalOffset;
        public bool Blowing;
        public SpriteRenderer Renderer;
    }

    private readonly Transform pool;
    private readonly Material material;
    private readonly int order;
    private readonly List<SpriteRenderer> renderers = new();
    private readonly System.Random random = new();
    private Leaf[] leaves = new Leaf[0];
    private Sprite[] frames;
    private int kind;

    internal WeatherDebrisField(Transform parent, string label, Material material, int order)
    {
        pool = new GameObject(label).transform;
        pool.SetParent(parent, false);
        this.material = material;
        this.order = order;
    }

    internal bool Shown
    {
        get => pool.gameObject.activeSelf;
        set { if (pool.gameObject.activeSelf != value) pool.gameObject.SetActive(value); }
    }

    /// <summary>Game1.populateDebrisWeatherArray; with <paramref name="rows"/> as Woods.resetLocalState spreads them.</summary>
    internal bool Fill(int which, int count, float viewW, float viewH, bool rows)
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return false;
        kind = which;
        frames = new Sprite[which == 3 ? 5 : 11];
        for (int i = 0; i < frames.Length; i++)
            frames[i] = which == 3 ? AtlasSprites.FromTop(cursors, 391 + 4 * i, 1236, 4, 4, Vector2.up, PixelsPerTile / 3f)
                : AtlasSprites.FromTop(cursors, 352 + i * 16, 1184 + 16 * which, 16, 16, Vector2.up, PixelsPerTile / 3f);
        while (renderers.Count < count)
        {
            var renderer = new GameObject("Debris").AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(pool, false);
            renderer.sortingOrder = order;
            if (material != null) renderer.sharedMaterial = material;
            renderers.Add(renderer);
        }
        int wide = Mathf.Max(1, (int)viewW), high = Mathf.Max(1, (int)viewH);
        leaves = new Leaf[count];
        for (int i = 0; i < renderers.Count; i++)
        {
            renderers[i].enabled = i < count;
            if (i >= count) continue;
            renderers[i].sprite = frames[which == 3 ? random.Next(5) : 0];
            leaves[i] = new Leaf
            {
                Position = rows ? new Vector2(i * 192 % wide + random.Next(192), i * 192 / wide * 192 % high + random.Next(192))
                    : new Vector2(random.Next(wide), random.Next(high)),
                Dx = random.Next(-10, 0) / 50f,
                Dy = random.Next(10) / 50f,
                Direction = 1,
                Timer = 100,
                IntervalOffset = which == 3 ? 0 : (random.Next(25) - 12) * 2,
                Renderer = renderers[i],
            };
        }
        return true;
    }

    /// <summary>Game1.updateDebrisWeatherForMovement: the view moved by <paramref name="moved"/> pixels.</summary>
    internal void Move(Vector2 moved, float viewW, float viewH)
    {
        for (int i = 0; i < leaves.Length; i++)
        {
            ref Leaf leaf = ref leaves[i];
            leaf.Position -= moved;
            if (leaf.Position.y > viewH + 80f) leaf.Position.y = -64f;
            else if (leaf.Position.x < -80f) leaf.Position.x = viewW;
            else if (leaf.Position.y < -80f) leaf.Position.y = viewH;
            else if (leaf.Position.x > viewW + 80f) leaf.Position.x = -64f;
        }
    }

    /// <summary>WeatherDebris.update.</summary>
    internal void Tick(float globalWind, int season, float viewW, float viewH, bool fading)
    {
        for (int i = 0; i < leaves.Length; i++) Tick(ref leaves[i], globalWind, season, viewW, viewH, fading);
    }

    private void Tick(ref Leaf leaf, float globalWind, int season, float viewW, float viewH, bool fading)
    {
        leaf.Position.x += leaf.Dx + globalWind;
        leaf.Position.y += leaf.Dy + 0.5f;
        if (leaf.Dy < 0f && !leaf.Blowing) leaf.Dy += 0.01f;
        if (!fading)
        {
            if (leaf.Position.x < -80f)
            {
                leaf.Position.x = viewW;
                leaf.Position.y = random.Next(0, Mathf.Max(1, (int)viewH - 64));
            }
            if (leaf.Position.y > viewH + 16f)
            {
                leaf.Position.x = random.Next(0, Mathf.Max(1, (int)viewW));
                leaf.Position.y = -64f;
                leaf.Dy = random.Next(-15, 10) / 50f;
                leaf.Dx = random.Next(-10, 0) / 50f;
            }
            else if (leaf.Position.y < -64f)
            {
                leaf.Position.y = viewH;
                leaf.Position.x = random.Next(0, Mathf.Max(1, (int)viewW));
            }
        }
        if (leaf.Blowing)
        {
            leaf.Dy -= 0.01f;
            if (random.NextDouble() < 0.006 || leaf.Dy < -2f) leaf.Blowing = false;
        }
        else if (season <= 1 && random.NextDouble() < 0.001) leaf.Blowing = true;

        leaf.Timer -= 16;
        if (leaf.Timer > 0) return;
        leaf.Timer = 100 + leaf.IntervalOffset;
        leaf.Index += leaf.Direction;
        if (leaf.Direction == 0) leaf.Direction = leaf.Index < 9 ? 1 : -1;
        if (leaf.Index > 10)
        {
            if (random.NextDouble() < 0.82)
            {
                leaf.Index--;
                leaf.Direction = 0;
                leaf.Dx += 0.1f;
                leaf.Dy -= 0.2f;
            }
            else leaf.Index = 0;
        }
        else if (leaf.Index == 4 && leaf.Direction == -1)
        {
            leaf.Index++;
            leaf.Direction = 0;
            leaf.Dx -= 0.1f;
            leaf.Dy -= 0.1f;
        }
        if (leaf.Index == 7 && leaf.Direction == -1) leaf.Dy -= 0.2f;
    }

    internal void Draw(Vector3 topLeft)
    {
        for (int i = 0; i < leaves.Length; i++)
        {
            ref Leaf leaf = ref leaves[i];
            if (kind != 3) leaf.Renderer.sprite = frames[Mathf.Clamp(leaf.Index, 0, 10)];
            leaf.Renderer.transform.position = topLeft + new Vector3(Mathf.Round(leaf.Position.x), -Mathf.Round(leaf.Position.y)) / PixelsPerTile;
        }
    }
}
