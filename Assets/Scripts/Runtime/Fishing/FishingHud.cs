using UnityEngine;

/// <summary>What the fishing HUD reads from the rod; the rod owns the state, the HUD only draws it.</summary>
internal interface IFishingHudSource
{
    FishingController.FishingState State { get; }
    float CastingPower { get; }
    bool BiteAlertActive { get; }
    BobberBarMinigame Minigame { get; }
    ItemData CaughtItem { get; }
    int CaughtFishSize { get; }
    FishData TargetFish { get; }
    bool WasNewRecord { get; }
    bool WasPerfectCatch { get; }
    string CatchSaveMessage { get; }
    Vector3 CatchPosition { get; }
    Vector3 FeetPosition { get; }
    Vector2 Facing { get; }
    Vector3 Position { get; }
}

/// <summary>
/// Everything fishing draws on screen (FishingRod.draw, BobberBar.draw): the cast power bar and
/// its "MAX" popup, the bite "!", the minigame with its treasure chest, and the catch banner.
/// </summary>
internal sealed class FishingHud
{
    private static readonly Rect BubbleRect = new(652, 1685, 52, 157);
    private static readonly Rect BgRect = new(644, 1999, 37, 150);
    private static readonly Rect BarTopRect = new(682, 2078, 9, 2);
    private static readonly Rect BarMidRect = new(682, 2081, 9, 1);
    private static readonly Rect BarBotRect = new(682, 2085, 9, 2);
    private static readonly Rect ReelRect = new(257, 1990, 5, 10);
    private static readonly Rect FishRect = new(614, 1840, 20, 20);
    private static readonly Rect BossFishRect = new(634, 1840, 20, 20);
    private static readonly Rect BiteAlertRect = new(395, 497, 3, 8);
    private static readonly Rect CastBarRect = new(193, 1868, 47, 12);
    private static readonly Rect CatchDialogRect = new(31, 1870, 73, 49);

    private const float ChosenBarSeconds = 0.35f;
    private readonly IFishingHudSource source;
    private Texture2D cursorsTexture;
    private float chosenBarPower, chosenBarUntil, maxPopupStart = -1f;

    internal FishingHud(IFishingHudSource source, Texture2D cursors)
    {
        this.source = source;
        cursorsTexture = cursors;
    }

    internal void SetCursors(Texture2D cursors)
    {
        if (cursors != null) cursorsTexture = cursors;
    }

    /// <summary>The bar stays on screen for 350 ms with the chosen power; a full cast shows "MAX".</summary>
    internal void ShowCastPower(float power)
    {
        chosenBarPower = power;
        chosenBarUntil = Time.time + ChosenBarSeconds;
        if (power > 0.99f) maxPopupStart = Time.time + 0.2f;
    }

    internal void Draw()
    {
        if (cursorsTexture == null) return;
        if (source.State != FishingController.FishingState.Charging && Time.time < chosenBarUntil)
        {
            // Bounce up by a few pixels and fade during the last 100 ms.
            float left = chosenBarUntil - Time.time;
            float alpha = left < 0.1f ? left / 0.1f : 1f;
            DrawCastingPowerBar(chosenBarPower, -Mathf.Floor(left * 1000f / 100f), alpha);
        }
        DrawMaxPopup();

        switch (source.State)
        {
            case FishingController.FishingState.Charging:
                DrawCastingPowerBar(source.CastingPower, 0f, 1f);
                break;
            case FishingController.FishingState.Biting:
                DrawBiteAlert();
                break;
            case FishingController.FishingState.Minigame:
                DrawBobberBarMinigame();
                break;
            case FishingController.FishingState.Celebration:
                DrawCelebrationBanner();
                break;
        }
    }

    private static readonly Rect MaxTextRect = new(545, 1921, 53, 19);

    // Converts an offset in the art's 64-pixels-per-tile space, measured from the farmer's
    // feet (x right, y down), to GUI coordinates; also returns GUI pixels per art pixel.
    private bool FeetToGui(float rightPx, float downPx, out Vector2 gui, out float pixel)
    {
        gui = default;
        pixel = 0f;
        Camera view = Camera.main;
        if (view == null) return false;
        Vector3 feet = source.FeetPosition;
        Vector3 a = view.WorldToScreenPoint(feet);
        Vector3 b = view.WorldToScreenPoint(feet + Vector3.right);
        pixel = Mathf.Abs(b.x - a.x) / 64f;
        gui = new Vector2(a.x + rightPx * pixel, Screen.height - a.y + downPx * pixel);
        return true;
    }

