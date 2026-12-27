using OpenVCO.Bots.Behaviours;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Team bots at sea (Soldier96 SEA-11, BOTS-04): they keep their place at the captain's speed and leave a fight when badly hit.</summary>
public sealed partial class PartySummonTests
{
    /// <summary>The far end of the longest clear course from a point.</summary>
    private static (float X, float Z) OpenCourse(NavGrid grid, float x, float z, float longest)
    {
        for (float length = longest; length > longest / 4; length -= longest / 12)
            for (int i = 0; i < 24; i++)
            {
                double a = i * Math.PI / 12;
                (float X, float Z) end = (x + (float)Math.Sin(a) * length, z + (float)Math.Cos(a) * length);
                if (grid.IsWalkable(end.X, end.Z) && grid.LineOfSightClear(x, z, end.X, end.Z)) return end;
            }
        throw new InvalidOperationException("no open water");
    }

    [ClientInstallTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Escorts_keep_their_places_astern_whatever_their_own_ships_can_do(bool ocean)
    {
        var (server, client, leader, bots) = await InviteCrew();
        await using var lifetime = server;
        using var player = client;
        var sea = SeaWorld.Of(server.Context);
        (float X, float Z) end = default;
        Locked(server, () =>
        {
            leader.ForceLand = false;
            var field = sea.Battlefield("crete")!;
            var pos = sea.EntranceAt(field, 0);
            if (ocean) leader.Travel(field.Map, new System.Numerics.Vector3(pos.X, 0, pos.Z));
            else leader.Travel(1024003);
            Assert.Equal(ocean, leader.OnOcean);
            Assert.True(leader.AtSea);
            Assert.All(bots, b => Assert.True(b.AtSea && b.Scene == leader.Scene));
            bots[0].SetSail(0.3f); // a ship that could not keep up by herself
            return true;
        });
        Assert.True(await WaitAsync(() => client.World.SceneId == leader.Scene, PartyWait, client));
        await Task.Delay(1500);
        Locked(server, () =>
        {
            (float x, float z) = leader.Mover!.Now();
            end = OpenCourse(leader.MovementGrid!, x, z, ocean ? 45 : 380);
            leader.MoveTo(end.X, end.Z);
            return true;
        });
        var late = new List<float>();
        var line = new System.Text.StringBuilder();
        long started = Environment.TickCount64;
        while (Environment.TickCount64 - started < 30000)
        {
            await WaitAsync(() => false, TimeSpan.FromMilliseconds(500), client);
            bool sailing = Locked(server, () =>
            {
                (float x, float z) = leader.Mover!.Now();
                if (leader.Mover.SpeedNow <= 0) return false;
                double seconds = (Environment.TickCount64 - started) / 1000.0;
                line.Append($" {seconds:F0}s");
                for (int i = 0; i < bots.Length; i++)
                {
                    float off = (float)Dist(bots[i].Mover!.Now(), PartyFormation.Slot(x, z, leader.Mover.HeadingNow(), i + 1, true, ocean: ocean));
                    line.Append($" {off:F1}");
                    if (seconds > 14) late.Add(off);
                }
                return true;
            });
            if (!sailing) break;
        }
        Say((ocean ? "ocean" : "offshore") + " distance from the place:" + line);
        Assert.NotEmpty(late);
        Assert.True(late.Max() < PartyFormation.Astern(ocean), $"up to {late.Max():F1} from their places:{line}");
    }

    [ClientInstallFact]
    public async Task A_badly_hit_escort_falls_back_and_a_medic_never_gives_hull_he_needs_more()
    {
        var (server, client, leader, bots) = await InviteCrew();
        await using var lifetime = server;
        using var player = client;
        var sea = SeaWorld.Of(server.Context);
        var medic = bots[0];
        var fighter = bots[1];
        Locked(server, () =>
        {
            foreach (var m in leader.Team!.Members) m.GrantSkill("SKILL_SEABATTLE", 80);
            leader.ForceLand = false;
            var field = sea.Battlefield("crete")!;
            var pos = sea.EntranceAt(field, 0);
            leader.Travel(field.Map, new System.Numerics.Vector3(pos.X, 0, pos.Z));
            TeamDirectory.SetRole(leader, medic.Name, "Medic");
            medic.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "WORK_USKILL_QX", Level = 1 });
            medic.SetSp(medic.MaxSp);
            medic.SetShipHull(medic.ShipHullMax * 7 / 10);
            leader.SetShipHull(leader.ShipHullMax * 7 / 10);
            return true;
        });
        // as badly off as the captain: he keeps his hull
        int had = medic.ShipHull;
        await WaitAsync(() => false, TimeSpan.FromSeconds(4), client);
        Assert.Equal(had, medic.ShipHull);
        Locked(server, () => { leader.SetShipHull(leader.ShipHullMax / 4); return true; });
        Assert.True(await WaitAsync(() => Locked(server, () => medic.ShipHull < had), PartyWait, client), "the medic did not help");

        Locked(server, () =>
        {
            Assert.True(sea.EnterBattlefield(leader, sea.Battlefield("crete")!, 0));
            leader.SetShipHull(leader.ShipHullMax);
            var first = sea.InScene(leader.Scene, leader.Copy).First(s => !s.Dead && !s.Gone);
            leader.TeleportTo(first.X + 12, first.Z);
            foreach (var b in bots) b.TeleportTo(first.X + 10, first.Z + (b == medic ? 5 : -5));
            Assert.True(leader.OnSeaObjectClicked(first.Definition.Id));
            return true;
        });
        Assert.True(await WaitAsync(() => Locked(server, () => fighter.SeaAutoFireTarget != 0), PartyWait, client), "no fight");
        Locked(server, () => { fighter.SetShipHull(fighter.ShipHullMax * 4 / 10); return true; });
        Assert.True(await WaitAsync(() => server.Population!.Host!.Handle(fighter.Name)!.Context.Stats.Retreats > 0, PartyWait, client), "she fought on");
    }
}
