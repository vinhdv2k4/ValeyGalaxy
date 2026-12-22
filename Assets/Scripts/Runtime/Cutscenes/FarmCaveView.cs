using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The farm cave once Demetrius has fitted it out (FarmCave). Mushrooms: the six Mushroom Boxes
/// (big craftable 128) of setUpMushroomHouse, each with its mushroom in the ready bubble when one
/// has grown. Fruit bats: the fruit lying on the floor, and the bats of UpdateWhenCurrentLocation
/// (black bats rising up the screen now and then, and fruit bats swooping in at a bottom corner).
/// </summary>
internal sealed class FarmCaveView : MonoBehaviour
{
    // FarmCave.setUpMushroomHouse.
    internal static readonly Vector2Int[] MushroomBoxes =
        { new(4, 5), new(6, 5), new(8, 5), new(4, 7), new(6, 7), new(8, 7) };

    private sealed class Bubble
    {
        internal Transform Root;
        internal float Phase;
    }

    private sealed class Flyer
    {
        internal Transform Body;
        internal SpriteRenderer Renderer;
        internal Sprite[] Frames;
        internal float FrameTime, Interval, Age, BaseX;
        internal int Frame;
        internal Vector2 Velocity; // tiles a second
        internal bool Rising;
        internal float VerticalSpeed; // BatTemporarySprite: pixels a tick, falling by 0.1 a tick
        internal bool MoveLeft;
        internal float HorizontalSpeed;
    }

    private GameLocation map;
    private bool bats;
    private Texture2D batSheet;
    private readonly List<Bubble> bubbles = new();
    private readonly List<Flyer> flyers = new();
    private Sprite[] risingFrames, swoopFrames;
    private Vector2 mapSize;

    internal void Setup(GameLocation location, string cave, IReadOnlyList<OnlineCaveItem> items,
        Func<string, ItemData> resolveItem, Texture2D bat)
    {
        map = location;
        bats = cave == "bats";
        batSheet = bat;
        var back = map.transform.Find("Back")?.GetComponent<UnityEngine.Tilemaps.Tilemap>();
        if (back != null)
        {
            BoundsInt bounds = back.cellBounds;
            mapSize = new Vector2(bounds.xMax, -bounds.yMin + 1);
        }
        if (!bats) PlaceMushroomBoxes();
        else PlaceEyes();
        foreach (OnlineCaveItem item in items ?? Array.Empty<OnlineCaveItem>())
        {
            Sprite icon = resolveItem?.Invoke(item.itemId)?.GetIcon();
            if (icon == null) continue;
            if (bats) PlaceFruit(item, icon);
            else PlaceMushroom(item, icon);
        }
    }

    /// <summary>
    /// FarmCave.resetLocalState: seven pairs of red eyes at the edges of the dark (Cursors 374, 358: one frame in three), the
    /// first of a pair with a small light.
    /// </summary>
    private void PlaceEyes()
    {
        float right = mapSize.x * 64f + 64f, bottom = (mapSize.y - 1f) * 64f;
        (float X, float Y, float Gap, float Ms, float Delay)[] pairs =
        {
            (0f, 0f, 8f, 3000f, 0f), (320f, -64f, 8f, 2000f, 500f), (128f, bottom, 8f, 1600f, 250f), (right + 4f, 192f, 8f, 2800f, 750f),
            (right + 4f, 576f, 8f, 2200f, 750f), (-60f, 128f, 8f, 2600f, 750f), (-64f, 384f, 12f, 3400f, 650f)
        };
        foreach (var pair in pairs)
            for (int i = 0; i < 2; i++)
            {
                var eye = WorldSprite.Add(map, StardewUiAtlas.Cursors, new RectInt(374, 358, 1, 1), new Vector2(pair.X + i * pair.Gap, pair.Y));
                if (eye == null) return;
                eye.transform.SetParent(transform, true);
                eye.Frames = 3;
                eye.FrameMs = pair.Ms;
                eye.DelayMs = pair.Delay;
                eye.Loops = 99999;
                if (i == 0) eye.LightRadius = 0.5f;
            }
    }

    private Vector3 TileBottomLeft(int x, int y) => map.TileCenter(x, y) + new Vector3(-0.5f, -0.5f, 0f);

