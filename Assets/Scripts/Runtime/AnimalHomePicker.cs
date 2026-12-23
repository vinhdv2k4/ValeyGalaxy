using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// AnimalQueryMenu "Move home" (prepareForAnimalPlacement): the farm is shown without the farmer,
/// "Choose a new {house} for your {species}" at the top and the OK button bottom right. Clicking a building
/// asks the server (FarmAnimals.MoveAnimalHome), which answers with the original's checks in their
/// order: CantLiveThere, BuildingFull, AlreadyHome (red messages). Success: the animal's sound and
/// the "home changed" HUD message (finishedPlacingAnimal). OK, Escape or a right click go back to the menu.
/// </summary>
internal sealed class AnimalHomePicker : MonoBehaviour
{
    private static AnimalHomePicker instance;

    private OnlineRanchAnimal animal;
    private RanchOfferView species;
    private OnlineGameState online;
    private Action restoreView;
    private GameLocation farm;
    private Transform cameraTarget;
    private SpriteRenderer tinted;
    private bool pending;
    private Action back;
    private readonly MenuComponent ok = new(new Rect(0f, 0f, 64f, 64f), new Rect(128, 256, 64, 64), 1f);
    private readonly MenuTicks clock = new();

    internal static bool IsOpen => instance != null;

    internal static void Begin(OnlineRanchAnimal animal, RanchOfferView species, OnlineGameState online, Action back)
    {
        if (instance != null || animal == null || species == null || online == null) return;
        var manager = LocationManager.Instance;
        if (manager == null || manager.IsShowingCutaway) return;
        var go = new GameObject("AnimalHomePicker");
        instance = go.AddComponent<AnimalHomePicker>();
        instance.animal = animal;
        instance.species = species;
        instance.online = online;
        instance.back = back;
        GameAudio.Play("smallSelect");
        ScreenFade.Through(instance.Enter);
    }

    /// <summary>prepareForAnimalPlacement, in the dark.</summary>
    private void Enter()
    {
        if (this == null) return;
        ShowField(LandFields.First);
    }

    /// <summary>Looks at one of the farmer's fields; a field that cannot be shown closes the picker.</summary>
    private void ShowField(string field)
    {
        LeaveField();
        var manager = LocationManager.Instance;
        restoreView = manager?.ShowCutaway(field, hideFarmer: true);
        if (restoreView == null) { Close(); return; }
        farm = manager.CurrentLocation;
        cameraTarget = new GameObject("Animal Home View").transform;
        cameraTarget.SetParent(farm.transform, false);
        LandFields.StartView(cameraTarget, farm);
        manager.SetCutsceneCameraTarget(cameraTarget);
    }

    private void LeaveField()
    {
        Untint();
        if (cameraTarget != null) Destroy(cameraTarget.gameObject);
        cameraTarget = null;
        Action restore = restoreView;
        restoreView = null;
        restore?.Invoke();
    }

    private void Close()
    {
        ScreenFade.Stop();
        LeaveField();
        instance = null;
        Destroy(gameObject);
    }

