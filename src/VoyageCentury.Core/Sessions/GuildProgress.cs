using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Guild levels (docs/guides/guilds.md "Guild fund and level"): members raise the guild's commercialization (BusinessDegree)
/// with commercialization tasks, metals or timbers of one level handed in at the Guild Manager (0.70 task 99990000 "Task of
/// Guild Commercialization", client verb ReferConsTaskItem); the guild rises a level when the running total reaches the
/// level's figure (rules.json Guild.LevelCommerce). Silver given to the guild fund earns contribution (Guild.SilverPerContribution).
/// </summary>
public static class GuildProgress
{
    public static int TopLevel(GuildRules rules) => Math.Max(1, rules.LevelCommerce.Length - 1);

    /// <summary>The commercialization the next level needs, 0 at the top level.</summary>
    public static int NextLevelCommerce(GuildRules rules, Guild guild)
        => guild.Level < TopLevel(rules) ? rules.LevelCommerce[guild.Level + 1] : 0;

    /// <summary>Adds commercialization and raises the level as far as the total reaches; tells the members online.</summary>
    public static void AddCommerce(ServerContext context, Guild guild, int points)
    {
        if (points <= 0) return;
        GuildRules rules = context.Data.Rules.Guild;
        guild.Commerce = (int)Math.Min(int.MaxValue, (long)guild.Commerce + points);
        while (guild.Level < TopLevel(rules) && guild.Commerce >= rules.LevelCommerce[guild.Level + 1])
        {
            guild.Level++;
            GuildDirectory.Announce(context, guild, $"The guild {guild.Name} rises to level {guild.Level}: it now holds {guild.MemberLimit} members.");
        }
        GuildDirectory.SaveAll();
    }

    /// <summary>A member pays silver into the guild fund: one contribution point per SilverPerContribution silver.</summary>
    public static string Donate(ClientSession session, long amount)
    {
        if (session.Guild is not { } guild || guild.Member(session.Name) is not { } member) return "You belong to no guild.";
        if (amount <= 0) return "Name the silver you want to give to the guild fund.";
        if (amount > session.Money) return "You do not carry that much silver.";
        if ((long)guild.Fund + amount > int.MaxValue) return "The guild fund cannot hold that much more silver.";
        GuildRules rules = session.Context.Data.Rules.Guild;
        session.SetMoney(session.Money - amount);
        guild.Fund += (int)amount;
        int points = (int)(amount / Math.Max(1, rules.SilverPerContribution));
        member.Contribution = (int)Math.Min(int.MaxValue, (long)member.Contribution + points);
        GuildDirectory.SaveAll();
        GuildDirectory.RefreshLater(session, 200);
        return $"You give {amount:N0} silver to the fund of {guild.Name} (now {guild.Fund:N0})"
            + (points > 0 ? $" and earn {points} contribution." : $". Every {rules.SilverPerContribution:N0} silver earns 1 contribution.");
    }

    /// <summary>The highest task the member can hand in now: level n and its metal or timber, TaskBase - n of them.</summary>
    public static (int Level, string Item, int Count)? BestTask(ClientSession session)
    {
        GuildRules rules = session.Context.Data.Rules.Guild;
        for (int level = Math.Min(rules.TaskMetals.Count, 10); level >= 1; level--)
        {
            int count = Math.Max(1, rules.TaskBase - level);
            foreach (List<string> list in new[] { rules.TaskMetals, rules.TaskTimbers })
                if (list.Count >= level && session.Owned(list[level - 1]) >= count) return (level, list[level - 1], count);
        }
        return null;
    }

    /// <summary>Hands in one commercialization task: the materials go, the guild gains n commercialization, the member 50 n contribution.</summary>
    public static string HandInTask(ClientSession session)
    {
        if (session.Guild is not { } guild || guild.Member(session.Name) is not { } member) return "You belong to no guild.";
        GuildRules rules = session.Context.Data.Rules.Guild;
        if (BestTask(session) is not { } task)
        {
            string first = rules.TaskMetals.Count > 0 ? session.Context.Data.NameOf(rules.TaskMetals[0]) : "metal";
            return $"A commercialization task asks for {rules.TaskBase - 1} {first} or Level 1 Timber, fewer of a higher level (down to {rules.TaskBase - 10} of level 10).";
        }
        session.TakeOwned(task.Item, task.Count, "(guild task)");
        session.Deed("guildtask");
        int contribution = task.Level * Math.Max(0, rules.TaskContributionPerLevel);
        member.Contribution = (int)Math.Min(int.MaxValue, (long)member.Contribution + contribution);
        AddCommerce(session.Context, guild, task.Level);
        GuildDirectory.RefreshLater(session, 200);
        int next = NextLevelCommerce(rules, guild);
        return $"You hand in {task.Count} {session.Context.Data.NameOf(task.Item)}: {guild.Name} gains {task.Level} commercialization ({guild.Commerce:N0}"
            + (next > 0 ? $" of {next:N0} for level {guild.Level + 1}" : ", top level") + $") and you earn {contribution} contribution.";
    }

    /// <summary>One line on the guild's level for the Guild Manager and the chat command.</summary>
    public static string Status(ServerContext context, Guild guild)
    {
        GuildRules rules = context.Data.Rules.Guild;
        int next = NextLevelCommerce(rules, guild);
        return $"{guild.Name} is a level {guild.Level} guild with a fund of {guild.Fund:N0} silver and {guild.Commerce:N0} commercialization. "
            + (next > 0 ? $"Level {guild.Level + 1} needs {next:N0} commercialization." : "The guild is at the top level.");
    }
}
