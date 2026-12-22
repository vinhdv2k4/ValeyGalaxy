using UnityEngine;

/// <summary>
/// Character.yJumpOffset for the farmer: a small hop that only lifts the drawing, while the farmer's
/// position, collider and shadow stay on the ground. Runs before PlayerAppearance draws.
/// </summary>
[DefaultExecutionOrder(-25)]
internal sealed class FarmerHop : MonoBehaviour
{
    private const float TicksPerSecond = 60f;

    private PlayerAppearance appearance;
    private float startedAt;
    private int ticks;
    private int offset;
    private float velocity;

    /// <summary>
    /// Starts a hop: yJumpVelocity <paramref name="jumpVelocity"/> from yJumpOffset 1 as showEatingItem does,
    /// or from -1 as Character.jumpWithoutSound does.
    /// </summary>
    internal static void Begin(GameObject farmer, float jumpVelocity, int from = 1)
    {
        if (farmer == null) return;
        var hop = farmer.GetComponent<FarmerHop>();
        if (hop == null) hop = farmer.AddComponent<FarmerHop>();
        hop.appearance = farmer.GetComponent<PlayerAppearance>();
        hop.startedAt = Time.time;
        hop.ticks = 0;
        hop.offset = from;
        hop.velocity = jumpVelocity;
        hop.enabled = true;
    }

    /// <summary>Farmer.EndEmoteAnimation: back on the ground at once.</summary>
    internal static void End(GameObject farmer)
    {
        if (farmer != null && farmer.TryGetComponent(out FarmerHop hop)) hop.enabled = false;
    }

    private void LateUpdate()
    {
        // Farmer.Update, once per tick: the velocity falls by 0.5 and the offset moves by it.
        int due = Mathf.FloorToInt((Time.time - startedAt) * TicksPerSecond);
        while (ticks < due && offset != 0)
        {
            ticks++;
            velocity -= 0.5f;
            offset -= (int)velocity;
            if (offset >= 0)
            {
                offset = 0;
                velocity = 0f;
            }
        }
        // Farmer.draw adds yJumpOffset to a position that has it already (getLocalPosition): twice as high.
        if (appearance != null) appearance.JumpOffset = offset * 2;
        if (offset == 0) enabled = false;
    }

    private void OnDisable()
    {
        if (appearance != null) appearance.JumpOffset = 0f;
    }
}
