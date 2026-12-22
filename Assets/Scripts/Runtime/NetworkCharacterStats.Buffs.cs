using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Buff and BuffsDisplay: one food buff, one drink buff and the other buffs (monster debuffs, rings,
/// drunk, Oil of Garlic, Squid Ink Ravioli), their icons at the top of the HUD and the farmer's glow.
/// </summary>
public sealed partial class NetworkCharacterStats
{
    // Buff.buffAttributes.
    private const int Farming = 0, Fishing = 1, Mining = 2, Luck = 4, Foraging = 5, Crafting = 6, MaxEnergy = 7,
        Magnetism = 8, Speed = 9, Defense = 10, Attack = 11, AttributeCount = 12;
    // Buff.which.
    private const int Slimed = 13, Tipsy = 17, Frozen = 19, WarriorEnergy = 20, YobaBlessing = 21, AdrenalineRush = 22,
        AvoidMonsters = 23, SquidInkRavioli = 28;
    private static readonly string[] AttributeNames = { "Trồng trọt", "Câu cá", "Khai khoáng", "", "May mắn", "Hái lượm",
        "Chế tạo", "Năng lượng tối đa", "Phạm vi hút", "Tốc độ", "Phòng thủ", "Tấn công" };
    // Buff.getClickableComponents: one icon for each attribute changed, in this order (BuffsIcons cell 16 is max energy).
    private static readonly (int Attribute, int Icon)[] FoodIcons = { (Farming, 0), (Fishing, 1), (Mining, 2), (Luck, 4),
        (Foraging, 5), (MaxEnergy, 16), (Attack, 11), (Magnetism, 8), (Defense, 10), (Speed, 9) };

    private sealed class ActiveBuff
    {
        public int Which = -1;
        public readonly int[] Attributes = new int[AttributeCount];
        public float MsLeft, MsTotal, AlphaTimer;
        public Color Glow;
        public (int Icon, string Text)[] Icons;
        public float[] Scales;
    }

    private ActiveBuff foodBuff, drinkBuff;
    private readonly List<ActiveBuff> otherBuffs = new();

    private int Attribute(int index)
    {
        int total = (foodBuff?.Attributes[index] ?? 0) + (drinkBuff?.Attributes[index] ?? 0);
        foreach (ActiveBuff buff in otherBuffs) total += buff.Attributes[index];
        return total;
    }

    /// <summary>Farmer.hasBuff.</summary>
    internal bool HasBuff(int which) => otherBuffs.Exists(buff => buff.Which == which);

    /// <summary>Buff(int which): seconds, name, glow, and the attributes it changes. The night and the rings end nothing early.</summary>
    private static ActiveBuff Make(int which)
    {
        var (seconds, name, glow, changes) = which switch
        {
            12 => (6f, "Bỏng", Rgb(255, 255, 0), new[] { (Speed, -2), (Defense, -3), (Attack, -3) }),
            Slimed => (2.5f + Random.Range(0, 500) / 1000f, "Dính nhớt", Rgb(0, 128, 0), new[] { (Speed, -4) }),
            14 => (8f, "Xui xẻo", Rgb(255, 105, 180), new[] { (Defense, -8) }),
            Tipsy => (30f, "Ngà ngà say", Rgb(255, 69, 0, 0.5f), new[] { (Speed, -1) }),
            18 => (8f, "Yếu ớt", Rgb(50, 0, 30), new[] { (Attack, -8) }),
            Frozen => (2f, "Đóng băng", Rgb(173, 216, 230), new[] { (Speed, -8) }),
            WarriorEnergy => (5f, "Năng lượng chiến binh", Rgb(255, 0, 0), new[] { (Attack, 10) }),
            YobaBlessing => (5f, "Phước lành của Yoba\nBất tử", Rgb(255, 165, 0), System.Array.Empty<(int, int)>()),
            AdrenalineRush => (3f, "Hưng phấn", Rgb(0, 255, 255), new[] { (Speed, 2) }),
            AvoidMonsters => (600f, "Dầu tỏi\nQuái vật yếu sẽ tránh xa bạn", Rgb(144, 238, 144, 0.25f), System.Array.Empty<(int, int)>()),
            26 => (5f, "Bóng tối", Rgb(128, 0, 128), System.Array.Empty<(int, int)>()),
            27 => (10f, "Suy nhược", Rgb(0, 150, 255), new[] { (Attack, -20) }),
            SquidInkRavioli => (180f, "Mì Ý nhân mực\n\nMiễn nhiễm hiệu ứng xấu", Color.clear, System.Array.Empty<(int, int)>()),
            _ => (0f, null, Color.clear, null)
        };
        if (changes == null) return null;
        var buff = new ActiveBuff { Which = which, MsLeft = seconds * 1000f, Glow = glow, Scales = new[] { 1f } };
        foreach (var (attribute, value) in changes)
        {
            buff.Attributes[attribute] = value;
            name += "\n" + Signed(value) + " " + AttributeNames[attribute];
        }
        // The Savage Ring's rush borrows the speed icon.
        buff.Icons = new[] { (which == AdrenalineRush ? Speed : which, name + "\n") };
        return buff;
    }

    private static Color Rgb(int r, int g, int b, float strength = 1f) => new(r / 255f, g / 255f, b / 255f, strength);

    private static string Signed(int value) => (value > 0 ? "+" : "") + value;

    /// <summary>
    /// BuffsDisplay.addOtherBuff: false when it only started the running one over (its icon swells). The
    /// Sturdy Ring halves the bad ones.
    /// </summary>
    private bool AddOtherBuff(int which)
    {
        ActiveBuff buff = Make(which);
        if (buff == null) return false;
        if (which < WarriorEnergy && RingCount(525) > 0 || which is 26 or 27 && RingCount(525) > 0) buff.MsLeft = (int)buff.MsLeft / 2;
        ActiveBuff running = otherBuffs.Find(other => other.Which == which);
        if (running != null)
        {
            running.MsLeft = buff.MsLeft;
            running.Scales[0] = 1f + 0.2f / 4f;
            return false;
        }
        buff.MsTotal = buff.MsLeft;
        otherBuffs.Add(buff);
        StartGlow(buff.Glow);
        // Buff.addBuff: the block of ice around the feet (Cursors2 118, 227, 16x13), for two seconds.
        if (which == Frozen) FrozenBlock.Show(transform);
        return true;
    }

    /// <summary>
    /// A monster's debuff on the farmer: immunity (Random.Next(11) &lt; immunity) and Squid Ink Ravioli ward
    /// it off. True when it took hold or started over.
    /// </summary>
    internal bool TryApplyDebuff(int which)
    {
        if (Random.Range(0, 11) < Immunity || HasBuff(SquidInkRavioli)) return false;
        AddOtherBuff(which);
        return HasBuff(which);
    }

    /// <summary>
    /// Farmer.doneEating's Buff: minutes / 10 * 7 seconds, half as long again for food of any quality. A buff
    /// that changes nothing leaves the running one alone; a new one replaces its kind (food or drink).
    /// </summary>
    private void AddFoodBuff(ItemData item, bool isDrink, int index)
    {
        if (isDrink)
            switch (index)
            {
                // BuffsDisplay.tryToAddDrinkBuff: Pale Ale, Beer, Wine and Mead; Oil of Garlic; Life Elixir; Muscle Remedy.
                case 303: case 346: case 348: case 459: AddOtherBuff(Tipsy); break;
                case 772: AddOtherBuff(AvoidMonsters); break;
                case 773: health = MaxHealth; break;
                case 351: IsExhausted = false; break;
            }
        else if (index == 921) AddOtherBuff(SquidInkRavioli);

        var (modifiers, minutes) = item.Buff;
        if (modifiers == null || !modifiers.HasAny) return;
        if (ItemQuality.Of(item.itemId) != 0) minutes = (int)(minutes * 1.5);
        var buff = new ActiveBuff { MsLeft = minutes / 10 * 7000 };
        buff.MsTotal = buff.MsLeft;
        int[] values = buff.Attributes;
        values[Farming] = modifiers.farming;
        values[Fishing] = modifiers.fishing;
        values[Mining] = modifiers.mining;
        values[Luck] = modifiers.luck;
        values[Foraging] = modifiers.foraging;
        values[Crafting] = modifiers.crafting;
        values[MaxEnergy] = modifiers.maxStamina;
        values[Magnetism] = modifiers.magneticRadius;
        values[Speed] = modifiers.speed;
        values[Defense] = modifiers.defense;
        values[Attack] = modifiers.attack;
        var icons = new List<(int, string)>();
        foreach (var (attribute, icon) in FoodIcons)
            if (values[attribute] != 0)
                icons.Add((icon, Signed(values[attribute]) + " " + AttributeNames[attribute] + "\nNguồn: " + item.displayName + "\n"));
        buff.Icons = icons.ToArray();
        buff.Scales = new float[icons.Count];
        for (int i = 0; i < buff.Scales.Length; i++) buff.Scales[i] = 1f;
        if (isDrink) drinkBuff = buff;
        else foodBuff = buff;
        StartGlow(Color.clear);
    }

    /// <summary>BuffsDisplay.update; it runs only while time passes.</summary>
    private void UpdateBuffs(float milliseconds)
    {
        if (foodBuff != null && Advance(foodBuff, milliseconds)) { foodBuff = null; RestartGlow(); }
        if (drinkBuff != null && Advance(drinkBuff, milliseconds)) { drinkBuff = null; RestartGlow(); }
        for (int i = otherBuffs.Count - 1; i >= 0; i--)
            if (Advance(otherBuffs[i], milliseconds))
            {
                otherBuffs.RemoveAt(i);
                RestartGlow();
            }
    }

    private bool Advance(ActiveBuff buff, float milliseconds)
    {
        float before = buff.MsLeft;
        buff.MsLeft -= milliseconds;
        // Buff.update: a slimed farmer drips a green splash twice a second (animations row 44).
        if (buff.Which == Slimed && before < 3000f && before % 500f < Mathf.Max(0f, buff.MsLeft) % 500f)
        {
            Vector2 feet = GetComponent<CharacterMotor>() is CharacterMotor motor ? (Vector2)motor.StandingPosition : (Vector2)transform.position;
            SheetAnimationEffect.Play(feet + new Vector2(Random.Range(-8, 12) - 8f, -(Random.Range(-32, -16) + 32f)) / 64f,
                44, 8, 0.07f, new Color(0f, 128f / 255f, 0f, 0.5f), Random.value < 0.5f);
        }
        // Once less than min(10 s, a tenth) is left the icon pulses, twice as fast under min(2 s, a twentieth).
        if (buff.MsLeft < Mathf.Min(10000f, buff.MsTotal / 10f))
            buff.AlphaTimer += milliseconds / (buff.MsLeft < Mathf.Min(2000f, buff.MsTotal / 20f) ? 1f : 2f);
        for (int i = 0; i < buff.Scales.Length; i++)
            buff.Scales[i] = Mathf.Max(1f, buff.Scales[i] - 0.01f / 4f * milliseconds * 0.06f);
        return buff.MsLeft <= 0f;
    }

    /// <summary>BuffsDisplay.clearAllBuffs: the night ends every buff and debuff.</summary>
    private void ClearBuffs()
    {
        foodBuff = drinkBuff = null;
        otherBuffs.Clear();
        StopGlow();
    }

    // ----- Character.startGlowing(color, border: false, 0.05) -----

    private static readonly string[] GlowParts = { "Body", "Arms", "Pants", "Shirt", "Hair" };
    private readonly List<(SpriteRenderer Part, Color Original)> glowing = new();
    private Color glowColor;
    private float glow;
    private bool glowUp;

    private void StartGlow(Color color)
    {
        if (color == glowColor && glowing.Count > 0) return;
        StopGlow();
        glowColor = color;
        glow = 0f;
        glowUp = true;
        if (color.a <= 0f) return;
        foreach (string part in GlowParts)
            if (transform.Find(part)?.GetComponent<SpriteRenderer>() is SpriteRenderer renderer) glowing.Add((renderer, renderer.color));
    }

    private void StopGlow()
    {
        foreach (var (part, original) in glowing) if (part != null) part.color = original;
        glowing.Clear();
    }

    /// <summary>Buff.removeBuff: the glow of the buffs still running.</summary>
    private void RestartGlow()
    {
        StopGlow();
        foreach (ActiveBuff buff in otherBuffs) StartGlow(buff.Glow);
    }

    // The farmer is drawn once more over itself in the glow's colour, its strength going up and down by 0.05 a tick.
    private void LateUpdate()
    {
        if (glowing.Count == 0) return;
        glow += (glowUp ? 0.05f : -0.05f) * Time.deltaTime * 60f;
        if (glow >= 1f) { glow = 1f; glowUp = false; }
        else if (glow <= 0f) { glow = 0f; glowUp = true; }
        foreach (var (part, original) in glowing)
        {
            if (part == null) continue;
            Color tinted = original * new Color(glowColor.r, glowColor.g, glowColor.b, 1f);
            part.color = Color.Lerp(original, tinted, glow * glowColor.a);
        }
    }

    // ----- BuffsDisplay.draw -----

    // Only the farmer this client controls draws buff icons; avatars lose the controller.
    private NetworkPlayerController controller;
    private bool controllerLookedUp;
    private static Texture2D buffsIcons;
    private int buffColumn, buffRow;
    private bool buffHovered;
    private string buffTooltip;

    private void OnGUI()
    {
        if (!controllerLookedUp)
        {
            controller = GetComponent<NetworkPlayerController>();
            controllerLookedUp = true;
        }
        // A destroyed controller compares equal to null, so avatars stop here too.
        if (controller == null || Event.current.type != EventType.Repaint || !HudCanvas.IsShown) return;
        if (buffsIcons == null) buffsIcons = Resources.Load<NpcCatalog>("NpcCatalog")?.buffsIcons;
        if (buffsIcons == null) return;
        Matrix4x4 previous = HudCanvas.Begin(HudCanvas.BuffsDepth);
        buffColumn = buffRow = 0;
        buffHovered = false;
        buffTooltip = null;
        // BuffsDisplay.syncIcons: food, drink, then the others in the order they came.
        if (foodBuff != null) DrawIcons(foodBuff);
        if (drinkBuff != null) DrawIcons(drinkBuff);
        foreach (ActiveBuff buff in otherBuffs) DrawIcons(buff);
        // The hover box shows only over the 288x64 display itself: the first row's right four icons.
        if (buffTooltip != null && new Rect(HudCanvas.Width - 640f, 8f, 288f, 64f).Contains(Event.current.mousePosition))
            GameText.DrawHoverText(buffTooltip, GameText.Face.Small, HudCanvas.Width, HudCanvas.Height);
        HudCanvas.End(previous);
    }

    /// <summary>arrangeTheseComponentsInThisRectangle: 64 px icons 8 apart, right to left from Right - 384, five in the first row.</summary>
    private void DrawIcons(ActiveBuff buff)
    {
        float alpha = buff.AlphaTimer > 0f ? (Mathf.Cos(buff.AlphaTimer / 100f) + 3f) / 4f : 1f;
        for (int i = 0; i < buff.Icons.Length; i++)
        {
            var box = new Rect(HudCanvas.Width - 640f + 256f - (buffColumn + 1) * 72f, 8f + buffRow * 72f, 64f, 64f);
            if (++buffColumn > 4)
            {
                buffRow++;
                buffColumn %= 4;
            }
            if (!buffHovered && !GameUi.IsMenuOrInventoryOpen && box.Contains(Event.current.mousePosition))
            {
                buffHovered = true;
                buffTooltip = buff.Icons[i].Text + "\n" + TimeLeft(buff.MsLeft);
                buff.Scales[i] = Mathf.Min(4.1f / 4f, buff.Scales[i] + 0.03f / 4f * Time.unscaledDeltaTime * 60f);
            }
            int columns = buffsIcons.width / 16;
            var source = new Rect(buff.Icons[i].Icon % columns * 16, buff.Icons[i].Icon / columns * 16, 16, 16);
            float size = 64f * buff.Scales[i];
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTextureWithTexCoords(new Rect(box.center.x - size / 2f, box.center.y - size / 2f, size, size), buffsIcons,
                StardewUiAtlas.ToUv(source, buffsIcons.width, buffsIcons.height));
            GUI.color = old;
        }
    }

    /// <summary>Buff.getTimeLeft: "Time Remaining: m:ss".</summary>
    private static string TimeLeft(float milliseconds)
    {
        int ms = Mathf.Max(0, (int)milliseconds);
        return "Thời gian còn lại: " + ms / 60000 + ":" + ms % 60000 / 10000 + ms % 60000 % 10000 / 1000;
    }
}

/// <summary>Buff 19: the ice at a frozen farmer's feet, left where they were caught.</summary>
internal static class FrozenBlock
{
    internal static void Show(Transform farmer)
    {
        Texture2D sheet = FarmRanchAssets.Instance != null ? FarmRanchAssets.Instance.cursors2 : null;
        var motor = farmer.GetComponent<CharacterMotor>();
        if (sheet == null || motor == null) return;
        Vector2 standing = motor.StandingPosition;
        var block = new GameObject("Frozen").AddComponent<SpriteRenderer>();
        block.sprite = AtlasSprites.FromTop(sheet, 118, 227, 16, 13, new Vector2(0f, 1f));
        block.transform.position = new Vector3(standing.x - 0.5f, standing.y + 21f / 64f, 0f);
        block.sortingOrder = WorldSortOrder.GetOrder(standing.y - 1f / 64f) + 5;
        Object.Destroy(block.gameObject, 2f);
    }
}
