using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Draws the mine elevator panel and its floor buttons from the UI atlases.
/// </summary>
public sealed class MineElevatorUI : MonoBehaviour
{
    private static MineElevatorUI instance;
    public static bool IsOpen => instance != null && instance.enabled && instance.isOpen;
    private static readonly Color FloorNumberGold = new Color32(255, 215, 0, 255);
    private static readonly Color CurrentFloorGray = new(0.5f, 0.5f, 0.5f, 0.75f);

    private readonly MenuTicks clock = new();
    private readonly MenuComponent closeButton = MenuComponent.CloseButton(0f, 0f, 0f);
    private bool isOpen;
    private Action<int> onSelectFloor;
    private int currentFloor;
    private int openedFrame;
    private int stopCount, selection;
    private bool keyboardSelection;
    // MineElevatorMenu: the menu is min(220, stops x 44) wide inside its borders, so a row holds one button
    // per elevator stop below the top (floor 0 included), five at most.
    private int Columns => Mathf.Clamp(stopCount - 1, 1, 5);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInstance()
    {
        if (instance == null)
        {
            var go = new GameObject("MineElevatorUI");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MineElevatorUI>();
            instance.enabled = true;
        }
    }

    private void Awake()
    {
        if (instance == null) instance = this;
        else if (instance != this)
        {
            Destroy(gameObject);
            return;
        }
    }

    internal static void Open(int currentFloorLevel, int lastStop, Action<int> onFloorChosen)
    {
        if (lastStop < 5) return;
        GameAudio.Play("crystal");
        EnsureInstance();
        instance.currentFloor = currentFloorLevel;
        instance.stopCount = Mathf.Clamp(lastStop, 5, 120) / 5 + 1;
        instance.selection = 0;
        instance.keyboardSelection = false;
        instance.openedFrame = Time.frameCount;
        instance.onSelectFloor = onFloorChosen;
        instance.isOpen = true;
        instance.enabled = true;
    }

    public static void Close()
    {
        if (instance == null) return;
        GameAudio.Play("bigDeSelect");
        Leave();
    }

    /// <summary>Game1.exitActiveMenu: away without a sound (a floor chosen, or a click outside).</summary>
    private static void Leave()
    {
        InputController.SuppressWorldUseAfterModal();
        instance.isOpen = false;
    }

    private void Update()
    {
        if (!isOpen || Time.frameCount == openedFrame) return;

        var keyboard = Keyboard.current;
        var pad = Gamepad.current;
        if (keyboard?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) ||
            pad?.buttonEast.wasPressedThisFrame == true)
        {
            Close();
            return;
        }
        if (keyboard?.leftArrowKey.wasPressedThisFrame == true || pad?.dpad.left.wasPressedThisFrame == true) MoveSelection(-1);
        if (keyboard?.rightArrowKey.wasPressedThisFrame == true || pad?.dpad.right.wasPressedThisFrame == true) MoveSelection(1);
        if (keyboard?.upArrowKey.wasPressedThisFrame == true || pad?.dpad.up.wasPressedThisFrame == true) MoveSelection(-Columns);
        if (keyboard?.downArrowKey.wasPressedThisFrame == true || pad?.dpad.down.wasPressedThisFrame == true) MoveSelection(Columns);
        if (keyboard?.enterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true)
            SelectFloor(selection * 5);
    }

    private void MoveSelection(int step)
    {
        keyboardSelection = true;
        selection = Mathf.Clamp(selection + step, 0, stopCount - 1);
    }

    private void SelectFloor(int floor)
    {
        GameAudio.Play("smallSelect");
        if (floor == currentFloor) return;
        Leave();
        onSelectFloor?.Invoke(floor);
    }

    private void OnGUI()
    {
        if (!isOpen) return;

        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            StardewUiAtlas.DrawFade(0.4f);
            // MineElevatorMenu's constructor.
            int stops = stopCount - 1, width = Mathf.Min(300, stops * 44 + 80), height = Mathf.Max(184, stops * 44 / (width - 40) * 44 + 184);
            GUI.matrix *= Matrix4x4.Translate(new Vector2((int)HudCanvas.Width / 2 - width / 2, (int)HudCanvas.Height / 2 - height / 2));
            Event e = Event.current;
            Vector2 mouse = e.mousePosition;
            closeButton.Bounds.position = new Vector2(width - 36f, -8f);
            if (closeButton.Clicked()) { Close(); return; }
            bool clicked = e.type == EventType.MouseDown && e.button == 0;
            if (clicked && !new Rect(0f, 0f, width, height).Contains(mouse))
            {
                e.Use();
                Leave();
                return;
            }
            StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 8f, width + 21f, height));
            for (int i = 0; i < stopCount; i++)
            {
                var button = new Rect(52f + i % Columns * 44f, 53f + i / Columns * 44f, 44f, 44f);
                bool over = button.Contains(mouse);
                Rect source = over || keyboardSelection && i == selection ? StardewUiAtlas.ElevatorButtonHover : StardewUiAtlas.ElevatorButtonNormal;
                StardewUiAtlas.DrawCursorsSprite(new Rect(button.x - 4f, button.y + 4f, 40f, 40f), source, new Color(0f, 0f, 0f, 0.5f));
                StardewUiAtlas.DrawCursorsSprite(new Rect(button.x, button.y, 40f, 40f), source, Color.white);
                DrawFloorNumber(button, i * 5, i * 5 == currentFloor ? CurrentFloorGray : FloorNumberGold);
                if (!clicked || !over) continue;
                e.Use();
                SelectFloor(i * 5);
                return;
            }
            closeButton.Hover(mouse, clock.Next(), 0.5f);
            closeButton.Draw();
        }
        finally { HudCanvas.End(previous); }
    }

    private static void DrawFloorNumber(Rect button, int floor, Color color)
    {
        if (Event.current.type != EventType.Repaint) return;

        // MineElevatorMenu uses NumberSprite at 2x with a 12px advance.
        int digitCount = floor >= 100 ? 3 : floor >= 10 ? 2 : 1;
        float x = button.x + 8f + digitCount * 6f;
        float y = button.y + 14f;
        do
        {
            int digit = floor % 10;
            Rect source = new(512 + digit % 6 * 8, 128 + digit / 6 * 8, 8, 8);
            StardewUiAtlas.DrawCursorsSprite(new Rect(x, y, 16f, 16f), source, color);
            x -= 12f;
            floor /= 10;
        }
        while (floor > 0);
    }
}
