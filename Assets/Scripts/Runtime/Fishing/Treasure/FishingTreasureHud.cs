using UnityEngine;

/// <summary>
/// Draws the minigame's treasure chest (BobberBar.draw): Cursors (638, 1865, 20, 24) at (x + 82, y + 36 +
/// treasurePosition) with origin (10, 10) and scale 2 x treasureScale, shaking while it is reeled, and a 40 x 8
/// DimGray-and-Orange progress bar at (x + 64, y + 12 + treasurePosition).
/// </summary>
internal static class FishingTreasureHud
{
    private static readonly Rect ChestSource = new(638, 1865, 20, 24);

    /// <param name="menu">BobberBar's xPositionOnScreen / yPositionOnScreen on the GUI.</param>
    /// <param name="px">GUI pixels per original screen pixel.</param>
    /// <param name="shake">BobberBar.everythingShake.</param>
    /// <param name="toUv">Converts a Cursors.png pixel rect to texture coordinates.</param>
    internal static void Draw(FishingTreasureChest chest, Vector2 menu, float px, Vector2 shake, Texture2D cursors,
        System.Func<Rect, Rect> toUv)
    {
        if (chest == null || cursors == null) return;
        Color previous = GUI.color;
        float size = 2f * chest.Scale;
        if (size > 0f)
        {
            Vector2 centre = menu + (new Vector2(82f, 36f + chest.Position) + chest.Shake + shake) * px;
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(new Rect(centre.x - 10f * size * px, centre.y - 10f * size * px,
                20f * size * px, 24f * size * px), cursors, toUv(ChestSource));
        }
        if (chest.CatchLevel > 0f && !chest.IsCaught)
        {
            var bar = new Rect(menu.x + 64f * px, menu.y + (12f + (int)chest.Position) * px, 40f * px, 8f * px);
            GUI.color = new Color(0.41f, 0.41f, 0.41f, 0.5f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.65f, 0f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, (int)(chest.CatchLevel * 40f) * px, bar.height), Texture2D.whiteTexture);
        }
        GUI.color = previous;
    }
}
