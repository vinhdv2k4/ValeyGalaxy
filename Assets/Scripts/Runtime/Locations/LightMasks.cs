using UnityEngine;

/// <summary>
/// LightSource's textures as sprite-light cookies, one pixel per world pixel (64 per tile). Only a texture's alpha
/// counts: over the ambient lightmap value L a black light leaves L * (1 - alpha), and L is squared as it comes off the
/// screen. The cookie is white, with <see cref="Weight"/> of that alpha as its blend weight.
/// </summary>
internal static class LightMasks
{
    private static readonly Sprite[] Masks = new Sprite[9];

    /// <summary>The mask for textureIndex (4, the sconce, for unknown types).</summary>
    internal static Sprite For(int type)
    {
        if (type is < 0 or > 8 || type is 0 or 3) type = 4;
        if (Masks[type] != null) return Masks[type];
        Texture2D source = Source(type);
        if (source == null) return null;

        // The imported textures are not readable; copy them through a render texture.
        var target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32,
            RenderTextureReadWrite.Linear);
        var previous = RenderTexture.active;
        Graphics.Blit(source, target);
        RenderTexture.active = target;
        var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, true);
        copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);

        var weights = new byte[256];
        for (int i = 0; i < weights.Length; i++) weights[i] = (byte)Mathf.RoundToInt(Weight(i / 255f) * 255f);
        Color32[] pixels = copy.GetPixels32();
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color32(255, 255, 255, weights[pixels[i].a]);
        }
        copy.SetPixels32(pixels);
        copy.filterMode = FilterMode.Bilinear;
        copy.wrapMode = TextureWrapMode.Clamp;
        copy.Apply(false, true);
        Masks[type] = Sprite.Create(copy, new Rect(0, 0, copy.width, copy.height), new Vector2(0.5f, 0.5f), 64f);
        Masks[type].name = "LightMask_" + type;
        return Masks[type];
    }

    /// <summary>
    /// How far a mask of this alpha brings the picture from the ambient to the light, for a middling darkness
    /// (0.35 taken off): (1 - alpha)^2 of it is still taken off.
    /// </summary>
    internal static float Weight(float alpha)
    {
        const float darkness = 0.35f, brightest = 0.9f;
        float unlit = Mathf.GammaToLinearSpace(WorldLightSource.Kept(darkness, brightest));
        float lit = Mathf.GammaToLinearSpace(WorldLightSource.Kept(darkness * (1f - alpha) * (1f - alpha), brightest));
        return Mathf.Clamp01((lit - unlit) / (1f - unlit));
    }

    private static Texture2D Source(int type)
    {
        var textures = Resources.Load<NpcCatalog>("NpcCatalog")?.lightTextures;
        if (textures != null && type < textures.Length && textures[type] != null) return textures[type];
#if UNITY_EDITOR
        string name = type switch
        {
            1 => "lantern", 2 => "windowLight", 5 => "greenLight", 6 => "indoorWindowLight",
            7 => "projectorLight", 8 => "fishTankLight", _ => "sconceLight"
        };
        return UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Content/LooseSprites/Lighting/" + name + ".png");
#else
        return null;
#endif
    }
}
