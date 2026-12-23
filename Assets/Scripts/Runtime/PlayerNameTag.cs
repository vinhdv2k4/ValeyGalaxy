using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bảng tên trên đầu một người chơi khác: chữ lớn có viền, nằm trên tấm nền tối để đọc rõ ở mức
/// zoom khi chơi. Người được thưởng trên bảng xếp hạng mùa đeo huy hiệu thứ hạng cùng vương
/// miện vàng / huy chương bạc / huy chương đồng, khung màu lấp lánh, và hạng nhất có tia sáng. Ai từng
/// đạt mốc Kim Cương có khung tên màu kim cương và danh hiệu phía trên bảng tên.
/// <para>
/// Đây là một object gốc riêng bám theo nhân vật, không phải con của nó: nhân vật dùng
/// SortingGroup theo chiều Y nên mọi thứ bên trong vẫn có thể bị cây, mái nhà che mất.
/// </para>
/// </summary>
public sealed class PlayerNameTag : MonoBehaviour
{
    // One texel = one world pixel, matching the farmer sprites (16 per tile).
    private const float PixelsPerUnit = 16f;
    private const int FontSize = 64;
    // About 0.4 world units per line: a clear read at the gameplay zoom (~21 tiles tall).
    private const float CharacterSize = 0.0625f;
    private const float PlateHeight = 0.56f;
    private const float PadX = 0.22f;
    private const float FrameThickness = 0.09f;
    private const float BadgeHeight = 0.42f;
    private const float BadgeGap = 0.12f;
    private const float OutlineOffset = 0.035f;
    private const float GapAboveHead = 0.08f;
    // Top of the Default layer, above every world sprite.
    private const int BaseOrder = 32000;

    private static readonly Color OutlineColor = new(0.08f, 0.05f, 0.03f, 1f);
    private static readonly Color PlateColor = new(0.07f, 0.05f, 0.04f, 0.78f);
    private static readonly Color PlainFrame = new(0.36f, 0.22f, 0.12f, 0.9f);
    private static readonly Color PlainName = new(1f, 0.95f, 0.78f, 1f);
    private static readonly Color BadgeTextColor = new(0.16f, 0.09f, 0.04f, 1f);

    private readonly struct RankStyle
    {
        public readonly Color Main, Shade, Light, Name;
        public RankStyle(Color main, Color shade, Color light, Color name)
        {
            Main = main; Shade = shade; Light = light; Name = name;
        }
    }

    private static readonly RankStyle Gold = new(new Color(1f, 0.8f, 0.22f), new Color(0.78f, 0.47f, 0.08f),
        new Color(1f, 0.97f, 0.7f), new Color(1f, 0.87f, 0.38f));
    private static readonly RankStyle Silver = new(new Color(0.84f, 0.88f, 0.95f), new Color(0.52f, 0.58f, 0.68f),
        Color.white, new Color(0.9f, 0.94f, 1f));
    private static readonly RankStyle Bronze = new(new Color(0.9f, 0.56f, 0.3f), new Color(0.6f, 0.32f, 0.14f),
        new Color(1f, 0.82f, 0.62f), new Color(1f, 0.8f, 0.62f));
    private static readonly RankStyle Ranked = new(new Color(0.47f, 0.77f, 1f), new Color(0.28f, 0.52f, 0.85f),
        new Color(0.85f, 0.95f, 1f), PlainName);

    private static readonly RankStyle Diamond = new(new Color(0.45f, 0.92f, 0.95f), new Color(0.2f, 0.6f, 0.75f),
        new Color(0.92f, 1f, 1f), new Color(0.8f, 0.98f, 1f));
    private const float TitleScale = 0.7f;
    private const float TitleHeight = 0.34f;

    private static Font font;
    private static Sprite plateSprite, sparkleSprite;
    private static readonly Dictionary<int, Sprite> Emblems = new();

    private Transform target;
    private float headHeight;
    private Transform visual;
    private SpriteRenderer frame, plate, badgePlate, emblem;
    private TextMesh nameText, badgeText, titleText, titleShadow;
    private string title = "";
    private readonly TextMesh[] nameOutline = new TextMesh[8];
    private readonly SpriteRenderer[] sparkles = new SpriteRenderer[3];
    private readonly float[] sparkleCycle = new float[3];
    private float emblemBaseY;
    private int rank = -1;
    private bool layoutDirty = true;
    private bool visible = true;

