using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// 0.70 dialog systems and fixes of this round (docs/systems-070.md): work stunts and routes, auto skills, captain fleets,
/// auction house, sailor bar quiz, colony talents/taxes/sieges, arena team matches, quest target names, AUDIT 60 fixes.
/// </summary>
[Collection("server")]
public sealed class Systems070Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public Systems070Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private GameData Data => Context.Data;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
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

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> HearAsync(GameClient client, string fragment) => await client.PumpUntilAsync(() => Heard(client, fragment), Wait);

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    // ---------------------------------------------------------------- content fixes

    [Fact]
    public void Journal_kill_names_match_the_monsters_that_carry_them()
    {
        Assert.True(QuestNames.Matches("Bullfrogs", "Bull Frog"));
        Assert.True(QuestNames.Matches("Spearman Goblins", "Goblin Spearman"));
        Assert.True(QuestNames.Matches("Bewitch Mummies", "Bewitched Mummy"));
        Assert.True(QuestNames.Matches("Ghost Shape Bats", "Ghost Bat"));
        Assert.True(QuestNames.Matches("Syren", "Siren"));
        Assert.True(QuestNames.Matches("Falcon Armed Ship", "Cape of Good Hope Falcon Armed Ship"));
        Assert.False(QuestNames.Matches("Bullfrogs", "Poisonous Frog"));
        Assert.False(QuestNames.Matches("Siren", "Siren Queen"));
        // quest 1005: any Peg Leg ship, not her captain and no other rank (SEA-07)
        foreach (string kind in new[] { "Smuggling", "Raiding", "Armed" })
            Assert.True(QuestNames.Matches("Peg Leg Ship", $"Crete Peg Leg {kind} Ship"), kind);
        Assert.False(QuestNames.Matches("Peg Leg Ship", "Crete Peg Leg Ship Captain"));
        Assert.False(QuestNames.Matches("Peg Leg Ship", "Crete Iron Hand Raiding Ship"));
        Assert.False(QuestNames.Matches("Peg Leg Ship", "Light Pirate Ship"));
    }

    [Client070InstallFact]
    public void No_two_monsters_share_a_spot_and_the_empty_instances_and_kill_targets_are_populated()
    {
        var stacked = Data.Monsters.Values.GroupBy(m => (m.Scene, MathF.Round(m.X, 2), MathF.Round(m.Z, 2))).Where(g => g.Count() > 1).ToList();
        Assert.Empty(stacked);
        Assert.True(Data.Monsters.Values.Count(m => m.Scene == 1602303) >= 6, "Cave of Flames empty");
        Assert.True(Data.Monsters.Values.Count(m => m.Scene == 1602201) >= 6, "1602201 empty");
        Assert.Contains(Data.Monsters.Values, m => m.Name == "Hilton Lace");
        var names = Data.Monsters.Values.Select(m => m.Name).Distinct().ToList();
        foreach (string target in new[] { "Bullfrogs", "Spearman Goblins", "Bewitch Mummies", "Ghost Shape Bats", "Black Wing Bats", "Syren", "Hilton Lace" })
            Assert.True(names.Any(n => QuestNames.Matches(target, n)), $"nobody to kill for '{target}'");
    }

    [Client070InstallFact]
    public async Task The_land_arena_and_link_arrivals_stand_on_open_ground_and_colonies_need_the_minister()
    {
        using GameClient client = await JoinAsync("sysarrive");
        client.Say("/go " + ArenaDirectory.LandArena);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == ArenaDirectory.LandArena && client.World.Self.MoveCount > 0, Wait), "not in the arena");
        await Pump(client);
        (float x, float z) = OnServer(client, s => s.Mover!.Now());
        _output.WriteLine($"land arena arrival ({x:F1}, {z:F1}); grid {OnServer(client, s => s.MovementGrid?.Source ?? "none")} open {OnServer(client, s => s.MovementGrid?.OpenCells ?? -1)} walkable {OnServer(client, s => s.MovementGrid?.IsWalkable(x, z))}");
        OpenVCO.Formats.Navigation.NavGrid? patch = OpenVCO.Formats.Navigation.NavGridCache.Get(_fixture.Server!.Settings.ResourcePath, ArenaDirectory.LandArena);
        if (patch != null && patch.OpenCells > 0) Assert.True(patch.IsWalkable(x, z), $"arrival ({x:F1}, {z:F1}) is off the walk patch");

        SceneLink? colonyLink = SceneLinks.Load(_fixture.Server!.Settings).Links.FirstOrDefault(l => l.TargetScene / 1000 is >= 1701 and <= 1704 && l.Scene / 1000 is < 1701 or > 1704);
        if (colonyLink == null) return;
        client.Say("/go " + colonyLink.Scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == colonyLink.Scene, Wait));
        await Pump(client);
        OnServer(client, s =>
        {
            s.TeleportTo(colonyLink.X, colonyLink.Z);
            return s.OnLinkClicked(colonyLink.Id);
        });
        Assert.True(await HearAsync(client, "Colonial Minister"), "colony link not refused");
    }

    // ---------------------------------------------------------------- routes, work stunts, auto skills

    [Client070InstallFact]
    public async Task A_work_route_teaches_work_stunts_that_cast_their_buffs_and_auto_skills_are_kept()
    {
        Assert.True(WorkStuntCatalog.Stunts.Count > 50, $"only {WorkStuntCatalog.Stunts.Count} work stunts");
        WorkStunt aid = WorkStuntCatalog.Find("WORK_USKILL_JIJIU")!;
        Assert.Equal("First Aid", aid.Title);
        Assert.True(aid.Active);
        WorkStunt stunt = WorkStuntCatalog.Stunts.Values.First(s => s.Active && !s.Sea && s.Buff.Length > 0 && WorkStuntCatalog.Node(2, s.Key) is { Requires.Count: 0, Points: <= 10 });
        _output.WriteLine($"{stunt.Key} {stunt.Title} -> {stunt.Buff}, SP {stunt.SpCost}, cooldown {stunt.CooldownSeconds}");
        WorkStunt gated = WorkStuntCatalog.Stunts.Values.First(s => WorkStuntCatalog.Node(2, s.Key) is { Requires.Count: > 0 });

        using GameClient client = await JoinAsync("sysworker");
        OnServer(client, s => { s.SetMoney(10_000_000); return 0; });
        client.Command("WorkSkill " + stunt.Key);
        Assert.True(await HearAsync(client, "development route first"), "learned without a route");
        client.Command("SelectWork 2");
        Assert.True(await HearAsync(client, "Cross Army"), "route not chosen");
        client.Command("WorkSkill " + stunt.Key);
        Assert.True(await HearAsync(client, "land point"), "learned without points");
        // route points come with the vocation (profession) level (docs/systems-070.md "Vocation level")
        OnServer(client, s => { Research070Helpers.SetVocation(Context, s, 120); return 0; });
        Assert.Contains("needs", OnServer(client, s => s.LearnWorkStunt(gated.Key)));
        // the points its page asks for first (SkillPointGateTests)
        OnServer(client, s =>
        {
            var levels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            while (WorkStuntTree.Next(2, levels, stunt.Key) != null)
            {
                string below = WorkStuntCatalog.Nodes.Values.First(n => n.Profession == 2 && n.Key != stunt.Key && WorkStuntCatalog.Find(n.Key)!.Pool == stunt.Pool && WorkStuntTree.Next(2, levels, n.Key) == null).Key;
                Assert.StartsWith("You learn", s.LearnWorkStunt(below));
                levels[below] = levels.GetValueOrDefault(below) + 1;
            }
            return 0;
        });
        client.Command("WorkSkill " + stunt.Key);
        Assert.True(await HearAsync(client, "You learn " + stunt.Title), "not learned");
        Assert.Equal(1, OnServer(client, s => s.WorkStuntLevel(stunt.Key)));

        int row = OnServer(client, s => s.Character.UniqueSkills.FindIndex(e => e.Key == stunt.Key));
        Assert.Equal(ClientSession.GridOnLand, ClientSession.CommandGrid(stunt.Key));
        OnServer(client, s => { s.SetSp(s.MaxSp); s.UseUniqueSkill(row); return 0; });
        Assert.True(OnServer(client, s => s.HasBuff(stunt.Buff)), "the stunt cast no buff");

        client.Command($"csAddAutoSkill {stunt.Key} 0");
        Assert.True(await HearAsync(client, "Auto skill slot 0"), "auto skill not set");
        Assert.Equal(stunt.Key, OnServer(client, s => s.Character.AutoSkills[0]));
        client.Command("csRemoveAutoSkill 0");
        Assert.True(await HearAsync(client, "cleared"));
    }

    // ---------------------------------------------------------------- fleets, auction, quiz

    [ClientInstallFact]
    public async Task A_captain_opens_a_fleet_and_admits_a_member()
    {
        using GameClient a = await JoinAsync("sysfleeta");
        using GameClient b = await JoinAsync("sysfleetb");
        OnServer(a, s => Research070Helpers.FoundGuild(Context, s, "WolfGuild").Name);
        await a.PayAsync(() => a.Command("AskFleetOpen Seawolves"));
        Assert.True(await HearAsync(a, "open the fleet Seawolves"), "fleet not opened");
        b.Command("JoinFleet Seawolves");
        Assert.True(await HearAsync(a, "asks to join"), "captain not told");
        a.Command("AskFleetJoin Seawolves sysfleetb 1");
        Assert.True(await HearAsync(b, "joins Seawolves"), "member not admitted");
        Assert.Equal("Seawolves", OnServer(b, s => s.Character.FleetGroup));
        a.Command("AskFleetInstate Seawolves sysfleetb 2");
        Assert.True(await HearAsync(a, "is now the captain"));
        a.Command("AskFleetQuit Seawolves");
        Assert.True(await HearAsync(a, "You leave Seawolves"));
        Assert.Equal("", OnServer(a, s => s.Character.FleetGroup));
    }

    [ClientInstallFact]
    public async Task The_auction_house_sells_an_article_and_pays_the_seller_into_the_bank()
    {
        using GameClient seller = await JoinAsync("sysauctiona");
        using GameClient buyer = await JoinAsync("sysauctionb");
        int slot = OnServer(seller, s =>
        {
            Assert.True(s.GiveItem("NEW_004", 3));
            return s.Items.First(p => p.Value.Name == "NEW_004").Key;
        });
        int bank = OnServer(seller, s => s.Character.Bank);
        seller.Command($"AskPostSellPut {ViewId.BagItems} {slot}");
        seller.Command("AskPostSellSell 3 10000 24");
        bool listed = await HearAsync(seller, "Lot ");
        lock (_notices[seller]) _output.WriteLine(string.Join(" | ", _notices[seller]));
        Assert.True(listed, "not listed");
        int lot = OnServer(seller, s => Systems070Directory.Of(Context).Lots.Last(l => l.Seller.Equals("sysauctiona", StringComparison.OrdinalIgnoreCase)).Id);
        buyer.Command("AskPostSellSearch 0 " + Data.NameOf("NEW_004").Split(' ')[0]);
        await Pump(buyer);
        long deeds = OnServer(buyer, s => { s.SetMoney(50_000); return s.AchievementSilver(); });
        buyer.Command("AskPostSellBuy 1 1");
        Assert.True(await HearAsync(buyer, "You buy 1"), "not bought");
        Assert.Equal(40_000, OnServer(buyer, s => s.Money - (s.AchievementSilver() - deeds))); // a purchase can finish an achievement, which pays at once
        Assert.Equal(bank + 9_500, OnServer(seller, s => s.Character.Bank));
        Assert.True(await HearAsync(seller, "sold for 10,000"));
    }

    [ClientInstallFact]
    public async Task The_sailor_bar_quiz_pays_for_a_right_answer()
    {
        using GameClient client = await JoinAsync("sysquiz");
        OnServer(client, s => { Research070Helpers.SetVocation(Context, s, 20); return 0; });
        int money = OnServer(client, s => s.Money);
        string question = OnServer(client, s => s.QuizQuestion());
        _output.WriteLine(question);
        if (question.Contains("no questions")) return;
        int id = int.Parse(System.Text.RegularExpressions.Regex.Match(question, @"quiz (\d+)").Groups[1].Value);
        int answer = OnServer(client, s => s.OpenQuizAnswer!.Value);
        client.Command($"csQuizAnswer {id} {answer}");
        Assert.True(await HearAsync(client, "Right!"), "right answer not paid");
        Assert.Equal(money + ClientSession.QuizSilver, OnServer(client, s => s.Money));
    }

    // ---------------------------------------------------------------- arena teams

    [Client070InstallFact]
    public async Task Two_parties_fight_a_team_match_until_one_side_is_out()
    {
        using GameClient a = await JoinAsync("systeama");
        using GameClient b = await JoinAsync("systeamb");
        using GameClient c = await JoinAsync("systeamc");
        using GameClient d = await JoinAsync("systeamd");
        async Task Party(GameClient leader, GameClient member, string name)
        {
            leader.InviteToTeam(name);
            await Pump(member, 500);
            member.AnswerTeamInvite(true);
            Assert.True(await leader.PumpUntilAsync(() => OnServer(leader, s => s.Team?.Members.Count ?? 0) == 2, Wait), "party not formed");
        }
        await Party(a, b, "systeamb");
        await Party(c, d, "systeamd");
        a.Command("Arena team land");
        Assert.True(await HearAsync(a, "waits for a rival party"), "not queued");
        c.Command("Arena team land");
        foreach (GameClient client in new[] { a, b, c, d })
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == ArenaDirectory.LandArena, Wait), "not in the arena");
        lock (World.Sync)
        {
            ClientSession sa = Session(a), sb = Session(b), sc = Session(c), sd = Session(d);
            Assert.True(sa.MayAttackPlayer(sc, out string reason), reason);
            Assert.False(sa.MayAttackPlayer(sb, out _), "team mates may fight each other");
            sc.TakePlayerHit(sa, 1_000_000);
        }
        Assert.True(await c.PumpUntilAsync(() => c.World.SceneId != ArenaDirectory.LandArena, Wait), "the knocked-out fighter stayed");
        Assert.Equal(ArenaDirectory.LandArena, a.World.SceneId);
        lock (World.Sync) Session(d).TakePlayerHit(Session(b), 1_000_000);
        Assert.True(await HearAsync(a, "party wins the team match"), "no team result");
        Assert.Equal(ArenaDirectory.TeamWinPoints, OnServer(b, s => s.Character.ArenaPoints));
    }
}
