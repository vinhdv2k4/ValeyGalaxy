using System;
using System.Collections.Generic;
using System.Linq;
using DailyEvents;
using UnityEngine;

/// <summary>Connects calendar rules to the local farmer, map actions and account progress.</summary>
internal sealed partial class DailyEventPlayer
{
    private const string OpeningJournalEntry = "farm_intro";
    private readonly IDailyEventSession session;
    private readonly PlayerInventory inventory;
    private readonly CharacterMotor farmer;
    private readonly FishingController fishing;
    private readonly DailyEventCalendar calendar = DailyEventAssets.Calendar;
    private bool pending;
    private float nextAutoAttempt;
    private int observedDay;
    // Festival arrival (Game1.warpFarmer): the map last checked, and the day the farmer left a festival.
    private GameLocation arrivalChecked;
    private int festivalLeftOnDay;
    private DailyEventDefinition festival;
    private Vector2Int festivalReturn;
    private readonly HashSet<int> displaySlots = new();
    // Egg Festival: the running hunt, and a hunt waiting for Lewis's opening speech to close.
    private EggFestivalHunt eggHunt;
    private bool eggHuntQueued;
    // Event.eggHuntWinner's rivals, who run around looking for eggs during the hunt.
    private static readonly string[] EggHunters = { "Maru", "Abigail", "Jas", "Sam", "Vincent", "Leo" };
    // A festival whose main event is over: the farmer goes home once the last line is read.
    private DailyEventDefinition festivalEnding;
    // Flower Dance: who agreed to dance with the farmer today, and whether the dance is playing.
    private string dancePartner;
    private FlowerDanceShow flowerDance;
    private readonly Queue<int> shellNotes = new();
    private readonly List<GameObject> markers = new();
    private GameLocation markerMap;
    private int markerVersion = -1, markerTime = -1, markerDay = -1;
    private DailyEventDefinition nextMail;
    private OnlineGameSnapshot mailboxSnapshot;
    private int mailboxDay, mailboxVersion = -1;
    private bool HasRentBill => session.Snapshot?.rentDebt > 0 && farmer.GetComponent<OnlineGameState>() != null;
    private bool HasToolMail => farmer.GetComponent<OnlineGameState>()?.HasToolUpgradeMail == true;
    private bool HasMarlonMail => farmer.GetComponent<OnlineGameState>()?.HasMarlonRecoveryMail == true;
    /// <summary>Game1.isFestival(): standing in today's festival (the Night Market is a place, not a festival).</summary>
    internal bool AtFestival => festival != null && festival.activity != "market";
    /// <summary>
    /// Game1.performTenMinuteClockUpdate: the message when today's festival opens (Game1.cs.2640, with the place
    /// from 2634, 2635, 2637 or 2639). The Night Market is no festival: it has none.
    /// </summary>
    internal static string FestivalOpening(FarmDate date, int time)
    {
        var today = DailyEventAssets.Calendar.Events.FirstOrDefault(entry => entry.kind == "festival" &&
            entry.activity != "market" && entry.IsDue(date) && entry.start == time);
        return today == null ? null : today.title + " đã bắt đầu " + today.location switch
        {
            "Forest" => "trong rừng.",
            "Beach" => "ở bãi biển.",
            _ => "ở quảng trường thị trấn."
        };
    }

    internal bool IsBusy => pending ||WinterStarScene.IsPlaying || FestivalSceneRunner.IsPlaying || IceFishingContest.IsRunning ||
        FairFishingGame.IsRunning;
    // The Winter Star gift was taken: the secret gift-giver's scene starts once the thanks are read.
    private DailyEventDefinition secretSantaScene;

    private OnlineDailyEventStatus Progress => session.Snapshot?.dailyEvents;
    private FarmDayClock Clock => FarmDayClock.Instance;
    private GameLocation Location => LocationManager.Instance?.CurrentLocation;
    private FarmDate Date => Clock.Date;
    private bool Ready => Clock != null && Progress != null && session.Snapshot.gameDay == Clock.Day;
    private int Completed(string key) => Progress?.CompletedOn(key) ?? 0;
    private bool IsAvailable(DailyEventDefinition entry) => calendar.IsAvailable(entry, Date, Completed);

    internal DailyEventPlayer(OnlineGameState online, PlayerInventory inventory, CharacterMotor farmer,
        FishingController fishing) : this(new OnlineDailyEventSession(online), inventory, farmer, fishing)
    {
    }

    internal DailyEventPlayer(IDailyEventSession session, PlayerInventory inventory, CharacterMotor farmer,
        FishingController fishing)
    {
        this.session = session;
        Active = this;
        this.inventory = inventory;
        this.farmer = farmer;
        this.fishing = fishing;
        LocationManager.RedirectArrival = target => Active?.RedirectToFestival(target);
        if (!arrivalHooked)
        {
            arrivalHooked = true;
            LocationManager.ArrivedBehindFade += map => Active?.PrepareFestivalMap(map);
        }
    }

    private static bool arrivalHooked;

    /// <summary>The local farmer's event player (admin tools use it to re-enter festivals).</summary>
    internal static DailyEventPlayer Active { get; private set; }

    /// <summary>Looks at the current map again as if just arrived (admin festival jump).</summary>
    internal void RecheckArrival()
    {
        arrivalChecked = null;
        festivalLeftOnDay = 0;
    }

    internal bool Tick(bool autoStartStory = true)
    {
        RefreshMailbox();
        // Mid-warp the farmer is still on the old map, which must not read as leaving the festival.
        if (!Ready || pending || Location == null || LocationManager.Instance?.IsWarping == true) return false;
        if (festival != null && (!festival.IsDue(Date) || Location.LocationName != festival.map &&
            Location.LocationName is not ("Submarine" or "MermaidHouse" or FairFishingGame.MapName)))
        {
            // Walking out of the festival ends it for the day, so arriving back must not pull the farmer in again.
            // The Night Market is a place, not a festival: the farmer can walk out and come back.
            if (festival.IsDue(Date) && festival.activity != "market") festivalLeftOnDay = Clock.Day;
            festival = null;
            displaySlots.Clear();
            ClearHunt();
            dancePartner = null;
            luauTasted = false;
            shellNotes.Clear();
        }
        if (festival != null && Location.LocationName == festival.map)
        {
            FestivalCast.Populate(Location, festival, calendar.Villagers, Progress, farmer.StandingPosition, Date.Year);
            if (festival.activity == "grange") FairTokenHud.Show(Location);
            if (festival.activity == "market") AttachMarketView(festival);
        }
        if (Location.LocationName == "Submarine") SubmarineView.Attach(Location);
        if (Location != arrivalChecked && LocationManager.Instance?.IsWarping != true)
        {
            arrivalChecked = Location;
            if (TryEnterFestivalOnArrival()) return true;
        }
        RefreshMarkers();
        RefreshBushes();
        if (eggHuntQueued && !NpcConversation.IsOpen && festival != null && Location.LocationName == festival.map)
        {
            eggHuntQueued = false;
            var map = Location;
            var hunting = festival;
            // festivalTimer 52000 starts on the server too, with the farmers at the festival counted.
            Submit(hunting, "egg_start", () =>
            {
                GameAudio.Play("whistle");
                GameAudio.PlayMusic("tickTock");
                eggHunt = EggFestivalHunt.Begin(map, PickEgg, OnEggHuntFinished);
                FestivalCast.SetWandering(map, EggHunters, true);
            });
            return true;
        }
        if (iceResult is { } ice && !pending && !NpcConversation.IsOpen)
        {
            iceResult = null;
            SubmitIceFishing(ice.Entry, ice.Fish);
            return true;
        }
        if (eggHuntResult is { } result && !pending)
        {
            eggHuntResult = null;
            SubmitEggHunt(result.Entry, result.Score);
            return true;
        }
        if (secretSantaScene != null && !NpcConversation.IsOpen && !pending)
        {
            var exchange = secretSantaScene;
            secretSantaScene = null;
            ItemData gift = string.IsNullOrEmpty(Progress.secretGift) ? null : session.ResolveItem(Progress.secretGift);
            string label = gift == null ? "một món quà" :
                (Progress.secretGiftAmount > 1 ? Progress.secretGiftAmount + " " : "") + gift.displayName;
            WinterStarScene.Begin(Location, farmer, Progress.secretGiver, gift?.GetIcon(), label,
                () => EndFestival(exchange));
            return true;
        }
        if (festivalEnding != null && !NpcConversation.IsOpen && !pending && !FestivalSceneRunner.IsPlaying)
        {
            var ended = festivalEnding;
            festivalEnding = null;
            EndFestival(ended);
            return true;
        }
        if (observedDay != Clock.Day)
        {
            observedDay = Clock.Day;
            if (Clock.Day == calendar.Find("earthquake").day)
            {
                if (autoStartStory)
                {
                    ShowEarthquake(calendar.Find("earthquake"));
                    return true;
                }
            }
        }

        if (!autoStartStory || Time.unscaledTime < nextAutoAttempt) return false;
        foreach (DailyEventDefinition entry in calendar.Events)
        {
            if (entry.kind != "story" || entry.cutscene || entry.HasTile || !CanMeet(entry)) continue;
            // farm_intro journal entry, which StartupFarmArrival already
            // plays with Robin and Lewis on the map. Auto-meeting it here only opened a Lewis
            // dialogue box with no Lewis in the world when stepping outside on day 1.
            if (entry.id == OpeningJournalEntry) continue;
            nextAutoAttempt = Time.unscaledTime + 15f;
            Meet(entry);
            return true;
        }
        return false;
    }

