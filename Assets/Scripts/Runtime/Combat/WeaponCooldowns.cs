using UnityEngine;

/// <summary>
/// MeleeWeapon's special-move cooldowns for the local farmer (the static defenseCooldown,
/// daggerCooldown and clubCooldown): one per weapon kind, shared by every weapon of that kind.
/// When one runs out "objectiveComplete" plays and the weapon's icon swells for a moment
/// (addedSwordScale and the others). Acrobats wait half as long.
/// </summary>
internal static class WeaponCooldowns
{
    // MeleeWeapon.defenseCooldownTime, daggerCooldownTime, clubCooldownTime.
    private static readonly float[] FullSeconds = { 1.5f, 3f, 6f };
    private const int Acrobat = 28;
    // addedSwordScale starts at 0.5 and loses 0.01 a tick.
    private const float ReadyScale = 0.5f, ScaleFadePerSecond = 0.6f;

    private static readonly float[] endsAt = new float[3];
    private static readonly float[] readyAt = { float.MinValue, float.MinValue, float.MinValue };
    private static readonly bool[] waiting = new bool[3];

    private static int Kind(MeleeWeaponType type) => type switch
    {
        MeleeWeaponType.Dagger => 1,
        MeleeWeaponType.Club => 2,
        _ => 0
    };

    internal static bool IsReady(MeleeWeaponType type) => Time.time >= endsAt[Kind(type)];

    /// <summary>The special move was used: its kind waits its full time, or half for an Acrobat.</summary>
    internal static void Start(MeleeWeaponType type, NetworkCharacterStats stats)
    {
        int kind = Kind(type);
        float seconds = FullSeconds[kind];
        if (stats != null && stats.HasProfession(Acrobat)) seconds /= 2f;
        endsAt[kind] = Time.time + seconds;
        waiting[kind] = true;
    }

    /// <summary>
    /// MeleeWeapon.drawInMenu: the share of the full cooldown still left, drawn as a red block
    /// rising from the bottom of the weapon's slot.
    /// </summary>
    internal static float Remaining(MeleeWeaponType type)
    {
        int kind = Kind(type);
        return Mathf.Clamp01((endsAt[kind] - Time.time) / FullSeconds[kind]);
    }

    /// <summary>How much larger the weapon's icon is drawn just after its cooldown ended.</summary>
    internal static float AddedScale(MeleeWeaponType type) =>
        Mathf.Max(0f, ReadyScale - (Time.time - readyAt[Kind(type)]) * ScaleFadePerSecond);

    /// <summary>MeleeWeapon.weaponsTypeUpdate: plays the ready sound once each cooldown ends.</summary>
    internal static void Update()
    {
        // Farmer.Update: if (Game1.shouldTimePass()) MeleeWeapon.weaponsTypeUpdate.
        if (FarmDayClock.Instance?.IsTimeStopped == true)
        {
            for (int kind = 0; kind < waiting.Length; kind++)
                if (waiting[kind]) endsAt[kind] += Time.deltaTime;
            return;
        }
        for (int kind = 0; kind < waiting.Length; kind++)
        {
            if (!waiting[kind] || Time.time < endsAt[kind]) continue;
            waiting[kind] = false;
            readyAt[kind] = Time.time;
            GameAudio.Play("objectiveComplete");
        }
    }
}