    /// <summary>prepareForReturnFromPlacement: nothing moved, the animal's menu is there again.</summary>
    private void Return() => ScreenFade.Through(() =>
    {
        if (this == null) return;
        Action reopen = back;
        Close();
        reopen?.Invoke();
    });

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        restoreView?.Invoke();
        restoreView = null;
    }

    private void Update()
    {
        if (ScreenFade.IsActive) return;
        if (farm == null) { Close(); return; }
        if (!pending && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            GameAudio.Play("smallSelect");
            Return();
            return;
        }
        if (!pending && Mouse.current?.rightButton.wasPressedThisFrame == true)
        {
            Return();
            return;
        }
        FarmPan.Step(cameraTarget, farm);
        Hover();
    }

    private Vector2Int MouseTile()
    {
        Camera camera = Camera.main;
        if (camera == null || Mouse.current == null) return new Vector2Int(int.MinValue, int.MinValue);
        Vector3 world = camera.ScreenToWorldPoint(Mouse.current.position.ReadValue());
        Vector3 local = farm.transform.InverseTransformPoint(world);
        return new Vector2Int(Mathf.FloorToInt(local.x), -Mathf.FloorToInt(local.y));
    }

    private static OnlineRanchHome BuildingAt(Vector2Int tile) =>
        FarmRanchView.Homes.FirstOrDefault(home => home.Contains(tile.x, tile.y));

    private bool CanMoveTo(OnlineRanchHome home)
    {
        var snapshot = online?.Snapshot;
        if (home == null || snapshot == null || home.kind != animal.kind || home.level < 1 || home.id == animal.home) return false;
        return (snapshot.ranchAnimals?.Count(other => other.home == home.id) ?? 0) < home.capacity;
    }

    private void Hover()
    {
        OnlineRanchHome home = pending ? null : BuildingAt(MouseTile());
        SpriteRenderer renderer = home == null ? null : farm.GetComponentsInChildren<SpriteRenderer>()
            .FirstOrDefault(item => item.gameObject.name == "RanchBuilding:" + home.id);
        if (renderer != tinted) Untint();
        if (renderer == null) return;
        renderer.color = CanMoveTo(home) ? new Color(144f / 255f, 238f / 255f, 144f / 255f, 0.8f) : new Color(1f, 0f, 0f, 0.8f);
        tinted = renderer;
    }

    private void Untint()
    {
        if (tinted != null) tinted.color = Color.white;
        tinted = null;
    }

    private void Choose(OnlineRanchHome home)
    {
        if (home == null || pending) return;
        pending = true;
        online.MoveRanchAnimalHome(animal.id, home.id, error =>
        {
            pending = false;
            if (error != null)
            {
                HudToast.ShowError(error);
                return;
            }
            FarmAnimalActor.PlaySpeciesSound(species.id);
            ScreenFade.Through(() =>
            {
                if (this == null) return;
                Close();
                HudToast.ShowPlain("Đã đổi nhà cho vật nuôi."); // Strings\UI:AnimalQuery_Moving_HomeChanged
            });
        });
    }

    private void OnGUI()
    {
        if (ScreenFade.IsActive) return;
        Matrix4x4 previous = HudCanvas.Begin(-50);
        try
        {
            string house = FarmRanchAssets.Plan(animal.kind, 1)?.name ?? animal.kind;
            string prompt = $"Chọn {house.ToLowerInvariant()} mới cho {species.name.ToLowerInvariant()}"; // AnimalQuery_ChooseBuilding
            StardewUiAtlas.DrawGameMenuFrame(new Rect(32f, 0f, GameText.Measure(prompt, GameText.Face.Dialogue) + 96f, 144f));
            GameText.DrawAt(new Vector2(72f, 44f), prompt, GameText.Face.Dialogue, shadow: GameText.Shadow.None);
            // okButton at (viewport width - 128, height - 128): back to the menu, nothing moved.
            ok.Bounds.position = new Vector2((int)HudCanvas.Width - 128, (int)HudCanvas.Height - 128);
            ok.Hover(Event.current.mousePosition, clock.Next(), 0.1f, 0.05f);
            ok.Draw();
            string turnTo = LandFields.DrawSwitch(farm.LocationName, HudCanvas.Width, !pending, 152f);
            if (pending) return;
            if (turnTo != null) { ScreenFade.Through(() => { if (this != null) ShowField(turnTo); }); return; }
            if (ok.Clicked())
            {
                GameAudio.Play("smallSelect");
                Return();
            }
            else if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Event.current.Use();
                Choose(BuildingAt(MouseTile()));
            }
        }
        finally { HudCanvas.End(previous); }
    }
}

/// <summary>
/// The farm seen by a menu: Game1.viewport starts at (3136, 320), the buildings' corner, moves 8 px a tick while the
/// mouse is within 64 px of an edge and 4 px for a key kept down, and stays on the map. The museum's menu looks over
/// its own map in the same way, at 4 px a tick for the mouse too.
/// </summary>
internal static class FarmPan
{
    private const float KeySpeed = 4f / 64f * 60f;
    private static readonly Vector2 FarmSize = new(80f, 65f);

