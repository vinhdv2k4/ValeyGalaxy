using UnityEngine;

/// <summary>
/// Object.initializeLightSource for what stands on the ground, and Torch: the small torch's flame, glow and ashes, and
/// the Campfire and braziers (143-151), which start unlit and are lit and put out with the action button.
/// </summary>
internal sealed partial class PlacedObjectsView
{
    private const int TorchIndex = 93, CampfireIndex = 146, CookoutFire = 278;
    private static readonly Color FireTaken = new Color32(0, 80, 160, 255), LampTaken = new Color32(0, 40, 80, 255),
        FurnaceTaken = new Color32(0, 139, 139, 255), CapsuleTaken = new Color(1f, 105f / 255f, 180f / 255f, 1f) * 0.75f;
    private static readonly Color PaleGoldenrod = new Color32(238, 232, 170, 255);

    private sealed class TorchParts
    {
        internal SpriteRenderer Flame, Glow;
        internal readonly SpriteRenderer[] Ashes = new SpriteRenderer[3];
        internal readonly Vector2[] At = new Vector2[3];
    }

    internal static bool IsBrazier(string itemId) => CraftableIndex(itemId) is >= 143 and <= 151;

    /// <summary>A light at pixels from the object's own tile corner, y down.</summary>
    private static WorldLightSource LightAt(Entry entry, float px, float py, float radius, Color taken) =>
        WorldLightSource.Create(entry.Body.transform, "Object Light", 4, radius, taken, new Vector3(px / 64f, 1f - py / 64f, 0f));

    private static void LightCraftable(Entry entry, int index)
    {
        switch (index)
        {
            case CookoutFire:
                entry.Light = LightAt(entry, 32f, -64f, 2.5f, FireTaken);
                break;
            case >= 143 and <= 151 when entry.Data.open:
                entry.Light = LightAt(entry, 32f, index == CampfireIndex ? 32f : -64f, 2.5f, FireTaken);
                if (index == CampfireIndex) SetUpFire(entry);
                else
                {
                    entry.Flames = new[] { Part(entry, "Flame", StardewUiAtlas.Cursors, 276, 1985, 12, 11, 8f, 8f, 1) };
                    if (entry.Flames[0] != null) entry.Flames[0].enabled = true;
                }
                break;
            case 152 or 153:
                entry.Light = LightAt(entry, 32f, -64f, 3f, LampTaken);
                break;
            case MachineRules.Furnace:
                // While it burns (UpdateMachine).
                entry.Light = LightAt(entry, 32f, 0f, 1.5f, FurnaceTaken);
                entry.Light.enabled = false;
                break;
            case 96:
                entry.Light = LightAt(entry, 32f, 0f, 1f, CapsuleTaken);
                break;
        }
    }

    private void SetUpTorch(Entry entry)
    {
        Texture2D objects = Resources.Load<Texture2D>("Maps/springobjects");
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (objects == null || cursors == null) return;
        int columns = objects.width / 16;
        Vector3 corner = entry.Body.transform.position + Vector3.up;
        // The lower half of the sprite; its bounding box is only 16 pixels deep, and it can be walked over.
        entry.Body.sprite = AtlasSprites.FromTop(objects, TorchIndex % columns * 16, TorchIndex / columns * 16 + 8, 16, 8, Vector2.zero);
        entry.Body.sortingOrder = WorldSortOrder.GetOrder(corner.y - 0.25f);
        var (radius, taken) = WorldLightingController.HeldLight("object_93");
        entry.Light = LightAt(entry, 16f, 16f, radius, taken);

        var torch = entry.Torch = new TorchParts();
        torch.Flame = Piece("Flame", 36f, 20f, entry.Body.sortingOrder + 1);
        torch.Flame.color = new Color(1f, 1f, 1f, 0.75f);
        torch.Flame.transform.localScale = Vector3.one * 0.75f;
        torch.Glow = Piece("Glow", 34f, 16f, WorldSortOrder.LayerFront - 1);
        // 30 pixels to one unit, so the scale is the glow's width in tiles.
        torch.Glow.sprite = AtlasSprites.FromTop(cursors, 88, 1779, 30, 30, new Vector2(0.5f, 0.5f), 30f);
        torch.Glow.color = new Color(PaleGoldenrod.r, PaleGoldenrod.g, PaleGoldenrod.b, map.IsOutdoors ? 0.35f : 0.43f);
        for (int i = 0; i < torch.Ashes.Length; i++)
        {
            torch.Ashes[i] = Piece("Ash", 32f, 32f, entry.Body.sortingOrder);
            torch.Ashes[i].sprite = AtlasSprites.FromTop(objects, 344 + i % 3, 53, 1, 1, Vector2.up, 64f / 3f);
        }

        SpriteRenderer Piece(string label, float px, float py, int order)
        {
            var go = new GameObject(label);
            go.transform.SetParent(entry.Body.transform, false);
            go.transform.position = corner + new Vector3(px / 64f, -py / 64f, 0f);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = order;
            return renderer;
        }
    }

    /// <summary>Torch.draw and updateAshes.</summary>
    private static void UpdateTorch(Entry entry)
    {
        TorchParts torch = entry.Torch;
        int x = entry.Data.x, y = entry.Data.y;
        double ms = Time.timeAsDouble * 1000.0;
        torch.Flame.sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors,
            276 + (int)((ms + x * 3204 + y * 49) % 700.0 / 100.0) * 8, 1965, 8, 8, new Vector2(0.5f, 0.5f));
        double wave = System.Math.Sin((ms + x * 64 * 777 + y * 64 * 9746) % 3140.0 / 1000.0);
        torch.Glow.transform.localScale = Vector3.one * (float)((4.0 + 64.0 * wave / 50.0) * 30.0 / 64.0);

        Vector3 corner = entry.Body.transform.position + Vector3.up;
        float ticks = Mathf.Min(Time.deltaTime * 60f, 6f);
        for (int i = 0; i < torch.At.Length; i++)
        {
            Vector2 ash = torch.At[i];
            ash.y -= (i + 1) * 0.25f * ticks;
            if (i % 2 != 0) ash.x += Mathf.Sin(ash.y / (2f * Mathf.PI)) / 2f * ticks;
            if (ash.y < -100f && Random.value < 0.0075f * ticks) ash = new Vector2(Random.Range(-1, 3) * 3f, 0f);
            torch.At[i] = ash;
            torch.Ashes[i].transform.position = corner + new Vector3(32f + ash.x, -32f - ash.y, 0f) / 64f;
            torch.Ashes[i].color = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f * (1f + ash.y / 200f)));
        }
    }

    /// <summary>Torch.checkForAction on a brazier: "fireball" lighting it, "woodyHit" putting it out.</summary>
    private static bool TryToggleBrazier(OnlineGameState online, OnlinePlacedObject placed)
    {
        if (!IsBrazier(placed.itemId)) return false;
        Send(online.ToggleGate, placed.id, null, placed.open ? "woodyHit" : "fireball");
        return true;
    }
}
