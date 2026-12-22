using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Mermaid's boat at the Night Market (Locations/MermaidHouse.cs): three seconds after the farmer comes in
/// "mermaidSong" starts and with it the 68 s show: the curtains open, she sings on her rock, from 30 s the sea with the
/// big mermaid fills the screen, then the choir comes and stays, and at 67.5 s the curtains close. From 68 s on the five
/// clams (Buildings 56-60 at 2-6, 6) sound; 1 5 4 2 3 brings the fairies' echo and, once, a Pearl. A menu halts it all.
/// </summary>
internal sealed class MermaidShow : MonoBehaviour
{
    private const float FrameMs = 769.2308f, ClamsFrom = 68000f;

    private static readonly int[] Singing =
    {
        1, 0, 2, 0, 1, 0, 2, 0, 3, 3, 3, 4, 3, 3, 3, 4, 3, 3, 3, 4, 3, 3, 3, 4, 3, 3, 3, 4, 3, 3, 4, 4, 3, 3, 3, 3, 0, 0, 0, 0,
        3, 3, 3, 4, 3, 3, 3, 4, 3, 3, 3, 4, 3, 3, 3, 4, 3, 3, 3, 4, 3, 3, 4, 4, 3, 3, 3, 3, 0, 0, 0, 0, 3, 3, 3, 3, 4, 4, 4, 4,
        3, 3, 3, 3, 0, 0, 5, 6, 5, 6, 7, 8, 8
    };

    private static readonly int[] Pitches = { 300, 600, 800, 1000, 1200 };
    private static readonly Color[] Glows =
    {
        new Color32(255, 105, 180, 255), new Color32(255, 165, 0, 255), Color.yellow, Color.cyan, new Color32(0, 255, 0, 255)
    };
    private static readonly int[] Song = { 0, 4, 3, 1, 2 };
    // The fairies that answer: when, where (map pixels / 4) and how many turns of their wings.
    private static readonly (int At, int X, int Y, int Loops)[] Fairies =
        { (885, 28, 49, 121), (1270, 108, 49, 117), (1655, 88, 39, 113), (2040, 48, 39, 19), (2425, 68, 29, 15) };
    // Swimmers past the big mermaid: from the left quarter, the right one, and again.
    private static readonly (float At, float X)[] Swimmers = { (36923f, 0.25f), (40000f, 0.75f), (43077f, 0.25f), (46154f, 0.75f) };
    private static readonly (int Y, Color Color)[] Choir = { (50, new Color32(255, 165, 0, 255)), (90, Color.cyan), (130, new Color32(0, 255, 0, 255)) };
    private static readonly (int Tail, Color Color, int Fish, float Phase)[] Waves =
    {
        (0, new Color32(0, 255, 0, 255), 177, 0f), (1, Color.cyan, 161, 4f), (2, new Color32(255, 165, 0, 255), 129, 3f),
        (3, new Color32(255, 105, 180, 255), 145, 2f)
    };

    private GameLocation map;
    private Texture2D sheet;
    private Vector3 corner;
    private Func<bool> gotPearl;
    private Action<Action<bool>> givePearl;
    private SpriteRenderer singer, leftFairy, rightFairy, leftCurtain, rightCurtain, bigMermaid;
    private readonly SpriteRenderer[] choirLeft = new SpriteRenderer[6], choirRight = new SpriteRenderer[6];
    private float roomMs, showMs, before, open, curtain, sea, big, left, right, last, fairyMs;
    private int leftWidth = -1;
    private bool playing;
    private readonly List<Vector2> bubbles = new();
    private readonly List<(Vector2 At, float Born)> sparkles = new();
    private readonly List<int> tones = new();
    private readonly List<WorldSprite> echo = new();
    private int echoed = 5;

    internal static void Attach(GameLocation map, Func<bool> gotPearl, Action<Action<bool>> givePearl)
    {
        if (map == null || map.LocationName != "MermaidHouse" || map.GetComponent<MermaidShow>() != null) return;
        var show = map.gameObject.AddComponent<MermaidShow>();
        show.gotPearl = gotPearl;
        show.givePearl = givePearl;
    }

    private void OnEnable() => Build();

