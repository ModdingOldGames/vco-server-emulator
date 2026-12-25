using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// SHIP-12: every ship type on the hull the BBO server sends for it (the level 7-9 types BBO did not show on the 0.70 hulls
/// left, estimate), and the move of rc12 fleets onto them in one step (ShipHullMigration). Owned ships are kept by hull, so a
/// type that changes hull must take the saved ships with it.
/// </summary>
[Collection("server")]
public sealed class ShipTypeHullTests
{
    private readonly ServerFixture _fixture;

    public ShipTypeHullTests(ServerFixture fixture) => _fixture = fixture;

    [Theory]
    [InlineData("IDName00004715", 2011032, 200132)] // Light Armed Ship: BBO
    [InlineData("IDName00004736", 2011017, 200117)] // Light Freighter: BBO
    [InlineData("IDName00004725", 2011004, 200104)] // Light Raiding Ship: BBO
    [InlineData("IDName00004716", 2011034, 200134)] // Armed Patrol Ship: BBO
    [InlineData("IDName00004737", 2011018, 200118)] // Light Merchant Ship: BBO
    [InlineData("IDName00004726", 2011006, 200106)] // Multi Mast Raiding Ship: BBO
    [InlineData("IDName00004717", 2011028, 200128)] // Light Frigate Ship: BBO
    [InlineData("IDName00004738", 2011002, 200102)] // Light Armed Galleon: BBO
    [InlineData("IDName00004727", 2011019, 200119)] // Fast Raiding Ship: BBO
    [InlineData("IDName00004718", 2011029, 200129)] // Light Escort Ship: BBO
    [InlineData("IDName00004739", 2011026, 200126)] // Medium Freighter: BBO
    [InlineData("IDName00004728", 2011020, 200120)] // Lateen Raiding Ship: BBO
    [InlineData("IDName00004719", 2011013, 200113)] // Medium Armed Battleship: BBO
    [InlineData("IDName00004740", 2011008, 200108)] // Medium Trading Ship: BBO
    [InlineData("IDName00004729", 2011035, 200135)] // Medium Raiding Ship: BBO
    [InlineData("IDName00004720", 2011005, 200105)] // Heavy Escort Ship: BBO
    [InlineData("IDName00004741", 2011014, 200114)] // Medium Armed Merchant Ship: BBO
    [InlineData("IDName00004730", 2011015, 200115)] // Medium Fast Raiding Ship: BBO
    [InlineData("IDName00004721", 2011036, 200136)] // Destroyer: BBO shipyard offers
    [InlineData("IDName00004742", 2011021, 200121)] // Heavy Freighter: BBO shipyard offers
    [InlineData("IDName00004731", 2011007, 200107)] // Armed Raiding Ship: BBO shipyard offers
    [InlineData("IDName00004722", 2011010, 200110)] // Cruiser: BBO shipyard offers
    [InlineData("IDName00004743", 2011030, 200130)] // Heavy Trading Ship: BBO shipyard offers
    [InlineData("IDName00004732", 2011003, 200103)] // Armed Fast Raiding Ship: BBO shipyard offers
    [InlineData("IDName00004723", 2011009, 200109)] // Zheng He Offical Ship: BBO shipyard offers
    [InlineData("IDName00004744", 2011027, 200127)] // Armed Trading Ship: BBO shipyard offers
    [InlineData("IDName00004734", 2011023, 200123)] // Colossal Mediterranean Oar Sailboat: BBO shipyard offers
    [InlineData("IDName00004724", 2011016, 200116)] // Armoured Battleship: BBO
    [InlineData("IDName00004745", 2011031, 200131)] // Zheng He Treasure Ship: BBO
    [InlineData("IDName00004735", 2011024, 200124)] // Colossal Korean Turtle Shaped Ship: BBO
    public void EveryShipTypeHasItsFinalHull(string key, int model, int photo)
    {
        ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
        ShipDefinition ship = Assert.Single(yard.Ships, s => s.Name == key);
        Assert.Equal(model, ship.Model);
        Assert.Equal(photo, ship.Photo);
    }

