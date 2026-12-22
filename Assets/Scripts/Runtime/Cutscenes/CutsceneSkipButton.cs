using System;
using UnityEngine;

/// <summary>Event.skipBounds and drawAfterMap: the arrows in the lower right corner that end the scene, half clear under the mouse.</summary>
internal sealed class CutsceneSkipButton : MonoBehaviour
{
    private static readonly Rect Arrows = new(205f, 406f, 22f, 15f);
    private Action skip;

    internal static CutsceneSkipButton Create(GameObject owner, Action skip)
    {
        var button = owner.AddComponent<CutsceneSkipButton>();
        button.skip = skip;
        button.enabled = false;
        return button;
    }

    private void OnGUI()
    {
        Matrix4x4 previous = HudCanvas.Begin(HudCanvas.BarsDepth);
        var bounds = new Rect(HudCanvas.Width - 88f - 8f, HudCanvas.Height - 64f, 88f, 60f);
        Event current = Event.current;
        bool over = bounds.Contains(current.mousePosition);
        if (current.type == EventType.Repaint)
            StardewUiAtlas.DrawSheet(StardewUiAtlas.Cursors, bounds, Arrows, over ? new Color(1f, 1f, 1f, 0.5f) : Color.white);
        else if (over && current.type == EventType.MouseDown && current.button == 0)
        {
            current.Use();
            skip();
        }
        HudCanvas.End(previous);
    }
}
