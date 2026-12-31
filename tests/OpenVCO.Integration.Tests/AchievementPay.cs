using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace OpenVCO.Integration.Tests;

/// <summary>Achievements pay silver the moment they are done (docs/design/achievements.md): tests that count another payment to the
/// coin look at the purse without it, or let a captain begin with all of them.</summary>
internal static class AchievementPay
{
    public static long MoneyWithoutAchievements(this ClientSession session)
        => session.Money - session.AchievementSilver();

    /// <summary>What achievements have paid this captain so far, to the coin. Asked when a test sets the purse and again when it looks
    /// into it: the difference is what a step paid in between, which a busy computer may let fall there.</summary>
    public static long AchievementSilver(this ClientSession session)
        => session.Character.OldDeedsSilver + session.Character.Achieved.Values.Sum(done => done.Silver);

    /// <summary>Marks every step as done long ago, unpaid: none pays from here on.</summary>
    public static void HasEveryAchievement(this CharacterRecord record, ServerContext context)
    {
        foreach (AchievementDefinition line in AchievementBook.For(context.Settings).Achievements)
            for (int step = 0; step < line.Steps.Count; step++) record.Achieved.TryAdd(line.StepId(step), new AchievedStep { Old = true });
    }
}
