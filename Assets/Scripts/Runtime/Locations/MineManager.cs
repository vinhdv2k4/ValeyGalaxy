using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Manages mine floor state, top-left floor indicator plaque, and elevator interaction.
/// </summary>
public sealed class MineManager : MonoBehaviour
{
    private static MineManager instance;
    public static MineManager Instance => instance;

    public static int CurrentFloor { get; set; } = 0;
    private int floorTextFor = int.MinValue;
    private string cachedFloorText = "";

    /// <summary>Changes on every arrival on a floor; a rebuilt floor's rocks can be mined again.</summary>
    internal static int FloorVisit { get; set; }
    public static bool ForceInMine { get; set; } = false;
    /// <summary>MineShaft.stonesLeftOnThisLevel of the current floor visit.</summary>
    internal static int StonesLeft { get; set; }
    internal static int LastElevatorStop =>
        Mathf.Clamp(LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot
            ?.deepestMineFloor ?? 0, 0, 120) / 5 * 5;

    public static bool IsInMine
    {
        get
        {
            if (ForceInMine) return true;
            string loc = LocationManager.Instance?.CurrentLocation?.LocationName ?? "";
            if (string.IsNullOrEmpty(loc) && UnityEngine.SceneManagement.SceneManager.GetActiveScene() != null)
                loc = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;

            return loc.Equals("Mine", System.StringComparison.OrdinalIgnoreCase) ||
                   int.TryParse(loc, out _);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInstance()
    {
        if (instance == null)
        {
            var go = new GameObject("MineManager");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MineManager>();
            instance.enabled = true;
        }
    }

    private void Awake()
    {
        if (instance == null) instance = this;
        else if (instance != this)
        {
            Destroy(gameObject);
            return;
        }
    }

    public static void SetFloor(int floor)
    {
        LocationManager.Instance?.WarpFarmerToMineFloor(floor, true);
    }

    /// <summary>The Skull Cavern's floors are mine levels 121 and down (its floor 1 is level 121).</summary>
    internal const int SkullCavernTop = 121, SkullCavernBottom = 1120;

    internal static bool IsMineFloor(string locationName) =>
        int.TryParse(locationName, out int floor) && (floor is >= 1 and <= 120 || floor == 77377 || IsSkullCavern(floor));

    internal static bool IsSkullCavern(int floor) => floor is >= SkullCavernTop and <= SkullCavernBottom;

    /// <summary>
    /// MineShaft.loadLevel for the Skull Cavern: a map 1-39 picked for the day, never a multiple of
    /// five; level 220 always gets map 10.
    /// </summary>
    private static int SkullCavernTemplate(int floor)
    {
        if (floor == 220) return 10;
        int day = FarmDayClock.Instance?.Day ?? 1;
        var random = new System.Random(unchecked(day * 7919 + floor * 100));
        int previous = floor > SkullCavernTop ? SkullCavernTemplateRaw(floor - 1, day) : -1;
        int map = random.Next(40);
        while (map == previous || map % 5 == 0) map = random.Next(40);
        return map;
    }

    private static int SkullCavernTemplateRaw(int floor, int day)
    {
        if (floor == 220) return 10;
        var random = new System.Random(unchecked(day * 7919 + floor * 100));
        int map = random.Next(40);
        while (map % 5 == 0) map = random.Next(40);
        return map;
    }

    /// <summary>Maps 30-39 of the cavern are its dark floors (mine_desert_dark, loadedDarkArea).</summary>
    internal static bool IsDarkSkullFloor(int floor) => IsSkullCavern(floor) && RoomTemplate(floor) % 40 >= 30;

    internal static int RoomTemplate(int floor)
    {
        if (IsSkullCavern(floor)) return SkullCavernTemplate(floor);
        if (floor is 120 or 77377) return floor;
        int cycle = floor % 40;
        if (cycle == 20) return 20;
        return floor % 10 == 0 ? 10 : cycle;
    }

    public static bool TryInteract(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        var manager = LocationManager.Instance;
        if (!IsInMine || manager == null || manager.IsWarping) return false;
        if (MineTreasure.TryInteract(manager.CurrentLocation, pointer, standing, facing)) return true;
        var buildings = manager.CurrentLocation?.transform.Find("Buildings")?.GetComponent<Tilemap>();
        if (buildings == null) return false;
        Vector3Int origin = buildings.WorldToCell(standing);
        for (int y = -2; y <= 2; y++)
        for (int x = -2; x <= 2; x++)
        {
            Vector3Int cell = origin + new Vector3Int(x, y, 0);
            int index = TileSpriteIndex.Get(buildings.GetSprite(cell));
            if (index != 112 && index != 115 && index != 173 && index != 174) continue;
            Vector2 center = buildings.GetCellCenterWorld(cell);
            Vector2 delta = center - (Vector2)standing;
            if (delta.sqrMagnitude > 4f) continue;
            if (pointer.HasValue)
            {
                Vector3Int clicked = buildings.WorldToCell(pointer.Value);
                bool doorArt = (index == 112 || index == 115) && clicked.x == cell.x &&
                    clicked.y >= cell.y && clicked.y <= cell.y + 2;
                if (clicked != cell && !doorArt) continue;
            }
            else if (delta.sqrMagnitude > 0.25f && Vector2.Dot(delta.normalized, facing) < 0.4f) continue;

            if (index == 112)
            {
                if (CurrentFloor > 120) return false;
                if (LastElevatorStop < 5)
                    NpcConversation.ShowNotice("Thang máy chưa hoạt động. Hãy xuống đến tầng 5 trước.");
                else MineElevatorUI.Open(CurrentFloor, LastElevatorStop, SetFloor);
            }
            // MineShaft.checkAction 115: a question ("ExitMine") before leaving by the way up.
            else if (index == 115 && CurrentFloor > 0) AskToLeave(manager);
            else if (index == 115) manager.WarpFarmerToMineFloor(0, false);
            else if (index == 174) SkullCavernShaft.Enter(manager, CurrentFloor);
            else
            {
                // Mine.tbin also contains the separate quarry portal at (67, 9).
                int next = CurrentFloor == 0 && cell.x == 67 ? 77377 : CurrentFloor + 1;
                if (CurrentFloor == 120 || CurrentFloor >= SkullCavernBottom) return false;
                GameAudio.Play("stairsdown");
                manager.WarpFarmerToMineFloor(next, false);
            }
            return true;
        }
        return false;
    }

    /// <summary>
    /// The "ExitMine" question (Mines_LeaveMine / Mines_DoNothing). Leaving the Skull Cavern goes back
    /// to its door, the mines to their entrance.
    /// </summary>
    private static void AskToLeave(LocationManager manager)
    {
        int floor = CurrentFloor;
        NpcConversation.ShowChoices(" ", new (string, System.Action)[]
        {
            ("Rời khỏi mỏ", () =>
            {
                if (manager == null || manager.IsWarping || CurrentFloor != floor) return;
                if (IsSkullCavern(floor))
                {
                    GameAudio.Play("stairsdown");
                    manager.WarpFarmer("SkullCave", 3, 4, Vector2.down);
                }
                else manager.WarpFarmerToMineFloor(0, false);
            }),
            ("Không làm gì", () => { })
        });
    }

    private static readonly System.Collections.Generic.Dictionary<Vector3Int, SpriteRenderer> HoedTiles = new();
    private static int hoedVisit;
    // HoeDirt.drawGuide: the sheet cell for the mask of tilled neighbours (up 1, right 2, down 4, left 8).
    private static readonly int[] HoeDirtGuide = { 0, 12, 13, 9, 4, 8, 1, 5, 15, 11, 14, 10, 3, 7, 2, 6 };

    /// <summary>
    /// HoeDirt.draw in a mine: hoeDirtDark (shouldShowDarkHoeDirt), the plain sheet in the Skull Cavern;
    /// each tile joins its tilled neighbours. Drawn on the floor under everything standing on it.
    /// </summary>
    private static void DrawHoedTile(GameLocation location, Tilemap back, Vector3Int cell, PlayerFarmingInteractor farming)
    {
        Texture2D sheet = IsSkullCavern(CurrentFloor) ? farming != null ? farming.HoeDirtAtlas : null
            : SeasonalTextures.Find("hoeDirtDark");
        if (sheet == null) { HoedTiles[cell] = null; return; }
        var go = new GameObject("Mine Hoe Dirt");
        go.transform.SetParent(location.transform, false);
        go.transform.position = back.GetCellCenterWorld(cell);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sortingOrder = WorldSortOrder.LayerPaths + 1;
        HoedTiles[cell] = renderer;
        foreach (Vector3Int around in new[] { cell, cell + Vector3Int.up, cell + Vector3Int.right, cell + Vector3Int.down, cell + Vector3Int.left })
        {
            if (!HoedTiles.TryGetValue(around, out SpriteRenderer tile) || tile == null) continue;
            int mask = (HoedTiles.ContainsKey(around + Vector3Int.up) ? 1 : 0) | (HoedTiles.ContainsKey(around + Vector3Int.right) ? 2 : 0) |
                (HoedTiles.ContainsKey(around + Vector3Int.down) ? 4 : 0) | (HoedTiles.ContainsKey(around + Vector3Int.left) ? 8 : 0);
            int index = HoeDirtGuide[mask];
            tile.sprite = AtlasSprites.FromTop(sheet, index % 4 * 16, index / 4 * 16, 16, 16, new Vector2(0.5f, 0.5f));
        }
    }

    /// <summary>
    /// Hoe.DoFunction in the mines: a barrel on the tile takes the blow (a heavy hitter); untilled Diggable
    /// dirt is hoed ("hoeHit", row 12) and checkForBuriedItem rolls on the server. Not in the quarry.
    /// </summary>
    internal static void TryHoe(Transform user, Vector3 standing, Vector2 facing, InventorySlot item,
        PlayerInventory inventory, PlayerFarmingInteractor farming)
    {
        var location = LocationManager.Instance?.CurrentLocation;
        if (!IsInMine || CurrentFloor <= 0 || CurrentFloor == 77377 || location == null) return;
        Vector3 target = standing + (Vector3)(facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.down);
        foreach (Collider2D hit in Physics2D.OverlapCircleAll(target, 0.4f))
        {
            var barrel = hit.GetComponentInParent<MineBarrel>();
            if (barrel == null || barrel.IsBroken) continue;
            barrel.Hit(new ItemUseContext(user, facing, item, inventory, farming));
            return;
        }
        var back = location.transform.Find("Back")?.GetComponent<Tilemap>();
        var spawner = location.GetComponent<MineMonsterSpawner>();
        if (back == null || spawner == null || !spawner.IsDiggable(target)) return;
        Vector3Int cell = back.WorldToCell(target);
        Vector3 center = back.GetCellCenterWorld(cell);
        // isTileOccupied: nothing may stand on it.
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(center, Vector2.one * 0.6f, 0f))
            if (!hit.isTrigger && hit.GetComponentInParent<CharacterMotor>() == null) return;
        if (hoedVisit != FloorVisit)
        {
            foreach (SpriteRenderer tile in HoedTiles.Values) if (tile != null) Object.Destroy(tile.gameObject);
            HoedTiles.Clear();
            hoedVisit = FloorVisit;
        }
        // A tile already hoed is HoeDirt: the hoe does not dig it again.
        if (HoedTiles.ContainsKey(cell)) return;
        DrawHoedTile(location, back, cell, farming);
        GameAudio.Play("hoeHit");
        SheetAnimationEffect.DirtKick(center);
        var online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        if (online == null) return;
        online.MineObject("dig", CurrentFloor, Mathf.FloorToInt(center.x), Mathf.FloorToInt(-center.y), null,
            (finds, error) =>
            {
                if (error == null) MineFinds.Show(finds, center);
                else if (!ApiErrorCodes.Is(error, ApiErrorCodes.ResourceCollected)) NpcConversation.ShowNotice(error);
            });
    }

    internal static bool TryGetArrivalPosition(GameLocation location, bool lobby, int sourceFloor,
        bool byElevator, out Vector3 position)
    {
        position = default;
        if (lobby)
        {
            // ExitMine_Leave and MineElevatorMenu use different Mine.tbin tiles.
            Vector3Int cell = byElevator ? new Vector3Int(17, -4, 0)
                : sourceFloor == 77377 ? new Vector3Int(67, -10, 0) : new Vector3Int(23, -8, 0);
            Grid grid = location.GetComponent<Grid>();
            position = grid != null ? grid.GetCellCenterWorld(cell)
                : location.transform.TransformPoint((Vector3)cell + new Vector3(0.5f, 0.5f, 0f));
            return true;
        }

        var buildings = location.transform.Find("Buildings")?.GetComponent<Tilemap>();
        if (buildings == null) return false;
        int wanted = byElevator ? 112 : 115;
        for (int attempt = 0; attempt < (byElevator ? 2 : 1); attempt++, wanted = 115)
        foreach (Vector3Int cell in buildings.cellBounds.allPositionsWithin)
        {
            if (TileSpriteIndex.Get(buildings.GetSprite(cell)) != wanted) continue;
            position = buildings.GetCellCenterWorld(cell + Vector3Int.down);
            return true;
        }
        return false;
    }

    public static void OnRockBroken(Vector3 position, int luckBonus)
    {
        var location = LocationManager.Instance?.CurrentLocation;
        if (!IsInMine || CurrentFloor <= 0 || CurrentFloor == 120 || CurrentFloor >= SkullCavernBottom || location == null) return;
        var buildings = location.transform.Find("Buildings")?.GetComponent<Tilemap>();
        if (buildings == null) return;
        // MineShaft.checkStoneForItems: stonesLeftOnThisLevel counts the stones chooseStoneType laid (not the
        // ore clumps) and drops with every stone broken; 2% + 1 / stones left + luck, 4% more with no
        // monster on the floor, always for the last stone. Never on a floor whose monsters must all die.
        StonesLeft--;
        var monsters = location.GetComponent<MineMonsterSpawner>();
        if (monsters != null && monsters.IsInfestedFloor) return;
        int enemies = 0;
        foreach (MineMonsterInstance monster in location.GetComponentsInChildren<MineMonsterInstance>())
            if (monster.isActiveAndEnabled) enemies++;
        float dailyLuck = FarmDayClock.Instance?.DailyLuck ?? 0f;
        double chance = 0.02 + 1.0 / Mathf.Max(1, StonesLeft) + luckBonus / 100.0 + dailyLuck / 5.0 +
            (enemies == 0 ? 0.04 : 0.0);
        if (StonesLeft != 0 && Random.value >= chance) return;
        TryPlaceDownLadder(buildings, buildings.WorldToCell(position));
    }

    /// <summary>
    /// MineShaft.monsterDrop: a slain monster leaves a ladder on its stone tile 15% of the time; on a floor
    /// whose monsters must all die (infested), the last one always does, under the way up when its own tile
    /// will not take one ("newArtifact" and the global message).
    /// </summary>
    internal static void OnMonsterKilled(Vector3 position)
    {
        var location = LocationManager.Instance?.CurrentLocation;
        if (!IsInMine || CurrentFloor <= 0 || CurrentFloor == 120 || CurrentFloor >= SkullCavernBottom || location == null) return;
        var buildings = location.transform.Find("Buildings")?.GetComponent<Tilemap>();
        if (buildings == null) return;
        var spawner = location.GetComponent<MineMonsterSpawner>();
        bool mustKill = spawner != null && spawner.IsInfestedFloor;
        int enemies = 0;
        foreach (MineMonsterInstance monster in location.GetComponentsInChildren<MineMonsterInstance>())
            if (monster.isActiveAndEnabled) enemies++;
        if (mustKill ? enemies > 1 : Random.value >= 0.15f) return;
        Vector3Int cell = buildings.WorldToCell(position);
        var farmer = LocationManager.Instance?.LocalFarmer;
        bool underFarmer = farmer != null && buildings.WorldToCell(farmer.transform.position) == cell;
        var resources = location.GetComponent<MineResourceSpawner>();
        if (!underFarmer && resources != null && resources.IsClearStoneTile(cell))
        {
            if (TryPlaceDownLadder(buildings, cell, mustKill)) GameAudio.Play("hoeHit");
            return;
        }
        if (!mustKill || !TryGetArrivalPosition(location, false, CurrentFloor, false, out Vector3 entrance)) return;
        if (TryPlaceDownLadder(buildings, buildings.WorldToCell(entrance), true))
        {
            GameAudio.Play("newArtifact");
            HudToast.Show("Lối xuống tầng dưới đã hiện ra.");
        }
    }

    internal static bool TryPlaceDownLadder(Tilemap buildings, Vector3Int cell, bool evenIfOneExists = false)
    {
        if (buildings == null || buildings.HasTile(cell)) return false;
        Sprite sheetSprite = null;
        foreach (Vector3Int tile in buildings.cellBounds.allPositionsWithin)
        {
            Sprite sprite = buildings.GetSprite(tile);
            int index = TileSpriteIndex.Get(sprite);
            if ((index == 173 || index == 174) && !evenIfOneExists) return false;
            if (index == 112 || index == 115) sheetSprite = sprite;
        }
        if (sheetSprite == null) return false;
        // MineShaft.createLadderDown: in the Skull Cavern one ladder in five is a shaft (174).
        bool shaft = IsSkullCavern(CurrentFloor) && Random.value < 0.2f;
        Sprite ladderSprite = ItemData.CreateAtlasSprite(sheetSprite.texture, shaft ? 174 : 173);
        if (ladderSprite == null) return false;
        var ladder = ScriptableObject.CreateInstance<Tile>();
        ladder.name = shaft ? "Mine shaft" : "Mine ladder down";
        ladder.sprite = ladderSprite;
        ladder.colliderType = Tile.ColliderType.None;
        buildings.SetTile(cell, ladder);
        return true;
    }

    private void OnGUI()
    {
        // Don't draw if full inventory is open
        if (FullInventoryMenuUI.IsOpen) return;

        // Draw top-left mine floor indicator plaque if in mine/cave
        if (IsInMine)
        {
            Matrix4x4 previous = HudCanvas.Begin(HudCanvas.BarsDepth + 1);
            DrawMineFloorIndicator();
            HudCanvas.End(previous);
        }
    }

    /// <summary>
    /// Renders the mine floor indicator at top-left.
    /// </summary>
    private void DrawMineFloorIndicator()
    {
        const float scale = 4f;
        const float x = 16f;
        const float y = 16f;
        const float capW = 3f * scale; // 12px
        const float plaqueH = 17f * scale; // 68px

        // OnGUI runs a few times a frame; only build the label when the floor changes.
        if (floorTextFor != CurrentFloor)
        {
            floorTextFor = CurrentFloor;
            // The Skull Cavern counts its own floors from 1.
            cachedFloorText = (IsSkullCavern(CurrentFloor) ? CurrentFloor - 120 : CurrentFloor).ToString();
        }
        string floorText = cachedFloorText;
        Texture2D font = StardewUiAtlas.FontBold;

        // Text measurements: each glyph is 8 * 2 = 16px wide, 16 * 2 = 32px high
        const float textScale = 2f;
        float textW = floorText.Length * (8f * textScale);
        float textH = 16f * textScale;

        float midW = Mathf.Max(28f, textW + 16f);
        float totalW = capW * 2f + midW;

        // Draw Plaque Left Cap
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y, capW, plaqueH), StardewUiAtlas.MineLevelPlaqueLeft);

