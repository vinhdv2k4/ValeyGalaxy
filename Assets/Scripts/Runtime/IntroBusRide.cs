using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Minigames/Intro.cs from state 2 on: the view comes down from the sky to the road, the bus drives past hedges, trees,
/// fences and other cars, then leaves ahead while the road slows down before the sign of the valley, where a bird lands.
/// One unit is an original pixel; the screen is 640x360 of them (1920x1080 at three pixels each).
/// </summary>
internal sealed class IntroBusRide
{
    private const int Width = 640, Height = 360, Tile = 16;
    private const float TickMilliseconds = 1000f / 60f;
    private const int Sign = 5;
    private static readonly Color Sky = new Color32(64, 136, 248, 255), Road = new Color32(130, 130, 130, 255);

    private readonly RectTransform view;
    private readonly float unit;
    private readonly IntroSheet ground, sky, hills, road, trees, sign, fences, traffic;
    private readonly List<int> roadTiles = new(), skies = new(), objects = new(), fence = new();

    private float speed = 0.1f, pan = Height * 3f;
    private float valleyPosition, skyPosition, roadPosition, drivingTimer;
    private Vector2 bus = new(Tile * 8, 240f);
    private Vector2? car, bird;
    private Color carColor;
    private bool driving, leaving, addedSign;
    private int fenceStatus = -1, birdFrame;
    private float birdTimer, birdXTimer, noise = 1f, pending;

    internal float Darkness { get; private set; }
    internal bool Finished => Darkness >= 1f;

    internal IntroBusRide(RectTransform parent, Texture2D intro, Texture2D cursors, Texture2D outdoors, float unit)
    {
        this.unit = unit;
        view = (RectTransform)new GameObject("Road", typeof(RectTransform)).transform;
        view.SetParent(parent, false);
        view.anchorMin = view.anchorMax = view.pivot = Vector2.up;
        view.sizeDelta = Vector2.zero;
        ground = IntroSheet.Create(view, null, unit);
        sky = IntroSheet.Create(view, intro, unit);
        hills = IntroSheet.Create(view, cursors, unit);
        road = IntroSheet.Create(view, intro, unit);
        trees = outdoors == null ? null : IntroSheet.Create(view, outdoors, unit);
        sign = IntroSheet.Create(view, intro, unit);
        fences = outdoors == null ? null : IntroSheet.Create(view, outdoors, unit);
        traffic = IntroSheet.Create(view, intro, unit);

        for (int i = 0; i < Width / Tile + 6; i++)
        {
            roadTiles.Add(RandomRoad());
            objects.Add(-1);
            fence.Add(-1);
        }
        for (int i = 0; i < Width / 112 + 2; i++) skies.Add(Random.value < 0.5f ? 1 : Random.Range(0, 2));
        for (int i = 0; i < 3; i++) objects.Add(-1);

        ground.Begin();
        ground.Draw(new Rect(0f, -Height * 2f, Width, Height * 3f), default, Sky);
        ground.Draw(new Rect(0f, Height / 2f - 32f, Width, Height * 4f), default, Road);
        ground.End();
        Draw();
    }

    internal void Update(float seconds)
    {
        pending = Mathf.Min(pending + seconds * 1000f, 250f);
        if (pending < TickMilliseconds) return;
        for (; pending >= TickMilliseconds && !Finished; pending -= TickMilliseconds) Tick();
        Draw();
    }

    private static int RandomRoad() => Random.value < 0.7f ? 0 : Random.Range(0, 3);

