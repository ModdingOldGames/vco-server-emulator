using System.Text.Json;
using System.Text.Json.Nodes;
using VoyageCentury.Core.Persistence;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>A world saved by a newer program is not opened (AccountRecord.SaveVersion).</summary>
public sealed class NewerSaveTests
{
    /// <summary>A program that does not know what a newer one saved must not start on that world, nor write to it.</summary>
    [Fact]
    public void A_world_of_a_newer_program_is_refused_and_left_alone()
    {
        string folder = TestFolders.New("shipgear-new"), path = Path.Combine(folder, "accounts.json");
        Directory.CreateDirectory(folder);
        string text = JsonSerializer.Serialize(new Dictionary<string, AccountRecord> { ["new"] = new() { SaveVersion = AccountRecord.CurrentSave + 1, Characters = [new CharacterRecord { Name = "N", FullPriceVersion = 0, ShipHullsVersion = 0 }] } }, SavedText.Json);
        File.WriteAllText(path, text);
        Assert.Equal(NewerSaveException.Words, Assert.Throws<NewerSaveException>(() => new AccountRepository(new JsonAccountBackend(path))).Message);
        Assert.Equal(text, File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(folder));
    }

    /// <summary>0.3.2 knows the number 0. What this version saves carries a higher one, also in a world it took over from 0.3.2,
    /// so 0.3.2 refuses it (the same check as above, in its own program).</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void An_older_world_carries_the_number_of_this_version_from_its_first_start(int? number)
    {
        const int Of032 = 0;
        string folder = TestFolders.New("shipgear-mark"), path = Path.Combine(folder, "accounts.json");
        Directory.CreateDirectory(folder);
        JsonNode world = JsonSerializer.SerializeToNode(new Dictionary<string, AccountRecord> { ["old"] = new() { Characters = [new CharacterRecord { Name = "O" }] } }, SavedText.Json)!;
        JsonObject account = world["old"]!.AsObject();
        if (number == null) account.Remove("SaveVersion"); else account["SaveVersion"] = number;
        File.WriteAllText(path, world.ToJsonString());
        Assert.Equal("O", new AccountRepository(new JsonAccountBackend(path)).Characters("old").Single().Name);
        Assert.True((int)JsonNode.Parse(File.ReadAllText(path))!["old"]!["SaveVersion"]! > Of032);
    }

    /// <summary>A world of 0.4.0 (number 1) opens with everything in it, carries 2 from then on, and 0.4.0 refuses it by the same rule. Its
    /// own copy is kept, also beside the one it has from its step up from 0.3.2.</summary>
    [Fact]
    public void A_world_of_040_opens_whole_and_is_not_opened_by_040_again()
    {
        const int Of040 = 1;
        string folder = TestFolders.New("save-040"), path = Path.Combine(folder, "accounts.json");
        Directory.CreateDirectory(folder);
        var captain = new CharacterRecord
        {
            Name = "M", Money = 77, SeaMermaidUp = true, ShipHook = "IDName00000676", ShipHookWear = 3, ShipThrower = "IDName00000677", ShipThrowerWear = 5,
            Items = new() { [4] = new ItemStack { Name = "DJ006717", Amount = 1 } },
        };
        JsonNode world = JsonSerializer.SerializeToNode(new Dictionary<string, AccountRecord> { ["old"] = new() { SaveVersion = Of040, Characters = [captain] } }, SavedText.Json)!;
        JsonObject saved = world["old"]!["Characters"]![0]!.AsObject();
        foreach (string later in new[] { nameof(CharacterRecord.ShipMermaid), nameof(CharacterRecord.StarterCutSettled) }) saved.Remove(later);
        string text = world.ToJsonString();
        File.WriteAllText(path, text);
        File.WriteAllText(path + ".pre-shipgear.bak", "from 0.3.2");

        for (int start = 1; start <= 2; start++)
        {
            CharacterRecord back = new AccountRepository(new JsonAccountBackend(path)).Characters("old").Single();
            Assert.True(back.SeaMermaidUp);
            JsonNode now = JsonNode.Parse(File.ReadAllText(path))!["old"]!;
            Assert.Equal(AccountRecord.CurrentSave, (int)now["SaveVersion"]!);
            Assert.True(AccountRecord.CurrentSave > Of040);
            foreach ((string field, JsonNode? value) in saved)
                Assert.True(JsonNode.DeepEquals(value, now["Characters"]![0]![field]), $"{field}: {value?.ToJsonString()} became {now["Characters"]![0]![field]?.ToJsonString()}");
            Assert.Equal(text, File.ReadAllText(path + ".pre-save2.bak"));
            Assert.Equal("from 0.3.2", File.ReadAllText(path + ".pre-shipgear.bak"));
        }
    }

    /// <summary>What 0.4.0 would have dropped is in the file, and comes back from it.</summary>
    [Fact]
    public void The_fitted_mermaid_is_saved_with_the_captain()
    {
        var captain = new CharacterRecord { Name = "M", ShipMermaid = new ItemStack { Name = "DJ006717", Amount = 1 }, StarterCutSettled = true };
        CharacterRecord back = JsonSerializer.Deserialize<CharacterRecord>(JsonSerializer.Serialize(captain, SavedText.Json), SavedText.Json)!;
        Assert.Equal(("DJ006717", 1, true), (back.ShipMermaid!.Name, back.ShipMermaid.Amount, back.StarterCutSettled));
    }
}
