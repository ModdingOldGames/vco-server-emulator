using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The F1-F12 bar's separate land and sea layouts (user request 2026-12-17, ClientSession.Hotbar) and a player bug report
/// (2026-12-17: "Shortcuts are not populated automatically with the defaults ... When I go to the sea it also stays with my
/// land shortcuts ... sometimes I click the up or down arrow ... it won't move"): defaults on new bars, the swap in every kind
/// of sea scene, a page per bar, newly learned stunts placed once on their bar, the split of older saves, persistence.
/// </summary>
[Collection("server")]
public sealed class HotbarLandSeaTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int AthensSuburb = 1024999;
    private const int AthensOffshore = 1024003;
    private const int HighSeas = 1000001;
    private const int Command = ClientSession.CommandShortcutKind;
    private const int Skill = ClientSession.SkillShortcutKind;
    private readonly ServerFixture _fixture;

    public HotbarLandSeaTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && Find(account) != null, Wait), "not in the world");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(string account, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Find(account)!);
    }

    /// <summary>Cod 2026-12-24 UI-07: an icon put on a used cell must not delete the one that lies there.</summary>
    [ClientInstallFact]
    public async Task An_icon_on_a_used_cell_never_deletes_the_other()
    {
        using GameClient client = await JoinAsync("hbswap");
        OnServer("hbswap", s =>
        {
            s.Character.Shortcuts.Clear();
            for (int cell = 0; cell < 3; cell++) s.Character.Shortcuts[cell] = new ShortcutEntry { Kind = 3, Name = "Item" + cell };
            s.SendShortcuts();
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Bar(client).Count == 3, Wait), Show(client));

        // onto a used cell: the two change places; onto an empty one (another page): it moves
        client.Command("MoveShortcut 0 2");
        Assert.True(await client.PumpUntilAsync(() => Bar(client).GetValueOrDefault(2) == "Item0", Wait), Show(client));
        Assert.Equal("Item2", Bar(client)[0]);
        client.Command("MoveShortcut 0 30");
        Assert.True(await client.PumpUntilAsync(() => Bar(client).GetValueOrDefault(30) == "Item2", Wait), Show(client));
        Assert.Equal(3, Bar(client).Count);
        // an empty source, its own cell, cells that do not exist: nothing is lost
        foreach (string odd in new[] { "MoveShortcut 5 1", "MoveShortcut 1 1", "MoveShortcut 1 48", "MoveShortcut 1 -1" }) client.Command(odd);

        // a new icon from a window: the old one goes to the first free cell of that page
        client.Command("AddShortcut 1 3 New");
        Assert.True(await client.PumpUntilAsync(() => Bar(client).GetValueOrDefault(1) == "New", Wait), Show(client));
        Assert.Equal("Item1", Bar(client)[0]);
        Assert.Equal(4, Bar(client).Count);

        // a full bar takes nothing over another icon
        OnServer("hbswap", s =>
        {
            for (int cell = 0; cell < ClientSession.HotbarCells; cell++) s.Character.Shortcuts.TryAdd(cell, new ShortcutEntry { Kind = 3, Name = "Fill" + cell });
            s.SendShortcuts();
            return 0;
        });
        client.Command("AddShortcut 1 3 Newer");
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(0.5));
        Assert.Equal("New", Bar(client)[1]);
        Assert.Equal(ClientSession.HotbarCells, Bar(client).Count);
    }

    /// <summary>Player report 2026-12-28: a potion used up showed a strange token on the bar. The table tells its picture, also when none is in the bag.</summary>
    [ClientInstallFact]
    public async Task A_used_up_potion_keeps_its_picture_on_the_bar()
    {
        using GameClient client = await JoinAsync("hbpicture");
        const string Potion = "IDName00003637"; // Low-level Healing Potion
        OnServer("hbpicture", s =>
        {
            s.Character.Shortcuts.Clear();
            s.Character.Shortcuts[0] = new ShortcutEntry { Kind = ViewId.BagItems, Name = Potion };
            s.Character.Shortcuts[1] = new ShortcutEntry { Kind = Command, Name = "IDName00006520" };
            s.SendShortcuts();
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Bar(client).Count == 2, Wait), Show(client));
        ClientTable table = client.World.Table("Shortcut")!;
        int name = table.ColumnIndex("Name"), photo = table.ColumnIndex("Photo");
        Assert.True(photo >= 0);
        Assert.Equal(ClientSession.PictureOf(_fixture.Server!.Context.Data, Potion), Convert.ToInt32(table.Rows.Single(row => Equals(row[name], Potion))[photo]));
        Assert.NotEqual(0, ClientSession.PictureOf(_fixture.Server!.Context.Data, Potion));
        Assert.Equal(0, Convert.ToInt32(table.Rows.Single(row => !Equals(row[name], Potion))[photo]));
    }

    /// <summary>The client's Shortcut table as cell -> name.</summary>
    private static Dictionary<int, string> Bar(GameClient client)
    {
        ClientTable? table = client.World.Table("Shortcut");
        if (table == null) return [];
        int index = table.ColumnIndex("Index"), name = table.ColumnIndex("Name");
        return table.Rows.ToDictionary(row => Convert.ToInt32(row[index]), row => Convert.ToString(row[name]) ?? "");
    }

    private static int Page(GameClient client) => client.World.Self.Properties.TryGetValue("ShortcutPage", out object? page) ? Convert.ToInt32(page) : -1;

    private static string Show(GameClient client) => string.Join(",", Bar(client).OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value)) + " page " + Page(client);

    [Fact]
    public void Each_shortcut_has_its_bar_by_the_070_data()
    {
        // stunts by their 0.70 scenes
        Assert.Equal((true, false), ClientSession.StuntPlaces("US_SWORD1"));
        Assert.Equal((false, true), ClientSession.StuntPlaces("US_ATTACK"));
        Assert.Equal((false, true), ClientSession.StuntPlaces("US_SPEEDUP"));
        Assert.Equal((true, false), ClientSession.StuntPlaces("US_FOUNDRY3")); // workshop + land
        Assert.Equal((false, false), ClientSession.StuntPlaces("US_SWORD2")); // passive
        // Command window functions by fun.ini (.Sea / .All / neither)
        Assert.Equal((false, true), ClientSession.ShortcutPlaces(Command, ClientSession.SeaAttackFunction));
        Assert.Equal((false, true), ClientSession.ShortcutPlaces(Command, ClientSession.AutoCannonFunction));
        Assert.Equal((true, false), ClientSession.ShortcutPlaces(Command, ClientSession.LandAttackFunction));
        Assert.Equal((true, false), ClientSession.ShortcutPlaces(Command, ClientSession.RestFunction));
        Assert.Equal((true, true), ClientSession.ShortcutPlaces(Command, ClientSession.PickUpFunction));
        Assert.Equal((true, true), ClientSession.ShortcutPlaces(Command, "IDName00006520"));
        // emotes ashore, items everywhere
        Assert.Equal((true, false), ClientSession.ShortcutPlaces(ClientSession.EmoteShortcutKind, "Wave"));
        Assert.Equal((true, true), ClientSession.ShortcutPlaces(3, "IDName00006828"));
    }

    [Fact]
    public void The_two_bars_and_their_pages_survive_a_save_and_load()
    {
        string path = TestFolders.New("hotbar", ".json");
        try
        {
            var record = new CharacterRecord { Name = "Persist", ShortcutPage = 2, SeaShortcutPage = 3, HotbarVersion = 1 };
            record.Shortcuts[13] = new ShortcutEntry { Kind = Skill, Name = "US_SWORD1" };
            record.SeaShortcuts = new() { [0] = new ShortcutEntry { Kind = Command, Name = ClientSession.SeaAttackFunction } };
            record.ShortcutsOffered.Add("S:US_ATTACK");
            var backend = new JsonAccountBackend(path);
            backend.Save(new() { ["persist"] = new AccountRecord { Characters = [record] } });
            CharacterRecord loaded = backend.Load()["persist"].Characters[0];
            Assert.Equal("US_SWORD1", loaded.Shortcuts[13].Name);
            Assert.Equal(ClientSession.SeaAttackFunction, loaded.SeaShortcuts![0].Name);
            Assert.Equal((2, 3, 1), (loaded.ShortcutPage, loaded.SeaShortcutPage, loaded.HotbarVersion));
            Assert.Contains("S:US_ATTACK", loaded.ShortcutsOffered);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [ClientInstallFact]
    public async Task A_new_character_gets_default_land_and_sea_bars_that_swap_in_every_sea_scene_with_a_page_each()
    {
        using GameClient client = await JoinAsync("hbdefaults");
        OnServer("hbdefaults", s => { s.EnterScene(AthensSuburb); return 0; });
        // ashore: F1 attack, F2 rest
        Assert.True(await client.PumpUntilAsync(() => Bar(client).GetValueOrDefault(0) == ClientSession.LandAttackFunction, Wait), Show(client));
        Assert.Equal(ClientSession.RestFunction, Bar(client)[1]);
        Assert.Equal(0, Page(client));
        client.SetShortcutPage(2);
        Assert.True(await client.PumpUntilAsync(() => Page(client) == 2, Wait), Show(client));

        // offshore, the high seas: the sea bar (F1 sea attack, F11 Auto fire, F12 Pick Up) on its own page 0
        foreach (int scene in new[] { AthensOffshore, HighSeas })
        {
            OnServer("hbdefaults", s => { s.ForceLand = false; s.EnterScene(scene); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && Bar(client).GetValueOrDefault(0) == ClientSession.SeaAttackFunction, Wait),
                scene + ": " + Show(client));
            Assert.Equal(ClientSession.AutoCannonFunction, Bar(client)[10]);
            Assert.Equal(ClientSession.PickUpFunction, Bar(client)[11]);
            Assert.Equal(ClientSession.LayMineFunction, Bar(client)[ClientSession.LayMineSlot]);
            Assert.DoesNotContain(ClientSession.LandAttackFunction, Bar(client).Values);
            Assert.True(await client.PumpUntilAsync(() => Page(client) is 0 or 3, Wait), Show(client));
            client.SetShortcutPage(3);
            Assert.True(await client.PumpUntilAsync(() => Page(client) == 3, Wait), Show(client));
        }
        // the sea pages turn through all four, both ways
        foreach (int page in new[] { 0, 1, 2, 3, 2, 1, 0 })
        {
            client.SetShortcutPage(page);
            Assert.True(await client.PumpUntilAsync(() => Page(client) == page, Wait), Show(client));
        }
        Assert.Equal(-1, OnServer("hbdefaults", s => { s.SetShortcutPage(4); return s.Character.SeaShortcutPage == 4 ? 4 : -1; }));

        // ashore again: the land bar on the land page it was left on
        OnServer("hbdefaults", s => { s.EnterScene(AthensSuburb); return 0; });
        Assert.True(await client.PumpUntilAsync(() => Bar(client).GetValueOrDefault(0) == ClientSession.LandAttackFunction && Page(client) == 2, Wait), Show(client));
        OnServer("hbdefaults", s =>
        {
            Assert.Equal((2, 0), (s.Character.ShortcutPage, s.Character.SeaShortcutPage));
            Assert.Equal(ClientSession.HotbarLayoutVersion, s.Character.HotbarVersion);
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task Learned_stunts_go_to_the_first_free_cell_of_their_own_bar_once_and_removals_stick()
    {
        using GameClient client = await JoinAsync("hblearn");
        OnServer("hblearn", s =>
        {
            s.EnterScene(AthensSuburb);
            s.GrantSkill("SKILL_SWORD", 30);
            s.GrantSkill("SKILL_NAVIGATE", 30);
            return 0;
        });
        // a land stunt: the land bar's first free cell (F4, after the three defaults), not the sea bar
        OnServer("hblearn", s => { s.GmStunt("US_SWORD1", 1); return 0; });
        Assert.True(await client.PumpUntilAsync(() => Bar(client).GetValueOrDefault(3) == "US_SWORD1", Wait), Show(client));
        // a sea stunt learned ashore goes to the sea bar only; a passive goes nowhere
        OnServer("hblearn", s => { s.GmStunt("US_ATTACK", 1); s.GmStunt("US_SWORD2", 1); return 0; });
        OnServer("hblearn", s =>
        {
            Assert.DoesNotContain(s.Character.Shortcuts.Values, e => e.Name is "US_ATTACK" or "US_SWORD2");
            Assert.Equal("US_ATTACK", s.Character.SeaShortcuts![1].Name); // F1 sea attack, then the first free cell
            Assert.DoesNotContain(s.Character.SeaShortcuts.Values, e => e.Name is "US_SWORD1" or "US_SWORD2");
            return 0;
        });

        // removed by the player: a level-up does not put it back
        client.Command("RemoveShortcut 3"); // rows: 0 attack, 1 rest, 2 Swift Stride, 3 US_SWORD1
        Assert.True(await client.PumpUntilAsync(() => !Bar(client).ContainsValue("US_SWORD1"), Wait), Show(client));
        OnServer("hblearn", s => { s.GmStunt("US_SWORD1", 2); return 0; });
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(0.5));
        Assert.DoesNotContain("US_SWORD1", Bar(client).Values);

        // never over another shortcut: page 1 full of the player's own, the next stunt goes to page 2 (cell 12)
        OnServer("hblearn", s =>
        {
            for (int cell = 0; cell < 12; cell++)
                if (!s.Character.Shortcuts.ContainsKey(cell)) s.Character.Shortcuts[cell] = new ShortcutEntry { Kind = 3, Name = "IDName00000001" };
            s.GmStunt("US_SWORD3", 1);
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Bar(client).GetValueOrDefault(12) == "US_SWORD3", Wait), Show(client));
        Assert.Equal(ClientSession.LandAttackFunction, Bar(client)[0]);

        // at sea the sea stunt is there, the land ones are not
        OnServer("hblearn", s => { s.ForceLand = false; s.EnterScene(AthensOffshore); return 0; });
        Assert.True(await client.PumpUntilAsync(() => Bar(client).GetValueOrDefault(1) == "US_ATTACK", Wait), Show(client));
        Assert.DoesNotContain("US_SWORD3", Bar(client).Values);
        // editing the sea bar leaves the land bar alone
        client.Command("AddShortcut 5 101 IDName00006826");
        Assert.True(await client.PumpUntilAsync(() => Bar(client).GetValueOrDefault(5) == "IDName00006826", Wait), Show(client));
        OnServer("hblearn", s =>
        {
            Assert.DoesNotContain(s.Character.Shortcuts.Values, e => e.Name == "IDName00006826");
            Assert.Equal("US_SWORD3", s.Character.Shortcuts[12].Name);
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task An_older_single_bar_is_split_into_land_and_sea_bars_once()
    {
        using GameClient client = await JoinAsync("hbmigrate");
        OnServer("hbmigrate", s =>
        {
            CharacterRecord c = s.Character;
            c.HotbarVersion = 0;
            c.SeaTogglesOnBar = false;
            c.ShortcutsOffered.Clear();
            c.SeaShortcuts = null;
            c.Shortcuts.Clear();
            c.Shortcuts[0] = new ShortcutEntry { Kind = Skill, Name = "US_SWORD1" };
            c.Shortcuts[1] = new ShortcutEntry { Kind = Skill, Name = "US_ATTACK" };
            c.Shortcuts[2] = new ShortcutEntry { Kind = 3, Name = "IDName00000001" };
            c.Shortcuts[3] = new ShortcutEntry { Kind = Command, Name = "IDName00006520" };
            c.Shortcuts[4] = new ShortcutEntry { Kind = Command, Name = ClientSession.RestFunction };
            c.Shortcuts[5] = new ShortcutEntry { Kind = ClientSession.EmoteShortcutKind, Name = "Wave" };
            c.UniqueSkills.RemoveAll(u => u.Key is "US_SWORD3" or "US_CHASE");
            c.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_SWORD3", Level = 1 }); // learned, not on the bar: maybe removed
            c.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_CHASE", Level = 1 }); // a sea stunt for the new sea bar
            s.EnsureHotbars();
            Assert.Equal(ClientSession.HotbarLayoutVersion, c.HotbarVersion);
            // land: everything but the sea-only stunt; no defaults on a bar the player had set up; US_SWORD3 not put back
            Assert.Equal(["0=US_SWORD1", "2=IDName00000001", "3=IDName00006520", "4=" + ClientSession.RestFunction, "5=Wave"],
                c.Shortcuts.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value.Name).ToList());
            // sea: the sea stunt kept in its cell, the shared entries copied, the sea defaults and the learned sea stunt added
            Dictionary<int, ShortcutEntry> sea = c.SeaShortcuts!;
            Assert.Equal("US_ATTACK", sea[1].Name);
            Assert.Equal("IDName00000001", sea[2].Name);
            Assert.Equal("IDName00006520", sea[3].Name);
            Assert.Equal(ClientSession.SeaAttackFunction, sea[0].Name);
            Assert.Equal(ClientSession.AutoCannonFunction, sea[10].Name);
            Assert.Equal(ClientSession.PickUpFunction, sea[11].Name);
            Assert.Contains(sea.Values, e => e.Name == "US_CHASE");
            Assert.DoesNotContain(sea.Values, e => e.Name is "US_SWORD1" or "Wave" or ClientSession.RestFunction);
            // once only
            c.Shortcuts.Remove(0);
            s.EnsureHotbars();
            Assert.False(c.Shortcuts.ContainsKey(0));
            return 0;
        });
    }

    /// <summary>"Lay mine" (BBO-derived addition, ClientSession.LayMineFunction): F10 on a new sea bar, never on the land bar,
    /// offered once to an older character when a mine is loaded (at login or when fitted), never over the player's own
    /// entries, not put back after he took it off.</summary>
    [ClientInstallFact]
    public async Task Lay_mine_sits_on_the_sea_bar_only_is_offered_once_and_never_over_the_players_own()
    {
        const string Mechanical = "IDName00004817";
        const string LayMine = ClientSession.LayMineFunction;
        using GameClient client = await JoinAsync("hbmine");
        OnServer("hbmine", s =>
        {
            Assert.Equal((false, true), ClientSession.ShortcutPlaces(Command, LayMine));
            Assert.Equal(LayMine, s.Character.SeaShortcuts![ClientSession.LayMineSlot].Name);
            Assert.DoesNotContain(s.Character.Shortcuts.Values, e => e.Name == LayMine);
            s.EnterScene(AthensSuburb);
            return 0;
        });
        // the land bar never takes it: dropped there it goes to the sea bar (Cod 2026-12-24), here to the cell asked for
        Assert.True(await client.PumpUntilAsync(() => Bar(client).GetValueOrDefault(0) == ClientSession.LandAttackFunction, Wait), Show(client));
        OnServer("hbmine", s => s.Character.SeaShortcuts!.Remove(ClientSession.LayMineSlot));
        client.Command("AddShortcut 6 101 " + LayMine);
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(0.5));
        Assert.DoesNotContain(LayMine, Bar(client).Values);
        OnServer("hbmine", s =>
        {
            Assert.DoesNotContain(s.Character.Shortcuts.Values, e => e.Name == LayMine);
            Assert.Equal(LayMine, s.Character.SeaShortcuts![6].Name);
            return 0;
        });
        // again: it is there already, no second one
        client.Command("AddShortcut 7 101 " + LayMine);
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(0.5));
        Assert.Equal(1, OnServer("hbmine", s => s.Character.SeaShortcuts!.Values.Count(e => e.Name == LayMine)));

        OnServer("hbmine", s =>
        {
            // an existing character (layout 1) with a set-up sea bar, F10 taken by his own entry and no mine: nothing yet
            CharacterRecord c = s.Character;
            c.HotbarVersion = 1;
            c.ShortcutsOffered.Remove("S:" + LayMine);
            c.SeaShortcuts = new()
            {
                [0] = new ShortcutEntry { Kind = Command, Name = ClientSession.SeaAttackFunction },
                [ClientSession.LayMineSlot] = new ShortcutEntry { Kind = 3, Name = "IDName00000001" },
            };
            c.ShipMine = null;
            s.EnsureHotbars();
            Assert.Equal(ClientSession.HotbarLayoutVersion, c.HotbarVersion);
            Assert.DoesNotContain(c.SeaShortcuts.Values, e => e.Name == LayMine);
            // mines fitted in port: the first free cell, his F10 entry kept
            Assert.True(s.GiveItem(Mechanical, 2));
            Assert.True(s.FitShipArm(ViewId.BagItems, s.Items.First(p => p.Value.Name == Mechanical).Key));
            Assert.Equal(2, c.ShipMine?.Amount);
            Assert.Equal(LayMine, c.SeaShortcuts[1].Name);
            Assert.Equal("IDName00000001", c.SeaShortcuts[ClientSession.LayMineSlot].Name);
            // taken off by the player: more mines do not put it back
            c.SeaShortcuts.Remove(1);
            Assert.True(s.GiveItem(Mechanical, 1));
            Assert.True(s.FitShipArm(ViewId.BagItems, s.Items.First(p => p.Value.Name == Mechanical).Key));
            Assert.DoesNotContain(c.SeaShortcuts.Values, e => e.Name == LayMine);
            // a mine already loaded when an older save logs in: offered at once
            c.HotbarVersion = 1;
            c.ShortcutsOffered.Remove("S:" + LayMine);
            s.EnsureHotbars();
            Assert.Equal(LayMine, c.SeaShortcuts[1].Name);
            s.ForceLand = false;
            s.EnterScene(AthensOffshore);
            return 0;
        });
        // at sea the client's bar holds it
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == AthensOffshore && Bar(client).GetValueOrDefault(1) == LayMine, Wait), Show(client));
    }
}
