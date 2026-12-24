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

    private static string Field(object task, string name) => (string)task.GetType().GetProperty(name)!.GetValue(task)!;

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
            var english = quests.ToDictionary(q => q.Id, q => (Offer: me.QuestOffer(q), Task: Log(me, q)));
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
                    Check("description", Field(english[quest.Id].Task, "Description"), Field(task, "Description"));
                    Check("objective", Field(english[quest.Id].Task, "Objective"), Field(task, "Objective"));
                }
                output.WriteLine($"{language}: {failures.Count - before} of {quests.Count} quests x 3 texts");
                output.WriteLine($"   {Field(Log(me, quests.First(q => q.Id == 741)), "Objective")} | {Field(Log(me, quests.First(q => q.Id == 741)), "Description")} | {me.Tr("Verne, Profession Mentor")} | {me.Tr("Andreas, Skill Tutor")}");
            }
            me.Language = "en";
        }
        foreach (string failure in failures) output.WriteLine(failure);
        Assert.Empty(failures);
    }
}
