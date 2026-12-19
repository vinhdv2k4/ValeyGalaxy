using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// MoneyDial of the shipping summary: seven digits that count up to a total 60 times a second, with gold sparkles
/// on the way, a shine that runs over the digits at the end and a wobble from a million up.
/// </summary>
internal sealed class NightMoneyDial
{
    private const int Digits = 7;
    private static readonly Color Maroon = new(128 / 255f, 0f, 0f), Gold = new(1f, 215 / 255f, 0f);

    private readonly bool sounds;
    private readonly List<(int Row, Vector2 Offset, float BornAt)> sparkles = new();
    private long value, target, speed, made;
    private int soundTimer;
    private float pending, shine;

    internal NightMoneyDial(bool sounds) => this.sounds = sounds;

    /// <summary>The row appears: the dial starts again from 0 toward <paramref name="total"/>.</summary>
    internal void Start(long total)
    {
        value = made = 0;
        target = total;
        speed = total / 100;
        soundTimer = SoundTicks;
        pending = shine = 0f;
        sparkles.Clear();
    }

    private int SoundTicks => (int)System.Math.Max(6, 100 / (speed + 1));

    internal void Update(float seconds)
    {
        // A long hitch must not run hundreds of steps at once.
        pending = Mathf.Min(pending + seconds * 60f, 30f);
        for (; pending >= 1f; pending--) Tick();
    }

    private void Tick()
    {
        for (int i = sparkles.Count - 1; i >= 0; i--)
            if (Time.unscaledTime - sparkles[i].BornAt >= 0.8f) sparkles.RemoveAt(i);
        if (shine > 0f && value == target) shine -= 1000f / 60f;
        if (made > 0)
        {
            made -= (speed / 2 + 1) * (sparkles.Count == 0 ? 100 : 1);
            if (made <= 0) shine = Digits * 60f;
        }
        if (value == target) return;
        value += speed + 1;
        if (value < target) made += speed;
        soundTimer--;
        if (target - value <= speed + 1) value = target;
        if (soundTimer > 0) return;
        if (sounds && value < target) GameAudio.Play("moneyDial");
        soundTimer = SoundTicks;
        if (value < target && Random.value < 0.4f)
            sparkles.Add((Random.Range(10, 12), new Vector2(Random.Range(30, 190), Random.Range(-32, 48)), Time.unscaledTime));
    }

    internal void Draw(Vector2 position)
    {
        if (Event.current.type != EventType.Repaint) return;
        // TemporaryAnimatedSprite(row, position, Color.Gold): 8 frames of 100 ms, 64 px each, ten to a row.
        Texture2D sheet = SheetAnimation.Sheet;
        if (sheet != null)
        {
            Color previous = GUI.color;
            GUI.color = Gold;
            foreach (var (row, offset, bornAt) in sparkles)
            {
                int frame = Mathf.Clamp((int)((Time.unscaledTime - bornAt) / 0.1f), 0, 7);
                GUI.DrawTextureWithTexCoords(new Rect(position + offset, new Vector2(64f, 64f)), sheet,
                    StardewUiAtlas.ToUv(new Rect(frame * 64, row * 64, 64, 64), sheet.width, sheet.height));
            }
            GUI.color = previous;
        }
        long place = 1_000_000;
        bool started = false;
        for (int index = 0; index < Digits; index++, place /= 10)
        {
            int digit = (int)(value / place % 10);
            if (digit > 0 || index == Digits - 1) started = true;
            if (!started) continue;
            float wobble = value < 1_000_000 ? 0f
                : Mathf.Sin(Time.unscaledTime * 1000f / 100.53097f + index) * (value / 1_000_000);
            float scale = shine > 0f && (int)shine / 60 == Digits - index ? 4.3f : 4f;
            StardewUiAtlas.DrawCursorsSprite(new Rect(position.x + index * 24f, position.y + wobble, 5f * scale, 8f * scale),
                new Rect(286, 502 - digit * 8, 5, 8), Maroon);
        }
    }
}
