using OpenVCO.Client;
using OpenVCO.Formats.I18n;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The skills of worn articles ("Skill: ..."): each does what its name and its tooltip say.</summary>
[Collection("server")]
public sealed class ArticleSkillTests
{
    private readonly ServerFixture _fixture;

    public ArticleSkillTests(ServerFixture fixture) => _fixture = fixture;

    /// <summary>Every article with a skill tells what it does, from the values the server applies: a sentence, the numbers, and
    /// how it is used. A value no sentence knows, or a table that is not the server's, fails here.</summary>
    [Fact]
    public void Every_article_skill_is_explained_with_the_numbers_the_server_uses()
    {
        BuffCatalog buffs = _fixture.Server!.Context.Data.Buffs;
        Dictionary<string, string> table = FlatJson.Parse(File.ReadAllText(Path.Combine(GeneratedContent.Folder(_fixture.Server!.Context.Settings), ArticleSkill.File)));
        Assert.True(buffs.ItemSkills.Count > 500, buffs.ItemSkills.Count + " skill articles");
        var faults = new List<string>();
        foreach ((string article, string key) in buffs.ItemSkills)
        {
            BuffDefinition buff = buffs.Find(key)!;
            ArticleSkill? skill = ArticleSkill.Of(table, article);
            if (skill == null || table[key] != ArticleSkill.Line(buff.Effects, buff.Seconds, buff.Cooldown, buff.SpCost)) { faults.Add(article + " " + key + ": not the server's values"); continue; }
            List<string> lines = skill.Lines(text => text);
            string all = string.Join(" ", lines);
            foreach ((string stat, int value) in buff.Effects)
                if (value != 0 && !ArticleSkill.SheetOnly.Contains(stat) && !System.Text.RegularExpressions.Regex.IsMatch(all, @"(?<!\d)" + value + @"(?!\d)")) faults.Add($"{key}: {stat} {value} is not told: {all}");
            string how = buff.Active ? $"lasts {buff.Seconds} s, is ready again after {buff.Cooldown} s and costs {buff.SpCost} SP" : ArticleSkill.WornLine;
            if (lines.Count < 2 || !lines[^1].Contains(how)) faults.Add($"{key}: how it works: {all}");
            if (all.Contains('{')) faults.Add($"{key}: {all}");
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults.Distinct().Take(30)));
        Assert.Equal(["At sea: enemy cannons' chance to hit your ship is 15 points lower.", ArticleSkill.WornLine], ArticleSkill.Of(table, "IDName_XZB001061")!.Lines(text => text));
    }

    [Fact]
    public void The_skill_sentences_stand_in_every_language()
    {
        foreach (string language in new[] { "de", "es", "fr", "tr", "zh" })
        {
            Dictionary<string, string> table = FlatJson.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n", language, "client-ui.json")));
            foreach (string text in ArticleSkill.Texts) Assert.True(table.TryGetValue(text, out string? own) && own != text, language + ": " + text);
        }
    }

    /// <summary>Soldier96 2026-12-26: "Bombardment Evading" of the navy hats made the wearer's own guns miss.</summary>
    [Fact]
    public async Task A_navy_hat_makes_enemy_cannons_miss_and_leaves_the_own_guns_alone()
    {
        ServerContext context = _fixture.Server!.Context;
        Assert.Equal(20, context.Data.Buffs.ItemSkills.Count(pair => pair.Value == "BF0021"));
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "navyhat1", Password = "secret" });
        await client.JoinAsync("navyhat1");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        lock (context.World.Sync)
        {
            ClientSession session = context.World.Sessions.Last(s => s.InWorld && s.Name.Equals("navyhat1", StringComparison.OrdinalIgnoreCase));
            var rules = SeaWorld.Of(context).Data.Rules;
            Dictionary<int, ItemStack> worn = session.Character.Bags![ViewId.Equipped];
            worn.Clear();
            int own = session.CannonAccuracy(rules);
            Assert.Equal(60, session.HitPercentAgainstMe(60));
            worn[1] = new ItemStack { Name = "IDName_XZB001061", Amount = 1 };
            Assert.Equal(own, session.CannonAccuracy(rules));
            Assert.Equal(45, session.HitPercentAgainstMe(60)); // NPC guns and other captains' guns both ask here
            worn[1] = new ItemStack { Name = "IDName_XZB001021", Amount = 1 }; // Fusillade: the wearer's own guns
            Assert.Equal(own + 15, session.CannonAccuracy(rules));
            Assert.Equal(60, session.HitPercentAgainstMe(60));
            worn.Clear();
        }
    }
}
