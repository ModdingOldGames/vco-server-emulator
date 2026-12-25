using OpenVCO.Formats.Navigation;
using OpenVCO.Bots.Autopilot;
using System.Numerics;
using System.Text;
using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The bounty boards in play (docs/design/bounty-boards.md): the sheets a click brings, taking, giving up, claiming and what
/// hangs there next; the private targets and who may see and touch them; craft orders; the day's turn, a relog and a restart.
/// Pay and difficulty: BountyBalanceTests; the places: BountyBoardPlacementTests.
/// </summary>
[Collection("server")]
public sealed class BountyBoardTests
{
    private const int Athens = 1024001;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BountyBoardTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;
    private BountyDirectory Bounties => BountyDirectory.Of(Context);
    private static int BoardId(string board, int city = Athens) => BountyBoards.IdOf(city, board);

    /// <summary>A client with what the server told it: its messages and the boards it was shown.</summary>
    private sealed class Player : IDisposable
    {
        public required GameClient Client { get; init; }
        public ClientSession Session { get; set; } = null!;
        public List<string> Heard { get; } = [];
        public List<JsonElement> Boards { get; } = [];
        public List<JsonElement> Logs { get; } = [];
        private readonly StringBuilder _piece = new();

        public void OnScript(string text)
        {
            ScriptCommand command = ScriptCommand.Parse(text);
            if (command.Verb is not ("BountyBoard" or "VoyageLog")) return;
            if (command.Words[1] == "0") _piece.Clear();
            _piece.Append(command.Words[3]);
            if (_piece.Length != int.Parse(command.Words[2])) return;
            var json = JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(_piece.ToString()));
            (command.Verb == "BountyBoard" ? Boards : Logs).Add(json);
        }

