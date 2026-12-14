using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Night Market's Submarine (Locations/Submarine.cs): the control panel (Buildings tile 217 at
/// 2, 9) asks to dive for 1000g; the light turns red, "Hospital_Ambient" plays and the sea outside
/// darkens over 20 s (submergeTime) with bubbles rising; at the bottom "submarine_landing" plays, the
/// curtains slide open over 5 s (curtainMovement 0.0002 per ms), the light turns green, "newArtifact"
/// and "submarine_song" play and fishing opens (canFishHere). Asking to ascend runs it backwards and
/// resets the submarine. Fish come from Submarine.getFish on the server.
/// </summary>
internal sealed class SubmarineView : MonoBehaviour
{
    private const float SubmergeMs = 20000f;
    private GameLocation map;
    private Texture2D sheet;
    private SpriteRenderer curtainLeft, curtainRight, gauge;
    private Camera sceneCamera;
    private Color originalBackground;
    private float curtainOpen, curtainMovement, submergeTimer;
    private bool submerged, ascending;
    private readonly List<GameObject> bubbles = new();

    internal static SubmarineView Current { get; private set; }

    /// <summary>Submarine.canFishHere: the curtains are fully open at the bottom.</summary>
    internal static bool CanFish => Current != null && Current.curtainOpen >= 1f;

    internal bool Submerged => submerged;
    internal bool Busy => submerged && (submergeTimer > 0f || curtainOpen < 1f) || ascending;

    internal static SubmarineView Attach(GameLocation map)
    {
        if (map == null || map.LocationName != "Submarine") return null;
        var view = map.GetComponent<SubmarineView>();
        if (view == null) view = map.gameObject.AddComponent<SubmarineView>();
        return view;
    }

    private void Awake()
    {
        map = GetComponent<GameLocation>();
        sheet = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet("temporary_sprites_1");
        if (sheet == null) return;
        // draw(): the two curtains over the window at (9, 7) and (15, 7), and the depth gauge at (82, 123) px.
        curtainLeft = Make("Curtain left", 9 * 64, 7 * 64 - 8);
        curtainRight = Make("Curtain right", 15 * 64 - 12, 7 * 64 - 8);
        gauge = Make("Depth gauge", 82 * 4, 123 * 4);
        gauge.sprite = AtlasSprites.FromTop(sheet, new RectInt(457, 0, 9, 4), new Vector2(0f, 1f));
        DrawCurtains();
    }

    private void OnEnable() => Current = this;

    private void OnDisable()
    {
        if (Current == this) Current = null;
        if (sceneCamera != null) sceneCamera.backgroundColor = originalBackground;
    }

