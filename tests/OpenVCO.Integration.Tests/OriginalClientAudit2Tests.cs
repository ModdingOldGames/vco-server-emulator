using System.Text;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The emulator bugs of the second original-client audit (docs/original-client-reference.md section 31) and the Unity
/// client's sea notes. Each test checks what the beta client needs, as established by that audit and the client analysis
/// noted in the server code.
/// </summary>
[Collection("server")]
public sealed class OriginalClientAudit2Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();
    private readonly Dictionary<GameClient, List<ScriptMessage>> _scripts = new();

    public OriginalClientAudit2Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameData Data => _fixture.Server!.Context.Data;

    private World World => _fixture.Server!.Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        var scripts = new List<ScriptMessage>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message); };
        _notices[client] = notices;
        _scripts[client] = scripts;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession Session(GameClient client) => World.Sessions.First(s => s.Name == Name(client.Options.Account));

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private List<ScriptMessage> Scripts(GameClient client)
    {
        lock (_scripts[client]) return _scripts[client].ToList();
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z}"));
        await Pump(client, 400);
    }

    // 9. Land attack: one click on a monster out of reach makes the player walk up to it and keep swinging at the weapon's
    // pace (0x12 AttackAction repeated) until it dies; 3DCO names the combat target, a move cancels the attack.
    [ClientInstallFact]
    public async Task Clicking_a_monster_once_walks_to_it_and_keeps_attacking()
    {
        using GameClient client = await JoinAsync("ita2attack");
        client.Say("/exp SKILL_HAND 20000");
        await GoAsync(client, 1024002);
        Entity? crab = null;
        Assert.True(await client.PumpUntilAsync(() => (crab = client.World.Monsters.Where(m => m.Name == "Crab").OrderBy(m => m.Id).FirstOrDefault()) != null, Wait), "no crab");
        await TeleportAsync(client, crab!.X + 9f, crab.Z);
        var swings = new List<ActionMessage>();
        client.ActionPlayed += message => { if (message.Kind == ServerMsg.AttackAction && message.ObjectId == ProtocolConstants.SelfObjectId) swings.Add(message); };
        int moves = client.World.Self.MoveCount;

        client.Attack(crab.Id);
        Assert.True(await client.PumpUntilAsync(() => Scripts(client).Any(s => s.Text == ClientSession.CombatTargetVerb + " 6" && s.SecondObjectId == crab.Id), Wait),
            "no 3DCO naming the combat target");
        Assert.True(await client.PumpUntilAsync(() => swings.Count >= 3 || client.World.Find(crab.Id) == null, TimeSpan.FromSeconds(15)),
            $"one click gave {swings.Count} swing(s)");
        Assert.True(client.World.Self.MoveCount > moves, "the player did not walk to the target");
        float dx = client.World.Self.X - crab.X, dz = client.World.Self.Z - crab.Z;
        Assert.True(MathF.Sqrt(dx * dx + dz * dz) <= Data.Rules.Combat.MeleeReach + 0.5f, "the player swung from out of reach");
        _output.WriteLine($"{swings.Count} swings from one click");

        // A move order ends the attack.
        if (client.World.Find(crab.Id) != null)
        {
            client.MoveTo(client.World.Self.X + 6f, client.World.Self.Z);
            await Pump(client, 600);
            int after = swings.Count;
            await Pump(client, 2500);
            Assert.True(swings.Count <= after + 1, "the attack went on after the player walked away");
            Assert.Contains(Scripts(client), s => s.Text == ClientSession.CombatClearVerb);
        }
        Assert.Equal(0, Session(client).AutoAttackTarget);
    }

    // 9b. A swing faces the monster: the placement sent before the clip carries the heading to the target, so a shot or a
    // blow goes at it and not wherever the player last walked (04-guns.mp4: the pistol fired away from the Pirate King).
    [ClientInstallFact]
    public async Task A_swing_turns_the_player_to_the_monster()
    {
        using GameClient client = await JoinAsync("ita2face");
        client.Say("/exp SKILL_HAND 20000");
        await GoAsync(client, 1024002);
        Entity? crab = null;
        Assert.True(await client.PumpUntilAsync(() => (crab = client.World.Monsters.Where(m => m.Name == "Crab").OrderBy(m => m.Id).FirstOrDefault()) != null, Wait), "no crab");
        // stand beside it with the back to it: the last step was away from the crab
        await TeleportAsync(client, crab!.X + 1f, crab.Z);
        client.MoveTo(client.World.Self.X + 0.6f, client.World.Self.Z);
        await Pump(client, 800);
        int swings = 0;
        client.ActionPlayed += message => { if (message.Kind == ServerMsg.AttackAction && message.ObjectId == ProtocolConstants.SelfObjectId) swings++; };
        client.Attack(crab.Id);
        Assert.True(await client.PumpUntilAsync(() => swings > 0, Wait), "no swing");
        lock (World.Sync)
        {
            ClientSession session = Session(client);
            MonsterState state = _fixture.Server!.Context.World.Monster(_fixture.Server.Context.Data.Monsters[crab.Id], session.Copy);
            (float x, float z) = session.Mover!.Now();
            double bearing = Math.Atan2(state.X - x, state.Z - z) * 1800.0 / Math.PI;
            double off = Math.Abs((bearing - session.Mover.HeadingNow()) % 3600.0);
            if (off > 1800.0) off = 3600.0 - off;
            _output.WriteLine($"heading {session.Mover.HeadingNow()} bearing {bearing:F0}");
            Assert.True(off <= 150.0, $"the player swung {off / 10.0:F0} degrees away from the crab");
        }
    }

    // 9c. A monster faces the one it fights (the land skill videos: the mummy and the tomb raider struck sideways or with
    // their backs to the player): provoked, it turns to him, and it turns again when he steps round it; the client gets the
    // heading in a standing 0x2a placement.
    [ClientInstallFact]
    public async Task A_provoked_monster_turns_to_face_the_player_and_follows_him_round()
    {
        using GameClient client = await JoinAsync("ita2mobface");
        await GoAsync(client, 1024002);
        Entity? crab = null;
        Assert.True(await client.PumpUntilAsync(() => (crab = client.World.Monsters.Where(m => m.Name == "Crab").OrderBy(m => m.Id).FirstOrDefault()) != null, Wait), "no crab");
        MonsterDefinition definition = Data.Monsters[crab!.Id];
        float cx, cz;
        lock (World.Sync)
        {
            // it stands still for the test: a crab that wandered off between this and the blow faces the player from elsewhere
            MonsterState state = World.Monster(definition, Session(client).Copy);
            (state.WalkingUntil, state.NextWanderAt) = (0, GameClock.TickCount64 + 120_000);
            (cx, cz) = (state.X, state.Z);
        }
        // east of it: it must look east (900 tenths)
        await TeleportAsync(client, cx + 1.2f, cz);
        lock (World.Sync) World.Provoke(definition, Session(client));
        Assert.True(await client.PumpUntilAsync(() => Off(crab.Heading, 900) <= 150, Wait), $"the crab did not turn to the player (client heading {crab.Heading})");
        lock (World.Sync) Assert.True(Off(World.Monster(definition, Session(client).Copy).Heading, 900) <= 150, "server heading not east");
        // he steps round to its north side: within a tick or two it faces north (0)
        await TeleportAsync(client, cx, cz + 1.2f);
        Assert.True(await client.PumpUntilAsync(() => Off(crab.Heading, 0) <= 150, Wait), $"the crab did not follow the player round (client heading {crab.Heading})");
        lock (World.Sync)
        {
            MonsterState state = World.Monster(definition, Session(client).Copy);
            _output.WriteLine($"crab heading {state.Heading}, target {state.Target?.Name}");
            Assert.True(Off(state.Heading, 0) <= 150, $"server heading {state.Heading} not north");
        }

        static int Off(int heading, int want)
        {
            int off = Math.Abs(heading - want) % 3600;
            return Math.Min(off, 3600 - off);
        }
    }

    // 14. Broadsides: a target on the side without guns makes the ship turn to bring the armed battery to bear (as the original
    // Force Attack does) instead of refusing; a starter ship that lost its guns under the old sinking rule gets them back.
    [ClientInstallFact]
    public async Task Starter_ship_turns_its_armed_side_to_the_target_and_keeps_its_guns()
    {
        using GameClient client = await JoinAsync("ita2guns");
        await GoAsync(client, 1024003, ship: true);
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.Values.Any(e => e.Kind == ObjectKind.SeaNpc), Wait), "no NPC ships");
        Entity pirate = client.World.Entities.Values.Where(e => e.Kind == ObjectKind.SeaNpc).OrderBy(e => e.Id).First();
        // The scene's pirates are shared by the whole collection (playerbots and other tests fire at them): one sunk a moment
        // ago ignores clicks, so the target is afloat and whole for this test.
        lock (World.Sync)
        {
            SeaNpcState? target = SeaWorld.Of(_fixture.Server!.Context).Find(pirate.Id, 1024003);
            Assert.NotNull(target);
            (target!.Dead, target.Gone, target.Hull, target.Target) = (false, false, target.Definition.Hull, null);
        }
        await TeleportAsync(client, pirate.X + 25f, pirate.Z + 5f);
        int side;
        lock (World.Sync)
        {
            ClientSession session = Session(client);
            Assert.Equal(2, session.Character.CannonsLeft);
            Assert.Equal(2, session.Character.CannonsRight);
            (float x, float z) = session.Mover!.Now();
            double bearing = Math.Atan2(pirate.X - x, pirate.Z - z) * 1800.0 / Math.PI;
            double relative = (bearing - session.Mover.HeadingNow()) % 3600.0;
            if (relative > 1800.0) relative -= 3600.0;
            if (relative <= -1800.0) relative += 3600.0;
            side = relative >= 0 ? 1 : 0;
            // Empty the battery facing the pirate.
            session.SetShipCannons(side == 0 ? 0 : 2, side == 1 ? 0 : 2);
        }
        int moves = client.World.Self.MoveCount;
        client.Interact(pirate.Id);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "guns to bear"), Wait), "no turn to the armed side");
        Assert.False(Heard(client, "You have no cannons on the"));
        Assert.True(client.World.Self.MoveCount > moves, "the ship did not turn");

        // Old sinking rule: a starter ship with no guns at all gets its starting battery back once.
        lock (World.Sync)
        {
            ClientSession session = Session(client);
            session.Character.CannonsLeft = 0;
            session.Character.CannonsRight = 0;
            session.Character.ShipRulesVersion = 0;
            session.Save();
        }
        client.Disconnect();
        await Task.Delay(1500);
        using GameClient again = await JoinAsync("ita2guns");
        lock (World.Sync)
        {
            ClientSession session = Session(again);
            session.EnsureShipState();
            Assert.Equal(2, session.Character.CannonsLeft);
            Assert.Equal(2, session.Character.CannonsRight);
        }
    }

    // 13. HaveConsTask (guild task state; ship ini [Other_00000022] halo + OBJSTATE ConsTask icon) is 0 on NPC ships.
    [ClientInstallFact]
    public async Task Npc_ships_carry_no_guild_task_halo()
    {
        using GameClient client = await JoinAsync("ita2halo");
        await GoAsync(client, 1024003, ship: true);
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.Values.Any(e => e.Kind == ObjectKind.SeaNpc), Wait), "no NPC ships");
        foreach (Entity pirate in client.World.Entities.Values.Where(e => e.Kind == ObjectKind.SeaNpc))
            Assert.Equal(0, Convert.ToInt32(pirate.Properties["HaveConsTask"]));
        Assert.Equal(0, Convert.ToInt32(client.World.Self.Properties["HaveConsTask"]));
    }
