using UnityEngine;

/// <summary>
/// The bubbling fish splash spot of the current outdoor location (GameLocation.fishSplashPoint):
/// shows the looping animation, plays the slosh when it appears, and tells the rod whether the
/// bobber landed on it. Its position comes from <see cref="FishSplashSchedule"/>.
/// </summary>
internal sealed class FishSplashSpot : MonoBehaviour
{
    private const int SplashRow = 51, SplashFrames = 10;
    private const float SplashInterval = 0.08f;

    private static FishSplashSpot instance;

    private LocationManager subscribedLocations;
    private FarmDayClock subscribedClock;
    private LocationWaterMap water;
    private Vector2Int? spot;
    private SheetAnimation bubbles;

    /// <summary>True when a bobber at <paramref name="bobber"/> touches the splash tile.</summary>
    internal static bool Covers(Vector3 bobber)
    {
        if (instance == null || instance.spot == null || instance.water == null) return false;
        Vector3 center = instance.water.TileCenter(instance.spot.Value);
        return Mathf.Abs(bobber.x - center.x) < 1f && Mathf.Abs(bobber.y - center.y) < 1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        var host = new GameObject("Fish Splash Spot");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<FishSplashSpot>();
    }

    // The location manager and clock appear once a farm is loaded; follow them when they do.
    private void Update()
    {
        var locations = LocationManager.Instance;
        if (locations != subscribedLocations)
        {
            if (subscribedLocations != null) subscribedLocations.LocationChanged -= OnLocationChanged;
            subscribedLocations = locations;
            if (locations != null) locations.LocationChanged += OnLocationChanged;
            OnLocationChanged();
        }
        var clock = FarmDayClock.Instance;
        if (clock != subscribedClock)
        {
            if (subscribedClock != null) subscribedClock.TimeTick -= Refresh;
            subscribedClock = clock;
            if (clock != null) clock.TimeTick += Refresh;
            Refresh();
        }
        // GameLocation.UpdateWhenCurrentLocation: now and then a faint ripple beside it.
        if (spot != null && Random.value < 0.02f * Time.deltaTime * 60f)
        {
            var ripple = WorldSprite.AddRow(water.Location, 0, (Vector2)spot.Value * 64f +
                new Vector2(Random.Range(-32, 32), Random.Range(-32, 32)));
            if (ripple == null) return;
            ripple.Alpha = 0.3f;
            ripple.SortingOrder = WorldSortOrder.GetOrder(water.TileCenter(spot.Value).y, 0f, 6);
        }
    }

    private void OnDestroy()
    {
        if (subscribedLocations != null) subscribedLocations.LocationChanged -= OnLocationChanged;
        if (subscribedClock != null) subscribedClock.TimeTick -= Refresh;
        if (instance == this) instance = null;
    }

    private void OnLocationChanged()
    {
        GameLocation location = subscribedLocations != null ? subscribedLocations.CurrentLocation : null;
        // Only outdoor water gets spots, and the standard farm has none (whichFarm != riverland).
        water = location != null && location.IsOutdoors && !LandSlots.IsFarmland(location.LocationName)
            ? LocationWaterMap.For(location) : null;
        spot = null;
        Refresh();
    }

    private void Refresh()
    {
        Vector2Int? previous = spot;
        spot = water == null || subscribedClock == null ? null
            : FishSplashSchedule.SpotAt(water, water.Location.LocationName, subscribedClock.Day, subscribedClock.TimeOfDay);
        if (spot == previous) return;
        ShowBubbles(previous == null && spot != null);
    }

    private void ShowBubbles(bool appeared)
    {
        if (spot == null)
        {
            if (bubbles != null) bubbles.gameObject.SetActive(false);
            return;
        }
        Vector3 center = water.TileCenter(spot.Value);
        bubbles ??= SheetAnimation.CreateLoop("Fish splash", transform, SplashRow, SplashFrames, SplashInterval,
            WorldSortOrder.GetOrder(center.y, 0f, 5));
        if (bubbles == null) return;
        bubbles.transform.position = center;
        bubbles.GetComponent<SpriteRenderer>().sortingOrder = WorldSortOrder.GetOrder(center.y, 0f, 5);
        bubbles.gameObject.SetActive(true);
        if (appeared) GameAudio.Play("waterSlosh");
    }
}
