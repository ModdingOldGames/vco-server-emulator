using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The account's shared storage (server feature): one box every character of an account opens at a banker, beside each
/// character's own warehouse; it takes what the warehouse takes, in many more slots and without a load limit.
/// </summary>
[Collection("server")]
public sealed class SharedStorageTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Mineral = "IDName00004591";
    private readonly ServerFixture _fixture;

    public SharedStorageTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    private async Task<GameClient> JoinAsync(string account, string character)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        // the account's second character is made beside the first (JoinAsync only creates one on an empty account)
        await client.ConnectAsync();
        CharacterListMessage list = await client.LoginAsync();
        int slot = Enumerable.Range(0, list.Slots.Count).FirstOrDefault(i => list.Slots[i]?.Name == character, -1);
        if (slot < 0)
        {
            await client.RequestCreateInfoAsync();
            list = await client.CreateCharacterAsync(new CharacterCreation { Name = character });
            slot = Enumerable.Range(0, list.Slots.Count).First(i => list.Slots[i]?.Name == character);
        }
        await client.EnterWorldAsync(slot);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(character) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string character)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(character, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(string character, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Find(character)!);
    }

    [ClientInstallFact]
    public async Task Two_characters_of_one_account_share_the_box_at_the_banker_and_keep_their_own_warehouses()
    {
        const string account = "itshared";
        int box = _fixture.Server!.Context.Data.Npcs.Values.First(n => n.Name == "Bank Clerk").Id;
        using (GameClient first = await JoinAsync(account, "Itshareda"))
        {
            // the banker offers it
            NpcDialogueMessage? menu = null;
            first.DialogueOpened += m => menu = m;
            OnServer("Itshareda", s => { s.Talk(_fixture.Server.Context.Data.Npcs[box]); return 0; });
            Assert.True(await first.PumpUntilAsync(() => menu != null, Wait), "no banker dialogue");
            Assert.Contains(menu!.Entries, e => e.Number == (int)DialogueAction.SharedStorage);

            // store 5 ore from the bag in the shared box
            int slot = OnServer("Itshareda", s =>
            {
                s.Items[15] = new ItemStack { Name = Mineral, Amount = 5 };
                s.ChooseOption(box, DialogueAction.SharedStorage);
                s.OnWarehouseSelect(ViewId.BagItems, 0, 15);
                return 15;
            });
            Assert.True(await first.PumpUntilAsync(() => first.World.View(ViewId.Warehouse)?.Capacity >= 120, Wait), "shared box not open with its slots");
            OnServer("Itshareda", s =>
            {
                Assert.False(s.Items.ContainsKey(slot), "the ore left the bag");
                Assert.Contains(s.SharedStorage.Values, i => i.Name == Mineral && i.Amount == 5);
                Assert.DoesNotContain(s.Character.Warehouse.Values, i => i.Name == Mineral);
                // the own warehouse is a different box
                s.ChooseOption(box, DialogueAction.Warehouse);
                return 0;
            });
            Assert.True(await first.PumpUntilAsync(() => first.World.View(ViewId.Warehouse) is { } v && v.Capacity < 200, Wait), "own warehouse not reopened");
        }

        using GameClient second = await JoinAsync(account, "Itsharedb");
        OnServer("Itsharedb", s => { s.ChooseOption(box, DialogueAction.SharedStorage); return 0; });
        Assert.True(await second.PumpUntilAsync(() => second.World.View(ViewId.Warehouse)?.Items.Values.Any(i => Equals(i.GetValueOrDefault("Name"), Mineral)) == true, Wait),
            "the second character does not see the first one's ore");
        OnServer("Itsharedb", s =>
        {
            int stored = s.SharedStorage.First(p => p.Value.Name == Mineral).Key;
            s.WarehouseTake(stored, 5);
            Assert.Contains(s.Bags[ViewId.BagArticle].Values, i => i.Name == Mineral && i.Amount >= 5);
            Assert.DoesNotContain(s.Items.Values, i => i.Name == Mineral);
            Assert.DoesNotContain(s.SharedStorage.Values, i => i.Name == Mineral);
            return 0;
        });
    }
}
