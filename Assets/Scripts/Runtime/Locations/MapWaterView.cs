using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

/// <summary>GameLocation.drawWaterTile using the tBIN Back layer's Water flags.</summary>
public sealed class MapWaterView : MonoBehaviour
{
    private readonly List<(Vector3 origin, bool odd, bool topEdge, bool bottomEdge)> cells = new();
    private Mesh mesh;
    private Material material;
    private Vector3 cellSize;
    private Vector3[] vertices;
    private Vector2[] uv;
    private Texture2D atlas;
    private bool farm;
    private float animationTime, waterPosition;
    private bool flip;
    private int lastFrame = -1, lastOffset = -1;
    private int tintDay = -1;
    private string map;

    private static readonly int WaterColor = Shader.PropertyToID("_Water");

    // GameLocation.resetSharedState: waterColor 120/200/255 in spring, 60/240/255 in summer,
    // 255/130/200 in fall and 130/80/255 in winter (all at half strength).
    private static readonly Color[] SeasonWater =
    {
        new(120 / 255f, 200 / 255f, 1f), new(60 / 255f, 240 / 255f, 1f),
        new(1f, 130 / 255f, 200 / 255f), new(130 / 255f, 80 / 255f, 1f)
    };

    internal void Initialize(Tilemap tilemap, MapWaterMask mask, bool onFarm, MapDoorCatalog catalog)
    {
        atlas = catalog != null && catalog.waterRippleAtlas != null ? catalog.waterRippleAtlas : StardewUiAtlas.Cursors;
        Shader shader = catalog != null && catalog.waterRippleShader != null
            ? catalog.waterRippleShader : Resources.Load<Shader>("MapWaterOverlay");
        if (atlas == null || shader == null || !shader.isSupported)
        {
            Debug.LogWarning($"Cannot render water ripples on {mask.map}: missing atlas or unsupported shader.", this);
            return;
        }
        cellSize = tilemap.layoutGrid.cellSize;
        farm = onFarm;
        map = mask.map;
        for (int y = 0; y < mask.height; y++)
        for (int x = 0; x < mask.width; x++)
        {
            var cell = new Vector3Int(x, -y, 0);
            if (!mask.IsVisible(x, y) || !tilemap.HasTile(cell)) continue;
            cells.Add((tilemap.CellToLocal(cell), ((x + y) & 1) != 0,
                !mask.Contains(x, y - 1), !mask.Contains(x, y + 1)));
        }
        if (cells.Count == 0) return;

        var view = new GameObject("Water ripples", typeof(MeshFilter), typeof(MeshRenderer));
        view.layer = tilemap.gameObject.layer;
        view.transform.SetParent(tilemap.transform, false);
        mesh = new Mesh { name = "Water atlas strips", indexFormat = IndexFormat.UInt32 };
        mesh.MarkDynamic();
        vertices = new Vector3[cells.Count * 8];
        uv = new Vector2[vertices.Length];
        var indices = new int[cells.Count * 12];
        for (int quad = 0; quad < cells.Count * 2; quad++)
        {
            int v = quad * 4;
            int i = quad * 6;
            indices[i] = v;
            indices[i + 1] = v + 1;
            indices[i + 2] = v + 2;
            indices[i + 3] = v;
            indices[i + 4] = v + 2;
            indices[i + 5] = v + 3;
        }
        material = new Material(shader) { mainTexture = atlas };
        view.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = view.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var backRenderer = tilemap.GetComponent<TilemapRenderer>();
        renderer.sortingLayerID = backRenderer.sortingLayerID;
        renderer.sortingOrder = backRenderer.sortingOrder + 1;
        UpdateMesh(0, 0);
        mesh.triangles = indices;
        mesh.RecalculateBounds();
    }

    private void Update()
    {
        if (mesh == null || Time.timeScale <= 0f) return;
        int today = (FarmDayClock.Instance != null ? FarmDayClock.Instance.Day : 0) * 4 + SeasonalTextures.CurrentSeason;
        if (today != tintDay && material != null)
        {
            tintDay = today;
            // A vector: the shader wants the numbers as they are.
            material.SetVector(WaterColor, ColorOf(map, SeasonalTextures.CurrentSeason));
        }
        float elapsed = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
        animationTime = (animationTime + elapsed) % 2f;
        waterPosition += elapsed * (farm ? 6f : (Mathf.Sin(animationTime % 1f) + 1f) * 9f);
        if (waterPosition >= 64f)
        {
            waterPosition -= 64f;
            flip = !flip;
        }
        UpdateMesh((int)(animationTime * 5f) % 10, (int)waterPosition);
    }

    /// <summary>GameLocation.waterColor: the colour, and in w how strongly it lies over the bed.</summary>
    private static Vector4 ColorOf(string map, int season)
    {
        if (map == "Sewer") return new Vector4(50f / 255f, 205f / 255f, 50f / 255f, 0.75f); // LimeGreen
        if (int.TryParse(map, out _) && MineManager.IsInMine) // MineShaft.loadLevel
            return MineManager.CurrentFloor is >= 80 and <= 120 ? new Vector4(1f, 0f, 0f, 0.8f)
                : new Vector4(50f / 255f, 100f / 255f, 200f / 255f, 0.5f);
        // Beach.resetSharedState: green in the days after the Luau.
        if (map == "Beach" && season == 1 && FarmDayClock.Instance != null && FarmDayClock.Instance.Date.DayOfSeason is >= 12 and <= 14)
            return new Vector4(0f, 1f, 0f, 0.4f);
        Color tint = SeasonWater[season];
        return new Vector4(tint.r, tint.g, tint.b, 0.5f);
    }

    private void UpdateMesh(int frame, int offset)
    {
        if (frame == lastFrame && offset == lastOffset) return;
        lastFrame = frame;
        lastOffset = offset;
        float pixelHeight = cellSize.y / 64f;
        for (int i = 0; i < cells.Count; i++)
        {
            var (origin, odd, topEdge, bottomEdge) = cells[i];
            bool secondStrip = odd != flip;
            int stripY = secondStrip ? 2192 : 2064;
            int nextStripY = secondStrip ? 2064 : 2192;
            int crop = topEdge ? offset : 0;
            SetQuad(i * 8, origin + Vector3.up * (offset * pixelHeight), cellSize.x,
                (64 - crop) * pixelHeight, new Rect(frame * 64, stripY + crop, 64, 64 - crop));

            int patchHeight = bottomEdge ? Mathf.Max(0, offset - 1) : 0;
            SetQuad(i * 8 + 4, origin + Vector3.up * pixelHeight, cellSize.x,
                patchHeight * pixelHeight, new Rect(frame * 64, nextStripY, 64, patchHeight));
        }
        mesh.vertices = vertices;
        mesh.uv = uv;
    }

    private void SetQuad(int i, Vector3 bottomLeft, float width, float height, Rect source)
    {
        Rect rect = StardewUiAtlas.ToUv(source, atlas.width, atlas.height);
        vertices[i] = bottomLeft;
        vertices[i + 1] = bottomLeft + Vector3.up * height;
        vertices[i + 2] = bottomLeft + new Vector3(width, height);
        vertices[i + 3] = bottomLeft + Vector3.right * width;
        uv[i] = new Vector2(rect.xMin, rect.yMin);
        uv[i + 1] = new Vector2(rect.xMin, rect.yMax);
        uv[i + 2] = new Vector2(rect.xMax, rect.yMax);
        uv[i + 3] = new Vector2(rect.xMax, rect.yMin);
    }

    private void OnDestroy()
    {
        Destroy(mesh);
        Destroy(material);
    }
}
