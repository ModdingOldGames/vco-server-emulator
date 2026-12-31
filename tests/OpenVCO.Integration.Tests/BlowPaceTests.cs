using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The pace of monsters' blows on a monster timer that comes late (World.TickMonsters, one-second ticks, never early): with the due time
/// carried on (CombatRules.NextBlowAt) the average gap is the pace players had on a quiet computer before the repair, on a quiet and on a
/// busy computer alike; an enemy with its own interval (BlowEveryMs, the expeditions) strikes at exactly that. The old way (due = tick +
/// interval) is driven beside it, as measured on the running server 27/28 December 2026.
/// </summary>
public sealed class BlowPaceTests
{
    private static readonly CombatRuleSet Rules = new() { MonsterAttackMilliseconds = 2000 };

    /// <summary>Ticks of the one-second timer, each late by 0..maxLate ms; a blow on every tick at or after its due time. The average gap.</summary>
    private static double Drive(int interval, int maxLate, bool carried, int seconds = 3600, int seed = 1)
    {
        var random = new Random(seed);
        long due = 0, last = -1;
        double sum = 0;
        int gaps = 0;
        for (int tick = 1; tick <= seconds; tick++)
        {
            long now = tick * 1000L + random.Next(maxLate + 1);
            if (due == 0) due = now + interval / 2; // the first blow half an interval after it was provoked (World.Provoke)
            if (now < due) continue;
            if (last >= 0) { sum += now - last; gaps++; }
            last = now;
            due = carried ? CombatRules.NextBlowAt(due, now, interval) : now + interval;
        }
        return sum / gaps;
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1500)]
    [InlineData(2000)]
    [InlineData(2500)]
    public void A_late_timer_costs_no_blows_and_the_pace_is_what_players_had(int set)
    {
        int pace = CombatRules.MonsterBlowPace(Rules, set);
        foreach (int late in new[] { 20, 150 })
        {
            double gap = Drive(pace, late, carried: true);
            Assert.InRange(gap, pace * 0.98, pace * 1.02);
        }
        // before the repair: rounded up to the next whole second, a whole second slipping about half the time (quiet)
        double before = Drive(set, 20, carried: false);
        Assert.InRange(before, (set + 999) / 1000 * 1000, (set + 999) / 1000 * 1000 + 1000);
        if (set % 1000 != 0) Assert.InRange(before, pace - 20, pace + 20);
    }

    [Fact]
    public void The_paces_are_today_s_quiet_ones_and_the_set_pace_is_one_switch()
    {
        Assert.Equal(1400, CombatRules.MonsterBlowPace(Rules, 1000));
        Assert.Equal(2000, CombatRules.MonsterBlowPace(Rules, 1500));
        Assert.Equal(2500, CombatRules.MonsterBlowPace(Rules, 2000));
        Assert.Equal(3000, CombatRules.MonsterBlowPace(Rules, 2500));
        var set = new CombatRuleSet { MonsterAttackMilliseconds = 2000, MonsterLivePace = false };
        Assert.Equal(2000, CombatRules.MonsterAttackMilliseconds(set, new MonsterDefinition { Name = "Wolf" }));
        Assert.Equal(2500, CombatRules.MonsterAttackMilliseconds(Rules, new MonsterDefinition { Name = "Wolf" }));
    }

    [Fact]
    public void An_enemy_with_its_own_interval_strikes_at_exactly_that()
    {
        var enemy = new MonsterDefinition { Name = "Highwayman", BlowEveryMs = 2000 };
        int every = CombatRules.MonsterAttackMilliseconds(Rules, enemy);
        Assert.Equal(2000, every);
        foreach (int late in new[] { 20, 150 })
        {
            double gap = Drive(every, late, carried: true, seconds: 60);
            Assert.InRange(60_000 / gap, 29, 31); // thirty blows a minute, give or take one
        }
    }

    [Fact]
    public void After_a_break_the_rhythm_starts_afresh()
    {
        Assert.Equal(5000, CombatRules.NextBlowAt(due: 2500, now: 3000, interval: 2500)); // late by half a tick: carried on
        Assert.Equal(4000, CombatRules.NextBlowAt(due: 2000, now: 3010, interval: 2000)); // waited a whole tick: still carried on
        Assert.Equal(12_500, CombatRules.NextBlowAt(due: 2500, now: 10_000, interval: 2500)); // it walked for seconds: from now
        Assert.Equal(3500, CombatRules.NextBlowAt(due: 0, now: 1000, interval: 2500)); // never struck yet
    }
}
