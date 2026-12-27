using System.Text.Json;
using OpenVCO.Formats;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Audio;
using OpenVCO.Formats.Misc;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// NPC models against the 0.70 portrait table (docs/research/bbo-wiki-crossref-npc-models.md): the game shows the portrait of
/// the model it draws, so every NPC's dialogue portrait (Photo, else the model id) must be an icon of the client that belongs
/// to the NPC's model.
/// </summary>
public sealed class NpcModels070Tests
{
    private readonly ITestOutputHelper _output;

    public NpcModels070Tests(ITestOutputHelper output) => _output = output;

    private static IEnumerable<(int Id, string Name, int Model, int Photo)> Npcs()
    {
        string data = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game");
        foreach (string path in new[] { Path.Combine(data, "npcs.json"), Path.Combine(TestEnvironment.GeneratedFolder, "npcs.json") })
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            JsonElement list = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement : doc.RootElement.GetProperty("Npcs");
            foreach (JsonElement npc in list.EnumerateArray())
                yield return (npc.GetProperty("Id").GetInt32(), npc.GetProperty("Name").GetString() ?? "", npc.GetProperty("Model").GetInt32(),
                    npc.TryGetProperty("Photo", out JsonElement photo) && photo.ValueKind == JsonValueKind.Number ? photo.GetInt32() : 0);
        }
    }

    [Client070InstallFact]
    public void Every_npc_portrait_belongs_to_its_model()
    {
        var table = NpcPortraits.Load(new ResourceLocator(TestEnvironment.ClientPath!));
        var npcs = Npcs().ToList();
        var bad = npcs.Where(n => !table.Agree(n.Model, n.Photo)).Select(n => $"{n.Id} {n.Name}: model {n.Model}, portrait {(n.Photo != 0 ? n.Photo : n.Model)}").ToList();
        _output.WriteLine($"{npcs.Count} NPCs, {npcs.Select(n => n.Model).Distinct().Count()} models, {table.Models.Count} people models / {table.Portraits.Count} portraits in the client");
        Assert.True(npcs.Count > 1000, "generated NPCs missing");
        Assert.Empty(bad);
    }

    private static string Sex(int model) => VoicePeople.InTalk(model) switch
    {
        VoiceBody.Woman or VoiceBody.OldWoman => "woman",
        VoiceBody.Man or VoiceBody.OldMan => "man",
        _ => "",
    };

    /// <summary>Nina, the lover of Alse, was a man (Soldier96's pack, 2026-12-26). The voice goes by the model; Lescaut is a boy and has none.</summary>
    [Client070InstallFact]
    public void Model_portrait_voice_and_name_are_all_a_mans_or_all_a_womans()
    {
        var table = NpcPortraits.Load(new ResourceLocator(TestEnvironment.ClientPath!));
        var names = NpcNameTable.Read(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", NpcNameTable.FileName)).GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
        var bad = new List<string>();
        int people = 0;
        foreach (var n in Npcs().Where(n => table.HasModel(n.Model) && n.Id != 29215))
        {
            people++;
            string voice = Sex(n.Model), portrait = Sex(n.Photo != 0 ? n.Photo : table.PortraitOf(n.Model));
            if (voice.Length == 0 || voice != portrait) bad.Add($"{n.Id} {n.Name}: model {n.Model} speaks as '{voice}', portrait '{portrait}'");
            if (!names.TryGetValue(n.Id.ToString(), out NpcNameRow? row) || row.Name.Length == 0) continue;
            // a name from our pools says which it is; so do some words of a 0.70 name
            string name = row.Source.StartsWith("pool: ", StringComparison.Ordinal) ? row.Source.EndsWith("(woman)", StringComparison.Ordinal) ? "woman" : "man"
                : System.Text.RegularExpressions.Regex.IsMatch(n.Name, @"\b(Grandma|Queen|Princess|Lady|Mrs|Miss)\b") ? "woman"
                : System.Text.RegularExpressions.Regex.IsMatch(n.Name, @"\b(Priest|Father|Prince|Sir|Mr|Taoist|God)\b") ? "man" : voice;
            if (name != voice) bad.Add($"{n.Id} {n.Name} ({row.Name}): the name is a {name}'s, the model {n.Model} a {voice}'s");
        }
        _output.WriteLine($"{people} people");
        Assert.True(people > 1000, "people missing");
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Theory]
    [InlineData(28097, "Nina", "woman")]           // "my lover, Nina"
    [InlineData(28098, "Alse", "man")]             // "he is highly skillful"
    [InlineData(28059, "Mila", "woman")]
    [InlineData(28257, "Katty", "woman")]          // "she knows what befell me"
    [InlineData(29205, "Bera", "woman")]           // "the beauty of Beirut"
    [InlineData(29123, "Imin", "man")]             // "her father Imin"
    [InlineData(29202, "Maroondah", "man")]        // "bring them to him"
    [InlineData(29239, "Elizabeth", "woman")]
    [InlineData(29261, "Grandma Li", "woman")]
    [InlineData(28207, "Cervantes", "man")]
    [InlineData(29230, "Priest Spike", "man")]
    [InlineData(28071, "Samaris", "man")]          // "he watches the coves"
    public void People_look_like_what_the_quests_call_them(int id, string name, string sex)
    {
        var npc = Npcs().Single(n => n.Id == id);
        Assert.Equal(name, npc.Name);
        Assert.Equal(sex, Sex(npc.Model));
    }

    [Fact]
    public void Everybody_of_the_look_table_wears_its_model()
    {
        string[] rows = File.ReadAllLines(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "npc-looks.csv")).Skip(1).ToArray();
        Assert.NotEmpty(rows);
        var npcs = Npcs().ToList();
        foreach (string[] c in rows.Select(r => r.Split(',')))
        {
            int model = int.Parse(c[3]);
            Assert.True(npcs.Any(n => n.Name == c[2] && n.Model == model), c[0]);
            Assert.True(c[4] == Sex(model), $"{c[0]}: {model} is no {c[4]}");
        }
    }

    [Client070InstallFact]
    public void The_portrait_table_pairs_look_alike_models()
    {
        var table = NpcPortraits.Load(new ResourceLocator(TestEnvironment.ClientPath!));
        // 3211005 is 3201005 with another action set and has no icon: it shows 3201005's portrait
        Assert.False(table.HasPortrait(3211005));
        Assert.Equal(3201005, table.PortraitOf(3211005));
        Assert.True(table.Agree(3211005, 3201005));
        Assert.False(table.Agree(3201005, 3201016));     // the Athens Blacksmith never shows the Docker's face
        Assert.Equal(3201016, table.ModelOf(3201016));
    }
}
