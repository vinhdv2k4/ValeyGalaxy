using UnityEngine;

public sealed class NetworkCharacterStats : MonoBehaviour
{
    private sealed class ActiveFoodBuff
    {
        public ItemData Item;
        public FoodBuffModifiers Modifiers;
        public float EndsAt;
    }

    [SerializeField, Min(1)] private int maxStamina = 100;
    // Float like Farmer.Stamina: tool costs fall by 0.1 per skill level, and work goes on below 0
    // (exhausted) until -15, when the farmer passes out.
    [SerializeField] private float stamina = 100;
    [SerializeField, Min(1)] private int maxHealth = 100;
    [SerializeField, Min(0)] private int health = 100;
    private ActiveFoodBuff foodBuff;
    private ActiveFoodBuff drinkBuff;
    private bool hasMineStardrop;
    private int stardropsEaten;
    private bool stardropsKnown;
    internal const int EnergyPerStardrop = 34;
    private int combatHealthBonus, fishingSkill, foragingSkill, miningSkill;
    private float mineHitCooldownUntil;

    public int Stamina => (int)stamina;
    public float ExactStamina => stamina;
    /// <summary>Farmer.exhausted: energy fell to 0 or below today; tomorrow starts at half energy.</summary>
    public bool IsExhausted { get; private set; }
    /// <summary>Energy is at -15 or below (Game1.UpdateOther): the farmer passes out as soon as they can.</summary>
    internal bool IsSpent => stamina <= PassOutStamina;
    private const float PassOutStamina = -15f;
    private int[] professions = System.Array.Empty<int>();
    public int MaxStamina => maxStamina + ((hasMineStardrop ? 1 : 0) + stardropsEaten) * EnergyPerStardrop +
                             Bonus(m => m.maxStamina);
    public int Health => health;
    public int MaxHealth => maxHealth + combatHealthBonus;
    public int FishingBonus => fishingSkill + Bonus(m => m.fishing);
    /// <summary>Farmer.addedFishingLevel: the food buffs' fishing levels alone.</summary>
    public int FishingBuff => Bonus(m => m.fishing);
    public int FarmingBonus => Bonus(m => m.farming);
    public int MiningBonus => Bonus(m => m.mining);
    public int ForagingBonus => Bonus(m => m.foraging);
    /// <summary>Farmer.getEffectiveSkillLevel(2): Foraging without buffs or the levels waiting for the night.</summary>
    public int EffectiveForagingSkill { get; private set; }
    /// <summary>Farmer.ForagingLevel: the skill level plus food buffs.</summary>
    public int ForagingLevel => foragingSkill + ForagingBonus;
    /// <summary>Farmer.MiningLevel: the skill level plus food buffs.</summary>
    public int MiningLevel => miningSkill + MiningBonus;
    public int CraftingBonus => Bonus(m => m.crafting);
    // Savage Ring: Buff 22, +2 speed for 3 seconds after a kill.
    public int SpeedBonus => Bonus(m => m.speed) + (Time.time < savageUntil ? 2 : 0) + DebuffTotal(0);
    // Lucky Ring: Farmer.addedLuckLevel + 1.
    public int LuckBonus => Bonus(m => m.luck) + Rings.Luck;
    public int MagneticRadiusBonus => Bonus(m => m.magneticRadius) + equipmentMagnet;
    public int DefenseBonus => Bonus(m => m.defense) + equipmentDefense + DebuffTotal(1);

    /// <summary>Farmer.immunity: boots' immunity and +4 per Immunity Band.</summary>
    public int Immunity => EquipmentEffects.ImmunityBonus(equipment);
    private int equipmentMagnet, equipmentDefense;

    /// <summary>The rings' combat modifiers (Ring.onEquip).</summary>
    internal RingModifiers Rings { get; private set; }
    private OnlineEquipment equipment;

    /// <summary>Rings and boots being worn (see EquipmentEffects).</summary>
    internal void ApplyEquipment(OnlineEquipment worn)
    {
        equipment = worn;
        equipmentMagnet = EquipmentEffects.MagnetBonus(worn);
        equipmentDefense = EquipmentEffects.DefenseBonus(worn);
        Rings = EquipmentEffects.Modifiers(worn);
    }