    /// <summary>Half the tiles on screen.</summary>
    private static Vector2 Half
    {
        get
        {
            Camera camera = Camera.main;
            return camera == null ? new Vector2(10f, 5.6f)
                : new Vector2(camera.orthographicSize * camera.aspect, camera.orthographicSize);
        }
    }

    internal static void Start(Transform view, GameLocation farm) => Start(view, farm, new Vector2(49f, 5f), FarmSize);

    /// <summary>Begins over the middle of a part of the map (a land area's lot).</summary>
    internal static void StartOver(Transform view, GameLocation map, RectInt part) => Place(view, map, part.center, SizeOf(map));

    /// <summary>The farm's size, or a land area's own map's.</summary>
    private static Vector2 SizeOf(GameLocation map)
    {
        var ground = map.LocationName == "Farm" ? null : map.transform.Find("Back")?.GetComponent<UnityEngine.Tilemaps.Tilemap>();
        return ground == null ? FarmSize : new Vector2(ground.cellBounds.xMax, 1 - ground.cellBounds.yMin);
    }

    /// <param name="corner">The viewport's top left, in tiles.</param>
    internal static void Start(Transform view, GameLocation map, Vector2 corner, Vector2 size) => Place(view, map, corner + Half, size);

    /// <param name="rightEdge">CarpenterMenu moves right from 128 px before the edge.</param>
    /// <param name="mousePixels">What the mouse at an edge moves it by a tick.</param>
    internal static void Step(Transform view, GameLocation farm, float rightEdge = 64f, float mousePixels = 8f, Vector2? size = null,
        bool keys = true)
    {
        float mouseSpeed = mousePixels / 64f * 60f;
        if (view == null || farm == null) return;
        Vector2 pan = Vector2.zero;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keys)
        {
            if (GameKeys.Held(GameKey.Left) || keyboard.leftArrowKey.isPressed) pan.x -= KeySpeed;
            if (GameKeys.Held(GameKey.Right) || keyboard.rightArrowKey.isPressed) pan.x += KeySpeed;
            if (GameKeys.Held(GameKey.Up) || keyboard.upArrowKey.isPressed) pan.y -= KeySpeed;
            if (GameKeys.Held(GameKey.Down) || keyboard.downArrowKey.isPressed) pan.y += KeySpeed;
        }
        if (Mouse.current != null && Application.isFocused)
        {
            // In pixels of the original's viewport, 64 a tile.
            Vector2 mouse = Mouse.current.position.ReadValue();
            float perPixel = Half.y * 2f * 64f / Screen.height;
            float x = mouse.x * perPixel, y = (Screen.height - mouse.y) * perPixel;
            if (x < 64f) pan.x -= mouseSpeed;
            else if (x >= Screen.width * perPixel - rightEdge) pan.x += mouseSpeed;
            if (y < 64f) pan.y -= mouseSpeed;
            else if (y >= Screen.height * perPixel - 64f) pan.y += mouseSpeed;
        }
        if (pan == Vector2.zero) return;
        Vector3 local = farm.transform.InverseTransformPoint(view.position);
        Place(view, farm, new Vector2(local.x, 1f - local.y) + pan * Time.unscaledDeltaTime, size ?? SizeOf(farm));
    }

    /// <summary>Game1.clampViewportToGameMap; <paramref name="middle"/> in tiles from the map's top left.</summary>
    private static void Place(Transform view, GameLocation farm, Vector2 middle, Vector2 size)
    {
        Vector2 half = Half;
        middle.x = Mathf.Max(half.x, Mathf.Min(middle.x, size.x - half.x));
        middle.y = Mathf.Max(half.y, Mathf.Min(middle.y, size.y - half.y));
        view.position = farm.transform.TransformPoint(new Vector3(middle.x, 1f - middle.y, 0f));
    }
}
