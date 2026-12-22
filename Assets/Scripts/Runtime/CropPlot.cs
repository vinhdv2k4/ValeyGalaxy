using UnityEngine;
using UnityEngine.Events;

public sealed class CropPlot : MonoBehaviour
{
    public Transform cropAnchor;
    [SerializeField] private bool tilled;
    [SerializeField] private bool planted;
    [SerializeField] private bool watered;
    [SerializeField] private ItemData plantedSeed;
    [SerializeField] private CropDefinition cropDefinition;
    [SerializeField] private int currentPhase;
    [SerializeField] private int dayOfCurrentPhase;
    [SerializeField] private int regrowDaysRemaining;
    [SerializeField] private bool harvestedBefore;
    [SerializeField] private bool dead;
    [SerializeField] private SpriteRenderer soilRenderer;
    [SerializeField] private SpriteRenderer waterRenderer;
    [SerializeField] private SpriteRenderer cropRenderer;
    [SerializeField] private UnityEvent onTilled = new();
    [SerializeField] private UnityEvent onPlanted = new();
    [SerializeField] private UnityEvent onWatered = new();

    public bool IsTilled => tilled;
    public bool IsPlanted => planted;
    public bool IsWatered => watered;
    public ItemData PlantedSeed => plantedSeed;
    internal bool MatchesPlant(ItemData seed, CropDefinition definition) =>
        plantedSeed?.itemId == seed.itemId && cropDefinition == definition;
    /// <summary>Withered when its season ended (the server decides): cleared, never harvested.</summary>
    public bool IsDead => planted && dead;
    public bool IsReadyToHarvest => planted && !dead && cropDefinition != null &&
        currentPhase >= cropDefinition.FinalPhase && regrowDaysRemaining <= 0;
    public ItemData HarvestItem => IsReadyToHarvest ? cropDefinition.harvestItem : null;
    public bool HarvestRequiresScythe => cropDefinition != null && cropDefinition.requiresScythe;

    private Texture2D soilAtlas;
    private static readonly int[] DrawGuide = { 0, 12, 13, 9, 4, 8, 1, 5, 15, 11, 14, 10, 3, 7, 2, 6 };
    private int neighborMask;
    private int wateredNeighborMask;
    public void InitializeVisuals(Vector2 size, Texture2D atlas)
    {
        soilAtlas = atlas;
        if (soilRenderer == null)
        {
            var soil = new GameObject("Tilled Soil");
            soil.transform.SetParent(transform, false);
            soilRenderer = soil.AddComponent<SpriteRenderer>();
        }
        soilRenderer.transform.localScale = new Vector3(size.x, size.y, 1f);
        soilRenderer.sortingOrder = WorldSortOrder.LayerPaths + 1;
        if (waterRenderer == null)
        {
            var water = new GameObject("Watered Soil");
            water.transform.SetParent(transform, false);
            waterRenderer = water.AddComponent<SpriteRenderer>();
        }
        waterRenderer.transform.localScale = new Vector3(size.x, size.y, 1f);
        waterRenderer.sortingOrder = soilRenderer.sortingOrder + 1;
        RefreshVisuals();
    }

    public void SetNeighbors(int mask, int waterMask)
    {
        neighborMask = mask & 15;
        wateredNeighborMask = waterMask & 15;
        RefreshVisuals();
    }

    private bool shownSnow;
    private int shownSoilSeason = -1;

    /// <summary>HoeDirt.seasonUpdate: outdoor soil is tinted (250, 210, 240) in fall, not in the greenhouse.</summary>
    private bool FallSoil()
    {
        if (SeasonalTextures.CurrentSeason != 2) return false;
        var location = GetComponentInParent<GameLocation>();
        return location != null && location.IsOutdoors && location.LocationName is not ("Desert" or "Beach");
    }

    /// <summary>HoeDirt.draw: outdoors in winter (not the Desert) tilled ground uses hoeDirtSnow.</summary>
    private bool SnowySoil()
    {
        if (SeasonalTextures.CurrentSeason != 3) return false;
        var location = GetComponentInParent<GameLocation>();
        return location != null && location.IsOutdoors && location.LocationName != "Desert";
    }

    private void LateUpdate()
    {
        if (soilRenderer != null && soilAtlas != null && SeasonalTextures.CurrentSeason != shownSoilSeason)
            RefreshVisuals();
        TickShake();
    }

