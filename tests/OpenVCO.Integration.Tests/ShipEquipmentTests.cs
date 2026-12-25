using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Ship equipment as in 0.70 (IGG Ship Attribute page: armour, two cannons, three assistant cells, figurehead, ram; no mast,
/// sail or helm equipment): rams and grappling hooks wear on use, are refused when worn out or above the stunt level, come
/// off in port onto the ship's Equip page and are repaired with the hull; masts and helms are Ship Parts, not rebuild components.
/// </summary>
[Collection("server")]
public sealed class ShipEquipmentTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Ram = "IDName00000922";
    private const string Hook = "IDName00003584";
    private const string LevelOneMast = "IDName00003918";
    private const string LevelOneHelm = "IDName00003938";

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();

    public ShipEquipmentTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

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

    /// <summary>The last system messages the client heard (failure messages).</summary>
    private string Said(GameClient client)
    {
        List<string> list = _messages[client];
        lock (list) return string.Join(" | ", list.TakeLast(8));
    }

    private async Task<bool> HearAsync(GameClient client, string fragment)
        => await client.PumpUntilAsync(() => Heard(client, fragment), Wait);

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
        await Pump(client);
    }

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    private static int Owned(ClientSession session, string item)
        => session.Items.Values.Concat(session.Bags.Values.SelectMany(bag => bag.Values)).Where(i => i.Name == item).Sum(i => i.Amount);

    [ClientInstallFact]
    public async Task Ram_and_hook_wear_on_use_need_the_stunt_level_come_off_in_port_and_are_repaired_with_the_hull()
    {
        using GameClient captain = await JoinAsync("itshipgear");
        captain.Say("/exp SKILL_HAND 6000000");
        await Pump(captain, 600);
        SeaNpcDefinition pirate = OnServer(context => SeaWorld.Of(context).Data.Ships.First(s => s.Scene == 1024003));
        string levelTwoRam = OnServer(context => context.Data.Items.Goods.Keys.First(k => ItemCatalog.Text(k, "GoodsType") == "Ram" && ItemCatalog.Number(k, "Level") == 2));
        OnServer(_ =>
        {
            ClientSession session = Session("Itshipgear");
            session.Character.ShipRam = levelTwoRam;
            session.Character.ShipHook = Hook;
            session.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_BUMP", Level = 1 });
            session.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 1 });
            return 0;
        });
        int bump = OnServer(_ => Session("Itshipgear").Character.UniqueSkills.FindIndex(u => u.Key == "US_BUMP"));
        int hook = bump + 1;
        // The pirate patrols, and in a full run other tests in the same server have chased and fought it, so where it is and
        // what hull it has left depend on the run: put it back at its spawn on open water and hold it there (the boarding
        // releases it), with a hull that outlasts the ram (since the BBO ladder, 4a6e693, one ram can sink a Peg Leg). The
        // test is about the ram and hook wear, not the chase or the sinking.
        int hullBefore = OnServer(context =>
        {
            SeaNpcState live = SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)!;
            Assert.False(live.Dead || live.Gone, "the pirate is sunk");
            live.PlaceAt(pirate.X, pirate.Z, pirate.Heading);
            live.HeldUntil = long.MaxValue / 4;
            live.Hull = Math.Max(live.Hull, pirate.Hull * 3);
            return live.Hull;
        });
        await GoAsync(captain, pirate.Scene, ship: true);
        (float X, float Z) Now() => OnServer(context => SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)!.Position);
        (float px, float pz) = Now();
        await TeleportAsync(captain, px + 8f, pz);
        captain.Interact(pirate.Id);
        await Pump(captain, 500);

        // A level-2 ram needs the Ramming stunt at level 2 (0.70: ram levels 1-10 need Ramming 1-10).
        captain.UseSkill(bump);
        Assert.True(await HearAsync(captain, "needs the Ramming stunt at level 2"), "a level-2 ram rammed with Ramming 1");

        // A worn-out ram does nothing (the message keeps "no ram fitted" for the bots' autopilot).
        int ramMax = OnServer(_ =>
        {
            ClientSession session = Session("Itshipgear");
            session.Character.ShipRam = Ram;
            session.Character.ShipRamWear = session.DurabilityMax(Ram);
            return session.DurabilityMax(Ram);
        });
        Assert.True(ramMax > 0, "the ram has no durability in the data");
        captain.UseSkill(bump);
        Assert.True(await HearAsync(captain, "no ram fitted that can still ram"), "a worn-out ram was used");

        // The level-1 ram at full durability rams and loses durability.
        OnServer(_ => Session("Itshipgear").Character.ShipRamWear = 0);
        Assert.Equal(ramMax, OnServer(_ => Session("Itshipgear").ShipArmDurability(true)));
        (px, pz) = Now();
        await TeleportAsync(captain, px + 8f, pz);
        captain.UseSkill(bump);
        Assert.True(await HearAsync(captain, "You ram the"), "no ramming: " + Said(captain));
        int ramAfter = OnServer(_ => Session("Itshipgear").ShipArmDurability(true));
        _output.WriteLine($"ram durability {ramMax} -> {ramAfter}; {Said(captain)}");
        Assert.True(ramAfter < ramMax, "ramming did not wear the ram");
        Assert.True(OnServer(context => SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)?.Hull ?? 0) < hullBefore, "the ram did no hull damage");

        // Boarding wears the grappling hook.
        int hookMax = OnServer(_ => Session("Itshipgear").DurabilityMax(Hook));
        (px, pz) = Now();
        await TeleportAsync(captain, px + 8f, pz);
        // Both stunts cost SP since the 0.70 SP costs (e605d4e): refill after the ram, as a captain who rests between them.
        OnServer(_ => { ClientSession s = Session("Itshipgear"); s.SetSp(s.MaxSp); return 0; });
        captain.UseSkill(hook);
        // the hooks hold: the deck fight (BoardingDirectory) starts; broken off here, the captain is back at sea
        Assert.True(await HearAsync(captain, "swarms over the rail"), "no boarding");
        OnServer(context =>
        {
            BoardingDirectory decks = BoardingDirectory.Of(context);
            DeckEncounter encounter = decks.EncounterOf(Session("Itshipgear"))!;
            decks.End(encounter, BoardingOutcome.Aborted, -1, -1, "The boarding is broken off.");
            decks.Finish(encounter);
            return 0;
        });
        Assert.True(await captain.PumpUntilAsync(() => OnServer(_ => Session("Itshipgear").AtSea), TimeSpan.FromSeconds(10)), "not back at sea");
        int hookAfter = OnServer(_ => Session("Itshipgear").ShipArmDurability(false));
        _output.WriteLine($"hook durability {hookMax} -> {hookAfter}");
        Assert.True(hookAfter < hookMax, "boarding did not wear the hook");

        // Ship equipment comes off in port only: right-click on the ram cell of the ship equipment window (view 10).
        captain.Command("Select 10 2 2");
        Assert.True(await HearAsync(captain, "only be taken off in port"), "the ram came off at sea");
        await GoAsync(captain, 1024001);
        OnServer(_ => { Session("Itshipgear").SetMoney(1_000_000); return 0; });

        // The shipyard repairs the fitted ram and hook with the hull.
        long money = OnServer(_ => Session("Itshipgear").Money);
        // The starter ship's repairs are free (FreeServiceTier); a worn ram and hook still make the ship need the yard.
        bool free = OnServer(_ => Session("Itshipgear").ShipServiceFree);
        Assert.True(OnServer(_ => Session("Itshipgear").ShipArmWear) > 0, "the ship's worn ram and hook do not count as wear");
        if (!free) Assert.True(OnServer(_ => Session("Itshipgear").ShipRepairCost) > 0, "worn ship arms cost nothing to repair");
        // a level 1 ship has hull and sails mended free, only the worn arms are on the bill (FreeRepairTier, SEA-07)
        (bool Mended, int Bill, int Arms) bill = OnServer(_ => (Session("Itshipgear").ShipRepairFree, Session("Itshipgear").ShipRepairCost,
            Session("Itshipgear").ShipArmWear * ShipCatalog.Load(_fixture.Server!.Context.Settings).Rules.RepairPricePerPoint));
        if (!free && bill.Mended) Assert.Equal(bill.Arms, bill.Bill);
        OnServer(_ => { Session("Itshipgear").RepairShipHull(); return 0; });
        Assert.Equal(ramMax, OnServer(_ => Session("Itshipgear").ShipArmDurability(true)));
        Assert.Equal(hookMax, OnServer(_ => Session("Itshipgear").ShipArmDurability(false)));
        if (!free) Assert.True(OnServer(_ => Session("Itshipgear").Money) < money, "the repair was free");
        Assert.True(await HearAsync(captain, "has been repaired"), "no repair message");

        captain.Command("Select 10 2 2");
        Assert.True(await HearAsync(captain, "was taken off your ship"), "the ram did not come off");
        captain.Command("Select 10 2 6");
        Assert.True(await captain.PumpUntilAsync(() => OnServer(_ => Session("Itshipgear").Character.ShipHook) == "", Wait), "the hook did not come off");
        Assert.Equal("", OnServer(_ => Session("Itshipgear").Character.ShipRam));
        Assert.Equal(1, OnServer(_ => Owned(Session("Itshipgear"), Ram)));
        Assert.Equal(1, OnServer(_ => Owned(Session("Itshipgear"), Hook)));

        // Wear goes with the item: a worn ram taken off and fitted again keeps its durability.
        OnServer(_ =>
        {
            ClientSession session = Session("Itshipgear");
            // durability is per copy (ItemStack.Wear): the copy on the ship's Equip page carries it back onto the ram cell
            int index = session.Bags[ViewId.ShipEquip].First(slot => slot.Value.Name == Ram).Key;
            session.Bags[ViewId.ShipEquip][index].Wear = 100;
            Assert.True(session.FitShipArm(ViewId.ShipEquip, index));
            return 0;
        });
        Assert.Equal(Ram, OnServer(_ => Session("Itshipgear").Character.ShipRam));
        Assert.Equal(ramMax - 100, OnServer(_ => Session("Itshipgear").ShipArmDurability(true)));
    }

    [ClientInstallFact]
    public async Task Rebuilding_a_ship_takes_silver_timber_and_metal_but_no_mast_or_helm()
    {
        using GameClient captain = await JoinAsync("itrebuilder");
        // Soldier96 2026-12-18 SHIP-11: the level-1 rebuild asked for a Level 1 Mast and Helm. 0.70 asks for silver, timber and
        // metal only (Almanac 1.09 ship_rebuild.csv; BBO Athens Shipyard Boss: 2 x metal, 2 x timber); masts and helms stay
        // Ship Parts (Ship Building products, no longer on the yard's item tab: rc10).
        List<KeyValuePair<string, int>> parts = OnServer(_ => Session("Itrebuilder").RebuildParts(1).ToList());
        Assert.Empty(parts);
        Assert.Equal("Ship Part", OnServer(_ => ItemCatalog.Text(LevelOneMast, "GoodsType")));

        int before = OnServer(_ =>
        {
            ClientSession session = Session("Itrebuilder");
            ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
            session.SetMoney(1_000_000);
            Assert.True(session.GiveItem(yard.Rules.Timber[0], 2));
            Assert.True(session.GiveItem(yard.Rules.Metal[0], 2));
            session.OpenRebuild(0);
            return session.ActiveShipType.Tier;
        });
        Assert.Equal(0, before);

        // timber, metal and silver are enough
        OnServer(_ => { Session("Itrebuilder").RebuildShip(1); return 0; });
        Assert.Equal(1, OnServer(_ => Session("Itrebuilder").ActiveShipType.Tier));
        Assert.Equal(0, OnServer(_ => Owned(Session("Itrebuilder"), LevelOneMast)));
        Assert.Equal(0, OnServer(_ => Owned(Session("Itrebuilder"), LevelOneHelm)));
        Assert.True(await HearAsync(captain, "was rebuilt") || OnServer(_ => Session("Itrebuilder").ActiveShipType.Tier) == 1);
    }
}
