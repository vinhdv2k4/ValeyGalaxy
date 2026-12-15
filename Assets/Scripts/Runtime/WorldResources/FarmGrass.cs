using System.Collections;
using UnityEngine;

/// <summary>Three spring grass tufts from a Paths marker.</summary>
public sealed class FarmGrass : WorldResource
{
    protected override void Awake()
    {
        base.Awake();
        requiredToolKind = PlayerItemKind.Material;
        maxHealth = health = 3;
    }

    protected override void EnsureCollider()
    {
        if (GetComponent<Collider2D>() != null) return;
        var collider = gameObject.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(0.9f, 0.8f);
        collider.isTrigger = true;
    }

    /// <summary><paramref name="blades"/> is Grass.numberOfWeeds (1-4): one tuft and one cut each.</summary>
    public void Setup(Sprite[] variants, System.Random random, int blades = 3)
    {
        if (variants == null || variants.Length == 0) return;
        blades = Mathf.Clamp(blades, 1, 4);
        maxHealth = health = blades;
        for (int i = 0; i < blades; i++)
        {
            var tuft = new GameObject("Tuft");
            tuft.transform.SetParent(transform, false);
            tuft.transform.localPosition = new Vector3(
                (i % 2 == 0 ? -0.18f : 0.18f) + (float)(random.NextDouble() - 0.5) * 0.15f,
                (i >= 2 ? -0.16f : 0.08f) + (float)(random.NextDouble() - 0.5) * 0.1f,
                0f);
            var renderer = tuft.AddComponent<SpriteRenderer>();
            renderer.sprite = variants[random.Next(variants.Length)];
            renderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y, -0.5f);
        }
    }

    public override bool Hit(ItemUseContext context)
    {
        if (isBroken || !CanHarvest(context.Item?.itemData, context.Item?.kind ?? PlayerItemKind.Material)) return false;
        // A scythe or blade slicing grass: daggerswipe 50 ms after the hit (a dagger itself plays swordswipe).
        bool dagger = context.Item?.itemData is MeleeWeaponData weapon && weapon.weaponType == MeleeWeaponType.Dagger;
        if (dagger) GameAudio.Play("swordswipe");
        else StartCoroutine(PlayAfter("daggerswipe", 0.05f));
        // Grass.performToolAction: one weed a hit, two with the Golden Scythe (53).
        int cut = context.Item?.itemData?.itemId == "weapon_53" ? 2 : 1;
        // Each blow: sprite row 28 in the season's grass colour, -16..16 px off, 60-100 ms, flipped at random.
        SheetAnimationEffect.Play(transform.position + new Vector3(Random.Range(-16, 16), Random.Range(-16, 16), 0f) / 64f,
            28, 8, Random.Range(60, 100) / 1000f, CutColour, Random.value < 0.5f);
        if (health <= cut)
        {
            FinishRemoval(context.User, false, health, () => OnBreak(context.Facing));
            return true;
        }
        for (int i = 0; i < cut; i++)
        {
            int index = --health;
            if (index < transform.childCount) transform.GetChild(index).gameObject.SetActive(false);
        }
        Shake(0.3f, 0.35f);
        return true;
    }

    private static IEnumerator PlayAfter(string cue, float delay)
    {
        yield return new WaitForSeconds(delay);
        GameAudio.Play(cue);
    }

    /// <summary>Grass.performToolAction: any MeleeWeapon but a club (type 2).</summary>
    public override bool CanHarvest(ItemData tool, PlayerItemKind kind)
        => tool is MeleeWeaponData weapon ? weapon.weaponType != MeleeWeaponType.Club : kind == PlayerItemKind.Sword;

    /// <summary>Grass.performToolAction colours: spring (60,180,58), summer (110,190,24), fall (219,102,58), else Green.</summary>
    private static Color CutColour => SeasonalTextures.CurrentSeason switch
    {
        0 => new Color(60f / 255f, 180f / 255f, 58f / 255f),
        1 => new Color(110f / 255f, 190f / 255f, 24f / 255f),
        2 => new Color(219f / 255f, 102f / 255f, 58f / 255f),
        _ => new Color(0f, 128f / 255f, 0f)
    };

    /// <summary>The last blade cut: the grass is simply gone (no sound of its own, nothing dropped).</summary>
    protected override void OnBreak(Vector2 hitDirection) => Destroy(gameObject);

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!isBroken && other.GetComponentInParent<CharacterMotor>() != null)
            Shake(0.2f, 0.3f);
    }

    public override void Shake(float intensity, float duration)
    {
        if (shakeCoroutine != null) StopCoroutine(shakeCoroutine);
        shakeCoroutine = StartCoroutine(ShakeTufts(intensity, duration));
    }

    private IEnumerator ShakeTufts(float intensity, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float angle = Mathf.Sin(elapsed * 35f) * intensity * (1f - elapsed / duration) * Mathf.Rad2Deg;
            for (int i = 0; i < transform.childCount; i++)
                transform.GetChild(i).localRotation = Quaternion.Euler(0f, 0f, angle);
            yield return null;
        }
        for (int i = 0; i < transform.childCount; i++)
            transform.GetChild(i).localRotation = Quaternion.identity;
        shakeCoroutine = null;
    }
}