    /// <summary>resetLocalState: each visit starts the show again.</summary>
    private void Build()
    {
        map = GetComponent<GameLocation>();
        sheet = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet("temporary_sprites_1");
        corner = WorldSprite.Corner(map);
        roomMs = showMs = before = open = curtain = sea = big = left = right = last = fairyMs = 0f;
        leftWidth = -1;
        playing = false;
        echoed = 5;
        bubbles.Clear();
        sparkles.Clear();
        tones.Clear();
        GameAudio.PlayMusic("none");
        if (sheet == null || singer != null) return;
        int over = WorldSortOrder.LayerBuildings + 2;
        singer = Part("Mermaid", 58f, 54f, over);
        leftFairy = Part("Fairy", 27f, 29f, over);
        rightFairy = Part("Fairy", 97f, 29f, over);
        leftCurtain = Part("Curtain", 16f, 16f, over + 1);
        rightCurtain = Part("Curtain", 73f, 16f, over + 1);
        int front = WorldSortOrder.LayerFront + 80;
        for (int i = 0; i < Choir.Length; i++)
        {
            for (int coat = 0; coat < 2; coat++)
            {
                var picture = new RectInt(192 + coat * 16, 0, 16, 32);
                choirLeft[i * 2 + coat] = Part("Choir", -20f - i * 10f, Choir[i].Y, front + coat, picture);
                choirRight[i * 2 + coat] = Part("Choir", 150f + i * 10f, Choir[i].Y, front + coat, picture);
                choirRight[i * 2 + coat].flipX = true;
                // Turned about its left edge, so it stands one width further on.
                choirRight[i * 2 + coat].transform.position += new Vector3(1f, 0f, 0f);
            }
        }
        bigMermaid = Part("Big mermaid", 43f, 180f, front);
    }

    private SpriteRenderer Part(string name, float x, float y, int order, RectInt source = default)
    {
        var part = new GameObject(name).AddComponent<SpriteRenderer>();
        part.transform.SetParent(transform, false);
        part.transform.position = corner + new Vector3(x / 16f, -y / 16f, 0f);
        part.sortingOrder = order;
        if (source.width > 0) part.sprite = Cut(source);
        return part;
    }

    private Sprite Cut(RectInt source) => AtlasSprites.FromTop(sheet, source, new Vector2(0f, 1f));

    private bool Passed(float at) => before < at && showMs >= at;

    private void Update()
    {
        if (sheet == null || map == null) return;
        bool halted = GameUi.IsModalOpen || Time.timeScale == 0f;
        GameAudio.PauseMusic(halted && playing);
        if (halted) return;
        float ms = Time.deltaTime * 1000f, step = ms * 60f / 1000f * 0.01f;
        roomMs += ms;
        if (!playing && roomMs >= 3000f)
        {
            playing = true;
            GameAudio.PlayMusic("mermaidSong");
        }
        before = showMs;
        if (playing) showMs += ms;
        if (showMs is > 0f and < 1000f) curtain = 0.0004f;
        if (Passed(67500f)) curtain = -0.0003f;
        open = Mathf.Clamp01(open + curtain * ms);
        if (showMs is >= 30000f and < 50000f) { sea = Mathf.Min(1f, sea + step); big = sea; }
        else if (showMs >= 52308f) { sea = Mathf.Max(0f, sea - step); big = sea; }
        if (showMs is > 27692f and < 55385f)
        {
            if (before % 769f > showMs % 769f)
                bubbles.Add(new Vector2(UnityEngine.Random.Range(0f, HudCanvas.Width - 64f), HudCanvas.Height));
            for (int i = 0; i < bubbles.Count; i++) bubbles[i] += Vector2.down * (0.1f * ms);
        }
        if (showMs is >= 58462f and < 60000f) left = Mathf.Min(1f, left + step);
        if (showMs is >= 60000f and < 62000f) right = Mathf.Min(1f, right + step);
        if (showMs is >= 61538f and < 63538f) last = Mathf.Min(1f, last + step);
        if (Passed(64808f))
        {
            WorldSprite.Sprinkle(map, 5, 5, 9, 5, 2000, 100, Color.white);
            for (int i = 0; i < 200; i++) sparkles.Add((BesideTheMap(), showMs + i * 10f));
        }
        UpdateEcho(ms);
        DrawRoom();
    }

