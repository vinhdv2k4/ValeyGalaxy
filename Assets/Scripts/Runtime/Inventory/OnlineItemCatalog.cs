using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// The server's item catalog (/api/catalog/items) kept for prices and categories: loaded once a
/// session, looked up by base id (quality "@" and preserve "#" parts removed).
/// </summary>
internal static class ItemCatalogInfo
{
    private static Dictionary<string, StartupApiClient.CatalogItem> byId;
    private static bool loading;

    internal static void EnsureLoaded(MonoBehaviour host, StartupApiClient api)
    {
        if (byId != null || loading || host == null || api == null) return;
        loading = true;
        host.StartCoroutine(api.LoadCatalogItems((items, error) =>
        {
            loading = false;
            if (items == null) return;
            var map = new Dictionary<string, StartupApiClient.CatalogItem>(StringComparer.Ordinal);
            foreach (var item in items)
                if (item != null && !string.IsNullOrEmpty(item.id)) map[item.id] = item;
            byId = map;
            byIndex = new Dictionary<int, StartupApiClient.CatalogItem>();
            foreach (var item in map.Values)
                if (item.objectIndex >= 0) byIndex[item.objectIndex] = item;
        }));
    }

    private static Dictionary<int, StartupApiClient.CatalogItem> byIndex;

    /// <summary>Data/ObjectInformation price of an object index (CollectionsPage's value), or -1.</summary>
    internal static int ObjectPrice(int index)
    {
        if (byId == null || index < 0) return -1;
        StartupApiClient.CatalogItem item = byIndex != null && byIndex.TryGetValue(index, out var named) ? named
            : byId.TryGetValue("object_" + index, out var plain) ? plain
            : byId.TryGetValue("fish_" + index, out var fish) ? fish : null;
        return item != null && item.sellPrice > 0 ? item.sellPrice : -1;
    }

    /// <summary>The item id of an object index ("object_24" is called "parsnip"), as the server's ObjectItemIds.ForIndex.</summary>
    internal static string ObjectId(int index) =>
        byIndex != null && byIndex.TryGetValue(index, out var named) ? named.id : "object_" + index;

    /// <summary>
    /// Data/ObjectInformation index and category of any item id; "fish_145" shares them with "object_145". Index -1
    /// when it is no object, category 0 when it has none (or the catalog is not here yet, fish excepted).
    /// </summary>
    internal static (int Index, int Category) ObjectOf(string itemId)
    {
        string id = ItemQuality.BaseId(itemId) ?? "";
        int hash = id.IndexOf('#');
        if (hash > 0) id = id.Substring(0, hash);
        bool fish = id.StartsWith("fish_", StringComparison.Ordinal);
        int index = -1;
        if ((fish || id.StartsWith("object_", StringComparison.Ordinal)) &&
            int.TryParse(id.Substring(id.IndexOf('_') + 1), out int parsed)) index = parsed;
        var item = Get(fish && index >= 0 ? "object_" + index : id) ?? Get(id);
        if (index < 0 && item != null) index = item.objectIndex;
        int category = item?.objectCategory ?? 0;
        return (index, category == 0 && fish ? -4 : category);
    }

    internal static StartupApiClient.CatalogItem Get(string itemId)
    {
        if (byId == null || string.IsNullOrEmpty(itemId)) return null;
        // A preserve ("object_348#object_398") is its output item (Wine) for category and edibility.
        string id = ItemQuality.BaseId(itemId);
        int hash = id.IndexOf('#');
        if (hash > 0) id = id.Substring(0, hash);
        return byId.TryGetValue(id, out var item) ? item : null;
    }

    /// <summary>
    /// Price of one preserve, as the server's JsonItemCatalog.TryGetPreserved and Object.cs
    /// (Wine x3, Juice x2.25, Jelly/Pickles x2 + 50, Honey x2 + 100, Roe /2 + 30, Aged Roe x1 + 60).
    /// </summary>
    private static int PreservePrice(string baseId)
    {
        int hash = baseId.IndexOf('#');
        var rule = ArtisanData.PreserveRuleFor(baseId.Substring(0, hash));
        if (rule == null || byId == null || !byId.TryGetValue(baseId.Substring(hash + 1), out var source) ||
            source.sellPrice <= 0) return -1;
        // Aged Roe is twice the roe, whose half fish price is cut to a whole number.
        if (baseId.StartsWith("object_447#", StringComparison.Ordinal)) return (source.sellPrice / 2 + 30) * 2;
        return (int)(source.sellPrice * (double)rule.multiplier) + rule.add;
    }

    /// <summary>
    /// Object.sellToStorePrice for one: price * (1 + quality * 0.25); -1 when unknown (preserves,
    /// items the catalog does not price).
    /// </summary>
    internal static int SellPrice(string itemId)
    {
        string baseId = ItemQuality.BaseId(itemId);
        if (baseId != null && baseId.IndexOf('#') > 0)
        {
            int preserve = PreservePrice(baseId);
            return preserve <= 0 ? -1 : (int)(preserve * (1.0 + ItemQuality.Of(itemId) * 0.25));
        }
        var item = Get(itemId);
        if (item == null || item.sellPrice <= 0) return -1;
        return (int)(item.sellPrice * (1.0 + ItemQuality.Of(itemId) * 0.25));
    }

