using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Menus/DialogueBox: a villager speaking, a message, and a question with its answers. It grows out of its middle,
/// types a letter every other 60th of a second, and shrinks away again. Laid out in HUD pixels and moved in ticks.
/// The letter and the name entry share the host.
/// </summary>
public sealed class NpcConversation : MonoBehaviour
{
    private const int Depth = -80, TickMs = 16;
    private const int SpeechWidth = 1200, SpeechHeight = 384, WithBorders = 1288;
    private const int SafetyMs = 750, ShortMs = 200, ShortText = 20;
    private static readonly Rect AnswerBox = new(375, 357, 3, 3), QuestionIcon = new(330, 357, 7, 13);
    private static readonly Rect UpArrowSource = new(421, 459, 11, 12), DownArrowSource = new(421, 472, 11, 12);

    private static NpcConversation instance;
    private NpcActor actor;
    private string speaker;
    private Texture2D fontTexture;
    private System.Action<string> submitText;
    private string entryTitle, entryText;
    private Sprite portraitOverride;
    private UnityEngine.InputSystem.Keyboard entryKeyboard;
    private FarmLetterView letter;

    // DialogueBox's own fields. A list of screens is characterDialoguesBrokenUp or dialogues.
    private List<NpcDialoguePage> screens;
    private int screen, shown, selected, generation;
    private string text = "";
    private bool isSpeech, transitioning, growing, initialized, settling, replying;
    private int width, height, questionHeight, boxX, boxY, movingX, movingY, movingWidth, movingHeight;
    private int pauseTimer, safetyTimer, advanceTimer, shakeTimer, iconTicks;
    private float pendingTicks, answerScroll;
    private Vector2 lastMouse;
    private string hover = "";

    /// <summary>Not any more once a question is answered: what the answer does may open the next box.</summary>
    public static bool IsOpen => instance != null && instance.enabled && !instance.settling;

    /// <summary>An answered box is going away: the farmer still stands still.</summary>
    internal static bool IsSettling => instance != null && instance.enabled && instance.settling;

    private IReadOnlyList<(string Label, System.Action Choose)> Answers =>
        screens != null && screen < screens.Count ? screens[screen].Answers : null;

    public static bool TryOpen(Vector2? pointer, Vector3 playerPosition, Vector2 facing, CharacterMotor player)
    {
        NpcActor closest = FindClosest(pointer, playerPosition, facing);
        if (closest == null) return false;
        // NPC.checkAction: an object in hand is a gift, whichever button pressed.
        if (TryGiveGift(pointer, playerPosition, facing, player, player.GetComponent<PlayerInventory>(),
                player.GetComponent<OnlineGameState>())) return true;
        var online = player.GetComponent<OnlineGameState>();
        if (closest.MumblesAsleep() || NpcTalk.IsSilentTo(closest, online)) return true;
        if (!NpcTalk.Talk(closest, online)) return false;
        player.FaceTowards((Vector2)closest.transform.position - (Vector2)playerPosition);
        closest.FaceTowards((Vector2)playerPosition - (Vector2)closest.transform.position);
        return true;
    }

    /// <summary>The object in hand is offered to the villager aimed at (NpcGifts).</summary>
    public static bool TryGiveGift(Vector2? pointer, Vector3 playerPosition, Vector2 facing,
                                   CharacterMotor player, PlayerInventory inventory,
                                   OnlineGameState online) =>
        NpcGifts.TryGive(pointer, playerPosition, facing, player, inventory, online);

    internal static void ShowVillager(NpcActor villager, List<NpcDialoguePage> dialoguePages) =>
        Show(villager, villager.DisplayName, dialoguePages);

    internal static NpcActor FindClosest(Vector2? pointer, Vector3 playerPosition, Vector2 facing)
    {
        NpcActor closest = null;
        float bestDistance = 2.4f * 2.4f;
        foreach (NpcActor npc in FindObjectsByType<NpcActor>(FindObjectsSortMode.None))
        {
            if (!npc.IsVisible) continue;
            Vector2 offset = (Vector2)npc.transform.position - (Vector2)playerPosition;
            float distance = offset.sqrMagnitude;
            if (distance > bestDistance) continue;
            if (pointer.HasValue)
            {
                if (!npc.ContainsPointer(pointer.Value)) continue;
            }
            else if (Vector2.Dot(offset.normalized, facing) < 0.35f) continue;

            closest = npc;
            bestDistance = distance;
        }

        return closest;
    }

    public static event System.Action Closed;

    // OnGUI runs several times a frame: look a speaker's portrait sheet up once per speaker.
    private static NpcCatalog portraitCatalog;
    private string portraitSpeaker;
    private Sprite portraitSheet;

