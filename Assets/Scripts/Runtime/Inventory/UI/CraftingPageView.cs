using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// CraftingPage: the recipe cells, the bag, the trash can and the item on the cursor, at the original's pixel sizes in
/// the current GUI matrix (the menu's top-left corner is 0, 0). The game menu's crafting page, the kitchen, the
/// Workbench and the Cookout Kit all draw this one. The server decides and keeps the held item
/// (OnlineCraftingStatus.Held); clicks go to it one after the other.
/// </summary>
internal sealed class CraftingPageView
{
    private sealed class Recipe
    {
        public string Name;
        public int Tile, Yield;
        public bool Big;
        public (int Item, int Count)[] Ingredients;
        public float Hover;
        public string OutputId => Big ? "big_craftable_" + Tile : ItemCatalogInfo.ObjectId(Tile);
    }

    private const int Columns = 10, Rows = 4, QiSeasoning = 917, Trapper = 7;
    // From the top of the menu's frame, 64 px under the original menu's own top.
    private const float Width = 880f, HoverStep = 0.02f, HoverMost = 0.1f;
    private static readonly Color Ghosted = new(0f, 0f, 0f, 0.35f), Missing = new(0.41f, 0.41f, 0.41f, 0.4f),
        MissingYield = new(0.83f, 0.83f, 0.83f, 0.75f), AntiqueWhite = new(0.98f, 0.92f, 0.84f);
    private static readonly Vector2 Trash = new(884f, 248f), Bag = new(56f, 376f);
    private static readonly Rect UpArrow = new(800f, 56f, 64f, 64f), DownArrow = new(800f, 280f, 64f, 64f);
    private static readonly (int Item, int Count)[] TrapperCrabPot = { (388, 25), (334, 2) };
    /// <summary>The tiles Workbench.checkForAction looks at, in its order.</summary>
    private static readonly Vector2Int[] AroundBench =
        { new(-1, 1), new(0, 1), new(1, 1), new(-1, 0), new(1, 0), new(-1, -1), new(0, -1), new(1, -1) };

    private static List<Recipe> craftingRecipes, cookingRecipes;

    private readonly bool cooking;
    private readonly string station;
    private readonly List<List<(Recipe Recipe, Rect Bounds, bool Known)>> pages = new();
    private readonly BagCursor bag = new();
    private readonly MenuTicks clock = new();
    private readonly RightHold hold = new();
    private readonly List<OnlineChest> containers = new();
    private OnlineGameSnapshot containersOf;
    private OnlineGameState online;
    private string[] laidOut;
    private Texture2D objects, craftables;
    private int page;
    private float upHover, downHover;

    /// <param name="station">The placed Workbench (crafting) or Cookout Kit (cooking) in use, or null.</param>
    internal CraftingPageView(bool cooking, string station = null)
    {
        this.cooking = cooking;
        this.station = station;
    }

    /// <summary>CraftingPage.readyToClose: the menu stays open while an item is on the cursor (or on its way there).</summary>
    internal bool ReadyToClose => bag.ReadyToClose;

    private OnlineStack Held => bag.Held;

    /// <summary>emergencyShutDown: what is held goes into the bag, or on the ground when that is full.</summary>
    internal void Stow() => bag.Stow();

    internal void FirstPage() => page = 0;

    // ── Recipes ──────────────────────────────────────────────────────────────────────────────

    private static List<Recipe> Recipes(bool cooking)
    {
        List<Recipe> list = cooking ? cookingRecipes : craftingRecipes;
        if (list != null) return list;
        list = new List<Recipe>();
        var menu = UnityEngine.Object.FindAnyObjectByType<FullInventoryMenuUI>(FindObjectsInactive.Include);
        TextAsset data = menu == null ? null : cooking ? menu.CookingRecipes : menu.CraftingRecipes;
        if (data == null) return list;
        foreach (var entry in JsonConvert.DeserializeObject<Dictionary<string, string>>(data.text) ?? new())
            if (Read(entry.Key, entry.Value, cooking) is { } recipe) list.Add(recipe);
        // CraftingPage sorts the cooking recipes by dish; crafting recipes keep the file's order.
        if (cooking) cookingRecipes = list = list.OrderBy(recipe => recipe.Tile).ToList();
        else craftingRecipes = list;
        return list;
    }

