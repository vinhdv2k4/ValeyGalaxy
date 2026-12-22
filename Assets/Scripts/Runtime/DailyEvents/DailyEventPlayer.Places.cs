using System;
using System.Collections.Generic;
using DailyEvents;
using UnityEngine;

/// <summary>
/// What a festival map answers to (Event.checkAction): shops, signs, the Luau's pot and the villagers with the host's
/// question; and the way out over the map's edge (Event.checkForCollision).
/// </summary>
internal sealed partial class DailyEventPlayer
{
    private enum FestivalTile { Shop, Message, Soup, Pig }

    // The "Action" properties of the festival maps' Buildings layer (tbin). "pig" is tiles 1009-1013 of the "fest" sheet.
    private static readonly Dictionary<string, (FestivalTile Kind, int X, int Y, string Text)[]> FestivalTiles = new()
    {
        ["Town-EggFestival"] = new[] { (FestivalTile.Shop, 20, 53, ""), (FestivalTile.Shop, 21, 53, "") },
        ["Forest-FlowerFestival"] = new[] { (FestivalTile.Shop, 28, 37, ""), (FestivalTile.Shop, 29, 37, "") },
        ["Beach-Luau"] = new[]
        {
            (FestivalTile.Shop, 43, 7, ""), (FestivalTile.Soup, 35, 12, ""), (FestivalTile.Soup, 36, 12, ""), (FestivalTile.Soup, 36, 13, "")
        },
        ["Beach-Jellies"] = new[] { (FestivalTile.Shop, 10, 6, ""), (FestivalTile.Shop, 11, 6, "") },
        // StringsFromMaps is not in this repository: the signs' words are ours.
        ["Town-Fair"] = new[]
        {
            (FestivalTile.Message, 31, 38, "Đồ ăn miễn phí! Cứ tự nhiên nhé."),
            (FestivalTile.Message, 28, 55, "Thử sức mạnh của bạn! Đánh rung chuông để nhận thưởng."),
            (FestivalTile.Message, 37, 55, "Cuộc thi gian hàng: hãy bày chín món đẹp nhất của bạn."),
            (FestivalTile.Message, 50, 60, "Vườn thú nhỏ. Hãy nhẹ tay với các con vật."),
            (FestivalTile.Message, 28, 64, "Bắn ná trúng đích, nhận Star Token!"),
            (FestivalTile.Message, 37, 66, "Star Token: 50g một token."),
            (FestivalTile.Message, 42, 85, "Nhà của thị trưởng Lewis.")
        },
        ["Town-Halloween"] = Shops(25, 26, 49),
        ["Town-Christmas"] = Shops(18, 19, 61),
        ["Forest-IceFestival"] = new[]
        {
            (FestivalTile.Shop, 55, 31, ""), (FestivalTile.Shop, 56, 31, ""), (FestivalTile.Pig, 58, 31, ""), (FestivalTile.Pig, 59, 31, "")
        }
    };

    private static (FestivalTile, int, int, string)[] Shops(int left, int right, int y) => new[]
    {
        (FestivalTile.Shop, left, y, ""), (FestivalTile.Shop, right, y, ""),
        (FestivalTile.Message, 37, 55, "Nhà số 1 đường Willow."), (FestivalTile.Message, 45, 56, "Quán rượu Stardrop."),
        (FestivalTile.Message, 42, 85, "Nhà của thị trưởng Lewis."), (FestivalTile.Message, 47, 86, "Nghĩa trang thị trấn Pelican."),
        (FestivalTile.Message, 102, 89, "Thư viện và bảo tàng.")
    };

    private bool TryFestivalTile(DailyEventDefinition entry, Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        if (!FestivalTiles.TryGetValue(entry.map, out var tiles)) return false;
        foreach (var (kind, x, y, text) in tiles)
        {
            if (!NpcShop.HitActionTile(pointer, standing, facing, x, y)) continue;
            farmer.SetMovement(Vector2.zero);
            switch (kind)
            {
                case FestivalTile.Shop: NpcShop.OpenFestival(entry.id, inventory); break;
                case FestivalTile.Message: NpcConversation.ShowNotice(text); break;
                case FestivalTile.Pig: GameAudio.Play("pig"); break;
                case FestivalTile.Soup when Completed(entry.Key(Date)) == 0 && !luauTasted: ChooseSoupIngredient(entry); break;
            }
            return true;
        }
        return false;
    }

    /// <summary>Event.cs.1719: one thing for the pot, "dropItemInWater" and Event.cs.1857.</summary>
    private void ChooseSoupIngredient(DailyEventDefinition entry)
    {
        if (Online != null)
            FestivalItemMenu.Open(Online, "Bạn muốn bỏ gì vào nồi súp?", FestivalMenu.IsForSoup, slot => RunActivity(entry, slot: slot));
    }

    /// <summary>Event.chooseSecretSantaGift's menu (Utility.highlightSantaObjects).</summary>
    private void ChooseSecretGift(DailyEventDefinition entry)
    {
        string recipient = Progress.secretRecipient;
        if (Online != null)
            FestivalItemMenu.Open(Online, $"Chọn một món quà cho {recipient}.", FestivalMenu.IsForSanta, slot => RunActivity(entry, recipient, slot));
    }

    // ── The villagers ─────────────────────────────────────────────────────────────────────────

    private void SetLine(DailyEventDefinition entry, string name, string line) =>
        NpcTalk.SetFestivalLine(entry.id + Date.Day, name, line, Online);

