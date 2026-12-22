using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// The secret notes (Data/SecretNotes, in our words): read from the bag, kept in the collections page, and what some of
/// them point to in Town. The server (SecretNotes.cs) hands out both the notes and the finds.
/// </summary>
internal static class SecretNotes
{
    internal const int Count = 25;
    private const string ItemPrefix = "object_79#";
    private const int RabbitsFoot = 446;

    private static Dictionary<int, string> texts;
    private static Texture2D pictures;
    private static bool busy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnSceneLoad() => UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => busy = false;

    private static string Raw(int note)
    {
        texts ??= JsonConvert.DeserializeObject<Dictionary<int, string>>(Resources.Load<TextAsset>("Data/SecretNotes")?.text ?? "{}");
        return texts.TryGetValue(note, out string text) ? text : "";
    }

    /// <summary>The words of a note, empty for a picture.</summary>
    internal static string Text(int note) => PictureOf(note) >= 0 ? "" :
        NpcNames.Localize(Raw(note)).Replace("@", StartupSession.Farmer?.name ?? "");

    internal static int PictureOf(int note) =>
        Raw(note).StartsWith("!", StringComparison.Ordinal) && int.TryParse(Raw(note).Split(' ')[1], out int picture) ? picture : -1;

    private static int NoteOf(string itemId) => itemId != null && itemId.StartsWith(ItemPrefix, StringComparison.Ordinal) &&
        int.TryParse(itemId.Substring(ItemPrefix.Length), out int note) ? note : 0;

    /// <summary>The name of a note in the bag, null for any other thing.</summary>
    internal static string NameOf(string itemId) => NoteOf(itemId) is > 0 and int note ? Name(note) : null;

    internal static string Name(int note) => "Mảnh ghi chú bí mật #" + note;

    internal static FarmLetterView Page(int note, Action closed) =>
        new(Text(note), false, null, null, false, closed, notePaper: PictureOf(note) < 0, picture: PictureOf(note));