    internal bool TryInteract(Vector2? pointer, bool interaction = true)
    {
        if (pending || Location == null) return false;
        Vector3 standing = farmer.StandingPosition;
        Vector2 facing = farmer.Facing;
        if (interaction && Location.Mailbox?.CanInteract(pointer, standing, facing) == true)
        {
            farmer.SetMovement(Vector2.zero);
            if (!Ready) NpcConversation.ShowNotice("Đang tải hộp thư.");
            else
            {
                RefreshMailbox();
                var letters = new List<(string, Action)>();
                if (HasRentBill) letters.Add(("Hóa đơn thuê trại", OpenRentBill));
                if (HasToolMail) letters.Add(("Thư của Clint", OpenToolUpgradeLetter));
                if (HasMarlonMail) letters.Add(("Thư của Marlon", OpenMarlonRecoveryLetter));
                if (FarmPestView.HasRarecrowLetter(session.Snapshot))
                    letters.Add((FarmPestView.RarecrowLetterTitle,
                        () => FarmPestView.OpenRarecrowLetter(farmer.GetComponent<OnlineGameState>(), RefreshMailbox)));
                foreach (var letter in PassOutLetters.Waiting(session.Snapshot))
                    letters.Add((PassOutLetters.Title(letter),
                        () => PassOutLetters.Open(farmer.GetComponent<OnlineGameState>(), letter, RefreshMailbox)));
                foreach (string sender in RecipeLetters.Waiting(session.Snapshot))
                    letters.Add((RecipeLetters.Title(sender),
                        () => RecipeLetters.Open(farmer.GetComponent<OnlineGameState>(), sender, RefreshMailbox)));
                foreach (string letter in QuestLetters.Waiting(session.Snapshot))
                    letters.Add((QuestLetters.Title(letter),
                        () => QuestLetters.Open(farmer.GetComponent<OnlineGameState>(), letter, RefreshMailbox)));
                if (nextMail != null)
                {
                    var unread = nextMail;
                    letters.Add((unread.title, () => OpenUnreadLetter(unread)));
                }
                if (letters.Count == 0) NpcConversation.ShowNotice("Bạn không có thư nào.");
                else if (letters.Count == 1) letters[0].Item2();
                else
                {
                    letters.Add(("Đóng", () => { }));
                    NpcConversation.ShowChoices("Hộp thư", letters.ToArray());
                }
            }
            return true;
        }
        if (!Ready) return false;

        if (!interaction) return false;

        if (festival?.activity == "market" && Location.LocationName == "Submarine" &&
            TrySubmarinePanel(festival, pointer, standing, facing)) return true;
        if (festival != null && Location.LocationName == festival.map)
        {
            if (eggHunt != null && eggHunt.TryCollect(pointer, standing, facing)) return true;
            if (festival.activity == "market" && TryMarketTile(festival, pointer, standing, facing)) return true;
            if (festival.activity == "grange" && TryFairBooth(festival, pointer, standing, facing)) return true;
            if (festival.activity == "maze" && Completed(festival.Key(Date)) == 0 &&
                NpcShop.HitActionTile(pointer, standing, facing, festival.spotX, festival.spotY))
            {
                RunActivity(festival, x: festival.spotX, y: festival.spotY);
                return true;
            }
            if (FestivalCast.TryFind(Location, pointer, standing, facing, out string name))
            {
                TalkAtFestival(festival, name);
                return true;
            }
        }
        if (TryForage(pointer, standing, facing)) return true;

        // NPC.tryToReceiveActiveObject: the special orders come first.
        NpcActor npc = NpcConversation.FindClosest(pointer, standing, facing);
        if (npc != null && QuestTurnIns.TryDeliverForOrder(farmer.GetComponent<OnlineGameState>(), npc.DisplayName, inventory.SelectedIndex)) return true;
        if (npc != null && QuestTurnIns.TryReturnNecklace(farmer.GetComponent<OnlineGameState>(), npc.DisplayName)) return true;
        npc = null;
        if (Location.LocationName == "Saloon" && inventory.SelectedItem?.itemData?.itemId == "object_304" &&
            Completed("summer_14_1") > 0 && Completed("summer_14_1/delivered") == 0)
        {
            npc = NpcConversation.FindClosest(pointer, standing, facing);
            if (npc?.DisplayName == "Gus")
            {
                var request = calendar.Find("summer_14_1");
                Submit(request, "brew", () => ShowText("Gus", "Đây là Pale Ale cho Pam."), slot: inventory.SelectedIndex);
                return true;
            }
        }
        foreach (DailyEventDefinition entry in calendar.Events)
        {
            string key = entry.Key(Date);
            // The first Junimo note is read by opening it (JunimoNoteMenu).
            if (entry.kind == "story" && !entry.cutscene && entry.HasTile && entry.id != "junimo_scroll" && CanMeet(entry) &&
                NpcShop.HitActionTile(pointer, standing, facing, entry.x, entry.y))
            {
                Meet(entry);
                return true;
            }
            if (entry.kind != "mail" || entry.item.Length == 0 || Completed(key) == 0 || IsDropped(entry) ||
                Completed(key + "/delivered") > 0) continue;

            if (entry.HasLostItem && Completed(key + "/found") == 0)
            {
                if (entry.location != Location.LocationName ||
                    !NpcShop.HitActionTile(pointer, standing, facing, entry.x, entry.y)) continue;
                Submit(entry, "find", () => NpcConversation.ShowNotice("Đã tìm thấy vật phẩm. " + entry.objective),
                    x: entry.x, y: entry.y);
                return true;
            }
            // ItemDeliveryQuest compares the item's index only: any quality is taken.
            if (ItemQuality.BaseId(inventory.SelectedItem?.itemData?.itemId) != entry.item) continue;
            npc ??= NpcConversation.FindClosest(pointer, standing, facing);
            if (npc?.DisplayName != entry.target) continue;
            Submit(entry, "deliver", () => QuestTurnIns.ShowCompletion(entry.target, entry.success, entry.gold > 0),
                npc.DisplayName, inventory.SelectedIndex);
            return true;
        }
        // Help Wanted quests: the target waiting for the item in hand, or for the farmer's report.
        npc ??= NpcConversation.FindClosest(pointer, standing, facing);
        if (npc != null && QuestTurnIns.TryTurnIn(farmer.GetComponent<OnlineGameState>(), npc.DisplayName,
                inventory.SelectedIndex, inventory.SelectedItem?.itemData?.itemId))
            return true;
        return false;
    }

    /// <summary>The letter's quest was cancelled in the journal.</summary>
    private bool IsDropped(DailyEventDefinition entry) => Array.IndexOf(session.Snapshot.quests?.dropped ?? Array.Empty<string>(), entry.id) >= 0;

    private bool CanMeet(DailyEventDefinition entry) =>
        Location.LocationName == entry.location && entry.WithinHours(Clock.TimeOfDay) &&
        (!entry.clearWeather || !Clock.IsRainingToday) && IsAvailable(entry);

    private void Meet(DailyEventDefinition entry)
    {
        Submit(entry, "meet", () => ShowText(entry.actor, entry.body), x: entry.x, y: entry.y);
    }

