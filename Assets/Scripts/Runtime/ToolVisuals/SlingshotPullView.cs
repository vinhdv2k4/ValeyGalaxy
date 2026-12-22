using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// FarmerRenderer.draw while the farmer pulls a slingshot: over the pull pose (farmer frames
/// 42-44) the slingshot, the drawing hand and the band, cut from the farmer's own base texture
/// and placed where the original draws them. Positions are pixels from Farmer.Position (y down,
/// 64 to a tile); the standing point (the farmer's collider centre) is Position + (32, 16), with
/// the sprite's bottom edge 16 pixels below it. Rotations are the aim's screen angle.
/// </summary>
internal sealed class SlingshotPullView : MonoBehaviour
{
    // farmer_base source rectangles.
    private static readonly RectInt UpSlingshot = new(173, 238, 9, 14);
    private static readonly RectInt SideSlingshot = new(156, 244, 9, 10);
    private static readonly RectInt SideHand = new(147, 237, 10, 4);
    private static readonly RectInt DownHand = new(148, 244, 4, 4);
    private static readonly RectInt DownSlingshot = new(167, 235, 7, 9);
    // Sorting inside the farmer's group: aiming up the slingshot is behind the farmer (-0.0005 in the
    // original), to the side just over the bare body (1E-08), under the clothes and the arms.
    private const int Behind = FarmerLayers.ToolBehind, Beside = FarmerLayers.SlingshotSide,
        Front = FarmerLayers.ToolFront, HandOrder = Front + 1, BandOrder = Front + 2;
    // Utility.drawLineWithScreenCoordinates: a one-pixel line at the 4x zoom.
    private const float BandThickness = 1.5f / 64f;

    private readonly Dictionary<(RectInt, bool), Sprite> cut = new();
    private PlayerAppearance appearance;
    private CharacterMotor motor;
    private Texture2D cutFrom;
    private SpriteRenderer slingshot, hand, bandA, bandB, reticle;
    private static Sprite pixel, reticleSprite;
    // Slingshot.draw: tâm ngắm là getSourceRectForStandardTileSheet(mouseCursors, 43) — ô mặc định
    // 64x64, vẽ tỉ lệ 1 với gốc (32, 32) (tức đúng giữa), cách điểm bắn 181 pixel theo hướng ngắm.
    private const int ReticleTile = 43, CursorTile = 64;
    private const float ReticleDistance = 181f / 64f;
    // Vẽ ở độ sâu 0.999999 của bản gốc: trên mọi thứ trong thế giới.
    private const int ReticleOrder = 32000;

    internal static SlingshotPullView For(GameObject farmer)
    {
        var view = farmer.GetComponent<SlingshotPullView>();
        return view != null ? view : farmer.AddComponent<SlingshotPullView>();
    }

    private void Awake()
    {
        appearance = GetComponent<PlayerAppearance>();
        motor = GetComponent<CharacterMotor>();
        Transform body = transform.Find("Body");
        SpriteRenderer bodyRenderer = body != null ? body.GetComponent<SpriteRenderer>() : null;
        Material material = bodyRenderer != null ? bodyRenderer.sharedMaterial : null;
        slingshot = Part("Slingshot", material);
        hand = Part("Slingshot Hand", material);
        bandA = Part("Slingshot Band", material);
        bandB = Part("Slingshot Band", material);
    }

    private SpriteRenderer Part(string name, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var renderer = go.AddComponent<SpriteRenderer>();
        if (material != null) renderer.sharedMaterial = material;
        renderer.enabled = false;
        return renderer;
    }

    /// <summary>False when the farmer's base texture is not ready (no farmer created yet).</summary>
    internal bool CanShow => appearance != null && appearance.RecoloredBody != null;

    /// <summary>
    /// Draws the pull for <paramref name="facing"/> (0 up, 1 right, 2 down, 3 left), aimed along
    /// <paramref name="aim"/>, the hand drawn back <paramref name="backArm"/> pixels (0-20).
    /// </summary>
    internal void Show(int facing, Vector2 aim, int backArm)
    {
        if (!CanShow) { Hide(); return; }
        if (cutFrom != appearance.RecoloredBody)
        {
            foreach (Sprite sprite in cut.Values) if (sprite != null) Destroy(sprite);
            cut.Clear();
            cutFrom = appearance.RecoloredBody;
        }
        // The aim's angle on screen (y down), from 0 to 2 pi.
        float r = Mathf.Atan2(-aim.y, aim.x);
        if (r < 0f) r += 2f * Mathf.PI;
        hand.enabled = bandA.enabled = facing != 0;
        bandB.enabled = facing == 2;
        switch (facing)
        {
            case 0:
                Place(slingshot, UpSlingshot, new Vector2(4f + r * 8f, -44f), new Vector2(4f, 11f), 0f, false, Behind);
                break;
            case 1:
            {
                Place(hand, SideHand, new Vector2(52 - backArm, -32f), new Vector2(8f, 3f), 0f, false, HandOrder);
                Place(slingshot, SideSlingshot, new Vector2(36f, -44f), new Vector2(0f, 3f), r, false, Beside);
                float turn = r + Mathf.PI / 2f;
                int x = (int)(Mathf.Cos(turn) * (12 - backArm) - Mathf.Sin(turn) * -68f);
                int y = (int)(Mathf.Sin(turn) * (12 - backArm) + Mathf.Cos(turn) * -68f);
                Band(bandA, new Vector2(52 - backArm, -36f), new Vector2(32 + x / 2, -44 + y / 2));
                break;
            }
            case 2:
                Place(hand, DownHand, new Vector2(4f, -32 - backArm / 2), Vector2.zero, 0f, false, HandOrder);
                Band(bandA, new Vector2(16f, -28 - backArm / 2), new Vector2((int)(44f - r * 10f), -24f));
                Band(bandB, new Vector2(16f, -28 - backArm / 2), new Vector2((int)(56f - r * 10f), -24f));
                Place(slingshot, DownSlingshot, new Vector2((int)(44f - r * 10f), -16f), new Vector2(3f, 5f), 0f, false, Front);
                break;
            default:
            {
                Place(hand, SideHand, new Vector2(40 + backArm, -32f), new Vector2(9f, 4f), 0f, true, HandOrder);
                Place(slingshot, SideSlingshot, new Vector2(24f, -40f), new Vector2(8f, 3f), r + Mathf.PI, true, Beside);
                float turn = r + 1.2566371f;
                int x = (int)(Mathf.Cos(turn) * (12 + backArm) - Mathf.Sin(turn) * -68f);
                int y = (int)(Mathf.Sin(turn) * (12 + backArm) + Mathf.Cos(turn) * -68f);
                Band(bandA, new Vector2(4 + backArm, -40f), new Vector2(26f + x * 0.4f, -40f + y * 0.4f));
                break;
            }
        }
        slingshot.enabled = true;
    }

