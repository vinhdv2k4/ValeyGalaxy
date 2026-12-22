using System;
using UnityEngine;

/// <summary>Farmer.EmoteType: an emote of the farmer's, a bubble with or without an animation.</summary>
internal sealed class FarmerEmote
{
    /// <summary>What happens as a frame begins; the jitter ends with the frame when <see cref="JitterEnds"/>.</summary>
    internal readonly struct Cue
    {
        internal readonly int Frame;
        internal readonly string Sound;
        internal readonly float Jump;
        internal readonly bool Jitters, JitterEnds;

        internal Cue(int frame, string sound, bool jitters = false, bool jitterEnds = false, float jump = 0f)
        {
            Frame = frame;
            Sound = sound;
            Jitters = jitters;
            JitterEnds = jitterEnds;
            Jump = jump;
        }
    }

    internal readonly string Id, Name;
    /// <summary>The row of TileSheets/emotes, or -1 without a bubble.</summary>
    internal readonly int Icon;
    internal readonly FarmerFrame[] Frames;
    internal readonly Cue[] Cues;
    internal readonly Vector2 Facing;

    private FarmerEmote(string id, string name, int icon, FarmerFrame[] frames = null, bool right = false, params Cue[] cues)
    {
        Id = id;
        Name = name;
        Icon = icon;
        Frames = frames;
        Cues = cues;
        Facing = right ? Vector2.right : Vector2.down;
    }

    /// <summary>
    /// Farmer.EMOTES, in the order of LooseSprites/EmoteMenu. "blush", "taunt", "music" and "jar" are hidden in the
    /// original until "/emote name" is typed in the chat; there is no chat here, so all are shown.
    /// </summary>
    internal static readonly FarmerEmote[] All =
    {
        new("happy", "Vui", 32), new("sad", "Buồn", 28), new("heart", "Trái tim", 20), new("exclamation", "Chấm than", 16),
        new("note", "Nốt nhạc", 56), new("sleep", "Ngủ", 24), new("game", "Trò chơi", 52), new("question", "Thắc mắc", 8),
        new("x", "Dấu X", 36), new("pause", "Ngập ngừng", 40), new("blush", "Đỏ mặt", 60), new("angry", "Giận", 12),
        new("yes", "Đồng ý", 56, Frame((0, 250), (16, 150), (0, 250), (16, 150), (0, 250), (16, 150), (0, 250)), false,
            new Cue(0, "jingle1")),
        new("no", "Từ chối", 36, new FarmerFrame[] { new(25, 250), new(27, 250, secondaryArm: true), new(25, 250),
            new(27, 250, secondaryArm: true), new(25, 250) }, false, new Cue(0, "cancel")),
        new("sick", "Buồn nôn", 12, FarmerFrames.Of(FarmerAnimationAction.Sick, 2), false, new Cue(0, "croak")),
        new("laugh", "Cười", 56, Frame((102, 150), (103, 150), (102, 150), (103, 150), (102, 150), (103, 150), (102, 150), (103, 150)),
            false, new Cue(0, "dustMeep"), new Cue(2, "dustMeep"), new Cue(4, "dustMeep"), new Cue(6, "dustMeep")),
        new("surprised", "Ngạc nhiên", 16, Frame((94, 1500)), false, new Cue(0, "batScreech", jitters: true, jump: 4f)),
        new("hi", "Chào", 56, Frame((3, 250), (85, 250), (3, 250), (85, 250)), false, new Cue(0, "give_gift")),
        new("taunt", "Trêu chọc", 12, Frame((3, 250), (102, 50), (10, 250), (3, 250), (102, 50), (10, 250), (3, 250), (102, 50),
            (10, 250), (3, 500)), false, new Cue(2, "hitEnemy", true, true), new Cue(5, "hitEnemy", true, true),
            new Cue(8, "hitEnemy", true, true)),
        new("uh", "Ờ...", 40, Frame((10, 1500)), false, new Cue(0, "clam_tone")),
        new("music", "Âm nhạc", 56, Frame((98, 150), (99, 150), (100, 150), (98, 150), (99, 150), (100, 150), (98, 150), (99, 150),
            (100, 150)), false, new Cue(0, FarmerEmotes.Harp)),
        new("jar", "Cái lọ", -1, Frame((111, 150), (111, 300), (111, 500), (111, 300), (111, 500), (112, 1000)), true,
            new Cue(1, "fishingRodBend", true, true), new Cue(3, "fishingRodBend", true, true), new Cue(5, "coin", jump: 4f))
    };

    internal static FarmerEmote Of(string id) => Array.Find(All, emote => emote.Id == id);
    internal static int IndexOf(string id) => Array.FindIndex(All, emote => emote.Id == id);

    private static FarmerFrame[] Frame(params (int Index, int Milliseconds)[] steps) =>
        Array.ConvertAll(steps, step => new FarmerFrame(step.Index, step.Milliseconds));
}