    /// <summary>LetterViewerMenu.draw: the picture around the page's middle over its shadow, with a strip of tape.</summary>
    internal static void DrawPicture(Vector2 middle, int picture)
    {
        Color before = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.4f);
        DrawImage(new Rect(middle.x - 132f, middle.y - 120f, 256f, 256f), Cell(picture));
        GUI.color = Color.white;
        DrawImage(new Rect(middle.x - 128f, middle.y - 128f, 256f, 256f), Cell(picture));
        DrawImage(new Rect(middle.x - 40f, middle.y - 192f, 56f, 84f), new Rect(193, 65, 14, 21));
        GUI.color = before;
    }

    internal static void DrawImage(Rect at, Rect source)
    {
        if (pictures == null) pictures = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet("SecretNotesImages");
        if (pictures != null) GUI.DrawTextureWithTexCoords(at, pictures, StardewUiAtlas.ToUv(source, pictures.width, pictures.height));
    }

    /// <summary>Four pictures of 64 pixels to a row.</summary>
    internal static Rect Cell(int picture) => new(picture % 4 * 64, picture / 4 * 64, 64, 64);

    internal static bool TryRead(PlayerInventory inventory, OnlineGameState online)
    {
        int note = NoteOf(inventory != null ? inventory.SelectedItem?.itemData?.itemId : null);
        if (note == 0 || online == null) return false;
        if (busy) return true;
        busy = true;
        online.ReadSecretNote(inventory.SelectedIndex, (_, error) =>
        {
            busy = false;
            if (string.IsNullOrEmpty(error)) NpcConversation.ShowSecretNote(note);
            else NpcConversation.ShowNotice(error);
        });
        return true;
    }

    // ── What they point to ───────────────────────────────────────────────────────────────────

    /// <summary>Town.checkAction (tiles 599, 1935 and 2270) and Bush.shake.</summary>
    internal static bool TryInteract(Vector2? pointer, CharacterMotor motor, OnlineGameState online)
    {
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        var snapshot = online != null ? online.Snapshot : null;
        var clock = FarmDayClock.Instance;
        if (map == null || map.LocationName != "Town" || motor == null || clock == null || snapshot?.milestones == null) return false;
        bool Hit(int x, int y) => NpcShop.HitActionTile(pointer, motor.StandingPosition, motor.Facing, x, y);
        bool Open(int note, string flag) => snapshot.HasReadNote(note) && !snapshot.milestones.HasSeen(flag);
        if (Open(19, "SecretNote19_done") && Hit(57, 81))
        {
            Find("lewis", online, () => online.StartCoroutine(After(0.25f, () => GameAudio.Play("newArtifact"))));
            return true;
        }
        if (Open(20, "SecretNote20_done") && Hit(105, 51))
        {
            AskForCharm(motor, online);
            return true;
        }
        if (clock.TimeOfDay == 1200 && (clock.Day - 1) % 28 == 27 && !snapshot.milestones.HasSeen("junimoPlush") && (Hit(20, 8) || Hit(21, 8)))
        {
            Shake(map, motor, 20, 8);
            Find("plush", online, () =>
            {
                ItemData plush = online.ResolveItem("furniture_1733");
                motor.GetComponent<NetworkPlayerController>()?.PresentReward(plush?.GetIcon(), $"Bạn nhận được {plush?.displayName ?? "Junimo Plush"}!");
            });
            return true;
        }
        if (clock.TimeOfDay == 2440 && Open(21, "secretNote21_done") && (Hit(47, 100) || Hit(48, 100)))
        {
            Shake(map, motor, 47, 100);
            Find("bush", online, () => online.StartCoroutine(FleeFromBush(map, motor)));
            return true;
        }
        return false;
    }

    private static void Find(string secret, OnlineGameState online, Action found)
    {
        if (busy) return;
        busy = true;
        int time = FarmDayClock.Instance.TimeOfDay;
        online.FindNoteSecret(secret, time / 100 * 60 + time % 100, error =>
        {
            busy = false;
            if (error == null) found();
            else NpcConversation.ShowNotice(error);
        });
    }

    /// <summary>Town_SpecialCharmQuestion, whose words are not in this repository.</summary>
    private static void AskForCharm(CharacterMotor motor, OnlineGameState online) =>
        NpcConversation.ShowChoices("Có một món bùa nhỏ kẹt bên trong. Hình như phải để lại một chiếc chân thỏ mới lấy được. Đổi chân thỏ lấy nó chứ?",
            new (string, Action)[]
            {
                ("Có", () =>
                {
                    if (online.Snapshot.inventory?.Any(stack => stack is { amount: > 0 } && ItemCatalogInfo.ObjectOf(stack.itemId).Index == RabbitsFoot) != true)
                    {
                        NpcConversation.ShowNotice("Bạn không có chân thỏ nào.");
                        return;
                    }
                    Find("charm", online, () => motor.GetComponent<NetworkPlayerController>()?.PresentReward(
                        AtlasSprites.FromTop(StardewUiAtlas.Cursors, 176, 320, 16, 16, new Vector2(0.5f, 0.5f)),
                        "Bạn nhận được Bùa may mắn! Từ nay vận may mỗi ngày của bạn sẽ tốt hơn một chút."));
                }),
                ("Không", () => { })
            });

    private static void Shake(GameLocation map, CharacterMotor motor, int x, int y)
    {
        foreach (var bush in map.GetComponentsInChildren<FarmBush>(true))
            if (NpcPathfinder.WorldToTile(bush.transform.position) == new Vector2Int(x, y))
                bush.Shake(motor.StandingPosition.x > bush.transform.position.x);
    }

    /// <summary>Town.initiateMarnieLewisBush and marnie_landed: the two leap out of the bush and run off, each their own way.</summary>
    private static IEnumerator FleeFromBush(GameLocation map, CharacterMotor motor)
    {
        const float ground = 6336f, start = 98f * 64f, marnieAt = 2880f, lewisAt = 3264f;
        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        int order = WorldSortOrder.GetOrder(map.TileCenter(47, 99).y);
        motor.SetMovement(Vector2.zero);
        motor.IsMovementEnabled = false;
        var marnie = Villager("Marnie", 0, new Vector2(48f * 64f, start), new Vector2(-3f, -12f), 200f);
        var lewis = Villager("Lewis", 0, new Vector2(48f * 64f, start), new Vector2(3f, -12f), 200f);
        if (marnie != null) marnie.Acceleration = new Vector2(0f, 0.4f);
        if (lewis != null) lewis.Acceleration = new Vector2(0f, 0.4f);
        GameAudio.Play("dwop");
        // Up at 12 pixels a tick and back down by 0.4: 65 ticks to the ground.
        yield return new WaitForSecondsRealtime(65f / 60f);
        if (marnie != null) UnityEngine.Object.Destroy(marnie.gameObject);
        if (lewis != null) UnityEngine.Object.Destroy(lewis.gameObject);
        if (map != null)
        {
            Villager("Lewis", 32, new Vector2(lewisAt, ground), new Vector2(8f, 0f), 60f);
            var left = Villager("Marnie", 32, new Vector2(marnieAt, ground), new Vector2(-8f, 0f), 60f);
            if (left != null) left.Flipped = true;
        }
        yield return new WaitForSecondsRealtime(0.1f);
        for (int step = 0; step < 16; step++)
        {
            GameAudio.Play("grassyStep");
            // freezePause: two seconds from the landing.
            if (step == 9 && motor != null) motor.IsMovementEnabled = true;
            yield return new WaitForSecondsRealtime(0.2f);
        }

        WorldSprite Villager(string name, int row, Vector2 at, Vector2 motion, float frameMs)
        {
            Sprite[] frames = catalog.characters.FirstOrDefault(npc => npc.name == name)?.animationFrames;
            var sprite = frames is { Length: > 0 } ? WorldSprite.Add(map, frames[0].texture, new RectInt(0, row, 16, 32), at) : null;
            if (sprite == null) return null;
            (sprite.Frames, sprite.Loops, sprite.FrameMs) = (4, 50, frameMs);
            (sprite.Motion, sprite.SortingOrder) = (motion, order);
            return sprite;
        }
    }

    private static IEnumerator After(float seconds, Action then)
    {
        yield return new WaitForSecondsRealtime(seconds);
        then();
    }
}
