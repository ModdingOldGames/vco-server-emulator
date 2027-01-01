using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The early warning of low provisions (2027-01-01): ten minutes ahead, a third of a small hold, no flicker.</summary>
public sealed class ProvisionWatchTests
{
    private static readonly ShipRules Rules = new();

    [Theory]
    [InlineData(200, 10)]
    [InlineData(30, 10)]
    [InlineData(18, 6)]
    [InlineData(6, 2)]
    public void It_begins_ten_minutes_ahead_or_at_a_third_of_a_small_hold(double fullHold, double begins)
    {
        Assert.Equal(begins, ProvisionWatch.Begins(Rules, fullHold), 6);
        var watch = new ProvisionWatch();
        Assert.False(watch.Look(Rules, fullHold, fullHold, false, 0));
        Assert.False(watch.On, "a full hold warns");
        Assert.False(watch.Look(Rules, begins, fullHold, false, 1000));
        Assert.True(watch.Look(Rules, begins - 0.1, fullHold, false, 2000), "the captain is not told");
        Assert.True(watch.On);
    }

    [Fact]
    public void The_original_threshold_always_warns()
    {
        var watch = new ProvisionWatch();
        // at anchor two meals last long, but 0.70 warns below three days of the ship sheet
        Assert.True(watch.Look(Rules, 22, 300, true, 0));
        for (int s = 1; s < 60; s++) watch.Look(Rules, 22, 300, true, s * 1000);
        Assert.True(watch.On);
    }

    [Fact]
    public void A_short_stop_or_a_small_change_of_the_sails_does_not_switch_it()
    {
        var watch = new ProvisionWatch();
        watch.Look(Rules, 9.5, 200, false, 0);
        for (int s = 1; s < 120; s++) watch.Look(Rules, s % 2 == 0 ? 9.5 : 11, 200, false, s * 1000);
        Assert.True(watch.On, "a small change of the sails put it out");
        for (int s = 120; s < 128; s++) watch.Look(Rules, 100, 200, false, s * 1000);
        watch.Look(Rules, 9, 200, false, 128_000);
        Assert.True(watch.On, "a stop of eight seconds put it out");
        for (int s = 129; s <= 139; s++) watch.Look(Rules, 100, 200, false, s * 1000);
        Assert.False(watch.On, "the sails stay down and it still warns");
    }

    [Fact]
    public void The_chat_tells_it_once_a_leg()
    {
        var watch = new ProvisionWatch();
        Assert.True(watch.Look(Rules, 9, 200, false, 0));
        watch.Look(Rules, 100, 200, false, 1000);
        Assert.False(watch.Look(Rules, 100, 200, false, 12_000) || watch.On);
        Assert.False(watch.Look(Rules, 8, 200, false, 13_000), "told twice on one leg");
        Assert.True(watch.On);
        watch.InPort();
        Assert.False(watch.On);
        Assert.True(watch.Look(Rules, 9, 200, false, 14_000), "not told on the next leg");
    }

    [Fact]
    public void An_empty_hold_has_its_own_messages()
        => Assert.False(new ProvisionWatch().Look(Rules, 0, 200, true, 0));
}
