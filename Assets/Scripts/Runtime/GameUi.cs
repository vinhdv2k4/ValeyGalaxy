/// <summary>
/// The one place that knows which menus take over the screen. Gameplay asks here instead of
/// listing every menu itself, so a new menu is added in one spot and nothing forgets it.
/// </summary>
internal static class GameUi
{
    /// <summary>
    /// A modal menu or dialog is open: the farmer stands still and world clicks are ignored.
    /// The farmer's own bag and farmhouse chests are checked separately by their owners.
    /// </summary>
    internal static bool IsModalOpen =>
        NpcConversation.IsOpen || NpcShop.IsOpen || MineElevatorUI.IsOpen ||
        InteractableTV.IsMenuOpen || FarmShippingBin.IsMenuOpen ||
        CalendarBillboard.IsOpen || JojaMorrisDesk.IsOpen || FarmhouseKitchen.IsOpen ||
        // The fair's minigames take the mouse and keys while they run.
        FairStrengthGame.IsOpen || FairGameResults.IsOpen || FairWheelSpin.IsOpen || GrangeMenu.IsOpen || FestivalItemMenu.IsOpen || FlowerDanceShow.IsOpen ||
        QuestLogMenu.IsOpen || SpecialOrdersBoardMenu.IsOpen || DropBoxMenu.IsOpen || MuseumMenu.IsOpen || FishPondMenu.IsOpen ||
        AnimalQueryMenu.IsOpen || GeodeMenu.IsOpen || AnimalHomePicker.IsOpen || LandLotViewer.IsOpen || MenuDialog.IsOpen ||
        EmoteMenu.IsOpen || EmoteSelector.IsOpen;

    /// <summary><see cref="IsModalOpen"/> or the full inventory screen.</summary>
    internal static bool IsMenuOrInventoryOpen => IsModalOpen || FullInventoryMenuUI.IsOpen;

    /// <summary>Closes the menus a night or a knockout interrupts, in the order they stack.</summary>
    internal static void CloseMenus()
    {
        FarmShippingBin.CloseMenu();
        FishPondMenu.Close();
        AnimalQueryMenu.Close();
        GeodeMenu.Close();
        MenuDialog.Dismiss();
        EmoteMenu.Close();
        EmoteSelector.Close();
        DropBoxMenu.Close();
        FestivalMenu.CloseOpen();
        SpecialOrdersBoardMenu.Close();
        MuseumMenu.Close();
        FarmhouseKitchen.Close();
        InteractableTV.CloseMenu();
        NpcShop.CloseMenu();
        if (MineElevatorUI.IsOpen) MineElevatorUI.Close();
        NpcConversation.Close();
    }
}
