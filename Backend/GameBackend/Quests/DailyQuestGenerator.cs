/// <summary>What the day's Help Wanted posting depends on (Game1 and Farmer state in the original).</summary>
public sealed record QuestContext(
    int Seed, int DaysPlayed, int Year, string Season, int DayOfMonth,
    IReadOnlyList<string> Villagers, int DeepestMineLevel,
    int FishingLevel, int MiningLevel, int ForagingLevel,
    bool WizardMet, bool CcVault, bool KnowsFurnace, Func<int, string> ItemIdOf)
{
    /// <summary>Farmer.cookingRecipes, in the order they were learned.</summary>
    public IReadOnlyList<CookingRecipe> CookingRecipes { get; init; } = [];
}

/// <summary>One kind of Help Wanted quest: Quest.loadQuestInfo for that type.</summary>
public interface IDailyQuestFactory
{
    /// <returns>The quest, or null when nothing can be posted (no valid target).</returns>
    DailyQuest? Create(QuestContext context, Random random);
}

/// <summary>Utility.getQuestOfTheDay: which kind of quest the billboard shows today, if any.</summary>
public static class DailyQuestGenerator
{
    private static readonly IDailyQuestFactory Delivery = new ItemDeliveryQuestFactory();
    private static readonly IDailyQuestFactory Fishing = new FishingQuestFactory();
    private static readonly IDailyQuestFactory Monster = new SlayMonsterQuestFactory();
    private static readonly IDailyQuestFactory Resource = new ResourceCollectionQuestFactory();

    public static DailyQuest? QuestOfTheDay(QuestContext context)
    {
        if (context.DaysPlayed <= 1) return null;
        double roll = new Random(context.Seed + context.DaysPlayed).NextDouble();
        IDailyQuestFactory? factory =
            roll < 0.08 ? Resource :
            roll < 0.18 && context.DeepestMineLevel > 0 && context.DaysPlayed > 5 ? Monster :
            roll < 0.53 ? null :
            roll < 0.6 ? Fishing : Delivery;
        // Quest.random: every quest draws from the same seed as the roll above.
        var quest = factory?.Create(context, new Random(context.Seed + context.DaysPlayed));
        if (quest == null) return null;
        quest.Id = DeterministicId(context);
        return quest;
    }

    private static Guid DeterministicId(QuestContext context)
    {
        var bytes = new byte[16];
        BitConverter.GetBytes(context.Seed).CopyTo(bytes, 0);
        BitConverter.GetBytes(context.DaysPlayed).CopyTo(bytes, 4);
        return new Guid(bytes);
    }

    /// <summary>Object price (Data/ObjectInformation field 1) for an object index.</summary>
    internal static int PriceOf(int index) => GameObjectData.TryGet(index, out var info) ? info.Price : 0;

    internal static T Pick<T>(this Random random, IReadOnlyList<T> values) => values[random.Next(values.Count)];
}

/// <summary>ItemDeliveryQuest.loadQuestInfo.</summary>
public sealed class ItemDeliveryQuestFactory : IDailyQuestFactory
{
    // NPCs the original never sends items to (ItemDeliveryQuest.GetValidTargetList).
    private static readonly HashSet<string> Excluded = new(StringComparer.Ordinal)
    {
        "Krobus", "Qi", "Dwarf", "Gunther", "Bouncer", "Henchman", "Marlon", "Mariner", "Jas", "Vincent", "Leo"
    };

