using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The 3D model a worn article shows (WearModel / WearModelF) against the 0.70 client data (ART-02, Soldier96). The client
/// has no item-to-model table; the facts are the object inis themselves and the Chinese labels the weapon inis carry in a
/// comment (resource/ini/objects/weapon/0/&lt;id&gt;.ini, GBK): 4000039 短剑 short sword = Cutlass, 4000043 骑士短剑 =
/// Knight Cutlass, 4000045 水手弯刀 = Sailor Scimitar, 4000048 步兵刀 = Infantry Falchion, 4000209 军刀 = Sabre, 4001320
/// 反曲刀 = Kukri, 4001220 板斧 = Broad Axe, 4001230 手斧 = Hatchet, 4001240 大斧 = Broadax, 4001250 战斧 = Battle-axe,
/// 4000160 短火枪 = Short Gun, 4001330 燧石枪 = Flintlock, 4001340 突火枪 = Shocking Fire Gun, 4000161 长火枪 = Long-barrel Gun.
/// </summary>
[Collection("server")]
public sealed class WeaponModelTests
{
    public WeaponModelTests(ServerFixture fixture) => _ = fixture;

    [Client070InstallFact]
    public void Every_worn_model_exists_in_the_070_install()
    {
        string root = Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "objects");
        var missing = new List<string>();
        int checkedItems = 0;
        foreach (string item in ItemCatalog.Names)
        {
            string prop = ItemCatalog.Text(item, "WearProp");
            foreach (int model in new[] { ItemCatalog.Number(item, "WearModel"), ItemCatalog.Number(item, "WearModelF") }.Where(m => m > 0).Distinct())
            {
                string[] files = prop switch
                {
                    "RightHand" or "LeftHand" => [Path.Combine(root, "weapon", "0", model + ".ini"), Path.Combine(root, "weapon", "1", model + ".ini")],
                    "BodyType" => [Path.Combine(root, model + ".ini")],
                    "Hat" => [Path.Combine(root, "hat", model + ".ini")],
                    _ => [],
                };
                if (files.Length > 0) checkedItems++;
                missing.AddRange(files.Where(f => !File.Exists(f)).Select(f => item + " -> " + f));
            }
        }
        Assert.True(checkedItems > 300, "only " + checkedItems + " worn models checked");
        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("IDName00000342", 4000039)] // Old Cutlass: 短剑, broad blade (icon 210001)
    [InlineData("ZZB005085", 4003032)]      // Novice Cutlass (Old), "The Birth of New Hero": tier 1 of the quest sword row object/xinwuqi 4003032 (icon 191797; item-model audit)
    [InlineData("IDName00000347", 4000039)] // Cutlass: 短剑, the broad straight blade its icon 210001 draws (4000041, the copied 短剑 label, is the curved Damascus scimitar)
    [InlineData("IDName00000351", 4000043)] // Knight Cutlass: 骑士短剑
    [InlineData("IDName00000394", 4000048)] // Infantry Falchion: 步兵刀
    [InlineData("IDName00000398", 4001320)] // Kukri: 反曲刀
    [InlineData("IDName00000402", 4000045)] // Sailor Scimitar: 水手弯刀
    [InlineData("IDName00000406", 4000209)] // Sabre: 军刀
    [InlineData("IDName00000441", 4001220)] // Broad Axe: 板斧
    [InlineData("IDName00000445", 4001230)] // Hatchet: 手斧
    [InlineData("IDName00000449", 4001240)] // Broadax: 大斧
    [InlineData("IDName00000453", 4001250)] // Battle-axe: 战斧
    [InlineData("IDName00003542", 4000160)] // Short Gun: 短火枪
    [InlineData("IDName00003546", 4001330)] // Flintlock: 燧石枪
    [InlineData("IDName00003550", 4001340)] // Shocking Fire Gun: 突火枪
    [InlineData("IDName00003554", 4000161)] // Long-barrel Gun: 长火枪 (was 4001350, a 突火枪)
    [InlineData("IDName00003579", 4000191)] // Refined Smoothbore: 滑膛枪 = Musket family, the all-wood long gun of icon 210103 (item-model audit)
    [InlineData("ZZB005186", 4003075)]      // tier-4 quest gun: its own quest pistol row model, no longer a copy of the Long-barrel Gun
    public void Weapons_wear_the_model_their_070_label_names(string item, int model)
    {
        Assert.Equal(model, ItemCatalog.Number(item, "WearModel"));
        Assert.Equal(model, ItemCatalog.Number(item, "WearModelF"));
    }

    [Fact]
    public void No_cutlass_shows_the_rapier()
    {
        // the Cutlass family (Old, High-level, Light, Broad, plain); the rapier 4000040 belongs to the Double-edged Sword (佩剑, icon 210002)
        foreach (string item in new[] { "IDName00000342", "IDName00000344", "IDName00000345", "IDName00000346", "IDName00000347" })
            Assert.NotEqual(4000040, ItemCatalog.Number(item, "WearModel"));
    }
}
