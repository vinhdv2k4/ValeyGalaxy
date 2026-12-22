using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The hearths that always burn: GameLocation.setFireplace from setUpLocationSpecificFlair, and WizardHouse's own.
/// Each flame is Cursors (276, 1985, 12 x 11), four frames of 50 ms, with a light of its own (TemporaryAnimatedSprite:
/// sconce mask, (0, 65, 128)) at (32, 32) from its corner; the hearth crackles by distance (AmbientLocationSounds).
/// </summary>
internal sealed class MapFireplaces : MonoBehaviour
{
    private const string HostName = "Map Fireplaces";
    private const float FrameSeconds = 0.05f, FarthestSound = 1024f;
    private static readonly Color FlameLight = new Color32(0, 65, 128, 255);
    private static Sprite[] frames;

    private readonly List<(SpriteRenderer Body, float Delay)> flames = new();
    private readonly List<Vector2> crackles = new();
    private GameLocation map;
    private int shownFrame = -1;
    private float started, soundAt;
    private bool crackling;

    /// <summary>resetLocalState: lights this map's hearths for the visit that is starting.</summary>
    internal static void Arrive(GameLocation location)
    {
        Transform old = location.transform.Find(HostName);
        if (old != null)
        {
            old.name = HostName + " (old)";
            Destroy(old.gameObject);
        }
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return;
        FarmDayClock clock = FarmDayClock.Instance;
        MapFireplaces view = null;
        switch (location.LocationName)
        {
            case "SeedShop": Hearth(25, 13); break;
            case "ArchaeologyHouse": Hearth(43, 4); break;
            case "AdventureGuild": Hearth(9, 11); break;
            case "AnimalShop": Hearth(3, 14); break;
            case "Saloon" when clock != null && clock.TimeOfDay >= 1700: Hearth(22, 17); break;
            case "LeahHouse" when clock != null && (clock.SeasonIndex >= 2 || clock.IsRainingToday): Hearth(11, 4); break;
            case "CommunityCenter" when location.ContentMapName == "CommunityCenter_Refurbished":
                Hearth(31, 8);
                Hearth(32, 8);
                Hearth(33, 8);
                break;
            case "WizardHouse":
                Flame(10 * 64 + 32, 12 * 64 - 32, 4f, 2f, -1f, 0f);
                Flame(2 * 64 + 51, 21 * 64 + 32, 2f, 1f, -1f, 0f);
                Flame(3 * 64 + 16, 21 * 64 + 32, 3f, 1f, -1f, 0f);
                Flame(4 * 64 - 16, 21 * 64 + 32, 2f, 1f, -1f, 0f);
                break;
        }

        MapFireplaces View()
        {
            if (view != null) return view;
            if (frames == null)
            {
                frames = new Sprite[4];
                for (int i = 0; i < frames.Length; i++)
                    frames[i] = AtlasSprites.FromTop(cursors, 276 + i * 12, 1985, 12, 11, Vector2.up);
            }
            var host = new GameObject(HostName);
            host.transform.SetParent(location.transform, false);
            view = host.AddComponent<MapFireplaces>();
            view.map = location;
            view.started = Time.time;
            return view;
        }

        void Hearth(int x, int y)
        {
            float sortY = (y + 1.1f) * 64f;
            Flame(x * 64 + 32, y * 64 - 32, 4f, 2f, sortY, 0f);
            Flame((x + 1) * 64 - 16, y * 64 - 32, 4f, 2f, sortY, 0.01f);
            View().crackles.Add(new Vector2(x, y) * 64f);
        }

        void Flame(float px, float py, float scale, float lightRadius, float sortY, float delay)
        {
            var go = new GameObject("Flame");
            go.transform.SetParent(View().transform, false);
            Vector3 corner = WindowGlow.PixelToWorld(location, px, py);
            go.transform.position = corner;
            go.transform.localScale = Vector3.one * (scale / 4f);
            var body = go.AddComponent<SpriteRenderer>();
            body.sprite = frames[0];
            float footY = sortY >= 0f ? sortY : py + 11f;
            body.sortingOrder = WorldSortOrder.GetOrder(WindowGlow.PixelToWorld(location, px, footY).y);
            view.flames.Add((body, delay));
            WorldLightSource.Create(view.transform, "Flame light", 4, lightRadius, FlameLight, Vector3.zero)
                .transform.position = corner + new Vector3(0.5f, -0.5f, 0f);
        }
    }

