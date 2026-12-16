using UnityEngine;

/// <summary>Sheets for the monsters built in code: frames cut left-to-right, top-to-bottom.</summary>
internal static class MonsterSheets
{
    internal static Sprite[] Frames(string sheetName, int width, int height, float pivotY = 0.25f)
    {
        var sheet = Resources.Load<Texture2D>("Monsters/Sheets/" + sheetName);
        if (sheet == null) return null;
        int columns = sheet.width / width, rows = Mathf.CeilToInt(sheet.height / (float)height);
        var frames = new Sprite[columns * rows];
        for (int index = 0; index < frames.Length; index++)
        {
            int top = index / columns * height;
            frames[index] = AtlasSprites.FromTop(sheet, index % columns * width, top, width,
                Mathf.Min(height, sheet.height - top), new Vector2(0.5f, pivotY));
        }
        return frames;
    }

    internal static Sprite[] Slice(Sprite[] frames, int first, int count)
    {
        var slice = new Sprite[count];
        for (int i = 0; i < count; i++) slice[i] = frames[first + i];
        return slice;
    }
}

/// <summary>Walks with the row of frames for the way it faces (down, right, up, left), 4 frames each.</summary>
internal abstract class DirectionalMonster : MonoBehaviour
{
    protected MineMonsterInstance Monster;
    protected Sprite[] AllFrames;
    private int facing = -1;

    protected virtual void Start()
    {
        Monster = GetComponent<MineMonsterInstance>();
        AllFrames = Monster.Frames;
    }

    protected void FaceTowards(Vector2 direction)
    {
        if (AllFrames == null || AllFrames.Length < 16 || direction.sqrMagnitude < 0.0001f) return;
        int next = Mathf.Abs(direction.x) > Mathf.Abs(direction.y) ? (direction.x > 0 ? 1 : 3) : (direction.y > 0 ? 2 : 0);
        if (next == facing) return;
        facing = next;
        Monster.SetFrames(MonsterSheets.Slice(AllFrames, facing * 4, 4));
    }
}

/// <summary>
/// Monsters/Mummy: at zero health it crumbles (frames 16-19) and stands up again ten seconds later
/// at full health. Only a bomb finishes it while it is down (Mummy.takeDamage).
/// </summary>
internal sealed class MummyCrumble : DirectionalMonster, IMonsterDeathHandler
{
    private const float ReviveSeconds = 10f;
    private float reviveAt;
    private int savedDamage;
    private bool Crumbled => reviveAt > 0f;

    public bool CanBeHurt(bool isBomb) => !Crumbled || isBomb;

    public bool PreventDeath(bool isBomb)
    {
        if (isBomb) return false;
        reviveAt = Time.time + ReviveSeconds;
        savedDamage = Monster.ContactDamage;
        Monster.ContactDamage = 0;
        Monster.SelfDriven = true;
        Monster.SetFrames(MonsterSheets.Slice(AllFrames, 16, 4));
        GameAudio.Play("monsterdead");
        return true;
    }

    public void OnDeath() { }

    private void Update()
    {
        if (Monster == null) return;
        if (Crumbled)
        {
            float left = reviveAt - Time.time;
            // Mummy.updateAnimation: under 2 s from standing up it shakes for the time left.
            if (left < 2f && left > 0f) Monster.Shake(Mathf.RoundToInt(left * 1000f));
            // Holds the crumbled frame, then plays the crumble backwards to stand up.
            int frame = left > 0.4f ? 19 : 16 + Mathf.Clamp(Mathf.FloorToInt(left / 0.1f), 0, 3);
            Monster.ShowFrame(AllFrames[frame]);
            if (left > 0f) return;
            reviveAt = 0f;
            Monster.ContactDamage = savedDamage;
            Monster.SelfDriven = false;
            FaceTowardsTarget(true);
            return;
        }
        FaceTowardsTarget(false);
    }

    private void FaceTowardsTarget(bool reset)
    {
        if (Monster.Target == null) return;
        if (reset) Monster.SetFrames(MonsterSheets.Slice(AllFrames, 0, 4));
        FaceTowards((Vector2)Monster.Target.StandingPosition - (Vector2)transform.position);
    }
}

/// <summary>
/// Monsters/Serpent: drawn turned along its flight (Serpent.drawAboveAllLayers, rotation: 0 up, clockwise),
/// frames 0-9 at 40 ms.
/// </summary>
internal sealed class SerpentFlight : MonoBehaviour
{
    private MineMonsterInstance monster;

    private void Start() => monster = GetComponent<MineMonsterInstance>();

    private void LateUpdate()
    {
        if (monster == null) return;
        transform.rotation = Quaternion.Euler(0f, 0f, -monster.FlightRotation * Mathf.Rad2Deg);
    }
}

/// <summary>Monsters/BigSlime: when it dies, three times in four it splits into two to four slimes.</summary>
internal sealed class BigSlimeSplit : MonoBehaviour, IMonsterDeathHandler
{
    public bool CanBeHurt(bool isBomb) => true;
    public bool PreventDeath(bool isBomb) => false;

    public void OnDeath()
    {
        var monster = GetComponent<MineMonsterInstance>();
        var floor = GetComponentInParent<MineMonsterSpawner>() ?? FindFirstObjectByType<MineMonsterSpawner>();
        if (floor == null || Random.value >= 0.75f) return;
        int count = Random.Range(2, 5);
        for (int i = 0; i < count; i++)
            floor.SpawnAt(MineMonsterSpawner.MineMonsterKind.GreenSlime, transform.position + (Vector3)(Random.insideUnitCircle * 0.5f));
    }
}

/// <summary>
/// Monsters/DinoMonster (Pepper Rex): stalks the farmer and, when close and facing them, breathes a
/// stream of fireballs that burn for the breath's damage.
/// </summary>
internal sealed class PepperRexBreath : DirectionalMonster
{
    private const float BreathRange = 4f, BreathSeconds = 1.2f, Cooldown = 4f, FireballDamage = 10f;
    private float nextBreath, breathingUntil, nextFireball;

    protected override void Start()
    {
        base.Start();
        nextBreath = Time.time + Random.Range(1f, Cooldown);
    }

    private void Update()
    {
        if (Monster == null || Monster.Target == null || Monster.Hidden) return;
        Vector2 toFarmer = (Vector2)Monster.Target.StandingPosition - (Vector2)transform.position;
        FaceTowards(toFarmer);
        if (Time.time < breathingUntil)
        {
            if (Time.time >= nextFireball)
            {
                nextFireball = Time.time + 0.1f;
                MonsterProjectile.Launch(MonsterProjectiles.Fireball, transform.position, toFarmer, (int)FireballDamage, Monster.Target);
            }
            return;
        }
        Monster.SelfDriven = false;
        if (Time.time < nextBreath || toFarmer.magnitude > BreathRange) return;
        nextBreath = Time.time + Cooldown;
        breathingUntil = Time.time + BreathSeconds;
        Monster.SelfDriven = true;
        GameAudio.Play("furnace");
    }
}

