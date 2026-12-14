using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// The admin panel's item chooser: the server catalog in a category dropdown with a search box,
/// each row showing the item's icon, name and id. Picking a row hands its id back to the panel.
/// <para>
/// The server catalog is generated from every content file, so it also lists entries the game
/// cannot use. Hidden unless asked for: (1) generated twins of the game's own items
/// (<c>object_489</c> beside <c>seeds_artichoke</c>, <c>tool_Axe</c> beside <c>axe</c>), which
/// do not work like them; (2) map objects such as rocks, weeds and artifact spots; (3) entries the
/// client has no picture for (string-id objects, tools, clothing, trinkets, newer furniture),
/// whose exported content records are empty.
/// </para>
/// </summary>
internal sealed class AdminItemPicker
{
    private const int MaxRows = 80;
    private const string AllCategories = "*", RingCategory = "Ring";

    // Catalog categories, in the order the dropdown lists them, with their labels.
    private static readonly (string Category, string Label)[] CategoryLabels =
    {
        (AllCategories, "Tất cả"), ("Object", "Đồ vật"), (RingCategory, "Nhẫn"), ("Fish", "Cá"),
        ("Crop", "Nông sản"), ("Seeds", "Hạt giống"), ("Resource", "Tài nguyên"), ("BigCraftable", "Máy móc"),
        ("Weapon", "Vũ khí"), ("Boot", "Giày"), ("Hat", "Mũ"), ("Shirt", "Áo"), ("Pants", "Quần"),
        ("Trinket", "Phụ kiện"), ("Furniture", "Nội thất"), ("Fence", "Hàng rào"), ("FloorPath", "Sàn & lối đi"),
        ("FruitTree", "Cây ăn quả"), ("Tool", "Dụng cụ")
    };

    // Generated ids, as the server names them from the content files; anything else is one of
    // the game's own items (item-catalog.json: "axe", "parsnip", "seeds_artichoke"...).
    private static readonly Regex GeneratedId = new(
        "^(object|big_craftable|furniture|tool|shirt|pants|hat|boot|weapon|fish|trinket|fence|floor_path|fruit_tree|crop)_",
        RegexOptions.CultureInvariant);

