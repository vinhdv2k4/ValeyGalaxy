using System;

/// <summary>Where the player left the game on the current server day (see /api/game/session).</summary>
[Serializable]
public sealed class OnlinePlayerSession
{
    public int day;
    public string location;
    public float x, y, facingX, facingY;
    public int time, stamina, health;
    /// <summary>Farmer.exhausted: tomorrow starts at half energy even if something was eaten since.</summary>
    public bool exhausted;
    /// <summary>Real milliseconds of the day played: the clock, and the counter before the day can be slept through.</summary>
    public long dayMs;
    /// <summary>This start of the game (a GUID): the server counts no time between two of them.</summary>
    public string run;
    /// <summary>Energy already gained today by lying in bed.</summary>
    public int restEnergy;

    // JsonUtility always creates nested objects, so an absent session arrives with day 0.
    public bool IsFor(int gameDay) => day > 0 && day == gameDay && !string.IsNullOrEmpty(location);
}

/// <summary>The clock as the server keeps it, answered to every saved session.</summary>
[Serializable]
public sealed class OnlineSessionSaved
{
    public long dayMs;
    public int restEnergy;
}

/// <summary>The day's numbers from the server's balance.json (GameRules).</summary>
[Serializable]
public sealed class OnlineGameRules
{
    public int secondsPerDay = 900, secondsToSleep = 600, restEnergyPerDay = 100;
    public float restEnergyPerSecond = 0.5f;
}

/// <summary>Farm rent the server took overnight on <see cref="day"/> (day 0 when nothing was taken).</summary>
[Serializable]
public sealed class OnlineRentCharge
{
    public int day;
    public long billed, paid, stillOwed;
    /// <summary>Percent off this bill, won on a season board.</summary>
    public int discount;
}

/// <summary>Gold lost passing out away from home, charged on the morning of <see cref="day"/>.</summary>
[Serializable]
public sealed class OnlinePassOutCharge
{
    public int day;
    public long goldLost;
    public string location;
}

/// <summary>An unread letter about passing out (mail "passedOut1" to "passedOut4"), of the morning it came.</summary>
[Serializable]
public sealed class OnlinePassOutLetter
{
    public int day;
    public string mail;
    public long goldLost;
}

[Serializable]
public sealed class OnlineFairyVisit
{
    public int day, crops, tileX, tileY;
}

/// <summary>A random night event: "fairy", "witch", "meteorite", "owl" or "capsule" (Secrets.cs).</summary>
[Serializable]
public sealed class OnlineFarmEvent
{
    public int day, tileX, tileY;
    public string kind;
}

/// <summary>The last trash can looked into: the find (null: nothing), its kind and who saw it.</summary>
[Serializable]
public sealed class OnlineTrashFind
{
    public int day, can;
    public string itemId, kind, witness, witnessAge;
}

[Serializable]
public sealed class OnlineMonsterKillCount
{
    public string name;
    public int count;
}

[Serializable]
public sealed class OnlineMinePlatformCount
{
    public int floor, left;
}

[Serializable]
public sealed class OnlineArtifactDig
{
    public string itemId;
    public int amount;
}

[Serializable]
public sealed class OnlineArtifactSpot
{
    public string location;
    public int x, y;
}

/// <summary>"quest23" (see Gunther) or "quest24" (donate a piece), and the day it began.</summary>
[Serializable]
public sealed class OnlineMuseumQuest
{
    public string quest;
    public int day;
}

[Serializable]
public sealed class OnlineMuseumPlacement
{
    public int piece, x, y;
}

/// <summary>A museum reward waiting at Gunther's: an item (and how many), a recipe or a flag.</summary>
[Serializable]
public sealed class OnlineMuseumReward
{
    public string key, itemId, recipe, flag;
    public int amount;
}

/// <summary>The night's Community Center repair, shown before waking on <c>day</c>.</summary>
[Serializable]
public sealed class OnlineNightEvent
{
    public int day;
    public string scene;
    public bool joja;
    /// <summary>Every repair shown tonight, in order (scene is the first).</summary>
    public string[] scenes;
}

