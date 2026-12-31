using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The quest battles at sea (SeaWorld.QuestBattles, data/game/sea-battles.json): the company quests' five Battle steps and
/// the named ships of their seven Board steps. Each is there for its step at a spot afloat, winnable alone by a captain with
/// exactly the skills the step asks for (fleet simulation below, numbers in the output and docs/sea-combat.md), fought in a
/// private copy with allies who fight by themselves and whom he cannot hit, and can be fought again after a loss.
/// </summary>
[Collection("server")]
public sealed class SeaQuestBattleTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Hook = "IDName00003584";

    /// <summary>(quest, Sea Battle, Navigate) of the company steps the battles answer.</summary>
    public static readonly (int Quest, int SeaBattle, int Navigate)[] Steps =
    [
        (9630501, 40, 20), (9630701, 50, 25), (9631001, 72, 36), (9631121, 82, 41), (9631401, 100, 50),
        (9610601, 2, 20), (9611401, 2, 50), (9611603, 2, 25), (9621703, 2, 25), (9630801, 60, 30), (9631603, 50, 25), (9631703, 72, 36), (868, 80, 40),
    ];

    private ServerContext Context => fixture.Server!.Context;
    private SeaWorld Sea => SeaWorld.Of(Context);

    private T On<T>(Func<T> action)
    {
        lock (Context.World.Sync) return action();
    }

    private void On(Action action)
    {
        lock (Context.World.Sync) action();
    }

    private static async Task Pump(GameClient client, int ms) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private QuestDefinition Quest(int id) => QuestBook.For(Context.Settings).Find(id) ?? throw new InvalidOperationException($"no quest {id}");

    [ClientInstallFact]
    public void Every_battle_and_board_step_has_its_battle_at_a_spot_afloat()
    {
        SeaBattleBook book = SeaBattleBook.For(Context.Settings);
        NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, 1000001, atSea: true);
        foreach ((int id, _, _) in Steps)
        {
            QuestDefinition quest = Quest(id);
            SeaBattleDefinition? battle = book.Find(quest.TargetName);
            Assert.True(battle != null, $"{id} {quest.TargetName}: no quest battle");
            Assert.Equal(quest.Kind == QuestKind.Board, battle!.Board);
            Assert.Equal(1000001, battle.Map);
            if (grid != null && ClientSession.Afloat(grid, battle.X, battle.Z) is { } water)
            {
                float off = MathF.Sqrt((water.X - battle.X) * (water.X - battle.X) + (water.Z - battle.Z) * (water.Z - battle.Z));
                output.WriteLine($"{id} {battle.Name}: spot {battle.X},{battle.Z}, water {off:0.0} off at {water.X:0.0},{water.Z:0.0}");
                Assert.True(off < 3f, $"{battle.Name}: the spot lies {off:0.0} off the water");
            }
            if (battle.Board) Assert.Contains(battle.Waves[0].Ships, s => s.Name == battle.Name && s.MustFall);
            else Assert.Contains(battle.Waves.SelectMany(w => w.Ships), s => s.Fights);
        }
    }

    [ClientInstallFact]
    public void Completability_passes_a_battle_of_the_file_and_fails_one_that_is_not()
    {
        QuestBook book = QuestBook.For(Context.Settings);
        List<QuestDefinition> battles = book.Quests.Where(q => q.Kind == QuestKind.Battle).ToList();
        Assert.Equal(5, battles.Count);
        var saved = battles.ToDictionary(q => q, q => (q.WaitsFor, q.TargetName));
        try
        {
            On(() => { foreach (QuestDefinition q in battles) q.WaitsFor = ""; });
            QuestCompletability check = On(() => QuestCompletability.Check(Context.Settings, Context.Data, book));
            foreach (QuestDefinition q in battles)
                Assert.DoesNotContain(check.Problems, p => p.Quest == q.Id && p.Reason.Contains("quest battle", StringComparison.Ordinal));
            On(() => battles[0].TargetName = "the battle that never was");
            check = On(() => QuestCompletability.Check(Context.Settings, Context.Data, book));
            Assert.Contains(check.Problems, p => p.Quest == battles[0].Id && p.Reason.Contains("no quest battle named", StringComparison.Ordinal));
        }
        finally
        {
            On(() => { foreach ((QuestDefinition q, var was) in saved) (q.WaitsFor, q.TargetName) = was; });
        }
    }

    // ---------------------------------------------------------------- winnable alone: the fleet simulation

    private sealed class SimShip
    {
        public required SeaNpcDefinition Definition { get; init; }
        public bool MustFall { get; init; }
        public int Hull { get; set; }
        public int Next { get; set; }
    }

    /// <summary>
    /// The captain alone (no allies: they are never needed) against the battle's waves, every enemy of a wave firing at him
    /// at once at her reload time, he at one target at a time (a flagship first, else the weakest), both batteries bearing:
    /// SeaBattleSim's even-handed model (CombatRules.SeaHits / Volley, ships.json class of his Navigate, guns of his grade)
    /// with several ships. Ships that do not fight are left out. Returns (won, seconds, hull left in percent).
    /// </summary>
    private static (bool Won, int Seconds, int HullPercent) FightAlone(SeaData sea, SeaCombatData combat, SeaDuelCaptain me, SeaBattleDefinition battle, Random random)
    {
        CannonDefinition myCannon = me.Cannon ?? sea.DefaultCannon;
        AmmunitionDefinition myBall = me.Ammunition ?? sea.DefaultAmmunition;
        int hull = me.Hull, t = 0, myNext = 2;
        int myReload = (int)Math.Ceiling(Math.Max(0.5f, myCannon.ReloadSeconds));
        int hit = CombatRules.SeaHitPercent(sea.Rules, me.CannonFightLevel, 0);
        bool marked = battle.Waves.SelectMany(w => w.Ships).Any(s => s.MustFall);
        foreach (SeaBattleWave wave in battle.Waves)
        {
            var ships = wave.Ships.Where(s => s.Fights).SelectMany(s => Enumerable.Range(0, Math.Max(1, s.Count)).Select(_ => s))
                .Select(s => new SimShip { Definition = Build(combat, s), MustFall = s.MustFall }).ToList();
            foreach (SimShip ship in ships) (ship.Hull, ship.Next) = (ship.Definition.Hull, t + 3);
            bool Over() => marked ? ships.Where(s => s.MustFall).All(s => s.Hull <= 0) && ships.Any(s => s.MustFall) || ships.All(s => s.Hull <= 0)
                : ships.All(s => s.Hull <= 0);
            while (ships.Count > 0 && !Over())
            {
                if (++t > 3600) return (false, t, 0);
                if (t >= myNext)
                {
                    myNext = t + myReload;
                    List<SimShip> alive = ships.Where(s => s.Hull > 0).ToList();
                    SimShip target = alive.FirstOrDefault(s => s.MustFall && marked) ?? alive.OrderBy(s => s.Hull).First();
                    int hits = CombatRules.SeaHits(me.CannonsPerSide, hit, random);
                    VolleyDamage damage = CombatRules.Volley(hits, myCannon.Attack, myBall, target.Definition.ArmourHull, target.Definition.ArmourSail, 100, random);
                    target.Hull -= damage.Hull;
                }
                foreach (SimShip ship in ships.Where(s => s.Hull > 0 && t >= s.Next))
                {
                    CannonDefinition cannon = sea.FindCannon(ship.Definition.Cannon) ?? sea.DefaultCannon;
                    AmmunitionDefinition ball = sea.FindAmmunition(ship.Definition.Ammunition) ?? sea.DefaultAmmunition;
                    ship.Next = t + (int)Math.Ceiling(Math.Max(1f, cannon.ReloadSeconds));
                    int hits = CombatRules.SeaHits(Math.Max(1, ship.Definition.Cannons), ship.Definition.HitPercent, random);
                    hull -= CombatRules.Volley(hits, cannon.Attack, ball, 0, 0, 100, random).Hull;
                }
                if (hull <= 0) return (false, t, 0);
            }
            // a flagship struck: the rest of her line turns away
            if (marked && ships.Any(s => s.MustFall)) break;
        }
        return (true, t, 100 * hull / Math.Max(1, me.Hull));
    }

    /// <summary>A battle ship as SeaWorld.SpawnQuestShip builds her.</summary>
    private static SeaNpcDefinition Build(SeaCombatData combat, SeaBattleShip spec)
    {
        SeaNpcDefinition d = SeaContent.Pirate(combat, 1, 1, "", spec.Rank, spec.Kind, 0, 0, spec.Name);
        if (spec.HullPercent != 100) d.Hull = Math.Max(10, d.Hull * spec.HullPercent / 100);
        if (spec.CannonsPercent != 100) d.Cannons = Math.Max(1, d.Cannons * spec.CannonsPercent / 100);
        if (spec.Sailors > 0) d.Sailors = spec.Sailors;
        return d;
    }

    /// <summary>The best warship (ships.json line 0) a captain of this Navigate may sail: the class's Voyage requirement.</summary>
    private ShipClass WarshipFor(int navigate)
        => ShipCatalog.Load(Context.Settings).Classes.Where(c => c.Kind == 0 && c.Voyage <= navigate).OrderByDescending(c => c.Tier).First();

    [ClientInstallFact]
    public void Each_battle_is_won_alone_by_a_captain_with_the_skills_the_step_asks_for()
    {
        SeaBattleBook book = SeaBattleBook.For(Context.Settings);
        SeaData sea = Sea.Data;
        SeaCombatData combat = Sea.Combat;
        foreach ((int id, int seaBattle, int navigate) in Steps.Where(s => Quest(s.Quest).Kind == QuestKind.Battle))
        {
            QuestDefinition quest = Quest(id);
            Assert.Equal(seaBattle, quest.MinSkills.GetValueOrDefault("SKILL_SEABATTLE"));
            Assert.Equal(navigate, quest.MinSkills.GetValueOrDefault("SKILL_NAVIGATE"));
            SeaBattleDefinition battle = book.Find(quest.TargetName)!;
            ShipClass ship = WarshipFor(navigate);
            SeaDuelCaptain me = SeaDuelCaptain.OnClass(sea, ship, seaBattle);
            var random = new Random(id);
            int wins = 0, seconds = 0, left = 0;
            const int Fights = 400;
            for (int i = 0; i < Fights; i++)
            {
                (bool won, int s, int hull) = FightAlone(sea, combat, me, battle, random);
                if (!won) continue;
                wins++;
                seconds += s;
                left += hull;
            }
            output.WriteLine($"{id} {battle.Name}: warship tier {ship.Tier} (hull {me.Hull}, {me.CannonsPerSide} guns a side, {me.Cannon?.Name}), Sea Battle {seaBattle}: "
                + $"{wins}/{Fights} won alone, {seconds / Math.Max(1, wins)} s, {left / Math.Max(1, wins)} % hull left");
            Assert.True(wins >= Fights * 9 / 10, $"{battle.Name}: only {wins}/{Fights} won alone");
        }
    }

    // ---------------------------------------------------------------- in the game

    /// <summary>A captain with the step's skills on the warship of his Navigate (or a trade ship), guns run out, a hook, at sea
    /// on the world map at the battle's spot.</summary>
    private async Task<(GameClient Client, ClientSession Session, List<string> Scripts)> CaptainAsync(string account, int quest, int seaBattle, int navigate, int kind = 0,
        int tierDown = 0, int gradeDown = 0)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var scripts = new List<string>();
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        await client.JoinAsync(char.ToUpperInvariant(account[0]) + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        client.Say($"/skill SKILL_SEABATTLE {seaBattle}");
        client.Say($"/skill SKILL_NAVIGATE {navigate}");
        await Pump(client, 400);
        ClientSession session = On(() => Context.World.Sessions.First(s => s.Name.Equals(account, StringComparison.OrdinalIgnoreCase) && s.InWorld));
        ShipCatalogData catalog = ShipCatalog.Load(Context.Settings);
        ShipClass best = catalog.Classes.Where(c => c.Kind == kind && c.Voyage <= navigate).OrderByDescending(c => c.Tier).First();
        ShipClass type = catalog.Classes.Where(c => c.Kind == kind && c.Tier <= Math.Max(kind == 0 ? 0 : 1, best.Tier - tierDown)).OrderByDescending(c => c.Tier).First();
        ShipDefinition hull = catalog.Ships.Where(s => s.Kind == kind && s.Tier == type.Tier).First();
        int grade = Math.Max(1, type.Tier - gradeDown);
        string cannon = Sea.Data.Cannons.Where(c => c.Grade == grade && c.FireAngle >= 90f && c.ReloadSeconds >= 5f).OrderBy(c => c.Range).First().Name;
        On(() =>
        {
            CharacterRecord c = session.Character;
            int side = Math.Max(1, type.Cannons / 2);
            c.Fleet = [new OwnedShip { Model = hull.Model, Port = "Genoa", CannonsLeft = side, CannonsRight = side, CannonName = cannon, CannonNameRight = cannon }];
            c.ActiveShip = 0;
            c.CannonsLeft = side;
            c.CannonsRight = side;
            c.Ammunition ??= [];
            c.Ammunition[Sea.Data.DefaultAmmunition.Name] = 5000;
            c.AmmunitionLeft = c.AmmunitionRight = Sea.Data.DefaultAmmunition.Name;
            c.ShipHook = Hook;
            if (!c.UniqueSkills.Any(u => u.Key == "US_HOOK")) c.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 1 });
            c.Quests.Add(new QuestProgress { Id = quest });
        });
        client.Say("/ship 1000001");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1000001 && client.World.Self.MoveCount > 0, Wait), "not on the world map");
        await Pump(client, 500);
        On(() =>
        {
            session.SetShipHull(session.ShipHullMax);
            session.SetSailors(session.FleetSailorsMax, 0);
            session.SetSp(session.MaxSp);
        });
        output.WriteLine($"{account}: ship {hull.Model} tier {type.Tier}, hull {On(() => session.ShipHullMax)}, guns {On(() => session.Character.CannonsLeft)}+{On(() => session.Character.CannonsRight)} {cannon}, sailors {On(() => session.Character.Sailors)}");
        return (client, session, scripts);
    }

    /// <summary>Sails (teleports) to the spot, waits for the question and says yes.</summary>
    private async Task<QuestBattleRun> BeginAsync(GameClient client, ClientSession session, List<string> scripts, SeaBattleDefinition battle)
    {
        On(() => session.TeleportTo(battle.X, battle.Z));
        Assert.True(await client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(s => s.StartsWith("ShowQBox", StringComparison.Ordinal) && s.Contains(SeaWorld.QuestBattleAnswerCommand + " 1")); },
            TimeSpan.FromSeconds(8)), "the spot did not ask");
        lock (scripts) scripts.Clear();
        client.Command(SeaWorld.QuestBattleAnswerCommand + " 1");
        Assert.True(await client.PumpUntilAsync(() => On(() => Sea.QuestBattleOf(session)) != null && client.World.SceneId != 1000001, Wait), "the battle did not begin");
        await Pump(client, 600);
        return On(() => Sea.QuestBattleOf(session))!;
    }

    private bool Counted(ClientSession session, int quest) => On(() => session.Character.Quests.FirstOrDefault(p => p.Id == quest) is { } p && p.Count >= 1)
        || On(() => !session.Character.Quests.Any(p => p.Id == quest));

    /// <summary>The question stays on the screen: a Yes after the 30 s offer still begins the battle while he lies at the
    /// spot (a7c220 2026-12-26).</summary>
    [ClientInstallFact]
    public async Task A_late_yes_at_the_spot_still_begins_the_battle()
    {
        const int Id = 9630501;
        SeaBattleDefinition battle = SeaBattleBook.For(Context.Settings).Find(Quest(Id).TargetName)!;
        (GameClient client, ClientSession session, List<string> scripts) = await CaptainAsync("itlateyes", Id, 40, 20);
        using GameClient owned = client;
        On(() => session.TeleportTo(battle.X, battle.Z));
        Assert.True(await client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(s => s.StartsWith("ShowQBox", StringComparison.Ordinal)); },
            TimeSpan.FromSeconds(8)), "the spot did not ask");
        long asked = GameClock.TickCount64;
        using (new ClockGear(10, () => true))
            while (GameClock.TickCount64 - asked < 45_000) { client.Pump(); await Task.Delay(20); }
        client.Command(SeaWorld.QuestBattleAnswerCommand + " 1");
        Assert.True(await client.PumpUntilAsync(() => On(() => Sea.QuestBattleOf(session)) != null, Wait), "a late yes did nothing");
        On(() => Sea.LeaveOpenSeaBattle(session, clear: true));
    }

    [ClientInstallFact]
    public async Task The_salt_fleet_is_fought_with_allies_and_won_by_the_captain_and_a_lost_one_can_be_fought_again()
    {
        const int Id = 9630501;
        SeaBattleDefinition battle = SeaBattleBook.For(Context.Settings).Find(Quest(Id).TargetName)!;
        (GameClient client, ClientSession session, List<string> scripts) = await CaptainAsync("itsaltfleet", Id, 40, 20);
        using GameClient owned = client;
        try
        {
            // lost: sunk at the start, the battle is over, the step stays, the spot asks again after its quiet time
            QuestBattleRun first = await BeginAsync(client, session, scripts, battle);
            Assert.Equal(2, On(() => first.Ships.Count(s => s.Definition.BattleSide == SeaBattleSide.Ally && s.Definition.Fights)));
            Assert.Equal(3, On(() => first.Ships.Count(s => s.Definition.BattleSide == SeaBattleSide.Ally && !s.Definition.Fights)));
            // the two raiders of the first wave: one at once, the other 15 s later (StaggerSeconds)
            Assert.Equal(2, On(() => first.MustFall.Count + first.Coming.Count));
            // the allies cannot be fired on by him
            SeaNpcState gull = On(() => first.Ships.First(s => s.Definition.BattleSide == SeaBattleSide.Ally));
            Assert.False(On(() => SiegeDirectory.Of(Context).MayAttack(session, gull, out _)));
            Assert.False(On(() => session.IsAutoFireEnemy(gull)));
            // a click on an ally (the client's auto fire takes the nearest ship) turns the gunners to the nearest enemy
            var told = new List<string>();
            client.SystemMessageReceived += m => { lock (told) told.Add(m.Text); };
            for (int click = 0; click < 3; click++) On(() => session.OnSeaObjectClicked(gull.Definition.Id));
            Assert.True(On(() => first.MustFall.Any(s => s.Definition.Id == session.SeaTarget)), "the gunners stayed on the ally");
            await Pump(client, 400);
            lock (told) Assert.Single(told, m => m.Contains("sails with you", StringComparison.Ordinal));
            lock (told) Assert.DoesNotContain(told, m => m.Contains("is not your enemy", StringComparison.Ordinal));
            // the client, Tab and the bots see the ally by its friendly arrow
            Assert.True(client.World.Entities.TryGetValue(gull.Definition.Id, out var seen) && seen.Int("SelectState", 3) == 28, "the ally has no friendly arrow");
            On(() => Sea.LeaveOpenSeaBattle(session, clear: true));
            Assert.True(await client.PumpUntilAsync(() => On(() => Sea.QuestBattleOf(session)) == null, Wait), "the battle did not end");
            Assert.False(Counted(session, Id), "a lost battle counted");
            Assert.True(On(() => session.OpenBattleTargets().Any()), "the step is gone");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1000001 || On(() => session.SeaSunk), TimeSpan.FromSeconds(30)), "not back");
            output.WriteLine("lost once; fighting again");

            // won: the captain fires by himself (auto fire), his allies by themselves; the game clock runs fast
            On(() => Sea.ForgetQuestBattleQuiet(session));
            if (On(() => session.SeaSunk)) { client.Say("/ship 1000001"); await Pump(client, 1500); }
            On(() =>
            {
                session.SetShipHull(session.ShipHullMax);
                session.SetSailors(session.FleetSailorsMax, 0);
            });
            QuestBattleRun run = await BeginAsync(client, session, scripts, battle);
            On(() => session.SetAutoBattery(true));
            int allyVolleys = 0;
            using (new ClockGear(8, () => true))
            {
                long until = GameClock.TickCount64 + 15 * 60_000L;
                while (GameClock.TickCount64 < until && On(() => Sea.QuestBattleOf(session)) != null && !On(() => session.SeaSunk))
                {
                    client.Pump();
                    allyVolleys = On(() => run.Ships.Where(s => s.Definition.BattleSide == SeaBattleSide.Ally).Sum(s => s.VolleysFired));
                    await Task.Delay(20);
                }
            }
            output.WriteLine($"won {run.Won}, wave {run.Wave}, hull {On(() => session.ShipHull)}/{On(() => session.ShipHullMax)}, ally volleys {allyVolleys}, "
                + $"allies afloat {On(() => run.Ships.Count(s => s.Definition.BattleSide == SeaBattleSide.Ally && !s.Dead && !s.Gone))}, {(GameClock.TickCount64 - run.StartedAt) / 1000} s");
            Assert.True(run.Won, "the battle was not won");
            Assert.True(Counted(session, Id), "the win was not counted");
            Assert.True(allyVolleys > 0, "the allies never fired");
        }
        finally
        {
            On(() => session.SetAutoBattery(false));
        }
    }

    /// <summary>
    /// The weaker captains the steps let in, with allies, on the test server (coordinator 2026-12-26): one ship tier lower, guns
    /// one grade lower, and a trade ship of his tier. Each must win at the first or second try; between tries his ship is mended
    /// as a shipyard would. Auto fire only, he does not steer (the harder case). No trade-ship case: the five battles are the
    /// Black Pennant's, whose captains sail warships (a trade ship of tier 5 carries 6 guns a side and loses to any escort). Numbers in the output and docs/sea-combat.md 6e.
    /// </summary>
    [ClientInstallTheory]
    [InlineData(9630501, "tier")] [InlineData(9630501, "grade")]
    [InlineData(9630701, "tier")] [InlineData(9630701, "grade")]
    [InlineData(9631001, "tier")] [InlineData(9631001, "grade")]
    [InlineData(9631121, "tier")] [InlineData(9631121, "grade")]
    [InlineData(9631401, "tier")] [InlineData(9631401, "grade")]
    public async Task A_weaker_captain_wins_with_his_allies_at_the_second_try_at_the_latest(int id, string variant)
    {
        (int _, int seaBattle, int navigate) = Steps.First(s => s.Quest == id);
        SeaBattleDefinition battle = SeaBattleBook.For(Context.Settings).Find(Quest(id).TargetName)!;
        (GameClient client, ClientSession session, List<string> scripts) = await CaptainAsync($"itweak{id % 10000}{variant[0]}", id, seaBattle, navigate,
            kind: variant == "trade" ? 1 : 0, tierDown: variant == "tier" ? 1 : 0, gradeDown: variant == "grade" ? 1 : 0);
        using GameClient owned = client;
        var tries = new List<string>();
        bool won = false;
        try
        {
            for (int attempt = 1; attempt <= 2 && !won; attempt++)
            {
                if (On(() => session.SeaSunk) || client.World.SceneId != 1000001)
                {
                    await client.PumpUntilAsync(() => !On(() => session.SeaSunk), TimeSpan.FromSeconds(40));
                    client.Say("/ship 1000001");
                    await client.PumpUntilAsync(() => client.World.SceneId == 1000001 && client.World.Self.MoveCount > 0, Wait);
                    await Pump(client, 500);
                }
                On(() =>
                {
                    session.SetShipHull(session.ShipHullMax);
                    session.SetSailors(session.FleetSailorsMax, 0);
                    session.TeleportTo(battle.X, battle.Z);
                });
                QuestBattleRun? run = On(() => Sea.StartQuestBattle(session, battle));
                Assert.NotNull(run);
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId != 1000001, Wait), "not in the battle");
                On(() => session.SetAutoBattery(true));
                var waves = new List<long>();
                int wave = -1;
                using (new ClockGear(10, () => true))
                {
                    long until = GameClock.TickCount64 + 15 * 60_000L;
                    while (GameClock.TickCount64 < until && On(() => Sea.QuestBattleOf(session)) == run && !On(() => session.SeaSunk))
                    {
                        client.Pump();
                        if (On(() => run!.Wave) != wave) { wave = run!.Wave; waves.Add((GameClock.TickCount64 - run.StartedAt) / 1000); }
                        await Task.Delay(20);
                    }
                }
                On(() => session.SetAutoBattery(false));
                won = run!.Won;
                tries.Add($"try {attempt}: {(won ? "won" : "lost")} after {(GameClock.TickCount64 - run.StartedAt) / 1000} s, waves at {string.Join("/", waves)} s, "
                    + $"hull {On(() => session.ShipHull)}/{On(() => session.ShipHullMax)}, allies afloat {On(() => run.Ships.Count(s => s.Definition.BattleSide == SeaBattleSide.Ally && s.Definition.Fights && !s.Dead))}/{On(() => run.Ships.Count(s => s.Definition.BattleSide == SeaBattleSide.Ally && s.Definition.Fights))}");
                if (!won && On(() => Sea.QuestBattleOf(session)) is { } still) On(() => Sea.LeaveOpenSeaBattle(session, clear: true));
                On(() => Sea.ForgetQuestBattleQuiet(session));
                await Pump(client, 1500);
            }
            output.WriteLine($"{battle.Name}, {variant}: " + string.Join("; ", tries));
            Assert.True(won, $"{battle.Name} ({variant}) not won at the second try: " + string.Join("; ", tries));
        }
        finally
        {
            On(() => session.SetAutoBattery(false));
        }
    }

    [ClientInstallTheory]
    [InlineData(9610601, 2, 20, 1, 20)]
    [InlineData(9630801, 60, 30, 0, 40)]
    [InlineData(9631603, 50, 25, 0, 35)]
    [InlineData(9631703, 72, 36, 0, 50)]
    public async Task A_named_ship_is_there_for_the_step_and_taken_on_deck(int id, int seaBattle, int navigate, int kind, int fighting)
    {
        SeaBattleDefinition battle = SeaBattleBook.For(Context.Settings).Find(Quest(id).TargetName)!;
        (GameClient client, ClientSession session, List<string> scripts) = await CaptainAsync("itnamed" + id % 10000, id, seaBattle, navigate, kind);
        using GameClient _ = client;
        // an ordinary fighter: bare hands at a level a captain of these skills has (no weapon, the weakest case)
        client.Say($"/skill SKILL_HAND {fighting}");
        await Pump(client, 400);
        // he comes to the fight healthy (a fresh test character starts below his full HP)
        On(() => session.SetHp(session.MaxHp));
        int exit = On(() => { int e = Context.Data.Rules.Boarding.ExitSeconds; Context.Data.Rules.Boarding.ExitSeconds = 1; return e; });
        try
        {
            QuestBattleRun run = await BeginAsync(client, session, scripts, battle);
            SeaNpcState ship = On(() => run.MustFall.Single());
            Assert.Equal(battle.Name, ship.Definition.Name);
            // alongside, hooks thrown: the crews fight on deck by themselves until her captain or her wheel is beaten
            On(() =>
            {
                (float x, float z) = session.Mover!.Now();
                ship.Mover.MoveTo(x + 6f, z);
                ship.HeldUntil = GameClock.TickCount64 + 600_000;
            });
            await Pump(client, 400);
            // a strong ship's full broadside and more: she is left afloat at 10 % hull and crew, lies still and can be boarded
            var heard = new List<string>();
            client.SystemMessageReceived += m => { lock (heard) heard.Add(m.Text); };
            On(() => session.DamageSeaNpc(ship, ship.Definition.Hull * 3, ship.Definition.Sail * 3, ship.Definition.Sailors * 3));
            await Pump(client, 400);
            Assert.False(On(() => ship.Dead || ship.Gone), "a full broadside sank the ship the quest wants boarded");
            Assert.Equal(Math.Max(1, ship.Definition.Hull * SeaWorld.KeepAfloatPercent / 100), On(() => ship.Hull));
            Assert.True(On(() => ship.HeldUntil > GameClock.TickCount64 + 600_000L), "she still sails after her floor");
            lock (heard) Assert.Contains(heard, m => m.Contains("can be boarded now"));
            // he comes alongside (she lies still now)
            On(() => { session.SeaTarget = 0; session.TeleportTo(ship.Position.X + 8f, ship.Position.Z); });
            await Pump(client, 600);
            // the hooks are thrown with no ship targeted (no broadside fired at the ship the journal wants taken whole): the hook
            // finds her alongside by itself (quest proof 2026-12-26: a broadside to target her sank the Merry Widow)
            On(() => { session.SeaTarget = 0; session.SetSp(session.MaxSp); });
            int hookRow = On(() => session.Character.UniqueSkills.FindIndex(u => u.Key == "US_HOOK"));
            DeckEncounter? deck = null;
            for (int attempt = 0; attempt < 2 && deck == null; attempt++)
            {
                client.UseSkill(hookRow);
                await client.PumpUntilAsync(() => On(() => BoardingDirectory.Of(Context).EncounterOf(session)) != null, TimeSpan.FromSeconds(15));
                deck = On(() => BoardingDirectory.Of(Context).EncounterOf(session));
                if (deck == null) On(() => session.SetSp(session.MaxSp));
            }
            Assert.True(deck != null, "the hooks found no ship alongside: " + string.Join(" | ", heard.TakeLast(4)));
            using (new ClockGear(6, () => true))
            {
                long until = GameClock.TickCount64 + 10 * 60_000L;
                DeckSide theirs = deck!.Sides.First(s => s.Player != session);
                On(() => output.WriteLine($"captain HP {session.Hp}/{session.MaxHp}, AT/DF/hit/dodge {session.DeckFightStats}; their captain L{theirs.Captain?.Level} HP {theirs.Captain?.Hp} AT {theirs.Captain?.Attack} DF {theirs.Captain?.Defence} hit {theirs.Captain?.Hit}; "
                    + $"their sailors {string.Join(" ", theirs.Sailors.Select(s => $"{s.Hp}/{s.Attack}"))}"));
                while (GameClock.TickCount64 < until && !On(() => deck!.Ended))
                {
                    // the captain goes for their captain himself, as a player does
                    On(() =>
                    {
                        // when their sailors are down, or after half a minute, as a player waits for his crew to clear the deck
                        bool clear = theirs.Sailors.All(s => Context.World.Monster(s, deck.Deck.Id).Hp <= 0) || GameClock.TickCount64 - deck.StartedAt > 30_000;
                        if (clear && theirs.Captain is { } enemy && session.AutoAttackTarget != enemy.Id && Context.World.Monster(enemy, deck.Deck.Id) is { Hp: > 0 } state)
                        {
                            session.TeleportTo(state.X + 1f, state.Z);
                            session.StartAutoAttack(enemy);
                        }
                    });
                    client.Pump();
                    await Task.Delay(20);
                }
            }
            if (battle.Waves[0].Ships[0].Captain.Length > 0) Assert.Equal(battle.Waves[0].Ships[0].Captain, deck!.Sides.First(s => s.Player != session).Captain?.Name);
            // Old Crane is an old man, and Crowe and Dufresne are men: the rank alone would give them another figure
            if (battle.Waves[0].Ships[0].CaptainModel is > 0 and int figure) Assert.Equal(figure, deck!.Sides.First(s => s.Player != session).Captain?.Model);
            output.WriteLine($"{battle.Name}: deck {deck!.Outcome} after {(GameClock.TickCount64 - deck.StartedAt) / 1000} s; their crew {ship.Definition.Sailors} L{ship.Definition.Level}, "
                + $"ours {On(() => session.Character.Sailors)}");
            Assert.True(deck.Outcome is BoardingOutcome.CaptainDefeated or BoardingOutcome.WheelDestroyed, $"not taken: {deck.Outcome}");
            Assert.True(deck.Winner == deck.Sides.First(s => s.Player == session).Index, "the captain lost the deck fight");
            Assert.True(await client.PumpUntilAsync(() => Counted(session, id), TimeSpan.FromSeconds(20)), "the boarding was not counted");
        }
        finally
        {
            On(() => Context.Data.Rules.Boarding.ExitSeconds = exit);
        }
    }

    /// <summary>Whoever goes home right after the victory, or leaves her adrift with her wheel smashed, is not told that she got
    /// away (Codex 2026-12-30); whoever leaves without boarding her still is.</summary>
    [ClientInstallTheory]
    [InlineData("captain")]
    [InlineData("wheel")]
    [InlineData("none")]
    public async Task Whoever_took_the_ship_and_goes_home_at_once_hears_nothing_of_an_escape(string end)
    {
        const int Id = 868;
        SeaBattleDefinition battle = SeaBattleBook.For(Context.Settings).Find(Quest(Id).TargetName)!;
        (GameClient client, ClientSession session, List<string> scripts) = await CaptainAsync("itlaces" + end, Id, 80, 40);
        using GameClient _ = client;
        var heard = new List<string>();
        client.SystemMessageReceived += m => { lock (heard) heard.Add(m.Text); };
        int exit = On(() => { int e = Context.Data.Rules.Boarding.ExitSeconds; Context.Data.Rules.Boarding.ExitSeconds = 2; return e; });
        try
        {
            QuestBattleRun run = await BeginAsync(client, session, scripts, battle);
            if (end != "none")
            {
                DeckEncounter? deck = On(() =>
                {
                    BoardingDirectory decks = BoardingDirectory.Of(Context);
                    DeckEncounter? started = decks.Start(session, run.MustFall.Single(), playerAttacks: true);
                    if (started == null) return null;
                    int mine = started.Sides.First(s => s.Player == session).Index;
                    decks.End(started, end == "wheel" ? BoardingOutcome.WheelDestroyed : BoardingOutcome.CaptainDefeated, mine, 1 - mine, "She is taken.");
                    return started;
                });
                Assert.True(deck != null, "no deck fight: " + string.Join(" | ", heard.TakeLast(3)));
                Assert.True(Counted(session, Id), "the boarding was not counted");
                // with her wheel smashed she stays afloat: he comes back to sea and the battle goes on until he leaves
                if (end == "wheel")
                {
                    Assert.True(await client.PumpUntilAsync(() => On(() => session.InWorld && session.AtSea && session.Copy == run.Sea.Copy.Id), Wait), "not back at sea");
                    await Pump(client, 2500);
                    Assert.Same(run, On(() => Sea.QuestBattleOf(session)));
                }
            }
            On(() => session.ReturnHome());
            Assert.True(await client.PumpUntilAsync(() => On(() => session.InWorld && !session.AtSea && Sea.QuestBattleOf(session) == null), TimeSpan.FromSeconds(20)), "the battle did not end");
            await Pump(client, 800);
            Assert.Equal(end != "none", Counted(session, Id));
            Assert.Equal(end != "none", On(() => run.Won));
            lock (heard)
            {
                if (end == "none") Assert.Contains(heard, m => m.Contains("got away"));
                else Assert.DoesNotContain(heard, m => m.Contains("got away") || m.Contains("Your task stands"));
            }
        }
        finally
        {
            On(() => Context.Data.Rules.Boarding.ExitSeconds = exit);
        }
    }

    /// <summary>
    /// Pirate fights started at the old 75 and at the new 220 (Soldier96 2026-12-26), four each: a warship captain on auto fire,
    /// and a merchant without guns who sails straight away. Prints wins, time to the first hit and duration; asserts only that
    /// at 220 nobody is hit in the first seconds and that the warship still wins as often as at 75 within one fight.
    /// </summary>
    [ClientInstallFact]
    public async Task Encounter_start_distance_compared()
    {
        SeaWorld sea = Sea;
        (float spawn, float escape) = On(() => (sea.Combat.Encounters.SpawnDistance, sea.Combat.Encounters.EscapeDistance));
        var lines = new List<string>();
        var wins = new Dictionary<float, int>();
        var firstHits = new Dictionary<float, List<long>>();
        try
        {
            foreach ((float start, float away) in new[] { (75f, 320f), (220f, 465f) })
            {
                On(() => { sea.Combat.Encounters.SpawnDistance = start; sea.Combat.Encounters.EscapeDistance = away; });
                wins[start] = 0;
                firstHits[start] = [];
                for (int round = 0; round < 4; round++)
                {
                    foreach (bool merchant in new[] { false, true })
                    {
                        string account = $"itstart{(int)start}{(merchant ? "m" : "w")}{round}";
                        (GameClient client, ClientSession session, List<string> _) = await CaptainAsync(account, 9630501, 8, 20, kind: merchant ? 1 : 0);
                        using GameClient owned = client;
                        var heard = new List<string>();
                        client.SystemMessageReceived += m => { lock (heard) heard.Add(m.Text); };
                        if (merchant) On(() => { session.Character.CannonsLeft = session.Character.CannonsRight = 0; session.Character.Fleet[0].CannonsLeft = session.Character.Fleet[0].CannonsRight = 0; });
                        On(() => session.TeleportTo(12f, -420f));
                        await Pump(client, 500);
                        PendingEncounter? pending = On(() => sea.BeginEncounter(session));
                        if (pending == null) { lines.Add($"{account}: no encounter ({string.Join(" | ", heard.TakeLast(2))})"); continue; }
                        On(() => sea.AnswerEncounter(session, pay: false));
                        Assert.True(await client.PumpUntilAsync(() => On(() => sea.EncounterShipsOf(session).Any()), Wait), "no fight");
                        await Pump(client, 800);
                        int full = On(() => session.ShipHull);
                        (float px, float pz) = On(() => sea.EncounterShipsOf(session).First().Position);
                        (float mx, float mz) = On(() => session.Mover!.Now());
                        float gap = MathF.Sqrt((px - mx) * (px - mx) + (pz - mz) * (pz - mz));
                        if (merchant) client.MoveTo(mx + (mx - px) * 10f, mz + (mz - pz) * 10f);
                        else On(() => session.SetAutoBattery(true));
                        long began = GameClock.TickCount64, hitAt = -1;
                        using (new ClockGear(8, () => true))
                        {
                            long until = began + 6 * 60_000L;
                            while (GameClock.TickCount64 < until && !On(() => session.SeaSunk) && On(() => sea.EncounterShipsOf(session).Any()))
                            {
                                client.Pump();
                                if (hitAt < 0 && On(() => session.ShipHull) < full) hitAt = (GameClock.TickCount64 - began) / 1000;
                                await Task.Delay(20);
                            }
                        }
                        On(() => session.SetAutoBattery(false));
                        bool sunk = On(() => session.SeaSunk);
                        bool left = On(() => sea.EncounterShipsOf(session).Any());
                        long took = (GameClock.TickCount64 - began) / 1000;
                        string outcome = sunk ? "sunk" : left ? "undecided" : merchant ? "escaped or they gave up" : "won";
                        if (!merchant && outcome == "won") wins[start]++;
                        if (hitAt >= 0) firstHits[start].Add(hitAt);
                        lines.Add($"start {start}: {(merchant ? "merchant" : "warship")} {pending.Count}x rank {pending.Rank}, gap {gap:F0}, first hit {(hitAt < 0 ? "never" : hitAt + " s")}, {outcome} after {took} s, hull {On(() => session.ShipHull)}/{On(() => session.ShipHullMax)}");
                        On(() => { foreach (SeaNpcState s in sea.EncounterShipsOf(session).ToList()) sea.Despawn(s.Definition.Id); });
                    }
                }
            }
        }
        finally
        {
            On(() => { sea.Combat.Encounters.SpawnDistance = spawn; sea.Combat.Encounters.EscapeDistance = escape; });
        }
        foreach (string line in lines) output.WriteLine(line);
        output.WriteLine($"warship wins: at 75 {wins[75f]}/4, at 220 {wins[220f]}/4");
        Assert.True(wins[220f] >= wins[75f] - 1, "the warship wins clearly less often from 220");
        Assert.All(firstHits[220f], s => Assert.True(s >= 3, "hit within the first seconds from 220"));
    }
}
