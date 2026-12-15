using System;
using UnityEngine;

/// <summary>
/// The treasure chest inside the fishing minigame (BobberBar.treasure*), stepped with the bar's 60 Hz ticks:
/// it pops up after one to three seconds on the side of the track away from the bar, fills 0.0135 a tick while
/// the bar covers it, drains 0.01 a tick when it does not, and shrinks away once caught. Positions are the
/// minigame's track pixels (treasurePosition, like the fish's bobberPosition).
/// </summary>
public sealed class FishingTreasureChest
{
    private float appearTimer;

    public FishingTreasureChest(System.Random random = null)
    {
        appearTimer = (random ?? new System.Random()).Next(1000, 3000);
    }

    /// <summary>Raised once when the chest pops into the track ("dwop").</summary>
    public event Action Appeared;
    /// <summary>Raised once when the chest is reeled in ("newArtifact").</summary>
    public event Action Collected;

    public bool IsVisible => appearTimer <= 0f && Scale > 0f;
    public float Position { get; private set; }
    public float Scale { get; private set; }
    /// <summary>0-1 fill of the chest's orange progress bar.</summary>
    public float CatchLevel { get; private set; }
    public bool IsCaught { get; private set; }
    public bool IsUnderBar { get; private set; }
    public Vector2 Shake { get; private set; }

    /// <summary>One tick of BobberBar.update; returns whether the bar covers the chest (its local "flag").</summary>
    internal bool Tick(int elapsedMs, float barPos, float barHeight, System.Random random)
    {
        float before = appearTimer;
        appearTimer -= elapsedMs;
        if (appearTimer > 0f) return false;
        if (Scale < 1f && !IsCaught)
        {
            if (before > 0f)
            {
                Position = barPos > 274f ? random.Next(8, (int)barPos - 20)
                    : random.Next(Math.Min(528, (int)barPos + (int)barHeight), 500);
                Appeared?.Invoke();
            }
            Scale = Mathf.Min(1f, Scale + 0.1f);
        }
        IsUnderBar = Position + 12f <= barPos - 32f + barHeight && Position - 16f >= barPos - 32f;
        if (IsUnderBar && !IsCaught)
        {
            CatchLevel += 0.0135f;
            Shake = new Vector2(random.Next(-2, 3), random.Next(-2, 3));
            if (CatchLevel >= 1f)
            {
                IsCaught = true;
                Collected?.Invoke();
            }
        }
        else if (IsCaught)
        {
            Scale = Mathf.Max(0f, Scale - 0.1f);
        }
        else
        {
            Shake = Vector2.zero;
            CatchLevel = Mathf.Max(0f, CatchLevel - 0.01f);
        }
        return IsUnderBar;
    }
}
