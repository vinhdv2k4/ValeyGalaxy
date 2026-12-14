using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[Serializable]
public sealed class OnlineGiantCrop
{
    public string id, harvestItemId;
    public int x, y;
    public float health;
}

[Serializable] public sealed class OnlineFarmTile { public int tileX, tileY; }
[Serializable] public sealed class OnlineScarecrowCount { public string objectId; public int crows; }

/// <summary>Giant crops, this morning's crows (crop tiles they ate) and the crows each scarecrow scared.</summary>
[Serializable]
public sealed class OnlineFarmPests
{
    public OnlineGiantCrop[] giantCrops;
    public OnlineFarmTile[] crows;
    public OnlineScarecrowCount[] scarecrows;
    /// <summary>The Rarecrow Society's letter is waiting in the mailbox.</summary>
    public bool rarecrowLetter;
}

/// <summary>
/// Draws the Farm's giant crops (GiantCrop.draw) and the crows that came in the morning
/// (Farm.addCrows / doSpawnCrow), and answers a scarecrow's action button (Object.checkForAction).
/// Positions are crop tiles: tile (x, y) has its centre at world (x + 0.5, -y - 0.5).
/// </summary>
internal sealed class FarmPestView : MonoBehaviour
{
    private static OnlineGameSnapshot lastSnapshot;
    // Crows only land once a morning: the ones that flew off do not come back on a redraw.
    private static readonly HashSet<string> crowsShown = new();
    private readonly Dictionary<string, GiantCropClump> clumps = new();
    private GameLocation map;
    private Transform display;

    internal static NpcCatalog Catalog => Resources.Load<NpcCatalog>("NpcCatalog");

    internal static void Refresh(GameLocation location, OnlineGameSnapshot snapshot)
    {
        if (snapshot != null) lastSnapshot = snapshot;
        if (location == null || lastSnapshot == null || location.LocationName != "Farm") return;
        var view = location.GetComponent<FarmPestView>();
        if (view == null) view = location.gameObject.AddComponent<FarmPestView>();
        view.map = location;
        view.Redraw();
    }

    private void Redraw()
    {
        if (display == null)
        {
            display = new GameObject("Giant Crops & Crows").transform;
            display.SetParent(map.transform, false);
        }
        var pests = lastSnapshot.farmPests;
        var giants = pests?.giantCrops ?? Array.Empty<OnlineGiantCrop>();
        foreach (string id in clumps.Keys.ToArray())
        {
            if (giants.Any(giant => giant.id == id)) continue;
            if (clumps[id] != null && !clumps[id].IsBroken) Destroy(clumps[id].gameObject);
            clumps.Remove(id);
        }
        foreach (OnlineGiantCrop giant in giants)
        {
            if (giant == null || string.IsNullOrEmpty(giant.id) || clumps.ContainsKey(giant.id)) continue;
            var go = new GameObject("Giant Crop " + giant.harvestItemId);
            go.transform.SetParent(display, false);
            go.transform.position = new Vector3(giant.x + 1.5f, -giant.y - 1.5f, 0f);
            var clump = go.AddComponent<GiantCropClump>();
            clump.Setup(giant);
            clumps[giant.id] = clump;
        }
        foreach (OnlineFarmTile tile in pests?.crows ?? Array.Empty<OnlineFarmTile>())
        {
            if (tile == null || !crowsShown.Add($"{lastSnapshot.gameDay}/{tile.tileX}/{tile.tileY}")) continue;
            var go = new GameObject("Crow");
            go.transform.SetParent(display, false);
            go.transform.position = new Vector3(tile.tileX + 0.5f, -tile.tileY - 0.5f, 0f);
            go.AddComponent<FarmCrow>();
        }
    }

    /// <summary>
    /// Object.checkForAction for a scarecrow: "Object.cs.12926" when it scared none yet,
    /// 12927 for one crow, 12929 for more.
    /// </summary>
    internal static bool TryScarecrow(OnlineGameSnapshot snapshot, OnlinePlacedObject placed)
    {
        if (placed == null || !IsScarecrow(placed.itemId)) return false;
        int crows = snapshot?.farmPests?.scarecrows?.FirstOrDefault(entry => entry.objectId == placed.id)?.crows ?? 0;
        NpcConversation.ShowNotice(crows == 0 ? "Tôi vẫn chưa gặp con quạ nào."
            : crows == 1 ? "Đến giờ tôi đã đuổi được 1 con quạ."
            : $"Đến giờ tôi đã đuổi được {crows} con quạ.");
        return true;
    }

    internal static bool HasRarecrowLetter(OnlineGameSnapshot snapshot) => snapshot?.farmPests?.rarecrowLetter == true;

