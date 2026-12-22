using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Menus/PurchaseAnimalsMenu: pick an animal, choose a coop or barn with room on the farm, then name it. In HUD pixels.
/// </summary>
public sealed partial class NpcShop
{
    // menuWidth + 2 borderWidth, and menuHeight + borderWidth + the constructor's 64. Game1.drawDialogueBox leaves the
    // first 64 px of the height empty.
    private const int AnimalMenuWidth = 448 + 2 * 40, AnimalMenuHeight = 320 + 40 + 64;
    private const int ClearTop = 96, ClearSide = 16, Border = 40;

    private RanchOfferView animalBeingPurchased;
    private OnlineRanchHome animalHome;
    private bool namingAnimal;
    private string animalName = "";
    private readonly MenuTicks animalClock = new();
    private readonly MenuComponent animalOk = new(new Rect(0f, 0f, 64f, 64f), CancelSource, 1f);
    private MenuComponent[] animalPictures;

    private void DrawAnimalShop()
    {
        if (ScreenFade.IsActive) return;
        if (farmTask != FarmTask.None) { DrawFarmTask(); return; }
        Matrix4x4 previous = HudCanvas.Begin(-50);
        try { DrawAnimalStock(inventory?.GetComponent<OnlineGameState>(), FarmRanchAssets.Data); }
        finally { HudCanvas.End(previous); }
    }

    /// <summary>
    /// Utility.getPurchaseAnimalStock: Object.Type, what has to be built first. Whether there is room left is only
    /// asked on the farm.
    /// </summary>
    private static string AnimalLock(RanchOfferView offer, OnlineGameSnapshot snapshot)
    {
        if (snapshot.ranchHomes?.Any(home => home.kind == offer.kind && home.level >= offer.level) == true) return null;
        return $"Cần xây {FarmRanchAssets.Plan(offer.kind, offer.level)?.name ?? offer.kind} trước.";
    }

    private static int AnimalsIn(OnlineRanchHome home, OnlineGameSnapshot snapshot) =>
        snapshot.ranchAnimals?.Count(animal => animal.home == home.id) ?? 0;

    private void DrawAnimalStock(OnlineGameState online, RanchShopData catalog)
    {
        int x = (int)HudCanvas.Width / 2 - 448 / 2 - Border * 2, y = ((int)HudCanvas.Height - 320 - Border * 2) / 4;
        Vector2 mouse = Event.current.mousePosition;
        float ticks = animalClock.Next();
        StardewUiAtlas.DrawFade(0.75f);
        SpriteText.DrawScroll("Mua vật nuôi", x + 96f, y);
        StardewUiAtlas.DrawGameMenuFrame(new Rect(x, y + 64f, AnimalMenuWidth, AnimalMenuHeight - 64f));
        StardewUiAtlas.DrawHudMoneyBox(GetCurrentFunds());

        animalOk.Bounds.position = new Vector2(x + AnimalMenuWidth + 4f, y + AnimalMenuHeight - 64f - Border);
        animalOk.Hover(mouse, ticks, 0.1f, 0.05f);
        if (online?.Snapshot == null || catalog?.animals == null)
        {
            GameText.DrawAt(new Vector2(x + Border, y + ClearTop + Border / 2), "Chưa tải được dữ liệu.", GameText.Face.Dialogue);
            animalOk.Draw();
            if (animalOk.Clicked()) Close();
            return;
        }

        RanchOfferView[] stock = catalog.animals.Where(animal => !animal.hatchOnly).ToArray();
        if (animalPictures == null || animalPictures.Length != stock.Length)
            animalPictures = stock.Select((_, i) => new MenuComponent(new Rect(0f, 0f, 128f, 64f), i >= 9
                ? new Rect(128 + i % 3 * 32, i / 3 * 16, 32, 16) : new Rect(i % 3 * 32, 448 + i / 3 * 16, 32, 16), 4f,
                i >= 9 ? FarmRanchAssets.Instance?.cursors2 : null)).ToArray();
        RanchOfferView hovered = null;
        string needed = null;
        for (int i = 0; i < stock.Length; i++)
        {
            MenuComponent picture = animalPictures[i];
            string locked = AnimalLock(stock[i], online.Snapshot);
            picture.Bounds.position = new Vector2(x + Border + i % 3 * 128, y + ClearTop + Border / 2 + i / 3 * 85);
            picture.Shadow = locked == null;
            if (picture.Hover(mouse, ticks, 0.1f, 0.05f, 0.025f)) { hovered = stock[i]; needed = locked; }
            picture.Draw(locked == null ? Color.white : new Color(0f, 0f, 0f, 0.4f));
        }
        animalOk.Draw();
        if (hovered != null) DrawHoveredAnimal(hovered, needed, x, y);

        if (animalOk.Clicked()) { Close(); return; }
        for (int i = 0; i < stock.Length; i++)
        {
            if (!animalPictures[i].Clicked() || AnimalLock(stock[i], online.Snapshot) != null) continue;
            if (GetCurrentFunds() < stock[i].price)
            {
                HudToast.ShowPlain("Bạn không đủ tiền."); // PurchaseAnimalsMenu.cs.11325
                return;
            }
            animalBeingPurchased = stock[i];
            BeginFarmTask(FarmTask.PlaceAnimal);
            return;
        }
    }

