using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The upgraded farmhouse's kitchen. FarmHouse.performAction "kitchen" (the stove tiles) runs
/// GameLocation.ActivateKitchen, which opens CraftingPage with cooking = true and the fridge as a
/// material container; FarmHouse.checkAction tile 173 opens the fridge (Chest with fridge = true).
/// A Workbench and a Cookout Kit open the same standalone menu (CraftingPageView draws the page).
/// </summary>
internal sealed class FarmhouseKitchen : MonoBehaviour
{
    // Buildings-layer tiles from Content/Maps/FarmHouse1.tbin and FarmHouse2.tbin.
    private static readonly Dictionary<string, (int FromX, int ToX, int Y, int FridgeX)> Kitchens = new()
    {
        ["FarmHouse1"] = (2, 5, 4, 6),
        ["FarmHouse2"] = (19, 23, 23, 24)
    };

    private const float Width = 880f, FrameHeight = 616f;
    private readonly MenuComponent closeButton = MenuComponent.CloseButton(0f, -64f, Width);
    private readonly MenuTicks clock = new();

    private static FarmhouseKitchen instance;
    private OnlineGameState online;
    private CraftingPageView view;
    private string openedAt;
    private int openedFrame;

    internal static bool IsOpen => instance != null && instance.enabled;

    /// <summary>Closes the menu whatever it holds: the item on the cursor goes into the bag (emergencyShutDown).</summary>
    internal static void Close()
    {
        if (!IsOpen) return;
        instance.view?.Stow();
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

    /// <summary>The fridge's Buildings tile (173) of the farmhouse the player is in.</summary>
    internal static bool IsFridge(int x, int y)
    {
        var house = LocationManager.Instance?.CurrentLocation;
        return house != null && house.LocationName == "FarmHouse" && house.ContentMapName != null &&
            Kitchens.TryGetValue(house.ContentMapName, out var kitchen) && x == kitchen.FridgeX && y == kitchen.Y;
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
        OpenStation(online, true, null);
        return true;
    }

    /// <summary>The dish's name for a Data/CookingRecipes key (Fried Egg, Cran. Sauce...).</summary>
    internal static string RecipeDisplayName(OnlineGameState online, string recipe) => CraftingPageView.DishName(online, recipe);

    /// <param name="station">The placed Workbench (crafting) or Cookout Kit (cooking); null for the kitchen.</param>
    internal static void OpenStation(OnlineGameState online, bool cooking, string station)
    {
        if (instance == null)
        {
            var host = new GameObject("CookingMenu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<FarmhouseKitchen>();
        }
        instance.online = online;
        instance.view = new CraftingPageView(cooking, station);
        instance.openedAt = LocationManager.Instance?.CurrentLocation?.LocationName;
        instance.openedFrame = Time.frameCount;
        instance.enabled = true;
        // CraftingPage's constructor: "bigSelect".
        GameAudio.Play("bigSelect");
        InputController.SuppressWorldUseAfterModal();
    }

    private void Update()
    {
        if (Time.frameCount == openedFrame) return;
        if (LocationManager.Instance?.CurrentLocation?.LocationName != openedAt) { Close(); return; }
        var keyboard = Keyboard.current;
        if ((keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || GameKeys.Pressed(GameKey.Interact)) ||
             Gamepad.current?.buttonEast.wasPressedThisFrame == true) && view.ReadyToClose)
            Close();
    }

    private void OnGUI()
    {
        if (view == null || online == null || online.Snapshot == null) return;
        // The frame's top left: the menu is centred, its top 64 px higher. CraftingPage alone does not darken the world.
        Matrix4x4 old = HudCanvas.Begin(-60);
        GUI.matrix *= Matrix4x4.Translate(new Vector2((int)(HudCanvas.Width / 2f - Width / 2f), (int)(HudCanvas.Height / 2f - (FrameHeight + 64f) / 2f) + 64f));
        try
        {
            StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 0f, Width, FrameHeight));
            if (closeButton.Clicked())
            {
                if (view.ReadyToClose) Close();
                return;
            }
            closeButton.Hover(Event.current.mousePosition, clock.Next(), 0.5f);
            closeButton.Draw();
            view.Draw(online, FrameHeight);
        }
        finally { HudCanvas.End(old); }
    }
}
