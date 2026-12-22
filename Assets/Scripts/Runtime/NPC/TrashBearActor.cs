using System.Collections;
using UnityEngine;

/// <summary>
/// Characters/TrashBear.cs: from the third year he sits by the sewer's mouth in the forest on dry days, shows what he wants
/// in a bubble, eats it, and after the fourth thing cleans the valley up (event 777111, "trash_bear" of Milestones.json).
/// </summary>
internal sealed class TrashBearActor : MonoBehaviour
{
    private const int TileX = 102, TileY = 95;
    private static readonly Vector2 Corner = new(TileX * 64f, TileY * 64f);
    private static readonly RectInt Bubble = new(141, 465, 20, 24);
    private static TrashBearActor shown;

    private GameLocation map;
    private SpriteRenderer body, bubble, wanted;
    private Sprite[] frames;
    private float bubbleUntil, shakeUntil, turnedUntil;
    private bool eating;
    private Vector3 rest;

    /// <summary>Characters/TrashBear.png: 16 frames of 32 x 32.</summary>
    internal static Sprite[] Frames(Texture2D sheet)
    {
        var cut = new Sprite[16];
        for (int i = 0; i < cut.Length; i++)
            cut[i] = AtlasSprites.FromTop(sheet, new RectInt(i % 4 * 32, i / 4 * 32, 32, 32), new Vector2(0.5f, 0f));
        return cut;
    }

