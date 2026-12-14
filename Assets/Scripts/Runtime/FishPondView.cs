using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Fish Pond (Buildings/FishPond.cs) on the farm. FarmRanchView draws the stone rim like every farm
/// building; this adds the water, the netting, the sign, the bucket, the request mark, the fish
/// (PondFishSilhouette, JumpingFish), the action button on the pond (FishPond.doAction), the watering
/// can and the fishing rod in its water, and Robin's blueprint picture.
/// </summary>
internal static class FishPondView
{
    internal const string Kind = "FishPond";
    internal const string Roe = "object_812";
    private static readonly HashSet<string> Signs = new(StringComparer.Ordinal)
        { "big_craftable_37", "big_craftable_38", "big_craftable_39" };
    private static bool requestPending;
    // A request cut off by a scene change (back to the title) never answers: start each scene unblocked.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPendingOnSceneLoad() =>
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => requestPending = false;
    /// <summary>Ponds whose new fish already jumped today (FishPond._hasAnimatedSpawnedFish).</summary>
    private static readonly Dictionary<string, int> spawnAnimatedOn = new(StringComparer.Ordinal);

    internal static Texture2D Art => FarmRanchAssets.Art("Fish Pond");
    internal static Texture2D ShadowTexture => FarmRanchAssets.Art("shadow");
    internal static Texture2D Objects => Resources.Load<Texture2D>("Maps/springobjects");

    internal static OnlineGameState LocalOnline => FarmMillJunimoView.LocalOnline;

    internal static OnlineFishPond PondState(string id)
    {
        var ponds = LocalOnline?.Snapshot?.fishPonds;
        return ponds == null || id == null ? null : Array.Find(ponds, pond => pond != null && pond.id == id);
    }

    internal static bool IsCoralPond(OnlineFishPond pond) => pond?.fish is "object_393" or "object_397";

    /// <summary>Object sheet index of a bag item ("fish_142", "object_393@2", "object_812#fish_128" -> 812).</summary>
    internal static int IndexOf(string itemId)
    {
        string id = ItemQuality.BaseId(itemId ?? "");
        int hash = id.IndexOf('#');
        if (hash > 0) id = id.Substring(0, hash);
        string digits = id.StartsWith("fish_", StringComparison.Ordinal) ? id.Substring(5)
            : id.StartsWith("object_", StringComparison.Ordinal) ? id.Substring(7) : "";
        return int.TryParse(digits, out int index) ? index : -1;
    }

    internal static Sprite ItemSprite(string itemId, Vector2 pivot)
    {
        int index = IndexOf(itemId);
        return index < 0 ? null : AtlasSprites.Cell(Objects, index, pivot: pivot);
    }

    /// <summary>FishPond.draw: the rim (0, 0, 80, 80) standing on the 5x5 footprint.</summary>
    internal static Sprite BuildingSprite(string kind) =>
        kind == Kind && Art != null ? AtlasSprites.FromTop(Art, 0, 0, 80, 80, Vector2.zero) : null;

    /// <summary>A Stardew pixel (64 per tile, y down) as a world position on the map.</summary>
    internal static Vector3 World(GameLocation map, Vector2 pixel) =>
        FarmMillJunimoView.World(map, pixel.x / 64f, pixel.y / 64f);

    internal static IEnumerable<OnlineRanchHome> FinishedPonds()
    {
        foreach (OnlineRanchHome home in FarmRanchView.Homes)
            if (home.kind == Kind && home.level >= 1) yield return home;
    }

    /// <summary>Building.CanRefillWateringCan: any tile of a finished pond.</summary>
    internal static bool IsPondTile(int x, int row)
    {
        foreach (OnlineRanchHome home in FinishedPonds())
            if (home.Contains(x, row)) return true;
        return false;
    }

    /// <summary>FishPond.isTileFishable: the inner 3x3 water of a finished pond; null when the point is not there.</summary>
    internal static OnlineRanchHome FishablePondAt(Vector3 world)
    {
        if (LocationManager.Instance?.CurrentLocation?.LocationName != "Farm") return null;
        Vector2Int tile = NpcPathfinder.WorldToTile(world);
        foreach (OnlineRanchHome home in FinishedPonds())
            if (tile.x > home.x && tile.x < home.x + home.width - 1 && tile.y > home.y && tile.y < home.y + home.height - 1)
                return home;
        return null;
    }

    internal static bool IsFishable(Vector3 world) => FishablePondAt(world) != null;

    /// <summary>FishingRod.calculateTimeUntilFishingBite: a pond with fish bites after FISHING_MILLISECONDS.</summary>
    internal static float? BiteWait(OnlineRanchHome pond)
    {
        OnlineFishPond state = pond == null ? null : PondState(pond.id);
        return state != null && state.population > 0 ? 1f : (float?)null;
    }

    // ── Robin's blueprint ───────────────────────────────────────────────────────────────────

