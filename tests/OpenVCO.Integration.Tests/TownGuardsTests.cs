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

    /// <summary>What each client was shown, in the order of the packets: the scenes it entered (Guard 0) and every cursor
    /// (SelectState) a guard got. A test that only looks at the world now and then can miss a look that lasts two seconds.</summary>
    private readonly Dictionary<GameClient, List<(int Scene, int Guard, int Look)>> _looks = new();
    private const int TurnedPink = -1;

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
        var looks = new List<(int Scene, int Guard, int Look)>();
        client.SystemMessageReceived += message =>
        {
            lock (messages) messages.Add(message.Text);
            if (message.Text.Contains("your name turns pink")) looks.Add((client.World.SceneId, 0, TurnedPink));
        };
        client.SceneEntered += scene => looks.Add((scene, 0, 0));
        client.EntityUpdated += (entity, values) =>
        {
            if (values.ContainsKey("SelectState") && Context.Data.Monsters.TryGetValue(entity.Id, out MonsterDefinition? monster) && monster.Guard)
                looks.Add((client.World.SceneId, entity.Id, entity.Int("SelectState")));
        };
        _looks[client] = looks;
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

    /// <summary>The guard showed the hostile cursor in Athens City, and once the captain was marked no guard there went back to
    /// the talk cursor before he was in prison (blows that miss leave an honest name honest, and the guard lets go of it again).</summary>
    private void AssertHostileUntilPrison(GameClient client, MonsterDefinition guard)
    {
        List<(int Scene, int Guard, int Look)> looks = _looks[client];
        int prison = looks.FindLastIndex(look => look.Guard == 0 && look.Scene == PvpRules.Default.PrisonScene);
        List<(int Scene, int Guard, int Look)> town = looks.Take(prison).Where(look => look.Guard != 0 && look.Scene == AthensCity).ToList();
        Assert.True(town.Any(look => look.Guard == guard.Id && look.Look == ClientSession.HostileSelectState), "the guard never showed the hostile cursor");
        int pink = looks.FindIndex(look => look.Look == TurnedPink);
        if (pink >= 0) town = looks.Take(prison).Skip(pink).Where(look => look.Guard != 0 && look.Scene == AthensCity).ToList();
        foreach (IGrouping<int, (int Scene, int Guard, int Look)> one in town.GroupBy(look => look.Guard))
        {
            // on entering a town the first look may be sent before he counts as being there
            List<int> shown = one.Select(look => look.Look).SkipWhile(look => pink < 0 && look != ClientSession.HostileSelectState).ToList();
            Assert.True(shown.All(look => look == ClientSession.HostileSelectState), $"guard {one.Key} showed the talk cursor again before the arrest: {string.Join(", ", shown)}");
        }
    }

    /// <summary>Beaten down by a guard: waits for the fall and presses the arrest window's button.</summary>
    private static async Task<bool> LedToPrisonAsync(GameClient client)
    {
        if (!await client.PumpUntilAsync(() => client.World.Self.Int("Dead") == 1, TimeSpan.FromSeconds(60))) return false;
        client.Command("GoHome Dead");
        return await client.PumpUntilAsync(() => client.World.SceneId == PvpRules.Default.PrisonScene, Wait);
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
        // another test of the shared server may have fought this guard (Soldier96Dec26Tests): he starts whole and at peace
        _output.WriteLine(OnServer(context =>
        {
            MonsterState state = context.World.Monster(guard);
            string found = $"guard {guard.Id} found with {state.Hp} of {guard.Hp} HP, target {state.Target?.Name ?? "none"}";
            state.Hp = guard.Hp;
            state.Target = null;
            return found;
        }));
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
        string guardState = OnServer(context => $"{context.World.Monster(guard).Hp} HP, target {context.World.Monster(guard).Target?.Name ?? "none"}");
        Assert.True(guardState == $"{guard.Hp} HP, target none", "the click attacked the guard: " + guardState);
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
        rogue.Say("/go " + AthensCity);
        Assert.True(await rogue.PumpUntilAsync(() => Heard(rogue, "Guards keep this town"), Wait), "no warning about the town guards");
        // a guard who has him in sight sets on him (one at the arrival may already have: then he is not moved any more)
        OnServer(_ => { ClientSession s = Session("Ittownrogue"); if (s.Scene == AthensCity && s.Hp == s.MaxHp) s.TeleportTo(guard.X + 4f, guard.Z); return 0; });
        // heavy shots: arrested, not knocked out
        Assert.True(await LedToPrisonAsync(rogue), "not arrested");
        List<string> heard = _messages[rogue];
        int recognised = heard.FindIndex(text => text.Contains("in the name of the law")), taken = heard.FindIndex(text => text.Contains("The guards overpower you"));
        Assert.True(recognised >= 0 && taken > recognised, "no guard set on the pink name before the arrest: " + string.Join(" | ", heard));
        // every guard of the town shows him the hostile cursor, from the first look until he is led off (not the talk cursor
        // again while he is overpowered)
        AssertHostileUntilPrison(rogue, guard);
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

    /// <summary>The Korean soldier has a pike in hand: no blow from a shooter's distance, he runs up, thrusts and goes back.</summary>
    [ClientInstallFact]
    public async Task A_pikeman_of_seoul_runs_up_to_strike_and_walks_back_to_his_post()
    {
        const int seoul = 1054001;
        float melee = Context.Data.Rules.Combat.MeleeReach, sight = Context.Data.Rules.Pvp.GuardSight;
        List<MonsterDefinition> guards = Context.Data.Monsters.Values.Where(m => m.Guard && m.Scene == seoul).ToList();
        MonsterDefinition shooter = LoneAthensGuard();
        Assert.All(guards, g => Assert.True(g.Reach == 0f && g.Attack == shooter.Attack && g.Hp == shooter.Hp, $"guard {g.Id}"));
        Assert.Equal(Context.Data.Rules.Pvp.GuardShotReach, shooter.Reach);
        // a standing guard and a spot 8 m from him on open ground, inside the musket's reach, out of every other guard's sight
        var ground = MonsterGround.Of(_fixture.Server!.Settings, seoul)!;
        (MonsterDefinition Guard, float X, float Z)? found = null;
        foreach (MonsterDefinition g in guards.Where(g => g.Patrol == null && g.WanderRadius < 0f))
        {
            for (int i = 0; i < 24 && found == null; i++)
            {
                float a = i * MathF.PI / 12f, x = g.X + 8f * MathF.Cos(a), z = g.Z + 8f * MathF.Sin(a);
                if (ground.Reachable(x, z) && ground.Grid.LineOfSight(g.X, g.Z, x, z)
                    && guards.All(o => o == g || o.Patrol != null || Distance(o.X, o.Z, x, z) > sight + Math.Max(0f, o.WanderRadius))) found = (g, x, z);
            }
        }
        Assert.True(found != null, "no lone pikeman in Seoul");
        (MonsterDefinition guard, float px, float pz) = found!.Value;
        using GameClient rogue = await JoinAsync("ittownpike");
        await GoAsync(rogue, seoul);
        await TeleportAsync(rogue, px, pz);
        OnServer(_ => { Session("Ittownpike").Character.Notoriety = PvpRules.Default.PinkNotoriety; return 0; });
        float nearest = float.MaxValue;
        Assert.True(await rogue.PumpUntilAsync(() => OnServer(context =>
        {
            ClientSession me = context.World.FindPlayer("Ittownpike")!;
            if (me.Imprisoned || me.Scene != seoul) return true;
            foreach (MonsterDefinition g in guards) nearest = Math.Min(nearest, Distance(context.World.Monster(g).X, context.World.Monster(g).Z, px, pz));
            Assert.True(nearest <= melee || me.Hp == me.MaxHp, $"struck from {nearest:F1} m");
            return false;
        }), TimeSpan.FromSeconds(60)), "not arrested");
        _output.WriteLine($"guard {guard.Id}, struck from {nearest:F1} m");
        Assert.True(nearest <= melee, $"arrested from {nearest:F1} m");
        // the town stands still while nobody is in it: the captain comes back, honest
        rogue.Say("/release");
        await Pump(rogue, 500);
        OnServer(_ => { Session("Ittownpike").Character.Notoriety = 0; return 0; });
        await GoAsync(rogue, seoul);
        Assert.True(await rogue.PumpUntilAsync(() => OnServer(context => context.World.Monster(guard).Target == null
            && Distance(context.World.Monster(guard).X, context.World.Monster(guard).Z, guard.X, guard.Z) < 1.5f), TimeSpan.FromSeconds(30)), "the pikeman did not go back to his post");
    }

    [ClientInstallFact]
    public async Task Force_attacking_a_town_guard_turns_an_honest_name_pink_and_makes_it_fight()
    {
        using GameClient client = await JoinAsync("ittownhitter");
        // a trained fist, so that the guard is struck as well as swung at
        client.Say("/exp SKILL_HAND 6000000");
        await Pump(client, 600);
        MonsterDefinition guard = LoneAthensGuard();
        await GoAsync(client, AthensCity);
        await TeleportAsync(client, guard.X + 1f, guard.Z);
        // bare hands swing every 1.4 s and can miss: keep the attack order up until a blow lands (a fixed six seconds was too
        // short on a loaded test machine)
        // a run of misses is luck: ten seconds were seven swings
        DateTime until = DateTime.UtcNow + 4 * Wait;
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
        Assert.True(await LedToPrisonAsync(client), "the guards did not arrest the attacker");
        AssertHostileUntilPrison(client, guard);
        client.Say("/release");
        await Pump(client, 500);
    }

    /// <summary>Nobody is arrested on the open sea, and every other guarded scene keeps its guards: 1000001 and 1000002 only end like a
    /// city and a dock.</summary>
    [Fact]
    public void Only_the_high_seas_lost_their_guards()
    {
        using var scenes = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "scenes.json")));
        int kept = 0;
        foreach (var entry in scenes.RootElement.GetProperty("Scenes").EnumerateArray())
        {
            int scene = entry.GetProperty("Id").GetInt32();
            bool gate = scene % 1000 is 1 or 2 or 11 or 12 && scene / 1000 is not (1900 or 1999);
            bool sea = entry.GetProperty("Kind").GetString() == "ocean";
            Assert.True(PvpRules.Default.Guarded(scene, pirate: false) == (gate && !sea), $"scene {scene}");
            Assert.True(WorldAtlas.GuardedTown(scene, pirate: false) == (gate && !sea), $"scene {scene} for the bots");
            if (gate && !sea) kept++;
        }
        _output.WriteLine($"{kept} guarded scenes");
        Assert.True(kept > 80, $"only {kept} guarded scenes");
    }

    /// <summary>Old guilt: a marked captain, player or bot, sails the high seas free and is arrested in a city and at a dock where no town
    /// guards walk (where they do: A_marked_captain_entering_a_town_is_shot_and_arrested_by_its_guards).</summary>
    [ClientInstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_marked_captain_is_free_at_sea_and_arrested_in_a_city_and_at_a_dock(bool bot)
    {
        using GameClient client = await JoinAsync(bot ? "itmarkedbot" : "itmarkedman");
        string name = bot ? "Itmarkedbot" : "Itmarkedman";
        int[] cities = [1001001, 1003001, 1004001, 1012001, 1016001, 1030001, 1033001, 1034001], docks = [1001002, 1003002, 1004002, 1012002, 1016002, 1030002, 1033002, 1034002];
        int city = cities.First(s => !CityGuards.TownGuardsIn(Context.Data, s)), dock = docks.First(s => !CityGuards.TownGuardsIn(Context.Data, s));
        try
        {
            void Mark() => OnServer(_ =>
            {
                ClientSession s = Session(name);
                s.IsBot = bot;
                s.Character.PrisonSecondsLeft = s.Character.PrisonUntil = 0;
                s.Character.Notoriety = PvpRules.Default.PinkNotoriety;
                return 0;
            });
            Mark();
            client.Say("/ship 1000001");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1000001, Wait), "not on the high seas");
            await Pump(client, 3000);
            Assert.False(OnServer(_ => Session(name).Imprisoned), "arrested on the open sea");
            foreach (int scene in new[] { city, dock })
            {
                Mark();
                client.Say("/go " + scene);
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == PvpRules.Default.PrisonScene, Wait), $"not arrested in {scene}");
                Assert.True(OnServer(_ => Session(name).Imprisoned), $"no term after {scene}");
                _output.WriteLine($"bot {bot}: arrested in {scene}");
                client.Say("/release");
                await client.PumpUntilAsync(() => client.World.SceneId != PvpRules.Default.PrisonScene, Wait);
                await Pump(client, 500);
            }
        }
        finally
        {
            OnServer(_ => { ClientSession s = Session(name); s.IsBot = false; s.Character.PrisonSecondsLeft = s.Character.PrisonUntil = 0; s.Character.Notoriety = 0; return 0; });
        }
    }

    [ClientInstallFact]
    public void Marked_bots_route_round_the_guarded_towns()
    {
        WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
            OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath)));
        // the bots' rule is the server's
        foreach (int scene in new[] { 1024001, 1024002, 1024999, 1024005, 1900001, 1521001, 1521002, 1026001, 1000001, 1000002 })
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
