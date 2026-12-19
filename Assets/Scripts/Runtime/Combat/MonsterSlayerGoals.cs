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
        /// <summary>Gil's prize and the mail flag the server sets once it is given (none for the telephone's goal).</summary>
        public readonly string Reward, Flag;
        public readonly string[] Names;
        public Goal(string label, int target, string reward, string flag, params string[] names)
        {
            Label = label; Target = target; Reward = reward; Flag = flag; Names = names;
        }
    }

    // showMonsterKillList's order.
    private static readonly Goal[] Goals =
    {
        new("Chất nhờn", 1000, "object_520", "Gil_Slime Charmer Ring", "Green Slime", "Frost Jelly", "Sludge", "Tiger Slime"),
        new("Hồn hư không", 150, "object_523", "Gil_Savage Ring", "Shadow Guy", "Shadow Shaman", "Shadow Brute", "Shadow Sniper"),
        new("Dơi", 200, "object_522", "Gil_Vampire Ring", "Bat", "Frost Bat", "Lava Bat", "Iridium Bat"),
        new("Bộ xương", 50, "hat_8", "Gil_Skeleton Mask", "Skeleton", "Skeleton Mage"),
        new("Côn trùng hang", 125, "weapon_13", "Gil_Insect Head", "Grub", "Fly", "Bug"),
        new("Duggy", 30, "hat_27", "Gil_Hard Hat", "Duggy", "Magma Duggy"),
        new("Tinh linh bụi", 500, "object_526", "Gil_Burglar's Ring", "Dust Spirit"),
        new("Cua đá", 60, "object_810", "Gil_Crabshell Ring", "Rock Crab", "Lava Crab", "Iridium Crab"),
        new("Xác ướp", 100, "hat_60", "Gil_Arcane Hat", "Mummy"),
        new("Pepper Rex", 50, "hat_50", "Gil_Knight's Helmet", "Pepper Rex"),
        new("Mãng xà", 250, "object_811", "Gil_Napalm Ring", "Serpent", "Royal Serpent"),
        new("Tinh linh dung nham", 150, null, null, "Magma Sprite", "Magma Sparker")
    };

    private static int Count(OnlineMonsterKillCount[] kills, Goal goal)
    {
        int total = 0;
        if (kills == null) return 0;
        foreach (var kill in kills)
            if (kill != null && Array.IndexOf(goal.Names, kill.name) >= 0) total += kill.count;
        return total;
    }

    /// <summary>AdventureGuild.gil: the prizes of reached goals that Gil still has.</summary>
    internal static System.Collections.Generic.List<string> WaitingRewards(OnlineGameSnapshot snapshot)
    {
        var rewards = new System.Collections.Generic.List<string>();
        if (snapshot == null) return rewards;
        foreach (Goal goal in Goals)
            if (goal.Reward != null && snapshot.milestones?.HasSeen(goal.Flag) != true &&
                Count(snapshot.monstersKilled, goal) >= goal.Target) rewards.Add(goal.Reward);
        return rewards;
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
