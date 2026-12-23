using System;

/// <summary>Today's prices of the farm's goods in the bag, as the server set them (Market.cs there).</summary>
internal static class MarketPrices
{
    internal static OnlineBagPrice Of(OnlineGameSnapshot snapshot, int slot) =>
        snapshot?.bagPrices == null ? null : Array.Find(snapshot.bagPrices, price => price.slot == slot);

    /// <summary>Why the price is not the usual one, or null.</summary>
    internal static string Note(OnlineBagPrice price)
    {
        if (price == null || price.seasonPercent <= 0) return null;
        string season = price.seasonPercent > 100 ? $"Mùa này được giá: +{price.seasonPercent - 100}%." : null;
        string supply = price.supplyDrop >= 1f
            ? $"Bạn bán nhiều nên giá giảm {price.supplyDrop:0}%, sẽ hồi dần mỗi ngày." : null;
        // A large stack lowers its own price while it is sold.
        string stack = price.stackPrice < price.price ? $"Bán cả chồng: {price.stackPrice:N0}g mỗi món." : null;
        string note = string.Join(" ", Array.FindAll(new[] { season, supply, stack }, part => part != null));
        return note.Length > 0 ? note : null;
    }
}
