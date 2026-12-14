using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The Skill Tutor window's server side (dlgSkillTutor: Skill / Stunt / Title tabs): the 0.70 title ladder (Eloquence 11 ->
/// "Merchant" for 3,500 silver, then "Profiteer" at 31 ...), stunt learning with skill points, effacing a stunt for the
/// 0.70 price (90 item mall points, its points free again), and the special-skill list sent in several packets.
/// </summary>
[Collection("server")]
public sealed class SkillTutorTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public SkillTutorTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    private async Task<(GameClient Client, List<string> Scripts)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var scripts = new List<string>();
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return (client, scripts);
    }

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.First(s => s.InWorld && s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The Athens City skill tutor (npcs.json 100): the Skill Tutor requests need one within reach.</summary>
    private static NpcDefinition Tutor(ClientSession s) => s.Context.Data.Npcs[100];

    private static void StandAtTutor(ClientSession s, float away = 2f)
    {
        NpcDefinition tutor = Tutor(s);
        if (s.Scene != tutor.Scene) s.EnterScene(tutor.Scene, new System.Numerics.Vector3(tutor.X + away, tutor.Y, tutor.Z));
        s.TeleportTo(tutor.X + away, tutor.Z);
    }

    private static string? Last(List<string> scripts, string verb)
    {
        lock (scripts) return scripts.LastOrDefault(text => ScriptCommand.Parse(text).Verb == verb);
    }

    private static async Task<string> NextList(GameClient client, List<string> scripts, string verb, Func<string, bool> until)
    {
        string? found = null;
        Assert.True(await client.PumpUntilAsync(() => (found = Last(scripts, verb)) != null && until(found), Wait), verb + " not received: " + Last(scripts, verb));
        return found!;
    }

    [Fact]
    public void Every_skill_has_five_titles_one_per_milestone()
    {
        var rules = new SkillRules();
        Assert.Equal(17, SkillTitles.Skills.Count());
        foreach (string skill in SkillTitles.Skills) Assert.Equal(rules.TitleFees.Count, SkillTitles.Of(skill).Count);
        Assert.Equal(["Merchant", "Profiteer", "Merchant Prince", "Tycoon", "Sea Trading King"], SkillTitles.Of("SKILL_SPEECHCRAFT"));
        Assert.Equal(90, rules.ForgetStuntPoints);
        Assert.Equal(90, rules.DemotePoints);
    }

    [ClientInstallFact]
    public async Task Title_tab_offers_the_next_title_of_the_ladder_and_applying_pays_for_it()
    {
        (GameClient client, List<string> scripts) = await JoinAsync("tutortitle");
        using GameClient _ = client;
        int reputation = OnServer(client, s =>
        {
            StandAtTutor(s);
            s.GrantSkill("SKILL_SPEECHCRAFT", 11);
            s.SetMoney(100000);
            s.Character.Titles.RemoveAll(t => SkillTitles.Of("SKILL_SPEECHCRAFT").Contains(t));
            s.OpenSkillTutor();
            return s.Character.Reputation;
        });
        string list = await NextList(client, scripts, "laTitle", text => text.Contains("SKILL_SPEECHCRAFT"));
        ScriptCommand cmd = ScriptCommand.Parse(list);
        int at = Array.IndexOf(cmd.Words, "SKILL_SPEECHCRAFT");
        Assert.Equal("Merchant", cmd.Words[at + 1]);
        Assert.Equal(3500, cmd.Int(at + 2));
        Assert.Equal(11, cmd.Int(at + 3));

        lock (scripts) scripts.Clear();
        OnServer(client, s => s.TutorCommand(4, "SKILL_SPEECHCRAFT"));
        list = await NextList(client, scripts, "laTitle", text => text.Contains("Profiteer"));
        OnServer(client, s =>
        {
            Assert.Contains("Merchant", s.Character.Titles);
            Assert.Equal(100000 - 3500, s.Money);
            Assert.Equal(reputation + 35, s.Character.Reputation);
            return 0;
        });
        cmd = ScriptCommand.Parse(list);
        at = Array.IndexOf(cmd.Words, "SKILL_SPEECHCRAFT");
        Assert.Equal(60000, cmd.Int(at + 2));
        Assert.Equal(31, cmd.Int(at + 3));

        // Profiteer needs Eloquence 31: refused, nothing paid
        OnServer(client, s =>
        {
            s.TutorCommand(4, "SKILL_SPEECHCRAFT");
            Assert.DoesNotContain("Profiteer", s.Character.Titles);
            Assert.Equal(100000 - 3500, s.Money);
            return 0;
        });

        // a title name with blanks survives the word list ("Merchant Prince")
        OnServer(client, s =>
        {
            s.GrantSkill("SKILL_SPEECHCRAFT", 51);
            s.Character.Titles.Add("Profiteer");
            s.OpenSkillTutor();
            return 0;
        });
        list = await NextList(client, scripts, "laTitle", text => ScriptCommand.Parse(text).Words.Contains("Merchant Prince"));
        Assert.Contains("280000", list);
    }

    [ClientInstallFact]
    public async Task Stunts_are_learned_with_skill_points_and_effacing_gives_the_points_back_for_90_item_mall_points()
    {
        (GameClient client, List<string> scripts) = await JoinAsync("tutorstunt");
        using GameClient _ = client;
        OnServer(client, s =>
        {
            StandAtTutor(s);
            s.GrantSkill("SKILL_HAND", 9);
            s.Character.UniqueSkills.RemoveAll(e => ClientSession.StuntSkill(e.Key) == "SKILL_HAND");
            s.SetMoney(100000);
            s.Character.GamePoints = 100;
            int points = s.SkillPoints("SKILL_HAND");
            Assert.True(points >= 2, "points " + points);
            s.TutorCommand(3, "US_HAND1");
            Assert.Equal(1, s.UniqueSkillLevel("US_HAND1"));
            Assert.Equal(points - 1, s.SkillPoints("SKILL_HAND"));
            s.TutorCommand(3, "US_HAND1");
            Assert.Equal(2, s.UniqueSkillLevel("US_HAND1"));
            Assert.Equal(points - 2, s.SkillPoints("SKILL_HAND"));

            s.TutorCommand(6, "US_HAND1");
            Assert.Equal(0, s.UniqueSkillLevel("US_HAND1"));
            Assert.Equal(points, s.SkillPoints("SKILL_HAND"));
            Assert.Equal(10, s.Character.GamePoints);

            // not enough item mall points: the stunt stays
            s.TutorCommand(3, "US_HAND1");
            s.TutorCommand(6, "US_HAND1");
            Assert.Equal(1, s.UniqueSkillLevel("US_HAND1"));
            return 0;
        });
        string list = await NextList(client, scripts, "laUSkill", text => text.Contains("US_HAND1"));
        ScriptCommand cmd = ScriptCommand.Parse(list);
        int at = Array.IndexOf(cmd.Words, "US_HAND1");
        Assert.Equal("SKILL_HAND", cmd.Words[at - 1]);
        Assert.Equal(1, cmd.Int(at + 1));
        Assert.True(cmd.Int(at + 3) >= 1, "top level");
        Assert.True(cmd.Int(at + 4) >= 1, "skill level for the next level");
    }

    [ClientInstallFact]
    public async Task Tutor_requests_are_refused_away_from_a_skill_tutor()
    {
        (GameClient client, List<string> _) = await JoinAsync("tutorfar");
        using GameClient __ = client;
        OnServer(client, s =>
        {
            s.GrantSkill("SKILL_SPEECHCRAFT", 11);
            s.GrantSkill("SKILL_HAND", 9);
            s.Character.Titles.RemoveAll(t => SkillTitles.Of("SKILL_SPEECHCRAFT").Contains(t));
            s.Character.UniqueSkills.RemoveAll(e => ClientSession.StuntSkill(e.Key) == "SKILL_HAND");
            s.SetMoney(100000);

            // same scene, out of reach: no lesson, stunt or title, nothing paid
            StandAtTutor(s, ClientSession.TutorReach + 15f);
            Assert.False(s.NearSkillTutor());
            Assert.True(s.TutorCommand(1, "SKILL_MINING"));
            s.TutorCommand(3, "US_HAND1");
            s.TutorCommand(4, "SKILL_SPEECHCRAFT");
            Assert.Equal(0, s.SkillLevel("SKILL_MINING"));
            Assert.Equal(0, s.UniqueSkillLevel("US_HAND1"));
            Assert.DoesNotContain("Merchant", s.Character.Titles);
            Assert.Equal(100000, s.Money);

            // another scene: refused as well
            s.EnterScene(1024002);
            Assert.False(s.NearSkillTutor());
            s.TutorCommand(3, "US_HAND1");
            Assert.Equal(0, s.UniqueSkillLevel("US_HAND1"));

            // next to the tutor: accepted
            StandAtTutor(s);
            Assert.True(s.NearSkillTutor());
            s.TutorCommand(3, "US_HAND1");
            Assert.Equal(1, s.UniqueSkillLevel("US_HAND1"));
            s.TutorCommand(4, "SKILL_SPEECHCRAFT");
            Assert.Contains("Merchant", s.Character.Titles);
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task A_long_special_skill_list_goes_out_in_several_packets_with_every_stunt()
    {
        (GameClient client, List<string> scripts) = await JoinAsync("tutorlong");
        using GameClient _ = client;
        int expected = OnServer(client, s =>
        {
            foreach (string skill in SkillTitles.Skills) if (s.SkillLevel(skill) <= 0) s.GrantSkill(skill, 1);
            s.OpenSkillTutor();
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Last(scripts, "laTitle") != null, Wait), "no tutor lists");
        List<string> parts;
        lock (scripts) parts = scripts.Where(text => ScriptCommand.Parse(text).Verb is "laUSkill" or "laUSkill+").ToList();
        Assert.True(parts.Count >= 2, "one packet only: " + parts.Count);
        Assert.Equal("laUSkill", ScriptCommand.Parse(parts[0]).Verb);
        Assert.All(parts, text => Assert.True(text.Length <= 1100, "packet of " + text.Length));
        int entries = parts.Sum(text => ScriptCommand.Parse(text).Words.Length) / 6;
        Assert.True(entries >= 50, "stunts listed: " + entries);
        Assert.Contains(parts, text => text.Contains("US_SHIPBUILDING2"));
    }
}
