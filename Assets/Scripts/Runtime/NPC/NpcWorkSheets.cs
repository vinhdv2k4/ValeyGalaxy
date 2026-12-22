using System;
using UnityEngine;

/// <summary>The clothes a villager wears at work, on the map and in the portrait (Maru_Hospital, Shane_JojaMart, Sam_JojaMart).</summary>
public sealed class NpcWorkSheets : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        public string npc;
        public Texture2D sheet;
        public Texture2D portrait;
    }

    public Entry[] entries = Array.Empty<Entry>();

    internal Entry Find(string npc) => Array.Find(entries, entry => entry.npc == npc);
}
