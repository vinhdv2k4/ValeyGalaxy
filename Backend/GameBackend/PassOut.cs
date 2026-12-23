/// <summary>A letter about last night (mail "passedOut1" to "passedOut4") that came on the morning of <paramref name="Day"/>.</summary>
public sealed record PassOutLetter(int Day, string Mail, long GoldLost);
public sealed record ReadPassOutLetterRequest(Guid RequestId, int Day);

/// <summary>Passing out away from home (Farmer.performPassoutWarp) and the bedtime a night is counted from.</summary>
public static partial class GameStateEndpoints
{
    private static void MapPassOut(WebApplication app) =>
        app.MapPost("/api/game/passout-letter", async (HttpRequest request, ReadPassOutLetterRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                int index = doc.Progress.PassOutLetters.FindIndex(letter => letter.Day == input.Day);
                if (index < 0) return "Không có thư.";
                doc.Progress.PassOutLetters.RemoveAt(index);
                return null;
            }));

    /// <summary>Waking up at home: no charge and no letter.</summary>
    private static bool IsHome(string location) => location is "FarmHouse" or "FarmHouse1" or "Cellar";

    /// <summary>
    /// The clock (hhmm) the day ended at. The client tells it, and half the night's counts depend on it, so it is held
    /// to the same bounds as every other time of day (<see cref="MachineClock"/>).
    /// </summary>
    private static int NightClock(MachineClock clock, StateDocument doc, int bedTime, GameDb db)
    {
        int bed = BedClock(bedTime);
        int minute = ClockMinute(clock, doc, bed / 100 * 60 + Math.Min(59, bed % 100), db);
        return minute / 60 * 100 + minute % 60;
    }

    /// <summary>
    /// Farmer.performPassoutWarp: passing out away from home costs a part of the gold carried (balance.json: a tenth, at most 1000g), and
    /// whoever found the farmer writes about it the same morning.
    /// </summary>
    private static void PassOutNight(StateDocument doc, AdvanceDayRequest input, IConfiguration configuration,
        IHostEnvironment environment, GameDb db)
    {
        string? passedOut = input.PassedOutAt?.Trim();
        if (passedOut?.Length > 64) passedOut = passedOut[..64];
        // A day can only end in bed or by passing out. In production (Game:CheckBedLocation turns it on elsewhere) a
        // farmer seen away from home a moment ago did not go to bed, whatever the client says.
        if ((configuration.GetValue<bool?>("Game:CheckBedLocation") ?? environment.IsProduction()) &&
            (string.IsNullOrEmpty(passedOut) || IsHome(passedOut)) &&
            WorldSessionEndpoints.LocationOf(doc.UserId) is { Length: > 0 } seenAt && !IsHome(seenAt) &&
            !AdminAccess.IsAdmin(db.Users.Find(doc.UserId)))
            passedOut = seenAt;
        if (string.IsNullOrEmpty(passedOut) || IsHome(passedOut)) return;

        long fee = Math.Min(Balance.Table.PassOut.GoldLimit, doc.Money * Balance.Table.PassOut.GoldPercent / 100);
        var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, 2600));
        // Game1.MasterPlayer.hasCompletedCommunityCenter() without "JojaMember".
        bool restored = doc.Progress.Milestones.Rooms.Count >= BundleAreas.Length && !IsJojaMember(doc);
        string mail;
        if (random.Next(3) == 0 && restored)
        {
            // Marlon asks nothing.
            mail = "passedOut4";
            fee = 0;
        }
        // Joja (not once the Community Center has driven it out), Linus or Harvey.
        else mail = "passedOut" + random.Next(restored ? 2 : 1, 4);
        doc.Spend(fee, MoneyReason.PassOut);
        doc.Progress.LastPassOutCharge = new PassOutCharge(input.Day, fee, passedOut);
        doc.Progress.PassOutLetters.Add(new PassOutLetter(input.Day, mail, fee));
    }
}
