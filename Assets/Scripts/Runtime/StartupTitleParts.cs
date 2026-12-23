using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>One of the title's signs (LOG, REG, EXIT): 74x58 of TitleButtons at 3x, lit and growing under the mouse.</summary>
internal sealed class TitleSign
{
    private const float Pixels = 0.5f; // canvas units per pixel: the canvas is 960x540

    internal readonly Button Button;
    private readonly float left; // from the middle of the screen, in pixels
    private readonly Image picture;
    private readonly RectTransform rect;
    private readonly Sprite dark, lit;
    private float scale = 3f;
    private bool over;

    /// <param name="column">The sign's column in the sheet.</param>
    /// <param name="place">Its place on the screen, from the left, out of <see cref="StartupTitleScene.ButtonCount"/>.</param>
    internal TitleSign(Button button, int column, int place)
    {
        Button = button;
        // setUpIcons: 222 px wide, 24 px apart, the row in the middle of the screen.
        left = 246f * place - (246f * StartupTitleScene.ButtonCount - 24f) / 2f;
        rect = (RectTransform)button.transform;
        picture = button.GetComponent<Image>();
        button.transition = Selectable.Transition.None;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(222f, 174f) * Pixels;
        var sheet = Resources.Load<Texture2D>("Startup/TitleButtons");
        dark = Cut(sheet, column, 187);
        lit = Cut(sheet, column, 245);
        picture.sprite = dark;
        picture.preserveAspect = false;
    }

    private static Sprite Cut(Texture2D sheet, int column, int y) =>
        Sprite.Create(sheet, new Rect(column * 74, sheet.height - y - 58, 74, 58), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);

    /// <summary>In sight, for sliding away or back.</summary>
    internal void Show()
    {
        Button.gameObject.SetActive(true);
        Button.enabled = false;
    }

    internal void Place(StartupTitleScene title, bool live, float ticks)
    {
        // 24 px over the bottom.
        rect.anchoredPosition = new Vector2(left + 111f + title.Offset, 24f + 87f) * Pixels;
        if (!Button.gameObject.activeSelf) return;
        bool now = live && Button.enabled && Button.interactable &&
            (RectTransformUtility.RectangleContainsScreenPoint(rect, Mouse.current?.position.ReadValue() ?? Vector2.zero, null) ||
             Gamepad.current != null && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == Button.gameObject);
        if (now && !over) GameAudio.Play("Cowboy_Footstep");
        over = now;
        scale = over ? Mathf.Min(scale + 0.04f * ticks, 3.25f) : Mathf.Max(scale - 0.04f * ticks, 3f);
        rect.localScale = Vector3.one * (scale / 3f);
        picture.sprite = over ? lit : dark;
        picture.color = Button.interactable ? Color.white : new Color(0.66f, 0.66f, 0.66f, 1f);
    }
}

/// <summary>TitleMenu.backButton at the bottom right: its sign says BACK in English, so the letters are painted over.</summary>
internal sealed class TitleBackButton
{
    private readonly MenuComponent sign = new(default, new Rect(296, 252, 66, 27), 3f);

    internal bool Contains(Vector2 mouse) => sign.Contains(mouse);

    internal void Draw(Vector2 mouse, float ticks)
    {
        if (sign.Texture == null) sign.Texture = Resources.Load<Texture2D>("Startup/TitleButtons");
        sign.Bounds = new Rect(HudCanvas.Width - 246f, HudCanvas.Height - 105f, 198f, 81f);
        bool lit = sign.Source.y > 252f;
        if (Event.current.type == EventType.Repaint && sign.Hover(mouse, ticks, 0.25f) != lit)
        {
            lit = !lit;
            if (lit) GameAudio.Play("Cowboy_Footstep");
            sign.Source.y = lit ? 279f : 252f;
        }
        sign.Draw();
        if (Event.current.type != EventType.Repaint) return;
        float grow = sign.Scale / 3f;
        Vector2 corner = sign.Bounds.position + new Vector2(33f, 13f) * (3f - sign.Scale);
        Color previous = GUI.color;
        // The inside of the sign is two bands: rows 6-12 and 13-20, columns 5-53.
        GUI.color = lit ? new Color32(72, 76, 164, 255) : new Color32(38, 40, 108, 255);
        GUI.DrawTexture(new Rect(corner.x + 5f * sign.Scale, corner.y + 6f * sign.Scale, 49f * sign.Scale, 7f * sign.Scale), Texture2D.whiteTexture);
        GUI.color = lit ? new Color32(100, 100, 188, 255) : new Color32(52, 56, 136, 255);
        GUI.DrawTexture(new Rect(corner.x + 5f * sign.Scale, corner.y + 13f * sign.Scale, 49f * sign.Scale, 8f * sign.Scale), Texture2D.whiteTexture);
        GUI.color = previous;
        const string text = "Quay lại";
        float width = GameText.Measure(text, GameText.Face.Small, grow);
        GameText.DrawAt(corner + new Vector2(29.5f * sign.Scale - width / 2f, 9f * sign.Scale), text, GameText.Face.Small,
            lit ? new Color32(255, 255, 255, 255) : new Color32(255, 236, 180, 255), GameText.Shadow.None, grow);
    }
}