    public DailyQuest? Create(QuestContext context, Random random)
    {
        var targets = context.Villagers.Where(name => !Excluded.Contains(name)).ToList();
        if (targets.Count == 0) return null;
        string target = random.Pick(targets);
        if (target == "Wizard" && !context.WizardMet) target = "Demetrius";
        string npc = QuestText.Npc(target);
        var parts = new List<QuestText>();
        int item;

        if (context.Season != "winter" && random.NextDouble() < 0.15)
        {
            var crops = SeasonalItems.PossibleCrops(context, context.DayOfMonth <= 7);
            item = random.Pick(crops);
            string i = QuestText.Item(context.ItemIdOf(item));
            parts.Add(QuestText.Of(random.NextDouble() < 0.3 ? "ItemDeliveryQuest.cs.13299" :
                random.NextDouble() < 0.5 ? "ItemDeliveryQuest.cs.13300" : "ItemDeliveryQuest.cs.13301"));
            parts.Add(random.NextDouble() < 0.3 ? QuestText.Of("ItemDeliveryQuest.cs.13302", i) :
                random.NextDouble() < 0.5 ? QuestText.Of("ItemDeliveryQuest.cs.13303", i) : QuestText.Of("ItemDeliveryQuest.cs.13304", i));
            parts.Add(QuestText.Of(random.NextDouble() < 0.25 ? "ItemDeliveryQuest.cs.13306" :
                random.NextDouble() < 0.33 ? "ItemDeliveryQuest.cs.13307" :
                random.NextDouble() < 0.5 ? "" : "ItemDeliveryQuest.cs.13308"));
            parts.Add(QuestText.Of("ItemDeliveryQuest.cs.13620", npc));
            if (target == "Demetrius") Replace(parts, random.NextDouble() < 0.5 ? QuestText.Of("ItemDeliveryQuest.cs.13311", i) : QuestText.Of("ItemDeliveryQuest.cs.13314", i));
            if (target == "Marnie") Replace(parts, random.NextDouble() < 0.5 ? QuestText.Of("ItemDeliveryQuest.cs.13317", i) : QuestText.Of("ItemDeliveryQuest.cs.13320", i));
            if (target == "Sebastian") Replace(parts, random.NextDouble() < 0.5 ? QuestText.Of("ItemDeliveryQuest.cs.13324", i) : QuestText.Of("ItemDeliveryQuest.cs.13327", i));
        }
        else
        {
            item = SeasonalItems.RandomItemFromSeason(context, 1000);
            if (item == -5) item = 176;
            if (item == -6) item = 184;
            string i = QuestText.Item(context.ItemIdOf(item));
            GameObjectData.TryGet(item, out var info);
            if (info?.Type.StartsWith("Cooking", StringComparison.Ordinal) == true && target != "Wizard")
                parts = CookedDish(context, random, i, npc, target);
            else if (random.NextDouble() < 0.5 && (info?.Edibility ?? -300) > 0)
                parts = EdibleItem(context, random, i, npc, target);
            else if (random.NextDouble() < 0.5 && (info?.Edibility ?? 0) < 0)
            {
                parts.Add(QuestText.Of("ItemDeliveryQuest.cs.13464", i, QuestText.Text(Key(13465 + random.Next(5)))));
                parts.Add(QuestText.Of("ItemDeliveryQuest.cs.13620", npc));
                if (target == "Emily") Replace(parts, random.NextDouble() < 0.5 ? QuestText.Of("ItemDeliveryQuest.cs.13473", i) : QuestText.Of("ItemDeliveryQuest.cs.13476", i));
            }
            else parts = GeneralRequest(random, i, npc);
        }

        string itemArg = QuestText.Item(context.ItemIdOf(item));
        var dialogue = new List<QuestText>
        {
            random.NextDouble() < 0.3 || target == "Evelyn" ? QuestText.Of("ItemDeliveryQuest.cs.13526") :
                random.NextDouble() < 0.5 ? QuestText.Of("ItemDeliveryQuest.cs.13527") : QuestText.Of("ItemDeliveryQuest.cs.13528")
        };
        if (random.NextDouble() < 0.3) dialogue.Add(QuestText.Of("ItemDeliveryQuest.cs.13530", itemArg));
        else if (random.NextDouble() < 0.5) dialogue.Add(QuestText.Of("ItemDeliveryQuest.cs.13532"));
        else dialogue.Add(QuestText.Of(random.NextDouble() < 0.3 ? "ItemDeliveryQuest.cs.13534" :
            random.NextDouble() < 0.5 ? "ItemDeliveryQuest.cs.13535" : "ItemDeliveryQuest.cs.13536"));
        dialogue.Add(QuestText.Of(random.NextDouble() < 0.3 ? "ItemDeliveryQuest.cs.13538" :
            random.NextDouble() < 0.5 ? "ItemDeliveryQuest.cs.13539" : "ItemDeliveryQuest.cs.13540"));
        dialogue.Add(QuestText.Of(random.NextDouble() < 0.3 ? "ItemDeliveryQuest.cs.13542" :
            random.NextDouble() < 0.5 ? "ItemDeliveryQuest.cs.13543" : "ItemDeliveryQuest.cs.13544"));
        switch (target)
        {
            case "Wizard":
                parts.Clear();
                parts.Add(random.NextDouble() < 0.5
                    ? QuestText.Of(random.NextDouble() < 0.5 ? "ItemDeliveryQuest.cs.13546" : "ItemDeliveryQuest.cs.13548", itemArg)
                    : QuestText.Of(random.NextDouble() < 0.5 ? "ItemDeliveryQuest.cs.13551" : "ItemDeliveryQuest.cs.13553", itemArg));
                dialogue = [QuestText.Of("ItemDeliveryQuest.cs.13555")];
                break;
            case "Haley":
                parts = [QuestText.Of(random.NextDouble() < 0.5 ? "ItemDeliveryQuest.cs.13557" : "ItemDeliveryQuest.cs.13560", itemArg)];
                dialogue = [QuestText.Of("ItemDeliveryQuest.cs.13566")];
                break;
            case "Sam":
                parts = [QuestText.Of(random.NextDouble() < 0.5 ? "ItemDeliveryQuest.cs.13568" : "ItemDeliveryQuest.cs.13571", itemArg)];
                dialogue = [QuestText.Of("ItemDeliveryQuest.cs.13577")];
                break;
            case "Maru":
            {
                bool first = random.NextDouble() < 0.5;
                parts = [QuestText.Of(first ? "ItemDeliveryQuest.cs.13580" : "ItemDeliveryQuest.cs.13583", itemArg)];
                dialogue = [QuestText.Of(first ? "ItemDeliveryQuest.cs.13585" : "ItemDeliveryQuest.cs.13587")];
                break;
            }
            case "Abigail":
            {
                bool first = random.NextDouble() < 0.5;
                parts = [QuestText.Of(first ? "ItemDeliveryQuest.cs.13590" : "ItemDeliveryQuest.cs.13593", itemArg)];
                dialogue.Add(QuestText.Of(first ? "ItemDeliveryQuest.cs.13597" : "ItemDeliveryQuest.cs.13599"));
                break;
            }
            case "Sebastian":
                dialogue = [QuestText.Of("ItemDeliveryQuest.cs.13602")];
                break;
            case "Elliott":
                dialogue = [QuestText.Of("ItemDeliveryQuest.cs.13604", itemArg)];
                break;
        }
        QuestText thanks = random.NextDouble() >= 0.3
            ? (random.NextDouble() >= 0.5 ? QuestText.Of("ItemDeliveryQuest.cs.13612", npc) : QuestText.Of("ItemDeliveryQuest.cs.13610", npc))
            : QuestText.Of("ItemDeliveryQuest.cs.13608", npc);
        int reward = DailyQuestGenerator.PriceOf(item) * 3;
        parts.Add(QuestText.Of("ItemDeliveryQuest.cs.13607", reward.ToString()));
        parts.Add(thanks);
        return new DailyQuest
        {
            Kind = QuestKinds.Delivery, Target = target, ItemId = context.ItemIdOf(item), Number = 1,
            Reward = reward, Description = parts, TargetMessage = dialogue
        };
    }

