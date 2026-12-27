using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Clothes and arms owned before the crafting prices keep their full shop price, once (OwnedFullPrice).</summary>
[Collection("server")]
public sealed class OwnedFullPriceTests(ServerFixture fixture, Xunit.Abstractions.ITestOutputHelper output)
{
    private const string TycoonDress = "IDName00000709", Cloth = "IDName00003835";

    private static bool Bot(string account) => account.StartsWith("ovbot", StringComparison.Ordinal);

    /// <summary>A store that can break off while it saves or backs up.</summary>
    private sealed class Store(string json) : IAccountBackend
    {
        public string Json = json;
        public bool SaveFails, BackupFails;
        public Dictionary<string, AccountRecord> Load() => JsonSerializer.Deserialize<Dictionary<string, AccountRecord>>(Json, EmulatorSettings.Json)!;
        public void Save(Dictionary<string, AccountRecord> accounts) { if (SaveFails) throw new IOException("power cut"); Json = JsonSerializer.Serialize(accounts, EmulatorSettings.Json); }
        public void Backup(string tag) { if (BackupFails) throw new IOException("disk full"); }
    }

    /// <summary>The store as a server from before wrote it: without the fields the change brought.</summary>
    private static string Old(Dictionary<string, AccountRecord> accounts)
    {
        JsonNode root = JsonNode.Parse(JsonSerializer.Serialize(accounts, EmulatorSettings.Json))!;
        Strip(root);
        return root.ToJsonString();

        static void Strip(JsonNode? node)
        {
            if (node is JsonObject fields)
            {
                fields.Remove("FullPrice");
                fields.Remove("FullPriceVersion");
                foreach (var field in fields) Strip(field.Value);
            }
            else if (node is JsonArray list) foreach (JsonNode? entry in list) Strip(entry);
        }
    }

    private static ItemStack Dress() => new() { Name = TycoonDress };

