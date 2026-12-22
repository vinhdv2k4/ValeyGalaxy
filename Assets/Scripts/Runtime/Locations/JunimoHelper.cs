using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Characters/Junimo as the Community Center has it: the Junimo of one room, which stands by its note, runs away from a
/// farmer it does not trust yet, comes along once its room is restored, and carries bundles and stars. It stands at the
/// centre of a tile, three quarters of its sprite's size.
/// </summary>
internal sealed class JunimoHelper : MonoBehaviour
{
    internal const float Size = 0.75f;
    // Junimo.draw puts the sprite's (8, 12) at Position + (32, 40); ours are held 1.92 px over their lower edge.
    private const float Rest = (32f - 40f - (4f - 1.92f) * 4f * Size) / 64f;
    private const float TickSeconds = 1f / 60f, Pixel = 1f / 64f;
    private const float FadeIn = 0.02f, FadeOut = -0.015f, FadeOutStill = -0.005f;

    internal static readonly RectInt BundleSource = new(0, 96, 16, 13), StarSource = new(0, 109, 16, 19);

    /// <summary>Junimo(position, whichArea): LimeGreen, Orange, Turquoise, Tan, Gold, BlanchedAlmond, and the abandoned mart's.</summary>
    private static readonly Color[] AreaTints =
    {
        new Color32(50, 205, 50, 255), new Color32(255, 165, 0, 255), new Color32(64, 224, 208, 255),
        new Color32(210, 180, 140, 255), new Color32(255, 215, 0, 255), new Color32(255, 235, 205, 255), new Color32(160, 20, 220, 255)
    };

    // LimeGreen, Orange, LightGreen, Tan, GreenYellow, LawnGreen, PaleGreen, Turquoise; one in a hundred is Red, Goldenrod,
    // Yellow, MediumPurple or Salmon.
    private static readonly Color[] CrowdTints =
    {
        new Color32(50, 205, 50, 255), new Color32(255, 165, 0, 255), new Color32(144, 238, 144, 255), new Color32(210, 180, 140, 255),
        new Color32(173, 255, 47, 255), new Color32(124, 252, 0, 255), new Color32(152, 251, 152, 255), new Color32(64, 224, 208, 255)
    };
    private static readonly Color[] RareTints =
    {
        new Color32(255, 0, 0, 255), new Color32(218, 165, 32, 255), new Color32(255, 255, 0, 255), new Color32(147, 112, 219, 255),
        new Color32(250, 128, 114, 255)
    };

    private static MilestoneSprites art;
    private static int soundTimer;

    internal int Area { get; private set; }
    internal bool Friendly;
    /// <summary>On its way somewhere (controller), or held in place (stayPut).</summary>
    internal bool Busy;
    internal bool SayingGoodbye;
    internal float Speed = 3f;
    internal bool IsCarrying => carried != null;

    private GameLocation map;
    private Tilemap collision;
    private Sprite[] frames;
    private SpriteRenderer body, shade, carried;
    private Color tint, carriedTint;
    private Vector2 motion;
    private bool temporary;
    private float alpha = 1f, alphaChange, ticks, jumpSpeed, animated, carriedHeight;
    private int jump, closeCheck;

    /// <summary>All 64 frames of Characters/Junimo.</summary>
    internal static Sprite[] Frames => JunimoSprites.Frames(art != null ? art : art = Resources.Load<MilestoneSprites>("Cutscenes/MilestoneSprites"));

    internal static JunimoHelper Create(GameLocation map, int area, Vector3 position)
    {
        if (map == null || Frames == null) return null;
        var root = new GameObject("Junimo " + area);
        root.transform.SetParent(map.transform, false);
        root.transform.position = position;
        var junimo = root.AddComponent<JunimoHelper>();
        junimo.map = map;
        junimo.Area = area;
        junimo.collision = map.transform.Find("MapCollision")?.GetComponent<Tilemap>();
        junimo.frames = Frames;
        junimo.tint = AreaTints[Mathf.Clamp(area, 0, AreaTints.Length - 1)];
        junimo.body = Part(root.transform, "Body", Size, Rest);
        junimo.shade = Part(root.transform, "Shadow", Size, -12f * Pixel);
        Texture2D shadow = FishPondView.ShadowTexture;
        if (shadow != null) junimo.shade.sprite = AtlasSprites.FromTop(shadow, 0, 0, shadow.width, shadow.height, new Vector2(0.5f, 0.5f));
        junimo.Draw();
        return junimo;
    }