    internal int RingCount(int ring) => EquipmentEffects.RingCount(equipment, ring);
    private bool wearsSlimeCharm => RingCount(520) > 0;

    // Warrior Ring: Buff 20, +10 attack for 5 seconds.
    public int AttackBonus => Bonus(m => m.attack) + (Time.time < warriorUntil ? 10 : 0) + DebuffTotal(2);

    // Buff(int which) for the monsters' debuffs: speed, defense and attack changes, and seconds.
    private static readonly System.Collections.Generic.Dictionary<int, (int Speed, int Defense, int Attack, float Seconds, string Name)> DebuffKinds = new()
    {
        [12] = (-2, -3, -3, 6f, "Bỏng"),
        [13] = (-4, 0, 0, 2.5f, "Dính nhớt"),
        [14] = (0, -8, 0, 8f, "Xui xẻo"),
        [17] = (-1, 0, 0, 30f, "Chậm chạp"),
        [18] = (0, 0, -8, 8f, "Yếu ớt"),
        [19] = (-8, 0, 0, 2f, "Đóng băng"),
        [26] = (0, 0, 0, 5f, "Bóng tối"),
        [27] = (0, 0, -20, 10f, "Suy nhược")
    };
    private readonly System.Collections.Generic.Dictionary<int, float> debuffs = new();
    private readonly System.Collections.Generic.List<int> expired = new();

    /// <summary>The debuffs on the farmer now and when each ends.</summary>
    internal System.Collections.Generic.IReadOnlyDictionary<int, float> Debuffs => debuffs;

    /// <summary>
    /// BuffsDisplay.addOtherBuff for a monster's debuff: immunity blocks it (Random.Next(11) &lt; immunity),
    /// the Sturdy Ring halves how long it lasts, and the same debuff again starts over.
    /// </summary>
    internal bool TryApplyDebuff(int which)
    {
        if (!DebuffKinds.TryGetValue(which, out var kind)) return false;
        if (Random.Range(0, 11) < Immunity) return false;
        float seconds = kind.Seconds + (which == 13 ? Random.Range(0f, 0.5f) : 0f);
        if (RingCount(525) > 0) seconds /= 2f;
        debuffs[which] = Time.time + seconds;
        return true;
    }

    private int DebuffTotal(int stat)
    {
        int total = 0;
        foreach (var debuff in debuffs)
        {
            if (Time.time >= debuff.Value || !DebuffKinds.TryGetValue(debuff.Key, out var kind)) continue;
            total += stat == 0 ? kind.Speed : stat == 1 ? kind.Defense : kind.Attack;
        }
        return total;
    }

    internal static string DebuffName(int which) => DebuffKinds.TryGetValue(which, out var kind) ? kind.Name : "";
    private float warriorUntil, savageUntil, yobaUntil;
    private int phoenixUsedOnDay = -1;

    private int Bonus(System.Func<FoodBuffModifiers, int> select) =>
        (foodBuff == null ? 0 : select(foodBuff.Modifiers)) +
        (drinkBuff == null ? 0 : select(drinkBuff.Modifiers));

    private void Update()
    {
        // Game1.UpdateOther: buffs run down only while time passes; so does the invincibility after a hit.
        if (FarmDayClock.Instance?.IsTimeStopped == true) HoldTimers(Time.deltaTime);
        if (foodBuff != null && Time.time >= foodBuff.EndsAt) foodBuff = null;
        if (drinkBuff != null && Time.time >= drinkBuff.EndsAt) drinkBuff = null;
        if (debuffs.Count > 0)
        {
            expired.Clear();
            foreach (var debuff in debuffs) if (Time.time >= debuff.Value) expired.Add(debuff.Key);
            foreach (int which in expired) debuffs.Remove(which);
        }
        stamina = Mathf.Min(stamina, MaxStamina);
    }

    private void HoldTimers(float seconds)
    {
        if (foodBuff != null) foodBuff.EndsAt += seconds;
        if (drinkBuff != null) drinkBuff.EndsAt += seconds;
        if (debuffs.Count > 0)
            foreach (int which in new System.Collections.Generic.List<int>(debuffs.Keys)) debuffs[which] += seconds;
        if (Time.time < warriorUntil + seconds) warriorUntil += seconds;
        if (Time.time < savageUntil + seconds) savageUntil += seconds;
        if (Time.time < yobaUntil + seconds) yobaUntil += seconds;
        if (Time.time < mineHitCooldownUntil + seconds) mineHitCooldownUntil += seconds;
        if (buffBlink.Count > 0)
            foreach (string key in new System.Collections.Generic.List<string>(buffBlink.Keys))
            {
                var state = buffBlink[key];
                state.EndsAt += seconds;
                state.LastTick += seconds;
                buffBlink[key] = state;
            }
    }

