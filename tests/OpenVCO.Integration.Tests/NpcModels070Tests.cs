using System.Text.Json;
using OpenVCO.Formats;
using OpenVCO.Formats.Actors;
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