[Serializable]
public sealed class OnlineGameSnapshot
{
    public OnlineGameRules rules;
    public OnlinePlayerSession session;
    /// <summary>Farmer.millisecondsPlayed; only in the state read when the game is loaded.</summary>
    public long playedMs;
    public long money;
    public long totalEarnings;
    public long rentDebt;
    public OnlineRentCharge rentCharge;
    public OnlinePassOutCharge passOutCharge;
    public OnlinePassOutLetter[] passOutLetters;
    public int bagSize;
    public int farmTileLimit;
    public int version;
    public OnlineStack[] inventory;
    public OnlineChest[] chests;
    public OnlineShippingEntry[] shipping;
    /// <summary>The stack the bin's menu offers back; JsonUtility turns null into an empty entry.</summary>
    public OnlineShippingEntry lastShipped;
    internal OnlineShippingEntry LastShipped =>
        lastShipped != null && lastShipped.amount > 0 && !string.IsNullOrEmpty(lastShipped.itemId) ? lastShipped : null;
    public string[] shippableItems;
    /// <summary>What the bag's stacks that can be shipped fetch today.</summary>
    public OnlineBagPrice[] bagPrices;
    /// <summary>The gold of the day that ended last (day 0: none yet).</summary>
    public OnlineDaySummary daySummary;
    public int gameDay;
    public int deepestMineFloor;
    /// <summary>Stardrops eaten from the bag; each is +34 maximum energy (the mine's is counted apart).</summary>
    public int stardropsEaten;
    /// <summary>The crop fairy's last night visit (won on the leaderboard); day 0 when she never came.</summary>
    public OnlineFairyVisit fairyVisit;
    public OnlineNightEvent nightEvent;
    /// <summary>The last random night event (Utility.pickFarmEvent), played before waking on its morning.</summary>
    public OnlineFarmEvent farmEvent;
    public OnlineTrashFind trashFind;
    /// <summary>Trash cans looked into today, one bit per can.</summary>
    public int trashChecked;
    /// <summary>One-time secrets already found ("galaxySword", "CF_Statue").</summary>
    public string[] secretFlags;
    internal bool HasFlag(string flag) => secretFlags != null && Array.IndexOf(secretFlags, flag) >= 0 || milestones?.HasSeen(flag) == true;
    /// <summary>NetWorldState.TrashBearIndex: how many things the bear was given (4: all), and what he wants now ("" for nothing).</summary>
    public int trashBear;
    public string trashBearWants;
    /// <summary>Museum pieces donated (object indices), in the order given.</summary>
    public int[] museumDonations;
    /// <summary>Museum rewards earned and waiting at Gunther's counter, in the order his menu shows them.</summary>
    public OnlineMuseumReward[] museumRewards;
    /// <summary>The museum's quest in the journal; no name when there is none.</summary>
    public OnlineMuseumQuest museumQuest;
    /// <summary>The museum table (map tile) each donated piece stands on.</summary>
    public OnlineMuseumPlacement[] museumPlacements;
    /// <summary>Artifacts and minerals ever found (object indices), for the collections page.</summary>
    public int[] artifactsFound, mineralsFound;
    /// <summary>How many of each museum piece were found, and the longest of each fish in inches (0: not known).</summary>
    public OnlineCollectionCount[] piecesFound, fishSizes;
    /// <summary>Lost books in the library (0-21).</summary>
    public int lostBooksFound;
    public OnlineFarmWeather weather;
    public int[] skillExperience;
    public int[] skillLevels;
    public int[] achievements;
    public OnlineCollectionCount[] itemsShipped;
    public OnlineCollectionCount[] fishCaught;
    public int houseUpgradeDay;
    /// <summary>Farmer.houseUpgradeLevel today (0-3), see FarmHouseLevels.</summary>
    public int houseLevel;
    public OnlineToolUpgrade toolUpgrade;
    /// <summary>Farmer.itemsLostLastDeath: what Marlon can sell back (one of them).</summary>
    public OnlineStack[] itemsLostLastDeath;
    /// <summary>The item bought back from Marlon, in the mailbox from readyDay.</summary>
    public OnlineRecoveredItem recoveredItem;
    public OnlineGeodeReward geodeReward;
    public OnlineGiftReaction giftReaction;
    /// <summary>Grandpa's keepsake handed over by this talk (GrandpaStory); npc is empty otherwise.</summary>
    public OnlineKeepsakeOffer keepsakeOffer;
    public string[] grandpaKeepsakes;
    public string[] grandpaKeepsakesRequired;
    /// <summary>"good" or "bad" once the final choice is made.</summary>
    public string grandpaEnding;
    public OnlineFishingTreasure fishingTreasure;
    /// <summary>Set on a fish catch response: the landed fish (itemId empty otherwise).</summary>
    public OnlineFishCatch fishCatch;
    /// <summary>Set on a harvest response: the luck roll doubled the crop (Crop.harvest plays "dwoop").</summary>
    public bool harvestDoubled;
    public OnlineQuestLog quests;
    /// <summary>Farmer.GetEmoteFavorites: the emote menu's eight.</summary>
    public string[] emoteFavorites;
    public OnlineSpecialOrders orders;
    /// <summary>What the quest letter just opened had in it.</summary>
    public OnlineStack letterGift;
    public OnlineQuestTurnIn questTurnIn;
    public OnlineFishingRod fishingRod;
    // Đạn trong túi chạc ná, và những món trong túi đồ nạp được (server quyết định).
    public OnlineStack slingshotAmmo;
    public string[] loadableAmmo;

