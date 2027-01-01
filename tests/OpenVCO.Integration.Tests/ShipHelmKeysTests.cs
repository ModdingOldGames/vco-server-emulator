using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The arrow keys at sea (command "Helm"), any point of the charts as a destination of Auto Navigate, and what sunk
/// pirates leave (0.4.1, wishes of two players).</summary>
[Collection("server")]
public sealed class ShipHelmKeysTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private ServerContext Context => fixture.Server!.Context;

    private T OnServer<T>(Func<T> action)
    {
        lock (Context.World.Sync) return action();
    }

    private static Task Pump(GameClient client, int ms) => client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private async Task<(GameClient Client, ClientSession Session)> AtSeaAsync(string account, int scene = 1024003)
    {
        string name = account[..1].ToUpperInvariant() + account[1..];
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), "not at sea");
        ClientSession session = OnServer(() => Context.World.Sessions.First(s => s.Name == name));
        await Pump(client, 500);
        return (client, session);
    }

    private sealed record Watch(float Swung, float MostRate, float Sailed, int MostTurn);

    /// <summary>Holds the helm as the client does (the word again twice a second) and watches the server's ship; the rate is
    /// taken over whole seconds.</summary>
    private async Task<Watch> Hold(GameClient client, ClientSession session, int side, double seconds, bool repeat = true)
    {
        (float x0, float z0, float last) = OnServer(() => { (float x, float z) = session.Mover!.Now(); return (x, z, session.Mover.HeadingNow() / 10f); });
        float swung = 0, most = 0, mark = 0;
        int turn = 0;
        double markAt = GameClient.Now, until = markAt + seconds, word = 0;
        while (GameClient.Now < until)
        {
            if (GameClient.Now >= word && (repeat || word == 0)) { client.Command("Helm " + side); word = GameClient.Now + 0.5; }
            await Pump(client, 20);
            float bow = OnServer(() => session.Mover!.HeadingNow()) / 10f;
            swung += ShipTrack.Wrap(bow - last);
            last = bow;
            turn = Math.Max(turn, Math.Abs(client.World.Self.Turn));
            double now = GameClient.Now;
            if (now - markAt < 1.0) continue;
            most = MathF.Max(most, MathF.Abs(swung - mark) / (float)(now - markAt));
            (mark, markAt) = (swung, now);
        }
        (float x1, float z1) = OnServer(() => session.Mover!.Now());
        var w = new Watch(swung, most, MathF.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0)), turn);
        output.WriteLine($"helm {side} for {seconds:F0} s: {w}");
        return w;
    }

    /// <summary>Never faster than the ship turns anyway: no stretch is ordered at more than her rate, and she comes round no more
    /// in a second. (A stretch is sent a tenth of a second before the last one ends, and from then on her bow is read at its
    /// start, so a reading can be that tenth ahead.)</summary>
    private static void NoFaster(Watch w, float own)
    {
        Assert.True(w.MostTurn <= own * 10f + 0.5f, $"ordered {w.MostTurn} tenths a second, her own {own * 10f}");
        Assert.True(w.MostRate <= own * 1.11f, $"{w.MostRate} degrees a second, her own {own}");
    }

    /// <summary>A place in open water, lying still, the bow free for a good way all round.</summary>
    private async Task<float> OpenWater(GameClient client, ClientSession session)
    {
        (float X, float Z) at = OnServer(() =>
        {
            NavGrid grid = session.MovementGrid!;
            (float minX, float maxX, float minZ, float maxZ) = ClientSession.SeaBounds(grid);
            for (float z = minZ + 150; z < maxZ - 150; z += 20)
                for (float x = minX + 150; x < maxX - 150; x += 20)
                    if (ClientSession.InMainWater(grid, x, z) && Enumerable.Range(0, 24).All(i => grid.LineOfSight(x, z, x + 140 * MathF.Sin(i * MathF.PI / 12), z + 140 * MathF.Cos(i * MathF.PI / 12)))) return (x, z);
            throw new InvalidOperationException("no open water");
        });
        OnServer(() => { session.TeleportTo(at.X, at.Z); return 0; });
        await Pump(client, 800);
        return OnServer(() => session.ShipTurnRate) / 10f;
    }

    [ClientInstallFact]
    public async Task At_anchor_the_keys_turn_her_on_the_spot_and_Set_sail_takes_the_new_heading()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("ithelmanchor");
        using GameClient _ = client;
        float own = await OpenWater(client, session);
        int before = OnServer(() => session.Mover!.HeadingNow());
        Watch right = await Hold(client, session, 1, 6);
        Assert.InRange(right.Swung, own * 6 * 0.75f, own * 6 * 1.03f);
        NoFaster(right, own);
        Assert.True(right.Sailed < 0.05f, $"she sailed {right.Sailed} at anchor");
        client.Command("Helm 0");
        await Pump(client, 2000);
        // the sails set higher or lower do not get her under way either
        client.Command("AdjShipSpeed 0.5");
        client.Command("AdjShipSpeed 1");
        await Pump(client, 1000);
        (float x, float z, int bow) = OnServer(() => { (float a, float b) = session.Mover!.Now(); return (a, b, session.Mover.HeadingNow()); });
        Assert.Equal(0, client.World.Self.Int("AutoDrive"));
        Assert.True(OnServer(() => session.Mover!.SpeedNow) == 0f, "under way without an order");
        Assert.NotEqual(before, bow);

        client.Command("AutoDrive 1");
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => { (float a, float b) = session.Mover!.Now(); return MathF.Abs(a - x) + MathF.Abs(b - z) > 20f; }), TimeSpan.FromSeconds(20)), "Set sail did not get her going");
        (float x2, float z2) = OnServer(() => session.Mover!.Now());
        float course = MathF.Atan2(x2 - x, z2 - z) * 180f / MathF.PI;
        Assert.True(MathF.Abs(ShipTrack.Wrap(course - bow / 10f)) < 3f, $"she sails {course:F0}, her bow lay {bow / 10f:F0}");
        Assert.Equal(1, client.World.Self.Int("AutoDrive"));

        // the anchor cast while a key is held: she loses her way and only turns
        client.Command("AutoDrive 0");
        await Pump(client, 200);
        client.Command("AdjShipSpeed 0.9");
        await Hold(client, session, -1, 7);
        Watch still = await Hold(client, session, -1, 2);
        Assert.True(still.Sailed < 0.2f && still.Swung < -own, $"after the anchor: {still}");
        Assert.Equal(0, client.World.Self.Int("AutoDrive"));
        client.Command("Helm 0");
    }

    [ClientInstallFact]
    public async Task Under_way_the_keys_change_her_heading_only_and_a_silent_key_is_let_go()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("ithelmway");
        using GameClient _ = client;
        float own = await OpenWater(client, session);
        float bow = OnServer(() => session.Mover!.HeadingNow()) * MathF.PI / 1800f;
        (float x, float z) = OnServer(() => session.Mover!.Now());
        client.MoveTo(x + 90 * MathF.Sin(bow), z + 90 * MathF.Cos(bow));
        await Pump(client, 4000);
        float way = OnServer(() => session.Mover!.SpeedNow);
        Assert.True(way > 1f, "not under way");

        Watch left = await Hold(client, session, -1, 5);
        Assert.InRange(left.Swung, -own * 5 * 1.03f, -own * 5 * 0.7f);
        NoFaster(left, own);
        Assert.True(left.Sailed > way * 2f, $"she lost her way: {left.Sailed}");
        // from side to side, and less sail while she turns
        client.Command("AdjShipSpeed 0.5");
        Watch right = await Hold(client, session, 1, 4);
        Assert.True(right.Swung > own * 2f, $"{right.Swung}");
        Assert.True(OnServer(() => session.SteeringByHand), "a change of sail took the helm away");

        // the word no longer comes: amidships within two seconds and a little, and she sails on
        Watch silent = await Hold(client, session, 1, 4, repeat: false);
        Assert.True(silent.Swung < own * 3.2f, $"still turning: {silent.Swung}");
        Assert.False(OnServer(() => session.SteeringByHand));
        Assert.True(OnServer(() => session.Mover!.SpeedNow) > 0.5f, "she stopped");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("AutoDrive") == 1, Wait), "she does not sail on");

        // a click takes the helm back
        client.Command("Helm 1");
        await Pump(client, 400);
        (x, z) = OnServer(() => session.Mover!.Now());
        client.MoveTo(x + 50, z);
        await Pump(client, 300);
        Assert.False(OnServer(() => session.SteeringByHand));
        client.Command("AutoDrive 0");
    }

    [ClientInstallFact]
    public async Task On_the_high_seas_every_ship_turns_at_the_same_handy_rate()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("ithelmchart", 1000001);
        using GameClient _ = client;
        Watch right = await Hold(client, session, 1, 3);
        Assert.InRange(right.Swung, 90f, 137f);
        Assert.True(right.Sailed < 0.05f, $"she sailed {right.Sailed} at anchor");
        client.Command("Helm 0");
    }

    /// <summary>What the player sees of a helm put over, held, reversed and let go: the server's own chords through the client's
    /// ShipTrack and ShipHelm, at 30, 60 and 144 pictures a second.</summary>
    [ClientInstallFact]
    public async Task The_drawn_ship_follows_the_held_helm_softly()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("ithelmdrawn");
        using GameClient _ = client;
        float own = await OpenWater(client, session);
        var sent = new List<(double At, float X, float Z, float DX, float DZ, float Speed, int From, int To, int Turn)>();
        var real = new List<(double At, float X, float Z, float Bow)>();
        double began = GameClient.Now;
        int moves = client.World.Self.MoveCount;
        foreach ((int side, double seconds) in new[] { (1, 4.0), (-1, 5.0), (0, 2.5) })
        {
            double until = GameClient.Now + seconds, word = 0;
            while (GameClient.Now < until)
            {
                if (GameClient.Now >= word) { client.Command("Helm " + side); word = GameClient.Now + 0.5; }
                await Pump(client, 10);
                double now = GameClient.Now - began;
                OnServer(() =>
                {
                    (float x, float z) = session.Mover!.Now();
                    real.Add((now, x, z, session.Mover.HeadingNow() / 10f));
                    return 0;
                });
                Entity self = client.World.Self;
                if (self.MoveCount == moves) continue;
                moves = self.MoveCount;
                OnServer(() => { sent.Add((now, self.X, self.Z, self.DestX, self.DestZ, self.Speed, self.Orient, self.Heading, self.Turn)); return 0; });
            }
        }
        Assert.True(sent.Count > 25, $"{sent.Count} placements");
        foreach (int fps in new[] { 30, 60, 144 })
        {
            var track = new ShipTrack();
            var helm = new ShipHelm();
            helm.SetLength(20f);
            float rate = 0, change = 0, off = 0, last = 0, lastRate = 0;
            int next = 0, at = 0;
            for (double t = sent[0].At + 0.001; t < real[^1].At; t += 1.0 / fps)
            {
                for (; next < sent.Count && sent[next].At <= t; next++)
                    track.Append(sent[next].At, sent[next].X, sent[next].Z, sent[next].DX, sent[next].DZ, sent[next].Speed, sent[next].From, sent[next].To, sent[next].Turn);
                helm.Advance(track, t);
                while (at + 1 < real.Count && real[at + 1].At <= t) at++;
                float now = (helm.Yaw - last) * fps;
                if (t > sent[0].At + 0.1)
                {
                    rate = MathF.Max(rate, MathF.Abs(now));
                    change = MathF.Max(change, MathF.Abs(now - lastRate) * fps);
                    off = MathF.Max(off, MathF.Abs(ShipTrack.Wrap(helm.Yaw - real[at].Bow)));
                }
                (last, lastRate) = (helm.Yaw, now);
            }
            string what = $"{fps} pictures: rate {rate:F2} of {own:F1} degrees a second, change {change:F1} a second, bow off {off:F1}";
            output.WriteLine(what);
            Assert.True(rate <= own * 1.27f && rate >= own * 0.85f, what);
            Assert.True(change <= own * 5f, what);
            Assert.True(off <= 8f, what);
        }
    }

    // ---- any point of the charts ---------------------------------------------------------------------------------------------

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    [ClientInstallFact]
    public void A_point_of_the_sea_is_a_destination_however_far_and_tells_no_name()
    {
        WorldAtlas atlas = LazyAtlas.Value;
        PortDestination athens = PortDirectory.Build(atlas).Single(p => p.Name == "Athens");
        // off Cape Town, the same way from the other chart, and on land
        foreach ((int scene, float x, float z, float least) in new[] { (1000001, -120f, 960f, 1500f), (1000003, -1000f, 150f, 2500f), (1000001, -500f, 300f, 150f) })
        {
            PortDestination to = SeaChart.PointAt(atlas, TestEnvironment.ClientPath, scene, x, z)!;
            NavGrid grid = SceneNavigation.ForMovement(TestEnvironment.ClientPath, scene, atSea: true)!;
            Assert.True(ClientSession.InMainWater(grid, to.X, to.Z), $"({to.X}, {to.Z}) is no open sea");
            Assert.Equal(SeaChart.PointName, to.Name);
            Assert.Equal("", to.Region);
            var way = SeaChart.Way(atlas, TestEnvironment.ClientPath, 1000001, athens.X, athens.Z, to);
            Assert.Equal(scene == 1000001 ? 1 : 2, way.Count);
            float length = 0;
            foreach ((int chart, List<(float X, float Z)> line) in way)
            {
                NavGrid sea = SceneNavigation.ForMovement(TestEnvironment.ClientPath, chart, atSea: true)!;
                for (int i = 1; i < line.Count; i++)
                {
                    length += MathF.Sqrt((line[i].X - line[i - 1].X) * (line[i].X - line[i - 1].X) + (line[i].Z - line[i - 1].Z) * (line[i].Z - line[i - 1].Z));
                    if (i > 1) Assert.True(sea.LineOfSight(line[i - 1].X, line[i - 1].Z, line[i].X, line[i].Z), $"leg {i} on {chart} crosses land");
                }
            }
            output.WriteLine($"Athens to ({x}, {z}) on {scene}: point ({to.X:F0}, {to.Z:F0}), way {length:F0} over {way.Count} charts");
            Assert.True(length >= least, $"{length}");
            float estimate = PortDirectory.SailingDistance(atlas, 1000001, athens.X, athens.Z, to, out float ocean);
            Assert.True(estimate > 0 && Math.Abs(ocean - estimate) < 0.5f, $"{ocean} of {estimate} on the high seas");
        }
        Assert.Null(SeaChart.PointAt(atlas, TestEnvironment.ClientPath, 1024003, 0, 0));
    }

    [ClientInstallFact]
    public async Task Auto_navigate_sails_to_a_point_and_ends_there_at_sea()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("itseapoint", 1000001);
        using GameClient _ = client;
        var see = new OpenVCO.Bots.Perception.BotPerception(client, LazyAtlas.Value, () => GameClient.Now);
        var nav = new Navigator(client, see, TestEnvironment.ClientPath, line => output.WriteLine("nav: " + line));
        using var pilot = new VoyagePilot(client, see, nav);
        // from Athens, farther than a click reaches, round the land
        PortDestination athens = PortDirectory.Build(LazyAtlas.Value).Single(p => p.Name == "Athens");
        PortDestination from = SeaChart.PointAt(LazyAtlas.Value, TestEnvironment.ClientPath, 1000001, athens.X, athens.Z)!;
        OnServer(() => { session.TeleportTo(from.X, from.Z); return 0; });
        await Pump(client, 800);
        PortDestination to = SeaChart.PointAt(LazyAtlas.Value, TestEnvironment.ClientPath, 1000001, -150f, -270f)!;
        float way = PortDirectory.SailingDistance(LazyAtlas.Value, 1000001, from.X, from.Z, to, out float _2);
        output.WriteLine($"from ({from.X:F0}, {from.Z:F0}) to ({to.X:F0}, {to.Z:F0}), {way:F0} in a straight line, {SeaChart.Way(LazyAtlas.Value, TestEnvironment.ClientPath, 1000001, from.X, from.Z, to)[0].Line.Count - 1} legs");
        Assert.True(way > 40f, "no farther than a click");
        Assert.True(pilot.Start(to), pilot.Reason);
        long deadline = GameClock.TickCount64 + 400_000;
        using (ClockGear gear = ClockGear.WhileMoving(client))
            while (pilot.State == VoyageState.Sailing && GameClock.TickCount64 < deadline)
            {
                client.Pump();
                pilot.Update();
                gear.Shift();
                await GameClock.Delay(100);
            }
        Assert.True(pilot.State == VoyageState.Arrived, $"{pilot.State} {pilot.StopKind}: {pilot.Reason}, ship at {see.Position}, {see.DistanceTo(to.X, to.Z):F0} from it");
        Assert.Equal("Arrived at the marked point", pilot.Reason);
        Assert.Equal(1000001, client.World.SceneId);
        Assert.True(see.DistanceTo(to.X, to.Z) < 6f, $"{see.DistanceTo(to.X, to.Z)} from it");

        // the player takes the helm by key: the voyage ends, the ship keeps her way
        PortDestination far = SeaChart.PointAt(LazyAtlas.Value, TestEnvironment.ClientPath, 1000001, from.X, from.Z)!;
        Assert.True(pilot.Start(far), pilot.Reason);
        for (int i = 0; i < 25; i++) { client.Pump(); pilot.Update(); await GameClock.Delay(100); }
        Assert.True(OnServer(() => session.Mover!.SpeedNow) > 0f, "not under way");
        Navigator.KeepWay = true;
        pilot.Interrupt(VoyageStop.Manual, "You took the helm: Auto Navigate paused.");
        Navigator.KeepWay = false;
        client.Command("Helm 1");
        await Pump(client, 600);
        Assert.True(OnServer(() => session.SteeringByHand && session.Mover!.SpeedNow > 0f), "she lost her way when the key took the helm");
        client.Command("Helm 0");
        client.Command("AutoDrive 0");
    }

    // ---- the whole voyage ------------------------------------------------------------------------------------------------------

    [ClientInstallFact]
    public Task Auto_navigate_sails_all_the_way_from_Athens_to_Cape_Town() => Voyage("itvoyagecape", 1000001, -120f, 960f, 1900f);

    [ClientInstallFact]
    public Task Auto_navigate_sails_all_the_way_across_both_charts() => Voyage("itvoyageeast", 1000003, -1000f, 150f, 3000f);

    /// <summary>From the sea off Athens to the end, with provisions aboard; no storms, and the Sea Mermaid keeps pirates away.</summary>
    private async Task Voyage(string account, int chart, float x, float z, float least)
    {
        WorldAtlas atlas = LazyAtlas.Value;
        StormRules storms = OnServer(() => SeaWorld.Of(Context).StormRules);
        bool stormy = storms.Enabled;
        storms.Enabled = false;
        try
        {
            (GameClient client, ClientSession session) = await AtSeaAsync(account, 1000001);
            using GameClient _ = client;
            client.Say("/give DJ006717 1");
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.Items.Values.Any(i => i.Name == "DJ006717")), Wait), "no Sea Mermaid");
            PortDestination athens = PortDirectory.Build(atlas).Single(p => p.Name == "Athens");
            PortDestination from = SeaChart.PointAt(atlas, TestEnvironment.ClientPath, 1000001, athens.X, athens.Z)!;
            int refills = 0;
            void Provision() => OnServer(() =>
            {
                ItemStack food = session.Character.Bags![ViewId.ShipArticle].Values.First(s => s.Name == ClientSession.ProvisionItem);
                if (food.Amount < 600) { food.Amount = 1500; refills++; }
                return 0;
            });
            OnServer(() => { session.Character.ShipMermaid = new ItemStack { Name = "DJ006717", Amount = 1 }; session.TeleportTo(from.X, from.Z); return 0; });
            Provision();
            await Pump(client, 800);
            var see = new OpenVCO.Bots.Perception.BotPerception(client, atlas, () => GameClient.Now);
            var nav = new Navigator(client, see, TestEnvironment.ClientPath, line => output.WriteLine("nav: " + line));
            using var pilot = new VoyagePilot(client, see, nav);
            PortDestination to = SeaChart.PointAt(atlas, TestEnvironment.ClientPath, chart, x, z)!;
            var charts = new List<int> { 1000001 };
            client.SceneEntered += scene => charts.Add(scene);
            Assert.True(pilot.Start(to), pilot.Reason);
            double began = GameClient.Now, sailed = 0;
            (int Scene, float X, float Z) last = (0, 0, 0);
            long deadline = GameClock.TickCount64 + 6_000_000, food = 0;
            using (ClockGear gear = ClockGear.WhileMoving(client))
                while (pilot.State == VoyageState.Sailing && GameClock.TickCount64 < deadline)
                {
                    client.Pump();
                    pilot.Update();
                    if (GameClock.TickCount64 >= food)
                    {
                        food = GameClock.TickCount64 + 5000;
                        Provision();
                        (float X, float Z) at = OnServer(() => session.Mover!.Now());
                        int scene = client.World.SceneId;
                        if (scene == last.Scene) sailed += Math.Sqrt((at.X - last.X) * (at.X - last.X) + (at.Z - last.Z) * (at.Z - last.Z));
                        last = (scene, at.X, at.Z);
                    }
                    gear.Shift();
                    await GameClock.Delay(100);
                }
            string told = $"{pilot.State} {pilot.StopKind}: {pilot.Reason}; {sailed:F0} units in {(GameClient.Now - began) / 60:F1} min of the game, charts {string.Join(" > ", charts)}, provisions laid in {refills} times, ship at {see.Position} on {client.World.SceneId}, goal ({to.X:F0}, {to.Z:F0})";
            output.WriteLine(told);
            Assert.True(pilot.State == VoyageState.Arrived, told);
            Assert.Equal("Arrived at the marked point", pilot.Reason);
            Assert.Equal(chart, client.World.SceneId);
            Assert.True(see.DistanceTo(to.X, to.Z) < 6f, told);
            Assert.True(sailed > least * 0.85, told);
        }
        finally { storms.Enabled = stormy; }
    }

    // ---- the guns while the captain steers -------------------------------------------------------------------------------------

    /// <summary>A pirate that lies still, at a bearing off the captain's bow (degrees, + to starboard).</summary>
    private SeaNpcState Target(ClientSession session, int id, double off) => OnServer(() =>
    {
        SeaWorld sea = SeaWorld.Of(Context);
        (float x, float z) = session.Mover!.Now();
        double a = session.Mover.HeadingNow() * Math.PI / 1800.0 + off * Math.PI / 180.0;
        SeaNpcDefinition d = SeaContent.Pirate(sea.Combat, id, session.Scene, "Test", 10, "Armed", x + 60f * (float)Math.Sin(a), z + 60f * (float)Math.Cos(a));
        d.Copy = session.Copy;
        d.Ai = "";
        d.RespawnSeconds = 0;
        d.Boards = false;
        d.FleePercent = 0;
        // she answers fire, but lies still and does not hit: the captain's guns are measured, not his hull
        d.Speed = 0.01f;
        d.Cannons = 1;
        d.HitPercent = 0;
        return sea.Spawn(d);
    });

    private async Task<(int Shots, float Swung)> Guns(GameClient client, ClientSession session, int side, double seconds, bool tillShot)
    {
        int Shot() => OnServer(() => session.Character.Ammunition!.Values.Sum());
        int before = Shot();
        float last = OnServer(() => session.Mover!.HeadingNow()) / 10f, swung = 0;
        double until = GameClient.Now + seconds, word = 0;
        while (GameClient.Now < until && !(tillShot && Shot() < before))
        {
            if (side != 0 && GameClient.Now >= word) { client.Command("Helm " + side); word = GameClient.Now + 0.5; }
            await Pump(client, 50);
            Assert.False(OnServer(() => { session.SetSailors(999, 0); session.Character.ShipHull = session.ShipHullMax; return session.SeaSunk; }), "her own ship was sunk");
            float bow = OnServer(() => session.Mover!.HeadingNow()) / 10f;
            swung += ShipTrack.Wrap(bow - last);
            last = bow;
        }
        return (before - Shot(), swung);
    }

    [ClientInstallFact]
    public async Task A_key_in_a_fight_ends_the_steering_for_the_guns_but_not_the_auto_fire()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("ithelmguns");
        using GameClient _ = client;
        var heard = new List<string>();
        client.SystemMessageReceived += m => heard.Add(m.Text);
        float own = await OpenWater(client, session);
        OnServer(() => { session.SetShipCannons(4, 4); session.AddAmmunition("IDName00000333", 900); return 0; });
        SeaNpcState pirate = Target(session, 958_301, 0);
        try
        {
            client.Command("AutoCannon 1");
            await Pump(client, 300);
            client.Interact(pirate.Definition.Id);
            await Pump(client, 300);
            client.Command("AutoDrive 0");
            await Pump(client, 100);
            Assert.True(OnServer(() => session.AutoBattery && session.SeaAutoFireTarget == pirate.Definition.Id), "the auto fire did not start");
            int shots = 0;
            float swung = 0;
            double began = GameClient.Now;
            // right round if need be: a battery bears on the way
            (shots, swung) = await Guns(client, session, 1, 40, tillShot: true);
            output.WriteLine($"steered {swung:F0} degrees in {GameClient.Now - began:F0} s until a battery fired {shots} shot");
            Assert.True(shots > 0, "no battery fired while she was steered by hand");
            Assert.True(swung >= own * (GameClient.Now - began - 2) * 0.8, "something else turned her meanwhile");
            Assert.True(OnServer(() => session.AutoBattery && session.SeaAutoFireTarget == pirate.Definition.Id), "the key switched the auto fire off");
            client.Command("Helm 0");
            await Pump(client, 1500);
            (shots, swung) = await Guns(client, session, 0, 25, tillShot: false);
            output.WriteLine($"helm let go: turned {swung:F1} degrees in 25 s, fired {shots} more; " + OnServer(() =>
            {
                (float x, float z) = session.Mover!.Now();
                (float px, float pz) = pirate.Position;
                return $"pirate {Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z)):F0} away, bearing {ShipTrack.Wrap((float)(Math.Atan2(px - x, pz - z) * 180 / Math.PI) - session.Mover.HeadingNow() / 10f):F0}, dead {pirate.Dead}, ";
            }) + string.Join(" | ", heard.TakeLast(8)));
            Assert.True(MathF.Abs(swung) < 1f, $"she was turned {swung} degrees for the guns after the captain had taken the helm");
            Assert.True(shots > 0, "the guns fell silent");
        }
        finally { OnServer(() => { SeaWorld.Of(Context).Despawn(pirate.Definition.Id); return 0; }); }
    }

    /// <summary>A ship armed on one side only was turned at every beat of the combat clock, whoever had the helm.</summary>
    [ClientInstallFact]
    public async Task A_ship_armed_on_one_side_leaves_the_helm_to_the_captain_too()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("ithelmoneside");
        using GameClient _ = client;
        await OpenWater(client, session);
        OnServer(() => { session.SetShipCannons(0, 4); session.AddAmmunition("IDName00000333", 300); return 0; });
        SeaNpcState pirate = Target(session, 958_302, -90);
        try
        {
            client.Interact(pirate.Definition.Id);
            await Pump(client, 300);
            client.Command("AutoDrive 0");
            await Guns(client, session, -1, 2, tillShot: false);
            client.Command("Helm 0");
            await Pump(client, 1500);
            (int shots, float swung) = await Guns(client, session, 0, 8, tillShot: false);
            output.WriteLine($"turned {swung:F1} degrees in 8 s, fired {shots}");
            Assert.True(MathF.Abs(swung) < 1f, $"she was turned {swung} degrees");
            Assert.Equal(pirate.Definition.Id, OnServer(() => session.SeaAutoFireTarget));
        }
        finally { OnServer(() => { SeaWorld.Of(Context).Despawn(pirate.Definition.Id); return 0; }); }
    }

    // ---- what sunk pirates leave ---------------------------------------------------------------------------------------------

    [ClientInstallFact]
    public async Task A_hundred_sunk_pirates_of_each_rank_leave_shot_and_gear_and_every_find_is_told()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("itspoilcount");
        using GameClient _ = client;
        int told = 0, cloth = 0;
        client.SystemMessageReceived += m =>
        {
            if (!m.Text.StartsWith("You receive ", StringComparison.Ordinal)) return;
            told++;
            if (m.Text.Contains("Cloth", StringComparison.Ordinal)) cloth++;
        };
        SeaWorld sea = SeaWorld.Of(Context);
        foreach (int rank in new[] { 1, 5, 10 })
        {
            var found = new SortedDictionary<string, (int Times, int Pieces)>();
            int id = 958_200, barren = 0, all = 0;
            told = cloth = 0;
            for (int i = 0; i < 100; i++)
            {
                // three smugglers, four raiders and three armed ships in ten, as the seas are filled
                string kind = (i % 10) switch { < 3 => "Smuggling", < 7 => "Raiding", _ => "Armed" };
                OnServer(() =>
                {
                    SeaNpcDefinition definition = SeaContent.Pirate(sea.Combat, id, 1024003, "Test", rank, kind, 0f, 0f);
                    definition.RespawnSeconds = 0;
                    definition.Transient = true;
                    session.Items.Clear();
                    session.Cargo.Clear();
                    session.Character.Ammunition!.Clear();
                    SeaNpcState ship = sea.Spawn(definition);
                    session.DamageSeaNpc(ship, ship.Hull + 1);
                    var got = session.Character.Ammunition.Where(a => a.Value > 0).Select(a => (a.Key, a.Value))
                        .Concat(session.Items.Values.Concat(session.Cargo.Values).Select(s => (s.Name, s.Amount))).ToList();
                    if (got.Count == 0) barren++;
                    foreach ((string item, int amount) in got)
                    {
                        string key = kind != "Smuggling" ? Kind(item) : Kind(item).StartsWith("other", StringComparison.Ordinal) ? "smuggler: goods" : "smuggler: " + Kind(item);
                        (int times, int pieces) = found.GetValueOrDefault(key);
                        found[key] = (times + 1, pieces + amount);
                        all++;
                    }
                    return 0;
                });
                if (i % 10 == 9) await Pump(client, 100);
            }
            await Pump(client, 800);
            output.WriteLine($"rank {rank}, 100 ships (30 smugglers, 70 others): " + string.Join("; ", found.Select(f => $"{f.Key} {f.Value.Times} times, {f.Value.Pieces} in all")) + $"; nothing at all {barren}; finds in the magazine, bag and hold {all}, told {told}, cloth among them {cloth}");
            Assert.Equal(70, found["round shot"].Times);
            Assert.True(found.ContainsKey("cannon"), "no cannon in 70 ships");
            Assert.True(told >= all, $"{told} of {all} finds told");
        }

        string Kind(string item)
        {
            if (item == "IDName00000333") return "round shot";
            if (sea.Data.FindAmmunition(item) != null) return "other shot";
            if (sea.Data.FindCannon(item) != null) return "cannon";
            int number = int.TryParse(item.Replace("IDName", ""), out int n) ? n : 0;
            return number is >= 3992 and < 4052 ? "figurehead" : number is >= 4052 and < 4132 ? "ship armour" : number is >= 3594 and < 3634 ? "hook or thrower"
                : number == 4697 ? "repair kit" : number is >= 3835 and <= 3844 ? "cloth" : session.Treasures.Rules.PieceItems.Contains(item) ? "map piece" : number is > 0 ? "other (" + Context.Data.NameOf(item) + ")" : "other " + item;
        }
    }
}
