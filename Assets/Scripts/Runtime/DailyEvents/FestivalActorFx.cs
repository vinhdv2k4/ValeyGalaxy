using UnityEngine;

/// <summary>
/// Event commands on a festival actor that a plain sprite cannot do alone: "showFrame" / "animate"
/// (a run of frames, looping or held on the last), "jump" (Character.jump: 8 px a tick up, 0.5
/// gravity), "shake" (a pixel of jitter) and "textAboveHead" (NPC.showTextAboveHead, 3 s).
/// </summary>
internal sealed class FestivalActorFx : MonoBehaviour
{
    private const float Pixel = 1f / 64f, TicksPerSecond = 60f;
    private const int TextMs = 3000, TickMs = 16;

    private SpriteRenderer spriteRenderer;
    private Sprite[] sheet;
    private int[] frames;
    private float frameSeconds, framesStarted;
    private bool loop, flip;
    private float jumpStarted = -1f, shakeUntil = -1f;
    private float textAlpha, textTicks;
    private int textTimer, textPreTimer;
    private UnityEngine.Tilemaps.Tilemap ground;
    private string text;
    private float textHeight = 3f;
    private bool junimoText;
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

    /// <summary>NPC.showTextAboveHead: a bubble that fades in, <paramref name="preTimer"/> ms from now, and out in its last half second.</summary>
    internal static void TextAboveHead(Transform actor, string name, string line, int preTimer = 0)
    {
        var fx = On(actor, name);
        if (fx == null) return;
        fx.text = line;
        fx.textAlpha = 0f;
        fx.textTimer = TextMs;
        fx.textPreTimer = preTimer;
    }

    /// <summary>The same for an actor with its own bubble: <paramref name="height"/> tiles over it, in the Junimos' signs if asked.</summary>
    internal static void Speak(Transform actor, string line, float height, bool junimo, int preTimer = 0)
    {
        if (actor == null) return;
        if (!actor.TryGetComponent(out FestivalActorFx fx)) fx = actor.gameObject.AddComponent<FestivalActorFx>();
        fx.text = line;
        fx.textAlpha = 0f;
        fx.textTimer = TextMs;
        fx.textPreTimer = preTimer;
        fx.textHeight = height;
        fx.junimoText = junimo;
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
            offset += new Vector3(Random.Range(-1, 2), Random.Range(-1, 2), 0f) * Pixel;
        transform.position += offset;
        UpdateText();
    }

    /// <summary>NPC.update's part for textAboveHead.</summary>
    private void UpdateText()
    {
        if (textTimer <= 0) return;
        for (textTicks = Mathf.Min(textTicks + Time.deltaTime * TicksPerSecond, 30f); textTicks >= 1f; textTicks--)
        {
            if (textPreTimer > 0)
            {
                textPreTimer -= TickMs;
                continue;
            }
            textTimer -= TickMs;
            textAlpha = textTimer > 500 ? Mathf.Min(1f, textAlpha + 0.1f) : Mathf.Max(0f, textAlpha - 0.04f);
        }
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

    /// <summary>NPC.drawAboveAlwaysFrontLayer: over the map and everybody on it, under the HUD, in the map's own pixels.</summary>
    private void OnGUI()
    {
        GUI.depth = HudCanvas.BarsDepth + 2;
        if (Event.current.type != EventType.Repaint || textTimer <= 0 || textAlpha <= 0f || string.IsNullOrEmpty(text)) return;
        Camera camera = Camera.main;
        if (camera == null || TryGetComponent(out NpcActor villager) && !villager.IsVisible) return;
        // The bubble's text is three tiles over the standing point, a Junimo's two.
        Vector3 screen = camera.WorldToScreenPoint(new Vector3(transform.position.x, NpcEmote.StandingHeight(transform) + textHeight, transform.position.z));
        float scale = (camera.WorldToScreenPoint(transform.position + Vector3.right) - camera.WorldToScreenPoint(transform.position)).x * Pixel;
        if (screen.z < 0f || scale <= 0f) return;
        float left = float.NegativeInfinity, right = float.PositiveInfinity;
        if (ground == null) ground = LocationManager.Instance?.CurrentLocation?.transform.Find("Back")?.GetComponent<UnityEngine.Tilemaps.Tilemap>();
        if (ground != null)
        {
            BoundsInt cells = ground.cellBounds;
            left = camera.WorldToScreenPoint(ground.CellToWorld(new Vector3Int(cells.xMin, 0, 0))).x / scale;
            right = camera.WorldToScreenPoint(ground.CellToWorld(new Vector3Int(cells.xMax, 0, 0))).x / scale;
        }
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        SpriteText.DrawBubble(text, Mathf.Round(screen.x / scale), Mathf.Round((Screen.height - screen.y) / scale), textAlpha, -1, left, right, junimoText);
        GUI.matrix = previous;
    }
}