    /// <summary>Đạn đang nạp, hoặc null (JsonUtility tạo object rỗng thay cho null).</summary>
    internal OnlineStack LoadedAmmo => slingshotAmmo != null && slingshotAmmo.amount > 0 &&
        !string.IsNullOrEmpty(slingshotAmmo.itemId) ? slingshotAmmo : null;

    internal bool CanLoadAmmo(string itemId) =>
        itemId != null && loadableAmmo != null && System.Array.IndexOf(loadableAmmo, itemId) >= 0;
    public OnlineEquipment equipment;
    /// <summary>Farmer.DailyLuck for today, decided by the server.</summary>
    public float dailyLuck;
    /// <summary>Today's strikes of a storm, for the flashes and bolts (LightningFlashView).</summary>
    public OnlineLightningStrike[] lightningStrikes;
    /// <summary>The train that comes today; without cars when none does.</summary>
    public OnlineTrain train;
    /// <summary>Game1.currentSongIndex: which of the season's three songs plays today (0 when the server does not say).</summary>
    public int songIndex;
    public OnlineNaturalResource[] naturalResources;
    /// <summary>Debris the server spawned on the farm at the start of a month (Farm.spawnWeedsAndStones).</summary>
    public OnlineFarmDebris[] farmDebris;
    /// <summary>The morning the spreading weeds destroyed something on the farm.</summary>
    public int weedsDestroyedDay;
    public int[] claimedMineChests;
    public OnlineDailyEventStatus dailyEvents;
    public OnlineMilestoneStatus milestones;
    public OnlineDialogueStatus dialogue;
    public OnlineRanchHome[] ranchHomes;
    /// <summary>The land areas the farmer holds besides the starter farm, each a map of its own (LandAreaMap).</summary>
    public OnlineLandArea[] landAreas;
    /// <summary>The Stable's horse (exists false without a finished stable).</summary>
    public OnlineHorse horse;
    /// <summary>Every Fish Pond on the farm (FishPondView).</summary>
    public OnlineFishPond[] fishPonds;
    /// <summary>Willy's FullCrabPond line (and a Pearl) is waiting.</summary>
    public bool fullCrabPondPending;
    public OnlineRanchAnimal[] ranchAnimals;
    /// <summary>A barn baby born overnight that still needs a name (AnimalBirthPrompt); null when none.</summary>
    public OnlineRanchBirth pendingBirth;
    public OnlineRanchProduct[] ranchProducts;
    public int piecesOfHay, hayCapacity;
    public OnlinePlacedObject[] placedObjects;
    public OnlineFruitTree[] fruitTrees;
    public OnlineFruitTreeDrop[] fruitTreeDrops;
    /// <summary>The morning a fruit tree could not grow, naming its fruit (FruitTree_Warning).</summary>
    public OnlineFruitTreeWarning fruitTreeWarning;
    public OnlineFarmPests farmPests;
    public int trashCanLevel;
    /// <summary>LevelUpMenu professions chosen (skill * 6 + choice), kept on the server.</summary>
    public int[] professions;
    /// <summary>Today's picked forage, as "day/location/x/y".</summary>
    public string[] foragePicked;
    /// <summary>The artifact spots in the ground (map tiles).</summary>
    public OnlineArtifactSpot[] artifactSpots;
    /// <summary>Tiles hoed today off the farm ("day/location/x/y").</summary>
    public string[] groundHoed;
    /// <summary>What the mine barrel, hoed mine tile or floor item of this request gave.</summary>
    public OnlineArtifactDig[] mineFinds;
    /// <summary>Farmer.secretNotesSeen.</summary>
    public int[] secretNotes;
    public bool HasReadNote(int note) => secretNotes != null && Array.IndexOf(secretNotes, note) >= 0;
    /// <summary>The barrels left on each mine floor's platforms (permanentMineChanges).</summary>
    public OnlineMinePlatformCount[] minePlatformBarrels;
    /// <summary>Stats.specificMonstersKilled: the monsters killed by name (the Guild's slayer goals).</summary>
    public OnlineMonsterKillCount[] monstersKilled;