    internal void Hide()
    {
        if (slingshot == null) return;
        slingshot.enabled = hand.enabled = bandA.enabled = bandB.enabled = false;
        if (reticle != null) reticle.enabled = false;
    }

    private void OnDisable() => Hide();

    private void OnDestroy()
    {
        if (reticle != null) Destroy(reticle.gameObject);
    }

    /// <summary>
    /// Tâm ngắm tại điểm cách <paramref name="shootOrigin"/> 181 pixel theo <paramref name="aim"/>.
    /// Gốc hình (32, 32) của ô 64x64 là tâm, nên tâm ngắm nằm đúng trên đường ngắm.
    /// </summary>
    internal void ShowReticle(Vector2 shootOrigin, Vector2 aim)
    {
        if (reticle == null)
        {
            // Tách khỏi nhóm sắp lớp của nhân vật để luôn nằm trên cùng.
            var go = new GameObject("Slingshot Reticle");
            reticle = go.AddComponent<SpriteRenderer>();
            reticle.sortingOrder = ReticleOrder;
        }
        if (reticleSprite == null && StardewUiAtlas.Cursors != null)
        {
            // Công thức của Game1.getSourceRectForStandardTileSheet (không chia theo cột):
            // x = i*w % rộng, y = i*w / rộng * h → (640, 192) trên Cursors 704 px.
            Texture2D cursors = StardewUiAtlas.Cursors;
            int linear = ReticleTile * CursorTile;
            reticleSprite = AtlasSprites.FromTop(cursors, linear % cursors.width, linear / cursors.width * CursorTile,
                CursorTile, CursorTile, new Vector2(0.5f, 0.5f), 64f);
        }
        reticle.sprite = reticleSprite;
        reticle.enabled = reticleSprite != null;
        reticle.transform.position = shootOrigin + aim.normalized * ReticleDistance;
    }

    /// <summary>Farmer.Position + <paramref name="pixels"/>, in the farmer's local space.</summary>
    private Vector3 Local(Vector2 pixels)
    {
        Vector3 standing = motor != null ? transform.InverseTransformPoint(motor.StandingPosition) : Vector3.zero;
        return standing + new Vector3((pixels.x - 32f) / 64f, -(pixels.y - 16f) / 64f, 0f);
    }

    /// <summary>
    /// SpriteBatch.Draw of a farmer_base piece: its <paramref name="origin"/> pixel at
    /// <paramref name="at"/>, turned by <paramref name="radians"/> (clockwise on screen). A flipped
    /// piece measures its origin on the mirrored image, so the pivot is mirrored too.
    /// </summary>
    private void Place(SpriteRenderer part, RectInt source, Vector2 at, Vector2 origin, float radians, bool flip, int order)
    {
        if (!cut.TryGetValue((source, flip), out Sprite sprite))
        {
            float pivotX = flip ? (source.width - origin.x) / source.width : origin.x / source.width;
            sprite = AtlasSprites.FromTop(cutFrom, source.x, source.y, source.width, source.height,
                new Vector2(pivotX, 1f - origin.y / source.height), 16f, false);
            cut[(source, flip)] = sprite;
        }
        part.sprite = sprite;
        part.flipX = flip;
        part.sortingOrder = order;
        part.enabled = sprite != null;
        part.transform.localPosition = Local(at);
        part.transform.localRotation = Quaternion.Euler(0f, 0f, -radians * Mathf.Rad2Deg);
    }

    /// <summary>Utility.drawLineWithScreenCoordinates: a white line from one point to another.</summary>
    private void Band(SpriteRenderer part, Vector2 from, Vector2 to)
    {
        if (pixel == null) pixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(0f, 0.5f), 1f);
        Vector3 start = Local(from), end = Local(to);
        Vector3 span = end - start;
        part.sprite = pixel;
        part.color = Color.white;
        part.sortingOrder = BandOrder;
        part.transform.localPosition = start;
        part.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(span.y, span.x) * Mathf.Rad2Deg);
        part.transform.localScale = new Vector3(span.magnitude, BandThickness, 1f);
    }
}
