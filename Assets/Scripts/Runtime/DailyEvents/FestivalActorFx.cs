using UnityEngine;

/// <summary>
/// Event commands on a festival actor that a plain sprite cannot do alone: "showFrame" / "animate"
/// (a run of frames, looping or held on the last), "jump" (Character.jump: 8 px a tick up, 0.5
/// gravity), "shake" (a pixel of jitter) and "textAboveHead" (Character.showTextAboveHead, 3 s).
/// </summary>
internal sealed class FestivalActorFx : MonoBehaviour
{
    private const float Pixel = 1f / 64f, TicksPerSecond = 60f, TextSeconds = 3f;

    private SpriteRenderer spriteRenderer;
    private Sprite[] sheet;
    private int[] frames;
    private float frameSeconds, framesStarted;
    private bool loop, flip;
    private float jumpStarted = -1f, shakeUntil = -1f, textUntil = -1f;
    private string text;
    private Vector3 offset;

    private static FestivalActorFx On(Transform actor, string name)
    {
        if (actor == null) return null;
        if (!actor.TryGetComponent(out FestivalActorFx fx)) fx = actor.gameObject.AddComponent<FestivalActorFx>();
        fx.spriteRenderer = actor.GetComponent<SpriteRenderer>();
        if (fx.sheet == null || fx.sheet.Length == 0) fx.sheet = FestivalSceneRunner.Frames(name);
        return fx;
    }

    /// <summary>"showFrame actor frame [flip]".</summary>
    internal static void ShowFrame(Transform actor, string name, int frame, bool flip = false) =>
        Animate(actor, name, 1000, false, flip, frame);

    /// <summary>
    /// "showFrame actor frame" + "extendSourceRect actor w h": the frame's source grown right and down
    /// by that many pixels (Pam and Willy's 16x64 and Elliott's 32x32 ice fishing poses), drawn from
    /// the same top-left corner.
    /// </summary>
    internal static void ShowExtendedFrame(Transform actor, string name, int frame, int extraWidth, int extraHeight)
    {
        var fx = On(actor, name);
        if (fx == null || fx.sheet == null || frame < 0 || frame >= fx.sheet.Length || fx.spriteRenderer == null) return;
        Sprite cell = fx.sheet[frame];
        Rect source = cell.rect;
        var grown = new Rect(source.x, source.y - extraHeight, source.width + extraWidth, source.height + extraHeight);
        // Same top-left corner: the pivot moves with the bottom edge.
        var pivot = new Vector2(cell.pivot.x / grown.width, (cell.pivot.y + extraHeight) / grown.height);
        fx.frames = null;
        fx.spriteRenderer.sprite = AtlasSprites.Get(cell.texture, grown, pivot, cell.pixelsPerUnit);
        fx.spriteRenderer.flipX = false;
    }

    /// <summary>"animate actor flip loop ms frames...".</summary>
    internal static void Animate(Transform actor, string name, int milliseconds, bool loop, bool flip, params int[] frames)
    {
        var fx = On(actor, name);
        if (fx == null || frames.Length == 0) return;
        fx.frames = frames;
        fx.frameSeconds = Mathf.Max(1, milliseconds) / 1000f;
        fx.framesStarted = Time.time;
        fx.loop = loop;
        fx.flip = flip;
        fx.Apply();
    }

    /// <summary>"stopAnimation": the frames stop where they are.</summary>
    internal static void Stop(Transform actor)
    {
        if (actor == null || !actor.TryGetComponent(out FestivalActorFx fx)) return;
        fx.frames = null;
        if (fx.spriteRenderer != null) fx.spriteRenderer.flipX = false;
    }

    internal static void Jump(Transform actor, string name)
    {
        var fx = On(actor, name);
        if (fx != null) fx.jumpStarted = Time.time;
    }

    internal static void Shake(Transform actor, string name, float seconds)
    {
        var fx = On(actor, name);
        if (fx != null) fx.shakeUntil = Time.time + seconds;
    }

    internal static void TextAboveHead(Transform actor, string name, string line)
    {
        var fx = On(actor, name);
        if (fx == null) return;
        fx.text = line;
        fx.textUntil = Time.time + TextSeconds;
    }

    private void Update()
    {
        Apply();
        transform.position -= offset;
        offset = Vector3.zero;
        if (jumpStarted >= 0f)
        {
            // yJumpVelocity 8, yJumpGravity -0.5 a tick: up and back in 32 ticks, 64 px at the top.
            float ticks = (Time.time - jumpStarted) * TicksPerSecond;
            float height = 8f * ticks - 0.25f * ticks * ticks;
            if (height <= 0f && ticks > 1f) jumpStarted = -1f;
            else offset.y += Mathf.Max(0f, height) * Pixel;
        }
        if (Time.time < shakeUntil)
            offset += new Vector3(Random.Range(-4, 5), Random.Range(-4, 5), 0f) * Pixel * 0.25f;
        transform.position += offset;
    }

    private void Apply()
    {
        if (frames == null || spriteRenderer == null || sheet == null) return;
        int step = Mathf.FloorToInt((Time.time - framesStarted) / frameSeconds);
        int index = loop ? step % frames.Length : Mathf.Min(step, frames.Length - 1);
        int frame = frames[index];
        if (frame < 0 || frame >= sheet.Length) return;
        spriteRenderer.sprite = sheet[frame];
        spriteRenderer.flipX = flip;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Time.time >= textUntil || string.IsNullOrEmpty(text)) return;
        Camera camera = Camera.main;
        if (camera == null) return;
        Vector3 screen = camera.WorldToScreenPoint(transform.position - offset + Vector3.up * 2.4f);
        if (screen.z < 0f) return;
        var at = new Rect(screen.x - 200f, Screen.height - screen.y - 24f, 400f, 48f);
        GameText.Draw(at, text, GameText.Face.Dialogue, Color.white, shadow: true, centered: true);
    }
}
