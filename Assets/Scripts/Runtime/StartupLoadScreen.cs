using System;
using UnityEngine;

/// <summary>
/// LoadGameMenu: the saved games, 1180x680 at the middle of the screen, four rows. An account has one farmer, so
/// there is one row at most.
/// </summary>
internal sealed class StartupLoadScreen : MonoBehaviour
{
    private const float MenuWidth = 1180f, MenuHeight = 680f;
    private const float ActivateDelay = 2150f;
    private static readonly Color Wheat = new Color32(245, 222, 179, 255);
    private const GameText.Face Dialogue = GameText.Face.Dialogue;

    internal Action Chosen, Left;

    private readonly MenuTicks clock = new();
    private readonly TitleBackButton back = new();
    private readonly MenuComponent up = new(default, new Rect(421, 459, 11, 12)), down = new(default, new Rect(421, 472, 11, 12));
    private CreatedFarmer farmer;
    private OnlineGameSnapshot state;
    private FarmerLook look;
    private string status;
    private float slotScale = 1f, timer;
    private int openedFrame;
    private bool chosen;

    private void Awake() => enabled = false;

    internal void Open(CreatedFarmer saved)
    {
        Forget();
        farmer = saved;
        state = null;
        chosen = false;
        slotScale = 1f;
        timer = 0f;
        status = saved == null ? "Chưa có nông trại nào được lưu." : "Đang tìm nông trại đã lưu...";
        if (saved != null) look = FarmerLook.Of(saved);
        openedFrame = Time.frameCount;
        enabled = true;
    }

    /// <summary>The farm as the server has it, or why it could not be read.</summary>
    internal void Show(OnlineGameSnapshot snapshot, string error)
    {
        state = snapshot;
        if (look != null && snapshot?.equipment != null)
        {
            look.Shoes = EquipmentEffects.ShoeColor(snapshot.equipment.boots);
            look.Repaint();
        }
        status = snapshot == null ? error ?? "Không tải được nông trại của bạn." : null;
    }

    internal void Close()
    {
        enabled = false;
        Forget();
    }

    private void OnDestroy() => Forget();

    private void Forget()
    {
        look?.DestroyBody();
        look = null;
    }

    private void Update()
    {
        if (chosen && timer > 0f && (timer -= Time.unscaledDeltaTime * 1000f) <= 0f) Chosen?.Invoke();
        else if (!chosen && UnityEngine.InputSystem.Gamepad.current?.buttonEast.wasPressedThisFrame == true) Leave();
    }

    private void Leave()
    {
        if (Time.frameCount != openedFrame) Left?.Invoke();
    }

    private void OnGUI()
    {
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try { DrawMenu(); }
        finally { HudCanvas.End(previous); }
    }

    private void DrawMenu()
    {
        float x = (int)(HudCanvas.Width / 2f) - MenuWidth / 2f, y = (int)(HudCanvas.Height / 2f) - MenuHeight / 2f;
        float ticks = clock.Next();
        Vector2 mouse = Event.current.mousePosition;
        if (!chosen) back.Draw(mouse, ticks);
        StardewUiAtlas.DrawTextureBox(new Rect(x, y, MenuWidth, MenuHeight + 32f), StardewUiAtlas.Cursors, new Rect(384, 373, 18, 18), Color.white);
        var slot = new Rect(x + 16f, y + 16f, MenuWidth - 32f, MenuHeight / 4f + 4f);
        if (state != null) DrawSlot(slot);
        if (status != null) SpriteText.DrawCentered(status, HudCanvas.Width / 2f, HudCanvas.Height / 2f);
        up.Bounds = new Rect(x + MenuWidth + 16f, y + 16f, 44f, 48f);
        down.Bounds = new Rect(x + MenuWidth + 16f, y + MenuHeight - 64f, 44f, 48f);
        up.Hover(mouse, ticks);
        down.Hover(mouse, ticks);
        up.Draw();
        down.Draw();
        if (chosen)
        {
            if (timer < 1000f) StardewUiAtlas.DrawFade(1f - Mathf.Max(0f, timer) / 1000f);
            return;
        }
        if (Event.current.type == EventType.Repaint)
        {
            bool over = state != null && slot.Contains(mouse);
            if (over && slotScale == 1f) GameAudio.Play("Cowboy_gunshot");
            slotScale = over ? Mathf.Min(slotScale + 0.03f * ticks, 1.1f) : Mathf.Max(1f, slotScale - 0.03f * ticks);
        }
        if (Event.current.type != EventType.MouseDown || Event.current.button != 0 || Time.frameCount == openedFrame) return;
        Event.current.Use();
        if (back.Contains(mouse)) Leave();
        else if (state != null && slot.Contains(mouse))
        {
            GameAudio.Play("select");
            chosen = true;
            timer = ActivateDelay;
        }
    }

    /// <summary>SaveFileSlot.Draw.</summary>
    private void DrawSlot(Rect slot)
    {
        bool lit = chosen ? timer % 150f > 75f && timer > 1000f : slotScale > 1f;
        StardewUiAtlas.DrawTextureBox(slot, StardewUiAtlas.Cursors, new Rect(384, 396, 15, 15), lit ? Wheat : Color.white, 4f, false);
        SpriteText.Draw("1.", slot.x + 60f - SpriteText.Width("1.") / 2f, slot.y + 36f);
        SpriteText.Draw(farmer.name, slot.x + 164f, slot.y + 36f);

        Texture2D shadow = Resources.Load<NpcCatalog>("NpcCatalog")?.shadowTexture;
        if (shadow != null)
            StardewUiAtlas.DrawSheet(shadow, new Rect(slot.x + 124f - shadow.width / 2 * 4f, slot.y + 144f - shadow.height / 2 * 4f,
                shadow.width * 4f, shadow.height * 4f), new Rect(0, 0, shadow.width, shadow.height));
        FarmerPortrait.Draw(look, new Vector2(slot.x + 92f, slot.y + 20f), hatId: state.equipment?.hat);

        Write(NightResultsMenu.DateText(Mathf.Max(1, state.gameDay)), slot.x + 160f, slot.y + 104f);
        string farm = GameMenuPagesUI.FarmTitle(farmer.farmName);
        Write(farm, slot.x + MenuWidth - 128f - GameText.Measure(farm, Dialogue), slot.y + 44f);
        string money = $"{state.money:N0}g";
        float width = (int)GameText.Measure(money, Dialogue);
        Picture(new Rect(193, 373, 9, 9), slot.x + MenuWidth - 292f - width, slot.y + 108f);
        // Every language but English writes these 5 px lower.
        Write(money, slot.x + MenuWidth - 252f - width, slot.y + 113f);
        Picture(new Rect(595, 1748, 9, 11), slot.x + MenuWidth - 236f, slot.y + 100f);
        long minutes = state.playedMs / 60000;
        Write($"{minutes / 60}:{minutes % 60:00}", slot.x + MenuWidth - 196f, slot.y + 113f);
    }

    private static void Write(string text, float x, float y) => GameText.DrawAt(new Vector2(x, y), text, Dialogue);

    private static void Picture(Rect source, float x, float y)
    {
        var at = new Rect(x, y, source.width * 4f, source.height * 4f);
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x - 4f, at.y + 4f, at.width, at.height), source, new Color(0f, 0f, 0f, 0.35f));
        StardewUiAtlas.DrawCursorsSprite(at, source);
    }
}
