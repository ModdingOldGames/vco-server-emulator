using System.Text;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The emulator bugs found by driving the original 2007 client against it (vco-server-emulator
/// docs/original-client-reference.md section 14). Each test checks the packets or state the beta client needs, as established
/// by that audit and the client analysis noted in the server code.
/// </summary>
[Collection("server")]
public sealed class OriginalClientAuditTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Provisions = "IDName00004590";
    private const int Docker = 120;
    private const int ShipyardBoss = 121;
    private const int Blacksmith = 104;
    private const int Trader = 107;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<ScriptMessage>> _scripts = new();
    private readonly Dictionary<GameClient, List<(ServerMsg Id, byte[] Body)>> _raw = new();

    public OriginalClientAuditTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameData Data => _fixture.Server!.Context.Data;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var scripts = new List<ScriptMessage>();
        var raw = new List<(ServerMsg, byte[])>();
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message); };
        client.MessageReceived += (id, body) => { lock (raw) raw.Add((id, body)); };
        _scripts[client] = scripts;
        _raw[client] = raw;
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static async Task<NpcDialogueMessage> TalkAsync(GameClient client, int npc, int option = -1)
    {
        NpcDialogueMessage? dialogue = null;
        void Opened(NpcDialogueMessage message)
        {
            if (message.ObjectId == npc) dialogue = message;
        }
        client.DialogueOpened += Opened;
        try
        {
            if (option < 0) client.Say("/talk " + npc);
            else client.ChooseOption(npc, option);
            Assert.True(await client.PumpUntilAsync(() => dialogue != null, Wait), $"NPC {npc} did not answer (option {option})");
            return dialogue!;
        }
        finally
        {
            client.DialogueOpened -= Opened;
        }
    }

    private List<(ServerMsg Id, byte[] Body)> Raw(GameClient client)
    {
        List<(ServerMsg, byte[])> raw = _raw[client];
        lock (raw) return raw.ToList();
    }

    private void ClearRaw(GameClient client)
    {
        lock (_raw[client]) _raw[client].Clear();
        lock (_scripts[client]) _scripts[client].Clear();
    }

    private bool GotScript(GameClient client, string verb)
    {
        lock (_scripts[client]) return _scripts[client].Any(script => script.Command == verb);
    }

    private static int Carried(GameClient client, string item)
        => new[] { ViewId.BagItems, ViewId.ShipArticle, ViewId.Cargo }.Select(client.World.View).Where(v => v != null)
            .SelectMany(v => v!.Items.Values).Where(i => i.TryGetValue("Name", out object? n) && Equals(n, item))
            .Sum(i => i.TryGetValue("Amount", out object? a) ? Convert.ToInt32(a) : 1);

    private static int Int(Entity entity, string name) => entity.Properties.TryGetValue(name, out object? value) ? Convert.ToInt32(value) : -1;

    /// <summary>Raw 0x16 entries: (wire type, number, text).</summary>
    private static List<(int Type, int Number, string Text)> DialogueWire(byte[] body)
    {
        var entries = new List<(int, int, string)>();
        int at = 2 + 8;
        int count = body[at++];
        for (int i = 0; i < count; i++)
        {
            int type = body[at];
            int number = BitConverter.ToInt16(body, at + 1);
            int length = BitConverter.ToInt16(body, at + 3);
            entries.Add((type, number, Encoding.Latin1.GetString(body, at + 5, length)));
            at += 5 + length;
        }
        return entries;
    }

    // 1. Emotes: the Command window sends "DoAction wave_1"; everyone in the scene must get 0x11 with the [prior] index.
    [ClientInstallFact]
    public async Task Emotes_from_the_command_window_are_played_for_everyone_in_the_scene()
    {
        string[] emotes = ["wave_1", "salute", "kiss_1", "nod", "shakehead", "shrug", "wipe", "think", "pray", "pray_1", "defy_1",
            "wait", "overlook_1", "lookaround", "gape_1", "stretch_1", "clean_1", "tease", "clean_3"];
        foreach (string emote in emotes) Assert.True(Data.Actions.Resolve(emote) >= 0, $"emote {emote} does not resolve");
        Assert.Equal(Data.Actions.IndexOf("216"), Data.Actions.Resolve("wave_1"));
        Assert.Equal(Data.Actions.IndexOf("220"), Data.Actions.Resolve("salute"));

        using GameClient actor = await JoinAsync("itaudemote1");
        using GameClient watcher = await JoinAsync("itaudemote2");
        await GoAsync(actor, 1024002);
        await GoAsync(watcher, 1024002);
        Entity? seen = null;
        Assert.True(await watcher.PumpUntilAsync(() => (seen = watcher.World.Entities.Values.FirstOrDefault(e => e.Name == "Itaudemote1")) != null, Wait), "watcher does not see the actor");

        var own = new List<ActionMessage>();
        var others = new List<ActionMessage>();
        actor.ActionPlayed += message => own.Add(message);
        watcher.ActionPlayed += message => others.Add(message);
        actor.DoAction("wave_1");
        int wave = Data.Actions.Resolve("wave_1");
        Assert.True(await actor.PumpUntilAsync(() => own.Any(m => m.ObjectId == ProtocolConstants.SelfObjectId && m.Action == wave), Wait), "the actor's own emote is not played");
        Assert.True(await watcher.PumpUntilAsync(() => others.Any(m => m.ObjectId == seen!.Id && m.Action == wave), Wait), "the emote is not broadcast");
    }

    // 2. /ship <scene> on the open ocean: the own ship (ocean kind 0x68 with a ship model), not the walking avatar.
    [ClientInstallFact]
    public async Task Ship_command_puts_the_captain_on_his_ship_also_on_the_open_ocean()
    {
        using GameClient client = await JoinAsync("itaudship");
        await GoAsync(client, 1000001, ship: true);
        Assert.Equal(ObjectKind.OceanSelf, client.World.Self.Kind);
        Assert.Equal(20, client.World.Self.Model / 100000);
        Assert.True(client.World.Self.Properties.ContainsKey("S/SailTex"), "no ship properties on the ocean");

        await GoAsync(client, 1024003, ship: true);
        Assert.Equal(ObjectKind.SeaSelf, client.World.Self.Kind);
        Assert.Equal(20, client.World.Self.Model / 100000);
    }

    // 3 + 9. Pickable objects: SelectState 3 (the sea cannon crosshair) on pirate ships, 1 (hostile) on monsters, 23 (talk)
    // and the portrait Photo on NPCs.
    [ClientInstallFact]
    public async Task Pirate_ships_and_monsters_are_hostile_and_npcs_talkable_with_a_portrait()
    {
        using GameClient client = await JoinAsync("itaudpick");
        await GoAsync(client, 1024003, ship: true);
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.Values.Any(e => e.Kind == ObjectKind.SeaNpc), Wait), "no NPC ships off Athens");
        // ships show the cannon crosshair, floating wrecks the pick-up hand
        List<int> states = client.World.Entities.Values.Where(e => e.Kind == ObjectKind.SeaNpc).Select(e => Int(e, "SelectState")).ToList();
        Assert.Contains(ClientSessionConstants.SeaHostile, states);
        Assert.All(states, state => Assert.Contains(state, new[] { ClientSessionConstants.SeaHostile, VoyageCentury.Core.Sessions.ClientSession.PickUpSelectState }));

        await GoAsync(client, 1024002);
        List<Entity> npcs = client.World.Entities.Values.Where(e => e.Category == EntityCategory.Npc).ToList();
        Assert.NotEmpty(npcs);
        foreach (Entity npc in npcs)
        {
            Assert.Equal(ClientSessionConstants.Talk, Int(npc, "SelectState"));
            Assert.Equal(npc.Model, Int(npc, "Photo"));
        }
        Entity docker = client.World.Entities[Docker];
        Assert.True(File.Exists(Path.Combine(TestEnvironment.ClientPath!, "resource", "TEXTURES", "interface", "icon", docker.Model + ".tga.tx")),
            "the Docker's portrait icon is not in the client");

        int monsterScene = Data.Monsters.Values.First(m => m.Scene / 1000 == 1024 && !Data.Scenes.IsSea(m.Scene)).Scene;
        await GoAsync(client, monsterScene);
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.Values.Any(e => e.Category == EntityCategory.Monster), Wait), "no monsters");
        foreach (Entity monster in client.World.Entities.Values.Where(e => e.Category == EntityCategory.Monster))
            Assert.Equal(ClientSessionConstants.Hostile, Int(monster, "SelectState"));
    }

    // 4. Provisions: a new captain carries some, and the Docker sells them in the shop window's item tab (no bare view 24).
    [ClientInstallFact]
    public async Task New_captains_carry_provisions_and_the_docker_sells_them_in_the_shop_window()
    {
        using GameClient client = await JoinAsync("itaudprov");
        Assert.True(await client.PumpUntilAsync(() => Carried(client, Provisions) > 0, Wait), "a new character starts without provisions");
        int start = Carried(client, Provisions);
        var supplies = client.World.View(ViewId.ShipArticle)!;
        Assert.NotNull(supplies);
        int supplySlot = supplies.Items.Single(p => Equals(p.Value["Name"], Provisions)).Key;
        Assert.Equal(start, Convert.ToInt32(supplies.Items[supplySlot]["Amount"]));
        client.UseItem(ViewId.ShipArticle, supplySlot);

        await GoAsync(client, 1024002);
        await TalkAsync(client, Docker);
        await TalkAsync(client, Docker, (int)DialogueAction.Trade);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.ShopItem)?.Items.Count > 0, Wait), "no provisions on the shop's item tab");
        Assert.NotNull(client.World.View(ViewId.ShopEquip));
        Assert.NotNull(client.World.View(ViewId.ShopMaterial));
        Assert.Null(client.World.View(ViewId.Provision));
        int slot = client.World.View(ViewId.ShopItem)!.Items.First(pair => Equals(pair.Value["Name"], Provisions)).Key;
        client.Command($"Buy {ViewId.ShopItem} {slot} 10");
        Assert.True(await client.PumpUntilAsync(() => Carried(client, Provisions) >= start + 10, Wait), "provisions not bought");
        Assert.Equal(start + 10, Convert.ToInt32(client.World.View(ViewId.ShipArticle)!.Items[supplySlot]["Amount"]));
        foreach (int view in new[] { ViewId.BagItems, ViewId.BagArticle, ViewId.Cargo })
            Assert.DoesNotContain(client.World.View(view)!.Items.Values, v => Equals(v["Name"], Provisions));
    }

    // 5. Starter ship sails: after the ship is placed and shown, one 0x0d carries the whole rigging set.
    [ClientInstallFact]
    public async Task Own_ship_gets_its_whole_rigging_in_one_update_after_it_is_shown()
    {
        using GameClient client = await JoinAsync("itaudsails");
        string[] rigging = ["S/ModelCannonL", "S/ModelCannonR", "S/NumCannonL", "S/NumCannonR", "S/SailTex", "S/Flag", "RatioSailHP", "S/RandSeed"];
        bool rigged = false;
        client.EntityUpdated += (entity, values) =>
        {
            if (entity.Id == ProtocolConstants.SelfObjectId && entity.Visible && rigging.All(values.ContainsKey)) rigged = true;
        };
        await GoAsync(client, 1024003, ship: true);
        Assert.True(await client.PumpUntilAsync(() => rigged, Wait), "no complete rigging update after the ship was shown");
        Assert.Equal(_fixture.Server!.Context.World.Sessions.First(s => s.Name == "Itaudsails").Character.SailCloth, Int(client.World.Self, "S/SailTex"));
    }

    // 6 (+ audit 2, 31.11). Shipyard: DlgBuyShipGoods binds its tabs to views 18, 17 (item: gridItems_Tools), 20 and 22
    // (gridItems_Ship); all four are stocked so every tab can be selected.
    [ClientInstallFact]
    public async Task Shipyard_buy_window_backs_all_four_tabs()
    {
        using GameClient client = await JoinAsync("itaudyard");
        client.Say("/money 100000");
        await GoAsync(client, 1024002);
        await TalkAsync(client, ShipyardBoss);
        await TalkAsync(client, ShipyardBoss, 120);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(18)?.Items.Count > 0 && client.World.View(20)?.Items.Count > 0, Wait), "no cannon/ammunition shelves");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(17)?.Items.Count > 0 && client.World.View(22)?.Items.Count > 0, Wait), "item/ship tabs are empty");
        Assert.All(client.World.View(17)!.Items.Values, item => Assert.StartsWith("IDName", (string)item["Name"]));

        // A ship part from the item tab is paid for and goes to the ship (its pages, or fitted: a net, a mine), not the bag
        // (Soldier96 2026-12-18 SHIP-09).
        var part = client.World.View(17)!.Items.First();
        string name = (string)part.Value["Name"];
        var buyer = _fixture.Server!.Context.World.Sessions.First(s => s.Name == "Itaudyard");
        long silver = buyer.Money;
        client.Command($"Buy 17 {part.Key} 2");
        Assert.True(await client.PumpUntilAsync(() => buyer.Money < silver, Wait), "the ship part was not bought");
        Assert.Equal(0, Carried(client, name));
    }

    // 7. Trade goods: GoodsInfo carries a price for every goods slot.
    [ClientInstallFact]
    public async Task Trade_goods_window_gets_a_price_for_every_slot()
    {
        using GameClient client = await JoinAsync("itaudgoods");
        await GoAsync(client, 1024001);
        await TalkAsync(client, Trader);
        await TalkAsync(client, Trader, (int)DialogueAction.Trade);
        Assert.True(await client.PumpUntilAsync(() => GotScript(client, "GoodsInfo"), Wait), "no GoodsInfo");
        int slots = client.World.View(ViewId.TradeGoods)!.Items.Count;
        string info;
        lock (_scripts[client]) info = _scripts[client].Last(s => s.Command == "GoodsInfo").Text;
        int[] marks = info.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(2).Select(int.Parse).ToArray();
        _output.WriteLine(info);
        Assert.Equal(slots, marks.Length);
        Assert.All(marks, mark => Assert.True(mark > 0, info));
    }

    // 8 + 12 + 13. Dialogue options without the "|" prefix; CloseMenu on another talk, on Goodbye and before a scene change.
    [ClientInstallFact]
    public async Task Dialogue_options_are_plain_and_menus_close_on_talk_goodbye_and_scene_change()
    {
        using GameClient client = await JoinAsync("itaudmenu");
        await GoAsync(client, 1024001);
        ClearRaw(client);
        await TalkAsync(client, Blacksmith);
        byte[] dialogue = Raw(client).Last(m => m.Id == ServerMsg.NpcDialogue).Body;
        List<(int Type, int Number, string Text)> entries = DialogueWire(dialogue);
        Assert.Contains(entries, e => e.Type == (int)DialogueEntry.PlainOption);
        Assert.DoesNotContain(entries, e => e.Type == (int)DialogueEntry.Option);
        Assert.DoesNotContain(entries, e => e.Text.StartsWith('|'));

        // The shop stays open; talking to someone else closes the menu and the shelves first.
        await TalkAsync(client, Blacksmith, (int)DialogueAction.Trade);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.ShopEquip) != null, Wait), "no shop");
        ClearRaw(client);
        await TalkAsync(client, Trader);
        List<(ServerMsg Id, byte[] Body)> raw = Raw(client);
        int close = raw.FindIndex(m => m.Id == ServerMsg.Script && ServerMessages.Script(m.Body).Command == "CloseMenu");
        int next = raw.FindIndex(m => m.Id == ServerMsg.NpcDialogue);
        Assert.True(close >= 0 && close < next, "no CloseMenu before the next dialogue");
        Assert.Null(client.World.View(ViewId.ShopEquip));

        // Goodbye closes the menu.
        ClearRaw(client);
        client.ChooseOption(Trader, DialogueAction.Bye);
        Assert.True(await client.PumpUntilAsync(() => GotScript(client, "CloseMenu"), Wait), "Goodbye does not close the menu");

        // A scene change closes an open menu before 0x04 LeaveScene (the beta drops all but 0x03 after it).
        await TalkAsync(client, Blacksmith);
        await TalkAsync(client, Blacksmith, (int)DialogueAction.Trade);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.ShopEquip) != null, Wait), "no shop");
        ClearRaw(client);
        await GoAsync(client, 1024002);
        raw = Raw(client);
        close = raw.FindIndex(m => m.Id == ServerMsg.Script && ServerMessages.Script(m.Body).Command == "CloseMenu");
        int leave = raw.FindIndex(m => m.Id == ServerMsg.LeaveScene);
        int delete = raw.FindIndex(m => m.Id == ServerMsg.ViewDelete);
        Assert.True(close >= 0 && close < leave && delete < leave, "the menu is not closed before LeaveScene");
    }

    // 10. Character creation: city descriptions, and faces of the selected archetype and sex only.
    [ClientInstallFact]
    public async Task Creation_tables_filter_faces_by_archetype_and_sex_and_carry_city_descriptions()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itaudcreate", Password = "secret" });
        await client.ConnectAsync();
        await client.LoginAsync();
        CreateInfoMessage info = await client.RequestCreateInfoAsync();

        // Login.dll offers a face when its (group byte, sex byte) equals the role's. Four roles as scenes/Login.ini Role0-3:
        // the man / woman rig (3001001 / 3001002) in each skin group; even faces and bodies are the female ones.
        Assert.Equal(4, info.Roles.Count);
        Assert.Equal(4, info.Roles.Select(role => role.Sex).Distinct().Count());
        foreach (IdSex role in info.Roles)
        {
            bool female = (role.Sex & 0xff) == 1;
            Assert.Equal(female ? 3001002 : 3001001, role.Id);
            List<int> faces = info.Faces.Where(face => face.Sex == role.Sex).Select(face => face.Id).ToList();
            Assert.NotEmpty(faces);
            Assert.All(faces, face => Assert.Equal(female ? 0 : 1, face % 2));
            Assert.Single(faces.Select(face => face / 1000).Distinct());
            List<int> bodies = info.Bodies.Where(body => body.Sex == role.Sex).Select(body => body.Id).ToList();
            Assert.NotEmpty(bodies);
            Assert.All(bodies, body => Assert.Equal(female ? 0 : 1, body % 2));
            // Cities are listed for the role's group, each with its city.ini description key (name key + 1).
            List<IdSex> cities = info.Cities.Where(city => city.Sex >> 24 == role.Sex >> 24).ToList();
            Assert.Equal(Data.Creation.Cities.Count, cities.Count);
            Assert.All(cities, city => Assert.Equal(city.Id + 1, city.Sex & 0xff));
        }
        Assert.NotEqual(info.Roles[0].Sex, info.Roles[1].Sex);

        string cityIni = File.ReadAllText(Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "window", "city.ini"), Encoding.Latin1);
        foreach (int city in Data.Creation.Cities)
            Assert.Contains($"\n{city + 1}=", cityIni.Replace("\r", ""));

        CharacterListMessage list = await client.CreateCharacterAsync(new CharacterCreation { Name = "Itaudcreate", RoleIndex = 1, FaceIndex = 0, CityIndex = 10 + 5 });
        CharacterSlotInfo created = list.Slots.First(s => s?.Name == "Itaudcreate")!;
        // role 1 = woman rig, first skin group: a female head and dress of 3101 / 3401 (face index 0 is a male head, replaced)
        Assert.Equal(3001002, created.Role);
        Assert.Equal(3101002, created.Face);
        Assert.Equal(3401002, created.Body);
    }

    // 11. /go: the scene state always names the city, so the HUD does not keep the previous scene's.
    [ClientInstallFact]
    public async Task Scene_state_names_the_city_after_go_and_on_the_ocean()
    {
        using GameClient client = await JoinAsync("itaudcity");
        await GoAsync(client, 1024002);
        string athens = Data.CityKeyOf(1024002);
        Assert.Equal(athens, client.World.SceneText("CityName"));
        await GoAsync(client, 1024999);
        Assert.Equal(athens, client.World.SceneText("CityName"));
        int genoa = 1018001;
        await GoAsync(client, genoa);
        Assert.NotEqual(athens, client.World.SceneText("CityName"));
        Assert.StartsWith("IDName", client.World.SceneText("CityName"));
        ClearRaw(client);
        await GoAsync(client, 1000001, ship: true);
        // the scene state can follow the arrival by more than GoAsync's 300 ms under load: wait for it
        await client.PumpUntilAsync(() => client.World.SceneText("CityName") == "", Wait);
        Assert.Equal("", client.World.SceneText("CityName"));
    }

    // 14. A chat line that starts with a command word is said, not rejected as a broken command.
    [ClientInstallFact]
    public async Task Chat_starting_with_a_command_word_is_said()
    {
        using GameClient speaker = await JoinAsync("itaudsay1");
        using GameClient listener = await JoinAsync("itaudsay2");
        await GoAsync(speaker, 1024002);
        await GoAsync(listener, 1024002);
        var heard = new List<string>();
        listener.ChatReceived += line => heard.Add(line.Text);
        const string Line = "Buy low in one port, sell high in the next.";
        speaker.Say(Line);
        Assert.True(await listener.PumpUntilAsync(() => heard.Contains(Line), Wait), "the line was not said");
        await Pump(speaker, 300);
        await using var stream = new FileStream(_fixture.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        Assert.DoesNotContain("MISSING command 'Buy low", await reader.ReadToEndAsync());
    }

    // 15. /give works (the published build is refreshed with the server).
    [ClientInstallFact]
    public async Task Give_command_adds_items()
    {
        using GameClient client = await JoinAsync("itaudgive");
        var notices = new List<string>();
        client.SystemMessageReceived += message => notices.Add(message.Text);
        Assert.True(await client.PumpUntilAsync(() => Carried(client, Provisions) > 0, Wait), "no starter provisions");
        int before = Carried(client, Provisions);
        client.Say($"/give {Provisions} 7");
        bool given = await client.PumpUntilAsync(() => Carried(client, Provisions) == before + 7, Wait);
        _output.WriteLine($"before {before}, now {Carried(client, Provisions)}; " + string.Join(" | ", notices));
        Assert.True(given, "/give did not add the items");
    }
}

/// <summary>SelectState values the tests expect (mirrors ClientSession).</summary>
internal static class ClientSessionConstants
{
    public const int Hostile = VoyageCentury.Core.Sessions.ClientSession.HostileSelectState;
    public const int SeaHostile = VoyageCentury.Core.Sessions.ClientSession.SeaHostileSelectState;
    public const int Talk = VoyageCentury.Core.Sessions.ClientSession.NpcSelectState;
}
