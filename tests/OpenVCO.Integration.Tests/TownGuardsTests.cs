using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Town guards (owner decision 2026-12-21, docs/research/town-guards.md): the BBO posts of the cities and docks, guards an
/// honest captain talks to and a marked one is shot and arrested by, who give up a chase past their leash; marked bots keep out of
/// the guarded towns.</summary>
[Collection("server")]
public sealed class TownGuardsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int AthensCity = 1024001;
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();

    public TownGuardsTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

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

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z}"));
        await Pump(client);
    }

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        lock (Context.World.Sync) return action(Context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>A guard of Athens City that stands alone: no other guard within twice the sight (so one guard is tested).</summary>
    private MonsterDefinition LoneAthensGuard()
    {
        float sight = Context.Data.Rules.Pvp.GuardSight;
        List<MonsterDefinition> guards = Context.Data.Monsters.Values.Where(m => m.TownGuard && m.Patrol == null && m.Scene == AthensCity).OrderBy(m => m.Id).ToList();
        Assert.NotEmpty(guards);
        return guards.FirstOrDefault(g => guards.All(o => o == g || Distance(o.X, o.Z, g.X, g.Z) > 2 * sight)) ?? guards[0];
    }

    [ClientInstallFact]
    public void Town_guards_stand_at_the_bbo_posts_of_the_cities_and_docks()
    {
        // (the patrols walking the towns are GuardPatrolTests')
        List<MonsterDefinition> town = Context.Data.Monsters.Values.Where(m => m.TownGuard && m.Patrol == null).ToList();
        CityGuards.TownReport report = Context.Data.TownGuardReport;
        _output.WriteLine($"{town.Count} town guards in {town.Select(g => g.Scene).Distinct().Count()} towns; {report.Skipped.Count} posts skipped");
        foreach (string skipped in report.Skipped) _output.WriteLine("  skipped " + skipped);
        (List<CityGuards.Post> posts, _) = CityGuards.LoadPosts(_fixture.Server!.Settings);
        int townPosts = posts.Count(p => p.Scene % 1000 != 999);
        Assert.True(townPosts >= 370, $"only {townPosts} town posts in guards.json");
        // most of BBO's posts fit our towns; the ones that do not are skipped, not moved far
        Assert.True(town.Count >= townPosts * 8 / 10, $"only {town.Count} of {townPosts} town posts placed");
        Assert.Equal(townPosts, town.Count + report.Skipped.Count);
        Assert.True(town.Select(g => g.Scene).Distinct().Count() >= 35, "town guards in too few towns");
        Assert.All(town, guard =>
        {
            Assert.True(PvpRules.Default.Guarded(guard.Scene, pirate: false), $"guard {guard.Id} in the unguarded scene {guard.Scene}");
            Assert.True(guard.Guard && !guard.Aggressive && guard.KillExp == 0);
            Assert.Equal(PvpRules.Default.GuardHp, guard.Hp);
            Assert.Equal(PvpRules.Default.GuardAttack, guard.Attack);
            Assert.InRange(guard.Id, CityGuards.FirstId, ClientSession.FirstGatherSpotId - 1);
            var ground = MonsterGround.Of(_fixture.Server!.Settings, guard.Scene);
            if (ground != null) Assert.True(ground.Grid.IsWalkable(guard.X, guard.Z), $"guard {guard.Id} in {guard.Scene} off the walk grid");
            // never on an NPC
            Assert.DoesNotContain(Context.Data.Npcs.Values, npc => npc.Scene == guard.Scene && Distance(npc.X, npc.Z, guard.X, guard.Z) < 1.5f);
        });
        // BBO's stats halved: a marked captain of the middle game cannot shoot his way through
        Assert.Equal(10_000, PvpRules.Default.GuardHp);
        Assert.Equal(1_000, PvpRules.Default.GuardAttack);
    }

    [ClientInstallFact]
    public async Task An_honest_captain_talks_to_a_town_guard_and_is_left_alone()
    {
        using GameClient honest = await JoinAsync("ittownhonest");
        MonsterDefinition guard = LoneAthensGuard();
        await GoAsync(honest, AthensCity);
        await TeleportAsync(honest, guard.X + 2f, guard.Z);
        Assert.True(await honest.PumpUntilAsync(() => honest.World.Find(guard.Id) is { } seen && seen.Int("SelectState") == ClientSession.NpcSelectState, Wait),
            "the guard does not show an honest captain the talk cursor");
        // a plain click talks: a short guard line in the NPC dialogue, no fight, no pink name
        honest.Interact(guard.Id);
        Assert.True(await honest.PumpUntilAsync(() => honest.World.Dialogue is { } d && d.ObjectId == guard.Id, Wait), "no guard line");
        string line = string.Join(" ", honest.World.Dialogue!.Entries.Select(e => e.Text));
        _output.WriteLine("guard: " + line);
        Assert.Contains(honest.World.Dialogue!.Entries, e => e.Type == DialogueEntry.Option && e.Number == (int)DialogueAction.Bye);
        await Pump(honest, 2500);
        Assert.False(Heard(honest, "turns pink"), "talking to a guard turned the name pink");
        Assert.Equal(0, honest.World.Self.Int("Notoriety"));
        Assert.True(OnServer(_ => Session("Ittownhonest").Hp == Session("Ittownhonest").MaxHp), "a guard struck an honest captain");
        Assert.True(OnServer(context => context.World.Monster(guard).Hp == guard.Hp && context.World.Monster(guard).Target == null), "the click attacked the guard");
        Assert.Equal(AthensCity, honest.World.SceneId);
        // the service NPCs of the town are still the nearest NPC one talks to (the guards stay out of the NPC list)
        Assert.All(honest.World.Npcs.Where(n => n.IsCityGuard), n => Assert.True(CityGuards.In(Context.Data, AthensCity).Any(g => g.Id == n.Id)));
    }

    [ClientInstallFact]
    public async Task A_marked_captain_entering_a_town_is_shot_and_arrested_by_its_guards()
    {
        using GameClient rogue = await JoinAsync("ittownrogue");
        MonsterDefinition guard = LoneAthensGuard();
        // a pink name in the suburb walks into the town: no arrest at the gate, the guards keep the town
        await GoAsync(rogue, 1024999);
        OnServer(_ => { ClientSession s = Session("Ittownrogue"); s.Character.Notoriety = PvpRules.Default.PinkNotoriety; return 0; });
        await GoAsync(rogue, AthensCity);
        Assert.True(await rogue.PumpUntilAsync(() => Heard(rogue, "Guards keep this town"), Wait), "no warning about the town guards");
        await Pump(rogue, 1500);
        Assert.Equal(AthensCity, rogue.World.SceneId);
        // out of the guards' sight nothing happens; in sight the guard sets on him and he sees the hostile cursor
        await TeleportAsync(rogue, guard.X + 4f, guard.Z);
        // (the guard is seen with the hostile cursor; his shots may land and arrest before the test looks again, so note it while pumping)
        bool hostile = false;
        Assert.True(await rogue.PumpUntilAsync(() =>
        {
            if (rogue.World.Find(guard.Id) is { } seen && seen.Int("SelectState") == ClientSession.HostileSelectState) hostile = true;
            return hostile && Heard(rogue, "in the name of the law");
        }, Wait), hostile ? "the town guard did not set on a pink name" : "the guard still shows a marked captain the talk cursor");
        // heavy shots: arrested, not knocked out
        Assert.True(await rogue.PumpUntilAsync(() => rogue.World.SceneId == PvpRules.Default.PrisonScene, TimeSpan.FromSeconds(60)), "not arrested");
        Assert.True(OnServer(_ => Session("Ittownrogue").Imprisoned && Session("Ittownrogue").Hp > 0), "knocked out instead of arrested");
        rogue.Say("/release");
        await Pump(rogue, 500);
    }

    [ClientInstallFact]
    public async Task A_guard_gives_up_past_its_leash_and_walks_back_to_its_post()
    {
        using GameClient rogue = await JoinAsync("ittownleash");
        MonsterDefinition guard = LoneAthensGuard();
        float leash = Context.Data.Rules.Pvp.GuardLeash, sight = Context.Data.Rules.Pvp.GuardSight;
        var ground = MonsterGround.Of(_fixture.Server!.Settings, AthensCity);
        Assert.NotNull(ground);
        // a spot on open ground just past the leash, in a straight line from the post, out of every guard's sight
        (float X, float Z)? far = null;
        for (int i = 0; i < 72 && far == null; i++)
        {
            float a = i * MathF.PI / 36f, x = guard.X + (leash + 4f) * MathF.Cos(a), z = guard.Z + (leash + 4f) * MathF.Sin(a);
            if (!ground!.Grid.IsWalkable(x, z) || !ground.Grid.LineOfSight(guard.X, guard.Z, x, z)) continue;
            if (CityGuards.In(Context.Data, AthensCity).Any(g => Distance(g.X, g.Z, x, z) < sight + 3f)) continue;
            far = (x, z);
        }
        Assert.True(far != null, "no open spot past the leash");
        await GoAsync(rogue, AthensCity);
        OnServer(_ => { ClientSession s = Session("Ittownleash"); s.Character.Notoriety = PvpRules.Default.PinkNotoriety; return 0; });
        await TeleportAsync(rogue, far!.Value.X, far.Value.Z);
        // the guard has chased him nearly as far: past its leash it lets go and walks back, setting on nobody on the way
        (float gx, float gz) = (guard.X + (far.Value.X - guard.X) * 0.9f, guard.Z + (far.Value.Z - guard.Z) * 0.9f);
        OnServer(context =>
        {
            MonsterState state = context.World.Monster(guard);
            state.X = gx;
            state.Z = gz;
            state.Pursuing = true;
            state.Target = Session("Ittownleash");
            return 0;
        });
        Assert.True(await rogue.PumpUntilAsync(() => OnServer(context => context.World.Monster(guard).Target == null && context.World.Monster(guard).Leashed), Wait),
            "the guard did not let go past its leash");
        Assert.True(await rogue.PumpUntilAsync(() => OnServer(context => Distance(context.World.Monster(guard).X, context.World.Monster(guard).Z, guard.X, guard.Z) < 1.5f),
            TimeSpan.FromSeconds(30)), "the guard did not walk back to its post");
        Assert.True(OnServer(context => context.World.Monster(guard).Target == null), "the guard took the captain up again from its post");
        Assert.True(OnServer(_ => Session("Ittownleash").Hp > 0 && !Session("Ittownleash").Imprisoned));
        OnServer(_ => { ClientSession s = Session("Ittownleash"); s.Character.Notoriety = 0; return 0; });
    }

    [ClientInstallFact]
    public async Task Force_attacking_a_town_guard_turns_an_honest_name_pink_and_makes_it_fight()
    {
        using GameClient client = await JoinAsync("ittownhitter");
        // a trained fist: a new captain's blows mostly miss a guard (high dodge), and only a blow that lands turns the name
        // pink (Wound): with the 1.4 s swing the test sometimes waited out its time on misses alone
        client.Say("/exp SKILL_HAND 6000000");
        await Pump(client, 600);
        MonsterDefinition guard = LoneAthensGuard();
        await GoAsync(client, AthensCity);
        await TeleportAsync(client, guard.X + 1f, guard.Z);
        // bare hands swing every 1.4 s and can miss: keep the attack order up until a blow lands (a fixed six seconds was too
        // short on a loaded test machine)
        DateTime until = DateTime.UtcNow + Wait;
        while (!Heard(client, "your name turns pink") && DateTime.UtcNow < until)
        {
            client.ForceAttack(guard.Id);
            await Pump(client, 1500);
        }
        string GuardState() => OnServer(context =>
        {
            MonsterState state = context.World.Monster(guard);
            ClientSession me = context.World.FindPlayer("ittownhitter")!;
            (float x, float z) = me.Mover!.Now();
            return $"guard hp {state.Hp} dead {state.Dead} at ({state.X:F1}, {state.Z:F1}); me at ({x:F1}, {z:F1}) notoriety {me.Character.Notoriety}";
        });
        Assert.True(Heard(client, "your name turns pink"), "force attacking a guard went unpunished: " + GuardState() + "; heard " + string.Join(" | ", _messages[client].TakeLast(8)));
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(guard.Id) is { } seen && seen.Int("SelectState") == ClientSession.HostileSelectState, Wait),
            "the guard does not show its attacker the hostile cursor");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == PvpRules.Default.PrisonScene, TimeSpan.FromSeconds(60)), "the guards did not arrest the attacker");
        client.Say("/release");
        await Pump(client, 500);
    }

    [ClientInstallFact]
    public void Marked_bots_route_round_the_guarded_towns()
    {
        WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
            OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath)));
        // the bots' rule is the server's
        foreach (int scene in new[] { 1024001, 1024002, 1024999, 1024005, 1900001, 1521001, 1521002, 1026001 })
        {
            Assert.Equal(PvpRules.Default.Guarded(scene, pirate: false), WorldAtlas.GuardedTown(scene, pirate: false));
            Assert.Equal(PvpRules.Default.Guarded(scene, pirate: true), WorldAtlas.GuardedTown(scene, pirate: true));
        }
        // a route between two places that an honest captain takes through a town avoids every guarded town when marked
        List<RouteStep>? honest = atlas.Route(1024999, 1026999);
        Assert.NotNull(honest);
        Assert.Contains(honest!, step => WorldAtlas.GuardedTown(step.Scene, pirate: false));
        List<RouteStep>? marked = atlas.Route(1024999, 1026999, true, s => WorldAtlas.GuardedTown(s, pirate: false));
        _output.WriteLine("honest: " + string.Join(" > ", honest!.Select(s => s.Scene)));
        _output.WriteLine("marked: " + (marked == null ? "none" : string.Join(" > ", marked.Select(s => s.Scene))));
        Assert.True(marked == null || marked.All(step => step.Scene == 1024999 || !WorldAtlas.GuardedTown(step.Scene, pirate: false)));
    }

    /// <summary>Athens palace (owner screenshot 2026-12-21): the two guards flanking King Aiolia stand on the top landing, mirrored about
    /// his line down the stairs, level with him and facing as he does (Generator GuardPostMoves, CityGuards.Post.Hand).</summary>
    [ClientInstallFact]
    public void The_athens_palace_guards_flank_the_king_evenly_on_the_top_landing()
    {
        NpcDefinition king = Context.Data.Npcs[29133];
        List<MonsterDefinition> pair = Context.Data.Monsters.Values
            .Where(m => m.TownGuard && m.Patrol == null && m.Scene == AthensCity && MathF.Abs(m.X - king.X) < 4f && MathF.Abs(m.Z - king.Z) < 4f)
            .OrderBy(m => m.X).ToList();
        Assert.Equal(2, pair.Count);
        // the stairs run down towards (-x, +z): d = (-1, 1) / sqrt 2 down the stairs, p = (1, 1) / sqrt 2 across them
        float r = MathF.Sqrt(0.5f);
        (float Down, float Across) Along(MonsterDefinition m) => ((-(m.X - king.X) + (m.Z - king.Z)) * r, ((m.X - king.X) + (m.Z - king.Z)) * r);
        (float downL, float acrossL) = Along(pair[0]);
        (float downR, float acrossR) = Along(pair[1]);
        _output.WriteLine($"left ({pair[0].X}, {pair[0].Y}, {pair[0].Z}) down {downL:0.00} across {acrossL:0.00}; right ({pair[1].X}, {pair[1].Y}, {pair[1].Z}) down {downR:0.00} across {acrossR:0.00}");
        Assert.InRange(MathF.Abs(downL - downR), 0f, 0.15f);
        Assert.InRange(MathF.Abs(acrossL + acrossR), 0f, 0.15f);
        Assert.InRange(MathF.Abs(downL), 0f, 0.5f);
        Assert.InRange(MathF.Abs(acrossL), 2f, 3f);
        Assert.All(pair, m => Assert.InRange(MathF.Abs(m.Y - king.Y), 0f, 0.1f));
        Assert.All(pair, m => Assert.Equal(king.Facing, m.Facing));
    }
}
