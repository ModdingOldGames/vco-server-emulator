using OpenVCO.Bots.Behaviours;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

public sealed partial class PartySummonTests
{
    private static readonly TimeSpan PartyWait = TimeSpan.FromSeconds(15);

    private async Task<(EmbeddedServer Server, GameClient Client, ClientSession Leader, ClientSession[] Bots)> InviteCrew(int count = 2, int summonSeconds = 900, string account = "partycheck")
    {
        (EmbeddedServer server, _) = await StartAsync(p =>
        {
            p.Size = 4;
            p.MaxFullBots = 4;
            p.InitialAgeDaysMax = 0; // keep recruits in range of the new captain's level for invitations
            p.FollowSummonSeconds = summonSeconds; // 900: no delayed teleport can mask an entry failure
        });
        try
        {
            var population = server.Population!;
            Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
            AllOffline(server);
            var bots = population.Bots.Take(count).ToArray();
            foreach (var b in bots)
            {
                b.Persona = "grinder";
                Pin(server, b, 1024001, 8, 16);
            }
            var client = await JoinAsync(server, account, "Partycheck");
            var leader = Locked(server, () => server.Context.World.FindPlayer("Partycheck")!);
            foreach (var b in bots)
            {
                client.InviteToTeam(b.Name);
                Assert.True(await WaitAsync(() => Locked(server, () => leader.Team?.Members.Any(m => m.Name == b.Name) == true),
                    TimeSpan.FromSeconds(45), client), $"no answer from {b.Name}");
            }
            var members = Locked(server, () => leader.Team!.Members.Skip(1).ToArray());
            Assert.True(await WaitAsync(() => client.World.Table("Team")?.Rows.Count == count + 1, PartyWait, client));
            client.SayOn(ChatChannel.Team, "all summon");
            Assert.True(await WaitAsync(() => members.All(m => Apart(server, m.Name, leader.Name) < 10), PartyWait, client));
            Say("Joined and summoned " + string.Join(", ", members.Select(m => m.Name)));
            return (server, client, leader, members);
        }
        catch { await server.DisposeAsync(); throw; }
    }

    /// <summary>Player report 2026-12-28: after leaving a team its bots could not be invited again ("Select a player first"): they had stayed a team of their own.
    /// So they still did for a captain whose account begins with "bot" (Codex, live tests 2): he was taken for one of them, and never saved.</summary>
    [ClientInstallTheory]
    [InlineData("partycheck")]
    [InlineData("bottest7")]
    public async Task Bots_of_a_team_the_player_left_can_be_invited_again(string account)
    {
        var (server, client, leader, bots) = await InviteCrew(account: account);
        await using var lifetime = server;
        using var player = client;
        Assert.False(leader.IsBot);
        Assert.True(leader.Persistent);
        player.LeaveTeam();
        Assert.True(await WaitAsync(() => Locked(server, () => leader.Team == null && bots.All(b => b.Team == null)), PartyWait, player), "the bots stayed a team");
        foreach (var bot in bots)
        {
            Assert.Contains(SelectionFunction.MakeTeam, Locked(server, () => leader.SelectionFunctionsFor(bot)));
            player.InviteToTeam(bot.Name);
            Assert.True(await WaitAsync(() => Locked(server, () => leader.Team?.Members.Contains(bot) == true), TimeSpan.FromSeconds(45), player), $"{bot.Name} did not come back");
        }
        // a bot that goes leaves the rest of the player's team as it is
        Locked(server, () => { TeamDirectory.Leave(bots[1]); return 0; });
        Assert.Equal(2, Locked(server, () => leader.Team!.Members.Count));
    }

    [Fact]
    public void Formation_rotates_with_the_captain_and_spaces_the_back_row()
    {
        Assert.Equal((8.5f, 17.5f), PartyFormation.Slot(10, 20, 0, 1, false));
        Assert.Equal((11.5f, 17.5f), PartyFormation.Slot(10, 20, 0, 2, false));
        Assert.Equal((7f, 16.25f), PartyFormation.Slot(10, 20, 0, 3, false));
        Assert.Equal((6.25f, 17f), PartyFormation.Slot(10, 20, 900, 4, false));
        Assert.Equal((8.5f, 14f), PartyFormation.Slot(10, 20, 0, 1, false, retreat: true));
        Assert.Equal((18.4f, 6f), PartyFormation.Slot(10, 20, 0, 2, true));
        Assert.Equal((12.1f, 16.5f), PartyFormation.Slot(10, 20, 0, 2, true, ocean: true));
    }

