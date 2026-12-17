using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Soldier96's rc6 report (2026-12-15): the F1-F12 bar keeps a land and a sea layout that swap as the player sails off and
/// comes ashore (UI-02), passive special skills stay off the bar (SKILL-02), the Skill Tutor says what a lesson builds on
/// (SKILL-04), and a browsed stall closes / a trade is cancelled when the players walk apart (UI-03).
/// </summary>
[Collection("server")]
public sealed class HotbarAndWindowsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int AthensSuburb = 1024999;
    private readonly ServerFixture _fixture;

    public HotbarAndWindowsTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    private async Task<(GameClient Client, List<string> Scripts)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var scripts = new List<string>();
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && Find(account) != null, Wait), "not in the world");
        return (client, scripts);
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(string account, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Find(account)!);
    }

    private static List<string> ShortcutNames(GameClient client)
    {
        ClientTable? table = client.World.Table("Shortcut");
        if (table == null) return [];
        int name = table.ColumnIndex("Name");
        return table.Rows.Select(row => Convert.ToString(row[name]) ?? "").ToList();
    }

    [Fact]
    public void Passive_stunts_are_recognised_by_their_command_grid()
    {
        Assert.True(ClientSession.IsPassiveStunt("US_SWORD2"));
        Assert.True(ClientSession.IsPassiveStunt("US_HAND1"));
        Assert.False(ClientSession.IsPassiveStunt("US_SWORD1"));
        Assert.False(ClientSession.IsPassiveStunt("US_ATTACK"));
        // items, emotes and command functions are never "passive stunts"
        Assert.False(ClientSession.IsPassiveStunt("IDName00006828"));
        Assert.False(ClientSession.IsPassiveStunt("NEW_0001"));
    }

    [ClientInstallFact]
    public async Task Land_and_sea_bars_swap_with_the_scene_and_passive_skills_are_refused()
    {
        (GameClient client, List<string> unused) = await JoinAsync("hotbarsea");
        using GameClient _ = client;
        var messages = new List<string>();
        client.SystemMessageReceived += m => { lock (messages) messages.Add(m.Text); };
        OnServer("hotbarsea", s =>
        {
            s.Character.Shortcuts.Clear();
            s.Character.SeaShortcuts = null;
            // Auto fire and Pick Up are put on a new sea bar once (b947cae "Sea toggles"); this test counts its own entries
            s.Character.SeaTogglesOnBar = true;
            s.GrantSkill("SKILL_SWORD", 30);
            s.GrantSkill("SKILL_NAVIGATE", 30);
            s.Character.UniqueSkills.Clear();
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_SWORD1", Level = 1 });
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_SWORD2", Level = 1 });
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_ATTACK", Level = 1 });
            s.SendShortcuts();
            return 0;
        });
        Assert.False(OnServer("hotbarsea", s => s.AtSea));

        // a passive stunt is refused with a reason; land bar: a land stunt and a function
        client.Command("AddShortcut 0 18 US_SWORD2");
        client.Command("AddShortcut 1 18 US_SWORD1");
        // Team (fun.ini fun0 ".All"): a function for both bars (rest, fun12, is land-only since the bars split by fun.ini)
        client.Command("AddShortcut 2 101 IDName00006520");
        client.Command("AddShortcut 3 18 US_ATTACK");
        Assert.True(await client.PumpUntilAsync(() => ShortcutNames(client).Count == 3, Wait), string.Join(",", ShortcutNames(client)));
        Assert.DoesNotContain("US_SWORD2", ShortcutNames(client));
        Assert.True(await client.PumpUntilAsync(() => { lock (messages) return messages.Any(t => t.Contains("passive")); }, Wait));

        // at sea: the sea bar, seeded from the land bar without the land-only stunt; the sea-only stunt leaves the land bar
        OnServer("hotbarsea", s => { s.ForceLand = false; s.EnterScene(1000001); return 0; });
        Assert.True(await client.PumpUntilAsync(() => ShortcutNames(client).Count == 2 && !ShortcutNames(client).Contains("US_SWORD1"), Wait),
            string.Join(",", ShortcutNames(client)));
        Assert.Contains("US_ATTACK", ShortcutNames(client));
        Assert.Contains("IDName00006520", ShortcutNames(client));
        // a change at sea stays on the sea bar
        client.Command("RemoveShortcut 0"); // row 0 = slot 2, the function
        Assert.True(await client.PumpUntilAsync(() => ShortcutNames(client).Count == 1, Wait));

        // ashore again: the land bar as it was, minus the sea-only stunt
        OnServer("hotbarsea", s => { s.EnterScene(AthensSuburb); return 0; });
        Assert.True(await client.PumpUntilAsync(() => ShortcutNames(client).Contains("US_SWORD1"), Wait), string.Join(",", ShortcutNames(client)));
        Assert.Equal(["US_SWORD1", "IDName00006520"], ShortcutNames(client).Order().Reverse().ToList());
        OnServer("hotbarsea", s =>
        {
            Assert.Equal(["US_ATTACK"], s.Character.SeaShortcuts!.Values.Select(e => e.Name).ToList());
            Assert.Equal(2, s.Character.Shortcuts.Count);
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task Tutor_sends_what_each_lesson_builds_on_and_the_refusal_names_it()
    {
        (GameClient client, List<string> scripts) = await JoinAsync("tutorneeds");
        using GameClient _ = client;
        var messages = new List<string>();
        client.SystemMessageReceived += m => { lock (messages) messages.Add(m.Text); };
        OnServer("tutorneeds", s =>
        {
            NpcDefinition tutor = s.Context.Data.Npcs[100];
            if (s.Scene != tutor.Scene) s.EnterScene(tutor.Scene, new System.Numerics.Vector3(tutor.X + 2, tutor.Y, tutor.Z));
            s.TeleportTo(tutor.X + 2, tutor.Z);
            s.SetMoney(1_000_000);
            s.OpenSkillTutor();
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(t => t.StartsWith("laSkillNeed", StringComparison.Ordinal)); }, Wait));
        string needs;
        lock (scripts) needs = scripts.Last(t => t.StartsWith("laSkillNeed", StringComparison.Ordinal));
        Assert.Contains("SKILL_FOUNDRY SKILL_MINING 5", needs);
        Assert.Contains("SKILL_ALCHEMY SKILL_PLANTING 3", needs);
        Assert.DoesNotContain("SKILL_SHIPBUILDING", needs);

        OnServer("tutorneeds", s => s.TutorCommand(1, "SKILL_FOUNDRY"));
        Assert.True(await client.PumpUntilAsync(() => { lock (messages) return messages.Any(t => t.Contains("builds on") && t.Contains("Level 5")); }, Wait),
            string.Join(" | ", messages));
        // Ship-building has no requirement: learned at once
        OnServer("tutorneeds", s => s.TutorCommand(1, "SKILL_SHIPBUILDING"));
        Assert.True(OnServer("tutorneeds", s => s.SkillLevel("SKILL_SHIPBUILDING") > 0));
    }

    [ClientInstallFact]
    public async Task A_browsed_stall_closes_and_a_trade_is_cancelled_when_the_players_walk_apart()
    {
        (GameClient owner, List<string> ownerScripts) = await JoinAsync("walkowner");
        using GameClient _o = owner;
        (GameClient browser, List<string> browserScripts) = await JoinAsync("walkbrowser");
        using GameClient _b = browser;
        (float x, float z) = OnServer("walkowner", s =>
        {
            s.EnterScene(AthensSuburb);
            (float px, float pz) = s.Mover!.Now();
            Assert.True(s.GiveItem("IDName00003527", 2));
            int slot = s.Bags[ViewId.BagArticle].First(p => p.Value.Name == "IDName00003527").Key;
            s.StallSell(ViewId.BagArticle, slot, 2, 50);
            s.StartStall(0, "walk test");
            return (px, pz);
        });
        OnServer("walkbrowser", s =>
        {
            if (s.Scene != AthensSuburb) s.EnterScene(AthensSuburb);
            s.TeleportTo(x + 3, z);
            s.OnPlayerClicked(Find("walkowner")!, 0);
            Assert.True(s.BrowsingStall);
            return 0;
        });
        Assert.True(await browser.PumpUntilAsync(() => browser.World.Views.ContainsKey(ViewId.Booth), Wait), "no stall view");
        Assert.Equal(OnServer("walkowner", s => s.ObjectId),
            Convert.ToInt32(browser.World.View(ViewId.Booth)!.Properties["OwnerId"]));
        // still near: stays open for a few ticks
        await browser.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1.5));
        Assert.True(OnServer("walkbrowser", s => s.BrowsingStall));
        // walked away: closed within a tick or two
        OnServer("walkbrowser", s => { s.TeleportTo(x + ClientSession.WalkAwayRange + 20, z); return 0; });
        Assert.True(await browser.PumpUntilAsync(() => !browser.World.Views.ContainsKey(ViewId.Booth), Wait), "the stall stayed open");
        Assert.False(OnServer("walkbrowser", s => s.BrowsingStall));

        // a trade between the two, then apart: cancelled
        OnServer("walkowner", s => { s.StopStall(); return 0; });
        OnServer("walkbrowser", s =>
        {
            s.TeleportTo(x + 3, z);
            s.RequestTrade(Find("walkowner"));
            Find("walkowner")!.RequestTrade(s);
            Assert.True(s.Trading);
            return 0;
        });
        Assert.True(await browser.PumpUntilAsync(() => browser.World.View(ViewId.TradeTheirs)?.Properties.ContainsKey("PartnerId") == true, Wait), "no PartnerId");
        OnServer("walkbrowser", s => { s.TeleportTo(x + ClientSession.WalkAwayRange + 20, z); return 0; });
        Assert.True(await browser.PumpUntilAsync(() => !OnServer("walkbrowser", s => s.Trading), Wait), "the trade went on");
        Assert.False(OnServer("walkowner", s => s.Trading));
    }
}