    /// <summary>Utility.getRandomPositionOnScreenNotOnMap.</summary>
    private Vector2 BesideTheMap()
    {
        var at = new Vector2(UnityEngine.Random.Range(0f, 1f), UnityEngine.Random.Range(0f, 1f));
        Camera view = Camera.main;
        for (int tries = 0; view != null && tries < 40; tries++)
        {
            Vector3 world = view.ViewportToWorldPoint(new Vector3(at.x, 1f - at.y, 0f)) - corner;
            if (world.x < 0f || world.x > 9f || world.y > 0f || world.y < -12f) break;
            at = new Vector2(UnityEngine.Random.Range(0f, 1f), UnityEngine.Random.Range(0f, 1f));
        }
        return at;
    }

    private void DrawRoom()
    {
        singer.sprite = Cut(new RectInt(Singing[Mathf.Min((int)(showMs / FrameMs), Singing.Length - 1)] * 28, 80, 28, 36));
        Sprite wings = Cut(new RectInt(2 + (int)(roomMs % 400f / 100f) * 19, 127, 19, 18));
        leftFairy.sprite = rightFairy.sprite = wings;
        float turn = showMs / 1000f;
        // Four map pixels around their place; y grows downwards.
        leftFairy.transform.position = corner + new Vector3(27f + Mathf.Sin(turn) * 4f, -29f - Mathf.Cos(turn) * 4f, 0f) / 16f;
        rightFairy.transform.position = corner + new Vector3(97f + Mathf.Cos(turn + 0.1f) * 4f, -29f - Mathf.Sin(turn + 0.1f) * 4f, 0f) / 16f;
        int width = (int)(57f * (1f - open));
        if (width != leftWidth)
        {
            leftWidth = width;
            leftCurtain.sprite = width <= 0 ? null : Cut(new RectInt((int)(144f + 57f * open), 119, width, 81));
            rightCurtain.sprite = width <= 0 ? null : Cut(new RectInt(200, 119, width, 81));
        }
        rightCurtain.transform.position = corner + new Vector3((73f + 57f * open) / 16f, -1f, 0f);
        for (int i = 0; i < choirLeft.Length; i++)
        {
            Color color = i % 2 == 0 ? Color.white : Choir[i / 2].Color;
            choirLeft[i].color = new Color(color.r, color.g, color.b, left);
            choirRight[i].color = new Color(color.r, color.g, color.b, right);
        }
        bigMermaid.sprite = BigMermaid;
        bigMermaid.color = new Color(1f, 1f, 1f, last);
    }

    private Sprite BigMermaid => Cut(new RectInt(57 * ((int)showMs % 1538 / 769), 0, 57, 70));

