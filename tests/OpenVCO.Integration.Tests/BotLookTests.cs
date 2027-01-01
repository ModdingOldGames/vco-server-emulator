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

/// <summary>Every bot has a face and hair colour of his own, by his name (Data.BotLooks; Soldier96, 2026-12-26).</summary>
[Collection("server")]
public sealed class BotLookTests
{
    private static EmulatorSettings Settings(string work)
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Population.Enabled = true;
        settings.Population.Size = 24;
        settings.Population.Seed = 77;
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.Guilds = false;
        return settings;
    }

    [ClientInstallFact]
    public void Faces_and_hair_colours_are_spread_evenly_and_keep_by_the_name()
    {
        EmulatorSettings settings = Settings(TestFolders.New("botlook"));
        GameData data = GameData.Load(settings);
        CreationData creation = data.Creation;
        bool Settle(CharacterRecord record) => BotLooks.Settle(record, data, settings.CharacterModels);
        foreach (CreationChoice role in creation.Roles)
        {
            List<int> fitting = creation.Faces.Where(face => face.Matches(role)).Select(face => face.Id).ToList();
            var seen = new List<CharacterRecord>();
            for (int i = 0; i < 1000; i++)
            {
                CharacterRecord Bot(string name) => new() { Name = name, Role = role.Id, Face = creation.FaceFor(role).Id };
                CharacterRecord bot = Bot("Captain" + i), again = Bot("CAPTAIN" + i);
                Assert.True(Settle(bot));
                Assert.True(Settle(again));
                Assert.Equal((bot.Face, bot.HairColor), (again.Face, again.HairColor));
                bot.Face = creation.FaceFor(role).Id;
                Assert.False(Settle(bot)); // once
                Assert.Equal(0, again.Hair); // the cut is the hat's business
                seen.Add(again);
            }
            foreach (int face in fitting) Assert.InRange(seen.Count(bot => bot.Face == face) * fitting.Count, 800, 1200);
            Assert.All(seen, bot => Assert.Contains(bot.Face, fitting));
            for (int colour = 0; colour < BotLooks.White; colour++) Assert.InRange(seen.Count(bot => bot.HairColor == colour), 180, 270);
            Assert.InRange(seen.Count(bot => bot.HairColor == BotLooks.White), 70, 130); // white hair: about one in ten
        }
    }

    /// <summary>Every name a bot can have is in the table, half of each source are women, and the looks follow the name; an
    /// operator's own share of women stays.</summary>
    [ClientInstallFact]
    public void The_sex_of_a_bot_fits_his_name()
    {
        EmulatorSettings settings = Settings(TestFolders.New("botlook-sex"));
        GameData data = GameData.Load(settings);
        ItemCatalog.Load(settings);
        foreach (string[] names in new[] { BotPopulation.FirstNames, OpenVCO.Bots.Personas.PersonaCatalog.Names, data.Bots.Names.ToArray() })
        {
            Assert.All(names, name => Assert.NotNull(BotNames.IsWoman(name)));
            Assert.Equal(names.Length, 2 * names.Count(name => BotNames.IsWoman(name) == true));
        }
        Assert.Equal(new bool?[] { true, false, true, false, false, null, null }, new[] { "botAnna8", "botHenrik", "HelenaLund", "HenriHaas", "Marcoxx", "Botany", "captain" }.Select(BotNames.IsWoman));

        List<CharacterRecord> hosted = Enumerable.Range(0, 200)
            .Select(i => BotLooks.Hosted("bot" + data.Bots.Names[i % data.Bots.Names.Count] + (i < data.Bots.Names.Count ? "" : i), data, settings.CharacterModels, null)).ToList();
        Assert.All(hosted, bot => Assert.Equal(BotNames.IsWoman(bot.Name), CharacterSex.IsFemale(bot)));
        Assert.All(hosted, bot => Assert.False(CharacterSex.Repair(bot, data.Creation), bot.Name));
        foreach (CharacterRecord bot in hosted)
            foreach (ItemStack item in bot.Bags?[ViewId.Equipped].Values.ToList() ?? [])
                Assert.True(ItemSex.Fits(ItemCatalog.NeedSex(item.Name), CharacterSex.IsFemale(bot)) && ItemCatalog.Number(item.Name, "Level") <= 1, item.Name);
        static (int, int) Clothes(CharacterRecord bot) => (WornLook.Of(bot).Body, WornLook.Of(bot).TexColor);
        foreach (bool woman in new[] { false, true })
            Assert.Equal(7, hosted.Where(bot => CharacterSex.IsFemale(bot) == woman).Select(Clothes).Distinct().Count());
        Assert.True(hosted.Take(8).Select(Clothes).Distinct().Count() >= 6, "clothes of the first eight: " + string.Join(", ", hosted.Take(8).Select(bot => bot.Name + " " + Clothes(bot))));

        // an operator's share of women: the hosted bots' names follow it, and the look found from the name is the one they were named for
        settings.CharacterModels.BalancedFemalePercent = 75;
        int women = 0;
        List<string> named = Enumerable.Range(0, 40).Select(i => BotDirector.NameOf(settings, data, i)).ToList();
        for (int i = 0; i < named.Count; i++)
        {
            bool woman = CharacterModels.BalancedLook(settings.CharacterModels, data.Creation, CharacterModels.DirectorStart(settings) + i, i)!.Value.Role.Sex == 1;
            Assert.Equal((bool?)woman, BotNames.IsWoman(named[i]));
            Assert.EndsWith(i.ToString(), named[i]);
            if (woman) women++;
        }
        Assert.Equal((30, 40), (women, named.Distinct().Count()));

        settings.CharacterModels.BalancedFemalePercent = 100;
        var kept = new CharacterRecord { Name = "MarcoDias", Role = CharacterSex.FemaleRole, Face = 3101002, Body = 3401002, CharModel = "mypack" };
        Assert.True(BotLooks.Settle(kept, data, settings.CharacterModels));
        Assert.True(CharacterSex.IsFemale(kept));
        Assert.Equal("mypack", kept.CharModel);
    }

    /// <summary>A saved bot whose sex changes keeps his gear, in the cut of the new sex.</summary>
    [ClientInstallFact]
    public void A_changed_bot_wears_the_same_gear_in_his_own_cut()
    {
        EmulatorSettings settings = Settings(TestFolders.New("botlook-gear"));
        GameData data = GameData.Load(settings);
        ItemCatalog.Load(settings);
        var bot = new CharacterRecord
        {
            Name = "HendrikVries", BotLook = 1, Role = CharacterSex.FemaleRole, Face = 3101002, Body = 3401002, CharModel = "mypack",
            Bags = new() { [ViewId.Equipped] = new() { [2] = new ItemStack { Name = "IDName00000656", Photo = data.PhotoOf("IDName00000656"), Amount = 1, Wear = 3 } } },
        };
        Assert.True(BotLooks.Settle(bot, data, settings.CharacterModels));
        ItemStack worn = bot.Bags[ViewId.Equipped][2];
        Assert.Equal(("IDName00000655", data.PhotoOf("IDName00000655"), 3), (worn.Name, worn.Photo, worn.Wear));
        Assert.Equal((CharacterSex.MaleRole, 3401001, ""), (bot.Role, bot.Body, bot.CharModel));
        Assert.False(CharacterSex.IsFemale(bot));

        var lost = new List<string>();
        foreach (string item in ItemCatalog.Names.Where(item => ItemCatalog.NeedSex(item) != null && ItemCatalog.Text(item, "WearProp").Length > 0))
        {
            string? cut = ItemSex.OtherCut(item, ItemCatalog.NeedSex(item) == ItemSex.Male, data.NameOf);
            if (cut == null) lost.Add(item + " " + data.NameOf(item));
            else Assert.Equal((ItemCatalog.Number(item, "Level"), ItemCatalog.Number(item, "AddDF"), ItemCatalog.Text(item, "WearProp")), (ItemCatalog.Number(cut, "Level"), ItemCatalog.Number(cut, "AddDF"), ItemCatalog.Text(cut, "WearProp")));
        }
        // a few have no twin with the same stats (a festival costume, two hats): a changed bot keeps them on
        Assert.True(lost.Count <= 6, "no other cut: " + string.Join(", ", lost));
    }

    /// <summary>An old save: its bots change once to their own faces, the player of the same save keeps his, and what a bot
    /// was given afterwards stays.</summary>
    [ClientInstallFact]
    public async Task Bots_of_an_old_save_change_once_and_players_never()
    {
        string work = TestFolders.New("botlook-old");
        Directory.CreateDirectory(work);
        async Task<List<(string Name, int Face, int Colour)>> RunAsync(Action<ServerContext, List<CharacterRecord>>? then = null)
        {
            await using EmbeddedServer server = await EmbeddedServer.StartAsync(Settings(work), default, new EmbeddedServerOptions { ConfigureLogging = false });
            using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "facekeeper", Password = "secret" });
            await client.JoinAsync("facekeeper");
            lock (server.Context.World.Sync)
            {
                List<CharacterRecord> bots = server.Population!.Bots.Select(bot => server.Context.Accounts.FindCharacter(bot.Name)!).ToList();
                Assert.Equal(24, bots.Count);
                CharacterRecord player = server.Context.Accounts.FindCharacter("facekeeper")!;
                Assert.Equal((0, 0), (player.BotLook, player.HairColor));
                Assert.All(bots, bot => Assert.Equal(BotNames.IsWoman(bot.Name), CharacterSex.IsFemale(bot)));
                Assert.InRange(bots.Count(CharacterSex.IsFemale), 6, 18);
                var looks = bots.Append(player).Select(bot => (bot.Name, bot.Face, bot.HairColor)).ToList();
                then?.Invoke(server.Context, bots);
                server.Context.Accounts.Save();
                return looks;
            }
        }
        var born = await RunAsync((_, bots) =>
        {
            foreach (CharacterRecord bot in bots) (bot.BotLook, bot.HairColor, bot.Face) = (0, 0, 3101001 + (bot.Role == 3001002 ? 1 : 0));
        });
        Assert.True(born.Select(bot => bot.Colour).Distinct().Count() >= 3);
        var changed = await RunAsync();
        Assert.True(changed.Select(bot => bot.Face).Distinct().Count() >= 5, "faces after the change: " + string.Join(", ", changed));
        Assert.Equal(born[^1], changed[^1]);
        Assert.Equal(changed, await RunAsync());
    }
}
