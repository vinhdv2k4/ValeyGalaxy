using System;
using UnityEngine;

internal sealed class MilestoneWorldView : IDisposable
{
    private readonly MilestoneSprites sprites;
    private readonly Func<string, ItemData> resolveItem;
    private GameLocation location;
    private GameObject root;
    private Sprite candle;
    private Sprite starterGift;
    private string pet, cave;
    private int candles, caveHarvestDay, day, petBreed;
    // Pet.dayUpdate / requestPetWarpHomeEvent: on rainy days and from 8 pm the pet is indoors.
    private bool petIndoors, bowlWatered;
    // Pet.warpToFarmHouse: no clear spot after 50 tries sends the pet to the farm instead. Set by
    // the farmhouse search (day * 2 + 1 for the 8 pm warp), so the farm shows it from then on.
    private static int petOutsideKey = -1;
    private string caveItems = "";
    private bool showStarterGift;
    internal const string StarterGiftId = "starter_gift";
    internal const int StarterGiftX = 4, StarterGiftY = 7;

    internal static bool HasStarterGift(OnlineMilestoneStatus state) =>
        state?.HasSeen(StartupSession.ArrivalEventId) == true && !state.HasSeen(StarterGiftId);

    internal MilestoneWorldView(MilestoneSprites sprites, Func<string, ItemData> resolveItem)
    {
        this.sprites = sprites;
        this.resolveItem = resolveItem;
    }

    internal void Sync(GameLocation map, OnlineMilestoneStatus state, int currentDay)
    {
        if (map == null || state == null) return;
        bool giftPending = map.LocationName == "FarmHouse" && HasStarterGift(state);
        var clock = FarmDayClock.Instance;
        bool indoors = clock != null && (clock.IsRainingToday || clock.TimeOfDay >= 2000);
        if (location == map && pet == state.pet && petBreed == state.petBreed && cave == state.cave && candles == state.candles &&
            caveHarvestDay == state.caveHarvestDay && day == currentDay && showStarterGift == giftPending &&
            petIndoors == indoors && bowlWatered == BowlWatered(state, clock) && caveItems == CaveSignature(state)) return;
        caveItems = CaveSignature(state);
        petIndoors = indoors;
        bowlWatered = BowlWatered(state, clock);
        Dispose();
        location = map;
        pet = state.pet;
        petBreed = state.petBreed;
        cave = state.cave;
        candles = state.candles;
        caveHarvestDay = state.caveHarvestDay;
        day = currentDay;
        showStarterGift = giftPending;
        root = new GameObject("Milestone props");
        root.transform.SetParent(map.transform, false);

        switch (map.LocationName)
        {
            case "Farm":
                PlacePetBowl(map);
                if (!string.IsNullOrEmpty(pet) && (!petIndoors || petOutsideKey == HouseWarpKey())) PlacePet(map, state.petName);
                PlaceCandles(map);
                break;
            case "FarmCave" when !string.IsNullOrEmpty(cave):
                root.AddComponent<FarmCaveView>().Setup(map, cave, state.caveItems, resolveItem, sprites?.caveBat);
                break;
            case "CommunityCenter":
                Place("Bundles", resolveItem("object_770")?.GetIcon(), map.TileCenter(30, 18));
                break;
            case "FarmHouse":
                if (showStarterGift) PlaceStarterGift(map);
                if (!string.IsNullOrEmpty(pet) && petIndoors) PlacePetIndoors(map, state.petName);
                break;
        }
    }

    /// <summary>The adopted cat or dog, roaming the yard in front of the farmhouse.</summary>
    private void PlacePet(GameLocation map, string name)
    {
        Texture2D sheet = sprites?.PetSheet(pet, petBreed);
        if (sheet == null) return;
        var actor = new GameObject(string.IsNullOrEmpty(name) ? pet : name);
        actor.transform.SetParent(root.transform, false);
        // Farm.GetPetStartLocation: one tile left of the bowl and one down (warpCharacter puts
        // Position on that tile; the 96 px box from Position + 16 centres on its right edge).
        actor.AddComponent<PetActor>().Setup(map, sheet, pet == "cat",
            PetActor.StandingOnTile(map, PetBowlX - 1, PetBowlY + 1), 14f);
    }

    private static string CaveSignature(OnlineMilestoneStatus state) => state.caveItems == null ? "" :
        string.Join(";", Array.ConvertAll(state.caveItems, item => $"{item.x},{item.y},{item.itemId}"));

    /// <summary>Farm.petBowlWatered: filled with the watering can today, or by the rain.</summary>
    internal static bool BowlWatered(OnlineMilestoneStatus state, FarmDayClock clock) =>
        clock != null && (clock.IsRainingToday || state != null && state.petBowlWateredDay == clock.Day);