    // HoeDirt.shake / tickUpdate: the crop sways about its origin (8, 24), the bottom of its 16x32 frame.
    private float maxShake, shakeRate, shakeRotation, shakeTicks;
    private bool shakeLeft;
    private static float grassSoundUntil;

    /// <summary>
    /// HoeDirt.doCollisionAction: a farmer moving into a crop past its seed phase (dead ones too)
    /// shakes it once the last shake has died down and plays "grassyStep" unless it is still
    /// playing; running through it slows the farmer by 1. The farmer always runs here
    /// (speed 5 = speedOfCollision), so the shake is pi/8 - phase * pi/64 at pi/80 a tick.
    /// </summary>
    private void FixedUpdate()
    {
        if (!planted || cropDefinition == null || currentPhase == 0 || cropRenderer == null) return;
        var location = LocationManager.Instance;
        CharacterMotor farmer = location != null ? location.LocalFarmer : null;
        if (farmer == null || !farmer.isActiveAndEnabled || farmer.Movement.sqrMagnitude <= 0.01f) return;
        var body = farmer.GetComponent<Collider2D>();
        Bounds feet = body != null ? body.bounds : new Bounds(farmer.StandingPosition, new Vector3(0.5f, 0.5f, 1f));
        Vector3 tile = transform.position;
        if (feet.max.x <= tile.x - 0.5f || feet.min.x >= tile.x + 0.5f ||
            feet.max.y <= tile.y - 0.5f || feet.min.y >= tile.y + 0.5f) return;
        if (!farmer.Mounted) farmer.TemporarySpeedBuff = -1f;
        if (maxShake != 0f) return;
        if (Time.time >= grassSoundUntil)
        {
            GameAudio.Play("grassyStep");
            AudioClip clip = GameAudio.Clip("grassyStep");
            grassSoundUntil = Time.time + (clip != null ? clip.length : 0.25f);
        }
        Shake(Mathf.PI / 8f - currentPhase * Mathf.PI / 64f, Mathf.PI / 80f, feet.center.x > tile.x);
    }

    /// <summary>HoeDirt.shake: a trellis crop sways 0.6 times as far, any other 1.5 times; half the rate.</summary>
    internal void Shake(float shake, float rate, bool left)
    {
        if (!planted || cropDefinition == null) return;
        maxShake = shake * (cropDefinition.raised ? 0.6f : 1.5f);
        shakeRate = rate * 0.5f;
        shakeRotation = 0f;
        shakeLeft = left;
    }

    private void TickShake()
    {
        if (cropRenderer == null || maxShake <= 0f && shakeRotation == 0f) return;
        // tickUpdate runs at 60 ticks a second; this runs once a frame and catches up whole ticks.
        shakeTicks += Time.deltaTime * 60f;
        for (; shakeTicks >= 1f; shakeTicks--)
        {
            if (maxShake > 0f)
            {
                if (shakeLeft)
                {
                    shakeRotation -= shakeRate;
                    if (Mathf.Abs(shakeRotation) >= maxShake) shakeLeft = false;
                }
                else
                {
                    shakeRotation += shakeRate;
                    if (shakeRotation >= maxShake)
                    {
                        shakeLeft = true;
                        shakeRotation -= shakeRate;
                    }
                }
                maxShake = Mathf.Max(0f, maxShake - Mathf.PI / 300f);
            }
            else
            {
                shakeRotation /= 2f;
                if (shakeRotation <= 0.01f) { shakeRotation = 0f; shakeTicks = 0f; break; }
            }
        }
        // XNA turns clockwise for a positive angle with y down; Unity turns anticlockwise.
        Quaternion turn = Quaternion.Euler(0f, 0f, -shakeRotation * Mathf.Rad2Deg);
        cropRenderer.transform.localRotation = turn;
    }

