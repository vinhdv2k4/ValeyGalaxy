using System.Linq;
using UnityEngine;

/// <summary>
/// The bus to the Calico Desert (BusStop.checkAction tile 1057, BusStop.answerDialogue "Bus",
/// Desert "DesertBus"): once the Vault is restored, a 500g ticket from the machine at the bus stop
/// takes the farmer to the desert while Pam is at the wheel, and the parked bus there brings them back.
/// </summary>
internal static class DesertBus
{
    internal const int TicketPrice = 500;
    // Stardew 1.6 maps: the ticket machine, Pam's seat by the bus, and both ends of the trip.
    private static readonly Vector2Int TicketMachine = new(17, 11);
    private static readonly Vector2Int DriverSpot = new(21, 10);
    private static readonly Vector2Int DesertArrival = new(18, 27), BusStopArrival = new(22, 10);
    // The parked bus in the desert covers tiles 17-24 x 24-27.
    private static readonly RectInt DesertBusTiles = new(17, 24, 8, 4);

    private static OnlineGameState online;

    private static OnlineGameState Online
    {
        get
        {
            if (online == null) online = Object.FindFirstObjectByType<OnlineGameState>();
            return online;
        }
    }

    /// <summary>The bus runs from the morning after the Vault is restored (or Joja repaired it).</summary>
    internal static bool IsRunning => CommunityRewardScenes.RewardArrived("vault");

    internal static bool TryInteract(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        GameLocation here = LocationManager.Instance?.CurrentLocation;
        if (here == null) return false;
        if (here.LocationName == "BusStop" && NpcShop.HitActionTile(pointer, standing, facing, TicketMachine.x, TicketMachine.y))
        {
            AskForTicket(here);
            return true;
        }
        if (here.LocationName == "Desert" && TouchesDesertBus(pointer, standing, facing))
        {
            NpcConversation.ShowChoices("Quay về Thung lũng Stardew?", new (string, System.Action)[]
            {
                ("Có", () => Ride("BusStop", BusStopArrival)),
                ("Không", () => { })
            });
            return true;
        }
        return false;
    }

    private static void AskForTicket(GameLocation busStop)
    {
        if (!IsRunning)
        {
            NpcConversation.ShowNotice("Xe buýt đi sa mạc đang tạm ngừng hoạt động.");
            return;
        }
        NpcConversation.ShowChoices($"Mua vé khứ hồi đến Sa mạc Calico với giá {TicketPrice}g?", new (string, System.Action)[]
        {
            ("Có", () => BuyTicket(busStop)),
            ("Không", () => { })
        });
    }

    /// <summary>Pam must be at the wheel, by the bus door; the server takes the fare.</summary>
    private static void BuyTicket(GameLocation busStop)
    {
        if ((Online?.Snapshot?.money ?? 0) < TicketPrice)
        {
            NpcConversation.ShowNotice("Bạn không đủ tiền mua vé.");
            return;
        }
        if (!DriverPresent(busStop))
        {
            NpcConversation.ShowNotice("Không có tài xế. Xe buýt sẽ không thể khởi hành.");
            return;
        }
        Online.BuyBusTicket(error =>
        {
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            Ride("Desert", DesertArrival);
        });
    }

    private static bool DriverPresent(GameLocation busStop)
    {
        Vector3 seat = busStop.TileCenter(DriverSpot.x, DriverSpot.y);
        foreach (var npc in Object.FindObjectsByType<NpcActor>(FindObjectsSortMode.None))
            if (npc.DisplayName == "Pam" && npc.IsVisible && ((Vector2)(npc.transform.position - seat)).sqrMagnitude < 1.5f * 1.5f)
                return true;
        return false;
    }

    private static bool TouchesDesertBus(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        for (int x = DesertBusTiles.xMin; x < DesertBusTiles.xMax; x++)
        for (int y = DesertBusTiles.yMin; y < DesertBusTiles.yMax; y++)
            if (NpcShop.HitActionTile(pointer, standing, facing, x, y)) return true;
        return false;
    }

    private static void Ride(string destination, Vector2Int tile)
    {
        GameAudio.Play("stoneStep");
        LocationManager.Instance?.WarpFarmer(destination, tile.x, tile.y, Vector2.down);
    }
}
