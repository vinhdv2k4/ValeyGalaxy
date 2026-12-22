using DailyEvents;

/// <summary>Where artifact spots come up and what the ground of each map holds.</summary>
public sealed class ArtifactSpotTests
{
    [Fact]
    public void TheMapsSayWhereTheHoeDigs()
    {
        var maps = ForageSpawns.ParseDigTiles(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "DigTiles.txt")));
        Assert.Equal(GameStateEndpoints.ArtifactSpotMaps.Order(), maps.Keys.Order());
        Assert.Equal((80, 65), (maps["Farm"].Width, maps["Farm"].Height));
        foreach (var map in maps.Values)
        {
            var tiles = from x in Enumerable.Range(0, map.Width) from y in Enumerable.Range(0, map.Height) select (x, y);
            Assert.Contains(tiles, tile => map.CanHoldSpot(tile.x, tile.y, false));
            // In summer a spot is always on ground the hoe can till; winter adds the grass.
            Assert.All(tiles.Where(tile => map.CanHoldSpot(tile.x, tile.y, false)), tile => Assert.True(map.CanHoe(tile.x, tile.y)));
            Assert.False(map.CanHoe(-1, 0));
            Assert.False(map.CanHoe(map.Width, map.Height));
        }
        Assert.Contains(Enumerable.Range(0, 130 * 110), tile => maps["Town"].CanHoldSpot(tile % 130, tile / 130, true) &&
            !maps["Town"].CanHoldSpot(tile % 130, tile / 130, false));
    }

    [Fact]
    public void EachMapGivesItsOwnArtifacts()
    {
        var user = Guid.NewGuid();
        // A summer day: neither winter roots nor Rice Shoots.
        double Share(string location, int item)
        {
            int found = 0, n = 0;
            for (int x = 0; x < 100; x++)
                for (int y = 0; y < 100; y++, n++)
                    if (GameStateEndpoints.ArtifactSpotFind(user, 30, location, x, y, 0).ItemId == "object_" + item) found++;
            return found / (double)n;
        }
        // The Chicken Statue (10%) and Ancient Doll (10%) only come from the farm, the Rusty Spoon from Town.
        Assert.InRange(Share("Farm", 113), 0.07, 0.11);
        Assert.Equal(0, Share("Town", 113));
        Assert.True(Share("Town", 110) > 0.05);
        // The Dinosaur Egg (the Mountain's 0.8%) and the Dwarf Scrolls (monsters and mines only).
        Assert.InRange(Share("Mountain", 107), 0.001, 0.02);
        foreach (string map in GameStateEndpoints.ArtifactSpotMaps) Assert.Equal(0, Share(map, 96));
        // Data/Locations: coal, ore and stone as well as clay.
        Assert.True(Share("Town", 378) > 0.05);
        Assert.True(Share("Beach", 330) > 0.2);
        Assert.True(Share("Desert", 390) > 0.05);
    }
}
