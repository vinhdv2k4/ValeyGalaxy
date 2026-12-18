using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using NpcSchedules;
using UnityEngine;

/// <summary>
/// The villagers' days for this farmer: the shared rules (NpcScheduleRules, NpcPathMaps) fed with the schedule
/// files, the clock and the online save.
/// </summary>
internal static class NpcSchedule
{
    /// <summary>An entry of Data/animationDescriptions: the opening, repeated and closing frames, 100 ms each.</summary>
    internal sealed class Animation
    {
        internal int[] Intro, Loop, Outro;
        /// <summary>The line said meanwhile; "silent" is no talk at all.</summary>
        internal bool Silent;
        /// <summary>drawOffset in the original's pixels, y down.</summary>
        internal Vector2 Offset;
    }

    private static NpcPathWorld world;
    private static Dictionary<string, Animation> animations;

    internal static NpcPathWorld World =>
        world ??= new NpcPathWorld(Resources.Load<TextAsset>("Data/NpcPathMaps")?.text ?? string.Empty);

    internal static Animation AnimationOf(string behavior)
    {
        if (animations == null) LoadAnimations();
        return behavior != null && animations.TryGetValue(behavior, out Animation animation) ? animation : null;
    }

    private static void LoadAnimations()
    {
        animations = new Dictionary<string, Animation>(StringComparer.Ordinal);
        TextAsset source = Resources.Load<NpcCatalog>("NpcCatalog")?.animationDescriptions;
        if (source == null) return;
        foreach (var entry in JsonConvert.DeserializeObject<Dictionary<string, string>>(source.text))
        {
            string[] parts = entry.Value.Split('/');
            if (parts.Length < 3) continue;
            var animation = new Animation
            {
                Intro = Frames(parts[0]), Loop = Frames(parts[1]), Outro = Frames(parts[2]),
                Silent = parts.Length > 3 && parts[3] == "silent"
            };
            for (int i = 4; i < parts.Length; i++)
            {
                string[] words = parts[i].Split(' ');
                if (words.Length == 3 && words[0] == "offset" && int.TryParse(words[1], out int x) &&
                    int.TryParse(words[2], out int y)) animation.Offset = new Vector2(x, y);
            }
            // reallyDoAnimationAtEndOfScheduleRoute, playSleepingAnimation.
            if (entry.Key == "penny_dishes") animation.Offset = new Vector2(0f, 16f);
            else if (entry.Key.EndsWith("_sleep", StringComparison.Ordinal))
                animation.Offset = new Vector2(0f, entry.Key == "sebastian_sleep" ? 12f : -4f);
            animations[entry.Key] = animation;
        }
    }

    private static int[] Frames(string source)
    {
        var frames = new List<int>();
        foreach (string part in source.Split(' '))
            if (int.TryParse(part, out int frame) && frame >= 0) frames.Add(frame);
        return frames.ToArray();
    }

    /// <summary>The villager's day from this morning's friendships and repairs.</summary>
    internal static NpcDayPlan Plan(NpcDefinition npc, FarmDayClock clock, OnlineGameState online)
    {
        Dictionary<string, string> entries = null;
        if (npc.schedule != null)
            try { entries = JsonConvert.DeserializeObject<Dictionary<string, string>>(npc.schedule.text); }
            catch (JsonException error) { Debug.LogWarning($"[NPC] Invalid schedule {npc.schedule.name}: {error.Message}"); }
        var milestones = online != null ? online.Snapshot?.milestones : null;
        return NpcScheduleRules.Plan(npc.name, entries, new NpcScheduleDay
        {
            AbsoluteDay = clock.Day,
            Raining = clock.IsRainingToday,
            Friendship = name => online != null ? online.GetNpcFriendshipPoints(name) : 0,
            Flag = flag => flag == "ccVault" ? DesertBus.IsRunning : milestones?.HasSeen(flag) == true,
            CommunityCenterOpen = milestones?.HasSeen("community_opening") == true
        }, World, behavior => AnimationOf(behavior) != null);
    }

    /// <summary>What the morning's choice depends on: another value during the day (a late answer) loads it again.</summary>
    internal static int MorningKey(FarmDayClock clock, OnlineGameState online) =>
        clock.Day * 8 + (clock.IsRainingToday ? 1 : 0) + (DesertBus.IsRunning ? 2 : 0) +
        (online != null && online.Snapshot?.milestones?.HasSeen("community_opening") == true ? 4 : 0);

    /// <summary>
    /// The map a place of the schedules is drawn on: on winter 15-17 the Beach is the Night Market
    /// (Game1.warpCharacter).
    /// </summary>
    internal static string ShownMap(string map, FarmDayClock clock) =>
        map == "Beach" && clock.CurrentSeason == "winter" && clock.Date.DayOfSeason is >= 15 and <= 17
            ? "Beach-NightMarket" : map;
}