    private void Tick()
    {
        if (!driving)
        {
            pan = Mathf.Max(0f, pan - Mathf.Max(0.5f, pan / 100f));
            driving = pan <= 0f;
            ScrollRoad();
            return;
        }
        ScrollRoad();
        drivingTimer += TickMilliseconds;
        if (!leaving)
        {
            if (drivingTimer <= 5700f) return;
            drivingTimer = 0f;
            leaving = true;
            return;
        }
        if (drivingTimer <= 2000f) return;
        bus.x += TickMilliseconds / 8f;
        noise = Mathf.Max(0f, noise - 0.01f);
        GameAudio.FadeAmbience(noise);
        speed = Mathf.Max(0f, speed - TickMilliseconds / 70000f);
        if (!addedSign)
        {
            addedSign = true;
            objects[objects.Count - 1] = Sign;
            GameAudio.Play("busDriveOff");
        }
        if (speed <= 0f && bird == null)
        {
            bird = new Vector2(Mathf.Max(0, objects.IndexOf(Sign)) * Tile - roadPosition - 16f, -16f);
            GameAudio.Play("SpringBirds");
        }
        if (bird is { } at) MoveBird(at);
        if (drivingTimer > 14000f) Darkness = Mathf.Min(1f, Darkness + TickMilliseconds * 0.1f / 128f);
    }

    private void MoveBird(Vector2 at)
    {
        birdTimer += TickMilliseconds;
        if (at.y < 116f)
        {
            float fall = Mathf.Max(0.5f, (116f - at.y) / 116f * 2f);
            at.y += fall;
            at.x += Mathf.Sin(birdXTimer / (16f * Mathf.PI)) * fall / 2f;
            birdXTimer += TickMilliseconds;
            if (birdTimer >= 100f)
            {
                birdFrame = (birdFrame + 1) % 4;
                birdTimer = 0f;
            }
        }
        else
        {
            birdFrame = birdTimer > 1500f ? 5 : 4;
            if (birdTimer > 2400f || birdTimer > 1800f && Random.value < 0.006f)
            {
                birdTimer = 0f;
                if (Random.value < 0.5f)
                {
                    GameAudio.Play("SpringBirds");
                    at.y -= 4f;
                }
            }
        }
        bird = at;
    }

    /// <summary>Intro.updateRoad.</summary>
    private void ScrollRoad()
    {
        roadPosition += TickMilliseconds * speed;
        if (roadPosition >= Tile * 3)
        {
            roadPosition -= Tile * 3;
            for (int i = 0; i < 3; i++) roadTiles.Add(RandomRoad());
            roadTiles.RemoveRange(0, 3);
            BuildFence();
            fence.RemoveRange(0, 3);
            PlantRoadside();
            objects.RemoveRange(0, 3);
        }
        skyPosition += TickMilliseconds * (speed / 12f);
        if (skyPosition >= 112f)
        {
            skyPosition -= 112f;
            skies.Add(Random.Range(0, 2));
            skies.RemoveAt(0);
        }
        valleyPosition += TickMilliseconds * (speed / 6f);
        if (car is { } at)
        {
            at.x -= 0.1f * TickMilliseconds * (carColor.g * 255f / 60f);
            car = at.x < -200f ? null : at;
        }
        else if (Random.value < 0.002f && !addedSign)
        {
            car = new Vector2(Width, 200f);
            carColor = new Color32((byte)Random.Range(100, 255), (byte)Random.Range(100, 255), (byte)Random.Range(100, 255), 255);
        }
    }

    private void BuildFence()
    {
        if (fenceStatus == -1 && Random.value >= 0.1f)
        {
            for (int i = 0; i < 3; i++) fence.Add(-1);
            return;
        }
        for (int i = 0; i < 3; i++)
        {
            switch (fenceStatus)
            {
                case -1:
                    fenceStatus = 0;
                    fence.Add(0);
                    break;
                case 0:
                    fenceStatus = 1;
                    fence.Add(Random.Range(0, 3));
                    break;
                case 1 when Random.value < 0.1f:
                    fenceStatus = 2;
                    fence.Add(2);
                    break;
                case 1:
                    fence.Add(Random.value < 0.1f ? 3 : Random.Range(0, 3));
                    break;
                default:
                    fenceStatus = -1;
                    for (; i < 3; i++) fence.Add(-1);
                    break;
            }
        }
    }

