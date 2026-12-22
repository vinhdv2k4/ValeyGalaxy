using System.Collections.Generic;
using NpcDialogues;

public readonly struct NpcDialoguePage
{
    public readonly string Text;
    public readonly int PortraitIndex;
    /// <summary>Dialogue.showPortrait is off: the text tells what happens, nobody says it.</summary>
    public readonly bool Narration;
    /// <summary>The page is a question. A quick one ("$y") gets its reply in a box of its own.</summary>
    internal readonly IReadOnlyList<(string Label, System.Action Choose)> Answers;
    internal readonly bool IsQuick;

    public NpcDialoguePage(string text, int portraitIndex, bool narration = false) : this(text, portraitIndex, narration, null) { }

    internal NpcDialoguePage(string text, int portraitIndex, bool narration,
        IReadOnlyList<(string Label, System.Action Choose)> answers, bool quick = false)
    {
        Text = text;
        PortraitIndex = portraitIndex;
        Narration = narration;
        Answers = answers;
        IsQuick = quick;
    }
}

public static class NpcDialogue
{
    /// <summary>
    /// A text in the language of Dialogue.cs, all of it as the pages of one box: scenes, letters and the like.
    /// A villager's own talk goes through NpcTalk, which stops at "$e" and asks the questions.
    /// </summary>
    public static List<NpcDialoguePage> Parse(string raw, string farmerName, bool male = true)
    {
        var pages = new List<NpcDialoguePage>();
        if (string.IsNullOrWhiteSpace(raw)) return pages;
        DialogueFacts facts = NpcTalk.Facts(null);
        facts.Farmer = farmerName;
        facts.Male = male;
        var text = new DialogueText(raw, null, null, facts);
        while (!text.Finished)
        {
            DialogueScreen screen = text.Read();
            if (screen.Text.Length > 0) pages.Add(new NpcDialoguePage(screen.Text, screen.Portrait, screen.Narration));
            if (!text.Finished) text.Next();
        }
        return pages;
    }
}
