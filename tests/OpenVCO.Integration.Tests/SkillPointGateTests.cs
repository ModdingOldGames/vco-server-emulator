using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// "Requirement: 10 points Land Battle skill" in the professions' trees (Soldier96 SKILL-11; docs/systems-070.md): read per
/// profession, checked for a whole confirmation whatever the order, and nothing learned is ever taken away.
/// </summary>
[Collection("server")]
public sealed class SkillPointGateTests
{
    private readonly ServerFixture _fixture;

    public SkillPointGateTests(ServerFixture fixture) => _fixture = fixture;

    private static string K(string suffix) => "WORK_USKILL_" + suffix;

    private static WorkStuntNode Node(int profession, string suffix) => WorkStuntCatalog.Node(profession, K(suffix))!;

    /// <summary>Points to spend first, by profession, as the 0.70 texts say.</summary>
    private static readonly string[] Points =
    [
        "",
        "SJJQ15 XLPJ30 PJGL10 JS15 MZJ30 YJCL10 SGZS15 ZHG30 SJZW10 XY10 ZZ10 DBJ5 CX10 XZ10 LD15",
        "TJ1 JIANSHOU10 YJCL5 SGZS10 TB15 SJZW10 DHZJ10 TFZL10 XY10 ZZ10 DBJ10 CX10 CJ10 NM10 NUMANG20 LD30 QD20 DZ30",
        "PJGL5 SJJQ10 LS20 QHZJ20 YJCL10 SGZS15 DHZJ10 TFZL10 JZ10 XY15 ZZ15 NUMANG10 XFZ20 CZ25 CJ15 NM15 BJ20 ZH25",
        "SJJQ10 QHSL5 CJB10 SLYS15 QHQS20 YJCL10 SGZS15 XY5 ZZ5 SQZW10 SCZY15 WXSJ20 SP10 KB15 MH20",
        "YJCL5 SGZS10 SQZW10 WXSJ15 QTZL15 XZ5 SP10 WW20 SH20 NJ25 YY10",
    ];