    // 47x12 frame at 4x, 80 px left of and 176 px above the feet; the fill sits 12 px inside,
    // 164 px wide at full power and 25 px tall.
    private void DrawCastingPowerBar(float power, float bouncePx, float alpha)
    {
        if (!FeetToGui(-80f, -176f + bouncePx, out Vector2 frame, out float px)) return;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTextureWithTexCoords(new Rect(frame.x, frame.y, 188f * px, 48f * px), cursorsTexture, ToUv(CastBarRect));
        Color fill = GetRedToGreenLerpColor(power);
        fill.a = alpha;
        GUI.color = fill;
        GUI.DrawTexture(new Rect(frame.x + 12f * px, frame.y + 12f * px, 164f * Mathf.Clamp01(power) * px, 25f * px),
            Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    // "MAX" rises from above the farmer's head for 800 ms, slowing as it climbs and fading out.
    private void DrawMaxPopup()
    {
        if (maxPopupStart < 0f || Time.time < maxPopupStart) return;
        float t = Time.time - maxPopupStart;
        if (t > 0.8f) { maxPopupStart = -1f; return; }
        float ticks = t * 60f;
        float rise = 4f * ticks - 0.1f * ticks * ticks;  // motion -4 px/tick, acceleration 0.2
        if (!FeetToGui(-32f, -208f - rise, out Vector2 pos, out float px)) return;
        GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - ticks * 0.01f));
        GUI.DrawTextureWithTexCoords(new Rect(pos.x, pos.y, 106f * px, 38f * px), cursorsTexture, ToUv(MaxTextRect));
        GUI.color = Color.white;
    }

    private void DrawBiteAlert()
    {
        if (!source.BiteAlertActive || Camera.main == null) return;
        Vector3 screen = Camera.main.WorldToScreenPoint(source.Position + Vector3.up * 1.55f);
        float pulse = 1f + Mathf.PingPong(Time.time * 6f, 0.25f);
        float w = 15f * pulse;
        float h = 40f * pulse;

        GUI.color = Color.white;
        GUI.DrawTextureWithTexCoords(new Rect(screen.x - w * 0.5f, Screen.height - screen.y - h * 0.5f, w, h),
            cursorsTexture, ToUv(BiteAlertRect));
    }