    /// <summary>What has to be built, or the name and price on scrolls under the menu and the description at the mouse.</summary>
    private static void DrawHoveredAnimal(RanchOfferView animal, string needed, int x, int y)
    {
        if (needed != null)
        {
            GameText.DrawHoverText(string.Join("\n", GameText.Wrap(needed, 320f, GameText.Face.Dialogue)), GameText.Face.Dialogue,
                HudCanvas.Width, HudCanvas.Height);
            return;
        }
        float under = y + AnimalMenuHeight + ClearTop / 2 + 8f;
        SpriteText.DrawScroll(animal.name, x + ClearSide + 64f, under - 32f, SpriteText.Width("Truffle Pig"));
        Color full = GUI.color;
        if (GetCurrentFunds() < animal.price) GUI.color = new Color(full.r, full.g, full.b, full.a * 0.5f);
        SpriteText.DrawScroll("$" + animal.price + "g", x + ClearSide + 128f, under + 64f, SpriteText.Width("$99999999g"));
        GUI.color = full;
        // What it gives and where it lives are two lines of their own.
        string description = (animal.description ?? "").Replace(". Sống", ".\nSống");
        GameText.DrawTooltip(animal.name, string.Join("\n", GameText.Wrap(description, 320f, GameText.Face.Small)),
            HudCanvas.Width, HudCanvas.Height);
    }

    // ── Farm part ────────────────────────────────────────────────────────────────────────────

    /// <summary>PurchaseAnimalsMenu.cs.11355: "Choose a {house} for your new {animal}".</summary>
    private string AnimalPrompt => animalBeingPurchased == null ? "" :
        $"Chọn {(FarmRanchAssets.Plan(animalBeingPurchased.kind, 1)?.name ?? animalBeingPurchased.kind).ToLowerInvariant()} " +
        $"cho {animalBeingPurchased.name.ToLowerInvariant()} mới";

    /// <summary>buildingType.Contains(buildingTypeILiveIn): a coop or barn of any size, with room.</summary>
    private bool CanHouse(OnlineRanchHome home)
    {
        var snapshot = inventory?.GetComponent<OnlineGameState>()?.Snapshot;
        return LivesIn(home) && snapshot != null && AnimalsIn(home, snapshot) < home.capacity;
    }

    private bool LivesIn(OnlineRanchHome home) =>
        home != null && animalBeingPurchased != null && home.kind == animalBeingPurchased.kind && home.level >= 1;

