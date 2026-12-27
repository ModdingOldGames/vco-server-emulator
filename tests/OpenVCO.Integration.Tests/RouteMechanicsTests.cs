using OpenVCO.Client;
using OpenVCO.Protocol;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The 17 route passives that needed mechanics of their own (docs/buffs.md "Route passives", docs/sea-combat.md "Mines,
/// throwers, special ammunition"): special ammunition accidents, splash, Potshot + Aim, sea mines (lay / trigger / taken),
/// fire and smoke throwers, Combo Hit + Swift, Morale + Courage, Tornado Slash + Proficiency, Wounding Shot holds, Launch
/// Stab speed, Defensive Stance / Holy Gun while moving.
/// </summary>
[Collection("server")]
public sealed class RouteMechanicsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public RouteMechanicsTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private SeaWorld Sea => SeaWorld.Of(Context);

    private T OnServer<T>(Func<T> action)
    {
        lock (World.Sync) return action();
    }

    private void OnServer(Action action)
    {
        lock (World.Sync) action();
    }

    private async Task<(GameClient Client, ClientSession Session, List<string> Log)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        client.ScriptReceived += message => { if (message.Text.StartsWith("SeaEvent ", StringComparison.Ordinal)) lock (log) log.Add(message.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (World.Sync) session = World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null;
        }, Wait), "no session");
        return (client, session!, log);
    }

    private static bool Heard(List<string> log, string fragment)
    {
        lock (log) return log.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 500);
    }

    private static void Learn(ClientSession s, string key, int level)
    {
        s.Character.UniqueSkills.RemoveAll(e => e.Key == key);
        s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = level });
    }

    /// <summary>Hierogram of Spirit I (+1000 Max SP) and a full SP bar: the 0.70 work stunts cost 200-300 SP.</summary>
    private static void Spirit(ClientSession s)
    {
        Assert.True(s.ApplyBuff("BF0927", 600));
        s.RefreshStats();
        s.SetSp(s.MaxSp);
    }

    private SeaNpcState SpawnPirate(ClientSession session, int id, float distance, double angle = 0)
    {
        (float x, float z) = session.Mover!.Now();
        NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, session.Scene, atSea: true);
        (float px, float pz) = (x + distance, z);
        for (int k = 0; k < 32; k++)
        {
            double a = angle + Math.PI * 2 * k / 32;
            float cx = x + (float)Math.Sin(a) * distance, cz = z + (float)Math.Cos(a) * distance;
            if (grid == null || grid.IsWalkable(cx, cz))
            {
                (px, pz) = (cx, cz);
                break;
            }
        }
        SeaNpcDefinition definition = SeaContent.Pirate(Sea.Combat, id, session.Scene, "Test", 1, "Smuggling", px, pz);
        definition.RespawnSeconds = 0;
        definition.Transient = true;
        definition.Ai = "Station";
        definition.Hull = 5000;
        definition.Sailors = 200;
        SeaNpcState ship = Sea.Spawn(definition);
        ship.Hull = definition.Hull;
        ship.Sailors = definition.Sailors;
        return ship;
    }

    [Client070InstallFact]
    public void Special_ammunition_mines_and_throwers_are_catalogued_and_sold()
    {
        SeaData data = Sea.Data;
        AmmunitionDefinition canister = data.FindAmmunition("IDName00000335")!;
        Assert.True(canister.Sold);
        Assert.Equal(["BF2052"], canister.Accidents);
        Assert.Equal("WORK_USKILL_DMSJ", canister.AccidentStunt);
        Assert.Equal(["BF2054", "BF2055"], data.FindAmmunition("IDName00000336")!.Accidents);
        Assert.Equal(["BF2053", "BF2056"], data.FindAmmunition("IDName00000334")!.Accidents);
        Assert.NotNull(data.FindAmmunition("IDName00013259"));

        Assert.Equal(50, SeaWeapons.Mines.Count);
        MineDefinition time1 = SeaWeapons.Mine("IDName00004807")!;
        Assert.Equal(("Time", 1, 41, 20, false), (time1.Series, time1.Level, time1.Damage, time1.FuseSeconds, time1.Contact));
        MineDefinition neptune = SeaWeapons.Mine("IDName00004856")!;
        Assert.Equal(("Cross Wave", 10, 1286), (neptune.Series, neptune.Level, neptune.Damage));
        Assert.True(SeaWeapons.Mine("IDName00004817")!.Contact);
        Assert.Equal(10, SeaWeapons.Mine("IDName00004827")!.FuseSeconds);
        // Greek Fire, Smoke, Mechanical Hook and Tracer Thrower series, ten levels each (WikiHouse ShipItem/Grappling).
        Assert.Equal(40, SeaWeapons.Throwers.Count);
        ThrowerDefinition fire1 = SeaWeapons.Thrower("IDName00003604")!;
        // WikiHouse ShipItem/Grappling: 35 burn a second at level 1 (a4ae270; 52pk's 33 is the older figure)
        Assert.Equal(("Fire", 25f, 35), (fire1.Kind, fire1.Range, fire1.Amount));
        Assert.Equal(1002, SeaWeapons.Thrower("IDName00003613")!.Amount);
        Assert.Equal("Mine", ItemCatalog.Text("IDName00004807", "GoodsType"));
        Assert.Equal("Hook", ItemCatalog.Text("IDName00003604", "GoodsType"));
        Assert.Equal(420, Context.Data.PriceOf("IDName00004807"));
        // Shipyards that sell a level-1 grappling hook sell the level-1 throwers beside it.
        Assert.Contains(Context.Data.Npcs.Values, npc => npc.Shop != null && npc.Shop.TryGetValue(18, out List<string>? shelf) && shelf.Contains("IDName00003604"));
    }

    [Client070InstallFact]
    public async Task Special_ammunition_causes_accidents_deepened_by_the_ball_knowledge()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("routeammo");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        SeaNpcState pirate = OnServer(() => SpawnPirate(s, 957_101, 60f));
        try
        {
            AmmunitionDefinition canister = Sea.Data.FindAmmunition("IDName00000335")!;
            AmmunitionDefinition chain = Sea.Data.FindAmmunition("IDName00000336")!;
            AmmunitionDefinition piercing = Sea.Data.FindAmmunition("IDName00000334")!;
            OnServer(() =>
            {
                Assert.Equal(10, s.AccidentChance(canister));
                Assert.Equal(1, s.AccidentStacks(canister));
                Learn(s, "WORK_USKILL_DMSJ", 5);
                Learn(s, "WORK_USKILL_WGSJ", 3);
                Learn(s, "WORK_USKILL_SXSJ", 2);
                Assert.Equal(60, s.AccidentChance(canister));
                Assert.Equal(5, s.AccidentStacks(canister));
                Assert.Equal(40, s.AccidentChance(chain));
                Assert.Equal(30, s.AccidentChance(piercing));
                for (int i = 0; i < 60 && pirate.AccidentStacks(SeaAccident.Ignite) == 0; i++) s.AmmunitionAccidents(canister, pirate, null);
                for (int i = 0; i < 60 && pirate.AccidentStacks(SeaAccident.SquareSail) == 0; i++) s.AmmunitionAccidents(chain, pirate, null);
                for (int i = 0; i < 60 && pirate.AccidentStacks(SeaAccident.Smoke) == 0; i++) s.AmmunitionAccidents(piercing, pirate, null);
                Assert.Equal(5, pirate.AccidentStacks(SeaAccident.Ignite));
                Assert.Equal(3, pirate.AccidentStacks(SeaAccident.SquareSail));
                Assert.Equal(3, pirate.AccidentStacks(SeaAccident.Rudder));
                Assert.Equal(2, pirate.AccidentStacks(SeaAccident.Leak));
                Assert.Equal(4, pirate.HitPenalty);
                Assert.Equal(1f - 0.09f - 0.06f, pirate.SpeedFactor, 3);
            });
            int before = OnServer(() => pirate.Hull);
            // Ignite 5 stacks x 50 + Leak 2 x 100 a second on a 5000-hull ship (scale 1): the hull burns.
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => pirate.Hull) <= before - 450, Wait), $"hull {pirate.Hull} of {before}");
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "SeaEvent Accident BF2052"), Wait), "no SeaEvent Accident");

            // On a player ship the accident is the client buff and hurts every second.
            int hull = OnServer(() =>
            {
                s.SetShipHull(s.ShipHullMax);
                Assert.True(s.ApplyBuff(SeaAccident.Leak, 10, "test", stack: true));
                return s.ShipHull;
            });
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => s.ShipHull) < hull, Wait), "Leak did not hurt the own ship");
        }
        finally
        {
            OnServer(() => Sea.Despawn(pirate.Definition.Id));
        }
    }

    [Client070InstallFact]
    public async Task Splash_attack_and_potshot_hit_the_ships_around_the_target()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("routesplash");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        (SeaNpcState a, SeaNpcState b, SeaNpcState c) = OnServer(() => (SpawnPirate(s, 957_201, 50f), SpawnPirate(s, 957_202, 50f), SpawnPirate(s, 957_203, 50f)));
        try
        {
            OnServer(() =>
            {
                // b sits 8 units from a, c 40 units away.
                b.PlaceAt(a.X + 8f, a.Z, 0);
                c.PlaceAt(a.X, a.Z + 40f, 0);
                var damage = new VolleyDamage(100, 60, 4);
                var watchers = Sea.Sailors(s.Scene).ToList();
                s.Splash(a, damage, watchers);
                Assert.Equal(5000, b.Hull);
                Learn(s, "WORK_USKILL_JS", 3);
                Assert.Equal(9f, s.SplashRadius);
                s.Splash(a, damage, watchers);
                Assert.Equal(5000 - 50, b.Hull);
                Assert.Equal(5000, c.Hull);

                // Potshot: refused while moving without Aim; then each volley also hits the others for 30 % (level 1).
                Learn(s, "WORK_USKILL_LS", 1);
                Spirit(s);
                (float x, float z) = s.Mover!.Now();
                s.MoveTo(x + 30f, z);
                Assert.True(s.ShipMoving);
                s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "WORK_USKILL_LS"));
                Assert.False(s.PotshotActive);
                Learn(s, "WORK_USKILL_MZJ", 1);
                s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "WORK_USKILL_LS"));
                Assert.True(s.PotshotActive, "Aim did not allow Potshot under way");
                int bBefore = b.Hull, cBefore = c.Hull;
                s.PotshotVolleys(a, new VolleyDamage(100, 0, 0), a.X, a.Z, 200f);
                Assert.Equal(bBefore - 30, b.Hull);
                Assert.Equal(cBefore - 30, c.Hull);
            });
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "Potshot can only be used while your ship is not moving") && Heard(log, "SeaEvent Splash"), Wait),
                "no Potshot refusal / Splash event");
        }
        finally
        {
            OnServer(() => { Sea.Despawn(a.Definition.Id); Sea.Despawn(b.Definition.Id); Sea.Despawn(c.Definition.Id); });
        }
    }

    [Client070InstallFact]
    public async Task Mines_are_laid_go_off_and_the_mine_passives_change_them()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("routemines");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        SeaNpcState pirate = OnServer(() => SpawnPirate(s, 957_301, 40f));
        try
        {
            MineDefinition contact = SeaWeapons.Mine("IDName00004817")!;
            OnServer(() =>
            {
                Assert.Equal(SeaWeapons.LayIntervalSeconds, s.MineLayInterval);
                Assert.Equal(contact.Damage, s.MineDamage(contact));
                Learn(s, "WORK_USKILL_KSBL", 3);
                Learn(s, "WORK_USKILL_QHSL", 1);
                Learn(s, "WORK_USKILL_CJB", 3);
                Assert.Equal(2, s.MineLayInterval);
                Assert.Equal((int)Math.Round(contact.Damage * 1.5), s.MineDamage(contact));
                Assert.Equal(contact.Radius * 1.5f, s.MineRadius(contact), 3);
                Assert.True(s.GiveItem(contact.Key, 2));
                int slot = s.Items.First(p => p.Value.Name == contact.Key).Key;
                // using it at sea starts the aiming (scShowBombArea); the point comes with csPutDownBomb
                Assert.True(s.UseItem(slot));
                Assert.Equal(contact.Key, s.MineAimKey);
                (float sx, float sz) = s.Mover!.Now();
                Assert.Null(s.PutDownMine(sx - 20f, sz));
                Assert.Single(Sea.MinesIn(s.Scene), m => m.Owner == s);
                // The next one waits for the interval.
                Assert.NotNull(s.PutDownMine(sx - 20f, sz - 5f));
                Assert.Single(Sea.MinesIn(s.Scene), m => m.Owner == s);
                // Move the pirate onto the mine: it goes off once armed.
                SeaMine mine = Sea.MinesIn(s.Scene).Single(m => m.Owner == s);
                pirate.PlaceAt(mine.X + 1f, mine.Z, 0);
            });
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => pirate.Hull) < 5000, Wait), "the contact mine never went off");
            Assert.Equal(5000 - (int)Math.Round(contact.Damage * 1.5), OnServer(() => pirate.Hull));
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "SeaEvent MineLaid") && Heard(log, "SeaEvent MineBlast"), Wait), "no mine events");

            // A raider's mine beside the own ship: Waterproof Cabin 5 takes 25 % off.
            MineDefinition timed = SeaWeapons.Mine("IDName00004816")!;
            int hull = OnServer(() =>
            {
                // The pirate the first mine provoked holds her fire (a station ship only shoots back at her target).
                pirate.Target = null;
                pirate.AggroUntil = 0;
                s.SetShipHull(s.ShipHullMax);
                Learn(s, "WORK_USKILL_SMC", 5);
                Assert.Equal(75, s.MineTaken(100));
                (float x, float z) = s.Mover!.Now();
                SeaMine raider = Sea.LayMine(s.Scene, x, z, SeaWeapons.Mine("IDName00004826")!, 400, 30f, null, pirate);
                return s.ShipHull;
            });
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => s.ShipHull) <= hull - 300, Wait), $"the raider's mine never hurt the ship ({s.ShipHull} of {hull})");
            // 400 less Waterproof Cabin's 25 % (other pirates of the scene may shoot as well: the line names the mine's share).
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "explodes beside your ship (-300 hull)"), Wait), "no mine line with -300");

            // Explosion Delay (Mine Delay buff): a timed mine waits 60 s more.
            OnServer(() =>
            {
                Assert.True(s.ApplyBuff(SeaWorld.MineDelayBuff, 60));
                (float x, float z) = s.Mover!.Now();
                SeaMine late = Sea.LayMine(s.Scene, x + 200f, z, SeaWeapons.Mine("IDName00004827")!, 10, 5f, s, null);
                late.ExplodeAt = GameClock.TickCount64;
            });
            await Pump(client, 3500);
            Assert.Contains(OnServer(() => Sea.MinesIn(s.Scene).ToList()), m => m.Owner == s && m.Delayed);
        }
        finally
        {
            OnServer(() => Sea.Despawn(pirate.Definition.Id));
        }
    }

    [Client070InstallFact]
    public async Task Fire_and_smoke_throwers_burn_and_blind_with_greek_fire_adding_damage()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("routefire");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        SeaNpcState pirate = OnServer(() => SpawnPirate(s, 957_401, 20f));
        try
        {
            ThrowerDefinition fire = SeaWeapons.Thrower("IDName00003613")!;
            ThrowerDefinition smoke = SeaWeapons.Throwers.Values.First(t => t.Kind == "Smoke" && t.Level == 5);
            OnServer(() =>
            {
                Assert.Equal(40, s.FireBurnPerSecond(fire));
                Learn(s, "WORK_USKILL_XLH", 5);
                Assert.Equal(50, s.FireBurnPerSecond(fire));
                s.Character.ShipHook = fire.Key;
                Assert.Same(fire, s.FittedThrower);
                s.SeaTarget = pirate.Definition.Id;
                Assert.True(s.ThrowerStunt(fire));
                Assert.Equal(50, pirate.Accidents[SeaAccident.Fire].Amount);
                s.Character.ShipHook = smoke.Key;
                Assert.True(s.ThrowerStunt(smoke));
                Assert.Equal(25, pirate.HitPenalty);
            });
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => pirate.Hull) <= 5000 - 100, Wait), "the fire did not burn");
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "SeaEvent Thrower Fire") && Heard(log, "ablaze"), Wait), "no thrower event / line");
        }
        finally
        {
            OnServer(() => Sea.Despawn(pirate.Definition.Id));
        }
    }

    /// <summary>
    /// SHIP-14 balance (owner's condition): with a grappling hook (cell 6) and a thrower (cell 7) fitted together, the thrower's
    /// Throw is the Grappling stunt's throw: one cooldown for both, so a captain cannot burn or slow a ship and board her in
    /// the same cooldown. The duel sum below is the comparison sent to the owner: the same ship and captain, hook only /
    /// thrower only / both, counted in Grappling uses over a three-minute duel.
    /// </summary>
    [Client070InstallFact]
    public async Task A_hook_and_a_thrower_fitted_together_share_the_grappling_cooldown_at_sea()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("routeboth");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        SeaNpcState pirate = OnServer(() => SpawnPirate(s, 957_402, 20f));
        try
        {
            ThrowerDefinition fire = SeaWeapons.Throwers.Values.First(t => t.Kind == "Fire" && t.Level == 1);
            int row = OnServer(() =>
            {
                Learn(s, "US_HOOK", 10);
                Spirit(s);
                s.Character.ShipHook = "IDName00003584"; // grappling hook, level 1
                s.Character.ShipThrower = fire.Key;
                s.SeaTarget = pirate.Definition.Id;
                return s.Character.UniqueSkills.FindIndex(e => e.Key == "US_HOOK");
            });
            Assert.True(OnServer(() => s.GrapplingHookFitted && s.FittedThrower == fire), "hook and thrower are not both fitted");

            // Throw: the fire is on the pirate, and the Grappling stunt is now waiting
            OnServer(() => { s.UseShipThrower(); });
            Assert.True(OnServer(() => pirate.Accidents.ContainsKey(SeaAccident.Fire)), "the thrower did not throw: " + string.Join(" | ", log.TakeLast(4)));
            OnServer(() => { s.UseUniqueSkill(row); });
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "ready again in"), Wait), "the hook could board in the thrower's cooldown");
            // and the other way round: Throw waits as well
            lock (log) log.Clear();
            OnServer(() => { s.UseShipThrower(); });
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "ready again in"), Wait), "Throw fired twice in one cooldown");

            // the duel sum (same captain and ship; 0.70 hover texts: Grappling 100 SP; cooldown a server rule)
            UniqueSkillDefinition hook = ClientSession.UniqueSkills.First(d => d.Key == "US_HOOK");
            const int Duel = 180;
            int uses = 1 + Duel / hook.CooldownSeconds;
            int burn = OnServer(() => s.FireBurnPerSecond(fire)) * fire.Seconds;
            int hull = OnServer(() => s.FleetHullMax);
            string Line(string who, int boardings, int throws) =>
                $"{who}: {boardings} boarding tries + {throws} throws = {boardings + throws} Grappling uses; fire {throws * burn} hull ({100.0 * throws * burn / hull:F0} % of a hull of {hull})";
            _output.WriteLine($"SHIP-14 duel of {Duel} s, Grappling cooldown {hook.CooldownSeconds} s, {hook.SpCost} SP a use, {fire.Key} level {fire.Level}: {burn} hull a throw");
            _output.WriteLine(Line("hook only", uses, 0));
            _output.WriteLine(Line("thrower only", 0, uses));
            _output.WriteLine(Line("both, burn first and board last", 1, uses - 1));
            _output.WriteLine(Line("both without the shared cooldown (not built)", uses, uses));
            Assert.True(uses > 1);
        }
        finally
        {
            OnServer(() => Sea.Despawn(pirate.Definition.Id));
        }
    }

    [Client070InstallFact]
    public async Task Combo_morale_launch_stab_and_moving_stances_follow_their_passives()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("routeland");
        using GameClient _ = client;
        OnServer(() =>
        {
            // Combo Hit: +3 a blow, a miss clears it; Swift keeps it about half the time.
            Learn(s, "WORK_USKILL_LD", 1);
            Spirit(s);
            s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "WORK_USKILL_LD"));
            Assert.True(s.ComboActive);
            Assert.Equal((0, 3, 6), (s.ComboHit(), s.ComboHit(), s.ComboHit()));
            s.ComboMissed();
            Assert.Equal(0, s.ComboHit());
            Learn(s, "WORK_USKILL_XJ", 1);
            int kept = 0;
            for (int i = 0; i < 400; i++)
            {
                s.ComboHit();
                s.ComboMissed();
                if (s.ComboBonus > 0) kept++;
                while (s.ComboBonus > 0) s.ComboMissed();
            }
            _output.WriteLine($"Swift kept the combo {kept}/400");
            Assert.InRange(kept, 140, 260);

            // Morale: damage paid with SP, 2 HP a point; Courage 3 makes it 5.
            Learn(s, "WORK_USKILL_DZ", 1);
            Spirit(s);
            s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "WORK_USKILL_DZ"));
            Assert.True(s.MoraleActive, "Morale cast no buff");
            int sp = s.Sp;
            Assert.Equal(0, s.ReduceTaken(100));
            Assert.Equal(sp - 50, s.Sp);
            Learn(s, "WORK_USKILL_WS", 3);
            Assert.Equal(5, s.MoraleRatio);
            Assert.Equal(0, s.ReduceTaken(100));
            Assert.Equal(sp - 70, s.Sp);
            s.SetSp(10);
            Assert.Equal(50, s.ReduceTaken(100));

            // Launch Stab makes the swings 20 % longer; Enhanced Launch Stab keeps the speed.
            s.StartCombatState("IsUSSword3", 20);
            Assert.Equal(1200, s.LaunchStabDelay(1000));
            Learn(s, "WORK_USKILL_XLCS", 1);
            Assert.Equal(1000, s.LaunchStabDelay(1000));

            // Fury Slash quickens the swings by 15 %, also under Launch Stab.
            Assert.Equal(1000, s.StanceDelay(1000));
            s.StartCombatState("IsUSFalchion3", 20);
            Assert.Equal(869, s.StanceDelay(1000));

            // Defensive Stance and Kiss of the Holy Gun end on a move unless enhanced, the stance not on a blow.
            s.StartCombatState("IsUSAxe3", 20);
            MonsterDefinition struck = Context.Data.Monsters.Values.First(m => m.Boss.Length == 0);
            s.Attack(struck);
            Assert.True(s.CombatStateActive("IsUSAxe3"), "Defensive Stance ended on a blow");
            s.StartCombatState("IsUSShot4", 20);
            (float x, float z) = s.Mover!.Now();
            s.MoveTo(x + 3f, z + 3f);
            Assert.False(s.CombatStateActive("IsUSAxe3"));
            Assert.False(s.CombatStateActive("IsUSShot4"));
            Learn(s, "WORK_USKILL_QLFS", 1);
            Learn(s, "WORK_USKILL_SQZW", 1);
            s.StartCombatState("IsUSAxe3", 20);
            s.StartCombatState("IsUSShot4", 20);
            s.MoveTo(x - 3f, z - 3f);
            Assert.True(s.CombatStateActive("IsUSAxe3"), "Enhanced Defensive Stance: the stance ended on a move");
            Assert.True(s.CombatStateActive("IsUSShot4"), "Enhanced Kiss of the Holy Gun: the state ended on a move");
        });
        await Pump(client, 200);
    }

    [Client070InstallFact]
    public async Task Tornado_slash_hits_every_enemy_around_and_wounding_shot_holds()
    {
        int scene = OnServer(() => Context.Data.Monsters.Values.Where(m => m.Scene / 1000 is >= 1024 and < 1100 && m.Scene % 1000 is >= 1 and <= 9)
            .GroupBy(m => m.Scene).Where(g => g.Count() >= 3).Select(g => g.Key).FirstOrDefault());
        Assert.True(scene > 0, "no land scene with three monsters");
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("routetornado");
        using GameClient _ = client;
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach {scene}");
        await Pump(client, 500);
        OnServer(() =>
        {
            Learn(s, "WORK_USKILL_XFZ", 1);
            // 0.70's hover (3 minutes) and route tree (3 sec) disagree: the 0.70-era IGG e-book's 30 s
            Assert.Equal(30, WorkStuntCatalog.Find("WORK_USKILL_XFZ")!.CooldownSeconds);
            Assert.Equal(70, s.TornadoPercent(1));
            Assert.Equal(90, s.TornadoPercent(3));
            Learn(s, "WORK_USKILL_CZ", 3);
            Assert.Equal(s.FightingSkill() == "SKILL_FALCHION" ? 79 : 70, s.TornadoPercent(1));
            Assert.True(s.ApplyBuff(ClientSession.UnionSpiritBuff, 60));
            Assert.Equal(s.FightingSkill() == "SKILL_FALCHION" ? 89 : 80, s.TornadoPercent(1));

            List<MonsterDefinition> three = Context.Data.Monsters.Values.Where(m => m.Scene == scene).Take(3).ToList();
            (float x, float z) = s.Mover!.Now();
            foreach (MonsterDefinition monster in three)
            {
                MonsterState state = World.Monster(monster, s.Copy);
                state.Dead = false;
                state.Hp = Math.Max(state.Hp, monster.Hp);
                state.X = x + 1f;
                state.Z = z + 1f;
            }
            Spirit(s);
            s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "WORK_USKILL_XFZ"));
            if (s.FightingSkill() is "SKILL_SHOT" or "SKILL_HAND") Assert.Equal(0, s.LastTornadoTargets);
            else Assert.True(s.LastTornadoTargets >= 3, $"Tornado Slash struck {s.LastTornadoTargets}");

            // Wounding Shot: a 3 s hold, +2.5 s a level of Enhanced Wounding Shot, with a level-% paralysis chance.
            MonsterDefinition target = three[0];
            MonsterState held = World.Monster(target, s.Copy);
            Assert.Equal(3.0, s.WoundingHold);
            Learn(s, "WORK_USKILL_SESHANG", 4);
            Assert.Equal(13.0, s.WoundingHold);
            s.WoundingShotHits(target, held);
            Assert.True(held.HeldUntil >= GameClock.TickCount64 + 12_500, "the hold is too short");
            int paralysed = 0;
            for (int i = 0; i < 2000; i++)
            {
                held.StunnedUntil = 0;
                s.WoundingShotHits(target, held);
                if (held.StunnedUntil > 0) paralysed++;
            }
            _output.WriteLine($"paralysis {paralysed}/2000 at level 4");
            Assert.InRange(paralysed, 40, 140);
        });
        await Pump(client, 200);
    }
}