    private Sprite SpeakerPortraitSheet(string name)
    {
        if (name == portraitSpeaker) return portraitSheet;
        portraitSpeaker = name;
        if (portraitCatalog == null) portraitCatalog = Resources.Load<NpcCatalog>("NpcCatalog");
        if (portraitCatalog == null) return portraitSheet = null;
        if (name == "Gil") return portraitSheet = portraitCatalog.gilPortrait;
        if (name == "Morris") return portraitSheet = portraitCatalog.morrisPortrait;
        if (name == "Mister Qi") return portraitSheet = Resources.Load<NpcDialogueFiles>("NpcDialogueFiles")?.misterQiPortrait;
        NpcDefinition definition = name switch
        {
            "Marlon" => portraitCatalog.marlon,
            "Gunther" => portraitCatalog.gunther,
            "Bouncer" or AuctionHallView.GuardSpeaker => portraitCatalog.bouncer,
            _ => null
        };
        if (definition == null && portraitCatalog.characters != null)
            foreach (var character in portraitCatalog.characters)
                if (character != null && string.Equals(character.name, name, System.StringComparison.OrdinalIgnoreCase))
                {
                    definition = character;
                    break;
                }
        return portraitSheet = definition?.portrait;
    }

    internal static bool TryGuildBoard(Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        if (LocationManager.Instance?.CurrentLocation?.LocationName != "AdventureGuild") return false;
        if (NpcShop.HitActionTile(pointer, standing, facing, 8, 10))
        {
            // AdventureGuild.showMonsterKillList: the kills the server counted, on a letter (Game1.drawLetterMessage).
            var kills = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot?.monstersKilled;
            ShowLetter("Mục tiêu diệt trừ quái vật^" + MonsterSlayerGoals.BoardText(kills), false, null);
            return true;
        }
        if (!NpcShop.HitActionTile(pointer, standing, facing, 11, 12) &&
            !NpcShop.HitActionTile(pointer, standing, facing, 12, 12)) return false;
        GilCounter.Talk();
        return true;
    }

    /// <summary>Game1.drawObjectDialogue: a message with nobody speaking; '#' starts the next box.</summary>
    public static void ShowNotice(string message)
    {
        var parts = new List<NpcDialoguePage>();
        foreach (string part in (message ?? "").Split('#')) parts.Add(new NpcDialoguePage(part, 0));
        Show(null, null, parts, true);
    }

    public static void ShowPages(string speakerName, List<NpcDialoguePage> dialoguePages) =>
        Show(null, speakerName, dialoguePages);

    internal static void ShowLetter(string body, bool wizardPaper, System.Action acceptQuest,
        string actionLabel = "Nhận nhiệm vụ", bool acceptOnClose = true)
    {
        Prepare(null, null);
        GameAudio.Play("shwip");
        instance.letter = new FarmLetterView(NpcNames.Localize(body), wizardPaper, acceptQuest, actionLabel, acceptOnClose);
        InputController.SuppressWorldUseAfterModal();
    }

    /// <summary>LetterViewerMenu(secretNoteIndex): the note on its own paper, or its picture.</summary>
    internal static void ShowSecretNote(int note)
    {
        Prepare(null, null);
        GameAudio.Play("shwip");
        instance.letter = SecretNotes.Page(note, null);
        InputController.SuppressWorldUseAfterModal();
    }

    internal static void ShowCutscenePage(string speaker, string text, int portrait, Sprite sprite)
    {
        Show(null, speaker, new List<NpcDialoguePage> { new(text, portrait) }, true);
        instance.portraitOverride = sprite;
    }

    /// <summary>A name is being typed, so letters are not commands.</summary>
    internal static bool AsksForText => instance != null && instance.entryKeyboard != null;

    internal static void ShowTextEntry(string title, string initial, System.Action<string> submitted)
    {
        Prepare(null, null);
        instance.entryTitle = NpcNames.Localize(title);
        instance.entryText = initial;
        instance.submitText = submitted;
        instance.entryKeyboard = UnityEngine.InputSystem.Keyboard.current;
        if (instance.entryKeyboard != null) instance.entryKeyboard.onTextInput += instance.OnNameCharacter;
    }

    private void OnNameCharacter(char character)
    {
        if (!char.IsControl(character) && character != '"' && character != '$') NamingWidgets.Append(ref entryText, character);
    }

    private void StopNameInput()
    {
        if (entryKeyboard != null) entryKeyboard.onTextInput -= OnNameCharacter;
        entryKeyboard = null;
    }

    /// <summary>
    /// GameLocation.createQuestionDialogue. Esc, the menu key and N take the last answer, so that one has to be
    /// the way out.
    /// </summary>
    internal static void ShowChoices(string title, IReadOnlyList<(string Label, System.Action Choose)> options) =>
        Show(null, null, new List<NpcDialoguePage>
            { new(title ?? "", 0, false, options ?? System.Array.Empty<(string, System.Action)>()) });

