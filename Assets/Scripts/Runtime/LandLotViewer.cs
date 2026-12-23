using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// "Xem đất" on the TV's land channel: the lot itself, fenced in, without the farmer; the view pans like Robin's building
/// screen. The button, Escape or a right click go back to the list.
/// </summary>
internal sealed class LandLotViewer : MonoBehaviour
{
    private static LandLotViewer instance;

    private OnlineLandArea lot;
    private string line;
    private Action back, restoreView;
    private GameLocation map;
    private Transform cameraTarget;
    private readonly MenuComponent ok = new(new Rect(0f, 0f, 64f, 64f), new Rect(128, 256, 64, 64), 1f);
    private readonly MenuTicks clock = new();

    internal static bool IsOpen => instance != null;

    /// <param name="line">Shown under the lot's name: its price or owner.</param>
    internal static void Begin(OnlineLandArea lot, string line, Action back)
    {
        if (instance != null || lot == null || LocationManager.Instance == null || LocationManager.Instance.IsShowingCutaway) return;
        instance = new GameObject("LandLotViewer").AddComponent<LandLotViewer>();
        instance.lot = lot;
        instance.line = line;
        instance.back = back;
        ScreenFade.Through(instance.Enter);
    }

    private void Enter()
    {
        if (this == null) return;
        restoreView = LocationManager.Instance?.ShowLot(lot);
        if (restoreView == null)
        {
            NpcConversation.ShowNotice("Không mở được bản đồ khu đất này.");
            Close();
            return;
        }
        map = LocationManager.Instance.CurrentLocation;
        cameraTarget = new GameObject("Land Lot View").transform;
        cameraTarget.SetParent(map.transform, false);
        FarmPan.StartOver(cameraTarget, map, LandAreaMap.Bounds(lot));
        LocationManager.Instance.SetCutsceneCameraTarget(cameraTarget);
    }

    private void Close()
    {
        Action restore = restoreView;
        restoreView = null;
        restore?.Invoke();
        instance = null;
        Destroy(gameObject);
    }

    private void Return()
    {
        GameAudio.Play("smallSelect");
        ScreenFade.Through(() =>
        {
            if (this == null) return;
            Action reopen = back;
            Close();
            reopen?.Invoke();
        });
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        restoreView?.Invoke();
        restoreView = null;
    }

    private void Update()
    {
        if (ScreenFade.IsActive || map == null) return;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || Mouse.current?.rightButton.wasPressedThisFrame == true)
        {
            Return();
            return;
        }
        FarmPan.Step(cameraTarget, map);
    }

    private void OnGUI()
    {
        if (ScreenFade.IsActive || map == null) return;
        Matrix4x4 previous = HudCanvas.Begin(-50);
        try
        {
            float width = (int)HudCanvas.Width, height = (int)HudCanvas.Height;
            SpriteText.DrawScroll(lot.name, (width - SpriteText.Width(lot.name)) * 0.5f, 16f);
            var rows = GameText.Wrap(line + "\n" + lot.info, 520f, GameText.Face.Small);
            StardewUiAtlas.DrawGameMenuFrame(new Rect(24f, height - 64f - rows.Count * 32f, 592f, 48f + rows.Count * 32f));
            for (int i = 0; i < rows.Count; i++)
                GameText.DrawAt(new Vector2(60f, height - 36f - (rows.Count - i) * 32f), rows[i], GameText.Face.Small);
            ok.Bounds.position = new Vector2(width - 128f, height - 128f);
            ok.Hover(Event.current.mousePosition, clock.Next(), 0.1f, 0.05f);
            ok.Draw();
            if (ok.Clicked()) Return();
        }
        finally { GUI.matrix = previous; }
    }
}
