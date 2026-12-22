using System.Collections.Generic;
using NpcSchedules;
using UnityEngine;

/// <summary>The sprites of a villager: walking, the end-of-route animations and the clothes for work.</summary>
public sealed partial class NpcActor
{
    private const float WalkFrameSeconds = 0.175f, ChargeFrameSeconds = 0.125f, PixelsPerTile = 64f;
    private static readonly Dictionary<(Texture2D, int, int, int), Sprite> LargeFrames = new();

    private Sprite[] usualFrames, workFrames;
    private Texture2D workPortrait;
    private string workplace;
    private float walkTime;
    private int hammerBlows = -1, walkStep;
    private static AudioSource music;
    private bool fishing;
    private GameObject gameScreen;

    private void InitializeSprites()
    {
        usualFrames = NpcSprites.CharacterFrames(definition.animationFrames);
        // Game1.warpCharacter: Maru is a nurse at the hospital and Shane stacks shelves at JojaMart. The maps'
        // "UniqueSprite" and "UniquePortrait" dress Sam too, and change the portraits.
        workplace = definition.name switch { "Maru" => "Hospital", "Shane" or "Sam" => "JojaMart", _ => null };
        NpcWorkSheets.Entry work = workplace == null ? null : Resources.Load<NpcWorkSheets>("NpcWorkSheets")?.Find(definition.name);
        if (work != null)
        {
            workFrames = NpcSprites.CharacterFrames(work.sheet);
            workPortrait = work.portrait;
        }
        if (spriteRenderer == null || usualFrames.Length == 0) return;
        // The 16x32 frame sits 0.25 tile below the standing point.
        spriteRenderer.transform.localPosition = NpcSprites.FeetOffset;
        spriteRenderer.transform.localScale = Vector3.one;
        spriteRenderer.sprite = usualFrames[0];
    }

    private Sprite[] CurrentFrames => workFrames is { Length: > 0 } && walker.Map == workplace ? workFrames : usualFrames;

    private void Draw()
    {
        if (walker == null || spriteRenderer == null || !spriteRenderer.enabled || usualFrames.Length == 0) return;
        Vector3 offset = NpcSprites.FeetOffset;
        NpcSchedule.Animation animation = null;
        Sprite special = null;
        int frame;
        bool stopped = isTalking || pauseTimer > 0f;
        if (walker.Ending != null && (animation = NpcSchedule.AnimationOf(walker.Ending)) != null && animation.Outro.Length > 0)
            frame = animation.Outro[Mathf.Min(walker.EndingTicks / NpcWalker.FrameTicks, animation.Outro.Length - 1)];
        else if (walker.Behavior != null && (animation = NpcSchedule.AnimationOf(walker.Behavior)) != null && animation.Loop.Length > 0)
        {
            int step = walker.BehaviorTicks / NpcWalker.FrameTicks;
            if (step < animation.Intro.Length) frame = animation.Intro[step];
            else
            {
                step -= animation.Intro.Length;
                frame = animation.Loop[step % animation.Loop.Length];
                special = SpecialFrame(walker.Behavior, frame, step, ref offset);
            }
        }
        else
        {
            bool moving = walker.IsMoving && !stopped;
            walkTime = moving ? walkTime + Time.deltaTime : 0f;
            // Character sheets run down, right, up, left, four frames a row.
            int facing = facingOverride ?? walker.Facing;
            int row = facing == 0 ? 2 : facing == 2 ? 0 : facing;
            int step = Mathf.FloorToInt(walkTime / (walker.IsCharging ? ChargeFrameSeconds : WalkFrameSeconds)) % 4;
            frame = row * 4 + step;
            // AnimatedSprite.AnimateUp and the others: every other frame is a footstep, heard when no music plays.
            if (moving && step != walkStep && step % 2 != 0 && spriteRenderer.isVisible && !MusicPlays()) GameAudio.Play("Cowboy_Footstep");
            walkStep = step;
        }
        if (animation != null) offset += new Vector3(animation.Offset.x, -animation.Offset.y, 0f) / PixelsPerTile;
        // NPC.draw: shakeTimer moves the sprite a pixel of the screen about.
        if (shakeTimer > 0f) offset += new Vector3(Random.Range(-1, 2), Random.Range(-1, 2), 0f) / PixelsPerTile;
        Sprite[] frames = CurrentFrames;
        spriteRenderer.sprite = special != null ? special : frames[Mathf.Clamp(frame, 0, frames.Length - 1)];
        spriteRenderer.transform.localPosition = offset;
        if (special == null)
        {
            hammerBlows = -1;
            fishing = false;
        }
    }