    private SpriteRenderer Make(string name, float px, float py)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(px / 64f, 1f - py / 64f, 0f);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sortingOrder = WorldSortOrder.LayerBuildings + 5;
        return renderer;
    }

    private void DrawCurtains()
    {
        if (curtainLeft == null) return;
        int width = Mathf.RoundToInt(100f * (1f - curtainOpen));
        curtainLeft.sprite = width <= 0 ? null :
            AtlasSprites.FromTop(sheet, new RectInt(257 + 100 - width, 0, width, 80), new Vector2(0f, 1f));
        curtainRight.sprite = width <= 0 ? null :
            AtlasSprites.FromTop(sheet, new RectInt(357, 0, width, 80), new Vector2(0f, 1f));
        curtainRight.transform.localPosition = new Vector3((15 * 64 - 12 + 400f * curtainOpen) / 64f,
            curtainRight.transform.localPosition.y, 0f);
    }

    internal void Submerge()
    {
        submerged = true;
        ascending = false;
        submergeTimer = SubmergeMs;
        SetLight(red: true);
        StartCoroutine(PlayLater("cowboy_monsterhit", 0.2f));
        StartCoroutine(PlayLater("cowboy_monsterhit", 0.4f));
        GameAudio.PlayMusic("Hospital_Ambient");
    }

    internal void Ascend()
    {
        ascending = true;
        submergeTimer = 1f;
        curtainMovement = -0.0002f;
        SetLight(red: true);
        StartCoroutine(PlayLater("cowboy_monsterhit", 0.2f));
        StartCoroutine(PlayLater("cowboy_monsterhit", 0.4f));
        GameAudio.PlayMusic("Hospital_Ambient");
        GameAudio.Play("submarine_landing");
        var fishing = LocationManager.Instance?.LocalFarmer?.GetComponent<FishingController>();
        if (fishing != null && fishing.IsFishing) fishing.CancelFishing();
    }

    private static IEnumerator PlayLater(string cue, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        GameAudio.Play(cue);
    }

    /// <summary>changeSubmergeLight: tiles 425-450 red, 427-452 green, 98-123 off at (3-4, 4-5).</summary>
    private void SetLight(bool red, bool clear = false)
    {
        var buildings = transform.Find("Buildings")?.GetComponent<UnityEngine.Tilemaps.Tilemap>();
        if (buildings == null) return;
        var reference = buildings.GetTile(new Vector3Int(3, -4, 0));
        int[] indexes = clear ? new[] { 98, 99, 122, 123 } : red ? new[] { 425, 426, 449, 450 } : new[] { 427, 428, 451, 452 };
        (int X, int Y)[] cells = { (3, 4), (4, 4), (3, 5), (4, 5) };
        for (int i = 0; i < cells.Length; i++)
        {
            var tile = MapLightingData.TileFromSameSheet(reference, indexes[i]);
            if (tile != null) buildings.SetTile(new Vector3Int(cells[i].X, -cells[i].Y, 0), tile);
        }
    }

    private void Update()
    {
        if (sceneCamera == null)
        {
            sceneCamera = Camera.main;
            if (sceneCamera != null) originalBackground = sceneCamera.backgroundColor;
        }
        float ms = Time.deltaTime * 1000f;
        if (curtainMovement != 0f)
        {
            float before = curtainOpen;
            curtainOpen = Mathf.Clamp01(curtainOpen + curtainMovement * ms);
            if (curtainOpen >= 1f && before < 1f)
            {
                curtainMovement = 0f;
                SetLight(red: false);
                GameAudio.Play("newArtifact");
                GameAudio.PlayMusic("submarine_song");
            }
            DrawCurtains();
        }
        if (submergeTimer > 0f)
        {
            submergeTimer -= (ascending ? -1f : 1f) * ms;
            // Game1.background: blue fades with depth, green goes from 50 to 0.
            float depth = Mathf.Max(submergeTimer / SubmergeMs, 0f);
            if (sceneCamera != null)
                sceneCamera.backgroundColor = new Color(0f, depth * 50f / 255f, Mathf.Max(depth, 0.2f));
            if (gauge != null)
                gauge.transform.localPosition = new Vector3(82f * 4f / 64f, 1f - (123f * 4f + 104f * (1f - depth)) / 64f, 0f);
            if (UnityEngine.Random.value < 0.11f * Time.deltaTime * 60f) StartCoroutine(Bubble());
            if (!ascending && submergeTimer <= 0f)
            {
                curtainMovement = 0.0002f;
                GameAudio.PlayMusic(null);
                GameAudio.Play("submarine_landing");
            }
            if (ascending && submergeTimer >= SubmergeMs) Surface();
        }
    }

    private void Surface()
    {
        GameAudio.PlayMusic("night_market");
        SetLight(false, clear: true);
        GameAudio.Play("pullItemFromWater");
        curtainOpen = 0f;
        curtainMovement = 0f;
        submergeTimer = 0f;
        submerged = false;
        ascending = false;
        DrawCurtains();
        if (sceneCamera != null) sceneCamera.backgroundColor = originalBackground;
    }

    /// <summary>A bubble (132 + n * 8, 20, 8, 8) rising or sinking past the window.</summary>
    private IEnumerator Bubble()
    {
        if (sheet == null) yield break;
        int kind = UnityEngine.Random.Range(0, 3);
        var go = new GameObject("Bubble");
        go.transform.SetParent(transform, false);
        float x = UnityEngine.Random.Range(9f, 20f);
        go.transform.localPosition = new Vector3(x, ascending ? -12f : -6f, 0f);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = AtlasSprites.FromTop(sheet, new RectInt(132 + kind * 8, 20, 8, 8), new Vector2(0.5f, 0.5f));
        renderer.sortingOrder = WorldSortOrder.LayerBack + 1;
        float speed = (3 - kind) * 60f / 64f * (ascending ? -1f : 1f);
        for (float t = 0f; t < 4f && go != null; t += Time.deltaTime)
        {
            go.transform.localPosition += new Vector3(Mathf.Sin(t * Mathf.PI * 2f / 1.5f) * 0.01f, speed * Time.deltaTime, 0f);
            yield return null;
        }
        if (go != null) Destroy(go);
    }
}