    /// <summary>One entry, or null for the 1.6 ones that name an item in words (CraftingRecipeBook.Read on the server).</summary>
    private static Recipe Read(string name, string value, bool cooking)
    {
        string[] fields = value.Split('/');
        if (fields.Length < (cooking ? 4 : 5)) return null;
        string[] output = fields[2].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (output.Length == 0 || !int.TryParse(output[0], out int tile)) return null;
        string[] tokens = fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var ingredients = new (int, int)[tokens.Length / 2];
        for (int i = 0; i < ingredients.Length; i++)
        {
            if (!int.TryParse(tokens[i * 2], out int item) || !int.TryParse(tokens[i * 2 + 1], out int count)) return null;
            ingredients[i] = (item, count);
        }
        return new Recipe
        {
            Name = name, Tile = tile, Big = !cooking && fields[3] == "true", Ingredients = ingredients,
            Yield = !cooking && output.Length > 1 && int.TryParse(output[1], out int yield) ? yield : 1
        };
    }

    /// <summary>False for an entry of the 1.6 file that the game does not have.</summary>
    internal static bool IsRecipe(string name, string value, bool cooking) => Read(name, value, cooking) != null;

    /// <summary>The dish's name for a Data/CookingRecipes key (Fried Egg, Cran. Sauce...).</summary>
    internal static string DishName(OnlineGameState online, string name)
    {
        var recipe = Recipes(true).Find(entry => entry.Name == name);
        return recipe == null ? name : ItemName(online, recipe.OutputId) ?? name;
    }

    private static string ItemName(OnlineGameState online, string itemId) =>
        (online == null ? null : online.ResolveItem(itemId)?.displayName) ?? ItemNames.Get(itemId);

    /// <summary>CraftingRecipe's constructor: a Trapper makes a Crab Pot from 25 wood and 2 copper bars.</summary>
    private (int Item, int Count)[] IngredientsOf(Recipe recipe) =>
        !cooking && recipe.Name == "Crab Pot" && online.Snapshot.HasProfession(Trapper) ? TrapperCrabPot : recipe.Ingredients;

    /// <summary>
    /// CraftingPage.layoutRecipes: ten cells a row and four rows a page; only crafting recipes that are known, every
    /// cooking recipe.
    /// </summary>
    private void Layout(OnlineGameSnapshot snapshot)
    {
        string[] known = (cooking ? snapshot.cooking?.known : snapshot.crafting?.known) ?? Array.Empty<string>();
        if (laidOut != null && pages.Exists(cells => cells.Count > 0) && (ReferenceEquals(laidOut, known) || laidOut.SequenceEqual(known)))
        {
            laidOut = known;
            return;
        }
        laidOut = known;
        var names = new HashSet<string>(known);
        pages.Clear();
        pages.Add(new());
        var taken = new bool[Columns * Rows];
        int cell = 0;
        foreach (var recipe in Recipes(cooking))
        {
            bool knows = names.Contains(recipe.Name);
            if (!knows && !cooking) continue;
            while (taken[cell] || recipe.Big && (cell >= Columns * (Rows - 1) || taken[cell + Columns]))
            {
                if (++cell < taken.Length) continue;
                pages.Add(new());
                Array.Clear(taken, 0, taken.Length);
                cell = 0;
            }
            pages[^1].Add((recipe, new Rect(40 + cell % Columns * 72, 56 + cell / Columns * 72, 64, recipe.Big ? 128 : 64), knows));
            taken[cell] = true;
            if (recipe.Big) taken[cell + Columns] = true;
        }
        page = Mathf.Clamp(page, 0, pages.Count - 1);
    }

    // ── Ingredients ──────────────────────────────────────────────────────────────────────────

