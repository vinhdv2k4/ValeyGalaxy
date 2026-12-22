using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NpcDialogues;

/// <summary>
/// Parity of the villagers' lines with NPC.loadCurrentDialogue / tryToRetrieveDialogue /
/// checkForNewCurrentDialogue and Dialogue.parseDialogueString / getCurrentDialogue / chooseResponse (1.5).
/// </summary>
[Collection("Database")]
public sealed class DialogueParityTests
{
    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static DialogueFacts On(int day, params int[] answered) => new()
    {
        AbsoluteDay = day, Farmer = "Lan", Farm = "Sen", Pet = "Mun", Favorite = "trà", Random = new Random(7),
        Answered = answered.Contains, Time = () => "9:00"
    };

    private static Dictionary<string, string> Keys(params string[] keys) => keys.ToDictionary(key => key);

    private static DialogueText Line(string raw, DialogueFacts? facts = null, IReadOnlyDictionary<string, string>? lines = null) =>
        new(raw, "Key", lines, facts ?? On(1));

    /// <summary>One box: the strings joined by "$b".</summary>
    private static string[] Box(DialogueText text)
    {
        var box = new List<string>();
        do
        {
            box.Add(text.Read().Text);
            if (text.IsQuestion) break;
        } while (text.Next());
        return box.ToArray();
    }

    [Fact]
    public void TheLineOfTheDayFollowsTheKeyOrder()
    {
        string? Pick(int day, int hearts, params string[] keys) =>
            DialogueKeys.ForDay("Robin", Keys(keys), false, On(day), hearts, 21, 4, 5);

        // Day 1 is Monday, spring 1 of year 1; day 113 is Monday, spring 1 of year 2.
        string[] all = { "spring_1", "spring_1_1", "spring_1_2", "spring_Mon10", "spring_Mon4", "spring_Mon4_2", "spring_Mon", "1", "Mon" };
        Assert.Equal("spring_1", Pick(1, 10, all));
        Assert.Equal("spring_1_2", Pick(113, 10, all));
        Assert.Equal("spring_Mon10", Pick(8, 10, all));
        Assert.Equal("spring_Mon4", Pick(8, 9, all));
        Assert.Equal("spring_Mon4_2", Pick(120, 5, all));
        Assert.Equal("spring_Mon", Pick(8, 3, all));
        // Any line of the season comes before any other line; the plain date only counts in year 1.
        Assert.Equal("spring_Mon", Pick(8, 10, "spring_Mon", "8", "Mon10"));
        Assert.Equal("8", Pick(8, 10, "8", "Mon10"));
        Assert.Equal("Mon10", Pick(120, 10, "8", "Mon10"));
        Assert.Equal("8_*", Pick(120, 10, "8_*", "Mon10"));
        Assert.Equal("Mon_2", Pick(113, 0, "Mon", "Mon_2"));
        Assert.Null(Pick(2, 10, "Mon", "Introduction"));

        // Pierre has no day off once the center is open; Caroline and Penny have their own exceptions.
        var open = On(3);
        Assert.Equal("Wed", DialogueKeys.Retrieve("Pierre", Keys("Wed", "Sat"), open, "", 0));
        open.CommunityCenterOpen = true;
        Assert.Equal("Sat", DialogueKeys.Retrieve("Pierre", Keys("Wed", "Sat"), open, "", 0));
        var summer = On(29);
        summer.CommunityCenterOpen = true;
        Assert.Equal("summer_Wed", DialogueKeys.Retrieve("Caroline", Keys("summer_Mon", "summer_Wed"), summer, "summer_", 0));
    }

    [Fact]
    public void RainGivesHalfTheDaysARainyLine()
    {
        var lines = Keys("Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun");
        int rainy = 0;
        for (int day = 1; day <= 400; day++)
        {
            var facts = On(day);
            facts.Raining = true;
            string? first = DialogueKeys.ForDay("Krobus", lines, true, facts, 0, 31, 17, 99);
            Assert.Equal(first, DialogueKeys.ForDay("Krobus", lines, true, facts, 0, 31, 17, 99));
            if (first == DialogueKeys.Rainy) rainy++;
            if (facts.Weekday == "Fri") Assert.NotEqual(DialogueKeys.Rainy, first);
            Assert.NotEqual(DialogueKeys.Rainy, DialogueKeys.ForDay("Krobus", lines, true, On(day), 0, 31, 17, 99));
        }
        Assert.InRange(rainy, 130, 215);
    }

