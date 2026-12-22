using System.Text.Json;

/// <summary>How an NPC feels about a gift (NPC.getGiftTasteForThisItem values).</summary>
public enum GiftTaste { Love = 0, Like = 2, Dislike = 4, Hate = 6, Neutral = 8 }

/// <summary>
/// The reaction to a gift: its taste, the friendship change and the NPC's line. Kind is "gift", or
/// "answer" for a reply to something that is not one (bouquets, the pendant, Krobus's first meeting);
/// Emote is the Character.doEmote row (0: none) and Notice a message shown over the world.
/// </summary>
public sealed record GiftReaction(string Npc, GiftTaste Taste, int Points, string Line, bool Birthday,
    string Kind = "gift", int Emote = 0, string? Notice = null);

/// <summary>
/// Port of NPC.getGiftTasteForThisItem and NPC.receiveGift. Tastes come from Data/NPCGiftTastes;
/// each object's category, type, edibility, price and context tags come from the game's
/// Data/Objects (object-gift-data.json), because the universal and personal lists name whole
/// categories (-75 vegetables, -2 gems...) as well as single items.
/// </summary>
public static class NpcGiftTastes
{
    private static readonly Lazy<Dictionary<string, string>> Data = new(() =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ContentPath("NPCGiftTastes.json")))
            ?? throw new InvalidDataException("NPC gift tastes are missing."));

    // Data/NPCDispositions birthdays: (season 0-3, day of month).
    private static readonly Dictionary<string, (int Season, int Day)> Birthdays = new(StringComparer.Ordinal)
    {
        ["Kent"] = (0, 4), ["Lewis"] = (0, 7), ["Vincent"] = (0, 10), ["Haley"] = (0, 14), ["Pam"] = (0, 18),
        ["Shane"] = (0, 20), ["Pierre"] = (0, 26), ["Emily"] = (0, 27),
        ["Jas"] = (1, 4), ["Gus"] = (1, 8), ["Maru"] = (1, 10), ["Alex"] = (1, 13), ["Sam"] = (1, 17),
        ["Demetrius"] = (1, 19), ["Dwarf"] = (1, 22), ["Willy"] = (1, 24), ["Leo"] = (1, 26),
        ["Penny"] = (2, 2), ["Elliott"] = (2, 5), ["Jodi"] = (2, 11), ["Abigail"] = (2, 13), ["Sandy"] = (2, 15),
        ["Marnie"] = (2, 18), ["Robin"] = (2, 21), ["George"] = (2, 24),
        ["Krobus"] = (3, 1), ["Linus"] = (3, 3), ["Caroline"] = (3, 7), ["Sebastian"] = (3, 10),
        ["Harvey"] = (3, 14), ["Wizard"] = (3, 17), ["Evelyn"] = (3, 20), ["Leah"] = (3, 23), ["Clint"] = (3, 26)
    };

    private static string ContentPath(string file)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", file);
        return File.Exists(path) ? path : Path.Combine(AppContext.BaseDirectory, file);
    }

    /// <summary>Every villager who can be befriended.</summary>
    public static IEnumerable<string> KnownNpcs => Data.Value.Keys.Where(IsKnownNpc);

    public static bool IsKnownNpc(string name) => Data.Value.ContainsKey(name) &&
        !name.StartsWith("Universal_", StringComparison.Ordinal);

    /// <summary>The farmer brought this gift on the NPC's birthday (season and day of month).</summary>
    public static bool IsBirthday(string npcName, int gameDay)
    {
        if (!Birthdays.TryGetValue(npcName, out var birthday) || gameDay < 1) return false;
        int season = (gameDay - 1) / 28 % 4;
        int dayOfMonth = (gameDay - 1) % 28 + 1;
        return season == birthday.Season && dayOfMonth == birthday.Day;
    }

    /// <summary>The villager's birthday: season 0 to 3 and day of the month, or -1 and 0.</summary>
    public static (int Season, int Day) BirthdayOf(string npcName) => Birthdays.TryGetValue(npcName, out var birthday) ? birthday : (-1, 0);

    /// <summary>getGiftTasteForThisItem of an object by its index.</summary>
    public static GiftTaste TasteFor(string npcName, int objectIndex) => TasteFor(npcName, new ItemDefinition("object_" + objectIndex, 1, 0, 0));

    /// <summary>
    /// Utility.getTodaysBirthdayNPC(...).getFavoriteItem(): the first object of the villager's loved list, or -1 on a day
    /// without a birthday.
    /// </summary>
    public static int BirthdayFavourite(int gameDay)
    {
        string? npc = Birthdays.Keys.FirstOrDefault(name => IsBirthday(name, gameDay));
        if (npc == null || !Data.Value.TryGetValue(npc, out string? tastes)) return -1;
        string[] fields = tastes.Split('/');
        foreach (string id in fields.Length > 1 ? fields[1].Split(' ', StringSplitOptions.RemoveEmptyEntries) : [])
            if (int.TryParse(id, out int index) && index >= 0) return index;
        return -1;
    }

    /// <summary>
    /// NPC.receiveGift: 80 love, 45 like, 20 neutral, -20 dislike, -40 hate; silver, gold and
    /// iridium raise loved and liked gifts by 1.1, 1.25 and 1.5. <paramref name="multiplier"/> is
    /// friendshipChangeMultiplier (5 at the Feast of the Winter Star); a birthday makes it 8.
    /// </summary>
    public static GiftReaction React(string npcName, ItemDefinition item, int gameDay, float multiplier = 1f)
    {
        GiftTaste taste = TasteFor(npcName, item);
        bool birthday = IsBirthday(npcName, gameDay);
        if (birthday) multiplier = 8f;
        float quality = item.Id.LastIndexOf('@') is int at && at > 0 && int.TryParse(item.Id[(at + 1)..], out int q)
            ? q switch { 1 => 1.1f, 2 => 1.25f, 4 => 1.5f, _ => 1f } : 1f;
        int points = taste switch
        {
            GiftTaste.Love => (int)(80.0 * multiplier * quality),
            GiftTaste.Like => (int)(45.0 * multiplier * quality),
            GiftTaste.Dislike => (int)(-20.0 * multiplier),
            GiftTaste.Hate => (int)(-40.0 * multiplier),
            _ => (int)(20.0 * multiplier)
        };
        // Krobus keeps silent on Fridays (except over a gift he does not mind either way).
        string line = npcName == "Krobus" && gameDay % 7 == 5 && taste != GiftTaste.Neutral
            ? "..." : Line(npcName, taste, birthday);
        // receiveGift adds the happy or the sad portrait to everyone's line but the Dwarf's.
        string mood = npcName == "Dwarf" ? "" : taste switch
        {
            GiftTaste.Love or GiftTaste.Like => "$h",
            GiftTaste.Dislike or GiftTaste.Hate => "$s",
            _ => ""
        };
        if (!line.EndsWith(mood, StringComparison.Ordinal)) line += mood;
        int emote = taste switch { GiftTaste.Love => 20, GiftTaste.Hate => 12, _ => 0 };
        return new GiftReaction(npcName, taste, points, line, birthday, Emote: emote);
    }

    /// <summary>
    /// Object.canBeGivenAsGift: any object but the Horse Flute (911). Tools, weapons, rings, clothes,
    /// furniture and big craftables are not given; nor are this game's keepsakes and Stardrops.
    /// </summary>
    public static bool CanBeGiven(ItemDefinition item) => !item.IsTool &&
        item.Category is not ("BigCraftable" or "Furniture" or "Keepsake" or "Special" or "Weapon" or "Boot" or "Hat" or
            "Shirt" or "Pants" or "Trinket" or "Tool" or "CropDefinition" or "FruitTree") &&
        ObjectIndexOf(item) != 911 && TypeOf(item) != "Ring";

    /// <summary>Things made for a quest (Object.questItem), which nobody takes as a present.</summary>
    public static bool IsQuestItem(ItemDefinition item) => TypeOf(item) == "Quest";

    private static string? TypeOf(ItemDefinition item) =>
        ObjectId(item) is string id && GameObjectData.TryGet(id, out var info) ? info.Type : null;

    /// <summary>The object's ParentSheetIndex, or -1.</summary>
    public static int ObjectIndexOf(ItemDefinition item) => int.TryParse(ObjectId(item), out int index) ? index : -1;

    /// <summary>Characters/Dialogue "breakUp": what the villager says when handed a wilted bouquet.</summary>
    public static string BreakUpLine(string npc) => npc switch
    {
        "Abigail" => "Ồ... Tớ... tớ hiểu rồi. Cậu chỉ coi tớ là bạn thôi...$s#$b#Chắc là chúng ta không thật sự hợp nhau...$s",
        "Alex" => "Cậu đưa tôi cái gì...?$7#$b#*thở hắt*... Hiểu rồi. Được thôi, cậu đã chọn rồi. Đừng mong tôi van xin.$a",
        "Elliott" => "À... bó hoa héo. Cảnh tượng tôi từng mong không bao giờ phải thấy...$s#$b#Có lẽ tôi nên hướng mắt về chân trời khác...$s",
        "Emily" => "Nh... Nhưng mình cứ nghĩ chúng ta có một sự gắn kết đặc biệt... *sụt sịt*$s",
        "Haley" => "Á!$8#$b#Ồ... hừ. Bạn nói trước mất rồi nhỉ? Thôi được...",
        "Harvey" => "...B...Bạn...?$s#$b#*nuốt nước bọt*... Tôi... tôi thấy khó chịu trong người quá...$s",
        "Leah" => "Ồ... Hiểu rồi. Hà... Tôi đúng là chẳng có duyên với mấy chuyện này...$s",
        "Maru" => "Mình không đủ tốt với bạn sao?$a#$b#Được thôi...$s",
        "Penny" => "...$s#$b#Mình... mình hiểu... *sụt sịt* ... V... Vậy chúng ta chỉ làm bạn thôi nhé.$s",
        "Sam" => "Khoan... gì cơ?!$8#$b#Mình tưởng chúng ta đang ổn... chắc mình nhầm to rồi... thôi được.$9#$b#Ừ, được mà... chúng ta vẫn làm bạn được.$9",
        "Sebastian" => "... thôi được...$s#$b#Vậy thì gặp lại sau nhé...$s",
        "Shane" => "*nuốt khan* Ồ... Ừ, được... Đáng ra tôi phải đoán trước chuyện này.$s#$b#Tôi... ờ... hẹn gặp ở quán rượu vậy.",
        _ => "...$s"
    };

    /// <summary>Kept for callers that only need the friendship change.</summary>
    public static int FriendshipPoints(string npcName, ItemDefinition item) => React(npcName, item, 0).Points;

    /// <summary>NPC.getGiftTasteForThisItem.</summary>
    public static GiftTaste TasteFor(string npcName, ItemDefinition item)
    {
        string? id = ObjectId(item);
        if (id == null) return GiftTaste.Neutral;
        GameObjectData.TryGet(id, out var info);
        string category = info?.Category.ToString() ?? "";
        string[] tags = info?.Tags ?? [];
        string[] universalLove = Universal("Universal_Love"), universalHate = Universal("Universal_Hate"),
            universalLike = Universal("Universal_Like"), universalDislike = Universal("Universal_Dislike"),
            universalNeutral = Universal("Universal_Neutral");

        GiftTaste taste = GiftTaste.Neutral;
        // Universal categories, then universal context tags...
        if (universalLove.Contains(category)) taste = GiftTaste.Love;
        else if (universalHate.Contains(category)) taste = GiftTaste.Hate;
        else if (universalLike.Contains(category)) taste = GiftTaste.Like;
        else if (universalDislike.Contains(category)) taste = GiftTaste.Dislike;
        if (HasTag(tags, universalLove)) taste = GiftTaste.Love;
        else if (HasTag(tags, universalHate)) taste = GiftTaste.Hate;
        else if (HasTag(tags, universalLike)) taste = GiftTaste.Like;
        else if (HasTag(tags, universalDislike)) taste = GiftTaste.Dislike;
        // ...and the item itself named in a universal list overrides both.
        bool universalItem = true, universalNeutralItem = false;
        if (universalLove.Contains(id)) taste = GiftTaste.Love;
        else if (universalHate.Contains(id)) taste = GiftTaste.Hate;
        else if (universalLike.Contains(id)) taste = GiftTaste.Like;
        else if (universalDislike.Contains(id)) taste = GiftTaste.Dislike;
        else if (universalNeutral.Contains(id)) { taste = GiftTaste.Neutral; universalNeutralItem = true; }
        else universalItem = false;

        // Artifacts are disliked by everyone but Penny and the Dwarf.
        if (info != null && info.IsArtifact)
            taste = npcName is "Penny" or "Dwarf" ? GiftTaste.Like : GiftTaste.Dislike;
        // Unlisted things: inedible food is hated, anything worth under 20g is disliked.
        if (taste == GiftTaste.Neutral && !universalNeutralItem && info != null)
        {
            if (info.Edibility != -300 && info.Edibility < 0) taste = GiftTaste.Hate;
            else if (info.Price < 20) taste = GiftTaste.Dislike;
        }

        if (!Data.Value.TryGetValue(npcName, out string? personal)) return taste;
        string[] fields = personal.Split('/');
        if (fields.Length < 10) return taste;
        string[] love = Split(fields[1]), like = Split(fields[3]), dislike = Split(fields[5]),
            hate = Split(fields[7]), neutral = Split(fields[9]);
        // The NPC's own lists: the item, then its context tags, then its category.
        if (love.Contains(id)) return GiftTaste.Love;
        if (hate.Contains(id)) return GiftTaste.Hate;
        if (like.Contains(id)) return GiftTaste.Like;
        if (dislike.Contains(id)) return GiftTaste.Dislike;
        if (neutral.Contains(id)) return GiftTaste.Neutral;
        if (HasTag(tags, love)) return GiftTaste.Love;
        if (HasTag(tags, hate)) return GiftTaste.Hate;
        if (HasTag(tags, like)) return GiftTaste.Like;
        if (HasTag(tags, dislike)) return GiftTaste.Dislike;
        if (HasTag(tags, neutral)) return GiftTaste.Neutral;
        // A personal category taste never overrides the item being named in a universal list.
        if (!universalItem && info != null && info.Category != 0)
        {
            if (love.Contains(category)) return GiftTaste.Love;
            if (hate.Contains(category)) return GiftTaste.Hate;
            if (like.Contains(category)) return GiftTaste.Like;
            if (dislike.Contains(category)) return GiftTaste.Dislike;
            if (neutral.Contains(category)) return GiftTaste.Neutral;
        }
        return taste;
    }

    /// <summary>The NPC's reply from Data/NPCGiftTastes, or a birthday line.</summary>
    private static string Line(string npcName, GiftTaste taste, bool birthday)
    {
        if (birthday)
            return taste switch
            {
                GiftTaste.Love or GiftTaste.Like => "Quà sinh nhật cho mình sao? Bạn chu đáo quá! Mình thích lắm.$h",
                GiftTaste.Dislike or GiftTaste.Hate => "Ồ... quà sinh nhật à? ...Cảm ơn.$s",
                _ => "Ôi, quà sinh nhật! Cảm ơn bạn nhé."
            };
        if (!Data.Value.TryGetValue(npcName, out string? personal)) return "";
        string[] fields = personal.Split('/');
        int index = taste switch
        {
            GiftTaste.Love => 0, GiftTaste.Like => 2, GiftTaste.Dislike => 4, GiftTaste.Hate => 6, _ => 8
        };
        return index < fields.Length ? fields[index] : "";
    }

    /// <summary>The Stardew object id of a catalog item ("object_16", crops and resources by index).</summary>
    private static string? ObjectId(ItemDefinition item)
    {
        if (item.ObjectIndex >= 0) return item.ObjectIndex.ToString();
        string baseId = item.Id.Split('@')[0].Split('#')[0];
        if (baseId.StartsWith("object_", StringComparison.Ordinal)) return baseId[7..];
        if (baseId.StartsWith("fish_", StringComparison.Ordinal)) return baseId[5..];
        return baseId switch
        {
            "parsnip" => "24", "potato" => "192", "green_bean" => "188", "cauliflower" => "190",
            _ => null
        };
    }

    private static string[] Universal(string key) =>
        Data.Value.TryGetValue(key, out string? values) ? Split(values) : [];

    private static string[] Split(string values) => values.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>NPC.CheckTasteContextTags: list entries that are tags rather than ids or categories.</summary>
    private static bool HasTag(string[] tags, string[] list)
    {
        foreach (string entry in list)
            if (entry.Length > 0 && !char.IsDigit(entry[0]) && entry[0] != '-' &&
                Array.IndexOf(tags, entry) >= 0) return true;
        return false;
    }
}
