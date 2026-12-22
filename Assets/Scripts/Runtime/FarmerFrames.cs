using System.Collections.Generic;

/// <summary>FarmerSprite.AnimationFrame: a frame of the farmer sheet, how long it stays and how it is drawn.</summary>
internal readonly struct FarmerFrame
{
    internal readonly int Index, Milliseconds;
    /// <summary>positionOffset and xOffset, in source pixels (y down).</summary>
    internal readonly int Y, X;
    internal readonly bool SecondaryArm, Flip;

    internal FarmerFrame(int index, int milliseconds = 0, int y = 0, bool secondaryArm = false, bool flip = false, int x = 0)
    {
        Index = index;
        Milliseconds = milliseconds;
        Y = y;
        X = x;
        SecondaryArm = secondaryArm;
        Flip = flip;
    }

    /// <summary>FarmerSprite.animateOnce: a frame ends once 16.6667 ms ticks have passed its time (a frame of 0 ms lasts one).</summary>
    internal int Ticks => System.Math.Max(1, (Milliseconds * 60 + 999) / 1000);

    internal FarmerFrame Lasting(int milliseconds) => new(Index, milliseconds, Y, SecondaryArm, Flip, X);
    internal FarmerFrame With(bool secondaryArm, bool flip) => new(Index, Milliseconds, Y, secondaryArm, flip, X);
}

/// <summary>
/// FarmerSprite.getAnimationFromIndex and FarmerRenderer's feature offsets. Directions are the original's:
/// 0 up, 1 right, 2 down, 3 left (the right side's frames, flipped).
/// </summary>
internal static class FarmerFrames
{
    /// <summary>FarmerRenderer.featureYOffsetPerFrame: how much lower than the frame's top the head and clothes are, in source pixels.</summary>
    private static readonly int[] FeatureYs =
    {
        1, 2, 2, 0, 5, 6, 1, 2, 2, 1, 0, 2, 0, 1, 1, 0, 2, 2, 3, 3, 2, 2, 1, 1, 0, 0, 2, 2, 4, 4,
        0, 0, 1, 2, 1, 1, 1, 1, 0, 0, 1, 1, 1, 0, 0, -2, -1, 1, 1, 0, -1, -2, -1, -1, 5, 4, 0, 0, 3, 2,
        -1, 0, 4, 2, 0, 0, 2, 1, 0, -1, 1, -2, 0, 0, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 1, -1, -1, -1, -1, 1,
        1, 0, 0, 0, 0, 4, 1, 0, 1, 2, 1, 0, 1, 0, 1, 2, -3, -4, -1, 0, 0, 2, 1, -4, -1, 0, 0, -3, 0, 0,
        -1, 0, 0, 2, 1, 1
    };

    internal static int FeatureY(int frame) => frame >= 0 && frame < FeatureYs.Length ? FeatureYs[frame] : 0;

    /// <summary>FarmerRenderer.featureXOffsetPerFrame.</summary>
    internal static int FeatureX(int frame) => frame switch
    {
        48 or 59 or 72 or 73 or 106 or 117 => -1,
        101 => 4,
        _ => 0
    };

    private static readonly Dictionary<(int Animation, int Direction, bool Carrying), FarmerFrame[]> cache = new();

    private const int WalkKey = -1, RunKey = -2;

    internal static FarmerFrame Standing(int direction, bool carrying) =>
        new(direction == 0 ? 12 : direction == 2 ? 0 : 6, 100, 0, carrying, direction == 3);

    /// <summary>Animations 0, 8, 16, 24 and 96-120.</summary>
    internal static FarmerFrame[] Walk(int direction, bool carrying) => Cached(WalkKey, direction, carrying, () =>
    {
        int still = direction == 0 ? 12 : direction == 2 ? 0 : 6;
        return new FarmerFrame[] { new(still + 1, 200), new(still, 200), new(still + 2, 200), new(still, 200) };
    });

    /// <summary>Animations 32, 40, 48, 56 and 128-152. A step is heard as frames 0 and 4 begin.</summary>
    internal static FarmerFrame[] Run(int direction, bool carrying) => Cached(RunKey, direction, carrying, () => direction switch
    {
        0 => new FarmerFrame[] { new(12, 90), new(13, 60, -2), new(22, 120, -3), new(13, 60, -2), new(12, 90), new(14, 60, -2), new(23, 120, -3), new(14, 60, -2) },
        2 => new FarmerFrame[] { new(0, 90), new(1, 60, -2), new(18, 120, -4), new(1, 60, -2), new(0, 90), new(2, 60, -2), new(19, 120, -4), new(2, 60, -2) },
        _ => new FarmerFrame[] { new(6, 80), new(6, 10, -1), new(20, 140, -2), new(11, 100), new(6, 80), new(6, 10, -1), new(21, 140, -2), new(17, 100) }
    });

