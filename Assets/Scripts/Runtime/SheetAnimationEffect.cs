using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A one-shot TemporaryAnimatedSprite from a row of the shared animations sheet
/// (TileSheets/animations, 64-pixel frames): the puff of dirt a hoe kicks up, the dust of a
/// club's smash. Finished effects are parked in a pool instead of destroyed.
/// </summary>
internal sealed class SheetAnimationEffect : MonoBehaviour
{
    // Frames by source rectangle and count, cut once.
    private static readonly Dictionary<(int, int, int, int, int), Sprite[]> Cut = new();
    private static readonly Stack<SheetAnimationEffect> Pool = new();

    private SpriteRenderer body;
    private Sprite[] frames;
    private int frameCount;
    private float frameSeconds;
    private float started;
    private float delay;
    // TemporaryAnimatedSprite.alphaFade: transparency lost each tick; the sprite is gone at none.
    private float alphaFade;
    // TemporaryAnimatedSprite.totalNumberOfLoops.
    private int loops = 1;
    // TemporaryAnimatedSprite.motion straight up, in pixels a tick.
    private float rise;
    private Vector3 origin;
    private Color baseColor;

    /// <summary>Where a hoe digs: row 12, eight frames at 50 ms, randomly mirrored.</summary>
    internal static void DirtKick(Vector3 tileCenter, float delaySeconds = 0f) =>
        Spawn(tileCenter, 12, 8, 0.05f, Random.value < 0.5f, delaySeconds);

    /// <summary>ShadowShaman hồi máu: hàng 4 của tấm animations, 8 khung 40 ms.</summary>
    internal static void Heal(Vector3 center) => Spawn(center, 4, 8, 0.04f, false, 0f);

    /// <summary>MeleeWeapon.triggerClubFunction: the smash's dust, row 2, four frames at 40 ms, mirrored facing right.</summary>
    internal static void ClubSmash(Vector3 center, bool facingRight) =>
        Spawn(center, 2, 4, 0.04f, facingRight, 0f);

    private static Sprite[] sparkleFrames;

    /// <summary>
    /// TemporaryAnimatedSprite(362, interval, 6, 1, ...): the white sparkle, object sheet cells 362-367
    /// (Maps/springobjects, 16 px at 4x), randomly mirrored; a crit's and the Galaxy Sword's hit mark.
    /// </summary>
    internal static void Sparkle(Vector3 center, float frameSeconds, float delaySeconds = 0f, float scale = 1f,
        float alpha = 1f)
    {
        if (sparkleFrames == null)
        {
            Texture2D objects = Resources.Load<Texture2D>("Maps/springobjects");
            if (objects == null) return;
            sparkleFrames = new Sprite[6];
            for (int i = 0; i < 6; i++) sparkleFrames[i] = AtlasSprites.Cell(objects, 362 + i);
        }
        Spawn(sparkleFrames, center, 6, frameSeconds, Random.value < 0.5f, delaySeconds, new Color(1f, 1f, 1f, alpha), scale);
    }

    /// <summary>A default TemporaryAnimatedSprite of a row: eight frames at 50 ms (the horse flute's smoke, row 10).</summary>
    internal static void Row(Vector3 center, int row, float delaySeconds = 0f) =>
        Spawn(center, row, 8, 0.05f, false, delaySeconds);

    /// <summary>A tinted, scaled row effect (TemporaryAnimatedSprite(row, position, color, length, flipped, interval)).</summary>
    internal static void Play(Vector3 center, int row, int frameCount, float frameSeconds, Color color,
        bool flip = false, float delaySeconds = 0f, float scale = 1f, float risePerTick = 0f)
    {
        SheetAnimationEffect effect = Spawn(RowFrames(row, frameCount), center, frameCount, frameSeconds, flip, delaySeconds, color, scale);
        if (effect != null) effect.rise = risePerTick;
    }