    private void RefreshMarkers()
    {
        if (markerMap == Location && markerVersion == session.Snapshot.version &&
            markerTime == Clock.TimeOfDay && markerDay == Clock.Day) return;
        foreach (var marker in markers) UnityEngine.Object.Destroy(marker);
        markers.Clear();
        markerMap = Location;
        markerVersion = session.Snapshot.version;
        markerTime = Clock.TimeOfDay;
        markerDay = Clock.Day;

        foreach (var entry in calendar.Events)
        {
            if (!entry.HasTile || entry.location != markerMap.LocationName) continue;
            string key = entry.Key(Date);
            if (entry.HasLostItem && Completed(key) > 0 && Completed(key + "/found") == 0 && !IsDropped(entry))
                PlaceMarker(entry.title, entry.x, entry.y, session.ResolveItem(entry.item)?.GetIcon());
        }
        if (festival?.activity == "maze" && markerMap.LocationName == festival.map &&
            Completed(festival.Key(Date)) == 0)
            PlaceMarker("Rương cuối mê cung", festival.spotX, festival.spotY,
                session.ResolveItem("object_130")?.GetIcon());
    }

    private void PlaceMarker(string name, int x, int y, Sprite sprite)
    {
        if (sprite == null) return;
        var marker = new GameObject(name);
        marker.transform.SetParent(markerMap.transform, false);
        Vector3 tileCenter = markerMap.TileCenter(x, y);
        marker.transform.position = tileCenter;
        var renderer = marker.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = WorldSortOrder.GetOrder(tileCenter.y, 0f, 10);
        markers.Add(marker);
    }

    private static readonly string[] BerrySeasons = { "salmonberry_season", "blackberry_season" };

    /// <summary>The berry season running today (spring 15-18, fall 8-11), or null.</summary>
    private DailyEventDefinition BerrySeason()
    {
        foreach (string id in BerrySeasons)
        {
            var entry = calendar.Find(id);
            if (entry != null && entry.IsDue(Date)) return entry;
        }
        return null;
    }

    private static bool IsBerryLocation(string location) =>
        location is "Farm" or "Forest" or "Backwoods" or "Mountain" or "BusStop" or "Railroad" or "Woods";

    private int bushDay = -1, bushVersion = -1;
    private GameLocation bushMap;
    private float nextBushRefresh;

    /// <summary>
    /// During a berry season each medium bush has a 50% chance a day to fill with
    /// berries, and keeps them until shaken. Out of season bushes just follow the season.
    /// </summary>
    private void RefreshBushes()
    {
        if (Location == null || Clock == null) return;
        int version = session.Snapshot?.version ?? -1;
        if (bushMap == Location && bushDay == Clock.Day && bushVersion == version && Time.unscaledTime < nextBushRefresh)
            return;
        bushMap = Location;
        bushDay = Clock.Day;
        bushVersion = version;
        nextBushRefresh = Time.unscaledTime + 2f;
        var season = IsBerryLocation(Location.LocationName) ? BerrySeason() : null;
        foreach (var bush in Location.GetComponentsInChildren<FarmBush>(true))
        {
            if (!bush.CanBearBerries) continue;
            bool berries = false;
            if (season != null)
            {
                Vector2Int tile = NpcPathfinder.WorldToTile(bush.transform.position);
                string key = $"{season.Key(Date)}/{Date.Day}/{Location.LocationName}/{tile.x}/{tile.y}";
                berries = Completed(key) == 0 && Bloomed(Location.LocationName, tile, season.day);
            }
            bush.Show(Date.SeasonIndex, berries);
        }
    }

    /// <summary>True once any day of the season so far rolled the 50% bloom.</summary>
    private bool Bloomed(string location, Vector2Int tile, int seasonStartDayOfYear)
    {
        int year = (Date.Day - 1) / 112;
        int first = year * 112 + seasonStartDayOfYear;
        for (int day = first; day <= Date.Day; day++)
        {
            uint hash = 2166136261u;
            foreach (char c in location) hash = (hash ^ c) * 16777619u;
            hash = (hash ^ (uint)tile.x) * 16777619u;
            hash = (hash ^ (uint)tile.y) * 16777619u;
            hash = (hash ^ (uint)day) * 16777619u;
            if ((hash >> 8) % 2 == 0) return true;
        }
        return false;
    }

    private bool TryForage(Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        var entry = BerrySeason();
        if (entry == null || !IsBerryLocation(Location.LocationName)) return false;
        foreach (var hit in Physics2D.OverlapCircleAll(standing, 1.7f))
        {
            if (!hit.TryGetComponent(out FarmBush bush) || !bush.HasBerries) continue;
            Vector2Int tile = NpcPathfinder.WorldToTile(bush.transform.position);
            if (!NpcShop.HitActionTile(pointer, standing, facing, tile.x, tile.y)) continue;
            string key = $"{entry.Key(Date)}/{Date.Day}/{Location.LocationName}/{tile.x}/{tile.y}";
            if (Completed(key) > 0) return true;
            // The bush sways at once; the berries pop out as debris once
            // the server has handed them over, and fly to the farmer.
            bush.Shake(standing.x > bush.transform.position.x);
            Submit(entry, "forage", () =>
            {
                bush.Show(Date.SeasonIndex, false);
                DropBerries(bush, entry.id == "blackberry_season" ? "object_410" : "object_296");
            }, x: tile.x, y: tile.y);
            return true;
        }
        return false;
    }

    /// <summary>1 + Foraging level / 4 berries, popping out around the bush.</summary>
    private void DropBerries(FarmBush bush, string berryId)
    {
        var online = farmer.GetComponent<OnlineGameState>();
        var snapshot = online?.Snapshot;
        if (online == null || snapshot == null) return;
        int foraging = snapshot.skillLevels != null && snapshot.skillLevels.Length > 2 ? snapshot.skillLevels[2] : 0;
        string id = snapshot.HasProfession(16) ? berryId + "@4" : berryId;
        ItemData item = online.ResolveItem(id) ?? online.ResolveItem(berryId);
        if (item == null) return;
        Vector3 center = bush.transform.position + new Vector3(0.5f, 0.6f, 0f);
        for (int i = 0, count = 1 + foraging / 4; i < count; i++)
            WorldItemDrop.Spawn(item, 1, center, UnityEngine.Random.insideUnitCircle.normalized + Vector2.up * 0.5f,
                alreadyGranted: true);
    }

    private void RefreshMailbox()
    {
        var mailbox = Location?.Mailbox;
        if (mailbox == null) return;
        if (!Ready)
        {
            mailbox.SetUnread(false);
            return;
        }
        var snapshot = session.Snapshot;
        if (mailboxSnapshot != snapshot || mailboxVersion != snapshot.version || mailboxDay != Clock.Day)
        {
            mailboxSnapshot = snapshot;
            mailboxVersion = snapshot.version;
            mailboxDay = Clock.Day;
            nextMail = calendar.FirstUnreadMail(Date, Completed);
        }
        mailbox.SetUnread(nextMail != null || HasRentBill || HasToolMail || HasMarlonMail ||
            FarmPestView.HasRarecrowLetter(session.Snapshot) || RecipeLetters.Waiting(session.Snapshot).Length > 0 ||
            PassOutLetters.Waiting(session.Snapshot).Length > 0 || QuestLetters.Waiting(session.Snapshot).Length > 0);
    }

    /// <summary>Mail "MarlonRecovery": the item bought back at the guild comes attached.</summary>
    private void OpenMarlonRecoveryLetter()
    {
        var online = farmer.GetComponent<OnlineGameState>();
        var recovered = online?.Snapshot?.recoveredItem;
        if (recovered == null || string.IsNullOrEmpty(recovered.itemId)) return;
        string item = online.ResolveItem(recovered.itemId)?.displayName ?? recovered.itemId;
        string body = $"Chào cháu,^^Ta đã tìm thấy {item} mà cháu đánh rơi dưới hầm mỏ. Nó ở trong thư này." +
            "^Lần sau cẩn thận hơn nhé.^^   -Marlon";
        pending = true;
        online.ReadMarlonRecoveryMail(error =>
        {
            pending = false;
            RefreshMailbox();
            if (error != null) NpcConversation.ShowNotice(error);
            else NpcConversation.ShowLetter(body, false, null);
        });
    }

    /// <summary>Farmer.dayupdate's "ToolReady" message, sent as a letter from Clint.</summary>
    private void OpenToolUpgradeLetter()
    {
        var online = farmer.GetComponent<OnlineGameState>();
        var order = online?.Snapshot?.ActiveToolUpgrade;
        if (order == null) return;
        string tool = order.itemId.EndsWith("TrashCan", StringComparison.Ordinal) ? "Thùng rác"
            : online.ResolveItem(order.itemId)?.displayName ?? "công cụ";
        string body = $"Chào {StartupSession.Farmer?.name ?? "bạn"},^^{tool} của bạn đã được nâng cấp xong." +
            "^Ghé tiệm rèn lấy về nhé. Nhớ chừa một ô trống trong túi.^^   -Clint, thợ rèn";
        pending = true;
        online.ReadToolUpgradeMail(error =>
        {
            pending = false;
            RefreshMailbox();
            if (error != null) NpcConversation.ShowNotice(error);
            else NpcConversation.ShowLetter(body, false, null);
        });
    }

