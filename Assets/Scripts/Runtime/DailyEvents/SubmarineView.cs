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

    // Submarine.ambientLight, a step of 1 a tick towards its target: black, the dive's (250, 200, 150) x depth, then (200, 150, 100).
    private Color ambientLight = Color.black, ambientTarget = Color.black;

    private void OnEnable()
    {
        Current = this;
        ambientLight = ambientTarget = Color.black;
    }

    private void UpdateAmbient()
    {
        float step = Time.deltaTime * 60f / 255f;
        ambientLight = new Color(Mathf.MoveTowards(ambientLight.r, ambientTarget.r, step),
            Mathf.MoveTowards(ambientLight.g, ambientTarget.g, step), Mathf.MoveTowards(ambientLight.b, ambientTarget.b, step));
        WorldLightingController.SetCutsceneAmbient(ambientLight);
    }

    private void OnDisable()
    {
        if (Current == this) Current = null;
        WorldLightingController.SetCutsceneAmbient(null);
        // resetLocalState: whoever was carried off (fainted at 2:00) finds it at the pier again.
        if (submerged || ascending)
        {
            submerged = ascending = false;
            curtainOpen = curtainMovement = submergeTimer = 0f;
            SetLight(false, clear: true);
            DrawCurtains();
            foreach (SeaDrifter drifter in GetComponentsInChildren<SeaDrifter>()) Destroy(drifter.gameObject);
        }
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
        PullLever();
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
        PullLever();
        StartCoroutine(PlayLater("cowboy_monsterhit", 0.2f));
        StartCoroutine(PlayLater("cowboy_monsterhit", 0.4f));
        GameAudio.PlayMusic("Hospital_Ambient");
        GameAudio.Play("submarine_landing");
        foreach (SeaDrifter drifter in GetComponentsInChildren<SeaDrifter>()) drifter.Sink();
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
        // Game1.shouldTimePass: a menu halts the dive too.
        if (GameUi.IsModalOpen) return;
        UpdateAmbient();
        float ms = Time.deltaTime * 1000f;
        if (curtainMovement != 0f)
        {
            float before = curtainOpen;
            curtainOpen = Mathf.Clamp01(curtainOpen + curtainMovement * ms);
            if (curtainOpen >= 1f && before < 1f)
            {
                curtainMovement = 0f;
                SetLight(red: false);
                ambientTarget = new Color32(200, 150, 100, 255);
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
            ambientTarget = new Color(250f, 200f, 150f) * ((1f - depth) / 255f);
            if (sceneCamera != null)
                sceneCamera.backgroundColor = new Color(0f, depth * 50f / 255f, Mathf.Max(depth, 0.2f));
            if (gauge != null)
                gauge.transform.localPosition = new Vector3(82f * 4f / 64f, 1f - (123f * 4f + 104f * (1f - depth)) / 64f, 0f);
            if (UnityEngine.Random.value < 0.11f * Time.deltaTime * 60f) Bubble();
            if (!ascending && submergeTimer <= 0f)
            {
                curtainMovement = 0.0002f;
                GameAudio.PlayMusic("none");
                GameAudio.Play("submarine_landing");
                RaiseSeaFloor();
            }
            if (ascending && submergeTimer >= SubmergeMs) Surface();
        }
        else if (submerged) SeaLife(ms * 60f / 1000f);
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
        ambientLight = ambientTarget = Color.black;
        DrawCurtains();
        if (sceneCamera != null) sceneCamera.backgroundColor = originalBackground;
    }

    /// <summary>The water streams past the windows while the submarine moves.</summary>
    private void Bubble()
    {
        int kind = UnityEngine.Random.Range(0, 3);
        var bubble = SeaDrifter.Add(map, sheet, new RectInt(132 + kind * 8, 20, 8, 8),
            new Vector2(UnityEngine.Random.Range(12, MapWidth - 64), ascending ? 1f : 640f), 1, Color.white, 1);
        if (bubble == null) return;
        bubble.Motion = new Vector2(0f, (ascending ? -1f : 1f) * (kind - 3f));
        bubble.StopY = ascending ? 832f : 1f;
        bubble.Range.x = 12f;
        bubble.LifeMs = 5000f;
    }

    /// <summary>submergeTimer reaches 0: the two pieces of the sea floor rise into view.</summary>
    private void RaiseSeaFloor()
    {
        AddFloor(new RectInt(257, 98, 182, 25), new Vector2(148f, 56f) * 4f, 120f);
        AddFloor(new RectInt(441, 86, 66, 37), new Vector2(18f, 149f) * 4f, 460f);
    }

    private void AddFloor(RectInt source, Vector2 at, float stop)
    {
        var piece = SeaDrifter.Add(map, sheet, source, at, 1, Color.white);
        if (piece == null) return;
        piece.Motion = new Vector2(0f, -1f);
        piece.StopY = stop;
        piece.StaysAtStop = true;
    }

    /// <summary>At the bottom: bubbles, a jelly, twinkles, now and then a mermaid's shadow or a fish.</summary>
    private void SeaLife(float ticks)
    {
        bool Chance(float aTick) => UnityEngine.Random.value < aTick * ticks;
        if (Chance(0.01f))
        {
            int kind = UnityEngine.Random.Range(0, 3);
            var bubble = SeaDrifter.Add(map, sheet, new RectInt(132 + kind * 8, 20, 8, 8), new Vector2(UnityEngine.Random.Range(384, MapWidth - 64), 320f), 1, Color.white, 1);
            bubble.Motion = new Vector2(0f, kind * 0.2f - 1f);
            bubble.StopY = 1f;
            bubble.Range.x = 12f;
        }
        if (Chance(0.001f))
        {
            var jelly = SeaDrifter.Add(map, sheet, new RectInt(3, 194, 16, 16), new Vector2(1344f, UnityEngine.Random.Range(448, 704)), 1, new Color(1f, 1f, 1f, 0.5f), 1);
            jelly.Motion = new Vector2(-0.5f, 0f);
            jelly.StopX = 448f;
            jelly.Range.y = 32f;
            jelly.LoopMs = 5500f;
            jelly.LifeMs = 50000f;
        }
        if (Chance(0.001f))
            SeaDrifter.Add(map, sheet, new RectInt(0, 146, 16, 13), new Vector2(UnityEngine.Random.Range(96, 381), UnityEngine.Random.Range(24, 66)) * 4f, 9, Color.white, -1)
                .LifeMs = 900f;
        if (Chance(0.00005f))
        {
            var mermaid = SeaDrifter.Add(map, sheet, new RectInt(67, 189, 24, 53), new Vector2(3f, 10f) * 64f, 3, new Color32(0, 50, 150, 255), 1);
            mermaid.Motion = new Vector2(0f, -1f);
            mermaid.StopY = 64f;
            mermaid.PingPong = true;
            mermaid.FrameMs = 192f;
            mermaid.Range.x = 12f;
            mermaid.LoopMs = 3500f;
        }
        if (Chance(0.00035f))
        {
            var fish = SeaDrifter.Add(map, sheet, new RectInt(257 + UnityEngine.Random.Range(0, 3) * 48, 81, 16, 16), new Vector2(24f, 2f) * 64f, 3, Color.white, 1);
            fish.Motion = new Vector2(-0.5f, 0f);
            fish.StopX = 64f;
            fish.PingPong = true;
            fish.FrameMs = 200f;
            fish.Range.y = 12f;
            fish.LoopMs = 3500f;
            fish.LifeMs = 150000f;
        }
    }

    /// <summary>The lever by the panel is pulled: (457, 11), three frames there and back.</summary>
    private void PullLever()
    {
        var lever = WorldSprite.Add(map, sheet, new RectInt(457, 11, 14, 18), new Vector2(21f, 143f) * 4f);
        if (lever == null) return;
        lever.Frames = 3;
        lever.PingPong = true;
        lever.FrameMs = 100f;
        lever.SortingOrder = WorldSortOrder.LayerBuildings + 6;
    }

    private static int MapWidth => 24 * 64;
}
