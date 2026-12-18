using System.Collections.Concurrent;
using System.Text.Json;
using NpcSchedules;

/// <summary>
/// Where the villagers can be on a day, from the same schedules and routes the game walks them along
/// (NpcSchedules, shared with the client). The clock and the walking run on the client, so the server only asks
/// whether a villager's day takes them through the map the farmer stands on: nobody can be given a present from
/// the other end of the valley, and no honest farmer is turned away for a few seconds' difference.
/// </summary>
internal static class NpcWhereabouts
{
    private static readonly string Data = Path.Combine(AppContext.BaseDirectory, "ContentData");
    private static readonly Lazy<NpcPathWorld> World = new(() => new NpcPathWorld(File.ReadAllText(Path.Combine(Data, "NpcPathMaps.txt"))));
    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>?> Schedules = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<(string Npc, int Day), HashSet<string>> Visited = new();

    internal static NpcPathWorld PathWorld => World.Value;

    /// <summary>Characters/schedules; null for those who never leave their place (the Wizard, Krobus, the Dwarf).</summary>
    internal static IReadOnlyDictionary<string, string>? ScheduleOf(string npc) => Schedules.GetOrAdd(npc, static name =>
    {
        string path = Path.Combine(Data, "Schedules", name + ".json");
        return NpcHome.All.ContainsKey(name) && File.Exists(path)
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) : null;
    });

    /// <summary>
    /// Why <paramref name="npc"/> cannot be in front of the farmer right now, or null. Says nothing when the farmer's
    /// place is unknown (no fresh presence), on a map the schedules do not know and on festival days.
    /// </summary>
    internal static string? AbsenceReason(Guid userId, int day, string npc)
    {
        if (!NpcHome.All.ContainsKey(npc) || WorldSessionEndpoints.LocationOf(userId) is not string location ||
            MapOf(location) is not string map || PathWorld.Map(map) == null ||
            GameStateEndpoints.EventCalendar.Value.IsFestivalDay(new DailyEvents.FarmDate(day))) return null;
        return CanMeet(npc, map, day) ? null : $"{npc} không có ở đây.";
    }

    /// <summary>The name a map goes by in the schedules: the market and the restored center are variants.</summary>
    internal static string MapOf(string location) =>
        location == "Beach-NightMarket" ? "Beach"
        : location.StartsWith("CommunityCenter", StringComparison.Ordinal) ? "CommunityCenter" : location;

    internal static bool CanMeet(string npc, string map, int day)
    {
        if (Visited.Count > 4000) Visited.Clear();
        return Visited.GetOrAdd((npc, day), static key => MapsOf(key.Npc, key.Day)).Contains(map);
    }

    // The schedule was picked this morning from friendships and flags that may have changed since, so every
    // pick the day allows counts.
    private static HashSet<string> MapsOf(string npc, int day)
    {
        var maps = new HashSet<string>(StringComparer.Ordinal);
        if (!NpcHome.IsInTown(npc, day)) return maps;
        maps.Add(NpcHome.All[npc].Map);
        if (ScheduleOf(npc) is not { } schedule) return maps;
        foreach (bool? secondRain in new bool?[] { null, false, true })
        foreach (bool flags in new[] { false, true })
        foreach (bool centerOpen in new[] { false, true })
        foreach (int others in new[] { 0, 14 })
        for (int hearts = 0; hearts <= 14; hearts++)
        {
            int own = hearts;
            var plan = NpcScheduleRules.Plan(npc, schedule, new NpcScheduleDay
            {
                AbsoluteDay = day, Raining = secondRain != null, SecondRain = secondRain,
                CommunityCenterOpen = centerOpen, Flag = _ => flags,
                Friendship = name => (name == npc ? own : others) * 250
            }, PathWorld, static _ => false, mapsOnly: true);
            maps.Add(plan.StartMap);
            foreach (var walk in plan.Walks) maps.UnionWith(walk.Maps);
        }
        return maps;
    }
}
