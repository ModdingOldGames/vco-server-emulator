using System.Text.Json;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>How much better than the shop's a made piece comes out (FineWorkRules), and the point for pieces made before the rule (OwnedMadePieces).</summary>
[Collection("server")]
public sealed class FineWorkTests(ServerFixture fixture)
{
    private const string Cutlass = "IDName00000346", Cloth = "IDName00003835";

    private FineWorkRules Rules => fixture.Server!.Context.Data.Rules.Economy.FineWork;
    private RecipeBook Book => RecipeBook.For(fixture.Server!.Settings);

    /// <summary>The table the owner said yes to on 2026-12-29: chance of more than +1 and the most possible.</summary>
    [ClientInstallTheory]
    [InlineData(1, 8, 0, 5, 2)]
    [InlineData(1, 8, 10, 49, 2)]
    [InlineData(1, 8, 40, 95, 2)]
    [InlineData(30, 35, 20, 56, 3)]
    [InlineData(30, 35, 40, 95, 5)]
    [InlineData(50, 72, 0, 5, 2)]
    [InlineData(50, 72, 10, 25, 3)]
    [InlineData(50, 72, 40, 85, 9)]
    [InlineData(70, 138, 20, 38, 8)]
    [InlineData(100, 293, 20, 31, 13)]
    public void Chance_and_size_follow_the_lead_and_the_piece(int recipe, int value, int lead, int chance, int most)
        => Assert.Equal((chance, most), (Rules.Chance(recipe + lead, recipe), Rules.Most(value, recipe + lead, recipe)));

    [ClientInstallFact]
    public void Every_piece_has_a_point_small_ones_are_common_and_the_largest_is_rare()
    {
        const int pieces = 200_000;
        var random = new Random(1229);
        int[] seen = new int[30];
        for (int i = 0; i < pieces; i++) seen[Rules.Roll(138, 110, 70, random)]++;
        int most = Rules.Most(138, 110, 70);
        Assert.Equal(0, seen[0]);
        Assert.Equal(0, seen.Skip(most + 1).Sum());
        Assert.InRange(100.0 * (pieces - seen[1]) / pieces, Rules.Chance(110, 70) - 1, Rules.Chance(110, 70) + 1);
        for (int points = 2; points < most; points++) Assert.True(seen[points] > seen[points + 1], $"+{points}: {seen[points]}, +{points + 1}: {seen[points + 1]}");
        Assert.InRange(100.0 * seen[most] / pieces, 0.3, 1.2);
        // every made weapon, outfit and hat, also by a crafter who has only just learned it; nothing else
        foreach (RecipeDefinition recipe in Book.All)
            Assert.Equal(ItemQuality.BonusStat(recipe.Name).Length > 0, ItemQuality.RollCraftBonus(Rules, recipe.Name, recipe.SkillLevel, recipe.SkillLevel, random) is { } bonus && bonus.Values.Single() >= 1);
    }

    private static Dictionary<string, AccountRecord> Read(string json) => JsonSerializer.Deserialize<Dictionary<string, AccountRecord>>(json, EmulatorSettings.Json)!;

    [Client070InstallFact]
    public void A_piece_made_before_the_rule_gets_its_point_once_and_nothing_else_does()
    {
        ItemStack Piece(Action<ItemStack>? change = null) { var stack = new ItemStack { Name = Cutlass }; change?.Invoke(stack); return stack; }
        CharacterRecord With(string name) => new()
        {
            Name = name,
            Bags = new()
            {
                [ViewId.BagEquip] = new()
                {
                    [1] = Piece(), [2] = Piece(p => p.FullPrice = true), [3] = Piece(p => p.Found = true), [4] = Piece(p => p.SellsFor = 5), [5] = Piece(p => p.Bonus = new() { ["AddAT"] = 20 }),
                },
                [ViewId.BagItems] = new() { [1] = new ItemStack { Name = Cloth, Amount = 5 } },
            },
        };
        string Old(int marked) => JsonSerializer.Serialize(new Dictionary<string, AccountRecord>
        {
            ["anna"] = new() { Characters = [With("Anna")], SharedStorage = new() { [1] = Piece() } },
            ["ovbotpop01"] = new() { Characters = [With("Marco")] },
        }, EmulatorSettings.Json).Replace("\"MadePiecesVersion\"", "\"Before\"").Replace("\"FullPriceVersion\": 1", "\"FullPriceVersion\": " + marked).Replace("\"FullPriceVersion\":1", "\"FullPriceVersion\":" + marked);
        int Points(ItemStack stack) => stack.Bonus?.GetValueOrDefault("AddAT") ?? 0;
        int[] Of(Dictionary<string, AccountRecord> store, string key) => [.. store[key].Characters![0].Bags![ViewId.BagEquip].OrderBy(p => p.Key).Select(p => Points(p.Value))];
        static bool Bot(string key) => key.StartsWith("ovbot", StringComparison.Ordinal);

        Dictionary<string, AccountRecord> accounts = Read(Old(1));
        Assert.True(OwnedMadePieces.Due(accounts["anna"]));
        Assert.Equal(2, OwnedMadePieces.Apply(accounts, Bot, Book, 1));
        Assert.Equal([1, 0, 0, 0, 20], Of(accounts, "anna"));
        Assert.Equal(1, Points(accounts["anna"].SharedStorage[1]));
        Assert.Null(accounts["anna"].Characters![0].Bags![ViewId.BagItems][1].Bonus);
        Assert.Equal([0, 0, 0, 0, 20], Of(accounts, "ovbotpop01"));

        // the next starts change nothing, also not a piece that came without a point since
        accounts["anna"].Characters![0].Bags![ViewId.BagEquip][6] = Piece();
        accounts = Read(JsonSerializer.Serialize(accounts, EmulatorSettings.Json));
        Assert.DoesNotContain(accounts.Values, OwnedMadePieces.Due);
        Assert.Equal(0, OwnedMadePieces.Apply(accounts, Bot, Book, 1));
        Assert.Equal([1, 0, 0, 0, 20, 0], Of(accounts, "anna"));

        // a save from before the mark: made and bought look the same there, so all stay as they are
        accounts = Read(Old(0));
        Assert.Equal(0, OwnedMadePieces.Apply(accounts, Bot, Book, 1));
        Assert.Equal([0, 0, 0, 0, 20], Of(accounts, "anna"));

        var lots = JsonSerializer.Deserialize<Systems070Store>($$"""{"FullPriceVersion":1,"Lots":[{"Seller":"Anna","Item":"{{Cutlass}}","Amount":1},{"Seller":"Anna","Item":"{{Cutlass}}","Amount":1,"FullPrice":true},{"Seller":"Marco","Item":"{{Cutlass}}","Amount":1}]}""", EmulatorSettings.Json)!;
        Assert.True(OwnedMadePieces.Apply(lots, seller => seller == "Marco", Book, 1));
        Assert.Equal([1, 0, 0], lots.Lots.Select(lot => Points(lot.Copy(1))));
        Assert.False(OwnedMadePieces.Apply(lots, _ => false, Book, 1));
    }
}