// 8. Minimap caption: the scene state carries Name = the scene's map name key (DlgMap lblSenceName is bound to it).
    [ClientInstallFact]
    public async Task Scene_state_names_the_scene_for_the_minimap_ribbon()
    {
        using GameClient client = await JoinAsync("ita2caption");
        foreach ((int scene, string key) in new[] { (1024001, "IDName00003353"), (1024999, "IDName00005883"), (1024002, "IDName00005872") })
        {
            await GoAsync(client, scene);
            Assert.Equal(key, client.World.SceneText("Name"));
            string ini = File.ReadAllText(Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "window", "map", scene + ".ini"), Encoding.Latin1);
            Assert.Contains(key, ini);
        }
    }

    // 1. Booth: view 14 exists from the start (dlgBooth counts its entries against StallSellMax before it lets an article in).
    [ClientInstallFact]
    public async Task Stall_view_exists_before_the_booth_window_opens_and_takes_articles()
    {
        using GameClient client = await JoinAsync("ita2booth");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ClientSession.StallView) != null, Wait), "no stall view after entering the world");
        Assert.Equal(4, client.World.Self.Int("StallSellMax"));
        await GoAsync(client, 1024002);
        int slot = client.World.View(ViewId.BagItems)!.Items.Keys.First();
        client.Command($"StallSell {ViewId.BagItems} {slot} 1 10");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ClientSession.StallView)?.Items.Count == 1, Wait), "the article was not put on sale");
    }

    // 5. Exchange icon: a click on a player is acknowledged with 3DCO naming it (the beta's selection), and Exchange
    // without a name trades with the selected player.
    [ClientInstallFact]
    public async Task Clicking_a_player_selects_it_and_the_exchange_icon_trades_with_it()
    {
        using GameClient first = await JoinAsync("ita2swap1");
        using GameClient second = await JoinAsync("ita2swap2");
        await GoAsync(first, 1024002);
        await GoAsync(second, 1024002);
        await TeleportAsync(second, first.World.Self.X + 2f, first.World.Self.Z);
        Entity? other = null;
        Assert.True(await first.PumpUntilAsync(() => (other = first.World.Players.FirstOrDefault(p => p.Name == "Ita2swap2")) != null, Wait), "no other player");
        first.Interact(other!.Id);
        Assert.True(await first.PumpUntilAsync(() => Scripts(first).Any(s => s.Text == ClientSession.CombatTargetVerb + " 7 8 9" && s.SecondObjectId == other.Id), Wait),
            "the click on the player was not acknowledged as a selection");
        first.Command("Exchange");
        Assert.True(await second.PumpUntilAsync(() => Heard(second, "Ita2swap1 wants to trade with you"), Wait), "no trade request from the Exchange icon");
        Assert.False(Heard(first, "Select the player you want to trade with first"));
    }

    // 7. Guild page: ConsDetail is sent again a moment after founding (the page only listens once it is bound).
    [ClientInstallFact]
    public async Task Founding_a_guild_sends_the_guild_detail_again_for_the_guild_page()
    {
        GuildRules rules = Data.Rules.Guild;
        (int level, int fee, bool supporters) = (rules.FounderSkillLevel, rules.CreationFee, rules.RequireSupporters);
        try
        {
            rules.FounderSkillLevel = 1;
            rules.CreationFee = 1000;
            rules.RequireSupporters = false;
            using GameClient client = await JoinAsync("ita2guild");
            client.Say("/money 5000");
            await Pump(client);
            lock (World.Sync) GuildDirectory.OfferCreation(Session(client), 0);
            await Pump(client);
            client.Command("CreateCons Ita2Guild 3 For\u0003the\u0003audit");
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "You founded the guild Ita2Guild"), Wait), "no guild founded");
            Assert.True(await client.PumpUntilAsync(() => Scripts(client).Count(s => s.Text.StartsWith("ConsDetail", StringComparison.Ordinal)) >= 2, TimeSpan.FromSeconds(5)),
                "ConsDetail was not sent again after founding");
            Assert.Equal("Ita2Guild", client.World.Self.Properties["ConsName"]);
        }
        finally
        {
            (rules.FounderSkillLevel, rules.CreationFee, rules.RequireSupporters) = (level, fee, supporters);
        }
    }

    // 3 + 4. Compose: learning a production skill re-announces the MakingItem table at once; MIRes names the materials
    // (display text, 0x03 for spaces) as formatstring.ini compose_condition1 shows them verbatim.
    [ClientInstallFact]
    public async Task Learning_sewing_reannounces_recipes_and_compose_needs_name_the_materials()
    {
        using GameClient client = await JoinAsync("ita2sew");
        var raw = new List<(ServerMsg Id, byte[] Body)>();
        client.MessageReceived += (id, body) => { lock (raw) raw.Add((id, body)); };
        client.Say("/money 200000");
        await GoAsync(client, 1024001);
        var tutor = Data.Npcs[100];
        await TeleportAsync(client, tutor.X + 2f, tutor.Z);
        client.Interact(tutor.Id);
        await Pump(client);
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await Pump(client);
        client.Command("Skill 1 SKILL_PLANTING");
        await Pump(client);
        client.Say("/exp SKILL_PLANTING 60000");
        await Pump(client);
        lock (raw) raw.Clear();
        client.Command("Skill 1 SKILL_SEWING");
        Assert.True(await client.PumpUntilAsync(() => Session(client).SkillLevel("SKILL_SEWING") > 0, Wait), "sewing not learnt");
        Assert.True(await client.PumpUntilAsync(() => { lock (raw) return raw.Any(m => m.Id == ServerMsg.TableCreate && Encoding.Latin1.GetString(m.Body, 2, 16).TrimEnd('\0') == "MakingItem"); }, Wait),
            "MakingItem was not announced again after learning");
        Assert.Contains(client.World.Table("MakingItem")!.Rows, row => Equals(row[1], "SKILL_SEWING"));
        // the Compose window lists the crafts of the Skill table: a normal lesson puts Sewing there at once, no new login needed
        var skills = client.World.Table("Skill")!;
        Assert.Contains(skills.Rows, row => Equals(row[skills.ColumnIndex("Name")], "SKILL_SEWING") && Convert.ToInt32(row[skills.ColumnIndex("Level")]) > 0);

        client.Command("QMI IDName00003835");
        ScriptMessage? needs = null;
        Assert.True(await client.PumpUntilAsync(() => (needs = Scripts(client).LastOrDefault(s => s.Text.StartsWith("MIRes", StringComparison.Ordinal))) != null, Wait), "no MIRes");
        _output.WriteLine(needs!.Text.Replace('\u0003', '_'));
        Assert.DoesNotContain("NEW_", needs.Text);
        Assert.DoesNotContain("IDName", needs.Text);
        Assert.Contains("\u0003Linen", needs.Text);
        Assert.Equal(5, needs.Text.Split(' ').Length);
    }

    // 2. Gathering from the UI: district objects with the gathering SelectState, the ActionSet of the carried tool, a click
    // walks over and gathers; "scan" (the treasure-search magnifier) is a known command.
    [ClientInstallFact]
    public async Task Ore_objects_can_be_clicked_with_a_pickaxe_and_scan_searches()
    {
        const string ImpureMineral = "IDName00004591";
        using GameClient client = await JoinAsync("ita2mine");
        client.Say("/money 100000");
        await GoAsync(client, 1024001);
        var tutor = Data.Npcs[100];
        await TeleportAsync(client, tutor.X + 2f, tutor.Z);
        client.Interact(tutor.Id);
        await Pump(client);
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await Pump(client);
        client.Command("Skill 1 SKILL_MINING");
        await Pump(client, 600);
        client.Say("/exp SKILL_MINING 60000");
        await GoAsync(client, 1024999);
        ResourceNode node = GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Scene == 1024999 && n.Skill == "SKILL_MINING");
        List<Entity> ores = client.World.Entities.Values.Where(e => e.Properties.TryGetValue("SelectState", out object? s) && Convert.ToInt32(s) == ClientSession.OreSelectState).ToList();
        Assert.NotEmpty(ores);
        // A pickaxe only carried gives no pick stance; worn in the weapon hand (right-click) it does.
        Assert.NotEqual(3, client.World.Self.Int("ActionSet"));
        // the tutor's pickaxe is gear: it lies in the equipment tab of the bag
        (int view, int pick) = new[] { ViewId.BagItems, ViewId.BagEquip, ViewId.BagArticle }
            .SelectMany(v => client.World.View(v)?.Items.Where(p => p.Value.TryGetValue("Name", out object? n) && Equals(n, "IDName00003397")).Select(p => (v, p.Key)) ?? [])
            .First();
        client.UseItem(view, pick);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == 3, Wait), "a worn pickaxe does not give the pick ActionSet");

        Entity ore = ores.OrderBy(e => (e.X - node.X) * (e.X - node.X) + (e.Z - node.Z) * (e.Z - node.Z)).First();
        await TeleportAsync(client, ore.X + 8f, ore.Z);
        client.Interact(ore.Id);
        // the walk over, then the first stroke one gathering interval later (12 s for Mining): a fixed 20 s left a loaded shard
        // a few seconds short
        TimeSpan firstStroke = TimeSpan.FromMilliseconds(GameplayData.For(_fixture.Server!.Settings).Gathering.Interval(node.Skill)) + TimeSpan.FromSeconds(20);
        Assert.True(await client.PumpUntilAsync(() => Carried(client, ImpureMineral) > 0 || Heard(client, "[Impure Mineral]") || Heard(client, "Collection Failed") || Heard(client, "advanced resources"), firstStroke), "clicking the ore did nothing: " + OreState());
        string OreState()
        {
            float ox = client.World.Self.X - ore.X, oz = client.World.Self.Z - ore.Z;
            ClientSession me = Session(client);
            string heard;
            lock (_notices[client]) heard = string.Join(" | ", _notices[client].TakeLast(6));
            return $"{MathF.Sqrt(ox * ox + oz * oz):F1} m from the ore, gathering {me.Gathering}, SP {client.World.Self.Int("SP")}, ActionSet {client.World.Self.Int("ActionSet")}, heard {heard}";
        }
        float dx = client.World.Self.X - ore.X, dz = client.World.Self.Z - ore.Z;
        Assert.True(MathF.Sqrt(dx * dx + dz * dz) < 4f, "the player did not walk to the ore");
        client.MoveTo(client.World.Self.X + 3f, client.World.Self.Z);
        await Pump(client, 500);
        Assert.False(Session(client).Gathering);

        await Pump(client, GameplayData.For(_fixture.Server!.Settings).Gathering.Interval(node.Skill) + 100);
        int before;
        lock (_notices[client]) before = _notices[client].Count;
        client.Command("scan");
        Assert.True(await client.PumpUntilAsync(() => { lock (_notices[client]) return _notices[client].Count > before; }, Wait), "scan got no answer");
        await using var stream = new FileStream(_fixture.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        Assert.DoesNotContain("MISSING command 'scan'", await reader.ReadToEndAsync());
    }

    private static int Carried(GameClient client, string item)
        => new[] { ViewId.BagItems, ViewId.BagArticle, ViewId.Cargo }.Select(client.World.View).Where(v => v != null)
            .SelectMany(v => v!.Items.Values).Where(i => i.TryGetValue("Name", out object? n) && Equals(n, item))
            .Sum(i => i.TryGetValue("Amount", out object? a) ? Convert.ToInt32(a) : 1);
}