    [Fact]
    public void NewsComesOnceAndPlacesByTileDayAndHearts()
    {
        var heard = new HashSet<string>();
        var facts = On(30);
        facts.Mail = heard.Contains;
        facts.Topics = new[] { "Introduction", "cc_Bus" };
        Assert.Equal("cc_Bus", DialogueKeys.ForTopic("Pam", Keys("cc_Bus", "joja_Begin"), facts));
        heard.Add("Pam_cc_Bus");
        Assert.Null(DialogueKeys.ForTopic("Pam", Keys("cc_Bus", "joja_Begin"), facts));

        // Day 30 is summer 2, a Tuesday.
        string? Place(int hearts, params string[] keys) => DialogueKeys.ForPlace(Keys(keys), facts, "Saloon", 5, 6, hearts);
        Assert.Equal("Saloon_5_6", Place(9, "Saloon_5_6", "Saloon_Tue", "Saloon8", "Saloon"));
        Assert.Equal("Saloon_Tue", Place(9, "Saloon_5_7", "Saloon_Tue", "Saloon8", "Saloon"));
        Assert.Equal("Saloon8", Place(9, "Saloon_Wed", "Saloon10", "Saloon8", "Saloon"));
        Assert.Equal("Saloon", Place(1, "Saloon2", "Saloon"));
        Assert.Equal("summerSaloon", Place(1, "summerSaloon", "Saloon_Tue"));
        // The original never writes the underscore of "summer_Saloon".
        Assert.Null(Place(10, "summer_Saloon", "SaloonWed"));
    }

    [Fact]
    public void ABoxEndsAtEAndTheNextTalkGoesOn()
    {
        var text = Line("Một@$h#$b#Hai$10#$e#%Ba nhìn đi chỗ khác.#$e#Bốn$s[184] lúc %time");
        Assert.Equal(1, text.Read().Portrait);
        Assert.Equal(new[] { "MộtLan", "Hai" }, Box(text));
        Assert.False(text.Finished);
        var third = text.Read();
        Assert.Equal(("Ba nhìn đi chỗ khác.", true), (third.Text, third.Narration));
        Assert.False(text.Next());
        var last = text.Read();
        Assert.Equal(("Bốn lúc 9:00", 2, true), (last.Text, last.Portrait, last.GivesItem));
        Assert.False(text.Next());
        Assert.True(text.Finished);

        // "$k" beside an emotion drops what follows; alone it is taken for one, as the original does.
        var kill = Line("Một$k$s#$e#Hai");
        Assert.Equal(new[] { "Một" }, Box(kill));
        Assert.True(kill.Finished);
        Assert.Equal(2, Line("Một$k#$e#Hai").Count);

        var stack = new DialogueStack();
        stack.Push(Line("Hôm nay"));
        stack.Push(new DialogueText("Ở đây", "Saloon", null, On(1)) { RemoveOnNextMove = true });
        stack.Moved();
        Assert.Equal("Hôm nay", stack.Top.Read().Text);
        stack.Moved();
        Assert.Equal(1, stack.Count);
    }