    internal static SpriteRenderer Part(Transform root, string name, float scale, float height)
    {
        var part = new GameObject(name);
        part.transform.SetParent(root, false);
        part.transform.localPosition = new Vector3(0f, height, 0f);
        part.transform.localScale = new Vector3(scale, scale, 1f);
        return part.AddComponent<SpriteRenderer>();
    }

    /// <summary>One of the crowd that rebuilds a room, in any colour.</summary>
    internal void BecomeTemporary()
    {
        temporary = true;
        tint = Random.value >= 0.01f ? CrowdTints[Random.Range(0, CrowdTints.Length)] :
            Random.value < 0.01f ? Color.white : RareTints[Random.Range(0, RareTints.Length)];
        Draw();
    }

    // ── What the rooms tell it ───────────────────────────────────────────────────────────────

    /// <summary>fadeBack.</summary>
    internal void FadeBack()
    {
        alpha = 0f;
        alphaChange = FadeIn;
    }

    internal void Appear() { alpha = 1f; alphaChange = 0f; }

    /// <summary>fadeAway: slower for one that stays where it is.</summary>
    internal void FadeAway() => alphaChange = Busy ? FadeOutStill : FadeOut;

    internal void Hide() { alpha = 0f; alphaChange = 0f; motion = Vector2.zero; }

    internal void MoveTo(Vector3 position) => transform.position = position;

    /// <summary>holdingBundle or holdingStar: over its head, 4 px or 20 px lower than its own height.</summary>
    internal void Hold(RectInt source, Color color)
    {
        Drop();
        // Position + (8, -48 + 20) for a bundle, + 4 for a star, from the held picture's top.
        float top = 48f - (source == StarSource ? 4f : 20f);
        carriedHeight = (32f + top - source.height * 4f * Size) * Pixel;
        carried = Part(transform, "Carried", Size, carriedHeight);
        carried.sprite = AtlasSprites.FromTop(frames[0].texture, source, new Vector2(0.5f, 0f));
        carriedTint = color;
        Draw();
    }

    internal void Drop()
    {
        if (carried != null) Destroy(carried.gameObject);
        carried = null;
    }

    /// <summary>jump, or jumpWithoutSound.</summary>
    internal void Jump(float speed = 8f, bool loud = true)
    {
        jumpSpeed = speed;
        jump = -1;
        if (loud) GameAudio.Play("dwop");
    }

    internal void Say(string line, bool junimoText = true, int delayMs = 0) =>
        FestivalActorFx.Speak(transform, line, 2f, junimoText, delayMs);

    /// <summary>PathFindController: along a free way to the tile.</summary>
    internal IEnumerator WalkTo(int x, int y)
    {
        Busy = true;
        Vector3 goal = map.TileCenter(x, y);
        var path = NpcPathfinder.FindPath(map, transform.position, goal, allowBlocked: true) ?? new List<Vector2> { goal };
        foreach (Vector2 point in path)
        {
            Vector3 next = new(point.x, point.y, transform.position.z);
            while ((transform.position - next).sqrMagnitude > 0.0001f)
            {
                Vector3 step = Vector3.MoveTowards(transform.position, next, Speed * Pixel / TickSeconds * Time.unscaledDeltaTime);
                Vector3 way = step - transform.position;
                motion = new Vector2(way.x, -way.y) / Mathf.Max(Time.unscaledDeltaTime, 0.0001f) * TickSeconds / Pixel;
                transform.position = step;
                yield return null;
            }
        }
        motion = Vector2.zero;
        Busy = false;
    }

    // ── update ───────────────────────────────────────────────────────────────────────────────

    private void Update()
    {
        animated += Time.unscaledDeltaTime * 1000f;
        for (ticks = Mathf.Min(ticks + Time.unscaledDeltaTime / TickSeconds, 30f); ticks >= 1f; ticks--) Tick();
        Draw();
    }

    private void Tick()
    {
        if (jump < 0)
        {
            jumpSpeed -= 0.5f;
            jump = Mathf.Min(0, jump - (int)jumpSpeed);
        }
        alpha = Mathf.Clamp01(alpha + alphaChange);
        if (alpha <= 0f) return;
        if (temporary)
        {
            if (Random.value >= 0.001f) return;
            Jump(loud: false);
            GameAudio.Play("junimoMeep1");
            return;
        }
        if (SayingGoodbye)
        {
            if (jump == 0 && Random.value < 0.01f)
            {
                Jump();
                if (Random.value < 0.15f) Say(CommunityCenterRooms.GoodbyeLine(), junimoText: false);
            }
            return;
        }
        soundTimer--;
        if (Busy) return;
        closeCheck -= 16;
        if (closeCheck <= 0 && alpha >= 1f)
        {
            closeCheck = 100;
            LookAround();
        }
        Move();
    }

