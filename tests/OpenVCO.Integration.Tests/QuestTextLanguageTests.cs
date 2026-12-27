using System.Reflection;
using System.Text.Json;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Quest texts in the player's language (docs/i18n.md "Names in quest texts"): the personal names put into them ("Andreas the
/// Skill Tutor") must not hide them from the tables, and an objective is said piece by piece.
/// </summary>
[Collection("server")]
public sealed class QuestTextLanguageTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static object Log(ClientSession me, QuestDefinition quest)
        => typeof(ClientSession).GetMethod("JournalTask", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(me, [quest, new QuestProgress { Id = quest.Id, Date = "2026-12-24" }])!;

    private static string Closing(ClientSession me, QuestDefinition quest)
        => (string)typeof(ClientSession).GetMethod("ClosingWords", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(me, [quest])!;

    private static string Field(object task, string name) => (string)task.GetType().GetProperty(name)!.GetValue(task)!;

    /// <summary>What a task asks for as a bare list ("Bring me 40 Mutton, 40 Beef.") has one sentence with a hole in the tables.</summary>
    [ClientInstallFact]
    public async Task Bare_lists_of_wanted_goods_are_said_in_every_language()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "itlistlang", Password = "secret" });
        await client.JoinAsync("Itlistlang");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        ServerContext context = fixture.Server.Context;
        var failures = new List<string>();
        lock (context.World.Sync)
        {
            ClientSession me = context.World.FindPlayer("Itlistlang")!;
            var lists = QuestBook.For(context.Settings).Quests.Select(q => q.Offer ?? "")
                .Where(o => System.Text.RegularExpressions.Regex.IsMatch(o, @"^(Bring me \d+ [A-Z][^.;:!?]*|Earn \d+ silver coins more than you have now, then come back to me)\.$")).Distinct().ToList();
            Assert.True(lists.Count >= 50, "bare lists: " + lists.Count);
            // a list with a translation of its own may bend the names as its language wants ("Äpfel")
            using JsonDocument table = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n", "en", "quests.json")));
            var own = table.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
            foreach (string language in new[] { "de", "fr", "es", "tr", "zh" })
            {
                me.Language = language;
                foreach (string offer in lists)
                {
                    string said = me.Tr(offer);
                    if (said == offer || said.Contains("Bring me") || said.Contains('{')) { failures.Add($"{language}: {offer} -> {said}"); continue; }
                    if (own.Contains(offer)) continue;
                    foreach (System.Text.RegularExpressions.Match article in System.Text.RegularExpressions.Regex.Matches(offer, @"(?<=\d )\p{Lu}.+?(?=, \d|\.$)"))
                        if (me.Tr(article.Value) != article.Value && !said.Contains(me.Tr(article.Value))) failures.Add($"{language}: {article.Value} stays in {said}");
                }
                output.WriteLine($"{language}: {string.Join(" | ", lists.Where(o => !own.Contains(o)).Select(me.Tr))}");
            }
            me.Language = "en";
        }
        foreach (string failure in failures) output.WriteLine(failure);
        Assert.Empty(failures);
    }

    [ClientInstallFact]
    public async Task Quest_texts_with_personal_names_and_objectives_are_said_in_every_language()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "itquestlang", Password = "secret" });
        await client.JoinAsync("Itquestlang");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        ServerContext context = fixture.Server.Context;
        var failures = new List<string>();
        lock (context.World.Sync)
        {
            ClientSession me = context.World.FindPlayer("Itquestlang")!;
            List<QuestDefinition> quests = QuestBook.For(context.Settings).Quests.ToList();
            var english = quests.ToDictionary(q => q.Id, q => (Offer: me.QuestOffer(q), Task: Log(me, q), Closing: Closing(me, q)));
            Assert.Contains("Andreas the Skill Tutor", Field(english[741].Task, "Description"));
            Assert.Equal("Learn a skill from a Skill Tutor, then return to Verne the Profession Mentor.", Field(english[741].Task, "Objective"));
            foreach (string language in new[] { "de", "fr", "es", "tr", "zh" })
            {
                me.Language = language;
                int before = failures.Count;
                foreach (QuestDefinition quest in quests)
                {
                    object task = Log(me, quest);
                    void Check(string what, string was, string now)
                    {
                        if (was.Length > 0 && was == now && was.Any(char.IsLetter)) failures.Add($"{language} {quest.Id} {what}: {now}");
                        // English words left inside a translated sentence
                        else if (System.Text.RegularExpressions.Regex.IsMatch(now, @"\b(then return|the|with|from|defeat|Learn a|your)\b")) failures.Add($"{language} {quest.Id} {what} half: {now}");
                        else if (System.Text.RegularExpressions.Regex.IsMatch(now, @"\([^()]*\([^()]*\)\)|（[^（）]*（") || what == "objective" && now.EndsWith("..")) failures.Add($"{language} {quest.Id} {what} name in a name: {now}");
                        else if (me.Tr(now) != now) failures.Add($"{language} {quest.Id} {what} changes when it is sent: {now} -> {me.Tr(now)}");
                    }
                    foreach (object contact in (Array)task.GetType().GetProperty("Contacts")!.GetValue(task)!)
                    {
                        // the client links the person's name in the objective: it must stand there as the contact has it
                        string said = Field(contact, "Said"), alone = me.Tr(Field(contact, "PersonalName") is { Length: > 0 } personal ? personal : Field(contact, "Name"));
                        if ((int)contact.GetType().GetProperty("Id")!.GetValue(contact)! == quest.ReturnTo && !Field(task, "Objective").Contains(said, StringComparison.OrdinalIgnoreCase)
                            && !Field(task, "Objective").Contains(alone, StringComparison.OrdinalIgnoreCase))
                            failures.Add($"{language} {quest.Id} no link: {said} in {Field(task, "Objective")}");
                    }
                    Check("offer", english[quest.Id].Offer, me.QuestOffer(quest));
                    Check("closing words", english[quest.Id].Closing, Closing(me, quest));
                    Check("description", Field(english[quest.Id].Task, "Description"), Field(task, "Description"));
                    Check("objective", Field(english[quest.Id].Task, "Objective"), Field(task, "Objective"));
                    // the skill of the experience too ("4,000,000 Eloquence EXP" stood in every language)
                    string reward = Field(task, "Reward");
                    if (System.Text.RegularExpressions.Regex.IsMatch(reward, @"\d [A-Z][A-Za-z\- ]* EXP\b|\b(Eloquence|Sea Battle|total skill|ship Maneuverability|Mining|Sewing)\b")) failures.Add($"{language} {quest.Id} reward half: {reward}");
                    if (me.Tr(reward) != reward) failures.Add($"{language} {quest.Id} reward changes when it is sent: {reward} -> {me.Tr(reward)}");
                }
                output.WriteLine($"{language}: {failures.Count - before} of {quests.Count} quests x 5 texts; " + string.Join(" | ", quests.Where(q => q.Skill.Length > 0).GroupBy(q => q.Skill).Select(g => me.QuestReward(g.First(), own: true))));
                output.WriteLine($"   {Field(Log(me, quests.First(q => q.Id == 741)), "Objective")} | {Field(Log(me, quests.First(q => q.Id == 741)), "Description")} | {me.Tr("Verne, Profession Mentor")} | {me.Tr("Andreas, Skill Tutor")}");
            }
            me.Language = "en";
        }
        foreach (string failure in failures) output.WriteLine(failure);
        Assert.Empty(failures);
    }
}
