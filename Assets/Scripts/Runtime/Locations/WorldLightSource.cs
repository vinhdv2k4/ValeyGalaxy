using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// One LightSource: a mask (textureIndex), its scale (radius), a colour that is taken AWAY from the picture
/// inside the mask (black gives the art back untouched), and whether it is a window that goes out at night
/// and in the rain. <see cref="WorldLightingController"/> recolours every live source once a frame.
///
/// The original paints ambient and lights into a lightmap (NonPremultiplied: colour x alpha) and then takes
/// lightmap^2 off the screen (lightingBlend: ReverseSubtract with a SourceColor factor). URP's 2D lights can
/// only multiply, so <see cref="Kept"/> turns "s is taken off" into the factor that leaves the picture closest
/// to that over the whole range of art colours.
/// </summary>
internal sealed class WorldLightSource : MonoBehaviour
{
    private const int DefaultLayer = 0;
    private static readonly int[] SortingLayers = { DefaultLayer };
    private static readonly List<WorldLightSource> Live = new();

    private Light2D view;
    private Color taken = new(0f, 0f, 0f, 1f);
    private Color shown;
    private int type;
    private float radius = 1f;

    /// <summary>LightContext.WindowLight: out while it rains and once it is truly dark.</summary>
    internal bool Window;
    /// <summary>LightContext.MapLight: the map's own Light property (the Secret Woods fade these).</summary>
    internal bool FromMap;

    /// <summary>LightSource.color: subtracted colour, already multiplied by its alpha like an XNA Color * a.</summary>
    internal Color Taken { get => taken; set => taken = value; }

    internal float Radius
    {
        get => radius;
        set
        {
            radius = value;
            ApplyScale();
        }
    }

    /// <param name="taken">LightSource.color. Color.Black when the original leaves it out.</param>
    internal static WorldLightSource Create(Transform parent, string label, int type, float radius, Color taken, Vector3 localPosition)
    {
        var host = new GameObject(label);
        host.transform.SetParent(parent, false);
        host.transform.localPosition = localPosition;
        host.SetActive(false);
        var source = host.AddComponent<WorldLightSource>();
        source.taken = taken;
        source.radius = radius;
        source.type = type;
        source.view = host.AddComponent<Light2D>();
        source.view.enabled = false;
        source.view.blendStyleIndex = 0;
        source.view.targetSortingLayers = SortingLayers;
        source.view.overlapOperation = Light2D.OverlapOperation.AlphaBlend;
        source.view.falloffIntensity = 0f;
        source.view.intensity = 1f;
        source.SetMask(type);
        source.ApplyScale();
        host.SetActive(true);
        return source;
    }

    /// <summary>Reuses a source for another mask and place (the pooled map lights).</summary>
    internal void Configure(int newType, float newRadius, Color newTaken, Vector3 position, bool window, bool fromMap)
    {
        if (newType != type) SetMask(newType);
        type = newType;
        taken = newTaken;
        Window = window;
        FromMap = fromMap;
        transform.position = position;
        Radius = newRadius;
        if (!gameObject.activeSelf) gameObject.SetActive(true);
    }

    // Light2D keeps the cookie handle it had when it was enabled: change it only while it is off.
    private void SetMask(int newType)
    {
        view.enabled = false;
        Sprite mask = LightMasks.For(newType);
        view.lightCookieSprite = mask;
        if (mask != null)
        {
            view.lightType = Light2D.LightType.Sprite;
            return;
        }
        // No mask asset: a round light of the same size.
        view.lightType = Light2D.LightType.Point;
        view.pointLightInnerRadius = 0f;
        view.pointLightOuterRadius = MapLightingData.LightRadius(newType);
    }

    private void ApplyScale()
    {
        Vector3 parent = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        transform.localScale = new Vector3(radius / Safe(parent.x), radius / Safe(parent.y), 1f);

        static float Safe(float value) => Mathf.Abs(value) < 0.0001f ? 1f : Mathf.Abs(value);
    }

    private void OnEnable() => Live.Add(this);

    private void OnDisable()
    {
        Live.Remove(this);
        if (view != null) view.enabled = false;
    }

    /// <summary>
    /// Draws every live source over this frame's ambient.
    /// </summary>
    /// <param name="lighting">Game1.drawLighting.</param>
    /// <param name="windowsOut">Raining or dark: WindowLight sources are skipped.</param>
    /// <param name="scale">0.33 under the Darkness debuff, else 1: LightSource.color * num.</param>
    /// <param name="rain">What the rain's orange still takes off under a light.</param>
    internal static void Refresh(bool lighting, bool windowsOut, float scale, Color ambient, Color rain, float brightest, float mapLightAlpha)
    {
        for (int i = Live.Count - 1; i >= 0; i--)
        {
            WorldLightSource source = Live[i];
            if (source == null)
            {
                Live.RemoveAt(i);
                continue;
            }
            float alpha = source.taken.a * scale * (source.FromMap ? mapLightAlpha : 1f);
            bool on = lighting && alpha > 0.002f && !(source.Window && windowsOut);
            if (on)
            {
                Color colour = source.taken * scale;
                var lit = new Color(
                    Blend(ambient.r, Kept(colour.r * colour.r + rain.r, brightest), alpha),
                    Blend(ambient.g, Kept(colour.g * colour.g + rain.g, brightest), alpha),
                    Blend(ambient.b, Kept(colour.b * colour.b + rain.b, brightest), alpha), 1f);
                if (lit != source.shown || !source.view.enabled)
                {
                    source.shown = lit;
                    source.view.color = lit;
                }
            }
            if (source.view.enabled != on) source.view.enabled = on;
        }
    }

    /// <summary>What a mask of this alpha leaves, in the art's own (gamma) values.</summary>
    private static float Blend(float ambient, float lit, float alpha) => alpha >= 1f ? lit
        : Mathf.LinearToGammaSpace(Mathf.Lerp(Mathf.GammaToLinearSpace(ambient), Mathf.GammaToLinearSpace(lit), LightMasks.Weight(alpha)));

    /// <summary>
    /// max(0, c - taken) as a factor of c: the least-squares fit over art colours from 0 to
    /// <paramref name="brightest"/>, 1 - 1.5 s + 0.5 s^3 with s = taken / brightest.
    /// </summary>
    internal static float Kept(float taken, float brightest)
    {
        float s = Mathf.Clamp01(taken / brightest);
        return 1f - 1.5f * s + 0.5f * s * s * s;
    }
}
