using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The lights farmers carry, their own and every other farmer's on the map: Ring.onEquip / onNewLocation (the lantern
/// mask at Position + (21, 64)) and Object.actionWhenBeingHeld (a held torch, Jack-O-Lantern or lamp post, at
/// Position + (32, -64)).
/// </summary>
public sealed partial class WorldLightingController
{
    private const int LanternMask = 1;
    private static readonly Color SmallGlow = new Color32(0, 50, 170, 255), Glow = new Color32(0, 30, 150, 255),
        IridiumPutOn = new Color32(0, 80, 0, 255);

    private sealed class FarmerLights
    {
        internal WorldLightSource Left, Right, Held;
        internal int LeftRing, RightRing;
        // Rings put on since arriving here: Ring.onEquip's colour for 527 / 888 differs from onNewLocation's.
        internal bool LeftPutOn, RightPutOn, Known;
    }

    private readonly Dictionary<Component, FarmerLights> farmerLights = new();
    private readonly List<Component> gone = new();

    private void UpdateFarmerLights()
    {
        bool festival = DailyEventPlayer.Active != null && DailyEventPlayer.Active.AtFestival;
        if (farmer != null)
        {
            var slot = inventory != null ? inventory.SelectedSlot : null;
            string held = slot != null && !slot.IsEmpty ? slot.Data?.itemId : null;
            var (left, right) = EquipmentEffects.GlowRings(farmerState != null ? farmerState.Snapshot?.equipment : null);
            Carry(farmer, farmer.isActiveAndEnabled, farmer.StandingPosition, left, right, festival ? null : held);
        }
        IReadOnlyList<RemotePlayerPuppet> others = RemotePlayerPuppet.Live;
        for (int i = 0; i < others.Count; i++)
        {
            RemotePlayerPuppet other = others[i];
            Carry(other, true, other.StandingPosition, other.LeftGlow, other.RightGlow, festival ? null : other.HeldItemId);
        }

        foreach (var pair in farmerLights)
            if (pair.Key == null || pair.Key is Behaviour { isActiveAndEnabled: false }) gone.Add(pair.Key);
        foreach (Component left in gone)
        {
            Discard(farmerLights[left]);
            farmerLights.Remove(left);
        }
        gone.Clear();
    }

    private void Carry(Component who, bool shown, Vector3 standing, int left, int right, string held)
    {
        if (!shown) return;
        if (!farmerLights.TryGetValue(who, out FarmerLights lights))
        {
            if (left == 0 && right == 0 && HeldLight(held).Radius <= 0f) return;
            farmerLights[who] = lights = new FarmerLights();
        }
        if (lights.LeftRing != left) lights.LeftPutOn = lights.Known;
        if (lights.RightRing != right) lights.RightPutOn = lights.Known;
        lights.Known = true;
        // Position = standing - (32, 16) px.
        Vector3 ringAt = standing + new Vector3((21f - 32f) / 64f, -(64f - 16f) / 64f, 0f);
        lights.LeftRing = left;
        lights.RightRing = right;
        Ring(ref lights.Left, left, lights.LeftPutOn, ringAt);
        Ring(ref lights.Right, right, lights.RightPutOn, ringAt);
        var (radius, taken) = HeldLight(held);
        Show(ref lights.Held, "Held light", SconceMask, radius, taken, standing + new Vector3(0f, 80f / 64f, 0f));
    }

    private void Ring(ref WorldLightSource light, int ring, bool putOn, Vector3 at) =>
        Show(ref light, "Ring light", LanternMask, ring == 0 ? 0f : ring == 516 ? 5f : 10f,
            ring == 516 ? SmallGlow : ring is 527 or 888 && putOn ? IridiumPutOn : Glow, at);

    private void Show(ref WorldLightSource light, string label, int mask, float radius, Color taken, Vector3 at)
    {
        if (light == null)
        {
            if (radius <= 0f) return;
            light = WorldLightSource.Create(transform, label, mask, radius, taken, Vector3.zero);
        }
        if (light.gameObject.activeSelf != radius > 0f) light.gameObject.SetActive(radius > 0f);
        if (radius <= 0f) return;
        if (light.Radius != radius) light.Radius = radius;
        light.Taken = taken;
        light.transform.position = at;
    }

    /// <summary>Object.initializeLightSource for what a farmer can hold up: torch, Jack-O-Lantern, the two lamp posts.</summary>
    internal static (float Radius, Color Taken) HeldLight(string itemId) => itemId switch
    {
        "object_93" or "torch" => (1.25f, new Color(0.9f / 255f, 0.9f / 255f, 0.9f / 255f, 0.9f)),
        "object_746" => (0.5f, new Color(0.65f / 255f, 0.65f / 255f, 0.65f / 255f, 0.65f)),
        "big_craftable_152" or "big_craftable_153" => (3f, new Color32(0, 40, 80, 255)),
        _ => (0f, Color.black)
    };

    /// <summary>Farmer.currentLocation changed: Ring.onNewLocation for everyone here.</summary>
    private void ArriveFarmerLights()
    {
        foreach (FarmerLights lights in farmerLights.Values) lights.LeftPutOn = lights.RightPutOn = false;
    }

    private void HideFarmerLights()
    {
        foreach (FarmerLights lights in farmerLights.Values) Discard(lights);
        farmerLights.Clear();
    }

    private static void Discard(FarmerLights lights)
    {
        if (lights.Left != null) Destroy(lights.Left.gameObject);
        if (lights.Right != null) Destroy(lights.Right.gameObject);
        if (lights.Held != null) Destroy(lights.Held.gameObject);
    }
}
