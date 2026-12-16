using System;
using System.Text;

/// <summary>
/// The Adventurer's Guild's monster slayer goals (AdventureGuild.showMonsterKillList,
/// willThisKillCompleteAMonsterSlayerQuest): the kill counts by name the server keeps
/// (Stats.specificMonstersKilled), summed by group, against each goal.
/// </summary>
internal static class MonsterSlayerGoals
{
    private readonly struct Goal
    {
        public readonly string Label;
        public readonly int Target;
        public readonly string[] Names;
        public Goal(string label, int target, params string[] names) { Label = label; Target = target; Names = names; }
    }

    // showMonsterKillList's order.
    private static readonly Goal[] Goals =
    {
        new("Chất nhờn", 1000, "Green Slime", "Frost Jelly", "Sludge", "Tiger Slime"),
        new("Hồn hư không", 150, "Shadow Guy", "Shadow Shaman", "Shadow Brute", "Shadow Sniper"),
        new("Dơi", 200, "Bat", "Frost Bat", "Lava Bat", "Iridium Bat"),
        new("Bộ xương", 50, "Skeleton", "Skeleton Mage"),
        new("Côn trùng hang", 125, "Grub", "Fly", "Bug"),
        new("Duggy", 30, "Duggy", "Magma Duggy"),
        new("Tinh linh bụi", 500, "Dust Spirit"),
        new("Cua đá", 60, "Rock Crab", "Lava Crab", "Iridium Crab"),
        new("Xác ướp", 100, "Mummy"),
        new("Pepper Rex", 50, "Pepper Rex"),
        new("Mãng xà", 250, "Serpent", "Royal Serpent"),
        new("Tinh linh dung nham", 150, "Magma Sprite", "Magma Sparker")
    };

    private static int Count(OnlineMonsterKillCount[] kills, Goal goal)
    {
        int total = 0;
        if (kills == null) return 0;
        foreach (var kill in kills)
            if (kill != null && Array.IndexOf(goal.Names, kill.name) >= 0) total += kill.count;
        return total;
    }

    /// <summary>The board's lines: "Chất nhờn 15/1000", a tick once a goal is reached.</summary>
    internal static string BoardText(OnlineMonsterKillCount[] kills, int first, int count)
    {
        var text = new StringBuilder();
        for (int i = first; i < Math.Min(Goals.Length, first + count); i++)
        {
            int killed = Count(kills, Goals[i]);
            text.Append('\n').Append(Goals[i].Label).Append(' ').Append(killed).Append('/').Append(Goals[i].Target);
            if (killed >= Goals[i].Target) text.Append(" ✓");
        }
        return text.ToString();
    }

    /// <summary>
    /// Stats.monsterKilled: a kill that reaches a goal shows "Stats.cs.5129" (the global message about
    /// visiting the Guild).
    /// </summary>
    internal static void AnnounceCompleted(OnlineMonsterKillCount[] before, OnlineMonsterKillCount[] after)
    {
        if (after == null) return;
        foreach (Goal goal in Goals)
            if (Count(before, goal) < goal.Target && Count(after, goal) >= goal.Target)
            {
                HudToast.Show("Bạn đã hoàn thành một mục tiêu diệt quái vật! Hãy đến gặp Gil ở Hội Mạo Hiểm để nhận thưởng.", null);
                return;
            }
    }
}
