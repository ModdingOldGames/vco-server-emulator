using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Round 1229 at sea: Set sail and Cast anchor (SEA-13), the finds of ordinary pirates (DROP-03), the Sea Mermaid
/// (ITEM-13).</summary>
[Collection("server")]
public sealed class SeaTasks1229Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly List<string> _heard = [];

    public SeaTasks1229Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private T OnServer<T>(Func<T> action)
    {
        lock (Context.World.Sync) return action();
    }

    private static float Off(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    private static async Task Pump(GameClient client, int ms) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private bool Heard(string text)
    {
        lock (_heard) return _heard.Any(h => h.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<(GameClient Client, ClientSession Session)> AtSeaAsync(string account)
    {
        string name = account[..1].ToUpperInvariant() + account[1..];
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        client.SystemMessageReceived += message => { lock (_heard) _heard.Add(message.Text); };
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/ship 1024003");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003 && client.World.Self.MoveCount > 0, Wait), "not at sea");
        await Pump(client, 500);
        return (client, OnServer(() => Context.World.FindPlayer(name)!));
    }

    [ClientInstallFact]
    public async Task Set_sail_moves_the_ship_until_the_anchor_is_cast()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("itsetsail");
        using GameClient _ = client;
        // open water ahead: the bow towards the sea, by a short course
        (float x, float z) = OnServer(() => session.Mover!.Now());
        var grid = OnServer(() => session.MovementGrid)!;
        double best = 0;
        float far = 0;
        for (int d = 0; d < 360; d += 10)
        {
            float reach = 0;
            while (reach < 300 && grid.LineOfSight(x, z, x + (float)Math.Sin(d * Math.PI / 180) * (reach + 10), z + (float)Math.Cos(d * Math.PI / 180) * (reach + 10))) reach += 10;
            if (reach > far) (far, best) = (reach, d * Math.PI / 180);
        }
        Assert.True(far >= 60, $"no open water ({far})");
        client.MoveTo(x + (float)Math.Sin(best) * 40, z + (float)Math.Cos(best) * 40);
        await Pump(client, 500);
        client.Command("AutoDrive 1");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("AutoDrive") == 1, Wait), "the property is not set");
        Assert.True(Heard("The sails are set."), "no answer");
        // beyond the end of the clicked course she sails on
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => { (float ax, float az) = session.Mover!.Now(); return Off(ax, az, x, z) > 50f; }), TimeSpan.FromSeconds(45)), "she stopped at the end of the course");
        client.Command("AutoDrive 0");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("AutoDrive") == 0, Wait), "the anchor changed nothing");
        await Pump(client, 6000);
        (float bx, float bz) = OnServer(() => session.Mover!.Now());
        await Pump(client, 1500);
        (float cx, float cz) = OnServer(() => session.Mover!.Now());
        Assert.True(Off(bx, bz, cx, cz) < 0.05f, "she still moves at anchor");
    }

    [ClientInstallFact]
    public async Task The_Sea_Mermaid_goes_up_by_a_click_keeps_storm_and_pirates_away_and_is_not_used_up()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("itmermaid");
        using GameClient _ = client;
        client.Say("/give DJ006717 1");
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.Items.Values.Any(i => i.Name == "DJ006717")), Wait), "no mermaid in the bag: " + string.Join(" | ", _heard));
        Assert.False(OnServer(() => session.MermaidGuards));
        int slot = OnServer(() => session.Items.First(i => i.Value.Name == "DJ006717").Key);
        client.UseItem(ViewId.BagItems, slot);
        Assert.True(await client.PumpUntilAsync(() => Heard("Sea Mermaid is up"), Wait), "a click does nothing");
        Assert.True(OnServer(() => session.MermaidGuards && session.Items.Values.All(i => i.Name != "DJ006717")));
        Assert.False(OnServer(() => SeaWorld.Of(Context).MayAmbush(session)));
        client.UseItem(VoyageCentury.Core.Protocol.Packets.SeaPackets.ShipEquipmentView, OnServer(() => session.CellOf(ClientSession.MermaidSlot)));
        Assert.True(await client.PumpUntilAsync(() => Heard("taken down"), Wait), "she cannot be taken down");
        Assert.True(OnServer(() => !session.MermaidGuards && session.Items.Values.Any(i => i.Name == "DJ006717")));
    }

    [ClientInstallFact]
    public async Task Sunk_pirates_give_shot_and_now_and_then_equipment()
    {
        (GameClient client, ClientSession session) = await AtSeaAsync("itseafinds");
        using GameClient _ = client;
        SeaWorld sea = SeaWorld.Of(Context);
        int shot = OnServer(() =>
        {
            SeaNpcDefinition definition = SeaContent.Pirate(sea.Combat, 958_120, 1024003, "Test", 2, "Armed", 0f, 0f);
            definition.RespawnSeconds = 0;
            definition.Transient = true;
            int before = session.Character.Ammunition!.GetValueOrDefault("IDName00000333");
            SeaNpcState ship = sea.Spawn(definition);
            session.DamageSeaNpc(ship, ship.Hull + 1);
            return session.Character.Ammunition!.GetValueOrDefault("IDName00000333") - before;
        });
        await Pump(client, 500);
        Assert.True(shot is >= 16 and <= 30, $"{shot} shot: " + string.Join(" | ", _heard));
    }

    /// <summary>Raiders, and only they, have provisions for half the crew of their rank; they go into the ship's stores, what does
    /// not fit is said and lost, and the client is told all finds for its small list (script SeaSpoils).</summary>
    [ClientInstallFact]
    public async Task A_sunk_raider_leaves_provisions_and_the_client_is_shown_the_spoils()
    {
        const string food = ClientSession.ProvisionItem;
        (GameClient client, ClientSession session) = await AtSeaAsync("itraiderfood");
        using GameClient _ = client;
        var scripts = new List<string>();
        client.ScriptReceived += m => { if (m.Text.StartsWith("SeaSpoils ", StringComparison.Ordinal)) lock (scripts) scripts.Add(m.Text); };
        SeaWorld sea = SeaWorld.Of(Context);
        int id = 958_130;
        long Sink(string kind, int rank) => OnServer(() =>
        {
            SeaNpcDefinition definition = SeaContent.Pirate(sea.Combat, id++, 1024003, "Test", rank, kind, 0f, 0f);
            definition.RespawnSeconds = 0;
            definition.Transient = true;
            SeaNpcState ship = sea.Spawn(definition);
            session.DamageSeaNpc(ship, ship.Hull + 1);
            return (long)definition.Gold;
        });
        IEnumerable<ItemStack> Stacks() => session.Character.Bags![ViewId.ShipArticle].Values.Where(s => s.Name == food);
        int Food() => OnServer(() => Stacks().Sum(s => s.Amount));
        async Task<string> ShownAsync()
        {
            Assert.True(await client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(s => s.StartsWith("SeaSpoils 1 ", StringComparison.Ordinal)); }, Wait), "the client is told nothing");
            lock (scripts)
            {
                string line = scripts.First(s => s.StartsWith("SeaSpoils 1 ", StringComparison.Ordinal));
                scripts.Clear();
                return line;
            }
        }
        double chance = OnServer(() => sea.Combat.ProvisionPercent);
        Assert.Equal(25, chance);
        Assert.Equal([13, 38, 96], OnServer(() => new[] { 1, 5, 10 }.Select(r => SeaSpoils.ProvisionsOf(sea.Combat, r)!.Min).ToArray()));
        try
        {
            OnServer(() => sea.Combat.ProvisionPercent = 100);
            int before = Food();
            Sink("Armed", 1);
            Assert.DoesNotContain(food, await ShownAsync());
            Assert.Equal(before, Food());

            long silver = Sink("Raiding", 1);
            string line = await ShownAsync();
            _output.WriteLine(line);
            Assert.StartsWith($"SeaSpoils 1 {silver} ", line);
            Assert.Matches($" {food} [0-9]+ 13 0( |$)", line);
            Assert.Matches(" IDName00000333 [0-9]+ [0-9]+ 0( |$)", line);
            Assert.Equal(before + 13, Food());

            // a ship loaded to five provisions below her limit takes five of the thirteen
            OnServer(() =>
            {
                ItemStack stack = Stacks().First();
                while (session.HoldRefusal(food, 6, always: true) == null) stack.Amount++;
                return 0;
            });
            before = Food();
            int room = OnServer(() => Enumerable.Range(0, 7).Last(n => session.HoldRefusal(food, n, always: true) == null));
            Sink("Raiding", 1);
            line = await ShownAsync();
            Assert.Matches($" {food} [0-9]+ {13 - room} 1( |$)", line);
            Assert.Equal(before + room, Food());
            Assert.True(await client.PumpUntilAsync(() => Heard($"stores are full: {13 - room} provisions are lost"), Wait), "the loss is not said");
        }
        finally { OnServer(() => sea.Combat.ProvisionPercent = chance); }
    }

    /// <summary>The market is not flooded: what a shop pays for all the finds of a wreck, on average, stays below six tenths of
    /// the silver the ship carries anyway, and no single kind brings more than a third of it. The provisions of raiders are an
    /// extra the owner approved (2027-01-01): nothing else was cut for them, so with them the limit is 95 of 150 silver. All
    /// values are expected ones (chance times price), nothing is drawn.</summary>
    [Fact]
    public void The_finds_of_a_wreck_are_worth_less_than_its_silver()
    {
        SeaCombatData combat = OnServer(() => SeaWorld.Of(Context).Combat);
        foreach (PirateRank rank in combat.Ranks)
        {
            Assert.Equal("provisions", SeaSpoils.FindsOf(combat, rank.Rank, "Raiding").Last().Kind); // they never take the place of another find
            double sum = 0, extra = 0;
            var line = new List<string>();
            foreach (SeaSpoil find in SeaSpoils.FindsOf(combat, rank.Rank, "Raiding"))
            {
                Assert.All(find.Items, item => Assert.False(Context.Data.NameOf(item) == item, item + " has no name"));
                double worth = find.ChancePercent / 100 * find.Items.Average(i => (double)Context.Data.SellBackOf(i)) * (find.Min + find.Max) / 2.0;
                line.Add($"{find.Kind} {find.ChancePercent}% = {worth:F0}");
                sum += worth;
                if (find.Kind == "provisions") extra += worth;
                Assert.True(worth <= rank.Gold * 0.36, $"rank {rank.Rank}: {find.Kind} brings {worth:F0} of {rank.Gold}");
            }
            _output.WriteLine($"rank {rank.Rank}, silver {rank.Gold}: finds {sum:F0} ({string.Join(", ", line)})");
            Assert.True(sum > 0 && sum - extra < rank.Gold * 0.6, $"rank {rank.Rank}: finds worth {sum - extra:F0} without the provisions, silver {rank.Gold}");
            Assert.True(sum < rank.Gold * 95 / 150.0, $"rank {rank.Rank}: finds worth {sum:F0} with the provisions, silver {rank.Gold}");
        }
    }
}
