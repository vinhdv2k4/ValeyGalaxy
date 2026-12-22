using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>ClickableTextureComponent: a picture button that grows under the mouse, a step every 60th of a second.</summary>
internal sealed class MenuComponent
{
    internal Rect Bounds;
    internal Rect Source;
    internal Texture2D Texture;
    internal readonly float BaseScale;
    internal bool Shadow;
    internal float Scale;

    internal MenuComponent(Rect bounds, Rect source, float scale = 4f, Texture2D texture = null, bool shadow = false)
    {
        Bounds = bounds;
        Source = source;
        Texture = texture;
        BaseScale = Scale = scale;
        Shadow = shadow;
    }

    /// <summary>IClickableMenu.initializeUpperRightCloseButton for a menu at (x, y) of a width.</summary>
    internal static MenuComponent CloseButton(float x, float y, float width) =>
        new(new Rect(x + width - 36f, y - 8f, 48f, 48f), StardewUiAtlas.UpperRightCloseButtonRect);

    internal bool Contains(Vector2 mouse) => Bounds.Contains(mouse);

    /// <summary>tryHover: a <paramref name="step"/> a tick up to <paramref name="most"/> above its own scale, and back by it or by <paramref name="shrink"/>.</summary>
    internal bool Hover(Vector2 mouse, float ticks, float most = 0.1f, float step = 0.04f, float? shrink = null)
    {
        bool over = Contains(mouse);
        Scale = over ? Mathf.Min(Scale + step * ticks, BaseScale + most) : Mathf.Max(Scale - (shrink ?? step) * ticks, BaseScale);
        return over;
    }

    internal void Draw(Color? color = null)
    {
        Texture2D texture = Texture != null ? Texture : StardewUiAtlas.Cursors;
        if (texture == null || Event.current.type != EventType.Repaint) return;
        // Turned about the whole-pixel middle of the source, placed at its base scale.
        float halfX = (int)Source.width / 2, halfY = (int)Source.height / 2;
        var at = new Rect(Bounds.x + halfX * (BaseScale - Scale), Bounds.y + halfY * (BaseScale - Scale),
            Source.width * Scale, Source.height * Scale);
        Rect uv = StardewUiAtlas.ToUv(Source, texture.width, texture.height);
        Color previous = GUI.color;
        if (Shadow)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.35f);
            GUI.DrawTextureWithTexCoords(new Rect(at.x - 4f, at.y + 4f, at.width, at.height), texture, uv);
        }
        GUI.color = color ?? Color.white;
        GUI.DrawTextureWithTexCoords(at, texture, uv);
        GUI.color = previous;
    }

    /// <summary>A left click on it; the event is used up.</summary>
    internal bool Clicked()
    {
        Event current = Event.current;
        if (current.type != EventType.MouseDown || current.button != 0 || !Contains(current.mousePosition)) return false;
        current.Use();
        return true;
    }
}

/// <summary>Game1.mouseClickPolling: a right button kept down in a menu clicks again after 650 ms, then every 50.</summary>
internal sealed class RightHold
{
    private float held;

    /// <summary>Call on repaint.</summary>
    internal bool Repeats(float ticks)
    {
        if (Mouse.current?.rightButton.isPressed != true) { held = 0f; return false; }
        held += ticks * 1000f / 60f;
        if (held <= 650f) return false;
        held = 600f;
        return true;
    }
}

/// <summary>The 60ths of a second since the last frame drawn, for menus that move in ticks.</summary>
internal sealed class MenuTicks
{
    private float last = -1f;

    /// <summary>Call on repaint; 0 on other events.</summary>
    internal float Next()
    {
        if (Event.current.type != EventType.Repaint) return 0f;
        float ticks = last < 0f ? 1f : Mathf.Clamp((Time.unscaledTime - last) * 60f, 0f, 6f);
        last = Time.unscaledTime;
        return ticks;
    }
}