    /// <summary>FishPond.drawInMenu: water, ripples, rim, the floating bob and the netting above, at 4x.</summary>
    internal static bool TryDrawInMenu(string kind, Rect box)
    {
        Texture2D art = kind == Kind ? Art : null;
        if (art == null) return false;
        if (Event.current.type != EventType.Repaint) return true;
        // 80 x 112 source pixels: the netting rises 32 px above the rim.
        float scale = Mathf.Min(4f, box.width / 80f, box.height / 112f);
        var size = new Vector2(80f, 112f) * scale;
        Vector2 at = box.center - size * 0.5f + new Vector2(0f, 32f * scale);
        Color previous = GUI.color;
        GUI.color = new Color(60f / 255f, 126f / 255f, 150f / 255f);
        Draw(art, new RectInt(0, 80, 80, 80), new Rect(at, new Vector2(80f, 80f) * scale));
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors != null)
        {
            GUI.color = FishPondDecor.FarmWaterColor();
            int frame = FishPondDecor.WaterFrame, position = FishPondDecor.WaterPosition;
            for (int ty = 0; ty < 5; ty++)
            for (int tx = 0; tx < 4; tx++)
            {
                var (destY, sourceOffset, height) = FishPondDecor.RippleRow(ty, position);
                if (height <= 0) continue;
                // Pond pixels are 64 to a tile; the menu draws 4 screen pixels per source pixel (16 per tile).
                var dest = new Rect(at + new Vector2((tx * 64f + 32f) / 4f, destY / 4f) * scale,
                    new Vector2(16f, height / 4f) * scale);
                Draw(cursors, new RectInt(frame * 64, FishPondDecor.WaterStrip(tx, ty) + sourceOffset, 64, height), dest);
            }
        }
        GUI.color = previous;
        Draw(art, new RectInt(0, 0, 80, 80), new Rect(at, new Vector2(80f, 80f) * scale));
        float bob = Time.time * 1000f % 2500f < 1250f ? 1f : 0f;
        Draw(art, new RectInt(16, 160, 48, 7), new Rect(at + new Vector2(16f, 11f + bob) * scale, new Vector2(48f, 7f) * scale));
        Draw(art, new RectInt(80, 0, 80, 48), new Rect(at + new Vector2(0f, -32f) * scale, new Vector2(80f, 48f) * scale));
        return true;
    }

    internal static void Draw(Texture2D texture, RectInt src, Rect rect) =>
        GUI.DrawTextureWithTexCoords(rect, texture, new Rect((float)src.x / texture.width,
            (float)(texture.height - src.y - src.height) / texture.height,
            (float)src.width / texture.width, (float)src.height / texture.height));

    // ── On the farm ─────────────────────────────────────────────────────────────────────────

    /// <summary>Adds the water and the fish to every finished pond (called on every farm redraw).</summary>
    internal static void Decorate(GameLocation map, Transform display, IReadOnlyList<OnlineRanchHome> homes)
    {
        foreach (OnlineRanchHome home in homes)
        {
            if (home.kind != Kind || home.level < 1) continue;
            var go = new GameObject("Fish Pond Decor");
            go.transform.SetParent(display, false);
            go.AddComponent<FishPondDecor>().Setup(map, home);
        }
    }

    internal static FishPondDecor DecorOf(string id)
    {
        foreach (FishPondDecor decor in FishPondDecor.All)
            if (decor != null && decor.Home?.id == id) return decor;
        return null;
    }

    internal static bool SpawnAnimationDue(string id, int day) =>
        !spawnAnimatedOn.TryGetValue(id, out int shown) || shown != day;

    internal static void SpawnAnimated(string id, int day) => spawnAnimatedOn[id] = day;

    private static OnlineStack HeldStack(PlayerInventory inventory, OnlineGameState online)
    {
        int slot = inventory.SelectedIndex;
        foreach (OnlineStack stack in online.Snapshot?.inventory ?? Array.Empty<OnlineStack>())
            if (stack != null && stack.slot == slot && stack.amount > 0) return stack;
        return null;
    }

    private static bool SameItem(string bagItem, string wanted) =>
        bagItem != null && wanted != null && (ItemQuality.BaseId(bagItem) == wanted || SameObject(bagItem, wanted));

    /// <summary>The same object index whatever its prefix or quality ("fish_152", "object_152@1").</summary>
    internal static bool SameObject(string a, string b)
    {
        if (a == null || b == null || a.IndexOf('#') >= 0 || b.IndexOf('#') >= 0) return false;
        int index = IndexOf(a);
        return index > 0 && index == IndexOf(b);
    }

    internal static string ItemName(string itemId) =>
        string.IsNullOrEmpty(itemId) ? "" : LocalOnline?.ResolveItem(itemId)?.displayName ?? itemId;

    /// <summary>FishPond.doAction: sign, bucket, request, new fish, then the pond menu.</summary>
    internal static bool TryInteract(GameLocation map, Vector2Int tile, Vector2 standing, PlayerInventory inventory,
        OnlineGameState online)
    {
        OnlineRanchHome home = null;
        foreach (OnlineRanchHome candidate in FinishedPonds())
            if (candidate.Contains(tile.x, tile.y)) home = candidate;
        if (home == null) return false;
        if ((map.TileCenter(tile.x, tile.y) - (Vector3)standing).sqrMagnitude > 2.2f * 2.2f) return false;
        if (requestPending) return true;
        OnlineFishPond pond = PondState(home.id);
        if (pond == null) return true;
        OnlineStack held = HeldStack(inventory, online);
        string heldId = held == null ? null : ItemQuality.BaseId(held.itemId);

        // performActiveObjectDropInAction: a sign goes on the pond (the old one comes back).
        if (heldId != null && Signs.Contains(heldId) && pond.sign != heldId)
        {
            Send(online, "sign", home, held, () => GameAudio.Play("axe"));
            return true;
        }
        if (!string.IsNullOrEmpty(pond.output))
        {
            Send(online, "collect", home, null, () => GameAudio.Play("coin"));
            return true;
        }
        if (heldId != null && pond.hasUnresolvedNeeds && SameItem(held.itemId, pond.neededItem))
        {
            bool last = pond.neededCount <= 1;
            string needed = pond.neededItem;
            Send(online, "give", home, held, () =>
            {
                FishPondDecor decor = DecorOf(home.id);
                decor?.ThrowIn(standing, held.itemId, last ? () =>
                {
                    GameAudio.Play("jingle1");
                    // ResolveNeeds: Game1.showGlobalMessage(PondQueryMenu.getCompletedRequestString).
                    HudToast.Show(FishPondMenu.CompletedText(pond, needed), null);
                } : null);
                if (last) decor?.AnimateHappyFish();
            });
            return true;
        }
        if (heldId != null && (heldId.StartsWith("fish_", StringComparison.Ordinal) || heldId is "object_393" or "object_397"))
        {
            Send(online, "add", home, held, () => DecorOf(home.id)?.ThrowIn(standing, held.itemId, null, true));
            return true;
        }
        // fishType >= 0: the pond menu, even after its last fish was fished out.
        if (!string.IsNullOrEmpty(pond.fish))
        {
            GameAudio.Play("bigSelect");
            FishPondMenu.Open(home.id, online);
            return true;
        }
        // Strings\Buildings:NoFish
        NpcConversation.ShowNotice("Ao này chưa có cá. Hãy cầm một con cá rồi bấm vào ao để thả cá.");
        return true;
    }

    private static void Send(OnlineGameState online, string action, OnlineRanchHome home, OnlineStack held, Action done)
    {
        requestPending = true;
        online.FishPondAction(action, home.id, held?.slot ?? -1, held?.itemId, error =>
        {
            requestPending = false;
            if (error != null) { NpcConversation.ShowNotice(error); return; }
            done?.Invoke();
        });
    }

    /// <summary>FishPond.performToolAction: an axe or pickaxe on a pond with a sign knocks it off.</summary>
    internal static bool TryHitSign(int x, int row)
    {
        if (LocationManager.Instance?.CurrentLocation?.LocationName != "Farm") return false;
        OnlineGameState online = LocalOnline;
        foreach (OnlineRanchHome home in FinishedPonds())
        {
            if (!home.Contains(x, row)) continue;
            OnlineFishPond pond = PondState(home.id);
            if (string.IsNullOrEmpty(pond?.sign) || online == null) return false;
            if (requestPending) return true;
            Send(online, "unsign", home, null, () => GameAudio.Play("hammer"));
            return true;
        }
        return false;
    }

    /// <summary>
    /// Characters/Dialogue/Willy "FullCrabPond" (the dialogue event FishPond.dayUpdate starts when a Crab pond
    /// holds 10 crabs): Willy smells the crabs on the farmer and hands over a Pearl ([797]). Talking to him
    /// within the 14 days gives these pages instead of his usual line; null otherwise.
    /// </summary>
    internal static List<NpcDialoguePage> WillyCrabPages(string npc, OnlineGameState online)
    {
        if (npc != "Willy" || online?.Snapshot?.fullCrabPondPending != true) return null;
        const string line = "*khịt khịt*... À... Cái mùi quen thuộc này. Cháu đang nuôi cua phải không?#$b#" +
            "Đúng là ${một chàng trai^một cô gái}$ hợp ý ta, @. Ha!$h#$b#" +
            "Đây, cầm lấy. Ta nhặt được nó ngoài bãi biển... Để dành cho một dịp đặc biệt đấy. " +
            "Đâu phải ngày nào cũng gặp được một người mê cua như ta!";
        string farmer = StartupSession.Farmer?.name ?? "farmer";
        bool male = StartupSession.Farmer == null || StartupSession.Farmer.gender != 1;
        List<NpcDialoguePage> pages = NpcDialogue.Parse(line, farmer, male);
        online.HearWillyCrabLine(error =>
        {
            if (error != null) { NpcConversation.ShowNotice(error); return; }
            ItemData pearl = online.ResolveItem("object_797");
            if (pearl != null) HudToast.ShowItem(pearl, 1);
        });
        return pages.Count > 0 ? pages : null;
    }

    /// <summary>The bobber in a pond: hook one of its fish (FishPond.CatchFish) as a normal fishing attempt.</summary>
    internal static void BeginPondCatch(OnlineGameState online, OnlineRanchHome pond,
        Action<StartupApiClient.FishAttemptResult, string> done)
    {
        online.FishInPond(pond.id, (result, error) =>
        {
            if (error != null || result == null) { done(null, error ?? "Không thể câu trong ao."); return; }
            done(new StartupApiClient.FishAttemptResult
            {
                attemptId = result.attemptId, fishItemId = result.fishItemId, size = result.size,
                treasure = result.treasure, pulled = result.pulled, amount = 1
            }, null);
        });
    }
}

