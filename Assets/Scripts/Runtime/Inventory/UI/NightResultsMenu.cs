using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class NightResultsMenu : MonoBehaviour
{
    private static readonly string[] Skills = { "Trồng trọt", "Câu cá", "Hái lượm", "Khai khoáng", "Chiến đấu" };
    private static readonly string[] Categories = { "Trồng trọt", "Hái lượm", "Câu cá", "Khai khoáng", "Khác", "Tổng" };
    private static readonly string[] Seasons = { "xuân", "hè", "thu", "đông" };
    private static readonly (string Name, string Description)[] Professions =
    {
        ("Người chăn nuôi", "Sản phẩm chăn nuôi bán được thêm 20%."),
        ("Người trồng trọt", "Nông sản bán được thêm 10%."),
        ("Chuyên gia gia cầm", "Thân với vật nuôi trong chuồng nhỏ nhanh hơn, trứng nở nhanh gấp đôi."),
        ("Người chăn cừu", "Thân với vật nuôi trong chuồng lớn nhanh hơn, cừu cho len thường xuyên hơn."),
        ("Nghệ nhân", "Đồ thủ công như rượu, phô mai và dầu bán được thêm 40%."),
        ("Nhà nông học", "Cây trồng sinh trưởng nhanh hơn 10%."),
        ("Ngư dân", "Cá bán được thêm 25%."),
        ("Người đặt lờ", "Chế tạo lờ bắt cua tốn ít nguyên liệu hơn."),
        ("Cao thủ câu cá", "Cá bán được thêm 50%."),
        ("Hải tặc", "Cơ hội câu được rương kho báu tăng gấp đôi."),
        ("Thủy thủ", "Lờ bắt cua không vớt phải rác."),
        ("Bậc thầy mồi", "Lờ bắt cua không cần mồi."),
        ("Người làm rừng", "Thu thêm 25% gỗ khi chặt cây."),
        ("Người hái lượm", "Có cơ hội nhặt được gấp đôi vật phẩm hái lượm."),
        ("Tiều phu", "Cây thường có thể rơi gỗ cứng."),
        ("Người lấy nhựa", "Xi-rô bán được thêm 25%."),
        ("Nhà thực vật học", "Vật phẩm hái lượm luôn đạt chất lượng cao nhất."),
        ("Người dò tìm", "Hiện dấu chỉ tới vật phẩm có thể hái lượm."),
        ("Thợ mỏ", "Mỗi mạch quặng cho thêm một quặng."),
        ("Nhà địa chất", "Đá quý có cơ hội xuất hiện thành cặp."),
        ("Thợ rèn", "Thỏi kim loại bán được thêm 50%."),
        ("Người tìm quặng", "Cơ hội tìm thấy than tăng gấp đôi."),
        ("Nhà khai quật", "Cơ hội tìm thấy hốc đá tăng gấp đôi."),
        ("Nhà đá quý", "Đá quý bán được thêm 30%."),
        ("Đấu sĩ", "Gây thêm 10% sát thương và nhận thêm 15 máu tối đa."),
        ("Trinh sát", "Tăng 50% cơ hội đánh chí mạng."),
        ("Chiến binh", "Gây thêm 15% sát thương."),
        ("Hộ vệ", "Nhận thêm 25 máu tối đa."),
        ("Nhào lộn", "Giảm một nửa thời gian hồi chiêu đặc biệt."),
        ("Kẻ liều lĩnh", "Đòn chí mạng gây sát thương mạnh hơn.")
    };

    // ShippingMenu: introTimer starts at 3500 ms; category i shows once it drops below 2500 - 500 i.
    private const float IntroLength = 3.5f, FirstRowTime = 1f, RowInterval = .5f;
    private const float LevelStartDelay = .25f;
    // ShippingMenu's outro: 800 ms to black, the plaque down at 0.36 px/ms (ceil(16 ms * 0.35) a frame), 700 ms, then the
    // new date; SaveGameMenu saves for at least 500 ms and shows it for 1500 ms; 2000 ms to black again.
    private const float FadeLength = .8f, PlaqueSpeed = 360f, PlaquePause = .7f, MorningSoundDelay = 1.5f;
    private const float SaveMargin = .5f, SavedLength = 1.5f, FinalFade = 2f;
    // The shipping screens use ShippingMenu's pixel layout in HUD pixels, with
    // itemsPerCategoryPage = (height - 96) / 68.
    private const int TotalCategory = 5;
    private static float UiHeight => Mathf.Ceil(HudCanvas.Height);
    private static int PageSize => Mathf.Max(1, ((int)UiHeight - 96) / 68);
    private static readonly Color SlateGray = new(112 / 255f, 128 / 255f, 144 / 255f);
    private static readonly Color DarkSlateGray = new(47 / 255f, 79 / 255f, 79 / 255f);
    private static readonly Color LightSlateGray = new(119 / 255f, 136 / 255f, 153 / 255f);
    private static readonly string[] RowSounds = { "harvest", "leafrustle", "button1", "hammer", "coin", "money" };
    private static readonly Rect[] SkillIcons =
    {
        new(0, 0, 16, 16), new(16, 0, 16, 16), new(80, 0, 16, 16), new(32, 0, 16, 16), new(128, 16, 16, 16)
    };
    private static readonly Rect ConfirmIcon = new(128, 256, 64, 64);
    private static readonly Rect BackIcon = new(352, 495, 12, 11);
    private static readonly Rect ForwardIcon = new(365, 495, 12, 11);
    private SparklingText savedText;
    private static readonly Color LimeGreen = new(50 / 255f, 205 / 255f, 50 / 255f);
    private static readonly Color Green = new(0f, 128 / 255f, 0f);

    private enum Stage { Hidden, Levels, Shipping, Morning, Ledger }
    private readonly List<(int Skill, int Level)> levels = new();
    private readonly List<(int Skill, int Level, string Name, int Tile, bool Big, bool Cooking)> recipes = new();
    private readonly List<NightShipments.Line>[] categories = { new(), new(), new(), new(), new() };
    private readonly long[] totals = new long[6];
    /// <summary>MoneyDial(7, index == 5): only the total's makes a sound.</summary>
    private readonly NightMoneyDial[] dials =
        { new(false), new(false), new(false), new(false), new(false), new(true) };

    private Stage stage;
    private OnlineGameState online;
    private FarmDayClock clock;
    private NetworkCharacterStats stats;
    private Texture2D buffsAtlas;
    private Texture2D objectsAtlas;
    private Texture2D craftablesAtlas;
    private string account, date, nextDate;
    private bool rainAtNight, winter, summer, winterFeast, fullMoon, ufo, dawnStarted, dawnSoundPlayed, shippedAnything;
    private int day, nextLevel, selectedProfession, detailCategory, detailPage, revealedRows, moonClicks;
    private bool savingProfession;
    private string professionError;
    private float introElapsed, morningElapsed, sinceDawn, sinceSaved, levelOpenedAt, moonShakeUntil;
    // Night sky (ShippingMenu.update): real time since the screen opened and since the intro ended.
    private float skyStartedAt, introEndedAt = -1f, santaY, ufoY;
    private bool santaSpawned, ufoSpawned;
    private readonly List<SkySprite> skySprites = new();
    // LevelUpMenu.littleStars, placed from the menu's own corner.
    private readonly List<(Vector2 At, float Born)> littleStars = new();
    private readonly MenuComponent levelOk = new(new Rect(0f, 0f, 64f, 64f), ConfirmIcon, 1f);
    private readonly MenuTicks levelTicks = new();

    /// <summary>A TemporaryAnimatedSprite of the night sky (shooting star, birds, sleigh, UFO).</summary>
    private sealed class SkySprite
    {
        internal Rect Source;
        internal int Frames = 1;
        internal float Interval = 1f, Scale = 4f, Rotation, BornAt, Life;
        internal Vector2 Position, Velocity;
        internal Color Color = Color.white;
        internal bool Flip, Bob;
    }
    private bool IntroFinished => introElapsed >= IntroLength;
    private bool MorningSaved => online == null || online.Snapshot?.gameDay >= day + 1;
    private bool CanRetry => dawnStarted && !MorningSaved && online != null && !online.IsSettlingDay && sinceDawn >= SaveMargin;

    /// <summary>Where professions were kept on one computer before the account saved them (migrated once).</summary>
    internal static string ProfessionKey(string user, int skill, int level) => $"NightResults.{user}.Profession{skill}.{level}";

    internal static string SkillName(int skill) => skill >= 0 && skill < Skills.Length ? Skills[skill] : "";

    /// <summary>LevelUpMenu.getProfessionDescription: the profession's name and description (0-29).</summary>
    internal static (string Name, string Description) ProfessionText(int profession) =>
        profession >= 0 && profession < Professions.Length ? Professions[profession] : ("", "");

    internal IEnumerator Show(int closingDay, OnlineShippingEntry[] shipments, OnlineGameState state)
    {
        day = Mathf.Max(1, closingDay);
        online = state;
        clock = FarmDayClock.Instance;
        stats = GetComponent<NetworkCharacterStats>();
        account = StartupSession.Api?.UserName;
        date = DateText(day);
        nextDate = DateText(day + 1);
        rainAtNight = clock?.IsRainingToday == true;
        // Game1._newDayAfterFade has already turned the date when the screens open: the season, the moon of the 28th and
        // the sleigh are the new day's, only the rain is last night's.
        int newDay = day + 1;
        winter = (newDay - 1) / 28 % 4 == 3;
        summer = (newDay - 1) / 28 % 4 == 1;
        fullMoon = newDay % 28 == 0;
        winterFeast = winter && newDay % 28 == 25;
        ufo = !rainAtNight && !fullMoon && !winterFeast && UnityEngine.Random.value < .006f;
        dawnStarted = dawnSoundPlayed = false;
        selectedProfession = -1;
        nextLevel = detailPage = revealedRows = moonClicks = 0;
        detailCategory = -1;
        introElapsed = morningElapsed = sinceDawn = moonShakeUntil = 0f;
        sinceSaved = -1f;

        var inventoryUi = online?.InventoryUi;
        objectsAtlas = inventoryUi?.ObjectsAtlas ?? Resources.Load<Texture2D>("Maps/springobjects");
        craftablesAtlas = inventoryUi?.CraftablesAtlas;
        buffsAtlas = Resources.Load<NpcCatalog>("NpcCatalog")?.buffsIcons;
        LoadShipments(shipments);
        savingProfession = false;
        professionError = null;
        yield return MigrateLocalProfessions();
        LoadLevels(online?.Snapshot);
        recipes.Clear();
        ReadRecipes(inventoryUi?.CraftingRecipes, cooking: false);
        ReadRecipes(inventoryUi?.CookingRecipes, cooking: true);
        if (levels.Count > 0)
        {
            // Game1.showEndOfNightStuff: "newRecord" once when there are level-up screens.
            GameAudio.Play("newRecord");
            OpenLevel();
        }
        else AfterLevels();

        while (stage != Stage.Hidden) yield return null;
        online = null;
    }

    private void LoadShipments(OnlineShippingEntry[] shipments)
    {
        Array.Clear(totals, 0, totals.Length);
        foreach (var list in categories) list.Clear();
        var lines = NightShipments.Consolidate(shipments, id => online?.ResolveItem(id));
        shippedAnything = lines.Count > 0;
        foreach (var line in lines) categories[NightShipments.Category(line.Id)].Add(line);

        for (int category = 0; category < categories.Length; category++)
        {
            foreach (var shipment in categories[category]) totals[category] += shipment.Value;
            totals[TotalCategory] += totals[category];
        }
    }

    /// <summary>
    /// Game1.showEndOfNightStuff: one LevelUpMenu per Farmer.newLevels entry, in the order gained (the server
    /// keeps the list; a level 5 or 10 passed without its profession is already back in it).
    /// </summary>
    private void LoadLevels(OnlineGameSnapshot snapshot)
    {
        levels.Clear();
        if (snapshot?.newLevels == null) return;
        foreach (var pending in snapshot.newLevels)
            if (pending != null && pending.skill >= 0 && pending.skill < Skills.Length && pending.level is >= 1 and <= 10 &&
                !levels.Contains((pending.skill, pending.level)))
                levels.Add((pending.skill, pending.level));
    }

    /// <summary>The profession picked for a skill at level 5 or 10, from the account's saved choices.</summary>
    private bool HasProfessionFor(int skill, int level)
    {
        var snapshot = online?.Snapshot;
        if (snapshot == null) return true;
        int first = skill * 6;
        return level == 5
            ? snapshot.HasProfession(first) || snapshot.HasProfession(first + 1)
            : snapshot.HasProfession(first + 2) || snapshot.HasProfession(first + 3) ||
              snapshot.HasProfession(first + 4) || snapshot.HasProfession(first + 5);
    }

    /// <summary>Professions used to be kept in PlayerPrefs on one computer; move them to the account.</summary>
    private IEnumerator MigrateLocalProfessions()
    {
        if (online?.Snapshot == null || string.IsNullOrEmpty(account)) yield break;
        for (int skill = 0; skill < Skills.Length; skill++)
            foreach (int level in new[] { 5, 10 })
            {
                string key = ProfessionKey(account, skill, level);
                if (!PlayerPrefs.HasKey(key) || HasProfessionFor(skill, level)) continue;
                bool done = false;
                online.ChooseProfession(skill, level, PlayerPrefs.GetInt(key), _ => done = true);
                while (!done) yield return null;
                PlayerPrefs.DeleteKey(key);
            }
        PlayerPrefs.Save();
    }

    private void ReadRecipes(TextAsset source, bool cooking)
    {
        if (source == null) return;
        var definitions = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, string>>(source.text);
        if (definitions == null) return;
        int conditionIndex = cooking ? 3 : 4;
        foreach (var definition in definitions)
        {
            string[] fields = definition.Value.Split('/');
            if (fields.Length <= conditionIndex || !CraftingPageView.IsRecipe(definition.Key, definition.Value, cooking) ||
                !SkillRecipeRequirement.TryRead(fields[conditionIndex], out int skill, out int level)) continue;
            int tile = int.TryParse(fields[2].Split(' ')[0], out int parsed) ? parsed : -1;
            recipes.Add((skill, level, definition.Key, tile, !cooking && fields[3] == "true", cooking));
        }
    }

    internal static string DateText(int absoluteDay) =>
        $"Ngày {(absoluteDay - 1) % 28 + 1} mùa {Seasons[(absoluteDay - 1) / 28 % 4]}, Năm thứ {(absoluteDay - 1) / 112 + 1}";

    private void Update()
    {
        if (stage == Stage.Hidden) return;
        var key = Keyboard.current;
        var pad = Gamepad.current;
        bool confirm = key?.enterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true;
        bool left = key?.leftArrowKey.wasPressedThisFrame == true || pad?.dpad.left.wasPressedThisFrame == true;
        bool right = key?.rightArrowKey.wasPressedThisFrame == true || pad?.dpad.right.wasPressedThisFrame == true;
        if (stage == Stage.Levels)
        {
            // LevelUpMenu.timerBeforeStart: 250 ms before the screen draws or takes input.
            if (savingProfession || Time.unscaledTime - levelOpenedAt < LevelStartDelay) return;
            // receiveKeyPress: Esc or the menu key is OK, but not a way around choosing a profession.
            bool escape = key?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) ||
                pad?.buttonEast.wasPressedThisFrame == true;
            var (skill, level) = levels[nextLevel];
            if (level is 5 or 10)
            {
                if (left) selectedProfession = 0;
                else if (right) selectedProfession = 1;
                if (confirm && selectedProfession >= 0) AcceptLevel(FirstProfession(skill, level) + selectedProfession);
            }
            else if (confirm || escape) AcceptLevel();
        }
        else if (stage == Stage.Shipping)
        {
            UpdateShipping();
            if (!IntroFinished) return;
            // ShippingMenu.receiveKeyPress / receiveGamePadButton: Esc or the menu key is OK on the summary and nothing on
            // a category's page, where B goes back; the D-pad stands in for the snapped cursor.
            if (detailCategory >= 0)
            {
                if (pad?.buttonEast.wasPressedThisFrame == true || pad?.dpad.left.wasPressedThisFrame == true) PreviousDetail();
                else if (pad?.dpad.right.wasPressedThisFrame == true &&
                    (detailPage + 1) * PageSize < categories[detailCategory].Count) ChangePage(1);
            }
            else if (key?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) ||
                pad != null && (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame ||
                    pad.buttonSouth.wasPressedThisFrame)) BeginMorning();
        }
        else if (stage == Stage.Ledger)
        {
            ledgerElapsed += Time.unscaledDeltaTime;
            // A click left over from the night does not skip the page.
            if (ledgerElapsed >= .3f && (confirm || key?.escapeKey.wasPressedThisFrame == true ||
                GameKeys.Pressed(GameKey.Interact) || pad?.buttonEast.wasPressedThisFrame == true)) CloseLedger();
        }
        else UpdateMorning(confirm);
    }

    private void UpdateShipping()
    {
        float speed = !IntroFinished && Mouse.current?.leftButton.isPressed == true ? 3f : 1f;
        introElapsed += Time.unscaledDeltaTime * speed;
        while (revealedRows < Categories.Length && introElapsed >= RowTime(revealedRows))
        {
            string cue = RowSounds[revealedRows];
            if (revealedRows < TotalCategory && categories[revealedRows].Count == 0) cue = "stoneStep";
            else if (revealedRows == 0 && NightShipments.IsAnimalProduct(categories[0][0].Id)) cue = "cluck";
            GameAudio.Play(cue);
            dials[revealedRows].Start(totals[revealedRows]);
            revealedRows++;
        }
        // MoneyDial counts in its draw, which a category's page replaces.
        if (detailCategory < 0)
            for (int category = 0; category < revealedRows; category++) dials[category].Update(Time.unscaledDeltaTime);
        if (IntroFinished && introEndedAt < 0f) introEndedAt = Time.unscaledTime;
        UpdateSkySprites();
    }

    /// <summary>
    /// Game1.showEndOfNightStuff: the shipping screen only when something was shipped, else SaveGameMenu alone.
    /// </summary>
    private void AfterLevels()
    {
        if (shippedAnything) StartShipping();
        else stage = Stage.Morning;
    }

    private void StartShipping()
    {
        stage = Stage.Shipping;
        // ShippingMenu's constructor: the night song in summer, silence otherwise; rain keeps its own sound.
        if (!rainAtNight) GameAudio.PlayMusic(summer ? "nightTime" : "none");
        skyStartedAt = Time.unscaledTime;
        introEndedAt = -1f;
        skySprites.Clear();
        santaSpawned = ufoSpawned = false;
        santaY = UnityEngine.Random.Range(0, 200);
        ufoY = UnityEngine.Random.Range(0, 200);
    }

    private static float RowTime(int category) => FirstRowTime + category * RowInterval;

    /// <summary>
    /// ShippingMenu.update after the intro, on clear nights except the 28th: rare shooting
    /// stars, a drifting star and birds, plus the Feast of the Winter Star sleigh and the UFO.
    /// </summary>
    private void UpdateSkySprites()
    {
        float now = Time.unscaledTime;
        float width = Screen.width / UiScale;
        // A plain loop: a lambda capturing "now" would allocate every frame.
        for (int index = skySprites.Count - 1; index >= 0; index--)
            if (now - skySprites[index].BornAt > skySprites[index].Life) skySprites.RemoveAt(index);
        // The sleigh starts 3 s after the menu opens (delayBeforeAnimationStart = 3000).
        if (winterFeast && !santaSpawned && now - skyStartedAt >= 3f)
        {
            santaSpawned = true;
            skySprites.Add(new SkySprite { Source = new Rect(640, 800, 32, 16), Frames = 2, Interval = .08f,
                Position = new Vector2(width, santaY), Velocity = new Vector2(-240f, 0f), BornAt = now,
                Life = (width + 200f) / 240f });
        }
        if (introEndedAt < 0f || rainAtNight || fullMoon || stage != Stage.Shipping) return;
        if (ufo && !ufoSpawned)
        {
            ufoSpawned = true;
            skySprites.Add(new SkySprite { Source = new Rect(640, 784, 16, 16), Frames = 4, Interval = .075f,
                Position = new Vector2(width, ufoY), Velocity = new Vector2(-180f, 0f), BornAt = now,
                Life = (width + 100f) / 180f, Bob = true });
        }
        // Chances per 60 Hz frame, scaled to this frame's length.
        float frames = Time.unscaledDeltaTime * 60f;
        bool Roll(double perFrame) => UnityEngine.Random.value < 1f - Mathf.Pow(1f - (float)perFrame, frames);
        float height = UiHeight;
        if (Roll(.001))
        {
            bool flipped = UnityEngine.Random.value < .5f;
            bool streak = UnityEngine.Random.value < .5f;
            skySprites.Add(new SkySprite
            {
                Source = streak ? new Rect(640, 826, 16, 8) : new Rect(258, 1680, 16, 16), Frames = 4, Interval = .04f,
                Rotation = streak ? 180f : 0f, Flip = flipped, BornAt = now, Life = .16f,
                Position = new Vector2(UnityEngine.Random.Range(0f, width), UnityEngine.Random.Range(0f, height / 2f)),
                Velocity = new Vector2(flipped ? -480f : 480f, 480f)
            });
        }
        else if (Roll(.0002))
        {
            skySprites.Add(new SkySprite { Source = new Rect(684, 1075, 1, 1), BornAt = now, Life = (width + 8f) / 15f,
                Position = new Vector2(width, UnityEngine.Random.Range(4f, 256f)), Velocity = new Vector2(-15f, 0f),
                Color = new Color(1f, 1f, 1f, Mathf.Min(1f, .25f + UnityEngine.Random.value)) });
        }
        else if (Roll(.00005))
        {
            int flock = UnityEngine.Random.Range(1, 4);
            for (int bird = 0; bird < flock; bird++)
                foreach (int side in new[] { -1, 1 })
                {
                    float interval = UnityEngine.Random.Range(60, 101) / 1000f;
                    skySprites.Add(new SkySprite { Source = new Rect(640, 752, 16, 16), Frames = 4, Interval = interval,
                        Color = Color.black, BornAt = now, Life = (width + 200f) / 60f, Velocity = new Vector2(-60f, 0f),
                        Position = new Vector2(width + (bird + 1) * UnityEngine.Random.Range(15, 18),
                            height - 192f + side * (bird + 1) * 20f) });
                }
        }
    }

    private void OpenLevel()
    {
        stage = Stage.Levels;
        levelOpenedAt = Time.unscaledTime;
        littleStars.Clear();
    }

    private int FirstProfession(int skill, int level)
    {
        int first = skill * 6;
        // LevelUpMenu.update: level 10 offers the two professions that follow the level 5 choice.
        return level == 5 ? first : first + (online?.Snapshot?.HasProfession(first) == true ? 2 : 4);
    }

    private void AcceptLevel(int profession = -1)
    {
        if (savingProfession) return;
        var (skill, level) = levels[nextLevel];
        if (online == null)
        {
            FinishLevel();
            return;
        }
        // The server removes the level from Farmer.newLevels (and keeps the profession) before moving on:
        // the combat health, the recipes and the sale bonuses all follow its list.
        savingProfession = true;
        professionError = null;
        void Done(string error)
        {
            savingProfession = false;
            if (error != null)
            {
                professionError = error;
                GameAudio.Play("cancel");
                return;
            }
            FinishLevel();
        }
        if (profession >= 0) online.ChooseProfession(skill, level, profession, Done);
        else online.FinishLevelUp(skill, level, Done);
    }

    private void FinishLevel()
    {
        nextLevel++;
        selectedProfession = -1;
        professionError = null;
        stats?.ApplySkillProgress(online?.Snapshot);
        // LevelUpMenu.getLevelPerk / getImmediateProfessionPerk: full health and energy.
        stats?.RestoreHealth(stats.MaxHealth);
        stats?.RestoreStamina(stats.MaxStamina);
        // LevelUpMenu.update: exitThisMenu() plays "bigDeSelect" as each screen closes.
        GameAudio.Play("bigDeSelect");
        if (nextLevel < levels.Count) OpenLevel();
        else AfterLevels();
    }

    private void BeginMorning()
    {
        stage = Stage.Morning;
        // ShippingMenu.okClicked.
        GameAudio.Play("bigDeSelect");
        GameAudio.PlayMusic("none");
    }

    /// <summary>The outro, or SaveGameMenu alone after a night without shipping.</summary>
    private void UpdateMorning(bool confirm)
    {
        morningElapsed += Time.unscaledDeltaTime;
        if (!dawnStarted && (!shippedAnything || morningElapsed >= DawnAt))
        {
            dawnStarted = true;
            clock?.AdvanceDay();
            online?.RequestDaySettlement(day + 1);
            if (shippedAnything) GameAudio.Play("newRecipe");
            return;
        }
        if (!dawnStarted) return;
        sinceDawn += Time.unscaledDeltaTime;
        if (!dawnSoundPlayed && shippedAnything && sinceDawn >= MorningSoundDelay)
        {
            dawnSoundPlayed = true;
            // No rooster and no rain on winter mornings.
            if (!winter) GameAudio.Play(clock?.IsRainingToday == true ? "rainsound" : "rooster");
        }
        if (CanRetry && confirm) online.RequestDaySettlement(day + 1);
        if (!MorningSaved || sinceDawn < SaveMargin) return;
        if (sinceSaved < 0f)
        {
            // SaveGameMenu.complete.
            sinceSaved = 0f;
            GameAudio.Play("money");
            return;
        }
        sinceSaved += Time.unscaledDeltaTime;
        if (sinceSaved >= SavedLength + (shippedAnything ? FinalFade : 0f)) AfterMorning();
    }

    private float ledgerElapsed;

    /// <summary>Once the night is saved: the ended day's income and expenses, when there were any.</summary>
    private void AfterMorning()
    {
        ledgerElapsed = 0f;
        stage = NightLedger.Has(online?.Snapshot?.daySummary, day) ? Stage.Ledger : Stage.Hidden;
    }

    private void CloseLedger()
    {
        GameAudio.Play("bigDeSelect");
        stage = Stage.Hidden;
    }

    private void DrawLedger()
    {
        float w = Screen.width / UiScale, h = UiHeight;
        NightLedger.Draw(online?.Snapshot?.daySummary, date, w, h);
        if (Button(new Rect(w / 2f - 32f, h / 2f + 316f, 64f, 64f), ConfirmIcon) && ledgerElapsed >= .3f) CloseLedger();
    }

    /// <summary>dayPlaqueY: from 128 above the first row down to 64 above the middle.</summary>
    private static float PlaqueTop => UiHeight / 2f - 428f;
    private static float PlaqueRest => UiHeight / 2f - 64f;
    private const float DawnAt = FadeLength + 364f / PlaqueSpeed + PlaquePause;

    private void OnGUI()
    {
        if (stage == Stage.Hidden) return;
        GUI.depth = -10000;
        Rect screen = new(0, 0, Screen.width, Screen.height);
        // Level-ups come in the night, after the screen has faded to black (LevelUpMenu also adds
        // its own Color.Black * 0.5 on top, which changes nothing over black).
        if (stage is Stage.Levels or Stage.Ledger || stage == Stage.Morning && !shippedAnything) Fill(screen, Color.black);
        else if (stage != Stage.Shipping || detailCategory < 0)
        {
            DrawSky();
            if (stage == Stage.Morning)
            {
                // The rows stay while the outro darkens them.
                if (morningElapsed < FadeLength)
                {
                    Matrix4x4 plain = GUI.matrix;
                    GUI.matrix = Matrix4x4.Scale(new Vector3(UiScale, UiScale, 1f));
                    DrawSummary();
                    GUI.matrix = plain;
                }
                Fill(screen, new Color(0, 0, 0, Mathf.Clamp01(morningElapsed / FadeLength)));
            }
        }

        Matrix4x4 previous = GUI.matrix;
        try
        {
            if (stage == Stage.Shipping)
            {
                GUI.matrix = Matrix4x4.Scale(new Vector3(UiScale, UiScale, 1f));
                if (detailCategory >= 0) DrawDetails();
                else DrawSummary();
                return;
            }
            if (stage == Stage.Morning)
            {
                GUI.matrix = Matrix4x4.Scale(new Vector3(UiScale, UiScale, 1f));
                DrawMorning();
                return;
            }
            if (stage == Stage.Ledger)
            {
                GUI.matrix = Matrix4x4.Scale(new Vector3(UiScale, UiScale, 1f));
                if (NightLedger.Has(online?.Snapshot?.daySummary, day)) DrawLedger();
                else stage = Stage.Hidden;
                return;
            }
            GUI.matrix = Matrix4x4.Scale(new Vector3(UiScale, UiScale, 1f));
            if (Time.unscaledTime - levelOpenedAt >= LevelStartDelay) DrawLevel();
        }
        finally { GUI.matrix = previous; }
    }

    /// <summary>
    /// LevelUpMenu.draw: 960 wide in the middle of the screen, 256 + 48 for each bonus line + 64 or 128 for each
    /// new recipe high; a choice of professions keeps that top but is 512 high.
    /// </summary>
    private void DrawLevel()
    {
        const float width = 960f;
        const GameText.Face small = GameText.Face.Small, large = GameText.Face.Dialogue;
        var (skill, level) = levels[nextLevel];
        bool choose = level is 5 or 10;
        var notes = new List<string>(LevelNotes(skill, level));
        int height = 256 + 48 * notes.Count;
        foreach (var recipe in recipes)
            if (recipe.Skill == skill && recipe.Level == level) height += recipe.Big ? 128 : 64;
        int screenWidth = (int)HudCanvas.Width, screenHeight = (int)HudCanvas.Height;
        float x = screenWidth / 2 - 480, y = screenHeight / 2 - height / 2;
        // RepositionOkButton keeps it on the screen; it goes by the height before a choice makes it 512.
        levelOk.Bounds.position = new Vector2(Mathf.Min(width + 4f, screenWidth - 64f - x), Mathf.Min(height - 104f, screenHeight - 64f - y));
        if (choose) height = 512;
        GUI.matrix *= Matrix4x4.Translate(new Vector2(x, y));
        Vector2 mouse = Event.current.mousePosition;
        float ticks = levelTicks.Next();
        DrawStars(ticks);
        StardewUiAtlas.DrawCursorsSprite(new Rect(364f, -20f, 232f, 88f), new Rect(363, 87, 58, 22), Color.white);
        StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 64f, width, height - 64f));
        if (choose) DrawPartitions(width, height);
        DrawSkillIcon(skill, new Rect(56f, 112f, 64f, 64f));
        DrawSkillIcon(skill, new Rect(width - 120f, 112f, 64f, 64f));
        Centered($"{Skills[skill]} cấp {level}", large, 112f);

        if (choose)
        {
            Centered("Chọn một nghề để tiếp tục", small, 160f);
            int first = FirstProfession(skill, level);
            // The whole half of the menu below the partition is the button.
            int over = savingProfession || mouse.y <= 192f || mouse.y >= height || mouse.x <= 0f || mouse.x >= width || mouse.x == 480f
                ? -1 : mouse.x < 480f ? 0 : 1;
            int lit = over >= 0 ? over : selectedProfession;
            DrawProfession(48f, 384f, first, lit == 0, 416f);
            DrawProfession(496f, 848f, first + 1, lit == 1, 432f);
            if (professionError != null) Centered(professionError, small, height + 16f, Color.white);
            if (over >= 0 && Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Event.current.Use();
                AcceptLevel(first + over);
            }
            return;
        }

        float line = 176f;
        foreach (string note in notes)
        {
            Centered(note, small, line);
            line += 48f;
        }
        // "New crafting recipe: Bee House" centred 64 px left, the recipe's icon right after it.
        foreach (var recipe in recipes)
        {
            if (recipe.Skill != skill || recipe.Level != level) continue;
            string text = (recipe.Cooking ? "Công thức nấu ăn mới: " : "Công thức chế tạo mới: ") + RecipeName(recipe.Name, recipe.Tile, recipe.Big, recipe.Cooking);
            float half = GameText.Measure(text, small) / 2f;
            GameText.DrawAt(new Vector2(480f - half - 64f, line + (recipe.Big ? 38f : 12f)), text, small, shadow: GameText.Shadow.None);
            if (recipe.Tile >= 0)
                DrawRecipeIcon(recipe.Big, recipe.Tile, new Rect((int)(480f + half - 48f), line - 16f, 64f, recipe.Big ? 128f : 64f));
            line += recipe.Big ? 136f : 72f;
        }
        if (professionError != null) Centered(professionError, small, height + 16f, Color.white);
        levelOk.Hover(mouse, ticks);
        levelOk.Draw();
        if (!savingProfession && levelOk.Clicked()) AcceptLevel();
    }

    /// <summary>SpriteBatch.DrawString in the middle of the level-up menu.</summary>
    private static void Centered(string value, GameText.Face face, float y, Color? color = null) =>
        GameText.DrawAt(new Vector2(480f - GameText.Measure(value, face) / 2f, y), value, face, color, GameText.Shadow.None);

    /// <summary>CraftingRecipe.DisplayName: the name of what the recipe makes.</summary>
    private string RecipeName(string recipe, int tile, bool big, bool cooking)
    {
        if (cooking) return FarmhouseKitchen.RecipeDisplayName(online, recipe);
        if (tile < 0) return recipe;
        string id = (big ? "big_craftable_" : "object_") + tile;
        return online?.ResolveItem(id)?.displayName ?? ItemNames.Get(id) ?? recipe;
    }

    private static IEnumerable<string> LevelNotes(int skill, int level)
    {
        switch (skill)
        {
            // Strings\UI LevelUp_ExtraInfo_Farming1 (watering can) then Farming2 (hoe).
            case 0: yield return "+1 độ thành thạo bình tưới"; yield return "+1 độ thành thạo cuốc"; break;
            case 1: yield return "+1 độ thành thạo cần câu"; break;
            case 2:
                yield return "+1 độ thành thạo rìu";
                if (level == 1) yield return "Cây đôi khi rơi hạt giống";
                if (level is 4 or 8) yield return "+1 quả mọng mỗi bụi";
                break;
            case 3: yield return "+1 độ thành thạo cuốc chim"; break;
            case 4: yield return "+5 máu tối đa"; break;
        }
    }

    /// <summary>Utility.drawWithShadow of the skill's picture on the buffs sheet.</summary>
    private void DrawSkillIcon(int skill, Rect rect)
    {
        StardewUiAtlas.DrawSheet(buffsAtlas, new Rect(rect.x - 4f, rect.y + 4f, 64f, 64f), SkillIcons[skill], new Color(0f, 0f, 0f, .35f));
        StardewUiAtlas.DrawSheet(buffsAtlas, rect, SkillIcons[skill]);
    }

    private void DrawRecipeIcon(bool big, int index, Rect rect)
    {
        Texture2D atlas = big ? craftablesAtlas : objectsAtlas;
        if (atlas == null || atlas.width < 16) return;
        int columns = atlas.width / 16;
        int rowHeight = big ? 32 : 16;
        int y = index / columns * rowHeight;
        if (y + rowHeight <= atlas.height)
            DrawAtlas(atlas, rect, new Rect(index % columns * 16, y, 16, rowHeight));
    }

    /// <summary>drawHorizontalPartition at 192 and drawVerticalIntersectingPartition down from it.</summary>
    private static void DrawPartitions(float width, float height)
    {
        StardewUiAtlas.DrawHorizontalPartition(192f, width);
        StardewUiAtlas.DrawMenuTile(59, new Rect(448f, 192f, 64f, 64f));
        StardewUiAtlas.DrawMenuTile(63, new Rect(448f, 256f, 64f, height - 320f));
        StardewUiAtlas.DrawMenuTile(62, new Rect(448f, height - 64f, 64f, 64f));
    }

    /// <summary>A profession's name in the dialogue font, its icon and description; green while it is pointed at.</summary>
    private static void DrawProfession(float x, float iconX, int profession, bool lit, float wrap)
    {
        var data = Professions[profession];
        Color color = lit ? Green : GameText.TextColor;
        GameText.DrawAt(new Vector2(x, 256f), data.Name, GameText.Face.Dialogue, color, GameText.Shadow.None);
        StardewUiAtlas.DrawCursorsSprite(new Rect(iconX, 240f, 64f, 64f), new Rect(profession % 6 * 16, 624 + profession / 6 * 16, 16, 16), Color.white);
        GameText.Draw(new Rect(x - 4f, 360f, wrap, 400f), data.Description, GameText.Face.Small, color, shadow: false);
    }

    /// <summary>LevelUpMenu.littleStars: three in a hundred ticks one twinkles around the banner, seven frames of 80 ms.</summary>
    private void DrawStars(float ticks)
    {
        if (Event.current.type != EventType.Repaint) return;
        float now = Time.unscaledTime;
        littleStars.RemoveAll(star => now - star.Born >= .56f);
        if (UnityEngine.Random.value < .03f * ticks)
        {
            var at = new Vector2(0f, UnityEngine.Random.Range(-128, -4) / 20 * 20 + 32);
            at.x = at.y < -72f ? UnityEngine.Random.Range(364, 596)
                : UnityEngine.Random.value >= .5f ? UnityEngine.Random.Range(596, 800) : UnityEngine.Random.Range(252, 348);
            littleStars.Add((at, now));
        }
        foreach (var star in littleStars)
            StardewUiAtlas.DrawCursorsSprite(new Rect(star.At, new Vector2(20f, 20f)),
                new Rect(364 + 5 * (int)((now - star.Born) / .08f), 79, 5, 5), Color.white);
    }

    private static float UiScale => HudCanvas.Scale;

    /// <summary>
    /// ShippingMenu.draw backdrop on the 1080-pixel canvas: everything fades in over the intro
    /// (1 - introTimer / 3500); clear nights show the night hills, rainy ones three cloud layers.
    /// </summary>
    private void DrawSky()
    {
        float scale = UiScale;
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        try
        {
            float w = Screen.width / scale, h = UiHeight;
            float fade = Mathf.Clamp01(introElapsed / IntroLength);
            float weatherX = (Time.unscaledTime - skyStartedAt) * 30f;
            int hillRow = winter ? 1034 : 737;
            Fill(new Rect(0, 0, w, h), Color.black);
            if (rainAtNight)
            {
                Sky(new Rect(0, 0, w, h), new Rect(639, 858, 1, 184), winter ? LightSlateGray : WithAlpha(SlateGray, fade));
                Clouds(w, 32f, weatherX / 2f, WithAlpha(DarkSlateGray, fade));
                Strip(w, h - 192f, new Rect(0, hillRow, 639, 48),
                    winter ? new Color(1, 1, 1, .25f * Mathf.Clamp01(fade - .5f)) : new Color(30 / 255f, 62 / 255f, 50 / 255f, Mathf.Clamp01(fade - .5f)), true);
                Strip(w, h - 128f, new Rect(0, hillRow, 639, 32),
                    winter ? new Color(1, 1, 1, .5f * fade) : new Color(30 / 255f, 62 / 255f, 50 / 255f, fade), false);
                Sky(new Rect(160, h - 104, 40, 40), new Rect(653, 880, 10, 10), new Color(1, 1, 1, fade));
                Clouds(w, -32f, weatherX, WithAlpha(SlateGray, .85f * fade));
                if (stage == Stage.Shipping) DrawSkyEffects(h);
                Clouds(w, -128f, weatherX * 1.5f, WithAlpha(LightSlateGray, fade));
            }
            else
            {
                Sky(new Rect(0, 0, w, h), new Rect(639, 858, 1, 184), new Color(1, 1, 1, fade));
                for (float x = 0; x < w; x += 2556f)
                    Sky(new Rect(x, 0, 2556, 780), new Rect(0, 1453, 639, 195), new Color(1, 1, 1, fade));
                if (fullMoon) DrawMoon(w, fade);
                Strip(w, h - 192f, new Rect(0, hillRow, 639, 48),
                    winter ? new Color(1, 1, 1, .25f * Mathf.Clamp01(fade - .35f)) : new Color(0, 20 / 255f, 40 / 255f, Mathf.Clamp01(fade - .35f)), true);
                Strip(w, h - 128f, new Rect(0, hillRow, 639, 32),
                    winter ? new Color(1, 1, 1, .5f * fade) : new Color(0, 32 / 255f, 20 / 255f, fade), false);
                Sky(new Rect(160, h - 104, 40, 40), new Rect(653, 880, 10, 10), new Color(1, 1, 1, fade));
                if (stage == Stage.Shipping) DrawSkyEffects(h);
            }
        }
        finally { GUI.matrix = previous; }
    }

    private static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b, Mathf.Clamp01(alpha));

    /// <summary>One 61x53 cloud every 244 px from -244, scrolled by the weather offset.</summary>
    private static void Clouds(float width, float y, float offset, Color color)
    {
        for (float x = -244f; x < width + 244f; x += 244f)
            Sky(new Rect(x + offset % 244f, y, 244, 212), new Rect(643, 1142, 61, 53), color);
    }

    /// <summary>A 639 px hill strip at 4x, drawn every 2556 px like the original's two copies.</summary>
    private static void Strip(float width, float y, Rect source, Color color, bool flip)
    {
        for (float x = 0; x < width; x += 2556f)
            Sky(new Rect(x, y, 2556, source.height * 4f), source, color, flip);
    }

    private static void Sky(Rect destination, Rect source, Color color, bool flipX = false)
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null || Event.current.type != EventType.Repaint || color.a <= 0f) return;
        Rect uv = StardewUiAtlas.ToUvCursors(source);
        if (flipX) uv = new Rect(uv.xMax, uv.y, -uv.width, uv.height);
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTextureWithTexCoords(destination, cursors, uv);
        GUI.color = previous;
    }

    /// <summary>
    /// Chimney smoke (a 4 px puff every 50 ms rising and drifting left, fading over 400 frames)
    /// and the rare sky sprites. Neither shows before the intro ends or on the 28th.
    /// </summary>
    private void DrawSkyEffects(float h)
    {
        if (Event.current.type != EventType.Repaint) return;
        float now = Time.unscaledTime;
        if (introEndedAt >= 0f && !fullMoon)
        {
            float since = now - introEndedAt;
            Color puff = rainAtNight ? SlateGray : Color.white;
            int newest = Mathf.FloorToInt(since / .05f);
            for (int k = Mathf.Max(0, newest - 134); k <= newest; k++)
            {
                float frames = (since - k * .05f) * 60f;
                float alpha = 1f - frames * .0025f;
                if (alpha <= 0f) continue;
                // motion.y = -Random(25, 75) / 100 / 4 per frame; acceleration.x = -0.001.
                float rise = (25 + (int)((uint)(k * 2654435761u) % 51u)) / 400f;
                Fill(new Rect(188f - .0005f * frames * (frames + 1f), h - 108f - rise * frames, 4f, 4f),
                    WithAlpha(puff, alpha));
            }
        }
        foreach (var sprite in skySprites)
        {
            float age = now - sprite.BornAt;
            if (age < 0f) continue;
            int frame = (int)(age / sprite.Interval) % Mathf.Max(1, sprite.Frames);
            Rect source = sprite.Source;
            source.x += frame * source.width;
            Vector2 position = sprite.Position + sprite.Velocity * age;
            // yPeriodic: +-8 px over a 1 s loop, with a little shake.
            if (sprite.Bob) position += new Vector2(UnityEngine.Random.Range(-.5f, .5f), Mathf.Sin(age * Mathf.PI * 2f) * 8f);
            var destination = new Rect(position, source.size * sprite.Scale);
            Matrix4x4 previous = GUI.matrix;
            if (sprite.Rotation != 0f) GUIUtility.RotateAroundPivot(sprite.Rotation, destination.center);
            Sky(destination, source, sprite.Color, sprite.Flip);
            GUI.matrix = previous;
        }
    }

    /// <summary>The full moon of the 28th; poking it 11 times shows a face (ShippingMenu).</summary>
    private void DrawMoon(float width, float fade)
    {
        Rect moon = new(width - 176f, 4f, 172f, 172f);
        if (stage == Stage.Shipping && detailCategory < 0 && IntroFinished && moonClicks <= 10 &&
            Event.current.type == EventType.MouseDown && Event.current.button == 0 && moon.Contains(Event.current.mousePosition))
        {
            moonClicks++;
            moonShakeUntil = Time.unscaledTime + .1f;
            GameAudio.Play(moonClicks > 10 ? "shadowDie" : "thudStep");
            Event.current.Use();
        }
        Vector2 shake = Time.unscaledTime < moonShakeUntil
            ? new Vector2(UnityEngine.Random.Range(-1, 2), UnityEngine.Random.Range(-1, 2)) : Vector2.zero;
        Sky(new Rect(moon.position + shake, moon.size), new Rect(642, 835, 43, 43), new Color(1, 1, 1, fade));
        if (moonClicks <= 10) return;
        double ms = Time.unscaledTime * 1000.0;
        bool blink = ms % 4000.0 < 200.0 || (ms % 8000.0 > 7600.0 && ms % 8000.0 < 7800.0);
        Sky(new Rect(new Vector2(width - 136f, 48f) + shake, new Vector2(76f, 84f)),
            new Rect(685, 844 + (blink ? 21 : 0), 19, 21), new Color(1, 1, 1, fade));
    }

    /// <summary>
    /// ShippingMenu summary, centred like the original: rows 108 px apart from centreY - 300,
    /// each a 512x104 label box, six digit cells with a 7-digit MoneyDial and the g sign, then
    /// the item slot and + button for categories that shipped something.
    /// </summary>
    private void DrawSummary()
    {
        float centerX = Mathf.Floor(Screen.width / UiScale / 2f), centerY = UiHeight / 2f;
        float plaqueY = centerY - 428f;
        if (plaqueY >= 0f) SpriteText.DrawScrollCentered(date, centerX, plaqueY);
        // ShippingMenu.CanReceiveInput.
        bool live = IntroFinished && stage == Stage.Shipping;
        for (int category = 0; category < revealedRows; category++)
        {
            float y = centerY - 300f + category * 108f;
            // category.getVector2() + (12, -8), with the row offset num = -20.
            float vx = centerX + 300f, vy = y - 8f;
            if (category < TotalCategory && categories[category].Count > 0)
            {
                // performHoverAction: the + lights up (the next sprite) instead of growing.
                Rect plus = new(centerX + 288f, y, 40f, 44f);
                bool over = live && plus.Contains(Event.current.mousePosition);
                StardewUiAtlas.DrawCursorsSprite(plus, new Rect(over ? 402 : 392, 361, 10, 11));
                if (live && GUI.Button(plus, GUIContent.none, GUIStyle.none))
                {
                    detailCategory = category;
                    detailPage = 0;
                    GameAudio.Play("shwip");
                    return;
                }
                StardewUiAtlas.DrawCursorsSprite(new Rect(vx - 104f, vy - 16f, 96f, 96f), new Rect(293, 360, 24, 24));
                DrawIcon(categories[category][0].Item, new Rect(vx - 88f, vy - 4f, 64f, 64f));
            }
            Box(new Rect(vx - 96f - 512f - 12f, vy - 20f, 512f, 104f));
            SpriteText.Draw(Categories[category], vx - 96f - 512f + 8f, vy + 4f);
            for (int cell = 0; cell < 6; cell++)
                StardewUiAtlas.DrawCursorsSprite(new Rect(vx - 96f - 192f - 24f + cell * 24f, vy + 12f, 28f, 44f),
                    new Rect(355, 476, 7, 11));
            dials[category].Draw(new Vector2(vx - 96f - 192f - 48f + 4f, vy + 20f));
            StardewUiAtlas.DrawCursorsSprite(new Rect(vx - 96f - 64f - 4f, vy + 12f, 36f, 44f), new Rect(408, 476, 9, 11));
        }
        Rect ok = new(centerX + 328f - 144f + 32f, centerY + 236f, 64f, 64f);
        if (!live)
        {
            if (IntroFinished) StardewUiAtlas.DrawCursorsSprite(ok, ConfirmIcon);
        }
        else if (Button(ok, ConfirmIcon)) BeginMorning();
    }

    /// <summary>
    /// ShippingMenu category page: a full-screen menu box, one 68 px row per item with
    /// "Name x{price}g", a dotted leader and the line total; back and forward arrows below.
    /// </summary>
    private void DrawDetails()
    {
        float w = Screen.width / UiScale, h = UiHeight;
        StardewUiAtlas.DrawTextureBox(new Rect(0, 0, w, h), StardewUiAtlas.MenuTiles,
            StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f, true);
        var shipments = categories[detailCategory];
        int first = detailPage * PageSize;
        int last = Mathf.Min(shipments.Count, first + PageSize);
        float x = 32f, y = 32f;
        float dotWidth = SpriteText.Width(" .");
        for (int index = first; index < last; index++, y += 68f)
        {
            var line = shipments[index];
            var slot = new Rect(x, y, 64f, 64f);
            DrawIcon(line.Item, slot);
            StardewUiAtlas.DrawStackCount(slot, (int)Math.Min(line.Quantity, int.MaxValue), line.Id);
            string label = (line.Item?.displayName ?? line.Id) + " x" + line.UnitPrice + "g";
            string value = line.Value + "g";
            var dots = new System.Text.StringBuilder(".");
            float room = w - 96f - SpriteText.Width(label + value);
            for (float filled = 0f; filled < room && dotWidth > 0f; filled += dotWidth) dots.Append(" .");
            SpriteText.Draw(label, x + 64f + 12f, y + 12f);
            SpriteText.Draw(dots.ToString(), x + 80f + SpriteText.Width(label), y + 8f);
            SpriteText.Draw(value, x + w - 64f - SpriteText.Width(value), y + 12f);
        }
        if (Button(new Rect(32f, h - 64f, 48f, 44f), BackIcon)) { PreviousDetail(); return; }
        if (last < shipments.Count && Button(new Rect(w - 32f - 48f, h - 64f, 48f, 44f), ForwardIcon)) ChangePage(1);
    }

    private void PreviousDetail()
    {
        if (detailPage > 0) ChangePage(-1);
        else CloseDetails();
    }

    private void ChangePage(int offset)
    {
        detailPage += offset;
        GameAudio.Play("shwip");
    }

    private void CloseDetails()
    {
        detailCategory = -1;
        GameAudio.Play("shwip");
    }

    private void DrawMorning()
    {
        float w = Screen.width / UiScale, h = UiHeight;
        if (shippedAnything)
        {
            float y = Mathf.Min(PlaqueRest, PlaqueTop + Mathf.Max(0f, morningElapsed - FadeLength) * PlaqueSpeed);
            SpriteText.DrawScrollCentered(dawnStarted ? nextDate : date, w / 2f, y);
            // finalOutroTimer, once saved.
            if (sinceSaved > SavedLength) Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, Mathf.Clamp01((sinceSaved - SavedLength) / FinalFade)));
        }
        if (!dawnStarted) return;
        // SaveGameMenu.draw, in the lower left corner.
        var corner = new Rect(64f, h - 64f, w - 128f, 60f);
        if (sinceSaved >= 0f)
        {
            if (sinceSaved < SavedLength)
            {
                if (Event.current.type != EventType.Repaint) return;
                savedText ??= new SparklingText("Tiến trình của bạn đã được lưu.", LimeGreen, Color.clear, SavedLength * 1000f, 32);
                savedText.Draw(corner.position);
                savedText.Advance(Time.unscaledDeltaTime * 60f);
            }
            else savedText = null;
            return;
        }
        if (CanRetry)
        {
            Rect retry = new(w / 2f - 260f, h / 2f + 60f, 520f, 84f);
            Box(retry);
            GameText.Draw(new Rect(retry.x, retry.y + 20f, retry.width, 48f), "Chưa lưu xong. Thử lại", GameText.Face.Dialogue, centered: true);
            if (GUI.Button(retry, GUIContent.none, GUIStyle.none)) online.RequestDaySettlement(day + 1);
            return;
        }
        // The first dot after half a second, another every 750 ms, then one again.
        int dots = sinceDawn < .5f ? 0 : 1 + (int)((sinceDawn - .5f) / .75f) % 3;
        GameText.Draw(corner, "Đang lưu" + new string('.', dots), GameText.Face.Dialogue, Color.white, shadow: false);
    }

    private static void DrawIcon(ItemData item, Rect rect)
    {
        if (Event.current.type != EventType.Repaint) return;
        Sprite icon = item?.GetIcon();
        if (icon == null) return;
        Rect source = icon.rect;
        float scale = Mathf.Min(rect.width / source.width, rect.height / source.height);
        Vector2 size = source.size * scale;
        DrawAtlas(icon.texture, new Rect(rect.center - size * .5f, size),
            new Rect(source.x, icon.texture.height - source.yMax, source.width, source.height));
    }

    private static void DrawAtlas(Texture2D atlas, Rect destination, Rect source)
    {
        if (atlas != null && Event.current.type == EventType.Repaint)
            GUI.DrawTextureWithTexCoords(destination, atlas, StardewUiAtlas.ToUv(source, atlas.width, atlas.height));
    }

    private static void Box(Rect rect) => StardewUiAtlas.DrawTextureBox(rect,
        StardewUiAtlas.Cursors, new Rect(384, 373, 18, 18), Color.white, 4f, false);

    private static bool Button(Rect rect, Rect source, bool enabled = true)
    {
        bool hover = enabled && rect.Contains(Event.current.mousePosition);
        Rect art = hover ? new Rect(rect.center - rect.size * .55f, rect.size * 1.1f) : rect;
        StardewUiAtlas.DrawCursorsSprite(art, source, enabled ? Color.white : new Color(.58f, .58f, .58f));
        return enabled && GUI.Button(rect, GUIContent.none, GUIStyle.none);
    }

    private static void Fill(Rect rect, Color color)
    {
        if (Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