    private void RefreshVisuals()
    {
        shownSoilSeason = SeasonalTextures.CurrentSeason;
        shownSnow = SnowySoil();
        Texture2D soilAtlas = shownSnow ? SeasonalTextures.Find("hoeDirtSnow") ?? this.soilAtlas : this.soilAtlas;
        if (soilRenderer != null && soilAtlas != null)
        {
            int index = DrawGuide[neighborMask];
            int x = (index % 4) * 16;
            int y = soilAtlas.height - (index / 4 + 1) * 16;
            soilRenderer.sprite = AtlasSprites.Get(soilAtlas, new Rect(x, y, 16, 16),
                new Vector2(0.5f, 0.5f), 16f);
            soilRenderer.color = FallSoil() ? new Color32(250, 210, 240, 255) : Color.white;
            if (waterRenderer != null)
            {
                int waterIndex = DrawGuide[wateredNeighborMask];
                int waterX = 64 + (waterIndex % 4) * 16;
                int waterY = soilAtlas.height - (waterIndex / 4 + 1) * 16;
                waterRenderer.sprite = AtlasSprites.Get(soilAtlas,
                    new Rect(waterX, waterY, 16, 16), new Vector2(0.5f, 0.5f), 16f);
                waterRenderer.color = soilRenderer.color;
                waterRenderer.enabled = watered;
            }
        }
        if (cropRenderer != null)
        {
            int tileX = Mathf.FloorToInt(transform.position.x), tileY = Mathf.FloorToInt(-transform.position.y);
            cropRenderer.sprite = !planted || cropDefinition == null ? null
                : dead ? DeadSprite(cropDefinition.cropAtlas, tileX, tileY)
                : cropDefinition.GetPhaseSprite(currentPhase, regrowDaysRemaining > 0, harvestedBefore, tileX, tileY);
            RefreshCropDrawing(tileX, tileY);
        }
        RefreshTrellis();
    }

    private SpriteRenderer coloredRenderer;
    private GameObject trellisBlocker;

    private bool Raised => planted && !dead && cropDefinition != null && cropDefinition.raised;
    private bool FinalPhaseShown => cropDefinition != null && (harvestedBefore || currentPhase >= cropDefinition.FinalPhase);

    /// <summary>
    /// Crop.updateDrawMath / draw: a flip chosen at planting, a jitter of ((x*11 + y*7) % 10 - 5)
    /// screen pixels (at 4x) until the final phase (none sideways for trellis crops, none at all
    /// up and down), a watered seed drawn (180, 100, 200), and a flower's tinted head over its
    /// final phase (Crop.tintColor, coloredSourceRect).
    /// </summary>
    private void RefreshCropDrawing(int tileX, int tileY)
    {
        bool showing = planted && cropDefinition != null && cropRenderer.sprite != null;
        // Crop.flip = Game1.random.NextDouble() < 0.5 when sown; kept per tile here.
        bool flip = new System.Random(tileX * 1000 + tileY).NextDouble() < 0.5;
        cropRenderer.flipX = flip;
        bool raised = cropDefinition != null && cropDefinition.raised;
        bool jitter = showing && !dead && !FinalPhaseShown;
        float dx = jitter && !raised ? ((tileX * 11 + tileY * 7) % 10 - 5) / 64f : 0f;
        float dy = jitter && !raised ? ((tileY * 11 + tileX * 7) % 10 - 5) / 64f : 0f;
        cropRenderer.transform.localPosition = new Vector3(dx, -dy, 0f);
        cropRenderer.color = showing && !dead && watered && currentPhase == 0 && !harvestedBefore && !raised
            ? new Color32(180, 100, 200, 255) : Color.white;

        Sprite colored = showing && !dead && FinalPhaseShown && cropDefinition.tintColors != null &&
                         cropDefinition.tintColors.Length > 0
            ? cropDefinition.GetColoredSprite(regrowDaysRemaining > 0, harvestedBefore) : null;
        if (colored == null)
        {
            if (coloredRenderer != null) coloredRenderer.enabled = false;
            return;
        }
        if (coloredRenderer == null)
        {
            var go = new GameObject("Flower Colour");
            go.transform.SetParent(cropRenderer.transform, false);
            coloredRenderer = go.AddComponent<SpriteRenderer>();
        }
        coloredRenderer.sortingLayerID = cropRenderer.sortingLayerID;
        coloredRenderer.sortingOrder = cropRenderer.sortingOrder + 1;
        coloredRenderer.sprite = colored;
        coloredRenderer.flipX = flip;
        // new Random(tileX * 1000 + tileY + dayOfMonth) picks the colour when sown; the day it was
        // sown is not kept, so the tile alone picks it.
        var tints = cropDefinition.tintColors;
        coloredRenderer.color = tints[new System.Random(tileX * 1000 + tileY).Next(tints.Length)];
        coloredRenderer.enabled = true;
    }

