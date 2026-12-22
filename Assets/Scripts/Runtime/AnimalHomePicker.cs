using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// AnimalQueryMenu "Move home" (prepareForAnimalPlacement): the farm is shown without the farmer,
/// "Choose a new {house} for {animal}" at the top and the OK button bottom right. Clicking a building
/// asks the server (FarmAnimals.MoveAnimalHome), which answers with the original's checks in their
/// order: CantLiveThere, BuildingFull, AlreadyHome (red messages). Success: the animal's sound and
/// the "home changed" HUD message (finishedPlacingAnimal). OK, Escape or a right click go back to the menu.
/// </summary>
internal sealed class AnimalHomePicker : MonoBehaviour
{
    private const int FarmWidth = 80, FarmHeight = 65;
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
        Action restore = manager?.ShowCutaway("Farm", hideFarmer: true);
        if (restore == null) return;
        var go = new GameObject("AnimalHomePicker");
        instance = go.AddComponent<AnimalHomePicker>();
        instance.animal = animal;
        instance.species = species;
        instance.online = online;
        instance.restoreView = restore;
        instance.back = back;
        instance.farm = manager.CurrentLocation;
        instance.cameraTarget = new GameObject("Animal Home View").transform;
        instance.cameraTarget.SetParent(instance.farm.transform, false);
        // Game1.viewport.Location = (3136, 320): the buildings' corner of the farm.
        instance.cameraTarget.position = instance.farm.TileCenter(59, 11);
        manager.SetCutsceneCameraTarget(instance.cameraTarget);
        GameAudio.Play("smallSelect");
    }

    private void Close()
    {
        Untint();
        if (cameraTarget != null) Destroy(cameraTarget.gameObject);
        Action restore = restoreView;
        restoreView = null;
        restore?.Invoke();
        instance = null;
        Destroy(gameObject);
    }

    /// <summary>prepareForReturnFromPlacement: nothing moved, the animal's menu is there again.</summary>
    private void Return()
    {
        Action reopen = back;
        Close();
        reopen?.Invoke();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        restoreView?.Invoke();
        restoreView = null;
    }

    private void Update()
    {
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
        Pan();
        Hover();
    }

    private void Pan()
    {
        Vector2 pan = Vector2.zero;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (GameKeys.Held(GameKey.Left) || keyboard.leftArrowKey.isPressed) pan.x -= 1f;
            if (GameKeys.Held(GameKey.Right) || keyboard.rightArrowKey.isPressed) pan.x += 1f;
            if (GameKeys.Held(GameKey.Up) || keyboard.upArrowKey.isPressed) pan.y += 1f;
            if (GameKeys.Held(GameKey.Down) || keyboard.downArrowKey.isPressed) pan.y -= 1f;
        }
        // AnimalQueryMenu.update: Game1.panScreen(8) within 64 px of the screen's edge.
        if (Mouse.current != null && Application.isFocused)
        {
            Vector2 mouse = Mouse.current.position.ReadValue();
            const float edge = 64f;
            if (mouse.x < edge) pan.x -= 1f;
            else if (mouse.x > Screen.width - edge) pan.x += 1f;
            if (mouse.y < edge) pan.y -= 1f;
            else if (mouse.y > Screen.height - edge) pan.y += 1f;
        }
        if (pan == Vector2.zero || cameraTarget == null) return;
        Vector3 next = cameraTarget.position + (Vector3)(Vector2.ClampMagnitude(pan, 1f) * (12f * Time.unscaledDeltaTime));
        Vector3 min = farm.TileCenter(0, FarmHeight - 1), max = farm.TileCenter(FarmWidth - 1, 0);
        next.x = Mathf.Clamp(next.x, min.x, max.x);
        next.y = Mathf.Clamp(next.y, min.y, max.y);
        cameraTarget.position = next;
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
            Close();
            HudToast.ShowPlain("Đã đổi nhà cho vật nuôi."); // Strings\UI:AnimalQuery_Moving_HomeChanged
        });
    }

    private void OnGUI()
    {
        Matrix4x4 previous = HudCanvas.Begin(-50);
        try
        {
            string house = FarmRanchAssets.Plan(animal.kind, 1)?.name ?? animal.kind;
            string prompt = $"Chọn {house.ToLowerInvariant()} mới cho {animal.name}"; // AnimalQuery_ChooseBuilding
            StardewUiAtlas.DrawGameMenuFrame(new Rect(32f, 0f, GameText.Measure(prompt, GameText.Face.Dialogue) + 96f, 144f));
            GameText.DrawAt(new Vector2(72f, 44f), prompt, GameText.Face.Dialogue, shadow: GameText.Shadow.None);
            // okButton at (viewport width - 128, height - 128): back to the menu, nothing moved.
            ok.Bounds.position = new Vector2((int)HudCanvas.Width - 128, (int)HudCanvas.Height - 128);
            ok.Hover(Event.current.mousePosition, clock.Next());
            ok.Draw();
            if (pending) return;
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