    /// <summary>BuffsDisplay.clearAllBuffs: the night ends every buff and debuff.</summary>
    private void ClearBuffs()
    {
        foodBuff = drinkBuff = null;
        debuffs.Clear();
        warriorUntil = savageUntil = yobaUntil = 0f;
        buffBlink.Clear();
    }

    internal bool HasProfession(int profession) => System.Array.IndexOf(professions, profession) >= 0;

    public void ApplyFood(ItemData item)
    {
        if (item == null || !item.IsEdible) return;
        // Uses staminaRecoveredOnConsumption and healthRecoveredOnConsumption formulas.
        if (item.foodBuff != null && item.foodBuff.HasAny && item.buffDurationMinutes > 0)
        {
            float secondsPerMinute = FarmDayClock.Instance == null ? 0.7f : FarmDayClock.Instance.SecondsPerGameMinute;
            var active = new ActiveFoodBuff
            {
                Item = item,
                Modifiers = item.foodBuff,
                EndsAt = Time.time + item.buffDurationMinutes * secondsPerMinute
            };
            // BuffsDisplay keeps one food buff and one drink buff; a new one replaces its category.
            if (item.isDrink) drinkBuff = active;
            else foodBuff = active;
        }
        RestoreStamina(FoodEnergy(item));
        RestoreHealth(FoodHealth(item));
        // BuffsDisplay.tryToAddDrinkBuff: only Muscle Remedy (351) lifts Farmer.exhausted; other food does not.
        if (item.itemId == "object_351") IsExhausted = false;
    }

    /// <summary>Object.staminaRecoveredOnConsumption: energy a food or drink gives back.</summary>
    internal static int FoodEnergy(ItemData item) =>
        item == null || !item.IsEdible ? 0 : Mathf.CeilToInt(item.edibility * 2.5f);

    /// <summary>Object.healthRecoveredOnConsumption: 45% of the energy, rounded down.</summary>
    internal static int FoodHealth(ItemData item) => Mathf.FloorToInt(FoodEnergy(item) * 0.45f);
    /// <summary>
    /// Spends energy like Tool.DoFunction and Farmer.checkForExhaustion: work is allowed until
    /// -15; dropping to 0 or below exhausts the farmer, reaching -15 makes them pass out.
    /// </summary>
    public bool TrySpendStamina(float amount)
    {
        if (amount < 0f || stamina <= PassOutStamina) return false;
        float before = stamina;
        stamina -= amount;
        if (stamina <= 0f && before > 0f)
        {
            // Farmer.checkForExhaustion: the message only the first time today, the exhausted emote (36)
            // every time energy drops through 0; Farmer.setRunning keeps the farmer walking from now on.
            if (!IsExhausted)
                HudToast.Show("Bạn đã kiệt sức! Hãy ăn gì đó hoặc đi ngủ để hồi sức.", null);
            NpcEmote.Play(transform, ExhaustedEmote, EmoteHeight());
        }
        else if (stamina <= 15f && before > 15f)
            // Farmer.checkForExhaustion: crossing 15 energy (Farmer.cs.1987, a global HUD message).
            HudToast.Show("Bạn bắt đầu thấy mệt.", null);
        if (stamina <= 0f) IsExhausted = true;
        // Stamina never goes below -16; passes out at -15.
        stamina = Mathf.Max(stamina, PassOutStamina - 1f);
        return true;
    }

    /// <summary>Farmer.doEmote(36): the exhausted emote.</summary>
    private const int ExhaustedEmote = 36;

    /// <summary>
    /// Farmer.draw: the emote is drawn 160 px above Position (the top of the feet tile), so its middle
    /// sits 2.5 tiles over the feet tile's centre.
    /// </summary>
    internal float EmoteHeight()
    {
        var motor = GetComponent<CharacterMotor>();
        float feet = motor != null ? motor.StandingPosition.y : transform.position.y;
        return 2.5f + feet - transform.position.y;
    }