    private void Update()
    {
        int frame = (int)((Time.time - started) / FrameSeconds) % 4;
        if (frame != shownFrame)
        {
            shownFrame = frame;
            foreach (var (body, delay) in flames)
                body.sprite = frames[(int)(Mathf.Max(0f, Time.time - started - delay) / FrameSeconds) % 4];
        }
        if (crackles.Count == 0 || Time.time < soundAt) return;
        soundAt = Time.time + 0.1f;
        CharacterMotor farmer = LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
        if (farmer == null || LocationManager.Instance.CurrentLocation != map) return;
        Vector3 zero = WindowGlow.PixelToWorld(map, 0f, 0f);
        var standing = new Vector2(farmer.StandingPosition.x - zero.x, zero.y - farmer.StandingPosition.y) * 64f;
        float nearest = float.MaxValue;
        foreach (Vector2 at in crackles) nearest = Mathf.Min(nearest, Vector2.Distance(at, standing));
        bool heard = nearest <= FarthestSound;
        if (heard)
        {
            GameAudio.PlayAmbience("cracklingFire");
            GameAudio.FadeAmbience(Mathf.Clamp01(Mathf.Min((Time.time - started) * 0.3f, 1f - nearest / FarthestSound)));
        }
        else if (crackling) GameAudio.PlayAmbience(null);
        crackling = heard;
    }

    private void OnDisable()
    {
        if (crackling) GameAudio.PlayAmbience(null);
        crackling = false;
    }
}

/// <summary>
/// GameLocation.lightGlows: the daylight an indoor window throws on the floor, Cursors (21, 1695, 41 x 67) drawn at 4x
/// over the Front layer with its (19, 22) on the glow's spot.
/// </summary>
internal static class WindowGlow
{
    private const int OverFront = WorldSortOrder.LayerFront + 2000;

    internal static Vector3 PixelToWorld(GameLocation map, float px, float py) =>
        map.TileCenter(0, 0) + new Vector3(-0.5f + px / 64f, 0.5f - py / 64f, 0f);

    /// <summary>GameLocation.addLightGlows: one per window tile among the map's DayTiles.</summary>
    internal static GameObject Build(GameLocation map, MapLightingData.MapEntry entry, Material material)
    {
        if (entry.dayTiles == null) return null;
        GameObject root = null;
        foreach (var tile in entry.dayTiles)
        {
            var layer = map.transform.Find(tile.layer)?.GetComponent<UnityEngine.Tilemaps.Tilemap>();
            if (layer == null || !layer.HasTile(new Vector3Int(tile.x, -tile.y, 0))) continue;
            switch (tile.index)
            {
                case 256: Glow(32f, 64f); break;
                case 257: Glow(32f, -4f); break;
                case 405: Glow(32f, 32f); Glow(96f, 32f); break;
                case 469: Glow(32f, 36f); break;
                case 1224: Glow(32f, 32f); break;
            }

            void Glow(float x, float y)
            {
                if (root == null)
                {
                    root = new GameObject("Window Glows");
                    root.transform.SetParent(map.transform, false);
                }
                Create(root.transform, PixelToWorld(map, tile.x * 64f + x, tile.y * 64f + y), material);
            }
        }
        return root;
    }

    internal static SpriteRenderer Create(Transform parent, Vector3 position, Material material)
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return null;
        var go = new GameObject("Window Glow");
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        var body = go.AddComponent<SpriteRenderer>();
        body.sprite = AtlasSprites.FromTop(cursors, 21, 1695, 41, 67, new Vector2(19f / 41f, 1f - 22f / 67f));
        body.sortingOrder = OverFront;
        if (material != null) body.sharedMaterial = material;
        return body;
    }
}
