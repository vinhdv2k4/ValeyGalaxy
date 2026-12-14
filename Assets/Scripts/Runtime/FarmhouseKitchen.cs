using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The upgraded farmhouse's kitchen. FarmHouse.performAction "kitchen" (the stove tiles) runs
/// GameLocation.ActivateKitchen, which opens CraftingPage with cooking = true and the fridge as a
/// material container; FarmHouse.checkAction tile 173 opens the fridge (Chest with fridge = true).
/// The menu lists every cooking recipe sorted by dish (unknown ones ghosted), counts ingredients in
/// the backpack and the fridge, and a click cooks one dish on the server ("coin").
/// </summary>
internal sealed class FarmhouseKitchen : MonoBehaviour
{
    // Buildings-layer tiles from Content/Maps/FarmHouse1.tbin and FarmHouse2.tbin.
    private static readonly Dictionary<string, (int FromX, int ToX, int Y, int FridgeX)> Kitchens = new()
    {
        ["FarmHouse1"] = (2, 5, 4, 6),
        ["FarmHouse2"] = (19, 23, 23, 24)
    };

    private const float Width = 864f, Height = 656f;
    private const int Columns = 10, Rows = 4;
    private static readonly Color Ghosted = new(0f, 0f, 0f, 0.35f);
    private static readonly Color Missing = new(0.41f, 0.41f, 0.41f, 0.4f);
    // Data/ObjectInformation indices the catalog stores under a name (item-catalog.json "objectIds").
    private static readonly Dictionary<string, string> NamedIds = new()
    {
        ["24"] = "parsnip", ["192"] = "potato", ["188"] = "green_bean", ["190"] = "cauliflower",
        ["395"] = "coffee", ["226"] = "spicy_eel", ["245"] = "sugar", ["246"] = "wheat_flour",
        ["423"] = "rice", ["247"] = "oil", ["419"] = "vinegar", ["388"] = "wood", ["390"] = "stone",
        ["771"] = "fiber", ["382"] = "coal"
    };

    private sealed class Recipe
    {
        public string Name;
        public int Dish;
        public (string Token, int Amount)[] Ingredients;
    }

    private static FarmhouseKitchen instance;
    private static List<Recipe> recipes;
    private OnlineGameState online;
    private Texture2D objects;
    private int page;
    private bool busy;
    private int openedFrame;

    internal static bool IsOpen => instance != null && instance.enabled;

    internal static void Close()
    {
        if (!IsOpen) return;
        instance.enabled = false;
        GameAudio.Play("bigDeSelect");
        InputController.SuppressWorldUseAfterModal();
    }

    /// <summary>
    /// GameLocation.CanRefillWateringCanOnTile: indoors, a "kitchen" Buildings tile drawn with 172 or
    /// 257 is the sink, the kitchen's last tile (FarmHouse1 (5, 4), FarmHouse2 (23, 23)).
    /// </summary>
    internal static bool IsSink(int x, int y)
    {
        var house = LocationManager.Instance?.CurrentLocation;
        return house != null && house.LocationName == "FarmHouse" && house.ContentMapName != null &&
            Kitchens.TryGetValue(house.ContentMapName, out var kitchen) && x == kitchen.ToX && y == kitchen.Y;
    }

    /// <summary>The stove opens the cooking menu, the fridge opens its chest menu.</summary>
    internal static bool TryInteract(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        var house = LocationManager.Instance?.CurrentLocation;
        if (house == null || house.LocationName != "FarmHouse" || house.ContentMapName == null ||
            !Kitchens.TryGetValue(house.ContentMapName, out var kitchen)) return false;
        var online = LocationManager.Instance.LocalFarmer?.GetComponent<OnlineGameState>();
        if (NpcShop.HitActionTile(pointer, standing, facing, kitchen.FridgeX, kitchen.Y))
        {
            if (online == null || online.Snapshot == null) NpcConversation.ShowNotice("Đang tải dữ liệu.");
            else online.OpenFridge(error => { if (error != null) NpcConversation.ShowNotice(error); });
            return true;
        }
        bool stove = false;
        for (int x = kitchen.FromX; x <= kitchen.ToX && !stove; x++)
            stove = NpcShop.HitActionTile(pointer, standing, facing, x, kitchen.Y);
        if (!stove) return false;
        if (online == null || online.Snapshot == null)
        {
            NpcConversation.ShowNotice("Đang tải dữ liệu.");
            return true;
        }
        Open(online);
        return true;
    }

    /// <summary>The dish's name for a Data/CookingRecipes key (Fried Egg, Cran. Sauce...).</summary>
    internal static string RecipeDisplayName(OnlineGameState online, string recipe)
    {
        recipes ??= LoadRecipes();
        var entry = recipes.Find(r => r.Name == recipe);
        if (entry == null) return recipe;
        string id = NamedIds.TryGetValue(entry.Dish.ToString(), out string named) ? named : "object_" + entry.Dish;
        return online?.ResolveItem(id)?.displayName ?? ItemNames.Get(id) ?? recipe;
    }

