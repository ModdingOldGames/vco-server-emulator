using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Reborn's weapons for two hands and the six off-hand blades (pair-weapons.json): no better than the 0.70 shop weapon of their level, made by
/// Foundry, the two cheaper pistols at a Blacksmith's, and no money loop.</summary>
[Collection("server")]
public sealed class PairWeaponTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly (string Key, string Like, bool Sold)[] Weapons =
    [
        ("OVR801", "IDName00003554", true), ("OVR802", "IDName00003558", true), ("OVR803", "IDName00003562", false),
        ("OVR804", "IDName00000363", false), ("OVR805", "IDName00000367", false),
    ];

    private static readonly (string Key, string Like, bool Sold)[] OffHandBlades =
    [
        ("OVR811", "IDName00000363", true), ("OVR812", "IDName00000410", true), ("OVR813", "IDName00000371", false),
        ("OVR814", "IDName00000423", false), ("OVR815", "IDName00000382", false), ("OVR816", "IDName00000389", false),
    ];

    /// <summary>An off-hand blade has the attack, level, price and wear of the shop weapon and nothing else.</summary>
    [Client070InstallFact]
    public void Each_off_hand_blade_has_the_attack_of_the_shop_weapon_and_no_stats() => Assert.All(OffHandBlades, w => Check(w.Key, w.Like, w.Sold, offHand: true));

    [Client070InstallFact]
    public void Each_is_as_good_as_the_shop_weapon_of_its_level() => Assert.All(Weapons, w => Check(w.Key, w.Like, w.Sold));

    private void Check(string key, string like, bool sold, bool offHand = false)
    {
        GameData data = fixture.Server!.Context.Data;
        foreach (string prop in new[] { "Kind", "AddAT", "NeedSkillLevel", "DFGMax" }) Assert.Equal(ItemCatalog.Number(like, prop), ItemCatalog.Number(key, prop));
        foreach (string prop in new[] { "AddHitRatio", "AddMaxHP", "AddMaxSP", "AddDodgeRatio", "AddDF" })
            Assert.Equal(offHand ? 0 : ItemCatalog.Number(like, prop), ItemCatalog.Number(key, prop));
        Assert.Equal(ItemCatalog.Text(like, "NeedSkill"), ItemCatalog.Text(key, "NeedSkill"));
        Assert.Equal(data.PriceOf(like), data.PriceOf(key));
        Assert.NotEqual(key, data.NameOf(key));
        Assert.True(ClientSession.OneHanded(key) && !ClientSession.LongGun(key), key + " needs both hands");
        Assert.True(ClientSession.MayPair("IDName00000347", key) && ClientSession.MayPair(key, "IDName00000347") && ClientSession.MayPair(key, key));

        List<NpcDefinition> sellers = data.Npcs.Values.Where(n => n.Shop?.Values.Any(shelf => shelf.Contains(key)) == true).ToList();
        Assert.Equal(sold, sellers.Count > 0);
        Assert.All(sellers, n => Assert.Contains(n.Shop!.Values, shelf => shelf.Contains(like)));

        RecipeBook book = RecipeBook.For(fixture.Server.Settings);
        RecipeDefinition recipe = book.ByName[key];
        Assert.Equal("SKILL_FOUNDRY", recipe.Category);
        long materials = recipe.Ingredients.Sum(i => (long)i.Amount * data.ShopPriceOf(i.Name));
        output.WriteLine($"{data.NameOf(key)}: shop price {data.PriceOf(key):N0}, materials {materials:N0}, a merchant pays {data.SellBackOf(key):N0}");
        Assert.True(data.SellBackOf(key) * 2 <= data.PriceOf(key));
        // nobody earns by carrying shop materials through the forge and back to the shop
        // (ore of level 9 and 10 for the two best blades is on no shelf: those cost work, not silver)
        if (recipe.Ingredients.All(i => data.Npcs.Values.Any(n => n.Shop?.Values.Any(shelf => shelf.Contains(i.Name)) == true)))
            Assert.True(materials > data.SellBackOf(key), key + " brings more than its materials cost");
        else Assert.True(offHand && ItemCatalog.Number(key, "NeedSkillLevel") >= 61, key + ": materials no shop sells");
        // and it is no better business than the 0.70 weapon made of the same materials
        string Materials(RecipeDefinition r) => string.Join(",", r.Ingredients.Select(i => i.Name + "x" + i.Amount));
        List<RecipeDefinition> twins = book.All.Where(r => r.Category == recipe.Category && !r.Name.StartsWith("OVR", StringComparison.Ordinal) && Materials(r) == Materials(recipe)).ToList();
        Assert.Contains(twins, r => data.SellBackOf(r.Name) >= data.SellBackOf(key) && data.ShopMadeCaps.ContainsKey(r.Name) == data.ShopMadeCaps.ContainsKey(key));
    }
}
