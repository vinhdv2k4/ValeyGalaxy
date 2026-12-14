using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A festival villager moving during a timed contest, like an NPCController made by the egg hunt's
/// "advancedMove" commands: a looping path of whole-tile steps ("x 0" / "0 y"), where a pair with both
/// numbers set is a pause ("direction milliseconds": face that way and wait). The puppet walks at
/// the NPC speed of 2 pixels per frame (1.875 tiles a second) with the sheet's walking frames (down,
/// right, up, left rows of four). Villagers without a path walk to random spots near where they started.
/// </summary>
internal sealed class FestivalWanderer : MonoBehaviour
{
    private const float Speed = 2f * 60f / 64f, Range = 6f, FrameSeconds = 0.15f;

    // Data/Festivals/spring13 "mainEvent": "advancedMove <name> false ..." for the egg hunt's
    // contestants, from their MainEvent places on Town-EggFestival. Walked once, not looped.
    private static readonly Dictionary<string, Vector2Int[]> EggHuntPaths = new()
    {
        ["Maru"] = new[] { new Vector2Int(-2, 0), new(0, 6), new(-9, 0), new(0, -2), new(-9, 0), new(0, -1), new(2, 0), new(0, -12), new(6, 0), new(0, -7), new(3, 0) },
        ["Abigail"] = new[] { new Vector2Int(0, 21), new(-20, 0), new(0, 3), new(7, 0), new(0, -15), new(-9, 0), new(9, 0), new(0, 18) },
        ["Jas"] = new[] { new Vector2Int(0, 12), new(8, 0), new(0, 10), new(3, 0), new(0, 4), new(14, 0), new(0, -20), new(-6, 0), new(0, 3) },
        ["Sam"] = new[] { new Vector2Int(4, 0), new(0, -4), new(2, 0), new(0, -4), new(12, 0), new(0, -6), new(19, 0), new(0, 20), new(0, -20), new(0, 20) },
        ["Vincent"] = new[] { new Vector2Int(0, 3), new(24, 0), new(0, 21), new(9, 0), new(0, 4), new(-20, 0), new(20, 0), new(-20, 0) },
        ["Leo"] = new[] { new Vector2Int(0, -10), new(-1, 0), new(0, -3), new(-6, 0), new(0, -2), new(-3, 0), new(0, -3), new(-1, 0), new(0, 20), new(-5, 0), new(0, -10), new(-2, 0) }
    };

    private SpriteRenderer spriteRenderer;
    private Sprite[] frames;
    private Vector3 home, target;
    private float pauseUntil, frameTimer;
    private int frame, facingRow;
    private Vector2Int[] path;
    private int step = -1;
    private bool loop = true;
    private System.Action done;

    /// <summary>
    /// "advancedMove name false ...": walks <paramref name="steps"/> once from where the actor stands,
    /// then calls <paramref name="finished"/> (NPCController's endBehavior) and stays there.
    /// </summary>
    internal static void Follow(Transform actor, Sprite[] importedFrames, Vector2Int[] steps, System.Action finished)
    {
        if (actor == null) { finished?.Invoke(); return; }
        Begin(actor, importedFrames);
        var wanderer = actor.GetComponent<FestivalWanderer>();
        if (wanderer == null) { finished?.Invoke(); return; }
        wanderer.path = steps;
        wanderer.loop = false;
        wanderer.done = finished;
        wanderer.pauseUntil = Time.time;
    }

    /// <summary>"advancedMove name true ...": walks <paramref name="steps"/> over and over until stopped.</summary>
    internal static void Patrol(Transform actor, Sprite[] importedFrames, Vector2Int[] steps)
    {
        if (actor == null) return;
        Begin(actor, importedFrames);
        var wanderer = actor.GetComponent<FestivalWanderer>();
        if (wanderer == null) return;
        wanderer.path = steps;
        wanderer.loop = true;
        wanderer.pauseUntil = Time.time;
    }

    internal static void Begin(Transform actor, Sprite[] importedFrames)
    {
        if (actor == null) return;
        // Not "GetComponent() ?? AddComponent()": in the Editor a missing component comes back as a
        // fake-null object that "??" keeps, so no wanderer was ever added and the hunters stood still.
        var wanderer = actor.GetComponent<FestivalWanderer>();
        if (wanderer == null) wanderer = actor.gameObject.AddComponent<FestivalWanderer>();
        wanderer.spriteRenderer = actor.GetComponent<SpriteRenderer>();
        wanderer.frames = NpcSprites.CharacterFrames(importedFrames);
        wanderer.home = wanderer.target = actor.position;
        wanderer.path = EggHuntPaths.TryGetValue(actor.name, out var steps) ? steps : null;
        wanderer.step = -1;
        // The egg hunt's "advancedMove ... false" paths are walked once; others keep wandering.
        wanderer.loop = wanderer.path == null;
        wanderer.done = null;
        wanderer.pauseUntil = Time.time + (wanderer.path != null ? 0f : Random.Range(0f, 0.6f));
    }

    internal static void Stop(Transform actor)
    {
        var wanderer = actor != null ? actor.GetComponent<FestivalWanderer>() : null;
        if (wanderer != null) Destroy(wanderer);
    }

    private void Update()
    {
        if (spriteRenderer == null || frames == null || frames.Length < 16) return;
        Vector3 offset = target - transform.position;
        if (offset.sqrMagnitude < 0.0004f)
        {
            transform.position = target;
            if (Time.time < pauseUntil) return;
            if (path != null) NextStep();
            else if (!loop) return;
            else
            {
                target = home + new Vector3(Random.Range(-Range, Range), Random.Range(-Range * 0.6f, Range * 0.6f));
                pauseUntil = Time.time + Random.Range(0.4f, 1.4f);
            }
            spriteRenderer.sprite = frames[facingRow];
            return;
        }
        transform.position = Vector3.MoveTowards(transform.position, target, Speed * Time.deltaTime);
        spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
        // Facing rows: down 0, right 4, up 8, left 12.
        facingRow = Mathf.Abs(offset.x) > Mathf.Abs(offset.y) ? (offset.x > 0 ? 4 : 12) : (offset.y > 0 ? 8 : 0);
        frameTimer += Time.deltaTime;
        if (frameTimer >= FrameSeconds) { frameTimer = 0f; frame = (frame + 1) % 4; }
        spriteRenderer.sprite = frames[facingRow + frame];
    }

    /// <summary>NPCController.setMoving: the next step of the looping path (map y grows downward).</summary>
    private void NextStep()
    {
        if (!loop && step + 1 >= path.Length)
        {
            var finished = done;
            done = null;
            path = null;
            spriteRenderer.sprite = frames[facingRow];
            Destroy(this);
            finished?.Invoke();
            return;
        }
        step = (step + 1) % path.Length;
        Vector2Int next = path[step];
        if (next.x != 0 && next.y != 0)
        {
            int direction = next.x % 4;
            facingRow = direction switch { 0 => 8, 1 => 4, 3 => 12, _ => 0 };
            pauseUntil = Time.time + next.y / 1000f;
            return;
        }
        target = transform.position + new Vector3(next.x, -next.y, 0f);
    }
}
