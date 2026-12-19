using UnityEngine;

/// <summary>Files of Characters/Dialogue that no NpcDefinition has: the rainy lines, Krobus and the Dwarf (with their portraits).</summary>
public sealed class NpcDialogueFiles : ScriptableObject
{
    public TextAsset rainy, krobus, dwarf;
    public Sprite krobusPortrait, dwarfPortrait;
}
