using System.Collections.Generic;
using UnityEngine;

public sealed class NpcConversation : MonoBehaviour
{
    private static NpcConversation instance;
    private NpcActor actor;
    private string speaker;
    private List<NpcDialoguePage> pages;
    private int pageIndex;
    private Texture2D frameTexture;
    private Texture2D fontTexture;
    private ToolbarUI toolbar;
    private bool toolbarWasActive;
    private float pageStartedAt;
    private bool revealAll;
    private IReadOnlyList<(string Label, System.Action Choose)> choices;
    private string choiceTitle;
    private Vector2 choiceScroll;
    private GUIStyle unicodeDialogue;
    private System.Action<string> submitText;
    private string entryText;
    private Sprite portraitOverride;
    private UnityEngine.InputSystem.Keyboard entryKeyboard;
    private int choiceSelection;
    private bool serviceChoices;
    private FarmLetterView letter;

    public static bool IsOpen => instance != null && instance.enabled;

    public static bool TryOpen(Vector2? pointer, Vector3 playerPosition, Vector2 facing, CharacterMotor player)
    {
        NpcActor closest = FindClosest(pointer, playerPosition, facing);
        if (closest == null) return false;
        player.FaceTowards((Vector2)closest.transform.position - (Vector2)playerPosition);
        closest.FaceTowards((Vector2)playerPosition - (Vector2)closest.transform.position);
        Show(closest, closest.DisplayName,
            FishPondView.WillyCrabPages(closest.DisplayName, player.GetComponent<OnlineGameState>()) ??
            closest.Talk(FarmDayClock.Instance?.Day ?? 1));
        // NPC.checkAction: meeting the villager, and grantConversationFriendship once a day.
        player.GetComponent<OnlineGameState>()?.RecordTalk(closest.DisplayName);
        return true;
    }

    public static bool TryGiveGift(Vector2? pointer, Vector3 playerPosition, Vector2 facing,
                                   CharacterMotor player, PlayerInventory inventory,
                                   OnlineGameState online)
    {
        if (!pointer.HasValue || inventory == null || online == null) return false;
        InventorySlot selected = inventory.SelectedItem;
        if (selected == null || selected.amount < 1 || selected.itemData == null ||
            PlayerAppearance.IsTool(selected) || selected.kind == PlayerItemKind.Seeds ||
            GrandpaStory.ResolveKeepsake(selected.itemData.itemId) != null) return false;
        NpcActor closest = FindClosest(pointer, playerPosition, facing);
        // Counter keepers (Marlon, Gunther) take no gifts: their counter answers instead.
        if (closest == null || !closest.AcceptsGifts) return false;
        player.FaceTowards((Vector2)closest.transform.position - (Vector2)playerPosition);
        closest.FaceTowards((Vector2)playerPosition - (Vector2)closest.transform.position);
        // NPC.checkAction: Pierre's Missing Stocklist goes back to him instead of being a gift.
        if (closest.DisplayName == "Pierre" && selected.itemData.itemId == "object_897")
        {
            online.GivePierreStocklist(error =>
            {
                if (!string.IsNullOrEmpty(error)) { ShowNotice(error); return; }
                GameAudio.Play("give_gift");
                ShowNotice("Pierre: \"Danh sách hàng của tôi! Cảm ơn nhé. Từ giờ tôi sẽ bán cả hạt giống trái mùa, giá cao hơn một chút.\"");
            });
            return true;
        }
        online.GiveNpcGift(closest.DisplayName, inventory.SelectedIndex,
            selected.itemData.itemId, (reaction, error) =>
            {
                if (!string.IsNullOrEmpty(error)) { ShowNotice(error); return; }
                GameAudio.Play("give_gift");
                ShowGiftReaction(closest, reaction);
            });
        return true;
    }