    /// <summary>
    /// The question Lewis (Event.festivalHost) asks once his own line is said, and what a "Yes" starts; null when there is
    /// none (Spirit's Eve, Winter Star) or the main event has begun.
    /// </summary>
    private (string Question, Action Yes)? HostQuestion(DailyEventDefinition entry)
    {
        bool done = Completed(entry.Key(Date)) > 0;
        return entry.activity switch
        {
            "egg" when !done && eggHunt == null && !eggHuntQueued => ("Bạn đã sẵn sàng để bắt đầu cuộc săn trứng chưa?", StartEggHunt), // 1521
            "dance" when flowerDance == null => ("Bạn đã sẵn sàng để điệu nhảy bắt đầu chưa?", () => StartFlowerDance(entry)), // 1524
            "soup" when !luauTasted => ("Bạn đã sẵn sàng để Thống đốc nếm súp chưa?", () => TasteSoup(entry)), // 1527
            "jellies" when !done => ("Bạn đã sẵn sàng để thả thuyền nến chưa?", () => RunActivity(entry)), // 1531
            "grange" when !done && judging == null => ("Bạn đã bày gian hàng xong và muốn tôi bắt đầu chấm điểm chưa?", () => StartGrangeJudging(entry)), // 1535
            "ice" when !done && !IceFishingContest.IsRunning => ("Bạn đã sẵn sàng cho cuộc thi câu cá xuyên băng chưa?", () => StartIceFishing(entry)), // 1548
            _ => null
        };
    }

    private void TalkAtFestival(DailyEventDefinition entry, string name)
    {
        farmer.SetMovement(Vector2.zero);
        string festivalName = entry.id + Date.Day, line = FestivalDialogue.For(entry.id, name, Date.Year);
        bool speaks = NpcTalk.HasFestivalLine(festivalName, name, line, Online);
        if (entry.activity == "grange" && name == "Lewis" && Progress.grangePrizeWaits && judging == null)
        {
            TakeGrangePrize(entry);
            return;
        }
        // The last (or only) page of his own words gives way to the question.
        if (name == "Lewis" && HostQuestion(entry) is { } host && (!speaks || IsOnePage(line)))
        {
            SetLine(entry, name, null);
            NpcConversation.ShowPages("Lewis", new List<NpcDialoguePage>
            {
                new(host.Question, 0, false, new List<(string Label, Action Choose)> { ("Có", host.Yes), ("Chưa", () => { }) })
            });
            return;
        }
        // Event.checkAction at spring24: someone to dance with says their line first, and can be asked from then on.
        if (entry.activity == "dance" && DanceLines.ContainsKey(name) && dancePartner == null && flowerDance == null && !speaks)
        {
            NpcConversation.ShowChoices($"Mời {name} làm bạn nhảy?", new (string, Action)[] // Event.cs.1738
            {
                ("Có", () => AskToDance(entry, name)), ("Không", () => { })
            });
            return;
        }
        if (entry.activity == "exchange" && name == Progress.secretRecipient && Completed(entry.Key(Date)) == 0)
        {
            NpcConversation.ShowChoices($"Bạn có muốn tặng quà cho {name} không?", new (string, Action)[] // Event.cs.1740
            {
                ("Có", () => ChooseSecretGift(entry)), ("Không", () => { })
            });
            return;
        }
        NpcTalk.TalkAtFestival(festivalName, name, line, Online);
    }

    private static bool IsOnePage(string line) =>
        line == null || !line.Contains("#$b#", StringComparison.Ordinal) && !line.Contains("#$e#", StringComparison.Ordinal);

    // ── The way out ───────────────────────────────────────────────────────────────────────────

    // Half the farmer's body: as near to the map's end as its walls let them come.
    private const float EdgeReach = 0.62f;
    private GameLocation edgeMap;
    private Bounds edges;
    private bool askedAtEdge;

    /// <summary>Event.checkForCollision: walking off a festival's map asks "Leave the ...?" (Event.cs.1758).</summary>
    internal void CheckFestivalEdge()
    {
        GameLocation map = Location;
        if (!AtFestival || map == null || map.LocationName != festival.map || pending || IsBusy || eggHunt != null || flowerDance != null ||
            IceFishingContest.IsRunning || FairMapGame.IsRunning || GameUi.IsModalOpen) return;
        if (edgeMap != map)
        {
            var back = map.transform.Find("Back")?.GetComponent<UnityEngine.Tilemaps.Tilemap>();
            if (back == null) return;
            edgeMap = map;
            back.CompressBounds();
            Bounds local = back.localBounds;
            edges = new Bounds(back.transform.TransformPoint(local.center), local.size);
        }
        Vector2 at = farmer.StandingPosition, going = farmer.Movement;
        bool leaving = going.x < -0.1f && at.x < edges.min.x + EdgeReach || going.x > 0.1f && at.x > edges.max.x - EdgeReach ||
            going.y < -0.1f && at.y < edges.min.y + EdgeReach || going.y > 0.1f && at.y > edges.max.y - EdgeReach;
        if (!leaving) { askedAtEdge = false; return; }
        if (askedAtEdge) return;
        askedAtEdge = true;
        farmer.SetMovement(Vector2.zero);
        AskToLeave(festival);
    }

    private void AskToLeave(DailyEventDefinition entry) =>
        MenuDialog.Confirm($"Bạn muốn rời khỏi {entry.title}?", () => EndFestival(entry));
}