    /// <summary>The services of a counter: a question without words.</summary>
    internal static void ShowServiceChoices(IReadOnlyList<(string Label, System.Action Choose)> options) =>
        ShowChoices(string.Empty, options);

    internal static void ShowServiceNotice(NpcActor keeper, string message) =>
        Show(keeper, keeper?.DisplayName ?? "Clint", new List<NpcDialoguePage> { new(message, 0) });

    /// <summary>The host with nothing in it.</summary>
    private static void Prepare(NpcActor speakerActor, string name)
    {
        if (instance == null)
            instance = new GameObject("NPC Conversation").AddComponent<NpcConversation>();
        if (instance.actor != speakerActor)
        {
            instance.actor?.SetTalking(false);
            speakerActor?.SetTalking(true);
        }
        instance.actor = speakerActor;
        instance.speaker = string.IsNullOrEmpty(name) ? null : name;
        instance.fontTexture = StardewUiAtlas.FontBold;
        instance.StopNameInput();
        instance.screens = null;
        instance.letter = null;
        instance.submitText = null;
        instance.portraitOverride = null;
        instance.settling = instance.transitioning = false;
        instance.pendingTicks = 0f;
        instance.hover = "";
        instance.generation++;
        instance.enabled = true;
    }

    private static void Show(NpcActor speakerActor, string name, List<NpcDialoguePage> pages, bool message = false)
    {
        bool reply = instance != null && instance.replying;
        Prepare(speakerActor, name);
        NpcConversation box = instance;
        box.isSpeech = box.speaker != null;
        box.screens = new List<NpcDialoguePage>();
        foreach (NpcDialoguePage page in pages) box.AddScreens(page);
        if (box.screens.Count == 0) box.screens.Add(new NpcDialoguePage("", 0));
        box.safetyTimer = SafetyMs;
        box.shakeTimer = box.isSpeech && box.screens[0].PortraitIndex == 1 ? 250 : 0;
        box.SetScreen(0, message);
        // The reply to a villager's question comes in the same box, after a moment without one.
        box.pauseTimer = !reply ? 0 : HudCanvas.IsEventUp ? 600 : 200;
        box.transitioning = box.growing = true;
        box.initialized = false;
        if (!box.isSpeech) box.SetUpIcons();
    }

    /// <summary>DialogueBox.checkDialogue: what a villager says is broken up into screens of six lines.</summary>
    private void AddScreens(NpcDialoguePage page)
    {
        // Villagers are shown under their new names, in their own lines and anyone else's.
        string said = NpcNames.Localize(page.Text ?? "").Replace("…", "...").Replace("\r", "").Trim();
        if (page.Answers != null)
        {
            var answers = new List<(string Label, System.Action Choose)>(page.Answers.Count);
            foreach (var answer in page.Answers)
                answers.Add((NpcNames.Localize(answer.Label).Replace("…", "..."), answer.Choose));
            screens.Add(new NpcDialoguePage(said, page.PortraitIndex, page.Narration, answers, page.IsQuick));
            return;
        }
        while (isSpeech)
        {
            string beyond = NpcBitmapText.BeyondHeight(said, SpeechWidth - 480, SpeechHeight - 16);
            if (beyond.Length == 0 || beyond.Length >= said.Length) break;
            screens.Add(new NpcDialoguePage(said.Substring(0, said.Length - beyond.Length + 1).Trim(), page.PortraitIndex, page.Narration));
            said = beyond.Trim();
        }
        screens.Add(new NpcDialoguePage(said, page.PortraitIndex, page.Narration));
    }

    // ── DialogueBox ──────────────────────────────────────────────────────────────────────────

    private static bool ShowsPortraits => PlayerPrefs.GetInt("GameMenu.ShowPortraits", 1) != 0;

    /// <summary>DialogueBox.isPortraitBox.</summary>
    private bool IsPortraitBox => isSpeech && ShowsPortraits && !screens[screen].Narration && Portrait(0) != null;

    private Sprite Portrait(int index)
    {
        Sprite portrait = actor != null ? actor.PortraitFor(index) : NpcSprites.PortraitFrame(portraitOverride, index);
        return portrait != null ? portrait : NpcSprites.PortraitFrame(SpeakerPortraitSheet(speaker), index);
    }

    /// <summary>A window narrower than the box shrinks it; the original's own smallest window is wide enough.</summary>
    private static float Fit => HudCanvas.Width >= WithBorders - 56f ? 1f : HudCanvas.Width / WithBorders;
    private static int ViewWidth => (int)(HudCanvas.Width / Fit);
    private static int ViewHeight => (int)(HudCanvas.Height / Fit);

