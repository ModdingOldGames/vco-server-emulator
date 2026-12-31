using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Data feeds of the 0.70 client's own windows (docs/systems-070.md "Window feeds (decoded)"): route windows, pet bar,
/// colony founding and development routes, one-key outfits, the auction house and captain fleets. The headless client
/// speaks 0.70 and keeps the wn_3dwnd text tables (World.TextTables) and item views (World.Views).
/// </summary>
[Collection("server")]
public sealed class Feeds070Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<ScriptMessage>> _scripts = new();
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public Feeds070Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        var scripts = new List<ScriptMessage>();
        var notices = new List<string>();
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message); };
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _scripts[client] = scripts;
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private ClientSession Session(GameClient client) => Find(client.Options.Account)!;

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Session(client));
    }

    private bool Got(GameClient client, Func<ScriptMessage, bool> match)
    {
        lock (_scripts[client]) return _scripts[client].Any(match);
    }

    private Task<bool> GetAsync(GameClient client, Func<ScriptMessage, bool> match) => client.PumpUntilAsync(() => Got(client, match), Wait);

    private Task<bool> GetAsync(GameClient client, string text) => GetAsync(client, m => m.Text == text);

    private void Forget(GameClient client)
    {
        lock (_scripts[client]) _scripts[client].Clear();
        lock (_notices[client]) _notices[client].Clear();
    }

    private async Task<bool> HearAsync(GameClient client, string fragment)
        => await client.PumpUntilAsync(() => { lock (_notices[client]) return _notices[client].Any(t => t.Contains(fragment, StringComparison.OrdinalIgnoreCase)); }, Wait);

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static TextRow? Row(GameClient client, int table, string key) => client.World.TextTables.Rows(table, 0).FirstOrDefault(r => r.Key == key);

    private void SetSkill(ClientSession session, string key, int level)
    {
        int id = Context.Data.Creation.Skills.IndexOf(key);
        if (id >= 0)
        {
            SkillEntry? entry = session.Character.Skills.FirstOrDefault(s => s.Id == id);
            if (entry == null) session.Character.Skills.Add(new SkillEntry { Id = id, Level = level });
            else entry.Level = level;
        }
        else session.Character.LearnedSkills[key] = level;
    }

    // ---------------------------------------------------------------- 1) routes and work stunts

    [Client070InstallFact]
    public async Task Reopening_profession_routes_keeps_one_Stab_and_preserves_cast_indices()
    {
        using GameClient client = await JoinAsync("stabgrid");
        string[] keys = ["US_SWORD2", "US_SWORD1", "US_BUMP"];
        OnServer(client, s =>
        {
            s.Character.UniqueSkills.Clear();
            foreach (string key in keys) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = 1 });
            s.Character.AdvancedSkills.Add("SKILL_SWORD");
            s.SendSkillState();
            return 0;
        });
        foreach (string command in new[] { "SelectWork 1", "SelectWork", "SelectWork" })
        {
            Forget(client);
            client.Command(command);
            Assert.True(await GetAsync(client, "PopSelectWorkWnd"));
            var rows = client.World.Table("UniqueSkill")!.Rows;
            Assert.Equal(keys, rows.Select(row => (string)row[0]));
            Assert.Equal(new[] { ClientSession.GridHidden, ClientSession.GridOnLand, ClientSession.GridAtSea },
                rows.Select(row => Convert.ToInt32(row[2])));
            Assert.Single(client.World.Table("SkillAdv")!.Rows, row => Equals(row[0], "SKILL_SWORD"));
        }
    }

    [Client070InstallFact]
    public void Every_profession_button_uses_the_point_pool_of_its_page()
    {
        var folder = Path.Combine(TestEnvironment.ClientPath!, "resource", "UI", "main", "dlg");
        var windows = Directory.GetFiles(folder, "*SkillRoute.xml", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive });
        Assert.Equal(5, windows.Length);
        var skills = new HashSet<string>();
        foreach (var path in windows)
        {
            var xml = OpenVCO.Formats.Ui.UiXmlDocument.Load(path);
            foreach (var button in xml.Root.Descendants().Where(n => n["name"]?.StartsWith("btnSkill_", StringComparison.Ordinal) == true))
            {
                var skill = WorkStuntCatalog.Find(button["suspend"]!);
                Assert.NotNull(skill);
                string pool = button.Parent!["name"] switch
                {
                    "SeaWnd" => "Sea", "LandWnd" => "Land", "ProduceWnd" => "Make",
                    _ => throw new InvalidDataException($"Unknown profession page in {path}")
                };
                Assert.True(skill.Pool == pool, $"{skill.Key} is on {pool} but spends {skill.Pool}");
                skills.Add(skill.Key);
            }
        }
        Assert.Equal(124, skills.Count);
    }

    [Client070InstallFact]
    public async Task A_new_officer_spends_the_first_land_point_only_once()
    {
        using GameClient client = await JoinAsync("firstpoint");
        client.Command("SelectWork 1");
        Assert.True(await GetAsync(client, "PopSelectWorkWnd"));
        OnServer(client, s => { Research070Helpers.SetVocation(Context, s, 3); return 0; });
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("LandPoints") == 1, Wait));
        Assert.Equal(0, client.World.Self.Int("SeaPoints"));
        int upgrades = 0;
        client.SystemMessageReceived += m => { if (m.Kind == SystemMessageKind.Upgrade) Interlocked.Increment(ref upgrades); };
        client.Command("WorkUSKill WORK_USKILL_JSJT 1");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("LandPoints") == 0 &&
            client.World.Table("UniqueSkill")?.Rows.Any(r => Equals(r[0], "WORK_USKILL_JSJT") && Convert.ToInt32(r[1]) == 1) == true, Wait));
        Assert.True(await HearAsync(client, "You learn Swordplay"));
        client.Command("WorkUSKill WORK_USKILL_JSJT 1");
        Assert.True(await HearAsync(client, "you have 0"));
        Assert.Equal(1, upgrades);
        Assert.Equal(1, OnServer(client, s => s.WorkStuntLevel("WORK_USKILL_JSJT")));
    }

    [Client070InstallFact]
    public async Task The_route_window_opens_spends_sea_points_and_shows_the_stunt_levels()
    {
        WorkStunt stunt = WorkStuntCatalog.Stunts.Values.First(s => s.Pool == "Sea" && WorkStuntCatalog.Node(3, s.Key) is { Requires.Count: 0, Points: 0, MaxLevel: >= 2 });
        Assert.Contains(WorkStuntCatalog.Stunts.Values, s => s.Make);
        Assert.Same(WorkStuntCatalog.Find("WORK_USKILL_PJGL"), WorkStuntCatalog.Find("WORK_USKILL_PJGL3"));
        using GameClient client = await JoinAsync("feedroute");
        client.Command("SelectWork");
        Assert.True(await GetAsync(client, "PopSelectWorkWnd"), "no PopSelectWorkWnd");
        Assert.Equal(0, client.World.Self.Int("WorkType"));
        Forget(client);
        client.Command("SelectWork 3");
        Assert.True(await GetAsync(client, "PopSelectWorkWnd"), "route window not reopened");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("WorkType") == 3, Wait), "WorkType not set");
        Assert.Equal("Sea Rover", ClientSession.WorkRoutes[3]);
        // the profession is chosen once: a typed SelectWork cannot switch it afterwards
        Assert.Contains("chosen once", OnServer(client, s => s.SelectWork(1)));
        Assert.Equal(3, OnServer(client, s => s.Character.WorkRoute));

        // Route points come from the profession level (research-070 secB): a Sea Rover gets his 5th sea point at level 30.
        OnServer(client, s => { Research070Helpers.SetVocation(Context, s, 30); return 0; });
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("SeaPoints") == 5, Wait), "SeaPoints not 5");
        client.Command($"WorkUSKill {stunt.Key} 2");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("SeaPoints") == 3, Wait), "points not spent");
        Assert.True(await client.PumpUntilAsync(() => client.World.Table("UniqueSkill")?.Rows.Any(r => Equals(r[0], stunt.Key) && Convert.ToInt32(r[1]) == 2) == true, Wait),
            "UniqueSkill row not level 2");
        Assert.Equal(2, OnServer(client, s => s.WorkStuntLevel(stunt.Key)));
        Assert.Contains("highest level", OnServer(client, s => s.RaiseWorkStunts([(stunt.Key, 99)])));
        Assert.Contains("point", OnServer(client, s => s.RaiseWorkStunts([(stunt.Key, 1), ("WORK_MAKE_METAL", 2)]) is var r && r.StartsWith("You learn", StringComparison.Ordinal) ? "" : "point"));
        Assert.Equal(0, client.World.Self.Int("ADD_US_YLZS"));
    }

    // ---------------------------------------------------------------- 2) pet bar

    [ClientInstallFact]
    public async Task The_pet_bar_shows_the_pet_and_keeps_four_auto_slots()
    {
        using GameClient client = await JoinAsync("feedpet");
        int pet = OnServer(client, s =>
        {
            // a tamed Red Fox that knows Frenzy (docs/pets.md): the pet bar's slots hold pet skills while it is out
            PetRecord fox = s.GivePet("IDName_Pet0030")!;
            fox.Skills["1*Pet_A"] = "1*Pet_A";
            s.SummonPet(fox);
            s.OpenPetWindow();
            return s.PetObjectId;
        });
        Assert.True(await GetAsync(client, m => m.Text == "scPetShow" && m.ObjectId == pet), "no scPetShow");
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(pet)?.Int("AutoSkillLock") == 15, Wait), "pet AutoSkillLock");
        client.Command("csAddAutoSkill 1*Pet_A 2");
        Assert.True(await GetAsync(client, "scSkillSet 1"), "no confirmation");
        Assert.True(await GetAsync(client, "scSkillUpdate ,,1*Pet_A,"), "no slot update");
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(pet)?.Text("AutoSkillList") == ",,1*Pet_A,", Wait), "pet AutoSkillList");
        Forget(client);
        client.Command("csAddAutoSkill 1*Pet_A 4");
        Assert.True(await GetAsync(client, "scSkillSet 0"), "slot 4 not refused");
        client.Command("PetCmd Pet_Defend");
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(pet)?.Int("dictate") == ClientSession.PetDictateDefend, Wait), "dictate");
        client.Command("csRemoveAutoSkill 2");
        Assert.True(await GetAsync(client, "scSkillUpdate ,,,"), "slot not cleared");
        OnServer(client, s => { s.TogglePet(); return 0; });
        Assert.True(await GetAsync(client, m => m.Text == "scPetHide" && m.ObjectId == pet), "no scPetHide");
    }

    // ---------------------------------------------------------------- 3) colonies

    [Client070InstallFact]
    public async Task A_leader_founds_a_colony_through_the_windows_and_develops_a_route()
    {
        GuildRules guildRules = Context.Data.Rules.Guild;
        (int level, int fee, bool supporters) = (guildRules.FounderSkillLevel, guildRules.CreationFee, guildRules.RequireSupporters);
        ColonyRules rules = ColonyDirectory.Of(Context).Rules;
        try
        {
            guildRules.FounderSkillLevel = 1;
            guildRules.CreationFee = 1000;
            guildRules.RequireSupporters = false;
            using GameClient client = await JoinAsync("feedcolony");
            client.Say("/money 500000");
            await Pump(client);
            lock (World.Sync) GuildDirectory.OfferCreation(Session(client), 0);
            await Pump(client);
            client.Command("CreateCons FeedGuild 3 Test\u0003guild");
            Assert.True(await HearAsync(client, "You founded the guild FeedGuild"), "guild not founded");
            OnServer(client, s =>
            {
                GuildDirectory.Find(Context, "FeedGuild")!.Level = 5;
                s.Character.CompletedQuests.Add(new QuestProgress { Id = rules.Quest });
                return s.GiveItem(rules.Cornerstone, 1);
            });
            Assert.True(OnServer(client, s => s.HandleContent070Option(0, ClientSession.ColonyWindowOption)));
            Assert.True(await GetAsync(client, "ShowCSCBox"), "no ShowCSCBox");
            client.Command("ChooseCityStyle 1");
            Assert.True(await GetAsync(client, "InputCityName"), "no InputCityName");
            client.Command("SetCityName Feedhaven");
            Assert.True(await HearAsync(client, "is founded"), "colony not founded");
            ColonyRecord colony = ColonyDirectory.Of(Context).Find("Feedhaven")!;
            Assert.Equal(2, colony.Style);

            lock (World.Sync) colony.DevelopmentPoints = 2;
            Forget(client);
            client.Command("Colony route 0");
            // True highest levels and prerequisites of the 0.70 tree (research-070 secD): Blueprint R&D 4, the rest 1 and locked
            // until Advanced R&D (which needs Blueprint R&D 1).
            Assert.True(await GetAsync(client, "ShowDLMap 0 2 1,0,4 0,0,1 " + string.Join(' ', Enumerable.Repeat("0,0,1", 10))), "no ShowDLMap");
            client.Command("SetDLMap 1");
            Assert.True(await HearAsync(client, "needs"), "a locked item was developed");
            client.Command("SetDLMap 0");
            Assert.True(await GetAsync(client, "UpdataDLMap 0 1 1,1,4 1,0,1 " + string.Join(' ', Enumerable.Repeat("0,0,1", 10))), "no UpdataDLMap");
            Assert.Equal(1, OnServer(client, _ => ColonyDirectory.Of(Context).TalentOf(colony, "Industry")));
            client.Command("Colony talent Commerce");
            Assert.True(await HearAsync(client, "Commerce talent 1/12"), "text twin");
            Assert.Equal(0, colony.DevelopmentPoints);
        }
        finally
        {
            lock (World.Sync)
                if (ColonyDirectory.Of(Context).Find("Feedhaven") is { } founded) ColonyDirectory.Of(Context).Remove(founded);
            guildRules.FounderSkillLevel = level;
            guildRules.CreationFee = fee;
            guildRules.RequireSupporters = supporters;
        }
    }

    // ---------------------------------------------------------------- 4) outfits

    [ClientInstallFact]
    public async Task A_one_key_outfit_is_stored_and_worn()
    {
        const string clothes = "IDName_ZB003292";
        using GameClient client = await JoinAsync("feedsuit");
        Assert.True(await client.PumpUntilAsync(() => client.World.Table("OneKeySuit")?.Rows.Count == 3, Wait), "OneKeySuit not sent");
        client.Say($"/give {clothes} 1");
        Assert.True(await client.PumpUntilAsync(() => OnServer(client, s => s.OwnedAnywhereOf(clothes)) > 0, Wait), "no clothes");
        client.Command($"SuitOne 1 4 {clothes}");
        client.Command("Select 1 4 0");
        Assert.True(await client.PumpUntilAsync(() => Equals(client.World.Table("OneKeySuit")?.Rows[1][4], clothes), Wait), "cell not set");
        client.Command("Suit 1");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.Equipped)?.Items.Values.Any(i => Equals(i.GetValueOrDefault("Name"), clothes)) == true, Wait), "suit not worn");
        client.Command("_SuitOne 1 4");
        Assert.True(await client.PumpUntilAsync(() => Equals(client.World.Table("OneKeySuit")?.Rows[1][4], ""), Wait), "cell not cleared");
        Assert.Equal("", OnServer(client, s => s.Character.Suits[1][4]));
    }

    // ---------------------------------------------------------------- 5) auction house

    [ClientInstallFact]
    public async Task The_auction_window_consigns_lists_finds_sells_and_expires_lots()
    {
        using GameClient seller = await JoinAsync("feedselle");
        using GameClient buyer = await JoinAsync("feedbuyer");
        int slot = OnServer(seller, s =>
        {
            Assert.True(s.GiveItem("NEW_004", 3));
            return s.Items.First(p => p.Value.Name == "NEW_004").Key;
        });
        seller.Command("AskPostSellOpen");
        seller.Command("AskPostSellPageSell");
        Assert.True(await GetAsync(seller, "POSTSELL_PAYTYPE 3"), "no pay type");
        Assert.True(await seller.PumpUntilAsync(() => seller.World.View(40) != null && seller.World.View(41) != null, Wait), "no auction views");
        seller.Command($"Select {ViewId.BagItems} 0 {slot}");
        await Pump(seller);
        seller.Command("Select 40 0 1");
        Assert.True(await seller.PumpUntilAsync(() => Equals(seller.World.View(40)?.Items.GetValueOrDefault(1)?.GetValueOrDefault("Name"), "NEW_004"), Wait), "not in the sale slot");
        seller.Command("AskPostSellSell 3 10000 48 secret");
        Assert.True(await seller.PumpUntilAsync(() => Row(seller, 41, "1") != null, Wait), "no own lot row");
        TextRow own = Row(seller, 41, "1")!;
        Assert.Equal(["1", Context.Data.NameOf("NEW_004"), "", "10000", "secret"], own.Cells.Where((_, i) => i != 4));
        Assert.Contains(own.Cell(4), new[] { "47h", "48h" });
        Assert.Equal(1, Convert.ToInt32(seller.World.View(41)!.Items[1]["Index"]));
        Assert.Null(seller.World.View(40)?.Items.GetValueOrDefault(1));
        Assert.Equal(0, OnServer(seller, s => s.OwnedAnywhereOf("NEW_004")));

        seller.Command("AskPostSellModify 1");
        Assert.True(await GetAsync(seller, m => m.Text.StartsWith("IBox AskPostSellPrice", StringComparison.Ordinal)), "no price box");
        seller.Command("AskPostSellPrice 12000");
        Assert.True(await seller.PumpUntilAsync(() => Row(seller, 41, "1")?.Cell(3) == "12000", Wait), "price not changed");

        int bank = OnServer(seller, s => s.Character.Bank);
        buyer.Command("AskPostSellOpen");
        buyer.Command($"AskPostSellSearch 0 {Context.Data.NameOf("NEW_004").Split(' ')[0]}");
        TextRow? Mine() => buyer.World.TextTables.Rows(40, 0).FirstOrDefault(r => r.Cell(6).Equals("feedselle", StringComparison.OrdinalIgnoreCase));
        Assert.True(await buyer.PumpUntilAsync(() => Mine() != null, Wait), "no search row");
        TextRow found = Mine()!;
        Assert.Equal([found.Key, Context.Data.NameOf("NEW_004"), "", "12000", "3", "secret"], found.Cells.Take(6));
        Assert.Equal(1, buyer.World.Self.Int("PsSearchPage"));
        long paid = OnServer(buyer, s => { s.SetMoney(50_000); return s.AchievementSilver(); });
        buyer.Command($"AskPostSellBuy {found.Key} 2");
        Assert.True(await HearAsync(buyer, "You buy 2"), "not bought");
        Assert.Equal(26_000, OnServer(buyer, s => s.Money - (s.AchievementSilver() - paid)));
        Assert.Equal(bank + 22_800, OnServer(seller, s => s.Character.Bank));
        Assert.True(await buyer.PumpUntilAsync(() => Mine()?.Cell(4) == "1", Wait), "amount left not 1");

        lock (World.Sync)
        {
            Systems070Directory.Of(Context).Lots.First(l => l.Seller.Equals("feedselle", StringComparison.OrdinalIgnoreCase)).ExpiresAt = 1;
            Assert.Equal(1, Systems070Directory.Of(Context).ExpireLots());
        }
        Assert.Contains(OnServer(seller, s => s.Character.Parcels), p => p.Item.Name == "NEW_004" && p.Item.Amount == 1 && p.Sender == "Auction House");
        seller.Command("AskPostSellClose");
        Assert.True(await seller.PumpUntilAsync(() => seller.World.View(40) == null, Wait), "views not closed");
    }

    // ---------------------------------------------------------------- 6) fleets and the team leader

    [ClientInstallFact]
    public async Task Fleet_windows_get_the_list_info_members_and_applicants()
    {
        using GameClient a = await JoinAsync("feedfleeta");
        using GameClient b = await JoinAsync("feedfleetb");
        // A fleet is founded inside a guild for 100,000 silver, its first fund (research-070 secF #0).
        OnServer(a, s => Research070Helpers.FoundGuild(Context, s, "FleetGuild").Name);
        await a.PayAsync(() => a.Command("AskFleetOpen Gulls"));
        Assert.True(await HearAsync(a, "open the fleet Gulls"), "fleet not opened");
        Assert.True(await a.PumpUntilAsync(() => a.World.Self.Int("FleetOpen") == 1, Wait), "FleetOpen");
        b.Command("JoinFleet");
        Assert.True(await GetAsync(b, "ShowFleetList"), "no ShowFleetList");
        Assert.True(await b.PumpUntilAsync(() => Row(b, 16, "Gulls") != null, Wait), "no fleet row");
        Assert.Equal(["Gulls", "1", "1", "20", "0", "100000", "feedfleeta", "", ""], Row(b, 16, "Gulls")!.Cells);
        b.Command("JoinFleet Gulls");
        Assert.True(await HearAsync(a, "asks to join"), "captain not told");
        a.Command("AskFleetApplyerList Gulls");
        Assert.True(await a.PumpUntilAsync(() => Row(a, 12, "feedfleetb") is { } r && r.Cell(7) == "feedfleetb", Wait), "no applicant row");
        a.Command("AskFleetJoin Gulls feedfleetb 1");
        Assert.True(await HearAsync(b, "joins Gulls"), "not admitted");
        a.Command("AskFleetInstate Gulls feedfleetb 1");
        a.Command("AskFleetModifyBulletin Gulls Sail at dawn");
        a.Command("AskFleetInfo Gulls");
        Assert.True(await GetAsync(a, "FleetInfo feedfleeta,feedfleetb,100000,0,2,20"), "no FleetInfo");
        Assert.True(await GetAsync(a, "Bulletin Sail at dawn"), "no Bulletin");
        a.Command("AskFleetMemberList Gulls");
        Assert.True(await a.PumpUntilAsync(() => Row(a, 11, "feedfleetb")?.Cell(2) == "1" && Row(a, 11, "feedfleeta")?.Cell(2) == "2", Wait), "member rows");
        Assert.Equal("1", Row(a, 11, "feedfleetb")!.Cell(3));
        a.Command("AskFleetMemberInfo Gulls feedfleetb");
        Assert.True(await GetAsync(a, m => m.Text.StartsWith("FleetMemberInfo ", StringComparison.Ordinal) && m.Text.EndsWith(",feedfleetb", StringComparison.Ordinal)), "no member info");
        a.Command("AskFleetOpen Gulls");
        Assert.True(await a.PumpUntilAsync(() => a.World.Self.Int("FleetOpen") == 0, Wait), "recruiting not closed");

        // ChangeCaptain is the team page's promote button.
        a.InviteToTeam("feedfleetb");
        await Pump(b, 500);
        b.AnswerTeamInvite(true);
        Assert.True(await a.PumpUntilAsync(() => OnServer(a, s => s.Team?.Members.Count ?? 0) == 2, Wait), "no team");
        a.Command("ChangeCaptain feedfleetb");
        Assert.True(await a.PumpUntilAsync(() => OnServer(a, s => s.Team?.Leader.Name) == "feedfleetb", Wait), "team lead not handed over");
        Assert.Equal("feedfleeta", OnServer(a, _ => Systems070Directory.Of(Context).Fleet("Gulls")!.Captain));
    }

    // ---------------------------------------------------------------- follow-up: arena windows, sailor bar quiz, celebrity lists

    [ClientInstallFact]
    public async Task Arena_windows_get_history_sides_brackets_heroes_and_entrants()
    {
        using GameClient client = await JoinAsync("feedarena");
        string me = OnServer(client, s => s.Name);
        ArenaResult match;
        lock (World.Sync) match = Systems070Directory.Of(Context).RecordMatch(0, [me], ["Feedrival"], 1, 1, 0);
        client.Command("Arena history 0");
        Assert.True(await GetAsync(client, "scOpenMatchHistry 0"), "no scOpenMatchHistry");
        Assert.True(await client.PumpUntilAsync(() => Row(client, 31, me) != null && Row(client, 31, "Feedrival") != null, Wait), "no history rows");
        Assert.Equal(["1", "0", "1"], Row(client, 31, me)!.Cells.Skip(1).Take(3));
        client.Command($"scQueryMatchPlayerHonor 0 {me}");
        Assert.True(await client.PumpUntilAsync(() => Row(client, 35, match.Token)?.Cell(1) == "won against Feedrival", Wait), "no side row");
        client.Command($"csQueryMatchLay 0 {match.Token} {me}");
        Assert.True(await GetAsync(client, $"scOpenMatchLay 0 0 {me}"), "no scOpenMatchLay");
        Assert.True(await GetAsync(client, $"scMatchLayUnit 1\b{me}\b1\bFeedrival\b0"), "no final");
        Assert.True(await GetAsync(client, $"scMatchLayUnit 0\b{me}\b \bFeedrival"), "no result unit");
        client.Command("ASkTable39");
        Assert.True(await GetAsync(client, "scOpenMatchTop 0"), "no scOpenMatchTop");
        Assert.True(await client.PumpUntilAsync(() => Row(client, 39, match.Token)?.Cell(1) == me, Wait), "no hero row");
        client.Command("Arena players 0");
        Assert.True(await GetAsync(client, "scOpenMatchPlayers 0"), "no scOpenMatchPlayers");
        client.Command("csSetMatchLeader Red " + me);
        Assert.True(await GetAsync(client, "scSetMatchLeader 0"), "a guildless player named a team leader");
    }

    [ClientInstallFact]
    public async Task The_sailor_bar_runs_a_quiz_and_the_celebrity_lists_fill_Top10List()
    {
        using GameClient client = await JoinAsync("feedquiz");
        // The quiz is for captains of level 20 and above (research-070 secF #4).
        OnServer(client, s => { Research070Helpers.SetVocation(Context, s, 20); return 0; });
        client.Command("csShowSailorBarWnd 1 0");
        Assert.True(await GetAsync(client, "scOpenQuizMatch 0"), "no difficulty screen");
        client.Command("csShowSailorBarWnd 0 1");
        Assert.True(await GetAsync(client, m => m.Text.StartsWith("scShipMatchInfo ", StringComparison.Ordinal)), "no boat race phase");
        client.Command("csHideSailorBarWnd 0");
        client.Command("csQuizSubject");
        bool asked = await GetAsync(client, m => m.Text.StartsWith("scQuizText 1 ", StringComparison.Ordinal));
        if (asked)
        {
            Assert.True(Got(client, m => m.Text == "scOpenQuizMatch 2"));
            string line;
            lock (_scripts[client]) line = _scripts[client].Last(m => m.Text.StartsWith("scQuizText 1 ", StringComparison.Ordinal)).Text;
            Assert.Equal(8, line.Split(' ').Length);
            Assert.EndsWith(" 15", line);
            int answer = OnServer(client, s => s.OpenQuizAnswer!.Value);
            client.Command($"csQuizAnswer 1 {answer} 3");
            Assert.True(await GetAsync(client, $"scQuizResult {answer} {answer}"), "no result");
            Assert.True(await GetAsync(client, m => m.Text.StartsWith("scQuizText 2 ", StringComparison.Ordinal)), "no second question");
            client.Command("csHideSailorBarWnd 1 2 -1");
            Assert.True(await GetAsync(client, $"scQuizOver {ClientSession.QuizSilver}"), "no scQuizOver");
            Assert.True(await client.PumpUntilAsync(() => client.World.TextTables.Rows(42, 0).Any(r => r.Key.Equals("feedquiz", StringComparison.OrdinalIgnoreCase)), Wait), "no ranking row");
        }

        OnServer(client, s => { s.SetMoney(123_456); return 0; });
        client.Command("AskRichList");
        Assert.True(await GetAsync(client, "_AskRichList"), "no _AskRichList");
        Assert.True(await client.PumpUntilAsync(() => client.World.Table("Top10List")?.Rows.Any(r => Convert.ToInt32(r[0]) == 0 && Equals(r[1], OnServer(client, s => s.Name))) == true, Wait), "no own row");
        object[] own = client.World.Table("Top10List")!.Rows.First(r => Convert.ToInt32(r[0]) == 0);
        Assert.True(Convert.ToInt64(own[2]) >= 123_456 && Convert.ToInt32(own[3]) == 0);
        client.Command("AskLuckDayList");
        Assert.True(await GetAsync(client, "_AskLuckDayList"), "no _AskLuckDayList");
    }
}
