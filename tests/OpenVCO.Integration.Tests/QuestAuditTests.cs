using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Every quest that is offered, by the program of QuestAudit. VCO_WRITE_QUEST_AUDIT=1 writes what it finds to
/// docs/quest-audit-quests.csv.</summary>
[Collection("server")]
public sealed class QuestAuditTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Short = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver { Modifiers = { NoEmptyText } } };

    private static void NoEmptyText(System.Text.Json.Serialization.Metadata.JsonTypeInfo type)
    {
        foreach (var property in type.Properties.Where(p => p.PropertyType == typeof(string))) property.ShouldSerialize = (_, value) => value is string { Length: > 0 };
    }

    [Client070InstallFact]
    public async Task Every_offered_quest_can_be_done_by_the_captain_it_is_offered_to()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        ServerContext context = fixture.Server!.Context;
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "questaudit", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync("questaudit");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        QuestAudit audit;
        List<QuestDefinition> offered;
        lock (context.World.Sync)
        {
            ClientSession session = context.World.FindPlayer("questaudit")!;
            audit = new QuestAudit(context, session);
            offered = audit.Book.Quests.Where(q => !audit.Book.IsHidden(q.Id)).OrderBy(q => q.Id).ToList();
            foreach (QuestDefinition quest in offered) audit.Check(quest);
            audit.CheckChains(offered);
        }
        // what is said: the advice the server shows (data/game/quest-advice.json) against what the simulators find today
        string shipped = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", QuestAdvice.FileName);
        bool write = Environment.GetEnvironmentVariable("VCO_WRITE_QUEST_AUDIT") == "1";
        if (write)
            File.WriteAllText(shipped, "{\n" + string.Join(",\n", audit.Advice.Select(a => $"  \"{a.Key}\": " + JsonSerializer.Serialize(a.Value, Short))) + "\n}\n");
        var said = JsonSerializer.Deserialize<Dictionary<int, QuestAdvice>>(File.ReadAllText(shipped))!;
        audit.MarkSaid(said);
        var findings = audit.Findings.OrderBy(f => f.Grade switch { "stop" => 0, "said" => 1, "hard" => 2, _ => 3 }).ThenBy(f => f.Check, StringComparer.Ordinal).ThenBy(f => f.Level).ThenBy(f => f.Quest).ToList();
        output.WriteLine($"{offered.Count} quests offered, {audit.Book.Quests.Count} in all; " + string.Join(", ", findings.GroupBy(f => (f.Grade, f.Check)).Select(g => $"{g.Key.Grade} {g.Key.Check} {g.Count()}")));
        foreach (QuestFinding f in findings.Where(f => f.Grade == "stop")) output.WriteLine(f.ToString());
        if (write)
        {
            File.WriteAllText(Path.Combine(TestEnvironment.RepositoryRoot, "docs", "quest-audit-quests.csv"), QuestAudit.Csv(findings));
            QuestAudit.WriteReport(TestEnvironment.RepositoryRoot);
        }
        Assert.True(offered.Count > 1000, $"only {offered.Count} quests offered");
        // 115: both 0.70 texts name the five cases of dye, the second beside linen fabric
        var broken = findings.Where(f => f.Grade == "stop" || f.Grade == "hard" && f.Check is "repeat" or "text" or "skill" or "silver" && f.Quest != 115).ToList();
        Assert.True(broken.Count == 0, "a new silent demand or a task twice in a row. If the demand is right, write the advice anew (VCO_WRITE_QUEST_AUDIT=1):\n" + string.Join("\n", broken));
    }
}
