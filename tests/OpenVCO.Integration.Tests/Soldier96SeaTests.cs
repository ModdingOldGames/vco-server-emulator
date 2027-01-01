using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Soldier96 bug package rc8 (sea and ships): SHIP-06 fishing net fitted to the ship, SEA-03 open-sea battle copies on the
/// High Seas, SHIP-08 provisions eaten at sea, AUDIO-02 battle music on/off, WRECK-01 salvage crates, WORLD-01 no Birthplace
/// sea passages on the world map.
/// </summary>
[Collection("server")]
public sealed class Soldier96SeaTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Net = "IDName00003395";
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();
    private readonly Dictionary<GameClient, List<string>> _scripts = new();

    public Soldier96SeaTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var messages = new List<string>();
        var scripts = new List<string>();
        client.SystemMessageReceived += message => { lock (messages) messages.Add(message.Text); };
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message.Text); };
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        _messages[client] = messages;
        _scripts[client] = scripts;
        return client;
    }

    private bool Heard(GameClient client, string fragment)
    {
        List<string> list = _messages[client];
        lock (list) return list.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> HearAsync(GameClient client, string fragment) => await client.PumpUntilAsync(() => Heard(client, fragment), Wait);

    private async Task<bool> ScriptAsync(GameClient client, string text)
        => await client.PumpUntilAsync(() => { List<string> l = _scripts[client]; lock (l) return l.Contains(text); }, Wait);

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    private SeaWorld Sea => OnServer(SeaWorld.Of);

    private static (int View, int Index)? Find(ClientSession session, string item)
    {
        foreach ((int view, Dictionary<int, ItemStack> bag) in session.Bags)
            foreach ((int index, ItemStack stack) in bag)
                if (stack.Name == item) return (view, index);
        foreach ((int index, ItemStack stack) in session.Items)
            if (stack.Name == item) return (ViewId.BagItems, index);
        return null;
    }

    private static int Owned(ClientSession session, string item)
        => session.Items.Values.Concat(session.Bags.Values.SelectMany(bag => bag.Values)).Where(i => i.Name == item).Sum(i => i.Amount);

    [ClientInstallFact]
    public async Task SHIP06_a_fishing_net_fits_into_the_ship_row_in_port_never_the_paperdoll_and_fishes_from_there()
    {
        using GameClient captain = await JoinAsync("s96netfit");
        await GoAsync(captain, 1024001);
        OnServer(_ => Session("S96netfit").GiveItem(Net, 1));
        Assert.True(OnServer(_ => ClientSession.IsShipEquipment(Net)), "the net is not ship equipment");
        Assert.False(OnServer(_ => Session("S96netfit").MayWear(Net)), "the net may be worn on the paperdoll");
        Assert.True(await HearAsync(captain, "This is ship equipment"), "no hint where the net goes");

        // in port: fits into the ship row (view 10 slot 8), not the Equipped view
        (int view, int index) = OnServer(_ => Find(Session("S96netfit"), Net))!.Value;
        Assert.True(OnServer(_ => Session("S96netfit").FitShipArm(view, index)), "the net did not fit");
        Assert.Equal(Net, OnServer(_ => Session("S96netfit").Character.ShipNet?.Name));
        Assert.Equal(0, OnServer(_ => Owned(Session("S96netfit"), Net)));
        Assert.True(await HearAsync(captain, "is fitted to your ship"), "no fitted message");
        Assert.True(await captain.PumpUntilAsync(() => captain.World.Views.TryGetValue(SeaPackets.ShipEquipmentView, out var v) && v.Items.ContainsKey(ClientSession.NetSlot), Wait),
            "the net is not shown in the ship equipment row");

        // at sea: the fitted net fishes, wears, and cannot be taken off
        await GoAsync(captain, 1024003, ship: true);
        ResourceNode node = GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Scene == 1024003 && n.Skill == "SKILL_HALIEUTICS");
        Assert.Equal(Net, OnServer(_ => Session("S96netfit").WornTool(node)?.Name));
        Assert.True(OnServer(_ => Session("S96netfit").UnfitShipArm(ClientSession.NetSlot)));
        Assert.True(await HearAsync(captain, "only be taken off in port"), "the net came off at sea");
        Assert.Equal(Net, OnServer(_ => Session("S96netfit").Character.ShipNet?.Name));

        // back in port it comes off into the bag
        await GoAsync(captain, 1024001);
        Assert.True(OnServer(_ => Session("S96netfit").UnfitShipArm(ClientSession.NetSlot)));
        Assert.Null(OnServer(_ => Session("S96netfit").Character.ShipNet));
        Assert.Equal(1, OnServer(_ => Owned(Session("S96netfit"), Net)));
    }

    [ClientInstallFact]
    public async Task SEA03_a_battle_on_the_high_seas_gets_its_own_open_sea_copy_and_returns_to_the_same_spot()
    {
        using GameClient a = await JoinAsync("s96opensea");
        using GameClient b = await JoinAsync("s96opensea2");
        await GoAsync(a, 1000001, ship: true);
        await GoAsync(b, 1000001, ship: true);
        (float x, float z) = OnServer(_ => Session("S96opensea").Mover!.Now());

        Assert.Equal(ClientSession.OpenSeaPlace, OnServer(_ => Session("S96opensea").EnterSeaBattle()));
        Assert.Equal(ClientSession.OpenSeaPlace, OnServer(_ => Session("S96opensea2").EnterSeaBattle()));
        int host = OnServer(_ => SeaWorld.Of(_).OpenSeaHost);
        Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == host, Wait), "not in the open-sea scene");
        (int copyA, int copyB) = OnServer(_ => (Session("S96opensea").Copy, Session("S96opensea2").Copy));
        Assert.NotEqual(0, copyA);
        Assert.NotEqual(copyA, copyB);
        Assert.True(OnServer(_ => SeaWorld.Of(_).InOpenSeaBattle(Session("S96opensea"))));
        Assert.Equal(new[] { 1000001f, x, z }, OnServer(_ => Session("S96opensea").Character.SeaBattleReturn));
        // nothing of another copy (the other captain's battle) is seen
        int otherShip = OnServer(_ => Session("S96opensea2").ObjectId);
        await Pump(a, 600);
        Assert.Null(a.World.Find(otherShip));

        // no enemy: the waters are clear and the ship sails on from where the battle began
        Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == 1000001, TimeSpan.FromSeconds(SeaWorld.ClearSeconds + 10)), "not back on the High Seas");
        Assert.True(await HearAsync(a, "The waters are clear"), "no clear message");
        (float bx, float bz) = OnServer(_ => Session("S96opensea").Mover!.Now());
        Assert.InRange(MathF.Abs(bx - x) + MathF.Abs(bz - z), 0f, 3f);
        Assert.Null(OnServer(_ => Session("S96opensea").Character.SeaBattleReturn));
    }

    [ClientInstallFact]
    public async Task SHIP08_the_crew_eats_provisions_several_times_a_game_day_at_sea()
    {
        using GameClient captain = await JoinAsync("s96supply");
        await GoAsync(captain, 1024003, ship: true);
        (int meal, int day) = OnServer(_ => (SeaWorld.Of(_).Data.Rules.SupplyMealSeconds, SeaWorld.Of(_).Data.Rules.SupplyDaySeconds));
        // rc10: a meal every 30 s (17173 2007), not 6 a game day
        Assert.True(day / meal >= 24, $"only {day / meal} meals a game day");
        MethodInfo consume = typeof(ClientSession).GetMethod("ConsumeSupplies", Hidden)!;
        int before = OnServer(_ => Owned(Session("S96supply"), ClientSession.ProvisionItem));
        Assert.True(before > 0, "the captain sails without provisions");
        // at anchor: the sails are down, the crew eats LowSailSupplyPercent of a full-sail meal, the rest carried over
        (int eaten, double share) = OnServer(_ =>
        {
            ClientSession s = Session("S96supply");
            s.Character.SupplyClock = 0;
            typeof(ClientSession).GetField("_supplyClock", Hidden)!.SetValue(s, 0);
            typeof(ClientSession).GetField("_supplyOwed", Hidden)!.SetValue(s, 0.0);
            double m = s.MealProvisions;
            const int meals = 24;
            for (int i = 0; i < meal * meals; i++) consume.Invoke(s, null);
            return ((int)Math.Floor(meals * m + 1e-9), m / s.SupplyCost);
        });
        int after = OnServer(_ => Owned(Session("S96supply"), ClientSession.ProvisionItem));
        _output.WriteLine($"meal every {meal} s at anchor ({share:P0} of a full-sail meal): {before} -> {after}");
        Assert.InRange(share, 0.05, 0.2);
        Assert.Equal(before - eaten, after);
    }

    /// <summary>
    /// Soldier96 rc10 "provisions still dont consume when u sail in highseas", played as a player does: put to sea from the
    /// Athens Docker onto the High Seas, sail for a few game minutes and watch the ship's Article page; then run out and see
    /// the 0.70 consequences. A meal used to come every 4 real minutes (one provision for a 10-man crew), so a crossing ate
    /// nothing visible.
    /// </summary>
    [ClientInstallFact]
    public async Task SEA_rc10_a_voyage_on_the_high_seas_eats_the_provisions_aboard()
    {
        using GameClient captain = await JoinAsync("s96voyage");
        NpcDefinition docker = OnServer(c => c.Data.Npcs.Values.First(n => n.Scene == 1024002 && n.Name == "Docker"));
        await GoAsync(captain, 1024002);
        Assert.True(await captain.PumpUntilAsync(() => captain.World.Entities.ContainsKey(docker.Id), Wait), "no Docker in Athens Port");
        captain.Interact(docker.Id);
        Assert.True(await captain.PumpUntilAsync(() => captain.World.Dialogue?.Entries.Any(line => line.Number == (int)DialogueAction.Sail) == true, Wait), "the Docker offers no Sail");
        captain.ChooseOption(docker.Id, (int)DialogueAction.Sail);
        Assert.True(await captain.PumpUntilAsync(() => captain.World.Dialogue?.Entries.Any(line => line.Number == (int)DialogueAction.SailHighSea) == true, Wait), "no High Sea departure");
        captain.ChooseOption(docker.Id, (int)DialogueAction.SailHighSea);
        Assert.True(await captain.PumpUntilAsync(() => captain.World.SceneId == 1000001 && captain.World.Self.MoveCount > 0, Wait), "not on the High Seas");
        await Pump(captain, 500);

        int Aboard() => captain.World.View(ViewId.ShipArticle)?.Items.Values
            .Where(item => item["Name"].ToString() == ClientSession.ProvisionItem).Sum(item => Convert.ToInt32(item["Amount"])) ?? 0;
        int before = Aboard();
        (int meal, int cost) = OnServer(c => (SeaWorld.Of(c).Data.Rules.SupplyMealSeconds, Session("S96voyage").SupplyCost));
        Assert.True(before > 10, $"only {before} provisions aboard");
        (float x0, float z0) = (captain.World.Self.X, captain.World.Self.Z);
        int underWay = 0;
        // eight game minutes of sailing back and forth off Athens, the game clock twelve times faster
        using (GameClock.Faster(12))
        {
            for (int leg = 0; leg < 8; leg++)
            {
                captain.MoveTo(x0 + (leg % 2 == 0 ? 60f : -60f), z0 - 40f);
                for (int i = 0; i < 10; i++)
                {
                    await Pump(captain, 500);
                    if (OnServer(_ => Session("S96voyage").Mover!.SpeedNow) > 0f) underWay++;
                }
            }
        }
        await Pump(captain, 500);
        int after = Aboard();
        int server = OnServer(_ => Owned(Session("S96voyage"), ClientSession.ProvisionItem));
        _output.WriteLine($"{before} -> {after} provisions in 8 game minutes ({480 / meal} meals of {cost} at full sail, under way {underWay}/80 samples)");
        Assert.True(underWay > 40, $"the ship hardly sailed ({underWay}/80)");
        // at least half the meals were at full sail: the old meal every 4 minutes would have eaten 2 at most
        Assert.True(before - after >= 480 / meal * cost / 2, $"only {before - after} provisions eaten");
        // live: the ship window's Article page and the ship sheet follow every meal
        Assert.Equal(server, after);
        Assert.Equal(after, captain.World.Self.Int("SupplySum"));
        // BBO's ship sheet: a "day" is two meals (ceil(provisions / (2 x SupplyCost))); the "less than two days" warning comes
        // with fewer than four meals left, so 140 provisions for 10 sailors do not warn yet
        Assert.Equal((int)Math.Ceiling(after / (2.0 * cost)), captain.World.Self.Int("SupplyDay"));

        // ten minutes ahead at full sail (ours): five minutes of food bring the property for the icon and one line in the chat
        OnServer(_ =>
        {
            ClientSession s = Session("S96voyage");
            int keep = 10 * s.SupplyCost, owned = Owned(s, ClientSession.ProvisionItem);
            if (owned > keep) s.TakeOwned(ClientSession.ProvisionItem, owned - keep, "(test)");
            else s.GiveItem(ClientSession.ProvisionItem, keep - owned);
            return 0;
        });
        captain.MoveTo(x0 + 60f, z0 - 40f);
        Assert.True(await captain.PumpUntilAsync(() => captain.World.Self.Int("SupplyMinutes") is > 0 and <= 10, Wait), "no early warning for the icon");
        Assert.True(await captain.PumpUntilAsync(() => Heard(captain, "min at this speed"), Wait), "the chat does not tell it");

        // running out: the 0.70 consequences (hungry crew, slowest speed, no Voyage EXP, scurvy)
        OnServer(_ =>
        {
            ClientSession s = Session("S96voyage");
            s.TakeOwned(ClientSession.ProvisionItem, Owned(s, ClientSession.ProvisionItem), "(test)");
            return 0;
        });
        using (GameClock.Faster(6))
        {
            captain.MoveTo(x0, z0);
            Assert.True(await captain.PumpUntilAsync(() => Heard(captain, "no provisions left"), TimeSpan.FromSeconds(3 * meal / 6 + 5)), "no hungry-crew message");
        }
        Assert.True(OnServer(_ => Session("S96voyage").Starving), "the crew is not starving");
        Assert.True(OnServer(_ => Session("S96voyage").HasBuff("BaiXieZheng1")), "no scurvy");
        Assert.True(await captain.PumpUntilAsync(() => captain.World.Self.Int("SupplyDay", -1) == 0 && captain.World.Self.Int("SupplySum", -1) == 0, Wait), "the ship sheet still shows provisions");
        Assert.Equal(0, Aboard());
    }

    /// <summary>Server bots set sail with two game days of rations, so their routes do not starve at the new pace.</summary>
    [ClientInstallFact]
    public async Task SEA_rc10_server_bots_set_sail_with_two_days_of_rations()
    {
        using GameClient captain = await JoinAsync("s96botfood");
        await GoAsync(captain, 1024002);
        (bool ready, int aboard, int day) = OnServer(c =>
        {
            ClientSession s = Session("S96botfood");
            s.TakeOwned(ClientSession.ProvisionItem, Owned(s, ClientSession.ProvisionItem), "(test)");
            s.IsBot = true;
            try
            {
                bool ok = s.ReadyToSail();
                return (ok, Owned(s, ClientSession.ProvisionItem), SeaWorld.Of(c).Data.Rules.BotProvisionDays * s.SupplyCost * s.MealsPerDay);
            }
            finally { s.IsBot = false; }
        });
        Assert.True(ready, "a bot without provisions was kept in port");
        Assert.Equal(day, aboard);
        // a player is told, as before
        Assert.False(OnServer(_ =>
        {
            ClientSession s = Session("S96botfood");
            s.TakeOwned(ClientSession.ProvisionItem, Owned(s, ClientSession.ProvisionItem), "(test)");
            return s.ReadyToSail();
        }));
        Assert.True(await HearAsync(captain, "Not enough provisions to set sail"), "no message");
    }

    [ClientInstallFact]
    public async Task AUDIO02_battle_music_starts_when_attacked_at_sea_and_stops_when_the_fight_is_over()
    {
        using GameClient captain = await JoinAsync("s96music");
        await GoAsync(captain, 1024003, ship: true);
        FieldInfo attacked = typeof(ClientSession).GetField("_attackedAt", Hidden)!;
        OnServer(_ =>
        {
            ClientSession s = Session("S96music");
            attacked.SetValue(s, GameClock.TickCount64);
            s.TickBattleMusic();
            return 0;
        });
        Assert.True(await ScriptAsync(captain, "BattleMusic 1"), "no battle music when attacked");
        OnServer(_ =>
        {
            ClientSession s = Session("S96music");
            attacked.SetValue(s, 0L);
            s.TickBattleMusic();
            return 0;
        });
        Assert.True(await ScriptAsync(captain, "BattleMusic 0"), "the battle music did not stop");
    }

    [ClientInstallFact]
    public async Task WRECK01_wreckage_is_salvaged_crate_by_crate_in_its_own_scene()
    {
        using GameClient captain = await JoinAsync("s96salvage");
        await GoAsync(captain, 1000001, ship: true);
        (float x, float z) = OnServer(_ => Session("S96salvage").Mover!.Now());
        const string piece = "IDName00004590"; // any stackable article will do: provisions
        List<int> crates = OnServer(_ =>
        {
            ClientSession s = Session("S96salvage");
            SeaWorld sea = SeaWorld.Of(_);
            OpenSeaBattle salvage = sea.OpenSeaBattleFor(s, salvage: true);
            Assert.True(sea.EnterOpenSeaBattle(s, salvage));
            return Enumerable.Range(0, 2).Select(i => sea.SpawnSalvageCrate(salvage, piece, i, 2).Definition.Id).ToList();
        });
        int host = OnServer(_ => SeaWorld.Of(_).OpenSeaHost);
        Assert.True(await captain.PumpUntilAsync(() => captain.World.SceneId == host && crates.All(id => captain.World.Find(id) != null), Wait), "no crates in the salvage scene");
        int before = OnServer(_ => Owned(Session("S96salvage"), piece));

        foreach (int crate in crates)
        {
            (float cx, float cz) = OnServer(_ =>
            {
                ClientSession s = Session("S96salvage");
                SeaNpcState c = SeaWorld.Of(_).Find(crate, s.Scene, s.Copy)!;
                Assert.True(SeaWorld.IsSalvageCrate(c.Definition));
                return (c.X, c.Z);
            });
            captain.Say(FormattableString.Invariant($"/tp {cx} {cz}"));
            await Pump(captain, 500);
            Assert.True(OnServer(_ => Session("S96salvage").OnSeaObjectClicked(crate)));
            Assert.True(await captain.PumpUntilAsync(() => captain.World.Find(crate) == null, Wait), "the crate was not fished out");
        }
        Assert.Equal(before + 2, OnServer(_ => Owned(Session("S96salvage"), piece)));
        Assert.True(await captain.PumpUntilAsync(() => captain.World.SceneId == 1000001, TimeSpan.FromSeconds(SeaWorld.ClearSeconds + 10)), "not back on the High Seas");
        Assert.True(await HearAsync(captain, "Nothing more floats here"), "no salvage-done message");
        (float bx, float bz) = OnServer(_ => Session("S96salvage").Mover!.Now());
        Assert.InRange(MathF.Abs(bx - x) + MathF.Abs(bz - z), 0f, 3f);
    }

    [ClientInstallFact]
    public async Task AUTOFIRE_the_toggle_needs_no_selection_and_fires_each_battery_at_an_enemy_in_its_own_arc()
    {
        using GameClient captain = await JoinAsync("s96autofire");
        captain.Say("/exp SKILL_HAND 6000000");
        await Pump(captain, 600);
        await GoAsync(captain, 1024003, ship: true);
        // the sea bar carries Auto fire and Pick Up by default
        Assert.True(OnServer(_ => Session("S96autofire").ShownShortcuts.Values.Any(e => e.Kind == ClientSession.CommandShortcutKind && e.Name == ClientSession.AutoCannonFunction)),
            "Auto fire is not on the sea bar");
        Assert.True(OnServer(_ => Session("S96autofire").ShownShortcuts.Values.Any(e => e.Kind == ClientSession.CommandShortcutKind && e.Name == ClientSession.PickUpFunction)),
            "Pick Up is not on the sea bar");

        captain.Command("AutoCannon 1");
        Assert.True(await ScriptAsync(captain, "SeaToggles 1 0"), "the client does not see the toggle on");
        // no "select an object first": it switches on at once (the "Open automatically fire" prompt goes to the screen centre)
        Assert.True(OnServer(_ => Session("S96autofire").AutoBattery), "the toggle asked for a selection");

        // one enemy on each beam, both hunting the captain: each battery fires at its own ship
        MethodInfo bearing = typeof(ClientSession).GetMethod("RelativeBearing", BindingFlags.NonPublic | BindingFlags.Static)!;
        List<SeaNpcState> enemies = OnServer(context =>
        {
            ClientSession s = Session("S96autofire");
            SeaWorld sea = SeaWorld.Of(context);
            (float x, float z) = s.Mover!.Now();
            int heading = s.Mover.HeadingNow();
            float Best(double want) => Enumerable.Range(0, 360).Select(d => (float)(d * Math.PI / 180))
                .OrderBy(a => Math.Abs((double)bearing.Invoke(null, [heading, MathF.Sin(a), MathF.Cos(a)])! - want)).First();
            var list = new List<SeaNpcState>();
            int id = 991_000;
            foreach (double want in new[] { -900.0, 900.0 })
            {
                float a = Best(want);
                SeaNpcDefinition d = SeaContent.Pirate(sea.Combat, id++, s.Scene, "Test", 1, "Raiding", x + MathF.Sin(a) * 25f, z + MathF.Cos(a) * 25f);
                d.Ai = "";
                d.RespawnSeconds = 0;
                d.Boards = false;
                d.FleePercent = 0;
                SeaNpcState ship = sea.Spawn(d);
                ship.Target = s;
                list.Add(ship);
            }
            return list;
        });
        try
        {
            int[] before = enemies.Select(e => e.Hull).ToArray();
            OnServer(_ => { Session("S96autofire").TickAutoBatteries(); return 0; });
            int[] after = enemies.Select(e => e.Hull).ToArray();
            _output.WriteLine($"hulls {string.Join(",", before)} -> {string.Join(",", after)}");
            long[] ready = OnServer(_ => (long[])typeof(ClientSession).GetField("_seaReadyAt", Hidden)!.GetValue(Session("S96autofire"))!);
            Assert.All(ready, r => Assert.True(r > SeaWorld.Now, "a battery did not fire (no reload started)"));
        }
        finally
        {
            OnServer(context => { foreach (SeaNpcState e in enemies) SeaWorld.Of(context).Despawn(e.Definition.Id); return 0; });
        }

        captain.Command("AutoCannon 0");
        Assert.True(await ScriptAsync(captain, "SeaToggles 0 0"), "the toggle did not switch off");
        Assert.False(OnServer(_ => Session("S96autofire").AutoBattery));
    }

    /// <summary>Spawns a test ship on the captain's port (-90) or starboard (+90) beam, 25 units out, that holds its station
    /// and has not noticed him (no target).</summary>
    private static SeaNpcState SpawnOnBeam(ServerContext context, ClientSession s, double beam, int id, Action<SeaNpcDefinition>? shape = null)
    {
        MethodInfo bearing = typeof(ClientSession).GetMethod("RelativeBearing", BindingFlags.NonPublic | BindingFlags.Static)!;
        SeaWorld sea = SeaWorld.Of(context);
        (float x, float z) = s.Mover!.Now();
        int heading = s.Mover.HeadingNow();
        float a = Enumerable.Range(0, 360).Select(d => (float)(d * Math.PI / 180))
            .OrderBy(r => Math.Abs((double)bearing.Invoke(null, [heading, MathF.Sin(r), MathF.Cos(r)])! - beam * 10)).First();
        SeaNpcDefinition d = SeaContent.Pirate(sea.Combat, id, s.Scene, "Test", 1, "Raiding", x + MathF.Sin(a) * 25f, z + MathF.Cos(a) * 25f);
        d.Copy = s.Copy;
        d.Ai = "";
        d.RespawnSeconds = 0;
        d.Boards = false;
        d.FleePercent = 0;
        shape?.Invoke(d);
        SeaNpcState ship = sea.Spawn(d);
        ship.Target = null;
        return ship;
    }

    private long[] ReloadClock(string name) => OnServer(_ => (long[])typeof(ClientSession).GetField("_seaReadyAt", Hidden)!.GetValue(Session(name))!);

    private void ClearReload(string name) => OnServer(_ =>
    {
        long[] ready = (long[])typeof(ClientSession).GetField("_seaReadyAt", Hidden)!.GetValue(Session(name))!;
        ready[0] = ready[1] = 0;
        return 0;
    });

    /// <summary>Playtest 2026-12-18: with auto fire on, nothing fired in the Crete battlefield until the player targeted a ship
    /// by hand, because only ships already hunting him counted as enemies. Pirates that have not noticed the captain, with no
    /// selection and no target ever made, are fired on by each battery on its own; when the port ship sinks the port battery
    /// takes the next one; a navy ship and a peaceful drifter are left alone.</summary>
    [ClientInstallFact]
    public async Task AUTOFIRE_acquires_unnoticing_enemies_with_no_target_each_battery_on_its_own_and_retargets_after_a_sink()
    {
        const string name = "S96autoacq";
        using GameClient captain = await JoinAsync("s96autoacq");
        captain.Say("/exp SKILL_HAND 6000000");
        await Pump(captain, 600);
        await GoAsync(captain, 1024003, ship: true);
        // stand still: a sailing ship's beams turn away from the test ships
        OnServer(_ => { ClientSession s = Session(name); (float x, float z) = s.Mover!.Now(); s.MoveTo(x, z); return 0; });
        await Pump(captain, 300);

        var spawned = new List<int>();
        try
        {
            // a navy ship on each beam first: a captain who is not wanted leaves the navy alone
            List<SeaNpcState> navy = OnServer<List<SeaNpcState>>(context =>
            [
                SpawnOnBeam(context, Session(name), -90, 992_000, d => d.Navy = true),
                SpawnOnBeam(context, Session(name), 90, 992_001, d => d.Navy = true),
            ]);
            spawned.AddRange(navy.Select(n => n.Definition.Id));
            captain.Command("AutoCannon 1");
            Assert.True(await ScriptAsync(captain, "SeaToggles 1 0"), "the toggle did not switch on");
            ClearReload(name);
            OnServer(_ => { Session(name).TickAutoBatteries(); return 0; });
            Assert.All(ReloadClock(name), r => Assert.Equal(0, r));
            OnServer(context => { foreach (SeaNpcState n in navy) SeaWorld.Of(context).Despawn(n.Definition.Id); return 0; });

            // pirates that hold their station and have not noticed the captain: no selection, no target
            List<SeaNpcState> pirates = OnServer<List<SeaNpcState>>(context =>
            [
                SpawnOnBeam(context, Session(name), -90, 992_010),
                SpawnOnBeam(context, Session(name), 90, 992_011),
            ]);
            spawned.AddRange(pirates.Select(p => p.Definition.Id));
            Assert.Equal(0, OnServer(_ => Session(name).SeaAutoFireTarget));
            Assert.All(pirates, p => Assert.Null(p.Target));
            Assert.True(OnServer(_ => pirates.All(p => Session(name).IsAutoFireEnemy(p))), "an unnoticing pirate is no enemy");
            ClearReload(name);
            OnServer(_ => { Session(name).TickAutoBatteries(); return 0; });
            long[] ready = ReloadClock(name);
            _output.WriteLine($"reload after the first volley {ready[0]} / {ready[1]} (now {SeaWorld.Now})");
            Assert.All(ready, r => Assert.True(r > SeaWorld.Now, "a battery did not fire at the pirate on its beam"));

            // the port pirate sinks: the port battery takes the next enemy on its side by itself
            OnServer(context => { SeaWorld.Of(context).Despawn(pirates[0].Definition.Id); return 0; });
            SeaNpcState next = OnServer(context => SpawnOnBeam(context, Session(name), -90, 992_012));
            spawned.Add(next.Definition.Id);
            ClearReload(name);
            OnServer(_ => { Session(name).TickAutoBatteries(); return 0; });
            ready = ReloadClock(name);
            Assert.True(ready[0] > SeaWorld.Now, "the port battery did not retarget after its ship sank");
            Assert.True(ready[1] > SeaWorld.Now, "the starboard battery stopped firing");
        }
        finally
        {
            OnServer(context => { foreach (int id in spawned) SeaWorld.Of(context).Despawn(id); return 0; });
            captain.Command("AutoCannon 0");
        }
    }

    /// <summary>The toggles' state follows the captain into a new scene (SceneLoaded): the bar icon stays in step with the server.</summary>
    [ClientInstallFact]
    public async Task AUTOFIRE_the_toggle_state_is_sent_again_after_a_scene_change()
    {
        using GameClient captain = await JoinAsync("s96autoarea");
        await GoAsync(captain, 1024003, ship: true);
        captain.Command("AutoCannon 1");
        Assert.True(await ScriptAsync(captain, "SeaToggles 1 0"), "the toggle did not switch on");
        lock (_scripts[captain]) _scripts[captain].Clear();
        await GoAsync(captain, 1000001, ship: true);
        // the test client reports a loaded scene only at login; the Unity client does it after every scene change
        captain.Send(new PacketWriter(ClientMsg.SceneLoaded).ToArray());
        Assert.True(await ScriptAsync(captain, "SeaToggles 1 0"), "the toggle state was not sent again in the new scene");
        Assert.True(OnServer(_ => Session("S96autoarea").AutoBattery), "the toggle went off at sea");
        captain.Command("AutoCannon 0");
    }

    [ClientInstallFact]
    public async Task PICKUP_the_toggle_fishes_out_the_salvage_crates_by_itself()
    {
        using GameClient captain = await JoinAsync("s96autopick");
        await GoAsync(captain, 1000001, ship: true);
        const string piece = "IDName00004590";
        List<int> crates = OnServer(_ =>
        {
            ClientSession s = Session("S96autopick");
            SeaWorld sea = SeaWorld.Of(_);
            OpenSeaBattle salvage = sea.OpenSeaBattleFor(s, salvage: true);
            Assert.True(sea.EnterOpenSeaBattle(s, salvage));
            return Enumerable.Range(0, 3).Select(i => sea.SpawnSalvageCrate(salvage, piece, i, 3).Definition.Id).ToList();
        });
        int host = OnServer(_ => SeaWorld.Of(_).OpenSeaHost);
        Assert.True(await captain.PumpUntilAsync(() => captain.World.SceneId == host, Wait), "not in the salvage scene");
        int before = OnServer(_ => Owned(Session("S96autopick"), piece));
        captain.Command("PickUp");
        Assert.True(await ScriptAsync(captain, "SeaToggles 0 1"), "Pick Up is not a toggle");
        Assert.True(await captain.PumpUntilAsync(() => captain.World.SceneId == 1000001, TimeSpan.FromSeconds(90)), "the crates were not all fished out");
        Assert.Equal(before + 3, OnServer(_ => Owned(Session("S96autopick"), piece)));
    }

    [ClientInstallFact]
    public void WORLD01_the_world_map_has_no_passages_to_the_newbie_birthplace_or_practice_seas()
    {
        List<SceneLink> wrong = SceneLinks.Load(_fixture.Server!.Settings).Links
            .Where(l => (l.Scene == 1000001 || l.Scene == 1000003) && (l.TargetScene == 1000002 || l.TargetScene == 1000004)).ToList();
        Assert.True(wrong.Count == 0, string.Join("; ", wrong.Select(l => $"{l.Id} {l.Scene}->{l.TargetScene} '{l.Name}'")));
    }
}
