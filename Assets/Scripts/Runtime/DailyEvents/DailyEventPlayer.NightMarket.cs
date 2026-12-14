using System;
using System.Collections.Generic;
using System.Linq;
using DailyEvents;
using UnityEngine;

/// <summary>
/// The Night Market (BeachNightMarket): on winter 15-17 the Beach is the market map all day
/// (Game1.warpFarmer / warpCharacter swap "Beach" for "BeachNightMarket"). Nobody stands there
/// as a festival cast: the merchants are drawn into the map, and their stalls are tiles of the
/// Buildings layer that open at 17:00 (BeachNightMarket.checkAction).
/// </summary>
internal sealed partial class DailyEventPlayer
{
    private const int MarketOpens = 1700;

    /// <summary>The festival can be entered now: the market is open to walk around all day.</summary>
    private bool Enterable(DailyEventDefinition entry) =>
        entry.activity == "market" || entry.WithinHours(Clock.TimeOfDay);

    /// <summary>
    /// Game1.warpFarmer: a warp to the Beach on a market day lands on the market map at the same
    /// tile, and the Submarine and the Mermaid's boat send the farmer back to "BeachNightMarket".
    /// </summary>
    private LocationManager.WarpRedirect RedirectToNightMarket(string target)
    {
        DailyEventDefinition market = calendar.Events.FirstOrDefault(candidate => candidate.kind == "festival" &&
            candidate.activity == "market" && candidate.IsDue(Date));
        if (market == null || target != "BeachNightMarket" && target != market.location) return null;
        var redirect = new LocationManager.WarpRedirect { Target = market.map, KeepTile = true };
        if (festival == market)
        {
            redirect.Accepted = redirect.Done = true;
            return redirect;
        }
        Submit(market, "visit", () =>
        {
            festival = market;
            redirect.Accepted = true;
        }, location: market.location, finished: () => redirect.Done = true);
        return redirect;
    }

    /// <summary>BeachNightMarket.checkAction: the stall under the cursor (or in front of the farmer).</summary>
    private bool TryMarketTile(DailyEventDefinition entry, Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        bool At(params (int X, int Y)[] tiles) =>
            tiles.Any(tile => NpcShop.HitActionTile(pointer, standing, facing, tile.X, tile.Y));
        if (At((39, 30))) OpenMarketShop("night_market.traveler"); // 399: the travelling merchant
        else if (At((19, 33))) OpenMarketShop("night_market"); // 595: the decoration boat ("BlueBoat")
        else if (At((47, 34), (48, 34))) OpenMarketShop("night_market.magic"); // 70: the magic shop boat
        else if (At((43, 34))) AskPainter(entry); // 68: Lupini's painting
        else if (At((13, 37), (14, 37))) AskCoffee(entry); // 69 / 877: the free coffee
        else if (At((32, 34))) AskWarper(entry); // 1285: the desert warper
        else return false;
        farmer.SetMovement(Vector2.zero);
        return true;
    }

    private void AddMarketOptions(DailyEventDefinition entry, List<(string, Action)> options)
    {
        options.Add(("Xe hàng rong", () => OpenMarketShop("night_market.traveler")));
        options.Add(("Thuyền đồ trang trí", () => OpenMarketShop("night_market")));
        options.Add(("Thuyền phép thuật", () => OpenMarketShop("night_market.magic")));
        options.Add(("Họa sĩ Lupini", () => AskPainter(entry)));
        options.Add(("Cà phê miễn phí", () => AskCoffee(entry)));
        options.Add(("Dịch chuyển tới sa mạc (250g)", () => AskWarper(entry)));
        // The doors on the map: LockedDoorWarp 14 15 Submarine 1700 2300 and 4 10 MermaidHouse 1700 2430.
        if (Clock.TimeOfDay >= MarketOpens && Clock.TimeOfDay < 2300)
            options.Add(("Lên tàu ngầm", () => VisitMarketVenue("Submarine", 14, 15)));
        if (Clock.TimeOfDay >= MarketOpens && Clock.TimeOfDay < 2430)
            options.Add(("Xem nàng tiên cá", () => VisitMarketVenue("MermaidHouse", 4, 10)));
    }

    private bool MarketClosed(string message)
    {
        if (Clock.TimeOfDay >= MarketOpens) return false;
        ShowText("", message);
        return true;
    }

