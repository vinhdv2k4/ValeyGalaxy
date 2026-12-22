using System;
using System.Collections.Generic;
using System.Linq;
using DailyEvents;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>CollectionsPage: what was shipped, caught, found, cooked and achieved, and the letters and secret notes read.</summary>
public sealed partial class GameMenuPagesUI
{
    private const int ShippedTab = 0, FishTab = 1, ArtifactsTab = 2, MineralsTab = 3, CookingTab = 4, AchievementsTab = 5, LettersTab = 6, NotesTab = 7,
        PageCells = 70;
    private static readonly (Rect Icon, string Name)[] CollectionTabs =
    {
        (new Rect(640, 80, 16, 16), "Hàng đã bán"), (new Rect(640, 64, 16, 16), "Cá"), (new Rect(656, 64, 16, 16), "Cổ vật"),
        (new Rect(672, 64, 16, 16), "Khoáng vật"), (new Rect(688, 64, 16, 16), "Nấu ăn"), (new Rect(656, 80, 16, 16), "Thành tựu"),
        (new Rect(688, 80, 16, 16), "Thư từ"), (new Rect(672, 80, 16, 16), "Ghi chú bí mật")
    };
    /// <summary>Object.isPotentialBasicShippedCategory's objects, as the server's ShippingRules.FullCollection.</summary>
    private static readonly int[] ShippedItems = {
        16, 18, 20, 22, 24, 78, 88, 90, 91, 92, 174, 176, 180, 182, 184, 186, 188, 190, 192, 248, 250, 252, 254,
        256, 257, 258, 259, 260, 262, 264, 266, 268, 270, 271, 272, 274, 276, 278, 280, 281, 282, 283, 284, 289,
        296, 300, 303, 304, 305, 306, 307, 308, 330, 334, 335, 336, 337, 338, 340, 342, 344, 346, 348, 350, 376,
        378, 380, 382, 384, 386, 388, 390, 392, 393, 394, 396, 397, 398, 399, 400, 402, 404, 406, 408, 410, 412,
        414, 416, 417, 418, 420, 421, 422, 424, 426, 428, 430, 432, 433, 436, 438, 440, 442, 444, 445, 446, 447,
        454, 459, 591, 593, 595, 597, 613, 614, 634, 635, 636, 637, 638, 684, 709, 724, 725, 726, 766, 767, 768,
        769, 771, 787, 807, 812, 814, 815, 829, 830, 832, 834, 848, 851, 881, 909, 910
    };

    /// <summary>One picture of the page: found is in full colour, a known dish not cooked yet grey, the rest a shadow.</summary>
    private sealed class CollectionCell
    {
        internal MenuComponent Picture;
        internal int Id;
        internal bool Found, Known;
        internal DailyEventDefinition Letter;
    }

    private readonly List<CollectionCell> cells = new();
    private readonly CraftingPageView dishes = new(true);
    private readonly MenuComponent collectionBack = new(new Rect(48f, 536f, 48f, 44f), new Rect(352, 495, 12, 11)),
        collectionForward = new(new Rect(708f, 536f, 48f, 44f), new Rect(365, 495, 12, 11));
    private Dictionary<int, string> achievementDefinitions = new();
    private int[] fishItems = Array.Empty<int>(), cookingItems = Array.Empty<int>();
    private int collectionTab, collectionPage;
    private OnlineGameSnapshot collectionsOf;
    private FarmLetterView openLetter;
    private int letterClosed = -1;
    private bool letterPressed;

    private void LoadCollections(TextAsset fish, TextAsset cooking)
    {
        // Trash, the extended family's fish and, as the data say, seaweed and algae are not collected.
        fishItems = ReadDefinitions(fish).Keys.Select(key => int.TryParse(key, out int id) ? id : -1)
            .Where(id => id is >= 0 and < 898 && id is not (152 or 153 or 157) && id is not (>= 167 and <= 172)).OrderBy(id => id).ToArray();
        cookingItems = ReadDefinitions(cooking).Where(entry => CraftingPageView.IsRecipe(entry.Key, entry.Value, true))
            .Select(entry => entry.Value.Split('/')).Where(fields => fields.Length > 2)
            .Select(fields => int.TryParse(fields[2].Split(' ')[0], out int id) ? id : -1)
            .Where(id => id >= 0 && id is not (217 or 279 or 772 or 773 or 873)).Distinct().OrderBy(id => id).ToArray();
        TextAsset achievements = Resources.Load<TextAsset>("Data/Achievements");
        if (achievements != null)
            achievementDefinitions = JsonConvert.DeserializeObject<Dictionary<int, string>>(achievements.text) ?? new();
    }

