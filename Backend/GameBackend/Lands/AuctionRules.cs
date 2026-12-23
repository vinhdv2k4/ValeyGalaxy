using System.Text.Json;

/// <summary>How one kind of NPC bids (auction.json "personalities"). Percentages of the lot's real worth.</summary>
/// <param name="Jump">Most steps one bid goes over the lowest one allowed.</param>
/// <param name="Eager">Weight when several want to raise a hand at once.</param>
/// <param name="Revenge">Chance, once, to go <paramref name="RevengePercent"/> over the limit after being outbid.</param>
/// <param name="LastSeconds">Bids only this close to the end; 0 at any time.</param>
public sealed record AuctionPersonality(string Name, int[] Limit, int Jump, int Eager, int Revenge = 0,
    int RevengePercent = 0, int LastSeconds = 0);

public sealed record AuctionBidder(string Id, string Personality, string[] Likes);

public sealed record AuctionTable(int EveryMinutes, int NoticeMinutes, int GatherSeconds, int BiddingSeconds,
    int ExtendSeconds, int MaxExtensions, int StepPercent, int SmallestStep, int RoomSize, int MostNpcs, int FreeLots,
    int RelistHours, int GoldPerTile, int[] FertilityPercent, int TraitPercent, int[] BudgetPercent, int LikedPercent,
    Dictionary<string, AuctionPersonality> Personalities, AuctionBidder[] Bidders,
    Dictionary<string, Dictionary<string, string[]>> Lines);

/// <summary>The numbers, bidders and lines of the land auctions (auction.json).</summary>
public static class AuctionRules
{
    public static readonly string[] Moods = ["arrive", "bid", "outbid", "quit", "win", "lose"];

    public static AuctionTable Table { get; } = Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "auction.json")));

    internal static AuctionTable Parse(string json)
    {
        var table = JsonSerializer.Deserialize<AuctionTable>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true
        });
        if (table is not { FertilityPercent.Length: 3, BudgetPercent.Length: 2, Personalities.Count: > 0, Bidders.Length: > 0, Lines: not null })
            throw new InvalidDataException("auction.json thiếu mục.");
        if (table.EveryMinutes < 5 || 1440 % table.EveryMinutes != 0 || table.NoticeMinutes < 1 || table.NoticeMinutes >= table.EveryMinutes ||
            table.GatherSeconds < 5 || table.BiddingSeconds < 15 || table.ExtendSeconds < 3 || table.MaxExtensions < 0 ||
            (table.GatherSeconds + table.BiddingSeconds + table.ExtendSeconds * table.MaxExtensions) >= table.EveryMinutes * 60 ||
            table.StepPercent < 1 || table.SmallestStep < 1 || table.RoomSize < 1 || table.MostNpcs < 0 || table.FreeLots < 1 ||
            table.RelistHours < 1 || table.GoldPerTile < 1 || !Range(table.BudgetPercent) || table.FertilityPercent.Any(percent => percent < 1))
            throw new InvalidDataException("auction.json có số không hợp lệ.");
        foreach (var (key, kind) in table.Personalities)
            if (kind.Limit is not { Length: 2 } || !Range(kind.Limit) || kind.Jump < 1 || kind.Eager < 1 ||
                !table.Lines.TryGetValue(key, out var lines) ||
                Moods.Any(mood => !lines.TryGetValue(mood, out var said) || said.Length < 3))
                throw new InvalidDataException($"auction.json: tính cách {key} không hợp lệ hoặc thiếu câu thoại (mỗi tình huống ít nhất 3 câu).");
        if (table.Bidders.Any(bidder => !table.Personalities.ContainsKey(bidder.Personality)) ||
            table.Bidders.Select(bidder => bidder.Id).Distinct().Count() != table.Bidders.Length || table.Bidders.Length < table.MostNpcs)
            throw new InvalidDataException("auction.json: danh sách NPC đấu giá không hợp lệ.");
        return table;

        static bool Range(int[] range) => range[0] >= 1 && range[1] >= range[0];
    }

    /// <summary>What the lot is really worth; every NPC's own estimate starts from it.</summary>
    public static long Worth(LandLot lot)
    {
        double worth = (double)LandCatalog.SoilTiles(lot) * Table.GoldPerTile * Table.FertilityPercent[lot.Fertility - 1] / 100;
        foreach (string _ in lot.Traits) worth *= 1 + Table.TraitPercent / 100.0;
        return (long)worth;
    }

    public static bool Likes(AuctionBidder bidder, LandLot lot) => bidder.Likes.Any(like => like switch
    {
        "fertile" => lot.Fertility >= 2,
        "large" => LandCatalog.SoilTiles(lot) >= 400,
        _ => lot.Traits.Contains(like)
    });

    /// <summary>The first session start after <paramref name="utcNow"/>, on Vietnam's clock.</summary>
    public static DateTime NextStart(DateTime utcNow)
    {
        var local = utcNow + LeaderRewards.VietnamOffset;
        var midnight = local.Date;
        int slot = (int)((local - midnight).TotalMinutes / Table.EveryMinutes) + 1;
        return DateTime.SpecifyKind(midnight.AddMinutes(slot * Table.EveryMinutes) - LeaderRewards.VietnamOffset, DateTimeKind.Utc);
    }
}