    /// <summary>HoeDirt.isPassable: a living trellis crop (raisedSeeds) blocks the way; Kill() lowers it.</summary>
    private void RefreshTrellis()
    {
        bool block = Raised;
        if (!block)
        {
            if (trellisBlocker != null) trellisBlocker.SetActive(false);
            return;
        }
        if (trellisBlocker == null)
        {
            trellisBlocker = new GameObject("Trellis");
            trellisBlocker.transform.SetParent(transform, false);
            var box = trellisBlocker.AddComponent<BoxCollider2D>();
            box.size = new Vector2(1f, 1f);
        }
        trellisBlocker.SetActive(true);
    }

    /// <summary>Crop.draw for a dead crop: one of four withered stalks in crops.png, by tile.</summary>
    private static Sprite DeadSprite(Texture2D cropAtlas, int tileX, int tileY)
    {
        int variant = ((tileX * 7 + tileY * 11) % 4 + 4) % 4;
        return AtlasSprites.FromTop(cropAtlas, 192 + variant * 16, 384, 16, 32, new Vector2(0.5f, 0.25f));
    }

    internal void SetDead(bool isDead)
    {
        if (dead == isDead) return;
        dead = isDead;
        RefreshVisuals();
    }

    public bool TryHoe()
    {
        if (tilled) return false;
        tilled = true;
        RefreshVisuals();
        onTilled?.Invoke();
        return true;
    }

