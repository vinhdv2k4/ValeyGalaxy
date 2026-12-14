using UnityEngine;

/// <summary>
/// A TemporaryAnimatedSprite of the eating sequence: a crumb of the food or a drop of the drink,
/// moved once per tick by its motion (pixels, y down), then the acceleration, fading by alphaFade.
/// </summary>
internal sealed class FarmerEatingBit : MonoBehaviour
{
    private const float TicksPerSecond = 60f;
    private static Sprite pixel;

    private Vector3 start;
    private Vector2 motion;
    private float acceleration;
    private float alphaFade;
    private float lifetime;
    private float bornAt;
    private SpriteRenderer spriteRenderer;
    private Color color;

    /// <summary>One white pixel drawn at scale 5 (5 of the 64 pixels in a tile), for drink drops.</summary>
    internal static Sprite Pixel()
    {
        if (pixel == null)
            pixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 64f / 5f);
        return pixel;
    }

    internal static void Spawn(Sprite sprite, Color color, Vector3 position, Vector2 motionPixels,
        float acceleration, float alphaFade, float lifetime, int sortingLayerId, int sortingOrder)
    {
        if (sprite == null) return;
        var go = new GameObject("EatingBit");
        go.transform.position = position;
        var bit = go.AddComponent<FarmerEatingBit>();
        bit.spriteRenderer = go.AddComponent<SpriteRenderer>();
        bit.spriteRenderer.sprite = sprite;
        bit.spriteRenderer.color = color;
        bit.spriteRenderer.sortingLayerID = sortingLayerId;
        bit.spriteRenderer.sortingOrder = sortingOrder;
        bit.start = position;
        bit.motion = motionPixels;
        bit.acceleration = acceleration;
        bit.alphaFade = alphaFade;
        bit.lifetime = lifetime;
        bit.color = color;
        bit.bornAt = Time.time;
    }

    private void Update()
    {
        float age = Time.time - bornAt;
        float n = age * TicksPerSecond;
        float alpha = color.a - alphaFade * n;
        if (age >= lifetime || alpha <= 0f)
        {
            Destroy(gameObject);
            return;
        }
        // Position += motion, then motion.Y += acceleration, every tick.
        float down = motion.y * n + acceleration * n * (n - 1f) * 0.5f;
        transform.position = start + new Vector3(motion.x * n, -down, 0f) / 64f;
        spriteRenderer.color = new Color(color.r, color.g, color.b, alpha);
    }
}