    private void PlantRoadside()
    {
        if (addedSign || Random.value >= 0.25f)
        {
            for (int i = 0; i < 3; i++) objects.Add(-1);
            return;
        }
        for (int i = 0; i < 3; i++)
        {
            if (i == 0 && Random.value < 0.3f)
            {
                // The tree and three empty places: the row grows by one, as in the original, and the sign stops further on.
                objects.Add(Random.Range(0, 2));
                for (int j = 0; j < 3; j++) objects.Add(-1);
                return;
            }
            objects.Add(Random.value < 0.5f ? Random.Range(2, 5) : -1);
        }
    }

    private void Draw()
    {
        view.anchoredPosition = new Vector2(0f, -pan / 3f * unit);
        sky.Begin();
        for (int i = 0; i < skies.Count; i++)
        {
            if (skies[i] == 0) sky.Draw(i * 112 - skyPosition, -16f, new RectInt(128, 0, 112, 96), 1f);
            else sky.Draw(new Rect(i * 112 - (int)skyPosition - 1, -16f, 114f, 96f), new RectInt(128, 0, 1, 96), Color.white);
        }
        sky.End();

        hills.Begin();
        for (int i = 0; i < 3; i++)
        {
            hills.Draw(i * 639 - valleyPosition / 2f - 10f, 70f, new RectInt(0, 886, 639, 148), 1f);
            hills.Draw(i * 639 - valleyPosition, 80f, new RectInt(0, 737, 639, 120), 1f);
        }
        hills.End();

        road.Begin();
        for (int i = 0; i < roadTiles.Count; i++)
        {
            float x = i * Tile - roadPosition;
            if (i % 3 == 0)
            {
                road.Draw(x, 160f, new RectInt(0, 176, 48, 48), 1f);
                road.Draw(x + Tile, 272f, new RectInt(0, 64, 16, 16), 1f);
            }
            road.Draw(x, 208f, new RectInt(roadTiles[i] * 16, 240, 16, 16), 1f);
        }
        road.End();

        trees?.Begin();
        sign.Begin();
        for (int i = 0; i < objects.Count; i++)
        {
            float x = i * Tile - roadPosition - 32f;
            switch (objects[i])
            {
                case 0: trees?.Draw(x, 96f, new RectInt(48, 0, 48, 96), 1f); break;
                case 1:
                    trees?.Draw(x, 96f, new RectInt(0, 0, 48, 64), 1f);
                    trees?.Draw(x + 16f, 160f, new RectInt(16, 64, 16, 32), 1f);
                    break;
                case 2: trees?.Draw(x, 176f, new RectInt(112, 144, 16, 16), 1f); break;
                case 3: trees?.Draw(x, 176f, new RectInt(112, 160, 16, 16), 1f); break;
                case Sign: sign.Draw(x, 128f, new RectInt(48, 176, 64, 64), 1f); break;
            }
        }
        trees?.End();
        sign.End();

        fences?.Begin();
        for (int i = 0; i < fence.Count; i++)
            if (fence[i] >= 0)
                fences?.Draw(i * Tile - roadPosition, 176f,
                    fence[i] == 3 ? new RectInt(144, 256, 16, 32) : new RectInt(128 + fence[i] * 16, 224, 16, 32), 1f);
        fences?.End();

        traffic.Begin();
        if (car is { } at)
        {
            traffic.Draw(at.x, at.y, new RectInt(160, 112, 80, 64), 1f);
            traffic.Draw(new Rect(at.x, at.y, 80f, 64f), new RectInt(160, 176, 80, 64), carColor);
        }
        traffic.Draw(bus.x, bus.y, new RectInt(0, 0, 128, 64), 1.5f);
        DrawWheel(23.5f, roadPosition);
        DrawWheel(87.5f, roadPosition + 4f);
        if (bird is { } wings) traffic.Draw(wings.x, wings.y, new RectInt(16 + birdFrame * 16, 64, 16, 16), 1f);
        traffic.End();
    }

    private void DrawWheel(float x, float turned) =>
        traffic.Draw(new Rect(bus.x + (x - 2.5f) * 1.5f, bus.y + (56.5f - 2.5f) * 1.5f, 7.5f, 7.5f), new RectInt(21, 54, 5, 5),
            Color.white, turned / 3f / 16f * Mathf.PI * 2f);
}
