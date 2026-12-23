using System;
using System.Collections;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>HTTP client for the GameBackend account and farmer endpoints.</summary>
public sealed partial class StartupApiClient
{
    [Serializable] private sealed class RegisterBody
    {
        public string username, email, password, confirmPassword;
    }
    [Serializable] private sealed class LoginBody
    {
        public string identity, password;
    }
    [Serializable] private sealed class AuthResult
    {
        public string token, username, email;
        public CreatedFarmer farmer;
    }
    [Serializable] private sealed class AccountResult
    {
        public string username, email;
        public CreatedFarmer farmer;
    }
    [Serializable] private sealed class ApiError { public string error, code; }
    [Serializable] private sealed class PresenceResult { public int onlinePlayers; }

    private readonly string baseUrl;
    private string token;
    public string UserName { get; private set; }
    public CreatedFarmer Farmer { get; private set; }
    public bool IsSignedIn => !string.IsNullOrEmpty(token);
    public bool IsServerConnected { get; private set; }
    public string ConnectionError { get; private set; }
    public int OnlinePlayers { get; private set; }

    public const string SessionExpiredMessage = "Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại.";

    public StartupApiClient(string url) => baseUrl = (url ?? "").TrimEnd('/');

    public IEnumerator Register(string username, string email, string password, string confirmation,
                                Action<string> done)
    {
        var body = new RegisterBody { username = username, email = email, password = password,
                                      confirmPassword = confirmation };
        yield return Send("POST", "/api/auth/register", body, (json, error) =>
        {
            if (error == null) SetAuth(json);
            done(error);
        });
    }

    public IEnumerator Login(string identity, string password, Action<string> done)
    {
        yield return Send("POST", "/api/auth/login", new LoginBody { identity = identity, password = password },
            (json, error) => { if (error == null) SetAuth(json); done(error); });
    }

    /// <summary>Reload the authenticated account and its farmer from the database.</summary>
    public IEnumerator RefreshAccount(Action<string> done)
    {
        if (!IsSignedIn)
        {
            done("Hãy đăng nhập trước khi tải nông dân.");
            yield break;
        }
        string expectedToken = token;
        yield return Send("GET", "/api/auth/me", null, (json, error) =>
        {
            if (error != null) { done(error); return; }
            if (token != expectedToken) { done("Tài khoản đã thay đổi trong lúc tải nông dân."); return; }
            try
            {
                var account = JsonConvert.DeserializeObject<AccountResult>(json);
                if (account == null || string.IsNullOrWhiteSpace(account.username))
                {
                    done("Máy chủ trả về tài khoản không hợp lệ.");
                    return;
                }
                UserName = account.username;
                Farmer = account.farmer;
                done(null);
            }
            catch (Exception)
            {
                done("Máy chủ trả về thông tin nông dân không hợp lệ.");
            }
        });
    }

    /// <summary>Server acknowledgment, including a validated session when signed in.</summary>
    public IEnumerator Probe(Action<string> done)
    {
        string path = IsSignedIn ? "/api/presence/heartbeat" : "/api/health/ready";
        string method = IsSignedIn ? "POST" : "GET";
        yield return Send(method, path, null, (json, error) =>
        {
            IsServerConnected = error == null;
            ConnectionError = error;
            OnlinePlayers = 0;
            if (error == null && IsSignedIn)
                OnlinePlayers = JsonUtility.FromJson<PresenceResult>(json).onlinePlayers;
            done?.Invoke(error);
        });
    }

    public IEnumerator SaveFarmer(CreatedFarmer farmer, Action<string> done)
    {
        yield return Send("PUT", "/api/farmer", farmer, (json, error) =>
        {
            if (error == null) Farmer = JsonUtility.FromJson<CreatedFarmer>(json);
            done(error);
        });
    }