    // Objects that only exist on maps: breakable nodes, weeds, twigs, dig spots and containers.
    private static readonly HashSet<string> MapObjectNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Weeds", "Green Rain Weeds", "Twig", "Artifact Spot", "Seed Spot", "SupplyCrate", "Lumber",
        "Barrel", "Crate", "Stone", "Snowy Stone", "Gem Stone", "Mystic Stone", "Diamond Stone", "Ruby Stone",
        "Jade Stone", "Amethyst Stone", "Topaz Stone", "Emerald Stone", "Aquamarine Stone", "Geode Stone",
        "Frozen Geode Stone", "Magma Geode Stone", "Omni Geode Stone", "Radioactive Stone", "Copper Stone",
        "Iron Stone", "Gold Stone", "Iridium Stone", "Mussel Stone", "Fossil Stone", "Clay Stone",
        "Cinder Shard Stone", "Calico Egg Stone", "Ice Crystal"
    };

    private readonly Func<string, ItemData> resolve;
    private readonly Dictionary<string, bool> hasIcon = new(StringComparer.Ordinal);
    private HashSet<string> twins = new(StringComparer.Ordinal);
    private bool showHidden;
    private int hiddenCount;
    private StartupApiClient.CatalogItem[] items;
    private List<StartupApiClient.CatalogItem> filtered = new();
    private string category = AllCategories, search = "", filteredFor;
    private bool dropdownOpen, loading;
    private string loadError;
    private Vector2 scroll;

    internal AdminItemPicker(Func<string, ItemData> resolve) => this.resolve = resolve;

    /// <summary>Fetches the catalog once (MonoBehaviour runs the request).</summary>
    internal void EnsureLoaded(MonoBehaviour host, StartupApiClient api)
    {
        if (items != null || loading || api == null) return;
        loading = true;
        host.StartCoroutine(api.LoadCatalogItems((result, error) =>
        {
            loading = false;
            loadError = error;
            items = result?.Where(item => item != null && !string.IsNullOrEmpty(item.id) &&
                                          item.category != "CropDefinition")
                .OrderBy(item => item.name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            twins = FindTwins(items);
            filteredFor = null;
        }));
    }

    /// <summary>Draws the chooser; returns the id the admin clicked this frame, or null.</summary>
    internal string Draw()
    {
        if (items == null)
        {
            GUILayout.Label(loading ? "Đang tải danh mục vật phẩm..." : "Không tải được danh mục: " + loadError);
            return null;
        }
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Loại: " + LabelOf(category) + (dropdownOpen ? "  ▲" : "  ▼"), GUILayout.Width(170f)))
            dropdownOpen = !dropdownOpen;
        GUILayout.Label("Tìm:", GUILayout.Width(32f));
        search = GUILayout.TextField(search ?? "", GUILayout.ExpandWidth(true));
        GUILayout.EndHorizontal();

        if (dropdownOpen)
        {
            // A dropdown in IMGUI: the category buttons in a grid under the toggle.
            string[] labels = CategoryLabels.Select(entry => entry.Label).ToArray();
            int current = Array.FindIndex(CategoryLabels, entry => entry.Category == category);
            int picked = GUILayout.SelectionGrid(current, labels, 3);
            if (picked != current)
            {
                category = CategoryLabels[picked].Category;
                dropdownOpen = false;
                scroll = Vector2.zero;
            }
        }

        Refilter();
        bool show = GUILayout.Toggle(showHidden,
            $" Hiện cả {hiddenCount} mục ẩn (bản trùng, vật thể bản đồ, chưa có hình trong game)");
        if (show != showHidden)
        {
            showHidden = show;
            filteredFor = null;
            Refilter();
        }
        GUILayout.Label(filtered.Count > MaxRows
            ? $"{filtered.Count} kết quả — hiện {MaxRows} đầu, gõ để lọc thêm."
            : $"{filtered.Count} kết quả.");
        string chosen = null;
        scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(220f));
        foreach (var item in filtered.Take(MaxRows))
        {
            GUILayout.BeginHorizontal();
            Rect icon = GUILayoutUtility.GetRect(24f, 24f, GUILayout.Width(24f), GUILayout.Height(24f));
            DrawIcon(icon, resolve?.Invoke(item.id)?.GetIcon());
            if (GUILayout.Button($"{item.name}  <color=#888>({item.id})</color>",
                    new GUIStyle(GUI.skin.button) { richText = true, alignment = TextAnchor.MiddleLeft }))
                chosen = item.id;
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();
        return chosen;
    }

    private void Refilter()
    {
        string key = category + "|" + search;
        if (key == filteredFor) return;
        filteredFor = key;
        string needle = search?.Trim() ?? "";
        var matches = items.Where(item => InCategory(item) && (needle.Length == 0 ||
            item.name.IndexOf(needle, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
            item.id.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
        filtered = showHidden ? matches : matches.Where(item => !IsHidden(item)).ToList();
        hiddenCount = showHidden ? matches.Count(IsHidden) : matches.Count - filtered.Count;
    }

    private bool IsHidden(StartupApiClient.CatalogItem item) =>
        twins.Contains(item.id) ||
        GeneratedId.IsMatch(item.id) && MapObjectNames.Contains(item.name?.Trim() ?? "") ||
        !HasIcon(item.id);

    private bool HasIcon(string id)
    {
        if (hasIcon.TryGetValue(id, out bool known)) return known;
        bool found;
        // Resolving builds the item the way the game would; an id it cannot build has no picture.
        try { found = resolve?.Invoke(id)?.GetIcon() != null; }
        catch (Exception) { found = false; }
        hasIcon[id] = found;
        return found;
    }

    /// <summary>
    /// Generated entries standing for one of the game's own items: the Data/Objects index the
    /// named item was exported from, or the same name (tool_Axe and "Axe", weapon_47 and "Scythe").
    /// </summary>
    private static HashSet<string> FindTwins(StartupApiClient.CatalogItem[] all)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (all == null) return result;
        var namedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in all)
        {
            if (GeneratedId.IsMatch(item.id)) continue;
            if (item.objectIndex >= 0) result.Add("object_" + item.objectIndex);
            if (!string.IsNullOrWhiteSpace(item.name)) namedNames.Add(item.name.Trim());
        }
        foreach (var item in all)
            if (GeneratedId.IsMatch(item.id) && !string.IsNullOrWhiteSpace(item.name) &&
                namedNames.Contains(item.name.Trim()))
                result.Add(item.id);
        return result;
    }

    private bool InCategory(StartupApiClient.CatalogItem item) => category switch
    {
        AllCategories => true,
        RingCategory => EquipmentSlots.RingIndex(item.id) != 0,
        _ => item.category == category
    };

    private static string LabelOf(string category) =>
        CategoryLabels.FirstOrDefault(entry => entry.Category == category).Label ?? category;

    private static void DrawIcon(Rect rect, Sprite sprite)
    {
        if (sprite == null || sprite.texture == null || Event.current.type != EventType.Repaint) return;
        Rect source = sprite.textureRect;
        Texture2D texture = sprite.texture;
        GUI.DrawTextureWithTexCoords(rect, texture, new Rect(source.x / texture.width, source.y / texture.height,
            source.width / texture.width, source.height / texture.height));
    }
}