    public bool HasProfession(int id) => professions != null && Array.IndexOf(professions, id) >= 0;
    /// <summary>Farmer.newLevels: the level-up screens the next night shows, in the order gained.</summary>
    public OnlinePendingLevel[] newLevels;

    /// <summary>The skill's level now (Farmer.farmingLevel etc.: it counts from the moment it is reached).</summary>
    public int SkillLevel(int skill) => skillLevels != null && skill >= 0 && skill < skillLevels.Length ? skillLevels[skill] : 0;

    /// <summary>Whether (skill, level) still waits for its night screen.</summary>
    public bool IsLevelPending(int skill, int level)
    {
        if (newLevels == null) return false;
        foreach (var pending in newLevels)
            if (pending != null && pending.skill == skill && pending.level == level) return true;
        return false;
    }

    /// <summary>Farmer.getEffectiveSkillLevel: the level less the levels still waiting for the night.</summary>
    public int EffectiveSkillLevel(int skill)
    {
        int level = SkillLevel(skill);
        if (newLevels != null)
            foreach (var pending in newLevels)
                if (pending != null && pending.skill == skill) level--;
        return Math.Max(0, level);
    }

    /// <summary>
    /// The level whose recipes are known: each level's recipes come with its night screen; no recipe asks
    /// for 5 or 10 (see GameProgression.RecipeSkillLevel on the server).
    /// </summary>
    public int RecipeSkillLevel(int skill)
    {
        int level = SkillLevel(skill);
        if (newLevels != null)
            foreach (var pending in newLevels)
                if (pending != null && pending.skill == skill && pending.level != 5 && pending.level != 10 &&
                    pending.level <= level)
                    level = Math.Min(level, pending.level - 1);
        return level;
    }
    public OnlineBundleStatus bundles;
    public OnlineGuildPrice[] guildResale;
    public string[] learnedShopRecipes;
    /// <summary>The kitchen: known recipes, dishes cooked, the fridge (see FarmhouseKitchen).</summary>
    public OnlineCookingStatus cooking;
    /// <summary>Known crafting recipes, how many were made and the item on the cursor (see CraftingPageView).</summary>
    public OnlineCraftingStatus crafting;

    internal OnlineRanchHome RanchHomeById(string id) => ranchHomes == null || id == null ? null :
        Array.Find(ranchHomes, home => home.id == id);

    public bool HasClaimedMineChest(int floor) =>
        claimedMineChests != null && Array.IndexOf(claimedMineChests, floor) >= 0;

    // JsonUtility can materialize null JSON objects as empty inline instances.
    internal OnlineToolUpgrade ActiveToolUpgrade =>
        toolUpgrade != null && toolUpgrade.readyDay > 0 && !string.IsNullOrEmpty(toolUpgrade.itemId) ? toolUpgrade : null;
}

[Serializable]
public sealed class OnlineBundleStatus
{
    public OnlineBundleArea[] areas;
    public int[] pendingRewards;
    /// <summary>"canReadJunimoText": the Wizard has taught the farmer to read the notes.</summary>
    public bool canRead;
    public OnlineBundlePartial partial;
    public OnlineBundleArea missing;

