using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Land special skills as a player uses them: the F key's message, the values of the character window, the end of the state.</summary>
[Collection("server")]
public sealed class LandSkillTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public LandSkillTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    [Theory]
    [InlineData(6, 2, 7)] // Launch Stab level 1 with an Old Cutlass: was 6
    [InlineData(6, 20, 8)]
    [InlineData(50, 2, 51)]
    [InlineData(100, 20, 120)]
    [InlineData(0, 20, 0)]
    [InlineData(6, 0, 6)]
    public void A_skill_bonus_is_not_lost_to_whole_numbers(int value, int percent, int raised) => Assert.Equal(raised, CombatRules.Raised(value, percent));

    [Theory]
    [InlineData(2, 2, 1)] // the openers' reductions already took at least 1
    [InlineData(50, 2, 49)]
    [InlineData(0, 20, 0)]
    public void A_skill_reduction_takes_at_least_one(int value, int percent, int left) => Assert.Equal(left, CombatRules.Reduced(value, percent));

    [ClientInstallFact]
    public async Task Launch_Stab_at_level_1_shows_in_the_character_window_and_ends()
    {
        const string account = "launchstabone";
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        lock (World.Sync)
        {
            ClientSession s = World.Sessions.Single(x => x.Name == account);
            Research070Helpers.SetSkill(_fixture.Server!.Context, s, "SKILL_SWORD", 4);
            s.Character.Bags ??= [];
            s.Character.Bags[ViewId.Equipped] = new Dictionary<int, ItemStack> { [4] = new ItemStack { Name = "IDName00000347", Amount = 1 } }; // Cutlass, AddAT 4
            s.Character.UniqueSkills.Clear();
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_SWORD3", Level = 1 });
            s.SendSkillState();
            s.RefreshStats();
            s.SetSp(s.MaxSp);
        }
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("AT") == 6, Wait), "attack before: " + client.World.Self.Int("AT"));
        client.UseSkill(0);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("AT") == 7, Wait), "attack under Launch Stab: " + client.World.Self.Int("AT"));
        GameClock.Advance(TimeSpan.FromSeconds(20));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("AT") == 6, Wait), "attack after 20 s: " + client.World.Self.Int("AT"));
    }
}