    private static readonly Color32 AnimalColor = new(255, 0, 100, 255), ResourceColor = new(64, 102, 114, 255),
        MineralColor = new(110, 0, 90, 255);

    /// <summary>Object.getCategoryName / getCategoryColor, in Vietnamese; null when the original shows none.</summary>
    internal static (string Name, Color Color)? Category(ItemData data)
    {
        if (data == null) return null;
        var item = Get(data.itemId);
        if (item?.category == "Furniture") return ("Nội thất", new Color32(100, 25, 190, 255));
        if (item?.category == "Boot") return ("Giày", Color.black);
        string id = ItemQuality.BaseId(data.itemId) ?? "";
        int index = item != null && item.objectIndex >= 0 ? item.objectIndex
            : id.StartsWith("object_", StringComparison.Ordinal) && int.TryParse(id.Substring(7), out int parsed) ? parsed : -1;
        if (index >= 0 && MuseumPieces.IsArtifact(index)) return ("Cổ vật", MineralColor);
        int category = item?.objectCategory ?? 0;
        if (category == 0 && item != null)
            category = item.category switch
            {
                "Vegetable" or "Crop" => -75, "Fruit" => -79, "Fish" => -4, "Egg" => -5, "Milk" => -6,
                "AnimalProduct" => -18, "Artisan" => -26, "Seeds" => -74, "Mineral" => -2, "Resource" => -15,
                _ => 0
            };
        return category switch
        {
            -81 => ("Đồ hái lượm", new Color32(10, 130, 50, 255)),
            -80 => ("Hoa", new Color32(219, 54, 211, 255)),
            -79 => ("Trái cây", new Color32(255, 20, 147, 255)),
            -75 => ("Rau củ", new Color32(0, 128, 0, 255)),
            -74 => ("Hạt giống", new Color32(165, 42, 42, 255)),
            -28 => ("Chiến lợi phẩm quái vật", new Color32(50, 10, 70, 255)),
            -27 or -26 => ("Hàng thủ công", new Color32(0, 155, 111, 255)),
            -25 or -7 => ("Nấu ăn", -7 == category ? new Color32(220, 60, 0, 255) : (Color32)Color.black),
            -24 => ("Trang trí", new Color32(221, 160, 221, 255)),
            -22 => ("Đồ câu cá", new Color32(0, 139, 139, 255)),
            -21 => ("Mồi câu", new Color32(139, 0, 0, 255)),
            -20 => ("Rác", new Color32(169, 169, 169, 255)),
            -19 => ("Phân bón", new Color32(112, 128, 144, 255)),
            -18 or -14 or -6 or -5 => ("Sản phẩm động vật", AnimalColor),
            -16 or -15 => ("Tài nguyên", ResourceColor),
            -12 or -2 => ("Khoáng vật", MineralColor),
            -8 => ("Chế tạo", new Color32(148, 61, 40, 255)),
            -4 => ("Cá", new Color32(0, 0, 139, 255)),
            _ => null
        };
    }
}

/// <summary>
/// Turns server item ids into ItemData: bundled assets from Resources/OnlineItems, then
/// preserves ("#"), quality ("@"), seeds, fish, animal tools, shop, mine and atlas objects.
/// Every id is built once and cached.
/// </summary>
internal sealed class OnlineItemCatalog
{
    private readonly Dictionary<string, ItemData> items = new(StringComparer.Ordinal);

    /// <summary>Supplies the objects and big craftables atlases for icons.</summary>
    internal FullInventoryMenuUI InventoryUi { get; set; }

    internal void LoadBundled()
    {
        foreach (var item in Resources.LoadAll<ItemData>("OnlineItems"))
            Register(item);
    }

    /// <summary>Remembers an item the client built itself (a picked resource, a caught fish).</summary>
    internal void Register(ItemData item)
    {
        if (item != null && !string.IsNullOrEmpty(item.itemId)) items[item.itemId] = item;
    }

    internal static ItemData ResolveAnimalTool(string id)
    {
        if (id is not ("tool_MilkPail" or "tool_Shears")) return null;
        var item = ScriptableObject.CreateInstance<ItemData>();
        item.itemId = id;
        item.displayName = id == "tool_MilkPail" ? "Xô vắt sữa" : "Kéo xén lông";
        item.maxStackSize = 1;
        item.kind = PlayerItemKind.Material;
        item.icon = ItemData.CreateAtlasSprite(Resources.Load<NpcCatalog>("NpcCatalog")?.toolsAtlas,
            id == "tool_MilkPail" ? 6 : 7);
        return item;
    }

