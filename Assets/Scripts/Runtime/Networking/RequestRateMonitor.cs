using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Counts API calls per route and warns when one is called unusually often or gets rate-limited
/// (HTTP 429), so a request loop shows up in the Console with its route instead of as a vague
/// "server error" somewhere else.
/// </summary>
internal static class RequestRateMonitor
{
    private const int WarnPerSecond = 15;
    private const float WarnEverySeconds = 10f;

    private sealed class Route
    {
        public float WindowStart;
        public int Count;
        public float NextWarning;
    }

    private static readonly Dictionary<string, Route> Routes = new();

    /// <summary>Call once per request sent; <paramref name="path"/> is the route without its query.</summary>
    internal static void Sent(string path)
    {
        string route = Normalize(path);
        if (!Routes.TryGetValue(route, out var entry)) Routes[route] = entry = new Route();
        float now = Time.realtimeSinceStartup;
        if (now - entry.WindowStart >= 1f) { entry.WindowStart = now; entry.Count = 0; }
        if (++entry.Count < WarnPerSecond || now < entry.NextWarning) return;
        entry.NextWarning = now + WarnEverySeconds;
        Debug.LogWarning($"[Api] {route} was called {entry.Count} times in one second; something is looping.");
    }

    internal static void RateLimited(string path)
    {
        string route = Normalize(path);
        if (!Routes.TryGetValue(route, out var entry)) Routes[route] = entry = new Route();
        float now = Time.realtimeSinceStartup;
        if (now < entry.NextWarning) return;
        entry.NextWarning = now + WarnEverySeconds;
        Debug.LogWarning($"[Api] {route} was rate-limited (429). Busiest routes: {Busiest()}");
    }

    private static string Busiest()
    {
        var parts = new List<string>();
        float now = Time.realtimeSinceStartup;
        foreach (var pair in Routes)
            if (now - pair.Value.WindowStart < 2f && pair.Value.Count > 1)
                parts.Add($"{pair.Key} x{pair.Value.Count}/s");
        return parts.Count == 0 ? "(none)" : string.Join(", ", parts);
    }

    // "/api/game/chests/3f2.../place" and "/api/game/shop/Willy" group by their route shape.
    private static string Normalize(string path)
    {
        if (string.IsNullOrEmpty(path)) return "?";
        int query = path.IndexOf('?');
        if (query >= 0) path = path.Substring(0, query);
        var segments = path.Split('/');
        for (int i = 0; i < segments.Length; i++)
            if (segments[i].Length >= 32 && System.Guid.TryParse(segments[i], out _)) segments[i] = "{id}";
        return string.Join("/", segments);
    }
}