    [Fact]
    public void Every_profession_has_the_point_requirements_of_its_own_texts()
    {
        for (int profession = 1; profession <= WorkStuntTree.Professions; profession++)
        {
            string found = string.Join(' ', WorkStuntCatalog.Nodes.Values.Where(n => n.Profession == profession && n.Points > 0)
                .Select(n => n.Key["WORK_USKILL_".Length..] + n.Points).Order(StringComparer.Ordinal));
            Assert.Equal(string.Join(' ', Points[profession].Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)), found);
        }
    }

    [Fact]
    public void Requirements_and_highest_levels_differ_by_profession()
    {
        Assert.Equal([(K("SP"), 1)], Node(5, "SH").Requires);
        Assert.Equal([(K("XZ"), 3)], Node(5, "SP").Requires);
        Assert.Empty(Node(4, "SP").Requires);
        Assert.Equal([(K("FQH"), 5)], Node(5, "CTQH").Requires);
        Assert.Equal([(K("CTQH"), 5)], Node(5, "SSQH").Requires);
        Assert.Equal([(K("KB"), 3)], Node(2, "LD").Requires);
        Assert.Contains((K("QHJB"), 3), Node(1, "MZJ").Requires);
        Assert.Equal([5, 5, 3, 3, 2], Enumerable.Range(1, 5).Select(p => Node(p, "SGZS").MaxLevel));
        Assert.Null(WorkStuntCatalog.Node(1, K("FH")));
        Assert.Equal(0, WorkStuntCatalog.Node(3, "WORK_MAKE_METAL")!.Points);
    }

    [Fact]
    public void Every_skill_can_be_reached_with_the_points_of_a_top_level_profession()
    {
        foreach (WorkStuntNode node in WorkStuntCatalog.Nodes.Values)
        {
            foreach ((string other, int level) in node.Requires)
            {
                WorkStuntNode? below = WorkStuntCatalog.Node(node.Profession, other);
                Assert.True(below != null && below.MaxLevel >= level, $"{node.Profession} {node.Key} asks for {other} {level}");
                Assert.Equal(WorkStuntCatalog.Find(node.Key)!.Pool, WorkStuntCatalog.Find(other)!.Pool);
            }
            // learn everything else on the page that opens, then the skill itself must be open
            var levels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string pool = WorkStuntCatalog.Find(node.Key)!.Pool;
            string[] page = WorkStuntCatalog.Nodes.Values.Where(n => n.Profession == node.Profession && n != node && WorkStuntCatalog.Find(n.Key)!.Pool == pool).Select(n => n.Key).ToArray();
            while (WorkStuntTree.Next(node.Profession, levels, node.Key) != null && page.FirstOrDefault(k => WorkStuntTree.Next(node.Profession, levels, k) == null) is { } next)
                levels[next] = levels.GetValueOrDefault(next) + 1;
            Assert.True(WorkStuntTree.Next(node.Profession, levels, node.Key) == null, $"{node.Profession} {node.Key} never opens");
        }
    }

    [ClientInstallFact]
    public async Task A_skill_opens_once_enough_points_are_spent_on_its_page_in_any_order()
    {
        using var client = await JoinAsync("pointgate");
        On(s =>
        {
            s.SelectWork(5);
            Research070Helpers.SetVocation(s.Context, s, 120);
            int land = s.WorkPoints("Land");
            // Magic: 5 points on the page
            string refused = s.RaiseWorkStunts([(K("XZ"), 1)]);
            Assert.Contains("needs 5 points spent on Land Battle skills first (0 so far)", refused);
            // points of another page do not count
            Assert.StartsWith("You learn", s.RaiseWorkStunts([(K("YLS"), 5)]));
            Assert.Contains("(0 so far)", s.RaiseWorkStunts([(K("XZ"), 1)]));
            Assert.Equal(land, s.WorkPoints("Land"));

            // the gated skill named first, its foundation in the same confirmation
            Assert.StartsWith("You learn", s.RaiseWorkStunts([(K("SP"), 1), (K("XZ"), 3), (K("JIJIU"), 5), (K("RQ"), 2)]));
            Assert.Equal((1, 3, land - 11), (s.WorkStuntLevel(K("SP")), s.WorkStuntLevel(K("XZ")), s.WorkPoints("Land")));

            // one skill that cannot be learned refuses the whole confirmation
            Assert.Contains("needs 20 points", s.RaiseWorkStunts([(K("RQ"), 1), (K("SH"), 1)]));
            Assert.Equal(2, s.WorkStuntLevel(K("RQ")));
        });
    }

    [ClientInstallFact]
    public async Task What_was_learned_before_stays_and_only_the_next_level_asks()
    {
        using var client = await JoinAsync("pointkept");
        On(s =>
        {
            s.SelectWork(3);
            Research070Helpers.SetVocation(s.Context, s, 120);
            s.Character.UniqueSkills.Add(new() { Key = K("XY"), Level = 1 });
            s.Character.UniqueSkills.Add(new() { Key = K("SGZS"), Level = 5 });
            Assert.Contains("needs 15 points", s.RaiseWorkStunts([(K("XY"), 1)]));
            Assert.Contains("highest level (3)", s.RaiseWorkStunts([(K("SGZS"), 1)]));
            Assert.Contains("not a special skill of your profession", s.RaiseWorkStunts([(K("FH"), 1)]));
            Assert.Equal((1, 5), (s.WorkStuntLevel(K("XY")), s.WorkStuntLevel(K("SGZS"))));
        });
    }

    [ClientInstallFact]
    public async Task The_route_window_gets_the_tree_of_the_profession()
    {
        using var client = await JoinAsync("pointtree");
        var scripts = new List<string>();
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        client.Command("SelectWork 4");
        Assert.True(await client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(t => t.StartsWith("PopSelectWorkWnd", StringComparison.Ordinal)); }, TimeSpan.FromSeconds(10)), "no window");
        lock (scripts)
        {
            string[] words = scripts.Where(t => t.StartsWith("usRoute", StringComparison.Ordinal)).SelectMany(t => t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)).ToArray();
            Assert.Equal(WorkStuntCatalog.Nodes.Values.Count(n => n.Profession == 4) * 4, words.Length);
            int at = Array.IndexOf(words, K("KB"));
            Assert.Equal(["15", K("SP") + "=1"], words[(at + 2)..(at + 4)]);
            Assert.True(scripts.FindIndex(t => t.StartsWith("usRoute", StringComparison.Ordinal)) < scripts.FindIndex(t => t.StartsWith("PopSelectWorkWnd", StringComparison.Ordinal)));
        }
    }

    private string _name = "";

    private async Task<OpenVCO.Client.GameClient> JoinAsync(string account)
    {
        _name = account;
        var client = new OpenVCO.Client.GameClient(new OpenVCO.Client.GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        return client;
    }

    private void On(Action<ClientSession> action)
    {
        World world = _fixture.Server!.Context.World;
        lock (world.Sync) action(world.Sessions.Last(s => s.InWorld && s.Name.Equals(_name, StringComparison.OrdinalIgnoreCase)));
    }
}