/// <summary>
/// Farmer.performPlayerEmote: plays an emote on the local farmer or on another's puppet, and ends it when they walk off or do
/// something else.
/// </summary>
internal sealed class FarmerEmotes : MonoBehaviour
{
    internal const string Harp = "harp";
    private const float GraceSeconds = 0.2f;

    // playHarpEmoteSound: the miniharp's notes, in cents.
    private static readonly int[][] Tunes =
    {
        new[] { 1200, 1600, 1900, 2400 }, new[] { 1200, 1700, 2100, 2400 }, new[] { 1100, 1400, 1900, 2300 },
        new[] { 1600, 1900, 2400 }, new[] { 700, 1200, 1900 }
    };

    private CharacterMotor motor;
    private PlayerAnimationController animationPlayer;
    private FarmerEmote emote;
    private int cue;
    private float startedAt, stillUntil;
    private bool jittering;

    internal static FarmerEmotes For(GameObject farmer) =>
        farmer.TryGetComponent(out FarmerEmotes emotes) ? emotes : farmer.AddComponent<FarmerEmotes>();

    private void Awake()
    {
        motor = GetComponent<CharacterMotor>();
        animationPlayer = GetComponent<PlayerAnimationController>();
    }

    /// <summary>Farmer.noMovementPause: the first 200 ms of an emote, and after the list of emotes closed.</summary>
    internal bool HoldsStill => Time.time < stillUntil;
    internal void HoldStill() => stillUntil = Time.time + GraceSeconds;

    private bool Local => LocationManager.Instance != null && LocationManager.Instance.IsLocalFarmer(motor);

    /// <summary>Farmer.netDoEmote: plays it here and tells the others.</summary>
    internal void Perform(string id)
    {
        if (Show(id)) animationPlayer.Broadcast(FarmerAnimationAction.Emote, id);
    }

    internal bool Show(string id)
    {
        FarmerEmote wanted = FarmerEmote.Of(id);
        if (wanted == null || animationPlayer == null || motor == null || motor.Mounted) return false;
        if (wanted.Frames != null)
        {
            // An animation of anything else goes on.
            if (emote != null) End();
            else if (animationPlayer.ActiveAction.HasValue) return false;
            emote = wanted;
            cue = 0;
            startedAt = Time.time;
            HoldStill();
            motor.SetMovement(Vector2.zero);
            motor.FaceTowards(wanted.Facing);
            animationPlayer.Play(FarmerAnimationAction.Emote, wanted.Frames, broadcast: false);
            Advance();
        }
        if (wanted.Icon >= 0)
        {
            NpcEmote.Clear(transform);
            NpcEmote.Play(transform, wanted.Icon);
        }
        return true;
    }

    /// <summary>Farmer.EndEmoteAnimation.</summary>
    internal void End()
    {
        if (emote == null) return;
        emote = null;
        FarmerHop.End(gameObject);
        if (animationPlayer.ActiveAction == FarmerAnimationAction.Emote) animationPlayer.StopAction();
        else if (jittering) animationPlayer.JitterStrength = 0f;
        jittering = false;
    }

    private void Update()
    {
        if (emote == null) return;
        if (animationPlayer.ActiveAction != FarmerAnimationAction.Emote || motor.Moving && Time.time - startedAt > GraceSeconds ||
            HorseRider.Direction(motor.Facing) != HorseRider.Direction(emote.Facing)) End();
        else Advance();
    }

    private void Advance()
    {
        int frame = animationPlayer.ActionFrameIndex;
        for (; cue < emote.Cues.Length && emote.Cues[cue].Frame <= frame; cue++)
        {
            FarmerEmote.Cue now = emote.Cues[cue];
            if (now.Sound == Harp) PlayHarp();
            else GameAudio.Play(now.Sound);
            if (now.Jump > 0f) FarmerHop.Begin(gameObject, now.Jump, -1);
            if (now.Jitters) (jittering, animationPlayer.JitterStrength) = (true, 1f);
        }
        if (!jittering || cue == 0 || !emote.Cues[cue - 1].JitterEnds || frame == emote.Cues[cue - 1].Frame) return;
        jittering = false;
        animationPlayer.JitterStrength = 0f;
    }

    // Only the farmer who plays hears it.
    private void PlayHarp()
    {
        if (!Local) return;
        int[] tune = Tunes[UnityEngine.Random.Range(0, Tunes.Length)];
        for (int i = 0; i < tune.Length; i++)
            StartCoroutine(PlayNote(tune[i], i > 0 ? (150 + UnityEngine.Random.Range(35, 51) * i) / 1000f : 0f));
    }

    private static System.Collections.IEnumerator PlayNote(int pitch, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        GameAudio.PlayPitched("miniharp_note", pitch);
    }
}