    /// <summary>Puts a dress into every place of a record that can hold an article, also places added later.</summary>
    internal static void Fill(object record, int pets = 1, string article = TycoonDress)
    {
        foreach (PropertyInfo property in record.GetType().GetProperties().Where(p => p is { CanWrite: true, CanRead: true }))
        {
            Type type = property.PropertyType;
            if (type == typeof(ItemStack)) property.SetValue(record, Whistle());
            else if (type == typeof(List<ItemStack>)) property.SetValue(record, new List<ItemStack> { Whistle() });
            else if (type == typeof(Dictionary<int, ItemStack>)) property.SetValue(record, new Dictionary<int, ItemStack> { [1] = Whistle() });
            else if (type == typeof(Dictionary<int, Dictionary<int, ItemStack>>))
                property.SetValue(record, new[] { ViewId.Equipped, ViewId.BagEquip, ViewId.BagArticle, ViewId.ShipEquip, ViewId.ShipArticle, ViewId.Cargo }.ToDictionary(v => v, _ => new Dictionary<int, ItemStack> { [1] = Whistle() }));
            else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) && type.GetGenericArguments()[0] is { IsClass: true } entry
                && entry != typeof(string) && entry.Namespace == typeof(CharacterRecord).Namespace)
            {
                object one = Activator.CreateInstance(entry)!;
                Fill(one, pets, article);
                var list = (IList)Activator.CreateInstance(type)!;
                list.Add(one);
                property.SetValue(record, list);
            }
            else if (type == typeof(PetRecord) && pets > 0)
            {
                var pet = new PetRecord();
                Fill(pet, 0, article);
                property.SetValue(record, pet);
            }
        }

        ItemStack Whistle()
        {
            var stack = new ItemStack { Name = article };
            if (pets > 0) { stack.Pet = new PetRecord(); Fill(stack.Pet, 0, article); }
            return stack;
        }
    }

    private static List<bool> Marks(string json)
    {
        var found = new List<bool>();
        Walk(JsonNode.Parse(json));
        return found;

        void Walk(JsonNode? node)
        {
            if (node is JsonObject fields)
            {
                if (fields["Name"] is JsonValue name && name.TryGetValue(out string? text) && text == TycoonDress && fields["FullPrice"] is { } mark) found.Add(mark.GetValue<bool>());
                foreach (var field in fields) Walk(field.Value);
            }
            else if (node is JsonArray list) foreach (JsonNode? entry in list) Walk(entry);
        }
    }

    [Client070InstallFact]
    public void Every_place_a_character_keeps_things_is_marked()
    {
        var account = new AccountRecord();
        Fill(account);
        Assert.Single(account.Characters);
        var store = new Store(Old(new() { ["anna"] = account }));
        int places = JsonNode.Parse(store.Json)!.ToJsonString().Split(TycoonDress).Length - 1;
        Assert.True(places > 40, $"only {places} places filled");

        new AccountRepository(store).MarkOwnedFullPrice(Bot);
        List<bool> marks = Marks(store.Json);
        output.WriteLine($"{marks.Count} places");
        Assert.Equal(places, marks.Count);
        Assert.DoesNotContain(false, marks);
    }

    [Client070InstallFact]
    public void It_happens_once_and_not_for_bots_new_characters_or_other_goods()
    {
        CharacterRecord With(string name) => new() { Name = name, Items = new() { [1] = new() { Name = Cloth, Amount = 5 } }, Bags = new() { [ViewId.BagEquip] = new() { [1] = Dress() } } };
        var store = new Store(Old(new()
        {
            ["anna"] = new() { Characters = [With("Anna")], SharedStorage = new() { [1] = Dress() } },
            ["ovbotpop01"] = new() { Characters = [With("Marco")], SharedStorage = new() { [1] = Dress() } },
        }));

        // a start that breaks off: nothing on the disk but the old store, and the next one does it
        string before = store.Json;
        store.BackupFails = true;
        var broken = new AccountRepository(store);
        broken.MarkOwnedFullPrice(Bot);
        Assert.False(broken.FindCharacter("Anna")!.Bags![ViewId.BagEquip][1].FullPrice);
        (store.BackupFails, store.SaveFails) = (false, true);
        new AccountRepository(store).MarkOwnedFullPrice(Bot);
        Assert.Equal(before, store.Json);
        store.SaveFails = false;

        var accounts = new AccountRepository(store);
        accounts.MarkOwnedFullPrice(Bot);
        CharacterRecord anna = accounts.FindCharacter("Anna")!, marco = accounts.FindCharacter("Marco")!;
        Assert.True(anna.Bags![ViewId.BagEquip][1].FullPrice);
        Assert.True(accounts.SharedStorage("anna")[1].FullPrice);
        Assert.False(anna.Items![1].FullPrice);
        Assert.False(marco.Bags![ViewId.BagEquip][1].FullPrice);
        Assert.False(accounts.SharedStorage("ovbotpop01")[1].FullPrice);

        // later: Anna makes a dress, a second character of hers and a new player each have a home-made one
        anna.Bags[ViewId.BagEquip][2] = Dress();
        accounts.SharedStorage("anna")[2] = Dress();
        accounts.Characters("anna").Add(With("Berta"));
        accounts.Characters("carl").Add(With("Carl"));
        accounts.Save();
        for (int start = 0; start < 3; start++)
        {
            accounts = new AccountRepository(store);
            accounts.MarkOwnedFullPrice(Bot);
            accounts.Save();
        }
        Assert.Equal([true, false], accounts.FindCharacter("Anna")!.Bags![ViewId.BagEquip].OrderBy(p => p.Key).Select(p => p.Value.FullPrice));
        Assert.Equal([true, false], accounts.SharedStorage("anna").OrderBy(p => p.Key).Select(p => p.Value.FullPrice));
        foreach (string name in new[] { "Marco", "Berta", "Carl" }) Assert.False(accounts.FindCharacter(name)!.Bags![ViewId.BagEquip][1].FullPrice, name);
    }

    [Client070InstallFact]
    public void Auction_lots_are_marked_once_and_a_lot_keeps_the_mark_of_its_piece()
    {
        var old = JsonSerializer.Deserialize<Systems070Store>($$"""{"Lots":[{"Seller":"Anna","Item":"{{TycoonDress}}","Amount":1},{"Seller":"Marco","Item":"{{TycoonDress}}","Amount":1},{"Seller":"Anna","Item":"{{Cloth}}","Amount":9}]}""", EmulatorSettings.Json)!;
        Assert.True(OwnedFullPrice.Apply(old, seller => seller == "Marco"));
        Assert.Equal([true, false, false], old.Lots.Select(lot => lot.Copy(1).FullPrice));

        old.Lots.Add(new AuctionLot { Seller = "Anna", Item = TycoonDress, Amount = 1 });
        var again = JsonSerializer.Deserialize<Systems070Store>(JsonSerializer.Serialize(old, EmulatorSettings.Json), EmulatorSettings.Json)!;
        Assert.False(OwnedFullPrice.Apply(again, _ => false));
        Assert.Equal([true, false, false, false], again.Lots.Select(lot => lot.Copy(1).FullPrice));
        Assert.False(OwnedFullPrice.Apply(new Systems070Store(), _ => false));

        var context = fixture.Server!.Context;
        lock (context.World.Sync)
        {
            var house = Systems070Directory.Of(context);
            foreach (bool full in new[] { true, false })
            {
                var piece = Dress();
                piece.FullPrice = full;
                AuctionLot lot = house.List("Nobody", TycoonDress, 0, 1, 1000, copy: piece);
                Assert.Equal(full, lot.Copy(1).FullPrice);
                house.Remove(lot);
            }
        }
    }

    /// <summary>A copy of the owner's rc12 save (VCO_RC_SAVES) under a real server, started twice.</summary>
    [RcSavesFact]
    public async Task A_real_rc12_save_is_marked_by_the_first_start_only()
    {
        string work = TestFolders.New("rcprice");
        Directory.CreateDirectory(work);
        string path = Path.Combine(work, "accounts.json");
        File.Copy(Path.Combine(Environment.GetEnvironmentVariable("VCO_RC_SAVES")!, "accounts-rc12.json"), path);
        string? player = null;
        int owned = 0;
        // the bots' records are full of gear: read as players', every piece is marked
        Dictionary<string, AccountRecord> asPlayers = new JsonAccountBackend(path).Load();
        output.WriteLine($"{OwnedFullPrice.Apply(asPlayers, _ => false)} pieces of {asPlayers.Values.Sum(a => a.Characters.Count)} characters, all read as players");
        Assert.All(asPlayers.Values.SelectMany(a => a.Characters).SelectMany(c => c.Items!.Values.Concat(c.Bags!.Values.SelectMany(b => b.Values)).Concat(c.Warehouse.Values)),
            i => Assert.Equal(ClientSession.Unstackable(i.Name), i.FullPrice));
        for (int start = 1; start <= 2; start++)
        {
            EmulatorSettings settings = EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"));
            settings.ClientPath = TestEnvironment.ClientPath!;
            (settings.BindAddress, settings.PublicAddress, settings.ListPort, settings.GamePort) = ("127.0.0.1", "127.0.0.1", 0, 0);
            (settings.Bots.Enabled, settings.Population.Enabled) = (false, false);
            settings.AccountsFile = path;
            settings.GuildsFile = Path.Combine(work, "guilds.json");
            settings.LegacyCharactersFile = Path.Combine(work, "none.json");
            settings.Logging.File = Path.Combine(work, "emulator.log");
            await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings);
            AccountRepository accounts = server.Context.Accounts;
            Dictionary<string, AccountRecord> saved = new JsonAccountBackend(path).Load();
            foreach ((string key, AccountRecord account) in saved)
                foreach (CharacterRecord character in account.Characters)
                {
                    List<ItemStack> gear = (character.Items?.Values ?? Enumerable.Empty<ItemStack>()).Concat((character.Bags ?? []).Values.SelectMany(b => b.Values)).Concat(character.Warehouse.Values)
                        .Where(i => ClientSession.Unstackable(i.Name)).ToList();
                    Assert.Equal(OwnedFullPrice.Current, character.FullPriceVersion);
                    if (settings.IsBotAccount(key)) { Assert.DoesNotContain(gear, i => i.FullPrice); continue; }
                    output.WriteLine($"start {start}: {key}/{character.Name}, {gear.Count} clothes and arms, {gear.Count(i => i.FullPrice)} marked");
                    if (start == 1) { player = character.Name; owned = gear.Count; Assert.All(gear, i => Assert.True(i.FullPrice)); }
                    else Assert.Equal(owned, gear.Count(i => i.FullPrice));
                }
            Assert.True(owned > 0);
            if (start != 1) continue;
            accounts.FindCharacter(player!)!.Warehouse[900] = Dress(); // made after the update
            accounts.Flush();
        }
        Assert.False(new AccountRepository(new JsonAccountBackend(path)).FindCharacter(player!)!.Warehouse[900].FullPrice);
        Assert.Single(Directory.GetFiles(work, "accounts.json.pre-fullprice-*"));
    }
}
