using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>A bid that stood: a farmer's (<see cref="UserId"/>) or an NPC's (<see cref="Name"/> is its id).</summary>
public sealed record AuctionBid(Guid? UserId, string Name, long Amount, DateTime AtUtc)
{
    [JsonIgnore] public bool IsNpc => UserId == null;
}

/// <summary>An NPC in the room. Limit is what the lot is worth to it, never more than Budget.</summary>
public sealed class AuctionNpc
{
    public string Id { get; set; } = "";
    public string Personality { get; set; } = "";
    public long Limit { get; set; }
    public long Budget { get; set; }
    public bool Quit { get; set; }
    public bool TookRevenge { get; set; }
    public string Mood { get; set; } = "arrive";
    public string Line { get; set; } = "";
    /// <summary>Changes with every new line, so that a client shows each once.</summary>
    public int LineTurn { get; set; }
}

/// <summary>
/// One auction session: the clock, the bids and the NPCs. Pure rules, no database: the same seed, the same farmers' bids
/// and the same times always give the same session, whoever looks and whenever, so leaving or restarting changes nothing.
/// NPCs only ever see the price that stands, as everybody in the room does.
/// </summary>
public sealed class AuctionFloor
{
    public int Seed { get; set; }
    public long Opening { get; set; }
    public DateTime OpensUtc { get; set; }
    public DateTime EndsUtc { get; set; }
    public int Extensions { get; set; }
    /// <summary>Someone came: the NPCs only bid against people.</summary>
    public bool Attended { get; set; }
    public int Turn { get; set; }
    public DateTime NextNpcUtc { get; set; }
    public List<AuctionBid> Bids { get; set; } = [];
    public List<AuctionNpc> Npcs { get; set; } = [];

    [JsonIgnore] public AuctionBid? Leader => Bids.Count == 0 ? null : Bids[^1];
    [JsonIgnore] public long Step => StepAt(Leader?.Amount ?? Opening);
    [JsonIgnore] public long MinimumBid => Leader == null ? Opening : Leader.Amount + Step;

    public static AuctionFloor Create(int seed, long opening, DateTime opensUtc) => new()
    {
        Seed = seed, Opening = opening, OpensUtc = opensUtc, EndsUtc = opensUtc.AddSeconds(AuctionRules.Table.BiddingSeconds)
    };

    public string ToJson() => JsonSerializer.Serialize(this);
    public static AuctionFloor FromJson(string json) => JsonSerializer.Deserialize<AuctionFloor>(json)!;

    public static long StepAt(long price) =>
        Math.Max(AuctionRules.Table.SmallestStep, price * AuctionRules.Table.StepPercent / 100 / 100 * 100);

    /// <summary>Farmers are there: NPCs take the empty seats, once.</summary>
    public bool Attend(DateTime now, int farmers, LandLot lot)
    {
        if (Attended || now >= EndsUtc) return false;
        Attended = true;
        var table = AuctionRules.Table;
        var random = new Random(Seed);
        int seats = Math.Clamp(table.RoomSize - Math.Max(1, farmers), 0, table.MostNpcs);
        var waiting = table.Bidders.OrderBy(_ => random.Next()).ToList();
        long worth = AuctionRules.Worth(lot);
        while (Npcs.Count < seats && waiting.Count > 0)
        {
            // One of each personality first, so that no two sessions are all alike.
            var bidder = waiting.FirstOrDefault(next => Npcs.All(npc => npc.Personality != next.Personality)) ?? waiting[0];
            waiting.Remove(bidder);
            var kind = table.Personalities[bidder.Personality];
            long budget = Percent(worth, random.Next(table.BudgetPercent[0], table.BudgetPercent[1] + 1));
            int limit = random.Next(kind.Limit[0], kind.Limit[1] + 1) + (AuctionRules.Likes(bidder, lot) ? table.LikedPercent : 0);
            var npc = new AuctionNpc { Id = bidder.Id, Personality = bidder.Personality, Budget = budget, Limit = Math.Min(budget, Percent(worth, limit)) };
            Speak(npc, "arrive", random);
            Npcs.Add(npc);
        }
        NextNpcUtc = (now > OpensUtc ? now : OpensUtc).AddMilliseconds(random.Next(2500, 5000));
        return true;
    }

