using UnityEngine;

internal sealed class MineEntranceBlock : MonoBehaviour
{
    // Landslide bounds and source rect.
    internal static readonly RectInt RubbleSource = new(646, 1218, 48, 80);

    private SpriteRenderer rocks, worker, pile, shade;
    private readonly Sprite[] workerFrames = new Sprite[4];
    private float lastMs;
    private BoxCollider2D footprint;
    private OnlineGameState online;
    private int openingDay;

    internal static Vector3 RubbleTopLeft(GameLocation mountain) =>
        mountain.TileCenter(50, 4) + new Vector3(-0.5f, 0.5f);

    internal static void Attach(GameLocation mountain)
    {
        var atlas = StardewUiAtlas.Cursors;
        if (atlas == null || atlas.width < RubbleSource.xMax || atlas.height < RubbleSource.yMax) return;

        var root = new GameObject("Mine landslide");
        root.transform.SetParent(mountain.transform, false);
        root.transform.position = RubbleTopLeft(mountain);
        var block = root.AddComponent<MineEntranceBlock>();
        block.openingDay = DailyEventAssets.Calendar.Find("mine_open").day;
        block.rocks = root.AddComponent<SpriteRenderer>();
        block.rocks.sprite = AtlasSprites.FromTop(atlas, RubbleSource, Vector2.up);
        block.rocks.sortingOrder = WorldSortOrder.GetOrder(root.transform.position.y - 5f);
        // Mountain.draw: the miner clearing the slide, Cursors (288 + 19 x frame, 1349, 19, 28) at
        // (+172, +128) px, in front of the rocks; his pile of stones (335, 1410, 21, 21) at (+236, +128) behind them.
        for (int i = 0; i < 4; i++)
            block.workerFrames[i] = AtlasSprites.FromTop(atlas, 288 + i * 19, 1349, 19, 28, Vector2.up);
        block.worker = new GameObject("Miner").AddComponent<SpriteRenderer>();
        block.worker.transform.SetParent(root.transform, false);
        block.worker.transform.localPosition = new Vector3(172f / 64f, -2f, 0f);
        block.worker.sprite = block.workerFrames[0];
        block.worker.sortingOrder = block.rocks.sortingOrder + 1;
        block.pile = new GameObject("Stone pile").AddComponent<SpriteRenderer>();
        block.pile.transform.SetParent(root.transform, false);
        block.pile.transform.localPosition = new Vector3(236f / 64f, -2f, 0f);
        block.pile.sprite = AtlasSprites.FromTop(atlas, 335, 1410, 21, 21, Vector2.up);
        block.pile.sortingOrder = block.rocks.sortingOrder - 1;
        block.shade = new GameObject("Shadow").AddComponent<SpriteRenderer>();
        block.shade.transform.SetParent(root.transform, false);
        block.shade.transform.localPosition = new Vector3(204f / 64f, -236f / 64f, 0f);
        Texture2D shadow = FishPondView.ShadowTexture;
        if (shadow != null) block.shade.sprite = AtlasSprites.FromTop(shadow, 0, 0, shadow.width, shadow.height, new Vector2(0.5f, 0.5f));
        block.shade.sortingOrder = block.rocks.sortingOrder;
        block.footprint = root.AddComponent<BoxCollider2D>();
        block.footprint.size = new Vector2(3f, 5f);
        block.footprint.offset = new Vector2(1.5f, -2.5f);
        block.Update();
    }

    private static bool IsNear(Camera camera, Vector3 world)
    {
        Vector3 view = camera.WorldToViewportPoint(world);
        float margin = 2f * 64f / Mathf.Max(1f, camera.pixelWidth);
        return view.x > -margin && view.x < 1f + margin && view.y > -margin && view.y < 1f + margin;
    }

    private void Update()
    {
        if (online == null) online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        var clock = FarmDayClock.Instance;
        int day = online?.Snapshot?.gameDay ?? clock?.Day ?? 1;
#if UNITY_EDITOR
        if (EventQaPreview.For(LocationManager.Instance?.LocalFarmer) != null) day = clock?.Day ?? day;
#endif
        bool blocked = day < openingDay;
        if (rocks.enabled != blocked) rocks.enabled = footprint.enabled = worker.enabled = pile.enabled = shade.enabled = blocked;
        if (!blocked) return;
        // He swings every other 1.6 s (frames 0-3 at 100 ms), and "hammer" sounds every 400 ms of the
        // window that starts 400 ms in, while the slide is on screen.
        float ms = Time.time * 1000f;
        worker.sprite = workerFrames[(int)(ms / 1600f) % 2 == 0 ? 0 : (int)(ms % 400f / 100f)];
        Camera camera = Camera.main;
        bool onScreen = camera != null && IsNear(camera, transform.position);
        if (onScreen && (int)((ms - 400f) / 1600f) % 2 != 0 && ms % 400f < lastMs % 400f) GameAudio.Play("hammer");
        lastMs = ms;
    }
}
