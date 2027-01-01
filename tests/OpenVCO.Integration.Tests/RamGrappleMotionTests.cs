using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Ramming and grappling move the ships (ClientSession.SeaRam.cs, SeaWorld.Ram.cs): the rammer charges and strikes
/// when the hulls meet, a grapple hauls both ships alongside before the crews fight, NPC rammers and boarders do the same,
/// and no ship ever jumps: every sampled step of the dead reckoning stays within what the ship can sail in that time.</summary>
[Collection("server")]
public sealed class RamGrappleMotionTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Ram = "IDName00000922";
    private const string Hook = "IDName00003584";

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();

    public RamGrappleMotionTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private PvpRules Pvp => Context.Data.Rules.Pvp;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var messages = new List<string>();
        client.SystemMessageReceived += message => { lock (messages) messages.Add(message.Text); };
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        _messages[client] = messages;
        return client;
    }

    private bool Heard(GameClient client, string fragment)
    {
        List<string> list = _messages[client];
        lock (list) return list.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        lock (Context.World.Sync) return action(Context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    private static float Distance((float X, float Z) a, (float X, float Z) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    /// <summary>Positions of two ships sampled on the server about every 40 ms while the client is pumped.</summary>
    /// <summary>A charge at a ship close abeam or astern: she must first come round at her own rate, 5 degrees a second for the
    /// smallest (BBO's rams took 5 to 48 s).</summary>
    private static readonly TimeSpan RamWait = TimeSpan.FromSeconds(62);

    private sealed class Track
    {
        public readonly List<(double T, (float X, float Z) A, (float X, float Z) B)> Samples = new();
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        private double _next;

        public void Sample(Func<((float X, float Z) A, (float X, float Z) B)> read)
        {
            if (_clock.Elapsed.TotalSeconds < _next) return;
            ((float X, float Z) a, (float X, float Z) b) = read();
            // the time of the position, not of the asking: read() waits for the world's lock, long on a loaded PC, and a step
            // over that wait looked like a leap (24 units/s in a charge of 16)
            double now = _clock.Elapsed.TotalSeconds;
            _next = now + 0.04;
            Samples.Add((now, a, b));
        }

        /// <summary>Largest speed between two samples of ship A or B (units/s), steps under 0.1 s apart merged.</summary>
        public (float Speed, float Step) Worst(bool b)
        {
            float speed = 0f, step = 0f;
            for (int i = 1; i < Samples.Count; i++)
            {
                double dt = Samples[i].T - Samples[i - 1].T;
                float d = Distance(b ? Samples[i].B : Samples[i].A, b ? Samples[i - 1].B : Samples[i - 1].A);
                step = MathF.Max(step, d);
                if (dt >= 0.02) speed = MathF.Max(speed, d / (float)dt);
            }
            return (speed, step);
        }
    }

    private async Task<(GameClient Client, ClientSession Session, SeaNpcDefinition Pirate)> RammerAsync(string account)
    {
        GameClient captain = await JoinAsync(account);
        captain.Say("/exp SKILL_HAND 6000000");
        await Pump(captain, 600);
        SeaNpcDefinition pirate = OnServer(context => SeaWorld.Of(context).Data.Ships.First(s => s.Scene == 1024003));
        string name = account[..1].ToUpperInvariant() + account[1..];
        OnServer(_ =>
        {
            ClientSession session = Session(name);
            session.Character.ShipRam = Ram;
            session.Character.ShipHook = Hook;
            session.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_BUMP", Level = 1 });
            session.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 1 });
            return 0;
        });
        captain.Say("/ship " + pirate.Scene);
        Assert.True(await captain.PumpUntilAsync(() => captain.World.SceneId == pirate.Scene && captain.World.Self.MoveCount > 0, Wait), "not at sea");
        await Pump(captain, 300);
        return (captain, Session(name), pirate);
    }

    /// <summary>Puts the captain beside the pirate, the given distance off, and holds the pirate still (no patrol leg).</summary>
    private async Task BesideAsync(GameClient captain, ClientSession session, SeaNpcDefinition pirate, float off)
    {
        (float px, float pz) = OnServer(context =>
        {
            SeaNpcState ship = SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)!;
            (float x, float z) = ship.Position;
            // hove to: no patrol leg while the test runs (the AI does not steer a held ship)
            ship.HeldUntil = GameClock.TickCount64 + 180_000;
            ship.Chords.Clear();
            ship.Mover.MoveTo(x, z);
            return (x, z);
        });
        captain.Say(FormattableString.Invariant($"/tp {px + off} {pz}"));
        await Pump(captain, 500);
        // the distance is meant from hull to hull: as much further off as these two hulls are larger than the rule's contact
        float larger = Contact(session, pirate) - Pvp.RamContactDistance;
        captain.Say(FormattableString.Invariant($"/tp {px + off + larger} {pz}"));
        await Pump(captain, 500);
        captain.Interact(pirate.Id);
        await Pump(captain, 400);
        OnServer(_ => { session.SetSp(session.MaxSp); return 0; });
    }

    private ((float X, float Z) A, (float X, float Z) B) Positions(ClientSession session, SeaNpcDefinition pirate)
        => OnServer(context => (session.Mover!.Now(), SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)?.Position ?? (0f, 0f)));

    /// <summary>Track point distance at which the two hulls touch as they lie now.</summary>
    private float Contact(ClientSession session, SeaNpcDefinition pirate) => OnServer(context =>
    {
        SeaWorld sea = SeaWorld.Of(context);
        SeaNpcState ship = sea.Find(pirate.Id, pirate.Scene)!;
        (float x, float z) = session.Mover!.Now();
        (float px, float pz) = ship.Position;
        return sea.HullContact(session.ActiveShipModel, session.Mover.HeadingNow(), x, z, ship.Definition.Model, ship.Mover.HeadingNow(), px, pz, Pvp.RamContactDistance);
    });

    /// <summary>Open water between the captain's hull and an NPC ship's (negative: they overlap).</summary>
    private float Water(ClientSession session, SeaNpcState ship) => OnServer(context => WaterNow(context, session, ship));

    private static float WaterNow(ServerContext context, ClientSession session, SeaNpcState ship)
    {
        ShipHulls hulls = SeaWorld.Of(context).Hulls;
        (float x, float z) = session.Mover!.Now();
        (float px, float pz) = ship.Position;
        return ShipHulls.Clearance(hulls.Of(session.ActiveShipModel)!.Value, x, z, session.Mover.HeadingNow(), hulls.Of(ship.Definition.Model)!.Value, px, pz, ship.Mover.HeadingNow());
    }

    private SeaNpcState State(SeaNpcDefinition pirate) => OnServer(context => SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)!);

    [ClientInstallFact]
    public async Task Ram_is_a_charge_that_strikes_when_the_hulls_meet_without_any_jump()
    {
        (GameClient captain, ClientSession session, SeaNpcDefinition pirate) = await RammerAsync("itramcharge");
        using GameClient _ = captain;
        int bump = OnServer(_ => session.Character.UniqueSkills.FindIndex(u => u.Key == "US_BUMP"));
        await BesideAsync(captain, session, pirate, 16f);
        (float X, float Z) start = OnServer(_ => session.Mover!.Now());
        float cruise = OnServer(_ => session.ShipSpeed);
        var track = new Track();
        captain.UseSkill(bump);
        float strikeGap = -1f, water = 99f;
        (float X, float Z) strikeAt = start;
        bool struck = await captain.PumpUntilAsync(() =>
        {
            track.Sample(() => Positions(session, pirate));
            if (Heard(captain, "You ram the") && strikeGap < 0)
            {
                strikeGap = Distance(track.Samples[^1].A, track.Samples[^1].B);
                strikeAt = track.Samples[^1].A;
                water = Water(session, State(pirate));
            }
            return Heard(captain, "You ram the");
        }, RamWait);
        // and the rebound after the blow
        await captain.PumpUntilAsync(() => { track.Sample(() => Positions(session, pirate)); return false; }, TimeSpan.FromSeconds(2));
        lock (_messages[captain]) _output.WriteLine("captain: " + string.Join(" | ", _messages[captain].TakeLast(6)));
        (float speed, float step) = track.Worst(b: false);
        _output.WriteLine($"cruise {cruise:F1}, worst speed {speed:F1}, largest step {step:F2}, gap at the blow {strikeGap:F1} (water {water:F1}), {track.Samples.Count} samples, sailed {Distance(start, strikeAt):F1}");
        _output.WriteLine("gaps " + string.Join(" ", track.Samples.Where((_, i) => i % 8 == 0).Select(s => Distance(s.A, s.B).ToString("F1"))));
        Assert.True(struck, "the ram never struck");
        Assert.True(Heard(captain, "Ramming speed"), "no charge");
        Assert.InRange(water, -3f, 2.5f);
        float firstGap = track.Samples.Count > 0 ? Distance(track.Samples[0].A, track.Samples[0].B) : 0f;
        _output.WriteLine($"gap at the order {firstGap:F1}; gaps " + string.Join(" ", track.Samples.Where((_, i) => i % 10 == 0).Select(s => Distance(s.A, s.B).ToString("F1"))));
        // the water between the two is 4 to 9 units, by how the hulls happen to lie when the order is given
        Assert.True(firstGap - strikeGap >= 3f, $"the ship did not sail at the target: {firstGap:F1} to {strikeGap:F1}");
        // a step per sample never exceeds what the charge sails in that time (no teleport, no snap)
        float charge = cruise * Pvp.RamChargeSpeedPercent / 100f;
        Assert.True(speed <= charge * 1.25f + 1f, $"the ship moved at {speed:F1} units/s (charge {charge:F1})");
        Assert.True(step <= 2.5f, $"a jump of {step:F2} units between two samples");
        Assert.False(OnServer(_ => session.HelmHeld), "the helm is still held after the rebound");
    }

    [ClientInstallFact]
    public async Task A_held_ship_starts_no_patrol_leg()
    {
        (GameClient captain, ClientSession _, SeaNpcDefinition pirate) = await RammerAsync("itramheld");
        using GameClient __ = captain;
        (float X, float Z) at = OnServer(context =>
        {
            SeaNpcState ship = SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)!;
            (float x, float z) = ship.Position;
            ship.HeldUntil = GameClock.TickCount64 + 5_000;
            ship.Chords.Clear();
            ship.Mover.MoveTo(x, z);
            ship.NextDecisionAt = 0; // the next leg is due now
            return ship.Position;
        });
        await Pump(captain, 2500);
        Assert.InRange(Distance(at, State(pirate).Position), 0f, 0.1f);
        OnServer(context => { SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)!.HeldUntil = 0; return 0; });
    }

    [ClientInstallFact]
    public async Task Ram_comes_round_first_when_the_target_lies_astern()
    {
        (GameClient captain, ClientSession session, SeaNpcDefinition pirate) = await RammerAsync("itramastern");
        using GameClient _ = captain;
        int bump = OnServer(_ => session.Character.UniqueSkills.FindIndex(u => u.Key == "US_BUMP"));
        await BesideAsync(captain, session, pirate, 16f);
        // sail away from the pirate for a moment: the bow points away from it when the ram is ordered
        (float x, float z) = OnServer(_ => session.Mover!.Now());
        captain.MoveTo(x + 30f, z);
        await Pump(captain, 1200);
        float startGap = Distance(Positions(session, pirate).A, Positions(session, pirate).B);
        (float px, float pz) = Positions(session, pirate).B;
        (float sx, float sz) = OnServer(_ => session.Mover!.Now());
        int heading = OnServer(_ => session.Mover!.HeadingNow());
        double off = Math.Abs(((Math.Atan2(px - sx, pz - sz) * 1800.0 / Math.PI - heading) % 3600.0 + 5400.0) % 3600.0 - 1800.0) / 10.0;
        _output.WriteLine($"pirate {off:F0} degrees off the bow, {startGap:F1} away; turn rate {OnServer(_ => session.ShipTurnRate)} tenths/s, settings turn {OnServer(_ => session.ManoeuvreSettings().TurnRate)}, manoeuvres {OnServer(_ => session.ShipManoeuvres)}");
        Assert.True(off > 90 && startGap > Contact(session, pirate) + 2f, "the set-up did not put the pirate astern");
        var track = new Track();
        captain.UseSkill(bump);
        bool struck = await captain.PumpUntilAsync(() =>
        {
            track.Sample(() => Positions(session, pirate));
            return Heard(captain, "You ram the") || Heard(captain, "misses");
        }, RamWait);
        (float speed, float step) = track.Worst(b: false);
        lock (_messages[captain]) _output.WriteLine("captain: " + string.Join(" | ", _messages[captain].TakeLast(4)));
        _output.WriteLine($"gap at the order {startGap:F1}; gaps " + string.Join(" ", track.Samples.Where((_, i) => i % 8 == 0).Select(s => Distance(s.A, s.B).ToString("F1"))) + $"; worst {speed:F1}/s step {step:F2}");
        Assert.True(struck && Heard(captain, "You ram the"), "the ram did not come round and strike");
        Assert.True(step <= 2.5f, $"a jump of {step:F2} units");
    }

    [ClientInstallFact]
    public async Task Grapple_hauls_both_ships_alongside_before_the_crews_fight()
    {
        (GameClient captain, ClientSession session, SeaNpcDefinition pirate) = await RammerAsync("itgrapplehaul");
        using GameClient _ = captain;
        int hook = OnServer(_ => session.Character.UniqueSkills.FindIndex(u => u.Key == "US_HOOK"));
        await BesideAsync(captain, session, pirate, 20f);
        var track = new Track();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        captain.UseSkill(hook);
        double hooksAt = -1;
        float water = 99f;
        SeaNpcState state = State(pirate);
        bool boarded = await captain.PumpUntilAsync(() =>
        {
            // the ships at sea (the captain goes over onto the deck scene once they lie alongside)
            OnServer(_ => { if (session.AtSea) track.Sample(() => Positions(session, pirate)); return 0; }); // one lock: else the last sample may lie on the deck scene
            water = OnServer(context => session.AtSea ? WaterNow(context, session, state) : water);
            if (hooksAt < 0 && Heard(captain, "Grappling hooks fly")) hooksAt = clock.Elapsed.TotalSeconds;
            // the deck fight (BoardingDirectory) or, with the deck off, the calculated crew rounds
            return Heard(captain, "swarms over the rail") || Heard(captain, "Boarding:");
        }, TimeSpan.FromSeconds(10));
        double boardAt = clock.Elapsed.TotalSeconds;
        lock (_messages[captain]) _output.WriteLine("captain: " + string.Join(" | ", _messages[captain].TakeLast(6)));
        Assert.True(hooksAt >= 0, "no hooks");
        Assert.True(boarded, "no boarding");
        float before = Distance(track.Samples[0].A, track.Samples[0].B), after = Distance(track.Samples[^1].A, track.Samples[^1].B);
        (float speedA, float stepA) = track.Worst(b: false);
        (float speedB, float stepB) = track.Worst(b: true);
        _output.WriteLine($"gap {before:F1} -> {after:F1}, boarding {boardAt - hooksAt:F1} s after the hooks; captain {speedA:F1}/s {stepA:F2}, pirate {speedB:F1}/s {stepB:F2}");
        Assert.True(boardAt - hooksAt >= Pvp.GrapplePullSeconds - 0.5, "the crews fought before the ships were hauled together");
        Assert.True(after < before - 5f, $"the ships were not hauled together ({before:F1} -> {after:F1})");
        Assert.True(water is > -2f and < 4f, $"not alongside (water between the hulls {water:F1})");
        Assert.True(stepA <= 2f && stepB <= 2f, "a ship jumped");
    }

    [ClientInstallFact]
    public async Task An_arrow_key_pressed_in_the_charge_breaks_it_off_one_held_since_before_does_not()
    {
        (GameClient captain, ClientSession session, SeaNpcDefinition pirate) = await RammerAsync("itramkey");
        using GameClient _ = captain;
        int bump = OnServer(_ => session.Character.UniqueSkills.FindIndex(u => u.Key == "US_BUMP"));
        await BesideAsync(captain, session, pirate, 60f);
        captain.Command("Helm 1");
        await Pump(captain, 300);
        captain.UseSkill(bump);
        Assert.True(await captain.PumpUntilAsync(() => Heard(captain, "Ramming speed"), Wait), "no charge");
        for (int i = 0; i < 3; i++) { captain.Command("Helm 1"); await Pump(captain, 400); }
        Assert.True(OnServer(_ => session.HelmHeld && !session.SteeringByHand), "the key still held took the helm from the charge");
        captain.Command("Helm 0");
        await Pump(captain, 200);
        Assert.True(OnServer(_ => session.HelmHeld), "letting go of the key broke the charge off");
        captain.Command("Helm -1");
        Assert.True(await captain.PumpUntilAsync(() => Heard(captain, "You break off the ram"), Wait), "the key did not break the charge off");
        Assert.True(OnServer(_ => !session.HelmHeld && session.SteeringByHand), "the captain has not got the helm");
        captain.Command("Helm 0");
    }

    [ClientInstallFact]
    public async Task An_order_given_during_the_charge_is_sailed_after_the_blow()
    {
        (GameClient captain, ClientSession session, SeaNpcDefinition pirate) = await RammerAsync("itramorder");
        using GameClient _ = captain;
        int bump = OnServer(_ => session.Character.UniqueSkills.FindIndex(u => u.Key == "US_BUMP"));
        await BesideAsync(captain, session, pirate, 14f);
        captain.UseSkill(bump);
        Assert.True(await captain.PumpUntilAsync(() => Heard(captain, "Ramming speed"), Wait), "no charge");
        (float x, float z) = OnServer(_ => session.Mover!.Now());
        captain.MoveTo(x + 40f, z + 40f);
        await Pump(captain, 200);
        Assert.True(OnServer(_ => session.HelmHeld), "the order took the helm from the charge");
        Assert.True(await captain.PumpUntilAsync(() => Heard(captain, "You ram the") || Heard(captain, "misses"), RamWait), "the charge did not end");
        Assert.True(await captain.PumpUntilAsync(() => OnServer(_ => !session.HelmHeld), TimeSpan.FromSeconds(4)), "the helm stays held");
        await Pump(captain, 300);
        (float ex, float ez) = OnServer(_ => session.RouteEnd);
        _output.WriteLine($"ordered ({x + 40f:F1}, {z + 40f:F1}), sailing to ({ex:F1}, {ez:F1})");
        Assert.True(Distance((ex, ez), (x + 40f, z + 40f)) < 12f, "the order given during the charge was dropped");
    }

    private async Task<(GameClient Client, ClientSession Session, SeaNpcState Ship)> AmbushAsync(string account, string kind)
    {
        GameClient client = await JoinAsync(account);
        client.Say("/ship 1024003");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003 && client.World.Self.MoveCount > 0, Wait), "not at sea");
        await Pump(client, 600);
        string name = account[..1].ToUpperInvariant() + account[1..];
        ClientSession session = Session(name);
        SeaWorld sea = SeaWorld.Of(Context);
        client.Say("/encounter " + kind);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Pirates!"), Wait), "no ambush");
        client.Command(SeaWorld.PirateAnswerCommand + " 0");
        Assert.True(await client.PumpUntilAsync(() => OnServer(_ => sea.EncounterShipsOf(session).Count()) == 1, Wait), "no pirate ship");
        SeaNpcState ship = OnServer(_ => sea.EncounterShipsOf(session).First());
        return (client, session, ship);
    }

    [ClientInstallFact]
    public async Task An_npc_rammer_charges_and_strikes_when_the_hulls_meet()
    {
        (GameClient client, ClientSession session, SeaNpcState ship) = await AmbushAsync("itnpcram", "armed");
        using GameClient _ = client;
        SeaWorld sea = SeaWorld.Of(Context);
        Assert.True(ship.Definition.Rams, "not a rammer");
        int charges = OnServer(_ => sea.NpcCharges);
        var track = new Track();
        float gap = -1f, water = 99f;
        bool rammed = await client.PumpUntilAsync(() =>
        {
            OnServer(_ => { session.SetShipHull(session.ShipHullMax); return 0; });
            track.Sample(() => OnServer(_ => (session.Mover!.Now(), ship.Position)));
            if (gap < 0 && Heard(client, "rams your ship"))
            {
                gap = Distance(track.Samples[^1].A, track.Samples[^1].B);
                water = Water(session, ship);
            }
            return Heard(client, "rams your ship");
        }, TimeSpan.FromSeconds(90));
        (float speed, float step) = track.Worst(b: true);
        // each step against the time it took: a busy PC looks seldom, and the next chord is sailed up to 0.12 s before the last one ends
        float charge = ship.Definition.Speed * Math.Max(100, sea.Combat.Ai.RamChargeSpeedPercent) / 100f;
        var steps = Enumerable.Range(1, track.Samples.Count - 1).Select(i => (Pause: track.Samples[i].T - track.Samples[i - 1].T,
            Way: Distance(track.Samples[i].B, track.Samples[i - 1].B))).ToList();
        (double Pause, float Way) leap = steps.MaxBy(s => s.Way - charge * (s.Pause + 0.15) * 1.1);
        (double Pause, float Way) longest = steps.MaxBy(s => s.Way);
        bool off = await client.PumpUntilAsync(() => Water(session, ship) > 6f, TimeSpan.FromSeconds(15));
        _output.WriteLine($"gap at the blow {gap:F1} (water {water:F1}), pirate worst {speed:F1}/s (charge {charge:F1}) step {step:F2}, "
            + $"largest step {longest.Way:F2} in {longest.Pause:F2} s, longest pause {steps.Max(s => s.Pause):F2} s, charges {OnServer(_ => sea.NpcCharges) - charges}");
        OnServer(_ => { sea.Despawn(ship.Definition.Id); return 0; });
        Assert.True(rammed, "the Armed ship never rammed");
        Assert.True(OnServer(_ => sea.NpcCharges) > charges, "no charge");
        Assert.InRange(water, -3f, 3f);
        Assert.True(off, "the rammer stayed at the target's side after the blow");
        Assert.True(leap.Way <= charge * (leap.Pause + 0.15) * 1.1 + 0.3, $"the rammer jumped {leap.Way:F2} units in {leap.Pause:F2} s (charge {charge:F1})");
    }

    [ClientInstallFact]
    public async Task An_npc_boarder_hauls_alongside_before_its_crew_boards()
    {
        (GameClient client, ClientSession session, SeaNpcState ship) = await AmbushAsync("itnpcboard", "raiding");
        using GameClient _ = client;
        SeaWorld sea = SeaWorld.Of(Context);
        Assert.True(ship.Definition.Boards, "not a boarder");
        var track = new Track();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double hooksAt = -1;
        float water = 99f;
        bool boarded = await client.PumpUntilAsync(() =>
        {
            // a weak crew on a battered ship: the raider closes and boards at once (MayBoard)
            OnServer(_ =>
            {
                if (session.Character.Sailors > 1) session.SetSailors(1, session.Character.SailorsWounded);
                if (session.ShipHull > session.ShipHullMax / 3) session.SetShipHull(session.ShipHullMax / 3);
                return 0;
            });
            // the ships at sea (the captain goes over onto the deck scene once they lie alongside)
            OnServer(_ => { if (session.AtSea) track.Sample(() => (session.Mover!.Now(), ship.Position)); return 0; });
            water = OnServer(context => session.AtSea ? WaterNow(context, session, ship) : water);
            if (hooksAt < 0 && Heard(client, "throws grappling hooks")) hooksAt = clock.Elapsed.TotalSeconds;
            return Heard(client, "board your ship");
        }, TimeSpan.FromSeconds(90));
        double boardAt = clock.Elapsed.TotalSeconds;
        (float speedA, float stepA) = track.Worst(b: false);
        (float speedB, float stepB) = track.Worst(b: true);
        float gap = track.Samples.Count > 0 ? Distance(track.Samples[^1].A, track.Samples[^1].B) : -1f;
        _output.WriteLine($"hooks at {hooksAt:F1} s, boarding at {boardAt:F1} s, gap {gap:F1}, water {water:F1}; captain {speedA:F1}/s {stepA:F2}, raider {speedB:F1}/s {stepB:F2}");
        OnServer(_ => { sea.Despawn(ship.Definition.Id); return 0; });
        Assert.True(boarded, "the raider never boarded");
        Assert.True(hooksAt >= 0, "no grappling hooks before the boarding");
        Assert.True(boardAt - hooksAt >= sea.Combat.Ai.GrapplePullSeconds - 0.5, "boarded before the ships were hauled together");
        Assert.InRange(water, -2f, 4f);
        Assert.True(stepA <= 2.5f && stepB <= 2.5f, "a ship jumped");
    }
}
