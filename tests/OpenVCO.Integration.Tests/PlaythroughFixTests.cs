using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Server and content bugs found by the Unity playthrough (2026-12-04): invisible prologue teleports on the Athens quay,
/// a walk-in prison, offshore scenes without a way ashore, an unusable starter weapon and an unaffordable first lesson,
/// logging out at sea, the tutor's axe stacking onto a bought one, sea exits that ignored a ship stopped inside them,
/// provisions eaten hourly, BotDirector bots answering each other, and repeated clicks on the auto-fire target.
/// </summary>
[Collection("server")]
public sealed class PlaythroughFixTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public PlaythroughFixTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameData Data => _fixture.Server!.Context.Data;

    private World World => _fixture.Server!.Context.World;

    private SceneLinkData Links => SceneLinks.Load(_fixture.Server!.Settings);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession Session(GameClient client) => World.Sessions.First(s => s.Name == client.Options.Account);

    private T OnServer<T>(Func<ClientSession, T> action, GameClient client)
    {
        lock (World.Sync) return action(Session(client));
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private async Task LeaveAsync(GameClient client)
    {
        string name = client.Options.Account;
        client.Dispose();
        var until = GameClock.UtcNow + Wait;
        while (GameClock.UtcNow < until)
        {
            lock (World.Sync)
                if (!World.Sessions.Any(s => s.Name == name)) return;
            await Task.Delay(100);
        }
        Assert.Fail($"{name} did not leave the world");
    }

    private int OwnedAnywhere(ClientSession session, string item)
        => session.Items.Values.Concat(session.Bags.Values.SelectMany(bag => bag.Values)).Where(stack => stack.Name == item).Sum(stack => stack.Amount);

    // 1. The orphan prologue scenes (and the Algiers test copy) had 19 invisible walk-in teleports around the Athens quay
    // spawn (31, -43); 2. the prison got a generated walk-in entrance next to the King in Athens City.
    [ClientInstallFact]
    public void No_walk_in_entrances_to_the_prologue_the_test_copy_or_the_prison()
    {
        List<SceneLink> intoInstances = Links.Links.Where(l => (l.TargetScene >= 1900000 || l.TargetScene == 1999001)
            // but our own rooms and the Walled Shore of the Astrolabe Society's story are walked into
            && !OpenVCO.Formats.Scenes.RoomFile.IsRoom(l.TargetScene) && l.TargetScene != 1900123).ToList();
        Assert.Empty(intoInstances.Select(l => $"{l.Id} {l.Name} in {l.Scene}"));
        Assert.Empty(Links.Links.Where(l => l.TargetScene == 1024005).Select(l => $"{l.Id} {l.Name} in {l.Scene}"));
        Assert.Empty(Links.InScene(1024002).Where(l => l.Radius > 0f && l.DistanceTo(31f, -43f) < 6f).Select(l => $"{l.Id} {l.Name}"));
        // Prologue scenes still have a way out.
        Assert.NotEmpty(Links.InScene(1900002).Where(l => l.TargetScene == 1024002));
        // Invented land entrances (suburb instance scenes the client marks nowhere) are door objects, never walk-in circles.
        foreach (SceneLink link in Links.Links.Where(l => l.Id >= 50000 && l.Name.Contains("Instance", StringComparison.Ordinal) && l.Scene % 1000 == 999))
        {
            Assert.True(link.Radius == 0f && link.HasObject, $"{link.Id} {link.Name} in {link.Scene} is a walk-in link");
        }
    }

    // Cursor audit (AUDIT 101): door objects carry SelectState 5, the door cursor of MOUSE.INI; the original client only
    // picks objects whose SelectState is 1..32 and sends one Interact on a click, which uses the link.
    [ClientInstallFact]
    public async Task Door_objects_carry_the_door_cursor_select_state()
    {
        using GameClient client = await JoinAsync("itpfdoorcursor");
        await GoAsync(client, 1024001);
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.Values.Any(e => e.Kind == ObjectKind.Door), Wait), "no door objects");
        Assert.All(client.World.Entities.Values.Where(e => e.Kind == ObjectKind.Door), door => Assert.Equal(ClientSession.DoorSelectState, door.Int("SelectState")));
    }

    // GM /skill (live audit of the weapon cursors): learns a weapon skill without tutor or price; wearing the weapon then
    // switches the ActionSet (5 = gun), which picks the hostile cursor of MouseShape.ini in the original client.
    [ClientInstallFact]
    public async Task Gm_skill_command_learns_a_weapon_skill_and_the_stance_follows()
    {
        using GameClient client = await JoinAsync("itpfgmskill");
        await Pump(client);
        client.Say("/skill shot 5");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Shooting is now level 5"), Wait), "no /skill answer");
        Assert.Equal(5, OnServer(session => session.SkillLevel("SKILL_SHOT"), client));
        Assert.True(OnServer(session => session.GiveItem("IDName00003542", 1), client), "gun not given");
        int set = OnServer(session =>
        {
            // gear arrives in the equipment tab, one article per slot (EquipRulesTests)
            int slot = session.Bags[ViewId.BagEquip].First(pair => pair.Value.Name == "IDName00003542").Key;
            session.MoveGear(ViewId.BagEquip, slot);
            session.RefreshActionSet();
            return session.Properties.Int("ActionSet", 0);
        }, client);
        Assert.Equal(5, set);
        // a long gun (the Long-barrel Gun family, LongGun 1) takes the shouldered long-gun stance, ActGroup.ini [6]
        client.Say("/skill shot 40");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Shooting is now level 40"), Wait), "no /skill answer");
        Assert.True(OnServer(session => session.GiveItem("IDName00003551", 1), client), "long gun not given");
        int longSet = OnServer(session =>
        {
            int slot = session.Bags[ViewId.BagEquip].First(pair => pair.Value.Name == "IDName00003551").Key;
            session.MoveGear(ViewId.BagEquip, slot);
            session.RefreshActionSet();
            return session.Properties.Int("ActionSet", 0);
        }, client);
        Assert.Equal(6, longSet);
        client.Say("/skill sword 100");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Sword-playing is now level 100"), Wait), "no promotion past the phase-one cap");
        client.Say("/skill nonsense");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "no skill SKILL_NONSENSE"), Wait), "unknown skill accepted");
    }

    [ClientInstallFact]
    public async Task Walking_past_the_King_does_not_lead_into_the_prison()
    {
        using GameClient client = await JoinAsync("itpfprison");
        await GoAsync(client, 1024001);
        client.Say("/tp 47 -47.9");
        await Pump(client, 400);
        client.MoveTo(51.66f, -47.92f);
        await Pump(client, 2500);
        Assert.Equal(1024001, client.World.SceneId);
    }

    // 3. Every offshore scene has a way ashore to sail into, not only the "sail" command (34 had none, Istanbul included).
    [ClientInstallFact]
    public void Every_offshore_scene_has_a_landing_link()
    {
        var missing = new List<string>();
        foreach (int offshore in Links.Links.Where(l => l.Sail).Select(l => l.TargetScene).Distinct().Where(s => s / 1000 != 1000))
        {
            bool landing = Links.InScene(offshore).Any(l => !l.Sail && (l.Radius > 0f || l.HasObject) && l.TargetScene / 1000 == offshore / 1000 && !Data.Scenes.IsSea(l.TargetScene));
            if (!landing) missing.Add(offshore.ToString());
        }
        Assert.Empty(missing);
        Assert.Contains(Links.InScene(1026003), l => l.TargetScene == 1026002 && l.Radius > 0f);
    }

    // 4. A new captain can wear the starter Old Cutlass (a sword) and the novice line plus the first Athens alliance task pay
    // for a first lesson (fan sources: Messenger Task 3000, Crab Pincers 8000).
    [ClientInstallFact]
    public async Task New_captain_can_wear_the_starter_cutlass_and_earn_a_first_lesson()
    {
        using GameClient client = await JoinAsync("itpfstarter");
        await Pump(client);
        string cutlass = Data.Items.StarterEquipment[0].Name;
        bool worn = OnServer(session =>
        {
            int slot = session.Bags[ViewId.BagEquip].First(pair => pair.Value.Name == cutlass).Key;
            session.MoveGear(ViewId.BagEquip, slot);
            return session.Bags[ViewId.Equipped].Values.Any(item => item.Name == cutlass);
        }, client);
        Assert.True(OnServer(session => session.SkillLevel("SKILL_SWORD"), client) >= 1, "no sword skill");
        Assert.True(worn, "the Old Cutlass could not be worn");
        Assert.False(Heard(client, "Skill requirement not met"));

        QuestBook quests = QuestBook.For(_fixture.Server!.Settings);
        int earned = _fixture.Server.Settings.World.StartMoney + quests.Find(24101)!.Gold + quests.Find(1002)!.Gold + quests.Find(62401)!.Gold;
        Assert.Equal(8000, quests.Find(62401)!.Gold);
        Assert.Equal(3000, quests.Find(24101)!.Gold);
        // every lesson costs ClientSession.LessonPrice (1,000, the BBO tutor's fee); the 0.70 weapon fee was 7,000
        Assert.True(earned >= 7000, $"novice income {earned} would not pay a 7000-silver (0.70) weapon lesson");
        Assert.True(earned >= ClientSession.LessonPrice, $"novice income {earned} does not pay a lesson");
    }

    // 5. Logging out at sea starts the next login in the last port, beside the Docker; every save records the position.
    [ClientInstallFact]
    public async Task Logging_out_at_sea_returns_to_the_last_port()
    {
        GameClient client = await JoinAsync("itpfsealog");
        await GoAsync(client, 1024002);
        client.Say("/sail");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003, Wait), "did not sail off");
        await Pump(client, 500);
        lock (World.Sync) Session(client).Save();
        CharacterRecord saved = _fixture.Server!.Context.Accounts.FindCharacter("itpfsealog")!;
        Assert.Equal(1024002, saved.Scene);
        await LeaveAsync(client);
        saved = _fixture.Server.Context.Accounts.FindCharacter("itpfsealog")!;
        Assert.Equal(1024002, saved.Scene);
        SceneLink docker = Links.SailFrom(1024002)!;
        Assert.NotNull(saved.Position);
        Assert.InRange(MathF.Abs(saved.Position![0] - docker.X) + MathF.Abs(saved.Position[2] - docker.Z), 0f, 0.1f);

        using GameClient again = await JoinAsync("itpfsealog");
        Assert.Equal(1024002, again.World.SceneId);
        Assert.False(OnServer(session => session.AtSea, again));
    }

    [ClientInstallFact]
    public async Task Every_save_records_the_position_on_land()
    {
        using GameClient client = await JoinAsync("itpfsavepos");
        await GoAsync(client, 1024001);
        client.Say("/tp 30 -60");
        await Pump(client, 500);
        lock (World.Sync) Session(client).Save();
        CharacterRecord saved = _fixture.Server!.Context.Accounts.FindCharacter("itpfsavepos")!;
        Assert.Equal(1024001, saved.Scene);
        Assert.InRange(saved.Position![0], 29f, 31f);
        Assert.InRange(saved.Position[2], -61f, -59f);
    }

    // 6. The tutor's free axe was stacked onto a bought one (Amount 2), shown as one until the next login.
    [ClientInstallFact]
    public async Task Learning_timber_felling_with_an_axe_in_the_bag_gives_no_second_axe()
    {
        GameClient client = await JoinAsync("itpfaxe");
        string axe = Data.Rules.Skills.GrantedTools["SKILL_LUMBER"];
        client.Say("/money 100000");
        await Pump(client);
        lock (World.Sync) Session(client).GiveItem(axe, 1);
        await GoAsync(client, 1024001);
        NpcDefinition tutor = Data.Npcs[100];
        client.Say($"/tp {tutor.X + 2f} {tutor.Z}");
        await Pump(client);
        client.Interact(tutor.Id);
        await Pump(client);
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await Pump(client);
        client.Command("Skill 1 SKILL_LUMBER");
        Assert.True(await client.PumpUntilAsync(() => OnServer(s => s.SkillLevel("SKILL_LUMBER"), client) > 0, Wait), "timber-felling not learnt");
        Assert.Equal(1, OnServer(s => OwnedAnywhere(s, axe), client));
        await LeaveAsync(client);
        using GameClient again = await JoinAsync("itpfaxe");
        Assert.Equal(1, OnServer(s => OwnedAnywhere(s, axe), again));
    }

    [ClientInstallFact]
    public async Task Learning_timber_felling_without_an_axe_gives_one()
    {
        using GameClient client = await JoinAsync("itpfaxe2");
        string axe = Data.Rules.Skills.GrantedTools["SKILL_LUMBER"];
        client.Say("/money 100000");
        await GoAsync(client, 1024001);
        NpcDefinition tutor = Data.Npcs[100];
        client.Say($"/tp {tutor.X + 2f} {tutor.Z}");
        await Pump(client);
        client.Interact(tutor.Id);
        await Pump(client);
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await Pump(client);
        client.Command("Skill 1 SKILL_LUMBER");
        Assert.True(await client.PumpUntilAsync(() => OnServer(s => s.SkillLevel("SKILL_LUMBER"), client) > 0, Wait), "timber-felling not learnt");
        Assert.Equal(1, OnServer(s => OwnedAnywhere(s, axe), client));
    }

    // 7. A ship that stops inside a sea exit is caught by it (it used to need a move from outside to inside). Offshore a
    // player is asked first, as in 0.70 (dlgExitOffing, ShowShortWay); "Go to the Open Sea" (LeaveGroup) then leaves.
    [ClientInstallFact]
    public async Task A_ship_stopped_inside_the_high_seas_exit_leaves_the_offshore_scene()
    {
        using GameClient client = await JoinAsync("itpfexit");
        bool asked = false;
        client.ScriptReceived += message => { if (message.Text.Trim() == "ShowShortWay") asked = true; };
        await GoAsync(client, 1024003, ship: true);
        SceneLink exit = Links.InScene(1024003).First(l => !l.Sail && l.Radius > 0f && l.TargetScene / 1000 == 1000);
        await Pump(client, 1300);
        client.Say(FormattableString.Invariant($"/tp {exit.X + exit.Radius / 3f} {exit.Z}"));
        Assert.True(await client.PumpUntilAsync(() => asked, TimeSpan.FromSeconds(5)), $"not asked inside '{exit.Name}'");
        client.Command("LeaveGroup");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == exit.TargetScene, TimeSpan.FromSeconds(5)),
            $"still in {client.World.SceneId} inside '{exit.Name}'");
    }

    [ClientInstallFact]
    public async Task A_daily_meal_uses_ship_provisions_and_reduces_ship_load()
    {
        using GameClient client = await JoinAsync("itmeal");
        // the crew eats on the high seas only (BBO: no meal in battles or other sea scenes)
        await GoAsync(client, 1000001, ship: true);
        int expected = OnServer(s =>
        {
            int before = s.Owned(ClientSession.ProvisionItem);
            int load = s.ShipLoad;
            // the next meal (every SupplyMealSeconds) makes a whole provision: at anchor it is a share of one, the rest owed
            const int meal = 1;
            int interval = SeaWorld.Of(_fixture.Server!.Context).Data.Rules.SupplyMealSeconds;
            typeof(ClientSession).GetField("_supplyClock", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(s, interval - 1);
            typeof(ClientSession).GetField("_supplyOwed", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(s, 1.0 - s.MealProvisions);
            s.TickSecond(1);
            // a provision weighs 0.1: the load drops by a tenth of a point a meal
            Assert.InRange(s.ShipLoad, load - 1, load);
            Assert.Equal(before - meal, s.Properties.Int("SupplySum"));
            Assert.DoesNotContain(s.Items.Values, i => i.Name == ClientSession.ProvisionItem);
            return before - meal;
        }, client);
        Assert.True(await client.PumpUntilAsync(() =>
            client.World.View(ViewId.ShipArticle)?.Items.Values.Any(i => Convert.ToInt32(i["Amount"]) == expected) == true, Wait));
    }

    /// <summary>BBO: the crew eats on the high seas only; 628 of 628 meals were on map 1000001, none in battles, the Crete
    /// battlefield or other offshore scenes (docs/research/bbo-deep/sea.md).</summary>
    [ClientInstallFact]
    public async Task Offshore_the_crew_eats_no_meal()
    {
        using GameClient client = await JoinAsync("itnomeal");
        await GoAsync(client, 1024003, ship: true);
        OnServer(s =>
        {
            Assert.True(s.AtSea);
            Assert.False(s.OnOcean);
            int before = s.Owned(ClientSession.ProvisionItem);
            int interval = SeaWorld.Of(_fixture.Server!.Context).Data.Rules.SupplyMealSeconds;
            typeof(ClientSession).GetField("_supplyClock", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(s, interval - 1);
            typeof(ClientSession).GetField("_supplyOwed", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(s, 0.99);
            for (int i = 0; i < 3 * interval; i++) s.TickSecond(1);
            Assert.Equal(before, s.Owned(ClientSession.ProvisionItem));
            return 0;
        }, client);
    }

    [ClientInstallFact]
    public void Legacy_provisions_are_merged_once_without_taking_a_goods_slot()
    {
        var progress = new VoyageCentury.Core.Population.RecordProgress(_fixture.Server!.Context.Data, true);
        var record = new CharacterRecord { Items = [] };
        progress.EnsureBags(record);
        record.Items[3] = new ItemStack { Name = ClientSession.ProvisionItem, Amount = 30 };
        record.Bags![ViewId.ShipArticle][1] = new ItemStack { Name = ClientSession.ProvisionItem, Amount = 10 };
        for (int i = 1; i <= ViewId.CargoSlots; i++)
            record.Bags[ViewId.Cargo][i] = new ItemStack { Name = "cargo", Amount = 1 };
        progress.EnsureBags(record);
        progress.EnsureBags(record);
        Assert.Empty(record.Items);
        Assert.Equal(40, Assert.Single(record.Bags[ViewId.ShipArticle]).Value.Amount);
        Assert.Equal(ViewId.CargoSlots, record.Bags[ViewId.Cargo].Count);
        Assert.Equal(0f, progress.Load(record));
        Assert.Equal(3, progress.RemoveItem(record, ClientSession.ProvisionItem, 3));
        Assert.Equal(37, progress.Count(record, ClientSession.ProvisionItem));
    }

    // 8. The ship sheet's days of provisions follow the meals, and sailing without them is said, not silently refused.
    [ClientInstallFact]
    public async Task Provisions_are_eaten_daily_and_sailing_without_them_is_refused()
    {
        using GameClient client = await JoinAsync("itpfsupply");
        await Pump(client);
        Assert.Equal(1440, SeaWorld.Of(_fixture.Server!.Context).Data.Rules.SupplyDaySeconds);
        (int sum, int cost, int days) = OnServer(s =>
        {
            s.RefreshSupplies();
            return (s.Properties.Int("SupplySum"), s.Properties.Int("SupplyCost"), s.Properties.Int("SupplyDay"));
        }, client);
        _output.WriteLine($"provisions {sum}, {cost} a meal, {days} days");
        // Soldier96 rc10: a meal every SupplyMealSeconds (30 s, 48 a game day), each SupplyCost at full sail in port
        (int fullSail, int meals, int toSail) = OnServer(s => (s.SupplyCost, s.MealsPerDay, s.ProvisionsToSail), client);
        Assert.Equal(48, meals);
        Assert.Equal(fullSail, cost);
        // BBO's ship sheet: days = ceil(provisions / (SupplyCost x SupplyDayMeals 2)); SupplyCost = the whole crew
        Assert.Equal((int)Math.Ceiling(sum / (double)(cost * SeaWorld.Of(_fixture.Server!.Context).Data.Rules.SupplyDayMeals)), days);
        Assert.Equal(OnServer(s => s.Character.Sailors + s.Character.SailorsWounded, client), cost);
        Assert.True(sum >= toSail, $"a new captain's {sum} provisions do not let him leave port ({toSail})");

        bool ready = OnServer(s =>
        {
            s.TakeOwned(ClientSession.ProvisionItem, sum, "(test)");
            return s.ReadyToSail();
        }, client);
        await Pump(client);
        // Soldier96 rc6 SHIP-04: two days' rations are needed to leave port (at sea the ship still sails on, slowest, when they run out)
        Assert.False(ready, "sailing without provisions was allowed");
        Assert.True(Heard(client, "Not enough provisions to set sail"), "no message about the missing provisions");
    }

    // 9. BotDirector bots answer human players only, never a bot (they echoed each other: "Hello there! You said: ...").
    [ClientInstallFact]
    public async Task BotDirector_bots_do_not_answer_bots_or_echoes()
    {
        using GameClient human = await JoinAsync("itpfhuman");
        using GameClient bot = await JoinAsync(_fixture.Server!.Settings.Bots.AccountPrefix + "91");
        int humanId = OnServer(s => s.ObjectId, human);
        int botId = OnServer(s => s.ObjectId, bot);
        Assert.True(OnServer(s => s.IsBot, bot));
        var context = _fixture.Server.Context;
        Assert.True(BotDirector.Echoable(context, humanId, "Anyone sailing to Lisbon tonight?"));
        Assert.False(BotDirector.Echoable(context, botId, "Anyone sailing to Lisbon tonight?"));
        Assert.False(BotDirector.Echoable(context, humanId, "Hello there! You said: Anyone sailing"));
        Assert.False(BotDirector.Echoable(context, botId, "Hello there! You said: Hello there! You said: x"));
    }

    // 10. The client's auto fire clicks the target over and over: a click on the ship already under fire changes nothing.
    [ClientInstallFact]
    public async Task Repeated_clicks_on_the_auto_fire_target_do_not_reset_it()
    {
        using GameClient client = await JoinAsync("itpfautofire");
        await GoAsync(client, 1024003, ship: true);
        SeaNpcDefinition pirate = SeaWorld.Of(_fixture.Server!.Context).Data.Ships.First(s => s.Scene == 1024003);
        client.Say(FormattableString.Invariant($"/tp {pirate.X + 20f} {pirate.Z}"));
        await Pump(client, 500);
        FieldInfo steer = typeof(ClientSession).GetField("_seaAutoSteer", BindingFlags.NonPublic | BindingFlags.Instance)!;
        // Unarmed, so that the shared pirate is neither damaged nor provoked for the other tests of the collection.
        lock (World.Sync)
        {
            Session(client).SetShipCannons(0, 0);
            Assert.True(Session(client).OnSeaObjectClicked(pirate.Id));
        }
        Assert.Equal(pirate.Id, OnServer(s => s.SeaAutoFireTarget, client));
        lock (World.Sync)
        {
            ClientSession session = Session(client);
            session.OnSeaSteered();
            Assert.True(session.OnSeaObjectClicked(pirate.Id));
            Assert.True(session.OnSeaObjectClicked(pirate.Id));
            Assert.Equal(pirate.Id, session.SeaAutoFireTarget);
            Assert.False((bool)steer.GetValue(session)!, "a repeated click took the helm back from the player");
        }
    }
}