    private void SetScreen(int index, bool message = false)
    {
        screen = index;
        NpcDialoguePage page = screens[index];
        text = page.Text;
        // DialogueBox.getCurrentString: without portraits the villager is named.
        if (isSpeech && !ShowsPortraits) text = NpcNames.Of(speaker) + ": " + text;
        selected = -1;
        answerScroll = 0f;
        lastMouse = new Vector2(float.NaN, float.NaN);
        shown = 0;
        if (isSpeech)
        {
            width = SpeechWidth;
            height = SpeechHeight;
        }
        else if (page.Answers == null)
        {
            // DialogueBox(string) is a little wider and higher than DialogueBox(List<string>) and what follows.
            width = Mathf.Min(message ? 1240 : 1200, (int)SpriteText.Width(text) + 64);
            height = (int)MeasureSpriteText(text, width - (message ? 20 : 16)) + (message ? 4 : 0);
        }
        questionHeight = 0;
        if (page.Answers != null)
        {
            // DialogueBox.setUpQuestions. The words of a question are there at once, unless a villager asks.
            if (!isSpeech) width = SpeechWidth;
            questionHeight = (int)MeasureSpriteText(text, width - 16) + 40;
            foreach (var answer in page.Answers) questionHeight += (int)MeasureSpriteText(answer.Label, width - 16) + 16;
            questionHeight = Mathf.Min(questionHeight, ViewHeight - 64 - 48);
            if (!isSpeech)
            {
                height = questionHeight;
                shown = text.Length;
            }
        }
        Place();
    }

    private void Place()
    {
        boxX = ViewWidth / 2 - width / 2;
        boxY = ViewHeight - height - 64;
    }

    /// <summary>The top and height the box is drawn at: a villager's question grows upwards.</summary>
    private int Top => questionHeight > 0 ? boxY + height - questionHeight : boxY;
    private int FullHeight => questionHeight > 0 ? questionHeight : height;

    private void SetUpIcons()
    {
        iconTicks = 0;
        if (text.Length <= ShortText) safetyTimer -= ShortMs;
    }

    private void BeginOutro()
    {
        transitioning = true;
        growing = false;
        GameAudio.Play("breathout");
    }

    /// <summary>DialogueBox.receiveLeftClick: the letters still missing, then the answer, the next screen or the end.</summary>
    private void Click()
    {
        if (transitioning || screens == null) return;
        if (shown < text.Length - 1)
        {
            shown = text.Length - 1;
            return;
        }
        if (safetyTimer > 0) return;
        if (Answers != null)
        {
            if (selected >= 0 && selected < Answers.Count) Answer(selected, false);
            return;
        }
        if (screen + 1 >= screens.Count)
        {
            // A message is gone at once; a villager's box shrinks away.
            if (isSpeech) BeginOutro();
            else
            {
                GameAudio.Play("smallSelect");
                Finish();
            }
            return;
        }
        int portrait = screens[screen].PortraitIndex;
        SetScreen(screen + 1);
        if (isSpeech && screens[screen].PortraitIndex != portrait) shakeTimer = screens[screen].PortraitIndex == 1 ? 250 : 50;
        GameAudio.Play("smallSelect");
        SetUpIcons();
        safetyTimer = text.Length <= ShortText ? SafetyMs - ShortMs : SafetyMs;
    }

    /// <summary>
    /// GameLocation.answerDialogue or Dialogue.chooseResponse: what the answer does happens at once. Without another
    /// box or menu this one goes away, on a key shrinking and on a click after a moment out of sight.
    /// </summary>
    private void Answer(int index, bool byKey)
    {
        NpcDialoguePage page = screens[screen];
        System.Action choose = page.Answers[index].Choose;
        GameAudio.Play("smallSelect");
        InputController.SuppressWorldUseAfterModal();
        settling = true;
        replying = isSpeech && !page.IsQuick;
        int before = generation;
        try
        {
            Closed?.Invoke();
            choose?.Invoke();
        }
        finally { replying = false; }
        if (generation != before || !enabled) return;
        if (GameUi.IsMenuOrInventoryOpen)
        {
            End();
            return;
        }
        if (!byKey)
        {
            pauseTimer = HudCanvas.IsEventUp ? 600 : 200;
            initialized = false;
        }
        BeginOutro();
    }

    /// <summary>DialogueBox.closeDialogue.</summary>
    private void Finish()
    {
        bool told = settling;
        End();
        if (!told) Closed?.Invoke();
    }

    private void End()
    {
        InputController.SuppressWorldUseAfterModal();
        actor?.SetTalking(false);
        actor = null;
        StopNameInput();
        settling = transitioning = false;
        generation++;
        enabled = false;
    }

    /// <summary>Taken away by something else: a night, a warp, the letter's own button.</summary>
    public static void Close()
    {
        if (instance == null || !instance.enabled) return;
        var letter = instance.letter;
        instance.letter = null;
        if (letter != null) GameAudio.Play("shwip");
        instance.Finish();
        letter?.Close();
    }