    private void OpenMarketShop(string shop)
    {
        if (MarketClosed("Cửa hàng này đến 5 giờ chiều mới mở cửa.")) return;
        NpcShop.OpenFestival(shop, inventory);
    }

    /// <summary>"PainterQuestion": tonight's painting for 1,200g, one per night.</summary>
    private void AskPainter(DailyEventDefinition entry)
    {
        if (MarketClosed("Họa sĩ vẫn đang bày tranh. Hãy quay lại sau 5 giờ chiều nhé.")) return;
        if (Completed(entry.Key(Date) + "/painting/" + Date.Day) > 0)
        {
            ShowText("", "Bức tranh của đêm nay đã được bán rồi.");
            return;
        }
        NpcConversation.ShowChoices("Bạn có muốn mua bức tranh này với giá 1.200g không?", new (string, Action)[]
        {
            ("Có", () =>
            {
                if (session.Snapshot.money < 1200) ShowText("", "Bạn không đủ tiền.");
                else Submit(entry, "painting", () => GameAudio.Play("purchase"));
            }),
            ("Không", () => { })
        });
    }

    /// <summary>"GiftGiverQuestion": a free cup of coffee once a night.</summary>
    private void AskCoffee(DailyEventDefinition entry)
    {
        if (MarketClosed("Hãy quay lại sau 5 giờ chiều để nhận quà miễn phí nhé!")) return;
        if (Completed(entry.Key(Date) + "/coffee/" + Date.Day) > 0)
        {
            ShowText("", "Chúc bạn ngon miệng!");
            return;
        }
        NpcConversation.ShowChoices("Đêm nay lạnh quá... Bạn có muốn một ly cà phê nóng miễn phí không?", new (string, Action)[]
        {
            ("Có", () =>
            {
                var view = AttachMarketView(entry);
                if (view == null) Submit(entry, "coffee", () => { });
                else view.StartCoroutine(PourThenGive(view, entry));
            }),
            ("Không", () => { })
        });
    }

    private System.Collections.IEnumerator PourThenGive(NightMarketView view, DailyEventDefinition entry)
    {
        farmer.SetMovement(Vector2.zero);
        yield return view.PourCoffee();
        Submit(entry, "coffee", () => GameAudio.Play("coin"));
    }

    private NightMarketView AttachMarketView(DailyEventDefinition entry) =>
        Location == null || Location.LocationName != entry.map ? null :
            NightMarketView.Attach(Location, () => Date.DayOfSeason - 14,
                () => Completed(entry.Key(Date) + "/painting/" + Date.Day) > 0);

    /// <summary>Submarine.checkAction on the control panel (Buildings 217 at 2, 9).</summary>
    private bool TrySubmarinePanel(DailyEventDefinition entry, Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        if (!NpcShop.HitActionTile(pointer, standing, facing, 2, 9)) return false;
        var view = SubmarineView.Attach(Location);
        farmer.SetMovement(Vector2.zero);
        if (view == null) return true;
        if (!view.Submerged)
            NpcConversation.ShowChoices("Lặn xuống đáy biển sâu với giá 1.000g?", new (string, Action)[]
            {
                ("Có", () =>
                {
                    if (session.Snapshot.money < 1000) ShowText("", "Bạn không đủ tiền.");
                    else Submit(entry, "submarine", view.Submerge);
                }),
                ("Không", () => { })
            });
        else if (!view.Busy)
            NpcConversation.ShowChoices("Quay lên mặt nước?", new (string, Action)[]
            {
                ("Có", () => Submit(entry, "submarine_up", view.Ascend)),
                ("Không", () => { })
            });
        return true;
    }

    /// <summary>"WarperQuestion": 250g to be warped to the Desert like a Warp Totem: Desert.</summary>
    private void AskWarper(DailyEventDefinition entry)
    {
        NpcConversation.ShowChoices("Bạn có muốn dịch chuyển tới sa mạc với giá 250g không?", new (string, Action)[]
        {
            ("Có", () =>
            {
                if (session.Snapshot.money < 250) ShowText("", "Bạn không đủ tiền.");
                else Submit(entry, "warper", () =>
                {
                    GameAudio.Play("wand");
                    LocationManager.Instance?.WarpFarmer("Desert", 35, 43, Vector2.down);
                });
            }),
            ("Không", () => { })
        });
    }
}