    /// <summary>
    /// Bảng tên cho <paramref name="farmer"/>, đặt ngay trên đỉnh đầu nhân vật. Tự ẩn khi nhân
    /// vật bị ẩn và tự huỷ khi nhân vật bị huỷ.
    /// </summary>
    internal static PlayerNameTag Create(Transform farmer, string displayName)
    {
        var go = new GameObject("NameTag_" + displayName);
        var tag = go.AddComponent<PlayerNameTag>();
        tag.target = farmer;
        tag.headHeight = HeadHeight(farmer);
        tag.Build(displayName);
        tag.SetHonour(0, "");
        tag.LateUpdate();
        return tag;
    }

    /// <summary>Hạng được thưởng trên bảng xếp hạng mùa (1 = cao nhất, 0 khi không có) và danh hiệu Kim Cương (rỗng khi chưa có).</summary>
    internal void SetHonour(int value, string honour)
    {
        value = Mathf.Max(0, value);
        honour ??= "";
        if (value == rank && honour == title) return;
        rank = value;
        title = honour;
        ApplyStyle();
        layoutDirty = true;
    }

    /// <summary>Ẩn/hiện theo ý người gọi (ví dụ khi đang xem cutscene), ngoài việc theo nhân vật.</summary>
    internal void SetVisible(bool show) => visible = show;