    /// <summary>RecipeIngredients.Matches on the server: an object's index, its category, or the four wild seeds.</summary>
    private static bool Matches(int ingredient, string itemId)
    {
        if (itemId.StartsWith("big_craftable_", StringComparison.Ordinal) || itemId.StartsWith("furniture_", StringComparison.Ordinal) ||
            EquipmentSlots.RingIndex(itemId) != 0) return false;
        var (index, category) = ItemCatalogInfo.ObjectOf(itemId);
        if (index < 0) return false;
        if (ingredient >= 0) return index == ingredient;
        return ingredient == -777 ? index is >= 495 and <= 498 : category == ingredient;
    }

    private static int CountIn(OnlineStack[] stacks, int ingredient)
    {
        int total = 0;
        foreach (var stack in stacks ?? Array.Empty<OnlineStack>())
            if (stack != null && stack.amount > 0 && !string.IsNullOrEmpty(stack.itemId) && Matches(ingredient, stack.itemId))
                total += stack.amount;
        return total;
    }

    /// <summary>CraftingRecipe.getItemCount over the backpack and the containers at hand, kept until the next snapshot.</summary>
    private int CountOf(int ingredient)
    {
        RefreshContainers();
        if (counts.TryGetValue(ingredient, out int total)) return total;
        total = CountIn(online.Snapshot.inventory, ingredient);
        foreach (var chest in containers) total += CountIn(chest.slots, ingredient);
        return counts[ingredient] = total;
    }

    private readonly Dictionary<int, int> counts = new();

    private bool HasIngredients(Recipe recipe) =>
        Array.TrueForAll(IngredientsOf(recipe), entry => CountOf(entry.Item) >= entry.Count);

    /// <summary>The kitchen: the fridge and every Mini-Fridge; a Workbench: the chests around it; else none.</summary>
    private void RefreshContainers()
    {
        var snapshot = online.Snapshot;
        if (containersOf == snapshot) return;
        containersOf = snapshot;
        counts.Clear();
        containers.Clear();
        var chests = snapshot.chests ?? Array.Empty<OnlineChest>();
        var placed = snapshot.placedObjects ?? Array.Empty<OnlinePlacedObject>();
        void Add(Predicate<OnlineChest> match)
        {
            var found = Array.Find(chests, chest => chest != null && match(chest));
            if (found != null) containers.Add(found);
        }
        if (cooking)
        {
            if (station != null) return;
            Add(chest => chest.location == "Fridge");
            foreach (var mini in placed)
                if (mini.location == "FarmHouse" && mini.itemId == PlacedObjectsView.MiniFridgeId) Add(chest => chest.id == mini.id);
            return;
        }
        var bench = station == null ? null : Array.Find(placed, item => item.id == station);
        if (bench == null) return;
        foreach (Vector2Int offset in AroundBench)
        {
            int x = bench.x + offset.x, y = bench.y + offset.y;
            if (bench.location == "FarmHouse" && FarmhouseKitchen.IsFridge(x, y))
            {
                Add(chest => chest.location == "Fridge");
                continue;
            }
            int before = containers.Count;
            Add(chest => chest.location == bench.location && chest.tileX == x && chest.tileY + 1 == y);
            if (containers.Count > before) continue;
            var fridge = Array.Find(placed, item => item.itemId == PlacedObjectsView.MiniFridgeId &&
                item.location == bench.location && item.x == x && item.y == y);
            if (fridge != null) Add(chest => chest.id == fridge.id);
        }
    }

    // ── Clicks ───────────────────────────────────────────────────────────────────────────────

    /// <summary>CraftingPage.clickCraftingRecipe; nothing happens when it cannot be made or stacked on what is held.</summary>
    private void Make(Recipe recipe, int amount, bool shift) => bag.Send(done =>
    {
        if (online == null || online.Snapshot == null || !HasIngredients(recipe)) return false;
        bool seasoned = cooking && CountOf(QiSeasoning) > 0;
        string output = recipe.OutputId + (seasoned ? "@2" : "");
        var held = Held;
        if (held != null && (held.itemId != output || held.amount + recipe.Yield - 1 >= bag.MaxStack(output))) return false;
        GameAudio.Play("coin");
        if (seasoned) GameAudio.Play("breathin");
        var finish = BagCursor.Finish(done, () =>
        {
            if (seasoned && CountOf(QiSeasoning) == 0) HudToast.Show("Bạn đã dùng hết Gia Vị Qi.");
        });
        if (cooking) online.Cook(recipe.Name, amount, station, finish);
        else online.Craft(recipe.Name, amount, station, shift, finish);
        return true;
    });