    [Fact]
    public void MastsAndSailsAreTheOnesTheBboYardSends()
    {
        // export/shipyard-models models.csv (BBO server, sessions 812-819): a step without a mast is 0, and the Chinese and
        // Korean ships come with sail cloth 2920000; 2011024's aft mast 2211724 is not in the 0.70 files, so 0 there too
        ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
        ShipDefinition Of(int model) => Assert.Single(yard.Ships, s => s.Model == model);
        Assert.Equal((2211117, 2211417, 0), (Of(2011017).MastFront, Of(2011017).MastMiddle, Of(2011017).MastBack));
        Assert.Equal((0, 2211404, 2211704), (Of(2011004).MastFront, Of(2011004).MastMiddle, Of(2011004).MastBack));
        Assert.Equal((2211118, 2211418, 0), (Of(2011018).MastFront, Of(2011018).MastMiddle, Of(2011018).MastBack));
        Assert.Equal((0, 2211461, 2211761), (Of(2011061).MastFront, Of(2011061).MastMiddle, Of(2011061).MastBack));
        Assert.Equal((2211136, 2211436, 2211736), (Of(2011036).MastFront, Of(2011036).MastMiddle, Of(2011036).MastBack));
        Assert.Equal((2211103, 2211403, 2211703), (Of(2011003).MastFront, Of(2011003).MastMiddle, Of(2011003).MastBack));
        foreach (int model in new[] { 2011009, 2011031, 2011024 }) Assert.Equal(2920000, yard.Rules.SailClothOf(Of(model)));
        Assert.Equal(yard.Rules.PlainSailCloth, yard.Rules.SailClothOf(Of(2011036)));
    }

    [Fact]
    public void EveryShipTypeHasItsOwnHull()
    {
        // owned ships are found by hull (ShipCatalogData.Find): two types on one hull would turn one into the other
        ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
        var shared = yard.Ships.GroupBy(s => s.Model).Where(g => g.Count() > 1).Select(g => $"{g.Key}: {string.Join(", ", g.Select(s => s.Label))}").ToList();
        Assert.True(shared.Count == 0, string.Join("; ", shared));
        foreach (IReadOnlyDictionary<int, int> step in ShipHullMigration.Steps)
            foreach (int hull in step.Values)
                Assert.NotNull(yard.Find(hull));
    }

