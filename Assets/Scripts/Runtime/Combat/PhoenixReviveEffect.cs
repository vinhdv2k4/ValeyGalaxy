using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Farmer.takeDamage when the Phoenix Ring brings the farmer back: "yoba", a yellow glow (startGlowing
/// (255,255,0), rate 0.25) for 500 ms, thirteen sparks of LooseSprites/Cursors2 (114, 46, 2 x 2, five
/// frames at 200 ms) rising from above the head 50 ms apart, and the halo (157, 280, 28 x 19) fading in
/// and out behind the farmer. All follow the farmer (positionFollowsAttachedCharacter). No message.
/// </summary>
internal sealed class PhoenixReviveEffect : MonoBehaviour
{
    private sealed class Piece
    {
        public SpriteRenderer Renderer;
        public Sprite[] Frames;
        public Vector2 Offset, Motion, Acceleration;  // pixels from Farmer.Position, y down
        public float Alpha, AlphaFade, AlphaFadeFade, FrameMs, Delay, Age;
        public bool Done;
    }

    private const float Tick = 1f / 60f;
    private static readonly string[] GlowParts = { "Body", "Arms", "Pants", "Shirt", "Hair" };
    private readonly List<Piece> pieces = new();
    private readonly List<(SpriteRenderer Part, Color Original)> glowParts = new();
    private CharacterMotor motor;
    private float clock, glowUntil, glow, glowRate = 0.25f;

    internal static void Play(Transform farmer)
    {
        if (farmer == null) return;
        GameAudio.Play("yoba");
        var effect = new GameObject("Phoenix Revive").AddComponent<PhoenixReviveEffect>();
        effect.Begin(farmer);
    }

    private void Begin(Transform farmer)
    {
        motor = farmer.GetComponent<CharacterMotor>();
        foreach (string part in GlowParts)
            if (farmer.Find(part)?.GetComponent<SpriteRenderer>() is SpriteRenderer renderer) glowParts.Add((renderer, renderer.color));
        glowUntil = Time.time + 0.5f;
        Texture2D sheet = FarmRanchAssets.Instance != null ? FarmRanchAssets.Instance.cursors2 : null;
        if (sheet != null)
        {
            var spark = new Sprite[5];
            for (int i = 0; i < 5; i++)
                spark[i] = AtlasSprites.FromTop(sheet, 114 + i * 2, 46, 2, 2, new Vector2(0.5f, 0.5f));
            for (int i = 0; i < 13; i++)
            {
                float x = Random.Range(-32, 33);
                pieces.Add(Make(spark, new Vector2(x + 32f, -96f), new Vector2(x / 32f, -3f), new Vector2(0f, 0.1f),
                    1f, 0.001f, 0f, 200f, i * 0.05f, 1));
            }
            var halo = new[] { AtlasSprites.FromTop(sheet, 157, 280, 28, 19, new Vector2(0f, 1f)) };
            pieces.Add(Make(halo, new Vector2(-20f, -16f), Vector2.zero, Vector2.zero, 0.1f, -0.01f, -0.00025f, 2000f, 0f, -1));
        }
        Place();
    }

    private Piece Make(Sprite[] frames, Vector2 offset, Vector2 motion, Vector2 acceleration, float alpha, float alphaFade,
        float alphaFadeFade, float frameMs, float delay, int sortOffset)
    {
        var go = new GameObject("Piece");
        go.transform.SetParent(transform, false);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = frames[0];
        renderer.enabled = false;
        renderer.sortingOrder = sortOffset;
        return new Piece { Renderer = renderer, Frames = frames, Offset = offset, Motion = motion, Acceleration = acceleration,
            Alpha = alpha, AlphaFade = alphaFade, AlphaFadeFade = alphaFadeFade, FrameMs = frameMs, Delay = delay };
    }

    private void Update()
    {
        if (motor == null) { Finish(); return; }
        clock += Time.deltaTime;
        while (clock >= Tick)
        {
            clock -= Tick;
            Step();
        }
        Place();
        UpdateGlow();
        if (Time.time >= glowUntil && pieces.TrueForAll(piece => piece.Done)) Finish();
    }

    /// <summary>One tick of TemporaryAnimatedSprite.update: motion, acceleration, alpha fade, frames.</summary>
    private void Step()
    {
        foreach (Piece piece in pieces)
        {
            if (piece.Done) continue;
            if (piece.Delay > 0f) { piece.Delay -= Tick; continue; }
            piece.Age += Tick * 1000f;
            piece.Offset += piece.Motion;
            piece.Motion += piece.Acceleration;
            piece.Alpha -= piece.AlphaFade;
            piece.AlphaFade -= piece.AlphaFadeFade;
            int frame = (int)(piece.Age / piece.FrameMs);
            if (frame >= piece.Frames.Length || piece.Alpha <= 0f)
            {
                piece.Done = true;
                piece.Renderer.enabled = false;
                continue;
            }
            piece.Renderer.enabled = true;
            piece.Renderer.sprite = piece.Frames[frame];
            piece.Renderer.color = new Color(1f, 1f, 1f, Mathf.Clamp01(piece.Alpha));
        }
    }

    /// <summary>Farmer.Position is 32 px left of and 112 px above the standing point (the feet box's centre).</summary>
    private void Place()
    {
        if (motor == null) return;
        Vector2 standing = motor.StandingPosition;
        transform.position = new Vector3(standing.x - 0.5f, standing.y + 112f / 64f, 0f);
        int order = WorldSortOrder.GetOrder(standing.y);
        foreach (Piece piece in pieces)
        {
            piece.Renderer.transform.localPosition = new Vector3(piece.Offset.x / 64f, -piece.Offset.y / 64f, 0f);
            // The halo is drawn behind the farmer (layer 1e-6), the sparks in front.
            piece.Renderer.sortingOrder = order + (piece.Frames.Length == 1 ? -5 : 5);
        }
    }

    /// <summary>Character.startGlowing: each part's colour swings toward yellow and back at 0.25 a tick.</summary>
    private void UpdateGlow()
    {
        bool glowing = Time.time < glowUntil;
        if (glowing)
        {
            glow += glowRate * Time.deltaTime * 60f;
            if (glow >= 1f) { glow = 1f; glowRate = -Mathf.Abs(glowRate); }
            if (glow <= 0f) { glow = 0f; glowRate = Mathf.Abs(glowRate); }
        }
        foreach (var (part, original) in glowParts)
            if (part != null) part.color = glowing ? Color.Lerp(original, Color.yellow, glow) : original;
    }

    private void Finish()
    {
        foreach (var (part, original) in glowParts)
            if (part != null) part.color = original;
        Destroy(gameObject);
    }
}
