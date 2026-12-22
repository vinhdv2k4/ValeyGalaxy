using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// MoneyDial and DayTimeMoneyBox.drawMoneyBox: the wooden money counter, whose eight digits roll to the
/// farmer's money, with gold sparkles while it rises and coins flying off while it falls, a shine over the
/// digits at the end, and a shake for a big gain or when there is not enough money. The HUD and the menus
/// that redraw the counter share this one dial.
/// </summary>
internal static class MoneyDial
{
    private const int Digits = 8;
    private static readonly Color Maroon = new(128f / 255f, 0f, 0f), Gold = new(1f, 215f / 255f, 0f);

    private static readonly List<HudSprite> sprites = new();
    private static int value = int.MinValue, target, speed, soundTimer, accumulator, menuFrame = -10;
    private static float shineMs, shakeMs, pending;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        value = int.MinValue;
        menuFrame = -10;
        accumulator = 0;
        shineMs = shakeMs = pending = 0f;
        sprites.Clear();
    }

    /// <summary>dayTimeMoneyBox.moneyShakeTimer: 1000 when a purchase costs too much (600 at the bundles).</summary>
    internal static void Shake(float milliseconds = 1000f) => shakeMs = milliseconds;

    /// <summary>One frame; the first money seen is shown at once.</summary>
    internal static void Update(int money, float seconds)
    {
        // A menu that counts orders the server has not answered yet names its own amount (see Draw).
        if (Time.frameCount - menuFrame > 1) SetTarget(money);
        if (value == int.MinValue) value = target;
        foreach (HudSprite sprite in sprites.ToArray())
            if (!sprite.Advance(seconds)) sprites.Remove(sprite);
        if (shakeMs > 0f) shakeMs -= seconds * 1000f;
        pending = Mathf.Min(pending + seconds * 60f, 10f);
        for (; pending >= 1f; pending--) Tick();
    }

    private static int SoundTicks => Mathf.Max(6, 100 / (Mathf.Abs(speed) + 1));

    private static void SetTarget(int money)
    {
        money = Mathf.Max(0, money);
        if (money == target && value != int.MinValue) return;
        target = money;
        if (value == int.MinValue) return;
        speed = (target - value) / 100;
        soundTimer = SoundTicks;
    }

    private static void Tick()
    {
        if (shineMs > 0f && value == target) shineMs -= 1000f / 60f;
        if (accumulator > 0)
        {
            accumulator -= (Mathf.Abs(speed / 2) + 1) * (sprites.Count == 0 ? 100 : 1);
            if (accumulator <= 0) shineMs = Digits * 60f;
        }
        if (accumulator > 2000) shakeMs = 100f;
        if (value == target) return;
        value += speed + (value < target ? 1 : -1);
        if (value < target) accumulator += Mathf.Abs(speed);
        soundTimer--;
        if (Mathf.Abs(target - value) <= speed + 1 ||
            speed != 0 && System.Math.Sign(target - value) != System.Math.Sign(speed)) value = target;
        if (soundTimer > 0) return;
        // playDefaultSound: only while the money rises.
        if (value < target) GameAudio.Play("moneyDial");
        soundTimer = SoundTicks;
        if (Random.value >= 0.4f) return;
        if (target > value) sprites.Add(HudSprite.Sparkle(new Vector2(Random.Range(30, 190), Random.Range(-32, 48)), Gold));
        else if (target < value)
            sprites.Add(new HudSprite(StardewUiAtlas.Cursors, new Rect(356, 449, 1, 1),
                new Vector2(Random.Range(0, 160), Random.Range(-32, 32)), Random.Range(1, 3) * 4f)
            {
                Motion = new Vector2(Random.Range(-30, 40) / 10f, Random.Range(-30, -5) / 10f),
                Acceleration = new Vector2(0f, 0.25f), AlphaFade = 0.01f, ScaleChange = -0.001f
            });
    }

    /// <summary>The counter with its corner at <paramref name="position"/>, rolling to <paramref name="money"/>.</summary>
    internal static void Draw(Vector2 position, long money, float scale)
    {
        if (DayTimeHud.IsPresent)
        {
            menuFrame = Time.frameCount;
            SetTarget((int)System.Math.Min(money, 99_999_999));
        }
        else value = target = (int)System.Math.Clamp(money, 0, 99_999_999);
        Draw(position, scale);
    }

    internal static void Draw(Vector2 position, float scale)
    {
        if (Event.current.type != EventType.Repaint) return;
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = previous * Matrix4x4.TRS(position, Quaternion.identity, new Vector3(scale / 4f, scale / 4f, 1f));
        // The box and its digits shake apart from each other.
        Vector2 box = ShakeOffset(), digits = new Vector2(40f, 24f) + ShakeOffset();
        StardewUiAtlas.DrawCursorsSprite(new Rect(box.x, box.y, 260f, 68f), new Rect(340, 472, 65, 17));
        foreach (HudSprite sprite in sprites) sprite.Draw(digits);
        int place = 10_000_000;
        bool started = false;
        for (int index = 0; index < Digits; index++, place /= 10)
        {
            int digit = Mathf.Max(0, value) / place % 10;
            if (digit > 0 || index == Digits - 1) started = true;
            if (!started) continue;
            float size = (int)shineMs / 60 == Digits - index ? 4.3f : 4f;
            StardewUiAtlas.DrawCursorsSprite(new Rect(digits.x + index * 24f, digits.y, 5f * size, 8f * size),
                new Rect(286, 502 - digit * 8, 5, 8), new Color(Maroon.r, Maroon.g, Maroon.b, GUI.color.a));
        }
        GUI.matrix = previous;
    }

    private static Vector2 ShakeOffset() => shakeMs > 0f ? new Vector2(Random.Range(-3, 4), Random.Range(-3, 4)) : Vector2.zero;
}