    /// <summary>JunimoNoteMenu.partialDonationItem: what lies in one slot so far, or null.</summary>
    internal OnlineBundlePartial Partial => partial is { amount: > 0 } ? partial : null;
    /// <summary>The note in the abandoned JojaMart, or null while it cannot be reached.</summary>
    internal OnlineBundleArea Missing => missing?.bundles is { Length: > 0 } ? missing : null;

    internal OnlineBundleArea Area(int index) =>
        index == 6 ? Missing : Array.Find(areas ?? Array.Empty<OnlineBundleArea>(), room => room != null && room.area == index);
}

[Serializable]
public sealed class OnlineBundlePartial
{
    public int bundle, ingredient, amount;
}

[Serializable]
public sealed class OnlineBundleArea
{
    public int area;
    public string roomId, name;
    public OnlineBundle[] bundles;
    public bool complete;
    /// <summary>CommunityCenter.shouldNoteAppearInArea.</summary>
    public bool noteVisible;
}

[Serializable]
public sealed class OnlineBundle
{
    public int index;
    public string name, season;
    public int color, required;
    public string rewardId;
    public int rewardAmount, gold;
    public OnlineBundleIngredient[] ingredients;
    public bool complete;
}

[Serializable]
public sealed class OnlineBundleIngredient
{
    public string itemId;
    public int amount, quality;
    public bool done;
}

[Serializable]
public sealed class OnlineGuildPrice
{
    public string itemId;
    public int price;
}

[Serializable]
public sealed class OnlineFarmWeather
{
    public int today, tomorrow;
}

[Serializable]
public sealed class OnlineFarmDebris
{
    public int x, y, index, stage;
    public string kind;
    public bool stump;
}

[Serializable]
public sealed class OnlineNaturalResource
{
    public string location, kind;
    public int tileX, tileY, saplingDay, regrowDay;
    public bool stump;
}

[Serializable]
public sealed class OnlineMilestoneStatus
{
    public string[] seen;
    public int firstCopperDay, caveHarvestDay, candles;
    public string pet, petName, cave;
    // Pet.friendshipTowardFarmer (0-1000) and the day it was last petted.
    public int petFriendship, petLastPettedDay, petBowlWateredDay;
    // Pet.whichBreed (0-2): the breed chosen when the farmer was created.
    public int petBreed;
    // Mushrooms in the boxes and fruit on the floor of the farm cave.
    public OnlineCaveItem[] caveItems;
    public OnlineBundleRoom[] rooms;
    public OnlineMilestoneFriend[] friends;
    /// <summary>Flags that are only received in the morning (Farmer.mailForTomorrow).</summary>
    public string[] mailForTomorrow;
    /// <summary>Town.daysUntilCommunityUpgrade as the day Robin is done; 0 for none.</summary>
    public int communityUpgradeDay;
    /// <summary>Farmer.hasOrWillReceiveMail.</summary>
    public bool HasSeen(string id) => seen != null && Array.IndexOf(seen, id) >= 0;
    /// <summary>Utility.doesMasterPlayerHaveMailReceivedButNotMailForTomorrow.</summary>
    internal bool HasReceived(string id) => HasSeen(id) && (mailForTomorrow == null || Array.IndexOf(mailForTomorrow, id) < 0);
}

[Serializable]
public sealed class OnlineCaveItem
{
    public int x, y;
    public string itemId;
}

[Serializable]
public sealed class OnlineBundleRoom
{
    public string id, title;
    public bool done;
    /// <summary>The room's reward has arrived: the morning after it was restored.</summary>
    public bool rewardArrived;
}

[Serializable]
public sealed class OnlineMilestoneFriend
{
    public string npc;
    public int points;
}

[Serializable]
public sealed class OnlineDailyEventStatus
{
    public OnlineDailyEventStamp[] completed;
    public string secretRecipient;
    public string secretGiver;
    public int fairScore;
    /// <summary>Today's star tokens at the fair, and where the last wheel spin stopped (1 green, 2 orange).</summary>
    public int starTokens, wheelLanded;
    /// <summary>The Feast of the Winter Star gift from the secret gift-giver ("" before the exchange).</summary>
    public string secretGift;
    public int secretGiftAmount;
    /// <summary>This year's Luau soup score (Event.governorTaste), -1 before anything went in.</summary>
    public int luauScore = -1;
    /// <summary>What lies on the farmer's stand at the fair (FarmerTeam.grangeDisplay), slots 0-8.</summary>
    public OnlineStack[] grangeDisplay;
    /// <summary>The stand was judged and Lewis still has its star tokens.</summary>
    public bool grangePrizeWaits;