    private void DrawBobberBarMinigame()
    {
        if (source.Minigame == null) return;

        // Scale matching 4x pixel art
        float scale = 4f;
        float trackW = 37f * scale;  // 148px
        float trackH = 150f * scale; // 600px
        float bubbleW = 52f * scale; // 208px
        float bubbleH = 157f * scale;// 628px

        Vector3 playerScreen = Camera.main != null
            ? Camera.main.WorldToScreenPoint(source.Position)
            : new Vector3(Screen.width * 0.5f, Screen.height * 0.5f);

        bool facesLeft = source.Facing.x < -0.5f;
        float startX = facesLeft
            ? playerScreen.x + 80f
            : playerScreen.x - trackW - 120f;
        startX = Mathf.Clamp(startX, 16f, Screen.width - bubbleW - 20f);
        float startY = Mathf.Clamp(Screen.height - playerScreen.y - trackH * 0.6f, 16f, Screen.height - bubbleH - 16f);

        // 1. Semi-transparent Speech Bubble Backdrop (pointing towards farmer)
        float bubbleX = facesLeft ? startX - 20f : startX - 44f + 20f;
        float bubbleY = startY - 14f;
        Rect bubbleUv = ToUv(BubbleRect);
        if (!facesLeft)
        {
            // Flip bubble horizontally to point to the left/right correctly
            bubbleUv = new Rect(bubbleUv.x + bubbleUv.width, bubbleUv.y, -bubbleUv.width, bubbleUv.height);
        }
        GUI.color = new Color(1f, 1f, 1f, 0.78f);
        GUI.DrawTextureWithTexCoords(new Rect(bubbleX, bubbleY, bubbleW, bubbleH), cursorsTexture, bubbleUv);

        // 2. Track & Fishing Rod Frame
        GUI.color = Color.white;
        GUI.DrawTextureWithTexCoords(new Rect(startX, startY, trackW, trackH), cursorsTexture, ToUv(BgRect));

        // 3. Water Channel inside track: left=17, top=4, width=9, height=138
        float waterX = startX + 17f * scale;
        float waterTopY = startY + 4f * scale;
        float waterW = 9f * scale;
        float waterH = 138f * scale;

        // Green Bobber Catch Bar
        float maxBarTravel = BobberBarMinigame.TrackHeight - source.Minigame.BarHeight;
        float normBarPos = maxBarTravel > 0 ? source.Minigame.BarPos / maxBarTravel : 0f;
        float barUiH = (source.Minigame.BarHeight / BobberBarMinigame.TrackHeight) * waterH;
        float barUiY = waterTopY + (waterH - barUiH) * normBarPos;

        // BobberBar.draw: out of the bar it is White * 0.25 * (round(sin(ms / 100), 2) + 2): 0.25..0.75.
        float alpha = source.Minigame.IsFishInBar ? 1f
            : 0.25f * (Mathf.Round(Mathf.Sin(Time.time * 10f) * 100f) / 100f + 2f);
        GUI.color = new Color(1f, 1f, 1f, alpha);
        float capH = 2f * scale;
        GUI.DrawTextureWithTexCoords(new Rect(waterX, barUiY, waterW, capH), cursorsTexture, ToUv(BarTopRect));
        GUI.DrawTextureWithTexCoords(new Rect(waterX, barUiY + capH, waterW, Mathf.Max(0f, barUiH - capH * 2f)), cursorsTexture, ToUv(BarMidRect));
        GUI.DrawTextureWithTexCoords(new Rect(waterX, barUiY + barUiH - capH, waterW, capH), cursorsTexture, ToUv(BarBotRect));

        // Treasure chest under the fish (BobberBar draws it at a lower layer).
        FishingTreasureHud.Draw(source.Minigame.Treasure, new Rect(waterX, waterTopY, waterW, waterH), cursorsTexture, ToUv);

        // 4. Fish Icon (40x40 px)
        float normFishY = source.Minigame.FishPos / BobberBarMinigame.MaxFishPos;
        float fishSize = 40f;
        float fishUiY = waterTopY + (waterH - fishSize) * normFishY;
        float fishShake = source.Minigame.IsFishInBar ? source.Minigame.ShakeAmount * 3f : 0f;
        float fishUiX = waterX + (waterW - fishSize) * 0.5f + fishShake;

        GUI.color = Color.white;
        Rect fishRect = source.Minigame.Fish.isBossFish ? BossFishRect : FishRect;
        GUI.DrawTextureWithTexCoords(new Rect(fishUiX, fishUiY, fishSize, fishSize), cursorsTexture, ToUv(fishRect));

        // 5. Reel Handle on the fishing rod (rotates when pulling/reeling)
        Vector2 reelPivot = new Vector2(startX + 9f * scale, startY + 129f * scale);
        GUIUtility.RotateAroundPivot(source.Minigame.ReelRotation * Mathf.Rad2Deg, reelPivot);
        GUI.DrawTextureWithTexCoords(new Rect(reelPivot.x - 2f * scale, reelPivot.y - 5f * scale, 5f * scale, 10f * scale),
            cursorsTexture, ToUv(ReelRect));
        GUIUtility.RotateAroundPivot(-source.Minigame.ReelRotation * Mathf.Rad2Deg, reelPivot);

        // 6. Catch progress (BobberBar.draw): staminaRect at (x + 124, y + 4), 16 wide, up to 580 tall at 4x,
        // i.e. source column 31, 4 px wide, rows 1..146, filled from the bottom, no darker lip.
        float meterX = startX + 31f * scale;
        float meterW = 4f * scale;
        float maxGrooveH = 145f * scale;
        float progressH = Mathf.Floor(maxGrooveH * Mathf.Clamp01(source.Minigame.CatchProgress));
        float progressTopY = startY + 1f * scale + (maxGrooveH - progressH);

        GUI.color = GetRedToGreenLerpColor(source.Minigame.CatchProgress);
        GUI.DrawTexture(new Rect(meterX, progressTopY, meterW, progressH), Texture2D.whiteTexture);

        GUI.color = Color.white;
    }