    private static string Key(int id) => "ItemDeliveryQuest.cs." + id;

    private static void Replace(List<QuestText> parts, QuestText text)
    {
        parts.Clear();
        parts.Add(text);
    }

    private static string[] Meals(QuestContext context, string winter, string summer, string other, int[] middle) =>
    [
        Key(13336), Key(13337), Key(13338), Key(13339), Key(13340), Key(13341),
        // Game1.samBandName and elliottBookName keep their defaults here: the radio program.
        Key(13346), Key(middle[0]), Key(middle[1]), Key(middle[2]),
        context.Season == "winter" ? winter : context.Season == "summer" ? summer : other, Key(13357)
    ];

    private static List<QuestText> CookedDish(QuestContext context, Random random, string item, string npc, string target)
    {
        var parts = new List<QuestText>();
        if (random.NextDouble() < 0.33)
        {
            var meals = Meals(context, Key(13353), Key(13355), Key(13356), [13349, 13350, 13351]);
            parts.Add(random.NextDouble() < 0.5
                ? QuestText.Of(Key(13333), item, QuestText.Text(meals[random.Next(12)]))
                : QuestText.Of(Key(13334), item, QuestText.Text(meals[random.Next(12)])));
            parts.Add(QuestText.Of(Key(13620), npc));
        }
        else
        {
            string weekday = "Game1.cs." + (3042 + context.DayOfMonth % 7);
            QuestText[] openings =
            [
                QuestText.Of(Key(13360), item), QuestText.Of(Key(13364), item), QuestText.Of(Key(13367), item),
                QuestText.Of(Key(13370), item), QuestText.Of(Key(13373), QuestText.Text(weekday), item, npc)
            ];
            int index = random.Next(openings.Length);
            parts.Add(openings[index]);
            parts.Add(index < 4 ? QuestText.Of(Key(13620), npc) : QuestText.Empty);
        }
        if (target == "Sebastian")
            Replace(parts, random.NextDouble() < 0.5 ? QuestText.Of(Key(13378), item) : QuestText.Of(Key(13381), item));
        return parts;
    }