    private SpriteRenderer NewRenderer(string name, Sprite sprite, Vector3 position, int order, Transform parent = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent != null ? parent : transform, false);
        go.transform.position = position;
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = order;
        return renderer;
    }

    private void PlaceMushroomBoxes()
    {
        Texture2D craftables = Resources.Load<NpcCatalog>("NpcCatalog")?.craftablesAtlas;
        if (craftables == null) return;
        const int index = 128;
        Sprite box = AtlasSprites.FromTop(craftables, index % 8 * 16, index / 8 * 32, 16, 32, Vector2.zero, 16f, false);
        foreach (Vector2Int tile in MushroomBoxes)
        {
            Vector3 position = TileBottomLeft(tile.x, tile.y);
            var renderer = NewRenderer("Mushroom Box", box, position, WorldSortOrder.GetOrder(position.y + 0.05f));
            // Big craftables block their own tile.
            var solid = renderer.gameObject.AddComponent<BoxCollider2D>();
            solid.offset = new Vector2(0.5f, 0.5f);
            solid.size = new Vector2(0.9f, 0.9f);
        }
    }

    /// <summary>
    /// Object.draw for a ready machine: the bubble (Cursors 141, 465, 20x24) a tile and three
    /// quarters above the box's tile, bobbing 4 pixels, with the mushroom inside.
    /// </summary>
    private void PlaceMushroom(OnlineCaveItem item, Sprite icon)
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return;
        Vector3 tileTop = TileBottomLeft(item.x, item.y) + Vector3.up;
        int order = WorldSortOrder.GetOrder(tileTop.y - 1f + 0.05f) + 20;
        // Drawn from (x * 64 - 8, y * 64 - 112): its bottom 16 pixels above the tile's top.
        var bubble = NewRenderer("Ready Bubble", AtlasSprites.FromTop(cursors, 141, 465, 20, 24, Vector2.zero, 16f),
            tileTop + new Vector3(-0.125f, 0.25f, 0f), order);
        var product = NewRenderer("Mushroom", icon, bubble.transform.position, order + 1, bubble.transform);
        product.transform.localPosition = new Vector3(10f / 16f, 15f / 16f, 0f);
        bubbles.Add(new Bubble { Root = bubble.transform, Phase = item.x * 0.37f + item.y });
    }

    /// <summary>A spawned fruit on its tile, like any forage lying on the ground.</summary>
    private void PlaceFruit(OnlineCaveItem item, Sprite icon)
    {
        Vector3 center = map.TileCenter(item.x, item.y);
        var fruit = NewRenderer("Fruit", icon, center, WorldSortOrder.GetOrder(center.y - 0.5f + 0.05f));
        // Item icons are centred; keep them on the tile at one tile wide.
        float size = Mathf.Max(icon.bounds.size.x, icon.bounds.size.y);
        if (size > 0.01f) fruit.transform.localScale = Vector3.one / size;
    }

    private static bool Chance(float perTick) =>
        UnityEngine.Random.value < 1f - Mathf.Pow(1f - perTick, Time.deltaTime * 60f);

    private void Update()
    {
        // Object.draw: the bubble bobs by 4 * round(sin(ms / 250)) pixels.
        foreach (Bubble bubble in bubbles)
        {
            if (bubble.Root == null) continue;
            Vector3 p = bubble.Root.localPosition;
            float bob = 4f * Mathf.Round(Mathf.Sin(Time.time * 4f + bubble.Phase)) / 64f;
            bubble.Root.localPosition = new Vector3(p.x, BaseY(bubble) + bob, p.z);
        }
        if (bats && batSheet != null && mapSize.x > 0f)
        {
            if (Chance(0.002f)) SpawnRisingBat();
            else if (Chance(0.005f)) SpawnSwoopingBat();
        }
        UpdateFlyers();
    }

    private readonly Dictionary<Bubble, float> bubbleBaseY = new();

    private float BaseY(Bubble bubble)
    {
        if (!bubbleBaseY.TryGetValue(bubble, out float y)) bubbleBaseY[bubble] = y = bubble.Root.localPosition.y;
        return y;
    }

    /// <summary>
    /// A black bat (Cursors 640, 1664: four 16x16 frames of 80 ms, at 4x) rising from the bottom
    /// edge 8 pixels a tick, weaving 64 pixels over two seconds; 15% of the time a screech, and
    /// four wing flaps.
    /// </summary>
    private void SpawnRisingBat()
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return;
        risingFrames ??= new[]
        {
            AtlasSprites.FromTop(cursors, 640, 1664, 16, 16, Vector2.zero, 16f),
            AtlasSprites.FromTop(cursors, 656, 1664, 16, 16, Vector2.zero, 16f),
            AtlasSprites.FromTop(cursors, 672, 1664, 16, 16, Vector2.zero, 16f),
            AtlasSprites.FromTop(cursors, 688, 1664, 16, 16, Vector2.zero, 16f)
        };
        float x = UnityEngine.Random.Range(0, (int)mapSize.x);
        Vector3 start = map.transform.TransformPoint(new Vector3(x, 1f - mapSize.y - 1f, 0f));
        var renderer = NewRenderer("Bat", risingFrames[0], start, WorldSortOrder.LayerBuildings + 900);
        renderer.color = Color.black;
        flyers.Add(new Flyer
        {
            Body = renderer.transform, Renderer = renderer, Frames = risingFrames, Interval = 0.08f,
            Velocity = new Vector2(0f, 8f * 60f / 64f), Rising = true, BaseX = start.x
        });
        if (UnityEngine.Random.value < 0.15f) GameAudio.Play("batScreech");
        for (int i = 1; i < 5; i++) StartCoroutine(PlayLater("batFlap", (320f * i - 80f) / 1000f));
    }

    /// <summary>
    /// BatTemporarySprite: a fruit bat (LooseSprites/Bat, 64x64 frames at 1x) from a bottom
    /// corner, 1-7 pixels a tick sideways and 3-6 a tick down, slowing by 0.1 a tick, until off
    /// the map; its frames run faster the faster it flies.
    /// </summary>
    private void SpawnSwoopingBat()
    {
        swoopFrames ??= new[]
        {
            AtlasSprites.FromTop(batSheet, 0, 0, 64, 64, Vector2.zero, 64f),
            AtlasSprites.FromTop(batSheet, 64, 0, 64, 64, Vector2.zero, 64f),
            AtlasSprites.FromTop(batSheet, 128, 0, 64, 64, Vector2.zero, 64f),
            AtlasSprites.FromTop(batSheet, 192, 0, 64, 64, Vector2.zero, 64f)
        };
        bool right = UnityEngine.Random.value >= 0.5f;
        // Position (0 or width - 64, height - 64) pixels: the top-left of the frame.
        Vector3 topLeft = map.transform.TransformPoint(new Vector3(right ? mapSize.x - 1f : 0f, 1f - (mapSize.y - 1f), 0f));
        var renderer = NewRenderer("Fruit Bat", swoopFrames[0], topLeft + Vector3.down, 0);
        int horizontal = UnityEngine.Random.Range(1, 8);
        float vertical = UnityEngine.Random.Range(3, 7);
        flyers.Add(new Flyer
        {
            Body = renderer.transform, Renderer = renderer, Frames = swoopFrames,
            Interval = (160f - (horizontal + vertical) * 10f) / 1000f,
            MoveLeft = right, HorizontalSpeed = horizontal, VerticalSpeed = vertical
        });
    }

    private System.Collections.IEnumerator PlayLater(string cue, float delay)
    {
        yield return new WaitForSeconds(delay);
        GameAudio.Play(cue);
    }

    private void UpdateFlyers()
    {
        float ticks = Time.deltaTime * 60f;
        Vector3 mapTop = map.transform.TransformPoint(new Vector3(0f, 1f, 0f));
        Vector3 mapBottomRight = map.transform.TransformPoint(new Vector3(mapSize.x, 1f - mapSize.y, 0f));
        for (int i = flyers.Count - 1; i >= 0; i--)
        {
            Flyer flyer = flyers[i];
            if (flyer.Body == null) { flyers.RemoveAt(i); continue; }
            flyer.Age += Time.deltaTime;
            flyer.FrameTime += Time.deltaTime;
            if (flyer.FrameTime > flyer.Interval)
            {
                flyer.FrameTime = 0f;
                flyer.Frame = (flyer.Frame + 1) % flyer.Frames.Length;
                flyer.Renderer.sprite = flyer.Frames[flyer.Frame];
            }
            Vector3 p = flyer.Body.position;
            if (flyer.Rising)
            {
                p.y += flyer.Velocity.y * Time.deltaTime;
                // xPeriodic: 64 pixels either way over a two-second loop.
                p.x = flyer.BaseX + Mathf.Sin(flyer.Age * Mathf.PI) * 1f;
            }
            else
            {
                p.x += (flyer.MoveLeft ? -1f : 1f) * flyer.HorizontalSpeed * ticks / 64f;
                p.y -= flyer.VerticalSpeed * ticks / 64f;
                flyer.VerticalSpeed -= 0.1f * ticks;
                flyer.Renderer.sortingOrder = WorldSortOrder.GetOrder(p.y + 0.5f);
            }
            flyer.Body.position = p;
            bool gone = p.y > mapTop.y + 1f || p.y < mapBottomRight.y - 1f ||
                        p.x < mapTop.x - 1f || p.x > mapBottomRight.x + 1f || flyer.Age > 20f;
            if (gone)
            {
                Destroy(flyer.Body.gameObject);
                flyers.RemoveAt(i);
            }
        }
    }
}
