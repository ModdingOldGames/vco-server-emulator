using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The land fights of Verne's line (0.70 quests 740-766), which is the same for every profession: a captain of each weapon,
/// with and without the profession that goes with it, at the level the line itself brings him to (NovicePaceTests: about 13
/// after 749, 21 after 764). A player got stuck in the line (2026-12-24, QUEST-02).
/// </summary>
[Collection("server")]
public sealed class VerneLineFightTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Potion = "IDName00003637";   // the 150 HP one every apothecary sells

    private static readonly (string Weapon, int Route)[] Captains = [("SKILL_SWORD", 1), ("SKILL_FALCHION", 2), ("SKILL_AXE", 3), ("SKILL_SHOT", 4)];

    /// <summary>Quest, the foe, and the captain's level when he gets there.</summary>
    private static readonly (int Quest, string Foe, int Level)[] Fights =
        [(744, "Red Fox", 5), (745, "Bellwether", 6), (749, "Depressed Poet", 11), (761, "Coyote", 16), (761, "Jackal", 16), (761, "Wild Wolf", 16), (762, "Wolf Lord", 17)];

    [Client070InstallFact]
    public async Task Every_weapon_wins_the_land_fights_of_the_line_with_potions()
    {
        ServerContext context = fixture.Server!.Context;
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "vernefights", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync("vernefights");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (context.World.Sync) session = context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals("vernefights", StringComparison.OrdinalIgnoreCase));
            return session != null && client.World.Self.MoveCount > 0;
        }, Wait), "not in the world");
        var lost = new List<string>();
        lock (context.World.Sync)
        {
            ClientSession s = session!;
            foreach ((int quest, string foe, int level) in Fights)
            {
                MonsterDefinition monster = context.Data.Monsters.Values.Where(m => m.Name.Equals(foe, StringComparison.OrdinalIgnoreCase)).MinBy(m => m.Level)!;
                foreach ((string weapon, int route) in Captains)
                    foreach (int taken in new[] { 0, route })
                    {
                        foreach ((string other, int _) in Captains.Where(c => c.Weapon != weapon)) Research070Helpers.SetSkill(context, s, other, 1);
                        InstanceBalanceTests.EquipFighter(s, taken, weapon, level);
                        (int dry, int seconds) = Won(context, s, monster, potions: false);
                        (int wet, int _) = Won(context, s, monster, potions: true);
                        output.WriteLine($"{quest} {foe} L{monster.Level}, {weapon[6..]} level {level}, profession {taken}: {dry} % without potions, {wet} % with; {seconds} s a fight");
                        if (wet < 80) lost.Add($"{quest} {foe}: {weapon} at level {level}, profession {taken}: {wet} %");
                    }
            }
        }
        Assert.True(lost.Count == 0, string.Join("\n", lost));
    }

    /// <summary>The ship fights of 757 / 766 (Peg Leg, Iron Hand) and 763 (Steel Tooth, Golden Eye), and the two captains of 760
    /// on deck. Measures only (coordinator 2026-12-24: no change yet). Ships: the starter ship, the Light Armed Ship the tip of
    /// 757 names (500 silver, Voyage 1) and the Armed Patrol Ship (Voyage 11). A quest counts sunk ships only, so sunk and driven
    /// off are told apart; "stays" is the same duel with a pirate that does not run (SEA-07 decides that for rank 1).</summary>
    [Client070InstallFact]
    public async Task Measure_the_ship_fights_of_the_line()
    {
        ServerContext context = fixture.Server!.Context;
        SeaData sea = SeaNpcs.Load(context.Settings);
        SeaCombatData combat = SeaContent.Load(context.Settings);
        ShipCatalogData ships = ShipCatalog.Load(context.Settings);
        const int duels = 1000;
        foreach (int tier in new[] { 0, 1, 2, 3, 4 })
            foreach (int level in new[] { 1, 6, 11 })
            {
                SeaDuelCaptain me = SeaDuelCaptain.OnClass(sea, ships.FindClass(0, tier)!, level);
                foreach (int rank in new[] { 1, 2, 3, 4 })
                {
                    (int sunk, int off, int stays, long hull) = (0, 0, 0, 0);
                    var random = new Random(5);
                    for (int i = 0; i < duels; i++)
                    {
                        SeaDuelResult r = SeaBattleSim.Duel(sea, combat, me, SeaContent.Pirate(combat, 1, 0, "Crete", rank, "Armed", 0f, 0f), random);
                        if (r.Outcome == SeaDuelOutcome.Sank) sunk++;
                        if (r.Outcome == SeaDuelOutcome.DroveOff) off++;
                        hull += r.HullLeft;
                        SeaNpcDefinition brave = SeaContent.Pirate(combat, 1, 0, "Crete", rank, "Armed", 0f, 0f);
                        brave.FleePercent = 0;
                        if (SeaBattleSim.Duel(sea, combat, me, brave, random).Outcome == SeaDuelOutcome.Sank) stays++;
                    }
                    output.WriteLine($"ship tier {tier}, Sea Battle {level}, pirate rank {rank}: sunk {sunk * 100 / duels} %, driven off {off * 100 / duels} %, lost {(duels - sunk - off) * 100 / duels} %, hull left {hull / duels} of {me.Hull}; sunk if it stays {stays * 100 / duels} %");
                }
            }

        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "vernedeck", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync("vernedeck");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (context.World.Sync) session = context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals("vernedeck", StringComparison.OrdinalIgnoreCase));
            return session != null && client.World.Self.MoveCount > 0;
        }, Wait), "not in the world");
        lock (context.World.Sync)
        {
            BoardingRules rules = context.Data.Rules.Boarding;
            foreach (int rank in new[] { 1, 2 })
            {
                int level = combat.RankOf(rank).Level;
                var stats = BoardingDirectory.Of(context).LandStats(level);
                var captain = new MonsterDefinition
                {
                    Id = 990000 + level, Name = $"rank {rank} captain", Level = level, Hp = stats.Hp * rules.CaptainHpPercent / 100,
                    Attack = stats.Attack * rules.CaptainAttackPercent / 100, Defence = stats.Defence * rules.CaptainDefencePercent / 100, Hit = stats.Hit, Dodge = stats.Dodge,
                };
                foreach ((string weapon, int _) in Captains)
                {
                    foreach ((string other, int _) in Captains.Where(c => c.Weapon != weapon)) Research070Helpers.SetSkill(context, session!, other, 1);
                    InstanceBalanceTests.EquipFighter(session!, 0, weapon, 15);
                    output.WriteLine($"760 deck, {weapon[6..]} level 15 against the captain alone (level {level}, HP {captain.Hp}, attack {captain.Attack}): {Won(context, session!, captain, false).Percent} % without potions, {Won(context, session!, captain, true).Percent} % with");
                }
            }
        }
    }

    private static (int Percent, int Seconds) Won(ServerContext context, ClientSession s, MonsterDefinition monster, bool potions)
    {
        GoodsDefinition goods = context.Data.Items.Goods[Potion];
        var fighter = new SimFighter
        {
            Name = s.Name, MaxHp = s.MaxHp, MaxSp = s.MaxSp, Attack = s.Properties.Int("AT"), Defence = s.Properties.Int("DF"), Hit = s.Properties.Int("HitRatio"),
            Dodge = s.Properties.Int("DodgeRatio"), AttackMilliseconds = context.Data.Rules.Combat.AttackMilliseconds.GetValueOrDefault(s.FightingSkill(), 700),
            Potions = potions ? [new SimPotion { Name = Potion, Heal = goods.Heal, Carried = 5, CoolingKind = ItemCatalog.Number(Potion, "CoolingKind"), CoolMilliseconds = ItemCatalog.Number(Potion, "CoolTime") }.Fresh()] : [],
            PotionPulse = Research070Helpers.PotionPulse(context.Data, s), Skills = SimFighter.SkillsOf(s),
        };
        int won = 0, seconds = 0;
        const int fights = 50;
        for (int seed = 1; seed <= fights; seed++)
        {
            SimResult r = new BossFightSim(context.Data.Rules.Combat, context.Data.Rules.Character, seed).Run(monster, null, [], [fighter.Fresh()], 600);
            if (r.Cleared && r.Deaths == 0) won++;
            seconds += r.Seconds;
        }
        return (won * 100 / fights, seconds / fights);
    }
}