    /// <summary>Farmer.setRunning: with no energy left the farmer can only walk (speed 2 instead of 5).</summary>
    internal bool OnlyWalks => stamina <= 0f;

    /// <summary>Tool energy (2 * (power + 1) for tools, 8 for the rod) less 0.1 per level of its skill.</summary>
    internal static float ToolStaminaCost(float baseCost, int skillLevel) => Mathf.Max(0f, baseCost - skillLevel * 0.1f);

    /// <summary>
    /// Farmer.dayupdate: full energy, or half (+1) after being exhausted; going to bed after midnight
    /// costs up to half the cap; energy never drops below what the farmer went to bed with.
    /// </summary>
    internal void WakeUp(int bedtime)
    {
        ClearBuffs();
        float before = stamina;
        float morning = MaxStamina;
        if (IsExhausted) morning = MaxStamina / 2 + 1;
        IsExhausted = false;
        if (bedtime > 2400)
            morning -= (1f - (2600 - Mathf.Min(2600, bedtime)) / 200f) * (MaxStamina / 2);
        if (before > morning) morning = before;
        stamina = Mathf.Min(morning, MaxStamina);
        health = MaxHealth;
    }

    public void RestoreStamina(int amount)
    {
        // Farmer.exhausted stays set until morning (or Muscle Remedy): eating only gives energy back.
        stamina = Mathf.Clamp(stamina + Mathf.Max(0, amount), PassOutStamina - 1f, MaxStamina);
    }
    /// <summary>Stardrops eaten from the bag, as the server counts them; a new one fills energy.</summary>
    internal void ApplyEatenStardrops(int count)
    {
        bool eatenJustNow = stardropsKnown && count > stardropsEaten;
        stardropsKnown = true;
        stardropsEaten = Mathf.Max(0, count);
        if (eatenJustNow) stamina = MaxStamina;
        else stamina = Mathf.Min(stamina, MaxStamina);
    }

    internal void ApplyMineStardrop(bool claimed)
    {
        if (!claimed || hasMineStardrop) return;
        hasMineStardrop = true;
        stamina = MaxStamina;
    }
    /// <summary>
    /// The skill levels count from the moment they are reached (Farmer.gainExperience sets fishingLevel etc.);
    /// what the night's LevelUpMenu gives waits for it: +5 max health per combat level other than 5 and 10
    /// (LevelUpMenu.getLevelPerk, as RevalidateHealth counts it), and the Fighter's and Defender's health.
    /// </summary>
    internal void ApplySkillProgress(OnlineGameSnapshot snapshot)
    {
        professions = snapshot?.professions ?? System.Array.Empty<int>();
        fishingSkill = snapshot?.SkillLevel(1) ?? 0;
        foragingSkill = snapshot?.SkillLevel(2) ?? 0;
        miningSkill = snapshot?.SkillLevel(3) ?? 0;
        EffectiveForagingSkill = snapshot?.EffectiveSkillLevel(2) ?? 0;
        int combat = snapshot?.SkillLevel(4) ?? 0;
        int previousMaxHealth = MaxHealth;
        combatHealthBonus = 0;
        for (int level = 1; level <= combat; level++)
            if (level != 5 && level != 10 && !snapshot.IsLevelPending(4, level)) combatHealthBonus += 5;
        // LevelUpMenu.getImmediateProfessionPerk: Fighter +15, Defender +25 max health.
        if (HasProfession(24)) combatHealthBonus += 15;
        if (HasProfession(27)) combatHealthBonus += 25;
        health = Mathf.Clamp(health + MaxHealth - previousMaxHealth, 0, MaxHealth);
    }

    /// <summary>Resumes the energy and health saved when the player left the game.</summary>
    internal void RestoreVitals(int savedStamina, int savedHealth, bool exhausted = false)
    {
        // Farmer.Stamina goes down to -16 while exhausted; the save keeps it.
        stamina = Mathf.Clamp(savedStamina, PassOutStamina - 1f, MaxStamina);
        IsExhausted = exhausted || savedStamina <= 0;
        health = Mathf.Clamp(savedHealth, 1, MaxHealth);
    }