    private void Turn(int step, string sound)
    {
        int next = Mathf.Clamp(page + step, 0, Mathf.Max(0, pages.Count - 1));
        if (next == page) return;
        page = next;
        GameAudio.Play(sound);
    }

    // ── Drawing ──────────────────────────────────────────────────────────────────────────────

    /// <param name="height">The menu's height: a click outside it throws the held item on the ground.</param>
    internal void Draw(OnlineGameState game, float height)
    {
        bag.Online = online = game;
        var snapshot = online == null ? null : online.Snapshot;
        if (objects == null) objects = Resources.Load<Texture2D>("Maps/springobjects");
        if (craftables == null) craftables = Resources.Load<NpcCatalog>("NpcCatalog")?.craftablesAtlas;
        if (snapshot != null) Layout(snapshot);

        Event current = Event.current;
        Vector2 mouse = current.mousePosition;
        bool repaint = current.type == EventType.Repaint;
        float ticks = clock.Next();
        if (!repaint && snapshot != null && pages.Count > 0) HandleInput(current, mouse, height, snapshot);
        else if (hold.Repeats(ticks) && snapshot != null && !bag.IsBusy) RightClick(mouse, snapshot);

        StardewUiAtlas.DrawHorizontalPartition(328f, Width);
        var held = Held;
        ItemData bagHover = bag.DrawSlots(Bag, mouse, ticks);
        bool overTrash = BagCursor.TrashRect(Trash).Contains(mouse);
        bag.DrawTrash(Trash, mouse, ticks, falls: false);

        Recipe hovered = null;
        bool unknown = false;
        if (snapshot != null && pages.Count > 0)
            foreach (var (recipe, bounds, known) in pages[page])
            {
                bool over = bounds.Contains(mouse);
                if (repaint) recipe.Hover = Grow(recipe.Hover, over && known, ticks);
                bool ready = known && HasIngredients(recipe);
                float scale = (4f + recipe.Hover) / 4f;
                DrawTile(recipe.Big ? craftables : objects, recipe.Tile, recipe.Big ? 32 : 16, Scaled(bounds, scale),
                    !known ? Ghosted : ready ? Color.white : Missing);
                if (known && recipe.Yield > 1) DrawYield(recipe.Yield, bounds, scale, ready ? Color.white : MissingYield);
                if (over && known) hovered = recipe;
                else if (over) unknown = true;
            }

        Vector2 corner = BagCursor.ScreenCorner();
        int refund = overTrash ? bag.Refund() : 0;
        if (refund > 0) GameText.DrawTooltip("Giá thu hồi", null, corner.x, corner.y, null, refund);
        else if (bagHover != null)
            ItemTooltip.Draw(bagHover, corner.x, corner.y, held != null, instead: bag.HoverText);
        else if (unknown) GameText.DrawTooltip(null, "???", corner.x, corner.y);

        bag.DrawHeld(mouse);
        if (page < pages.Count - 1) DrawArrow(DownArrow, new Rect(0, 64, 64, 64), ref downHover, mouse, ticks);
        if (page > 0) DrawArrow(UpArrow, new Rect(64, 64, 64, 64), ref upHover, mouse, ticks);
        if (hovered != null && repaint) DrawRecipeTooltip(hovered, mouse + Vector2.one * (held != null ? 48f : 0f), corner);
    }