    // ── The sea over the whole screen ─────────────────────────────────────────────────────────

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || sheet == null || LocationManager.Instance?.CurrentLocation != map) return;
        if (sea <= 0f && (sparkles.Count == 0 || showMs > sparkles[^1].Born + 900f)) return;
        Matrix4x4 previous = HudCanvas.Begin(-9);
        float width = HudCanvas.Width, height = HudCanvas.Height, turn = showMs / 1000f;
        if (sea > 0f)
        {
            Color tint = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, sea);
            GUI.DrawTexture(new Rect(0f, 0f, width, height), Texture2D.whiteTexture);
            GUI.color = tint;
            int band = (int)height / 4;
            float drift = showMs / 6f % 448f;
            for (float x = -448f; x < width + 448f; x += 448f)
                foreach (var (tail, color, fish, phase) in Waves)
                {
                    float way = tail % 2 == 0 ? -drift : drift, y = band * (tail + 1);
                    Blit(new Rect(144, 32, 112, 48), new Vector2(x + (int)way, y - band * 3 / 4), color, sea);
                    Blit(new Rect(fish, 0, 16, 16), new Vector2(x + 112f + way, y - band / 4f + Mathf.Sin(turn + phase) * 64f), Color.white, sea, tail % 2 == 1);
                }
            Blit(new Rect(57 * ((int)showMs % 1538 / 769), 0, 57, 70), new Vector2(width / 2f - 112f + Mathf.Sin(turn) * 128f,
                height / 2f - 140f + Mathf.Cos(turn * 2f + Mathf.PI / 2f) * 64f), Color.white, big);
            foreach (var (at, x) in Swimmers)
            {
                float age = showMs - at;
                if (age < 0f) continue;
                int frame = (int)(age / 192f) % 4;
                if (frame == 3) frame = 1;
                Blit(new Rect(67 + frame * 24, 189, 24, 53), new Vector2(width * x + 32f * Mathf.Sin(age * 2f * Mathf.PI / 2000f),
                    height - 1f - 4f * age * 60f / 1000f), Color.white, 1f);
            }
            foreach (Vector2 bubble in bubbles)
                Blit(new Rect(132, 20, 8, 8), bubble + new Vector2(Mathf.Sin(turn * 4f + bubble.x) * 24f, 0f), Color.white, sea);
        }
        foreach (var (at, born) in sparkles)
        {
            int frame = (int)((showMs - born) / 100f);
            if (showMs >= born && frame < 9) Blit(new Rect(frame * 16, 146, 16, 13), new Vector2(at.x * width, at.y * height), Color.white, 1f);
        }
        HudCanvas.End(previous);
    }

    private void Blit(Rect source, Vector2 at, Color color, float alpha, bool flipped = false)
    {
        Color tint = GUI.color;
        GUI.color = new Color(color.r, color.g, color.b, color.a * Mathf.Clamp01(alpha));
        float x = source.x / sheet.width, wide = source.width / sheet.width;
        GUI.DrawTextureWithTexCoords(new Rect(at.x, at.y, source.width * 4f, source.height * 4f), sheet,
            new Rect(flipped ? x + wide : x, 1f - source.yMax / sheet.height, flipped ? -wide : wide, source.height / sheet.height));
        GUI.color = tint;
    }

    // ── The clams ─────────────────────────────────────────────────────────────────────────────

    /// <summary>MermaidHouse.checkAction: silent until the show is over.</summary>
    internal static bool TryClam(Vector2? pointer, CharacterMotor farmer)
    {
        var show = LocationManager.Instance?.CurrentLocation?.GetComponent<MermaidShow>();
        if (show == null) return false;
        for (int clam = 0; clam < 5; clam++)
        {
            if (!NpcShop.HitActionTile(pointer, farmer.StandingPosition, farmer.Facing, 2 + clam, 6)) continue;
            if (show.showMs >= ClamsFrom && show.fairyMs <= 0f) show.Touch(clam, farmer);
            return true;
        }
        return false;
    }

    private void Tone(int clam)
    {
        GameAudio.PlayPitched("clam_tone", Pitches[clam]);
        var glow = WorldSprite.Add(map, sheet, new RectInt(125, 126, 11, 12), new Vector2(35f + clam * 16f, 98f) * 4f);
        if (glow == null) return;
        glow.Tint = Glows[clam];
        glow.FrameMs = 1000f;
        glow.AlphaFade = 0.03f;
        glow.SortingOrder = WorldSortOrder.LayerBuildings + 1;
    }

    private void Touch(int clam, CharacterMotor farmer)
    {
        Tone(clam);
        tones.Add(clam);
        if (tones.Count > 5) tones.RemoveAt(0);
        if (tones.Count < 5 || gotPearl()) return;
        for (int i = 0; i < 5; i++) if (tones[i] != Song[i]) return;
        tones.Clear();
        farmer.SetMovement(Vector2.zero);
        farmer.IsMovementEnabled = false;
        listener = farmer;
        fairyMs = 3500f;
        echoed = 0;
        foreach (var (at, x, y, loops) in Fairies)
        {
            var fairy = WorldSprite.Add(map, sheet, new RectInt(2, 127, 19, 18), new Vector2(x, y) * 4f);
            if (fairy == null) continue;
            fairy.DelayMs = at;
            fairy.FrameMs = 96f;
            fairy.Frames = 4;
            fairy.Loops = loops;
            echo.Add(fairy);
        }
    }

    private CharacterMotor listener;

    private void UpdateEcho(float ms)
    {
        if (fairyMs <= 0f) return;
        fairyMs -= ms;
        while (echoed < 5 && 3500f - fairyMs >= Fairies[echoed].At) Tone(Song[echoed++]);
        if (listener != null && fairyMs < 100f) listener.FaceTowards(Vector2.down);
        else if (listener != null && fairyMs < 200f && listener.Facing.y > 0.5f) listener.FaceTowards(Vector2.right);
        if (fairyMs > 0f) return;
        foreach (WorldSprite fairy in echo) if (fairy != null) fairy.AlphaFade = 0.01f;
        echo.Clear();
        givePearl(_ => Release());
    }

    private void Release()
    {
        if (listener != null) listener.IsMovementEnabled = true;
        listener = null;
    }

    private void OnDisable()
    {
        GameAudio.PauseMusic(false);
        Release();
    }
}
