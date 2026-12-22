using UnityEngine;

/// <summary>What the fishing HUD reads from the rod; the rod owns the state, the HUD only draws it.</summary>
internal interface IFishingHudSource
{
    FishingController.FishingState State { get; }
    float CastingPower { get; }
    /// <summary>Seconds since the nibble's "!" appeared, or -1.</summary>
    float BiteAlertAge { get; }
    /// <summary>Seconds since the "HIT" popped up, or -1.</summary>
    float HitAge { get; }
    Vector3 BobberPosition { get; }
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
    private SparklingText perfect;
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
        // Screen overlay sprites live on by themselves once started.
        DrawBiteAlert();
        DrawHit();

        switch (source.State)
        {
            case FishingController.FishingState.Charging:
                DrawCastingPowerBar(source.CastingPower, 0f, 1f);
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

    // FishingRod.tickUpdate on a nibble: Cursors (395, 497, 3, 8) at the farmer's standing point less 136 px,
    // scale 5 shrinking 0.01 a tick, rising 0.5 px a tick, alpha -0.02 a tick, shaking 1 px fading by 0.005 a ms.
    private void DrawBiteAlert()
    {
        float age = source.BiteAlertAge;
        if (age < 0f) return;
        float ticks = age * 60f;
        float alpha = 1f - 0.02f * ticks;
        float scale = 5f - 0.01f * ticks;
        if (alpha <= 0f || scale <= 0f) return;
        if (!FeetToGui(0f, -136f - 0.5f * ticks, out Vector2 pos, out float px)) return;
        float shake = Mathf.Max(0f, 1f - 0.005f * age * 1000f);
        pos += new Vector2(Random.Range(-shake, shake), Random.Range(-shake, shake)) * px;
        // Screen overlay sprites are drawn in screen pixels (zoom 1): px stands in for the zoom.
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTextureWithTexCoords(new Rect(pos.x, pos.y, 3f * scale * px, 8f * scale * px), cursorsTexture,
            ToUv(BiteAlertRect));
        GUI.color = Color.white;
    }

    private static readonly Rect HitRect = new(612, 1913, 74, 30);

    // FishingRod.DoFunction on a hooked fish: "HIT" (612, 1913, 74, 30) at the bobber less (140, 160) px, scale 4
    // growing 0.075 a tick less 0.005 a tick, rising 0.1 px a tick, alpha -0.005 a tick; the minigame opens
    // when it ends after 1500 ms.
    private void DrawHit()
    {
        float age = source.HitAge;
        if (age < 0f || age > 1.5f || Camera.main == null) return;
        float t = age * 60f;
        float scale = 4f + 0.075f * t - 0.0025f * t * (t - 1f);
        if (scale <= 0f) return;
        Vector3 a = Camera.main.WorldToScreenPoint(source.BobberPosition);
        Vector3 b = Camera.main.WorldToScreenPoint(source.BobberPosition + Vector3.right);
        float px = Mathf.Abs(b.x - a.x) / 64f;
        var pos = new Vector2(a.x + -140f * px, Screen.height - a.y + (-160f - 0.1f * t) * px);
        GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - 0.005f * t));
        GUI.DrawTextureWithTexCoords(new Rect(pos.x, pos.y, 74f / 4f * scale * px, 30f / 4f * scale * px),
            cursorsTexture, ToUv(HitRect));
        GUI.color = Color.white;
    }

    private static readonly Rect TutorialRect = new(644, 1330, 48, 69);

    // BobberBar.draw, in the original's screen pixels from (xPositionOnScreen, yPositionOnScreen).
    private void DrawBobberBarMinigame()
    {
        BobberBarMinigame game = source.Minigame;
        if (game == null) return;
        // BobberBar.Reposition: 228 px left of the standing point (96 px right of it facing left), 354 px above.
        bool flip = source.Facing.x < -0.5f;
        if (!FeetToGui(flip ? 96f : -228f, -354f, out Vector2 menu, out float px)) return;
        menu.x = Mathf.Clamp(menu.x, 0f, Mathf.Max(0f, Screen.width - 96f * px));
        menu.y = Mathf.Clamp(menu.y, 0f, Mathf.Max(0f, Screen.height - 636f * px));
        Vector2 shake = game.EverythingShake;
        float s = game.Scale;

        // The speech bubble and the rod frame grow from their centres (origin and scale both carry the fade).
        Rect bubbleUv = ToUv(BubbleRect);
        if (flip) bubbleUv = new Rect(bubbleUv.x + bubbleUv.width, bubbleUv.y, -bubbleUv.width, bubbleUv.height);
        Vector2 bubbleAt = menu + (new Vector2((flip ? -44f : -20f) + 104f, -16f + 314f) + shake) * px;
        GUI.color = new Color(1f, 1f, 1f, 0.6f * s);
        GUI.DrawTextureWithTexCoords(new Rect(bubbleAt.x - 104f * s * s * px, bubbleAt.y - 314f * s * s * px,
            208f * s * px, 628f * s * px), cursorsTexture, bubbleUv);
        Vector2 frameAt = menu + (new Vector2(70f, 296f) + shake) * px;
        GUI.color = new Color(1f, 1f, 1f, s);
        GUI.DrawTextureWithTexCoords(new Rect(frameAt.x - 74f * s * s * px, frameAt.y - 296f * s * s * px,
            148f * s * px, 600f * s * px), cursorsTexture, ToUv(BgRect));

        if (s >= 1f)
        {
            // The green bar: white in the bar, else White * 0.25 * (round(sin(ms / 100), 2) + 2).
            float alpha = game.IsFishInBar ? 1f
                : 0.25f * (Mathf.Round(Mathf.Sin(Time.time * 10f) * 100f) / 100f + 2f);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            Vector2 bar = menu + (new Vector2(64f, 12f + (int)game.BarPos) + game.BarShake + shake) * px;
            GUI.DrawTextureWithTexCoords(new Rect(bar.x, bar.y, 36f * px, 8f * px), cursorsTexture, ToUv(BarTopRect));
            GUI.DrawTextureWithTexCoords(new Rect(bar.x, bar.y + 8f * px, 36f * px, (game.BarHeight - 16f) * px),
                cursorsTexture, ToUv(BarMidRect));
            GUI.DrawTextureWithTexCoords(new Rect(bar.x, bar.y + (game.BarHeight - 8f) * px, 36f * px, 8f * px),
                cursorsTexture, ToUv(BarBotRect));

            // Catch progress: 16 px wide at (x + 124, y + 4), up to 580 px tall, red to green.
            float progress = Mathf.Clamp01(game.CatchProgress);
            GUI.color = GetRedToGreenLerpColor(progress);
            GUI.DrawTexture(new Rect(menu.x + 124f * px, menu.y + (4f + (int)(580f * (1f - progress))) * px,
                16f * px, (int)(580f * progress) * px), Texture2D.whiteTexture);

            // The reel handle: (257, 1990, 5, 10) at (x + 18, y + 514), origin (2, 10), scale 4.
            GUI.color = Color.white;
            Vector2 reel = menu + (new Vector2(18f, 514f) + shake) * px;
            Matrix4x4 before = GUI.matrix;
            GUIUtility.RotateAroundPivot(game.ReelRotation * Mathf.Rad2Deg, reel);
            GUI.DrawTextureWithTexCoords(new Rect(reel.x - 8f * px, reel.y - 40f * px, 20f * px, 40f * px),
                cursorsTexture, ToUv(ReelRect));
            GUI.matrix = before;

            FishingTreasureHud.Draw(game.Treasure, menu, px, shake, cursorsTexture, ToUv);

            // The fish (a legendary has its own icon), origin (10, 10), scale 2.
            Vector2 fish = menu + (new Vector2(82f, 36f + game.FishPos) + game.FishShake + shake) * px;
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(new Rect(fish.x - 20f * px, fish.y - 20f * px, 40f * px, 40f * px),
                cursorsTexture, ToUv(game.BossFish ? BossFishRect : FishRect));

            // SparklingText "Perfect!" (yellow) at (x - 16, y - 64) for 1500 ms.
            if (game.SparkleMs <= 0f) perfect = null;
            else if (Event.current.type == EventType.Repaint)
            {
                perfect ??= new SparklingText("Hoàn hảo!", new Color(1f, 1f, 0f), Color.white, 1500f);
                Matrix4x4 matrix = GUI.matrix;
                GUI.matrix = matrix * Matrix4x4.TRS(menu + new Vector2(-16f, -64f) * px, Quaternion.identity, new Vector3(px, px, 1f));
                perfect.Draw(Vector2.zero);
                GUI.matrix = matrix;
                perfect.Advance(Time.deltaTime * 60f);
            }
        }
        // The first fish ever: the "hold the button" picture beside the bar.
        if (game.FirstCatch)
        {
            GUI.color = Color.white;
            Vector2 tip = menu + new Vector2(flip ? 96f + 64f + 8f : -200f, 192f) * px;
            GUI.DrawTextureWithTexCoords(new Rect(tip.x, tip.y, 192f * px, 276f * px), cursorsTexture, ToUv(TutorialRect));
        }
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