    private void ChooseAnimalHome(OnlineRanchHome home)
    {
        if (home == null) return;
        if (!CanHouse(home))
        {
            HudToast.ShowError(LivesIn(home) ? "Chuồng này đã đầy." : $"{animalBeingPurchased.name} không sống được ở đây.");
            return;
        }
        // harvestType 2, the pig: no name is asked for, it is bought at once and the next one can follow.
        if (animalBeingPurchased.harvest == "dig")
        {
            if (GetCurrentFunds() < animalBeingPurchased.price) { MoneyDial.Shake(); return; }
            animalHome = home;
            var animals = inventory.GetComponent<OnlineGameState>().Snapshot.ranchAnimals;
            do animalName = RandomName.Next();
            while (animals?.Any(animal => string.Equals(animal.name, animalName, StringComparison.OrdinalIgnoreCase)) == true);
            SubmitAnimalPurchase();
            return;
        }
        animalHome = home;
        namingAnimal = true;
        animalName = RandomName.Next();
        FarmAnimalActor.PlaySpeciesSound(animalBeingPurchased.id);
    }

    /// <summary>
    /// PurchaseAnimalsMenu.draw while naming: 75% black, a 512x192 dialogue box above the centre
    /// with "Name your new animal:" in dialogueFont, then NamingMenu's text box, OK and dice.
    /// </summary>
    private void DrawNamingBox(float width, float height)
    {
        StardewUiAtlas.DrawFade(0.75f);
        float cx = (int)width / 2, cy = (int)height / 2;
        // drawDialogueBox(cx - 256, cy - 224, 512, 192): its frame starts 64 px lower.
        StardewUiAtlas.DrawGameMenuFrame(new Rect(cx - 256f, cy - 160f, 512f, 128f));
        GameText.DrawAt(new Vector2(cx - 216f, cy - 120f), "Đặt tên cho vật nuôi:", GameText.Face.Dialogue);

        float boxX = cx - 192f, boxY = cy;
        bool entered = !purchasePending && NamingWidgets.EnterPressed();
        // The server takes 18 letters.
        if (!purchasePending) NamingWidgets.Type(ref animalName, maxLength: 18);
        NamingWidgets.DrawTextBox(boxX, boxY, animalName);
        bool ok = NamingWidgets.OkButton(boxX, boxY, !purchasePending);
        if (NamingWidgets.DiceButton(boxX, boxY, !purchasePending)) animalName = RandomName.Next();
        if (ok) GameAudio.Play("smallSelect");
        if (ok || entered) SubmitAnimalPurchase();
    }

    private void SubmitAnimalPurchase()
    {
        var online = inventory?.GetComponent<OnlineGameState>();
        string name = animalName?.Trim() ?? "";
        if (online == null || animalHome == null || animalBeingPurchased == null || name.Length == 0) return;
        RanchOfferView offer = animalBeingPurchased;
        bool named = namingAnimal;
        purchasePending = true;
        online.BuyRanchAnimal(offer.id, name, animalHome.id, error =>
        {
            purchasePending = false;
            if (error != null)
            {
                HudToast.ShowError(error);
                return;
            }
            if (!named)
            {
                animalHome = null;
                FarmAnimalActor.PlaySpeciesSound(offer.id);
                HudToast.ShowPlain($"Đã mua {offer.name.ToLowerInvariant()}!"); // PurchaseAnimalsMenu.cs.11324
                return;
            }
            // Closed meanwhile by something else.
            if (farmTask != FarmTask.PlaceAnimal) return;
            ScreenFade.Through(() =>
            {
                if (this == null || !enabled) return;
                Close();
                // marnieAnimalPurchaseMessage (kept in English); of the animals named here only a rabbit can be a male.
                string whose = offer.id == "rabbit" && UnityEngine.Random.value < 0.5f ? "his" : "her";
                NpcConversation.ShowPages("Marnie", new List<NpcDialoguePage>
                    { new($"Great! I'll send little {name} to {whose} new home right away.", 0) });
            });
        });
    }
}
