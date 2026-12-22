using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FarmCutscenes;
using UnityEngine;

/// <summary>
/// Commands of Event.cs a scene of ours may use beside the first ones: showFrame, animate with a loop, stopAnimation,
/// startJittering, stopJittering, shake, viewport, flash and glow, and the specificTemporarySprites of the Trash Bear.
/// </summary>
internal sealed partial class UnityCutsceneStage
{
    private static readonly Color Lime = new(0f, 1f, 0f);
    private Transform view;

    private static void RegisterMoreCommands(EventCommandFactory factory)
    {
        void Stage(string type, Func<EventNode, UnityCutsceneStage, EventExecutionContext, CancellationToken, Task> run) =>
            factory.Register(type, node => new StageCommand((stage, context, ct) => run(node, stage, context, ct)));
        void Actor(string type, Action<EventNode, StageActor> run) =>
            factory.Register(type, node => new StageCommand((_, context, _) =>
            {
                run(node, (StageActor)context.Actor(node.actor));
                return Task.CompletedTask;
            }));

        // "showFrame" and "animate actor flip loop interval frames": seconds is one frame's time, text "flip" mirrors it.
        Actor("showFrame", (node, actor) => actor.LoopFrames(new[] { int.Parse(node.value) }, 100f, node.text == "flip"));
        Actor("frames", (node, actor) => actor.LoopFrames(node.value.Split(' ').Select(int.Parse).ToArray(), node.seconds, node.text == "flip"));
        Actor("stopFrames", (_, actor) => actor.StopFrames());
        Actor("jitter", (node, actor) => actor.Jitter(node.value != "off"));
        Actor("shake", (node, actor) => actor.Shake(node.seconds));
        // "viewport x y" (no time) or "viewport move dx dy ms", with the way in tiles.
        Stage("viewport", (node, stage, _, ct) => stage.MoveViewAsync(node, ct));
        Stage("flash", (_, stage, _, _) => { stage.farmer.StartCoroutine(WizardMagic.Flash(0.75f)); return Task.CompletedTask; });
        Stage("trashBear", (node, stage, context, ct) => stage.TrashBearAsync(node.value, context, ct));
        Stage("cowPictures", (_, stage, _, ct) => stage.TakeCowPicturesAsync(ct));
    }

    private async Task MoveViewAsync(EventNode node, CancellationToken ct)
    {
        bool moves = node.value == "move";
        if (view == null)
        {
            view = new GameObject("View").transform;
            view.SetParent(root.transform, false);
            view.position = farmer.StandingPosition;
        }
        Vector3 from = view.position;
        Vector3 to = moves ? from + new Vector3(node.x, -node.y, 0f) : map.TileCenter(Mathf.RoundToInt(node.x), Mathf.RoundToInt(node.y));
        if (!focusedCamera)
        {
            focusedCamera = true;
            locations.SetCutsceneCameraTarget(view);
        }
        for (float t = 0f; t < node.seconds; t += Time.unscaledDeltaTime)
        {
            view.position = Vector3.Lerp(from, to, t / node.seconds);
            await Awaitable.NextFrameAsync(ct);
        }
        view.position = to;
        if (node.seconds <= 0f) locations.SnapCutsceneCamera();
    }

    // ── The Trash Bear's magic (event 777111 of TrashBear.doCutscene) ────────────────────────

    private async Task TrashBearAsync(string part, EventExecutionContext context, CancellationToken ct)
    {
        Texture2D sheet = FarmRanchAssets.Instance?.cursors2;
        switch (part)
        {
            case "prelude":
                WorldSprite.StarsAndSpirals(map, 95, 106, 23, 4, 10000, 275, Lime);
                break;
            case "magic":
                WorldSprite.StarsAndSpirals(map, 95, 103, 24, 12, 2000, 10, Lime);
                ValleyPlaces.ShowCleanUp("Forest");
                await FlashAndGlowAsync(ct);
                break;
            case "umbrella":
                _ = FlyAwayAsync(sheet, ct);
                ((StageActor)context.Actor("TrashBear")).Hide();
                break;
            case "town":
                await OverTheTownAsync(sheet, ct);
                break;
        }
    }

    /// <summary>Game1.flashAlpha = 0.75 and screenGlowOnce(Lime, hold: false, 0.25, 1).</summary>
    private async Task FlashAndGlowAsync(CancellationToken ct)
    {
        for (float t = 0f; t < 1.6f; t += Time.unscaledDeltaTime)
        {
            float flash = 0.75f - t * 3f;
            locations.SetCutsceneFade(flash > 0f ? flash : Mathf.Max(0f, 0.75f * (1f - t / 1.6f)), flash > 0f ? Color.white : Lime);
            await Awaitable.NextFrameAsync(ct);
        }
        locations.SetCutsceneFade(0f);
    }

