using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The owner, 2026-12-30: "its ok if they are harder, players can always take bots". So four bots must be enough for the four quests that
/// got harder when the monsters went back to BBO's spots, for a captain of the quest's level in gear ten levels older.</summary>
[Collection("server")]
public sealed class QuestPartyTests(ServerFixture fixture, ITestOutputHelper output)
{
    /// <summary>Quest, the captain's level, the foe, its scene; and the point near which the way to it is barred (0 = not).</summary>
    public static readonly (int Quest, int Level, string Foe, int Scene, float X, float Z)[] Harder =
        [(838, 44, "Black Spider", 1505006, 0, 0), (840, 48, "Skeletal Knight", 1505007, 0, 0), (859, 70, "Caveman Chieftain", 1503018, 62, 147), (64201, 61, "Giant Lord", 1509011, 0, 0)];

    /// <summary>What the hint advises is enough: four companions against the foe that stands with the fewest others, the Chieftain with a Guard, a
    /// Medic and good potions (docs/hard-quests-1231.md). Until 31 December this asked for two ordinary companions against every one of the foes,
    /// which was never so: the other places and smaller parties are only written down. The way to the Chieftain has a test of its own
    /// (A_captain_alone_finds_a_way_round_to_the_Chieftain).</summary>
    [Client070InstallFact]
    public async Task Four_companions_win_the_four_harder_quests()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "questparty", Password = "secret", ClientVersion = OpenVCO.Protocol.ProtocolVersion.V070 });
        await client.JoinAsync("questparty");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        ServerContext context = fixture.Server.Context;
        var short_ = new List<string>();
        lock (context.World.Sync)
        {
            var audit = new QuestAudit(context, context.World.FindPlayer("questparty")!);
            List<MonsterDefinition> Beside(MonsterDefinition m, float reach) => context.Data.Monsters.InScene(m.Scene).Where(o => o.Id != m.Id && o.Aggressive && !o.Guard && o.Bounty == null
                && o.SummonedBy.Length == 0 && QuestAudit.Far(o.X, o.Z, m.X, m.Z) <= reach).OrderBy(o => QuestAudit.Far(o.X, o.Z, m.X, m.Z)).ToList();
            foreach (var (quest, level, foe, scene, x, z) in Harder)
            {
                List<MonsterDefinition> all = context.Data.Monsters.InScene(scene).Where(m => m.SummonedBy.Length == 0 && m.Aggressive).ToList();
                var foes = all.Where(m => m.Name == foe).Select(m => (What: "goal", Monster: m)).ToList();
                Assert.NotEmpty(foes);
                if (x != 0) foes.AddRange(all.Where(m => m.Name != foe && QuestAudit.Far(m.X, m.Z, x, z) <= 12).Select(m => ("way", m)));
                foreach ((string what, MonsterDefinition m) in foes)
                    // 10 m: who sees the captain at that place; 17 m: who may have strolled up to it as well
                    foreach (float reach in new[] { 10f, 17f })
                    {
                        List<MonsterDefinition> beside = Beside(m, reach);
                        if (reach > 10 && beside.Count == Beside(m, 10).Count) continue;
                        string line = $"{quest} level {level}, {what} {m.Name} {m.Id} at ({m.X:0}, {m.Z:0}) with {beside.Count} within {reach:0} m";
                        foreach (int men in new[] { 1, 2, 3, 5 })
                        {
                            (int lives, int everybody, int seconds) = audit.PartyWins(m, beside, level, men);
                            line += $"; {men - 1} companions: {lives} % (nobody falls {everybody} %, {seconds} s)";
                        }
                        output.WriteLine(line);
                    }
                bool mixed = foe == "Caveman Chieftain";
                MonsterDefinition easiest = audit.Easiest(foe);
                int percent = audit.NineInTen(easiest, level, 5, mixed, fights: 100, all: true, supplied: mixed).Percent;
                output.WriteLine($"{quest} level {level}, {foe} {easiest.Id} with four companions{(mixed ? ", a Guard and a Medic among them" : "")}: {percent} %");
                if (percent < 90) short_.Add($"{quest} {foe} {easiest.Id}: {percent} %");
            }
        }
        Assert.True(short_.Count == 0, string.Join("; ", short_));
    }

    /// <summary>What the Caveman Chieftain of quest 859 and the Sorcerers on the way to him ask of a party: by level, in ordinary and in the best gear.
    /// Only written down, to decide with.</summary>
    [Client070InstallFact]
    public async Task What_a_party_needs_for_quest_859()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "questneed", Password = "secret", ClientVersion = OpenVCO.Protocol.ProtocolVersion.V070 });
        await client.JoinAsync("questneed");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        ServerContext context = fixture.Server.Context;
        lock (context.World.Sync)
        {
            var audit = new QuestAudit(context, context.World.FindPlayer("questneed")!);
            List<MonsterDefinition> all = context.Data.Monsters.InScene(1503018).Where(m => m.SummonedBy.Length == 0 && m.Aggressive).ToList();
            MonsterDefinition chief = all.Single(m => m.Name == "Caveman Chieftain"), first = all.Where(m => m.Name == "Caveman Champion").MinBy(m => QuestAudit.Far(m.X, m.Z, 62, 147))!;
            List<MonsterDefinition> sorcerers = all.Where(m => m.Name == "Caveman Sorcerer").OrderBy(m => QuestAudit.Far(m.X, m.Z, 62, 147)).ToList();
            List<MonsterDefinition> By(MonsterDefinition m) => all.Where(o => o.Id != m.Id && QuestAudit.Far(o.X, o.Z, m.X, m.Z) <= 10).ToList();
            var fights = new (string What, MonsterDefinition Foe, List<MonsterDefinition> Beside)[]
            {
                ("the Chieftain", chief, By(chief)), ($"a Sorcerer alone ({sorcerers[1].X:0}, {sorcerers[1].Z:0})", sorcerers[1], By(sorcerers[1])),
                ($"the Sorcerer on the way ({sorcerers[0].X:0}, {sorcerers[0].Z:0}) and {By(sorcerers[0]).Count} more", sorcerers[0], By(sorcerers[0])),
                ("the way without a Sorcerer", first, By(first).Where(m => m.Name != "Caveman Sorcerer").ToList()),
            };
            foreach (var (what, foe, beside) in fights)
                foreach (int behind in new[] { 10, 0 })
                    foreach (int level in new[] { 50, 70, 80 })
                        output.WriteLine($"{what}, level {level}, gear {(behind == 0 ? "of the level" : "ten levels older")}: " + string.Join(", ", new[] { 2, 3, 5 }.Select(men =>
                            audit.PartyWins(foe, beside, level, men, 60, behind) is var (lives, everybody, seconds) ? $"{men - 1} with him {lives} % (nobody falls {everybody} %, {seconds} s)" : "")));
        }
    }

    /// <summary>The quests whose foe four companions of the quest's own level do not beat, and that foe.</summary>
    private static readonly (int Quest, string Foe)[] Hard =
    [
        (86, "Taskmaster Rowan"), (119, "Grave Robber Leader Dante"), (613, "Evil Beast Trainer"), (618, "Giant Lizard"), (620, "Caveman Chieftain"), (622, "Guardian Beast"), (623, "Evil Mage Image"),
        (624, "Mayan Clan Leader"), (625, "Mayan King"), (672, "Shogun"), (683, "Guardian Beast"), (820, "King Sea Serpent"), (850, "Shogun"), (853, "Guarding Elftiger"), (859, "Caveman Chieftain"),
        (863, "Guardian Beast"), (878, "Lord of Pharaoh"), (880, "Guardian Beast"), (60802, "Dragon Lizard"), (64202, "Giant sea Serpent"), (65002, "Animated Golden Buddha"), (90150, "Harold VII"),
        (4060050, "Gorilla"), (4070050, "Mausoleum Guard Captain"), (5240200, "Viking Swordsman"), (5340250, "King Kong"), (5410200, "Goblin Spearman"), (5461050, "Shogun"),
    ];

    /// <summary>The table for the owner: from which weapon skill the captain wins nine fights in ten with two and with four companions, as they come
    /// and with one who takes the blows and one who heals. Only written down, one line a foe and level as it is known, ';' between the columns.</summary>
    [Client070InstallFact]
    public async Task From_which_level_the_hard_quests_are_won()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "questhard", Password = "secret", ClientVersion = OpenVCO.Protocol.ProtocolVersion.V070 });
        await client.JoinAsync("questhard");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        ServerContext context = fixture.Server.Context;
        string file = Environment.GetEnvironmentVariable("OPENVCO_HARD_QUESTS") ?? "";
        void Say(string line)
        {
            output.WriteLine(line);
            if (file.Length > 0) File.AppendAllText(file, line + "\n");
        }
        lock (context.World.Sync)
        {
            var audit = new QuestAudit(context, context.World.FindPlayer("questhard")!);
            foreach ((string name, int level, int behind) in new[] { ("Caveman Chieftain", 70, 10), ("Caveman Chieftain", 70, 0), ("Mausoleum Guard Captain", 57, 10), ("Guardian Beast", 104, 10) })
            {
                var (_, percent, seconds) = audit.NineInTen(audit.Easiest(name), level, 3, mixed: true, behind, 100, all: true, supplied: true);
                output.WriteLine($"simulated as in GuardAndMedicTests: {name} at {level}, gear {behind} older: {percent} %, {seconds} s");
            }
            Say("quests;foe;foe_level;hp;attack;scene;own_rules;beside;at;gear_behind;two;two_mixed;four;four_mixed;two_mixed_supplied;four_mixed_supplied");
            foreach (var group in Hard.Select(h => (h.Quest, h.Foe, At: audit.WeaponOf(audit.Book.Quests.Single(q => q.Id == h.Quest)))).GroupBy(h => (h.Foe, h.At)))
            {
                MonsterDefinition foe = audit.Easiest(group.Key.Foe);
                foreach (int behind in new[] { 10, 0 })
                {
                    string From(int men, bool mixed, bool supplied = false)
                    {
                        int at = group.Key.At;
                        if (audit.NineInTen(foe, at, men, mixed, behind, supplied: supplied).Yes) return at.ToString();
                        if (!audit.NineInTen(foe, 120, men, mixed, behind, supplied: supplied).Yes)
                            return $"never ({audit.NineInTen(foe, 120, men, mixed, behind, 20, all: true, supplied: supplied).Percent} % at 120)";
                        (int lost, int won) = (at, 120);
                        while (won - lost > 1)
                        {
                            int half = (lost + won) / 2;
                            if (audit.NineInTen(foe, half, men, mixed, behind, supplied: supplied).Yes) won = half; else lost = half;
                        }
                        return won.ToString();
                    }
                    Say(string.Join(";", string.Join("/", group.Select(g => g.Quest)), foe.Name, foe.Level, foe.Hp, foe.Attack, foe.Scene, foe.Boss.Length > 0, audit.Neighbours(foe).Count, group.Key.At, behind,
                        From(3, false), From(3, true), From(5, false), From(5, true), From(3, true, true), From(5, true, true)));
                }
            }
        }
    }

    /// <summary>Figures for the owner's decision on 859, 620 and 679 (all the Chieftain): the level from which a captain alone, with one, two and four
    /// companions wins nine fights in ten, and how much weaker the Chieftain would have to be at the levels they are offered at. And what 696 and
    /// 90150 ask for. Only written down.</summary>
    [Client070InstallFact]
    public async Task What_the_Chieftain_quests_and_the_two_of_Hurricane_Island_ask_for()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "questask", Password = "secret", ClientVersion = OpenVCO.Protocol.ProtocolVersion.V070 });
        await client.JoinAsync("questask");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        ServerContext context = fixture.Server.Context;
        lock (context.World.Sync)
        {
            var audit = new QuestAudit(context, context.World.FindPlayer("questask")!);
            List<MonsterDefinition> By(MonsterDefinition m) => context.Data.Monsters.InScene(m.Scene).Where(o => o.Id != m.Id && o.Aggressive && !o.Guard && o.Bounty == null && o.SummonedBy.Length == 0
                && QuestAudit.Far(o.X, o.Z, m.X, m.Z) <= 10).ToList();
            // the first level at which they win nine in ten, up to 120
            string From(MonsterDefinition foe, List<MonsterDefinition> beside, int men, int behind)
            {
                int Won(int level) => audit.PartyWins(foe, beside, level, men, 60, behind).Lives;
                if (Won(120) < 90) return $"never ({Won(120)} % at 120)";
                (int lost, int won) = (45, 120);
                while (won - lost > 1)
                {
                    int at = (lost + won) / 2;
                    if (Won(at) >= 90) won = at; else lost = at;
                }
                return won.ToString();
            }
            string[] with = ["alone", "with one", "with two", "with three", "with four"];
            MonsterDefinition chief = context.Data.Monsters.InScene(1503018).Single(m => m.Name == "Caveman Chieftain");
            foreach (int behind in new[] { 10, 0 })
                output.WriteLine($"the Chieftain ({chief.Hp} HP, attack {chief.Attack}), nine in ten won from level, gear {(behind == 0 ? "of the level" : "ten levels older")}: "
                    + string.Join(", ", new[] { 1, 2, 3, 5 }.Select(men => $"{with[men - 1]} {From(chief, By(chief), men, behind)}")));
            MonsterDefinition Weaker(int percent, bool attackToo)
            {
                MonsterDefinition copy = System.Text.Json.JsonSerializer.Deserialize<MonsterDefinition>(System.Text.Json.JsonSerializer.Serialize(chief))!;
                copy.Hp = Math.Max(1, chief.Hp * percent / 100);
                if (attackToo) copy.Attack = Math.Max(1, chief.Attack * percent / 100);
                return copy;
            }
            foreach ((int quest, int level) in new[] { (620, 50), (859, 70), (679, 80) })
                foreach (int men in new[] { 1, 3, 5 })
                    foreach (bool attackToo in new[] { true, false })
                    {
                        int Won(int percent) => audit.PartyWins(Weaker(percent, attackToo), By(chief), level, men, 60).Lives;
                        (int won, int lost) = (0, 101);
                        while (lost - won > 1)
                        {
                            int at = (lost + won) / 2;
                            if (Won(at) >= 90) won = at; else lost = at;
                        }
                        output.WriteLine($"{quest} at {level}, {with[men - 1]}, gear ten levels older: nine in ten won when the Chieftain has {won} % of his health{(attackToo ? " and attack" : ", his attack as it is")}");
                    }
            foreach ((int quest, string name, int scene, float x, float z) in new[] { (696, "Hilton Lace", 1601024, 0f, 0f), (696, "Manic Hound", 1601024, -215f, 46f), (696, "Grave Robber Leader Dante", 0, 0f, 0f),
                (90150, "Harold VII", 1601025, 0f, 0f), (90150, "Pirate's Holy Gun", 1601025, 55f, -21f), (90150, "Stealthy Pirate", 1601025, 56f, -20f), (90150, "Peter. Hoiin", 0, 0f, 0f) })
            {
                MonsterDefinition? foe = context.Data.Monsters.Values.Where(m => m.Name == name && m.Scene > 0 && (scene == 0 || m.Scene == scene)).OrderBy(m => QuestAudit.Far(m.X, m.Z, x, z)).FirstOrDefault();
                if (foe == null) { output.WriteLine($"{quest}: {name} stands nowhere"); continue; }
                List<MonsterDefinition> beside = By(foe);
                output.WriteLine($"{quest} at 91: {name} {foe.Id} (level {foe.Level}, {foe.Hp} HP, attack {foe.Attack}) at {foe.X:0}, {foe.Z:0} in {foe.Scene} with {beside.Count}, gear ten levels older / of the level: "
                    + string.Join(", ", new[] { 1, 3, 5 }.Select(men => $"{with[men - 1]} {audit.PartyWins(foe, beside, 91, men, 60).Lives} / {audit.PartyWins(foe, beside, 91, men, 60, 0).Lives} %")) + $"; with four nine in ten from {From(foe, beside, 5, 10)}");
            }
        }
    }

    /// <summary>The offer says it before the captain accepts, in the words the hard quests already have.</summary>
    [Client070InstallFact]
    public async Task The_offer_of_each_of_them_advises_companions()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "questmark", Password = "secret", ClientVersion = OpenVCO.Protocol.ProtocolVersion.V070 });
        await client.JoinAsync("questmark");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        ServerContext context = fixture.Server.Context;
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer("questmark")!;
            foreach (var (quest, level, foe, _, _, _) in Harder)
            {
                InstanceBalanceTests.EquipFighter(s, 0, "SKILL_SWORD", level);
                string says = s.AdviceText(QuestBook.For(context.Settings).Find(quest)!);
                output.WriteLine($"{quest}: {says}");
                Assert.Contains(foe, says);
                Assert.Contains("companions", says);
            }
        }
    }
}

