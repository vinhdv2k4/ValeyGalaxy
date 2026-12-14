using UnityEngine;

/// <summary>
/// Draws the minigame's treasure chest (BobberBar.draw): the chest icon in the water channel,
/// shaking while it is reeled, with a grey-and-orange progress bar on top of it.
/// </summary>
internal static class FishingTreasureHud
{
    private static readonly Rect ChestSource = new(638, 1865, 20, 24);
    private const float IconWidth = 40f, IconHeight = 48f, BarHeight = 8f;

    /// <param name="water">The water channel on screen, top to bottom of the track.</param>
    /// <param name="toUv">Converts a Cursors.png pixel rect to texture coordinates.</param>
    internal static void Draw(FishingTreasureChest chest, Rect water, Texture2D cursors,
        System.Func<Rect, Rect> toUv)
    {
        if (chest == null || !chest.IsVisible || cursors == null) return;
        float top = water.y + (water.height - IconWidth) * (chest.Position / BobberBarMinigame.MaxFishPos);
        float centerX = water.center.x;
        float width = IconWidth * chest.Scale, height = IconHeight * chest.Scale;
        var icon = new Rect(centerX - width / 2f + chest.Shake.x, top + (IconWidth - height) / 2f + chest.Shake.y,
            width, height);

        Color previous = GUI.color;
        GUI.color = Color.white;
        GUI.DrawTextureWithTexCoords(icon, cursors, toUv(ChestSource));
        if (chest.CatchLevel > 0f && !chest.IsCaught)
        {
            var bar = new Rect(centerX - IconWidth / 2f, top, IconWidth, BarHeight);
            GUI.color = new Color(0.41f, 0.41f, 0.41f, 0.5f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.65f, 0f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * chest.CatchLevel, bar.height), Texture2D.whiteTexture);
        }
        GUI.color = previous;
    }
}