/// <summary>
/// One pond's water and fish: FishPond.draw (water tinted by overrideWaterColor, ripples, the bob,
/// the netting, the sign with the fish and their number, the bucket, the request mark),
/// PondFishSilhouette, JumpingFish and the item thrown in (showObjectThrownIntoPondAnimation).
/// </summary>
internal sealed class FishPondDecor : MonoBehaviour
{
    internal static readonly List<FishPondDecor> All = new();
    private static readonly Color PondWater = new(60f / 255f, 126f / 255f, 150f / 255f);
    // GameLocation.seasonUpdate: the farm's waterColor by season.
    private static readonly Color[] SeasonWater =
    {
        new(120 / 255f, 200 / 255f, 1f), new(60 / 255f, 240 / 255f, 1f),
        new(1f, 130 / 255f, 200 / 255f), new(130 / 255f, 80 / 255f, 1f)
    };

    internal OnlineRanchHome Home { get; private set; }
    private GameLocation map;
    private Texture2D art, cursors;
    private int order;
    private SpriteRenderer water, bob, netting, signRenderer, signFish, signFishShadow, bucket, bubble, bubbleItem,
        bubbleTint, request;
    private Mesh rippleMesh;
    private Material rippleMaterial;
    private Vector3[] rippleVertices;
    private Vector2[] rippleUv;
    private Color[] rippleColors;
    private readonly List<SpriteRenderer> digits = new();
    private readonly List<Silhouette> silhouettes = new();
    private readonly List<JumpingFish> jumping = new();
    private readonly List<(SpriteRenderer Fish, SpriteRenderer Shadow)> corals = new();
    private float delayUntilSilhouetteAdded, timeUntilFishHop;
    private int fishToJump;
    private string shownFish;

    internal static int WaterFrame => (int)(Time.time * 5f) % 10;
    /// <summary>
    /// GameLocation.waterPosition on the farm: the ripples slide down 0.1 px a tick (6 px a second) and the
    /// two strips swap (waterTileFlip) each time it wraps at 64.
    /// </summary>
    internal static int WaterPosition => (int)(Time.time * 6f % 64f);
    private static bool WaterFlip => (int)(Time.time * 6f / 64f) % 2 == 1;

    /// <summary>
    /// FishPond.draw's water tiles on rows Y..Y+4 (pond pixels from the top): the top row is cropped by
    /// waterPosition, the middle rows slide up with it, the bottom row is 32 + waterPosition - 5 px tall.
    /// </summary>
    internal static (float DestY, int SourceOffset, int Height) RippleRow(int row, int position) => row switch
    {
        0 => (32f, position, 64 - position),
        4 => (5 * 64f - position - 32f, 0, 32 + position - 5),
        _ => (row * 64f + 32f - position, 0, 64)
    };

    /// <summary>GameLocation.drawWaterTile: two ripple strips at y 2064 and 2192, swapped on alternate tiles.</summary>
    internal static int WaterStrip(int tileX, int tileY) =>
        2064 + ((tileX + tileY) % 2 == 0 ? (WaterFlip ? 128 : 0) : (WaterFlip ? 0 : 128));

