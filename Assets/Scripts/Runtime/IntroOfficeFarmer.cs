using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// GrandpaStory, scene 5: the farmer at the Joja desk, with closed eyes, two shudders, a sad emote and at last the
/// head on the desk. FarmerLayers draws into a hidden object and its parts are shown as pictures of the canvas.
/// </summary>
internal sealed class IntroOfficeFarmer
{
    // Farmer.Position is (3612, 572) of the picture at four pixels each; the frame begins 96 px above it.
    private static readonly Vector2 Corner = new(903f, 119f);
    internal const float PixelsWide = 1200f;
    private const int Sad = 28;
    /// <summary>How long the farmer sits there once the picture has stopped.</summary>
    internal const float Seconds = 10f;

    private readonly FarmerLook look;
    private readonly GameObject host = new("Intro farmer");
    private readonly FarmerLayers layers;
    private readonly List<(SpriteRenderer Part, Image Picture)> parts = new();
    private readonly Image emote;
    private readonly Texture2D emotes;
    private readonly float scale;
    private float nextShake;
    private Vector2 jitter;

    internal IntroOfficeFarmer(CreatedFarmer farmer, RectTransform office, float scale)
    {
        this.scale = scale;
        look = FarmerLook.Of(farmer);
        host.SetActive(false);
        layers = new FarmerLayers(host.transform);
        Texture2D shadow = Resources.Load<NpcCatalog>("NpcCatalog")?.shadowTexture;
        if (shadow != null)
        {
            Image under = Picture(office);
            Show(under, AtlasSprites.FromTop(shadow, new RectInt(0, 0, shadow.width, shadow.height), new Vector2(0.5f, 0.5f)), new Vector2(8f, 30f), Color.white);
        }
        foreach (SpriteRenderer part in layers.Parts) parts.Add((part, Picture(office)));
        emote = Picture(office);
        emotes = Resources.Load<MilestoneSprites>("Cutscenes/MilestoneSprites")?.emotes;
        Draw(-1f);
    }

    /// <summary><paramref name="time"/>: seconds since the picture stopped, below zero while it still moves.</summary>
    internal void Draw(float time)
    {
        bool shakes = time is >= 3f and < 3.5f or >= 4f and < 4.5f;
        if (!shakes) jitter = Vector2.zero;
        else if (Time.unscaledTime >= nextShake)
        {
            nextShake = Time.unscaledTime + 1f / 60f;
            jitter = new Vector2(Random.Range(-100, 200), Random.Range(-100, 200)) / 100f;
        }
        bool asleep = time >= 8f;
        layers.Draw(look, FarmerSpriteCatalog.Load(), new FarmerLayers.Pose
        {
            Frame = new FarmerFrame(asleep ? 33 : 6),
            Facing = 1,
            Offset = new Vector2(jitter.x, -jitter.y) / 64f,
            Eyes = asleep ? 0 : time is >= 2f and < 3f or >= 7f ? 4 : 1,
            Hat = -1
        });
        // The parts' own order, from the back to the front, between the shadow and the emote.
        parts.Sort((a, b) => a.Part.sortingOrder.CompareTo(b.Part.sortingOrder));
        foreach (var (part, picture) in parts)
        {
            picture.enabled = part.enabled;
            if (!part.enabled) continue;
            Vector3 at = part.transform.localPosition;
            Show(picture, part.sprite, new Vector2((at.x + 0.5f) * 16f, (1f - at.y) * 16f), part.color);
            picture.rectTransform.localScale = new Vector3(part.flipX ? -1f : 1f, 1f, 1f);
            picture.transform.SetSiblingIndex(emote.transform.GetSiblingIndex() - 1);
        }
        int frame = emotes == null || time < 4.5f ? -1 : NpcEmote.FrameAt(Sad, time - 4.5f);
        emote.enabled = frame >= 0;
        // Farmer.draw: 160 px above Position.
        if (frame >= 0) Show(emote, ItemData.CreateAtlasSprite(emotes, frame), new Vector2(8f, -8f), Color.white);
    }

    private static Image Picture(RectTransform office)
    {
        var picture = new GameObject("Farmer", typeof(RectTransform)).AddComponent<Image>();
        picture.raycastTarget = false;
        RectTransform rect = picture.rectTransform;
        rect.SetParent(office, false);
        rect.anchorMin = rect.anchorMax = Vector2.up;
        rect.pivot = new Vector2(0.5f, 0.5f);
        return picture;
    }

    /// <param name="middle">In source pixels from the frame's corner, y down.</param>
    private void Show(Image picture, Sprite sprite, Vector2 middle, Color tint)
    {
        picture.sprite = sprite;
        picture.color = tint;
        picture.rectTransform.sizeDelta = sprite.rect.size * scale;
        Vector2 at = (Corner + middle) * scale;
        picture.rectTransform.anchoredPosition = new Vector2(at.x, -at.y);
    }

    internal void Dispose()
    {
        layers.Forget();
        look.DestroyBody();
        if (host != null) Object.Destroy(host);
    }
}
