using System;
using System.Linq;
using UnityEngine;

/// <summary>
/// Marnie's livestock menu: pick an animal, choose a coop or barn with room on the farm, then name it.
/// </summary>
public sealed partial class NpcShop
{
    private const float AnimalMenuWidth = 3 * 128f + 2 * 40f;
    private const float AnimalMenuHeight = 320f + 64f;

    private RanchOfferView animalBeingPurchased;
    private OnlineRanchHome animalHome;
    private bool namingAnimal;
    private string animalName = "";

    private void DrawAnimalShop()
    {
        if (farmTask != FarmTask.None) { DrawFarmTask(); return; }
        var online = inventory?.GetComponent<OnlineGameState>();
        var catalog = FarmRanchAssets.Data;
        const float canvasWidth = 760f, canvasHeight = 640f;
        float scale = Mathf.Min(1f, Screen.width / (canvasWidth + 32f), Screen.height / (canvasHeight + 32f));
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;
        Matrix4x4 oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - canvasWidth * scale) * 0.5f,
            (Screen.height - canvasHeight * scale) * 0.5f, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));
        try { DrawAnimalStock(online, catalog, canvasWidth); }
        finally { GUI.matrix = oldMatrix; }
        StardewUiAtlas.DrawHudMoneyBox(GetCurrentFunds());
    }

    private string AnimalLock(RanchOfferView offer, OnlineGameSnapshot snapshot)
    {
        var sameKind = (snapshot.ranchHomes ?? Array.Empty<OnlineRanchHome>())
            .Where(home => home.kind == offer.kind).ToArray();
        var homes = sameKind.Where(home => home.level >= offer.level).ToArray();
        string needed = FarmRanchAssets.Plan(offer.kind, offer.level)?.name ?? offer.kind;
        if (homes.Length == 0)
        {
            // Say why: nothing built yet, still under construction, or not upgraded far enough.
            var building = sameKind.Where(home => home.targetLevel >= offer.level && home.readyDay > snapshot.gameDay)
                .OrderBy(home => home.readyDay).FirstOrDefault();
            if (building != null) return $"{needed} đang xây, xong vào ngày {building.readyDay}";
            if (sameKind.Length > 0) return $"Cần nâng cấp lên {needed}";
            return "Cần xây " + needed;
        }
        if (homes.All(home => AnimalsIn(home, snapshot) >= home.capacity)) return "Chuồng đã đầy";
        return null;
    }

    private static int AnimalsIn(OnlineRanchHome home, OnlineGameSnapshot snapshot) =>
        snapshot.ranchAnimals?.Count(animal => animal.home == home.id) ?? 0;

    private void DrawAnimalStock(OnlineGameState online, RanchShopData catalog, float canvasWidth)
    {
        Texture2D font = StardewUiAtlas.FontBold;
        float x = (canvasWidth - AnimalMenuWidth) * 0.5f, y = 72f;
        var box = new Rect(x, y, AnimalMenuWidth, AnimalMenuHeight);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        string title = "Mua vật nuôi";
        float titleWidth = NpcBitmapText.GetStringWidth(title, 2.4f) + 80f;
        var titleScroll = new Rect(x + 96f - 40f, y - 56f, titleWidth, 72f);
        DrawScroll(titleScroll);
        NpcBitmapText.Draw(font, new Rect(titleScroll.x, titleScroll.y + 18f, titleScroll.width, 40f), title, 2.4f, centered: true);

        var cancel = new Rect(box.xMax + 4f, box.yMax - 64f - 40f, 64f, 64f);
        if (SpriteButton(cancel, CancelSource, Color.white) && !purchasePending) { Close(); return; }
        if (online?.Snapshot == null || catalog?.animals == null)
        {
            DrawText(font, new Rect(x + 40f, y + 120f, 400f, 40f), "Chưa tải được dữ liệu.", 2f);
            return;
        }

        RanchOfferView hovered = null;
        string hoveredLock = null;
        for (int i = 0; i < catalog.animals.Length; i++)
        {
            RanchOfferView offer = catalog.animals[i];
            if (offer.hatchOnly) continue;
            var slot = new Rect(x + 40f + i % 3 * 128f, y + 96f + 20f + i / 3 * 85f, 128f, 64f);
            string locked = AnimalLock(offer, online.Snapshot);
            bool hover = slot.Contains(Event.current.mousePosition);
            Rect art = hover && locked == null ? new Rect(slot.center - slot.size * 0.55f, slot.size * 1.1f) : slot;
            StardewUiAtlas.DrawCursorsSprite(art, new Rect(i % 3 * 32, 448 + i / 3 * 16, 32, 16),
                locked == null ? Color.white : new Color(0f, 0f, 0f, 0.4f));
            if (hover) { hovered = offer; hoveredLock = locked; }
            if (!GUI.Button(slot, GUIContent.none, GUIStyle.none) || purchasePending) continue;
            if (locked != null) { GameAudio.Play("cancel"); continue; }
            if (GetCurrentFunds() < offer.price)
            {
                MoneyDial.Shake();
                GameAudio.Play("cancel");
                feedback = "Bạn không đủ tiền.";
                continue;
            }
            animalBeingPurchased = offer;
            feedback = "";
            BeginFarmTask(FarmTask.PlaceAnimal);
        }

        if (hovered != null)
        {
            if (hoveredLock != null) DrawHoverText(hoveredLock);
            else
            {
                var nameScroll = new Rect(x + 16f + 64f, box.yMax - 32f + 48f, NpcBitmapText.GetStringWidth("Truffle Pig", 2.4f) + 80f, 72f);
                DrawScroll(nameScroll);
                NpcBitmapText.Draw(font, new Rect(nameScroll.x, nameScroll.y + 18f, nameScroll.width, 40f), hovered.name, 2.4f, centered: true);
                var priceScroll = new Rect(x + 16f + 128f, nameScroll.yMax + 8f, NpcBitmapText.GetStringWidth("$99999999g", 2.4f) + 80f, 72f);
                DrawScroll(priceScroll);
                DrawColored(new Rect(priceScroll.x + 40f, priceScroll.y + 18f, priceScroll.width - 80f, 40f),
                    $"$ {hovered.price:N0}g", 2.2f, GetCurrentFunds() >= hovered.price ? TextColor : new Color(TextColor.r, TextColor.g, TextColor.b, 0.5f));
                DrawAnimalDescription(hovered);
            }
        }
        if (!string.IsNullOrEmpty(feedback))
            DrawColored(new Rect(x + 40f, box.yMax - 70f, AnimalMenuWidth - 80f, 36f), feedback, 1.7f, Color.red);
    }

    private static void DrawAnimalDescription(RanchOfferView offer)
    {
        GameText.DrawTooltip(offer.name, offer.description ?? "", 760f, 640f);
    }

    // ── Farm part ────────────────────────────────────────────────────────────────────────────

    private bool CanHouse(OnlineRanchHome home)
    {
        var snapshot = inventory?.GetComponent<OnlineGameState>()?.Snapshot;
        return home != null && snapshot != null && animalBeingPurchased != null &&
               home.kind == animalBeingPurchased.kind && home.level >= animalBeingPurchased.level &&
               AnimalsIn(home, snapshot) < home.capacity;
    }

    private void ChooseAnimalHome(OnlineRanchHome home)
    {
        if (home == null) return;
        if (!CanHouse(home))
        {
            GameAudio.Play("cancel");
            ShowHud(home.kind != animalBeingPurchased.kind || home.level < animalBeingPurchased.level
                ? $"{animalBeingPurchased.name} không sống được ở đây." : "Chuồng này đã đầy.");
            return;
        }
        ClearBuildingTint();
        animalHome = home;
        namingAnimal = true;
        animalName = RandomName.Next();
        // PurchaseAnimalsMenu.setUpForAnimalPlacement: the animal's own sound, pitch 1200 +- 200.
        FarmAnimalActor.PlaySpeciesSound(animalBeingPurchased.id);
    }

    /// <summary>
    /// PurchaseAnimalsMenu.draw while naming: 75% black, a 512x192 dialogue box above the centre
    /// with "Name your new animal:" in dialogueFont, then NamingMenu's text box, OK and dice.
    /// </summary>
    private void DrawNamingBox(float width, float height)
    {
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(0f, 0f, width, height), Texture2D.whiteTexture);
        GUI.color = previous;
        float cx = Mathf.Round(width / 2f), cy = Mathf.Round(height / 2f);
        // drawDialogueBox(cx - 256, cy - 224, 512, 192): its parchment is (x + 28, y + 92, 448, 64).
        StardewUiAtlas.DrawStardewDialogueBox(new Rect(cx - 228f, cy - 132f, 448f, 64f));
        GameText.Draw(new Rect(cx - 216f, cy - 120f, 432f, 48f), "Đặt tên cho vật nuôi:", GameText.Face.Dialogue);

        float boxX = cx - 192f, boxY = cy;
        if (!purchasePending) NamingWidgets.Type(ref animalName);
        NamingWidgets.DrawTextBox(boxX, boxY, animalName);
        if (NamingWidgets.DiceButton(boxX, boxY, !purchasePending)) animalName = RandomName.Next();
        if (NamingWidgets.OkButton(boxX, boxY, !purchasePending) || (NamingWidgets.EnterPressed() && !purchasePending))
        {
            GameAudio.Play("smallSelect");
            SubmitAnimalPurchase();
        }
    }

    private void SubmitAnimalPurchase()
    {
        var online = inventory?.GetComponent<OnlineGameState>();
        string name = animalName?.Trim() ?? "";
        if (online == null || animalHome == null || animalBeingPurchased == null) return;
        if (name.Length == 0) { GameAudio.Play("cancel"); return; }
        RanchOfferView offer = animalBeingPurchased;
        purchasePending = true;
        online.BuyRanchAnimal(offer.id, name, animalHome.id, error =>
        {
            purchasePending = false;
            if (error != null)
            {
                GameAudio.Play("cancel");
                ShowHud(error);
                return;
            }
            namingAnimal = false;
            animalHome = null;
            EndFarmTask();
            feedback = "";
            Close();
            NpcConversation.ShowNotice($"Marnie: Tuyệt! Cô sẽ đưa {name} về trang trại của cháu ngay. Nhớ cho ăn và vuốt ve mỗi ngày nhé.");
        });
    }

    private void CancelNaming()
    {
        namingAnimal = false;
        animalHome = null;
        GameAudio.Play("bigDeSelect");
    }
}
