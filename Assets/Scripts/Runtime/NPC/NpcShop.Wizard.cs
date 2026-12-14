using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Wizard's book (WizardHouse "WizardBook"): Robin's construction menu in its magical form,
/// CarpenterMenu(magicalConstruction: true). Royal blue boxes and pale golden text, the Wizard's
/// five blueprints, no painting, and every building is finished the moment it is placed.
/// </summary>
public sealed partial class NpcShop
{
    private bool magicalConstruction;

    private static readonly Color RoyalBlue = new(65f / 255f, 105f / 255f, 225f / 255f);
    private static readonly Color PaleGoldenrod = new(238f / 255f, 232f / 255f, 170f / 255f);

    /// <summary>Data/Blueprints descriptions of the Wizard's buildings.</summary>
    private static readonly Dictionary<string, string> WizardBlueprintText = new(StringComparer.Ordinal)
    {
        ["Junimo Hut"] = "Các Junimo sống ở đây sẽ thu hoạch cây trồng đã chín ở gần lều. Thả hạt giống vào lều để chúng gieo trồng.",
        ["Earth Obelisk"] = "Dịch chuyển bạn lên núi.",
        ["Water Obelisk"] = "Dịch chuyển bạn đến bãi biển.",
        ["Desert Obelisk"] = "Dịch chuyển bạn đến sa mạc.",
        ["Gold Clock"] = "Ngăn cỏ dại, đá và cành cây mọc trên nông trại. Hàng rào cũng không bao giờ mục nữa."
    };

    /// <summary>GameLocation.performAction "WizardBook": the magical CarpenterMenu.</summary>
    internal static bool OpenWizardBook(PlayerInventory playerInventory)
    {
        if (!Open("Wizard", null, playerInventory, false, ranch: RanchPage.Buildings)) return false;
        instance.magicalConstruction = true;
        instance.blueprintIndex = 0;
        return true;
    }

    /// <summary>CarpenterMenu(true): Junimo Hut, the three obelisks and the Gold Clock (no Island Obelisk: no island).</summary>
    private void PrepareWizardBlueprints()
    {
        foreach (string kind in WizardMagic.BuildingKinds)
        {
            RanchPlanView plan = FarmRanchAssets.Plan(kind, 1);
            if (plan != null) blueprints.Add(plan);
        }
        blueprintIndex = Mathf.Clamp(blueprintIndex, 0, Mathf.Max(0, blueprints.Count - 1));
    }

    private Color MenuTint => magicalConstruction ? RoyalBlue : Color.white;
    private Color BlueprintColor => magicalConstruction ? PaleGoldenrod : TextColor;

    private string BlueprintDescription(RanchPlanView plan)
    {
        if (magicalConstruction)
            return WizardBlueprintText.TryGetValue(plan.name, out string magic) ? magic : plan.name;
        string text = BlueprintText.TryGetValue(plan.name, out string about) ? about : plan.name;
        return text + $" Thời gian xây: {plan.days} ngày.";
    }

    /// <summary>
    /// BuildableGameLocation.buildStructure(magicalConstruction: true): the building appears at once
    /// with Building.performActionOnConstruction's magic, then the menu closes 2 s later
    /// (returnToCarpentryMenuAfterSuccessfulBuild; the Wizard says nothing).
    /// </summary>
    private void BuildMagically(OnlineGameState online, RanchPlanView plan, Vector2Int tile)
    {
        purchasePending = true;
        GameLocation view = farmView;
        online.BuildWizardBuilding(plan.kind, tile.x, tile.y, error =>
        {
            purchasePending = false;
            if (error != null) { GameAudio.Play("cancel"); ShowHud(error); return; }
            HideOverlay();
            WizardMagic.PlayMagicConstruction(view, plan.kind, tile.x, tile.y);
            CollectOccupiedTiles();
            farewellLine = null;
            farmReturnAt = Time.unscaledTime + 2f;
        });
    }
}