    /// <summary>Boots (drawn from springobjects at their index) and hats (Characters/Farmer/hats).</summary>
    private ItemData ResolveWearable(string id)
    {
        bool boots = id.StartsWith("boot_", StringComparison.Ordinal);
        if (!boots && !id.StartsWith("hat_", StringComparison.Ordinal)) return null;
        if (!int.TryParse(id.Substring(boots ? 5 : 4), out int index)) return null;
        var item = ScriptableObject.CreateInstance<ItemData>();
        item.itemId = id;
        item.displayName = ItemNames.Get(id) ?? id.Replace('_', ' ');
        item.maxStackSize = 1;
        item.kind = PlayerItemKind.Material;
        if (boots)
        {
            Texture2D atlas = InventoryUi?.ObjectsAtlas ?? Resources.Load<Texture2D>("Maps/springobjects");
            item.icon = ItemData.CreateAtlasSprite(atlas, index);
        }
        else
        {
            Texture2D hats = Resources.Load<NpcCatalog>("NpcCatalog")?.hatsAtlas;
            if (hats != null && index >= 0 && (index / 12 + 1) * 20 <= hats.height)
                item.icon = AtlasSprites.Get(hats, new Rect(index % 12 * 20, hats.height - (index / 12 + 1) * 20, 20, 20),
                    new Vector2(0.5f, 0.5f), 20f);
        }
        return item;
    }

    internal ItemData Resolve(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        // Slingshots are weapons of their own, even when a shop listing cached a plain item.
        if (SlingshotData.IsSlingshot(id))
            return items.TryGetValue(id, out var cachedSlingshot) && cachedSlingshot is SlingshotData
                ? cachedSlingshot : items[id] = SlingshotData.Create(id);
        if (items.TryGetValue(id, out var item)) return item;
        // Aged wine "object_348#object_398@2" is the preserved wine with a quality (Cask).
        bool agedPreserve = id.IndexOf('#') > 0 && id.LastIndexOf('@') > id.IndexOf('#') && ItemQuality.Of(id) > 0;
        if (id.IndexOf('#') > 0 && !agedPreserve)
        {
            ItemData output = Resolve(id.Substring(0, id.IndexOf('#')));
            if (output == null) return null;
            item = Object.Instantiate(output);
            item.name = output.name;
            item.itemId = id;
            // Roe and Aged Roe are ColoredObjects: tinted by the fish they came from.
            item.icon = FishPondRoeIcons.For(id) ?? output.GetIcon();
            item.displayName = SecretNotes.NameOf(id) ?? ArtisanData.PreservedName(id, source => Resolve(source)?.displayName) ?? output.displayName;
            items[id] = item;
            return item;
        }
        int quality = ItemQuality.Of(id);
        if (quality > 0)
        {
            ItemData plain = Resolve(ItemQuality.BaseId(id));
            if (plain == null) return null;
            item = Object.Instantiate(plain);
            item.name = plain.name;
            item.itemId = id;
            item.icon = plain.GetIcon();
            items[id] = item;
            return item;
        }
        item = DailyEventAssets.CreateSeed(id, Resolve);
        if (id.StartsWith("fish_", StringComparison.Ordinal) &&
            int.TryParse(id.Substring(5), out int fishId))
        {
            FishData fish = FishDatabase.GetFish(fishId);
            if (fish != null && fish.id == fishId)
                item = FishDatabase.CreateFishItem(fish, 0, false);
        }
        item ??= ResolveAnimalTool(id);
        item ??= GrandpaStory.ResolveKeepsake(id);
        item ??= NpcShop.ResolveMerchantItem(id);
        item ??= MineTreasure.ResolveWeapon(id);
        item ??= MineRock.ResolveSavedDrop(id);
        item ??= ResolveWearable(id);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<ItemData>();
            item.itemId = id;
            item.displayName = FarmRanchAssets.ItemName(id) ?? ArtisanData.Name(id) ?? ItemNames.Get(id) ??
                id.Replace('_', ' ');
            bool big = id.StartsWith("big_craftable_", StringComparison.Ordinal);
            bool ring = id.StartsWith("ring_", StringComparison.Ordinal);
            int lightRing = WorldLightingController.LightRingId(id);
            item.maxStackSize = big || ring || lightRing != 0 ? 1 : 999;
            if (id == "object_93") item.displayName = "Torch";
            string prefix = big ? "big_craftable_" : ring ? "ring_" : "object_";
            if (id.StartsWith(prefix, StringComparison.Ordinal) &&
                int.TryParse(id.Substring(prefix.Length), out int index))
            {
                if (ring || lightRing != 0)
                    item.displayName = ItemNames.Get(id) ?? MineMonsterInstance.GetGearName(index, false);
                Texture2D atlas = big ? InventoryUi?.CraftablesAtlas :
                    InventoryUi?.ObjectsAtlas ?? Resources.Load<Texture2D>("Maps/springobjects");
                int columns = big ? 8 : 24;
                int height = big ? 32 : 16;
                int x = index % columns * 16;
                int y = atlas == null ? -1 : atlas.height - (index / columns + 1) * height;
                if (atlas != null && x + 16 <= atlas.width && y >= 0)
                    item.icon = AtlasSprites.Get(atlas, new Rect(x, y, 16, height),
                        new Vector2(0.5f, 0.5f), 16f);
            }
        }
        items[id] = item;
        return item;
    }
}