    private void OpenRentBill()
    {
        var online = farmer.GetComponent<OnlineGameState>();
        var snapshot = online?.Snapshot;
        if (snapshot == null || snapshot.rentDebt <= 0) return;
        long amount = Math.Min(snapshot.money, snapshot.rentDebt);
        string body = $"HÓA ĐƠN THUÊ TRẠI^^Số tiền cần thanh toán  {snapshot.rentDebt:N0}g" +
            $"^Vàng hiện có  {snapshot.money:N0}g^^Số nợ sẽ được tự động trừ vào sáng mai. Trả ngay " +
            "để tiếp tục cuốc ô mới, gieo hạt hoặc thuê thêm đất trên TV. Bạn vẫn có thể tưới và thu " +
            "hoạch cây đã trồng.";
        if (amount <= 0) body += "^^Bạn có thể mở lại thư này khi đã có vàng.";
        NpcConversation.ShowLetter(body, false, amount > 0 ? Pay : null,
            $"Trả {amount:N0}g", acceptOnClose: false);

        void Pay()
        {
            NpcConversation.Close();
            pending = true;
            online.PayBaseFarmRentDebt(error =>
            {
                pending = false;
                RefreshMailbox();
                if (error != null) NpcConversation.ShowNotice(error);
                else
                {
                    GameAudio.Play("purchase");
                    long remaining = online.Snapshot.rentDebt;
                    NpcConversation.ShowNotice(remaining > 0 ? $"Đã thanh toán. Hóa đơn còn {remaining:N0}g."
                        : "Đã thanh toán tiền thuê trại. Bạn có thể tiếp tục cuốc đất và gieo hạt.");
                }
            });
        }
    }

    internal void OpenJournal()
    {
        if (!Ready)
        {
            NpcConversation.ShowNotice("Đang tải lịch sự kiện.");
            return;
        }
        var options = new List<(string, Action)>();
        foreach (var entry in calendar.Events)
        {
            string key = entry.Key(Date);
            bool read = Completed(key) > 0;
            if (entry.kind == "mail" && read)
            {
                string label = entry.title;
                if (entry.item.Length > 0)
                    label += Completed(key + "/delivered") > 0 ? " ✓" : " · Đang làm";
                options.Add((label, () => OpenJournalLetter(entry)));
            }
            else if (entry.IsDue(Date) && entry.kind != "mail")
            {
                options.Add((entry.title, () => OpenEvent(entry)));
            }
            else if (entry.kind == "story" && entry.HasTile && IsAvailable(entry))
            {
                options.Add((entry.title, () => ShowText("", $"{entry.location} ({entry.x}, {entry.y})")));
            }
        }
        if (festival != null)
            options.Insert(0, ("Hoạt động · " + festival.title, () => OpenFestival(festival)));
        if (Completed("winter_shadow") > 0 && Completed("magnifying_glass") == 0)
            options.Add(("Nhiệm vụ 31 · Bí ẩn mùa đông", () => ShowText("", calendar.Find("winter_shadow").body)));
        if (options.Count == 0)
        {
            NpcConversation.ShowNotice("Hôm nay không có mục nào trong lịch.");
            return;
        }
        options.Add(("Đóng", () => { }));
        NpcConversation.ShowChoices($"{Date.Season} {Date.DayOfSeason} · Năm {Date.Year}", options);
    }

    private void OpenUnreadLetter(DailyEventDefinition entry)
    {
        bool wizardPaper = entry.id == "winter_12_1" || entry.id.Contains("wizard", StringComparison.OrdinalIgnoreCase);
        void ShowLetter(Action acceptQuest = null)
        {
            string body = entry.body.Replace("%secretsanta", Progress.secretRecipient)
                .Replace("@", StartupSession.Farmer?.name ?? "farmer");
            NpcConversation.ShowLetter(body, wizardPaper, acceptQuest);
        }

        if (Completed(entry.Key(Date)) > 0)
            ShowLetter();
        else if (entry.quest.Length > 0)
        {
            ShowLetter(() => Submit(entry, "read", () =>
            {
                RefreshMailbox();
                GameAudio.Play("newArtifact");
            }));
        }
        else Submit(entry, "read", () =>
        {
            RefreshMailbox();
            ShowLetter();
        });
    }

    private void OpenJournalLetter(DailyEventDefinition entry)
    {
        string key = entry.Key(Date);
        string body = entry.body.Replace("%secretsanta", Progress.secretRecipient);
        if (entry.objective.Length > 0 && Completed(key + "/delivered") == 0)
            body += "^^" + entry.objective;
        if (entry.HasLostItem && Completed(key + "/found") == 0)
            body += $"^{entry.location} ({entry.x}, {entry.y})";
        ShowText(entry.actor, body);
    }

    private void OpenEvent(DailyEventDefinition entry)
    {
        if (entry.kind != "festival")
        {
            ShowText(entry.actor, entry.body);
            return;
        }
        if (festival == entry)
        {
            OpenFestival(entry);
            return;
        }
        if (!Enterable(entry) || Location?.LocationName != entry.location)
        {
            ShowText("", $"{entry.body}^{entry.location} · {entry.start / 100:00}:{entry.start % 100:00} – " +
                $"{entry.end / 100:00}:{entry.end % 100:00}");
            return;
        }
        Submit(entry, "visit", () =>
        {
            festivalReturn = NpcPathfinder.WorldToTile(farmer.StandingPosition);
            festival = entry;
            LocationManager.Instance.WarpFarmer(entry.map, entry.x, entry.y, FacingOf(entry));
        });
    }

    /// <summary>
    /// Game1.warpFarmer on a festival day, decided while the warp's screen is black: heading for a
    /// festival's location during its hours lands straight on the festival map, with no stop in between.
    /// </summary>
    private LocationManager.WarpRedirect RedirectToFestival(string target)
    {
        if (!Ready || pending) return null;
        if (RedirectToNightMarket(target) is { } market) return market;
        if (festival != null || festivalLeftOnDay == Clock.Day) return null;
        DailyEventDefinition entry = calendar.Events.FirstOrDefault(candidate => candidate.kind == "festival" &&
            candidate.IsDue(Date) && candidate.location == target && candidate.map != target &&
            candidate.WithinHours(Clock.TimeOfDay));
        if (entry == null) return null;
        var redirect = new LocationManager.WarpRedirect
        {
            Target = entry.map, X = entry.x, Y = entry.y, Facing = FacingOf(entry)
        };
        Submit(entry, "visit", () =>
        {
            festival = entry;
            redirect.Accepted = true;
        }, location: entry.location, finished: () => redirect.Done = true);
        return redirect;
    }

    /// <summary>The festival's cast takes its places before the screen fades in on the festival map.</summary>
    private void PrepareFestivalMap(GameLocation map)
    {
        if (festival == null || map == null || map.LocationName != festival.map || !Ready) return;
        FestivalCast.Populate(map, festival, calendar.Villagers, Progress, farmer.StandingPosition, Date.Year);
        if (festival.activity == "grange") FairTokenHud.Show(map);
    }

    /// <summary>
    /// Game1.warpFarmer on a festival day: arriving at the festival's map during its hours goes
    /// straight into the festival; arriving early tells the farmer when it starts. A farmer who
    /// already left today's festival is not pulled back in (the journal still opens it).
    /// </summary>
    private bool TryEnterFestivalOnArrival()
    {
        if (festival != null || festivalLeftOnDay == Clock.Day) return false;
        foreach (DailyEventDefinition entry in calendar.Events)
        {
            if (entry.kind != "festival" || !entry.IsDue(Date) || entry.location != Location.LocationName) continue;
            if (Enterable(entry))
            {
                OpenEvent(entry);
                return true;
            }
            if (Clock.TimeOfDay < entry.start)
                NpcConversation.ShowNotice($"{entry.title} bắt đầu lúc {entry.start / 100:00}:{entry.start % 100:00} " +
                    $"(đến {entry.end / 100:00}:{entry.end % 100:00}).");
            return false;
        }
        return false;
    }

