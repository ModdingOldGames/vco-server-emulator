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
/// The emulator bugs of the third original-client audit (docs/original-client-reference.md section 34). Each test checks
/// what the beta client showed it needs.
/// </summary>
[Collection("server")]
public sealed class OriginalClientAudit3Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();
    private readonly Dictionary<GameClient, List<ScriptMessage>> _scripts = new();

    public OriginalClientAudit3Tests(ServerFixture fixture, ITestOutputHelper output)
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

    private static bool IsTable(ServerMsg id, byte[] body, ServerMsg kind, string name)
        => id == kind && body.Length > 2 && Encoding.Latin1.GetString(body, 2, Math.Min(16, body.Length - 2)).TrimEnd('\0').StartsWith(name, StringComparison.Ordinal);

    private async Task OpenTutorAsync(GameClient client)
    {
        await GoAsync(client, 1024001);
        var tutor = Data.Npcs[100];
        await TeleportAsync(client, tutor.X + 2f, tutor.Z);
        client.Interact(tutor.Id);
        await Pump(client);
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await Pump(client);
    }

    // Finishing a craft: the beta prints the MakingItemOK token verbatim ("IDName00003858 Assembly succeed!" in audit 3), so
    // the token is the product's display name with 0x03 for spaces.
    [ClientInstallFact]
    public async Task Finished_craft_names_the_product_by_its_display_name()
    {
        using GameClient client = await JoinAsync("ita3craft");
        client.Say("/money 200000");
        await OpenTutorAsync(client);
        client.Command("Skill 1 SKILL_PLANTING");
        await Pump(client);
        client.Say("/exp SKILL_PLANTING 60000");
        await Pump(client);
        client.Command("Skill 1 SKILL_SEWING");
        Assert.True(await client.PumpUntilAsync(() => Session(client).SkillLevel("SKILL_SEWING") > 0, Wait), "sewing not learnt");
        RecipeDefinition recipe;
        lock (World.Sync)
        {
            ClientSession session = Session(client);
            recipe = RecipeBook.For(_fixture.Server!.Settings).ByName.Values.Where(r => r.Category == "SKILL_SEWING" && r.SkillLevel <= 1).OrderBy(r => r.Name, StringComparer.Ordinal).First();
            foreach (RecipeIngredient ingredient in recipe.Ingredients) session.GiveItem(ingredient.Name, ingredient.Amount * 3);
        }
        string product = Data.NameOf(recipe.Name).Trim();
        await Pump(client);
        // a sewn article needs the sewing kit in hand (the tutor gives the Inferior one): docs/audit-crafting.md
        int kit = client.World.View(ViewId.BagEquip)?.Items.FirstOrDefault(p => p.Value.TryGetValue("Name", out object? n) && Equals(n, "IDName00003703")).Key ?? 0;
        if (kit != 0) client.UseItem(ViewId.BagEquip, kit);
        await Pump(client);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            client.Command("MakingItem " + recipe.Name);
            if (await client.PumpUntilAsync(() => Scripts(client).Any(s => s.Text.StartsWith("MakingItemOK", StringComparison.Ordinal)), TimeSpan.FromSeconds(recipe.Seconds + 4)))
                break;
        }
        ScriptMessage? done = Scripts(client).LastOrDefault(s => s.Text.StartsWith("MakingItem", StringComparison.Ordinal) && !s.Text.StartsWith("MakingItemTimer", StringComparison.Ordinal));
        Assert.NotNull(done);
        _output.WriteLine(done!.Text.Replace('\u0003', '_'));
        Assert.DoesNotContain("IDName", done.Text);
        Assert.EndsWith(product.Replace(' ', '\u0003'), done.Text);

        // The needs of a recipe whose material is named "Level 1 ..." do not repeat the level the format already prints.
        client.Command("QMI IDName00003858");
        ScriptMessage? needs = null;
        Assert.True(await client.PumpUntilAsync(() => (needs = Scripts(client).LastOrDefault(s => s.Text.StartsWith("MIRes", StringComparison.Ordinal))) != null, Wait), "no MIRes");
        _output.WriteLine(needs!.Text.Replace('\u0003', '_'));
        Assert.DoesNotContain("Level\u00031\u0003Cloth", needs.Text);
        Assert.Contains("\u0003Cloth", needs.Text);
    }

    // Booth purchase list: "Check" resolves a typed name even when several keys share it (namelist.idres has two "Linen").
    [ClientInstallFact]
    public async Task Booth_purchase_check_resolves_a_name_shared_by_several_keys()
    {
        using GameClient client = await JoinAsync("ita3wanted");
        await GoAsync(client, 1024002);
        client.Command("CheckStallBuy 1 Linen");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ClientSession.StallView)?.Items.Count == 1, Wait),
            "Linen was not taken on the purchase list");
        Assert.False(Heard(client, "There is no article"));
        Assert.Equal(ClientSession.StallBuyEntry, Convert.ToInt32(client.World.View(ClientSession.StallView)!.Items.Values.First()["SelectState"]));
    }

    // Shipyard: rams and grappling hooks carry ShowPrice, the tooltip's "Unit Price" line (cannons had it, they did not).
    [ClientInstallFact]
    public async Task Shipyard_rams_and_hooks_show_their_price()
    {
        using GameClient client = await JoinAsync("ita3arms");
        await GoAsync(client, 1024002);
        client.Say("/talk 121");
        await Pump(client);
        lock (World.Sync) Session(client).OpenShipyard();
        Assert.True(await client.PumpUntilAsync(() => client.World.View(18)?.Items.Values.Any(i => ClientSession.IsShipArm(Convert.ToString(i["Name"])!)) == true, Wait),
            "the shipyard sells no rams or hooks");
        foreach (var item in client.World.View(18)!.Items.Values.Where(i => ClientSession.IsShipArm(Convert.ToString(i["Name"])!)))
        {
            Assert.True(item.ContainsKey("ShowPrice"), $"{item["Name"]} has no ShowPrice");
            Assert.True(Convert.ToInt32(item["ShowPrice"]) > 0);
        }
    }

    // Skill Tutor: the dialogue window is closed before the Learn skills window opens (it stayed on top and covered the tabs).
    [ClientInstallFact]
    public async Task Skill_tutor_closes_the_dialogue_before_showing_the_lessons()
    {
        using GameClient client = await JoinAsync("ita3tutor");
        client.Say("/money 100000");
        await OpenTutorAsync(client);
        List<string> texts = Scripts(client).Select(s => s.Text).ToList();
        int close = texts.FindLastIndex(t => t == "CloseMenu");
        int show = texts.FindLastIndex(t => t == "ShowSkillTeacher");
        Assert.True(show >= 0, "no ShowSkillTeacher");
        Assert.True(close >= 0 && close < show, "CloseMenu does not precede ShowSkillTeacher");
        // The tutor is still the one being talked to (special-skill lessons are capped by him).
        client.Command("Skill 1 SKILL_MINING");
        Assert.True(await client.PumpUntilAsync(() => Session(client).SkillLevel("SKILL_MINING") > 0, Wait), "the lesson after the window opened failed");
    }

    // Command window: the skill tables follow every scene load (the On Land row came out wrong after scene changes until
    // the Skill table arrived again), and the MakingItem table after them (the Compose window opened empty otherwise).
    [ClientInstallFact]
    public async Task Skill_tables_follow_every_scene_load()
    {
        using GameClient client = await JoinAsync("ita3rows");
        var raw = new List<(ServerMsg Id, byte[] Body)>();
        client.MessageReceived += (id, body) => { lock (raw) raw.Add((id, body)); };
        foreach (int scene in new[] { 1024001, 1024002 })
        {
            lock (raw) raw.Clear();
            client.Say("/go " + scene);
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene, Wait), $"did not reach {scene}");
            client.Send(new PacketWriter(ClientMsg.SceneLoaded).ToArray());
            Assert.True(await client.PumpUntilAsync(() => { lock (raw) return raw.Any(m => m.Id == ServerMsg.TableRows && client.World.Table("Skill") != null); }, Wait), "no skill rows");
            await Pump(client, 300);
            lock (raw)
            {
                Assert.Contains(raw, m => m.Id == ServerMsg.TableClear);
                // MakingItem is announced again after the skill rows (the Compose window needs that order).
                int making = raw.FindLastIndex(m => IsTable(m.Id, m.Body, ServerMsg.TableCreate, "MakingItem"));
                Assert.True(making >= 0, "MakingItem was not announced after the scene load");
            }
            Assert.NotEmpty(client.World.Table("Skill")!.Rows);
            Assert.NotEmpty(client.World.Table("MakingItem")!.Rows);
        }
    }

    // Sea auto fire: with the target astern (outside both firing arcs) one click turns the ship to bring a battery to bear and
    // the ship fires on its own once it bears; a sailing order of the player's own stops the steering.
    [ClientInstallFact]
    public async Task Clicking_a_ship_astern_turns_the_ship_and_fires_when_a_battery_bears()
    {
        using GameClient client = await JoinAsync("ita3arc");
        await GoAsync(client, 1024003, ship: true);
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.Values.Any(e => e.Kind == ObjectKind.SeaNpc), Wait), "no NPC ships");
        Entity pirate = client.World.Entities.Values.Where(e => e.Kind == ObjectKind.SeaNpc).OrderBy(e => e.Id).First();
        // North of the pirate, sailing north: the target is right astern, outside both firing arcs.
        await TeleportAsync(client, pirate.X, pirate.Z + 30f);
        client.MoveTo(pirate.X, pirate.Z + 300f);
        await Pump(client, 1500);
        lock (World.Sync)
        {
            ClientSession session = Session(client);
            (float sx, float sz) = session.Mover!.Now();
            double bearing = Math.Atan2(pirate.X - sx, pirate.Z - sz) * 1800.0 / Math.PI;
            _output.WriteLine($"ship at {sx:F1},{sz:F1} heading {session.Mover.HeadingNow()} bearing to pirate {bearing:F0}, pirate {pirate.X:F1},{pirate.Z:F1}");
        }
        int moves = client.World.Self.MoveCount;
        client.Interact(pirate.Id);
        bool turned = await client.PumpUntilAsync(() => Heard(client, "bring the"), Wait);
        lock (_notices[client]) foreach (string notice in _notices[client]) _output.WriteLine(notice);
        Assert.True(turned, "no turn towards a battery");
        Assert.False(Heard(client, "outside the firing arc"));
        Assert.True(client.World.Self.MoveCount > moves, "the ship did not turn");
        Assert.True(await client.PumpUntilAsync(() => Scripts(client).Any(s => s.Text.StartsWith("3Dfd", StringComparison.Ordinal) && s.SecondObjectId == pirate.Id), TimeSpan.FromSeconds(20)), "the ship never fired on its own");
        lock (World.Sync) Assert.Equal(pirate.Id, Session(client).SeaAutoFireTarget);
        _output.WriteLine($"{Scripts(client).Count(s => s.Text.StartsWith("3Dfd", StringComparison.Ordinal))} broadside(s) after one click");
    }

    // Rest: the On Land "Rest" icon sends AskSit (MISSING in audit 3); the player sits, recovers faster and stands up on a move.
    [ClientInstallFact]
    public async Task Rest_icon_sits_and_speeds_up_recovery_until_the_player_moves()
    {
        using GameClient client = await JoinAsync("ita3rest");
        await GoAsync(client, 1024002);
        var actions = new List<ActionMessage>();
        client.ActionPlayed += message => { if (message.ObjectId == ProtocolConstants.SelfObjectId) lock (actions) actions.Add(message); };
        int normal;
        lock (World.Sync)
        {
            ClientSession session = Session(client);
            session.SetHp(1);
            session.Regenerate();
            normal = session.Hp - 1;
            session.SetHp(1);
        }
        client.Command("AskSit");
        Assert.True(await client.PumpUntilAsync(() => { lock (actions) return actions.Count > 0; }, Wait), "no sit animation");
        lock (World.Sync)
        {
            ClientSession session = Session(client);
            Assert.True(session.Resting);
            session.Regenerate();
            // seated recovery runs at RestRegenerationPercent of the standing speed (BBO live: 150 %)
            Assert.Equal(1 + normal * Data.Rules.Character.RestRegenerationPercent / 100, session.Hp);
        }
        client.MoveTo(client.World.Self.X + 3f, client.World.Self.Z);
        await Pump(client, 500);
        lock (World.Sync) Assert.False(Session(client).Resting);
        Assert.False(Heard(client, "not handled"));
    }
}