    /// <summary>Plays every NPC move due by <paramref name="now"/>, each at its own time. True when anything changed.</summary>
    public bool Advance(DateTime now)
    {
        if (!Attended) return false;
        bool changed = false;
        while (Npcs.Count > 0 && NextNpcUtc <= now && NextNpcUtc < EndsUtc)
        {
            changed = true;
            DateTime at = NextNpcUtc;
            var random = new Random(unchecked(Seed + ++Turn * 7919));
            Move(at, random);
            bool closing = (EndsUtc - at).TotalSeconds <= 15;
            NextNpcUtc = at.AddMilliseconds(closing ? random.Next(1000, 3000) : random.Next(2500, 6500));
        }
        return changed;
    }

    /// <summary>A farmer's bid, checked by the caller against the farmer's own money. Null when it stands.</summary>
    public string? Bid(Guid user, string name, long amount, DateTime now)
    {
        if (now < OpensUtc) return "Phiên đấu giá chưa mở.";
        if (now >= EndsUtc) return "Phiên đấu giá đã kết thúc.";
        if (Leader?.UserId == user) return "Bạn đang dẫn đầu phiên đấu giá.";
        if (amount < MinimumBid) return $"Giá đấu phải từ {MinimumBid:N0}g trở lên.";
        Place(new AuctionBid(user, name, amount, now), new Random(unchecked(Seed + Turn * 7919 + Bids.Count)));
        return null;
    }

    /// <summary>The gavel fell: every NPC shows how it took it.</summary>
    public void Close()
    {
        Turn++;
        var random = new Random(unchecked(Seed + Turn * 7919));
        foreach (var npc in Npcs) Speak(npc, Leader is { IsNpc: true } winner && winner.Name == npc.Id ? "win" : "lose", random);
    }

    private void Move(DateTime at, Random random)
    {
        var willing = new List<AuctionNpc>();
        foreach (var npc in Npcs)
        {
            if (npc.Quit || Leader is { IsNpc: true } leader && leader.Name == npc.Id) continue;
            var kind = AuctionRules.Table.Personalities[npc.Personality];
            if (npc.Limit < MinimumBid && !npc.TookRevenge && Bids.Any(bid => bid.IsNpc && bid.Name == npc.Id))
            {
                npc.TookRevenge = true;
                if (random.Next(100) < kind.Revenge) npc.Limit = Math.Min(npc.Budget, Percent(npc.Limit, 100 + kind.RevengePercent));
            }
            if (npc.Limit < MinimumBid)
            {
                npc.Quit = true;
                Speak(npc, "quit", random);
            }
            else if (kind.LastSeconds == 0 || (EndsUtc - at).TotalSeconds <= kind.LastSeconds) willing.Add(npc);
        }
        if (willing.Count == 0) return;
        int pick = random.Next(willing.Sum(npc => AuctionRules.Table.Personalities[npc.Personality].Eager));
        var chosen = willing.First(npc => (pick -= AuctionRules.Table.Personalities[npc.Personality].Eager) < 0);
        long amount = MinimumBid + Step * random.Next(AuctionRules.Table.Personalities[chosen.Personality].Jump);
        if (amount > chosen.Limit) amount = MinimumBid;
        Place(new AuctionBid(null, chosen.Id, amount, at), random);
    }

    private void Place(AuctionBid bid, Random random)
    {
        if (Leader is { IsNpc: true } beaten && Npcs.Find(npc => npc.Id == beaten.Name) is { } loser) Speak(loser, "outbid", random);
        Bids.Add(bid);
        if (bid.IsNpc) Speak(Npcs.Find(npc => npc.Id == bid.Name)!, "bid", random);
        var table = AuctionRules.Table;
        if (Extensions >= table.MaxExtensions || (EndsUtc - bid.AtUtc).TotalSeconds >= table.ExtendSeconds) return;
        Extensions++;
        EndsUtc = bid.AtUtc.AddSeconds(table.ExtendSeconds);
    }

    private void Speak(AuctionNpc npc, string mood, Random random)
    {
        string[] lines = AuctionRules.Table.Lines[npc.Personality][mood];
        npc.Mood = mood;
        npc.Line = lines[random.Next(lines.Length)];
        npc.LineTurn = Turn * 100 + Bids.Count + 1;
    }

    private static long Percent(long value, int percent) => value * percent / 100;
}
