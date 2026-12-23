public sealed record BusTicketRequest(Guid RequestId);

/// <summary>
/// The bus to the Calico Desert (BusStop.answerDialogue "Bus_Yes"): it runs once the Vault is
/// restored (or Joja fixed it), and a ticket costs 500g at the bus stop. Pam, who drives, is a
/// client-side schedule; the server checks the money, the repair and where the farmer is.
/// </summary>
public static partial class GameStateEndpoints
{
    public const int BusTicketPrice = 500;

    internal static bool BusRunning(PlayerProgress progress, int gameDay) => progress.Milestones.RewardArrived("vault", gameDay);

    private static void MapDesertBus(WebApplication app)
    {
        app.MapPost("/api/game/bus/ticket", async (HttpRequest request, BusTicketRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!BusRunning(doc.Progress, doc.GameDay)) return "Xe buýt đi sa mạc đang tạm ngừng hoạt động.";
                if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, "BusStop")) return "Hãy đến trạm xe buýt.";
                if (doc.Money < BusTicketPrice) return "Bạn không đủ tiền mua vé.";
                doc.Spend(BusTicketPrice, MoneyReason.Travel);
                return null;
            }));
    }
}