    /// <summary>"trashBearUmbrella1": he jumps up with his leaf, falls to pixel 6144, and is carried away by the wind.</summary>
    private async Task FlyAwayAsync(Texture2D sheet, CancellationToken ct)
    {
        var bear = Fly(map, sheet, new RectInt(0, 80, 46, 56), new Vector2(102f, 94.5f) * 64f);
        if (bear == null) return;
        bear.Motion = new Vector2(0f, -9f);
        bear.Acceleration = new Vector2(0f, 0.4f);
        try
        {
            while (bear != null && (bear.Motion.y <= 0f || bear.Position.y < 6144f)) await Awaitable.NextFrameAsync(ct);
            if (bear == null) return;
            Vector2 at = bear.Position;
            float speed = Mathf.Floor(bear.Motion.y) * 0.75f;
            UnityEngine.Object.Destroy(bear.gameObject);
            bear = Fly(map, sheet, new RectInt(46, 80, 46, 56), at);
            bear.Motion = new Vector2(0f, speed);
            bear.Acceleration = new Vector2(0.04f, -0.19f);
            PlaySound("batFlap");
            PlaySound("tinyWhip");
            while (bear != null && bear.Position.y > at.y - 1600f)
            {
                bear.Acceleration.y += 0.0015f * 60f * Time.unscaledDeltaTime;
                await Awaitable.NextFrameAsync(ct);
            }
        }
        catch (OperationCanceledException) { }
        finally { if (bear != null) UnityEngine.Object.Destroy(bear.gameObject); }
    }

    private static WorldSprite Fly(GameLocation over, Texture2D sheet, RectInt source, Vector2 at)
    {
        var sprite = WorldSprite.Add(over, sheet, source, at);
        if (sprite == null) return null;
        (sprite.FrameMs, sprite.SortingOrder) = (999999f, WorldSortOrder.LayerAlwaysFront + 20);
        return sprite;
    }

    /// <summary>"changeLocation Town" and "trashBearTown": he flies over the trailer's yard; the trash is gone and a dog has a house.</summary>
    private async Task OverTheTownAsync(Texture2D sheet, CancellationToken ct)
    {
        await FadeAsync(true, 0.35f, ct);
        Action restore = locations.ShowCutaway("Town", hideFarmer: true);
        if (restore == null) return;
        Transform look = null;
        WorldSprite bear = null, ball = null, dog = null;
        try
        {
            GameLocation town = locations.CurrentLocation;
            ValleyPlaces.HideCleanUp(town);
            look = new GameObject("View").transform;
            look.SetParent(root.transform.parent.parent, false);
            look.position = town.TileCenter(54, 68);
            locations.SetCutsceneCameraTarget(look);
            locations.SnapCutsceneCamera();
            fade = 0f;
            locations.SetCutsceneFade(0f);
            bear = Fly(town, sheet, new RectInt(46, 80, 46, 56), new Vector2(43f, 64f) * 64f);
            if (bear == null) return;
            bear.Motion = new Vector2(4f, 0f);
            (bear.PeriodicRange, bear.PeriodicMs) = (new Vector2(0f, 32f), new Vector2(0f, 2000f));
            Task glow = null;
            for (float t = 0f; t < 10f; t += Time.unscaledDeltaTime)
            {
                if (glow == null && bear.Position.x >= 3392f)
                {
                    ValleyPlaces.ShowCleanUp("Town");
                    glow = FlashAndGlowAsync(ct);
                    PlaySound("yoba");
                    ball = Fly(town, StardewUiAtlas.Cursors, new RectInt(497, 1918, 11, 11), new Vector2(3456f, 4160f));
                    ball.Motion = new Vector2(-0.5f, -10f);
                    ball.Acceleration = new Vector2(0f, 0.25f);
                    WorldSprite.StarsAndSpirals(town, 54, 69, 6, 5, 1000, 10, Lime);
                    dog = Fly(town, StardewUiAtlas.Cursors, new RectInt(324, 1936, 12, 20), new Vector2(53f * 64f + 12f, 67f * 64f + 12f));
                    (dog.FrameMs, dog.Frames, dog.Loops, dog.DelayMs) = (80f, 4, 99999, 3000f);
                    dog.Started = () => PlaySound("dogWhining");
                }
                // TemporaryAnimatedSprite.bounce at yStopCoordinate 4372: up again at half the speed, until it is below 2.
                if (ball != null && ball.Motion.y > 0f && ball.Position.y >= 4372f)
                {
                    ball.Position.y = 4372f;
                    float speed = Mathf.Floor(ball.Motion.y);
                    ball.Motion = speed > 1f ? new Vector2(ball.Motion.x / 2f, -speed / 2f) : Vector2.zero;
                    ball.Acceleration = speed > 1f ? new Vector2(0f, 0.7f) : Vector2.zero;
                    if (speed > 1f) PlaySound("thudStep");
                }
                await Awaitable.NextFrameAsync(ct);
            }
            await FadeAsync(true, 0.35f, ct);
        }
        finally
        {
            foreach (var sprite in new[] { bear, ball, dog }) if (sprite != null) UnityEngine.Object.Destroy(sprite.gameObject);
            if (look != null) UnityEngine.Object.Destroy(look.gameObject);
            restore();
        }
    }

    private Task TakeCowPicturesAsync(CancellationToken ct) => HaleyCowPictures.PlayAsync(locations, ct);
}
