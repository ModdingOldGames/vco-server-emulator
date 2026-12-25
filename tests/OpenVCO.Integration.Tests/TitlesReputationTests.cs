using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Titles and amity per nation (docs/titles-reputation.md): the rulers grant titles of their nation's ladder against the amity
/// with that nation, the city officials only point to them, quests credit the nation the reward names, and old records get
/// the starting amity and their old single amity in the home nation.
/// </summary>
[Collection("server")]
public sealed class TitlesReputationTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly Dictionary<GameClient, List<string>> _messages = new();

    public TitlesReputationTests(ServerFixture fixture) => _fixture = fixture;

    private GameData Data => _fixture.Server!.Context.Data;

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

    private async Task<bool> HearAsync(GameClient client, string fragment)
        => await client.PumpUntilAsync(() => { List<string> list = _messages[client]; lock (list) return list.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase)); }, Wait);

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    [ClientInstallFact]
    public void The_rulers_hold_the_courts_at_the_0_70_pins_and_the_officials_do_not()
    {
        NobilityRules rules = Data.Rules.Nobility;
        Assert.Equal(rules.Courts.Count, Data.Courts.Count);
        foreach (NobleCourt court in rules.Courts)
        {
            NpcDefinition npc = Data.Npcs[court.NpcId];
            Assert.Equal(court.Scene, npc.Scene);
            // within 3 m of the map pin: a pin marks the spot, not the stance (Aiolia's pin is on the top step's edge, he stands
            // 2.5 m back on the landing, rc10)
            Assert.True(MathF.Sqrt((npc.X - court.X) * (npc.X - court.X) + (npc.Z - court.Z) * (npc.Z - court.Z)) < 3f, $"{court.Name} stands at ({npc.X}, {npc.Z})");
            Assert.Contains(npc.Options, option => option.Action == DialogueAction.Nobility);
        }
        // the ten rulers whose 0.70 menus carry the title option
        foreach ((int scene, string nation) in new[] { (1016001, "Spain"), (1018001, "Merchant Alliance"), (1022001, "Merchant Alliance"), (1024001, "Greece"),
            (1026001, "Ottoman Empire"), (1030001, "Ottoman Empire"), (1032001, "Ottoman Empire"), (1033001, "Tunisia"), (1034001, "Ottoman Empire"), (1505001, "Crete Pirates") })
            Assert.Contains(Data.Courts.Values, court => court.Scene == scene && court.Nation == nation);
        Assert.Equal("Greece", Data.Courts[29133].Nation);
        // the Athens Official keeps its option but holds no court
        Assert.False(Data.Courts.ContainsKey(108));
        Assert.All(Data.Npcs.Values.Where(npc => npc.Name == "Official"), npc => Assert.False(Data.Courts.ContainsKey(npc.Id)));
    }

    [ClientInstallFact]
    public void Each_nation_grants_its_ladder_of_twelve_ranks()
    {
        NobilityRules rules = Data.Rules.Nobility;
        Assert.Equal(12, rules.MaxRank);
        Assert.All(rules.FactionTitles.Values, ladder => Assert.Equal(12, ladder.Count));
        Assert.Equal("", rules.Title(13));
        Assert.Equal("Royal Highness", rules.Title(12, rules.Ladder("Greece")));
        Assert.Equal("Tenno", rules.Title(12, rules.Ladder("Japan")));
        Assert.Equal("Tai Shi", rules.Title(12, rules.Ladder("Ming Empire")));
        Assert.Equal("Bu Jiang", rules.Title(12, rules.Ladder("Korea")));
        Assert.Equal("Pirate King", rules.Title(12, rules.Ladder("Crete Pirates")));
        Assert.Equal("Commoner", rules.RankName(0));
        Assert.Equal("Wanderers", rules.RankName(0, "Pirate"));
    }

    [Fact]
    public void Old_records_get_the_starting_amity_and_their_old_amity_in_the_home_nation()
    {
        var rules = new NobilityRules
        {
            StartingAmity = new() { ["Ottoman Empire"] = 30, ["Greece"] = 20, ["Crete Pirates"] = -100 },
            HomeNation = "Greece",
        };
        // 50 old amity, 10 of it already credited to Greece by a quest, -4 with Spain from sea traffic
        var record = new CharacterRecord { Amity = 50, NationAmity = new() { ["Greece"] = 10, ["Spain"] = -4 } };
        Assert.True(Nations.EnsureStart(record, rules));
        Assert.Equal(10 + 20 + 40, record.NationAmity["Greece"]);
        Assert.Equal(30, record.NationAmity["Ottoman Empire"]);
        Assert.Equal(-100, record.NationAmity["Crete Pirates"]);
        Assert.Equal(-4, record.NationAmity["Spain"]);
        Assert.Equal(50, record.Amity);
        Assert.False(Nations.EnsureStart(record, rules));
        Assert.Equal(70, record.NationAmity["Greece"]);
        var fresh = new CharacterRecord();
        Nations.EnsureStart(fresh, rules);
        Assert.Equal(20, fresh.NationAmity["Greece"]);
    }

    /// <summary>Player report 2026-12-24: rank 5, but no title to choose. Ranks older than the title list get their titles.</summary>
    [Fact]
    public void A_rank_without_its_titles_gets_them_once_and_other_courts_titles_count()
    {
        var rules = new NobilityRules { FactionTitles = new() { ["Japanese"] = ["Samurai", "Ninja", "Rojin"] } };
        var record = new CharacterRecord { Rank = 5, Titles = ["Merchant", "Ninja"] };
        Assert.True(Nations.EnsureTitles(record, rules));
        Assert.Equal(["Merchant", "Ninja", "Warrior", "Knight", "Chevalier", "Baronet"], record.Titles);
        Assert.False(Nations.EnsureTitles(record, rules));
        Assert.False(Nations.EnsureTitles(new CharacterRecord(), rules));
    }

    /// <summary>The Society tab's title box: only held titles, seen by others, kept over a new login, and "no title" again.</summary>
    [ClientInstallFact]
    public async Task The_title_is_chosen_from_the_held_ones_and_kept()
    {
        const string Name = "Ittitlepick";
        static string Shown(GameClient client) => client.World.Self.Properties.TryGetValue("Title", out object? title) ? Convert.ToString(title) ?? "" : "";
        using (GameClient first = await JoinAsync(Name))
            OnServer(_ =>
            {
                // as in the report: raised to rank 5, the titles never stored; one from another court
                Session(Name).Character.Rank = 5;
                Session(Name).Character.Titles.Clear();
                Session(Name).Character.Titles.Add("Samurai");
                Session(Name).Save();
                return 0;
            });
        using (GameClient noble = await JoinAsync(Name))
        {
            List<string> List() => noble.World.Table("TitleList")?.Rows.Select(row => Convert.ToString(row[0]) ?? "").ToList() ?? [];
            Assert.True(await noble.PumpUntilAsync(() => List().Contains("Baronet"), Wait), "titles: " + string.Join(", ", List()));
            Assert.Equal(["Samurai", "Hero", "Knight", "Chevalier", "Baronet"], List());
            noble.Command("SetTitle Duke");
            Assert.True(await HearAsync(noble, "You do not hold this title"));
            Assert.Equal("", OnServer(_ => Session(Name).Character.Title));
            noble.Command("SetTitle Baronet");
            Assert.True(await noble.PumpUntilAsync(() => Shown(noble) == "Baronet", Wait));
            using GameClient other = await JoinAsync("Ittitlewatch");
            OnServer(_ =>
            {
                ClientSession me = Session(Name), viewer = Session("Ittitlewatch");
                viewer.EnterScene(me.Scene);
                (float x, float z) = me.Mover!.Now();
                viewer.TeleportTo(x + 2, z);
                return 0;
            });
            Assert.True(await other.PumpUntilAsync(() => other.World.Entities.Values.Any(e => e.Properties.TryGetValue("Name", out object? n) && Equals(n, Name)
                && e.Properties.TryGetValue("Title", out object? t) && Equals(t, "Baronet")), Wait), "another captain does not see the title");
        }
        using GameClient again = await JoinAsync(Name);
        Assert.True(await again.PumpUntilAsync(() => Shown(again) == "Baronet", Wait), "the title was not kept");
        again.Command("SetTitle");
        Assert.True(await again.PumpUntilAsync(() => Shown(again) == "" && OnServer(_ => Session(Name).Character.Title) == "", Wait), "no way back to no title");
    }

    [ClientInstallFact]
    public void Quests_credit_the_nation_their_reward_names()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        QuestAmityTable table = QuestAmityTable.For(_fixture.Server!.Settings);
        // "Enroll sailors by force": Amity in Ottoman +5 (IGG 2009), on the chain's last step
        QuestDefinition enroll = book.Find(5170250)!;
        Assert.Equal([("Ottoman Empire", 5)], table.Credits(enroll, "Greece"));
        // "The reason behind inferior wine": two nations
        Assert.Equal(2, table.Credits(book.Find(5210800)!, "Greece").Count);
        // not listed: the quest's own amity to the giver's nation
        QuestDefinition other = book.Quests.First(quest => quest.Amity > 0 && !table.Quests.ContainsKey(quest.Id));
        Assert.Equal([("Holy Roman Empire", other.Amity)], table.Credits(other, "Holy Roman Empire"));
        Assert.All(table.Quests.Keys, id => Assert.NotNull(book.Find(id)));
    }

    [ClientInstallFact]
    public async Task A_court_checks_the_amity_with_its_own_nation_and_grants_its_ladder()
    {
        using GameClient noble = await JoinAsync("ittitlenation");
        NobilityRules rules = Data.Rules.Nobility;
        NobleCourt edo = Data.Courts.Values.Single(court => court.Nation == "Japan");
        Assert.Equal("Ming Empire", OnServer(_ => Session("Ittitlenation").NationOfScene(1058001)));
        OnServer(_ =>
        {
            ClientSession session = Session("Ittitlenation");
            session.Character.Rank = 0;
            session.Character.Reputation = (int)rules.Reputation(1);
            session.Character.NationAmity["Greece"] = 500;
            session.Character.NationAmity["Japan"] = 0;
            session.SetMoney(rules.Fee(1));
            session.ApplyForNobility(edo.NpcId);
            return 0;
        });
        Assert.True(await HearAsync(noble, "Your amity with Japan is too low"), "the Japanese court did not check the amity with Japan");
        OnServer(_ =>
        {
            ClientSession session = Session("Ittitlenation");
            session.Character.NationAmity["Japan"] = rules.Amity(1);
            session.ApplyForNobility(edo.NpcId);
            return 0;
        });
        Assert.True(await HearAsync(noble, "Congratulations on your new Title"), "no title from the Japanese court");
        Assert.Equal(1, OnServer(_ => Session("Ittitlenation").Character.Rank));
        Assert.Contains("Samurai", OnServer(_ => Session("Ittitlenation").Character.Titles.ToList()));
        Assert.Equal("Samurai", OnServer(_ => Session("Ittitlenation").NobleTitle()));
        // an Official grants nothing and names the rulers
        OnServer(_ => { Session("Ittitlenation").ApplyForNobility(108); return 0; });
        Assert.True(await HearAsync(noble, "Aiolia, King of Athens in Athens"), "the official did not point to the court");
        Assert.Equal(1, OnServer(_ => Session("Ittitlenation").Character.Rank));
    }
}