    /// <summary>Health lost without defense (a fall down a shaft), never below <paramref name="floor"/>.</summary>
    internal void LoseHealth(int amount, int floor = 1) => health = Mathf.Max(Mathf.Min(health, floor), health - Mathf.Max(0, amount));

    public void RestoreHealth(int amount) => health = Mathf.Clamp(health + Mathf.Max(0, amount), 0, MaxHealth);
    public void TakeDamage(int amount) => health = Mathf.Clamp(health - Mathf.Max(0, amount - DefenseBonus), 0, MaxHealth);

    /// <summary>
    /// Farmer.takeDamage from a monster: the Slime Charm Ring wards off slimes; otherwise the hit varies
    /// and defense (plus the held weapon's) comes off (CombatMath.FarmerTakes).
    /// </summary>
    /// <summary>Farmer.takeDamage: invincible for 1.2 s after a hit (Farmer.temporarilyInvincible).</summary>
    internal const float HitInvincibleSeconds = 1.2f;

    /// <summary>The invincibility after the last hit: 1.2 s, +0.4 s per Protection Ring.</summary>
    internal float LastHitInvincibleSeconds { get; private set; } = HitInvincibleSeconds;

    /// <summary>True while Yoba's Blessing (Buff 21) keeps the farmer from being hurt.</summary>
    internal bool IsBlessed => Time.time < yobaUntil;

    /// <summary>What <see cref="TryTakeMineHit"/> returns when the Ring of Yoba blessed the farmer instead.</summary>
    internal const int BlessedHit = -2;

    /// <summary>
    /// Farmer.takeDamage from a monster. The health actually lost, -1 when the hit did not land
    /// (invincible, Slime Charmer Ring, Yoba's Blessing), BlessedHit when the Ring of Yoba just blessed them. The Thorns Ring hurts the attacker back,
    /// the Ring of Yoba may bless the farmer instead, and the Phoenix Ring revives them once a day.
    /// </summary>
    internal int TryTakeMineHit(int amount, bool fromSlime = false, int weaponDefense = 0,
        MineMonsterInstance attacker = null)
    {
        if (amount <= 0 || health <= 0 || Time.time < mineHitCooldownUntil || IsBlessed) return -1;
        if (fromSlime && wearsSlimeCharm) return -1;
        int damage = amount, defense = DefenseBonus + weaponDefense;
        CombatMath.RollFarmerHit(ref damage, ref defense);

        if (attacker != null && RingCount(839) > 0)
        {
            int reflected = damage, taken = Mathf.Max(1, damage - defense);
            if (taken < 10) reflected = Mathf.CeilToInt((reflected + taken) / 2f);
            Vector2 away = attacker.transform.position - transform.position;
            attacker.TakeDamage(reflected, away, false, false, 1.0, 0.5f, 0, reflected);
        }

        int luck = LuckBonus;
        if (RingCount(524) > 0 &&
            Random.value < (0.9f - health / 100f) / (3 - luck / 10) + (health <= 15 ? 0.2f : 0f))
        {
            GameAudio.Play("yoba");
            yobaUntil = Time.time + 5f;
            return BlessedHit;
        }

        int before = health;
        health = Mathf.Max(0, health - Mathf.Max(1, damage - defense));
        int phoenix = RingCount(863);
        int today = FarmDayClock.Instance != null ? FarmDayClock.Instance.Day : 0;
        if (health <= 0 && phoenix > 0 && phoenixUsedOnDay != today)
        {
            health = Mathf.Min(MaxHealth, (int)(MaxHealth * 0.5f) + phoenix);
            phoenixUsedOnDay = today;
            // Farmer.takeDamage shows no message: only "yoba", the glow, the sparks and the halo.
            PhoenixReviveEffect.Play(transform);
        }
        LastHitInvincibleSeconds = HitInvincibleSeconds + RingCount(861) * 0.4f;
        mineHitCooldownUntil = Time.time + LastHitInvincibleSeconds;
        return Mathf.Max(0, before - health);
    }

