using System.Collections.Concurrent;
using System.Security.Cryptography;

/// <summary>
/// The fair's two paid games: the 50g are taken when the farmer says "Play" (Event.answerDialogue "fishingGame" and
/// "slingshotGame"), and the score handed in afterwards can be no better than the time played allows.
/// </summary>
public static partial class GameStateEndpoints
{
    private static readonly ConcurrentDictionary<Guid, (int Day, string Game, DateTime Started)> FairGames = new();
    // FishingGame: a Sunfish is at most 17 + 5 points and 10 more when perfect, all doubled by the bonus round; hooking and
    // reeling one takes five seconds at the very best. TargetGame: 50 s, the best rows of targets give under 20 points a second.
    private const int FairFishPoints = 64, FairFishSeconds = 5, SlingshotPointsPerSecond = 20;

    private static string? StartFairGame(StateDocument doc, string game)
    {
        if (doc.Money < FairGamePrice) return "Bạn không đủ tiền.";
        doc.Spend(FairGamePrice, MoneyReason.EventPurchase);
        FairGames[doc.UserId] = (doc.GameDay, game, DateTime.UtcNow);
        return null;
    }

    private static string? FinishFairGame(StateDocument doc, string game, int score, out int points)
    {
        points = 0;
        if (!FairGames.TryGetValue(doc.UserId, out var run) || run.Day != doc.GameDay || run.Game != game) return "Trò chơi chưa bắt đầu.";
        double seconds = (DateTime.UtcNow - run.Started).TotalSeconds;
        int most = game == "fishing" ? Math.Min(MaxFishingScore, FairFishPoints * ((int)(seconds / FairFishSeconds) + 1))
            : Math.Min(MaxSlingshotScore, SlingshotPointsPerSecond * ((int)seconds + 1));
        if (score < 0 || score > most) return "Điểm không hợp lệ.";
        FairGames.TryRemove(doc.UserId, out _);
        points = score;
        return null;
    }

    /// <summary>
    /// WheelSpinGame.update, tick by tick: the arrow starts at pi/16 plus 0-14 steps of pi/256, half the time pi/64 more, and
    /// loses pi/5000 a tick; as it gets slow, luck may push it on when it is about to stop on the other colour. A quarter to three
    /// quarters of a turn is orange; true is green. (Buffed luck is not known to the server: 0.)
    /// </summary>
    internal static bool SpinWheel(bool betOnGreen, int luckLevel, Random random)
    {
        double rotation = 0, velocity = Math.PI / 16 + random.Next(0, 15) * Math.PI / 256;
        if (random.NextDouble() < 0.5) velocity += Math.PI / 64;
        while (true)
        {
            double before = velocity;
            velocity -= 0.000628318530717959;
            if (velocity <= Math.PI / 80 && before > Math.PI / 80)
            {
                if (rotation > Math.PI / 2 && rotation <= 11 * Math.PI / 8 && random.NextDouble() < luckLevel / 15.0)
                {
                    if (betOnGreen) velocity = Math.PI / 48;
                }
                else if ((rotation + Math.PI) % (2 * Math.PI) <= 11 * Math.PI / 8 && !betOnGreen && random.NextDouble() < luckLevel / 20.0)
                    velocity = Math.PI / 48;
            }
            if (velocity <= 0) return !(rotation > Math.PI / 2 && rotation <= 3 * Math.PI / 2);
            rotation = (rotation + velocity) % (2 * Math.PI);
        }
    }

    private static Random FairRandom() => new(RandomNumberGenerator.GetInt32(int.MaxValue));
}
