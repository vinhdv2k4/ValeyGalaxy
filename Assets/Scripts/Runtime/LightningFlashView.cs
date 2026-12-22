using DailyEvents;
using UnityEngine;

/// <summary>
/// Storm flashes and thunder (Farm.doLightningStrike): every ten game minutes of a stormy day a
/// 12.5% big flash with "thunder", otherwise a 10% small flash with a late "thunder_small", seen only
/// outdoors. Purely cosmetic: the strikes themselves (lightning rods, crops, fruit trees) are rolled
/// by the server overnight (Utility.performLightningUpdate in FruitTrees.StrikeFruitTrees).
/// </summary>
internal sealed class LightningFlashView : MonoBehaviour
{
    private readonly System.Random random = new();
    private Texture2D white;
    private float flashAlpha;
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
            bool tick = lastTime >= 0 && time > lastTime && time < 2400;
            lastTime = time;
            if (tick && clock.CurrentWeather == FarmWeather.Storm && Outdoors()) Roll();
        }
        if (secondFlashAt >= 0f && Time.time >= secondFlashAt)
        {
            secondFlashAt = -1f;
            flashAlpha = Mathf.Max(flashAlpha, secondFlashAlpha);
        }
        if (thunderAt >= 0f && Time.time >= thunderAt)
        {
            thunderAt = -1f;
            GameAudio.Play("thunder_small");
        }
        // Game1 draw: flashAlpha -= 0.1 each frame at 60 fps.
        if (flashAlpha > 0f) flashAlpha = Mathf.Max(0f, flashAlpha - 6f * Time.unscaledDeltaTime);
    }

    private static bool Outdoors()
    {
        var location = LocationManager.Instance?.CurrentLocation;
        return location != null && location.IsOutdoors && location.LocationName != "Desert" &&
               !MineManager.IsMineFloor(location.LocationName);
    }

    private void Roll()
    {
        if (random.NextDouble() < 0.125)
        {
            flashAlpha = (float)(0.5 + random.NextDouble());
            GameAudio.Play("thunder");
        }
        else if (random.NextDouble() < 0.1)
        {
            flashAlpha = (float)(0.5 + random.NextDouble());
            if (random.NextDouble() < 0.5)
            {
                secondFlashAlpha = (float)(0.3 + random.NextDouble());
                secondFlashAt = Time.time + random.Next(500, 1000) / 1000f;
            }
            thunderAt = Time.time + random.Next(500, 1500) / 1000f;
        }
    }

    private void OnGUI()
    {
        if (flashAlpha <= 0f || !GameOptions.Is(GameOptions.ScreenFlash) || Event.current.type != EventType.Repaint) return;
        if (white == null) white = Texture2D.whiteTexture;
        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, Mathf.Min(1f, flashAlpha));
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white);
        GUI.color = previous;
    }
}