    private void OnDestroy()
    {
        StopNameInput();
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (letter != null)
        {
            letter.HandleInput();
            return;
        }
        if (submitText != null)
        {
            TypeName();
            return;
        }
        if (screens == null) return;
        if (settling && GameUi.IsMenuOrInventoryOpen)
        {
            End();
            return;
        }
        int before = generation;
        ReadKeys();
        pendingTicks = Mathf.Min(pendingTicks + Time.unscaledDeltaTime * 60f, 30f);
        for (; pendingTicks >= 1f && enabled && generation == before; pendingTicks--) Tick();
    }

    /// <summary>DialogueBox.receiveKeyPress, with the gamepad's A and B as Game1 sends them.</summary>
    private void ReadKeys()
    {
        if (transitioning) return;
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        var pad = UnityEngine.InputSystem.Gamepad.current;
        bool back = pad?.buttonEast.wasPressedThisFrame == true;
        if (GameKeys.Pressed(GameKey.Interact) || pad?.buttonSouth.wasPressedThisFrame == true || back && Answers == null)
        {
            Click();
            return;
        }
        if (Answers == null || Answers.Count == 0) return;
        // An event's question and a villager's have to be answered.
        if (!isSpeech && !HudCanvas.IsEventUp)
        {
            if (back || keyboard?.escapeKey.wasPressedThisFrame == true || keyboard?.nKey.wasPressedThisFrame == true ||
                GameKeys.Pressed(GameKey.Menu))
            {
                Answer(Answers.Count - 1, true);
                return;
            }
            if (keyboard?.yKey.wasPressedThisFrame == true && (Answers[0].Label == "Có" || Answers[0].Label.StartsWith("Có,")))
            {
                Answer(0, true);
                return;
            }
        }
        if (shown < text.Length - 1) return;
        int step = keyboard?.upArrowKey.wasPressedThisFrame == true || pad?.dpad.up.wasPressedThisFrame == true ||
                pad?.leftStick.up.wasPressedThisFrame == true ? -1 :
            keyboard?.downArrowKey.wasPressedThisFrame == true || pad?.dpad.down.wasPressedThisFrame == true ||
                pad?.leftStick.down.wasPressedThisFrame == true ? 1 : 0;
        if (step != 0)
        {
            int next = selected < 0 ? 0 : Mathf.Clamp(selected + step, 0, Answers.Count - 1);
            if (next != selected) GameAudio.Play("shiny4");
            selected = next;
            ScrollTo(selected);
        }
        else if (keyboard?.enterKey.wasPressedThisFrame == true && selected >= 0) Click();
    }

    /// <summary>DialogueBox.update, a 60th of a second.</summary>
    private void Tick()
    {
        Place();
        Hover();
        if (safetyTimer > 0) safetyTimer -= TickMs;
        if (pauseTimer > 0)
        {
            pauseTimer -= TickMs;
            return;
        }
        if (transitioning) Move();
        if (!enabled || transitioning) return;
        if (shown < text.Length && (advanceTimer -= TickMs) <= 0)
        {
            advanceTimer = 30;
            shown++;
            if (shown == text.Length) GameAudio.Play("dialogueCharacterClose");
            else if (shown > 1 && GameOptions.Is(GameOptions.DialogueTyping)) GameAudio.Play("dialogueCharacter");
        }
        iconTicks++;
        if (shakeTimer > 0) shakeTimer -= TickMs;
    }

    /// <summary>The box grows from its middle by 3 px a millisecond on every side, and shrinks back to it.</summary>
    private void Move()
    {
        const int across = TickMs * 3;
        if (!initialized)
        {
            initialized = true;
            movingX = boxX + width / 2;
            movingY = boxY + height / 2;
            movingWidth = movingHeight = 0;
        }
        float slope = (growing ? FullHeight : height) / (float)Mathf.Max(1, width);
        int down = (int)(across * slope), taller = (int)(across * slope * 2f);
        if (growing)
        {
            if (movingWidth == 0) GameAudio.Play("breathin");
            movingX = Mathf.Max(boxX, movingX - across);
            movingY = Mathf.Max(Top, movingY - down);
            movingWidth = Mathf.Min(width, movingWidth + across * 2);
            movingHeight = Mathf.Min(FullHeight, movingHeight + taller);
            // A box flatter than 1 in 48 would never rise.
            if (movingX != boxX || movingY != Top && down > 0) return;
            transitioning = false;
            advanceTimer = 90;
            SetUpIcons();
            // On a gamepad the first answer is chosen from the start.
            if (Answers is { Count: > 0 } && UnityEngine.InputSystem.Gamepad.current is { } pad &&
                (UnityEngine.InputSystem.Mouse.current == null || pad.lastUpdateTime > UnityEngine.InputSystem.Mouse.current.lastUpdateTime))
                selected = 0;
            movingX = boxX;
            movingY = Top;
            movingWidth = width;
            movingHeight = FullHeight;
            return;
        }
        movingX = Mathf.Min(boxX + width / 2, movingX + across);
        movingY = Mathf.Min(boxY + height / 2, movingY + down);
        movingWidth = Mathf.Max(0, movingWidth - across * 2);
        movingHeight = Mathf.Max(0, movingHeight - taller);
        if (movingWidth == 0 && (movingHeight == 0 || taller == 0)) Finish();
    }

