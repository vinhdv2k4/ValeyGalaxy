using UIText = UnityEngine.UI.Text;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Controls the authored startup, account and character prefabs.</summary>
public sealed class StartupMenuFlow : MonoBehaviour
{
    [Header("Game API")]
    public string apiBaseUrl = "http://127.0.0.1:5055";

    private enum Page { TitleScreen, Menu, Auth, Sliding, CharacterCreation, SavedGames, OpeningCutscene, EnteringGame }
    private static readonly string[] TitleButtonNames = { "ButtonNew", "ButtonLoad", "ButtonCoop", "ButtonExit" };
    // The developer splash plays once per launch; later visits skip to the title rise.
    private static bool splashShown;
    private Page page;
    private bool titleMouseReady;
    private bool registering;
    private StartupApiClient accounts;
    private bool requestBusy;

    private StartupTitleScene title;
    private RectTransform canvas;
    private Image curtain;
    private StartupIntroScript introScript;
    // The part (grandpa story or bus ride) that Escape currently skips.
    private CancellationTokenSource openingPart;
    private Button newButton;
    private Button loadButton;
    private Button loginButton;
    private Button registerButton;
    private UIText accountStatus;
    private UIText loginButtonText;
    private GameObject authPanel;
    private RectTransform authCard;
    private InputField userInput;
    private InputField emailInput;
    private InputField passwordInput;
    private InputField confirmInput;
    private Button authSubmitButton;
    private UIText authTitle;
    private UIText authMessage;
    private UIText authSubmitText;

    // The IMGUI menus of the title screen.
    private StartupCharacterScreen creator;
    private StartupLoadScreen saves;
    private readonly TitleSign[] signs = new TitleSign[TitleButtonNames.Length];
    private readonly MenuComponent muteButton = new(new Rect(16f, 16f, 36f, 36f), new Rect(128, 384, 9, 9)),
        windowButton = new(default, new Rect(146, 384, 9, 9));
    private readonly MenuTicks overlayClock = new();
    private float quitTimer;