    /// <summary>A TemporaryAnimatedSprite cut from any rectangle of the sheet (frames run right from it).</summary>
    internal static void Play(Vector3 center, RectInt first, int frameCount, float frameSeconds, Color color,
        bool flip = false, float delaySeconds = 0f, float? sortY = null) =>
        Spawn(Frames(first, frameCount), center, frameCount, frameSeconds, flip, delaySeconds, color, 1f, sortY);

    /// <summary>
    /// A TemporaryAnimatedSprite with alphaFade: it loses <paramref name="alphaFadePerTick"/> of its
    /// transparency every tick and is gone when none is left (or when its frames have run
    /// <paramref name="loops"/> times).
    /// </summary>
    internal static void PlayFading(Vector3 center, RectInt first, int frameCount, float frameSeconds, Color color,
        float alphaFadePerTick, int? sortingOrder = null, int loops = 1, float delaySeconds = 0f)
    {
        SheetAnimationEffect effect = Spawn(Frames(first, frameCount), center, frameCount, frameSeconds, false, delaySeconds, color, 1f);
        if (effect == null) return;
        effect.alphaFade = alphaFadePerTick;
        effect.loops = Mathf.Max(1, loops);
        if (sortingOrder.HasValue) effect.body.sortingOrder = sortingOrder.Value;
    }

    private static void Spawn(Vector3 center, int row, int frameCount, float frameSeconds, bool flip, float delaySeconds)
        => Spawn(center, row, frameCount, frameSeconds, flip, delaySeconds, Color.white, 1f);

    private static void Spawn(Vector3 center, int row, int frameCount, float frameSeconds, bool flip, float delaySeconds,
        Color color, float scale) =>
        Spawn(RowFrames(row, frameCount), center, frameCount, frameSeconds, flip, delaySeconds, color, scale);

    private static SheetAnimationEffect Spawn(Sprite[] frames, Vector3 center, int frameCount, float frameSeconds, bool flip,
        float delaySeconds, Color color, float scale, float? sortY = null)
    {
        if (frames == null) return null;
        SheetAnimationEffect effect = Take();
        effect.transform.position = effect.origin = center;
        effect.rise = 0f;
        effect.transform.localScale = new Vector3(scale, scale, 1f);
        effect.body.color = color;
        effect.baseColor = color;
        effect.alphaFade = 0f;
        effect.loops = 1;
        effect.frames = frames;
        effect.frameCount = frameCount;
        effect.frameSeconds = frameSeconds;
        effect.body.flipX = flip;
        effect.body.sortingOrder = WorldSortOrder.GetOrder(sortY ?? center.y - 0.5f) + 5;
        effect.body.enabled = false;
        effect.delay = delaySeconds;
        effect.started = Time.time;
        effect.gameObject.SetActive(true);
        return effect;
    }

    private static Sprite[] RowFrames(int row, int count) => Frames(new RectInt(0, row * 64, 64, 64), count);

    /// <summary>
    /// <paramref name="count"/> frames of the animations sheet from <paramref name="first"/> (pixels
    /// from the top-left), each the next one to the right, wrapping to the next band of rows at
    /// the sheet's edge as TemporaryAnimatedSprite does; centred, 64 pixels to a tile.
    /// </summary>
    internal static Sprite[] Frames(RectInt first, int count)
    {
        var key = (first.x, first.y, first.width, first.height, count);
        if (Cut.TryGetValue(key, out var cached)) return cached;
        Texture2D sheet = Resources.Load<NpcCatalog>("NpcCatalog")?.animationsAtlas;
        if (sheet == null) return null;
        int perRow = Mathf.Max(1, (sheet.width - first.x) / first.width);
        var frames = new Sprite[count];
        for (int i = 0; i < count; i++)
            frames[i] = AtlasSprites.FromTop(sheet, first.x + i % perRow * first.width, first.y + i / perRow * first.height,
                first.width, first.height, new Vector2(0.5f, 0.5f), 64f);
        Cut[key] = frames;
        return frames;
    }