        // Draw Plaque Mid Repeating
        StardewUiAtlas.DrawCursorsSprite(new Rect(x + capW, y, midW, plaqueH), StardewUiAtlas.MineLevelPlaqueMid);

        // Draw Plaque Right Cap
        StardewUiAtlas.DrawCursorsSprite(new Rect(x + capW + midW, y, capW, plaqueH), StardewUiAtlas.MineLevelPlaqueRight);

        // Draw Red Floor Number inside plaque
        Color oldColor = GUI.color;
        // MineShaft.drawAboveAlwaysFrontLayer: SpriteText colour 4 (white) for floors 0-10 and dark floors,
        // 6 (lime green) for 11-29, 7 (cyan) for 40-79, 2 (red) for 80-120, 3 (purple) in the Skull Cavern.
        GUI.color = FloorNumberColor(CurrentFloor);
        float tx = x + (totalW - textW) * 0.5f;
        float ty = y + (plaqueH - textH) * 0.5f - 2f;
        NpcBitmapText.Draw(font, new Rect(tx, ty, textW + 8f, textH + 4f), floorText, textScale);
        GUI.color = oldColor;
        // A floor whose monsters must all die shows the skull (Cursors 192, 324, 7 x 10) after the number.
        var spawner = LocationManager.Instance?.CurrentLocation?.GetComponent<MineMonsterSpawner>();
        if (spawner != null && spawner.IsInfestedFloor)
        {
            StardewUiAtlas.DrawCursorsSprite(new Rect(x + totalW + 20f, y + 4f, 28f, 40f), new Rect(192, 324, 7, 10));
        }
    }

    internal static Color FloorNumberColor(int floor)
    {
        if (IsSkullCavern(floor)) return IsDarkSkullFloor(floor) ? Color.white : new Color(110 / 255f, 43 / 255f, 1f);
        if (floor == 77377) return new Color(110 / 255f, 43 / 255f, 1f);
        bool area0 = floor <= 10 || floor is >= 30 and < 40;
        // isDarkArea: floors 31-39 and 111-119 (and 110, a _dark map); never the frozen floors.
        bool dark = floor % 40 > 30 && floor is < 40 or >= 80 || floor is >= 110 and < 120;
        if (area0 || dark) return Color.white;
        if (floor < 40) return new Color(50 / 255f, 205 / 255f, 50 / 255f);
        if (floor < 80) return Color.cyan;
        return Color.red;
    }
}
