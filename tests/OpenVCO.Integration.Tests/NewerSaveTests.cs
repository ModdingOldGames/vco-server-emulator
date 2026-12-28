using System.Text.Json;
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
}