    private static SheetAnimationEffect Take()
    {
        // Pooled effects die with their scene; skip those.
        while (Pool.Count > 0)
        {
            SheetAnimationEffect pooled = Pool.Pop();
            if (pooled != null) return pooled;
        }
        var go = new GameObject("Sheet Animation");
        var effect = go.AddComponent<SheetAnimationEffect>();
        effect.body = go.AddComponent<SpriteRenderer>();
        return effect;
    }

    private void Update()
    {
        float elapsed = Time.time - started - delay;
        if (elapsed < 0f) return;
        int frame = Mathf.FloorToInt(elapsed / frameSeconds);
        float alpha = baseColor.a - alphaFade * elapsed * 60f;
        if (frame >= frameCount * loops || alphaFade > 0f && alpha <= 0f)
        {
            body.enabled = false;
            gameObject.SetActive(false);
            Pool.Push(this);
            return;
        }
        body.enabled = true;
        body.sprite = frames[frame % frameCount];
        if (rise != 0f) transform.position = origin + new Vector3(0f, rise * elapsed * 60f / 64f, 0f);
        if (alphaFade > 0f) body.color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
    }
}

/// <summary>
/// Game1.createRadialDebris(location, type, x, y, n, resource: false): four Debris groups of
/// CHUNKS thrown left, right, up and down (n/4, (n+1)/4, (n+2)/4, (n+3)/4 chunks), each a 16 px cell
/// of TileSheets/debris (type or type + 1: 12 wood, tinted (170,106,46); 14 stone) at 4x. They
/// bounce like other debris (0.4 px a tick of gravity, 2/3 per bounce, rest after three) and are
/// gone 600 ms after they appear.
/// </summary>
internal sealed class RadialDebris : MonoBehaviour
{
    private sealed class Chunk
    {
        public SpriteRenderer Renderer;
        public Vector2 Position, Velocity;
        public float Ground, Age;
        public int Bounces;
    }

    private const float PxPerTick = 60f / 64f, PxPerTick2 = 3600f / 64f, Lifetime = 0.6f;
    private static RadialDebris instance;
    private static Sprite[] cells;
    private readonly List<Chunk> live = new();
    private readonly Stack<SpriteRenderer> spare = new();

    internal static void Spawn(Vector3 tileCenter, int type, int numberOfChunks)
    {
        Sprite[] sheet = Cells();
        if (sheet == null || numberOfChunks <= 0) return;
        if (instance == null) instance = new GameObject("Radial Debris").AddComponent<RadialDebris>();
        Color tint = type == 12 ? new Color32(170, 106, 46, 255) : Color.white;
        // The "player" side of each group: left, right, above, below the origin.
        Vector2[] sides = { Vector2.left, Vector2.right, Vector2.up, Vector2.down };
        for (int group = 0; group < 4; group++)
        {
            int count = (numberOfChunks + group) / 4;
            for (int i = 0; i < count; i++)
            {
                int cell = Mathf.Clamp(type + Random.Range(0, 2), 0, sheet.Length - 1);
                instance.Add(sheet[cell], tint, tileCenter, sides[group]);
            }
        }
    }

    private static readonly Dictionary<(Texture2D, int, int, int), Sprite> SheetChunks = new();