    /// <summary>DialogueBox.performHoverAction: an answer is chosen by the mouse's height alone, and stays chosen.</summary>
    private void Hover()
    {
        hover = "";
        if (UnityEngine.InputSystem.Mouse.current == null) return;
        Vector2 at = UnityEngine.InputSystem.Mouse.current.position.ReadValue();
        at = new Vector2(at.x, Screen.height - at.y) / (HudCanvas.Scale * Fit);
        if (Answers != null && !transitioning && shown >= text.Length - 1 && at != lastMouse)
        {
            lastMouse = at;
            float y = AnswersTop - answerScroll;
            for (int i = 0; i < Answers.Count; i++)
            {
                float answerHeight = MeasureSpriteText(Answers[i].Label, width - 16);
                if (at.y >= y && at.y < y + answerHeight && at.y >= AnswersTop - 8f && at.y < Top + FullHeight)
                {
                    if (selected != i) GameAudio.Play("Cowboy_gunshot");
                    selected = i;
                    break;
                }
                y += answerHeight + 16f;
            }
        }
        if (ShowsJewel && !transitioning && JewelRect.Contains(at)) hover = $"{Hearts}/{MostHearts}<";
    }

    // ── The friendship jewel ─────────────────────────────────────────────────────────────────

    private static OnlineGameState Online => LocationManager.LocalFarmerComponent<OnlineGameState>();
    private Rect JewelRect => new(boxX + width - 64, boxY + 256, 44, 44);
    private int Hearts => Mathf.Max(0, Online?.GetNpcFriendshipPoints(speaker) ?? 0) / 250;

    /// <summary>Utility.GetMaximumHeartsForCharacter.</summary>
    private int MostHearts => GameMenuPagesUI.IsDatable(speaker) && Online?.GetNpcFriendship(speaker)?.dating != true ? 8 : 10;

    /// <summary>DialogueBox.shouldDrawFriendshipJewel: outside events, for whoever the farmer has met.</summary>
    private bool ShowsJewel => IsPortraitBox && Answers == null && !HudCanvas.IsEventUp && speaker != "Henchman" &&
        Online?.HasMet(speaker) == true;

    // ── Drawing ──────────────────────────────────────────────────────────────────────────────

    private void OnGUI()
    {
        if (letter != null)
        {
            letter.Draw(fontTexture);
            return;
        }
        if (submitText != null)
        {
            DrawNamingMenu();
            return;
        }
        if (screens == null) return;
        Matrix4x4 previous = HudCanvas.Begin(Depth);
        GUI.matrix *= Matrix4x4.Scale(new Vector3(Fit, Fit, 1f));
        try
        {
            if (Event.current.type == EventType.Repaint) DrawBox();
            if (screens != null && Answers != null && !transitioning) ScrollAnswers();
            // Every click is the box's, wherever it falls, and never that of what lies under it.
            Event current = Event.current;
            if (settling || current.type != EventType.MouseDown || current.button > 1) return;
            current.Use();
            Click();
        }
        finally { HudCanvas.End(previous); }
    }

    private void DrawBox()
    {
        if (transitioning)
        {
            if (initialized && movingWidth > 0) StardewUiAtlas.DrawStardewDialogueBox(new Rect(movingX, movingY, movingWidth, movingHeight));
            return;
        }
        Place();
        var box = new Rect(boxX, Top, width, FullHeight);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        bool portrait = IsPortraitBox;
        if (Answers != null) DrawQuestion(box);
        else
        {
            if (portrait) DrawPortrait();
            SpriteTextOrFallback(new Rect(boxX + 8f, boxY + 8f, portrait ? width - 484f : width, height), text, 1f, shown);
        }
        if (shown >= text.Length - 1) DrawIcon(portrait);
        if (hover.Length > 0) SpriteText.DrawScroll(hover, JewelRect.x + 22f - (int)SpriteText.Width(hover) / 2, JewelRect.y - 64f);
    }

