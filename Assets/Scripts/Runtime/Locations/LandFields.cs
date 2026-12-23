using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The farmer's fields one after another, the starter farm first: a menu that looks at the farm (Robin's building screen,
/// a new home for an animal) turns to the next one with the arrows beside the field's name.
/// </summary>
internal static class LandFields
{
    private static readonly Rect BackSource = new(352, 495, 12, 11), ForwardSource = new(365, 495, 12, 11);

    private static OnlineLandArea[] Held =>
        LocationManager.LocalFarmerComponent<OnlineGameState>()?.Snapshot?.landAreas ?? System.Array.Empty<OnlineLandArea>();

    internal static OnlineLandArea Area(string location) => System.Array.Find(Held, area => area.location == location);

    internal static string Name(string location) =>
        LandSlots.IsLand(location) ? Area(location)?.name ?? "Khu đất" : "Nông trại chính";

    /// <summary>The field to begin with: the one the farmer (or the barn they are in) stands on, else the starter farm.</summary>
    internal static string First
    {
        get
        {
            string here = LocationManager.Instance?.CurrentLocation?.LocationName;
            OnlineRanchHome home = LocationManager.LocalFarmerComponent<OnlineGameState>()?.Snapshot?
                .RanchHomeById(FarmRanchAssets.BuildingId(here));
            if (home != null) here = home.location;
            return Area(here) != null ? here : "Farm";
        }
    }

    /// <summary>Starts the menu's camera: over the farm's buildings, or over the middle of an area.</summary>
    internal static void StartView(Transform view, GameLocation field)
    {
        if (Area(field.LocationName) is { } area) FarmPan.StartOver(view, field, LandAreaMap.Bounds(area));
        else FarmPan.Start(view, field);
    }

    /// <summary>Draws the name and arrows under a menu's prompt; returns the field to turn to, or null.</summary>
    internal static string DrawSwitch(string shown, float width, bool enabled, float top = 104f)
    {
        OnlineLandArea[] held = Held;
        if (held.Length == 0) return null;
        var fields = new List<string> { "Farm" };
        foreach (OnlineLandArea area in held) fields.Add(area.location);
        int index = Mathf.Max(0, fields.IndexOf(shown));
        string name = $"{Name(shown)} ({index + 1}/{fields.Count})";
        float half = SpriteText.Width(name) * 0.5f, y = top;
        SpriteText.DrawScroll(name, width * 0.5f - half, y);
        var back = new Rect(width * 0.5f - half - 112f, y, 48f, 44f);
        var forward = new Rect(width * 0.5f + half + 64f, y, 48f, 44f);
        StardewUiAtlas.DrawCursorsSprite(back, BackSource);
        StardewUiAtlas.DrawCursorsSprite(forward, ForwardSource);
        Event current = Event.current;
        if (!enabled || current.type != EventType.MouseDown || current.button != 0) return null;
        int step = back.Contains(current.mousePosition) ? fields.Count - 1 : forward.Contains(current.mousePosition) ? 1 : 0;
        if (step == 0) return null;
        current.Use();
        GameAudio.Play("shwip");
        return fields[(index + step) % fields.Count];
    }
}
