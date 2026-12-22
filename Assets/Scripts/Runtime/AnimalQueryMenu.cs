using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// AnimalQueryMenu for an animal already petted today, 384 x 512 in the middle of the screen: its name in a
/// text box (not the pig), age, parent, hearts and mood, and beside it the buttons to move it to another
/// house, sell it (with a question), let it have babies, and OK. The name is taken on closing.
/// </summary>
internal sealed class AnimalQueryMenu : MonoBehaviour
{
    private static readonly Rect OkSource = new(128, 256, 64, 64), NoSource = new(192, 256, 64, 64);
    private static AnimalQueryMenu instance;

    // Every place from the menu's own corner.
    private readonly MenuComponent moveHome = new(new Rect(388f, 216f, 64f, 64f), new Rect(16, 384, 16, 16));
    private readonly MenuComponent sell = new(new Rect(388f, 280f, 64f, 64f), new Rect(0, 384, 16, 16));
    private readonly MenuComponent reproduction = new(new Rect(400f, 352f, 36f, 36f), new Rect(128, 393, 9, 9));
    private readonly MenuComponent ok = new(new Rect(388f, 408f, 64f, 64f), OkSource, 1f);
    private readonly MenuComponent yes = new(new Rect(124f, 224f, 64f, 64f), OkSource, 1f);
    private readonly MenuComponent no = new(new Rect(196f, 224f, 64f, 64f), NoSource, 1f);
    private readonly MenuTicks clock = new();
    private FarmAnimalActor actor;
    private OnlineRanchAnimal animal;
    private RanchOfferView species;
    private OnlineGameState online;
    private string typed;
    private bool nameSelected, confirmingSell, busy;
    private int openedFrame;

    internal static bool IsOpen => instance != null && instance.enabled;
    private bool HasNameBox => species.harvest != "dig";
    private bool CanBreed => animal.age >= species.mature && species.kind == "Barn" && species.id != "ostrich";

    internal static void Open(FarmAnimalActor actor, OnlineRanchAnimal animal, RanchOfferView species, OnlineGameState online)
    {
        if (animal == null || species == null || online == null) return;
        if (instance == null)
        {
            var host = new GameObject("AnimalQueryMenu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<AnimalQueryMenu>();
        }
        instance.actor = actor;
        instance.animal = animal;
        instance.species = species;
        instance.online = online;
        instance.typed = animal.name;
        instance.nameSelected = instance.confirmingSell = instance.busy = false;
        instance.openedFrame = Time.frameCount;
        instance.enabled = true;
        InputController.SuppressWorldUseAfterModal();
        if (actor != null && LocationManager.LocalFarmerComponent<CharacterMotor>() is { } farmer)
            farmer.FaceTowards(actor.Bounds.center - farmer.transform.position);
        FarmAnimalActor.PlaySpeciesSound(species.id);
    }

    internal static void Close()
    {
        if (!IsOpen) return;
        instance.enabled = false;
        InputController.SuppressWorldUseAfterModal();
    }

    /// <summary>The name typed is kept when there is one and no other animal has it; else the old one stays.</summary>
    private void Leave()
    {
        GameAudio.Play("smallSelect");
        Close();
        string name = typed?.Trim() ?? "";
        if (HasNameBox && name.Length > 0 && name != animal.name) online.RenameRanchAnimal(animal.id, name, _ => { });
    }

    private void Update()
    {
        animal = FarmRanchView.Latest(animal.id) ?? animal;
        if (busy || nameSelected || Time.frameCount == openedFrame) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) ||
            Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            Leave();
    }

