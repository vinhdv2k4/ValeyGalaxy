using UnityEngine;

/// <summary>Files of Characters/Dialogue that no NpcDefinition has: the rainy lines, Krobus, the Dwarf and Mister Qi (with their portraits).</summary>
public sealed class NpcDialogueFiles : ScriptableObject
{
    public TextAsset rainy, krobus, dwarf, misterQi;
    public Sprite krobusPortrait, dwarfPortrait, misterQiPortrait;
}
