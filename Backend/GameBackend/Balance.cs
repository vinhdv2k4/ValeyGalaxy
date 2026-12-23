using System.Text.Json;

/// <summary>The numbers the game is balanced with, all in balance.json (read once when the server starts).</summary>
public sealed record BalanceTable(DayBalance Day, PassOutBalance PassOut, RentBalance Rent, int LedgerDays);
/// <param name="SecondsPerDay">Real seconds from 6:00 to 2:00.</param>
/// <param name="SecondsToSleep">Real seconds of the day to play before it can be slept through.</param>
/// <param name="RestEnergyPerSecond">Energy a farmer lying in bed gets back each real second.</param>
/// <param name="RestEnergyPerDay">The most energy resting gives back in one day.</param>
public sealed record DayBalance(int SecondsPerDay, int SecondsToSleep, double RestEnergyPerSecond, int RestEnergyPerDay);
public sealed record PassOutBalance(int GoldPercent, int GoldLimit);
public sealed record RentBalance(int StarterLotGold, int Days);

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
        if (table is not { Day: not null, PassOut: not null, Rent: not null })
            throw new InvalidDataException("balance.json thiếu mục day, passOut hoặc rent.");
        var day = table.Day;
        if (day.SecondsPerDay < 60 || day.SecondsToSleep < 0 || day.SecondsToSleep > day.SecondsPerDay ||
            day.RestEnergyPerSecond < 0 || day.RestEnergyPerDay < 0 ||
            table.PassOut.GoldPercent is < 0 or > 100 || table.PassOut.GoldLimit < 0 ||
            table.Rent.StarterLotGold < 0 || table.Rent.Days < 1 || table.LedgerDays < 1)
            throw new InvalidDataException("balance.json có số không hợp lệ.");
        return table;
    }
}