    private void OpenCollections() => FillCollection();

    /// <summary>CollectionsPage's constructor, for the open tab.</summary>
    private void FillCollection()
    {
        cells.Clear();
        collectionsOf = Snapshot;
        if (collectionTab == AchievementsTab) FillAchievements();
        else if (collectionTab == LettersTab) FillLetters();
        else if (collectionTab == NotesTab)
            for (int note = 1; note <= SecretNotes.Count; note++)
                AddCell(objectsTexture, new Rect(79 % 24 * 16, 79 / 24 * 16, 16, 16), 4f, Snapshot?.HasReadNote(note) == true, note);
        else
            foreach (int id in collectionTab switch
                     {
                         ShippedTab => ShippedItems, FishTab => fishItems, ArtifactsTab => MuseumPieces.Artifacts,
                         MineralsTab => MuseumPieces.Minerals, _ => cookingItems
                     })
            {
                bool found = CollectionCount(id) > 0;
                AddCell(objectsTexture, new Rect(id % 24 * 16, id / 24 * 16, 16, 16), 4f, found, id)
                    .Known = found || collectionTab == CookingTab && dishes.Knows(online, id);
            }
        collectionPage = Mathf.Clamp(collectionPage, 0, Mathf.Max(0, (cells.Count - 1) / PageCells));
    }

    private CollectionCell AddCell(Texture2D sheet, Rect source, float scale, bool found, int id)
    {
        int at = cells.Count % PageCells;
        var cell = new CollectionCell
        {
            Id = id, Found = found, Known = found,
            Picture = new MenuComponent(new Rect(56 + at % 10 * 68, 56 + at / 10 * 68, 64f, 64f), source, scale, sheet, found)
        };
        cells.Add(cell);
        return cell;
    }

    private void FillAchievements()
    {
        int[] earned = Snapshot?.achievements ?? Array.Empty<int>();
        foreach (var (id, text) in achievementDefinitions)
        {
            string[] fields = text.Split('^');
            // The data are those of 1.6; 1.5 ends at 34 (Full Shipment), and nothing gives the later ones.
            if (fields.Length < 4 || id > 34) continue;
            bool has = Array.IndexOf(earned, id) >= 0;
            // A secret one, or one that needs another first, is not shown before.
            if (has || fields[2] == "true" && (fields[3] == "-1" || fields[3].Split(' ').All(value =>
                    int.TryParse(value, out int first) && Array.IndexOf(earned, first) >= 0)))
                AddCell(StardewUiAtlas.Cursors, new Rect(192, 128, 64, 64), 1f, has, id);
        }
    }

    /// <summary>The calendar's letters that were read, in the order they came; a yearly one once.</summary>
    private void FillLetters()
    {
        var read = Snapshot?.dailyEvents?.completed ?? Array.Empty<OnlineDailyEventStamp>();
        var letters = new List<DailyEventDefinition>();
        foreach (var stamp in read.Where(stamp => stamp?.key != null).OrderBy(stamp => stamp.day))
        {
            var letter = DailyEventAssets.Calendar.Events.FirstOrDefault(entry => entry.kind == "mail" &&
                (entry.id == stamp.key || entry.Repeats && stamp.key.StartsWith(entry.id + "/", StringComparison.Ordinal)));
            if (letter == null || letters.Contains(letter)) continue;
            letters.Add(letter);
            AddCell(StardewUiAtlas.Cursors, new Rect(190, 423, 14, 11), 4f, true, 0).Letter = letter;
        }
    }

    /// <summary>The notes' tab comes with the first note read (Farmer.secretNotesSeen.Count > 0).</summary>
    private int TabCount => Snapshot?.secretNotes is { Length: > 0 } ? CollectionTabs.Length : NotesTab;