    public IEnumerator LoadGameState(Action<OnlineGameSnapshot, string> done) =>
        Send("GET", "/api/game/state", null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<OnlineGameSnapshot>(json) : null, error));

    public IEnumerator CreateChest(string name, string location, int tileX, int tileY,
                                   Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/chests", new ChestCreateBody
        {
            requestId = Guid.NewGuid().ToString(), name = name,
            location = location, tileX = tileX, tileY = tileY
        }, done);

    public IEnumerator PlaceExistingChest(string chestId, string location, int tileX, int tileY,
                                          Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/chests/" + Uri.EscapeDataString(chestId) + "/place", new ChestPlaceBody
        {
            requestId = Guid.NewGuid().ToString(), location = location,
            tileX = tileX, tileY = tileY
        }, done);

    public IEnumerator Transfer(string sourceChestId, int sourceSlot, string targetChestId,
                                int targetSlot, int amount, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/transfer", new TransferBody
        {
            requestId = Guid.NewGuid().ToString(), sourceChestId = sourceChestId,
            sourceSlot = sourceSlot, targetChestId = targetChestId,
            targetSlot = targetSlot, amount = amount
        }, done);

    public IEnumerator SwapInventory(int fromSlot, int toSlot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/inventory/swap", new SwapSlotsBody
        {
            requestId = Guid.NewGuid().ToString(), fromSlot = fromSlot, toSlot = toSlot
        }, done);

    internal IEnumerator ShiftToolbar(bool right, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/inventory/shift-toolbar", new ShiftToolbarBody
        {
            requestId = Guid.NewGuid().ToString(), right = right
        }, done);

    internal IEnumerator SetEmoteFavorite(int index, string emote, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/emotes/favorite", new EmoteFavoriteBody
        {
            requestId = Guid.NewGuid().ToString(), index = index, emote = emote
        }, done);

    internal IEnumerator OrganizeInventory(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/inventory/organize", new RequestBody
        {
            requestId = Guid.NewGuid().ToString()
        }, done);

    public IEnumerator DiscardInventory(int slot, string itemId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/inventory/discard", new DiscardItemBody
        {
            requestId = Guid.NewGuid().ToString(), slot = slot, itemId = itemId
        }, done);

    public IEnumerator Craft(string recipeName, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/craft", new CraftBody
        {
            requestId = Guid.NewGuid().ToString(), recipeName = recipeName
        }, done);

    public IEnumerator CollectResource(string location, int tileX, int tileY,
                                       string itemId, int amount,
                                       Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/resources/collect", new CollectResourceBody
        {
            requestId = Guid.NewGuid().ToString(), location = location,
            tileX = tileX, tileY = tileY, itemId = itemId, amount = amount,
            visit = int.TryParse(location, out int floor) && floor > 0 ? MineManager.FloorVisit : 0
        }, done);

    internal IEnumerator ClearNaturalResource(string requestId, string location, int tileX, int tileY,
        string kind, bool stump, string tool, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/resources/clear", new ClearNaturalResourceBody
        {
            requestId = requestId, location = location, tileX = tileX, tileY = tileY, kind = kind, stump = stump,
            tool = tool
        }, done);

    public IEnumerator PlantFarmCrop(int tileX, int tileY, int seedSlot, string seedItemId,
                                     Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/farm/plant", new PlantFarmCropBody
        {
            requestId = Guid.NewGuid().ToString(), tileX = tileX, tileY = tileY,
            seedSlot = seedSlot, seedItemId = seedItemId
        }, done);

    public IEnumerator WaterFarmCrop(int tileX, int tileY,
                                    Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/farm/water", new WaterFarmCropBody
        {
            requestId = Guid.NewGuid().ToString(), tileX = tileX, tileY = tileY
        }, done);

    internal IEnumerator ChangeFarmSoilArea(int power, System.Collections.Generic.IReadOnlyList<Vector2Int> tiles,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/farm/soil-area", AreaBody(power, tiles), done);

    internal IEnumerator WaterFarmArea(int power, System.Collections.Generic.IReadOnlyList<Vector2Int> tiles,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/farm/water-area", AreaBody(power, tiles), done);

    private static FarmAreaBody AreaBody(int power, System.Collections.Generic.IReadOnlyList<Vector2Int> tiles)
    {
        var body = new FarmAreaBody
        {
            requestId = Guid.NewGuid().ToString(), power = power, tiles = new FarmTileBody[tiles.Count]
        };
        for (int i = 0; i < tiles.Count; i++) body.tiles[i] = new FarmTileBody { tileX = tiles[i].x, tileY = tiles[i].y };
        return body;
    }

    internal IEnumerator ChangeFarmSoil(int tileX, int tileY, bool clear, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/farm/soil", new FarmSoilBody
        {
            requestId = Guid.NewGuid().ToString(), tileX = tileX, tileY = tileY, clear = clear
        }, done);

    internal IEnumerator PayBaseFarmRentDebt(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/farm/pay-rent", new TvRequestBody { requestId = Guid.NewGuid().ToString() }, done);

    internal IEnumerator OrderRanchHome(string kind, int level, string buildingId, int x, int y,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/build", new RanchRequestBody
            { requestId = Guid.NewGuid().ToString(), kind = kind, level = level, buildingId = buildingId, x = x, y = y }, done);

    internal IEnumerator DemolishRanchHome(string buildingId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/demolish", new RanchRequestBody
            { requestId = Guid.NewGuid().ToString(), buildingId = buildingId }, done);

    internal IEnumerator PaintRanchHome(string buildingId, OnlineRanchPaint[] regions, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/paint", new RanchPaintBody
            { requestId = Guid.NewGuid().ToString(), buildingId = buildingId, regions = regions }, done);

    [Serializable] private sealed class RanchPaintBody { public string requestId, buildingId; public OnlineRanchPaint[] regions; }

    internal IEnumerator RanchCare(string action, string animalId, string buildingId, int trough, string productId,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/" + action, new RanchCareBody
        {
            requestId = Guid.NewGuid().ToString(), animalId = animalId, buildingId = buildingId,
            trough = trough, productId = productId
        }, done);

    [Serializable] private sealed class RanchCareBody { public string requestId, animalId, buildingId, productId; public int trough; }

    internal IEnumerator RanchField(string action, string animalId, int tileX, int tileY,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/" + action, new RanchFieldBody
            { requestId = Guid.NewGuid().ToString(), animalId = animalId, tileX = tileX, tileY = tileY }, done);

    [Serializable] private sealed class RanchFieldBody { public string requestId, animalId; public int tileX, tileY; }

    /// <summary>Names the barn baby born overnight (QuestionEvent(2) -> NamingMenu).</summary>
    internal IEnumerator NameNewborn(string name, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/birth", new RanchBirthBody { requestId = Guid.NewGuid().ToString(), name = name }, done);

    [Serializable] private sealed class RanchBirthBody { public string requestId, name; }

    internal IEnumerator RenameRanchAnimal(string animalId, string name, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/rename", new RanchRenameBody { requestId = Guid.NewGuid().ToString(), animalId = animalId, name = name }, done);

    [Serializable] private sealed class RanchRenameBody { public string requestId, animalId, name; }

    internal IEnumerator PlaceObject(string itemId, string location, int x, int y, string variant, int minute,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/objects/place", new PlaceObjectBody
        {
            requestId = Guid.NewGuid().ToString(), itemId = itemId, location = location, x = x, y = y,
            variant = variant, minute = minute
        }, done);

    internal IEnumerator ObjectAt(string action, string itemId, string location, int x, int y, int minute,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/objects/" + action, new ObjectActionBody
        {
            requestId = Guid.NewGuid().ToString(), itemId = itemId, location = location, x = x, y = y, minute = minute
        }, done);

    internal IEnumerator Fertilize(int tileX, int tileY, string itemId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/farm/fertilize", new FertilizeBody
            { requestId = Guid.NewGuid().ToString(), tileX = tileX, tileY = tileY, itemId = itemId }, done);

    [Serializable] private sealed class FertilizeBody { public string requestId, itemId; public int tileX, tileY; }

    internal IEnumerator ObjectAction(string action, string objectId, string itemId, int minute,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/objects/" + action, new ObjectActionBody
            { requestId = Guid.NewGuid().ToString(), objectId = objectId, itemId = itemId, minute = minute }, done);

    [Serializable] private sealed class PlaceObjectBody { public string requestId, itemId, location, variant; public int x, y, minute; }
    [Serializable] private sealed class ObjectActionBody { public string requestId, objectId, itemId, location; public int minute, x, y; }

    internal IEnumerator ChestAction(string action, string chestId, bool fromChest, int slot, int amount,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/chests/" + action, new ChestActionBody
            { requestId = Guid.NewGuid().ToString(), chestId = chestId, fromChest = fromChest, slot = slot, amount = amount }, done);

    internal IEnumerator ColorChest(string chestId, int color, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/chests/color", new ChestColorBody
            { requestId = Guid.NewGuid().ToString(), chestId = chestId, color = color }, done);

    [Serializable] private sealed class ChestColorBody { public string requestId, chestId; public int color; }

    internal IEnumerator BundleAction(string action, int bundle, int slot, bool toHand, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/bundles/" + action, new BundleActionBody
            { requestId = Guid.NewGuid().ToString(), bundle = bundle, slot = slot, toHand = toHand }, done);

    [Serializable] private sealed class BundleActionBody { public string requestId; public int bundle, slot; public bool toHand; }

    [Serializable] private sealed class ChestActionBody { public string requestId, chestId; public bool fromChest; public int slot, amount; }

    internal IEnumerator MoveRanchHome(string buildingId, int x, int y, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/move", new RanchRequestBody
            { requestId = Guid.NewGuid().ToString(), buildingId = buildingId, x = x, y = y }, done);

    internal IEnumerator BuyRanchAnimal(string species, string name, string home, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/buy", new RanchRequestBody
            { requestId = Guid.NewGuid().ToString(), species = species, name = name, home = home }, done);

    [Serializable] private sealed class RanchRequestBody { public string requestId, kind, species, name, buildingId, home; public int level, x, y; }

    public IEnumerator HarvestFarmCrop(int tileX, int tileY,
                                       Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/farm/harvest", new HarvestFarmCropBody
        {
            requestId = Guid.NewGuid().ToString(), tileX = tileX, tileY = tileY
        }, done);

    public IEnumerator GiveNpcGift(string npcName, int slot, string itemId,
                                   Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/npc/gift", new NpcGiftBody
        {
            requestId = Guid.NewGuid().ToString(), npcName = npcName,
            slot = slot, itemId = itemId
        }, done);

    internal IEnumerator ActOnDailyEvent(DailyEventAction action, Action<OnlineGameSnapshot, string> done)
    {
        action.requestId = Guid.NewGuid().ToString();
        return SendState("/api/game/events/action", action, done);
    }

    internal IEnumerator ActOnMilestone(MilestoneAction action, Action<OnlineGameSnapshot, string> done)
    {
        action.requestId ??= Guid.NewGuid().ToString();
        return SendState("/api/game/milestones", action, done);
    }

    [Serializable]
    internal sealed class MilestoneAction
    {
        public string requestId, action, id, location, choice, name;
        public int day, time;
        public bool rain;
    }

    [Serializable]
    internal sealed class DailyEventAction
    {
        public string requestId, eventId, action, location, npc;
        public int day, time, slot = -1, x, y;
        public bool rain;
        public int[] slots;
    }

    [Serializable] public sealed class NpcFriendshipResponse
    {
        public NpcFriendshipRecord[] friends;
    }
    [Serializable] public sealed class NpcFriendshipRecord
    {
        public string npcName;
        public int points, lastGiftDay, giftsThisWeek;
        public bool talkedToday, dating;
        public int birthdaySeason = -1, birthdayDay;
        /// <summary>Farmer.giftedItems: the objects whose taste is known.</summary>
        public NpcGiftLogRecord[] gifts;
    }
    [Serializable] public sealed class NpcGiftLogRecord
    {
        public int item, category, taste;
    }
    public IEnumerator LoadNpcFriendships(Action<NpcFriendshipResponse, string> done) =>
        Send("GET", "/api/game/npc/friendships", null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<NpcFriendshipResponse>(json) : null, error));

    [Serializable] public sealed class FarmCropsResponse
    {
        public FarmCropRecord[] crops;
        public FarmSoilRecord[] soil;
    }
    [Serializable] public sealed class FarmSoilRecord
    {
        public int tileX, tileY;
        public bool isWatered;
        public string fertilizer;
    }
    [Serializable] public sealed class FarmCropRecord
    {
        public int tileX, tileY, regrowDays, readyGameDay;
        public int daysToGrow, growthDays, regrowDaysLeft;
        public bool hasHarvested, isWatered;
        /// <summary>Withered when its season ended; it only needs clearing.</summary>
        public bool isDead;
        public string seedItemId, harvestItemId, readyUtc;
    }

    public IEnumerator LoadFarmCrops(Action<FarmCropsResponse, string> done) =>
        Send("GET", "/api/game/farm/crops", null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<FarmCropsResponse>(json) : null, error));

    public IEnumerator Buy(string itemId, int amount, Action<OnlineGameSnapshot, string> done,
                           string shop = null, bool fromShelf = false) =>
        SendState("/api/game/buy", new BuyBody
        {
            requestId = Guid.NewGuid().ToString(), itemId = itemId, amount = amount,
            shop = shop, fromShelf = fromShelf
        }, done);

    public IEnumerator BuyBackpack(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/backpack", new RequestBody
        {
            requestId = Guid.NewGuid().ToString()
        }, done);

    public IEnumerator Sell(int slot, string itemId, int amount, Action<OnlineGameSnapshot, string> done, string shop = null) =>
        SendState("/api/game/sell", new SellBody
        {
            requestId = Guid.NewGuid().ToString(), slot = slot, itemId = itemId, amount = amount, shop = shop
        }, done);

    /// <summary>One shop row: barter rows name the item and amount asked; shelf rows are goods the farmer sold.</summary>
    [Serializable] internal sealed class ShopOffer
    {
        public string itemId; public int price; public int stock = -1;
        public string tradeItem; public int tradeAmount; public bool shelf;
    }
    /// <summary>What the shop buys from the bag, at what price.</summary>
    [Serializable] internal sealed class ShopSale { public string itemId; public int price; }
    /// <summary>The shop's rows; <c>closed</c> is the reason it cannot trade today.</summary>
    [Serializable] internal sealed class ShopOfferList { public ShopOffer[] offers; public ShopSale[] buys; public string closed; }

    internal IEnumerator LoadShop(string shop, Action<ShopOfferList, string> done) =>
        Send("GET", "/api/game/shop/" + shop, null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<ShopOfferList>(json) : null, error));

    [Serializable]
    private sealed class MineTreasureBody { public string requestId; public int floor; }

    internal IEnumerator ClaimMineTreasure(int floor, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/mine/treasure",
            new MineTreasureBody { requestId = Guid.NewGuid().ToString(), floor = floor }, done);

    internal IEnumerator CrackGeode(int slot, string itemId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/blacksmith/geode", new SellBody
        {
            requestId = Guid.NewGuid().ToString(), slot = slot, itemId = itemId, amount = 1
        }, done);

    internal IEnumerator UpgradeHouse(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/robin/upgrade-house", new RequestBody
        {
            requestId = Guid.NewGuid().ToString()
        }, done);

    internal IEnumerator UpgradeTool(int slot, string itemId, bool collect, Action<OnlineGameSnapshot, string> done) =>
        SendState(collect ? "/api/game/blacksmith/collect-upgrade" : "/api/game/blacksmith/upgrade", new SellBody
        {
            requestId = Guid.NewGuid().ToString(), slot = slot, itemId = itemId, amount = 1
        }, done);

    internal IEnumerator OpenSewer(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/sewer/open", new RequestBody
        {
            requestId = Guid.NewGuid().ToString()
        }, done);

    internal IEnumerator GivePierreStocklist(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/pierre/stocklist", new RequestBody
        {
            requestId = Guid.NewGuid().ToString()
        }, done);

    internal IEnumerator ReadMarlonRecoveryMail(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/marlon/recovered-mail", new RequestBody
        {
            requestId = Guid.NewGuid().ToString()
        }, done);

    internal IEnumerator ReadToolUpgradeMail(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/blacksmith/upgrade-mail", new RequestBody
        {
            requestId = Guid.NewGuid().ToString()
        }, done);

    public IEnumerator Ship(int slot, string itemId, int amount, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/shipping/deposit", new SellBody
        {
            requestId = Guid.NewGuid().ToString(), slot = slot, itemId = itemId, amount = amount
        }, done);

    public IEnumerator RetrieveLastShipped(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/shipping/retrieve", new RequestBody
        {
            requestId = Guid.NewGuid().ToString()
        }, done);

    [Serializable] private sealed class AdvanceDayBody { public string requestId; public int day; public string passedOutAt; public int bedTime; public long dayMs; public string run; public bool skipDayLock; }
    [Serializable] private sealed class MineArrivalBody { public string requestId; public int floor; }

    /// <summary>Knocked out on a mine floor: the server takes the gold and items lost.</summary>
    internal IEnumerator MineKnockout(int floor, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/mine/knockout", new MineArrivalBody
        {
            requestId = Guid.NewGuid().ToString(), floor = floor
        }, done);

    [Serializable] private sealed class ProfessionBody { public string requestId; public int skill, level, profession; }

    [Serializable] private sealed class JojaBody { public string requestId; public int project = -1; }
    [Serializable] private sealed class ForageBody { public string requestId, location; public int x, y; }

    internal IEnumerator PickForage(string location, int x, int y, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/forage/pick", new ForageBody
        {
            requestId = Guid.NewGuid().ToString(), location = location, x = x, y = y
        }, done);

    [Serializable] private sealed class GroundHoeBody
    {
        public string requestId, location;
        public int power;
        public FarmTileBody[] tiles;
    }

    /// <summary>The hoe on the ground of a map other than the Farm: artifact spots and what lies buried.</summary>
    internal IEnumerator HoeGround(string location, int power, System.Collections.Generic.IReadOnlyList<Vector2Int> tiles, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ground/hoe", new GroundHoeBody
        {
            requestId = Guid.NewGuid().ToString(), location = location, power = power, tiles = AreaBody(power, tiles).tiles
        }, done);

    internal IEnumerator JojaAction(string action, int project, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/joja/" + action, new JojaBody { requestId = Guid.NewGuid().ToString(), project = project }, done);

    internal IEnumerator UpgradeTown(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/robin/upgrade-town", new JojaBody { requestId = Guid.NewGuid().ToString() }, done);

    internal IEnumerator ChooseProfession(int skill, int level, int profession, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/profession", new ProfessionBody
        {
            requestId = Guid.NewGuid().ToString(), skill = skill, level = level, profession = profession
        }, done);

    [Serializable] private sealed class MineStoneBody
    {
        public string requestId;
        public int floor, visit, tileX, tileY, stoneIndex;
        public bool bonus, trampled;
    }

    /// <summary>A mine stone broken: the server gives its Mining experience (GameLocation.breakStone).</summary>
    internal IEnumerator BreakMineStone(int floor, int visit, int tileX, int tileY, int stoneIndex, bool bonus,
        Action<OnlineGameSnapshot, string> done, bool trampled = false) =>
        SendState("/api/game/mine/stone", new MineStoneBody
        {
            requestId = Guid.NewGuid().ToString(), floor = floor, visit = visit, tileX = tileX, tileY = tileY,
            stoneIndex = stoneIndex, bonus = bonus, trampled = trampled
        }, done);

    [Serializable] private sealed class MineObjectBody
    {
        public string requestId, itemId;
        public int floor, visit, tileX, tileY;
        public bool platform;
    }

    [Serializable] private sealed class MinePlatformsBody { public string requestId; public int floor, count; }

    /// <summary>The platform barrels laid on a floor's first visit ever.</summary>
    internal IEnumerator RecordMinePlatforms(int floor, int count, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/mine/platforms", new MinePlatformsBody
        {
            requestId = Guid.NewGuid().ToString(), floor = floor, count = count
        }, done);

    /// <summary>
    /// A mine barrel broken ("barrel"), a mine tile hoed ("dig") or a floor item picked up ("forage", with
    /// its item): the server checks the tile and rolls what it gives.
    /// </summary>
    internal IEnumerator MineObject(string kind, int floor, int visit, int tileX, int tileY, string itemId,
        bool platform, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/mine/" + kind, new MineObjectBody
        {
            requestId = Guid.NewGuid().ToString(), floor = floor, visit = visit, tileX = tileX, tileY = tileY,
            itemId = itemId, platform = platform
        }, done);

    internal IEnumerator RecordMineArrival(int floor, string requestId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/mine/arrive", new MineArrivalBody { requestId = requestId, floor = floor }, done);

    public IEnumerator AdvanceGameDay(int day, Action<OnlineGameSnapshot, string> done, string passedOutAt = null) =>
        SendState("/api/game/day/advance", new AdvanceDayBody
        {
            requestId = Guid.NewGuid().ToString(), day = day, passedOutAt = passedOutAt,
            bedTime = FarmDayClock.Instance != null ? FarmDayClock.Instance.LastBedTime : 0,
            dayMs = FarmDayClock.Instance != null ? FarmDayClock.Instance.LastDayMs : 0,
            run = PlayerSessionKeeper.Run.ToString(),
            skipDayLock = FarmDayClock.Instance != null && FarmDayClock.Instance.SkipSleepLock
        }, done);

    [Serializable] private sealed class MuseumClaimBody { public string requestId, key; }
    [Serializable] private sealed class MuseumDonateBody { public string requestId, itemId; public int slot, tileX, tileY; }
    [Serializable] private sealed class MuseumArrangeBody { public string requestId; public int piece, tileX, tileY; }

    /// <summary>Moves a donated piece onto another, free museum table.</summary>
    public IEnumerator ArrangeMuseum(int piece, int tileX, int tileY, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/museum/arrange", new MuseumArrangeBody
        {
            requestId = Guid.NewGuid().ToString(), piece = piece, tileX = tileX, tileY = tileY
        }, done);

    /// <summary>Puts one artifact or mineral from a bag slot (-1: the cursor) on a museum table.</summary>
    public IEnumerator DonateToMuseum(int slot, string itemId, int tileX, int tileY, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/museum/donate", new MuseumDonateBody
        {
            requestId = Guid.NewGuid().ToString(), slot = slot, itemId = itemId, tileX = tileX, tileY = tileY
        }, done);

    /// <summary>Takes one of the rewards waiting at Gunther's counter.</summary>
    public IEnumerator ClaimMuseumReward(string key, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/museum/rewards", new MuseumClaimBody { requestId = Guid.NewGuid().ToString(), key = key }, done);

    /// <summary>Bắn một viên <paramref name="itemId"/> từ túi đạn của chạc ná.</summary>
    public IEnumerator FireSlingshot(string itemId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/slingshot/fire", new ConsumeFoodBody
        {
            requestId = Guid.NewGuid().ToString(), slot = 0, itemId = itemId
        }, done);

    /// <summary>Nạp chồng đồ ở ô <paramref name="slot"/> vào túi đạn của chạc ná.</summary>
    public IEnumerator LoadSlingshot(int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/slingshot/load", new AttachGearBody { requestId = Guid.NewGuid().ToString(), slot = slot }, done);

    /// <summary>Tháo hết đạn trong chạc ná về túi đồ.</summary>
    public IEnumerator UnloadSlingshot(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/slingshot/unload", new RequestBody { requestId = Guid.NewGuid().ToString() }, done);

    public IEnumerator ConsumeFood(int slot, string itemId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/consume", new ConsumeFoodBody
        {
            requestId = Guid.NewGuid().ToString(), slot = slot, itemId = itemId
        }, done);

    [Serializable] public sealed class FishAttemptResult
    {
        public string attemptId, fishItemId;
        public int size;
        public bool treasure;
        /// <summary>Pulled out at once without the bobber bar (a Fish Pond's crab-pot creature, coral or trash).</summary>
        public bool pulled;
        public int amount = 1;
        /// <summary>BobberBar.fishQuality before a perfect catch (0, 1, 2 or 4).</summary>
        public int quality;
        public FishingGearUse gear;
        public OnlineFishingRod rod;
    }

    /// <summary>The bait and tackle a hooked fish used up.</summary>
    [Serializable] public sealed class FishingGearUse
    {
        public string bait, tackle;
        public bool tackleBroke;
    }

    /// <summary>A fish bites: the server picks it from the map, the bobber tile, the depth and the clock.</summary>
    public IEnumerator BeginFishAttempt(string location, int bobberX, int bobberY, int waterDepth, int minute,
        bool splash, Action<FishAttemptResult, string> done) =>
        Send("POST", "/api/game/fish/start", new StartFishingBody
        {
            location = location, bobberX = bobberX, bobberY = bobberY, waterDepth = waterDepth, minute = minute,
            splash = splash
        }, (json, error) => done(error == null ? JsonUtility.FromJson<FishAttemptResult>(json) : null, error));

    [Serializable] private sealed class StartFishingBody { public string location; public int bobberX, bobberY, waterDepth, minute; public bool splash; }

    /// <param name="size">The fish's length when the minigame ended (0: the size the server rolled).</param>
    public IEnumerator SaveFishCatch(string attemptId, int size, bool perfect, bool treasureCaught,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/fish/catch", new CatchFishBody
        {
            requestId = Guid.NewGuid().ToString(), attemptId = attemptId, size = Math.Max(0, size),
            perfect = perfect, treasureCaught = treasureCaught
        }, done);

    /// <summary>A season board. view: open (this period's, places may change), last (settled last) or best (all time).</summary>
    [Serializable] public sealed class SeasonBoard
    {
        public int season, league, entrants, fullBoard;
        public string view;
        public double secondsToSettle;
        public long[] tiers;
        public int[] rentDiscounts;
        public SeasonBoardRow[] entries;
        public SeasonStanding mine;
    }
    [Serializable] public sealed class SeasonBoardRow
    {
        public int rank, year, tier;
        public long revenue;
        public string farmerName, farmName;
        public bool you;
    }
    /// <summary>The farmer's own season in progress; nextAt is the next milestone (0 past the last).</summary>
    [Serializable] public sealed class SeasonStanding
    {
        public int season, year, league, tier, rentDiscount;
        public long revenue, nextAt;
    }
    [Serializable] public sealed class TvLandStatus
    {
        public long money, rentDebt, baseFarmRentPrice, nextBaseFarmRentDay;
        public double secondsToAuction;
        public int farmTilesUsed, farmTileLimit, areasHeld, maxAreas;
        public TvLot[] lots;
    }
    /// <summary>A lot on the land channel. status: owned (location is its map), sale (price unlocks it), next (up for the coming auction), auction (price is the opening bid) or taken.</summary>
    [Serializable] public sealed class TvLot
    {
        public string id, lotId, name, place, info, status, owner, location, map;
        public int x, y, width, height, soilTiles, price;
        /// <summary>The owner is an NPC (its id): the lot is offered again some time later.</summary>
        public bool ownerIsNpc;
    }
    [Serializable] public sealed class AuctionNpc
    {
        public string id, personality, mood, line;
        public bool quit, leading;
        public int lineTurn;
    }
    [Serializable] public sealed class AuctionBid { public string bidder; public bool npc, you; public long amount; }
    [Serializable] public sealed class AuctionHistoryRow
    {
        public int round;
        public string parcelName, winner, endedUtc;
        public bool npc, you, sold, grand;
        public long price;
    }
    [Serializable] public sealed class AuctionHistory { public AuctionHistoryRow[] rows; }
    [Serializable] public sealed class AuctionHallResult
    {
        public int round;
        public string parcelName, winner;
        public long price;
        public bool sold, youWon, npc;
        public AuctionNpc[] npcs;
    }
    /// <summary>The live auction in the hall (GET /api/auction-hall). phase: scheduled, gathering, bidding or idle.</summary>
    [Serializable] public sealed class AuctionHallStatus
    {
        public int round, calls, extensionsLeft, extendSeconds, soilTiles, watchers;
        public string phase, parcelId, parcelName, place, info, highestBidder, cannotBidReason;
        public double secondsToOpen, secondsLeft;
        public long openingBid, highestBid, minimumBid, step, yourMoney;
        public bool youAreWinning, canBid, highestIsNpc;
        public AuctionBid[] bids;
        public AuctionNpc[] npcs;
        public AuctionHallResult lastResult;
    }
    [Serializable] private sealed class TvUnlockBody { public string requestId, lotId; public long expectedPrice; }
    [Serializable] private sealed class TvRequestBody { public string requestId; }
    [Serializable] private sealed class AuctionBidBody { public string requestId, parcelId; public long amount; public bool grand; }

    [Serializable] public sealed class LeaderRewardItem { public string itemId; public int amount; }
    [Serializable] public sealed class LeaderReward
    {
        public string day;
        public int rank;
        public LeaderRewardItem[] items;
        public bool fairy;
    }
    [Serializable] public sealed class LeaderRewardList { public LeaderReward[] rewards; }

    /// <summary>Prizes waiting for this farmer (a season's rare seeds).</summary>
    public IEnumerator GetLeaderRewards(Action<LeaderRewardList, string> done) =>
        Send("GET", "/api/game/leader-rewards", null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<LeaderRewardList>(json) : null, error));

    public IEnumerator ClaimLeaderRewards(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/leader-rewards/claim", new TvRequestBody { requestId = Guid.NewGuid().ToString() }, done);

    /// <param name="season">0-3, or -1 for the farmer's own; likewise <paramref name="league"/> 1-3 or 0.</param>
    public IEnumerator GetSeasonBoard(int season, int league, string view, Action<SeasonBoard, string> done) =>
        Send("GET", $"/api/tv/leaderboard?season={season}&league={league}&view={view}", null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<SeasonBoard>(json) : null, error));

    public IEnumerator GetTvLand(Action<TvLandStatus, string> done) =>
        Send("GET", "/api/tv/land", null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<TvLandStatus>(json) : null, error));

    /// <summary>Pays the one-time fee of a small lot.</summary>
    public IEnumerator UnlockTvLand(string lotId, long expectedPrice, Action<TvLandStatus, string> done) =>
        Send("POST", "/api/tv/land/unlock", new TvUnlockBody
            { requestId = Guid.NewGuid().ToString(), lotId = lotId, expectedPrice = expectedPrice }, (json, error) =>
            done(error == null ? JsonUtility.FromJson<TvLandStatus>(json) : null, error));

    [Serializable] public sealed class PlayerNotice { public string id, body; }
    [Serializable] public sealed class PlayerNoticeList { public PlayerNotice[] notices; }
    [Serializable] private sealed class ReadNoticesBody { public string[] ids; }

    /// <summary>Letters from the server not read yet (an auction won, a season's prize).</summary>
    public IEnumerator GetNotices(Action<PlayerNoticeList, string> done) =>
        Send("GET", "/api/notices", null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<PlayerNoticeList>(json) : null, error));

    public IEnumerator ReadNotice(string id) =>
        Send("POST", "/api/notices/read", new ReadNoticesBody { ids = new[] { id } }, (_, _) => { });

    public IEnumerator GetAuctionHistory(Action<AuctionHistory, string> done) =>
        Send("GET", "/api/auction-hall/history", null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<AuctionHistory>(json) : null, error));

    /// <param name="grand">The farmer's own autumn auction instead of the shared one.</param>
    public IEnumerator GetAuctionHall(bool grand, Action<AuctionHallStatus, string> done) =>
        Send("GET", grand ? "/api/auction-hall?grand=true" : "/api/auction-hall", null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<AuctionHallStatus>(json) : null, error));

    public IEnumerator BidAuctionHall(string parcelId, long amount, bool grand, Action<AuctionHallStatus, string> done) =>
        Send("POST", "/api/auction-hall/bid", new AuctionBidBody
            { requestId = Guid.NewGuid().ToString(), parcelId = parcelId, amount = amount, grand = grand }, (json, error) =>
            done(error == null ? JsonUtility.FromJson<AuctionHallStatus>(json) : null, error));

    // ── Admin test tools (server only answers accounts listed in Admin:Usernames) ──
    [Serializable] internal sealed class AdminCheckpointInfo { public string name, createdUtc; public int gameDay; }
    [Serializable] internal sealed class AdminStatus { public bool admin; public AdminCheckpointInfo[] checkpoints; }
    /// <summary>One entry of /api/catalog/items (ItemDefinition).</summary>
    [Serializable] internal sealed class CatalogItem
    {
        public string id, name, category;
        public int maxStack;
        public int buyPrice, sellPrice, edibility;
        public bool isDrink, canShip, isTool;
        /// <summary>Data/ObjectInformation category number (-75 vegetable, ...), 0 when absent.</summary>
        public int objectCategory;
        /// <summary>Data/Objects index of a named item ("parsnip" is 24), or -1.</summary>
        public int objectIndex = -1;
    }

    [Serializable] private sealed class CatalogItemList { public CatalogItem[] items; }

    /// <summary>The server's whole item catalog (the endpoint returns a bare JSON array).</summary>
    internal IEnumerator LoadCatalogItems(Action<CatalogItem[], string> done) =>
        Send("GET", "/api/catalog/items", null, (json, error) =>
        {
            if (error != null) { done(null, error); return; }
            try { done(JsonUtility.FromJson<CatalogItemList>("{\"items\":" + json + "}")?.items, null); }
            catch (Exception exception) { done(null, exception.Message); }
        });

    [Serializable] internal sealed class AdminBody
    {
        public string requestId, itemId, npc, id, name;
        public long amount;
        public int day, weather, points, area, skill, level, floor, x, y;
        public bool tomorrow, done;
    }

    internal IEnumerator GetAdminStatus(Action<AdminStatus, string> done) =>
        Send("GET", "/api/admin/status", null, (json, error) =>
            done(error == null ? JsonUtility.FromJson<AdminStatus>(json) : null, error));

    /// <summary>Admin command that returns the changed game snapshot.</summary>
    internal IEnumerator AdminState(string command, AdminBody body, Action<OnlineGameSnapshot, string> done)
    {
        body.requestId ??= Guid.NewGuid().ToString();
        return SendState("/api/admin/" + command, body, done);
    }

    /// <summary>Admin command without a snapshot (checkpoints, reset).</summary>
    internal IEnumerator AdminCommand(string command, AdminBody body, Action<string> done) =>
        Send("POST", "/api/admin/" + command, body, (_, error) => done(error));

    private IEnumerator SendState(string path, object body, Action<OnlineGameSnapshot, string> done) =>
        Send("POST", path, body, (json, error) =>
            done(error == null ? JsonUtility.FromJson<OnlineGameSnapshot>(json) : null, error));

    public IEnumerator Logout(Action done)
    {
        if (IsSignedIn) yield return Send("POST", "/api/auth/logout", null, (_, _) => { });
        token = null;
        UserName = null;
        Farmer = null;
        OnlinePlayers = 0;
        done();
    }

    private void SetAuth(string json)
    {
        var result = JsonConvert.DeserializeObject<AuthResult>(json);
        token = result.token;
        UserName = result.username;
        Farmer = result.farmer;
        IsServerConnected = false;
        ConnectionError = null;
    }

    [Serializable] private sealed class ChestCreateBody
    {
        public string requestId, name, location;
        public int tileX, tileY;
    }
    [Serializable] private sealed class ChestPlaceBody
    {
        public string requestId, location;
        public int tileX, tileY;
    }
    [Serializable] private sealed class TransferBody
    {
        public string requestId, sourceChestId, targetChestId;
        public int sourceSlot, targetSlot, amount;
    }
    [Serializable] private sealed class ShiftToolbarBody { public string requestId; public bool right; }
    [Serializable] private sealed class EmoteFavoriteBody { public string requestId; public int index; public string emote; }
    [Serializable] private sealed class SwapSlotsBody
    {
        public string requestId;
        public int fromSlot, toSlot;
    }
    [Serializable] private sealed class DiscardItemBody
    {
        public string requestId, itemId;
        public int slot;
    }
    [Serializable] private sealed class CraftBody
    {
        public string requestId, recipeName;
    }
    [Serializable] private sealed class CollectResourceBody
    {
        public string requestId, location, itemId;
        public int tileX, tileY, amount, visit;
    }
    [Serializable] private sealed class ClearNaturalResourceBody
    {
        public string requestId, location, kind, tool;
        public int tileX, tileY;
        public bool stump;
    }
    [Serializable] private sealed class PlantFarmCropBody
    {
        public string requestId, seedItemId;
        public int tileX, tileY, seedSlot;
    }
    [Serializable] private sealed class WaterFarmCropBody
    {
        public string requestId;
        public int tileX, tileY;
    }
    [Serializable] private sealed class FarmTileBody { public int tileX, tileY; }
    [Serializable] private sealed class FarmAreaBody
    {
        public string requestId;
        public int power;
        public FarmTileBody[] tiles;
    }
    [Serializable] private sealed class FarmSoilBody
    {
        public string requestId;
        public int tileX, tileY;
        public bool clear;
    }
    [Serializable] private sealed class HarvestFarmCropBody
    {
        public string requestId;
        public int tileX, tileY;
    }
    [Serializable] private sealed class NpcGiftBody
    {
        public string requestId, npcName, itemId;
        public int slot;
    }
    [Serializable] private sealed class BuyBody { public string requestId, itemId, shop; public int amount; public bool fromShelf; }
    [Serializable] private sealed class RequestBody { public string requestId; }
    [Serializable] private sealed class SellBody { public string requestId, itemId, shop; public int slot, amount; }
    [Serializable] private sealed class ConsumeFoodBody { public string requestId, itemId; public int slot; }
    [Serializable] private sealed class CatchFishBody { public string requestId, attemptId; public int size; public bool perfect, treasureCaught; }
    [Serializable] private sealed class BusTicketBody { public string requestId; }

    internal IEnumerator BuyBusTicket(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/bus/ticket", new BusTicketBody { requestId = Guid.NewGuid().ToString() }, done);

    [Serializable] private sealed class EquipBody { public string requestId, slot; public int fromSlot; }

    public IEnumerator Equip(string slot, int fromSlot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/equip", new EquipBody { requestId = Guid.NewGuid().ToString(), slot = slot, fromSlot = fromSlot }, done);

    [Serializable] private sealed class AttachGearBody { public string requestId; public int slot; }
    [Serializable] private sealed class DetachGearBody { public string requestId, part; }

    public IEnumerator AttachFishingGear(int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/fish/attach", new AttachGearBody { requestId = Guid.NewGuid().ToString(), slot = slot }, done);

    public IEnumerator DetachFishingGear(string part, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/fish/detach", new DetachGearBody { requestId = Guid.NewGuid().ToString(), part = part }, done);

    [Serializable] private sealed class FishingTreasureBody { public string requestId, attemptId; public int clearWaterDistance; }

    public IEnumerator OpenFishingTreasure(string attemptId, int clearWaterDistance,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/fish/treasure", new FishingTreasureBody
        {
            requestId = Guid.NewGuid().ToString(), attemptId = attemptId, clearWaterDistance = clearWaterDistance
        }, done);

    public IEnumerator SaveSession(OnlinePlayerSession session, Action<OnlineSessionSaved, string> done) =>
        Send("POST", "/api/game/session", session, (json, error) => done?.Invoke(
            error == null && !string.IsNullOrEmpty(json) ? JsonUtility.FromJson<OnlineSessionSaved>(json) : null, error));

    /// <summary>
    /// Last-chance save while the application is closing, when coroutines no longer run.
    /// UnityWebRequest progresses natively, so waiting on the main thread is safe here.
    /// </summary>
    public bool SaveSessionBlocking(OnlinePlayerSession session, float timeoutSeconds)
    {
        if (!IsSignedIn || string.IsNullOrEmpty(baseUrl) || session == null) return false;
        using var request = new UnityWebRequest(baseUrl + "/api/game/session", "POST");
        request.downloadHandler = new DownloadHandlerBuffer();
        request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(session)));
        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader("Authorization", "Bearer " + token);
        request.timeout = Mathf.Max(1, Mathf.CeilToInt(timeoutSeconds));
        var operation = request.SendWebRequest();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!operation.isDone && watch.Elapsed.TotalSeconds < timeoutSeconds)
            System.Threading.Thread.Sleep(10);
        return operation.isDone && request.result == UnityWebRequest.Result.Success;
    }

    /// <summary>Every API reply is a JSON object or array, or empty (plain "OK").</summary>
    private static bool LooksLikeJson(string text)
    {
        if (string.IsNullOrEmpty(text)) return true;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c) || c == (char)0xFEFF) continue;
            return c == '{' || c == '[';
        }
        return true;
    }

    private IEnumerator Send(string method, string path, object body, Action<string, string> done)
    {
        if (string.IsNullOrEmpty(baseUrl)) { done(null, "Chưa cấu hình địa chỉ máy chủ."); yield break; }
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri address) ||
            (address.Scheme != Uri.UriSchemeHttps &&
             !(address.Scheme == Uri.UriSchemeHttp && address.IsLoopback)))
        {
            done(null, "Máy chủ từ xa phải dùng HTTPS.");
            yield break;
        }
        using (var request = new UnityWebRequest(baseUrl + path, method))
        {
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = 15;
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(body)));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            string sentToken = IsSignedIn ? token : null;
            if (sentToken != null) request.SetRequestHeader("Authorization", "Bearer " + sentToken);
            RequestRateMonitor.Sent(path);
            yield return request.SendWebRequest();
            if (request.responseCode == 429) RequestRateMonitor.RateLimited(path);
            if (request.result == UnityWebRequest.Result.Success)
            {
                string text = request.downloadHandler.text;
                // A proxy or Wi-Fi login page can answer 200 with HTML: parsing it would throw inside the
                // caller's callback, which then never runs and leaves its "request pending" flag stuck.
                if (!LooksLikeJson(text))
                {
                    done(null, ApiErrorCodes.Tag("Máy chủ trả lời không đúng định dạng. Hãy kiểm tra kết nối mạng.",
                        ApiErrorCodes.Offline));
                    yield break;
                }
                done(text, null);
                yield break;
            }
            string message = null, code = null;
            try
            {
                var reply = JsonUtility.FromJson<ApiError>(request.downloadHandler.text);
                message = reply?.error;
                code = reply?.code;
            }
            catch (Exception) { }
            bool isAuthCall = path == "/api/auth/login" || path == "/api/auth/register";
            if (request.responseCode == 429 && isAuthCall)
                // The server names a longer wait when this account is locked after wrong passwords.
                message = string.IsNullOrEmpty(message) ? "Thử quá nhiều lần. Hãy thử lại sau một phút." : message;
            else if (request.responseCode == 401 && path == "/api/auth/login")
                message = "Sai tên đăng nhập hoặc mật khẩu.";
            else if (request.responseCode == 401)
            {
                message = SessionExpiredMessage;
                code = ApiErrorCodes.SessionExpired;
                // Only the token this request carried is known dead: a late reply from before a
                // logout/login must not sign out the account that is signed in now.
                if (sentToken != null && token == sentToken)
                {
                    token = null;
                    UserName = null;
                    Farmer = null;
                }
            }
            if (string.IsNullOrEmpty(message))
            {
                message = request.responseCode == 0 ? "Không kết nối được máy chủ trò chơi (" + baseUrl + ")." :
                          request.responseCode == 429 ? "Bạn thao tác quá nhanh, hãy thử lại sau giây lát." :
                          "Máy chủ gặp lỗi (" + request.responseCode + ").";
                if (request.responseCode == 0) code = ApiErrorCodes.Offline;
            }
            done(null, ApiErrorCodes.Tag(message, code));
        }
    }

    [Serializable]
    public sealed class WorldSessionResult
    {
        public bool isActive;
        public string relayJoinCode;
        public string serverHost;
        public int serverPort;
        public string serverName;
        public int maxPlayers;
    }

    public IEnumerator GetWorldSession(Action<WorldSessionResult, string> done)
    {
        yield return Send("GET", "/api/world/session", null, (json, error) =>
        {
            if (error != null) { done?.Invoke(null, error); return; }
            try
            {
                var result = JsonUtility.FromJson<WorldSessionResult>(json);
                done?.Invoke(result, null);
            }
            catch (Exception ex)
            {
                done?.Invoke(null, ex.Message);
            }
        });
    }

    [Serializable]
    public sealed class SyncPlayerBody
    {
        public float X, Y, FacingX, FacingY;
        public string Location;
        public bool InCutscene;
        public string HeldItemId;
        public int ActionSeq;
        public string ActionName;
        public float ActionFacingX, ActionFacingY;
        public string ActionItemId;
        public bool Riding;
        public string HorseHat;
        // How the farmer looks and stands: FarmerRenderer and Farmer.running, the pose held (PlayerAnimationController.HeldPose).
        public string Hat, Boots, LeftRing, RightRing;
        public int RodLevel;
        public string Pose;
        public float PoseX, PoseY;
        public bool Walking, Slowed;
    }

    [Serializable]
    public sealed class RemotePlayerDto
    {
        public string userId;
        /// <summary>The farmer's name (unique); login names are never sent to other players.</summary>
        public string name;
        public float x;
        public float y;
        public float facingX;
        public float facingY;
        public string location;
        public CreatedFarmer farmer;
        public string heldItemId;
        public int actionSeq;
        public string actionName;
        public float actionFacingX;
        public float actionFacingY;
        /// <summary>The item the action used (the food eaten), or empty.</summary>
        public string actionItemId;
        /// <summary>Riding their horse (Farmer.mount), and the horse's hat.</summary>
        public bool riding;
        public string horseHat;
        public string hat, boots;
        /// <summary>The rings worn that shine (Ring.onEquip's lights), or empty.</summary>
        public string leftRing, rightRing;
        public int rodLevel;
        /// <summary>The pose held, with the bobber's place or the slingshot's aim.</summary>
        public string pose;
        public float poseX, poseY;
        /// <summary>Not running; and out of energy, so tools swing half as fast.</summary>
        public bool walking, slowed;
        /// <summary>A rewarded place on a season board (1 = best, 0 without one) and the title of a diamond season, for the name tag.</summary>
        public int rank;
        public string title;
    }

    /// <summary>A farmer-to-farmer gift; <c>other*</c> is the sender (incoming) or receiver (outgoing).</summary>
    [Serializable]
    public sealed class FarmerGiftDto
    {
        public string id;
        public string otherUserId;
        public string otherName;
        public string itemId;
        public string status;
        public string message;
        public bool IsPresent => !string.IsNullOrEmpty(id);
    }

    [Serializable]
    public sealed class WorldPresenceResponse
    {
        public string serverTimeUtc;
        public RemotePlayerDto[] players;
        public FarmerGiftDto incomingGift;
        public FarmerGiftDto outgoingGift;
        /// <summary>This farmer's own place and title, for their own name tag; 0 and empty without.</summary>
        public int yourRank;
        public string yourTitle;
        /// <summary>Other farmers' horses left on this map (HorseWorld).</summary>
        public ParkedHorseDto[] horses;
        /// <summary>Messages for everyone (Multiplayer.globalChatInfoMessage).</summary>
        public AnnouncementDto[] announcements;
    }

    [Serializable]
    public sealed class ParkedHorseDto
    {
        public string ownerId, name, location, hat;
        public float x, y;
        public int facing;
    }

    [Serializable]
    public sealed class AnnouncementDto
    {
        public long id;
        public string text;
    }

    public IEnumerator SyncWorldPresence(float x, float y, float facingX, float facingY, string location, Action<WorldPresenceResponse, string> done)
    {
        var body = new SyncPlayerBody
        {
            X = x,
            Y = y,
            FacingX = facingX,
            FacingY = facingY,
            Location = location,
            // A farmer in their own cutscene is hidden from everyone else.
            InCutscene = WorldMultiplayerManager.IsLocalCutscenePlaying
        };
        AddLocalAction(body);
        yield return Send("POST", "/api/world/presence/sync", body, (json, error) =>
        {
            if (error != null) { done?.Invoke(null, error); return; }
            try
            {
                var response = JsonUtility.FromJson<WorldPresenceResponse>(json);
                done?.Invoke(response, null);
            }
            catch (Exception ex)
            {
                done?.Invoke(null, ex.Message);
            }
        });
    }

    /// <summary>What the local farmer holds and their latest action, for other clients to replay.</summary>
    private static void AddLocalAction(SyncPlayerBody body)
    {
        CharacterMotor farmer = LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
        if (farmer == null) return;
        var bag = farmer.GetComponent<PlayerInventory>();
        InventorySlot held = bag != null ? bag.SelectedItem : null;
        if (held != null && held.amount > 0 && held.itemData != null) body.HeldItemId = held.itemData.itemId;
        HorseRider.FillPresence(farmer, out body.Riding, out body.HorseHat);
        if (farmer.TryGetComponent(out PlayerAppearance look)) (body.Hat, body.Boots, body.RodLevel) = (look.HatId, look.BootsId, look.RodLevel);
        OnlineEquipment worn = farmer.TryGetComponent(out OnlineGameState state) ? state.Snapshot?.equipment : null;
        body.LeftRing = WorldLightingController.LightRingId(worn?.leftRing) != 0 ? worn.leftRing : null;
        body.RightRing = WorldLightingController.LightRingId(worn?.rightRing) != 0 ? worn.rightRing : null;
        body.Walking = !farmer.Running;
        var animation = farmer.GetComponent<PlayerAnimationController>();
        if (animation == null) return;
        body.Pose = animation.HeldPose;
        (body.PoseX, body.PoseY) = (animation.HeldPoint.x, animation.HeldPoint.y);
        body.Slowed = animation.SwingsSlowly;
        if (animation.ActionSequence == 0) return;
        body.ActionSeq = animation.ActionSequence;
        body.ActionName = animation.LastAction.ToString();
        body.ActionFacingX = animation.LastActionFacing.x;
        body.ActionFacingY = animation.LastActionFacing.y;
        body.ActionItemId = animation.LastActionItemId;
    }

    [Serializable] private sealed class FarmerGiftOfferBody
    {
        public string ReceiverId;
        public int Slot;
        public string ItemId;
    }
    [Serializable] private sealed class FarmerGiftOfferResult { public string proposalId; }
    [Serializable] private sealed class FarmerGiftRespondBody
    {
        public string ProposalId;
        public bool Accept;
    }

    /// <summary>Offers one item from a bag slot to a nearby farmer; returns the offer id.</summary>
    internal IEnumerator OfferFarmerGift(string receiverId, int slot, string itemId, Action<string, string> done) =>
        Send("POST", "/api/world/gift/offer",
            new FarmerGiftOfferBody { ReceiverId = receiverId, Slot = slot, ItemId = itemId },
            (json, error) => done(error == null ? JsonUtility.FromJson<FarmerGiftOfferResult>(json)?.proposalId : null, error));

    /// <summary>Answers an incoming gift; an accepted gift returns the receiver's new state.</summary>
    internal IEnumerator RespondFarmerGift(string proposalId, bool accept, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/world/gift/respond", new FarmerGiftRespondBody { ProposalId = proposalId, Accept = accept }, done);

    internal IEnumerator CancelFarmerGift(Action<string> done) =>
        Send("POST", "/api/world/gift/cancel", null, (_, error) => done(error));

    public IEnumerator LeaveWorld(Action<string> done = null)
    {
        yield return Send("POST", "/api/world/presence/leave", null, (json, error) => done?.Invoke(error));
    }
}