public sealed partial class PartySummonTests
{
    /// <summary>The same with real bots on a real server: the captain strikes the foe where the fewest stand beside it, then whoever is after his party;
    /// ten of the apothecary's potions each time. Every fight has a server of its own: a foe set alive again behind the bots' backs stays dead
    /// in their eyes, and they left the captain alone (first run, 2026-12-30). Written down; the figures that count are those of QuestPartyTests.</summary>
    [ClientInstallTheory]
    [InlineData(838, 2, 1)]
    [InlineData(838, 2, 2)]
    [InlineData(840, 2, 1)]
    [InlineData(840, 2, 2)]
    [InlineData(64201, 2, 1)]
    [InlineData(64201, 2, 2)]
    [InlineData(859, 4, 1)]
    public async Task Party_bots_help_with_a_harder_quest(int quest, int companions, int fight)
    {
        var (_, level, foeName, scene, _, _) = QuestPartyTests.Harder.Single(h => h.Quest == quest);
        var (server, client, leader, bots) = await InviteCrew(companions, account: $"harder{quest}{fight}");
        await using var lifetime = server;
        using var player = client;
        ServerContext context = server.Context;
        Locked(server, () => { InstanceDirectory.Of(context).Admit(leader, scene); leader.Travel(scene); return 0; });
        Assert.True(await WaitAsync(() => player.World.SceneId == scene && Locked(server, () => bots.All(b => b.Scene == scene && b.Copy == leader.Copy)), PartyWait, player), "the bots did not come along");
        List<MonsterDefinition> all = context.Data.Monsters.InScene(scene).Where(m => m.SummonedBy.Length == 0 && m.Aggressive).ToList();
        int Beside(MonsterDefinition m) => all.Count(o => o.Id != m.Id && QuestAudit.Far(o.X, o.Z, m.X, m.Z) <= 17);
        MonsterDefinition foe = all.Where(m => m.Name == foeName).OrderBy(Beside).ThenBy(m => m.Id).First();
        ClientSession[] party = [leader, .. bots];
        string[] weapons = ["SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE"];
        int heal = context.Data.Items.Goods["IDName00003637"].Heal, cool = Math.Max(1000, ItemCatalog.Number("IDName00003637", "CoolTime"));
        Locked(server, () =>
        {
            for (int i = 0; i < party.Length; i++)
            {
                InstanceBalanceTests.EquipFighter(party[i], 0, weapons[i % weapons.Length], level, Math.Max(1, level - 10));
                party[i].SetHp(party[i].MaxHp);
            }
            foreach (ClientSession s in party) s.TeleportTo(foe.X + 1.5f, foe.Z);
            leader.StartAutoAttack(foe);
            return 0;
        });
        int potions = 10, least = 100, most = 0, looks = 0;
        int[] fought = new int[bots.Length], lowest = Enumerable.Repeat(100, bots.Length).ToArray();
        long begun = GameClock.TickCount64, nextPotion = 0;
        string end = "time is up";
        while (GameClock.TickCount64 - begun < 150_000)
        {
            await WaitAsync(() => false, TimeSpan.FromMilliseconds(500), player);
            string? over = Locked(server, () =>
            {
                looks++;
                for (int i = 0; i < bots.Length; i++)
                {
                    if (bots[i].AutoAttackTarget != 0) fought[i]++;
                    lowest[i] = Math.Min(lowest[i], 100 * bots[i].Hp / bots[i].MaxHp);
                }
                if (leader.Hp <= 0) return "the captain fell";
                least = Math.Min(least, 100 * leader.Hp / leader.MaxHp);
                if (leader.Hp * 2 < leader.MaxHp && potions > 0 && GameClock.TickCount64 >= nextPotion)
                {
                    potions--;
                    nextPotion = GameClock.TickCount64 + cool;
                    leader.SetHp(Math.Min(leader.MaxHp, leader.Hp + heal));
                }
                List<MonsterDefinition> after = all.Where(m => context.World.Monster(m, leader.Copy) is { Dead: false, Target: { } target } && party.Contains(target)).ToList();
                most = Math.Max(most, after.Count);
                bool down = context.World.Monster(foe, leader.Copy).Dead;
                if (down && after.Count == 0) return "won";
                if (leader.AutoAttackTarget == 0 && (down ? after.FirstOrDefault() : foe) is { } next) leader.StartAutoAttack(next);
                return null;
            });
            if (over == null) continue;
            end = over;
            break;
        }
        Say($"{quest} level {level}, {foe.Name} {foe.Id} with {Beside(foe)} within 17 m, {companions} bots, fight {fight}: {end} after {(GameClock.TickCount64 - begun) / 1000} s, up to {most} after the party, captain's health at least {least} %, {10 - potions} potions; "
            + string.Join(", ", bots.Select((b, i) => $"{b.Name} fought {100 * fought[i] / Math.Max(1, looks)} % of the time, health at least {lowest[i]} %")) + $"; foe left with {Locked(server, () => context.World.Monster(foe, leader.Copy).Hp)} of {foe.Hp}");
        Assert.All(Enumerable.Range(0, bots.Length), i => Assert.True(fought[i] * 2 >= looks || lowest[i] < 40, $"{bots[i].Name} was well and did not fight"));
    }
}
