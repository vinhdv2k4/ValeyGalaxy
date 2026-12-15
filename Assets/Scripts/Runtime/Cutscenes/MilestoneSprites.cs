using System;
using UnityEngine;

internal sealed class MilestoneSprites : ScriptableObject
{
    [Serializable] private struct Actor
    {
        public string id;
        public Sprite sprite;
        public Sprite portrait;
    }

    [SerializeField] private Actor[] actors;
    [SerializeField] internal Texture2D emotes;
    [SerializeField] internal Texture2D cursors;
    // Buildings/Pet Bowl: 32x32 cells, the bowl on its boards, the bowl alone and the water; a row
    // a season.
    [SerializeField] internal Texture2D petBowl;
    // LooseSprites/Bat: the fruit bats flying about the farm cave, four 64x64 frames.
    [SerializeField] internal Texture2D caveBat;
    // Animals/cat, cat1, cat2 and dog, dog1, dog2: Pet.getPetTextureName for whichBreed 0-2.
    [SerializeField] private Texture2D[] catBreeds, dogBreeds;

    /// <summary>The pet's 32x32 sheet for its kind and breed (the breed-0 sheet when one is missing).</summary>
    internal Texture2D PetSheet(string kind, int breed)
    {
        Texture2D[] sheets = kind == "cat" ? catBreeds : dogBreeds;
        if (sheets != null && breed >= 0 && breed < sheets.Length && sheets[breed] != null) return sheets[breed];
        return SpriteFor(kind)?.texture;
    }
    internal Sprite SpriteFor(string id)
    {
        foreach (var actor in actors)
            if (actor.id == id) return NpcSprites.AtWorldScale(actor.sprite);
        return null;
    }
    internal Sprite PortraitFor(string id)
    {
        foreach (var actor in actors)
            if (actor.id == id) return actor.portrait;
        return null;
    }
}
