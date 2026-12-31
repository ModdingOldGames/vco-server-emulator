using OpenVCO.Formats.Models;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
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
    private readonly ServerFixture _fixture;

    public WeaponModelTests(ServerFixture fixture) => _fixture = fixture;

    [Client070InstallFact]
    public void Every_worn_model_exists_in_the_070_install()
    {
        string root = Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "objects");
        var missing = new List<string>();
        int checkedItems = 0;
        ItemModelFallbacks ours = _fixture.Server!.Context.ItemModels;
        foreach (string item in ItemCatalog.Names)
        {
            string prop = ItemCatalog.Text(item, "WearProp");
            foreach (int model in new[] { ItemCatalog.Number(item, "WearModel"), ItemCatalog.Number(item, "WearModelF") }.Where(m => m > 0).Select(ours.For).Distinct())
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
    [InlineData("IDName00000347", 4000039)] // Cutlass: 短剑, the broad straight blade its icon 210001 draws (4000041, the copied 短剑 label, is the curved blade of the Damascus Scimitar)
    [InlineData("IDName00000367", 4000047)] // Espandon Sword: the BBO server's model
    [InlineData("IDName00000410", 4001430)] // Bayonet: the BBO server's model
    [InlineData("IDName00000423", 4000041)] // Damascus Scimitar: the curved blade left when 4000047 is the Espandon Sword [inferred]
    [InlineData("IDName00000376", 4000819)] // Giant Sword: the long broad blade left when 4001430 is the Bayonet [inferred]
    [InlineData("IDName00000435", 4002409)] // Dragon Edge: the ring-pommel sabre, not the bone gun 4002540 (Soldier96)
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

    /// <summary>Every weapon wears a model of the kind its skill trains, and a picture of that kind: the Dragon Edge was a gun in
    /// a falchion hand (Soldier96, 2026-12-27). weapon_kinds.csv lists each model and picture once with its kind: what the BBO
    /// server sends for it, else what the picture shows. A model that is not in the list fails: look at it and add it.
    /// Our own models bring their own picture; the 0.70 model an original client gets instead has to fit as well.</summary>
    [ClientInstallFact]
    public void Every_weapon_wears_a_model_and_a_picture_of_its_own_kind()
    {
        string[] lines = File.ReadAllLines(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "items", "weapon_kinds.csv"));
        Dictionary<string, string> kinds = lines.Skip(1).Where(l => l.Length > 0).Select(l => l.Split(',')).ToDictionary(c => c[0] + c[1], c => c[2]);
        var skills = new Dictionary<string, string> { ["SKILL_SWORD"] = "sword", ["SKILL_FALCHION"] = "falchion", ["SKILL_AXE"] = "axe", ["SKILL_SHOT"] = "gun" };
        ItemModelFallbacks fallbacks = _fixture.Server!.Context.ItemModels;
        var data = _fixture.Server!.Context.Data;
        var wrong = new List<string>();
        int weapons = 0;
        // Pieces of the expeditions that share one of our three broad blades, which suit a sword hand and a falchion hand alike: the
        // curved Wokou Dao, the Gatherer's Blade and the Glacier Sword. Only between these two kinds, never an axe or a gun.
        HashSet<string> sharedBlade = ["OVR13401", "OVR13402", "OVR13602", "OVR13806", "OVR14002", "OVR14801", "OVR14901", "OVR1401"];
        string KindFor(string item, string? shown, string kind) => sharedBlade.Contains(item) && shown is ("sword" or "falchion") ? shown : kind;
        foreach (string item in ItemCatalog.Names)
        {
            if (!skills.TryGetValue(ItemCatalog.Text(item, "NeedSkill"), out string? kind) || ItemCatalog.Number(item, "WearModel") == 0) continue;
            weapons++;
            foreach (int model in new[] { ItemCatalog.Number(item, "WearModel"), ItemCatalog.Number(item, "WearModelF") }.Distinct())
            {
                int look = model >= 4900000 ? ItemModelFallbacks.ModelOf(model) : model;
                foreach (int shown in new[] { look, fallbacks.For(model) }.Distinct())
                    if (kinds.GetValueOrDefault("model" + shown) is var is1 && is1 != KindFor(item, is1, kind)) wrong.Add($"{data.NameOf(item)} ({item}, {kind}): model {shown} is {is1 ?? "not in the list"}");
                if (model < 4900000 && kinds.GetValueOrDefault("icon" + data.PhotoOf(item)) is var is2 && is2 != kind)
                    wrong.Add($"{data.NameOf(item)} ({item}, {kind}): icon {data.PhotoOf(item)} is {is2 ?? "not in the list"}");
            }
        }
        Assert.True(weapons > 290, "only " + weapons + " weapons");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>The quest "Spear" guns of line 5169 are pistols (icons 191837.., models 4003072..: 0.30-0.52 m); Hunter's
    /// Long Spear and its line 5211 are rifles (191847.., 4003082..: 1.19-1.50 m), like the Long-barrel Gun, Breech-loading
    /// Gun and Musket families, the command guns that wear their models and the named rifles 4002416 / 4002417.</summary>
    [Theory]
    [InlineData("ZZB005228", true)]         // Hunter's Long Spear (Ordinary): 4003085
    [InlineData("ZZB005229", true)]         // Repeating Long Spear (Ordinary): 4003086
    [InlineData("IDName00003554", true)]    // Long-barrel Gun: 4000161
    [InlineData("IDName00003558", true)]    // Breech-loading Gun: 4001350
    [InlineData("IDName00003562", true)]    // Musket: 4000191
    [InlineData("IDName00003579", true)]    // Refined Smoothbore: Musket family
    [InlineData("IDName_XZB000049", true)]  // Lieutenant Gun: wears the Long-barrel Gun
    [InlineData("IDName_XZB000066", true)]  // Ancient Fire Gun: named rifle 4002416
    [InlineData("ZZB005185", false)]        // Copper Spear (Ordinary): quest pistol 4003074
    [InlineData("ZZB005203", false)]        // Dark Spear (Superior): quest pistol 4003078
    [InlineData("IDName00003542", false)]   // Short Gun
    [InlineData("IDName00003570", false)]   // Flintlock (火石枪): pistol 4001370
    public void Guns_take_the_stance_of_their_family(string item, bool longGun)
    {
        Assert.Equal(8, ItemCatalog.Number(item, "Kind"));
        Assert.Equal(longGun, ClientSession.LongGun(item));
    }

    /// <summary>Every gun's LongGun agrees with its model: the long guns are 1.19-1.50 m long, the pistols 0.30-0.78 m
    /// (the length of the mesh its weapon ini names). A gun moved to another model without its family keeps the stance
    /// the family gives it, so this catches a mapping that would fall out of step.</summary>
    [Client070InstallFact]
    public void Every_gun_is_held_by_the_stance_its_model_length_shows()
    {
        string resource = Path.Combine(TestEnvironment.ClientPath!, "resource");
        var wrong = new List<string>();
        int guns = 0;
        foreach (string item in ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "Kind") == 8 && ItemCatalog.Number(n, "WearModel") > 0))
        {
            foreach (int model in new[] { ItemCatalog.Number(item, "WearModel"), ItemCatalog.Number(item, "WearModelF") }.Where(m => m > 0).Select(_fixture.Server!.Context.ItemModels.For).Distinct())
            {
                string ini = Path.Combine(resource, "ini", "objects", "weapon", "0", model + ".ini");
                string mesh = File.ReadAllLines(ini).Select(l => l.Split('=', 2)).Where(p => p.Length == 2 && p[0].Trim() == "MODEL")
                    .Select(p => p[1].Trim()).Last(m => !m.EndsWith("4999999", StringComparison.Ordinal));
                string dir = Path.Combine(resource, "MODELS", Path.GetDirectoryName(mesh.Replace('\\', Path.DirectorySeparatorChar))!);
                string gm = Directory.GetFiles(dir).First(f => string.Equals(Path.GetFileName(f), Path.GetFileName(mesh.Replace('\\', '/')) + ".gm", StringComparison.OrdinalIgnoreCase));
                var size = GmModel.Load(gm).BoundsSize;
                float length = Math.Max(size.X, Math.Max(size.Y, size.Z));
                if ((length > 0.9f) != ClientSession.LongGun(item))
                    wrong.Add($"{item}: model {model} is {length:F2} m long, LongGun {ItemCatalog.Number(item, "LongGun")}");
            }
            guns++;
        }
        Assert.True(guns >= 70, $"only {guns} guns");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>What the server itself puts into a hand (armed monsters, deck captains and sailors, guards): a gun goes with the
    /// stance its length shows, 5 for a pistol and 6 for a long gun, and nothing else takes those stances. The boarding captain
    /// held the 1.21 m Long-barrel Gun as a pistol (Soldier96 2026-12-26).</summary>
    [Client070InstallFact]
    public void Every_gun_the_server_hands_out_goes_with_its_stance()
    {
        string objects = Path.Combine(TestEnvironment.ClientPath!, "resource", "MODELS", "object");
        var boarding = new BoardingRules();
        var pvp = _fixture.Server!.Context.Data.Rules.Pvp;
        var handed = MonsterArms.All.Select(a => (Who: a.Key, Model: a.Value.RightHand != 0 ? a.Value.RightHand : a.Value.LeftHand, Set: a.Value.ActionSet))
            .Concat(boarding.SailorWeapons.Select(w => (Who: "deck sailor", w.Model, Set: w.ActionSet)))
            .Append((Who: "deck captain", boarding.CaptainWeapon.Model, Set: boarding.CaptainWeapon.ActionSet))
            .Append((Who: "guard", Model: pvp.GuardWeapon, Set: pvp.GuardActionSet)).ToList();
        var wrong = new List<string>();
        int guns = 0;
        foreach ((string who, int model, int set) in handed)
        {
            GmModel mesh = GmModel.Load(Directory.GetFiles(objects).First(f => Path.GetFileName(f).Equals(model + ".gm", StringComparison.OrdinalIgnoreCase)));
            bool gun = mesh.Labels.Any(l => l.Name.Equals("gun1", StringComparison.OrdinalIgnoreCase)); // the muzzle
            float length = Math.Max(mesh.BoundsSize.X, Math.Max(mesh.BoundsSize.Y, mesh.BoundsSize.Z));
            if (gun ? set != (length > 0.9f ? 6 : 5) : set is 5 or 6) wrong.Add($"{who}: {(gun ? "gun" : "weapon")} {model}, {length:F2} m, in stance {set}");
            if (gun) guns++;
        }
        Assert.True(guns >= 6, $"only {guns} guns");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void No_cutlass_shows_the_rapier()
    {
        // the Cutlass family (Old, High-level, Light, Broad, plain); the rapier 4000040 belongs to the Double-edged Sword (佩剑, icon 210002)
        foreach (string item in new[] { "IDName00000342", "IDName00000344", "IDName00000345", "IDName00000346", "IDName00000347" })
            Assert.NotEqual(4000040, ItemCatalog.Number(item, "WearModel"));
    }
}