    internal const string RarecrowLetterTitle = "Thư của Hội Bù Nhìn Hiếm";

    /// <summary>Data/mail "RarecrowSociety": reading it teaches the Deluxe Scarecrow (%item craftingRecipe).</summary>
    internal static void OpenRarecrowLetter(OnlineGameState online, Action refreshMailbox)
    {
        if (online == null || !HasRarecrowLetter(online.Snapshot)) return;
        string body = $"Gửi {StartupSession.Farmer?.name ?? "bạn"},^^Sự tận tâm của bạn thật đáng nể...^^" +
            "Chỉ một số rất ít người sưu tầm được trọn bộ Bù Nhìn Hiếm!^^" +
            "Xin hãy nhận bản thiết kế này để kỷ niệm thành tích của bạn.^   -Hội Bù Nhìn Hiếm Z.C." +
            "^^(Đã học công thức chế tạo: Bù Nhìn Cao Cấp)";
        online.ReadRarecrowLetter(error =>
        {
            refreshMailbox?.Invoke();
            if (error != null) NpcConversation.ShowNotice(error);
            else NpcConversation.ShowLetter(body, false, null);
        });
    }

    private static bool IsScarecrow(string itemId) =>
        itemId is "big_craftable_8" or "big_craftable_110" or "big_craftable_113" or "big_craftable_126" or
            "big_craftable_136" or "big_craftable_137" or "big_craftable_138" or "big_craftable_139" or
            "big_craftable_140" or "big_craftable_167";
}

/// <summary>
/// GiantCrop: a 3x3 clump that only the axe cuts; the server keeps its health
/// (upgradeLevel / 2 + 1 per swing) and hands over the 15-21 crops when it breaks.
/// </summary>
internal sealed class GiantCropClump : WorldResource
{
    private OnlineGiantCrop data;
    private Transform body;
    private bool pending;

    protected override Transform ShakeTarget => body != null ? body : transform;

    protected override void EnsureCollider()
    {
        if (GetComponent<Collider2D>() != null) return;
        var box = gameObject.AddComponent<BoxCollider2D>();
        box.size = new Vector2(2.9f, 2.9f);
    }

    internal void Setup(OnlineGiantCrop giant)
    {
        data = giant;
        requiredToolKind = PlayerItemKind.Axe;
        maxHealth = 3;
        health = Mathf.CeilToInt(giant.health);
        name = "Giant Crop";
        var child = new GameObject("Sprite");
        child.transform.SetParent(transform, false);
        body = child.transform;
        var renderer = child.AddComponent<SpriteRenderer>();
        Texture2D sheet = FarmPestView.Catalog?.cropsAtlas;
        int which = giant.harvestItemId switch { "object_254" => 1, "object_276" => 2, _ => 0 };
        // GiantCrop.draw: (112 + which * 48, 512, 48, 63), drawn from one tile above the clump.
        // The pivot puts the sprite's bottom-left at the clump's (-1.5, -1.5 + 1/16): the child stays at zero to shake.
        renderer.sprite = AtlasSprites.FromTop(sheet, 112 + which * 48, 512, 48, 63, new Vector2(0.5f, 23f / 63f));
        renderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y - 1.5f);
    }

    public override bool Hit(ItemUseContext context)
    {
        if (isBroken || data == null) return false;
        PlayerItemKind kind = context.Item != null ? context.Item.kind : PlayerItemKind.Material;
        if (!CanHarvest(context.Item?.itemData, kind)) return false;
        GameAudio.Play("axchop");
        Shake(0.06f, 0.15f);
        var online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        if (online == null || pending) return true;
        pending = true;
        int before = InBag(online.Snapshot, data.harvestItemId);
        Vector2 toFarmer = context.User != null ? ((Vector2)context.User.position - (Vector2)transform.position).normalized : Vector2.down;
        online.ChopGiantCrop(data.id, error =>
        {
            pending = false;
            if (this == null) return;
            if (error != null) { NpcConversation.ShowNotice(error); return; }
            bool gone = online.Snapshot?.farmPests?.giantCrops?.All(giant => giant.id != data.id) ?? false;
            if (!gone) return;
            isBroken = true;
            GameAudio.Play("stumpCrack");
            ItemData item = online.ResolveItem(data.harvestItemId);
            // What the bag took flies to the farmer; the rest lies on the ground (FruitTreeView draws it).
            int count = InBag(online.Snapshot, data.harvestItemId) - before;
            if (item != null && count > 0) WorldItemDrop.Spawn(item, count, transform.position, toFarmer, alreadyGranted: true);
            Destroy(gameObject);
        });
        return true;
    }

    private static int InBag(OnlineGameSnapshot snapshot, string itemId) =>
        snapshot?.inventory?.Where(stack => stack != null && stack.itemId != null &&
            (stack.itemId == itemId || stack.itemId.StartsWith(itemId + "@", StringComparison.Ordinal)))
            .Sum(stack => stack.amount) ?? 0;
}