    /// <summary>The way the farmer faces on arrival (Data/Festivals "farmer x y facing").</summary>
    private static Vector2 FacingOf(DailyEventDefinition entry) => entry.face switch
    {
        0 => Vector2.up, 1 => Vector2.right, 3 => Vector2.left, _ => Vector2.down
    };

    private void OpenFestival(DailyEventDefinition entry)
    {
        var options = new List<(string, Action)>();
        string key = entry.Key(Date);
        if (entry.activity == "market") key += "/night/" + Date.Day;
        // The Luau: the soup can take one ingredient, and Lewis (the host) asks whether the Governor
        // should taste it (Event.cs.1527) whether or not the farmer put anything in.
        if (entry.activity == "soup" && Location?.LocationName == entry.map && !luauTasted)
        {
            if (Completed(key) == 0) options.Add(("Bỏ nguyên liệu vào nồi súp", () => ChooseSoupIngredient(entry)));
            options.Add(("Mời Thống đốc nếm súp", () => AskGovernorTaste(entry)));
        }
        if (Location?.LocationName == entry.map && Completed(key) == 0 && entry.activity != "soup")
        {
            switch (entry.activity)
            {
                case "dance":
                    if (dancePartner == null)
                        foreach (string candidate in entry.people.Skip(2))
                            options.Add(("Mời " + candidate, () => AskToDance(entry, candidate)));
                    if (flowerDance == null) options.Add(("Bắt đầu điệu nhảy", () => AskFlowerDance(entry)));
                    break;
                case "exchange":
                    options.Add(("Tặng quà cho " + Progress.secretRecipient, () => ChooseSecretGift(entry)));
                    break;
                case "grange":
                    options.Add(("Bày gian hàng (tối đa 9 món)", () => OpenGrange(entry)));
                    AddFairBooths(entry, options);
                    break;
                case "maze":
                    options.Add(("Manh mối cuối mê cung", () => ShowText("Wizard", entry.body)));
                    break;
                case "market":
                    // The stalls are on the map (BeachNightMarket.checkAction); this lists the same ones.
                    AddMarketOptions(entry, options);
                    break;
                case "egg":
                    if (eggHunt == null && !eggHuntQueued && Completed(entry.Key(Date)) == 0)
                        options.Add(("Bắt đầu săn trứng", () => AskEggHunt(entry)));
                    break;
                case "ice":
                    if (!IceFishingContest.IsRunning) options.Add(("Bắt đầu thi câu cá xuyên băng", () => AskIceFishing(entry)));
                    break;
                case "jellies":
                    options.Add(("Thả thuyền nến", () => RunActivity(entry)));
                    break;
                default:
                    options.Add(("Tham gia · " + entry.title, () => RunActivity(entry)));
                    break;
            }
        }
        if (NpcShop.HasFestivalShop(entry.id) && Location?.LocationName == entry.map && entry.activity != "market")
            options.Add(("Cửa hàng lễ hội" + (NpcShop.FestivalKeeper(entry.id) is string keeper ? " · " + keeper : ""),
                () => NpcShop.OpenFestival(entry.id, inventory)));
        if (Location?.LocationName == "MermaidHouse" && Completed("night_market/pearl") == 0)
        {
            for (int note = 1; note <= 5; note++)
            {
                int shell = note;
                options.Add(($"Gõ vỏ sò {shell}", () => PlayShell(entry, shell)));
            }
        }
        if (Location?.LocationName is "Submarine" or "MermaidHouse")
            options.Add(("Về bến Chợ Đêm", () =>
                LocationManager.Instance.WarpFarmer(entry.map, entry.x, entry.y, FacingOf(entry))));
        else if (entry.activity == "market") { }
        else
            // Leaving a festival ends it for the day and sends the farmer home, as in the original.
            options.Add(("Rời lễ hội (về nhà)", () =>
                MenuDialog.Confirm($"Bạn muốn rời khỏi {entry.title}?", () => EndFestival(entry)))); // Event.cs.1758
        NpcConversation.ShowChoices(entry.title, options);
    }

    // ── Stardew Valley Fair booths (Event.checkAction at fall16) ─────────────────────────────

    private void AddFairBooths(DailyEventDefinition entry, List<(string, Action)> options)
    {
        options.Add(("Mua Star Token · 50g mỗi token", () => BuyStarTokens(entry)));
        options.Add(("Vòng quay may mắn", () => SpinWheel(entry)));
        options.Add(("Máy đo sức mạnh", () => FairStrengthGame.Play(farmer, hit =>
        {
            if (hit) Submit(entry, "strength", () => { }, x: 1);
        })));
        options.Add(("Trò câu cá · 50g", () => PlayFairFishing(entry)));
        options.Add(("Trò bắn ná · 50g", () => PlaySlingshot(entry)));
        options.Add(("Đổi Star Token (bù nhìn, Stardrop...)", () => NpcShop.OpenFestival(entry.id, inventory)));
    }

    /// <summary>Event.buyStarTokens: a number picker, 50g per token.</summary>
    private void BuyStarTokens(DailyEventDefinition entry) =>
        MenuDialog.AskNumber("Bạn muốn mua bao nhiêu Star Token?", // Event.cs.1774
            count => Submit(entry, "tokens_buy", () => GameAudio.Play("purchase"), x: count),
            0, 999, 0, 50, () => session.Snapshot.money);

    /// <summary>Event "wheelBet": pick green or orange, wager tokens, and win or lose the wager.</summary>
    private void SpinWheel(DailyEventDefinition entry)
    {
        int tokens = Progress.starTokens;
        if (tokens < 1)
        {
            NpcConversation.ShowNotice("Bạn cần có Star Token để đặt cược.");
            return;
        }
        NpcConversation.ShowChoices("Đặt cược vào màu nào?", new (string, Action)[]
        {
            ("Xanh lá", () => Wager("green")),
            ("Cam", () => Wager("orange")),
            ("Thôi", () => { })
        });

        void Wager(string colour) => MenuDialog.AskNumber("Bạn muốn cược bao nhiêu Star Token?", bet => // Event.cs.1776
            {
                Submit(entry, "wheel", () =>
                {
                    bool green = Progress.wheelLanded == 1;
                    bool won = (colour == "green") == green;
                    // WheelSpinGame: the arrow slows to a stop on the drawn colour, then the result.
                    FairWheelSpin.Play(green, () =>
                    {
                        GameAudio.Play(won ? "reward" : "fishEscape");
                        ShowText("", $"Kim dừng ở ô {(green ? "xanh lá" : "cam")}! " +
                            (won ? $"Bạn thắng {bet} Star Token." : $"Bạn mất {bet} Star Token."));
                    });
                }, npc: colour, x: bet);
            }, 1, tokens, 1);
    }

    /// <summary>The fortune teller: 100g for one reading a year (Event.cs.1691-1695, Event.readFortune).</summary>
    private void AskFortune(DailyEventDefinition entry)
    {
        if (Completed("fair/fortune/" + Date.Year) > 0)
        {
            ShowText("", "Ta đã xem vận mệnh cho con rồi... đi đi.");
            return;
        }
        if (session.Snapshot.money < 100)
        {
            ShowText("", "Con không đủ tiền trả công cho ta... Tiếc thật.");
            return;
        }
        NpcConversation.ShowChoices(FairFortune.Question, new (string, Action)[]
        {
            ("Xem vận mệnh (100g)", () => Submit(entry, "fortune", () =>
                ShowText("", FairFortune.Compose(UnityEngine.Object.FindFirstObjectByType<OnlineGameState>())))),
            ("Không", () => { })
        });
    }

    /// <summary>TargetGame for 50g: the slingshot gallery's final score is sent for its star tokens.</summary>
    private void PlaySlingshot(DailyEventDefinition entry)
    {
        if (session.Snapshot.money < 50)
        {
            NpcConversation.ShowNotice("Trò bắn ná có giá 50g.");
            return;
        }
        FairShootingGallery.Play(score => Submit(entry, "slingshot_game", () => { }, x: score));
    }

