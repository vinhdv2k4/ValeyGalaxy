using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>SocialPage: everyone who can be befriended, five rows at a time.</summary>
public sealed partial class GameMenuPagesUI
{
    private const int SocialRows = 5;
    private const float SocialRowHeight = 112f;
    // SocialPage.isDatable: Data/NPCDispositions "datable"; NPC.Age 2 for the children's lower head.
    private static readonly HashSet<string> DatableNpcs = new()
        { "Alex", "Elliott", "Harvey", "Sam", "Sebastian", "Shane", "Abigail", "Emily", "Haley", "Leah", "Maru", "Penny" };
    internal static bool IsDatable(string npc) => DatableNpcs.Contains(npc);
    private static readonly HashSet<string> DatableWomen = new() { "Abigail", "Emily", "Haley", "Leah", "Maru", "Penny" };
    private static readonly HashSet<string> Children = new() { "Jas", "Vincent", "Leo" };

    private readonly ListScroll socialScroll = new(Width + 36f, SocialRows, people: true);
    private string[] villagers = Array.Empty<string>(), socialNames;
    private Dictionary<string, NpcDefinition> villagerArt = new();
    private int socialVersion = -1, socialOffset;

    private void LoadVillagers()
    {
        villagerArt = (Resources.Load<NpcCatalog>("NpcCatalog")?.characters ?? new List<NpcDefinition>())
            .Where(npc => npc != null && !string.IsNullOrEmpty(npc.name)).GroupBy(npc => npc.name)
            .ToDictionary(group => group.Key, group => group.First());
        villagers = villagerArt.Keys.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void OpenSocial()
    {
        socialVersion = -1;
        socialScroll.Release();
        if (online == null) online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        if (online != null) online.ReloadFriendships();
    }

    /// <summary>
    /// The closest friend first, in the order they were when the page opened. Sandy comes with the bus, Krobus and the
    /// Dwarf once met. Other farmers have farms of their own here and are not on the page.
    /// </summary>
    private string[] SocialNames()
    {
        int version = online != null ? online.FriendshipsVersion : 0;
        if (socialNames != null && version == socialVersion) return socialNames;
        socialVersion = version;
        bool bus = Snapshot?.milestones?.rooms?.Any(room => room is { id: "vault", done: true }) == true;
        return socialNames = villagers
            .Where(name => name != "Sandy" || bus || online?.HasMet("Sandy") == true)
            .Concat(new[] { "Krobus", "Dwarf" }.Where(name => online?.HasMet(name) == true && !villagerArt.ContainsKey(name)))
            .OrderByDescending(name => online?.GetNpcFriendshipPoints(name) ?? 0).ToArray();
    }

    /// <summary>A villager's sheet; Krobus and the Dwarf are not in the villagers' catalog, their sheets come with the map's doors.</summary>
    private Texture2D VillagerSheet(string name)
    {
        Texture2D sheet = villagerArt.TryGetValue(name, out var npc) && npc.animationFrames is { Length: > 0 } && npc.animationFrames[0] != null
            ? npc.animationFrames[0].texture : null;
        return sheet != null ? sheet : Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet(name);
    }

    private bool HasMet(string name) => online == null || online.HasMet(name);

    /// <summary>The label under a bachelor's or bachelorette's name; no one can marry here.</summary>
    private static string DatingLabel(string name, bool dating) =>
        !dating ? "(độc thân)" : DatableWomen.Contains(name) ? "(bạn gái)" : "(bạn trai)";

    private void DrawSocial()
    {
        string[] names = SocialNames();
        int most = Mathf.Max(0, names.Length - SocialRows);
        socialOffset = Mathf.Clamp(socialOffset, 0, most);
        if (Event.current.type != EventType.Repaint)
        {
            socialScroll.Handle(ref socialOffset, names.Length);
            for (int row = 0; row < SocialRows && row + socialOffset < names.Length; row++)
            {
                if (!Pressed(new Rect(40f, 28f + SocialRowHeight * row, 836f, SocialRowHeight))) continue;
                string name = names[row + socialOffset];
                if (HasMet(name)) OpenProfile(name);
                else GameAudio.Play("shiny4");
            }
            return;
        }

        foreach (float y in new[] { 108f, 220f, 332f, 444f }) StardewUiAtlas.DrawHorizontalPartition(y, Width + 36f, small: true);
        for (int row = 0; row < SocialRows && row + socialOffset < names.Length; row++)
            DrawSocialRow(names[row + socialOffset], 40f + row * SocialRowHeight);
        // drawVerticalPartition(small) beside the names, the gifts and the hearts.
        foreach (float x in new[] { 268f, 752f, 620f }) StardewUiAtlas.DrawMenuTile(26, new Rect(x, 32f, 64f, Height - 128f));
        socialScroll.Draw(socialOffset, names.Length, mouse, ticks);
    }

    /// <summary>drawNPCSlot.</summary>
    private void DrawSocialRow(string name, float y)
    {
        bool met = HasMet(name);
        if (met && new Rect(40f, y - 12f, 836f, SocialRowHeight).Contains(mouse))
        {
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.25f);
            GUI.DrawTexture(new Rect(36f, y - 4f, 836f, SocialRowHeight - 12f), Texture2D.whiteTexture);
            GUI.color = previous;
        }
        var friendship = online == null ? null : online.GetNpcFriendship(name);
        bool datable = DatableNpcs.Contains(name), dating = friendship?.dating == true;
        StardewUiAtlas.DrawSheet(VillagerSheet(name), new Rect(44f, y, 64f, 96f), new Rect(0, Children.Contains(name) ? 4 : 0, 16, 24));
        DrawCentered(met ? NpcNames.Of(name) : "???", 200f, y + (datable ? 24f : 28f), shadow: GameText.Shadow.None);
        DrawHearts(new Vector2(316f, y + 36f), (friendship?.points ?? 0) / 250, datable && !dating);
        if (datable) DrawCentered(DatingLabel(name, dating), 200f, y + 64f, GameText.Face.Small, GameText.Shadow.None);

        int day = Mathf.Max(1, Snapshot?.gameDay ?? 1);
        int gifts = friendship != null && friendship.lastGiftDay > 0 && friendship.lastGiftDay / 7 == day / 7 ? friendship.giftsThisWeek : 0;
        DrawSocialIcon(new Rect(688f, y - 4f, 56f, 48f), new Rect(166, 174, 14, 12));
        DrawTick(680f, y + 52f, gifts >= 2);
        DrawTick(720f, y + 52f, gifts >= 1);
        DrawSocialIcon(new Rect(808f, y, 52f, 44f), new Rect(180, 175, 13, 11));
        DrawTick(816f, y + 52f, friendship?.talkedToday == true);
        // The bouquet of a boyfriend or girlfriend.
        if (dating) StardewUiAtlas.DrawSheet(objectsTexture, new Rect(262f, y, 32f, 32f), ObjectSource(458));
    }