    private static List<QuestText> EdibleItem(QuestContext context, Random random, string item, string npc, string target)
    {
        QuestText[] openings =
        [
            QuestText.Of(Key(13383), item, QuestText.Text(Key(13385 + random.Next(12)))),
            QuestText.Of(Key(13400), item)
        ];
        QuestText[] middles =
        [
            QuestText.Of(random.NextDouble() < 0.5 ? "" : Key(13398)),
            QuestText.Of(random.NextDouble() < 0.5 ? "" : Key(13402))
        ];
        var parts = new List<QuestText>();
        if (random.NextDouble() < 0.33)
        {
            var uses = Meals(context, Key(13424), Key(13426), Key(13427), [13420, 13421, 13422]);
            parts.Add(random.NextDouble() < 0.5
                ? QuestText.Of(Key(13333), item, QuestText.Text(uses[random.Next(12)]))
                : QuestText.Of(Key(13334), item, QuestText.Text(uses[random.Next(12)])));
            parts.Add(QuestText.Of(Key(13620), npc));
        }
        else
        {
            int index = random.Next(openings.Length);
            parts.Add(openings[index]);
            parts.Add(middles[index]);
            parts.Add(QuestText.Of(Key(13620), npc));
        }
        if (target == "Demetrius")
            Replace(parts, random.NextDouble() < 0.5 ? QuestText.Of(Key(13311), item) : QuestText.Of(Key(13314), item));
        if (target == "Marnie")
            Replace(parts, random.NextDouble() < 0.5 ? QuestText.Of(Key(13317), item) : QuestText.Of(Key(13320), item));
        if (target == "Harvey")
            Replace(parts, QuestText.Of(Key(13446), item, QuestText.Text(Key(13448 + random.Next(12)))));
        if (target == "Gus" && random.NextDouble() < 0.6)
            Replace(parts, QuestText.Of(Key(13462), item));
        return parts;
    }