        public void Dispose() => Client.Dispose();
    }

    private static async Task<Player> JoinAsync(EmbeddedServer server, string account, bool original = false)
    {
        var player = new Player
        {
            Client = new GameClient(new GameClientOptions
            {
                Host = "127.0.0.1", ListPort = server.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070, Language = original ? "" : "en", DrawsItemModels = !original,
            }),
        };
        player.Client.SystemMessageReceived += message => player.Heard.Add(message.Text);
        player.Client.ScriptReceived += message => player.OnScript(message.Text);
        await player.Client.JoinAsync(account);
        World world = server.Context.World;
        ClientSession? session = null;
        Assert.True(await player.Client.PumpUntilAsync(() =>
        {
            lock (world.Sync) session = world.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null && player.Client.World.Self.MoveCount > 0;
        }, Wait), account + " is not in the world");
        player.Session = session!;
        return player;
    }

    private Task<Player> JoinAsync(string account) => JoinAsync(_fixture.Server!, account);

    /// <summary>A bot account's character: the server knows it by the prefix, as every bot.</summary>
    private Task<Player> BotAsync(string name) => JoinAsync(_fixture.Server!, Context.Settings.Bots.AccountPrefix + name);

    private T On<T>(Func<T> action)
    {
        lock (Context.World.Sync) return action();
    }

    private void On(Action action)
    {
        lock (Context.World.Sync) action();
    }

    private static async Task Until(Player player, Func<bool> done, string what)
        => Assert.True(await player.Client.PumpUntilAsync(done, Wait), $"{what}; heard: {string.Join(" | ", player.Heard.TakeLast(6))}");

    private async Task Go(Player player, int scene, float x, float y, float z, bool ship = false)
    {
        if (ship) player.Client.Say("/ship " + scene);
        else On(() => player.Session.Travel(scene, new Vector3(x, y, z)));
        await Until(player, () => player.Client.World.SceneId == scene && On(() => player.Session.InWorld && player.Session.Scene == scene && player.Session.Mover != null), $"did not reach {scene}");
        if (ship)
        {
            // /tp puts a ship that would land ashore on the nearest water (ClientSession.OntoWater), which can be more than
            // a few units from the point asked for; a hunter that engages the captain takes him off to the battle scene. So
            // the teleport counts once he is near the point or well away from where he arrived, or has left the scene.
            (float ax, float az) = On(() => player.Session.Mover!.Now());
            player.Client.Say(FormattableString.Invariant($"/tp {x} {z}"));
            await Until(player, () => On(() =>
            {
                if (player.Session.Scene != scene) return true;
                if (player.Session.Mover is not { } mover) return false;
                (float nx, float nz) = mover.Now();
                return Math.Abs(nx - x) + Math.Abs(nz - z) < 12 || Math.Abs(nx - ax) + Math.Abs(nz - az) > 12;
            }), "not moved");
        }
    }

    private async Task ToBoard(Player player, string board, int city = Athens)
    {
        NpcDefinition at = Context.Data.Npcs[BoardId(board, city)];
        double a = at.Facing * Math.PI / 1800;
        await Go(player, city, at.X + 2 * (float)Math.Sin(a), at.Y, at.Z + 2 * (float)Math.Cos(a));
    }

    private async Task<JsonElement> Open(Player player, string board, int city = Athens)
    {
        int before = player.Boards.Count;
        player.Client.Command($"Bounty open {BoardId(board, city)}");
        await Until(player, () => player.Boards.Count > before, "no board came");
        return player.Boards[^1];
    }

    private static JsonElement Sheet(JsonElement board, string slot) => board.GetProperty("Sheets").EnumerateArray().Single(s => s.GetProperty("Slot").GetString() == slot);

    private async Task<Bounty> Take(Player player, string slot, int city = Athens)
    {
        string board = slot.StartsWith("craft") ? BountyBoards.Crafting : BountyBoards.Combat;
        await ToBoard(player, board, city);
        JsonElement open = await Open(player, board, city);
        int id = Sheet(open, slot).GetProperty("Id").GetInt32();
        player.Client.Command($"Bounty accept {BoardId(board, city)} {id}");
        await Until(player, () => On(() => BountyDirectory.Held(player.Session, id)?.State == Bounty.Taken), $"{slot} was not taken");
        return On(() => BountyDirectory.Held(player.Session, id)!);
    }

    private MonsterDefinition? Target(Player player, int bounty)
        => On(() => Bounties.Targets.Where(t => t.Target.Holder == player.Session && t.Target.BountyId == bounty).Select(t => t.Monster).FirstOrDefault());

    private async Task<MonsterDefinition> Meet(Player player, Bounty bounty)
    {
        await Go(player, bounty.Scene, bounty.X + 3, bounty.Y, bounty.Z);
        MonsterDefinition? target = null;
        await Until(player, () => (target = Target(player, bounty.Id)) != null && player.Client.World.Entities.ContainsKey(target.Id), "the target did not appear");
        return target!;
    }

    private void Strike(ClientSession session, MonsterDefinition target) => On(() =>
    {
        MonsterState state = Context.World.Monster(target, session.Copy);
        typeof(ClientSession).GetMethod("Wound", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(session, [target, state, state.Hp + 1, 0xff8000u, true]);
    });

    [Client070InstallFact]
    public async Task A_click_opens_the_board_and_no_dialogue()
    {
        using Player p = await JoinAsync("bbclick");
        await ToBoard(p, BountyBoards.Combat);
        await p.Client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        On(() =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Bounties.Sheets(p.Session, Athens);
            _output.WriteLine($"first board: {watch.ElapsedMilliseconds} ms under the world lock");
            watch.Restart();
            Bounties.Sheets(p.Session, 1026001);
            _output.WriteLine($"another board: {watch.ElapsedMilliseconds} ms");
        });
        int dialogues = 0;
        p.Client.DialogueOpened += _ => dialogues++;
        p.Client.Interact(BoardId(BountyBoards.Combat));
        await Until(p, () => p.Boards.Count > 0, "the click opened no board");
        JsonElement board = p.Boards[^1];
        Assert.True(board.GetProperty("Open").GetBoolean());
        Assert.Equal(BountyDirectory.CombatSlots, board.GetProperty("Sheets").EnumerateArray().Select(s => s.GetProperty("Slot").GetString()!).ToArray());
        Assert.InRange(board.GetProperty("Reset").GetInt32(), 1, 86400);
        foreach (JsonElement sheet in board.GetProperty("Sheets").EnumerateArray())
        {
            foreach (string field in new[] { "Title", "Story", "Place", "Seal", "Species" }) Assert.False(string.IsNullOrWhiteSpace(sheet.GetProperty(field).GetString()), field);
            Assert.Single(sheet.GetProperty("Spots").EnumerateArray());
        }
        await ToBoard(p, BountyBoards.Crafting);
        p.Boards.Clear();
        p.Client.Interact(BoardId(BountyBoards.Crafting));
        await Until(p, () => p.Boards.Count > 0, "the click opened no craft board");
        Assert.Equal(BountyDirectory.Crafts.Select(c => "craft-" + c), p.Boards[^1].GetProperty("Sheets").EnumerateArray().Select(s => s.GetProperty("Slot").GetString()!));
        await p.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.Equal(0, dialogues);
    }

    [Client070InstallFact]
    public async Task The_original_client_reads_the_sheets_in_its_message_window()
    {
        using Player p = await JoinAsync(_fixture.Server!, "bbold", original: true);
        await ToBoard(p, BountyBoards.Combat);
        p.Client.Interact(BoardId(BountyBoards.Combat));
        await Until(p, () => p.Heard.Count(line => line.StartsWith("Easy bounty: ") || line.StartsWith("Medium bounty: ") || line.StartsWith("Hard bounty: ")) == 6, "the sheets were not read out");
    }

    [Client070InstallFact]
    public async Task A_land_bounty_is_taken_hunted_and_claimed_and_another_hangs_in_its_place()
    {
        using Player p = await JoinAsync("bbland");
        Bounty bounty = await Take(p, "land-0");
        Assert.Null(Target(p, bounty.Id)); // nothing stands anywhere while the holder is away
        MonsterDefinition target = await Meet(p, bounty);
        Assert.Equal((bounty.Name, bounty.Hp, bounty.Scene), (target.Name, target.Hp, target.Scene));
        int silver = On(() => p.Session.Money);
        Strike(p.Session, target);
        await Until(p, () => On(() => bounty.State == Bounty.Ready), "the kill did not count");
        await p.Client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        Assert.Equal(silver, On(() => p.Session.Money)); // no purse on the target
        await ToBoard(p, BountyBoards.Combat);
        p.Client.Command($"Bounty claim {BoardId(BountyBoards.Combat)} {bounty.Id}");
        await Until(p, () => On(() => p.Session.Money) == silver + bounty.Silver, "the silver was not paid");
        await Until(p, () => p.Boards[^1].GetProperty("Happened").GetString() == "torn", "the sheet was not torn off");
        Assert.Equal(bounty.Id, p.Boards[^1].GetProperty("Which").GetInt32());
        JsonElement next = Sheet(p.Boards[^1], "land-0");
        Assert.NotEqual(bounty.Id, next.GetProperty("Id").GetInt32());
        Assert.Equal("open", next.GetProperty("State").GetString());
        // paid once
        p.Client.Command($"Bounty claim {BoardId(BountyBoards.Combat)} {bounty.Id}");
        await p.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        Assert.Equal(silver + bounty.Silver, On(() => p.Session.Money));
        Assert.DoesNotContain(On(() => Bounties.Targets.ToList()), t => t.Target.Holder == p.Session);
    }

    [Client070InstallFact]
    public async Task A_target_leaves_with_its_holder_and_when_the_bounty_is_given_up()
    {
        using Player p = await JoinAsync("bbleave");
        Bounty bounty = await Take(p, "land-1");
        MonsterDefinition target = await Meet(p, bounty);
        await ToBoard(p, BountyBoards.Combat);
        await Until(p, () => Target(p, bounty.Id) == null, "the target stayed without its holder");
        Assert.False(On(() => Context.Data.Monsters.ContainsKey(target.Id)));
        target = await Meet(p, bounty);
        // from the quest log, wherever he is
        p.Client.Command($"VoyageLog abandon {ClientSession.BountyLogId + bounty.Id}");
        await Until(p, () => Target(p, bounty.Id) == null && !p.Client.World.Entities.ContainsKey(target.Id), "the target stayed after the bounty was given up");
        // the same sheet hangs there again: giving up is no way to a better one
        await ToBoard(p, BountyBoards.Combat);
        JsonElement sheet = Sheet(await Open(p, BountyBoards.Combat), "land-1");
        Assert.Equal((bounty.Id, "open"), (sheet.GetProperty("Id").GetInt32(), sheet.GetProperty("State").GetString()));
    }

    [Client070InstallFact]
    public async Task Strangers_and_bots_neither_see_nor_harm_a_target_and_a_party_bot_waits_for_its_captain()
    {
        using Player p = await JoinAsync("bbowner");
        using Player stranger = await JoinAsync("bbstranger");
        using Player bot = await BotAsync("bb1");
        Assert.True(bot.Session.IsBot);
        Bounty bounty = await Take(p, "land-2");
        MonsterDefinition target = await Meet(p, bounty);
        await Go(stranger, bounty.Scene, bounty.X + 1, bounty.Y, bounty.Z);
        await Go(bot, bounty.Scene, bounty.X, bounty.Y, bounty.Z + 1);
        await bot.Client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2));
        await stranger.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.False(bot.Client.World.Entities.ContainsKey(target.Id));
        Assert.False(stranger.Client.World.Entities.ContainsKey(target.Id));
        MonsterState state = On(() => Context.World.Monster(target, p.Session.Copy));
        var around = typeof(ClientSession).GetMethod("MonstersAround", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var skill = typeof(ClientSession).GetMethod("SkillTarget", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        void Untouched(ClientSession session) => On(() =>
        {
            session.StartAutoAttack(target);
            Assert.NotEqual(target.Id, session.AutoAttackTarget);
            session.Attack(target);
            Assert.False(session.SendPetAt(target));
            Assert.DoesNotContain(target, (List<MonsterDefinition>)around.Invoke(session, [30f])!);
            Assert.NotSame(target, skill.Invoke(session, []));
            Context.World.Provoke(target, session);
            Assert.NotSame(session, state.Target);
        });
        Untouched(bot.Session);
        Untouched(stranger.Session);
        Strike(bot.Session, target);
        Strike(stranger.Session, target);
        bot.Client.Interact(target.Id);
        await bot.Client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        Assert.Equal((target.Hp, false), On(() => (state.Hp, state.Dead)));

        var teamOf = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
        // in the captain's party: still nothing until he fights it himself
        On(() =>
        {
            var team = new Team(8801, p.Session);
            team.Members.Add(bot.Session);
            teamOf.SetValue(p.Session, team);
            teamOf.SetValue(bot.Session, team);
        });
        await bot.Client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2));
        Assert.False(bot.Client.World.Entities.ContainsKey(target.Id));
        Untouched(bot.Session);
        On(() =>
        {
            typeof(ClientSession).GetMethod("Wound", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(p.Session, [target, state, 1, 0xff8000u, true]);
        });
        await Until(bot, () => bot.Client.World.Entities.ContainsKey(target.Id), "the party bot was not told of the fight");
        Strike(bot.Session, target);
        Assert.Equal(Bounty.Ready, On(() => bounty.State)); // the party's kill is the captain's
        On(() => { teamOf.SetValue(p.Session, null); teamOf.SetValue(bot.Session, null); });
        // and a bot reads no board
        await ToBoard(bot, BountyBoards.Combat);
        bot.Client.Command($"Bounty open {BoardId(BountyBoards.Combat)}");
        bot.Client.Interact(BoardId(BountyBoards.Combat));
        await bot.Client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        Assert.Empty(bot.Boards);
        Assert.Null(On(() => bot.Session.Character.Bounties));
    }

    [Client070InstallFact]
    public async Task A_sea_bounty_waits_on_the_chart_for_its_captain_alone()
    {
        using Player p = await JoinAsync("bbsea");
        using Player bot = await BotAsync("bb2");
        Bounty bounty = await Take(p, "sea-0");
        await Go(bot, bounty.Scene, bounty.X + 6, 0, bounty.Z, ship: true);
        await Go(p, bounty.Scene, bounty.X + 70, 0, bounty.Z, ship: true);
        int ship = 0;
        await Until(p, () => (ship = On(() => Bounties.Targets.FirstOrDefault(t => t.Target.BountyId == bounty.Id && t.Target.Holder == p.Session).ShipId)) != 0, "no ship on the chart");
        await Until(p, () => p.Client.World.Entities.ContainsKey(ship) || On(() => p.Session.Scene != bounty.Scene), "the captain does not see it");
        await bot.Client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2));
        Assert.False(bot.Client.World.Entities.ContainsKey(ship));
        SeaWorld sea = SeaWorld.Of(Context);
        On(() =>
        {
            Assert.Null(sea.FindFor(bot.Session, ship));
            SeaNpcState? state = sea.Find(ship, bounty.Scene);
            if (state == null) return; // she has set on the captain already
            Assert.False(sea.Engage(state, bot.Session));
            Assert.NotSame(bot.Session, state.Target);
            Assert.True(sea.Engage(state, p.Session));
        });
        await Until(p, () => p.Client.World.SceneId == sea.OpenSeaHost, "the battle did not begin");
        On(() =>
        {
            SeaNpcState copy = sea.EncounterShipsOf(p.Session).Single();
            Assert.Equal((bounty.Name, 0, 0), (copy.Definition.Name, copy.Definition.Gold, copy.Definition.FleePercent));
            Assert.False(copy.Definition.Boards); // an easy ship never boards
            p.Session.DamageSeaNpc(copy, copy.Hull + 1);
        });
        await Until(p, () => On(() => bounty.State == Bounty.Ready), "sinking her did not count");
    }

    [Client070InstallFact]
    public async Task Sheets_turn_with_the_day_and_a_taken_bounty_stays_through_the_turn_and_a_relog()
    {
        Bounty taken;
        Dictionary<string, int> first;
        using (Player p = await JoinAsync("bbday"))
        {
            taken = await Take(p, "land-0");
            first = On(() => Bounties.Sheets(p.Session, Athens).ToDictionary(b => b.Slot, b => b.Id));
            Assert.Equal(first, On(() => Bounties.Sheets(p.Session, Athens).ToDictionary(b => b.Slot, b => b.Id)));
        }
        await Task.Delay(500);
        using Player again = await JoinAsync("bbday");
        On(() =>
        {
            Assert.Equal(Bounty.Taken, BountyDirectory.Held(again.Session, taken.Id)?.State);
            Assert.Equal(first, Bounties.Sheets(again.Session, Athens).ToDictionary(b => b.Slot, b => b.Id));
            again.Session.Character.Bounties!.Boards[Athens / 1000].Day = "2026-01-01"; // yesterday's sheets
            Dictionary<string, int> next = Bounties.Sheets(again.Session, Athens).ToDictionary(b => b.Slot, b => b.Id);
            Assert.Equal(first.Keys.Order(), next.Keys.Order());
            foreach ((string slot, int id) in next) Assert.True(slot == "land-0" ? id == taken.Id : id != first[slot], slot);
        });
        await Meet(again, On(() => BountyDirectory.Held(again.Session, taken.Id)!));
    }

    [Client070InstallFact]
    public async Task A_taken_bounty_survives_a_server_restart()
    {
        string work = Path.Combine(_fixture.WorkDirectory, "bounty-restart");
        Directory.CreateDirectory(work);
        EmulatorSettings Settings()
        {
            EmulatorSettings settings = EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"));
            settings.ClientPath = TestEnvironment.ClientPath!;
            (settings.BindAddress, settings.PublicAddress, settings.ListPort, settings.GamePort) = ("127.0.0.1", "127.0.0.1", 0, 0);
            settings.Bots.Enabled = false;
            settings.PlayerBots.Count = 0;
            settings.Population.Enabled = false;
            settings.SeaCombat.Encounters = false;
            settings.Admin.AllAccountsAreAdmins = true;
            settings.AccountsFile = Path.Combine(work, "accounts.json");
            settings.GuildsFile = Path.Combine(work, "guilds.json");
            settings.LegacyCharactersFile = Path.Combine(work, "none.json");
            settings.Logging.File = Path.Combine(work, "emulator.log");
            return settings;
        }
        string before;
        int id;
        await using (EmbeddedServer server = await EmbeddedServer.StartAsync(Settings(), default, new EmbeddedServerOptions { ConfigureLogging = false }))
        {
            using Player p = await JoinAsync(server, "bbrestart");
            lock (server.Context.World.Sync)
            {
                Bounty bounty = BountyDirectory.Of(server.Context).Sheets(p.Session, Athens).Single(b => b.Slot == "sea-1");
                bounty.State = Bounty.Taken;
                id = bounty.Id;
                before = JsonSerializer.Serialize(bounty);
                p.Session.Save();
            }
        }
        await using EmbeddedServer second = await EmbeddedServer.StartAsync(Settings(), default, new EmbeddedServerOptions { ConfigureLogging = false });
        using Player again = await JoinAsync(second, "bbrestart");
        lock (second.Context.World.Sync) Assert.Equal(before, JsonSerializer.Serialize(BountyDirectory.Held(again.Session, id)));
    }

    [Client070InstallFact]
    public async Task One_bounty_of_a_kind_at_a_time_and_only_at_the_board()
    {
        using Player p = await JoinAsync("bbonce");
        Bounty bounty = await Take(p, "land-0");
        await ToBoard(p, BountyBoards.Combat, 1026001);
        JsonElement sheet = Sheet(await Open(p, BountyBoards.Combat, 1026001), "land-0");
        Assert.NotEqual("", sheet.GetProperty("Refusal").GetString());
        p.Client.Command($"Bounty accept {BoardId(BountyBoards.Combat, 1026001)} {sheet.GetProperty("Id").GetInt32()}");
        await Until(p, () => p.Heard.Any(l => l.StartsWith("You already hold a bounty")), "no refusal");
        // the other board of the world does not deal with Athens' sheet, nor the right one from afar
        p.Client.Command($"Bounty abandon {BoardId(BountyBoards.Combat, 1026001)} {bounty.Id}");
        await Go(p, Athens, Context.Data.Npcs[BoardId(BountyBoards.Combat)].X + 40, 0, Context.Data.Npcs[BoardId(BountyBoards.Combat)].Z);
        p.Client.Command($"Bounty abandon {BoardId(BountyBoards.Combat)} {bounty.Id}");
        await Until(p, () => p.Heard.Any(l => l.StartsWith("Step up to the board")), "dealt with from afar");
        Assert.Equal(Bounty.Taken, On(() => bounty.State));
    }

    [Client070InstallFact]
    public async Task Weaker_gear_or_a_smaller_ship_brings_no_easier_target()
    {
        using Player p = await JoinAsync("bbgear");
        On(() =>
        {
            InstanceBalanceTests.EquipFighter(p.Session, 0, "SKILL_SWORD", 50);
            Bounties.Measure(p.Session);
            BountyLog log = p.Session.Character.Bounties!;
            (double land, int hull, int cannons) = (log.LandPower, log.SeaHull, log.SeaCannons);
            Assert.InRange(land, 40, 51);
            p.Session.Character.Bags![ViewId.Equipped].Clear();
            p.Session.RefreshStats();
            Bounties.Measure(p.Session);
            Assert.Equal((land, hull, cannons), (log.LandPower, log.SeaHull, log.SeaCannons));
        });
    }

    // ---------------------------------------------------------------- craft orders

    [Client070InstallFact]
    public async Task No_order_exceeds_the_skill_or_asks_for_what_cannot_be_made()
    {
        using Player p = await JoinAsync("bbskill");
        var faults = new List<string>();
        RecipeBook book = RecipeBook.For(Context.Settings);
        On(() =>
        {
            foreach (string craft in BountyDirectory.Crafts)
                foreach (int level in new[] { 0, 1, 3, 5, 10, 20, 30, 45, 60, 80, 100, 120 })
                {
                    Research070Helpers.SetSkill(Context, p.Session, craft, level);
                    var asked = new HashSet<string>();
                    for (int i = 0; i < 12; i++)
                    {
                        p.Session.Character.Bounties = null;
                        Bounty? order = Bounties.Sheets(p.Session, Athens).SingleOrDefault(b => b.Slot == "craft-" + craft);
                        if (level == 0) { if (order != null) faults.Add($"{craft}: an order without the craft"); continue; }
                        if (order == null) { if (level >= 5) faults.Add($"{craft} {level}: no order"); break; }
                        RecipeDefinition recipe = book.ByName[order.Item];
                        asked.Add($"{order.Amount} {Context.Data.NameOf(order.Item)} ({recipe.SkillLevel})");
                        if (recipe.Category != craft || recipe.SkillLevel > level) faults.Add($"{craft} {level}: {order.Item} needs {recipe.Category} {recipe.SkillLevel}");
                        if (!p.Session.KnowsRecipe(recipe) && !MarketPricing.Of(Context).ShopSells(recipe.Drawing)) faults.Add($"{craft} {level}: {order.Item} has no drawing to be had");
                        if (!Bounties.Makeable(recipe)) faults.Add($"{craft} {level}: no materials for {order.Item}");
                        if (order.Amount < 1 || order.Silver < 1 || order.Experience < 1) faults.Add($"{craft} {level}: {order.Amount} x {order.Item} for {order.Silver}, {order.Experience}");
                    }
                    if (level > 0) _output.WriteLine($"{craft} {level}: {string.Join("; ", asked.Take(5))}");
                }
        });
        Assert.True(faults.Count == 0, string.Join("\n", faults.Distinct().Take(40)));
    }

    [Client070InstallFact]
    public async Task An_unlearned_craft_hangs_as_a_locked_sheet()
    {
        using Player p = await JoinAsync("bblock");
        On(() => { foreach (string craft in BountyDirectory.Crafts) Research070Helpers.SetSkill(Context, p.Session, craft, craft == "SKILL_SEWING" ? 5 : 0); });
        await ToBoard(p, BountyBoards.Crafting);
        JsonElement board = await Open(p, BountyBoards.Crafting);
        Assert.Equal("open", Sheet(board, "craft-SKILL_SEWING").GetProperty("State").GetString());
        JsonElement locked = Sheet(board, "craft-SKILL_FOUNDRY");
        Assert.Equal("locked", locked.GetProperty("State").GetString());
        Assert.Contains(locked.GetProperty("SkillName").GetString()!, locked.GetProperty("Refusal").GetString()!);
    }

    [Client070InstallFact]
    public async Task Articles_made_before_or_bought_fill_an_order()
    {
        using Player p = await JoinAsync("bbbought");
        int own = 0;
        On(() =>
        {
            Research070Helpers.SetSkill(Context, p.Session, "SKILL_ALCHEMY", 10);
            p.Session.Character.Bounties = null;
            Bounty offered = Bounties.Sheets(p.Session, Athens).Single(b => b.Slot == "craft-SKILL_ALCHEMY");
            own = p.Session.Owned(offered.Item);
            Assert.True(p.Session.GiveItem(offered.Item, offered.Amount + 1)); // in the bag before the order is even taken
        });
        Bounty order = await Take(p, "craft-SKILL_ALCHEMY");
        int silver = On(() => p.Session.Money);
        p.Client.Command($"Bounty handin {BoardId(BountyBoards.Crafting)} {order.Id}");
        await Until(p, () => On(() => p.Session.Money) > silver, "the order was not paid");
        Assert.Equal(own + 1, On(() => p.Session.Owned(order.Item))); // consumed, the spare one left
        await Until(p, () => Sheet(p.Boards[^1], "craft-SKILL_ALCHEMY").GetProperty("Id").GetInt32() != order.Id, "no new order");
        // too few: nothing is taken
        order = await Take(p, "craft-SKILL_ALCHEMY");
        int had = On(() => p.Session.OwnedAnywhereOf(order.Item));
        if (had >= order.Amount) return;
        p.Client.Command($"Bounty handin {BoardId(BountyBoards.Crafting)} {order.Id}");
        await Until(p, () => p.Heard.Any(l => l.StartsWith("The order asks for")), "no word of the missing ones");
        Assert.Equal((had, Bounty.Taken), On(() => (p.Session.OwnedAnywhereOf(order.Item), order.State)));
    }

    /// <summary>A buyer who does nothing but hand in: the market made as cheap as it may be, one order after the other for six hours.</summary>
    [Client070InstallFact]
    public async Task Buying_for_orders_earns_no_silver_and_every_order_teaches_in_full()
    {
        using Player p = await JoinAsync("bbbuyer");
        await ToBoard(p, BountyBoards.Crafting);
        NpcDefinition board = Context.Data.Npcs[BoardId(BountyBoards.Crafting)];
        MarketPricing pricing = MarketPricing.Of(Context);
        MarketLedger ledger = MarketLedger.Of(Context);
        var lines = new List<string>();
        On(() =>
        {
            foreach (int level in new[] { 5, 20, 45, 80, 110 })
            {
                foreach (string craft in BountyDirectory.Crafts) Research070Helpers.SetSkill(Context, p.Session, craft, level);
                p.Session.Character.Bounties = null;
                Bounties.Sheets(p.Session, Athens);
                BountyLog log = p.Session.Character.Bounties!;
                double hours = 0, profit = 0, taught = 0;
                var pay = new Dictionary<string, double>();
                int orders = 0;
                while (hours < 6)
                {
                    foreach (string craft in BountyDirectory.Crafts)
                    {
                        Bounty? order = log.Boards[Athens / 1000].Sheets.SingleOrDefault(b => b.Slot == "craft-" + craft);
                        if (order == null) continue;
                        // what he pays: the cheapest there is
                        double price = Math.Min(pricing.NpcSell(order.Item) is > 0 and long shop ? shop : double.MaxValue, ledger.PriceOf(order.Item));
                        foreach (MarketOffer offer in ledger.Offers(order.Item).Where(o => !o.Buying)) price = Math.Min(price, offer.Unit);
                        foreach (var bag in p.Session.Character.Bags?.Values.ToList() ?? []) bag.Clear();
                        Assert.True(p.Session.GiveItem(order.Item, order.Amount), $"no room for {order.Amount} {order.Item}");
                        p.Session.BountyCommand(["Bounty", "accept", board.Id.ToString(), order.Id.ToString()]);
                        int money = p.Session.Money;
                        long experience = order.Experience;
                        p.Session.BountyCommand(["Bounty", "handin", board.Id.ToString(), order.Id.ToString()]);
                        int paid = p.Session.Money - money;
                        Assert.True(paid > 0, $"{order.Amount} {order.Item} not taken");
                        Assert.True(paid <= price * order.Amount, $"{order.Item}: {paid} for {order.Amount} bought at {price}");
                        profit += paid - price * order.Amount;
                        // the hundredth order of the day pays by the same rule as the first
                        double each = experience / (double)order.Amount;
                        if (pay.TryGetValue(order.Item, out double first)) Assert.InRange(each, first * 0.9, first * 1.1);
                        else pay[order.Item] = each;
                        taught += experience;
                        orders++;
                        foreach (string other in BountyDirectory.Crafts) Research070Helpers.SetSkill(Context, p.Session, other, level);
                    }
                    // ten minutes a round, shorter than any round of shopping for six crafts
                    hours += 1 / 6.0;
                }
                lines.Add($"level {level}: {orders} orders in {hours:0.#} h, {profit:0} silver, {taught / orders:0} experience an order");
                Assert.True(profit <= 0);
            }
        });
        _output.WriteLine(string.Join("\n", lines));
    }

    [Fact]
    public void A_save_with_the_old_experience_pool_still_loads()
    {
        var log = JsonSerializer.Deserialize<BountyLog>("""{"Serial":7,"PoolHours":0.25,"PoolAt":1766300000,"Boards":{"1024":{"Day":"2026-12-22","Sheets":[{"Id":3,"Kind":"craft","State":"taken","Experience":900,"PoolHours":0.1}]}}}""")!;
        Assert.Equal((7, 900L, Bounty.Taken), (log.Serial, log.Boards[1024].Sheets[0].Experience, log.Boards[1024].Sheets[0].State));
        Assert.DoesNotContain("Pool", JsonSerializer.Serialize(log));
    }

    // ---------------------------------------------------------------- quest log and the way there

    [Client070InstallFact]
    public async Task The_quest_log_lists_bounties_in_their_own_group_with_the_place()
    {
        using Player p = await JoinAsync("bblog");
        Bounty bounty = await Take(p, "land-0");
        p.Client.Command("VoyageLog refresh");
        JsonElement Row() => p.Logs.Where(l => l.TryGetProperty("Tasks", out _)).SelectMany(l => l.GetProperty("Tasks").EnumerateArray()).LastOrDefault(t => t.GetProperty("Id").GetInt32() == ClientSession.BountyLogId + bounty.Id);
        await Until(p, () => Row().ValueKind == JsonValueKind.Object, "not in the log");
        JsonElement row = Row();
        Assert.Equal((bounty.Name, "Bounties", true), (row.GetProperty("Title").GetString(), row.GetProperty("Category").GetString(), row.GetProperty("Abandon").GetBoolean()));
        JsonElement spot = Assert.Single(Assert.Single(row.GetProperty("Hunts").EnumerateArray()).GetProperty("Spots").EnumerateArray());
        Assert.Equal((bounty.Scene, bounty.X), (spot.GetProperty("Scene").GetInt32(), spot.GetProperty("X").GetSingle()));
        Assert.Equal(BoardId(BountyBoards.Combat), Assert.Single(row.GetProperty("Contacts").EnumerateArray()).GetProperty("Id").GetInt32());
    }

    private static readonly Lazy<WorldAtlas> Atlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"), Path.GetFileName(TestEnvironment.GeneratedFolder)));

    /// <summary>The Go there button: the client's own navigation (OpenVCO.Bots Navigator) from the board to the target, on foot into
    /// another scene, into an instance, and over the world map.</summary>
    [ClientInstallTheory]
    [InlineData("suburb")]
    [InlineData("instance")]
    [InlineData("sea")]
    public async Task Auto_navigation_leads_from_the_board_to_the_target(string to)
    {
        using Player p = await JoinAsync("bbnav" + to);
        Bounty bounty = await Take(p, to == "sea" ? "sea-0" : "land-0");
        if (to == "instance")
            On(() =>
            {
                // a floor a lone captain walks into (Mallorca Caves); the rest of the way is the same as anywhere
                BountyDirectory.Ground cave = Bounties.Grounds.Single(g => g.Scene == 1508018);
                InstanceBalanceTests.EquipFighter(p.Session, 0, "SKILL_SWORD", 60);
                MonsterDefinition kin = cave.Spawns[cave.Spawns.Count / 2];
                (bounty.Scene, bounty.X, bounty.Y, bounty.Z) = (cave.Scene, kin.X, kin.Y, kin.Z);
            });
        if (to == "instance")
        {
            List<RouteStep> way = Atlas.Value.Route(Athens, bounty.Scene)!;
            RouteStep door = way[^2];
            await Go(p, door.Scene, door.Link!.X + 8, 0, door.Link.Z);
        }
        var see = new BotPerception(p.Client, Atlas.Value, () => GameClient.Now);
        var nav = new Navigator(p.Client, see, TestEnvironment.ClientPath, line => _output.WriteLine("nav: " + line));
        nav.TravelTo(bounty.Scene, bounty.X, bounty.Z);
        using ClockGear gear = ClockGear.WhileMoving(p.Client, 12);
        long deadline = GameClock.TickCount64 + 1_200_000;
        bool met = false;
        while (GameClock.TickCount64 < deadline && !met)
        {
            p.Client.Pump();
            nav.Update();
            gear.Shift();
            met = On(() => Bounties.Targets.Any(t => t.Target.Holder == p.Session && t.Target.BountyId == bounty.Id)
                && p.Session.Mover is { } mover && mover.Now() is var at && Math.Abs(at.X - bounty.X) + Math.Abs(at.Z - bounty.Z) < 45) || On(() => SeaWorld.Of(Context).EncounterShipsOf(p.Session).Any(s => s.Definition.Bounty?.BountyId == bounty.Id));
            await GameClock.Delay(100);
        }
        Assert.True(met, $"did not get there: scene {p.Client.World.SceneId}, {nav.LastFailure}, wanted {bounty.Scene} {bounty.X:0},{bounty.Z:0}");
    }

    /// <summary>Real fights on the running server (OPENVCO_SEA_FIGHTS=n): n new captains in the starter ship take an easy sea bounty and
    /// fight her with the client's sea auto battle, to the end. What docs/design/bounty-boards.md reports; SeaBattleSim is measured against it.</summary>
    [ClientInstallTheory]
    [InlineData(1, 0)]
    [InlineData(1, 30)]
    [InlineData(8, 30)]
    [InlineData(16, 30)]
    public async Task Real_fights_against_easy_pirates(int level, int crew)
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("OPENVCO_SEA_FIGHTS"), out int fights)) return;
        var captains = new List<(Player P, Bounty B, PlayerAutopilot Pilot, SeaNpcState Foe, string Start)>();
        var ready = new List<(Player P, Bounty B, PlayerAutopilot Pilot, int Ship)>();
        for (int i = 0; i < fights; i++)
        {
            Player p = await JoinAsync($"bbf{level}x{crew}n{i}");
            On(() =>
            {
                for (int guard = 0; guard < 400 && p.Session.SkillLevel("SKILL_SEABATTLE") < level; guard++) p.Session.GainSkillExperience("SKILL_SEABATTLE", 5000);
                p.Session.SetMoney(100_000);
                if (crew > 0) p.Session.HireShipSailors(crew);
            });
            Bounty b = await Take(p, "sea-0");
            NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, b.Scene, atSea: true);
            (float dx, float dz) = new[] { 70f, 60f, 50f }.SelectMany(r => new[] { (r, 0f), (-r, 0f), (0f, r), (0f, -r), (r * 0.7f, r * 0.7f), (-r * 0.7f, -r * 0.7f), (r * 0.7f, -r * 0.7f), (-r * 0.7f, r * 0.7f) })
                .First(o => grid == null || grid.IsWalkable(b.X + o.Item1, b.Z + o.Item2));
            await Go(p, b.Scene, b.X + dx, 0, b.Z + dz, ship: true);
            SeaWorld sea = SeaWorld.Of(Context);
            int ship = 0;
            await Until(p, () => (ship = On(() => Bounties.Targets.FirstOrDefault(t => t.Target.BountyId == b.Id && t.Target.Holder == p.Session).ShipId)) != 0, "no ship");
            var pilot = new PlayerAutopilot(p.Client, Atlas.Value, TestEnvironment.ClientPath, _ => { }, seed: i);
            pilot.Profile.Sea.RetreatHull = pilot.Profile.Sea.RetreatSailors = 0;
            ready.Add((p, b, pilot, ship));
        }
        On(() =>
        {
            SeaWorld sea = SeaWorld.Of(Context);
            foreach (var r in ready) if (sea.Find(r.Ship, r.B.Scene) is { } state) sea.Engage(state, r.P.Session);
        });
        foreach ((Player p, Bounty b, PlayerAutopilot pilot, _) in ready)
        {
            SeaWorld sea = SeaWorld.Of(Context);
            await Until(p, () => p.Client.World.SceneId == sea.OpenSeaHost, "no battle");
            SeaNpcState foe = On(() => sea.EncounterShipsOf(p.Session).Single());
            string start = On(() => $"{b.Species} {b.Trait}; hull {foe.Hull} guns {foe.Definition.Cannons} hit {foe.Definition.HitPercent} crew {foe.Sailors}; own hull {p.Session.ShipHull} crew {p.Session.Character.Sailors} guns {p.Session.FleetCannonsPerSide}");
            pilot.StartSeaBattle();
            captains.Add((p, b, pilot, foe, start));
        }
        int[] result = new int[fights];
        double[] seconds = new double[fights];
        long begin = GameClock.TickCount64;
        while (result.Contains(0) && GameClock.TickCount64 - begin < 400_000)
        {
            for (int i = 0; i < fights; i++)
            {
                if (result[i] != 0) continue;
                (Player p, Bounty b, PlayerAutopilot pilot, SeaNpcState foe, _) = captains[i];
                p.Client.Pump();
                pilot.Tick();
                result[i] = On(() => b.State == Bounty.Ready ? 1 : p.Session.ShipHull <= 1 || foe.Gone || p.Session.Scene != SeaWorld.Of(Context).OpenSeaHost ? 2 : 0);
                if (result[i] == 0) continue;
                seconds[i] = (GameClock.TickCount64 - begin) / 1000.0;
                _output.WriteLine($"FIGHT {(result[i] == 1 ? "won" : "LOST")} {seconds[i]:0} s, {pilot.SeaBattle.Broadsides} broadsides; {On(() => $"own hull {p.Session.ShipHull}, crew {p.Session.Character.Sailors}, foe hull {foe.Hull}")}; {captains[i].Start}");
            }
            await GameClock.Delay(50);
        }
        for (int i = 0; i < fights; i++)
            if (result[i] == 0)
                _output.WriteLine("FIGHT open: " + On(() => $"{captains[i].Pilot.SeaBattle.Broadsides} broadsides; at {captains[i].P.Client.World.Self.X:0},{captains[i].P.Client.World.Self.Z:0} hull {captains[i].P.Session.ShipHull}; foe at {captains[i].Foe.X:0},{captains[i].Foe.Z:0} hull {captains[i].Foe.Hull} dead {captains[i].Foe.Dead} gone {captains[i].Foe.Gone}; {captains[i].Start}"));
        foreach (var c in captains) c.P.Dispose();
        _output.WriteLine($"FIGHTS level {level}, hired {crew}: {result.Count(r => r == 1)} won, {result.Count(r => r == 2)} lost, {result.Count(r => r == 0)} open of {fights}; mean {seconds.Where(s => s > 0).DefaultIfEmpty().Average():0} s");
    }
}
