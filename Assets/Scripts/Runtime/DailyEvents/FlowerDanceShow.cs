using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Flower Dance's main event (Data/Festivals/spring24 "mainEvent", Event.setUpFestivalMainEvent):
/// six couples line up, women at (9, 24) facing down and men at (9, 27) facing up, two tiles apart,
/// and dance to "FlowerDance": women 43-41-43-42 and men 44-45 every 600 ms, then 46-47 while
/// the men step forward 2 px every 300 ms thirty times, then the first steps again until the music ends.
/// The farmer takes their partner's opposite place and dances too (setUpFestivalMainEvent's farmer
/// frames: a Guy shows 12 facing up and loops 12-13-12-14 every 600 ms, every 150 ms while stepping
/// forward with the men; a Girl shows 0 facing down and loops 4-0 every 596 ms, then 0-3 every 600 ms).
/// Without a partner the farmer watches from (14, 30).
/// </summary>
internal sealed class FlowerDanceShow : MonoBehaviour
{
    internal static bool IsOpen => active != null;
    private static FlowerDanceShow active;
    private void OnEnable() => active = this;
    private void OnDisable() { if (active == this) active = null; }

    // Default couples (Utility.getLoveInterest), in the order the script fills Girl1-6 / Guy1-6.
    internal static readonly (string Woman, string Man)[] Couples =
    {
        ("Emily", "Shane"), ("Haley", "Alex"), ("Maru", "Harvey"), ("Leah", "Elliott"), ("Penny", "Sam"), ("Abigail", "Sebastian")
    };
    internal static readonly string[] Women = { "Abigail", "Penny", "Leah", "Maru", "Haley", "Emily" };
    internal const string FarmerSlot = "@farmer";

    private sealed class Dancer
    {
        public Transform Actor;
        public Sprite[] Frames;
        public bool Woman;
        public Vector3 Home;
    }

    private readonly List<Dancer> dancers = new();
    private float startedAt;
    private Action finished;
    private bool musicStarted;
    // The farmer's place in the line: null when watching.
    private CharacterMotor dancingFarmer;
    private bool farmerIsGuy;
    private Vector3 farmerHome;
    private int farmerPhase = -1;

    // Timeline in seconds after the fade (pause 2000, music, pause 600, ...).
    private const float MusicAt = 2f, FirstSteps = 2.6f, SecondSteps = FirstSteps + 9.6f,
        StepForwardEnd = SecondSteps + 9f, LastSteps = StepForwardEnd, StopAt = LastSteps + 7.6f, EndAt = StopAt + 3f;

    /// <summary>
    /// Lines the couples up on <paramref name="map"/>. <paramref name="partner"/> is the farmer's dance
    /// partner (null to watch); the farmer takes the place opposite them.
    /// </summary>
    internal static FlowerDanceShow Begin(GameLocation map, CharacterMotor farmer, string partner, Action onFinished)
    {
        var show = new GameObject("Flower Dance").AddComponent<FlowerDanceShow>();
        show.transform.SetParent(map.transform, false);
        show.finished = onFinished;
        show.startedAt = Time.time;
        var cast = map.GetComponent<FestivalCast>();
        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");

        // Event.setUpFestivalMainEvent: the farmer's couple first, then the default couples whose
        // two dancers are both still free.
        var lines = new List<(string Woman, string Man)>();
        bool partnerIsWoman = partner != null && Array.IndexOf(Women, partner) >= 0;
        if (partner != null) lines.Add(partnerIsWoman ? (partner, FarmerSlot) : (FarmerSlot, partner));
        foreach (var couple in Couples)
        {
            if (lines.Count >= 6) break;
            if (couple.Woman == partner || couple.Man == partner) continue;
            lines.Add(couple);
        }

        for (int i = 0; i < lines.Count; i++)
        {
            show.Place(map, cast, catalog, farmer, lines[i].Woman, new Vector2Int(9 + i * 2, 24), true);
            show.Place(map, cast, catalog, farmer, lines[i].Man, new Vector2Int(9 + i * 2, 27), false);
        }
        if (partner == null) PlaceFarmer(map, farmer, new Vector2Int(14, 30), Vector2.up);
        else if (farmer != null)
        {
            show.dancingFarmer = farmer;
            show.farmerIsGuy = partnerIsWoman;
            show.farmerHome = farmer.transform.position;
            show.Rider().HoldFrame(partnerIsWoman ? 12 : 0);
        }
        return show;
    }