    private static List<QuestText> GeneralRequest(Random random, string item, string npc)
    {
        QuestText[] openings =
        [
            QuestText.Of(Key(13480), npc, item),
            QuestText.Of(Key(13481), item),
            QuestText.Of(Key(13485), item),
            random.NextDouble() < 0.4 ? QuestText.Of(Key(13491), item) : QuestText.Of(Key(13492), item),
            QuestText.Of(Key(13494), item),
            QuestText.Of(Key(13497), item),
            QuestText.Of(Key(13500), item, QuestText.Text(Key(13502 + random.Next(12)))),
            QuestText.Of(Key(13518), npc, item),
            random.NextDouble() < 0.5 ? QuestText.Of(Key(13520), item) : QuestText.Of(Key(13523), item)
        ];
        QuestText[] seconds =
        [
            QuestText.Empty,
            QuestText.Of(random.NextDouble() < 0.3 ? Key(13482) : random.NextDouble() < 0.5 ? "" : Key(13483)),
            QuestText.Of(random.NextDouble() < 0.25 ? Key(13487) : random.NextDouble() < 0.33 ? Key(13488) :
                random.NextDouble() < 0.5 ? "" : Key(13489)),
            QuestText.Of(Key(13620), npc), QuestText.Of(Key(13620), npc), QuestText.Of(Key(13620), npc),
            QuestText.Of(random.NextDouble() < 0.5 ? Key(13514) : Key(13516)),
            QuestText.Empty,
            QuestText.Of(Key(13620), npc)
        ];
        QuestText[] thirds =
        [
            QuestText.Empty, QuestText.Of(Key(13620), npc), QuestText.Of(Key(13620), npc), QuestText.Empty,
            QuestText.Empty, QuestText.Empty, QuestText.Of(Key(13620), npc), QuestText.Empty, QuestText.Empty
        ];
        int index = random.Next(openings.Length);
        return [openings[index], seconds[index], thirds[index]];
    }
}

/// <summary>FishingQuest.loadQuestInfo: Demetrius wants a fish thinned out, or Willy posts a challenge.</summary>
public sealed class FishingQuestFactory : IDailyQuestFactory
{
    private static readonly Dictionary<string, int[]> DemetriusFish = new()
    {
        ["spring"] = [129, 131, 136, 137, 142, 143, 145, 147],
        ["summer"] = [130, 131, 136, 138, 142, 144, 145, 146, 149, 150],
        ["fall"] = [129, 131, 136, 137, 139, 142, 143, 150],
        ["winter"] = [130, 131, 136, 141, 144, 146, 147, 150, 151]
    };
    private static readonly Dictionary<string, int[]> WillyFish = new()
    {
        ["spring"] = [129, 131, 136, 137, 142, 143, 145, 147, 702],
        ["summer"] = [128, 130, 131, 136, 138, 142, 144, 145, 146, 149, 150, 702],
        ["fall"] = [129, 131, 136, 137, 139, 142, 143, 150, 699, 702, 705],
        ["winter"] = [130, 131, 136, 141, 143, 144, 146, 147, 150, 151, 699, 702, 705]
    };

    public static string FishId(int index) => "fish_" + index;

