using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class NpcDefinition
{
    public string name;
    public TextAsset schedule;
    public TextAsset dialogue;
    public Sprite portrait;
    public Sprite[] portraits;
    public Sprite[] animationFrames;
}

public sealed class NpcCatalog : ScriptableObject
{
    public List<NpcDefinition> characters = new();
    public Texture2D dialogueFrame;
    public Texture2D dialogueFont;
    public Texture2D cursors;
    public Texture2D buffsIcons;
    public Texture2D toolsAtlas, animationsAtlas;
    // TileSheets/debris: the stone and wood chunks of Game1.createRadialDebris.
    public Texture2D debrisAtlas;
    // TileSheets/Projectiles: đạn của quái (xương của Skeleton, phép của Shadow Shaman).
    [SerializeField] private Texture2D projectilesAtlas;
    internal Texture2D ProjectilesAtlas => projectilesAtlas;
    public TextAsset animationDescriptions;
    public NpcDefinition marlon;
    /// <summary>The museum's curator: always behind his counter, no daily schedule.</summary>
    public NpcDefinition gunther;
    // The auction hall guards (Content/Characters/Bouncer.png, one 16x32 frame).
    public NpcDefinition bouncer;
    public Sprite gilPortrait;
    public Sprite morrisPortrait;
    public Texture2D weaponsAtlas, furnitureAtlas;
    public Texture2D craftablesAtlas;
    /// <summary>Characters/Farmer/hats: 20x20 hats, 12 to a row (Hat.drawInMenu).</summary>
    public Texture2D hatsAtlas;
    /// <summary>Maps/Festivals: festival props such as the Egg Festival's eggs (16x16 cells).</summary>
    public Texture2D festivalsAtlas;
    /// <summary>Characters/Monsters/Duggy: 16x24 frames, rising, attacking, then burrowing.</summary>
    public Texture2D duggyAtlas;
    /// <summary>TileSheets/fruitTrees: 48x80 fruit tree stages per row (FruitTree.draw).</summary>
    public Texture2D fruitTreesAtlas;
    /// <summary>TileSheets/crops: giant crops at (112 + which * 48, 512), 48x63 (GiantCrop.draw).</summary>
    public Texture2D cropsAtlas;
    /// <summary>TileSheets/critters: 32x32 frames; the crow starts at frame 14 (Crow).</summary>
    public Texture2D crittersAtlas;
    /// <summary>LooseSprites/shadow (Game1.shadowTexture): the 12x7 ground shadow under critters.</summary>
    public Texture2D shadowTexture;
    public TextAsset furnitureDefinitions;
    public TextAsset adventureGuildStock;
    // Billboard: the town calendar and the Help Wanted board.
    public Texture2D billboard;
    // Joja Community Development form.
    public Texture2D jojaCDForm;
    // Lighting masks, indexed by textureIndex (0 and 3 unused).
    public Texture2D[] lightTextures = new Texture2D[9];
}