    /// <summary>
    /// Event.checkAction at fall16: the booths on Town-Fair's "Buildings" layer (Stardew 1.6 tiles).
    /// </summary>
    private bool TryFairBooth(DailyEventDefinition entry, Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        bool At(params (int X, int Y)[] tiles) =>
            tiles.Any(tile => NpcShop.HitActionTile(pointer, standing, facing, tile.X, tile.Y));
        if (At((34, 65), (35, 65))) // StarTokenShop: buy tokens
            NpcConversation.ShowChoices("Mua Star Token? 50g mỗi token.", new (string, Action)[]
            {
                ("Mua", () => BuyStarTokens(entry)), ("Thôi", () => { })
            });
        else if (At((33, 70))) SpinWheel(entry); // wheelBet
        else if (At((23, 62), (24, 62))) // slingshotGame
            NpcConversation.ShowChoices("Trò bắn ná: 50g mỗi lượt. Bắn trúng thật nhiều mục tiêu để nhận Star Token!",
                new (string, Action)[] { ("Chơi", () => PlaySlingshot(entry)), ("Thôi", () => { }) });
        else if (At((23, 70), (24, 70))) // fishingGame
            NpcConversation.ShowChoices("Trò câu cá: 50g mỗi lượt. Câu được cá để nhận Star Token!",
                new (string, Action)[] { ("Chơi", () => PlayFairFishing(entry)), ("Thôi", () => { }) });
        else if (At((30, 56))) // StrengthGame
            FairStrengthGame.Play(farmer, hit => { if (hit) Submit(entry, "strength", () => { }, x: 1); });
        else if (At((16, 52), (17, 52))) // starTokenShop
            NpcConversation.ShowChoices("Bạn muốn đổi Star Token lấy phần thưởng chứ?", new (string, Action)[]
            {
                ("Có", () => NpcShop.OpenFestival(entry.id, inventory)), ("Không", () => { })
            });
        else if (At((37, 59), (38, 59), (39, 59))) OpenGrange(entry); // the grange display
        else if (At((46, 87), (47, 87))) AskFortune(entry); // the fortune teller (505/506)
        else if (At((24, 33), (25, 33), (26, 33), (27, 33), (28, 33), (29, 33), (30, 33), (31, 33), (32, 33), (33, 33)))
            FairFreeFood.Eat(farmer.GetComponent<NetworkCharacterStats>()); // the free food table (175/176)
        else return false;
        farmer.SetMovement(Vector2.zero);
        return true;
    }

    /// <summary>
    /// FishingGame for 50g: three casts in the fair's tank; each fish scores 10 and the final
    /// (score + 5) / 10 * 6 star tokens are paid when the score reaches 10.
    /// </summary>
    private void PlayFairFishing(DailyEventDefinition entry)
    {
        if (session.Snapshot.money < 50)
        {
            NpcConversation.ShowNotice("Trò câu cá có giá 50g.");
            return;
        }
        FairFishingGame.Play(fishing, farmer, score =>
            Submit(entry, "fishing_game", () => ShowText("Willy", score >= 10
                ? $"Bạn được {score} điểm và nhận {(score + 5) / 10 * 6} Star Token!"
                : "Chưa đủ 10 điểm để nhận Star Token rồi. Lần sau nhé!"), x: score));
    }

    private void OpenGrange(DailyEventDefinition entry)
    {
        var options = new List<(string, Action)>();
#if UNITY_EDITOR
        if (session is QaDailyEventSession)
        {
            string[] samples = { "Củ cải", "Khoai tây", "Súp lơ", "Dưa lưới", "Bí ngô", "Ớt cay", "Nấm", "Cá", "Mật ong" };
            for (int i = 0; i < samples.Length; i++) AddSlot(i, samples[i]);
        }
        else
#endif
        for (int i = 0; i < inventory.UnlockedSlots; i++)
        {
            var slot = inventory.GetSlot(i);
            if (slot == null || slot.IsEmpty || slot.Data is ToolData || slot.Data.kind == PlayerItemKind.Seeds) continue;
            AddSlot(i, slot.Data.displayName);
        }
        if (displaySlots.Count > 0)
            options.Insert(0, ("Mời Lewis chấm", () => RunActivity(entry, slots: displaySlots.ToArray())));
        options.Add(("Quay lại", () => OpenFestival(entry)));
        NpcConversation.ShowChoices($"Gian hàng · {displaySlots.Count}/9", options);

        void AddSlot(int index, string name)
        {
            options.Add(($"{(displaySlots.Contains(index) ? "✓" : "+")} {name} · Ô {index + 1}", () =>
            {
                if (!displaySlots.Remove(index) && displaySlots.Count < 9) displaySlots.Add(index);
                OpenGrange(entry);
            }));
        }
    }

    private void VisitMarketVenue(string map, int x, int y) =>
        LocationManager.Instance.WarpFarmer(map, x, y, Vector2.down);

    private void PlayShell(DailyEventDefinition entry, int shell)
    {
        GameAudio.Play("clam_tone");
        shellNotes.Enqueue(shell);
        if (shellNotes.Count > 5) shellNotes.Dequeue();
        if (shellNotes.SequenceEqual(new[] { 1, 5, 4, 2, 3 }))
            Submit(entry, "pearl", () => ShowText("Mermaid", "Bạn đã giải được giai điệu và nhận một viên ngọc trai."),
                slots: shellNotes.ToArray());
        else
            OpenFestival(entry);
    }

    // Characters/Dialogue "FlowerDance_Accept" / "FlowerDance_Decline".
    private static readonly Dictionary<string, (string Accept, string Decline)> DanceLines = new()
    {
        ["Abigail"] = ("Ừ, được thôi. Nhảy nào. Mình cùng xấu hổ với nhau.", "Cảm ơn lời mời... nhưng mình phải từ chối. Xin lỗi nhé."),
        ["Penny"] = ("Ồ... với mình sao? Vâng, tất nhiên rồi!^^...Nhưng bạn dẫn nhé? Mình hồi hộp quá...", "Ồ... Không, cảm ơn."),
        ["Leah"] = ("Bạn muốn nhảy với mình à? Có chứ!^^Mình cứ mong bạn sẽ mời mình...", "Thật lòng mà nói, mình không muốn nhảy với bạn."),
        ["Maru"] = ("Hehe... được chứ! Bỗng dưng điệu nhảy thú vị hơn hẳn.", "Mình rất vui! Nhưng... không."),
        ["Haley"] = ("Ồ... bạn muốn nhảy với *mình* sao?^^Hehe... tất nhiên rồi. Mình rất vui được làm bạn nhảy của bạn.", "Eo... Không."),
        ["Emily"] = ("Có chứ, mình rất muốn nhảy với bạn, @!^^Giờ mình háo hức quá... Chắc chắn sẽ vui lắm đây!", "Mình rất xin lỗi... nhưng mình đã nhận lời nhảy với người khác rồi."),
        ["Sebastian"] = ("Thế à? ... Được thôi, mình nhảy.^^Hừ... có lẽ lễ hội này cũng không tệ lắm.", "Không... Mình muốn nhảy với người khác."),
        ["Sam"] = ("Ồ... với mình à? Hehe... Ừ, được chứ. Nghe vui đấy!", "Hừm... Mình không biết nữa. Có lẽ năm sau nhé."),
        ["Elliott"] = ("Tất nhiên rồi... đó là vinh dự của tôi! Tôi rất mong chờ.", "Xin lỗi... hôm nay thì không."),
        ["Harvey"] = ("Ồ! Bạn... muốn nhảy với tôi sao?^^...Vâng. Tôi rất sẵn lòng!", "Ồ! Tôi xin lỗi... tôi, ờ... định mời người khác rồi."),
        ["Alex"] = ("Bạn nhanh hơn mình rồi! Mình cũng định mời bạn đây...^^Gặp bạn ngoài kia nhé.", "Thôi... Mình sẽ mời người khác. Chúc may mắn."),
        ["Shane"] = ("Ừm... được thôi.^^Chắc mình nên thôi ăn...", "...Không.")
    };

    /// <summary>A villager accepts at 4 hearts (1000 points); otherwise they decline (Event dance partner check).</summary>
    private void AskToDance(DailyEventDefinition entry, string name)
    {
        var lines = DanceLines.TryGetValue(name, out var found) ? found : ("Được thôi!", "Không, cảm ơn.");
        int points = UnityEngine.Object.FindFirstObjectByType<OnlineGameState>()?.GetNpcFriendshipPoints(name) ?? 0;
        if (points < 1000)
        {
            ShowText(name, lines.Item2);
            return;
        }
        Submit(entry, "dance", () =>
        {
            dancePartner = name;
            ShowText(name, lines.Item1);
        }, npc: name);
    }