/// <summary>
/// Crow (critter frames from 14, 32x32): pecks where it landed, and flies off with a caw when a
/// farmer comes within four tiles (6 px a frame sideways, 2 px up).
/// </summary>
internal sealed class FarmCrow : MonoBehaviour
{
    private const int BaseFrame = 14;
    private SpriteRenderer body;
    private Texture2D sheet;
    private bool flying, flip;
    private float frameTime, height;
    private int step;
    private readonly List<(int Frame, float Seconds, string Cue)> frames = new();

    private void Start()
    {
        sheet = FarmPestView.Catalog?.crittersAtlas;
        flip = UnityEngine.Random.value < 0.5f;
        body = new GameObject("Sprite").AddComponent<SpriteRenderer>();
        body.transform.SetParent(transform, false);
        body.sortingOrder = WorldSortOrder.GetOrder(transform.position.y - 0.4f, 0f, 2);
        Peck();
    }

    private void Show(int frame)
    {
        if (sheet == null || body == null) return;
        int perRow = Mathf.Max(1, sheet.width / 32);
        body.sprite = AtlasSprites.FromTop(sheet, frame % perRow * 32, frame / perRow * 32, 32, 32, new Vector2(0.5f, 0.25f));
        body.flipX = flip;
    }

    private void Peck()
    {
        frames.Clear();
        frames.Add((BaseFrame, 0.48f, null));
        frames.Add((BaseFrame + 1, 0.17f, null));
        frames.Add((BaseFrame + 2, 0.17f, null));
        int pecks = UnityEngine.Random.Range(1, 5);
        for (int i = 0; i < pecks; i++)
        {
            frames.Add((BaseFrame + 3, 0.07f, null));
            frames.Add((BaseFrame + 4, 0.1f, "shiny4"));
        }
        frames.Add((BaseFrame + 3, 0.1f, null));
        frames.Add((BaseFrame + 2, 0.07f, null));
        frames.Add((BaseFrame + 1, 0.07f, null));
        frames.Add((BaseFrame, 0.5f + UnityEngine.Random.Range(0f, 3f), null));
        step = 0;
        frameTime = 0f;
        Show(frames[0].Frame);
    }

    private void FlyAway(Vector2 farmer)
    {
        flying = true;
        if (UnityEngine.Random.value < 0.85f) GameAudio.Play("crow");
        flip = farmer.x <= transform.position.x;
        frames.Clear();
        foreach (int offset in new[] { 6, 7, 8, 9, 10, 7, 9, 8, 7 })
            frames.Add((BaseFrame + offset, 0.04f, offset == 10 ? "batFlap" : null));
        step = 0;
        frameTime = 0f;
        Show(frames[0].Frame);
    }

    private void Update()
    {
        if (body == null) return;
        var farmer = LocationManager.Instance?.LocalFarmer;
        if (!flying && farmer != null && Vector2.Distance(farmer.transform.position, transform.position) <= 4f)
            FlyAway(farmer.transform.position);
        if (flying)
        {
            // 6 and 2 pixels a frame at 60 fps, in tiles of 64 pixels.
            transform.position += new Vector3((flip ? 1f : -1f) * 5.625f * Time.deltaTime, 0f, 0f);
            height += 1.875f * Time.deltaTime;
            body.transform.localPosition = new Vector3(0f, height, 0f);
            body.sortingOrder = WorldSortOrder.LayerBuildings + 900;
            if (height > 12f) { Destroy(gameObject); return; }
        }
        if (frames.Count == 0) return;
        frameTime += Time.deltaTime;
        if (frameTime < frames[step].Seconds) return;
        frameTime = 0f;
        step++;
        if (step >= frames.Count)
        {
            if (!flying) { Peck(); return; }
            step = 0;
        }
        Show(frames[step].Frame);
        string cue = frames[step].Cue;
        if (cue != null && IsOnScreen()) GameAudio.Play(cue);
    }

    private bool IsOnScreen()
    {
        Camera camera = Camera.main;
        if (camera == null) return false;
        Vector3 view = camera.WorldToViewportPoint(transform.position);
        return view.x is >= -0.1f and <= 1.1f && view.y is >= -0.1f and <= 1.1f;
    }
}
