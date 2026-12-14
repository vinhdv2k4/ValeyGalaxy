using System;
using UnityEngine;

/// <summary>
/// The treasure chest inside the fishing minigame (BobberBar.treasure*): it pops up after one to
/// three seconds away from the bar, fills while the bar covers it and drains when it does not.
/// Stardew's per-frame steps (60 fps) are expressed per second. Positions use the minigame's
/// track units, where the fish also lives.
/// </summary>
public sealed class FishingTreasureChest
{
    private const float CatchPerSecond = 0.0135f * 60f;
    private const float DrainPerSecond = 0.01f * 60f;
    private const float ScalePerSecond = 0.1f * 60f;
    private const float IconCenter = 10f;

    private readonly System.Random random;
    private float appearTimer;

    public FishingTreasureChest(System.Random random = null)
    {
        this.random = random ?? new System.Random();
        appearTimer = this.random.Next(1000, 3000) / 1000f;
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

    public void Update(float dt, float barPos, float barHeight, float trackHeight)
    {
        if (appearTimer > 0f)
        {
            appearTimer -= dt;
            if (appearTimer > 0f) return;
            // It appears on the side of the track away from the bar.
            Position = barPos > trackHeight / 2f
                ? random.Next(8, Math.Max(9, (int)barPos - 20))
                : random.Next(Math.Min(500, (int)(barPos + barHeight)), 500 + 1);
            Position = Mathf.Min(Position, BobberBarMinigame.MaxFishPos);
            Appeared?.Invoke();
        }

        if (!IsCaught && Scale < 1f) Scale = Mathf.Min(1f, Scale + ScalePerSecond * dt);
        float center = Position + IconCenter;
        IsUnderBar = center >= barPos && center <= barPos + barHeight;

        if (IsCaught)
        {
            Scale = Mathf.Max(0f, Scale - ScalePerSecond * dt);
            Shake = Vector2.zero;
        }
        else if (IsUnderBar)
        {
            CatchLevel += CatchPerSecond * dt;
            Shake = new Vector2(random.Next(-2, 3), random.Next(-2, 3));
            if (CatchLevel >= 1f)
            {
                CatchLevel = 1f;
                IsCaught = true;
                Collected?.Invoke();
            }
        }
        else
        {
            Shake = Vector2.zero;
            CatchLevel = Mathf.Max(0f, CatchLevel - DrainPerSecond * dt);
        }
    }
}