    private void DrawCelebrationBanner()
    {
        if (Event.current.type != EventType.Repaint) return;
        float floatOffset = Mathf.Sin(Time.unscaledTime * 4f) / 16f;
        Vector3 anchor = source.CatchPosition + new Vector3(0.5f, 36f / 64f + floatOffset, 0f);
        Vector3 playerScreen = Camera.main == null
            ? new Vector3(Screen.width * 0.5f, Screen.height * 0.5f)
            : Camera.main.WorldToScreenPoint(anchor);

        const float width = 292f, height = 196f, margin = 12f, statusGap = 8f, statusScale = 1.55f;
        Texture2D font = StardewUiAtlas.FontBold;
        float statusHeight = font != null && !string.IsNullOrEmpty(source.CatchSaveMessage)
            ? Mathf.Ceil(NpcBitmapText.MeasureWrappedHeight(source.CatchSaveMessage, width - 32f, statusScale)) + 22f
            : 0f;
        float above = statusHeight > 0f ? statusHeight + statusGap : 0f;
        float scale = Mathf.Min(1f, Mathf.Min((Screen.width - 2f * margin) / width,
            (Screen.height - 2f * margin) / (height + above)));
        if (scale <= 0f) return;
        float x = Mathf.Clamp(playerScreen.x - width * scale * .5f, margin, Screen.width - width * scale - margin);
        float y = Mathf.Clamp(Screen.height - playerScreen.y - height * scale,
            margin + above * scale, Screen.height - height * scale - margin);
        GUI.depth = -45;
        Matrix4x4 previousMatrix = GUI.matrix;
        Color previousColor = GUI.color;
        GUI.matrix = previousMatrix * Matrix4x4.TRS(new Vector3(Mathf.Round(x), Mathf.Round(y), 0f),
            Quaternion.identity, new Vector3(scale, scale, 1f));
        GUI.color = Color.white;
        try
        {
            GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, width, height), cursorsTexture, ToUv(CatchDialogRect));
            Sprite icon = source.CaughtItem?.GetIcon();
            if (icon != null && icon.texture != null)
            {
                Rect source = icon.rect;
                Texture2D texture = icon.texture;
                // FishingRod.draw places the 64px fish inside the wooden frame built into Cursors.
                GUI.DrawTextureWithTexCoords(new Rect(40f, 72f, 64f, 64f), texture,
                    new Rect(source.x / texture.width, source.y / texture.height,
                        source.width / texture.width, source.height / texture.height));
            }
            if (font == null) return;
            DrawCatchLine(font, new Rect(14f, 14f, 264f, 34f), source.CaughtItem?.displayName, 2.1f);
            int lengthCm = Mathf.RoundToInt(source.CaughtFishSize * 2.54f);
            DrawCatchLine(font, new Rect(139f, 66f, 137f, 32f), "Chiều dài", 1.8f);
            DrawCatchLine(font, new Rect(139f, 102f, 137f, 32f), $"{lengthCm} cm", 2.15f);
            string result = source.TargetFish != null && source.TargetFish.isBossFish ? "Cá huyền thoại!" :
                source.WasNewRecord ? "Kỷ lục mới!" : source.WasPerfectCatch ? "Hoàn hảo!" : null;
            DrawCatchLine(font, new Rect(139f, 149f, 137f, 31f), result, 1.65f);

            if (statusHeight > 0f)
            {
                StardewUiAtlas.DrawTextureBox(new Rect(0f, -above, width, statusHeight),
                    cursorsTexture, new Rect(384, 373, 18, 18), Color.white, 2f, false);
                NpcBitmapText.Draw(font, new Rect(16f, -above + 12f, width - 32f, statusHeight - 16f),
                    source.CatchSaveMessage, statusScale);
            }
        }
        finally
        {
            GUI.matrix = previousMatrix;
            GUI.color = previousColor;
        }
    }

    private static void DrawCatchLine(Texture2D font, Rect bounds, string value, float maxScale)
    {
        if (string.IsNullOrEmpty(value)) return;
        float scale = Mathf.Min(maxScale, (bounds.width - 8f) / Mathf.Max(1f, NpcBitmapText.GetStringWidth(value, 1f)));
        NpcBitmapText.Draw(font, bounds, value, scale, centered: true);
    }

    private static Color GetRedToGreenLerpColor(float power)
    {
        power = Mathf.Clamp01(power);
        float r = power <= 0.5f ? 1f : (1f - power) * 2f;
        float g = Mathf.Min(1f, power * 2f);
        return new Color(r, g, 0f, 1f);
    }

    internal static Rect ToUv(Rect pixelRect)
    {
        const float atlasW = 704f;
        const float atlasH = 2256f;
        return new Rect(
            pixelRect.x / atlasW,
            (atlasH - pixelRect.y - pixelRect.height) / atlasH,
            pixelRect.width / atlasW,
            pixelRect.height / atlasH
        );
    }
}
