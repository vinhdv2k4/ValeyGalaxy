using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Egg Festival's egg hunt (Event "eggHunt" control sequence): 52 seconds to pick up the
/// eggs hidden where Town-EggFestival's "Paths" layer marks them (drawn from Maps/Festivals at
/// the marked tile index), with the time and egg count in the corner. Each egg is confirmed by the
/// server, which decides the winner (Event.eggHuntWinner: 9 eggs alone, 6/5/4 with 2/3/4 farmers).
/// </summary>
internal sealed class EggFestivalHunt : MonoBehaviour
{
    private const float Seconds = 52f;

    // Town-EggFestival "Paths" layer: tile and Maps/Festivals index (67-70 are the four egg colours).
    private static readonly (int X, int Y, int Index)[] EggTiles =
    {
        (2, 93, 70), (5, 58, 69), (6, 17, 67), (6, 78, 70), (15, 76, 68), (16, 66, 67), (18, 9, 70), (18, 88, 68),
        (21, 58, 69), (23, 26, 67), (23, 49, 69), (24, 12, 69), (26, 48, 70), (32, 52, 67), (38, 87, 67),
        (38, 98, 70), (41, 75, 68), (45, 102, 67), (47, 85, 68), (50, 92, 70), (52, 62, 69), (53, 85, 70),
        (54, 106, 68), (56, 51, 67), (56, 76, 67), (63, 60, 70), (65, 90, 70), (66, 80, 70), (70, 96, 67),
        (74, 92, 69), (79, 67, 69), (95, 51, 67)
    };

    private readonly Dictionary<Vector2Int, GameObject> eggs = new();
    private Action<int> finished;
    // Sends the pick to the server: (x, y, confirmed) -> false when no request could be sent.
    private Func<int, int, Action, bool> pick;
    private readonly HashSet<Vector2Int> waiting = new();
    private float endsAt;
    private GUIStyle hudStyle;

    internal int Score { get; private set; }

    /// <summary>Hides the eggs on <paramref name="map"/> and starts the clock.</summary>
    internal static EggFestivalHunt Begin(GameLocation map, Func<int, int, Action, bool> pick, Action<int> onFinished)
    {
        var hunt = new GameObject("Egg Hunt").AddComponent<EggFestivalHunt>();
        hunt.transform.SetParent(map.transform, false);
        hunt.finished = onFinished;
        hunt.pick = pick;
        hunt.endsAt = Time.unscaledTime + Seconds;
        Texture2D festivals = Resources.Load<NpcCatalog>("NpcCatalog")?.festivalsAtlas;
        foreach (var (x, y, index) in EggTiles)
        {
            Sprite sprite = AtlasSprites.Cell(festivals, index);
            if (sprite == null) continue;
            var egg = new GameObject("Festival Egg");
            egg.transform.SetParent(hunt.transform, false);
            egg.transform.position = map.TileCenter(x, y);
            var renderer = egg.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = WorldSortOrder.GetOrder(egg.transform.position.y);
            hunt.eggs[new Vector2Int(x, y)] = egg;
        }
        return hunt;
    }

    /// <summary>Event.checkAction on spring13: an egg on the tile in front of the farmer is picked up.</summary>
    internal bool TryCollect(Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        foreach (var pair in eggs)
        {
            if (!NpcShop.HitActionTile(pointer, standing, facing, pair.Key.x, pair.Key.y)) continue;
            if (waiting.Contains(pair.Key)) return true;
            Vector2Int tile = pair.Key;
            void Confirmed()
            {
                waiting.Remove(tile);
                if (this == null || !eggs.TryGetValue(tile, out var egg)) return;
                Destroy(egg);
                eggs.Remove(tile);
                Score++;
                GameAudio.Play("coin");
            }
            if (pick == null) Confirmed();
            else if (pick(tile.x, tile.y, Confirmed)) waiting.Add(tile);
            return true;
        }
        return false;
    }

    private void Update()
    {
        if (Time.unscaledTime < endsAt) return;
        var done = finished;
        finished = null;
        Destroy(gameObject);
        done?.Invoke(Score);
    }

    /// <summary>Event.drawAfterMap for eggHunt: "Time" in yellow and "Eggs" in pink over a dark box.</summary>
    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.5f);
        GUI.DrawTexture(new Rect(32f, 32f, 224f, 160f), Texture2D.whiteTexture);
        GUI.color = previous;
        int seconds = Mathf.Max(0, Mathf.CeilToInt(endsAt - Time.unscaledTime));
        DrawWithBorder($"Thời gian: {seconds}", new Vector2(64f, 64f), Color.yellow);
        DrawWithBorder($"Trứng: {Score}", new Vector2(64f, 128f), new Color(1f, 0.75f, 0.8f));
    }

    // Game1.drawWithBorder: the text over a one-pixel black outline.
    private void DrawWithBorder(string text, Vector2 at, Color color)
    {
        var rect = new Rect(at.x, at.y, 400f, 48f);
        foreach (var offset in new[] { new Vector2(-2, 0), new Vector2(2, 0), new Vector2(0, -2), new Vector2(0, 2) })
            GameText.Draw(new Rect(rect.position + offset, rect.size), text, GameText.Face.Dialogue, Color.black, shadow: false);
        GameText.Draw(rect, text, GameText.Face.Dialogue, color, shadow: false);
    }
}