    private void OnGUI()
    {
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            Matrix4x4 screen = GUI.matrix;
            StardewUiAtlas.DrawFade(0.75f);
            GUI.matrix = screen * Matrix4x4.Translate(new Vector2((int)HudCanvas.Width / 2 - 192, (int)HudCanvas.Height / 2 - 256));
            if (!busy && Time.frameCount != openedFrame && HandleClick()) return;
            if (nameSelected) NamingWidgets.Type(ref typed);

            StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 192f, 384f, 320f));
            if (HasNameBox) NamingWidgets.DrawTextBox(52f, 124f, typed, nameSelected);
            DrawFacts();
            Vector2 mouse = Event.current.mousePosition;
            float ticks = clock.Next();
            string hover = null;
            ok.Hover(mouse, ticks);
            if (sell.Hover(mouse, ticks)) hover = $"Bán với giá {species.SellPriceFor(animal)}g";
            if (moveHome.Hover(mouse, ticks)) hover = "Đổi nhà";
            ok.Draw();
            sell.Draw();
            moveHome.Draw();
            if (CanBreed)
            {
                reproduction.Source.x = animal.allowReproduction ? 128 : 137;
                if (reproduction.Hover(mouse, ticks)) hover = "Cho phép sinh sản";
                reproduction.Draw();
            }
            if (confirmingSell)
            {
                Matrix4x4 menu = GUI.matrix;
                GUI.matrix = screen;
                StardewUiAtlas.DrawFade(0.75f);
                GUI.matrix = menu;
                StardewUiAtlas.DrawGameMenuFrame(new Rect(32f, 128f, 320f, 192f));
                const string question = "Bạn chắc chứ?"; // AnimalQuery_ConfirmSell
                GameText.DrawAt(new Vector2(192f - GameText.Measure(question, GameText.Face.Dialogue) / 2f, 168f), question,
                    GameText.Face.Dialogue, shadow: GameText.Shadow.None);
                yes.Hover(mouse, ticks);
                no.Hover(mouse, ticks);
                yes.Draw();
                no.Draw();
            }
            else if (hover != null)
            {
                Vector2 corner = BagCursor.ScreenCorner();
                GameText.DrawHoverText(hover, GameText.Face.Small, corner.x, corner.y);
            }
        }
        finally { HudCanvas.End(previous); }
    }

    /// <summary>Age in months, the parent 32 px below, five hearts (one per 195, a half from 100 into the next) and the mood.</summary>
    private void DrawFacts()
    {
        int months = (Mathf.Max(animal.daysOwned, animal.age) + 1) / 28 + 1;
        string age = months <= 1 ? "Tuổi: 1 tháng" : $"Tuổi: {months} tháng";
        if (animal.age < species.mature) age += " (con non)";
        GameText.DrawAt(new Vector2(48f, 240f), age, GameText.Face.Small);
        string parent = string.IsNullOrEmpty(animal.parent) ? null : FarmRanchView.Latest(animal.parent)?.name;
        float shift = 0f;
        if (parent != null)
        {
            shift = 21f;
            GameText.DrawAt(new Vector2(48f, 272f), $"Bố/mẹ: {parent}", GameText.Face.Small);
        }
        int friendship = Mathf.Clamp(animal.friendship, 0, 1000);
        int half = friendship % 200 >= 100 ? friendship / 200 : -1;
        for (int i = 0; i < 5; i++)
        {
            var at = new Rect(96f + 32f * i, shift + 288f, 28f, 24f);
            StardewUiAtlas.DrawCursorsSprite(at, new Rect(friendship > (i + 1) * 195 ? 211 : 218, 428, 7, 6), Color.white);
            if (i == half) StardewUiAtlas.DrawCursorsSprite(new Rect(at.x, at.y, 16f, 24f), new Rect(211, 428, 4, 6), Color.white);
        }
        GameText.Draw(new Rect(48f, shift + 324f, 288f, 200f), FarmRanchView.MoodMessage(animal), GameText.Face.Small, leftShadow: true);
    }

    /// <summary>receiveLeftClick / receiveRightClick; true when the menu went away.</summary>
    private bool HandleClick()
    {
        if (Event.current.type != EventType.MouseDown) return false;
        if (Event.current.button == 1)
        {
            Event.current.Use();
            Leave();
            return true;
        }
        if (confirmingSell)
        {
            if (yes.Clicked()) Sell();
            else if (no.Clicked())
            {
                confirmingSell = false;
                GameAudio.Play("smallSelect");
            }
            return false;
        }
        if (ok.Clicked())
        {
            Leave();
            return true;
        }
        if (sell.Clicked())
        {
            confirmingSell = true;
            GameAudio.Play("smallSelect");
        }
        else if (moveHome.Clicked())
        {
            Close();
            string name = typed;
            AnimalHomePicker.Begin(animal, species, online, () =>
            {
                Open(actor, animal, species, online);
                typed = name;
            });
            return true;
        }
        else if (CanBreed && reproduction.Clicked())
        {
            GameAudio.Play("drumkit6");
            busy = true;
            online.ToggleRanchBreeding(animal.id, error =>
            {
                busy = false;
                if (error != null) HudToast.ShowError(error);
            });
        }
        if (Event.current.button == 0)
            nameSelected = HasNameBox && new Rect(52f, 124f, 256f, 192f).Contains(Event.current.mousePosition);
        return false;
    }

    private void Sell()
    {
        busy = true;
        Bounds? place = actor != null ? actor.Bounds : null;
        online.SellRanchAnimal(animal.id, error =>
        {
            busy = false;
            if (error != null) { HudToast.ShowError(error); return; }
            Close();
            GameAudio.Play("newRecipe");
            GameAudio.Play("money");
            if (place.HasValue) Puffs(place.Value);
        });
    }

    /// <summary>One green puff (row 5) for every two pixels of the animal's width, over where it stood, slowly rising.</summary>
    private static void Puffs(Bounds place)
    {
        int size = Mathf.Max(16, Mathf.RoundToInt(place.size.x * 16f));
        for (int i = 0; i < size / 2; i++)
        {
            float green = Random.Range(25, 200) / 255f;
            var at = new Vector3(place.min.x + Random.Range(-32, size * 3) / 64f + 0.5f, place.max.y - Random.Range(-32, size * 3) / 64f - 0.5f, 0f);
            SheetAnimationEffect.Play(at, 5, 8, (Random.value < 0.5f ? 50f : Random.Range(30, 200)) / 1000f,
                new Color(1f - green, 1f, 1f - green, Random.Range(2, 5) * 0.25f), false,
                Random.value < 0.5f ? 0f : Random.Range(0, 600) / 1000f, Random.Range(2, 5) * 0.25f, Random.value);
        }
    }
}
