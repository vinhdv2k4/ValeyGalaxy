using UnityEngine;

/// <summary>
/// Character.yJumpOffset for the farmer: a small hop drawn by lifting the body parts, while the
/// farmer's position, collider and shadow stay on the ground. Runs after the Animator and
/// PlayerAppearance have placed the parts, and takes the lift off again before they run next frame.
/// </summary>
[DefaultExecutionOrder(10000)]
internal sealed class FarmerHop : MonoBehaviour
{
    private static readonly string[] PartNames = { "Body", "Arms", "Pants", "Shirt", "Hair", "Accessory" };
    private const float TicksPerSecond = 60f;

    private Transform[] parts;
    private float applied;
    private float startedAt;
    private int ticks;
    private int offset;
    private float velocity;

    /// <summary>Starts a hop as showEatingItem does: yJumpOffset 1 and yJumpVelocity <paramref name="jumpVelocity"/>.</summary>
    internal static void Begin(GameObject farmer, float jumpVelocity)
    {
        if (farmer == null) return;
        var hop = farmer.GetComponent<FarmerHop>();
        if (hop == null) hop = farmer.AddComponent<FarmerHop>();
        hop.Restart(jumpVelocity);
    }

    private void Restart(float jumpVelocity)
    {
        parts = new Transform[PartNames.Length];
        for (int i = 0; i < PartNames.Length; i++) parts[i] = transform.Find(PartNames[i]);
        startedAt = Time.time;
        ticks = 0;
        offset = 1;
        velocity = jumpVelocity;
        enabled = true;
    }

    private void Update() => Lift(0f);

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
        Lift(-offset / 64f);
        if (offset == 0) enabled = false;
    }

    private void OnDisable() => Lift(0f);

    private void Lift(float height)
    {
        if (parts == null || Mathf.Approximately(height, applied)) return;
        Vector3 change = Vector3.up * (height - applied);
        foreach (Transform part in parts)
            if (part != null) part.localPosition += change;
        applied = height;
    }
}
