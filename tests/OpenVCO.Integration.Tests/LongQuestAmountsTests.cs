using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The smaller amounts of the long tasks (data/game/research-070/quest-amounts-reborn.json): what each costs, in silver (failed
/// crafts counted) and in hours at the hourly silver of its level, against what it pays; and the offer names the amount in six
/// languages. None may pay more than twice an ordinary hour's silver, none that pays in silver may cost three times its pay.</summary>
[Collection("server")]
public sealed class LongQuestAmountsTests(ServerFixture fixture, ITestOutputHelper output)
{
    /// <summary>These pay with a drawing, experience or an article, never with silver worth the work: no amount cures that.</summary>
    private static readonly int[] PaidOtherwise = [76, 240, 257, 548, 75303, 80103];

    [Client070InstallFact]
    public async Task What_a_shortened_task_costs_and_pays()
    {
        ServerContext context = fixture.Server!.Context;
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "longtasks", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync("longtasks");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        using JsonDocument table = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "quest-amounts-reborn.json")));
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer("longtasks")!;
            var audit = new QuestAudit(context, s);
            var faults = new List<string>();
            foreach (JsonElement row in table.RootElement.GetProperty("Amounts").EnumerateArray())
            {
                QuestDefinition q = audit.Book.Find(row.GetProperty("Id").GetInt32())!;
                int level = Math.Max(audit.LevelOf(q), q.MinSkills.Where(m => m.Key.StartsWith("SKILL_", StringComparison.Ordinal)).Select(m => m.Value).DefaultIfEmpty(1).Max());
                (double silver, double seconds) = (q.Fee, 0);
                foreach ((string item, int amount) in q.Requires.Count > 0 ? q.Requires.Select(r => (r.Name, r.Amount)).ToList() : [(q.Item, q.Count)])
                    if (audit.CostOf(item, level) is { } cost) (silver, seconds) = (silver + cost.Silver * amount, seconds + cost.Seconds * amount);
                foreach (JsonProperty item in row.GetProperty("Items").EnumerateObject())
                    Assert.Equal(item.Value.GetInt32(), q.Requires.FirstOrDefault(r => r.Name == item.Name)?.Amount ?? (q.Item == item.Name ? q.Count : 0));
                double wage = ShopMadePrices.HourlyAt(context.Data.Rules.Economy, level), work = seconds / 3600 * wage;
                double pays = q.Gold + q.RewardItems.Sum(r => (double)context.Data.SellBackOf(r.Name, true) * r.Amount);
                output.WriteLine($"R|{q.Id}|{q.Name}|{level}|{seconds / 3600:0.0}|{silver:0}|{work:0}|{pays:0}|{(silver + work) / Math.Max(1, pays):0.00}|exp {q.Experience} {q.Skill} rep {q.Reputation} {string.Join(", ", q.RewardItems.Select(r => context.Data.NameOf(r.Name)))}");
                if (seconds > 15 * 3600) faults.Add($"{q.Id} still takes {seconds / 3600:0.0} h");
                if (!PaidOtherwise.Contains(q.Id) && silver + work > 3 * pays) faults.Add($"{q.Id} costs {(silver + work) / pays:0.0} times its pay");
                if (pays - silver > 2 * work) faults.Add($"{q.Id} pays {(pays - silver) / work:0.0} times an ordinary hour");
                foreach (string language in new[] { "en", "de", "es", "fr", "tr", "zh" })
                {
                    s.Language = language;
                    string offer = s.QuestOffer(q);
                    if (language is "en" or "zh" or "tr") output.WriteLine($"O|{q.Id}|{language}|{offer}");
                    foreach ((string was, string now) in q.Numbers)
                    {
                        bool Has(string number) => Regex.IsMatch(offer, $@"(?<![\d.,]){number}(?![.,]?\d)");
                        if (Has(was) || !Has(now)) faults.Add($"{q.Id} {language}: \"{offer}\"");
                    }
                    if (language != "en" && row.TryGetProperty("Offer", out JsonElement own) && offer == own.GetString()) faults.Add($"{q.Id} {language}: not translated");
                }
                s.Language = "en";
            }
            Assert.True(faults.Count == 0, string.Join("\n", faults));
        }
    }
}