    public DailyQuest? Create(QuestContext context, Random random)
    {
        var parts = new List<QuestText>();
        var dialogue = new List<QuestText>();
        bool demetrius = random.NextDouble() < 0.5;
        int fish = random.Pick((demetrius ? DemetriusFish : WillyFish)[context.Season]);
        int price = Math.Max(1, DailyQuestGenerator.PriceOf(fish));
        int number = (int)Math.Ceiling(90.0 / price) + context.FishingLevel / 5;
        int reward = number * DailyQuestGenerator.PriceOf(fish);
        string fishArg = QuestText.Item(context.ItemIdOf(fish));
        if (demetrius)
        {
            parts.Add(QuestText.Of("FishingQuest.cs.13228", fishArg, number.ToString()));
            QuestText[] reasons =
            [
                QuestText.Of("FishingQuest.cs.13233"), QuestText.Of("FishingQuest.cs.13234"),
                QuestText.Of("FishingQuest.cs.13235"), QuestText.Of("FishingQuest.cs.13236", fishArg)
            ];
            dialogue.Add(QuestText.Of("FishingQuest.cs.13231", fishArg, Nested(reasons[random.Next(4)])));
        }
        else
        {
            bool squid = fish == 151;
            parts.Add(QuestText.Of("FishingQuest.cs.13248", reward.ToString(), number.ToString(),
                squid ? QuestText.Text("FishingQuest.cs.13253") : fishArg));
            dialogue.Add(QuestText.Of("FishingQuest.cs.13256", fishArg));
            string size = "FishingQuest.cs." + (13261 + random.Next(6));
            string[] stories = ["FishingQuest.cs.13258", "FishingQuest.cs.13259", "FishingQuest.cs.13260", "FishingQuest.cs.13267"];
            int story = random.Next(4);
            dialogue.Add(story == 2 ? QuestText.Of(stories[2], QuestText.Text(size)) : QuestText.Of(stories[story]));
            dialogue.Add(QuestText.Of("FishingQuest.cs.13268"));
        }
        parts.Add(QuestText.Of("FishingQuest.cs.13274", reward.ToString()));
        parts.Add(QuestText.Of("FishingQuest.cs.13275"));
        return new DailyQuest
        {
            Kind = QuestKinds.Fishing, Target = demetrius ? "Demetrius" : "Willy", ItemId = context.ItemIdOf(fish),
            Number = number, Reward = reward, Description = parts, TargetMessage = dialogue
        };
    }

    // A nested element with its own argument is flattened to "text:key|arg".
    internal static string Nested(QuestText text) =>
        QuestText.Text(text.Args.Length == 0 ? text.Key : text.Key + "|" + string.Join("|", text.Args));
}

