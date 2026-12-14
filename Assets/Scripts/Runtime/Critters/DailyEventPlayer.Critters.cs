using UnityEngine;

/// <summary>Bushes shaken by ambient critters (AmbientCritters.Rabbit).</summary>
internal sealed partial class DailyEventPlayer
{
    /// <summary>
    /// Bush.shake from a rabbit diving in (Rabbit -> Bush.performUseAction): a medium bush showing
    /// berries in season drops 1 + Foraging level / 4 of them by the bush (Game1.createItemDebris), and
    /// is bare for the rest of the day. The server applies the berry rules ("critter_forage").
    /// </summary>
    internal void CritterShookBush(FarmBush bush)
    {
        if (bush == null || !bush.HasBerries || !Ready || Location == null) return;
        var entry = BerrySeason();
        if (entry == null || !IsBerryLocation(Location.LocationName)) return;
        Vector2Int tile = NpcPathfinder.WorldToTile(bush.transform.position);
        string key = $"{entry.Key(Date)}/{Date.Day}/{Location.LocationName}/{tile.x}/{tile.y}";
        if (Completed(key) > 0) return;
        bush.Show(Date.SeasonIndex, false);
        GameAudio.Play("leafrustle");
        session.Act(new StartupApiClient.DailyEventAction
        {
            day = Clock.Day, time = Clock.TimeOfDay, rain = Clock.IsRainingToday,
            eventId = entry.id, action = "critter_forage", location = Location.LocationName, x = tile.x, y = tile.y
        }, error =>
        {
            // Refused (out of sight, today's limit): show the bush as the server has it.
            if (!string.IsNullOrEmpty(error)) nextBushRefresh = 0f;
        });
    }
}