    private static void Open(OnlineGameState online)
    {
        recipes ??= LoadRecipes();
        if (instance == null)
        {
            var host = new GameObject("CookingMenu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<FarmhouseKitchen>();
        }
        instance.online = online;
        if (instance.objects == null) instance.objects = Resources.Load<Texture2D>("Maps/springobjects");
        instance.page = 0;
        instance.busy = false;
        instance.openedFrame = Time.frameCount;
        instance.enabled = true;
        // CraftingPage's constructor: "bigSelect".
        GameAudio.Play("bigSelect");
        InputController.SuppressWorldUseAfterModal();
    }

    /// <summary>Data/CookingRecipes sorted by dish index, as CraftingPage sorts cooking recipes.</summary>
    private static List<Recipe> LoadRecipes()
    {
        var list = new List<Recipe>();
        TextAsset data = FindAnyObjectByType<FullInventoryMenuUI>(FindObjectsInactive.Include)?.CookingRecipes;
        if (data == null) return list;
        var entries = JsonConvert.DeserializeObject<Dictionary<string, string>>(data.text) ?? new();
        foreach (var entry in entries)
        {
            string[] fields = entry.Value.Split('/');
            if (fields.Length < 3 || !int.TryParse(fields[2].Split(' ')[0], out int dish)) continue;
            string[] tokens = fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var ingredients = new List<(string, int)>();
            for (int i = 0; i + 1 < tokens.Length; i += 2)
                if (int.TryParse(tokens[i + 1], out int amount)) ingredients.Add((tokens[i], amount));
            list.Add(new Recipe { Name = entry.Key, Dish = dish, Ingredients = ingredients.ToArray() });
        }
        return list.OrderBy(recipe => recipe.Dish).ToList();
    }

    private void Update()
    {
        if (Time.frameCount == openedFrame) return;
        var keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame) ||
            Gamepad.current?.buttonEast.wasPressedThisFrame == true ||
            LocationManager.Instance?.CurrentLocation?.LocationName != "FarmHouse")
            Close();
    }

    private static bool Matches(string token, string itemId)
    {
        string held = ItemQuality.BaseId(itemId);
        if (RecipeCategories.IsCategory(token)) return RecipeCategories.Matches(token, held);
        return held == "object_" + token || held == "fish_" + token ||
               NamedIds.TryGetValue(token, out string named) && held == named;
    }

    /// <summary>CraftingRecipe.getItemCount over the backpack and the fridge.</summary>
    private int CountOf(string token)
    {
        var snapshot = online?.Snapshot;
        if (snapshot == null) return 0;
        int total = 0;
        foreach (var stack in snapshot.inventory ?? Array.Empty<OnlineStack>())
            if (stack != null && stack.amount > 0 && Matches(token, stack.itemId)) total += stack.amount;
        foreach (var chest in snapshot.chests ?? Array.Empty<OnlineChest>())
        {
            if (chest == null || chest.location != "Fridge") continue;
            foreach (var stack in chest.slots ?? Array.Empty<OnlineStack>())
                if (stack != null && stack.amount > 0 && Matches(token, stack.itemId)) total += stack.amount;
        }
        return total;
    }

    private bool HasIngredients(Recipe recipe) => recipe.Ingredients.All(entry => CountOf(entry.Token) >= entry.Amount);

    private string ItemName(string itemId) =>
        online?.ResolveItem(itemId)?.displayName ?? ItemNames.Get(itemId) ?? itemId;

    private string IngredientName(string token) => RecipeCategories.IsCategory(token)
        ? RecipeCategories.Label(token)
        : ItemName(NamedIds.TryGetValue(token, out string named) ? named : "object_" + token);

    private void OnGUI()
    {
        var snapshot = online?.Snapshot;
        if (snapshot == null || recipes == null) return;
        GUI.depth = -60;
        float scale = Mathf.Clamp(Mathf.Min(Screen.width / (Width + 120f), Screen.height / (Height + 40f)), 0.5f, 1.4f);
        if (Event.current.type == EventType.Repaint)
        {
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - Width * scale) * 0.5f, (Screen.height - Height * scale) * 0.5f, 0f),
            Quaternion.identity, new Vector3(scale, scale, 1f));
        try { DrawMenu(snapshot); }
        finally { GUI.matrix = old; }
    }

    private void DrawMenu(OnlineGameSnapshot snapshot)
    {
        StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 0f, Width, Height));
        Vector2 mouse = Event.current.mousePosition;
        bool click = Event.current.type == EventType.MouseDown && Event.current.button == 0;
        var cooking = snapshot.cooking;
        int perPage = Columns * Rows;
        int pages = Mathf.Max(1, (recipes.Count + perPage - 1) / perPage);
        page = Mathf.Clamp(page, 0, pages - 1);
        string title = null, body = null;
        List<(Rect Icon, string Text)> rows = null;

        for (int i = page * perPage; i < Mathf.Min(recipes.Count, (page + 1) * perPage); i++)
        {
            var recipe = recipes[i];
            int cell = i - page * perPage;
            var bounds = new Rect(48f + cell % Columns * 72f, 48f + cell / Columns * 72f, 64f, 64f);
            bool known = cooking != null && cooking.Knows(recipe.Name);
            bool ready = known && HasIngredients(recipe);
            DrawObject(recipe.Dish, bounds, !known ? Ghosted : ready ? Color.white : Missing);
            if (!bounds.Contains(mouse)) continue;
            if (!known)
            {
                body = "???";
                continue;
            }
            string dishId = "object_" + recipe.Dish;
            title = ItemName(NamedIds.TryGetValue(recipe.Dish.ToString(), out string named) ? named : dishId);
            body = "Nguyên liệu:\n" + string.Join("\n", recipe.Ingredients.Select(entry =>
                $"{IngredientName(entry.Token)} {CountOf(entry.Token)}/{entry.Amount}"));
            int times = cooking.TimesCooked(recipe.Dish);
            if (times > 0) body += $"\n\nĐã nấu {times} lần";
            rows = GameText.FoodRows(online.ResolveItem(named ?? dishId));
            if (click && ready && !busy)
            {
                Event.current.Use();
                busy = true;
                online.Cook(recipe.Name, error =>
                {
                    busy = false;
                    if (error != null) { GameAudio.Play("cancel"); NpcConversation.ShowNotice(error); }
                    else GameAudio.Play("coin");
                });
            }
        }

        // Page arrows (CraftingPage upButton / downButton).
        if (page > 0 && Button(new Rect(784f, 56f, 48f, 44f), new Rect(352, 495, 12, 11), mouse, click)) page--;
        if (page < pages - 1 && Button(new Rect(784f, 256f, 48f, 44f), new Rect(365, 495, 12, 11), mouse, click)) page++;
        // Upper-right close button.
        if (Button(new Rect(Width - 40f, -8f, 48f, 48f), StardewUiAtlas.UpperRightCloseButtonRect, mouse, click)) Close();

        StardewUiAtlas.DrawMenuTile(4, new Rect(0f, 328f, 64f, 64f));
        StardewUiAtlas.DrawMenuTile(6, new Rect(64f, 328f, Width - 128f, 64f));
        StardewUiAtlas.DrawMenuTile(7, new Rect(Width - 64f, 328f, 64f, 64f));
        string bagHover = DrawBackpack(snapshot, mouse);
        if (title == null && body == null && bagHover != null) title = bagHover;
        if (title != null || body != null) GameText.DrawTooltip(title, body, Width + 120f, Height + 40f, rows);
    }

    private string DrawBackpack(OnlineGameSnapshot snapshot, Vector2 mouse)
    {
        string hover = null;
        for (int i = 0; i < 36; i++)
        {
            Rect cell = BackpackGridUI.InventorySlotRect(i);
            cell.y += 328f;
            StardewUiAtlas.DrawMenuTilesSprite(cell, StardewUiAtlas.SlotNormalRect);
            if (i >= snapshot.bagSize)
            {
                StardewUiAtlas.DrawMenuTilesSprite(cell, StardewUiAtlas.SlotLockedRect, new Color(1f, 1f, 1f, 0.5f));
                continue;
            }
            var stack = Array.Find(snapshot.inventory ?? Array.Empty<OnlineStack>(), s => s != null && s.slot == i && s.amount > 0);
            if (stack == null) continue;
            var item = online.ResolveItem(stack.itemId);
            DrawSprite(item?.GetIcon(), new Rect(cell.x + 8f, cell.y + 8f, 48f, 48f));
            StardewUiAtlas.DrawStackCount(cell, stack.amount, stack.itemId);
            if (cell.Contains(mouse)) hover = item?.displayName ?? stack.itemId;
        }
        return hover;
    }

    private static bool Button(Rect bounds, Rect source, Vector2 mouse, bool click)
    {
        bool over = bounds.Contains(mouse);
        StardewUiAtlas.DrawCursorsSprite(over ? new Rect(bounds.x - 2f, bounds.y - 2f, bounds.width + 4f, bounds.height + 4f) : bounds, source);
        if (!over || !click) return false;
        Event.current.Use();
        GameAudio.Play("smallSelect");
        return true;
    }

    private void DrawObject(int index, Rect destination, Color tint)
    {
        if (objects == null || index < 0 || Event.current.type != EventType.Repaint) return;
        int columns = objects.width / 16;
        var source = new Rect(index % columns * 16, index / columns * 16, 16, 16);
        if (source.yMax > objects.height) return;
        Color previous = GUI.color;
        GUI.color = tint;
        GUI.DrawTextureWithTexCoords(destination, objects, StardewUiAtlas.ToUv(source, objects.width, objects.height));
        GUI.color = previous;
    }

    private static void DrawSprite(Sprite sprite, Rect destination)
    {
        if (sprite == null || sprite.texture == null || Event.current.type != EventType.Repaint) return;
        Texture2D texture = sprite.texture;
        Rect pixels = sprite.textureRect;
        GUI.DrawTextureWithTexCoords(destination, texture, new Rect(pixels.x / texture.width, pixels.y / texture.height,
            pixels.width / texture.width, pixels.height / texture.height));
    }
}
