using System.Reflection;
using System.Text;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Formats.Scenes;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The companies' stories as they are written (docs/design/company-quests-facts.md): the talks hang together, what is said is
/// remembered, and rooms and articles know them.</summary>
public sealed class CompanyStoryTextTests
{
    private static string Data(string file) => Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", file);

    private static List<QuestDefinition> Stories()
        => JsonSerializer.Deserialize<List<QuestDefinition>>(File.ReadAllText(Data("company-quests.json")), EmulatorSettings.Json)!;

    private static List<CompanyDefinition> Companies()
        => JsonSerializer.Deserialize<CompanyBook>(File.ReadAllText(Data("companies.json")), EmulatorSettings.Json)!.Companies;

    /// <summary>Pages that can still come to one of the ends, whatever has been said before.</summary>
    private static HashSet<string> Leading(List<TalkNode> talk, string end)
    {
        var good = new HashSet<string> { end };
        while (talk.Count(page => !good.Contains(page.Id) && page.Answers.Any(a => a.When.Length == 0 && good.Contains(a.To)) && good.Add(page.Id)) > 0) { }
        return good;
    }

    [Fact]
    public void Every_talk_leads_to_its_end_and_no_page_is_lost()
    {
        var problems = new List<string>();
        foreach (QuestDefinition quest in Stories())
            foreach ((List<TalkNode> talk, string end) in new[] { (quest.OfferTalk, "accept"), (quest.DoneTalk, "done") })
            {
                if (talk.Count == 0) continue;
                HashSet<string> good = Leading(talk, end);
                problems.AddRange(talk.Where(page => !good.Contains(page.Id)).Select(page => $"{quest.Id} {page.Id}: no way on to \"{end}\""));
                foreach (TalkNode page in talk)
                    foreach (TalkReply answer in page.Answers)
                        if (answer.To is not ("accept" or "leave" or "done") && talk.All(p => p.Id != answer.To)) problems.Add($"{quest.Id} {page.Id}: \"{answer.Text}\" leads to {answer.To}");
                problems.AddRange(talk.Where(p => p.Id != "start" && !talk.Any(q => q.Answers.Any(a => a.To == p.Id))).Select(p => $"{quest.Id} {p.Id}: nobody comes here"));
                problems.AddRange(talk.Where(p => p.Answers.Count > ClientSession.StoryAnswers).Select(p => $"{quest.Id} {p.Id}: too many answers"));
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void What_is_said_is_remembered_and_what_is_remembered_comes_back()
    {
        List<QuestDefinition> stories = Stories();
        List<TalkNode> pages = stories.SelectMany(q => q.OfferTalk.Concat(q.DoneTalk)).ToList();
        var said = pages.SelectMany(p => p.Answers).Select(a => a.Remember).Where(w => w.Length > 0).ToHashSet();
        var asked = pages.SelectMany(p => p.Instead.Select(i => i.When).Concat(p.Answers.Select(a => a.When)))
            .Concat(Companies().SelectMany(c => c.People).SelectMany(p => p.Lines).Select(l => l.When)).Where(w => w.Length > 0).Select(w => w.TrimStart('!')).ToHashSet();
        Assert.Empty(said.Except(asked));
        Assert.Empty(asked.Except(said).Where(w => !(w[0] == 'q' && int.TryParse(w.AsSpan(1), out int id) && stories.Any(q => q.Id == id))));
    }

    /// <summary>What stands in a hall because of a story follows quests that exist.</summary>
    [Fact]
    public void The_rooms_follow_quests_that_exist()
    {
        using JsonDocument rooms = JsonDocument.Parse(File.ReadAllText(Data("rooms/rooms.json")));
        HashSet<string> known = Stories().Select(q => "q" + q.Id).ToHashSet();
        var asked = new List<string>();
        foreach (JsonElement room in rooms.RootElement.GetProperty("Rooms").EnumerateArray())
        {
            if (room.TryGetProperty("Follows", out JsonElement follows))
                asked.AddRange(follows.EnumerateObject().SelectMany(f => f.Value.EnumerateArray()).Select(w => w.GetString()!));
            if (room.TryGetProperty("Finds", out JsonElement finds))
                asked.AddRange(finds.EnumerateObject().Where(f => f.Value.TryGetProperty("When", out _)).SelectMany(f => f.Value.GetProperty("When").EnumerateArray()).Select(w => w.GetString()!.TrimStart('!')));
        }
        Assert.NotEmpty(asked);
        Assert.Empty(asked.Except(known));
    }

    [Fact]
    public void Every_article_of_the_stories_has_its_name_and_every_coat_its_look()
    {
        using JsonDocument table = JsonDocument.Parse(File.ReadAllText(Data("company-articles.json")));
        using JsonDocument looks = JsonDocument.Parse(File.ReadAllText(Data("item-looks.json")));
        JsonElement articles = table.RootElement.GetProperty("Articles");
        var used = Stories().SelectMany(q => q.GiveItems.Concat(q.RewardItems).Concat(q.Requires).Select(i => i.Name).Append(q.Item))
            .Where(key => key.StartsWith("OVR4", StringComparison.Ordinal)).Distinct().ToList();
        Assert.NotEmpty(used);
        Assert.Empty(used.Where(key => !articles.TryGetProperty(key, out _)));
        // the first three ranks are open: their coats are ours to see
        foreach (JsonProperty coat in articles.EnumerateObject().Where(a => a.Value.TryGetProperty("Outfit", out _) && a.Value.GetProperty("Rank").GetInt32() <= 3))
            Assert.True(looks.RootElement.GetProperty("Items").TryGetProperty(coat.Name, out _), coat.Name);
    }
}
