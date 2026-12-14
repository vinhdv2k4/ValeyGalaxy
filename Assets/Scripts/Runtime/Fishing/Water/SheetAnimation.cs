using UnityEngine;

/// <summary>
/// TemporaryAnimatedSprite(row, position, color, frames, interval, loops) on TileSheets/animations:
/// 64 px frames, ten to a row, drawn one tile wide. Plays once or loops until stopped.
/// </summary>
internal sealed class SheetAnimation : MonoBehaviour
{
    private const int FrameSize = 64, FramesPerRow = 10;

    private SpriteRenderer spriteRenderer;
    private Sprite[] frames;
    private float interval;
    private bool loop;
    private float startedAt;

    internal static Texture2D Sheet => Resources.Load<NpcCatalog>("NpcCatalog")?.animationsAtlas;

    /// <summary>Plays <paramref name="frameCount"/> frames of <paramref name="row"/> once, then removes itself.</summary>
    internal static void PlayOnce(int row, Vector3 center, Color tint, int sortingOrder,
        int frameCount = 8, float interval = 0.1f)
    {
        var animation = Create("Sheet animation " + row, null);
        if (animation == null) return;
        animation.Play(row, frameCount, interval, false, tint, sortingOrder);
        animation.transform.position = center;
    }

    /// <summary>A looping animation owned by <paramref name="parent"/>; null when the sheet is missing.</summary>
    internal static SheetAnimation CreateLoop(string name, Transform parent, int row, int frameCount,
        float interval, int sortingOrder)
    {
        var animation = Create(name, parent);
        animation?.Play(row, frameCount, interval, true, Color.white, sortingOrder);
        return animation;
    }

    private static SheetAnimation Create(string name, Transform parent)
    {
        if (Sheet == null) return null;
        var host = new GameObject(name);
        if (parent != null) host.transform.SetParent(parent, false);
        var animation = host.AddComponent<SheetAnimation>();
        animation.spriteRenderer = host.AddComponent<SpriteRenderer>();
        return animation;
    }

    private void Play(int row, int frameCount, float frameInterval, bool repeat, Color tint, int sortingOrder)
    {
        Texture2D sheet = Sheet;
        frames = new Sprite[frameCount];
        for (int i = 0; i < frameCount; i++)
        {
            int index = row * FramesPerRow + i;
            frames[i] = AtlasSprites.FromTop(sheet, new RectInt(index % FramesPerRow * FrameSize,
                index / FramesPerRow * FrameSize, FrameSize, FrameSize), new Vector2(0.5f, 0.5f), FrameSize);
        }
        interval = Mathf.Max(0.01f, frameInterval);
        loop = repeat;
        startedAt = Time.time;
        spriteRenderer.color = tint;
        spriteRenderer.sortingOrder = sortingOrder;
        spriteRenderer.sprite = frames[0];
    }

    private void Update()
    {
        if (frames == null || frames.Length == 0) return;
        int frame = Mathf.FloorToInt((Time.time - startedAt) / interval);
        if (!loop && frame >= frames.Length) { Destroy(gameObject); return; }
        spriteRenderer.sprite = frames[frame % frames.Length];
    }
}