    /// <summary>Lewis asks whether the dance should begin (Event.cs.1524), then the main event plays.</summary>
    private void AskFlowerDance(DailyEventDefinition entry)
    {
        if (flowerDance != null) return;
        NpcConversation.ShowChoices("Bạn đã sẵn sàng để điệu nhảy bắt đầu chưa?" +
            (dancePartner == null ? " (Bạn chưa có bạn nhảy, bạn sẽ đứng xem.)" : ""), new (string, Action)[]
        {
            ("Có", () =>
            {
                // "loadActors MainEvent": onlookers take their places, then the couples line up.
                FestivalCast.MoveToLayer(Location, "MainEvent");
                flowerDance = FlowerDanceShow.Begin(Location, farmer, dancePartner, () =>
                {
                    flowerDance = null;
                    ShowText("", "Vui thật đấy! Đến lúc về nhà rồi...");
                    festivalEnding = entry;
                });
            }),
            ("Không", () => { })
        });
    }

    /// <summary>Lewis, the festival host, asks whether the egg hunt should begin (Event.cs.1521).</summary>
    private void AskEggHunt(DailyEventDefinition entry)
    {
        if (eggHunt != null || eggHuntQueued) return;
        if (Completed(entry.Key(Date)) > 0)
        {
            ShowText("Lewis", "Cảm ơn bạn đã đến Lễ hội Trứng năm nay! Cứ thong thả vui chơi nhé.");
            return;
        }
        NpcConversation.ShowChoices("Bạn đã sẵn sàng để bắt đầu cuộc săn trứng chưa?", new (string, Action)[]
        {
            ("Có", () => StartEggHunt()),
            ("Không", () => { })
        });
    }

    /// <summary>Data/Festivals spring13 "mainEvent": everyone takes their places, Lewis opens the hunt.</summary>
    private void StartEggHunt()
    {
        FestivalSceneRunner.Run(Location, FestivalSceneRunner.EggHuntIntro(Location), () => eggHuntQueued = true);
    }

    /// <summary>Event.checkAction on an egg: the server checks the egg, the farmer's place and the clock.</summary>
    private bool PickEgg(int x, int y, Action confirmed)
    {
        if (festival == null || pending) return false;
        Submit(festival, "egg_pick", confirmed, x: x, y: y);
        return true;
    }

    /// <summary>"afterEggHunt": the whistle, everyone back in place, and Lewis names the winner (Event.eggHuntWinner).</summary>
    private void OnEggHuntFinished(int score)
    {
        eggHunt = null;
        GameAudio.Play("whistle");
        if (festival == null || Location?.LocationName != festival.map) return;
        FestivalCast.SetWandering(Location, EggHunters, false);
        FestivalCast.MoveToLayer(Location, "MainEvent");
        PlaceFarmer(27, 69, Vector2.up);
        // Sent from Tick once no egg pick is still on its way to the server.
        eggHuntResult = (festival, score);
    }

    private (DailyEventDefinition Entry, int Score)? eggHuntResult;

    private void SubmitEggHunt(DailyEventDefinition hunted, int score)
    {
        Submit(hunted, "activity", () =>
        {
            // The server decides the winner (Event.eggHuntWinner) and marks "<key>/won".
            bool won = Completed(hunted.Key(Date) + "/won") > 0;
            if (Location != null)
                FestivalSceneRunner.Run(Location, FestivalSceneRunner.EggHuntAward(Location, score, won, null), null);
        }, x: score);
        festivalEnding = hunted;
    }

    /// <summary>"warpFarmers": puts the farmer on a tile of the festival map, facing a way.</summary>
    private void PlaceFarmer(int x, int y, Vector2 facing)
    {
        if (Location == null || farmer == null) return;
        Vector3 standing = Location.TileCenter(x, y);
        Vector3 pivot = standing - (farmer.StandingPosition - farmer.transform.position);
        farmer.transform.position = pivot;
        if (farmer.body != null)
        {
            farmer.body.position = pivot;
            farmer.body.linearVelocity = Vector2.zero;
        }
        Physics2D.SyncTransforms();
        farmer.FaceTowards(facing);
    }

    private void ClearHunt()
    {
        if (eggHunt != null) UnityEngine.Object.Destroy(eggHunt.gameObject);
        eggHunt = null;
        eggHuntQueued = false;
    }

    private void TalkAtFestival(DailyEventDefinition entry, string name)
    {
        // Event.checkAction at spring24: a single villager can be asked to dance; Lewis starts the dance.
        if (entry.activity == "dance" && entry.people.Skip(2).Contains(name) && dancePartner == null)
        {
            NpcConversation.ShowChoices($"Mời {name} làm bạn nhảy?", new (string, Action)[]
            {
                ("Có", () => AskToDance(entry, name)), ("Không", () => { })
            });
            return;
        }
        if (entry.activity == "dance" && name == entry.people[0])
        {
            AskFlowerDance(entry);
            return;
        }
        if (entry.activity == "exchange" && name == Progress.secretRecipient)
        {
            // Event.cs.1740: "Give a gift to {0}?", then the ItemGrabMenu of giftable objects.
            NpcConversation.ShowChoices($"Bạn có muốn tặng quà cho {name} không?", new (string, Action)[]
            {
                ("Có", () => ChooseSecretGift(entry)), ("Không", () => { })
            });
            return;
        }
        // The Egg Festival's host asks about the hunt (Event.festivalHost / hostMessage).
        if (entry.activity == "egg" && entry.people.Length > 0 && name == entry.people[0]) AskEggHunt(entry);
        // Lewis is the host (Event.festivalHost) at the Luau too, where the Governor is the guest.
        else if (entry.people.Length > 0 && name == entry.people[0] || entry.activity == "soup" && name == "Lewis")
            OpenFestival(entry);
        // Talking to the booth's keeper opens the festival shop, as clicking the booth does.
        else if (NpcShop.FestivalKeeper(entry.id) == name) NpcShop.OpenFestival(entry.id, inventory);
        else ShowFestivalLine(entry, name);
    }

    /// <summary>The villager's own festival line (Event loadActors: festivalData[name] for the year).</summary>
    private void ShowFestivalLine(DailyEventDefinition entry, string name) =>
        NpcTalk.TalkAtFestival(entry.id + Date.Day, name, FestivalDialogue.For(entry.id, name, Date.Year),
            farmer.GetComponent<OnlineGameState>());

    /// <summary>
    /// Event.chooseSecretSantaGift's menu (Utility.highlightSantaObjects): any small object the
    /// farmer can trash and give, so no tools, weapons, rings worn or big craftables.
    /// </summary>
    private void ChooseSecretGift(DailyEventDefinition entry)
    {
        string recipient = Progress.secretRecipient;
        var options = new List<(string, Action)>();
        for (int i = 0; i < inventory.UnlockedSlots; i++)
        {
            var slot = inventory.GetSlot(i);
            if (slot == null || slot.IsEmpty || slot.Data is ToolData || slot.Data.kind == PlayerItemKind.Sword ||
                slot.Data.itemId.StartsWith("big_craftable_", StringComparison.Ordinal) ||
                slot.Data.itemId.StartsWith("furniture_", StringComparison.Ordinal) ||
                slot.Data.itemId is "object_788" or "object_789" or "object_790") continue;
            int index = i;
            options.Add(($"{slot.Data.displayName} · Ô {i + 1}", () => RunActivity(entry, recipient, index)));
        }
        if (options.Count == 0)
        {
            ShowText("", "Bạn không có món nào để tặng.");
            return;
        }
        options.Add(("Thôi", () => { }));
        NpcConversation.ShowChoices($"Chọn quà cho {recipient}", options);
    }

    private void RunActivity(DailyEventDefinition entry, string npc = null, int slot = -1,
        int x = 0, int y = 0, int[] slots = null)
    {
        string given = slot >= 0 ? inventory.GetSlot(slot)?.Data?.displayName : null;
        Submit(entry, "activity", () =>
        {
            if (entry.activity == "exchange")
            {
                // Event.chooseSecretSantaGift: the recipient thanks the farmer (Event.cs.1801), then
                // the "secretSanta" scene plays.
                ShowText(npc, $"Ồ, {given ?? "một món quà"}! Cảm ơn bạn nhiều lắm!");
                secretSantaScene = entry;
                return;
            }
            if (entry.activity == "soup")
            {
                // Event.addItemToLuauSoup: "dropItemInWater" and Event.cs.1857.
                GameAudio.Play("dropItemInWater");
                ShowText("", $"Bạn đã bỏ {given ?? "một nguyên liệu"} vào nồi súp.");
                return;
            }
            if (entry.activity == "grange" && Location != null)
            {
                FestivalSceneRunner.Run(Location, FestivalSceneRunner.GrangeJudging(Location, Progress.fairScore), null);
                return;
            }
            if (entry.activity == "jellies" && Location != null)
            {
                // summer28 "mainEvent": the candle boat, the jellies, then the festival ends.
                FestivalSceneRunner.Run(Location, FestivalSceneRunner.Jellies(Location), () => festivalEnding = entry);
                return;
            }
            string outcome = entry.activity switch
            {
                "dance" => npc + " đồng ý khiêu vũ cùng bạn.",
                "soup" => "Thống đốc nếm món súp chung và cảm ơn mọi người đã góp nguyên liệu.",
                "grange" => GrangeResult(Progress.fairScore),
                "maze" => "Bạn đã tìm thấy bí mật của mê cung!",
                "exchange" => $"{npc} nhận quà của bạn. Người tặng quà cho bạn là {Progress.secretGiver}.",
                _ => entry.body
            };
            ShowText("", outcome);
            // The festival's main event closes it (grange judging and the maze leave the fair open).
            if (entry.activity is "jellies" or "exchange") festivalEnding = entry;
        }, npc, slot, x, y, slots);
    }