    public bool TryPlant(ItemData seed, CropDefinition resolvedDefinition = null)
    {
        if (!tilled || planted || seed == null || seed.kind != PlayerItemKind.Seeds) return false;
        CropDefinition definition = resolvedDefinition ?? seed.cropDefinition;
        if (definition == null && seed.mixedSeedCrops != null && seed.mixedSeedCrops.Length > 0)
        {
            definition = seed.mixedSeedCrops[Random.Range(0, seed.mixedSeedCrops.Length)];
        }
        if (definition == null || definition.harvestItem == null) return false;
        planted = true;
        plantedSeed = seed;
        cropDefinition = definition;
        currentPhase = 0;
        dayOfCurrentPhase = 0;
        regrowDaysRemaining = 0;
        harvestedBefore = false;
        dead = false;
        if (cropRenderer == null)
        {
            var crop = new GameObject("Planted Seed");
            crop.transform.SetParent(cropAnchor != null ? cropAnchor : transform, false);
            cropRenderer = crop.AddComponent<SpriteRenderer>();
            cropRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y, 0f, 2);
        }
        RefreshVisuals();
        onPlanted?.Invoke();
        return true;
    }

    /// <summary>FairyEvent: the crop under her spell goes on to its next phase (shown only; the server has ripened it).</summary>
    internal void GrowOnePhase()
    {
        if (!planted || dead || cropDefinition == null || currentPhase >= cropDefinition.FinalPhase) return;
        currentPhase++;
        RefreshVisuals();
    }

    public void RestoreServerGrowth(int growthDays, int daysToGrow,
                                    int regrowDaysLeft, bool serverHasHarvested,
                                    bool isWatered)
    {
        if (!planted || cropDefinition == null) return;
        // Speed-Gro and Agriculturist shorten the phases themselves (HoeDirt.applySpeedIncreases).
        int[] phases = cropDefinition.PhasesFor(Mathf.Max(0, daysToGrow));
        int effectiveDays = 0;
        foreach (int days in phases) effectiveDays += Mathf.Max(0, days);
        int elapsedDays = Mathf.Clamp(growthDays, 0, Mathf.Min(Mathf.Max(0, daysToGrow), effectiveDays));
        currentPhase = 0;
        dayOfCurrentPhase = 0;
        while (currentPhase < cropDefinition.FinalPhase)
        {
            int phaseLength = Mathf.Max(0, phases[currentPhase]);
            if (phaseLength > elapsedDays)
            {
                dayOfCurrentPhase = elapsedDays;
                break;
            }
            elapsedDays -= phaseLength;
            currentPhase++;
        }
        harvestedBefore = serverHasHarvested;
        if (serverHasHarvested) currentPhase = cropDefinition.FinalPhase;
        regrowDaysRemaining = Mathf.Max(0, regrowDaysLeft);
        watered = isWatered;
        RefreshVisuals();
    }

    /// <summary>
    /// HoeDirt.destroyCrop(showAnimation): a seed kicks up dirt (row 12, "dirtyHit"), a grown crop
    /// leaves the weeds' leaves (row 50) in ForestGreen, a dead one in (207, 193, 43).
    /// </summary>
    public void ClearPlantedCrop(bool showDestroy = false)
    {
        if (showDestroy && planted) PlayDestroy(currentPhase < 1 && !harvestedBefore && !dead, dead);
        planted = false;
        dead = false;
        plantedSeed = null;
        cropDefinition = null;
        currentPhase = 0;
        dayOfCurrentPhase = 0;
        regrowDaysRemaining = 0;
        harvestedBefore = false;
        RefreshVisuals();
    }

    public bool TryWater()
    {
        if (!tilled) return false;
        // HoeDirt.performToolAction: a tool on the dirt shakes its crop (pi/32 at pi/40), wet or not.
        var location = LocationManager.Instance;
        CharacterMotor farmer = location != null ? location.LocalFarmer : null;
        if (farmer != null) Shake(Mathf.PI / 32f, Mathf.PI / 40f, transform.position.x - 0.5f < farmer.StandingPosition.x);
        if (watered) return false;
        watered = true;
        RefreshVisuals();
        onWatered?.Invoke();
        return true;
    }

    private SpriteRenderer fertilizerRenderer;

    internal bool IsFertilized => fertilizerRenderer != null && fertilizerRenderer.enabled;

    /// <summary>Fertilizer, retaining soil and speed-gro show as a coloured layer on the soil.</summary>
    internal void SetFertilizer(string itemId)
    {
        int index = itemId switch
        {
            "object_368" or "basic_fertilizer" => 0, "object_369" => 1, "object_919" => 2, "object_370" or "basic_retaining_soil" => 3, "object_371" => 4,
            "object_920" => 5, "object_465" or "speed_gro" => 6, "object_466" => 7, "object_918" => 8, _ => -1
        };
        if (index < 0)
        {
            if (fertilizerRenderer != null) fertilizerRenderer.enabled = false;
            return;
        }
        if (fertilizerRenderer == null)
        {
            var go = new GameObject("Fertilizer");
            go.transform.SetParent(transform, false);
            fertilizerRenderer = go.AddComponent<SpriteRenderer>();
            if (soilRenderer != null)
            {
                go.transform.position = soilRenderer.transform.position;
                fertilizerRenderer.sortingLayerID = soilRenderer.sortingLayerID;
                fertilizerRenderer.sortingOrder = soilRenderer.sortingOrder + 1;
            }
        }
        fertilizerRenderer.sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 173 + index / 3 * 16, 462 + index % 3 * 16,
            16, 16, new Vector2(0.5f, 0.5f), 16f);
        fertilizerRenderer.enabled = true;
    }

    internal void RestoreSoilWater(bool isWatered)
    {
        if (watered == isWatered) return;
        watered = isWatered;
        RefreshVisuals();
    }

    private void PlayDestroy(bool seed, bool withered)
    {
        Vector3 p = transform.position;
        var center = new Vector3(Mathf.Floor(p.x) + 0.5f, -Mathf.Floor(-p.y) - 0.5f, p.z);
        if (seed)
        {
            SheetAnimationEffect.Play(center, 12, 8, 0.1f, Color.white);
            GameAudio.Play("dirtyHit");
        }
        else SheetAnimationEffect.Play(center, 50, 8, 0.1f,
            withered ? new Color32(207, 193, 43, 255) : new Color32(34, 139, 34, 255));
    }

    public bool TryHarvestVisual(bool usingScythe = false)
    {
        if (!IsReadyToHarvest ||
            (cropDefinition.requiresScythe && !usingScythe)) return false;

        if (cropDefinition.regrowDays > 0)
        {
            regrowDaysRemaining = cropDefinition.regrowDays;
            harvestedBefore = true;
        }
        else
        {
            // Crop.harvest by hand of a crop that does not regrow: rows 17 (7 frames at 125 ms)
            // and 14 (7 frames at 50 ms) on the tile, each randomly mirrored.
            if (!usingScythe)
            {
                Vector3 p = transform.position;
                var center = new Vector3(Mathf.Floor(p.x) + 0.5f, -Mathf.Floor(-p.y) - 0.5f, p.z);
                SheetAnimationEffect.Play(center, 17, 7, 0.125f, Color.white, Random.value < 0.5f);
                SheetAnimationEffect.Play(center, 14, 7, 0.05f, Color.white, Random.value < 0.5f);
            }
            // HoeDirt.performToolAction (scythe): harvest, then destroyCrop with its animation.
            else PlayDestroy(false, false);
            planted = false;
            plantedSeed = null;
            cropDefinition = null;
            currentPhase = 0;
            dayOfCurrentPhase = 0;
            harvestedBefore = false;
        }
        RefreshVisuals();
        return true;
    }
}
