using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ColoredObject for Roe (812) and Aged Roe (447): the plain sprite with the next sheet cell (813, 448)
/// drawn over it in the fish's colour (FishPond.GetFishProduce; Object.performObjectDropInAction keeps the
/// colour for Aged Roe). The icons are baked once per item and colour, for the bag, shops, tooltips and the
/// ground alike.
/// </summary>
internal static class FishPondRoeIcons
{
    private static readonly Dictionary<string, Sprite> Baked = new();
    private static readonly Dictionary<int, Color32[]> Cells = new();

    /// <summary>The fish's roe colour: TailoringMenu.GetDyeColor, Orange without one, dark for Sturgeon (698).</summary>
    internal static Color RoeColor(string fish) =>
        FishPondView.IndexOf(fish) == 698 ? new Color(61f / 255f, 55f / 255f, 42f / 255f) : new Color(1f, 165f / 255f, 0f);

    /// <summary>The tinted icon for "object_812#fish_N" / "object_447#fish_N", or null for anything else.</summary>
    internal static Sprite For(string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return null;
        string id = ItemQuality.BaseId(itemId);
        int hash = id.IndexOf('#');
        if (hash <= 0) return null;
        int index = FishPondView.IndexOf(id.Substring(0, hash));
        if (index is not (812 or 447)) return null;
        string fish = id.Substring(hash + 1);
        Color tint = RoeColor(fish);
        string key = index + "/" + ColorUtility.ToHtmlStringRGB(tint);
        if (Baked.TryGetValue(key, out Sprite sprite) && sprite != null) return sprite;
        Color32[] plain = Cell(index), coloured = Cell(index + 1);
        if (plain == null || coloured == null) return null;
        var pixels = new Color32[plain.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            Color under = plain[i], over = coloured[i];
            Color tinted = new(over.r * tint.r, over.g * tint.g, over.b * tint.b, over.a);
            Color mixed = Color.Lerp(under, tinted, over.a);
            mixed.a = Mathf.Max(under.a, over.a);
            pixels[i] = mixed;
        }
        var texture = new Texture2D(16, 16, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Roe " + key };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
        sprite.name = texture.name;
        Baked[key] = sprite;
        return sprite;
    }

    /// <summary>One 16x16 cell of Maps/springobjects read back through a render texture (the atlas is not readable).</summary>
    private static Color32[] Cell(int index)
    {
        if (Cells.TryGetValue(index, out Color32[] cached)) return cached;
        Texture2D atlas = FishPondView.Objects;
        if (atlas == null) return null;
        int columns = atlas.width / 16;
        int x = index % columns * 16, y = atlas.height - (index / columns + 1) * 16;
        if (y < 0) return null;
        RenderTexture target = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        target.filterMode = FilterMode.Point;
        RenderTexture previous = RenderTexture.active;
        Graphics.Blit(atlas, target, new Vector2(16f / atlas.width, 16f / atlas.height),
            new Vector2((float)x / atlas.width, (float)y / atlas.height));
        RenderTexture.active = target;
        var read = new Texture2D(16, 16, TextureFormat.RGBA32, false);
        read.ReadPixels(new Rect(0, 0, 16, 16), 0, 0, false);
        read.Apply(false);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);
        Color32[] pixels = read.GetPixels32();
        Object.Destroy(read);
        Cells[index] = pixels;
        return pixels;
    }
}