    internal static GameObject Place(GameLocation map)
    {
        var go = new GameObject("TrashBear");
        go.transform.SetParent(map.transform, false);
        var bear = go.AddComponent<TrashBearActor>();
        bear.map = map;
        Texture2D sheet = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet("TrashBear");
        bear.frames = sheet != null ? Frames(sheet) : new Sprite[0];
        // NPC.draw: the middle of a frame 32 pixels wide over the middle of its two tiles, a quarter of it below the standing point.
        bear.rest = WorldSprite.Corner(map) + new Vector3(Corner.x + 64f, -(Corner.y + 48f), 0f) / 64f;
        go.transform.position = bear.rest;
        bear.body = go.AddComponent<SpriteRenderer>();
        if (bear.frames.Length > 0) bear.body.sprite = bear.frames[0];
        bear.body.sortingOrder = WorldSortOrder.GetOrder(map.TileCenter(TileX, TileY).y);
        var bounds = go.AddComponent<BoxCollider2D>();
        bounds.offset = new Vector2(0f, 0.25f);
        bounds.size = new Vector2(1.75f, 0.75f);
        bear.bubble = bear.Over("Bubble", 1);
        bear.bubble.sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, Bubble, new Vector2(0f, 1f));
        bear.bubble.color = new Color(1f, 1f, 1f, 0.75f);
        bear.wanted = bear.Over("Wanted", 2);
        shown = bear;
        return go;
    }

    private SpriteRenderer Over(string name, int above)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var sprite = go.AddComponent<SpriteRenderer>();
        sprite.sortingOrder = body.sortingOrder + above;
        sprite.enabled = false;
        return sprite;
    }

    private void OnDestroy()
    {
        if (shown == this) shown = null;
    }

    internal static bool Touches(Vector2? pointer, CharacterMotor motor)
    {
        if (shown == null) return false;
        for (int x = TileX; x <= TileX + 1; x++)
            for (int y = TileY - 1; y <= TileY; y++)
                if (NpcShop.HitActionTile(pointer, motor.StandingPosition, motor.Facing, x, y)) return true;
        return false;
    }

    /// <summary>TrashBear.checkAction.</summary>
    internal static bool Interact(OnlineGameState online, CharacterMotor motor, PlayerInventory inventory)
    {
        if (shown == null || shown.eating) return true;
        string wants = online.Snapshot.trashBearWants;
        InventorySlot held = inventory != null ? inventory.SelectedItem : null;
        string item = held is { amount: > 0 } ? held.itemData?.itemId : null;
        if (item != null && ItemCatalogInfo.ObjectOf(item).Index == ItemCatalogInfo.ObjectOf(wants).Index)
        {
            shown.Feed(online, motor, inventory.SelectedIndex, ItemCatalogInfo.ObjectOf(item).Index);
            return true;
        }
        shown.FaceTowards(motor);
        shown.shakeUntil = Time.time + 0.5f;
        shown.bubbleUntil = Time.time + 3f;
        shown.wanted.sprite = AtlasSprites.FromTop(ValleyPlaces.ObjectSheet, ValleyPlaces.ObjectCell(ItemCatalogInfo.ObjectOf(wants).Index), new Vector2(0.5f, 0.5f));
        GameAudio.Play("trashbear");
        return true;
    }

    /// <summary>faceTowardFarmerForPeriod(4000): the first frame of the direction's row.</summary>
    private void FaceTowards(CharacterMotor motor)
    {
        Vector2 way = motor.StandingPosition - transform.position;
        int row = Mathf.Abs(way.x) > Mathf.Abs(way.y) ? way.x > 0f ? 1 : 3 : way.y > 0f ? 2 : 0;
        if (frames.Length > 0) body.sprite = frames[row * 4];
        turnedUntil = Time.time + 4f;
    }

    private void Update()
    {
        transform.position = rest + (Time.time < shakeUntil ? new Vector3(Random.Range(-1, 2), Random.Range(-1, 2), 0f) / 64f : Vector3.zero);
        if (turnedUntil > 0f && Time.time >= turnedUntil && !eating)
        {
            turnedUntil = 0f;
            if (frames.Length > 0) body.sprite = frames[0];
        }
        bubble.enabled = wanted.enabled = Time.time < bubbleUntil;
        if (!bubble.enabled) return;
        float sway = 2f * Mathf.Sin(Time.unscaledTime * 4f) - 40f;
        Vector3 corner = WorldSprite.Corner(map);
        bubble.transform.position = corner + new Vector3(Corner.x + 32f, -(Corner.y - 144f + sway), 0f) / 64f;
        wanted.transform.position = corner + new Vector3(Corner.x + 72f, -(Corner.y - 104f + sway), 0f) / 64f;
    }

    private void Feed(OnlineGameState online, CharacterMotor motor, int slot, int index)
    {
        eating = true;
        bool last = online.Snapshot.trashBear >= 3;
        if (last) ValleyPlaces.HoldCleanUp(true);
        online.FeedTrashBear(slot, error =>
        {
            if (!string.IsNullOrEmpty(error))
            {
                eating = false;
                if (last) ValleyPlaces.HoldCleanUp(false);
                NpcConversation.ShowNotice(error);
                return;
            }
            // Not his own coroutine: the map may be made anew under him now that he wants something else.
            motor.StartCoroutine(Eat(index, last, motor));
        });
    }

    /// <summary>doEatEvent, throwUpItem, chew and doneAnimating.</summary>
    private IEnumerator Eat(int index, bool last, CharacterMotor motor)
    {
        GameAudio.Play("coin");
        bubbleUntil = 0f;
        Show(9);
        if (Food(index, new Vector2(96f, -92f)) is { } lifted) lifted.FrameMs = 1500f;
        yield return new WaitForSeconds(1.5f);
        if (Food(index, new Vector2(96f, -108f)) is { } thrown)
        {
            (thrown.FrameMs, thrown.ScaleChange, thrown.Motion, thrown.Acceleration) = (1000f, -0.01f, new Vector2(-0.8f, -15f), new Vector2(0f, 0.5f));
            GameAudio.Play("dwop");
        }
        Show(5);
        yield return new WaitForSeconds(1f);
        motor.StartCoroutine(ChewSounds());
        for (int i = 0; i < 8; i++)
        {
            RectInt cell = ValleyPlaces.ObjectCell(index);
            var crumb = WorldSprite.Add(map, ValleyPlaces.ObjectSheet, new RectInt(cell.x + 8, cell.y + 8, 4, 4), Corner + new Vector2(64f, -48f));
            if (crumb == null) break;
            crumb.FrameMs = 400f;
            crumb.Motion = new Vector2(Random.Range(-30, 31) / 10f, Random.Range(-6, -3));
            crumb.Acceleration = new Vector2(0f, 0.5f);
        }
        for (int i = 0; i < 6; i++)
        {
            Show(i % 2 == 0 ? 6 : 7);
            yield return new WaitForSeconds(i == 5 ? 0.5f : 0.25f);
        }
        Show(8);
        eating = false;
        if (!last) yield break;
        // Whatever becomes of the scene, the valley is clean after it.
        var director = motor.GetComponent<CutsceneDirector>();
        if (LocationManager.Instance?.CurrentLocation == map && director != null)
        {
            while (NpcConversation.IsOpen) yield return null;
            GameUi.CloseMenus();
            if (this != null) body.enabled = false;
            var playing = director.PlayPresentation("trash_bear");
            while (playing is { IsCompleted: false }) yield return null;
        }
        ValleyPlaces.HoldCleanUp(false);

        void Show(int frame)
        {
            if (this != null && frame < frames.Length) body.sprite = frames[frame];
        }

        WorldSprite Food(int which, Vector2 offset) =>
            map == null ? null : WorldSprite.Add(map, ValleyPlaces.ObjectSheet, ValleyPlaces.ObjectCell(which), Corner + offset);
    }

    private static IEnumerator ChewSounds()
    {
        GameAudio.Play("eat");
        yield return new WaitForSeconds(0.5f);
        GameAudio.Play("dirtyHit");
        yield return new WaitForSeconds(0.5f);
        GameAudio.Play("dirtyHit");
        yield return new WaitForSeconds(0.4f);
        GameAudio.Play("gulp");
    }
}