    /// <summary>Ten hearts 32 px apart; the last two of someone who can be dated but is not are full and black.</summary>
    private static void DrawHearts(Vector2 at, int hearts, bool locked)
    {
        for (int heart = 0; heart < 10; heart++)
        {
            bool shut = locked && heart >= 8;
            StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + heart * 32f, at.y, 28f, 24f), new Rect(heart < hearts || shut ? 211 : 218, 428, 7, 6),
                shut ? new Color(0f, 0f, 0f, 0.35f) : null);
        }
    }

    private static void DrawTick(float x, float y, bool ticked) =>
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y, 36f, 36f), new Rect(ticked ? 236 : 227, 425, 9, 9));

    /// <summary>Utility.drawWithShadow straight down, 20% black, from LooseSprites/Cursors2.</summary>
    private void DrawSocialIcon(Rect bounds, Rect source)
    {
        StardewUiAtlas.DrawSheet(secondaryCursors, new Rect(bounds.x, bounds.y + 4f, bounds.width, bounds.height), source, new Color(0f, 0f, 0f, 0.2f));
        StardewUiAtlas.DrawSheet(secondaryCursors, bounds, source);
    }

    private Rect ObjectSource(int index) => new(index % (objectsTexture.width / 16) * 16, index / (objectsTexture.width / 16) * 16, 16, 16);
}
