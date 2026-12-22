using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>SpriteBatch.Draw for one texture of the intro: a list of rectangles, y down, drawn as one mesh of the canvas.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class IntroSheet : MaskableGraphic
{
    private struct Quad
    {
        public Rect At, Source;
        public Color32 Tint;
        public float Turn;
    }

    private readonly List<Quad> quads = new();
    private Texture2D sheet;
    private float unit = 1f;

    public override Texture mainTexture => sheet != null ? sheet : s_WhiteTexture;

    /// <param name="sheet">Null for plain colours.</param>
    /// <param name="unit">Canvas pixels for each pixel of the scene.</param>
    internal static IntroSheet Create(RectTransform parent, Texture2D sheet, float unit)
    {
        var layer = new GameObject(sheet == null ? "Colours" : sheet.name, typeof(RectTransform)).AddComponent<IntroSheet>();
        layer.sheet = sheet;
        layer.unit = unit;
        layer.raycastTarget = false;
        RectTransform rect = layer.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.sizeDelta = Vector2.zero;
        return layer;
    }

    internal void Begin() => quads.Clear();

    internal void Draw(float x, float y, RectInt source, float scale, float alpha = 1f) =>
        Draw(new Rect(x, y, source.width * scale, source.height * scale), source, new Color(1f, 1f, 1f, alpha));

    internal void Draw(Rect at, RectInt source, Color tint, float turn = 0f)
    {
        if (tint.a <= 0f) return;
        quads.Add(new Quad { At = at, Source = new Rect(source.x, source.y, source.width, source.height), Tint = tint, Turn = turn });
    }

    internal void End() => SetVerticesDirty();

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        float width = sheet != null ? sheet.width : 1f, height = sheet != null ? sheet.height : 1f;
        foreach (Quad quad in quads)
        {
            int first = mesh.currentVertCount;
            Vector2 middle = quad.At.center, half = quad.At.size * 0.5f;
            float cos = Mathf.Cos(quad.Turn), sin = Mathf.Sin(quad.Turn);
            for (int corner = 0; corner < 4; corner++)
            {
                bool right = corner is 1 or 2, low = corner >= 2;
                var arm = new Vector2(right ? half.x : -half.x, low ? half.y : -half.y);
                var at = new Vector2(middle.x + arm.x * cos - arm.y * sin, middle.y + arm.x * sin + arm.y * cos) * unit;
                mesh.AddVert(new Vector3(at.x, -at.y), quad.Tint, new Vector2(
                    (right ? quad.Source.xMax : quad.Source.xMin) / width, 1f - (low ? quad.Source.yMax : quad.Source.yMin) / height));
            }
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
