using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The dress in the bag of a new character is cut for its sex (Data.StarterKit), for players and bots, and a woman from
/// before 0.4.1 gets her cut once. Owner, 2027-01-01: "female characters still start with male clothes in inventory".
/// </summary>
[Collection("server")]
public sealed class StarterKitTests(ServerFixture fixture)
{
    private const string Cutlass = "IDName00000342", MensDress = "IDName00000643", WomansDress = "IDName00000644";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private ServerContext Context => fixture.Server!.Context;

    private async Task<GameClient> JoinAsync(string account, int role = 0)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", DrawsItemModels = true });
        await client.ConnectAsync();
        CharacterListMessage list = await client.LoginAsync();
        if (list.Count == 0)
        {
            await client.RequestCreateInfoAsync();
            await client.CreateCharacterAsync(new CharacterCreation { Name = account, RoleIndex = role });
        }
        await client.EnterWorldAsync(0);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagEquip) != null, Wait), "not in the world");
        return client;
    }

    /// <summary>Leaves, changes the saved record and comes back.</summary>
    private async Task<GameClient> BackAsync(GameClient client, string account, Action<CharacterRecord> change)
    {
        client.Dispose();
        DateTime end = DateTime.UtcNow + Wait;
        bool Online() { lock (Context.World.Sync) return Context.World.Sessions.Any(s => s.Name == account); }
        while (Online() && DateTime.UtcNow < end) await Task.Delay(50);
        Assert.False(Online(), "still online");
        lock (Context.World.Sync) { change(Context.Accounts.FindCharacter(account)!); Context.Accounts.Save(); }
        return await JoinAsync(account);
    }

    private T On<T>(string name, Func<ClientSession, T> read) { lock (Context.World.Sync) return read(Context.World.Sessions.First(s => s.Name == name)); }

    private static List<string> Dresses(CharacterRecord record)
        => record.Bags!.Values.SelectMany(bag => bag.Values).Select(item => item.Name).Where(name => name is MensDress or WomansDress).ToList();

    [ClientInstallTheory]
    [InlineData(0, MensDress)]
    [InlineData(1, WomansDress)]
    [InlineData(2, MensDress)]
    [InlineData(3, WomansDress)]
    public async Task A_new_character_finds_the_dress_of_its_sex_and_can_wear_it(int role, string dress)
    {
        string account = "kitnew" + role;
        using GameClient client = await JoinAsync(account, role);
        On(account, s =>
        {
            Assert.Equal([dress], Dresses(s.Character));
            Assert.Contains(s.Bags[ViewId.BagEquip].Values, item => item.Name == Cutlass);
            (int slot, ItemStack item) = s.Bags[ViewId.BagEquip].First(p => p.Value.Name == dress);
            Assert.Equal(Context.Data.PhotoOf(dress), item.Photo);
            Assert.True(s.MoveGear(ViewId.BagEquip, slot));
            Assert.Equal(dress, s.Bags[ViewId.Equipped][2].Name);
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task A_woman_of_an_older_save_gets_her_cut_once_and_keeps_its_wear_and_improvement()
    {
        const string account = "kitoldwoman";
        static ItemStack Mens() => new() { Name = MensDress, Photo = 191065, Amount = 1, Wear = 300, MaxLoss = 20, Bonus = new() { ["AddDF"] = 2 } };
        GameClient client = await JoinAsync(account, 1);
        // in the bag: the same cell, and a second one (bought or found) stays what it is
        client = await BackAsync(client, account, record =>
        {
            Dictionary<int, ItemStack> bag = record.Bags![ViewId.BagEquip];
            foreach (int slot in bag.Where(p => p.Value.Name == WomansDress).Select(p => p.Key).ToList()) bag.Remove(slot);
            (bag[7], bag[9], record.StarterCutSettled) = (Mens(), Mens(), false);
        });
        Assert.Equal(WomansDress, client.World.View(ViewId.BagEquip)!.Items[7]["Name"] as string);
        Assert.Equal((WomansDress, 191066, 300, 20, 2, MensDress), On(account, s => s.Bags[ViewId.BagEquip] is var bag
            ? (bag[7].Name, bag[7].Photo, bag[7].Wear, bag[7].MaxLoss, bag[7].Bonus!["AddDF"], bag[9].Name) : default));
        // once only: the next login leaves the other alone
        client = await BackAsync(client, account, _ => { });
        Assert.Equal(MensDress, On(account, s => s.Bags[ViewId.BagEquip][9].Name));
        // worn: the worn one goes first
        client = await BackAsync(client, account, record => (record.Bags![ViewId.Equipped][2], record.StarterCutSettled) = (Mens(), false));
        Assert.Equal((WomansDress, 300, MensDress), On(account, s => (s.Bags[ViewId.Equipped][2].Name, s.Bags[ViewId.Equipped][2].Wear, s.Bags[ViewId.BagEquip][9].Name)));
        // she has none: nothing is given
        client = await BackAsync(client, account, record =>
        {
            record.Bags![ViewId.Equipped].Remove(2);
            record.Bags[ViewId.BagEquip].Remove(7);
            record.Bags[ViewId.BagEquip].Remove(9);
            record.StarterCutSettled = false;
        });
        Assert.Empty(On(account, s => Dresses(s.Character)));
        client.Dispose();
    }

    [ClientInstallFact]
    public async Task A_man_of_an_older_save_keeps_his()
    {
        const string account = "kitoldman";
        GameClient client = await JoinAsync(account);
        using GameClient again = await BackAsync(client, account, _ => { });
        Assert.Equal([MensDress], On(account, s => Dresses(s.Character)));
    }

    [ClientInstallFact]
    public async Task New_bots_get_the_dress_of_their_sex()
    {
        string work = TestFolders.New("kitbots"), root = TestEnvironment.RepositoryRoot;
        Directory.CreateDirectory(work);
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        (settings.ListPort, settings.GamePort, settings.Bots.Enabled, settings.PlayerBots.Count) = (0, 0, false, 0);
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        (settings.Population.Enabled, settings.Population.Size, settings.Population.Seed, settings.Population.Guilds) = (true, 30, 4242, false);
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        lock (server.Context.World.Sync)
        {
            List<CharacterRecord> bots = server.Population!.Bots.Select(bot => server.Context.Accounts.FindCharacter(bot.Name)!).ToList();
            Assert.Contains(bots, bot => !CharacterSex.IsFemale(bot) && Dresses(bot).Contains(MensDress));
            Assert.Contains(bots, bot => CharacterSex.IsFemale(bot) && Dresses(bot).Contains(WomansDress));
            Assert.All(bots, bot => Assert.DoesNotContain(CharacterSex.IsFemale(bot) ? MensDress : WomansDress, Dresses(bot)));
        }
    }
}