    private void Place(GameLocation map, FestivalCast cast, NpcCatalog catalog, CharacterMotor farmer, string name,
        Vector2Int tile, bool woman)
    {
        if (name == FarmerSlot)
        {
            PlaceFarmer(map, farmer, tile, woman ? Vector2.down : Vector2.up);
            return;
        }
        Transform actor = cast != null ? cast.Find(name) : null;
        if (actor == null) return;
        FestivalWanderer.Stop(actor);
        Vector3 at = map.TileCenter(tile.x, tile.y) + NpcSprites.FeetOffset;
        actor.position = at;
        var dancer = new Dancer
        {
            Actor = actor, Woman = woman, Home = at,
            Frames = NpcSprites.CharacterFrames(catalog?.characters.Find(npc => npc.name == name)?.animationFrames)
        };
        dancers.Add(dancer);
        Show(dancer, woman ? 40 : 44);
    }

    private static void PlaceFarmer(GameLocation map, CharacterMotor farmer, Vector2Int tile, Vector2 facing)
    {
        if (farmer == null) return;
        Vector3 standing = map.TileCenter(tile.x, tile.y);
        Vector3 pivot = standing - (farmer.StandingPosition - farmer.transform.position);
        farmer.transform.position = pivot;
        if (farmer.body != null) { farmer.body.position = pivot; farmer.body.linearVelocity = Vector2.zero; }
        Physics2D.SyncTransforms();
        farmer.FaceTowards(facing);
    }

    private void Update()
    {
        float t = Time.time - startedAt;
        if (!musicStarted && t >= MusicAt) { musicStarted = true; GameAudio.PlayMusic("FlowerDance"); }
        foreach (var dancer in dancers)
        {
            if (dancer.Actor == null) continue;
            int frame;
            if (t < FirstSteps || t >= StopAt) frame = dancer.Woman ? 40 : 44;
            else if (t < SecondSteps || t >= LastSteps)
            {
                int beat = Mathf.FloorToInt((t - FirstSteps) / 0.6f);
                frame = dancer.Woman ? new[] { 43, 41, 43, 42 }[beat % 4] : (beat % 2 == 0 ? 44 : 45);
            }
            else
            {
                float interval = dancer.Woman ? 0.6f : 0.3f;
                frame = 46 + Mathf.FloorToInt((t - SecondSteps) / interval) % 2;
            }
            Show(dancer, frame);
            if (!dancer.Woman)
            {
                // positionOffset Guys 0 -2, thirty times every 300 ms (2 of 64 pixels per tile).
                int steps = Mathf.Clamp(Mathf.FloorToInt((t - SecondSteps) / 0.3f), 0, 30);
                dancer.Actor.position = dancer.Home + Vector3.up * (steps * 2f / 64f);
            }
        }
        UpdateFarmer(t);
        if (t < EndAt) return;
        if (dancingFarmer != null) Rider().StopFrames();
        var done = finished;
        finished = null;
        GameAudio.RefreshLocationMusic();
        Destroy(gameObject);
        done?.Invoke();
    }

    private HorseRider Rider()
    {
        if (dancingFarmer == null) return null;
        var rider = dancingFarmer.GetComponent<HorseRider>();
        return rider != null ? rider : dancingFarmer.gameObject.AddComponent<HorseRider>();
    }

    /// <summary>The farmer's own dance: the frames above, and a Guy's steps forward with the men.</summary>
    private void UpdateFarmer(float t)
    {
        if (dancingFarmer == null) return;
        int phase = t < FirstSteps ? 0 : t < SecondSteps ? 1 : t < StepForwardEnd ? 2 : t < StopAt ? 3 : 4;
        if (phase != farmerPhase)
        {
            farmerPhase = phase;
            var rider = Rider();
            if (rider != null)
            {
                if (phase is 0 or 4) rider.HoldFrame(farmerIsGuy ? 12 : 0);
                else if (farmerIsGuy) rider.LoopFrames(new[] { 12, 13, 12, 14 }, phase == 2 ? 0.15f : 0.6f);
                else if (phase == 2) rider.LoopFrames(new[] { 0, 3 }, 0.6f);
                else rider.LoopFrames(new[] { 4, 0 }, 0.596f);
            }
        }
        if (!farmerIsGuy) return;
        int steps = Mathf.Clamp(Mathf.FloorToInt((t - SecondSteps) / 0.3f), 0, 30);
        Vector3 at = farmerHome + Vector3.up * (steps * 2f / 64f);
        dancingFarmer.transform.position = at;
        if (dancingFarmer.body != null) dancingFarmer.body.position = at;
    }

    private void OnDestroy()
    {
        if (dancingFarmer != null && dancingFarmer.TryGetComponent(out HorseRider rider)) rider.StopFrames();
    }

    private static void Show(Dancer dancer, int frame)
    {
        var renderer = dancer.Actor.GetComponent<SpriteRenderer>();
        if (renderer == null || dancer.Frames == null || frame >= dancer.Frames.Length) return;
        renderer.sprite = dancer.Frames[frame];
        renderer.sortingOrder = WorldSortOrder.GetOrder(dancer.Actor.position.y);
    }
}
