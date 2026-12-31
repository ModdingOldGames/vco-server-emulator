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
}