    [Fact]
    public void ConditionsChooseOneSide()
    {
        var facts = On(1, 17);
        var heard = new HashSet<string>();
        facts.Mail = heard.Contains;
        const string once = "#$1 id#Lần đầu#$e#Thường#$e#Nữa";
        var first = Line(once, facts);
        Assert.Equal(("Lần đầu", "id"), (first.Read().Text, "id"));
        Assert.Equal(1, first.Count);
        Assert.Equal("id", Line(once, facts).Read().OnceId);
        heard.Add("id");
        var later = Line(once, facts);
        Assert.Equal(("Thường", 2), (later.Read().Text, later.Count));
        Assert.Null(Line(once, facts).Read().OnceId);

        Assert.Equal("AA", Line("$p 17#AA|BB#$e#CC", facts).Read().Text);
        Assert.Equal(1, Line("$p 17#AA|BB#$e#CC", facts).Count);
        Assert.Equal(2, Line("$p 18#AA|BB#$e#CC", facts).Count);
        Assert.Equal("BB", Line("$p 18#AA|BB#$e#CC", facts).Read().Text);
        Assert.Equal("AA", Line("$d Joja#AA#$b#A22|BB", facts).Read().Text);
        Assert.Equal("BB", Line("$d cc#AA|BB#$b#B22", facts).Read().Text);
        Assert.Equal("BB", Line("$d bus#AA|BB", facts).Read().Text);
        Assert.Equal(("BB", "AA"), (Line("$d kent#AA|BB", facts).Read().Text, Line("$d kent#AA|BB", On(113)).Read().Text));
        Assert.Equal("BB", Line("$query PLAYER_NPC_RELATIONSHIP current any married roommate#AA#$e#A22|BB#$e#B22", facts).Read().Text);

        Assert.Equal("Anh", Line("Anh^Chị").Read().Text);
        var she = On(1);
        she.Male = false;
        Assert.Equal("Chị Lan", Line("Anh^Chị @", she).Read().Text);
        Assert.Equal("một cô gái", Line("${một chàng trai^một cô gái}$", she).Read().Text);

        // 1.6's "||": another line every week.
        Assert.Equal(("Aa", "Bb", "Aa"), (Line("Aa||Bb", On(3)).Read().Text, Line("Aa||Bb", On(10)).Read().Text, Line("Aa||Bb", On(14)).Read().Text));

        // "$c p": one of two lines, and then the rest goes on.
        var seen = Enumerable.Range(0, 60).Select(_ => Line("#$c .5#AA#$e#BB#$e#CC", new DialogueFacts()).Read().Text).ToHashSet();
        Assert.Equal(new[] { "AA", "BB" }, seen.Order());
        Assert.Equal(2, Line("#$c 1#AA#$e#BB#$e#CC").Count);

        Assert.Equal("Sen, trà, Mun, L, 1", Line("%farm, %favorite, %pet, %firstnameletter, %year").Read().Text);
        Assert.DoesNotContain("%", Line("%adj %noun %noun %place %name %band %book %rival %kid1 %kid2 %season %fork", On(1)).Read().Text);
    }

    [Fact]
    public void AQuestionWaitsForItsAnswerAndIsNotAskedTwice()
    {
        var lines = new Dictionary<string, string>
        {
            ["Sun2"] = "Này.#$q 17/18 Sun_old#Bạn nghĩ sao?#$r 17 0 A17#Không biết.#$r 18 40 A18#Thành ma.#$r 18 5 A17#Khác.",
            ["Sun_old"] = "$p 17#Bạn không biết.|Bạn bảo thành ma.", ["A17"] = "Ừ.", ["A18"] = "Hay đó!$h#$e#Hì hì."
        };
        var ask = new DialogueText(lines["Sun2"], "Sun2", lines, On(7));
        Assert.Equal(new[] { "Này.", "Bạn nghĩ sao?" }, Box(ask));
        Assert.Equal(new[] { "Không biết.", "Thành ma.", "Khác." }, ask.Responses.Select(response => response.Text));
        Assert.All(ask.Responses, response => Assert.Equal("Sun2", response.Origin));
        Assert.Null(ask.Choose(1));
        Assert.Equal(("Hay đó!", 1, "A18"), (ask.Read().Text, ask.Read().Portrait, ask.Read().Key));
        Assert.False(ask.Next());
        Assert.Equal("Hì hì.", ask.Read().Text);

        Assert.Equal(new[] { "Này.", "Bạn bảo thành ma." }, Box(new DialogueText(lines["Sun2"], "Sun2", lines, On(7, 18))));
        Assert.Equal(new[] { "Này.", "Bạn không biết." }, Box(new DialogueText(lines["Sun2"], "Sun2", lines, On(7, 17))));

        var small = Line("$y 'Thấy tiên chưa?_Rồi_Ồ!$h_Chưa_Tớ cũng chưa.*Buồn ghê.$s'");
        Assert.True(small.IsQuestion);
        Assert.Equal("Thấy tiên chưa?", small.Read().Text);
        Assert.Equal(new[] { "Rồi", "Chưa" }, small.Responses.Select(response => response.Text));
        Assert.Equal(new[] { "Tớ cũng chưa.", "Buồn ghê." }, Box(Line(small.Choose(1))));
    }