    private static FarmerFrame[] Cached(int animation, int direction, bool carrying, System.Func<FarmerFrame[]> make)
    {
        if (cache.TryGetValue((animation, direction, carrying), out var frames)) return frames;
        frames = make();
        if (carrying || direction == 3)
            for (int i = 0; i < frames.Length; i++)
                frames[i] = frames[i].With(carrying || frames[i].SecondaryArm, direction == 3 || frames[i].Flip);
        return cache[(animation, direction, carrying)] = frames;
    }

    /// <summary>
    /// The frames of an action. SwordSwipe's last frame (two swing intervals) and the holding poses are
    /// lengthened by the caller.
    /// </summary>
    internal static FarmerFrame[] Of(FarmerAnimationAction action, int direction) =>
        Cached((int)action, direction, false, () => Make(action, direction));

    private static FarmerFrame[] Make(FarmerAnimationAction action, int direction)
    {
        bool up = direction == 0, down = direction == 2;
        switch (action)
        {
            // 64, 72, 80, 88: the frame the farmer stands in.
            case FarmerAnimationAction.Grab: return Each(100, up ? 12 : down ? 0 : 6);
            // 160 down, 168 right, 176 up, 184 left. The fourth frame lasts 30 ms more per Farmer.toolPower.
            case FarmerAnimationAction.Tool:
                return down ? List((66, 150), (67, 40), (68, 40), (69, 170), (70, 75))
                    : up ? List((36, 100), (37, 40), (38, 40), (63, 220), (62, 75))
                    : List((48, 100), (49, 40), (50, 40), (51, 220), (52, 75));
            // 164 down, 172 right, 180 up, 188 left.
            case FarmerAnimationAction.Watering:
                return down ? List((54, 0), (54, 75), (55, 100), (25, 500))
                    : LastSecondary(up ? List((62, 0), (62, 75), (63, 100), (46, 500)) : List((58, 0), (58, 75), (59, 100), (45, 500)));
            // 192-198.
            case FarmerAnimationAction.ToolChoose: return Each(500, up ? 15 : down ? 3 : 9);
            // 200-212 have no case of their own: the frames of a crop reaped are used.
            case FarmerAnimationAction.SeedThrow:
            case FarmerAnimationAction.Harvest:
            {
                // 279 up, 280 right, 281 down, 282 left (whose fourth step is twice as long).
                int first = up ? 62 : down ? 54 : 58;
                return List((first, 0), (first, 100), (first + 1, 100), (first + 2, 100), (first + 3, direction == 3 ? 200 : 100), (first + 3, 0));
            }
            // 216. The Stardrop's frame 84 lasts 1000 ms (FarmerEatingSequence).
            case FarmerAnimationAction.Eat:
                return List((0, 0), (84, 250), (85, 400), (86, 1), (86, 400), (87, 250), (88, 250), (87, 250), (88, 250), (87, 250), (0, 250));
            // 224.
            case FarmerAnimationAction.Sick: return Each(350, 104, 105, 104, 105, 104, 105, 104, 105);
            // 232 down, 240 right, 248 up, 256 left.
            case FarmerAnimationAction.SwordSwipe:
            {
                int first = up ? 36 : down ? 24 : 30;
                return Secondary(List((first, 55), (first + 1, 45), (first + 2, 25), (first + 3, 25), (first + 4, 25), (first + 5, 100)));
            }
            // 272 down, 274 right, 276 up, 278 left: a dagger's stab, timed by the weapon.
            case FarmerAnimationAction.Punch:
                return up ? Secondary(Each(100, 40, 38)) : down ? Secondary(Each(100, 25, 27)) : Each(100, 34, 33);
            // 283-286 and 287-290.
            case FarmerAnimationAction.Shear: return up ? Each(400, 82, 83, 82, 83) : down ? Each(400, 78, 79, 78, 79) : Each(400, 80, 81, 80, 81);
            case FarmerAnimationAction.Milk: return up ? Each(400, 62, 63, 62, 63) : down ? Each(400, 54, 55, 54, 55) : Each(400, 58, 59, 58, 59);
            // 291, 292, 293.
            case FarmerAnimationAction.Tired: return Each(1500, 16);
            case FarmerAnimationAction.Tired2: return Each(500, 16, 0, 16, 0);
            case FarmerAnimationAction.PassOutTired:
                return List((16, 1000), (0, 500), (16, 1000), (4, 200), (5, 2000), (5, 2000), (5, 2000));
            // 294.
            case FarmerAnimationAction.Drink:
                return List((0, 1), (90, 250), (91, 150), (92, 250), (93, 200), (92, 250), (93, 200), (92, 250), (93, 200), (91, 250), (90, 50));
            // 295 up, 296 right, 297 down, 298 left.
            case FarmerAnimationAction.Fishing:
                return down ? List((66, 100), (67, 40), (68, 40), (69, 80), (70, 200))
                    : up ? List((76, 100), (38, 40), (63, 40), (62, 80), (63, 200))
                    : List((48, 100), (49, 40), (50, 40), (51, 80), (52, 200));
            // 299-302.
            case FarmerAnimationAction.FishingDone: return Each(5000, up ? 76 : down ? 74 : 72);
            // 303: always turned over.
            case FarmerAnimationAction.Pan:
            {
                var pan = new FarmerFrame[15];
                for (int i = 0; i < pan.Length; i++)
                    pan[i] = new FarmerFrame(i % 4 == 1 ? 124 : i % 4 == 3 ? 125 : 123, i == pan.Length - 1 ? 500 : 150, flip: true);
                return pan;
            }
            // Slingshot.beginUsing.
            case FarmerAnimationAction.Slingshot: return Each(5000, up ? 44 : down ? 42 : 43);
            // Object.performUseAction (911).
            case FarmerAnimationAction.HorseFlute:
            {
                var flute = List((98, 400), (99, 200), (100, 200), (99, 200), (98, 400), (99, 200));
                for (int i = 0; i < flute.Length; i++) flute[i] = flute[i].With(false, true);
                return flute;
            }
            case FarmerAnimationAction.ShowHoldingEdible: return Each(5000, 84);
            case FarmerAnimationAction.Cheer: return Each(800, 97);
            // Farmer.holdUpItemThenMessage: 57 at once, 2500 ms with the item, 500 ms more.
            case FarmerAnimationAction.ReceiveReward: return List((57, 0), (57, 2500), (57, 500));
            default: return Each(100, up ? 12 : down ? 0 : 6);
        }
    }