    internal static Color FarmWaterColor()
    {
        Color tint = SeasonWater[FarmDayClock.Instance != null ? Mathf.Clamp(FarmDayClock.Instance.SeasonIndex, 0, 3) : 0];
        return new Color(tint.r, tint.g, tint.b, 0.33f);
    }

    internal OnlineFishPond State => FishPondView.PondState(Home?.id);
    private Vector2 PondPixel => new(Home.x * 64f, Home.y * 64f);
    /// <summary>FishPond.GetCenterTile (X+2, Y+2) in pixels.</summary>
    internal Vector2 CenterPixel => new((Home.x + 2) * 64f, (Home.y + 2) * 64f);

    internal void Setup(GameLocation location, OnlineRanchHome home)
    {
        map = location;
        Home = home;
        art = FishPondView.Art;
        cursors = StardewUiAtlas.Cursors;
        All.Add(this);
        if (art == null) return;
        order = WorldSortOrder.GetOrder(FarmRanchView.FootprintOrigin(map, home.x, home.y, home.height).y);
        Vector2 top = PondPixel;
        water = Piece("Water", AtlasSprites.FromTop(art, 0, 80, 80, 80, Vector2.up), top, order - 4);
        if (cursors != null) CreateRipples(top);
        bob = Piece("Bob", AtlasSprites.FromTop(art, 16, 160, 48, 7, Vector2.up), top + new Vector2(64f, 44f), order + 1);
        netting = Piece("Netting", null, top + new Vector2(0f, -128f), order + 3);
        signRenderer = Piece("Sign", null, top + new Vector2(8f, 160f), order + 4);
        signFishShadow = Piece("Sign Fish Shadow", null, top + new Vector2(12f, 188f), order + 5);
        signFish = Piece("Sign Fish", null, top + new Vector2(15f, 185f), order + 6);
        signFishShadow.color = new Color(0f, 0f, 0f, 0.4f);
        signFishShadow.transform.localScale = signFish.transform.localScale = Vector3.one * 0.75f;
        // The bucket at (65, 59) * 4 and the bubble over the bucket tile (X+4, Y+4) - 2 tiles.
        bucket = Piece("Bucket", AtlasSprites.FromTop(art, 0, 160, 15, 16, Vector2.up), top + new Vector2(260f, 236f), order + 1);
        bubble = Piece("Bubble", cursors != null ? AtlasSprites.FromTop(cursors, 141, 465, 20, 24, Vector2.up) : null,
            top, order + 20);
        bubble.color = new Color(1f, 1f, 1f, 0.75f);
        bubbleItem = Piece("Bubble Item", null, top, order + 21);
        bubbleItem.color = new Color(1f, 1f, 1f, 0.75f);
        bubbleTint = Piece("Bubble Roe Colour", null, top, order + 22);
        request = Piece("Request", cursors != null ? AtlasSprites.FromTop(cursors, 403, 496, 5, 14, new Vector2(2f / 5f, 0f)) : null,
            top, order + 20);
        request.color = new Color(1f, 1f, 1f, 0.75f);
        // resetLocalState: the fish start spread over the water.
        OnlineFishPond state = State;
        shownFish = state?.fish;
        if (state != null && !FishPondView.IsCoralPond(state))
            for (int i = 0; i < state.population; i++)
            {
                var fish = new Silhouette(this);
                fish.Position = CenterPixel + new Vector2(Mathf.Lerp(-0.5f, 0.5f, UnityEngine.Random.value) * (Home.width - 2),
                    Mathf.Lerp(-0.5f, 0.5f, UnityEngine.Random.value) * (Home.height - 2)) * 64f;
                silhouettes.Add(fish);
            }
        Update();
    }

    private void OnDestroy()
    {
        All.Remove(this);
        if (rippleMesh != null) Destroy(rippleMesh);
        if (rippleMaterial != null) Destroy(rippleMaterial);
    }

    /// <summary>The 4x5 ripple tiles as one mesh whose quads follow waterPosition every frame.</summary>
    private void CreateRipples(Vector2 topPixel)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
        if (shader == null) return;
        var go = new GameObject("Ripples", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.transform.position = FishPondView.World(map, topPixel);
        rippleMesh = new Mesh { name = "Fish Pond ripples" };
        rippleMesh.MarkDynamic();
        rippleVertices = new Vector3[20 * 4];
        rippleUv = new Vector2[rippleVertices.Length];
        rippleColors = new Color[rippleVertices.Length];
        var indices = new int[20 * 6];
        for (int quad = 0; quad < 20; quad++)
        {
            int v = quad * 4, i = quad * 6;
            indices[i] = v; indices[i + 1] = v + 1; indices[i + 2] = v + 2;
            indices[i + 3] = v; indices[i + 4] = v + 2; indices[i + 5] = v + 3;
        }
        rippleMesh.vertices = rippleVertices;
        rippleMesh.uv = rippleUv;
        rippleMesh.colors = rippleColors;
        rippleMesh.triangles = indices;
        rippleMaterial = new Material(shader) { mainTexture = cursors };
        go.GetComponent<MeshFilter>().sharedMesh = rippleMesh;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = rippleMaterial;
        renderer.sortingOrder = order - 3;
    }

    private void UpdateRipples(Color color)
    {
        if (rippleMesh == null) return;
        int frame = WaterFrame, position = WaterPosition;
        for (int ty = 0, quad = 0; ty < 5; ty++)
        for (int tx = 0; tx < 4; tx++, quad++)
        {
            var (destY, sourceOffset, height) = RippleRow(ty, position);
            height = Mathf.Max(0, height);
            int v = quad * 4;
            // Pond pixels from the top-left: x right, y down; one tile is one world unit.
            float left = (tx * 64f + 32f) / 64f, right = left + 1f, top = -destY / 64f, bottom = top - height / 64f;
            rippleVertices[v] = new Vector3(left, bottom);
            rippleVertices[v + 1] = new Vector3(left, top);
            rippleVertices[v + 2] = new Vector3(right, top);
            rippleVertices[v + 3] = new Vector3(right, bottom);
            Rect uv = StardewUiAtlas.ToUv(new Rect(frame * 64, WaterStrip(Home.x + tx, Home.y + ty) + sourceOffset, 64, height),
                cursors.width, cursors.height);
            rippleUv[v] = new Vector2(uv.xMin, uv.yMin);
            rippleUv[v + 1] = new Vector2(uv.xMin, uv.yMax);
            rippleUv[v + 2] = new Vector2(uv.xMax, uv.yMax);
            rippleUv[v + 3] = new Vector2(uv.xMax, uv.yMin);
            for (int k = 0; k < 4; k++) rippleColors[v + k] = color;
        }
        rippleMesh.vertices = rippleVertices;
        rippleMesh.uv = rippleUv;
        rippleMesh.colors = rippleColors;
        rippleMesh.RecalculateBounds();
    }

