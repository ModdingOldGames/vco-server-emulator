using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Profession outfits ask for their profession (data/game/outfit-professions.csv, docs/outfit-professions.md).</summary>
[Collection("server")]
public sealed class OutfitProfessionTests(ServerFixture fixture)
{
    private const string PirateCoat = "ZZB001101", GuardianArmour = "ZZB001269", OfficerCoat = "ZZB001689";

    private GameData Data => fixture.Server!.Context.Data;

    private static IEnumerable<string> Pieces => ItemCatalog.Names.Where(name => ProfessionOutfits.RouteOf(name) > 0);

    [Client070InstallFact]
    public void Every_piece_of_the_table_asks_for_its_profession_and_all_other_clothes_for_none()
    {
        string[][] rows = File.ReadAllLines(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "outfit-professions.csv")).Skip(1).Select(line => line.Split(',')).ToArray();
        Assert.Equal(rows.Select(row => row[0]).Order(), Pieces.Order());
        foreach (string[] row in rows)
        {
            Assert.Equal(int.Parse(row[1]), ItemCatalog.Number(row[0], "NeedWork"));
            Assert.Equal(row[2], ProfessionOutfits.NameOf(int.Parse(row[1])));
            Assert.Equal(int.Parse(row[1]), ProfessionOutfits.RouteNamed(Data.Research070.Profession(int.Parse(row[1]))!.Name));
            Assert.Equal(Data.NameOf(row[0]), row[3]);
            Assert.Contains(row[4], new[] { "bbo", "name" });
            Assert.Equal(0, ItemCatalog.Number(row[0], "NeedWorkLevel"));   // the level asked for is the skill's, as before
        }
        // Verne's first robe goes to every beginner
        Assert.True(ProfessionOutfits.Fits("ZZB001352", 0) && ProfessionOutfits.Fits("ZZB001846", 0));
        Assert.DoesNotContain(ItemCatalog.Names, name => ItemCatalog.Number(name, "Kind") is >= 5 and <= 8 && ItemCatalog.Number(name, "NeedWork") > 0);
    }

    [Client070InstallFact]
    public void Each_profession_has_one_piece_of_every_level_for_men_and_for_women()
    {
        foreach (string piece in Pieces)
            foreach (int route in new[] { 1, 2, 3, 4, 5 })
                foreach (bool female in new[] { false, true })
                {
                    string other = ProfessionOutfits.Counterpart(piece, route, female)!;
                    Assert.True(other != null, $"{piece}: nothing for {route}, {(female ? "women" : "men")}");
                    Assert.Equal(route, ProfessionOutfits.RouteOf(other));
                    foreach (string same in new[] { "Kind", "NeedSkillLevel" }) Assert.Equal(ItemCatalog.Number(piece, same), ItemCatalog.Number(other, same));
                    Assert.True(ItemSex.Fits(ItemCatalog.NeedSex(other), female));
                }
        Assert.Null(ProfessionOutfits.Counterpart(PirateCoat, 0, true));
        Assert.Null(ProfessionOutfits.Counterpart("ZZB001352", 3, true));
    }

    [Client070InstallFact]
    public void A_choice_offers_the_own_professions_piece_only_and_without_one_all()
    {
        QuestBook book = QuestBook.For(fixture.Server!.Settings);
        QuestRewards.Chooser Who(int route, bool female) => new(female, Data.Research070.Profession(route)?.Name ?? "", "", _ => 0, Data.NameOf);
        QuestDefinition[] outfits = book.Quests.Where(q => q.RewardChoice && q.RewardItems.Any(i => ProfessionOutfits.RouteOf(i.Name) > 0)).ToArray();
        Assert.True(outfits.Length >= 9);
        foreach (QuestDefinition quest in outfits)
            foreach (bool female in new[] { false, true })
            {
                foreach (int route in new[] { 1, 2, 3, 4, 5 })
                {
                    QuestItem only = Assert.Single(QuestRewards.Options(quest, Who(route, female)));
                    Assert.Equal(route, ProfessionOutfits.RouteOf(only.Name));
                    Assert.Contains(only, QuestRewards.Granted(quest, Who(route, female)));
                }
                Assert.Equal([1, 2, 3, 4, 5], QuestRewards.Options(quest, Who(0, female)).Select(i => ProfessionOutfits.RouteOf(i.Name)).Order());
            }
        // a choice without outfits is as it was: every weapon stays on offer
        Assert.Equal(3, QuestRewards.Options(book.Find(740)!, Who(1, false)).Count);
    }

    [Client070InstallFact]
    public async Task Putting_on_asks_for_the_profession_and_what_is_worn_stays()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "outfitwork", Password = "secret" });
        var heard = new List<string>();
        client.SystemMessageReceived += message => { lock (heard) heard.Add(message.Text); };
        await client.JoinAsync("outfitwork");
        World world = fixture.Server!.Context.World;
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, TimeSpan.FromSeconds(10)), "not in the world");
        lock (world.Sync)
        {
            ClientSession session = world.Sessions.Last(s => s.InWorld && s.Name.Equals("outfitwork", StringComparison.OrdinalIgnoreCase));
            Dictionary<int, ItemStack> worn = session.Bags[ViewId.Equipped], bag = session.Bags[ViewId.BagEquip];
            Assert.False(session.IsFemale);
            session.Character.WorkRoute = 3;
            var setLevel = typeof(ClientSession).GetMethod("SetSkillLevel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            foreach (string skill in new[] { "SKILL_NAVIGATE", "SKILL_HAND", "SKILL_SPEECHCRAFT", "SKILL_SEABATTLE" }) setLevel.Invoke(session, [skill, 60]);
            // an old save: a pirate in the armour of a guardian
            foreach (int slot in worn.Where(p => ItemCatalog.Number(p.Value.Name, "Kind") == 3).Select(p => p.Key).ToList()) worn.Remove(slot);
            string armour = Pieces.First(p => ProfessionOutfits.RouteOf(p) == 2 && ItemCatalog.Number(p, "Kind") == 3 && ItemSex.Fits(ItemCatalog.NeedSex(p), false));
            worn[2] = new ItemStack { Name = armour, Photo = Data.PhotoOf(armour) };
            session.RefreshStats();
            Assert.Equal(armour, worn[2].Name);

            Assert.True(session.MoveGear(ViewId.Equipped, 2));
            int at = bag.Single(p => p.Value.Name == armour).Key;
            session.MoveGear(ViewId.BagEquip, at);
            Assert.False(worn.ContainsKey(2));
            Assert.Equal(armour, bag[at].Name);

            string own = ProfessionOutfits.Counterpart(armour, 3, false)!;
            bag[at] = new ItemStack { Name = own, Photo = Data.PhotoOf(own) };
            session.MoveGear(ViewId.BagEquip, at);
            Assert.Equal(own, worn[2].Name);
        }
        Assert.True(await client.PumpUntilAsync(() => { lock (heard) return heard.Any(t => t.Contains("Imperial Guardian")); }, TimeSpan.FromSeconds(5)), "no word why");
    }

    [Client070InstallFact]
    public async Task Bots_from_old_saves_change_into_something_that_fits()
    {
        string work = TestFolders.New("outfitwork");
        Directory.CreateDirectory(work);
        EmulatorSettings settings = EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Population.Enabled = true;
        settings.Population.Size = 2;
        settings.Population.FullBots = false;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = 600_000;
        settings.Population.Seed = 5151;
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            CharacterRecord record = population.Record(population.Bots[0])!;
            foreach (string skill in new[] { "SKILL_NAVIGATE", "SKILL_HAND", "SKILL_SPEECHCRAFT", "SKILL_SEABATTLE" }) population.Progress.SetSkillLevel(record, skill, 30);
            string Worn() => record.Bags![ViewId.Equipped].Values.Single(i => ItemCatalog.Number(i.Name, "Kind") == 3).Name;

            record.WorkRoute = 3;
            population.Progress.Wear(record, GuardianArmour);
            Assert.True(population.Simulator.WearOwnProfession(record));
            Assert.Equal(ProfessionOutfits.Counterpart(GuardianArmour, 3, CharacterSex.IsFemale(record)), Worn());
            Assert.False(population.Simulator.WearOwnProfession(record));

            record.WorkRoute = 0;
            Assert.True(population.Simulator.WearOwnProfession(record));
            Assert.Equal(0, ProfessionOutfits.RouteOf(Worn()));
        }
    }

    [Client070InstallFact]
    public void An_exchanged_piece_is_as_worn_as_before()
    {
        var piece = new ItemStack { Name = OfficerCoat, Wear = 40, MaxLoss = 10, FullPrice = true };
        string other = ProfessionOutfits.Counterpart(OfficerCoat, 2, false)!;
        ProfessionOutfits.Exchange(piece, other, 7, 123);
        Assert.Equal((other, 7, 123, true), (piece.Name, piece.Photo, piece.SellsFor, piece.FullPrice));
        Assert.Equal(40 * ItemCatalog.Number(other, "DFGMax") / ItemCatalog.Number(OfficerCoat, "DFGMax"), piece.Wear);
        Assert.Equal(123, piece.Clone().SellsFor);
    }
}