/// <summary>SlayMonsterQuest.loadQuestInfo.</summary>
public sealed class SlayMonsterQuestFactory : IDailyQuestFactory
{
    public DailyQuest? Create(QuestContext context, Random random)
    {
        for (int index = 0; index < random.Next(1, 100); ++index) random.Next();
        var monsters = new List<string>();
        int deepest = context.DeepestMineLevel;
        if (deepest < 39)
        {
            monsters.Add("Green Slime");
            if (deepest > 10) monsters.Add("Rock Crab");
            if (deepest > 30) monsters.Add("Duggy");
        }
        else if (deepest < 79)
        {
            monsters.Add("Frost Jelly");
            if (deepest > 70) monsters.Add("Skeleton");
            monsters.Add("Dust Spirit");
        }
        else monsters.AddRange(["Sludge", "Ghost", "Lava Crab", "Squid Kid"]);
        string monster = random.Pick(monsters);

        int number;
        int reward;
        switch (monster)
        {
            case "Duggy":
                number = random.Next(2, 4);
                reward = number * 150;
                break;
            case "Frost Jelly":
                number = random.Next(4, 9);
                number -= number % 2;
                reward = number * 85;
                break;
            case "Ghost":
                number = random.Next(1, 3);
                reward = number * 250;
                break;
            case "Green Slime":
                number = random.Next(4, 9);
                number -= number % 2;
                reward = number * 60;
                break;
            case "Lava Crab":
                number = random.Next(2, 6);
                reward = number * 180;
                break;
            case "Rock Crab":
                number = random.Next(2, 6);
                reward = number * 75;
                break;
            case "Sludge":
                number = random.Next(4, 9);
                number -= number % 2;
                reward = number * 125;
                break;
            case "Squid Kid":
                number = random.Next(1, 3);
                reward = number * 350;
                break;
            default:
                number = random.Next(1, 4);
                reward = number * 120;
                break;
        }

        string target;
        var parts = new List<QuestText>();
        var dialogue = new List<QuestText>();
        string monsterArg = QuestText.Monster(monster);
        if (monster == "Duggy")
        {
            parts.Add(QuestText.Of("SlayMonsterQuest.cs.13711", number.ToString()));
            target = "Clint";
        }
        else if (monster is "Green Slime" or "Frost Jelly" or "Sludge")
        {
            string where = monster == "Frost Jelly" ? "SlayMonsterQuest.cs.13725" :
                monster == "Sludge" ? "SlayMonsterQuest.cs.13727" : "SlayMonsterQuest.cs.13728";
            parts.Add(QuestText.Of("SlayMonsterQuest.cs.13723", number.ToString(), QuestText.Text(where)));
            target = "Lewis";
            dialogue.Add(QuestText.Of("SlayMonsterQuest.cs.13730"));
            if (random.NextDouble() < 0.5)
            {
                dialogue.Add(QuestText.Of("SlayMonsterQuest.cs.13731"));
                dialogue.Add(QuestText.Of(random.NextDouble() < 0.5 ? "SlayMonsterQuest.cs.13732" : "SlayMonsterQuest.cs.13733"));
                string colour = "Dialogue.cs." + (795 + random.Next(16));
                string parent = random.NextDouble() < 0.5 ? "SlayMonsterQuest.cs.13735" : "SlayMonsterQuest.cs.13736";
                string cloth = random.NextDouble() < 0.3 ? "SlayMonsterQuest.cs.13740" :
                    random.NextDouble() < 0.5 ? "SlayMonsterQuest.cs.13741" : "SlayMonsterQuest.cs.13742";
                dialogue.Add(QuestText.Of("SlayMonsterQuest.cs.13734", QuestText.Text(parent), QuestText.Text(colour), QuestText.Text(cloth)));
            }
            else dialogue.Add(QuestText.Of("SlayMonsterQuest.cs.13744"));
        }
        else if (monster is "Rock Crab" or "Lava Crab")
        {
            parts.Add(QuestText.Of("SlayMonsterQuest.cs.13747", number.ToString()));
            target = "Demetrius";
            dialogue.Add(QuestText.Of("SlayMonsterQuest.cs.13750", monsterArg));
        }
        else
        {
            string beasts = random.NextDouble() < 0.3 ? "SlayMonsterQuest.cs.13755" :
                random.NextDouble() < 0.5 ? "SlayMonsterQuest.cs.13756" : "SlayMonsterQuest.cs.13757";
            parts.Add(QuestText.Of("SlayMonsterQuest.cs.13752", monsterArg, number.ToString(), QuestText.Text(beasts)));
            target = "Wizard";
            dialogue.Add(QuestText.Of("SlayMonsterQuest.cs.13760"));
        }
        if (target == "Wizard" && !context.WizardMet)
        {
            parts = [QuestText.Of("SlayMonsterQuest.cs.13764", number.ToString(), monsterArg)];
            target = "Lewis";
            dialogue = [QuestText.Of("SlayMonsterQuest.cs.13767")];
        }
        parts.Add(QuestText.Of("FishingQuest.cs.13274", reward.ToString()));
        return new DailyQuest
        {
            Kind = QuestKinds.Monster, Target = target, Monster = monster, Number = number, Reward = reward,
            Description = parts, TargetMessage = dialogue
        };
    }
}