    private SpriteRenderer Piece(string name, Sprite sprite, Vector2 pixel, int sortingOrder)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.position = FishPondView.World(map, pixel);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = sortingOrder;
        return renderer;
    }

    private void Place(Component piece, Vector2 pixel) => piece.transform.position = FishPondView.World(map, pixel);

    private void Update()
    {
        if (art == null || Home == null) return;
        OnlineFishPond state = State;
        if (state == null) return;
        if (state.fish != shownFish)
        {
            // OnFishTypeChanged: a new kind of fish starts from an empty pond.
            shownFish = state.fish;
            foreach (Silhouette fish in silhouettes) fish.Destroy();
            silhouettes.Clear();
            foreach (JumpingFish fish in jumping) fish.Destroy();
            jumping.Clear();
        }
        bool tinted = state.waterColor != null && state.waterColor.Length >= 3;
        Color overrideColor = tinted ? new Color(state.waterColor[0] / 255f, state.waterColor[1] / 255f,
            state.waterColor[2] / 255f) : Color.white;
        water.color = tinted ? overrideColor : PondWater;
        Color rippleColor = tinted ? new Color(overrideColor.r, overrideColor.g, overrideColor.b, 0.5f) : FarmWaterColor();
        UpdateRipples(rippleColor);
        // The bob floats only on plain water.
        bob.enabled = !tinted;
        if (bob.enabled) Place(bob, PondPixel + new Vector2(64f, 44f + (Time.time * 1000f % 2500f < 1250f ? 4f : 0f)));
        netting.enabled = state.nettingStyle < 3;
        if (netting.enabled) netting.sprite = AtlasSprites.FromTop(art, 80, state.nettingStyle * 48, 80, 48, Vector2.up);
        UpdateSign(state);
        UpdateBucket(state);
        UpdateRequest(state);
        UpdateFish(state, Time.deltaTime);
    }

    private void UpdateSign(OnlineFishPond state)
    {
        Texture2D craftables = Resources.Load<NpcCatalog>("NpcCatalog")?.craftablesAtlas;
        int index = string.IsNullOrEmpty(state.sign) ? -1 : FishPondView.IndexOf(state.sign.Replace("big_craftable_", "object_"));
        signRenderer.enabled = index >= 0 && craftables != null;
        bool showFish = signRenderer.enabled && !string.IsNullOrEmpty(state.fish);
        signFish.enabled = signFishShadow.enabled = showFish;
        foreach (SpriteRenderer digit in digits) digit.enabled = false;
        if (!signRenderer.enabled) return;
        signRenderer.sprite = AtlasSprites.FromTop(craftables, index % 8 * 16, index / 8 * 32, 16, 32, Vector2.up);
        if (!showFish) return;
        signFish.sprite = signFishShadow.sprite = FishPondView.ItemSprite(state.fish, Vector2.up);
        // Utility.drawTinyDigits: the fish count at 3x, light yellow.
        string count = state.population.ToString();
        Vector2 at = PondPixel + new Vector2(40f + (state.population < 10 ? 8f : 0f), 224f);
        for (int i = 0; i < count.Length && cursors != null; i++)
        {
            if (digits.Count <= i)
            {
                SpriteRenderer created = Piece("Digit", null, at, order + 7);
                created.transform.localScale = Vector3.one * 0.75f;
                created.color = new Color(1f, 1f, 224f / 255f);
                digits.Add(created);
            }
            SpriteRenderer digit = digits[i];
            digit.enabled = true;
            Rect source = StardewUiAtlas.TinyDigitSource(count[i]);
            digit.sprite = AtlasSprites.FromTop(cursors, (int)source.x, (int)source.y, 5, 7, Vector2.up);
            Place(digit, at + new Vector2(i * 6f * 3f, 0f));
        }
    }

    private void UpdateBucket(OnlineFishPond state)
    {
        bool full = !string.IsNullOrEmpty(state.output);
        bucket.enabled = bubble.enabled = bubbleItem.enabled = full;
        bubbleTint.enabled = false;
        if (!full) return;
        float wave = 4f * (float)Math.Round(Math.Sin(Time.time * 1000f / 250f), 2);
        Vector2 bubbleAt = new Vector2((Home.x + 4) * 64f, (Home.y + 4) * 64f) + new Vector2(0f, -128f + wave);
        Place(bubble, bubbleAt);
        Sprite item = FishPondView.ItemSprite(state.output, new Vector2(0.5f, 0.5f));
        bubbleItem.sprite = item;
        Place(bubbleItem, bubbleAt + new Vector2(40f, 36f));
        // ColoredObject: Roe's coloured half (sheet index + 1) over the plain roe.
        if (FishPondView.IndexOf(state.output) == 812)
        {
            bubbleTint.enabled = true;
            bubbleTint.sprite = AtlasSprites.Cell(FishPondView.Objects, 813);
            Color roe = RoeColor(state.fish);
            bubbleTint.color = new Color(roe.r, roe.g, roe.b, 0.75f);
            Place(bubbleTint, bubbleAt + new Vector2(40f, 36f));
        }
    }

    /// <summary>
    /// FishPond.GetFishProduce: TailoringMenu.GetDyeColor of the fish, Orange without one, dark for Sturgeon.
    /// The fish colour tags (Data/ObjectContextTags) are not in this repository, so every other roe is orange.
    /// </summary>
    internal static Color RoeColor(string fish) => FishPondRoeIcons.RoeColor(fish);

    private void UpdateRequest(OnlineFishPond state)
    {
        request.enabled = state.hasUnresolvedNeeds;
        if (!request.enabled) return;
        // The "!" bobbing over the request tile (X+2, Y+2).
        float wave = 3f * (float)Math.Round(Math.Sin(Time.time * 1000f / 250f), 2);
        Place(request, new Vector2((Home.x + 2) * 64f + 32f, (Home.y + 2) * 64f + 32f + wave - 32f));
    }

    // ── Fish ────────────────────────────────────────────────────────────────────────────────

    private void UpdateFish(OnlineFishPond state, float time)
    {
        if (FishPondView.IsCoralPond(state))
        {
            UpdateCorals(state);
            return;
        }
        foreach (var (fish, shadow) in corals) { Destroy(fish.gameObject); Destroy(shadow.gameObject); }
        corals.Clear();
        int day = FarmDayClock.Instance?.Day ?? 0;
        // Update: the day's new fish jumps once, 2-5 s after the pond comes into view.
        if (state.hasSpawnedFish && fishToJump <= 0 && FishPondView.SpawnAnimationDue(Home.id, day) && OnScreen())
        {
            FishPondView.SpawnAnimated(Home.id, day);
            fishToJump = 1;
            timeUntilFishHop = UnityEngine.Random.Range(2f, 5f);
        }
        if (delayUntilSilhouetteAdded > 0f) delayUntilSilhouetteAdded = Mathf.Max(0f, delayUntilSilhouetteAdded - time);
        if (fishToJump > 0 && timeUntilFishHop > 0f)
        {
            timeUntilFishHop -= time;
            if (timeUntilFishHop <= 0f && JumpFish())
            {
                fishToJump--;
                timeUntilFishHop = UnityEngine.Random.Range(0.15f, 0.25f);
            }
        }
        while (silhouettes.Count > state.population - jumping.Count && silhouettes.Count > 0)
        {
            silhouettes[0].Destroy();
            silhouettes.RemoveAt(0);
        }
        if (delayUntilSilhouetteAdded <= 0f)
            while (silhouettes.Count < state.population - jumping.Count)
                silhouettes.Add(new Silhouette(this));
        foreach (Silhouette fish in silhouettes) fish.Update(time, silhouettes, state.population);
        for (int i = 0; i < jumping.Count; i++)
        {
            if (!jumping[i].Update(time)) continue;
            silhouettes.Add(new Silhouette(this) { Position = jumping[i].Position });
            jumping[i].Destroy();
            jumping.RemoveAt(i);
            i--;
        }
    }

    /// <summary>FishPond.draw for Coral and Sea Urchins: they sit still at ten fixed spots.</summary>
    private void UpdateCorals(OnlineFishPond state)
    {
        foreach (Silhouette fish in silhouettes) fish.Destroy();
        silhouettes.Clear();
        Vector2[] spots =
        {
            new(0f, 0f), new(48f, 32f), new(80f, 72f), new(140f, 28f), new(96f, 0f),
            new(0f, 96f), new(140f, 80f), new(64f, 120f), new(140f, 140f), new(0f, 150f)
        };
        while (corals.Count > state.population)
        {
            Destroy(corals[^1].Fish.gameObject);
            Destroy(corals[^1].Shadow.gameObject);
            corals.RemoveAt(corals.Count - 1);
        }
        while (corals.Count < state.population)
        {
            int n = (corals.Count + state.seedOffset) % 10;
            Vector2 at = PondPixel + new Vector2(64f, 64f) + spots[n];
            SpriteRenderer shadow = Piece("Coral Shadow", FishPondView.ShadowTexture != null
                ? AtlasSprites.Get(FishPondView.ShadowTexture, new Rect(0, 0, FishPondView.ShadowTexture.width,
                    FishPondView.ShadowTexture.height), Vector2.up) : null, at + new Vector2(7f, 32f), order - 2);
            shadow.transform.localScale = Vector3.one * 0.75f;
            SpriteRenderer fish = Piece("Coral", FishPondView.ItemSprite(state.fish, Vector2.up), at, order - 1);
            fish.transform.localScale = Vector3.one * 0.75f;
            fish.color = new Color(1f, 1f, 1f, 0.75f);
            fish.flipX = n % 3 == 0;
            corals.Add((fish, shadow));
        }
    }

    private bool OnScreen()
    {
        Camera camera = Camera.main;
        if (camera == null) return true;
        Vector3 view = camera.WorldToViewportPoint(FishPondView.World(map, CenterPixel + new Vector2(32f, 32f)));
        return view.x is > -0.1f and < 1.1f && view.y is > -0.1f and < 1.1f;
    }

    /// <summary>FishPond.JumpFish: a random fish leaps to the pond's centre.</summary>
    private bool JumpFish()
    {
        if (silhouettes.Count == 0) return false;
        int pick = UnityEngine.Random.Range(0, silhouettes.Count);
        Silhouette fish = silhouettes[pick];
        silhouettes.RemoveAt(pick);
        fish.Destroy();
        jumping.Add(new JumpingFish(this, fish.Position, CenterPixel + new Vector2(32f, 32f)));
        return true;
    }

    /// <summary>FishPond.AnimateHappyFish: every fish jumps, one after another, after a second.</summary>
    internal void AnimateHappyFish()
    {
        fishToJump = State?.population ?? 0;
        timeUntilFishHop = 1f;
    }

    /// <summary>
    /// FishPond.showObjectThrownIntoPondAnimation: the item arcs from the farmer into the pond's centre,
    /// lands with a splash and the "waterSlosh"; a new fish's silhouette appears only then.
    /// </summary>
    internal void ThrowIn(Vector2 from, string itemId, Action landed, bool newFish = false)
    {
        GameAudio.Play("throwDownITem");
        // Farmer.position: the top-left of the farmer's 64 px tile, half a tile above and left of the feet.
        Vector2 farmer = ToPixel(from) - new Vector2(32f, 32f);
        Vector2 center = CenterPixel;
        const float gravity = 1f / 400f;
        float timer;
        Vector2 motion;
        float dx = center.x + 32f - farmer.x, dy = center.y + 32f - farmer.y;
        if (Mathf.Abs(dx) > Mathf.Abs(dy))
        {
            // Facing left or right: a high lob that lands on the pond's centre.
            float distance = Vector2.Distance(farmer, center);
            float drop = center.y + 32f - farmer.y;
            float run = distance - 8f;
            float lift = run * Mathf.Sqrt(gravity / (2f * (run + 96f)));
            timer = 2f * (lift / gravity) + (Mathf.Sqrt(lift * lift + 2f * gravity * 96f) - lift) / gravity + drop;
            float slow = 0f;
            if (drop > 0f)
            {
                slow = drop / 832f;
                timer += slow * 200f;
            }
            motion = new Vector2((dx < 0f ? -1f : 1f) * (lift - slow), -lift * 3f / 2f);
        }
        else
        {
            // Facing up or down: thrown straight over the rim.
            bool up = dy < 0f;
            float distance = Vector2.Distance(farmer, center);
            float height = Mathf.Abs(distance);
            if (up)
            {
                distance = -distance;
                height += 64f;
            }
            float across = center.x - farmer.x;
            float speed = Mathf.Sqrt(2f * gravity * height);
            float flight = (Mathf.Sqrt(Mathf.Max(0f, 2f * (height - distance) / gravity)) + speed / gravity) * 1.05f;
            timer = (up ? flight * 0.7f : flight * 2.5f) - Mathf.Abs(across) / (up ? 100f : 2f);
            motion = new Vector2(across / (up ? 900f : 1000f), -speed);
        }
        timer = Mathf.Clamp(timer, 100f, 3000f);
        if (newFish) delayUntilSilhouetteAdded = timer / 1000f;
        StartCoroutine(Throw(farmer + new Vector2(0f, -64f), motion, new Vector2(0f, gravity), timer, itemId, landed));
    }

    /// <summary>A world position as a Stardew pixel on this map (64 per tile, y down).</summary>
    private Vector2 ToPixel(Vector2 world)
    {
        Vector3 origin = map.TileCenter(0, 0);
        return new Vector2((world.x - origin.x + 0.5f) * 64f, (0.5f - (world.y - origin.y)) * 64f);
    }

    /// <summary>TemporaryAnimatedSprite with timeBasedMotion: motion and acceleration in pixels per millisecond.</summary>
    private System.Collections.IEnumerator Throw(Vector2 topLeft, Vector2 motion, Vector2 acceleration, float timer,
        string itemId, Action landed)
    {
        SpriteRenderer item = Piece("Thrown", FishPondView.ItemSprite(itemId, Vector2.up), topLeft, order + 30);
        Sprite roe = FishPondRoeIcons.For(itemId);
        if (roe != null) item.sprite = roe;
        for (float elapsed = 0f; elapsed < timer;)
        {
            float step = Mathf.Min(Time.deltaTime * 1000f, timer - elapsed);
            elapsed += step;
            topLeft += motion * step;
            motion += acceleration * step;
            Place(item, topLeft + (roe != null ? new Vector2(32f, 32f) : Vector2.zero));
            yield return null;
        }
        Destroy(item.gameObject);
        Splash(FishPondView.World(map, CenterPixel + new Vector2(32f, 32f)), true);
        GameAudio.Play("waterSlosh");
        landed?.Invoke();
    }

    /// <summary>TemporaryAnimatedSprite 28 (two frames, 100 ms), plus the ripples (animations 0, 0) of a thrown item.</summary>
    internal void Splash(Vector3 center, bool ripplesToo)
    {
        SheetAnimation.PlayOnce(28, center, Color.white, order + 25, 2, 0.1f);
        if (!ripplesToo) return;
        SheetAnimation.PlayOnce(0, center, Color.white, order - 1, 8, 0.055f);
        for (int i = 0; i < 2; i++)
            SheetAnimation.PlayOnce(0, center + new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), -UnityEngine.Random.Range(-0.25f, 0.5f)),
                Color.white, order - 1, 8, i == 0 ? 0.065f : 0.075f);
    }

    internal SpriteRenderer NewFishRenderer(string name, int sortingOrder) =>
        Piece(name, FishPondView.ItemSprite(State?.fish, new Vector2(0.5f, 0.5f)), CenterPixel, sortingOrder);

    internal SpriteRenderer NewShadowRenderer(int sortingOrder)
    {
        Texture2D shadow = FishPondView.ShadowTexture;
        return Piece("Shadow", shadow == null ? null : AtlasSprites.Get(shadow, new Rect(0, 0, shadow.width, shadow.height),
            new Vector2(0.5f, 0.5f)), CenterPixel, sortingOrder);
    }

    internal int Order => order;
    internal Vector2 TopLeftPixel => PondPixel;
    internal GameLocation Map => map;

    /// <summary>PondFishSilhouette: a dark fish shape that drifts, darts now and then and keeps away from the others.</summary>
    internal sealed class Silhouette
    {
        private readonly FishPondDecor pond;
        private readonly SpriteRenderer renderer;
        private readonly bool upright;
        internal Vector2 Position;
        private Vector2 velocity;
        private float nextDart, age, wiggleTimer, sinkAmount = 1f, randomOffset;
        private bool flipped;

        internal Silhouette(FishPondDecor owner)
        {
            pond = owner;
            renderer = owner.NewFishRenderer("Fish Silhouette", owner.Order - 2);
            // fish_upright (Data/ObjectContextTags is not in this repository): the eel-like fish stand up.
            upright = FishPondView.IndexOf(owner.State?.fish) is 148 or 162 or 734 or 151 or 798 or 149 or 799;
            Position = owner.CenterPixel + new Vector2(32f, 32f);
            randomOffset = Mathf.Lerp(0f, 500f, UnityEngine.Random.value);
            ResetDartTime();
        }

        private void ResetDartTime() => nextDart = Mathf.Lerp(20f, 40f, UnityEngine.Random.value);

        internal bool IsMoving => velocity.sqrMagnitude > 0f;

        internal void Destroy()
        {
            if (renderer != null) UnityEngine.Object.Destroy(renderer.gameObject);
        }

        internal void Update(float time, List<Silhouette> others, int population)
        {
            nextDart -= time;
            age += time;
            wiggleTimer += time;
            if (nextDart <= 0f || nextDart <= 0.5f && UnityEngine.Random.value < 0.1f)
            {
                ResetDartTime();
                int direction = UnityEngine.Random.Range(0, 2) * 2 - 1;
                flipped = direction < 0;
                velocity = new Vector2(direction * Mathf.Lerp(50f, 100f, UnityEngine.Random.value),
                    Mathf.Lerp(-50f, 50f, UnityEngine.Random.value));
            }
            bool moving = false;
            if (velocity.sqrMagnitude > 0f)
            {
                moving = true;
                wiggleTimer += time * 30f;
                sinkAmount = Mathf.MoveTowards(sinkAmount, 0f, 2f * time);
            }
            else sinkAmount = Mathf.MoveTowards(sinkAmount, 1f, 1f * time);
            Position += velocity * time;
            foreach (Silhouette other in others)
            {
                if (other == this) continue;
                float mine = IsMoving ? 0f : 30f, theirs = other.IsMoving ? 0f : 30f;
                if (Mathf.Abs(other.Position.x - Position.x) < 32f)
                {
                    if (other.Position.x > Position.x) { other.Position.x += theirs * time; Position.x -= mine * time; }
                    else { other.Position.x -= theirs * time; Position.x += mine * time; }
                }
                if (Mathf.Abs(other.Position.y - Position.y) < 32f)
                {
                    if (other.Position.y > Position.y) { other.Position.y += theirs * time; Position.y -= time; }
                    else { other.Position.y -= theirs * time; Position.y += time; }
                }
            }
            velocity.x = Mathf.MoveTowards(velocity.x, 0f, 50f * time);
            velocity.y = Mathf.MoveTowards(velocity.y, 0f, 20f * time);
            const float margin = 1.3f;
            OnlineRanchHome home = pond.Home;
            float right = (home.x + home.width - margin) * 64f, left = (home.x + margin) * 64f;
            float bottom = (home.y + home.height - margin) * 64f, top = (home.y + margin) * 64f;
            if (Position.x > right || Position.x < left)
            {
                Position.x = Mathf.Clamp(Position.x, left, right);
                velocity.x *= -1f;
                if (moving && (UnityEngine.Random.value < 0.25f || Mathf.Abs(velocity.x) > 30f)) flipped = !flipped;
            }
            if (Position.y > bottom || Position.y < top)
            {
                Position.y = Mathf.Clamp(Position.y, top, bottom);
                velocity.y *= -1f;
            }
            Draw(population);
        }

        /// <summary>PondFishSilhouette.Draw: black at 15-25 %, tilted 45 degrees unless upright, smaller in a full pond.</summary>
        private void Draw(int population)
        {
            if (renderer == null) return;
            float rotation = (upright ? 0f : Mathf.PI / 4f) + Mathf.Sin(wiggleTimer + randomOffset) * 2f * Mathf.PI / 180f;
            if (velocity.y < 0f) rotation -= 0.1745329f;
            if (velocity.y > 0f) rotation += 0.1745329f;
            if (flipped) rotation = -rotation;
            float size = Mathf.Lerp(0.75f, 0.65f, Mathf.Clamp01(sinkAmount)) * Mathf.Lerp(1f, 0.75f, population / 10f);
            Vector2 drawn = Position;
            drawn.y += Mathf.Sin(age * 2f + randomOffset) * 5f;
            drawn.y += (int)(sinkAmount * 4f);
            float alpha = Mathf.Lerp(0.25f, 0.15f, Mathf.Clamp01(sinkAmount));
            renderer.transform.position = FishPondView.World(pond.Map, drawn);
            // XNA rotations turn clockwise on screen; Unity's turn anticlockwise.
            renderer.transform.rotation = Quaternion.Euler(0f, 0f, -rotation * Mathf.Rad2Deg);
            renderer.transform.localScale = Vector3.one * size;
            renderer.flipX = flipped;
            renderer.color = new Color(0f, 0f, 0f, alpha);
        }
    }

    /// <summary>JumpingFish: a fish leaps in an arc from where it swam to the pond's centre, splashing at both ends.</summary>
    internal sealed class JumpingFish
    {
        private readonly FishPondDecor pond;
        private readonly SpriteRenderer renderer, shadow;
        private readonly Vector2 start, end;
        private readonly float jumpHeight, angularVelocity;
        private readonly bool flipped;
        private const float JumpTime = 1f;
        private float age, angle;
        internal Vector2 Position;

        internal JumpingFish(FishPondDecor owner, Vector2 from, Vector2 to)
        {
            pond = owner;
            angularVelocity = UnityEngine.Random.Range(20f, 40f) * Mathf.PI / 180f;
            start = Position = from;
            end = to;
            flipped = start.x > end.x;
            jumpHeight = UnityEngine.Random.Range(75f, 100f);
            renderer = owner.NewFishRenderer("Jumping Fish", owner.Order + 12);
            renderer.flipX = flipped;
            shadow = owner.NewShadowRenderer(owner.Order + 11);
            shadow.color = new Color(1f, 1f, 1f, 0.5f);
            shadow.transform.localScale = Vector3.one * 0.5f;
            Splash();
            Draw();
        }

        private void Splash()
        {
            if (LocationManager.Instance?.CurrentLocation?.LocationName != "Farm") return;
            GameAudio.Play("dropItemInWater");
            pond.Splash(FishPondView.World(pond.Map, Position), false);
        }

        /// <summary>True when the fish is back in the water.</summary>
        internal bool Update(float time)
        {
            age += time;
            angle += angularVelocity * time;
            if (age >= JumpTime)
            {
                age = time;
                Splash();
                return true;
            }
            Position = Vector2.Lerp(start, end, age / JumpTime);
            Draw();
            return false;
        }

        private void Draw()
        {
            float turn = flipped ? -angle : angle;
            Vector2 drawn = Position + new Vector2(0f, Mathf.Sin(age / JumpTime * Mathf.PI) * -jumpHeight);
            if (renderer != null)
            {
                renderer.transform.position = FishPondView.World(pond.Map, drawn);
                renderer.transform.rotation = Quaternion.Euler(0f, 0f, -turn * Mathf.Rad2Deg);
            }
            if (shadow != null) shadow.transform.position = FishPondView.World(pond.Map, Position);
        }

        internal void Destroy()
        {
            if (renderer != null) UnityEngine.Object.Destroy(renderer.gameObject);
            if (shadow != null) UnityEngine.Object.Destroy(shadow.gameObject);
        }
    }
}
