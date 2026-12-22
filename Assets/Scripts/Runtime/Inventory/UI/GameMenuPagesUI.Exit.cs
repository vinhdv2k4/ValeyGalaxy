using UnityEngine;

/// <summary>ExitPage: back to the title, or out of the game, at one click.</summary>
public sealed partial class GameMenuPagesUI
{
    private const string ToTitle = "Về màn hình chính", ToDesktop = "Thoát ra màn hình nền";
    private int exitHover = -1;

    private void DrawExit()
    {
        Rect title = ExitButton(ToTitle, 160f), desktop = ExitButton(ToDesktop, 296f);
        if (Event.current.type != EventType.Repaint)
        {
            bool leave = Pressed(title), quit = !leave && Pressed(desktop);
            if (!leave && !quit) return;
            GameAudio.Play("bigDeSelect");
            if (leave)
            {
                closeMenu?.Invoke();
                StartupSession.ReturnToTitle();
                return;
            }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
            return;
        }
        int over = title.Contains(mouse) ? 0 : desktop.Contains(mouse) ? 1 : -1;
        if (over >= 0 && over != exitHover) GameAudio.Play("Cowboy_gunshot");
        exitHover = over;
        DrawExitButton(title, ToTitle, over == 0);
        DrawExitButton(desktop, ToDesktop, over == 1);
    }

    private static Rect ExitButton(string label, float y)
    {
        int width = (int)GameText.Measure(label, GameText.Face.Dialogue) + 64;
        return new Rect(PageWidth(ExitTab) / 2f - width / 2, y, width, 96f);
    }

    private static void DrawExitButton(Rect box, string label, bool over)
    {
        StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.Cursors, new Rect(432, 439, 9, 9), over ? Wheat : Color.white, 4f);
        DrawCentered(label, box.center.x, box.center.y + 4f - GameText.LineHeight(GameText.Face.Dialogue) / 2f, shadow: GameText.Shadow.None);
    }
}