    [Fact]
    public void SavedFleetsMoveOntoTheNewHullsOnce()
    {
        string path = TestFolders.New("hulls", ".json");
        // an rc12 save (no ShipHullsVersion): one ship of every type on its rc12 hull, the starter, a level 11 ship and two
        // ships of the same type; the swaps between types must not chain (2011029 -> 2011036, 2011036 -> 2011023, 2011021 -> 2011003, 2011003 -> 2011009, 2011009 -> 2011024)
        int[] rc12 = [2011006, 2011017, 2011008, 2011002, 2011019, 2011004, 2011014, 2011032, 2011037, 2011018, 2011038, 2011026, 2011013, 2011034, 2011020, 2011035, 2011028, 2011015, 2011029, 2011039, 2011007, 2011042, 2011005, 2011021, 2011003, 2011030, 2011036, 2011010, 2011045, 2011009, 2011001, 2011061, 2011029, 2011029];
        var old = new Dictionary<string, object>
        {
            ["captain"] = new { Characters = new[] { new { Name = "Captain", ActiveShip = 3, Fleet = rc12.Select(model => new { Model = model, Port = "Athens" }).ToArray() } } },
        };
        File.WriteAllText(path, JsonSerializer.Serialize(old));
        var accounts = new AccountRepository(new JsonAccountBackend(path));
        CharacterRecord captain = Assert.Single(accounts.AllCharacters());
        int[] final = [2011032, 2011017, 2011004, 2011034, 2011018, 2011006, 2011028, 2011002, 2011019, 2011029, 2011026, 2011020, 2011013, 2011008, 2011035, 2011005, 2011014, 2011015, 2011036, 2011021, 2011007, 2011010, 2011030, 2011003, 2011009, 2011027, 2011023, 2011016, 2011031, 2011024, 2011001, 2011061, 2011036, 2011036];
        Assert.Equal(final, captain.Fleet!.Select(ship => ship.Model));
        Assert.Equal(3, captain.ActiveShip);
        Assert.Equal(ShipHullMigration.Current, captain.ShipHullsVersion);
        Assert.NotEmpty(Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path) + ".pre-shiphulls-*.bak"));

        // saved and loaded again: already current, nothing moves a second time
        accounts.Flush();
        CharacterRecord again = Assert.Single(new AccountRepository(new JsonAccountBackend(path)).AllCharacters());
        Assert.Equal(final, again.Fleet!.Select(ship => ship.Model));

        // a character made now is on the current hulls already
        Assert.Equal(ShipHullMigration.Current, new CharacterRecord().ShipHullsVersion);
        Assert.False(ShipHullMigration.Apply(new CharacterRecord { Fleet = [new OwnedShip { Model = 2011029 }] }));
    }

    [Fact]
    public void TheMigrationTakesEveryRc12HullToItsTypesFinalHull()
    {
        // rc12 hull of each type (bundle-2 shipyards.json) -> the type's hull now; a hull no type had stays
        (string Key, int Rc12)[] rc12 = [("IDName00004715", 2011006), ("IDName00004736", 2011017), ("IDName00004725", 2011008), ("IDName00004716", 2011002), ("IDName00004737", 2011019), ("IDName00004726", 2011004), ("IDName00004717", 2011014), ("IDName00004738", 2011032), ("IDName00004727", 2011037), ("IDName00004718", 2011018), ("IDName00004739", 2011038), ("IDName00004728", 2011026), ("IDName00004719", 2011013), ("IDName00004740", 2011034), ("IDName00004729", 2011020), ("IDName00004720", 2011035), ("IDName00004741", 2011028), ("IDName00004730", 2011015), ("IDName00004721", 2011029), ("IDName00004742", 2011039), ("IDName00004731", 2011007), ("IDName00004722", 2011042), ("IDName00004743", 2011005), ("IDName00004732", 2011021), ("IDName00004723", 2011003), ("IDName00004744", 2011030), ("IDName00004734", 2011036), ("IDName00004724", 2011010), ("IDName00004745", 2011045), ("IDName00004735", 2011009)];
        ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
        IReadOnlyDictionary<int, int> step = Assert.Single(ShipHullMigration.Steps);
        foreach ((string key, int hull) in rc12)
        {
            int now = Assert.Single(yard.Ships, s => s.Name == key).Model;
            Assert.Equal(now, step.TryGetValue(hull, out int moved) ? moved : hull);
        }
        Assert.Equal(rc12.Length, rc12.Select(r => r.Rc12).Distinct().Count());
    }
    /// <summary>The owner's test install saved before and after its update to rc12 (copies outside the repo, given by
    /// VCO_RC_SAVES, a folder with accounts-rc11.json and accounts-rc12.json): bots and players, docked and at sea, many
    /// ships of one hull. A copy of each is loaded; the files themselves are never written.</summary>
    [RcSavesFact]
    public void RealRcSavesMoveOntoTheFinalHullsOnce()
    {
        IReadOnlyDictionary<int, int> step = Assert.Single(ShipHullMigration.Steps);
        foreach (string name in new[] { "accounts-rc11.json", "accounts-rc12.json" })
        {
            string source = Path.Combine(Environment.GetEnvironmentVariable("VCO_RC_SAVES")!, name);
            string path = TestFolders.New("rcsave", ".json");
            File.Copy(source, path, true);
            using JsonDocument before = JsonDocument.Parse(File.ReadAllText(source));
            var expected = new Dictionary<string, (int[] Fleet, int Active, int Scene)>();
            foreach (JsonProperty account in before.RootElement.EnumerateObject())
                foreach (JsonElement character in account.Value.GetProperty("Characters").EnumerateArray())
                    expected[character.GetProperty("Name").GetString()!] = (
                        character.GetProperty("Fleet").EnumerateArray().Select(ship => ship.GetProperty("Model").GetInt32())
                            .Select(model => step.TryGetValue(model, out int moved) ? moved : model).ToArray(),
                        character.GetProperty("ActiveShip").GetInt32(), character.GetProperty("Scene").GetInt32());
            Assert.NotEmpty(expected);

            List<CharacterRecord> loaded = new AccountRepository(new JsonAccountBackend(path)).AllCharacters();
            Assert.Equal(expected.Count, loaded.Count);
            foreach (CharacterRecord character in loaded)
            {
                (int[] fleet, int active, int scene) = expected[character.Name];
                Assert.Equal(fleet, character.Fleet!.Select(ship => ship.Model));
                Assert.Equal(active, character.ActiveShip);
                Assert.Equal(scene, character.Scene);
                Assert.Equal(ShipHullMigration.Current, character.ShipHullsVersion);
            }
            // loaded a second time: nothing moves again
            List<CharacterRecord> again = new AccountRepository(new JsonAccountBackend(path)).AllCharacters();
            Assert.All(again, character => Assert.Equal(expected[character.Name].Fleet, character.Fleet!.Select(ship => ship.Model)));
        }
    }
}

/// <summary>A test on the owner's rc save copies (VCO_RC_SAVES); skipped when they are not on this machine.</summary>
public sealed class RcSavesFactAttribute : FactAttribute
{
    public RcSavesFactAttribute()
    {
        string? folder = Environment.GetEnvironmentVariable("VCO_RC_SAVES");
        if (string.IsNullOrEmpty(folder) || !File.Exists(Path.Combine(folder, "accounts-rc12.json")))
            Skip = "rc save copies not found (set VCO_RC_SAVES to the folder with accounts-rc11.json and accounts-rc12.json)";
    }
}