    private int CollectionCount(int id)
    {
        var snapshot = Snapshot;
        if (snapshot == null) return 0;
        switch (collectionTab)
        {
            case ArtifactsTab or MineralsTab:
                int[] found = collectionTab == ArtifactsTab ? snapshot.artifactsFound : snapshot.mineralsFound;
                return found == null || Array.IndexOf(found, id) < 0 ? 0 : Mathf.Max(1, CountIn(snapshot.piecesFound, id));
            case CookingTab: return snapshot.cooking?.TimesCooked(id) ?? 0;
            case FishTab: return CountIn(snapshot.fishCaught, id);
            default: return CountIn(snapshot.itemsShipped, id);
        }
    }

    /// <summary>The server keys these by object index; a few old saves by the item's own word.</summary>
    private static int CountIn(OnlineCollectionCount[] counts, int id)
    {
        string index = id.ToString(), item = ItemCatalogInfo.ObjectId(id);
        int total = 0;
        foreach (var entry in counts ?? Array.Empty<OnlineCollectionCount>())
            if (entry != null && (entry.itemId == index || entry.itemId == item)) total += entry.amount;
        return total;
    }

    private void DrawCollections()
    {
        if (!ReferenceEquals(collectionsOf, Snapshot)) FillCollection();
        int last = Mathf.Max(0, (cells.Count - 1) / PageCells), start = collectionPage * PageCells;
        var shown = cells.Skip(start).Take(PageCells);
        bool repaint = Event.current.type == EventType.Repaint;
        if (openLetter == null && !repaint && HandleCollections(last)) return;

        string hoverText = null;
        for (int i = 0; i < TabCount; i++)
        {
            Rect tab = SideTab(i);
            StardewUiAtlas.DrawCursorsSprite(tab, CollectionTabs[i].Icon);
            if (hoverText == null && tab.Contains(mouse)) hoverText = CollectionTabs[i].Name;
        }
        bool overTab = hoverText != null;
        CollectionCell hovered = null;
        foreach (var cell in shown)
        {
            // Half the usual pace: 0.02 a tick.
            if (!overTab && cell.Picture.Hover(mouse, ticks / 2f)) hovered = cell;
            cell.Picture.Draw(cell.Found ? Color.white : cell.Known ? KnownDish : Undiscovered);
            if (!cell.Found || collectionTab != AchievementsTab) continue;
            int medal = new System.Random(cell.Id).Next(12);
            Rect at = cell.Picture.Bounds;
            StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + 16f, at.y + 20f, 32f, 32f), new Rect(256 + medal % 6 * 32, 128 + medal / 6 * 32, 32, 32));
        }
        if (collectionPage > 0)
        {
            collectionBack.Hover(mouse, ticks, 0.5f);
            collectionBack.Draw();
        }
        if (collectionPage < last)
        {
            collectionForward.Hover(mouse, ticks, 0.5f);
            collectionForward.Draw();
        }
        if (openLetter != null) return;
        if (overTab) GameText.DrawHoverText(hoverText, GameText.Face.Small, corner.x, corner.y);
        else if (hovered != null && repaint) DrawCollectionText(hovered);
    }

    private static readonly Color Undiscovered = new(0f, 0f, 0f, 0.2f), KnownDish = new(105f / 255f, 105f / 255f, 105f / 255f, 0.4f);

    private Rect SideTab(int tab) => new(tab == collectionTab ? -40f : -48f, 64f + tab * 64f, 64f, 64f);

    private bool HandleCollections(int last)
    {
        for (int i = 0; i < TabCount; i++)
        {
            if (i == collectionTab || !Pressed(SideTab(i))) continue;
            GameAudio.Play("smallSelect");
            collectionTab = i;
            collectionPage = 0;
            FillCollection();
            return true;
        }
        int step = collectionPage > 0 && collectionBack.Clicked() ? -1 : collectionPage < last && collectionForward.Clicked() ? 1 : 0;
        if (step != 0)
        {
            collectionPage += step;
            (step < 0 ? collectionBack : collectionForward).Scale = 4f;
            GameAudio.Play("shwip");
            return true;
        }
        if (collectionTab is not (LettersTab or NotesTab)) return false;
        foreach (var cell in cells.Skip(collectionPage * PageCells).Take(PageCells))
        {
            if (!cell.Picture.Clicked() || !cell.Found) continue;
            if (collectionTab == NotesTab)
            {
                GameAudio.Play("shwip");
                letterPressed = true;
                openLetter = SecretNotes.Page(cell.Id, LetterClosed);
                return true;
            }
            var letter = cell.Letter;
            string body = letter.body.Replace("%secretsanta", Snapshot?.dailyEvents?.secretRecipient ?? "")
                .Replace("@", StartupSession.Farmer?.name ?? "");
            GameAudio.Play("shwip");
            letterPressed = true;
            openLetter = new FarmLetterView(NpcNames.Localize(body),
                letter.id == "winter_12_1" || letter.id.IndexOf("wizard", StringComparison.OrdinalIgnoreCase) >= 0, null, null, false,
                LetterClosed);
            return true;
        }
        return false;
    }

    private void LetterClosed()
    {
        openLetter = null;
        letterClosed = Time.frameCount;
    }

    /// <summary>A secret note's first fifteen lines, or its picture in a box of its own under the mouse.</summary>
    private void DrawNoteText(int note)
    {
        int picture = SecretNotes.PictureOf(note);
        string text = SecretNotes.Name(note);
        if (picture < 0)
        {
            var lines = SecretNotes.Text(note).TrimStart(' ', '^').Split('^')
                .SelectMany(line => GameText.Wrap(line, 512f, GameText.Face.Small)).ToList();
            text += "\n\n" + (lines.Count > 15 ? string.Join("\n", lines.Take(15)).Trim() + "\n(...)" : string.Join("\n", lines));
        }
        ItemTooltip.Draw(null, text, corner.x, corner.y);
        if (picture < 0) return;
        StardewUiAtlas.DrawTextureBox(new Rect(mouse.x, mouse.y + 96f, 288f, 288f), StardewUiAtlas.MenuTiles,
            StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f);
        SecretNotes.DrawImage(new Rect(mouse.x + 16f, mouse.y + 112f, 256f, 256f), SecretNotes.Cell(picture));
    }

    /// <summary>CollectionsPage.createDescription; a cooked or known dish shows its recipe instead.</summary>
    private void DrawCollectionText(CollectionCell cell)
    {
        if (cell.Letter != null)
        {
            Say(string.Join("\n", GameText.Wrap(cell.Letter.title, 256f, GameText.Face.Small)));
            return;
        }
        if (collectionTab == AchievementsTab)
        {
            string[] fields = achievementDefinitions[cell.Id].Split('^');
            Say(fields[0] + "\n\n" + fields[1]);
            return;
        }
        if (!cell.Known)
        {
            Say("???");
            return;
        }
        if (collectionTab == NotesTab)
        {
            DrawNoteText(cell.Id);
            return;
        }
        if (collectionTab == CookingTab)
        {
            dishes.DrawDish(online, cell.Id, mouse, corner);
            return;
        }
        string id = ItemCatalogInfo.ObjectId(cell.Id), name = online?.ResolveItem(id)?.displayName ?? ItemNames.Get(id) ?? ItemNames.Get("object_" + cell.Id) ?? id;
        int count = CollectionCount(cell.Id);
        string text = name + "\n\n" + string.Join("\n", GameText.Wrap(ItemDescriptions.OfObject(cell.Id), 256f, GameText.Face.Small)) + "\n\n" +
            collectionTab switch
            {
                ShippedTab => $"Số đã gửi bán: {count}",
                FishTab => $"Số đã câu được: {count}",
                _ => $"Số đã tìm thấy: {count}"
            };
        int inches = collectionTab == FishTab ? CountIn(Snapshot?.fishSizes, cell.Id) : 0;
        if (inches > 0) text += $"\nCon lớn nhất: {Mathf.RoundToInt(inches * 2.54f)} cm";
        Say(text, ItemCatalogInfo.ObjectPrice(cell.Id));

        void Say(string value, int price = -1) => ItemTooltip.Draw(null, value, corner.x, corner.y, price);
    }

    /// <summary>A letter opened from the page covers it; nothing under it answers the mouse.</summary>
    private void DrawOpenLetter()
    {
        if (openLetter == null) return;
        // The click that opened it is not a click on it.
        if (Event.current.type == EventType.MouseUp && letterPressed)
        {
            letterPressed = false;
            Event.current.Use();
        }
        Matrix4x4 page = GUI.matrix;
        GUI.matrix = Matrix4x4.identity;
        openLetter.Draw(StardewUiAtlas.FontBold);
        GUI.matrix = page;
    }
}