    [ClientInstallFact]
    public void Formation_finds_distinct_places_beside_the_treasure_room_wall()
    {
        var grid = OpenVCO.Formats.Navigation.NavGridCache.Get(TestEnvironment.ClientPath, 1601025);
        Assert.NotNull(grid);
        var places = new List<(float X, float Z)> { (-18.72f, -39.215f) };
        for (int i = 1; i <= 4; i++)
        {
            var slot = PartyFormation.Slot(places[0].X, places[0].Z, 1227, i, false, grid: grid);
            Assert.True(grid.IsWalkable(slot.X, slot.Z));
            Assert.All(places, other => Assert.True(Dist(slot, other) >= 1.65f, $"{other} overlaps {slot}"));
            places.Add(slot);
        }
    }

    [ClientInstallFact]
    public async Task Party_reforms_after_a_walk_and_holds_position_while_the_captain_stands()
    {
        var (server, client, leader, bots) = await InviteCrew(4);
        await using var lifetime = server;
        using var player = client;
        Locked(server, () =>
        {
            foreach (var m in leader.Team!.Members)
            {
                if (m.Scene != 1024002) m.Travel(1024002);
                m.TeleportTo(32, -40); // same start for every party member
            }
            return 0;
        });
        Assert.True(await WaitAsync(() => player.World.SceneId == 1024002, PartyWait, player));
        player.MoveTo(32, -28);
        bool Settled() => Locked(server, () =>
        {
            var captain = leader.Mover!;
            var (x, z) = captain.Now();
            if (z < -29 || captain.SpeedNow > 0) return false;
            for (int i = 0; i < bots.Length; i++)
            {
                var slot = PartyFormation.Slot(x, z, captain.Heading, i + 1, false);
                var bot = bots[i].Mover!;
                if (bot.SpeedNow > 0 || Dist(bot.Now(), slot) > 0.95f) return false;
            }
            return true;
        });
        string Positions() => Locked(server, () => string.Join(" / ", leader.Team!.Members.Select(m =>
            $"{m.Name} {m.Scene} {m.Mover!.Now()} heading {m.Mover.Heading} speed {m.Mover.SpeedNow}")));
        Assert.True(await WaitAsync(Settled, PartyWait, player), Positions());
        // Long enough for several AI decisions. Circling would send the outer pair running again.
        Assert.False(await WaitAsync(() => !Settled(), TimeSpan.FromSeconds(4), player), Positions());
    }

