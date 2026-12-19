using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// rc8 report "my test character couldn't equip a Short Gun": the Short Gun asks for Shooting (SKILL_SHOT) Level 1 (VCO
/// Almanac 1.09 Schmied.data #21 'Short Gun': skill level 1), and a new captain knows only the sword (the starter Old
/// Cutlass), so it is refused with the skill named until Shooting is learned at a Skill Tutor; then it is worn, and a
/// right click on the worn gun (Select Equipped, how 2) puts it back on the bag's Equip page, not the ship's.
/// </summary>
[Collection("server")]
public sealed class GunWearTests
{
    private const string ShortGun = "IDName00003542";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;

    public GunWearTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    [ClientInstallFact]
    public async Task A_short_gun_needs_shooting_and_comes_off_into_the_bag()
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itgunwear", Password = "secret" });
        var heard = new List<string>();
        client.SystemMessageReceived += message => { lock (heard) heard.Add(message.Text); };
        using (client)
        {
            await client.JoinAsync("itgunwear");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
            ClientSession Session() => World.Sessions.First(s => s.Name == "itgunwear");
            T OnServer<T>(Func<ClientSession, T> action) { lock (World.Sync) return action(Session()); }
            bool Heard(string fragment) { lock (heard) return heard.Any(t => t.Contains(fragment, StringComparison.OrdinalIgnoreCase)); }
            int BagSlot() => OnServer(s => s.Bags[ViewId.BagEquip].FirstOrDefault(p => p.Value.Name == ShortGun).Key);
            bool Worn() => OnServer(s => s.Bags[ViewId.Equipped].Values.Any(i => i.Name == ShortGun));

            Assert.Equal(0, OnServer(s => s.SkillLevel("SKILL_SHOT")));
            Assert.True(OnServer(s => s.GiveItem(ShortGun, 1)), "gun not given");
            int slot = BagSlot();
            Assert.True(slot > 0, "the gun is not on the bag's Equip page");

            // a new captain: refused, and told which skill
            client.Command($"Select {ViewId.BagEquip} 2 {slot}");
            Assert.True(await client.PumpUntilAsync(() => Heard("Skill requirement not met"), Wait), "no refusal heard");
            Assert.True(Heard("Shooting Level 1") || Heard("SKILL_SHOT"), string.Join(" | ", heard));
            Assert.False(Worn());

            // with Shooting 1 it is worn
            client.Say("/skill shot 1");
            Assert.True(await client.PumpUntilAsync(() => OnServer(s => s.SkillLevel("SKILL_SHOT")) == 1, Wait), "/skill did not teach Shooting");
            client.Command($"Select {ViewId.BagEquip} 2 {BagSlot()}");
            Assert.True(await client.PumpUntilAsync(Worn, Wait), "the gun was not worn with Shooting 1");

            // right click on the worn gun: back on the bag's Equip page, nowhere else
            int worn = OnServer(s => s.Bags[ViewId.Equipped].First(p => p.Value.Name == ShortGun).Key);
            client.Command($"Select {ViewId.Equipped} 2 {worn}");
            Assert.True(await client.PumpUntilAsync(() => !Worn(), Wait), "the gun did not come off");
            Assert.True(BagSlot() > 0, "the gun is not back on the bag's Equip page");
            Assert.False(OnServer(s => new[] { ViewId.ShipEquip, ViewId.ShipArticle, ViewId.Cargo, ViewId.BagItems }
                .Any(v => s.Bags.TryGetValue(v, out var bag) && bag.Values.Any(i => i.Name == ShortGun))), "the gun went to another page");
        }
    }
}