    /// <summary>The farmer within five tiles: followed by a friend, fled by the others.</summary>
    private void LookAround()
    {
        var farmer = LocationManager.Instance?.LocalFarmer;
        if (farmer == null) return;
        Vector2 away = (farmer.StandingPosition - transform.position) * 64f;
        Vector2Int tiles = NpcPathfinder.WorldToTile(farmer.StandingPosition) - NpcPathfinder.WorldToTile(transform.position);
        if (Mathf.Abs(tiles.x) > 5 || Mathf.Abs(tiles.y) > 5) { motion = Vector2.zero; return; }
        if (!Friendly)
        {
            FadeAway();
            motion = new Vector2(-away.x, away.y).normalized * Speed;
        }
        else if (away.magnitude > Speed * 4f)
        {
            if (motion == Vector2.zero && soundTimer <= 0)
            {
                Jump();
                GameAudio.Play("junimoMeep1");
                soundTimer = 400;
            }
            if (Random.value < 0.007f) Jump(Random.Range(6, 9), loud: false);
            motion = new Vector2(away.x, -away.y).normalized * Speed;
        }
        else motion = Vector2.zero;
    }

    /// <summary>Each way on its own, by whole pixels, where nothing is in the way.</summary>
    private void Move()
    {
        if (motion == Vector2.zero) return;
        bool moved = false;
        foreach (Vector3 step in new[] { new Vector3((int)motion.x, 0f, 0f) * Pixel, new Vector3(0f, -(int)motion.y, 0f) * Pixel })
        {
            if (!IsFree(transform.position + step)) continue;
            transform.position += step;
            moved = true;
        }
        if (!moved || Random.value >= 0.005f) return;
        Vector3 corner = WorldSprite.Corner(map);
        var trail = WorldSprite.AddRow(map, Random.value < 0.5f ? 10 : 11,
            new Vector2(transform.position.x - corner.x, corner.y - transform.position.y) * 64f - new Vector2(32f, 32f));
        if (trail == null) return;
        trail.Tint = tint;
        trail.Motion = motion / 4f;
        trail.AlphaFade = 0.01f;
        trail.Scale = trail.Alpha = 0.75f;
    }

    private bool IsFree(Vector3 at)
    {
        if (collision == null) return true;
        for (int i = 0; i < 4; i++)
            if (collision.HasTile(collision.WorldToCell(at + new Vector3(i % 2 == 0 ? -0.37f : 0.37f, i < 2 ? -0.24f : 0.24f, 0f)))) return false;
        return true;
    }

    private void Draw()
    {
        bool visible = alpha > 0f;
        body.enabled = shade.enabled = visible;
        if (carried != null) carried.enabled = visible;
        if (!visible) return;
        body.flipX = !SayingGoodbye && carried == null && Mathf.Abs(motion.x) > Mathf.Abs(motion.y) && motion.x < 0f;
        body.sprite = frames[Frame()];
        body.color = shade.color = new Color(tint.r, tint.g, tint.b, alpha);
        float lift = -jump * Pixel;
        body.transform.localPosition = new Vector3(0f, Rest + lift, 0f);
        float spread = Size * (1f + jump / 160f);
        shade.transform.localScale = new Vector3(spread, spread, 1f);
        int order = WorldSortOrder.GetOrder(transform.position.y);
        body.sortingOrder = order;
        shade.sortingOrder = order - 1;
        if (carried == null) return;
        carried.transform.localPosition = new Vector3(0f, carriedHeight + lift, 0f);
        carried.color = new Color(carriedTint.r, carriedTint.g, carriedTint.b, alpha);
        carried.sortingOrder = order + 1;
    }

    private int Frame()
    {
        if (temporary) return 12 + Step(4, 100);
        if (SayingGoodbye) return Area % 2 == 0 ? 16 + Step(8, 50) : 28 + Step(4, 80);
        if (motion == Vector2.zero) return 8 + Step(4, 100);
        if (carried != null) return 44 + Step(4, 200);
        if (Mathf.Abs(motion.x) > Mathf.Abs(motion.y)) return 16 + Step(8, 50);
        return (motion.y < 0f ? 32 : 0) + Step(8, 50);
    }

    private int Step(int count, int ms) => (int)(animated / ms) % count;
}