    [ClientInstallFact]
    public async Task Party_portrait_healing_buff_range_and_leader_loot_work_with_live_bots()
    {
        var (server, client, leader, bots) = await InviteCrew();
        await using var lifetime = server;
        using var player = client;
        var medic = bots[0];
        var guard = bots[1];
        static int Teach(ClientSession s, string key)
        {
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "WORK_USKILL_" + key, Level = 1 });
            s.SendSkillState();
            return s.Character.UniqueSkills.Count - 1;
        }
        int heal = Locked(server, () =>
        {
            Assert.True(leader.GiveItem("DJ007091", 3));
            leader.Character.WorkRoute = 5; // "Requires Level 1 Armed Businessman"
            leader.GrantSkill("SKILL_LEECHCRAFT", 80);
            leader.RefreshStats();
            leader.SetSp(leader.MaxSp);
            guard.SetHp(1);
            medic.SetSp(0);
            return Teach(leader, "KSZL");
        });
        client.Command($"TeamTarget {guard.ObjectId}");
        client.UseSkill(heal);
        Assert.True(await WaitAsync(() => Locked(server, () => guard.Hp > 1 && leader.Owned("DJ007091") == 2), PartyWait, client),
            $"cast failed, SP {leader.Sp}/{leader.MaxSp}, HP {guard.Hp}, selected {leader.SelectedPlayerId}, skill {WorkStuntCatalog.Find("WORK_USKILL_KSZL")?.Active}");
        client.Command("TeamLoot 1");
        Assert.True(await WaitAsync(() => Locked(server, () => leader.Team?.LootMode == 1), PartyWait, client));
        Locked(server, () =>
        {
            TeamDirectory.SetLoot(guard, 2);
            Assert.Equal(1, leader.Team!.LootMode);
            Assert.Equal("Medic", leader.Team.Role(medic));
            Assert.Equal("Guard", leader.Team.Role(guard));
            leader.SetHp(1);
            medic.GrantSkill("SKILL_LEECHCRAFT", 80);
            medic.RefreshStats();
            medic.SetSp(medic.MaxSp);
            Assert.True(medic.GiveItem("DJ007091", 5));
            medic.Character.WorkRoute = 5;
            Teach(medic, "JIJIU");
            Teach(medic, "HL");
            return true;
        });
        Assert.True(await WaitAsync(() => Locked(server, () => leader.Hp > 1 && leader.HasBuff("BF2037")), PartyWait, client),
            $"medic did not use First Aid, SP {medic.Sp}/{medic.MaxSp}");
        Locked(server, () => { medic.SetSp(medic.MaxSp); leader.SetHp(leader.MaxHp); return true; });
        Assert.True(await WaitAsync(() => Locked(server, () => leader.HasBuff("BF2038")), PartyWait, client), "no teammate Energy buff");
        Locked(server, () =>
        {
            int row = Teach(leader, "JIJIU");
            leader.SetSp(leader.MaxSp);
            leader.SelectTeammate(guard.ObjectId);
            guard.Travel(1026001);
            int before = leader.Sp;
            leader.UseUniqueSkill(row);
            Assert.Equal(before, leader.Sp);
            leader.SetHp(1);
            leader.SelectTeammate(leader.ObjectId);
            leader.SelectTeammate(guard.ObjectId);
            leader.UseUniqueSkill(row);
            Assert.Equal(before, leader.Sp);
            Assert.Equal(2, leader.Owned("DJ007091"));
            return true;
        });
    }

    [ClientInstallFact]
    public async Task Party_medic_trains_with_earned_points_revives_and_transfers_hull()
    {
        var (server, client, leader, bots) = await InviteCrew();
        await using var lifetime = server;
        using var player = client;
        var medic = bots[0];
        int originalScene = leader.Scene;
        Locked(server, () =>
        {
            medic.Character.WorkRoute = 5;
            medic.SetVocationLevel(120);
            medic.GrantSkill("SKILL_LEECHCRAFT", 100);
            medic.GrantSkill("SKILL_SEABATTLE", 100);
            medic.RefreshStats();
            medic.SetSp(medic.MaxSp);
            TeamDirectory.SetRole(leader, medic.Name, "Medic");
            return true;
        });
        Assert.True(await WaitAsync(() => Locked(server, () => medic.WorkStuntLevel("WORK_USKILL_FH") > 0 &&
            medic.WorkStuntLevel("WORK_USKILL_QX") > 0 && medic.WorkStuntLevel("WORK_USKILL_HL") > 0), PartyWait, client),
            $"training: {string.Join(',', medic.Character.UniqueSkills.Select(s => s.Key + s.Level))}");
        Locked(server, () =>
        {
            Assert.True(medic.WorkPointsSpent("Sea") <= medic.WorkPointsEarned("Sea"));
            Assert.True(medic.WorkPointsSpent("Land") <= medic.WorkPointsEarned("Land"));
            medic.SetSp(medic.MaxSp);
            leader.TakeBossDamage(new MonsterDefinition { Scene = leader.Scene, Name = "Training boss" }, leader.MaxHp * 10);
            Assert.Equal(0, leader.Hp);
            return true;
        });
        Assert.True(await WaitAsync(() => Locked(server, () => leader.Hp > 0 && leader.Scene == originalScene), PartyWait, client),
            $"revival failed with {medic.Sp}/{medic.MaxSp} SP, captain HP {leader.Hp} in {leader.Scene}");
        var sea = SeaWorld.Of(server.Context);
        var field = sea.Battlefield("crete")!;
        var pos = sea.EntranceAt(field, 0);
        int start = Locked(server, () =>
        {
            leader.ForceLand = false;
            leader.Travel(field.Map, new System.Numerics.Vector3(pos.X, 0, pos.Z));
            medic.SetSp(medic.MaxSp);
            medic.SetShipHull(medic.ShipHullMax);
            leader.SetShipHull(leader.ShipHullMax / 2);
            return leader.ShipHull;
        });
        Assert.True(await WaitAsync(() => Locked(server, () => leader.ShipHull > start && medic.ShipHull < medic.ShipHullMax),
            PartyWait, client), "medic did not transfer hull");
    }

    [ClientInstallFact]
    public async Task Party_guard_takes_threat_and_attacks_the_captains_dungeon_target()
    {
        var (server, client, leader, bots) = await InviteCrew();
        await using var lifetime = server;
        using var player = client;
        var guard = bots[1];
        var directory = InstanceDirectory.Of(server.Context);
        var boss = directory.BossOf(1601020)!;
        var state = Locked(server, () =>
        {
            Assert.True(leader.GiveItem("Prop00017", 1));
            foreach (var m in leader.Team!.Members)
            {
                InstanceBalanceTests.EquipFighter(m, 2, "SKILL_AXE", 120);
                m.SetHp(m.MaxHp);
            }
            Assert.True(directory.Admit(leader, boss.Scene));
            leader.Travel(boss.Scene);
            var enemy = server.Context.World.Monster(boss, leader.Copy);
            foreach (var m in leader.Team.Members) m.TeleportTo(enemy.X, enemy.Z);
            leader.StartAutoAttack(boss);
            enemy.Target = leader;
            return enemy;
        });
        Assert.True(await WaitAsync(() => Locked(server, () => guard.AutoAttackTarget == boss.Id && state.Target == guard &&
            state.Hp < boss.Hp), PartyWait, client), $"guard target {guard.AutoAttackTarget}, boss target {state.Target?.Name}");
    }

    [ClientInstallFact]
    public async Task Party_clears_hurricane_gates_and_routes_bot_kills_to_the_chosen_recipient()
    {
        var (server, client, leader, bots) = await InviteCrew();
        await using var lifetime = server;
        using var player = client;
        var directory = InstanceDirectory.Of(server.Context);
        var floors = directory.Data.Of(1601020)!.Floors;
        Locked(server, () =>
        {
            Assert.True(leader.GiveItem("Prop00017", 1));
            Assert.True(leader.GiveItem("Prop00018", 1));
            GameplayData.For(server.Context.Settings).LootTables["party-guarantee"] =
                [new LootDrop { Item = "IDName00004658" }];
            // Use the same loadout as the balance simulation. Patty executes anyone
            // under 4,000 HP on hit regardless of her base attack.
            foreach (var m in leader.Team!.Members)
            {
                bool guard = m == bots[1];
                InstanceBalanceTests.EquipFighter(m, guard ? 2 : 5, guard ? "SKILL_AXE" : "SKILL_SWORD", 120);
                Assert.True(m.MaxHp > 4000, $"{m.Name} has only {m.MaxHp} HP");
                m.SetHp(m.MaxHp);
            }
            return true;
        });
        // Keep real admission, copy, claims, attacks, kills and rewards. Shorten only
        // travel and isolate each boss from trash packs near the spawn point.
        static int CountLoot(ClientSession s) => s.Owned("IDName00004658") +
            s.Spoils.Values.Where(d => d.Item == "IDName00004658").Sum(d => d.Amount);
        int copy = 0;
        for (int i = 0; i < floors.Count; i++)
        {
            int floor = floors[i];
            if (floor == InstanceDirectory.Vault)
            {
                Locked(server, () =>
                {
                    var second = server.Context.Data.Monsters.Values.Single(m => m.Boss == "hurricane-5f-catalina");
                    var guard = server.Context.World.Monster(second, copy);
                    guard.Dead = false;
                    Assert.False(directory.Admit(leader, floor));
                    guard.Dead = true;
                    Assert.True(directory.Admit(leader, floor));
                    leader.Travel(floor);
                    Assert.Equal(copy, leader.Copy);
                    Assert.All(bots, m => Assert.True(m.Scene == floor && m.Copy == copy));
                    Assert.All(server.Context.Data.Monsters.Values.Where(m => m.Scene == floor),
                        m => Assert.True(server.Context.World.Monster(m, copy).Dead));
                    return true;
                });
                continue;
            }
            var boss = directory.BossOf(floor)!;
            var payment = Locked(server, () =>
            {
                Assert.True(directory.Admit(leader, floor), $"entry {floor}");
                leader.Travel(floor);
                if (i == 0) copy = leader.Copy;
                Assert.True(copy != 0 && copy == leader.Copy);
                Assert.All(bots, b => Assert.True(b.Scene == floor && b.Copy == copy, $"{b.Name} at {b.Scene}/{b.Copy} expected {floor}/{copy}"));
                Assert.Equal(0, leader.Owned("Prop00017"));
                if (i + 1 < floors.Count) Assert.False(directory.Admit(leader, floors[i+1]));
                foreach (var other in server.Context.Data.Monsters.Values.Where(m => m.Scene == floor && m.Id != boss.Id))
                    server.Context.World.Monster(other, copy).Dead = true;
                var state = server.Context.World.Monster(boss, copy);
                boss.Loot = "party-guarantee";
                // Also cap regeneration while the previous floor’s swing timer expires.
                state.Hp = boss.Hp = 1;
                boss.GoldMax = boss.Gold = 73;
                foreach (var m in leader.Team!.Members) m.TeleportTo(state.X, state.Z);
                Say($"{boss.Name} hp {string.Join(',', leader.Team.Members.Select(m => m.Hp))}");
                if (i == 0) TeamDirectory.SetLoot(leader, 1);
                if (i == 1) TeamDirectory.SetLoot(leader, 2);
                var recipient = leader.Team.Members[i == 0 ? 0 : (i - 1) % 3];
                long before = recipient.MoneyWithoutAchievements();
                var items = leader.Team.Members.Select(CountLoot).ToArray();
                bots[1].StartAutoAttack(boss);
                return (recipient, before, items);
            });
            Assert.True(await WaitAsync(() => Locked(server, () =>
            {
                if (server.Context.World.Monster(boss, copy).Dead) return bots.All(m => m.AutoAttackTarget == 0);
                if (bots[1].AutoAttackTarget == 0) bots[1].StartAutoAttack(boss);
                return false;
            }), PartyWait, client), $"boss {boss.Name} on {floor}, targets {string.Join(',', bots.Select(b => $"{b.Scene}/{b.Copy}/{b.Hp}/{b.AutoAttackTarget}"))}");
            Locked(server, () =>
            {
                Assert.Equal(payment.before + 73, payment.recipient.MoneyWithoutAchievements());
                for (int j = 0; j < leader.Team!.Members.Count; j++)
                {
                    var member = leader.Team.Members[j];
                    Assert.Equal(payment.items[j] + (member == payment.recipient ? 1 : 0), CountLoot(member));
                }
                return true;
            });
        }
    }

    [ClientInstallFact]
    public async Task Party_encounter_hitting_an_escort_brings_the_convoy_and_pays_one_selected_captain()
    {
        var (server, client, leader, bots) = await InviteCrew();
        await using var lifetime = server;
        using var player = client;
        var sea = SeaWorld.Of(server.Context);
        var target = Locked(server, () =>
        {
            leader.ForceLand = false;
            leader.Travel(1000001);
            sea.EnsureWorldSpawns(leader.Scene);
            var ring = sea.PlaceWorldShip("crete-rings", 0);
            Assert.All(bots, b => Assert.False(sea.MayAmbush(b)));
            Assert.True(sea.Engage(ring, bots[1]));
            Assert.False(leader.OnOcean);
            Assert.All(bots, b => Assert.True(b.AtSea && b.Scene == leader.Scene && b.Copy == leader.Copy));
            var enemy = Assert.Single(sea.EncounterShipsOf(leader));
            Assert.Same(leader, enemy.Owner);
            Assert.True(leader.OnSeaObjectClicked(enemy.Definition.Id));
            return enemy;
        });
        Assert.True(await WaitAsync(() => Locked(server, () => bots.Any(b => b.SeaAutoFireTarget == target.Definition.Id)), PartyWait, client),
            "escorts did not engage the offshore target");
        Locked(server, () =>
        {
            TeamDirectory.SetLoot(leader, 3, bots[0].Name);
            target.Definition.Gold = 93;
            var before = leader.Team!.Members.Select(m => m.Money).ToArray();
            bots[1].DamageSeaNpc(target, target.Hull + 1);
            Assert.True(target.Dead);
            Assert.Equal(before[0], leader.Money);
            Assert.Equal(before[1] + 93, bots[0].Money);
            Assert.Equal(before[2], bots[1].Money);
            return true;
        });
    }

    [ClientInstallFact]
    public async Task Party_sails_into_crete_fires_on_the_captains_target_and_returns_together()
    {
        var (server, client, leader, bots) = await InviteCrew();
        await using var lifetime = server;
        using var player = client;
        var sea = SeaWorld.Of(server.Context);
        var field = sea.Battlefield("crete")!;
        var pos = sea.EntranceAt(field, 0);
        Locked(server, () =>
        {
            foreach (var m in leader.Team!.Members) m.GrantSkill("SKILL_SEABATTLE", 80);
            leader.ForceLand = false;
            leader.Travel(field.Map, new System.Numerics.Vector3(pos.X, 0, pos.Z));
            Assert.All(bots, b => Assert.True(b.OnOcean && b.Scene == leader.Scene));
            return true;
        });
        Assert.True(await WaitAsync(() => client.World.SceneId == field.Map, PartyWait, client));
        // Move the captain far enough to distinguish real piloting from the arrival slot.
        var initial = Locked(server, () =>
        {
            leader.TeleportTo(pos.X + 45, pos.Z);
            return bots.Select(b => Apart(server, b.Name, leader.Name)).ToArray();
        });
        Assert.True(initial.Max() > 25, "test route should leave the arrival slots");
        Assert.True(await WaitAsync(() => bots.Select((b, i) => Apart(server, b.Name, leader.Name) < initial[i] - 3).All(v => v),
            PartyWait, client), $"escorts did not sail after captain ({string.Join(',', initial)} to {string.Join(',', bots.Select(b => Apart(server, b.Name, leader.Name)))})");
        Locked(server, () =>
        {
            leader.TeleportTo(pos.X, pos.Z);
            return true;
        });
        static int Ammo(ClientSession member) => member.Character.Ammunition?.Values.Sum() ?? 0;
        int stock = Locked(server, () => bots.Sum(Ammo));
        var target = Locked(server, () =>
        {
            Assert.True(sea.EnterBattlefield(leader, field, 0));
            Assert.All(bots, b => Assert.True(b.Copy == leader.Copy && sea.InBattlefield(b)));
            var first = sea.InScene(leader.Scene, leader.Copy).First(s => !s.Dead && !s.Gone);
            leader.TeleportTo(first.X + 12, first.Z);
            foreach (var b in bots) b.TeleportTo(first.X + 10, first.Z + (b == bots[0] ? 5 : -5));
            Assert.True(leader.OnSeaObjectClicked(first.Definition.Id));
            return first;
        });
        Assert.True(await WaitAsync(() => Locked(server, () => bots.Any(b => b.SeaAutoFireTarget == target.Definition.Id)),
            PartyWait, client), $"no bot focused {target.Definition.Id}, captain target {leader.SeaAutoFireTarget}. " +
            string.Join(", ", bots.Select(b =>
            {
                var ctx = server.Population!.Host!.Handle(b.Name)?.Context;
                return $"{b.Name}: {b.Scene}/{b.Copy} {ctx?.Stats.Behaviour}, leader {ctx?.Orders.PartyLeader}, focus {ctx?.See.PartyFocus}, shots at {b.SeaAutoFireTarget}";
            })));
        Assert.True(await WaitAsync(() => Locked(server, () => bots.Sum(Ammo) < stock), PartyWait, client),
            $"neither escort fired a broadside with {stock} ammunition");
        Locked(server, () =>
        {
            int quiet = sea.BattlefieldRules.LeaveQuietSeconds;
            try
            {
                sea.BattlefieldRules.LeaveQuietSeconds = 0;
                Assert.True(sea.LeaveBattlefield(leader));
            }
            finally { sea.BattlefieldRules.LeaveQuietSeconds = quiet; }
            Assert.True(leader.OnOcean);
            Assert.All(bots, b => Assert.True(b.OnOcean && b.Copy == 0));
            return true;
        });
    }
}
