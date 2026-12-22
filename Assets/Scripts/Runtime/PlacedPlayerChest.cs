using System.Collections.Generic;
using UnityEngine;

/// <summary>World object for one server-owned, player-crafted chest (Chest.draw for the wooden chest, sheet index 130).</summary>
[RequireComponent(typeof(SpriteRenderer), typeof(BoxCollider2D))]
public sealed class PlacedPlayerChest : MonoBehaviour
{
    private readonly List<SpriteRenderer> pieces = new();
    private Texture2D sheet;
    private int color = -1, lid = -1;

    public string ChestId { get; private set; }

    public void Bind(string id, int tileX, int tileY, int chosenColor = 0, Texture2D craftables = null)
    {
        ChestId = id;
        transform.position = new Vector3(tileX + 0.5f, -tileY - 0.5f, 0f);
        sheet = craftables;
        if (color != chosenColor) lid = -1;
        color = chosenColor;
        Draw();
    }

    private void Update() => Draw();

    /// <summary>
    /// The pieces of the big craftables sheet, their top in sprite pixels under the picture's top, and their tint: the box
    /// and the lid; a painted chest has grey ones to colour, then the plain feet and fittings over them.
    /// </summary>
    internal static IEnumerable<(RectInt Source, int Top, Color Tint)> Pieces(int color, int lid)
    {
        if (PlacedChestUI.Tint(color) is not { } tint)
        {
            yield return (Tile(130), 0, Color.white);
            yield return (Tile(131 + lid), 0, Color.white);
            yield break;
        }
        yield return (Tile(168), 0, tint);
        yield return (Tile(169 + lid), 0, tint);
        yield return (new RectInt(0, 725, 16, 11), 21, Color.white);
        yield return (Tile(177 + lid), 0, Color.white);
    }

    private static RectInt Tile(int index) => new(index % 8 * 16, index / 8 * 32, 16, 32);

    private void Draw()
    {
        int frame = PlacedChestUI.LidFrame(ChestId);
        if (sheet == null || frame == lid) return;
        lid = frame;
        if (pieces.Count == 0) pieces.Add(GetComponent<SpriteRenderer>());
        int order = WorldSortOrder.GetOrder(transform.position.y), count = 0;
        foreach (var (source, top, tint) in Pieces(color, lid))
        {
            if (count == pieces.Count)
            {
                var piece = new GameObject("Piece" + count);
                piece.transform.SetParent(transform, false);
                pieces.Add(piece.AddComponent<SpriteRenderer>());
                pieces[count].sharedMaterial = pieces[0].sharedMaterial;
            }
            var renderer = pieces[count];
            renderer.enabled = true;
            // The picture stands on the tile: its middle is 8 pixels over the bottom.
            renderer.sprite = AtlasSprites.FromTop(sheet, source, new Vector2(0.5f, (8f - (32 - top - source.height)) / source.height));
            renderer.color = tint;
            renderer.sortingOrder = order + count++;
        }
        for (; count < pieces.Count; count++) pieces[count].enabled = false;
    }
}