    private bool luauTasted;

    /// <summary>Utility.highlightLuauSoupItems: an object that is not a cooked dish (the server checks the rest).</summary>
    private void ChooseSoupIngredient(DailyEventDefinition entry)
    {
        var options = new List<(string, Action)>();
        for (int i = 0; i < inventory.UnlockedSlots; i++)
        {
            var slot = inventory.GetSlot(i);
            if (slot == null || slot.IsEmpty || slot.Data is ToolData || slot.Data.kind == PlayerItemKind.Sword ||
                slot.Data.itemId.StartsWith("big_craftable_", StringComparison.Ordinal) ||
                slot.Data.itemId.StartsWith("furniture_", StringComparison.Ordinal)) continue;
            int index = i;
            options.Add(($"{slot.Data.displayName} · Ô {i + 1}", () => RunActivity(entry, slot: index)));
        }
        options.Add(("Thôi", () => { }));
        NpcConversation.ShowChoices("Chọn nguyên liệu cho nồi súp", options);
    }

    /// <summary>Event.cs.1527, then the main event: the Governor tastes the soup.</summary>
    private void AskGovernorTaste(DailyEventDefinition entry)
    {
        NpcConversation.ShowChoices("Bạn đã sẵn sàng để Thống đốc nếm súp chưa?", new (string, Action)[]
        {
            ("Có", () =>
            {
                luauTasted = true;
                int score = Progress.luauScore >= 0 && Completed(entry.Key(Date)) > 0 ? Progress.luauScore : 5;
                FestivalSceneRunner.Run(Location, FestivalSceneRunner.Luau(Location, score), () => festivalEnding = entry);
            }),
            ("Không", () => { })
        });
    }

    /// <summary>Event.cs.1548, then "iceFishing": two minutes on the ice and Lewis names the winner.</summary>
    private void AskIceFishing(DailyEventDefinition entry)
    {
        NpcConversation.ShowChoices("Bạn đã sẵn sàng cho cuộc thi câu cá xuyên băng chưa?", new (string, Action)[]
        {
            ("Có", () => Submit(entry, "ice_start", () =>
            {
                var map = Location;
                // winter8 "mainEvent", then the contest from the farmer's hole.
                FestivalSceneRunner.Run(map, FestivalSceneRunner.IceFishingIntro(map), () =>
                {
                    FestivalSceneRunner.PlaceFarmer(map, 72, 38, Vector2.down);
                    IceFishingContest.Begin(map, fishing, fish => iceResult = (entry, fish));
                });
            })),
            ("Không", () => { })
        });
    }

    private (DailyEventDefinition Entry, int Fish)? iceResult;

    /// <summary>"afterIceFishing": iceFishingWinner and awardFestivalPrize, decided by the server.</summary>
    private void SubmitIceFishing(DailyEventDefinition entry, int fish)
    {
        Submit(entry, "activity", () =>
        {
            bool won = Completed(entry.Key(Date) + "/won") > 0;
            bool firstWin = Completed("ice_festival/prize") == Clock.Day;
            festivalEnding = entry;
            if (Location != null)
                FestivalSceneRunner.Run(Location, FestivalSceneRunner.IceFishingAward(Location, fish, won, firstWin), null);
        }, x: fish);
    }

    /// <summary>
    /// Event.exitEvent for a festival: the clock jumps to 22:00 (midnight after the Moonlight
    /// Jellies and Spirit's Eve) and the farmer is sent home, to the farmhouse door.
    /// </summary>
    private void EndFestival(DailyEventDefinition entry)
    {
        festivalLeftOnDay = Clock.Day;
        festival = null;
        ClearHunt();
        int after = entry.id is "jellies" or "spirits_eve" ? 2400 : 2200;
        if (Clock.TimeOfDay < after) Clock.RestoreTimeOfDay(after);
        LocationManager.Instance?.WarpFarmer("Farm", 64, 15, Vector2.down);
    }

    private static string GrangeResult(int score) => score == -666
        ? "Lewis nhận ra chiếc quần đùi tím và loại gian hàng khỏi cuộc thi."
        : $"Gian hàng đạt {score} điểm, hạng {(score >= 90 ? 1 : score >= 75 ? 2 : score >= 60 ? 3 : 4)}.";

    private void Submit(DailyEventDefinition entry, string action, Action success, string npc = null,
        int slot = -1, int x = 0, int y = 0, int[] slots = null, string location = null, Action finished = null)
    {
        if (!Ready || pending) { finished?.Invoke(); return; }
        pending = true;
        farmer.SetMovement(Vector2.zero);
        session.Act(new StartupApiClient.DailyEventAction
        {
            day = Clock.Day, time = Clock.TimeOfDay, rain = Clock.IsRainingToday,
            eventId = entry.id, action = action, location = location ?? Location?.LocationName,
            npc = npc, slot = slot, x = x, y = y, slots = slots
        }, error =>
        {
            pending = false;
            if (string.IsNullOrEmpty(error)) success();
            else NpcConversation.ShowNotice(error);
            finished?.Invoke();
        });
    }

    private static void ShowEarthquake(DailyEventDefinition entry)
    {
        GameAudio.Play("thunder");
        NpcConversation.ShowNotice(entry.body);
    }

#if UNITY_EDITOR
    internal void OpenPreview(DailyEventDefinition entry, Vector2Int returnTile)
    {
        switch (entry.kind)
        {
            case "mail": OpenUnreadLetter(entry); break;
            case "story" when !entry.HasTile: Meet(entry); break;
            case "story":
                RefreshMarkers();
                ShowText(entry.actor, $"{entry.body}^Tương tác tại ô ({entry.x}, {entry.y}) để kiểm tra.");
                break;
            case "festival":
                Submit(entry, "visit", () =>
                {
                    festivalReturn = returnTile;
                    festival = entry;
                    FestivalCast.Populate(Location, entry, calendar.Villagers, Progress,
                        farmer.StandingPosition, Date.Year);
                    RefreshMarkers();
                    OpenFestival(entry);
                });
                break;
            case "unlock" when entry.id == "earthquake": ShowEarthquake(entry); break;
            default: OpenEvent(entry); break;
        }
    }

    internal void ClearPreview()
    {
        Location?.Mailbox?.SetUnread(false);
        ClearHunt();
        foreach (var marker in markers)
            if (marker != null) UnityEngine.Object.Destroy(marker);
        markers.Clear();
    }

    internal void PreviewDelivery(DailyEventDefinition entry)
    {
        if (entry.kind == "mail" && !string.IsNullOrEmpty(entry.target))
            Submit(entry, "deliver", () => QuestTurnIns.ShowCompletion(entry.target, entry.success, entry.gold > 0), entry.target);
    }
#endif

    private static void ShowText(string speaker, string message)
    {
        var pages = message.Replace("@", StartupSession.Farmer?.name ?? "farmer")
            .Split(new[] { "^^" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(part => new NpcDialoguePage(part.Replace('^', '\n'), 0)).ToList();
        if (pages.Count > 0) NpcConversation.ShowPages(speaker, pages);
    }
}

internal interface IDailyEventSession
{
    OnlineGameSnapshot Snapshot { get; }
    ItemData ResolveItem(string id);
    void Act(StartupApiClient.DailyEventAction action, Action<string> done);
}

internal sealed class OnlineDailyEventSession : IDailyEventSession
{
    private readonly OnlineGameState online;
    internal OnlineDailyEventSession(OnlineGameState online) => this.online = online;
    public OnlineGameSnapshot Snapshot => online.Snapshot;
    public ItemData ResolveItem(string id) => online.ResolveItem(id);
    public void Act(StartupApiClient.DailyEventAction action, Action<string> done) => online.ActOnDailyEvent(action, done);
}