    internal void SetName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName) || displayName == nameText.text) return;
        nameText.text = displayName;
        foreach (var outline in nameOutline) outline.text = displayName;
        gameObject.name = "NameTag_" + displayName;
        layoutDirty = true;
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            Destroy(gameObject);
            return;
        }
        transform.position = target.position + new Vector3(0f, headHeight + GapAboveHead, 0f);
        bool show = visible && target.gameObject.activeInHierarchy;
        if (visual.gameObject.activeSelf != show) visual.gameObject.SetActive(show);
        if (!show) return;
        if (layoutDirty) Layout();
        Animate();
    }

    // ── Construction ────────────────────────────────────────────────────────────────────

    private void Build(string displayName)
    {
        visual = new GameObject("Visual").transform;
        visual.SetParent(transform, false);

        frame = MakeSprite("Frame", PlateSprite(), BaseOrder);
        plate = MakeSprite("Plate", PlateSprite(), BaseOrder + 1);
        plate.color = PlateColor;
        badgePlate = MakeSprite("BadgePlate", PlateSprite(), BaseOrder + 2);
        badgeText = MakeText("BadgeText", BaseOrder + 3);

        for (int i = 0; i < nameOutline.Length; i++)
        {
            nameOutline[i] = MakeText("NameOutline", BaseOrder + 3);
            nameOutline[i].color = OutlineColor;
            nameOutline[i].text = displayName;
        }
        nameText = MakeText("Name", BaseOrder + 4);
        nameText.text = displayName;

        titleShadow = MakeText("TitleShadow", BaseOrder + 3);
        titleText = MakeText("Title", BaseOrder + 4);
        titleShadow.characterSize = titleText.characterSize = CharacterSize * TitleScale;
        titleShadow.color = OutlineColor;
        titleText.color = Diamond.Main;

        emblem = MakeSprite("Emblem", null, BaseOrder + 5);
        emblem.drawMode = SpriteDrawMode.Simple;
        for (int i = 0; i < sparkles.Length; i++)
        {
            sparkles[i] = MakeSprite("Sparkle", SparkleSprite(), BaseOrder + 6);
            sparkles[i].drawMode = SpriteDrawMode.Simple;
            sparkleCycle[i] = -1f;
        }
    }

    private SpriteRenderer MakeSprite(string name, Sprite sprite, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(visual, false);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.drawMode = SpriteDrawMode.Sliced;
        renderer.sortingOrder = order;
        return renderer;
    }

    private TextMesh MakeText(string name, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(visual, false);
        var text = go.AddComponent<TextMesh>();
        text.font = LabelFont();
        text.fontSize = FontSize;
        text.characterSize = CharacterSize;
        text.fontStyle = FontStyle.Bold;
        text.richText = false;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = text.font.material;
        renderer.sortingOrder = order;
        return text;
    }

    private void ApplyStyle()
    {
        bool ranked = rank > 0;
        bool titled = title.Length > 0;
        RankStyle style = FrameStyle();
        frame.color = ranked || titled ? style.Main : PlainFrame;
        nameText.color = rank is >= 1 and <= 3 || titled ? style.Name : PlainName;
        titleText.text = titleShadow.text = title;
        titleText.gameObject.SetActive(titled);
        titleShadow.gameObject.SetActive(titled);

        badgePlate.gameObject.SetActive(ranked);
        badgeText.gameObject.SetActive(ranked);
        if (ranked)
        {
            badgePlate.color = style.Main;
            badgeText.color = BadgeTextColor;
            badgeText.text = "#" + rank;
        }

        Sprite emblemSprite = rank is >= 1 and <= 3 ? EmblemSprite(rank) : null;
        emblem.sprite = emblemSprite;
        emblem.gameObject.SetActive(emblemSprite != null);
        foreach (var sparkle in sparkles) sparkle.gameObject.SetActive(rank == 1);
    }

    private void Layout()
    {
        float nameWidth = Width(nameText);
        if (nameWidth <= 0f && !string.IsNullOrEmpty(nameText.text)) return; // mesh not built yet
        bool ranked = rank > 0;
        float badgeWidth = ranked ? Width(badgeText) + 0.2f : 0f;
        float gap = ranked ? BadgeGap : 0f;
        float inner = badgeWidth + gap + nameWidth;
        float plateWidth = inner + 2f * PadX;

        plate.size = new Vector2(plateWidth, PlateHeight);
        frame.size = new Vector2(plateWidth + 2f * FrameThickness, PlateHeight + 2f * FrameThickness);
        float left = -inner * 0.5f;
        if (ranked)
        {
            badgePlate.size = new Vector2(badgeWidth, BadgeHeight);
            badgePlate.transform.localPosition = new Vector3(left + badgeWidth * 0.5f, 0f, 0f);
            badgeText.transform.localPosition = new Vector3(left + badgeWidth * 0.5f, 0f, 0f);
        }
        var nameAt = new Vector3(left + badgeWidth + gap + nameWidth * 0.5f, 0f, 0f);
        nameText.transform.localPosition = nameAt;
        for (int i = 0; i < nameOutline.Length; i++)
        {
            float angle = i * Mathf.PI * 0.25f;
            nameOutline[i].transform.localPosition =
                nameAt + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * OutlineOffset;
        }

        // The plate's bottom edge rests on the anchor just above the farmer's head.
        float plateHalf = PlateHeight * 0.5f + FrameThickness;
        visual.localPosition = new Vector3(0f, plateHalf, 0f);
        if (emblem.sprite != null)
            emblemBaseY = plateHalf + emblem.sprite.bounds.extents.y + 0.04f + (title.Length > 0 ? TitleHeight : 0f);
        titleText.transform.localPosition = new Vector3(0f, plateHalf + TitleHeight * 0.5f, 0f);
        titleShadow.transform.localPosition = titleText.transform.localPosition + new Vector3(OutlineOffset, -OutlineOffset, 0f);
        layoutDirty = false;
    }

    private float Width(TextMesh text)
    {
        var renderer = text.GetComponent<MeshRenderer>();
        return renderer == null ? 0f : renderer.bounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
    }

    // ── Animation ───────────────────────────────────────────────────────────────────────

    private void Animate()
    {
        if ((rank < 1 || rank > 3) && title.Length == 0) return;
        RankStyle style = FrameStyle();
        float time = Time.time;

        // The frame catches the light, and the crown or medal floats a pixel up and down.
        float shine = 0.5f + 0.5f * Mathf.Sin(time * (rank == 1 ? 3.2f : 2.4f));
        frame.color = Color.Lerp(style.Main, style.Light, shine * (rank == 1 ? 0.7f : 0.45f));
        if (rank < 1) return;
        badgePlate.color = Color.Lerp(style.Main, style.Light, shine * 0.35f);
        float bob = Mathf.Round(Mathf.Sin(time * 2.2f) * 1.5f) / PixelsPerUnit;
        emblem.transform.localPosition = new Vector3(0f, emblemBaseY + bob, 0f);

        if (rank != 1) return;
        float halfWidth = plate.size.x * 0.5f + FrameThickness;
        float halfHeight = PlateHeight * 0.5f + FrameThickness;
        for (int i = 0; i < sparkles.Length; i++)
        {
            // Each sparkle twinkles once per cycle, then moves to a new spot on the frame.
            float cycle = time * 0.8f + i / (float)sparkles.Length;
            float progress = cycle - Mathf.Floor(cycle);
            float wave = Mathf.Floor(cycle);
            if (wave != sparkleCycle[i])
            {
                sparkleCycle[i] = wave;
                float side = Random.value < 0.5f ? -1f : 1f;
                sparkles[i].transform.localPosition = Random.value < 0.6f
                    ? new Vector3(Random.Range(-halfWidth, halfWidth), side * halfHeight, 0f)
                    : new Vector3(side * halfWidth, Random.Range(-halfHeight, halfHeight), 0f);
            }
            float pulse = Mathf.Sin(progress * Mathf.PI);
            sparkles[i].transform.localScale = Vector3.one * pulse;
            sparkles[i].color = new Color(1f, 0.98f, 0.8f, pulse);
        }
    }

    // ── Shared assets ───────────────────────────────────────────────────────────────────

    private RankStyle FrameStyle() => rank < 1 && title.Length > 0 ? Diamond : StyleFor(rank);

    private static RankStyle StyleFor(int rank) => rank switch
    {
        1 => Gold,
        2 => Silver,
        3 => Bronze,
        _ => Ranked
    };

    /// <summary>Top of the farmer's body or hair sprite above their transform, in world units.</summary>
    private static float HeadHeight(Transform farmer)
    {
        float top = float.NegativeInfinity;
        foreach (string part in new[] { "Body", "Hair" })
        {
            var renderer = farmer.Find(part)?.GetComponent<SpriteRenderer>();
            if (renderer != null && renderer.sprite != null)
                top = Mathf.Max(top, renderer.bounds.max.y - farmer.position.y);
        }
        return float.IsInfinity(top) ? 1.25f : Mathf.Clamp(top, 0.8f, 2.5f);
    }

    private static Font LabelFont()
    {
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return font;
    }

    private static Sprite PlateSprite()
    {
        if (plateSprite != null) return plateSprite;
        // A white rounded rectangle, nine-sliced and tinted per piece.
        var texture = Pixels(new[]
        {
            ".###.",
            "#####",
            "#####",
            "#####",
            ".###."
        }, _ => Color.white, false);
        plateSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), PixelsPerUnit, 0, SpriteMeshType.FullRect, new Vector4(2, 2, 2, 2));
        return plateSprite;
    }

    private static Sprite SparkleSprite()
    {
        if (sparkleSprite != null) return sparkleSprite;
        var texture = Pixels(new[]
        {
            "..#..",
            "..#..",
            "##L##",
            "..#..",
            "..#.."
        }, c => c == 'L' ? Color.white : new Color(1f, 0.93f, 0.6f), false);
        sparkleSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), PixelsPerUnit);
        return sparkleSprite;
    }

    /// <summary>A gold crown for first place, a silver or bronze medal for second and third.</summary>
    private static Sprite EmblemSprite(int rank)
    {
        if (Emblems.TryGetValue(rank, out var cached) && cached != null) return cached;
        RankStyle style = StyleFor(rank);
        string[] rows = rank == 1
            ? new[]
            {
                "L.....L.....L",
                "#.....#.....#",
                "##...###...##",
                "###.#####.###",
                "#############",
                "#LL##########",
                "hhhRhhBhhRhhh",
                "hhhhhhhhhhhhh"
            }
            : new[]
            {
                "rr.....bb",
                ".rr...bb.",
                "..rr.bb..",
                "...rbb...",
                "..#####..",
                ".#LL###h.",
                ".#L####h.",
                ".#####hh.",
                "..hhhhh.."
            };
        var texture = Pixels(rows, c => c switch
        {
            '#' => style.Main,
            'h' => style.Shade,
            'L' => style.Light,
            'R' => new Color(0.9f, 0.16f, 0.2f),
            'B' => new Color(0.25f, 0.55f, 1f),
            'r' => new Color(0.82f, 0.2f, 0.22f),
            'b' => new Color(0.24f, 0.42f, 0.86f),
            _ => Color.clear
        }, true);
        var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), PixelsPerUnit);
        Emblems[rank] = sprite;
        return sprite;
    }

    /// <summary>
    /// Pixel art from rows of characters ('.' is empty, top row first). With
    /// <paramref name="outlined"/>, a dark one-pixel outline is drawn around the shape.
    /// </summary>
    private static Texture2D Pixels(string[] rows, System.Func<char, Color> palette, bool outlined)
    {
        int pad = outlined ? 1 : 0;
        int height = rows.Length, width = rows[0].Length;
        var texture = new Texture2D(width + 2 * pad, height + 2 * pad, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        var pixels = new Color[texture.width * texture.height];
        bool Filled(int x, int y) => x >= 0 && y >= 0 && x < width && y < height && rows[y][x] != '.';
        for (int ty = 0; ty < texture.height; ty++)
        for (int tx = 0; tx < texture.width; tx++)
        {
            int x = tx - pad, y = height - 1 - (ty - pad);
            Color color = Color.clear;
            if (Filled(x, y)) color = palette(rows[y][x]);
            else if (outlined)
            {
                for (int dy = -1; dy <= 1 && color.a == 0f; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (Filled(x + dx, y + dy)) { color = OutlineColor; break; }
            }
            pixels[ty * texture.width + tx] = color;
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }
}