    /// <summary>The first line of server-url.txt beside the game's .exe, or null.</summary>
    private static string ReadServerUrlFile()
    {
        try
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath) ?? "", "server-url.txt");
            if (!System.IO.File.Exists(path)) return null;
            foreach (string line in System.IO.File.ReadAllLines(path))
                if (!string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith("#")) return line.Trim();
        }
        catch (System.Exception error) { Debug.LogWarning("server-url.txt: " + error.Message); }
        return null;
    }

    private void Awake()
    {
        bool developmentOverrides = Application.isEditor || Debug.isDebugBuild;
        HudCanvas.AtTitle = true;
        apiBaseUrl = StartupApiUrl.Resolve(apiBaseUrl, PlayerPrefs.GetString("ServerApiUrl", ""),
            System.Environment.GetCommandLineArgs(), developmentOverrides, ReadServerUrlFile());
        if (developmentOverrides) PlayerPrefs.SetString("ServerApiUrl", apiBaseUrl);
        else PlayerPrefs.DeleteKey("ServerApiUrl");
        PlayerPrefs.Save();
        accounts = new StartupApiClient(apiBaseUrl);
        introScript = StartupIntroScript.Load();
        canvas = Find<RectTransform>("Canvas");
        // The old static backdrop is replaced by the layered title scene.
        foreach (string legacy in new[] { "Sky", "Valley", "CloudLarge", "CloudSmall", "BirdA", "BirdB", "TitleLogo" })
            transform.Find("Canvas/" + legacy)?.gameObject.SetActive(false);
        title = new StartupTitleScene(canvas, !splashShown);
        splashShown = true;

        var curtainRect = (RectTransform)new GameObject("Opening Curtain", typeof(RectTransform)).transform;
        curtainRect.SetParent(canvas, false);
        curtainRect.anchorMin = Vector2.zero;
        curtainRect.anchorMax = Vector2.one;
        curtainRect.sizeDelta = Vector2.zero;
        curtain = curtainRect.gameObject.AddComponent<Image>();
        curtain.color = Color.clear;
        curtain.raycastTarget = false;

        newButton = Find<Button>("Canvas/ButtonNew");
        loadButton = Find<Button>("Canvas/ButtonLoad");
        loginButton = Find<Button>("Canvas/ButtonLogin");
        registerButton = Find<Button>("Canvas/ButtonRegister");
        loginButtonText = Find<UIText>("Canvas/ButtonLogin/Label");
        accountStatus = Find<UIText>("Canvas/AccountStatus");
        authPanel = transform.Find("Canvas/AuthPanel").gameObject;
        authCard = Find<RectTransform>("Canvas/AuthPanel/Card");
        userInput = Find<InputField>("Canvas/AuthPanel/Card/UsernameInput");
        emailInput = Find<InputField>("Canvas/AuthPanel/Card/EmailInput");
        passwordInput = Find<InputField>("Canvas/AuthPanel/Card/PasswordInput");
        confirmInput = Find<InputField>("Canvas/AuthPanel/Card/ConfirmInput");
        authSubmitButton = Find<Button>("Canvas/AuthPanel/Card/Submit");
        authTitle = Find<UIText>("Canvas/AuthPanel/Card/Title");
        authMessage = Find<UIText>("Canvas/AuthPanel/Card/Message");
        authSubmitText = Find<UIText>("Canvas/AuthPanel/Card/Submit/Label");
        TranslatePrefabTexts();
        // Beside the mute button.
        accountStatus.rectTransform.anchoredPosition += new Vector2(28f, 0f);
        for (int i = 0; i < signs.Length; i++) signs[i] = new TitleSign(Find<Button>("Canvas/" + TitleButtonNames[i]), i);
        creator = gameObject.AddComponent<StartupCharacterScreen>();
        creator.Left = BackToTitle;
        creator.Confirmed = CreateFarmer;
        saves = gameObject.AddComponent<StartupLoadScreen>();
        saves.Left = BackToTitle;
        saves.Chosen = () =>
        {
            curtain.color = Color.black;
            BeginLeaving();
        };

        newButton.onClick.AddListener(OpenNewGame);
        loadButton.onClick.AddListener(LoadGame);
        Find<Button>("Canvas/ButtonCoop").interactable = false;
        Find<Button>("Canvas/ButtonExit").onClick.AddListener(ExitGame);
        loginButton.onClick.AddListener(() => { if (accounts.IsSignedIn) Logout(); else ShowAuth(false); });
        registerButton.onClick.AddListener(() => ShowAuth(true));
        authSubmitButton.onClick.AddListener(SubmitAuth);
        Find<Button>("Canvas/AuthPanel/Card/Back").onClick.AddListener(ShowMenu);
        Find<Button>("Canvas/AuthPanel/Card/Switch").onClick.AddListener(() => ShowAuth(!registering));

        authPanel.SetActive(false);
        BeginTitleScreen();
        StartCoroutine(MonitorServer());
    }

    /// <summary>
    /// The startup prefabs still hold their first English labels; the player sees Vietnamese.
    /// Set here instead of in the prefab YAML. The labels use the built-in dynamic font, which
    /// has the Vietnamese glyphs.
    /// </summary>
    private void TranslatePrefabTexts()
    {
        SetLabel("Canvas/ButtonLogin/Label", "ĐĂNG NHẬP");
        SetLabel("Canvas/ButtonRegister/Label", "ĐĂNG KÝ");
        SetLabel("Canvas/AccountStatus", "Tài khoản: khách");
        SetLabel("Canvas/AuthPanel/Card/Switch/Label", "ĐĂNG NHẬP / ĐĂNG KÝ");
        SetPlaceholder(passwordInput, "Mật khẩu");
        SetPlaceholder(emailInput, "Địa chỉ email");
        SetPlaceholder(confirmInput, "Nhập lại mật khẩu");
        SetPlaceholder(userInput, "Tên đăng nhập hoặc email");
    }

    private void SetLabel(string path, string value)
    {
        var label = transform.Find(path)?.GetComponent<UIText>();
        if (label != null) label.text = value;
    }

    private static void SetPlaceholder(InputField input, string value)
    {
        if (input != null && input.placeholder is UIText placeholder) placeholder.text = value;
    }

    private T Find<T>(string path) where T : Component
    {
        Transform found = transform.Find(path);
        if (found == null) throw new MissingReferenceException("Startup prefab is missing " + path);
        T component = found.GetComponent<T>();
        if (component == null) throw new MissingReferenceException("Startup prefab component missing: " + path);
        return component;
    }

    private void Start()
    {
        // GameAudio starts MainTheme when the menu scene loads; keep the splash silent
        // until the logo fades out.
        if (title.SplashVisible) GameAudio.PlayMusic(null);
    }

    private bool showingWait;

    private void Update()
    {
        // Hourglass while the server answers (login, farm load) and while the game is entered.
        bool waiting = requestBusy || page == Page.EnteringGame;
        if (waiting != showingWait) StardewCursorManager.SetWait(showingWait = waiting);
        if (quitTimer > 0f && (quitTimer -= Time.unscaledDeltaTime) <= 0f) Quit();
        if (page != Page.OpeningCutscene)
        {
            if (page == Page.TitleScreen) HandleTitleInput();
            if (Mouse.current != null) title.MoveMouse(Mouse.current.position.ReadValue());
            title.Tick(Time.unscaledDeltaTime);
            foreach (TitleSign sign in signs) sign.Place(title, page == Page.Menu, Time.unscaledDeltaTime * 60f);
        }
        if (page == Page.TitleScreen)
        {
            RevealTitleButtons(title.ButtonsToShow);
            if (title.IntroFinished) ShowMenu();
        }
        else if (page == Page.Menu)
        {
            // The sign's own surprises, wherever no button is.
            var mouse = Mouse.current;
            if (mouse?.leftButton.wasPressedThisFrame == true && !OverCornerButton(mouse.position.ReadValue()) &&
                EventSystem.current?.IsPointerOverGameObject() != true) title.Click(mouse.position.ReadValue());
        }
        else if (page == Page.OpeningCutscene && StartupIntroScript.SkipPressed && openingPart != null &&
                 !openingPart.IsCancellationRequested)
        {
            GameAudio.Play("bigDeSelect");
            openingPart.Cancel();
        }
    }

    private void HandleTitleInput()
    {
        // Ignore the click that started Play mode in the editor.
        var mouse = Mouse.current;
        if (mouse != null && !mouse.leftButton.isPressed) titleMouseReady = true;
        if (titleMouseReady && mouse?.leftButton.wasPressedThisFrame == true && !OverCornerButton(mouse.position.ReadValue()))
            title.Click(mouse.position.ReadValue());

        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        if (keyboard?.escapeKey.wasPressedThisFrame == true || gamepad?.startButton.wasPressedThisFrame == true)
            title.Cancel(true);
        else if (keyboard?.bKey.wasPressedThisFrame == true || keyboard?.spaceKey.wasPressedThisFrame == true ||
                 gamepad?.buttonEast.wasPressedThisFrame == true)
            title.Cancel(false);
    }

    private void RevealTitleButtons(int count)
    {
        for (int i = 0; i < TitleButtonNames.Length; i++)
        {
            var button = Find<Button>("Canvas/" + TitleButtonNames[i]);
            if (button.gameObject.activeSelf != i < count) button.gameObject.SetActive(i < count);
            button.enabled = false;
        }
    }

    private void BeginTitleScreen()
    {
        page = Page.TitleScreen;
        titleMouseReady = false;
        curtain.color = Color.clear;
        curtain.transform.SetAsLastSibling();
        authPanel.SetActive(false);
        SetMainButtons(false);
    }

    private void ShowMenu()
    {
        creator.Close();
        saves.Close();
        page = Page.Menu;
        title.SnapToMenu();
        title.CloudAlpha = 1f;
        curtain.color = Color.clear;
        authPanel.SetActive(false);
        SetMainButtons(true);
        RefreshAccountState();
    }

    private void SetMainButtons(bool visible)
    {
        string[] names = { "ButtonNew", "ButtonLoad", "ButtonCoop", "ButtonExit",
                           "ButtonLogin", "ButtonRegister", "AccountStatus" };
        foreach (string name in names)
        {
            Transform item = transform.Find("Canvas/" + name);
            item.gameObject.SetActive(visible);
            if (item.TryGetComponent(out Button button)) button.enabled = true;
        }
    }

    private void RefreshAccountState()
    {
        string connection = accounts.IsServerConnected
            ? (accounts.IsSignedIn ? "Đã kết nối | " + accounts.OnlinePlayers + " người đang chơi" : "Máy chủ đang hoạt động")
            : (accounts.ConnectionError == StartupApiClient.SessionExpiredMessage
                ? "Phiên đăng nhập đã hết hạn" : "Không kết nối được máy chủ");
        accountStatus.text = (accounts.IsSignedIn ? "Tài khoản: " + accounts.UserName : "Tài khoản: khách")
            + "\n" + connection;
        loginButtonText.text = accounts.IsSignedIn ? "ĐĂNG XUẤT" : "ĐĂNG NHẬP";
        registerButton.gameObject.SetActive(!accounts.IsSignedIn);
        newButton.interactable = !accounts.IsSignedIn || accounts.Farmer == null;
        loadButton.interactable = !accounts.IsSignedIn || accounts.IsServerConnected;
    }

    private IEnumerator MonitorServer()
    {
        while (true)
        {
            yield return accounts.Probe(_ => { if (page == Page.Menu) RefreshAccountState(); });
            yield return new WaitForSecondsRealtime(15f);
        }
    }

    private void OpenNewGame()
    {
        if (!accounts.IsSignedIn) { ShowAuth(false); return; }
        if (requestBusy) return;
        requestBusy = true;
        StartCoroutine(RefreshBeforeNewGame());
    }

    private IEnumerator RefreshBeforeNewGame()
    {
        string error = null;
        yield return accounts.RefreshAccount(result => error = result);
        requestBusy = false;
        if (!string.IsNullOrEmpty(error))
        {
            RefreshAccountState();
            accountStatus.text = error;
            yield break;
        }
        if (accounts.Farmer == null) ShowCharacter();
        else ShowMenu();
    }

    private void LoadGame()
    {
        if (!accounts.IsSignedIn) { ShowAuth(false); return; }
        if (page != Page.Menu || requestBusy) return;
        LeaveTitle(true, () =>
        {
            page = Page.SavedGames;
            GameAudio.PlayMusic("title_night");
            saves.Open(accounts.Farmer);
            if (accounts.Farmer != null) StartCoroutine(accounts.LoadGameState((state, error) => saves.Show(state, error)));
        });
    }

    /// <summary>TitleMenu.performButtonAction: the title slides away before the next menu opens.</summary>
    private void LeaveTitle(bool toLoad, System.Action opened)
    {
        page = Page.Sliding;
        authPanel.SetActive(false);
        foreach (string name in new[] { "ButtonLogin", "ButtonRegister", "AccountStatus" }) transform.Find("Canvas/" + name).gameObject.SetActive(false);
        foreach (TitleSign sign in signs) sign.Show();
        title.SlideOut(toLoad, opened);
    }

    /// <summary>TitleMenu.backButtonPressed.</summary>
    private void BackToTitle()
    {
        if (requestBusy || page is not (Page.CharacterCreation or Page.SavedGames)) return;
        page = Page.Sliding;
        GameAudio.Play("bigDeSelect");
        creator.Close();
        saves.Close();
        GameAudio.PlayMusic("spring_day_ambient");
        foreach (TitleSign sign in signs) sign.Show();
        title.SlideBack(ShowMenu);
    }

    private void ShowAuth(bool register)
    {
        page = Page.Auth;
        registering = register;
        authPanel.SetActive(true);
        SetMainButtons(false);
        authTitle.text = register ? "TẠO TÀI KHOẢN" : "ĐĂNG NHẬP";
        authSubmitText.text = register ? "ĐĂNG KÝ" : "ĐĂNG NHẬP";
        authMessage.text = register ? "Hãy dùng email hợp lệ và mật khẩu mạnh." : "Đăng nhập bằng tên đăng nhập hoặc email.";
        emailInput.gameObject.SetActive(register);
        confirmInput.gameObject.SetActive(register);
        authCard.sizeDelta = new Vector2(520f, register ? 520f : 390f);
        AuthPosition("Title", register ? 211f : 147f);
        AuthPosition("Back", register ? 218f : 157f);
        AuthPosition("UsernameInput", register ? 138f : 76f);
        AuthPosition("PasswordInput", register ? 22f : 19f);
        AuthPosition("Message", register ? -98f : -43f);
        AuthPosition("Submit", register ? -157f : -103f);
        AuthPosition("Switch", register ? -220f : -157f);
        userInput.placeholder.GetComponent<UIText>().text = register ? "Tên đăng nhập" : "Tên đăng nhập hoặc email";
        passwordInput.text = string.Empty;
        confirmInput.text = string.Empty;
        userInput.Select();
    }

    private void AuthPosition(string name, float y)
    {
        var rect = Find<RectTransform>("Canvas/AuthPanel/Card/" + name);
        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
    }

    private void SubmitAuth()
    {
        if (requestBusy) return;
        requestBusy = true;
        authSubmitButton.interactable = false;
        authMessage.text = "Đang kết nối...";
        string user = userInput.text.Trim();
        string email = emailInput.text.Trim();
        string password = passwordInput.text;
        string confirm = confirmInput.text;
        StartCoroutine(registering
            ? accounts.Register(user, email, password, confirm, AuthComplete)
            : accounts.Login(user, password, AuthComplete));
    }

    private void AuthComplete(string error)
    {
        requestBusy = false;
        authSubmitButton.interactable = true;
        passwordInput.text = string.Empty;
        confirmInput.text = string.Empty;
        if (!string.IsNullOrEmpty(error)) { authMessage.text = error; return; }
        requestBusy = true;
        StartCoroutine(CompleteAuthConnection());
    }

    private IEnumerator CompleteAuthConnection()
    {
        string accountError = null;
        yield return accounts.RefreshAccount(error => accountError = error);
        if (!string.IsNullOrEmpty(accountError))
        {
            requestBusy = false;
            authMessage.text = accountError;
            yield break;
        }
        yield return accounts.Probe(error =>
        {
            requestBusy = false;
            if (!string.IsNullOrEmpty(error)) { ShowMenu(); return; }
            if (accounts.Farmer == null) ShowCharacter();
            else ShowMenu();
        });
    }

    private void Logout()
    {
        StartCoroutine(accounts.Logout(RefreshAccountState));
    }

    private void ShowCharacter()
    {
        if (accounts.Farmer != null) { ShowMenu(); return; }
        LeaveTitle(false, () =>
        {
            page = Page.CharacterCreation;
            GameAudio.Play("select");
            GameAudio.PlayMusic("CloudCountry");
            creator.Open();
        });
    }

    private void CreateFarmer(CreatedFarmer farmer)
    {
        if (accounts.Farmer != null) { BeginLeaving(); return; }
        if (requestBusy) return;
        requestBusy = creator.Busy = true;
        creator.Message = "Đang lưu nông dân...";
        StartCoroutine(accounts.SaveFarmer(farmer, error =>
        {
            requestBusy = creator.Busy = false;
            if (string.IsNullOrEmpty(error)) { BeginLeaving(); return; }
            if (ApiErrorCodes.Is(error, ApiErrorCodes.FarmerExists))
            {
                requestBusy = creator.Busy = true;
                creator.Message = "Đang tải nông dân của bạn...";
                StartCoroutine(LoadExistingFarmerAfterConflict());
                return;
            }
            if (ApiErrorCodes.Is(error, ApiErrorCodes.FarmerNameTaken)) creator.MarkNameTaken(farmer.name);
            creator.Message = error;
            GameAudio.Play("cancel");
        }));
    }

    private IEnumerator LoadExistingFarmerAfterConflict()
    {
        string error = null;
        yield return accounts.RefreshAccount(result => error = result);
        requestBusy = creator.Busy = false;
        if (string.IsNullOrEmpty(error) && accounts.Farmer != null) BeginLeaving();
        else creator.Message = error ?? "Không tải được nông dân của tài khoản này.";
    }

    private void BeginLeaving()
    {
        if (page is Page.EnteringGame or Page.OpeningCutscene) return;
        page = Page.EnteringGame;
        creator.Close();
        saves.Close();
        authPanel.SetActive(false);
        SetMainButtons(false);
        StartCoroutine(PrepareGame());
    }

    private IEnumerator PrepareGame()
    {
        CreatedFarmer farmer = accounts.Farmer;
        var opening = FarmerIntroMode.ExistingSave;
        // Loaded for every farmer so the game scene starts with the saved session (time,
        // place, energy) instead of showing 6:00 until the state arrives.
        OnlineGameSnapshot snapshot = null;
        string loadError = null;
        yield return accounts.LoadGameState((state, failure) => { snapshot = state; loadError = failure; });
        if (snapshot == null)
        {
            GameAudio.PlayMusic("spring_day_ambient");
            ShowMenu();
            accountStatus.text = loadError ?? "Không tải được nông trại của bạn.";
            yield break;
        }
        if (farmer.introMode != FarmerIntroMode.ExistingSave && snapshot.gameDay == 1 &&
            snapshot.milestones?.HasSeen(StartupSession.ArrivalEventId) != true)
            opening = farmer.introMode;

        curtain.transform.SetAsLastSibling();
        var transition = new StartupIntroPresentation(canvas, curtain, introScript, destroyCancellationToken);
        // GrandpaStory: no music, and backgroundFade takes its time.
        bool watches = opening == FarmerIntroMode.Watch;
        if (watches) GameAudio.PlayMusic(null);
        Task fade = transition.FadeToBlack(progress => title.CloudAlpha = 1f - progress, watches);
        yield return new WaitUntil(() => fade.IsCompleted);
        if (opening == FarmerIntroMode.Watch)
        {
            page = Page.OpeningCutscene;
            Task story = PlayOpening(farmer, destroyCancellationToken);
            yield return new WaitUntil(() => story.IsCompleted);
            page = Page.EnteringGame;
            if (story.IsCanceled) yield break;
            if (story.IsFaulted)
            {
                Debug.LogException(story.Exception.GetBaseException());
                curtain.color = Color.clear;
                GameAudio.PlayMusic("MainTheme");
                ShowMenu();
                accountStatus.text = "Không phát được đoạn mở đầu. Hãy tải nông dân để thử lại.";
                yield break;
            }
        }

        curtain.color = Color.black;
        // "Loading..." on the dark screen until the farm is ready.
        GameLoadingScreen.Show();
        StartupSession.EnterGame(farmer, accounts, opening, snapshot);
    }

    private async Task PlayOpening(CreatedFarmer farmer, CancellationToken token)
    {
        // Escape skips only the current part: the bus ride still plays after the grandpa story,
        // and Robin's welcome still plays after the bus.
        await PlayOpeningPart(token, part =>
            new StartupIntroPresentation(canvas, curtain, introScript, part).PlayGrandpaAsync(farmer));
        await PlayOpeningPart(token, part =>
            new StartupIntroPresentation(canvas, curtain, introScript, part).PlayBusAsync());
    }

    private async Task PlayOpeningPart(CancellationToken token, System.Func<CancellationToken, Task> play)
    {
        token.ThrowIfCancellationRequested();
        using var part = CancellationTokenSource.CreateLinkedTokenSource(token);
        openingPart = part;
        try { await play(part.Token); }
        catch (System.OperationCanceledException) when (!token.IsCancellationRequested) { }
        finally { openingPart = null; }
    }

    /// <summary>TitleMenu's quitTimer: half a second of fading, without music.</summary>
    private void ExitGame()
    {
        if (quitTimer > 0f) return;
        GameAudio.PlayMusic(null);
        quitTimer = 0.5f;
        foreach (TitleSign sign in signs) sign.Button.enabled = false;
    }

    private void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private bool OverCornerButton(Vector2 screen)
    {
        var at = new Vector2(screen.x, Screen.height - screen.y) / HudCanvas.Scale;
        return muteButton.Contains(at) || windowButton.Contains(at);
    }

    /// <summary>What TitleMenu.draw puts over everything: the music and window buttons, the loading scroll and the quit fade.</summary>
    private void OnGUI()
    {
        if (page is Page.OpeningCutscene or Page.EnteringGame) return;
        Matrix4x4 previous = HudCanvas.Begin(-70);
        if (page == Page.Sliding && title.SlidingOut) SpriteText.DrawScroll("Đang tải...", 84f, HudCanvas.Height - 64f);
        if (quitTimer > 0f) StardewUiAtlas.DrawFade(1f - quitTimer / 0.5f);
        windowButton.Bounds = new Rect(HudCanvas.Width - 52f, 16f, 36f, 36f);
        windowButton.Source.x = Screen.fullScreenMode == FullScreenMode.Windowed ? 146f : 155f;
        muteButton.Source.x = GameAudio.GetChannelVolume(GameAudio.Channel.Music) > 0f ? 128f : 137f;
        muteButton.Hover(Event.current.mousePosition, overlayClock.Next());
        muteButton.Draw();
        windowButton.Draw();
        if (muteButton.Clicked())
        {
            // Utility.toggleMuteMusic.
            float volume = GameAudio.GetChannelVolume(GameAudio.Channel.Music) > 0f ? 0f : 0.75f;
            GameAudio.SetChannelVolume(GameAudio.Channel.Music, volume);
            GameAudio.SetChannelVolume(GameAudio.Channel.Ambient, volume);
            PlayerPrefs.Save();
            GameAudio.Play("drumkit6");
        }
        else if (windowButton.Clicked())
        {
            GameMenuPagesUI.SetWindow(Screen.fullScreenMode == FullScreenMode.Windowed ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
            GameAudio.Play("drumkit6");
        }
        HudCanvas.End(previous);
    }

    private void OnDestroy()
    {
        if (showingWait) StardewCursorManager.SetWait(false);
        HudCanvas.AtTitle = false;
        title?.Dispose();
    }
}