    /// <summary>Game1.currentSong: GameAudio's music source, the child of that name.</summary>
    private static bool MusicPlays()
    {
        if (music == null) music = GameObject.Find("Game Audio/Music")?.GetComponent<AudioSource>();
        return music != null && music.isPlaying;
    }

    /// <summary>
    /// NPC.startRouteBehavior: Clint at the anvil is two tiles wide and Willy's line hangs a tile below him, so
    /// their frames are counted in cells of 32x32 and 16x64.
    /// </summary>
    private Sprite SpecialFrame(string behavior, int frame, int step, ref Vector3 offset)
    {
        Texture2D sheet = usualFrames[0].texture;
        if (behavior == "clint_hammer")
        {
            // The blow falls at the end of the 15th of the 16 frames.
            int blows = (step + 1) / 16;
            if (hammerBlows >= 0 && blows > hammerBlows) PlayAt("hammer", transform.position);
            hammerBlows = blows;
            offset += Vector3.right * 0.5f;
            return LargeFrame(sheet, frame, 32, 32);
        }
        if (behavior != "dick_fish") return null;
        if (!fishing) PlayAt("slosh", transform.position);
        fishing = true;
        offset += Vector3.down * 2f;
        return LargeFrame(sheet, frame, 16, 64);
    }

    private static Sprite LargeFrame(Texture2D sheet, int frame, int width, int height)
    {
        var key = (sheet, frame, width, height);
        if (LargeFrames.TryGetValue(key, out Sprite sprite) && sprite != null) return sprite;
        // AnimatedSprite.UpdateSourceRect.
        int x = frame * width % sheet.width, y = frame * width / sheet.width * height;
        if (y + height > sheet.height) return null;
        sprite = Sprite.Create(sheet, new Rect(x, sheet.height - y - height, width, height), new Vector2(0.5f, 0f), 16f);
        return LargeFrames[key] = sprite;
    }

    /// <summary>"abigail_videogames": the picture on her screen (Cursors 167,1714, three frames of 100 ms) and emote 52.</summary>
    private void ShowGameScreen(bool visible)
    {
        bool playing = visible && walker.Behavior == "abigail_videogames";
        if (!playing)
        {
            if (gameScreen != null) Destroy(gameScreen);
            gameScreen = null;
            return;
        }
        if (gameScreen == null)
        {
            gameScreen = new GameObject("Abigail's game");
            var picture = gameScreen.AddComponent<SpriteRenderer>();
            // Pixel (156, 240) is the top left corner; 19x14 px drawn four times as large.
            gameScreen.transform.position = new Vector3((156f + 38f) / PixelsPerTile, 1f - (240f + 28f) / PixelsPerTile, 0f);
            // Just in front of the screen on row 4.
            picture.sortingOrder = WorldSortOrder.GetOrder(0.5f - 4f - 5f / 16f);
            if (walker.BehaviorTicks < 60) NpcEmote.Play(transform, 52);
        }
        gameScreen.GetComponent<SpriteRenderer>().sprite =
            StartupCharacterScreen.CropCursors(167 + Mathf.FloorToInt(Time.time / 0.1f) % 3 * 19, 1714, 19, 14);
    }

    private void LateUpdate()
    {
        if (spriteRenderer != null && spriteRenderer.enabled)
            spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
    }

    private void OnDestroy()
    {
        if (gameScreen != null) Destroy(gameScreen);
    }
}
