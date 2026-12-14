using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace OpenVCO.Integration.Tests;

/// <summary>Set-up helpers for the 0.70 research rules (professions by level, fleets inside guilds).</summary>
internal static class Research070Helpers
{
    /// <summary>Sets a skill's level directly (core skills in Character.Skills, others in LearnedSkills).</summary>
    public static void SetSkill(ServerContext context, ClientSession session, string key, int level)
    {
        int id = context.Data.Creation.Skills.IndexOf(key);
        if (id >= 0)
        {
            SkillEntry? entry = session.Character.Skills.FirstOrDefault(s => s.Id == id);
            if (entry == null) session.Character.Skills.Add(new SkillEntry { Id = id, Level = level });
            else entry.Level = level;
        }
        else session.Character.LearnedSkills[key] = level;
    }

    /// <summary>Sets the vocation (0.70 profession) level directly, without the level-up lines (gates, route points, HP).</summary>
    public static void SetVocation(ServerContext context, ClientSession session, int level)
    {
        session.Character.VocationExp = context.Data.Rules.Vocation.TotalAt(level);
        session.RefreshStats();
        session.RefreshWorkProperties();
    }

    /// <summary>Founds a guild for the session on the server (relaxed founding rules, restored afterwards).</summary>
    public static Guild FoundGuild(ServerContext context, ClientSession session, string name)
    {
        GuildRules rules = context.Data.Rules.Guild;
        (int level, int fee, bool supporters) = (rules.FounderSkillLevel, rules.CreationFee, rules.RequireSupporters);
        try
        {
            rules.FounderSkillLevel = 1;
            rules.CreationFee = 1000;
            rules.RequireSupporters = false;
            session.SetMoney(session.Money + 1_000_000);
            GuildDirectory.OfferCreation(session, 0);
            GuildDirectory.Create(session, name, 3, "Test");
            return GuildDirectory.Find(context, name) ?? throw new InvalidOperationException($"guild {name} not founded");
        }
        finally
        {
            (rules.FounderSkillLevel, rules.CreationFee, rules.RequireSupporters) = (level, fee, supporters);
        }
    }
}
