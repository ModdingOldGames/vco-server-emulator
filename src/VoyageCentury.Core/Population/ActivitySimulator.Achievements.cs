using System.Globalization;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Population;

/// <summary>Achievements of the simulated bots: the players' list, counters and pay (docs/design/achievements.md section 11).</summary>
public sealed partial class ActivitySimulator
{
    /// <summary>Seconds between two looks at a simulated bot's list: an hour, and a day while it catches up on its past [ours].</summary>
    private const int AchievementSeconds = 3600, AchievementCatchUpSeconds = 86_400;

    /// <summary>Pays what the bot has reached, like ClientSession.CheckAchievements.</summary>
    private void Achieve(PopulationBot bot, CharacterRecord record, long at, long now)
    {
        if (at < bot.NextAchievements) return;
        bot.NextAchievements = at + (now - at > AchievementCatchUpSeconds ? AchievementCatchUpSeconds : AchievementSeconds);
        CreditOldDeeds(bot, record);
        AchievementRules pay = Data.Rules.Achievements;
        VocationRules vocation = Data.Rules.Vocation;
        foreach ((AchievementDefinition line, int step) in AchievementBook.For(_context.Settings).Reached(record, _context.Achievements).ToList())
        {
            AchievementStep done = line.Steps[step];
            long experience = pay.Braked(vocation, pay.Experience(vocation, done.Level, done.Big), _progress.VocationLevel(record)), silver = pay.SilverOf(done.Level, done.Big);
            record.Achieved[line.StepId(step)] = new AchievedStep
            {
                Day = DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Exp = experience, Silver = silver,
            };
            if (done.Big) bot.Note(BotStories.AchievementNote + line.NameOf(step), at);
            _progress.AddMoney(record, silver);
            _progress.GainVocation(record, experience);
        }
    }

    /// <summary>A bot from before the achievements gets the marks its save and its own counters prove, without the pay: two hundred
    /// purses at once would push the market. True when it changed.</summary>
    public bool CreditOldDeeds(PopulationBot bot, CharacterRecord record)
    {
        if (record.AchievementsVersion >= AchievementBook.CurrentVersion) return false;
        if (record.AchievementsVersion == 0)
        {
            string? gathered = bot.Skill switch { "SKILL_LUMBER" => "wood", "SKILL_MINING" => "ore", "SKILL_HALIEUTICS" => "fish", _ => null };
            foreach ((string deed, long amount) in new (string, long)[]
            {
                ("kill", bot.Kills), ("voyage", bot.Voyages), ("craft", bot.Crafted), ("profit", bot.TradeProfit), ("rebuild", bot.ShipsRebuilt),
                ("wrecked", bot.Sinkings), ("dig", bot.Tally.GetValueOrDefault("treasure dug")), (gathered ?? "", bot.Gathered),
            })
                if (deed.Length > 0 && amount > 0) AchievementMeasures.Best(record, deed, amount);
        }
        _progress.VocationExperience(record);
        AchievementBook.For(_context.Settings).CreditOld(record, _context.Achievements, Data.Rules);
        return true;
    }

    private void DeedKill(CharacterRecord record, MonsterDefinition prey)
    {
        AchievementMeasures.Count(record, "kill");
        AchievementMeasures.Meet(record, "species", prey.Name);
        AchievementMeasures.Best(record, "strongest", prey.Level);
    }

    private static void DeedSunk(CharacterRecord record, SeaNpcDefinition ship)
    {
        if (ship.Boss) AchievementMeasures.Count(record, "seaboss");
        AchievementMeasures.Best(record, "piraterank", ship.Rank);
    }

    /// <summary>A place an activity ended in: the scene and, for a port's quay, its town.</summary>
    private void DeedPlace(CharacterRecord record, int scene)
    {
        AchievementMeasures measures = _context.Achievements;
        if (measures.Counts(scene)) AchievementMeasures.Meet(record, AchievementMeasures.Places, scene.ToString(CultureInfo.InvariantCulture));
        int town = scene / 1000 * 1000 + 1;
        if (scene % 1000 == 2 && measures.KindOf(town) == "city") AchievementMeasures.Meet(record, AchievementMeasures.Places, town.ToString(CultureInfo.InvariantCulture));
    }
}
