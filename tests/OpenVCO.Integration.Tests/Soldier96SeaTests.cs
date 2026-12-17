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
        (int ticks, int day) = OnServer(_ => (SeaWorld.Of(_).Data.Rules.SupplyTicksPerDay, SeaWorld.Of(_).Data.Rules.SupplyDaySeconds));
        Assert.True(ticks > 1, "provisions are still eaten once a game day");
        MethodInfo consume = typeof(ClientSession).GetMethod("ConsumeSupplies", Hidden)!;
        int before = OnServer(_ => Owned(Session("S96supply"), ClientSession.ProvisionItem));
        int cost = OnServer(_ => Session("S96supply").SupplyCost);
        Assert.True(before > cost, "the captain sails without provisions");
        OnServer(_ =>
        {
            ClientSession s = Session("S96supply");
            s.Character.SupplyClock = 0;
            typeof(ClientSession).GetField("_supplyClock", Hidden)!.SetValue(s, 0);
            for (int i = 0; i < day / ticks; i++) consume.Invoke(s, null);
            return 0;
        });
        int after = OnServer(_ => Owned(Session("S96supply"), ClientSession.ProvisionItem));
        _output.WriteLine($"meal every {day / ticks} s: {before} -> {after} (cost {cost})");
        Assert.Equal(before - cost, after);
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
            attacked.SetValue(s, Environment.TickCount64);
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
    public void WORLD01_the_world_map_has_no_passages_to_the_newbie_birthplace_or_practice_seas()
    {
        List<SceneLink> wrong = SceneLinks.Load(_fixture.Server!.Settings).Links
            .Where(l => (l.Scene == 1000001 || l.Scene == 1000003) && (l.TargetScene == 1000002 || l.TargetScene == 1000004)).ToList();
        Assert.True(wrong.Count == 0, string.Join("; ", wrong.Select(l => $"{l.Id} {l.Scene}->{l.TargetScene} '{l.Name}'")));
    }
}
