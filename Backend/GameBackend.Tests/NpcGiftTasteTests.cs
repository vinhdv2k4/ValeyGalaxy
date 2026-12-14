using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

/// <summary>NpcGiftTastes follows NPC.getGiftTasteForThisItem and NPC.receiveGift.</summary>
[Collection("Database")]
public sealed class NpcGiftTasteTests
{
    private static ItemDefinition Item(string id) => new(id, 999, 0, 0) { Category = "Object" };

    [Theory]
    [InlineData("Abigail", "object_72", GiftTaste.Love)]      // diamond, her own loved item (beats universal like)
    [InlineData("Abigail", "object_330", GiftTaste.Hate)]     // clay
    [InlineData("Penny", "object_74", GiftTaste.Love)]        // prismatic shard: universal love...
    [InlineData("Haley", "object_154", GiftTaste.Hate)]       // sea cucumber, her own hated item
    [InlineData("Abigail", "parsnip", GiftTaste.Dislike)]     // her own disliked item beats universal like
    [InlineData("Sebastian", "object_80", GiftTaste.Like)]    // quartz: universal mineral (-2) like
    [InlineData("Abigail", "object_96", GiftTaste.Dislike)]   // artifacts are disliked...
    [InlineData("Dwarf", "object_96", GiftTaste.Like)]        // ...but not by the Dwarf
    [InlineData("Abigail", "wood", GiftTaste.Dislike)]        // wood, her own disliked item
    [InlineData("Pierre", "object_167", GiftTaste.Hate)]      // Joja Cola: the rival's product
    public void TastesFollowTheOriginalPriority(string npc, string itemId, GiftTaste expected)
    {
        var item = itemId == "wood" ? Item(itemId) with { ObjectIndex = 388 } : Item(itemId);
        Assert.Equal(expected, NpcGiftTastes.TasteFor(npc, item));
    }

    [Fact]
    public void QualityRaisesOnlyGoodGiftsAndBirthdaysMultiplyByEight()
    {
        Assert.Equal(80, NpcGiftTastes.React("Abigail", Item("object_72"), 1).Points);
        Assert.Equal(120, NpcGiftTastes.React("Abigail", Item("object_72@4"), 1).Points);
        Assert.Equal(-40, NpcGiftTastes.React("Abigail", Item("object_330@4"), 1).Points);

        int abigailBirthday = 2 * 28 + 13; // Fall 13
        Assert.True(NpcGiftTastes.IsBirthday("Abigail", abigailBirthday));
        var loved = NpcGiftTastes.React("Abigail", Item("object_72"), abigailBirthday);
        Assert.Equal(640, loved.Points);
        Assert.True(loved.Birthday);
        Assert.Equal(-320, NpcGiftTastes.React("Abigail", Item("object_330"), abigailBirthday).Points);
    }

    [Fact]
    public void ReactionsUseTheNpcsOwnLines()
    {
        string tastes = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "NPCGiftTastes.json"));
        string[] abigail = JsonSerializer.Deserialize<Dictionary<string, string>>(tastes)!["Abigail"].Split('/');
        Assert.Equal(abigail[0], NpcGiftTastes.React("Abigail", Item("object_72"), 1).Line);
        Assert.Equal(abigail[6], NpcGiftTastes.React("Abigail", Item("object_330"), 1).Line);
    }

    [Fact]
    public async Task GiftEndpointReturnsTheReaction()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-gifts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "gifts.db"),
                "NpcGiftTasteTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("giver", "giver@example.com", "Password123!", "Password123!"));
            register.EnsureSuccessStatusCode();
            string token = (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var state = await client.GetAsync("/api/game/state");
            var snapshot = await state.Content.ReadFromJsonAsync<GameSnapshot>();
            var wood = snapshot!.Inventory.First(s => s.ItemId == "wood");

            using var gift = await client.PostAsJsonAsync("/api/game/npc/gift",
                new NpcGiftRequest(Guid.NewGuid(), "Abigail", wood.Slot, "wood"));
            Assert.True(gift.IsSuccessStatusCode, await gift.Content.ReadAsStringAsync());
            var reaction = (await gift.Content.ReadFromJsonAsync<GameSnapshot>())!.GiftReaction;
            Assert.NotNull(reaction);
            Assert.Equal(GiftTaste.Dislike, reaction!.Taste);
            Assert.False(string.IsNullOrWhiteSpace(reaction.Line));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void KeepsakesNeedEightHeartsAndSkipTheSpouse()
    {
        var progress = new PlayerProgress();
        Assert.False(GrandpaSecret.IsDue(progress, "Lewis", GrandpaSecret.KeepsakePoints - 1));
        Assert.True(GrandpaSecret.IsDue(progress, "Lewis", GrandpaSecret.KeepsakePoints));
        progress.GrandpaKeepsakes.Add("Lewis");
        Assert.False(GrandpaSecret.IsDue(progress, "Lewis", 2500));

        progress.Spouse = "Abigail";
        Assert.False(GrandpaSecret.IsDue(progress, "Abigail", 2500));
        Assert.DoesNotContain("Abigail", GrandpaSecret.Required(progress));
        Assert.False(GrandpaSecret.IsDue(progress, "Dwarf", 2500));

        foreach (string npc in GrandpaSecret.Required(progress)) progress.GrandpaKeepsakes.Add(npc);
        Assert.True(GrandpaSecret.AllCollected(progress));
    }
}