    private void HandleInput(Event current, Vector2 mouse, float height, OnlineGameSnapshot snapshot)
    {
        if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Delete)
        {
            current.Use();
            bag.Discard("trash", "trashcan");
            return;
        }
        if (current.type == EventType.ScrollWheel)
        {
            Turn(current.delta.y > 0f ? 1 : -1, "shwip");
            current.Use();
            return;
        }
        if (current.type != EventType.MouseDown || current.button > 1) return;
        bool left = current.button == 0;
        bool shift = BagCursor.ShiftHeld, control = Keyboard.current?.leftCtrlKey.isPressed == true;
        if (!left)
        {
            if (RightClick(mouse, snapshot)) current.Use();
            return;
        }
        int slot = BagCursor.SlotAt(Bag, mouse, snapshot.bagSize);
        if (slot >= 0)
        {
            current.Use();
            bag.ClickSlot(slot);
            return;
        }
        if (page > 0 && UpArrow.Contains(mouse)) { current.Use(); upHover = 0f; Turn(-1, "coin"); return; }
        if (page < pages.Count - 1 && DownArrow.Contains(mouse)) { current.Use(); downHover = 0f; Turn(1, "coin"); return; }
        foreach (var (recipe, bounds, known) in pages[page])
        {
            if (!bounds.Contains(mouse)) continue;
            current.Use();
            if (known) Make(recipe, !shift ? 1 : control ? 25 : 5, shift);
            return;
        }
        if (BagCursor.TrashRect(Trash).Contains(mouse)) { current.Use(); bag.Discard("trash", "trashcan"); }
        else if (Held != null && !new Rect(0f, -64f, Width, height + 64f).Contains(mouse))
        {
            current.Use();
            bag.Discard("drop", "throwDownITem");
        }
    }

    /// <summary>CraftingPage.receiveRightClick: one of a stack, half with Shift, or one more of a recipe.</summary>
    private bool RightClick(Vector2 mouse, OnlineGameSnapshot snapshot)
    {
        int slot = BagCursor.SlotAt(Bag, mouse, snapshot.bagSize);
        if (slot >= 0) { bag.TakeFromSlot(slot, BagCursor.ShiftHeld); return true; }
        if (pages.Count == 0) return false;
        foreach (var (recipe, bounds, known) in pages[page])
        {
            if (!bounds.Contains(mouse)) continue;
            if (known) Make(recipe, 1, false);
            return true;
        }
        return false;
    }

    private static float Grow(float hover, bool over, float ticks) =>
        Mathf.Clamp(hover + (over ? HoverStep : -HoverStep) * ticks, 0f, HoverMost);

    private static Rect Scaled(Rect bounds, float scale)
    {
        Vector2 size = bounds.size * scale;
        return new Rect(bounds.center - size * 0.5f, size);
    }

    private static void DrawArrow(Rect bounds, Rect source, ref float hover, Vector2 mouse, float ticks)
    {
        hover = Grow(hover, bounds.Contains(mouse), ticks);
        StardewUiAtlas.DrawCursorsSprite(Scaled(bounds, 0.8f + hover), source);
    }

    /// <summary>NumberSprite.draw at half size: the last digit is centred 2 px inside the cell's bottom-right corner.</summary>
    private static void DrawYield(int yield, Rect bounds, float scale, Color color)
    {
        float size = 16f * scale, x = bounds.x + 62f;
        for (; yield > 0; yield /= 10, x -= size - 4f)
        {
            int digit = yield % 10;
            StardewUiAtlas.DrawCursorsSprite(new Rect(x - size * 0.5f, bounds.y + 62f - size * 0.5f, size, size),
                new Rect(512 + digit * 8 % 48, 128 + digit * 8 / 48 * 8, 8, 8), color);
        }
    }

    private static void DrawTile(Texture2D atlas, int index, int tileHeight, Rect destination, Color tint)
    {
        if (atlas == null || index < 0 || Event.current.type != EventType.Repaint) return;
        int columns = atlas.width / 16;
        var source = new Rect(index % columns * 16, index / columns * tileHeight, 16, tileHeight);
        if (source.yMax > atlas.height) return;
        Color previous = GUI.color;
        GUI.color = tint;
        GUI.DrawTextureWithTexCoords(destination, atlas, StardewUiAtlas.ToUv(source, atlas.width, atlas.height));
        GUI.color = previous;
    }

    // ── The recipe's hover box ───────────────────────────────────────────────────────────────

    /// <summary>CraftingRecipe.getNameFromIndex.</summary>
    private string IngredientName(int ingredient) => ingredient < 0
        ? RecipeCategories.Label(ingredient.ToString())
        : ItemName(online, ItemCatalogInfo.ObjectId(ingredient)) ?? "???";

    /// <summary>CraftingRecipe.getSpriteIndexFromRawIndex.</summary>
    private static int IngredientTile(int ingredient) => ingredient switch
    {
        -777 => 495, -6 => 184, -5 => 176, -4 => 145, -3 => 24, -2 => 80, -1 => 20, _ => ingredient
    };

    /// <summary>CraftingRecipe.getCraftableCount: how many times over the ingredients are at hand.</summary>
    private int TimesPossible(Recipe recipe)
    {
        int times = int.MaxValue;
        foreach (var (item, count) in IngredientsOf(recipe)) times = Mathf.Min(times, CountOf(item) / Mathf.Max(1, count));
        return times == int.MaxValue ? 0 : times;
    }

    /// <summary>The recipe of a dish is known (CollectionsPage).</summary>
    internal bool Knows(OnlineGameState game, int tile) => game != null && game.Snapshot?.cooking?.known is { } names &&
        Recipes(true).Find(recipe => recipe.Tile == tile) is { } dish && Array.IndexOf(names, dish.Name) >= 0;

    /// <summary>drawToolTip of a dish with its recipe, on the collections page.</summary>
    internal void DrawDish(OnlineGameState game, int tile, Vector2 at, Vector2 screen)
    {
        online = game;
        if (objects == null) objects = Resources.Load<Texture2D>("Maps/springobjects");
        if (online?.Snapshot != null && Recipes(true).Find(recipe => recipe.Tile == tile) is { } dish) DrawRecipeTooltip(dish, at, screen);
    }

    /// <summary>
    /// IClickableMenu.drawHoverText with craftingIngredients, then CraftingRecipe.drawRecipeDescription: the name and
    /// category, the ingredients (red when short), the description, what a dish gives back, and with the option
    /// "advanced crafting information" the counts owned, how many can be made and how many were.
    /// </summary>
    private void DrawRecipeTooltip(Recipe recipe, Vector2 at, Vector2 screen)
    {
        const GameText.Face small = GameText.Face.Small;
        float line = GameText.LineHeight(small), titleHeight = GameText.LineHeight(GameText.Face.Dialogue);
        bool advanced = PlayerPrefs.GetInt("GameMenu.AdvancedCrafting", 0) != 0;
        string outputId = recipe.OutputId;
        ItemData item = online.ResolveItem(outputId);
        string title = (item?.displayName ?? ItemNames.Get(outputId) ?? recipe.Name) + (recipe.Yield > 1 ? " x" + recipe.Yield : "");
        int possible = advanced ? TimesPossible(recipe) : 0;
        string possibleText = possible > 1 ? " (" + possible + ")" : null;
        int made = cooking ? online.Snapshot.cooking?.TimesCooked(recipe.Tile) ?? 0 : online.Snapshot.crafting?.TimesMade(recipe.Name) ?? 0;
        string madeText = !advanced || made <= 0 ? null : cooking ? $"Đã nấu {made} lần" : $"Đã chế tạo: {made}";
        var category = ItemTooltip.Category(item);
        var rows = ItemTooltip.FoodRows(item);
        int rowCount = rows.Count;
        var ingredients = IngredientsOf(recipe);

        float titleWidth = GameText.Measure(title, GameText.Face.Dialogue);
        float possibleWidth = possibleText == null ? 0f : GameText.Measure(possibleText, small);
        float width = Mathf.Max(titleWidth + possibleWidth + 12f, 384f), boxWidth = width + 21f;
        string description = ItemDescriptions.Of(item) is { Length: > 0 } about ? about : null;
        float textHeight = description == null ? 0f : GameText.MeasureHeight(description, width - 8f, small);
        float recipeHeight = textHeight + ingredients.Length * 36f + line + 21f;
        float categoryHeight = category == null ? 0f : line;
        float height = line + 40f + titleHeight + 16f + categoryHeight + recipeHeight + (madeText == null ? 0f : line) +
                       (rowCount == 0 ? -32f : 40f) + (rowCount > 2 ? (rowCount - 2) * 34f + 4f : 0f);

        float x = at.x + 32f, y = at.y + 32f;
        if (x + boxWidth > screen.x) { x = screen.x - boxWidth; y += 16f; }
        if (y + height > screen.y)
        {
            x = Mathf.Min(x + 16f, screen.x - boxWidth);
            y = screen.y - height;
        }
        StardewUiAtlas.DrawTextureBox(new Rect(x, y, boxWidth, height), StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect,
            Color.white, 1f);
        float titleBox = titleHeight + 32f + categoryHeight - 4f;
        StardewUiAtlas.DrawTextureBox(new Rect(x, y, boxWidth, titleBox), StardewUiAtlas.MenuTiles,
            StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f, false);
        StardewUiAtlas.DrawMenuTilesSprite(new Rect(x + 12f, y + titleBox, width - 4f, 4f), new Rect(44, 300, 4, 4));
        GameText.DrawAt(new Vector2(x + 16f, y + 20f), title, GameText.Face.Dialogue, shadow: GameText.Shadow.Right);
        if (possibleText != null)
            GameText.DrawAt(new Vector2(x + 16f + titleWidth, y + 20f + (titleHeight - line) * 0.5f), possibleText, small);
        y += titleHeight;
        if (category != null)
        {
            GameText.DrawAt(new Vector2(x + 16f, y + 16f), category.Value.Name, small, category.Value.Color, GameText.Shadow.Right);
            y += line;
        }
        y += 16f;

        // drawRecipeDescription at (x + 16, y - 8).
        float left = x + 16f, top = y - 8f;
        Color ink = GameText.TextColor, faded = new(ink.r, ink.g, ink.b, 0.75f), rule = new(ink.r, ink.g, ink.b, 0.35f);
        Fill(new Rect(left + 8f, top + 26f + line, width - 32f, 2f), rule);
        GameText.DrawAt(new Vector2(left + 8f, top + 28f), "Nguyên liệu:", small, faded);
        for (int i = 0; i < ingredients.Length; i++)
        {
            var (ingredient, count) = ingredients[i];
            int owned = CountOf(ingredient);
            float rowY = top + 64f + i * 36f;
            Color color = owned >= count ? ink : Color.red;
            DrawTile(objects, IngredientTile(ingredient), 16, new Rect(left, rowY, 32f, 32f), Color.white);
            DrawTinyDigits(count, left + 34f, rowY + 21f);
            GameText.DrawAt(new Vector2(left + 40f, rowY + 4f), IngredientName(ingredient), small, color);
            if (!advanced) continue;
            float bagX = left + width - 40f;
            StardewUiAtlas.DrawCursorsSprite(new Rect(bagX, rowY + 6f, 22f, 26f), new Rect(268, 1436, 11, 13));
            string text = owned.ToString();
            GameText.DrawAt(new Vector2(bagX - GameText.Measure(text + " ", small), rowY + 4f), text, small, color);
        }
        Fill(new Rect(left + 8f, top + 68f + ingredients.Length * 36f, width - 32f, 2f), rule);
        if (description != null)
            GameText.Draw(new Rect(left, top + 76f + ingredients.Length * 36f, width - 8f, textHeight), description, small, faded, leftShadow: true);
        y += recipeHeight;
        foreach (var row in rows) y = ItemTooltip.DrawFoodRow(x, y, row);
        if (madeText != null) GameText.DrawAt(new Vector2(x + 16f, y + 20f), madeText, small, shadow: GameText.Shadow.Right);
    }

    private static void Fill(Rect bounds, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(bounds, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    /// <summary>Utility.drawTinyDigits at twice their size, ending at <paramref name="right"/>.</summary>
    private static void DrawTinyDigits(int number, float right, float y)
    {
        string digits = number.ToString();
        float x = right - digits.Length * 9f - 1f;
        foreach (char digit in digits)
        {
            StardewUiAtlas.DrawCursorsSprite(new Rect(x, y, 10f, 14f), StardewUiAtlas.TinyDigitSource(digit), AntiqueWhite);
            x += 9f;
        }
    }
}