    /// <summary>
    /// Ring.onMonsterSlay for each worn ring: Warrior (chance of +10 attack), Vampire (+2 health),
    /// Savage (+2 speed), Napalm (the monster explodes), Hot Java (coffee drops) and Soul Sapper
    /// (+4 energy). Returns the extra object drops.
    /// </summary>
    internal System.Collections.Generic.List<int> OnMonsterSlain(MineMonsterInstance monster)
    {
        var drops = new System.Collections.Generic.List<int>();
        if (equipment == null) return drops;
        foreach (string ringId in new[] { equipment.leftRing, equipment.rightRing })
        {
            switch (EquipmentSlots.RingIndex(ringId))
            {
                case 521:
                    if (Random.value >= 0.1f + LuckBonus / 100f) break;
                    warriorUntil = Time.time + 5f;
                    GameAudio.Play("warrior");
                    break;
                case 522: RestoreHealth(2); break;
                case 523: savageUntil = Time.time + 3f; break;
                case 811:
                    var map = LocationManager.Instance?.CurrentLocation;
                    if (map != null && monster != null)
                        BombBlast.Detonate(map, monster.transform.position, 2, transform);
                    break;
                case 860:
                    if (Random.value < 0.25f) drops.Add(395);
                    else if (Random.value < 0.1f) drops.Add(253);
                    break;
                case 862: RestoreStamina(4); break;
            }
        }
        return drops;
    }

    // Only the farmer this client controls draws buff icons; avatars lose the controller.
    private NetworkPlayerController controller;
    private bool controllerLookedUp;

    private void OnGUI()
    {
        if (!controllerLookedUp)
        {
            controller = GetComponent<NetworkPlayerController>();
            controllerLookedUp = true;
        }
        // A destroyed controller compares equal to null, so avatars stop here too.
        if (controller == null || StardewUiAtlas.Cursors == null) return;
        GUI.depth = -35;
        // BuffsDisplay.syncIcons: food, drink, then the other buffs, laid out right to left
        // (arrangeTheseComponentsInThisRectangle) in a 288 px box at Right - 640, top 8: 64 px icons, 8 px apart.
        buffSlot = 0;
        hoverTooltip = null;
        if (foodBuff != null) DrawBuff(foodBuff, "food");
        if (drinkBuff != null) DrawBuff(drinkBuff, "drink");
        if (Time.time < warriorUntil) DrawTimedIcon(20, "Năng lượng chiến binh: +10 Tấn công", warriorUntil, "warrior");
        if (Time.time < yobaUntil) DrawTimedIcon(21, "Phước lành của Yoba: bất tử", yobaUntil, "yoba");
        if (Time.time < savageUntil) DrawTimedIcon(9, "Hoang dã: +2 Tốc độ", savageUntil, "savage");
        foreach (var debuff in debuffs)
            if (Time.time < debuff.Value)
                DrawTimedIcon(debuff.Key, DebuffName(debuff.Key) + Describe(debuff.Key), debuff.Value, "debuff" + debuff.Key);
        // BuffsDisplay.draw: IClickableMenu.drawHoverText with the buff's text and Buff.getTimeLeft.
        if (hoverTooltip != null) GameText.DrawTooltip(null, hoverTooltip, Screen.width, Screen.height);
    }

    private int buffSlot;
    private string hoverTooltip;
    // Per buff: the duration it started with (for the blink thresholds) and Buff.displayAlphaTimer.
    private readonly System.Collections.Generic.Dictionary<string, (float EndsAt, float Total, float AlphaTimer, float LastTick)> buffBlink = new();

    private Rect NextBuffRect()
    {
        int column = buffSlot % 5, row = buffSlot / 5;
        buffSlot++;
        float rectX = Screen.width - 640f;
        return new Rect(rectX + 4 * 64f - (column + 1) * 72f, 8f + row * 72f, 64f, 64f);
    }

    /// <summary>
    /// BuffsDisplay.update/draw: once less than min(10 s, total / 10) is left the icon pulses,
    /// alpha (cos(timer / 100) + 3) / 4, the timer running twice as fast under min(2 s, total / 20).
    /// </summary>
    private float BuffAlpha(string key, float endsAt)
    {
        if (!buffBlink.TryGetValue(key, out var state) || !Mathf.Approximately(state.EndsAt, endsAt))
            state = (endsAt, Mathf.Max(0.001f, endsAt - Time.time), 0f, Time.time);
        float left = endsAt - Time.time;
        if (Event.current.type == EventType.Repaint)
        {
            float elapsedMs = (Time.time - state.LastTick) * 1000f;
            state.LastTick = Time.time;
            if (left < Mathf.Min(10f, state.Total / 10f))
                state.AlphaTimer += elapsedMs / (left < Mathf.Min(2f, state.Total / 20f) ? 1f : 2f);
        }
        buffBlink[key] = state;
        return state.AlphaTimer > 0f ? (Mathf.Cos(state.AlphaTimer / 100f) + 3f) / 4f : 1f;
    }

