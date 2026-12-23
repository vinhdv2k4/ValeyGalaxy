using System.Text.Json;

/// <summary>The numbers the game is balanced with, all in balance.json (read once when the server starts).</summary>
public sealed record BalanceTable(DayBalance Day, PassOutBalance PassOut, RentBalance Rent, MarketBalance Market, RankingBalance Ranking, int LedgerDays);
/// <param name="SecondsPerDay">Real seconds from 6:00 to 2:00.</param>
/// <param name="SecondsToSleep">Real seconds of the day to play before it can be slept through.</param>
/// <param name="RestEnergyPerSecond">Energy a farmer lying in bed gets back each real second.</param>
/// <param name="RestEnergyPerDay">The most energy resting gives back in one day.</param>
public sealed record DayBalance(int SecondsPerDay, int SecondsToSleep, double RestEnergyPerSecond, int RestEnergyPerDay);
public sealed record PassOutBalance(int GoldPercent, int GoldLimit);
public sealed record RentBalance(int StarterLotGold, int Days);
/// <param name="OutOfSeasonPercent">A crop's price in a season it does not grow in.</param>
/// <param name="AnimalWinterPercent">The price of animal products in winter.</param>
/// <param name="FreeGold">Gold's worth of one good that can be sold before its price moves.</param>
/// <param name="GoldPerPercent">Gold's worth sold beyond that for each percent off.</param>
/// <param name="RecoveryPercentPerDay">How much of what was sold the market forgets each night.</param>
/// <param name="MinPercent">No price goes below this, or above <paramref name="MaxPercent"/>.</param>
public sealed record MarketBalance(int OutOfSeasonPercent, int AnimalWinterPercent, int FreeGold, int GoldPerPercent,
    int LargestDropPercent, int RecoveryPercentPerDay, int MinPercent, int MaxPercent);

public static class Balance
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true
    };

    public static BalanceTable Table { get; } =
        Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "balance.json")));

    public static DayBalance Day => Table.Day;

    internal static BalanceTable Parse(string json)
    {
        var table = JsonSerializer.Deserialize<BalanceTable>(json, Options);
        if (table is not { Day: not null, PassOut: not null, Rent: not null, Market: not null, Ranking: not null })
            throw new InvalidDataException("balance.json thiếu mục day, passOut, rent, market hoặc ranking.");
        var day = table.Day;
        var market = table.Market;
        if (day.SecondsPerDay < 60 || day.SecondsToSleep < 0 || day.SecondsToSleep > day.SecondsPerDay ||
            day.RestEnergyPerSecond < 0 || day.RestEnergyPerDay < 0 ||
            table.PassOut.GoldPercent is < 0 or > 100 || table.PassOut.GoldLimit < 0 ||
            table.Rent.StarterLotGold < 0 || table.Rent.Days < 1 || table.LedgerDays < 1 ||
            market.MinPercent < 1 || market.MinPercent > 100 || market.MaxPercent < 100 ||
            market.OutOfSeasonPercent < 1 || market.AnimalWinterPercent < 1 || market.FreeGold < 0 || market.GoldPerPercent < 1 ||
            market.LargestDropPercent is < 0 or > 99 || market.RecoveryPercentPerDay is < 1 or > 100 || !table.Ranking.IsValid)
            throw new InvalidDataException("balance.json có số không hợp lệ.");
        return table;
    }
}
