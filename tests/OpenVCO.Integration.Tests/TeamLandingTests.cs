using OpenVCO.Bots.Behaviours;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Soldier96, 2026-12-26: his bot team mate stayed "Away" after a voyage, on the island and in its caves. Team mates land with
/// the captain, and one left behind in a fight comes after him when the wait is over.</summary>
public sealed partial class PartySummonTests
{
    private static string Whereabouts(ClientSession leader) => string.Join(" / ", leader.Team!.Members.Select(m =>
        $"{m.Name} {m.Scene} copy {m.Copy} sea {m.AtSea} hp {m.Hp} fights {m.AutoAttackTarget}"));

    [ClientInstallFact]
    public async Task A_team_mate_left_behind_in_a_fight_comes_after_the_captain()
    {
        var (server, client, leader, bots) = await InviteCrew(1, summonSeconds: 4);
        await using var lifetime = server;
        using var player = client;
        var mate = bots[0];
        var foes = Locked(server, () =>
        {
            leader.Travel(1011999);
            Assert.Equal(1011999, mate.Scene);
            return server.Context.Data.Monsters.InScene(1011999).Where(m => m.Bounty == null && !m.Guard).Take(12).ToList();
        });
        // among attackers that never let her go: a new fight every moment, as in a maze full of skeletons
        void Fight()
        {
            if (mate.Scene != 1011999) return;
            mate.SetHp(mate.MaxHp);
            MonsterDefinition foe = foes.First(m => !server.Context.World.Monster(m, mate.Copy).Dead);
            var state = server.Context.World.Monster(foe, mate.Copy);
            state.Hp = foe.Hp;
            if (mate.AutoAttackTarget != foe.Id) mate.StartAutoAttack(foe);
        }
        Locked(server, () => { Fight(); Assert.NotEqual(0, mate.AutoAttackTarget); leader.Travel(1508001); Assert.Equal(1011999, mate.Scene); return true; });
        Assert.True(await WaitAsync(() => Locked(server, () => { Fight(); return mate.Scene == leader.Scene && mate.Copy == leader.Copy; }), PartyWait, client),
            Locked(server, () => Whereabouts(leader)));
    }

    [ClientInstallTheory]
    [InlineData(0)] // ships together: they land with him, however far astern they were
    [InlineData(1)] // every ship on her own: they come ashore after the wait
    public async Task Team_mates_land_with_the_captain(int oceanMode)
    {
        var (server, client, leader, bots) = await InviteCrew(2, summonSeconds: oceanMode == 0 ? 900 : 4);
        await using var lifetime = server;
        using var player = client;
        Locked(server, () =>
        {
            leader.ForceLand = false;
            leader.Travel(1024003);
            Assert.All(bots, b => Assert.True(b.AtSea && b.Scene == leader.Scene));
            TeamDirectory.SetOceanMode(leader, oceanMode);
            (float x, float z) = leader.Mover!.Now();
            (float X, float Z) far = OpenCourse(leader.MovementGrid!, x, z, 300);
            Assert.True(Dist((x, z), far) > 110);
            bots[0].TeleportTo(far.X, far.Z);
            leader.Travel(1024001);
            Assert.False(leader.AtSea);
            return true;
        });
        bool Ashore() => bots.All(b => !b.AtSea && b.Scene == leader.Scene && b.Copy == leader.Copy);
        if (oceanMode == 0) Assert.True(Locked(server, Ashore), Locked(server, () => Whereabouts(leader)));
        else Assert.True(await WaitAsync(() => Locked(server, Ashore), PartyWait, client), Locked(server, () => Whereabouts(leader)));
    }
}
