using System;
using UnityEngine;

/// <summary>The clothes a villager wears at work (Characters/Maru_Hospital, Characters/Shane_JojaMart).</summary>
public sealed class NpcWorkSheets : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        public string npc;
        public Texture2D sheet;
    }

    public Entry[] entries = Array.Empty<Entry>();

    internal Texture2D Find(string npc) => Array.Find(entries, entry => entry.npc == npc)?.sheet;
}
