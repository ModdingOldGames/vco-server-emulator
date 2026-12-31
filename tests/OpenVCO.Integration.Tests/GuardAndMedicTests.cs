using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

public sealed partial class PartySummonTests
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    /// <summary>What stands behind the hints of the hard quests: a captain with two live bots, one set to Guard and one to Medic, good potions for all
    /// three (QuestAudit.GoodPotions), against the foe itself (coordinator 2026-12-31). Five parties at a time on one server, each in a copy of its own.
    /// Won: the foe is dead and the captain never fell, as the simulator counts it. The result is only written down, whatever it is.</summary>
    [ClientInstallTheory]
    [InlineData("Caveman Chieftain", 1503018, 70, 10, 10)]
    [InlineData("Caveman Chieftain", 1503018, 70, 0, 10)]
    [InlineData("Mausoleum Guard Captain", 1058020, 57, 10, 5)]
    [InlineData("Guardian Beast", 1058021, 104, 10, 5)]
    public Task A_guard_and_a_medic_against_a_hard_foe(string foeName, int scene, int level, int behind, int fights) => FightsAsync(foeName, scene, level, behind, fights, 480);

    /// <summary>The same at the level from which the simulator lets this party win nine in ten (docs/hard-quests-1231.md).</summary>
    [ClientInstallTheory]
    [InlineData("Mausoleum Guard Captain", 1058020, 63, 10, 5)]
    [InlineData("Guardian Beast", 1058021, 105, 10, 5)]
    public Task At_the_level_the_table_names(string foeName, int scene, int level, int behind, int fights) => FightsAsync(foeName, scene, level, behind, fights, 1200);

    private async Task FightsAsync(string foeName, int scene, int level, int behind, int fights, int seconds)
    {
        int won = 0, fought = 0;
        for (int first = 0; first < fights; first += 5)
        {
            int crews = Math.Min(5, fights - first);
            (EmbeddedServer server, _) = await StartAsync(p => { p.Size = 2 * crews; p.MaxFullBots = 2 * crews; p.InitialAgeDaysMax = 0; p.FollowSummonSeconds = 4; });
            await using var lifetime = server;
            BotPopulation population = server.Population!;
            Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
            AllOffline(server);
            PopulationBot[] all = population.Bots.Take(2 * crews).ToArray();
            foreach (PopulationBot b in all) { b.Persona = "grinder"; Pin(server, b, 1024001, 8, 16); }
            bool?[] ends = await Task.WhenAll(Enumerable.Range(0, crews).Select(i => Task.Run(() => GuardAndMedic(server, all[2 * i].Name, all[2 * i + 1].Name, first + i, foeName, scene, level, behind, seconds))));
            fought += ends.Count(e => e != null);
            won += ends.Count(e => e == true);
        }
        Say($"RESULT {foeName}, level {level}, gear {(behind == 0 ? "of the level" : behind + " levels older")}, Guard and Medic: won {won} of {fought}");
        Assert.Equal(fights, fought);
    }

    /// <summary>One fight; null: it did not come about (written down why).</summary>
    private async Task<bool?> GuardAndMedic(EmbeddedServer server, string guardName, string medicName, int number, string foeName, int scene, int level, int behind, int seconds)
    {
        string captain = "Hardfight" + (char)('a' + number);
        ServerContext context = server.Context;
        GameData data = context.Data;
        using GameClient player = await JoinAsync(server, "hardfight" + number, captain);
        ClientSession leader = Locked(server, () => context.World.FindPlayer(captain)!);
        foreach (string name in new[] { guardName, medicName })
        {
            player.InviteToTeam(name);
            if (!await WaitAsync(() => Locked(server, () => leader.Team?.Members.Any(m => m.Name == name) == true), TimeSpan.FromSeconds(60), player)) { Say($"{captain}: no answer from {name}"); return null; }
        }
        ClientSession guard = Locked(server, () => leader.Team!.Members.Single(m => m.Name == guardName)), medic = Locked(server, () => leader.Team!.Members.Single(m => m.Name == medicName));
        ClientSession[] party = [leader, guard, medic];
        string[] parts = ["captain", "Guard", "Medic"], weapons = ["SKILL_SWORD", "SKILL_AXE", "SKILL_SWORD"];
        int[] routes = [1, 2, 5];
        string cabinet = level >= 101 ? "DJ007093" : level >= 51 ? "DJ007092" : "DJ007091";
        void Give(ClientSession s, string item, int amount) => typeof(ClientSession).GetMethod("ReceiveIntoBag", Hidden)!.Invoke(s, [item, data.PhotoOf(item), amount, "(test)", null]);
        void Dress(int at, int gear)
        {
            for (int i = 0; i < party.Length; i++)
            {
                if (party[i].Character.WorkRoute != routes[i]) { party[i].Character.WorkRoute = 0; party[i].Character.UniqueSkills.Clear(); }
                InstanceBalanceTests.EquipFighter(party[i], routes[i], weapons[i], at, gear);
                party[i].SetHp(party[i].MaxHp);
                party[i].SetSp(party[i].MaxSp);
            }
        }
        // into a copy of their own, by the rules of the door: at the highest level, and the floor before cleared
        InstanceDefinition place = InstanceDirectory.Of(context).Data.Instances.Single(i => i.Floors.Contains(scene));
        foreach (int floor in place.Floors.TakeWhile(f => f != scene).Append(scene))
        {
            bool inside = Locked(server, () =>
            {
                Dress(120, 120);
                if (place.EntryItem.Length > 0 && leader.Copy == 0) foreach (ClientSession s in party) Give(s, place.EntryItem, 1);
                if (!InstanceDirectory.Of(context).Admit(leader, floor, place.Key)) return false;
                leader.Travel(floor);
                return true;
            });
            if (!inside) { Say($"{captain}: not let into {floor}"); return null; }
            if (!await WaitAsync(() => player.World.SceneId == floor && Locked(server, () => leader.InWorld && leader.Copy != 0 && party.All(b => b.Scene == floor && b.Copy == leader.Copy)), TimeSpan.FromSeconds(60), player))
            {
                Say($"{captain}: not all came to {floor}: " + Locked(server, () => string.Join(", ", party.Select(b => $"{b.Name} {b.Scene}/{b.Copy}"))));
                return null;
            }
            if (floor != scene) Locked(server, () =>
            {
                foreach (MonsterDefinition m in data.Monsters.InScene(floor))
                {
                    MonsterState state = context.World.Monster(m, leader.Copy);
                    state.Hp = 0;
                    if (!state.Dead) state.GetType().GetProperty("Dead", Hidden)?.SetValue(state, true);
                }
                return 0;
            });
        }
        MonsterDefinition foe = data.Monsters.InScene(scene).Where(m => m.Name == foeName && m.SummonedBy.Length == 0).OrderBy(m => m.Id).First();
        Locked(server, () =>
        {
            // what they learned at the door's level is not theirs at this one
            foreach (ClientSession s in party) s.Character.UniqueSkills.Clear();
            Dress(level, Math.Max(1, level - behind));
            TeamDirectory.SetRole(leader, guardName, "Guard");
            TeamDirectory.SetRole(leader, medicName, "Medic");
            foreach (ClientSession s in party) { Give(s, QuestAudit.GoodHealing, QuestAudit.GoodCarried); Give(s, QuestAudit.GoodRecovery, QuestAudit.GoodCarried); }
            Give(medic, cabinet, 50);
            return 0;
        });
        await WaitAsync(() => false, TimeSpan.FromSeconds(5), player); // they learn the special skills of their part (PrepareCompanion)
        int[] healing = new int[3], recovery = new int[3], falls = new int[3], least = [100, 100, 100], fighting = new int[3], aimed = new int[3];
        bool[] down = new bool[3];
        int cabinets = 0, shield = 0, looks = 0, most = 0;
        string learned = Locked(server, () =>
        {
            for (int i = 0; i < 3; i++)
            {
                party[i].SetHp(party[i].MaxHp);
                party[i].SetSp(party[i].MaxSp);
                (healing[i], recovery[i]) = (party[i].Owned(QuestAudit.GoodHealing), party[i].Owned(QuestAudit.GoodRecovery));
                party[i].TeleportTo(foe.X + 1.5f, foe.Z);
            }
            cabinets = medic.Owned(cabinet);
            leader.StartAutoAttack(foe);
            return string.Join("; ", party.Skip(1).Select(b => $"{leader.Team!.Role(b)}: {string.Join(" ", b.Character.UniqueSkills.Select(u => $"{u.Key.Replace("WORK_USKILL_", "")} {u.Level}"))}"));
        });
        long begun = GameClock.TickCount64;
        string end = "time is up";
        while (GameClock.TickCount64 - begun < 1000L * seconds)
        {
            await WaitAsync(() => false, TimeSpan.FromMilliseconds(400), player);
            string? over = Locked(server, () =>
            {
                looks++;
                MonsterState state = context.World.Monster(foe, leader.Copy);
                for (int i = 0; i < 3; i++)
                {
                    if (party[i].Hp <= 0 && !down[i]) falls[i]++;
                    down[i] = party[i].Hp <= 0;
                    least[i] = Math.Min(least[i], 100 * party[i].Hp / party[i].MaxHp);
                    if (party[i].AutoAttackTarget != 0) fighting[i]++;
                    if (state.Target == party[i]) aimed[i]++;
                }
                if (guard.HasBuff("BF2034")) shield++;
                most = Math.Max(most, data.Monsters.InScene(scene).Count(m => context.World.Monster(m, leader.Copy) is { Dead: false, Target: { } target } && party.Contains(target)));
                if (state.Dead) return "won";
                if (leader.Hp <= 0) return "lost, the captain fell";
                // he drinks as the bots do: below 45 %, and not while one still works
                if (leader.Hp * 100L < leader.MaxHp * 45L && leader.Properties.Int("HealCondition") == 0
                    && leader.Items.FirstOrDefault(p => p.Value.Name == QuestAudit.GoodHealing) is { Value: not null } slot) leader.UseItem(slot.Key);
                if (leader.AutoAttackTarget == 0) leader.StartAutoAttack(foe);
                return null;
            });
            if (over == null) continue;
            end = over;
            break;
        }
        string line = Locked(server, () => $"{captain}: {foeName} at level {level}, gear {behind} older: {end} after {(GameClock.TickCount64 - begun) / 1000} s, foe left with {100L * Math.Max(0, context.World.Monster(foe, leader.Copy).Hp) / foe.Hp} %, up to {most} after them; "
            + string.Join("; ", Enumerable.Range(0, 3).Select(i => $"{parts[i]} ({party[i].MaxHp} HP) fell {falls[i]}, health at least {least[i]} %, struck {100 * fighting[i] / looks} %, was the foe's aim {100 * aimed[i] / looks} %, "
                + $"{healing[i] - party[i].Owned(QuestAudit.GoodHealing)} healing and {recovery[i] - party[i].Owned(QuestAudit.GoodRecovery)} recovery potions"))
            + $"; Guard's shield up {100 * shield / looks} %; Medic used {cabinets - medic.Owned(cabinet)} cabinets, SP left {100 * medic.Sp / Math.Max(1, medic.MaxSp)} %; {learned}");
        Say(line);
        return end == "won";
    }
}