    /// <summary>
    /// NPC.receiveGift: the NPC answers with its loved/liked/neutral/disliked/hated line from
    /// Data/NPCGiftTastes (or a birthday line), with the matching portrait ($h, $s...).
    /// </summary>
    private static void ShowGiftReaction(NpcActor npc, OnlineGiftReaction reaction)
    {
        if (npc == null) return;
        string line = reaction?.line;
        if (string.IsNullOrWhiteSpace(line))
        {
            ShowNotice(NpcNames.Of(npc.DisplayName) + " đã nhận quà.");
            return;
        }
        string farmerName = StartupSession.Farmer?.name ?? "farmer";
        bool male = StartupSession.Farmer == null || StartupSession.Farmer.gender != 1;
        List<NpcDialoguePage> pages = NpcDialogue.Parse(line, farmerName, male);
        if (pages.Count == 0) pages.Add(new NpcDialoguePage("...", 0));
        Show(npc, npc.DisplayName, pages);
        // NPC.receiveGift: a heart for a loved gift, an angry face for a hated one.
        if (reaction.taste == 0) NpcEmote.Play(npc.transform, NpcEmote.Heart);
        else if (reaction.taste == 6) NpcEmote.Play(npc.transform, NpcEmote.Angry);
    }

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
        NpcDefinition definition = name switch
        {
            "Marlon" => portraitCatalog.marlon,
            "Gunther" => portraitCatalog.gunther,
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
            // AdventureGuild.showMonsterKillList: the kills the server counted (Stats.specificMonstersKilled).
            var kills = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot?.monstersKilled;
            ShowPages(string.Empty, new List<NpcDialoguePage>
            {
                new("Mục tiêu diệt trừ quái vật" + MonsterSlayerGoals.BoardText(kills, 0, 6), 0),
                new("Mục tiêu diệt trừ quái vật" + MonsterSlayerGoals.BoardText(kills, 6, 6), 0)
            });
            return true;
        }
        if (!NpcShop.HitActionTile(pointer, standing, facing, 11, 12) &&
            !NpcShop.HitActionTile(pointer, standing, facing, 12, 12)) return false;
        ShowPages("Gil", new List<NpcDialoguePage> { new("Khi nào có chiến công gì đáng khoe thì quay lại gặp ta, nhóc.", 0) });
        return true;
    }

    public static void ShowNotice(string message)
    {
        Show(null, string.Empty, new List<NpcDialoguePage> { new NpcDialoguePage(message, 0) });
    }

    public static void ShowPages(string speakerName, List<NpcDialoguePage> dialoguePages)
    {
        Show(null, speakerName, dialoguePages);
    }

    internal static void ShowLetter(string body, bool wizardPaper, System.Action acceptQuest,
        string actionLabel = "Nhận nhiệm vụ", bool acceptOnClose = true)
    {
        Show(null, string.Empty, null, "shwip");
        instance.letter = new FarmLetterView(NpcNames.Localize(body), wizardPaper, acceptQuest, actionLabel, acceptOnClose);
        InputController.SuppressWorldUseAfterModal();
    }

    internal static void ShowCutscenePage(string speaker, string text, int portrait, Sprite sprite)
    {
        Show(null, speaker, new List<NpcDialoguePage> { new(text, portrait) });
        instance.portraitOverride = sprite;
    }

    internal static void ShowTextEntry(string title, string initial, System.Action<string> submitted)
    {
        ShowChoices(title, System.Array.Empty<(string, System.Action)>());
        instance.entryText = initial;
        instance.submitText = submitted;
        instance.entryKeyboard = UnityEngine.InputSystem.Keyboard.current;
        if (instance.entryKeyboard != null) instance.entryKeyboard.onTextInput += instance.OnNameCharacter;
    }

    private void OnNameCharacter(char character)
    {
        if (entryText.Length < 20 && !char.IsControl(character)) entryText += character;
    }

    private void StopNameInput()
    {
        if (entryKeyboard != null) entryKeyboard.onTextInput -= OnNameCharacter;
        entryKeyboard = null;
    }

    internal static void ShowChoices(string title, IReadOnlyList<(string Label, System.Action Choose)> options)
    {
        Show(null, string.Empty, null);
        instance.choiceTitle = NpcNames.Localize(title);
        if (options != null)
        {
            var renamed = new List<(string Label, System.Action Choose)>(options.Count);
            foreach (var option in options) renamed.Add((NpcNames.Localize(option.Label), option.Choose));
            options = renamed;
        }
        instance.choiceScroll = Vector2.zero;
        instance.choiceSelection = 0;
        instance.choices = options;
    }

    internal static void ShowServiceChoices(IReadOnlyList<(string Label, System.Action Choose)> options)
    {
        ShowChoices(string.Empty, options);
        instance.serviceChoices = true;
    }

    internal static void ShowServiceNotice(NpcActor keeper, string message) =>
        Show(keeper, keeper?.DisplayName ?? "Clint", new List<NpcDialoguePage> { new(message, 0) });

    private static void Show(NpcActor speakerActor, string name, List<NpcDialoguePage> dialoguePages,
        string openingCue = "dialogueCharacter")
    {
        GameAudio.Play(openingCue);
        if (instance == null)
            instance = new GameObject("NPC Conversation").AddComponent<NpcConversation>();
        instance.actor?.SetTalking(false);
        instance.actor = speakerActor;
        speakerActor?.SetTalking(true);
        instance.speaker = name;
        // Villagers are shown under their new names, in their own lines and anyone else's.
        if (dialoguePages != null)
            dialoguePages = dialoguePages.ConvertAll(page =>
                new NpcDialoguePage(NpcNames.Localize(page.Text), page.PortraitIndex));
        instance.pages = dialoguePages;
        instance.letter = null;
        instance.choices = null;
        instance.serviceChoices = false;
        instance.StopNameInput();
        instance.submitText = null;
        instance.portraitOverride = null;
        instance.pageIndex = 0;
        instance.pageStartedAt = Time.unscaledTime;
        instance.revealAll = false;
        NpcCatalog catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        instance.frameTexture = catalog?.dialogueFrame;
        instance.fontTexture = catalog?.dialogueFont;
        if (instance.toolbar == null)
        {
            instance.toolbar = FindAnyObjectByType<ToolbarUI>();
            instance.toolbarWasActive = instance.toolbar != null && instance.toolbar.gameObject.activeSelf;
            if (instance.toolbarWasActive) instance.toolbar.gameObject.SetActive(false);
        }
        instance.enabled = true;
    }

    public static void AdvanceOrClose()
    {
        if (instance == null || instance.choices != null) return;
        if (instance.letter != null) { Close(); return; }
        if (!instance.revealAll && instance.VisibleCharacterCount < instance.pages[instance.pageIndex].Text.Length)
        {
            instance.revealAll = true;
            return;
        }
        if (instance.pages != null && instance.pageIndex + 1 < instance.pages.Count)
        {
            GameAudio.Play("smallSelect");
            instance.pageIndex++;
            instance.pageStartedAt = Time.unscaledTime;
            instance.revealAll = false;
        }
        else
            Close();
    }

    public static void Close()
    {
        if (instance == null) return;
        var letter = instance.letter;
        instance.letter = null;
        GameAudio.Play(letter != null ? "shwip" : "dialogueCharacterClose");
        InputController.SuppressWorldUseAfterModal();
        instance.actor?.SetTalking(false);
        if (instance.toolbarWasActive && instance.toolbar != null)
            instance.toolbar.gameObject.SetActive(true);
        instance.toolbar = null;
        instance.toolbarWasActive = false;
        instance.StopNameInput();
        instance.enabled = false;
        Closed?.Invoke();
        letter?.Close();
    }

    private void OnDestroy()
    {
        StopNameInput();
        if (toolbarWasActive && toolbar != null) toolbar.gameObject.SetActive(true);
        if (instance == this) instance = null;
    }

    // DialogueBox.update: one more character whenever characterAdvanceTimer (30 ms) runs out, which at
    // 60 frames a second is every second frame: 30 characters a second.
    private int VisibleCharacterCount => revealAll ? pages[pageIndex].Text.Length :
        Mathf.Clamp(Mathf.FloorToInt((Time.unscaledTime - pageStartedAt) * 30f),
            0, pages[pageIndex].Text.Length);
    private int typedCount;

    /// <summary>DialogueBox.update: "dialogueCharacter" per typed character, "dialogueCharacterClose" on the last.</summary>
    private void PlayTypingSounds()
    {
        if (pages == null || pageIndex < 0 || pageIndex >= pages.Count) { typedCount = 0; return; }
        int visible = VisibleCharacterCount, length = pages[pageIndex].Text.Length;
        if (visible > typedCount && !revealAll)
        {
            if (visible == length) GameAudio.Play("dialogueCharacterClose");
            else if (visible > 1) GameAudio.Play("dialogueCharacter");
        }
        typedCount = visible;
    }

    private void Update()
    {
        if (letter == null && !serviceChoices) PlayTypingSounds();
        if (letter != null)
        {
            letter.HandleInput();
            return;
        }
        if (serviceChoices)
        {
            UpdateServiceChoices();
            return;
        }
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard != null)
        {
            if (choices != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) { Close(); return; }
                if (submitText != null)
                {
                    if (keyboard.backspaceKey.wasPressedThisFrame && entryText.Length > 0)
                        entryText = entryText[..^1];
                    if (keyboard.enterKey.wasPressedThisFrame && !string.IsNullOrWhiteSpace(entryText))
                    {
                        var submit = submitText;
                        string name = entryText.Trim();
                        Close();
                        submit(name);
                    }
                }
                else if (choices.Count > 0)
                {
                    if (keyboard.upArrowKey.wasPressedThisFrame)
                        choiceSelection = (choiceSelection + choices.Count - 1) % choices.Count;
                    if (keyboard.downArrowKey.wasPressedThisFrame)
                        choiceSelection = (choiceSelection + 1) % choices.Count;
                    if (keyboard.enterKey.wasPressedThisFrame)
                    {
                        var choose = choices[choiceSelection].Choose;
                        Close();
                        choose();
                    }
                }
                return;
            }
            if (keyboard.enterKey.wasPressedThisFrame ||
                keyboard.escapeKey.wasPressedThisFrame ||
                keyboard.spaceKey.wasPressedThisFrame ||
                keyboard.eKey.wasPressedThisFrame)
            {
                AdvanceOrClose();
            }
        }
    }

    private void OnGUI()
    {
        if (letter != null)
        {
            letter.Draw(fontTexture);
            return;
        }
        if (choices != null)
        {
            if (serviceChoices) DrawServiceChoices();
            else if (submitText != null) DrawNamingMenu();
            else DrawQuestion();
            return;
        }
        if (pages == null || pages.Count == 0) return;

        if (actor == null && string.IsNullOrEmpty(speaker))
        {
            DrawObjectDialogue();
            return;
        }


        // Dialogue box size & position:
        float width = Mathf.Min(Screen.width - 48f, 1160f);
        float height = Mathf.Clamp(Screen.height * 0.38f, 340f, 384f);
        float x = (Screen.width - width) * 0.5f;
        float y = Screen.height - height - 20f;
        var box = new Rect(x, y, width, height);

        // Click to advance or skip typing
        Event e = Event.current;
        if (e != null && e.type == EventType.MouseDown && e.button == 0 && box.Contains(e.mousePosition))
        {
            AdvanceOrClose();
            e.Use();
        }

        // 1. Outer wooden dialogue box with parchment interior & ornate corners
        StardewUiAtlas.DrawStardewDialogueBox(box);

        bool hasPortrait = PlayerPrefs.GetInt("GameMenu.ShowPortraits", 1) != 0 &&
            (actor != null || !string.IsNullOrEmpty(speaker));
        NpcDialoguePage page = pages[pageIndex];

        float textRightEdge;
        if (hasPortrait)
        {
            // Layout offsets for portrait plate and divider
            float num1 = box.x + box.width - 448f + 4f;
            float num2 = box.x + box.width - num1;
            float plateX = num1 - 8f;
            float plateY = box.y;

            // Vertical wood divider between text and portrait
            float divX = num1 - 40f;
            StardewUiAtlas.DrawCursorsSprite(new Rect(divX, box.y, 36f, box.height), StardewUiAtlas.DividerStripeRect);
            StardewUiAtlas.DrawCursorsSprite(new Rect(divX, box.y - 20f, 40f, 28f), StardewUiAtlas.DividerTopCapRect);
            StardewUiAtlas.DrawCursorsSprite(new Rect(divX, box.yMax - 8f, 40f, 32f), StardewUiAtlas.DividerBotCapRect);

            // Portrait backing board (583, 411, 115, 97) at 4x scale = 460 x 388 px
            StardewUiAtlas.DrawCursorsSprite(new Rect(plateX, plateY, 460f, 388f), StardewUiAtlas.PortraitPlateRect);

            // NPC Portrait inside aperture cutout: (num3 + 16, num4 + 24)
            float num3 = num1 + 76f;
            float num4 = box.y + box.height * 0.5f - 148f - 36f;
            Sprite portrait = actor != null ? actor.PortraitFor(page.PortraitIndex) :
                NpcSprites.PortraitFrame(portraitOverride, page.PortraitIndex);
            if (portrait == null && !string.IsNullOrEmpty(speaker))
                portrait = NpcSprites.PortraitFrame(SpeakerPortraitSheet(speaker), page.PortraitIndex);
            if (portrait != null)
            {
                DrawSprite(new Rect(num3 + 16f, num4 + 24f, 256f, 256f), portrait);
            }

            // Friendship Jewel in the slot on bottom right of the portrait aperture
            StardewUiAtlas.DrawCursorsSprite(new Rect(plateX + 372f, plateY + 248f, 44f, 44f), StardewUiAtlas.FriendshipJewelRect);

            // Nameplate text centered in the scroll banner at bottom of plate (num4 + 296 + 16)
            if (!string.IsNullOrEmpty(speaker))
            {
                Color oldC = GUI.color;
                GUI.color = Color.white;
                float nameY = num4 + 312f;
                NpcBitmapText.Draw(fontTexture, new Rect(plateX + 40f, nameY, 380f, 32f), NpcNames.Of(speaker), 3.0f, true);
                GUI.color = oldC;
            }

            textRightEdge = divX - 16f;
        }
        else
        {
            textRightEdge = box.xMax - 48f;
        }

        // Left dialogue text area
        float textX = box.x + 48f;
        float textY = box.y + 44f;
        float textWidth = textRightEdge - textX;
        float textHeight = box.height - 88f;

        Color prevColor = GUI.color;
        GUI.color = Color.white;
        string currentText = page.Text.Substring(0, VisibleCharacterCount);
        var textArea = new Rect(textX, textY, textWidth, textHeight);
        // Draws the spoken text.
        bool drawn = DrawSpriteText(textArea, page.Text, VisibleCharacterCount);
        if (drawn) { /* font sheet */ }
        else if (GameText.CanDraw(page.Text))
            GameText.Draw(textArea, currentText, GameText.Face.Dialogue);
        else
        {
            unicodeDialogue ??= new GUIStyle(GUI.skin.label)
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                fontSize = 32,
                wordWrap = true,
                clipping = TextClipping.Clip,
                normal = { textColor = new Color(0.24f, 0.13f, 0.08f) }
            };
            GUI.Label(textArea, currentText.Replace('^', '\n'), unicodeDialogue);
        }
        GUI.color = prevColor;

        // Prompt / advance icon at bottom-right of left dialogue panel
        if (VisibleCharacterCount >= page.Text.Length)
        {
            if (pageIndex < pages.Count - 1)
            {
                // DialogueBox.setUpNextPageIcon: Cursors (232, 346) 9x9, 6 frames of 90 ms, bobbing 8 px over 1500 ms.
                float t = Time.unscaledTime - pageStartedAt;
                float bounce = Mathf.Sin(t / 1.5f * 2f * Mathf.PI) * 8f;
                Rect arrow = StardewUiAtlas.DialogueNextArrowRect;
                arrow.x += 9f * (Mathf.FloorToInt(t / 0.09f) % 6);
                StardewUiAtlas.DrawCursorsSprite(new Rect(textRightEdge - 52f, box.yMax - 60f + bounce, 36f, 36f), arrow);
            }
            else
            {
                // DialogueBox.setUpCloseDialogueIcon: Cursors (289, 342) 11x12, 11 frames of 80 ms.
                Rect close = StardewUiAtlas.DialogueCloseScrollRect;
                close.x += 11f * (Mathf.FloorToInt((Time.unscaledTime - pageStartedAt) / 0.08f) % 11);
                StardewUiAtlas.DrawCursorsSprite(new Rect(textRightEdge - 56f, box.yMax - 64f, 44f, 48f), close);
            }
        }
    }

    private void UpdateServiceChoices()
    {
        var key = UnityEngine.InputSystem.Keyboard.current;
        var pad = UnityEngine.InputSystem.Gamepad.current;
        if (key?.escapeKey.wasPressedThisFrame == true || pad?.buttonEast.wasPressedThisFrame == true)
        {
            Close();
            return;
        }
        int direction = key?.upArrowKey.wasPressedThisFrame == true || pad?.dpad.up.wasPressedThisFrame == true ? -1 :
            key?.downArrowKey.wasPressedThisFrame == true || pad?.dpad.down.wasPressedThisFrame == true ? 1 : 0;
        if (direction != 0)
        {
            choiceSelection = (choiceSelection + direction + choices.Count) % choices.Count;
            GameAudio.Play("shiny4");
        }
        if (key?.enterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true)
            SelectService(choiceSelection);
    }

    private void DrawServiceChoices()
    {
        GUI.depth = -60;
        const float width = 580f, rowHeight = 54f;
        float height = rowHeight * choices.Count + 20f;
        float scale = Mathf.Min(1f, Mathf.Min(Screen.width / (width + 100f), Screen.height / (height + 100f)));
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - width * scale) * .5f,
            Screen.height - (height + 58f) * scale, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));
        try
        {
            StardewUiAtlas.DrawStardewDialogueBox(new Rect(0f, 0f, width, height));
            for (int i = 0; i < choices.Count; i++)
            {
                Rect row = new(12f, 10f + i * rowHeight, width - 24f, rowHeight);
                bool hover = row.Contains(Event.current.mousePosition);
                if (hover && Event.current.type == EventType.MouseMove) choiceSelection = i;
                if (hover || i == choiceSelection)
                    StardewUiAtlas.DrawTextureBox(row, StardewUiAtlas.Cursors,
                        new Rect(375, 357, 3, 3), Color.white, 4f, false);
                var labelArea = new Rect(row.x + 16f, row.y + 10f, row.width - 32f, 44f);
                if (!DrawSpriteText(labelArea, choices[i].Label))
                    GameText.Draw(labelArea, choices[i].Label, GameText.Face.Dialogue);
                if (GUI.Button(row, GUIContent.none, GUIStyle.none))
                {
                    SelectService(i);
                    return;
                }
            }
        }
        finally { GUI.matrix = previous; }
    }

    private void SelectService(int index)
    {
        var action = choices[index].Choose;
        Close();
        action();
    }

    /// <summary>
    /// DialogueBox for a question (createQuestionDialogue): a 1200-wide box 64 px above the bottom
    /// with the question, then each response; the hovered or selected one sits on the cream
    /// highlight (Cursors 375,357) and the others fade to 60%. A list too tall for the screen keeps
    /// the same box and scrolls (wheel, arrow keys, or the menu scroll arrows beside it).
    /// </summary>
    private Vector2 lastQuestionMouse;
    private static readonly Rect UpArrowSource = new(421, 459, 11, 12), DownArrowSource = new(421, 472, 11, 12);

    private void DrawQuestion()
    {
        // DialogueBox(question): 1200 wide, centred, its bottom 64 px above the screen's. The
        // question is drawn at (x + 8, top + 12) in SpriteText within width - 16; the responses
        // start 48 px below it, each SpriteText height + 16 apart, on the cream highlight at
        // (x + 4, y - 8, width - 8, height + 16); setUpQuestions adds 40 to the total.
        float width = Mathf.Min(1200f, Screen.width - 160f);
        float textWidth = width - 16f;
        float questionHeight = string.IsNullOrEmpty(choiceTitle) ? 0f : MeasureSpriteText(choiceTitle, textWidth);
        var heights = new float[choices.Count];
        float listHeight = 0f;
        for (int i = 0; i < choices.Count; i++)
        {
            heights[i] = MeasureSpriteText(choices[i].Label, textWidth);
            listHeight += heights[i] + 16f;
        }
        float header = questionHeight + 48f;
        float height = Mathf.Min(questionHeight + listHeight + 40f, Screen.height - 160f);
        float viewHeight = height - header + 8f;
        float maxScroll = Mathf.Max(0f, listHeight - viewHeight);

        var box = new Rect(Mathf.Round((Screen.width - width) / 2f), Screen.height - height - 64f, width, height);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        if (questionHeight > 0f) SpriteTextOrFallback(new Rect(box.x + 8f, box.y + 12f, textWidth, questionHeight), choiceTitle, 1f);

        Event input = Event.current;
        if (maxScroll > 0f)
        {
            if (input.type == EventType.ScrollWheel && box.Contains(input.mousePosition))
            {
                choiceScroll.y += input.delta.y * 20f;
                input.Use();
            }
            // A response picked with the keys scrolls into view (choiceScroll.x remembers the last one).
            if (input.type == EventType.Layout && choiceSelection < choices.Count && (int)choiceScroll.x != choiceSelection)
            {
                choiceScroll.x = choiceSelection;
                float top = 0f;
                for (int i = 0; i < choiceSelection; i++) top += heights[i] + 16f;
                if (top < choiceScroll.y) choiceScroll.y = top;
                else if (top + heights[choiceSelection] + 16f > choiceScroll.y + viewHeight)
                    choiceScroll.y = top + heights[choiceSelection] + 16f - viewHeight;
            }
            if (choiceScroll.y > 0f && ArrowButton(new Rect(box.xMax + 48f, box.y, 44f, 48f), UpArrowSource))
                choiceScroll.y -= 64f;
            if (choiceScroll.y < maxScroll && ArrowButton(new Rect(box.xMax + 48f, box.yMax - 48f, 44f, 48f), DownArrowSource))
                choiceScroll.y += 64f;
            choiceScroll.y = Mathf.Clamp(choiceScroll.y, 0f, maxScroll);
        }
        else choiceScroll.y = 0f;

        // The responses are clipped to the box below the question (8 px up for the highlight).
        var view = new Rect(box.x, box.y + header - 8f, width, viewHeight);
        // The mouse picks the response under it once it moves (keys keep working while it is still).
        bool mouseMoved = input.type == EventType.Repaint && input.mousePosition != lastQuestionMouse;
        if (input.type == EventType.Repaint) lastQuestionMouse = input.mousePosition;
        bool mouseInView = view.Contains(input.mousePosition);
        System.Action selected = null;
        GUI.BeginGroup(view);
        float y = 8f - choiceScroll.y;
        for (int i = 0; i < choices.Count; i++)
        {
            var row = new Rect(4f, y - 8f, width - 8f, heights[i] + 16f);
            if (row.yMax > 0f && row.y < viewHeight)
            {
                if (mouseMoved && mouseInView && row.Contains(input.mousePosition))
                    choiceScroll.x = choiceSelection = i;
                if (i == choiceSelection)
                    StardewUiAtlas.DrawTextureBox(row, StardewUiAtlas.Cursors, new Rect(375, 357, 3, 3), Color.white, 4f, false);
                SpriteTextOrFallback(new Rect(8f, y, width, heights[i]), choices[i].Label, i == choiceSelection ? 1f : 0.6f);
                if (input.type == EventType.MouseDown && input.button == 0 && mouseInView && row.Contains(input.mousePosition))
                {
                    choiceSelection = i;
                    selected = choices[i].Choose;
                    input.Use();
                }
            }
            y += heights[i] + 16f;
        }
        GUI.EndGroup();
        if (selected == null) return;
        Close();
        selected();
    }

    /// <summary>SpriteText.getHeightOfString, or the dialogue font's for text it cannot draw.</summary>
    private float MeasureSpriteText(string text, float width)
    {
        if (fontTexture == null) fontTexture = Resources.Load<NpcCatalog>("NpcCatalog")?.dialogueFont;
        return NpcBitmapText.CanDraw(fontTexture, text)
            ? NpcBitmapText.MeasureWrappedHeight(text, width, NpcBitmapText.DefaultScale)
            : Mathf.Max(GameText.LineHeight(GameText.Face.Dialogue), GameText.MeasureHeight(text, width, GameText.Face.Dialogue));
    }

    /// <summary>SpriteText.drawString with alpha; the dialogue font for text it cannot draw.</summary>
    private void SpriteTextOrFallback(Rect area, string text, float alpha)
    {
        Color previous = GUI.color;
        GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * alpha);
        if (!DrawSpriteText(area, text))
            GameText.Draw(area, text, GameText.Face.Dialogue,
                new Color(GameText.TextColor.r, GameText.TextColor.g, GameText.TextColor.b, alpha));
        GUI.color = previous;
    }

    /// <summary>IClickableMenu's scroll arrows (Cursors 421,459 up / 421,472 down at 4x).</summary>
    private static bool ArrowButton(Rect rect, Rect source)
    {
        Event current = Event.current;
        bool hover = rect.Contains(current.mousePosition);
        StardewUiAtlas.DrawCursorsSprite(hover ? new Rect(rect.center - rect.size * .55f, rect.size * 1.1f) : rect, source);
        if (!hover || current.type != EventType.MouseDown || current.button != 0) return false;
        current.Use();
        GameAudio.Play("shwip");
        return true;
    }

    /// <summary>
    /// NamingMenu.draw: the screen dimmed to 75% black, the title on a scroll 128 px above the
    /// centre, the text box (a dialogue box around TextBox at centre-192, 256 wide), the OK button
    /// (Cursors tile 46) and the dice (381, 361) that rolls Dialogue.randomName.
    /// </summary>
    private void DrawNamingMenu()
    {
        Event current = Event.current;
        float cx = Mathf.Round(Screen.width / 2f), cy = Mathf.Round(Screen.height / 2f);
        if (current.type == EventType.Repaint)
        {
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }
        NightResultsMenu.ScrollText(choiceTitle, cx, cy - 128f);

        float boxX = cx - 192f, boxY = cy;
        NamingWidgets.DrawTextBox(boxX, boxY, entryText);
        if (NamingWidgets.OkButton(boxX, boxY) && !string.IsNullOrWhiteSpace(entryText))
        {
            GameAudio.Play("smallSelect");
            var submit = submitText;
            string name = entryText.Trim();
            Close();
            submit(name);
        }
        else if (NamingWidgets.DiceButton(boxX, boxY)) entryText = RandomName.Next();
    }

    private void DrawObjectDialogue()
    {
        // Computes width and height, then
        // anchors the result 64 px above the viewport bottom. TV broadcasts
        // and locked-door notices use this form, with no portrait plate.
        NpcDialoguePage page = pages[pageIndex];
        string[] lines = page.Text.Replace('^', '\n').Split('\n');
        float measured = 0f;
        foreach (string line in lines)
            measured = Mathf.Max(measured, NpcBitmapText.GetStringWidth(line));
        // DialogueBox(string): width = SpriteText width + 64 (at most 1240), height = SpriteText
        // height within width - 20, plus 4.
        float width = Mathf.Min(measured + 64f, Mathf.Min(1240f, Screen.width - 112f));
        float height = MeasureSpriteText(page.Text, width - 20f) + 4f;
        Rect box = new(Mathf.Round((Screen.width - width) * 0.5f),
            Screen.height - height - 64f, width, height);

        Event current = Event.current;
        if (current != null && current.type == EventType.MouseDown &&
            (current.button == 0 || current.button == 1))
        {
            AdvanceOrClose();
            current.Use();
        }
        StardewUiAtlas.DrawStardewDialogueBox(box);
        // SpriteText.drawString at (x + 8, y + 8) within the box width.
        var noticeArea = new Rect(box.x + 8f, box.y + 8f, box.width - 20f, box.height);
        if (!DrawSpriteText(noticeArea, page.Text, VisibleCharacterCount))
            GameText.Draw(noticeArea, page.Text.Substring(0, VisibleCharacterCount), GameText.Face.Dialogue);
        if (VisibleCharacterCount >= page.Text.Length)
            // setUpCloseDialogueIcon: Cursors (289, 342, 11x12) at 4x, at (x + w - 40, y + h - 44),
            // looping through 11 frames of 80 ms.
            StardewUiAtlas.DrawCursorsSprite(
                new Rect(box.xMax - 40f, box.yMax - 44f, 44f, 48f),
                new Rect(289 + 11 * (Mathf.FloorToInt(Time.unscaledTime / 0.08f) % 11), 342, 11, 12));
    }

    /// <summary>
    /// Draws with the font sheet (plus its Vietnamese supplement).
    /// Returns false when the sheet is missing or lacks a character, so callers can fall back.
    /// </summary>
    private bool DrawSpriteText(Rect area, string text, int visibleCount = int.MaxValue)
    {
        if (fontTexture == null) fontTexture = Resources.Load<NpcCatalog>("NpcCatalog")?.dialogueFont;
        if (string.IsNullOrEmpty(text) || !NpcBitmapText.CanDraw(fontTexture, text)) return false;
        NpcBitmapText.Draw(fontTexture, area, text, NpcBitmapText.DefaultScale, visibleCount: visibleCount);
        return true;
    }

    private static void DrawSprite(Rect destination, Sprite sprite)
    {
        if (sprite == null) return;
        Rect source = sprite.textureRect;
        Texture2D texture = sprite.texture;
        var uv = new Rect(source.x / texture.width, source.y / texture.height,
            source.width / texture.width, source.height / texture.height);
        GUI.DrawTextureWithTexCoords(destination, texture, uv);
    }
}