    /// <summary>
    /// Monster.shedChunks: createRadialDebris(location, sheet, sourceRect, sizeOfSquares, x, y, n): the
    /// chunks are <paramref name="square"/> px squares cut at random inside <paramref name="source"/>
    /// (pixels from the sheet's top-left) of the monster's own sheet, thrown the same four ways.
    /// </summary>
    internal static void SpawnFromSheet(Vector3 center, Texture2D sheet, RectInt source, int square, int numberOfChunks,
        Color tint, float scale = 1f)
    {
        if (sheet == null || numberOfChunks <= 0) return;
        if (instance == null) instance = new GameObject("Radial Debris").AddComponent<RadialDebris>();
        Vector2[] sides = { Vector2.left, Vector2.right, Vector2.up, Vector2.down };
        for (int group = 0; group < 4; group++)
        {
            int count = (numberOfChunks + group) / 4;
            for (int i = 0; i < count; i++)
            {
                int x = source.x + Random.Range(0, Mathf.Max(1, source.width - square + 1));
                int y = source.y + Random.Range(0, Mathf.Max(1, source.height - square + 1));
                if (!SheetChunks.TryGetValue((sheet, x, y, square), out Sprite chunk))
                {
                    chunk = AtlasSprites.FromTop(sheet, x, y, square, square, new Vector2(0.5f, 0.5f), 16f);
                    SheetChunks[(sheet, x, y, square)] = chunk;
                }
                instance.Add(chunk, tint, center, sides[group], scale);
            }
        }
    }

    private static Sprite[] Cells()
    {
        if (cells != null) return cells;
        Texture2D sheet = Resources.Load<NpcCatalog>("NpcCatalog")?.debrisAtlas;
#if UNITY_EDITOR
        if (sheet == null) sheet = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Content/TileSheets/debris.png");
#endif
        if (sheet == null) return null;
        int columns = sheet.width / 16, rows = sheet.height / 16;
        cells = new Sprite[columns * rows];
        for (int i = 0; i < cells.Length; i++)
            cells[i] = AtlasSprites.FromTop(sheet, i % columns * 16, i / columns * 16, 16, 16, new Vector2(0.5f, 0.5f), 16f);
        return cells;
    }

    private void Add(Sprite sprite, Color tint, Vector3 origin, Vector2 playerSide, float scale = 1f)
    {
        SpriteRenderer renderer = spare.Count > 0 ? spare.Pop() : new GameObject("Chunk").AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(transform, false);
        renderer.sprite = sprite;
        renderer.color = tint;
        renderer.transform.localScale = new Vector3(scale, scale, 1f);
        renderer.gameObject.SetActive(true);
        var chunk = new Chunk { Renderer = renderer, Position = origin, Ground = origin.y };
        // Debris(-1, n, origin, playerPosition): thrown away from the side the "player" is on.
        if (playerSide.y == 0f)
            chunk.Velocity = new Vector2(-playerSide.x * Random.Range(20, 140), Random.Range(220, 250)) / 40f * PxPerTick;
        else if (playerSide.y > 0f)
        {
            chunk.Velocity = new Vector2(Random.Range(-50, 50), Random.Range(150, 200)) / 40f * PxPerTick;
            chunk.Ground = origin.y - 0.5f;
        }
        else
        {
            chunk.Velocity = new Vector2(Random.Range(-50, 50), Random.Range(350, 400)) / 40f * PxPerTick;
            chunk.Ground = origin.y + 1.5f;
        }
        live.Add(chunk);
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        for (int i = live.Count - 1; i >= 0; i--)
        {
            Chunk chunk = live[i];
            chunk.Age += dt;
            if (chunk.Age >= Lifetime || chunk.Renderer == null)
            {
                if (chunk.Renderer != null) { chunk.Renderer.gameObject.SetActive(false); spare.Push(chunk.Renderer); }
                live.RemoveAt(i);
                continue;
            }
            if (chunk.Bounces <= 2)
            {
                chunk.Velocity.y -= 0.4f * PxPerTick2 * dt;
                chunk.Position += chunk.Velocity * dt;
                if (chunk.Position.y <= chunk.Ground && chunk.Velocity.y < 0f)
                {
                    chunk.Position.y = chunk.Ground;
                    chunk.Bounces++;
                    chunk.Velocity = chunk.Bounces <= 2
                        ? new Vector2(chunk.Velocity.x / 2f, Mathf.Abs(chunk.Velocity.y) * 2f / 3f) : Vector2.zero;
                }
            }
            chunk.Renderer.transform.position = chunk.Position;
            chunk.Renderer.sortingOrder = WorldSortOrder.GetOrder(chunk.Ground) + 2;
        }
    }
}