    /// <summary>
    /// Pet.warpToFarmHouse: asleep somewhere in the farmhouse. Sent in from 8 pm (not by a rainy
    /// morning), a cat curls up on the farmer's bed 75% of the time and any pet 5%: one tile left of
    /// the bed spot, drawn over the bed, and the farmer walks through it (isSleepingOnFarmerBed).
    /// </summary>
    private void PlacePetIndoors(GameLocation house, string name)
    {
        Texture2D sheet = sprites?.PetSheet(pet, petBreed);
        if (sheet == null) return;
        var clock = FarmDayClock.Instance;
        bool night = clock != null && !clock.IsRainingToday && clock.TimeOfDay >= 2000;
        // The spot is chosen once a day, like the warp, so the pet does not jump about.
        UnityEngine.Random.State saved = UnityEngine.Random.state;
        UnityEngine.Random.InitState(day * 7919 + (night ? 29 : 17));
        int warpKey = HouseWarpKey();
        Vector2Int bedSpot = FarmHouseFurnishings.BedSpot(house);
        bool onBed = night && (pet == "cat" && UnityEngine.Random.value <= 0.75f || UnityEngine.Random.value <= 0.05f);
        Vector3 standing = default;
        bool found = onBed || PetActor.TryFindHouseSpot(house, bedSpot, out standing);
        UnityEngine.Random.state = saved;
        if (!found)
        {
            // faceDirection(2) and Game1.warpCharacter to Farm.GetPetStartLocation.
            petOutsideKey = warpKey;
            return;
        }
        if (onBed) standing = PetActor.StandingOnTile(house, bedSpot.x - 1, bedSpot.y);
        var actor = new GameObject(string.IsNullOrEmpty(name) ? pet : name);
        actor.transform.SetParent(root.transform, false);
        actor.AddComponent<PetActor>().Setup(house, sheet, pet == "cat", standing, 30f, inside: true, onBed: onBed);
    }

    /// <summary>Which indoor warp today's pet is on: the rainy morning's or the 8 pm one.</summary>
    private int HouseWarpKey()
    {
        var clock = FarmDayClock.Instance;
        bool night = clock != null && !clock.IsRainingToday && clock.TimeOfDay >= 2000;
        return day * 2 + (night ? 1 : 0);
    }

    // Farm.GetMapPropertyPosition("PetBowlLocation", 53, 7): the standard farm map has no such
    // property, so the bowl stands at the default spot left of the farmhouse.
    internal const int PetBowlX = 53, PetBowlY = 7;

    /// <summary>
    /// The pet bowl building (2x2 tiles): the bowl on its boards for the season, with the water
    /// drawn over it when the bowl is filled (by the watering can, or the rain).
    /// </summary>
    private void PlacePetBowl(GameLocation map)
    {
        Texture2D sheet = sprites?.petBowl;
        if (sheet == null) return;
        int season = Mathf.Clamp(FarmDayClock.Instance?.SeasonIndex ?? 0, 0, sheet.height / 32 - 1);
        Vector3 topLeft = map.TileCenter(PetBowlX, PetBowlY) + new Vector3(-0.5f, 0.5f, 0f);
        int order = WorldSortOrder.GetOrder(topLeft.y - 2f);
        // AtlasSprites caches these; they are never destroyed here.
        Sprite bowlSprite = AtlasSprites.FromTop(sheet, 0, season * 32, 32, 32, new Vector2(0f, 1f), 16f, false);
        GameObject bowl = Place("Pet bowl", bowlSprite, topLeft);
        if (bowl == null) return;
        bowl.GetComponent<SpriteRenderer>().sortingOrder = order;
        // Solid like a building: the farmer and the pet walk around it.
        var footprint = bowl.AddComponent<BoxCollider2D>();
        footprint.offset = new Vector2(1f, -1.2f);
        footprint.size = new Vector2(1.9f, 1.4f);
        if (!bowlWatered) return;
        Sprite waterSprite = AtlasSprites.FromTop(sheet, 64, season * 32, 32, 32, new Vector2(0f, 1f), 16f, false);
        GameObject water = Place("Pet bowl water", waterSprite, topLeft);
        if (water != null) water.GetComponent<SpriteRenderer>().sortingOrder = order + 1;
    }

    private void PlaceStarterGift(GameLocation map)
    {
        var atlas = Resources.Load<Texture2D>("Startup/Giftbox");
        if (atlas == null) return;
        starterGift = Sprite.Create(atlas, new Rect(0, atlas.height - 32, 16, 32),
            new Vector2(0.5f, 0.35f), 16f, 0, SpriteMeshType.FullRect);
        GameObject prop = Place("Starter gift", starterGift, map.TileCenter(StarterGiftX, StarterGiftY));
        var footprint = prop.AddComponent<BoxCollider2D>();
        footprint.size = new Vector2(0.8f, 0.65f);
    }

    private void PlaceCandles(GameLocation map)
    {
        Texture2D atlas = sprites?.cursors;
        if (candles <= 0 || atlas == null || atlas.width < 579 || atlas.height < 1990) return;
        candle = Sprite.Create(atlas, new Rect(577, atlas.height - 1990, 2, 5), Vector2.one * 0.5f, 16f);
        Vector3[] offsets = { new(-0.8f, 0.6f), new(-0.45f, 1.15f), new(0.65f, 1.15f), new(0.95f, 0.6f) };
        for (int i = 0; i < Mathf.Min(candles, offsets.Length); i++)
            Place("Grandpa candle " + (i + 1), candle, map.TileCenter(8, 7) + offsets[i], new Color(1f, 0.87f, 0.52f));
    }

    private GameObject Place(string name, Sprite sprite, Vector3 position, Color? tint = null)
    {
        if (sprite == null) return null;
        var prop = new GameObject(name);
        prop.transform.SetParent(root.transform, false);
        prop.transform.position = position;
        var visual = prop.AddComponent<SpriteRenderer>();
        visual.sprite = sprite;
        visual.color = tint ?? Color.white;
        visual.sortingOrder = WorldSortOrder.GetOrder(position.y, 0f, 20);
        return prop;
    }

    public void Dispose()
    {
        if (root != null) UnityEngine.Object.Destroy(root);
        if (candle != null) UnityEngine.Object.Destroy(candle);
        if (starterGift != null) UnityEngine.Object.Destroy(starterGift);
        root = null;
        candle = null;
        starterGift = null;
    }
}