    /// <summary>Buff.getTimeLeft: "Time Remaining: m:ss".</summary>
    private static string TimeLeft(float endsAt)
    {
        int ms = Mathf.Max(0, Mathf.CeilToInt((endsAt - Time.time) * 1000f));
        return "Thời gian còn lại: " + ms / 60000 + ":" + ms % 60000 / 10000 + ms % 60000 % 10000 / 1000;
    }

    private static Texture2D buffsIcons;

    private static string Describe(int which)
    {
        if (!DebuffKinds.TryGetValue(which, out var kind)) return "";
        var parts = new System.Collections.Generic.List<string>();
        if (kind.Speed != 0) parts.Add(kind.Speed + " Tốc độ");
        if (kind.Defense != 0) parts.Add(kind.Defense + " Phòng thủ");
        if (kind.Attack != 0) parts.Add(kind.Attack + " Tấn công");
        return parts.Count == 0 ? "" : ": " + string.Join(", ", parts);
    }

    /// <summary>One 16x16 icon from TileSheets/BuffsIcons drawn at 4x, no frame (ClickableTextureComponent).</summary>
    private void DrawTimedIcon(int sheetIndex, string tooltip, float endsAt, string key)
    {
        if (buffsIcons == null) buffsIcons = Resources.Load<NpcCatalog>("NpcCatalog")?.buffsIcons;
        Rect iconBox = NextBuffRect();
        float alpha = BuffAlpha(key, endsAt);
        if (buffsIcons != null && Event.current.type == EventType.Repaint)
        {
            int columns = Mathf.Max(1, buffsIcons.width / 16);
            var source = new Rect(sheetIndex % columns * 16, sheetIndex / columns * 16, 16, 16);
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTextureWithTexCoords(iconBox, buffsIcons, StardewUiAtlas.ToUv(source, buffsIcons.width, buffsIcons.height));
            GUI.color = old;
        }
        if (Event.current != null && iconBox.Contains(Event.current.mousePosition))
            hoverTooltip = tooltip + "\n" + TimeLeft(endsAt);
    }

    /// <summary>A food or drink buff: the item's own 16x16 sprite at 4x.</summary>
    private void DrawBuff(ActiveFoodBuff buff, string key)
    {
        Rect iconBox = NextBuffRect();
        float alpha = BuffAlpha(key, buff.EndsAt);
        Sprite icon = buff.Item.GetIcon();
        if (icon != null && icon.texture != null && Event.current.type == EventType.Repaint)
        {
            Rect source = icon.rect;
            Texture2D texture = icon.texture;
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTextureWithTexCoords(iconBox, texture,
                new Rect(source.x / texture.width, source.y / texture.height,
                    source.width / texture.width, source.height / texture.height));
            GUI.color = old;
        }
        if (Event.current != null && iconBox.Contains(Event.current.mousePosition))
            hoverTooltip = buff.Item.displayName + "\n" + Describe(buff.Modifiers) + "\n" + TimeLeft(buff.EndsAt);
    }

    private static string Describe(FoodBuffModifiers buff)
    {
        var parts = new System.Collections.Generic.List<string>();
        Add(parts, "Tốc độ", buff.speed);
        Add(parts, "Câu cá", buff.fishing);
        Add(parts, "May mắn", buff.luck);
        Add(parts, "Phòng thủ", buff.defense);
        Add(parts, "Tấn công", buff.attack);
        Add(parts, "Năng lượng tối đa", buff.maxStamina);
        Add(parts, "Phạm vi hút", buff.magneticRadius);
        Add(parts, "Trồng trọt", buff.farming);
        Add(parts, "Khai khoáng", buff.mining);
        Add(parts, "Hái lượm", buff.foraging);
        Add(parts, "Chế tạo", buff.crafting);
        return string.Join(" ", parts);
    }

    private static void Add(System.Collections.Generic.List<string> parts, string label, int value)
    {
        if (value != 0) parts.Add(label + " " + (value > 0 ? "+" : "") + value);
    }
}
