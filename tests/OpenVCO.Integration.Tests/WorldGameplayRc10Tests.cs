using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>rc8 tester round (world/gameplay): city guards at the suburb gates, wild plants that are picked and grow again
/// elsewhere, the walk to a corpse shot from afar before its spoils show, and the quest go-to links that are not NPCs.</summary>
[Collection("server")]
public sealed class WorldGameplayRc10Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();

    public WorldGameplayRc10Tests(ServerFixture fixture, ITestOutputHelper output)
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

    [ClientInstallFact]
    public void Guards_stand_at_the_athens_suburb_gate_on_open_ground()
    {
        List<MonsterDefinition> guards = Context.Data.Monsters.Values.Where(m => m.Guard).ToList();
        _output.WriteLine($"{guards.Count} guards in {guards.Select(g => g.Scene).Distinct().Count()} suburbs");
        List<MonsterDefinition> athens = guards.Where(g => g.Scene == 1024999).ToList();
        Assert.Equal(4, athens.Count);
        Assert.All(athens, guard =>
        {
            Assert.InRange(guard.Id, CityGuards.FirstId, ClientSession.FirstGatherSpotId - 1);
            Assert.True(guard.Hp >= 10_000 && guard.KillExp == 0 && !guard.Aggressive);
        });
        // none in the pirates' havens or the safe scenes
        Assert.DoesNotContain(guards, g => PvpRules.Default.PirateHavenGroups.Contains(g.Scene / 1000) || PvpRules.Default.SafeGroups.Contains(g.Scene / 1000));
        // on the walk grid, near the gate from the city
        SceneLink gate = SceneLinks.Load(_fixture.Server!.Settings).Links.First(l => l.Scene / 1000 == 1024 && !l.Sail && l.TargetScene == 1024999);
        var ground = MonsterGround.Of(_fixture.Server!.Settings, 1024999);
        Assert.All(athens, guard =>
        {
            float distance = MathF.Sqrt((guard.X - gate.TargetX) * (guard.X - gate.TargetX) + (guard.Z - gate.TargetZ) * (guard.Z - gate.TargetZ));
            Assert.True(distance < 30f, $"{guard.Name} {guard.Id} stands {distance:F1} m from the gate");
            if (ground != null) Assert.True(ground.Grid.IsWalkable(guard.X, guard.Z), $"{guard.Name} {guard.Id} off the walk grid");
        });
    }

    [ClientInstallFact]
    public async Task A_notorious_captain_near_the_guards_is_arrested_and_an_honest_one_is_left_alone()
    {
        using GameClient honest = await JoinAsync("itguardhonest");
        using GameClient rogue = await JoinAsync("itguardrogue");
        MonsterDefinition guard = Context.Data.Monsters.Values.First(m => m.Guard && m.Scene == 1024999);
        await GoAsync(honest, 1024999);
        await TeleportAsync(honest, guard.X + 3f, guard.Z);
        await Pump(honest, 2500);
        Assert.Equal(1024999, honest.World.SceneId);
        Assert.True(OnServer(_ => Session("Itguardhonest").Hp == Session("Itguardhonest").MaxHp), "a guard struck an honest captain");

        await GoAsync(rogue, 1024999);
        OnServer(_ => { ClientSession s = Session("Itguardrogue"); s.Character.Notoriety = PvpRules.Default.PinkNotoriety; return 0; });
        await TeleportAsync(rogue, guard.X + 3f, guard.Z);
        Assert.True(await rogue.PumpUntilAsync(() => Heard(rogue, "in the name of the law"), Wait), "the guard did not set on a pink name");
        Assert.True(await LedToPrisonAsync(rogue), "not arrested");
        Assert.True(OnServer(_ => Session("Itguardrogue").Imprisoned && Session("Itguardrogue").Hp > 0), "knocked out instead of arrested");
        rogue.Say("/release");
        await Pump(rogue, 500);
    }

    [ClientInstallFact]
    public async Task Attacking_a_guard_turns_the_name_pink_and_pays_nothing()
    {
        using GameClient client = await JoinAsync("itguardhitter");
        client.Say("/exp SKILL_HAND 6000000");
        await Pump(client, 600);
        MonsterDefinition guard = Context.Data.Monsters.Values.First(m => m.Guard && m.Scene == 1024999);
        await GoAsync(client, 1024999);
        var experience = OnServer(_ => (Session("Itguardhitter").SkillLevel("SKILL_HAND"), Session("Itguardhitter").Character.SkillExperience.GetValueOrDefault("SKILL_HAND")));
        await TeleportAsync(client, guard.X + 1f, guard.Z);
        // a plain click talks to a guard (TownGuardsTests); the force attack (Ctrl+click) attacks it
        // the first blow offends, whether it lands or not
        for (int i = 0; i < 60 && !Heard(client, "your name turns pink"); i++)
        {
            client.ForceAttack(guard.Id);
            await Pump(client, 600);
        }
        Assert.True(Heard(client, "your name turns pink"), "attacking a guard went unpunished");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("Notoriety") == PvpRules.Default.PinkNotoriety, Wait));
        Assert.Equal(experience, OnServer(_ => (Session("Itguardhitter").SkillLevel("SKILL_HAND"), Session("Itguardhitter").Character.SkillExperience.GetValueOrDefault("SKILL_HAND"))));
        Assert.True(await LedToPrisonAsync(client), "the guards did not arrest the attacker");
        client.Say("/release");
        await Pump(client, 500);
    }

    [ClientInstallFact]
    public async Task A_picked_wild_plant_is_gone_for_everyone_and_grows_again_elsewhere()
    {
        using GameClient client = await JoinAsync("itwildplant");
        await GoAsync(client, 1024999);
        (GatherSpot spot, WildPlants wild) = OnServer(context =>
            (Session("Itwildplant").GatherSpots.First(s => s.Node.Scene == 1024999 && WildPlants.IsWildPlant(s) && !WildPlants.Of(context).Gone(s.Id)), WildPlants.Of(context)));
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(spot.Id) != null, Wait), "the wild plant is not shown");
        // its name tab names the plant (Jute, Linen, Catnip...), not the district
        string label = (string)client.World.Find(spot.Id)!.Properties.GetValueOrDefault("Name", "");
        _output.WriteLine($"plant {spot.Id} '{label}' at {spot.X:F1},{spot.Z:F1}");
        Assert.Contains(label, OpenVCO.Bots.Knowledge.Crops070.WildIn(1024999).Select(k => Context.Data.NameOf(k.Crop)));

        OnServer(_ => { wild.Picked(spot); return 0; });
        Assert.True(wild.Gone(spot.Id));
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(spot.Id) == null, Wait), "the picked plant stayed");
        OnServer(_ => { wild.RegrowAll(); return 0; });
        Assert.False(wild.Gone(spot.Id));
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(spot.Id) != null, Wait), "the plant did not grow again");
        GatherSpot now = wild.Current(spot);
        Assert.True(MathF.Abs(now.X - spot.Node.X) <= Math.Max(2f, spot.Node.Reach) + 0.5f && MathF.Abs(now.Z - spot.Node.Z) <= Math.Max(2f, spot.Node.Reach) + 0.5f,
            "the plant grew outside its district");
    }

    [ClientInstallFact]
    public async Task A_corpse_out_of_reach_is_walked_to_before_its_spoils_show()
    {
        using GameClient client = await JoinAsync("itlootwalk");
        client.Say("/exp SKILL_HAND 3000000");
        await GoAsync(client, 1024002);
        float reach = ClientSession.LootReach;
        try
        {
            ClientSession.LootReach = 0.3f;   // even a melee kill is "out of reach": the killer takes the last steps
            DateTime deadline = GameClock.UtcNow.AddSeconds(90);
            bool held = false, shown = false;
            while (GameClock.UtcNow < deadline && !shown)
            {
                Entity? crab = client.World.Monsters.Where(m => m.Name == "Crab" && m.Int("Dead") == 0).OrderBy(m => m.Id).FirstOrDefault();
                if (crab == null) { await Pump(client, 500); continue; }
                await TeleportAsync(client, crab.X + 1.2f, crab.Z);
                for (int swing = 0; swing < 20 && client.World.Find(crab.Id) is { } e && e.Int("Dead") == 0; swing++)
                {
                    client.Attack(crab.Id);
                    await client.PumpUntilAsync(() => client.World.Find(crab.Id) is not { } c || c.Int("Dead") != 0, TimeSpan.FromMilliseconds(800));
                }
                if (OnServer(_ => Session("Itlootwalk").LootPending)) held = true;
                shown = await client.PumpUntilAsync(() => client.World.View(25) is { } view && view.Items.Count > 0, TimeSpan.FromSeconds(6));
            }
            Assert.True(held, "the spoils were not kept back for the walk");
            Assert.True(shown, "the spoils never showed after the walk");
            Assert.False(OnServer(_ => Session("Itlootwalk").LootPending));
        }
        finally
        {
            ClientSession.LootReach = reach;
        }
    }

    [ClientInstallFact]
    public void Quest_go_to_links_to_wild_plants_are_not_npcs()
    {
        // Tasks.ini -746 "Collect Special Plants" points at Jute and Linen in the Athens suburb: the generator makes NPCs of
        // such go-to links, but these are the wild plants themselves (tester rc8: "Jute and Linen NPC's in suburbs";
        // data/game/npc-hidden.csv keeps them out of the world)
        Assert.All(Context.Data.Npcs.Values.Where(npc => npc.Scene / 1000 == 1024 && npc.Name is "Jute" or "Linen"), npc => Assert.NotEqual("", npc.Hidden));
    }
}