    public int CompletedOn(string key)
    {
        foreach (var stamp in completed ?? Array.Empty<OnlineDailyEventStamp>())
            if (stamp.key == key) return stamp.day;
        return 0;
    }
}

[Serializable]
public sealed class OnlineDailyEventStamp
{
    public string key;
    public int day;
}

[Serializable]
public sealed class OnlineToolUpgrade
{
    public string itemId;
    public int readyDay;
    public bool mailRead;
}

/// <summary>The farmer's rod: 0 Bamboo, 2 Fiberglass (bait), 3 Iridium (bait and tackle).</summary>
[Serializable]
public sealed class OnlineFishingRod
{
    public int upgradeLevel;
    public string bait, tackle;
    public int baitAmount, tackleUses;
    internal bool HoldsBait => upgradeLevel >= 2;
    internal bool HoldsTackle => upgradeLevel >= 3;
}

/// <summary>The landed fish (FishingRod.doPullFishFromWater / Farmer.caughtFish).</summary>
[Serializable]
public sealed class OnlineFishCatch
{
    public string itemId;
    public int size, quality, experience, amount;
    public bool newRecord;
}

/// <summary>An opened fishing chest: every stack it held; they are taken out through the chest menu.</summary>
[Serializable]
public sealed class OnlineFishingTreasure
{
    public OnlineTreasureItem[] items;
}

[Serializable]
public sealed class OnlineTreasureItem
{
    public string itemId;
    public int amount;
}

/// <summary>How the NPC took a gift (server NpcGiftTastes): 0 love, 2 like, 4 dislike, 6 hate, 8 neutral.</summary>
[Serializable]
public sealed class OnlineGiftReaction
{
    public string npc;
    public int taste;
    public int points;
    public string line;
    public bool birthday;
    // "gift", or "answer" to something that is not one; the Character.doEmote row; a HUD message.
    public string kind;
    public int emote;
    public string notice;
}

/// <summary>A villager at 8 hearts handing grandpa's keepsake over (received is false with a full bag).</summary>
[Serializable]
public sealed class OnlineKeepsakeOffer
{
    public string npc;
    public string itemId;
    public bool received;
}

[Serializable]
public sealed class OnlineGeodeReward
{
    public string itemId;
    public int amount;
}

[Serializable]
public sealed class OnlineCollectionCount
{
    public string itemId;
    public int amount;
}

/// <summary>One bag slot's price today; seasonPercent is 0 for goods whose price never moves.</summary>
[Serializable]
public sealed class OnlineBagPrice
{
    public int slot, price, stackPrice, seasonPercent;
    public float supplyDrop;
}

[Serializable]
public sealed class OnlineDaySummary
{
    public int day;
    public long income, expense, money;
    public OnlineDaySummaryLine[] lines;
}

[Serializable]
public sealed class OnlineDaySummaryLine
{
    public string reason;
    public long amount;
}

[Serializable]
public sealed class OnlineShippingEntry
{
    public string itemId;
    public int amount;
    public int unitPrice;
}

[Serializable]
public sealed class OnlineStack
{
    public int slot;
    public string itemId;
    public int amount;
}

[Serializable]
public sealed class OnlineChest
{
    public string id;
    public string name;
    public string location;
    public int tileX;
    public int tileY;
    /// <summary>Its place in the colour picker; 0 is bare wood.</summary>
    public int color;
    public OnlineStack[] slots;
}

/// <summary>An item bought back from Marlon; his letter brings it on <c>readyDay</c>.</summary>
[Serializable]
public sealed class OnlineRecoveredItem
{
    public string itemId;
    public int amount;
    public int readyDay;
}

/// <summary>A Farmer.newLevels entry: a skill (0-4) and the level reached.</summary>
[Serializable]
public sealed class OnlinePendingLevel
{
    public int skill;
    public int level;
}