/// <summary>ResourceCollectionQuest.loadQuestInfo: Clint wants ore, or Robin wants wood or stone.</summary>
public sealed class ResourceCollectionQuestFactory : IDailyQuestFactory
{
    public DailyQuest? Create(QuestContext context, Random random)
    {
        int choice = random.Next(6) * 2;
        for (int index = 0; index < random.Next(1, 100); ++index) random.Next();
        int mining = context.MiningLevel, foraging = context.ForagingLevel;
        int resource, number, reward;
        string target = "Clint";
        switch (choice)
        {
            case 0:
                resource = 378;
                number = 20 + mining * 2 + random.Next(-2, 4) * 2;
                reward = number * 10;
                number -= number % 5;
                break;
            case 2:
                resource = 380;
                number = 15 + mining + random.Next(-1, 3) * 2;
                reward = number * 15;
                number = (int)(number * 0.75);
                number -= number % 5;
                break;
            case 4:
                resource = 382;
                number = 10 + mining + random.Next(-1, 3) * 2;
                reward = number * 25;
                number = (int)(number * 0.75);
                number -= number % 5;
                break;
            case 6:
                resource = context.DeepestMineLevel > 40 ? 384 : 378;
                number = 8 + mining / 2 + random.Next(-1, 1) * 2;
                reward = number * 30;
                number = (int)(number * 0.75);
                number -= number % 2;
                break;
            case 8:
                resource = 388;
                number = 25 + foraging + random.Next(-3, 3) * 2;
                number -= number % 5;
                reward = number * 8;
                target = "Robin";
                break;
            default:
                resource = 390;
                number = 25 + mining + random.Next(-3, 3) * 2;
                number -= number % 5;
                reward = number * 8;
                target = "Robin";
                break;
        }

        string resourceArg = QuestText.Item(context.ItemIdOf(resource));
        var parts = new List<QuestText>();
        var dialogue = new List<QuestText>();
        string Thanks() => random.NextDouble() < 0.3 ? "ResourceCollectionQuest.cs.13656" :
            random.NextDouble() < 0.5 ? "ResourceCollectionQuest.cs.13657" : "ResourceCollectionQuest.cs.13658";
        if (resource < 388)
        {
            int reason = random.Next(4);
            parts.Add(QuestText.Of("ResourceCollectionQuest.cs.13647", number.ToString(), resourceArg,
                QuestText.Text("ResourceCollectionQuest.cs." + (13649 + reason))));
            if (reason == 3)
            {
                dialogue.Add(QuestText.Of("ResourceCollectionQuest.cs.13655"));
                dialogue.Add(QuestText.Of(Thanks()));
                dialogue.Add(QuestText.Of("ResourceCollectionQuest.cs.13659"));
            }
            else
            {
                dialogue.Add(QuestText.Of("ResourceCollectionQuest.cs.13662"));
                dialogue.Add(QuestText.Of(Thanks()));
                if (random.NextDouble() < 0.5)
                {
                    string quality = random.NextDouble() < 0.3 ? "ResourceCollectionQuest.cs.13668" :
                        random.NextDouble() < 0.5 ? "ResourceCollectionQuest.cs.13669" : "ResourceCollectionQuest.cs.13670";
                    dialogue.Add(QuestText.Of("ResourceCollectionQuest.cs.13667", QuestText.Text(quality)));
                }
                else dialogue.Add(QuestText.Of("ResourceCollectionQuest.cs.13672"));
                dialogue.Add(QuestText.Of("ResourceCollectionQuest.cs.13673"));
            }
        }
        else
        {
            parts.Add(QuestText.Of("ResourceCollectionQuest.cs.13674", number.ToString(), resourceArg));
            dialogue.Add(QuestText.Of("ResourceCollectionQuest.cs.13677",
                QuestText.Text(resource == 388 ? "ResourceCollectionQuest.cs.13678" : "ResourceCollectionQuest.cs.13679")));
            dialogue.Add(QuestText.Of(random.NextDouble() < 0.3 ? "ResourceCollectionQuest.cs.13681" :
                random.NextDouble() < 0.5 ? "ResourceCollectionQuest.cs.13682" : "ResourceCollectionQuest.cs.13683"));
        }
        parts.Add(QuestText.Of("ItemDeliveryQuest.cs.13607", reward.ToString()));
        parts.Add(QuestText.Of(target == "Clint" ? "ResourceCollectionQuest.cs.13688" : ""));
        return new DailyQuest
        {
            Kind = QuestKinds.Resource, Target = target, ItemId = context.ItemIdOf(resource),
            Number = number, Reward = reward, Description = parts, TargetMessage = dialogue
        };
    }
}