    /// <summary>No command of the data is ever read out: villagers, rain and festivals, for every kind of farmer.</summary>
    [Fact]
    public void EveryLineOfTheDataIsUnderstood()
    {
        var leftover = new Regex(@"[@#{}|\[\]¦^$]|%(?!\s|$)");
        int read = 0, questions = 0;
        void ReadAll(string where, string raw, IReadOnlyDictionary<string, string>? lines)
        {
            foreach (bool male in new[] { true, false })
            foreach (bool known in new[] { true, false })
            {
                var facts = On(known ? 130 : 5);
                (facts.Male, facts.Answered, facts.Mail) = (male, _ => known, _ => known);
                facts.CommunityCenterOpen = facts.BusRepaired = known;
                var text = new DialogueText(raw, where, lines, facts);
                for (int guard = 0; !text.Finished; guard++)
                {
                    Assert.True(guard < 60, where);
                    bool asks = text.IsQuestion;
                    string said = text.Read().Text;
                    read++;
                    Assert.False(leftover.IsMatch(said), where + ": " + said);
                    if (!asks) { text.Next(); continue; }
                    questions++;
                    foreach (var response in text.Responses)
                    {
                        Assert.False(leftover.IsMatch(response.Text), where + ": " + response.Text);
                        Assert.True(response.Id == -1 && response.Key.StartsWith("quick") || lines!.ContainsKey(response.Key), where + " -> " + response.Key);
                    }
                    if (text.Choose(read % text.Responses.Count) is string reply) ReadAll(where + "/reply", reply, lines);
                }
            }
        }

        foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "ContentData", "Dialogue"), "*.json"))
        {
            string npc = Path.GetFileNameWithoutExtension(file);
            var lines = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
            foreach (var (key, raw) in lines)
                // "%spouse": said to the married only, and nobody is.
                if (!raw.Contains("%spouse")) ReadAll(npc + "/" + key, raw, npc == "rainy" ? null : lines);
                else Assert.StartsWith("married", key);
            if (npc == "rainy") Assert.DoesNotContain(lines.Values, raw => raw.Contains("$1 ") || raw.Contains('['));
        }
        var festivals = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(
            File.ReadAllText(Path.Combine(Root(), "Assets", "Resources", "DailyEvents", "FestivalDialogue.json")))!;
        foreach (var (festival, lines) in festivals)
            foreach (var (npc, raw) in lines) ReadAll(festival + "/" + npc, raw, null);
        Assert.True(read > 8000 && questions > 50, $"{read} strings, {questions} questions");
    }

    // ── The server ───────────────────────────────────────────────────────────────────────────

    private sealed class World : IDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "doan-dialogue-" + Guid.NewGuid().ToString("N"));
        private readonly WebApplicationFactory<Program> factory;
        private readonly HttpClient client;
        private Guid userId;

        public World()
        {
            Directory.CreateDirectory(directory);
            factory = DatabaseTestServer.Create(Path.Combine(directory, "dialogue.db"), "DialogueParitySecret_2026_LongEnoughToSign");
            client = factory.CreateClient();
        }

        public async Task<World> SignIn()
        {
            using var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("talker", "talker@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using var scope = factory.Services.CreateScope();
            userId = (await scope.ServiceProvider.GetRequiredService<GameDb>().Users.SingleAsync(u => u.Username == "talker")).Id;
            return this;
        }

        public async Task Set(int day, (string Npc, int Points)[] friends, Action<PlayerProgress>? change = null, int bagItems = 0)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync(s => s.UserId == userId);
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            state.GameDay = day;
            state.InventoryJson = JsonSerializer.Serialize(Enumerable.Range(0, bagItems).Select(slot => new { Slot = slot, ItemId = "weapon_0", Amount = 1 }));
            foreach (var (npc, points) in friends)
            {
                var row = await db.NpcFriendships.SingleOrDefaultAsync(f => f.UserId == userId && f.NpcName == npc);
                if (row == null) db.NpcFriendships.Add(row = new NpcFriendship { UserId = userId, NpcName = npc });
                progress.FriendshipPoints[npc] = row.Points = points;
            }
            change?.Invoke(progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
            state.Version++;
            await db.SaveChangesAsync();
        }

        public async Task<int> Points(string npc) =>
            (await client.GetFromJsonAsync<NpcFriendshipListResponse>("/api/game/npc/friendships"))!.Friends
            .SingleOrDefault(friend => friend.NpcName == npc)?.Points ?? -1;

        public async Task<NpcGiftLogDto[]> Gifts(string npc) =>
            (await client.GetFromJsonAsync<NpcFriendshipListResponse>("/api/game/npc/friendships"))!.Friends
            .SingleOrDefault(friend => friend.NpcName == npc)?.Gifts ?? [];

        public async Task<GameSnapshot> State() => (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        private async Task<GameSnapshot?> Post<T>(string route, T body, bool accepted)
        {
            using var response = await client.PostAsJsonAsync(route, body);
            Assert.True(response.StatusCode == (accepted ? HttpStatusCode.OK : HttpStatusCode.BadRequest), await response.Content.ReadAsStringAsync());
            return accepted ? await response.Content.ReadFromJsonAsync<GameSnapshot>() : null;
        }

        public Task<GameSnapshot?> Hear(string npc, string key, bool accepted = true) =>
            Post("/api/game/npc/line", new NpcLineRequest(Guid.NewGuid(), npc, key), accepted);

        public Task<GameSnapshot?> Answer(string npc, string key, int choice, bool accepted = true) =>
            Post("/api/game/npc/answer", new NpcAnswerRequest(Guid.NewGuid(), npc, key, choice), accepted);

        public void Dispose()
        {
            client.Dispose();
            factory.Dispose();
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task AnAnswerCountsOnceWithTheFriendshipOfTheData()
    {
        using var world = await new World().SignIn();
        // Day 7 is a Sunday; Abigail's "Sun2" asks what happens after death.
        await world.Set(7, [("Abigail", 600), ("Sam", 100)]);
        await world.Answer("Abigail", "Sun2", 9, accepted: false);
        await world.Answer("Abigail", "fall_Sun", 0, accepted: false);
        await world.Answer("Sam", "Wed", 0, accepted: false);
        await world.Answer("Nobody", "Sun2", 0, accepted: false);
        var state = (await world.Answer("Abigail", "Sun2", 1))!;
        Assert.Equal(640, await world.Points("Abigail"));
        Assert.Equal(new[] { 18 }, state.Dialogue.Answers);
        // Asked once: the same answer, or another, is worth nothing any more.
        await world.Answer("Abigail", "Sun2", 1);
        await world.Answer("Abigail", "Sun2", 4);
        Assert.Equal(640, await world.Points("Abigail"));
        Assert.Equal(new[] { 18 }, (await world.State()).Dialogue.Answers);

        // Sam's answer 8820 leads to the same reply as 20, the first of them, so 20 is what he remembers
        // (Dialogue.chooseResponse): he never asks again.
        await world.Set(3, [("Sam", 100)]);
        Assert.Contains(20, (await world.Answer("Sam", "Wed", 1))!.Dialogue.Answers);
        Assert.Equal(130, await world.Points("Sam"));
        await world.Set(17, [("Sam", 100)]);
        await world.Answer("Sam", "Wed", 1);
        Assert.Equal(100, await world.Points("Sam"));
    }

    [Fact]
    public async Task ABadAnswerCostsFriendshipAndAStrangersChangesNothing()
    {
        using var world = await new World().SignIn();
        // Sam's song, 19 -50.
        await world.Set(3, [("Sam", 100)]);
        await world.Answer("Sam", "Wed", 3);
        Assert.Equal(50, await world.Points("Sam"));
        await world.Set(1, []);
        await world.Answer("Leah", "Mon", 1);
        Assert.Equal(-1, await world.Points("Leah"));
    }

    [Fact]
    public async Task LinesSaidOnceAreRememberedAndSandyGivesOneMilkADay()
    {
        using var world = await new World().SignIn();
        await world.Set(4, [("Haley", 0), ("Sandy", 0)]);
        Assert.Equal(new[] { "Introduction" }, (await world.State()).Dialogue.Topics);
        var heard = (await world.Hear("Haley", "Introduction"))!.Dialogue.Heard;
        Assert.Equal(new[] { "Haley_Introduction" }, heard);
        Assert.Contains("HaleyClothes", (await world.Hear("Haley", "Thu"))!.Dialogue.Heard);
        await world.Hear("Haley", "Sat8", accepted: false);
        // The present of Willy's crab line has its own route (FishPonds.cs).
        await world.Hear("Willy", "FullCrabPond", accepted: false);
        await world.Hear("Sandy", "Sat", accepted: false);

        await world.Set(6, [("Sandy", 0)]);
        Assert.Equal("object_184", (await world.Hear("Sandy", "Sat"))!.Dialogue.Gift);
        var second = (await world.Hear("Sandy", "Sat"))!;
        Assert.Equal(("", 1), (second.Dialogue.Gift, second.Inventory.Single(stack => stack.ItemId == "object_184").Amount));
        // A full bag loses it, for the day too.
        await world.Set(13, [], bagItems: 12);
        Assert.Equal("", (await world.Hear("Sandy", "Sat"))!.Dialogue.Gift);
        Assert.Empty((await world.State()).Dialogue.Topics);
    }

    /// <summary>Utility.ParseGiftReveals: the mark shows nothing, and the gift log knows the taste once the screen is read.</summary>
    [Fact]
    public void ATasteIsGivenAwayByTheScreenThatNamesIt()
    {
        var line = Line("Do you?#$e#I like that.$h%revealtaste:Emily:207#$e#Huh?");
        Assert.False(line.Read().RevealsTaste);
        line.Next();
        var screen = line.Read();
        Assert.Equal(("I like that.", 1, true, false), (screen.Text, screen.Portrait, screen.RevealsTaste, screen.Narration));
        line.Next();
        Assert.False(line.Read().RevealsTaste);
        Assert.Equal(new[] { ("Lewis", 258) }, DialogueKeys.RevealsIn("A fresh blueberry.%revealtaste:Lewis:258"));
        Assert.Empty(DialogueKeys.RevealsIn("Nothing here."));
    }

    [Fact]
    public async Task ATasteHeardGoesToTheGiftLogOnlyWhereItCanBeSaid()
    {
        using var world = await new World().SignIn();
        // Summer 7 is a Sunday.
        await world.Set(35, [("Lewis", 0)]);
        await world.Hear("Lewis", "winter_Sun", accepted: false);
        Assert.Empty(await world.Gifts("Lewis"));
        await world.Hear("Lewis", "summer_Sun");
        await world.Hear("Lewis", "summer_Sun");
        Assert.Equal(new[] { 258 }, (await world.Gifts("Lewis")).Select(gift => gift.Item));
        Assert.Equal(0, await world.Points("Lewis"));
    }

    [Fact]
    public async Task NewsGoesRoundForItsDays()
    {
        using var world = await new World().SignIn();
        async Task<string[]> Topics(int day)
        {
            await world.Set(day, []);
            return (await world.State()).Dialogue.Topics;
        }

        await world.Set(40, [], progress =>
        {
            // Utility.pickFarmEvent: one scene a night, so the boiler finished with the pantry starts no talk.
            progress.Milestones.Rooms.UnionWith(new[] { "vault", "pantry", "boiler" });
            progress.Milestones.RoomDays["boiler"] = progress.Milestones.RoomDays["pantry"] = 40;
            progress.Milestones.RoomDays["vault"] = 41;
            progress.DialogueTopics["joja_Begin"] = 38;
            progress.DialogueTopics["cc_Complete"] = 39;
        });
        Assert.Equal(new[] { "joja_Begin", "cc_Complete" }, (await world.State()).Dialogue.Topics);
        Assert.Equal(new[] { "joja_Begin", "cc_Complete", "cc_Greenhouse" }, await Topics(41));
        Assert.Equal(new[] { "joja_Begin", "cc_Complete", "cc_Greenhouse", "cc_Bus" }, await Topics(42));
        Assert.Equal(new[] { "joja_Begin", "cc_Greenhouse", "cc_Bus" }, await Topics(44));
        Assert.Equal(new[] { "joja_Begin", "cc_Bus" }, await Topics(45));
        Assert.Equal(new[] { "cc_Bus" }, await Topics(49));
        Assert.Contains("Pam_cc_Bus", (await world.Hear("Pam", "cc_Bus"))!.Dialogue.Heard);
        Assert.Empty(await Topics(50));
        await world.Hear("Pam", "cc_Bus", accepted: false);
    }
}