    private static FarmerFrame[] List(params (int Index, int Milliseconds)[] steps)
    {
        var frames = new FarmerFrame[steps.Length];
        for (int i = 0; i < steps.Length; i++) frames[i] = new FarmerFrame(steps[i].Index, steps[i].Milliseconds);
        return frames;
    }

    private static FarmerFrame[] Each(int milliseconds, params int[] indices)
    {
        var frames = new FarmerFrame[indices.Length];
        for (int i = 0; i < indices.Length; i++) frames[i] = new FarmerFrame(indices[i], milliseconds);
        return frames;
    }

    private static FarmerFrame[] Secondary(FarmerFrame[] frames)
    {
        for (int i = 0; i < frames.Length; i++) frames[i] = frames[i].With(true, false);
        return frames;
    }

    private static FarmerFrame[] LastSecondary(FarmerFrame[] frames)
    {
        frames[^1] = frames[^1].With(true, false);
        return frames;
    }

    /// <summary>How long the frames last, in whole ticks.</summary>
    internal static float Seconds(FarmerFrame[] frames) => StartOf(frames, frames.Length);

    /// <summary>When frame <paramref name="index"/> begins, in seconds from the start.</summary>
    internal static float StartOf(FarmerFrame[] frames, int index)
    {
        int ticks = 0;
        for (int i = 0; i < index && i < frames.Length; i++) ticks += frames[i].Ticks;
        return ticks / 60f;
    }

    /// <summary>Which frame shows <paramref name="seconds"/> into the list (the last one after its end).</summary>
    internal static int IndexAt(FarmerFrame[] frames, float seconds)
    {
        int left = (int)(seconds * 60f + 0.001f);
        for (int i = 0; i < frames.Length - 1; i++)
        {
            left -= frames[i].Ticks;
            if (left < 0) return i;
        }
        return frames.Length - 1;
    }

    /// <summary>A copy with frame <paramref name="index"/> lasting <paramref name="milliseconds"/>.</summary>
    internal static FarmerFrame[] With(FarmerFrame[] frames, int index, int milliseconds)
    {
        var copy = (FarmerFrame[])frames.Clone();
        copy[index] = copy[index].Lasting(milliseconds);
        return copy;
    }

    /// <summary>The frames an event names ("showFrame", "animate"): each for the same time.</summary>
    internal static FarmerFrame[] Loop(int[] indices, float seconds, bool flip = false, bool secondaryArm = false)
    {
        FarmerFrame[] frames = Each((int)(seconds * 1000f), indices);
        if (flip || secondaryArm)
            for (int i = 0; i < frames.Length; i++) frames[i] = frames[i].With(secondaryArm, flip);
        return frames;
    }
}
