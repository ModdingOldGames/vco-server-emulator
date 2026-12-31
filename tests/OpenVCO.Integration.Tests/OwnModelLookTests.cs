using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The looks our own models brought (docs/models.md section 10): the hulls, sails and flags of the NPC ships
/// (ship-looks.json), the weapons (item-looks.json) and the notice boards.
/// </summary>
[Collection("server")]
public sealed class OwnModelLookTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public OwnModelLookTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private SeaWorld Sea => SeaWorld.Of(_fixture.Server!.Context);
    private ItemModelFallbacks Fallbacks => _fixture.Server!.Context.ItemModels;

    private SeaNpcDefinition Dressed(string prefix, int rank, string kind, int id, string name = "")
    {
        SeaNpcDefinition ship = SeaContent.Pirate(Sea.Combat, id, 0, prefix, rank, kind, 0, 0, name);
        Sea.Looks.Dress(ship, SeaShipLooks.Pirate, prefix, "", id);
        return ship;
    }

    [Fact]
    public void Tortue_is_not_called_Athens() // as in 0.70's own map file
    {
        GameData data = _fixture.Server!.Context.Data;
        Assert.Equal("trd001", data.SceneNameKeyOf(1521001));
        Assert.Equal("IDName00003353", data.SceneNameKeyOf(1024001));
    }

    [Fact]
    public void Every_hull_can_be_drawn_and_all_our_ships_sail()
    {
        var hulls = Sea.Looks.Rules.SelectMany(r => r.Hulls).ToHashSet();
        Assert.All(hulls.Where(h => h >= 2019001), h => Assert.InRange(Fallbacks.For(h), 2011001, 2011070));
        Assert.Equal(Enumerable.Range(2019001, 13), hulls.Where(h => h >= 2019001).Order());
        Assert.All(Sea.Looks.Rules, r => Assert.NotEmpty(r.Hulls));
        Assert.DoesNotContain(2011025, hulls); // has no texture in the install
    }

    [Client070InstallFact]
    public void Every_070_hull_sail_and_flag_is_in_the_install()
    {
        string resource = Path.Combine(TestEnvironment.ClientPath!, "resource");
        Assert.All(Sea.Looks.Rules.SelectMany(r => r.Hulls).Where(h => h < 2019001).Distinct(), h => Assert.True(File.Exists(Path.Combine(resource, "ini", "objects", h + ".ini")), h.ToString()));
        Assert.All(Sea.Looks.Rules.SelectMany(r => r.Sails).Concat(Sea.Looks.Nations.Values.SelectMany(n => n.Sails)).Distinct(),
            s => Assert.True(File.Exists(Path.Combine(resource, "TEXTURES", "object", "sails", s + ".tga.tx")), s.ToString()));
        Assert.All(Sea.Looks.Rules.Select(r => r.Flag ?? 0).Concat(Sea.Looks.Nations.Values.Select(n => n.Flag)).Distinct(),
            f => Assert.True(File.Exists(Path.Combine(resource, "TEXTURES", "object", "flags", "flags", f + ".tga.tx")), f.ToString()));
    }

    [Fact]
    public void Each_region_has_ships_of_its_own_and_the_look_changes_no_stat()
    {
        var byRegion = new Dictionary<string, HashSet<int>>();
        foreach (SeaRegion region in Sea.Combat.Regions)
            foreach (int rank in Enumerable.Range(1, region.MaxRank))
                foreach (PirateKind kind in Sea.Combat.Kinds)
                    for (int id = 1; id <= 24; id++)
                    {
                        SeaNpcDefinition plain = SeaContent.Pirate(Sea.Combat, id, 0, region.ShipPrefix, rank, kind.Name, 0, 0), ship = Dressed(region.ShipPrefix, rank, kind.Name, id);
                        Assert.Contains(Sea.Looks.Rules, r => r.At.Contains(region.ShipPrefix) && r.Hulls.Contains(ship.Model) && rank >= r.Ranks[0] && rank <= r.Ranks[1]);
                        Assert.Equal((plain.Hull, plain.Sail, plain.Sailors, plain.Cannons, plain.Speed, plain.Gold, plain.Level, plain.Name, plain.Loot),
                            (ship.Hull, ship.Sail, ship.Sailors, ship.Cannons, ship.Speed, ship.Gold, ship.Level, ship.Name, ship.Loot));
                        (byRegion.TryGetValue(region.Key, out HashSet<int>? set) ? set : byRegion[region.Key] = []).Add(ship.Model);
                    }
        foreach ((string region, HashSet<int> hulls) in byRegion) _output.WriteLine($"{region}: {string.Join(" ", hulls.Order())}");
        Assert.Contains(2019002, byRegion["Crete"].Concat(byRegion["Gibraltar"]));
        Assert.Contains(2019005, byRegion["Ryukyu"]);
        Assert.Contains(2019006, byRegion["Ryukyu"]);
        Assert.Contains(2019012, byRegion["BlackSea"]);
        Assert.Contains(2019009, byRegion["Cape"]);
        foreach (string asia in new[] { "Ryukyu", "SouthSea" }) Assert.DoesNotContain(byRegion[asia], h => h is 2019001 or 2019002 or 2019007 or 2019008 or 2019012);
        foreach (string west in new[] { "Crete", "Corsica", "Baltic", "NorthSea" }) Assert.DoesNotContain(byRegion[west], h => h is 2019005 or 2019006 or 2019013);
    }

    [Fact]
    public void Ships_of_one_kind_come_in_all_five_colours_and_each_keeps_its_own()
    {
        int[] colours = Enumerable.Range(1, 60).Select(id => Dressed("Crete", 5, "Armed", id).Color).ToArray();
        Assert.Equal([0, 1, 2, 3, 4], colours.Distinct().Order());
        Assert.Equal(colours, Enumerable.Range(1, 60).Select(id => Dressed("Crete", 5, "Armed", id).Color));
        Assert.All(Sea.Looks.Rules.Where(r => r.Hulls.Any(h => h < 2019001)), r => Assert.All(r.Colors, c => Assert.InRange(c, 0, 3))); // 0.70 hulls have no more
    }

    /// <summary>Every name in the table is a ship of seacombat.json, so a renamed boss does not lose its hull unnoticed.</summary>
    [Fact]
    public void Named_looks_belong_to_ships_that_exist()
    {
        SeaCombatData sea = Sea.Combat;
        var names = sea.WorldSpawns.Select(s => s.Name).Concat(sea.Instances.SelectMany(i => i.Fleets.Select(f => f.Name).Append(i.Boss?.Name ?? "")))
            .Concat(sea.Battlefields.Select(b => b.Flagship?.Name ?? "")).Concat(sea.Traffic.Classes.SelectMany(c => c.Tiers.Select(t => t.Name))).ToHashSet();
        Assert.All(Sea.Looks.Rules.SelectMany(r => r.Names), n => Assert.Contains(n, names));
        Assert.All(sea.WorldSpawns.Where(s => s.Boss), s => Assert.Contains(Sea.Looks.Rules, r => r.Names.Contains(s.Name)));
        Assert.All(sea.Traffic.Nations.Values, n => Assert.True(Sea.Looks.Nations.ContainsKey(n), n));
    }

    [Fact]
    public void Bounty_captains_keep_sails_and_flags_of_their_own()
    {
        BountyRules rules = BountyDirectory.Of(_fixture.Server!.Context).Rules;
        var sails = Sea.Looks.Rules.SelectMany(r => r.Sails).Concat(Sea.Looks.Nations.Values.SelectMany(n => n.Sails)).ToHashSet();
        var flags = Sea.Looks.Rules.Select(r => r.Flag ?? 0).ToHashSet();
        Assert.DoesNotContain(rules.SailCloths, sails.Contains);
        Assert.DoesNotContain(rules.Flags, flags.Contains);
        var sheet = new VoyageCentury.Core.Persistence.Bounty { Kind = "sea", Name = "Ivar Holm", Prefix = "North Sea", Rank = 5, ShipKind = "Raiding", Scene = 1000001,
            SailCloth = rules.SailCloths[0], Flag = rules.Flags[0], HullPercent = 100, CannonsPercent = 100, SailorsPercent = 100 };
        SeaNpcDefinition a = BountyDirectory.Of(_fixture.Server!.Context).ShipOf(sheet), b = BountyDirectory.Of(_fixture.Server!.Context).ShipOf(sheet);
        Assert.Equal((a.Model, a.Color), (b.Model, b.Color));
        Assert.Equal((rules.SailCloths[0], rules.Flags[0]), (a.SailCloth, a.Flag));
    }

    [Fact]
    public void The_open_sea_is_divided_into_waters()
    {
        Assert.Equal("Caribbean", Sea.WatersAt(1000001, 1353, 66));
        Assert.Equal("Caribbean", Sea.WatersAt(1521003, 0, 0)); // offshore Tortue
        Assert.Equal("Levant", Sea.WatersAt(1000001, -316, -325));
        Assert.Equal("North Atlantic", Sea.WatersAt(1000001, 79, -552));
        Assert.Equal("East Asia", Sea.WatersAt(1000003, -1903, -185));
        Assert.Equal("Indian Ocean", Sea.WatersAt(1000003, -773, 2));
        Assert.Equal("", Sea.WatersAt(1000001, 196, 319)); // the Guinea coast: the plain hulls of the ranks
    }

    /// <summary>The pieces of the expeditions (docs/values/overland-gear.csv): new roads bring new looks, so the lists below leave them out.</summary>
    private static bool FromARoad(string key) => System.Text.RegularExpressions.Regex.IsMatch(key, "^OVR1[0-9]{3,4}$");

    [Fact]
    public void Our_weapons_are_on_their_articles_in_their_colours()
    {
        Dictionary<string, ItemLook> looks = ItemLooks.Load(_fixture.Server!.Settings).Where(l => l.Value.Model is >= 4900001 and < 4950001).ToDictionary();
        Assert.Equal(Enumerable.Range(4900001, 21).Concat(Enumerable.Range(4900030, 11)), looks.Where(l => !FromARoad(l.Key)).Select(l => l.Value.Model).Distinct().Order());
        foreach ((string key, ItemLook look) in looks)
        {
            Assert.Equal("RightHand", ItemCatalog.Text(key, "WearProp"));
            int model = ItemCatalog.Number(key, "WearModel");
            Assert.Equal(model, ItemCatalog.Number(key, "WearModelF"));
            Assert.Equal((look.Model, look.Color), (ItemModelFallbacks.ModelOf(model), (model - 4900000) / 10000));
            Assert.InRange(Fallbacks.For(model), 4000039, 4899999);
        }
        Assert.Equal(4920009, ItemCatalog.Number("IDName_XZB000027", "WearModel")); // green
        Assert.Equal(4001430, Fallbacks.For(4920009));
        Assert.Equal(4949901, ItemModelFallbacks.ModelOf(4949901)); // a test model is no colour of another
    }

    /// <summary>The 25 outfits and the companies' 27 coats, one for each of nine ranks: the woman's cut one id higher; an article for one sex has a partner for the other in the same clothes
    /// and colour, except the sets anybody wears.</summary>
    [Fact]
    public void Our_clothes_are_on_their_articles_with_a_cut_for_each_sex()
    {
        Dictionary<string, ItemLook> looks = ItemLooks.Load(_fixture.Server!.Settings).Where(l => l.Value.Model is >= 3490001 and <= 3499999).ToDictionary();
        Assert.Equal(Enumerable.Range(0, 25 + 27).Select(i => 3490001 + 2 * i), looks.Where(l => !FromARoad(l.Key)).Select(l => l.Value.Model).Distinct().Order());
        foreach ((string key, ItemLook look) in looks)
        {
            Assert.Equal("BodyType", ItemCatalog.Text(key, "WearProp"));
            Assert.Equal((look.Model, look.Model + 1, look.Color),
                (ItemCatalog.Number(key, "WearModel"), ItemCatalog.Number(key, "WearModelF"), ItemCatalog.Number(key, "WearColor")));
            Assert.True(Fallbacks.For(look.Model) is > 3401002 and < 3410000, $"{look.Model}: a 0.70 body of its own"); // not the starter clothes of an id the table lacks
            Assert.True(Fallbacks.For(look.ModelF) % 2 == 0 || Fallbacks.For(look.ModelF) != Fallbacks.For(look.Model), $"{look.ModelF}: the woman's");
        }
        foreach (var same in looks.Where(l => !FromARoad(l.Key) && ItemCatalog.NeedSex(l.Key) != null).GroupBy(l => (l.Value.Model, l.Value.Color)))
            Assert.Equal([0, 1], same.Select(l => ItemCatalog.NeedSex(l.Key)!.Value).Distinct().Order());
    }

    /// <summary>The 20 hats and the companies' nine: each sex has its own cut, and the caps of the officers differ by rank, the same for the man's and the
    /// woman's article.</summary>
    [Fact]
    public void Our_hats_are_on_their_articles_with_a_cut_for_each_sex()
    {
        Dictionary<string, ItemLook> looks = ItemLooks.Load(_fixture.Server!.Settings).Where(l => l.Value.Model is >= 4950001 and <= 4989999).ToDictionary();
        Assert.Equal(Enumerable.Range(4950001, 20 + 9), looks.Where(l => !FromARoad(l.Key)).Select(l => l.Value.Model).Distinct().Order());
        foreach ((string key, ItemLook look) in looks)
        {
            Assert.Equal("Hat", ItemCatalog.Text(key, "WearProp"));
            Assert.Equal((look.Model, look.Model + 500, look.Color),
                (ItemCatalog.Number(key, "WearModel"), ItemCatalog.Number(key, "WearModelF"), ItemCatalog.Number(key, "WearColor")));
            Assert.InRange(look.Color, 0, FromARoad(key) ? 9 : 2);
            Assert.NotEqual(4000192, Fallbacks.For(look.Model)); // the plain hat of an id the table lacks
            Assert.Equal(Fallbacks.For(look.Model), Fallbacks.For(look.ModelF));
        }
        (int, int) Officer(int article) => (looks[$"IDName_XZB{article:D6}"].Model, looks[$"IDName_XZB{article:D6}"].Color);
        for (int man = 1041; man <= 1079; man += 2) Assert.Equal(Officer(man), Officer(man + 1));
        Assert.Equal([(4950010, 1), (4950010, 2), (4950010, 0)], new[] { 1055, 1057, 1059 }.Select(Officer)); // Rear Admiral, Vice Admiral, Admiral
        Assert.Equal([(4950009, 1), (4950009, 2), (4950009, 0)], new[] { 1075, 1077, 1079 }.Select(Officer));
    }

    /// <summary>A hat of ours in two cuts (4950003 for men, 4950503 for women): item-looks.json puts both on the article, each sex
    /// wears its own (players and bots alike: both go through WornLook), the Codex shows both, and the original client gets the
    /// 0.70 hat of each.</summary>
    [Fact]
    public void A_hat_of_ours_can_have_a_cut_for_each_sex()
    {
        const int man = 4950003, woman = 4950503;
        string key = ItemCatalog.Names.First(n => ItemCatalog.Text(n, "WearProp") == "Hat" && ItemCatalog.NeedSex(n) == null && ItemCatalog.Number(n, "WearModel") > 0);
        var article = (Dictionary<string, object>)ItemCatalog.Find(key)!;
        var before = new Dictionary<string, object>(article);
        string root = Directory.CreateDirectory(TestFolders.New("hatlooks")).FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "data", "game"));
            File.WriteAllText(Path.Combine(root, "data", "game", ItemLooks.File), $"{{ \"Items\": {{ \"{key}\": {{ \"Model\": {man}, \"ModelF\": {woman}, \"Color\": 2 }} }} }}");
            ItemLooks.Apply(new VoyageCentury.Core.Configuration.EmulatorSettings { Root = root }, new() { [key] = article });

            VoyageCentury.Core.Persistence.CharacterRecord Wearer(int role, int face) => new()
            {
                Name = "Hat", Role = role, Face = face, Body = role == 3001002 ? 3401002 : 3401001,
                Bags = new() { [OpenVCO.Protocol.ViewId.Equipped] = new() { [1] = new VoyageCentury.Core.Persistence.ItemStack { Name = key } } },
            };
            Assert.Equal((man, 2), (WornLook.Of(Wearer(3001001, 3101001)).Hat, WornLook.Of(Wearer(3001001, 3101001)).CapColor));
            Assert.Equal((woman, 2), (WornLook.Of(Wearer(3001002, 3101002)).Hat, WornLook.Of(Wearer(3001002, 3101002)).CapColor));
        }
        finally
        {
            article.Clear();
            foreach ((string name, object value) in before) article[name] = value;
        }
        var table = new ItemModelFallbacks(new Dictionary<int, int> { [man] = 4000939, [woman] = 4000940 });
        Assert.Equal((4000939, 4000940), (table.For(man), table.For(woman)));
    }

    [Fact]
    public void Boards_are_built_like_their_city()
    {
        Assert.Equal((4990001, 4990002), (BountyBoards.ModelOf(1007001, BountyBoards.Combat), BountyBoards.ModelOf(1007001, BountyBoards.Crafting)));
        Assert.Equal((4990003, 4990004), (BountyBoards.ModelOf(1026001, BountyBoards.Combat), BountyBoards.ModelOf(1026001, BountyBoards.Crafting)));
        Assert.Equal((4990005, 4990006), (BountyBoards.ModelOf(1058001, BountyBoards.Combat), BountyBoards.ModelOf(1058001, BountyBoards.Crafting)));
        foreach (NpcDefinition board in _fixture.Server!.Context.Data.Npcs.Values.Where(n => n.Board.Length > 0))
            Assert.Equal(board.Board == BountyBoards.Combat ? 4000254 : 4001110, Fallbacks.For(board.Model));
    }
}
