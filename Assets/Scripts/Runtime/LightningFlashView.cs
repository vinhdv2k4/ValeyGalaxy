using System;
using DailyEvents;
using UnityEngine;

/// <summary>A strike of today's storm (LightningStrike on the server): x is -1 when no lightning rod takes it.</summary>
[Serializable]
public sealed class OnlineLightningStrike
{
    public int time, x, y;
}

/// <summary>
/// Utility.performLightningUpdate and Farm.doLightningStrike: every ten game minutes of a stormy day. The strikes and the
/// lightning rods they charge are the server's: a flash with "thunder" outdoors, a bolt for who is on the Farm. In the
/// other ten minutes a tenth has a small flash with a late "thunder_small". What a strike without a rod hits is settled
/// by the server at night.
/// </summary>
internal sealed class LightningFlashView : MonoBehaviour
{
    private float secondFlashAt = -1f, secondFlashAlpha;
    private float thunderAt = -1f;
    private int lastTime = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        var host = new GameObject("Lightning Flash");
        DontDestroyOnLoad(host);
        host.AddComponent<LightningFlashView>();
    }

    private void Update()
    {
        var clock = FarmDayClock.Instance;
        if (clock == null) return;
        int time = clock.TimeOfDay;
        if (time != lastTime)
        {
            // Game1.performTenMinuteClockUpdate: isLightning and timeOfDay < 2400.
            bool tick = lastTime >= 0 && time > lastTime && time < 2400;
            lastTime = time;
            if (tick && clock.CurrentWeather == FarmWeather.Storm && !clock.IsChangingDay) Roll(time);
        }
        if (secondFlashAt >= 0f && Time.time >= secondFlashAt)
        {
            secondFlashAt = -1f;
            ScreenEffects.Flash(secondFlashAlpha);
        }
        if (thunderAt >= 0f && Time.time >= thunderAt)
        {
            thunderAt = -1f;
            GameAudio.Play("thunder_small");
        }
    }

    private static bool Outdoors()
    {
        var location = LocationManager.Instance?.CurrentLocation;
        return location != null && location.IsOutdoors && location.LocationName != "Desert" &&
               !MineManager.IsMineFloor(location.LocationName);
    }

    private void Roll(int time)
    {
        var strikes = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot?.lightningStrikes;
        OnlineLightningStrike strike = strikes == null ? null : Array.Find(strikes, one => one.time == time);
        if (strike != null)
        {
            if (Outdoors())
            {
                ScreenEffects.Flash(0.5f + UnityEngine.Random.value);
                GameAudio.Play("thunder");
            }
            if (strike.x < 0) return;
            PlacedObjectsView.StrikeRod(strike.x, strike.y);
            GameLocation map = LocationManager.Instance.CurrentLocation;
            if (map != null && map.LocationName == "Farm") Bolt(map, new Vector2(strike.x * 64 + 32, strike.y * 64));
        }
        else if (UnityEngine.Random.value < 0.1f && Outdoors())
        {
            ScreenEffects.Flash(0.5f + UnityEngine.Random.value);
            if (UnityEngine.Random.value < 0.5f)
            {
                secondFlashAlpha = 0.3f + UnityEngine.Random.value;
                secondFlashAt = Time.time + UnityEngine.Random.Range(500, 1000) / 1000f;
            }
            thunderAt = Time.time + UnityEngine.Random.Range(500, 1500) / 1000f;
        }
    }

    /// <summary>Utility.drawLightningBolt: pieces of 37 x 57 from the place struck (map pixels) up to the map's top.</summary>
    internal static void Bolt(GameLocation map, Vector2 strike)
    {
        const int high = 57 * 4;
        int order = WorldSortOrder.GetOrder(WorldSprite.Corner(map).y - (strike.y + 42f) / 64f);
        for (Vector2 at = strike - new Vector2(37 * 4 / 2, high); at.y > -high; at.y -= high)
        {
            var piece = WorldSprite.Add(map, StardewUiAtlas.Cursors, new RectInt(644, 1078, 37, 57), at);
            if (piece == null) return;
            piece.FrameMs = 9999f;
            piece.Loops = 999;
            piece.Flipped = UnityEngine.Random.value < 0.5f;
            piece.SortingOrder = order;
            piece.AlphaFade = 0.025f;
            piece.LightRadius = 2f;
            piece.LightColor = Color.black;
            piece.DelayMs = 200f;
        }
    }
}
