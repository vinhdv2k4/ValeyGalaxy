using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DailyEvents;

/// <summary>Artifact spots: the hoe digs each one once, near it, for what that map's ground holds.</summary>
[Collection("Database")]
public sealed class ArtifactSpotTests
{
    private static Dictionary<string, (int X, int Y)[]> Tiles() =>
        ForageSpawns.ParseTiles(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "ForageTiles.txt")));

    [Fact]
    public void EveryArtifactCanBeDugSomewhereAndSpotsAvoidForage()
    {
        string[] maps = { "Town", "BusStop", "Forest", "Mountain", "Railroad", "Backwoods", "Woods", "Beach" };
        var dug = maps.SelectMany(ForageSpawns.ArtifactsOf).ToHashSet();
        int[] artifacts = { 96, 97, 98, 99, 100, 101, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115, 116,
            117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 579, 580, 581, 582, 583, 584, 585, 586, 587, 588, 589 };
        Assert.All(artifacts, artifact => Assert.Contains(artifact, dug));

        var tiles = Tiles();
        for (int day = 1; day <= 60; day++)
            foreach (string map in maps)
            {
                var spots = ForageSpawns.ArtifactSpotsForDay(tiles, map, day);
                Assert.InRange(spots.Count, 1, 2);
                var forage = ForageSpawns.ForDay(tiles, map, day).Select(spot => (spot.X, spot.Y)).ToHashSet();
                Assert.All(spots, spot => Assert.DoesNotContain(spot, forage));
            }
    }

    [Fact]
    public async Task ASpotIsDugOnceAndOnlyUpClose()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-dig-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "dig.db"), "ArtifactSpotTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("digger", "digger@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            int day = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.GameDay;
            var spot = ForageSpawns.ArtifactSpotsForDay(Tiles(), "Town", day)[0];
            Task<HttpResponseMessage> Dig(int x, int y) =>
                client.PostAsJsonAsync("/api/game/artifact-spot/dig", new ForagePickRequest(Guid.NewGuid(), "Town", x, y));
            Task Stand(float x, float y) => client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(x, y, 0, 1, "Town")).ContinueWith(task => task.Result.EnsureSuccessStatusCode());

            // Too far away.
            await Stand(spot.X + 20.5f, 0.5f - spot.Y);
            Assert.Equal(HttpStatusCode.BadRequest, (await Dig(spot.X, spot.Y)).StatusCode);
            await Stand(spot.X + 0.5f, 0.5f - spot.Y - 1f);
            // Not a spot.
            Assert.Equal(HttpStatusCode.BadRequest, (await Dig(spot.X + 1000, spot.Y)).StatusCode);

            var dug = await Dig(spot.X, spot.Y);
            Assert.True(dug.IsSuccessStatusCode, await dug.Content.ReadAsStringAsync());
            var state = (await dug.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.NotNull(state.ArtifactDig);
            // A lost book goes to the library; anything else is in the bag.
            if (state.ArtifactDig!.ItemId == "object_102") Assert.Equal(1, state.LostBooksFound);
            else Assert.Contains(state.Inventory, stack => stack.ItemId == state.ArtifactDig!.ItemId);
            Assert.Contains($"{day}/Town/{spot.X}/{spot.Y}", state.ArtifactSpotsDug);

            // Once dug, the spot gives nothing more.
            var again = (await (await Dig(spot.X, spot.Y)).Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Null(again.ArtifactDig);
            Assert.Equal(state.Inventory.Sum(s => s.Amount), again.Inventory.Sum(s => s.Amount));
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}