    /// <summary>
    /// The mark in the corner: a question, more to come, or the end. All but the last ride 8 px up and down in 1.5 s.
    /// </summary>
    private void DrawIcon(bool portrait)
    {
        bool more = Answers == null && screen + 1 < screens.Count;
        Rect source = Answers != null ? QuestionIcon : more ? StardewUiAtlas.DialogueNextArrowRect : StardewUiAtlas.DialogueCloseScrollRect;
        // TemporaryAnimatedSprite: a frame lasts until its 100, 90 or 80 ms are over.
        int frameTicks = Answers != null ? 7 : 6, frames = Answers != null || more ? 6 : 11;
        source.x += source.width * (iconTicks / frameTicks % frames);
        float x = boxX + width - 40f - (portrait && Answers == null ? 492f : 0f), y = boxY + height - (more ? 40f : 44f);
        if (Answers != null || more) y -= 8f * Mathf.Sin(2f * Mathf.PI * (iconTicks * TickMs % 1500) / 1500f);
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y, source.width * 4f, source.height * 4f), source);
    }

    /// <summary>DialogueBox.drawPortrait: the strip between, the board, the face, the name and the jewel.</summary>
    private void DrawPortrait()
    {
        float board = boxX + width - 444f;
        StardewUiAtlas.DrawCursorsSprite(new Rect(board - 40f, boxY, 36f, height), StardewUiAtlas.DividerStripeRect);
        StardewUiAtlas.DrawCursorsSprite(new Rect(board - 40f, boxY - 20f, 40f, 28f), StardewUiAtlas.DividerTopCapRect);
        StardewUiAtlas.DrawCursorsSprite(new Rect(board - 40f, boxY + height, 40f, 32f), StardewUiAtlas.DividerBotCapRect);
        StardewUiAtlas.DrawCursorsSprite(new Rect(board - 8f, boxY, 460f, 388f), StardewUiAtlas.PortraitPlateRect);
        int index = screens[screen].PortraitIndex;
        float middle = boxY + height / 2 - 184f;
        DrawSprite(new Rect(board + 92f + (Shakes(index) ? Random.Range(-1, 2) : 0), middle + 24f, 256f, 256f), Portrait(index));
        SpriteText.DrawCentered(NpcNames.Of(speaker), board + 222f, middle + 312f);
        if (!ShowsJewel) return;
        int hearts = Hearts;
        StardewUiAtlas.DrawCursorsSprite(JewelRect, hearts >= 10 ? new Rect(269, 494, 11, 11)
            : new Rect(140 + (int)(Time.unscaledTime % 1f / 0.25f) * 11, 532 + hearts / 2 * 11, 11, 11));
    }

    /// <summary>DialogueBox.shouldPortraitShake: four faces never keep still, any other only when it is new.</summary>
    private bool Shakes(int index) => shakeTimer > 0 ||
        (speaker, index) is ("Pam", 3) or ("Abigail", 7) or ("Haley", 5) or ("Maru", 9);

    /// <summary>The first answer's text, 48 px below the question.</summary>
    private float AnswersTop => Top + MeasureSpriteText(text, width - 16) + 48f;

    private float AnswersHeight
    {
        get
        {
            float total = 0f;
            foreach (var answer in Answers) total += MeasureSpriteText(answer.Label, width) + 16f;
            return total;
        }
    }

    /// <summary>The room for answers; a list longer than the window has to scroll, which the original never does.</summary>
    private float AnswersView => Top + FullHeight - AnswersTop + 8f;

    private void DrawQuestion(Rect box)
    {
        SpriteTextOrFallback(new Rect(boxX + 8f, box.y + 12f, width - 16f, 9999f), text, 1f, shown);
        if (shown < text.Length - 1) return;
        float top = AnswersTop - 8f;
        bool scrolls = AnswersHeight > AnswersView + 8f;
        if (scrolls) GUI.BeginGroup(new Rect(0f, top, ViewWidth, AnswersView));
        float y = (scrolls ? 0f : top) + 8f - answerScroll;
        for (int i = 0; i < Answers.Count; i++)
        {
            float answerHeight = MeasureSpriteText(Answers[i].Label, width);
            if (i == selected)
                StardewUiAtlas.DrawTextureBox(new Rect(boxX + 4f, y - 8f, width - 8f, answerHeight + 16f), StardewUiAtlas.Cursors,
                    AnswerBox, Color.white, 4f, false);
            SpriteTextOrFallback(new Rect(boxX + 8f, y, width, answerHeight), Answers[i].Label, i == selected ? 1f : 0.6f);
            y += answerHeight + 16f;
        }
        if (scrolls) GUI.EndGroup();
    }

    /// <summary>The wheel and the menu arrows, for a list of answers longer than the window.</summary>
    private void ScrollAnswers()
    {
        float most = AnswersHeight - AnswersView;
        if (most <= 8f) { answerScroll = 0f; return; }
        Event current = Event.current;
        if (current.type == EventType.ScrollWheel)
        {
            answerScroll += current.delta.y * 20f;
            current.Use();
        }
        float x = Mathf.Min(boxX + width + 48f, ViewWidth - 52f);
        if (answerScroll > 0f && ArrowButton(new Rect(x, Top + 8f, 44f, 48f), UpArrowSource)) answerScroll -= 64f;
        if (answerScroll < most && ArrowButton(new Rect(x, Top + FullHeight - 100f, 44f, 48f), DownArrowSource)) answerScroll += 64f;
        answerScroll = Mathf.Clamp(answerScroll, 0f, most);
    }

    /// <summary>An answer chosen with the keys comes into view.</summary>
    private void ScrollTo(int index)
    {
        if (AnswersHeight <= AnswersView + 8f) return;
        float top = 0f;
        for (int i = 0; i < index; i++) top += MeasureSpriteText(Answers[i].Label, width) + 16f;
        float bottom = top + MeasureSpriteText(Answers[index].Label, width) + 16f;
        if (top < answerScroll) answerScroll = top;
        else if (bottom > answerScroll + AnswersView) answerScroll = bottom - AnswersView;
    }

    /// <summary>SpriteText.getHeightOfString, or the dialogue font's for text it cannot draw.</summary>
    private float MeasureSpriteText(string value, float room)
    {
        if (string.IsNullOrEmpty(value)) return 0f;
        return NpcBitmapText.CanDraw(fontTexture, value)
            ? NpcBitmapText.MeasureWrappedHeight(value, room, NpcBitmapText.DefaultScale)
            : Mathf.Max(GameText.LineHeight(GameText.Face.Dialogue), GameText.MeasureHeight(value, room, GameText.Face.Dialogue));
    }

    /// <summary>SpriteText.drawString within a width; the dialogue font for text it cannot draw.</summary>
    private void SpriteTextOrFallback(Rect area, string value, float alpha, int visible = int.MaxValue)
    {
        if (string.IsNullOrEmpty(value)) return;
        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        if (NpcBitmapText.CanDraw(fontTexture, value))
            NpcBitmapText.Draw(fontTexture, new Rect(area.x, area.y + 4f, area.width, area.height + 48f), value, visibleCount: visible);
        else
            GameText.Draw(area, value.Substring(0, Mathf.Min(value.Length, visible)), GameText.Face.Dialogue,
                new Color(GameText.SpriteColor.r, GameText.SpriteColor.g, GameText.SpriteColor.b, alpha));
        GUI.color = previous;
    }

    /// <summary>IClickableMenu's scroll arrows (Cursors 421,459 up / 421,472 down at 4x).</summary>
    private static bool ArrowButton(Rect rect, Rect source)
    {
        Event current = Event.current;
        bool over = rect.Contains(current.mousePosition);
        StardewUiAtlas.DrawCursorsSprite(over ? new Rect(rect.center - rect.size * .55f, rect.size * 1.1f) : rect, source);
        if (!over || current.type != EventType.MouseDown || current.button != 0) return false;
        current.Use();
        GameAudio.Play("shwip");
        return true;
    }

    private static void DrawSprite(Rect destination, Sprite sprite)
    {
        if (sprite == null) return;
        Rect source = sprite.textureRect;
        Texture2D texture = sprite.texture;
        GUI.DrawTextureWithTexCoords(destination, texture, new Rect(source.x / texture.width, source.y / texture.height,
            source.width / texture.width, source.height / texture.height));
    }

    // ── NamingMenu ───────────────────────────────────────────────────────────────────────────

    private void TypeName()
    {
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            Finish();
            return;
        }
        if (keyboard.backspaceKey.wasPressedThisFrame && entryText.Length > 0)
        {
            entryText = entryText[..^1];
            GameAudio.Play("tinyWhip");
        }
        if (keyboard.enterKey.wasPressedThisFrame) Submit();
    }

    private void Submit()
    {
        if (string.IsNullOrWhiteSpace(entryText)) return;
        GameAudio.Play("smallSelect");
        var submit = submitText;
        string name = entryText.Trim();
        Finish();
        submit(name);
    }

    /// <summary>
    /// NamingMenu.draw: the screen dimmed to 75% black, the title on a scroll 128 px above the
    /// centre, the text box (a dialogue box around TextBox at centre-192, 256 wide), the OK button
    /// (Cursors tile 46) and the dice (381, 361) that rolls Dialogue.randomName.
    /// </summary>
    private void DrawNamingMenu()
    {
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            StardewUiAtlas.DrawFade(0.75f);
            float cx = (int)HudCanvas.Width / 2, cy = (int)HudCanvas.Height / 2;
            SpriteText.DrawScrollCentered(entryTitle, cx, cy - 128f);
            float nameX = cx - 192f, nameY = cy;
            NamingWidgets.DrawTextBox(nameX, nameY, entryText);
            if (NamingWidgets.OkButton(nameX, nameY)) Submit();
            else if (NamingWidgets.DiceButton(nameX, nameY)) entryText = RandomName.Next();
        }
        finally { HudCanvas.End(previous); }
    }
}
