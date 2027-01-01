using System.Reflection;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>What a brand-new captain was told wrongly in Codex's round 8 (2026-12-31): "done" before the last piece, a link that was missing,
/// a profession without its name, and a potion shop that opened on empty vessels.</summary>
[Collection("server")]
public sealed class CaptainStartTests(ServerFixture fixture)
{
    private const string Pincers = "IDName00004658";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private readonly List<string> _heard = [];

    private ServerContext Context => fixture.Server!.Context;

    private async Task<(GameClient Client, ClientSession Session)> JoinAsync(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        client.SystemMessageReceived += message => { lock (_heard) _heard.Add(message.Text); };
        await client.JoinAsync(name);
        ClientSession? s = null;
        Assert.True(await client.PumpUntilAsync(() => { lock (Context.World.Sync) return (s = Context.World.Sessions.LastOrDefault(o => o.Name == name && o.InWorld)) != null; }, Wait), "not in the world");
        return (client, s!);
    }

    private int Heard(string words) { lock (_heard) return _heard.Count(line => line.Contains(words, StringComparison.Ordinal)); }

    private string All() { lock (_heard) return string.Join(" | ", _heard); }

    private MonsterDefinition Creature(string name) => Context.Data.Monsters.Values.Where(m => m.Name == name).OrderBy(m => m.Id).First();

    [Client070InstallFact]
    public async Task A_hunt_that_wants_articles_too_is_done_with_the_last_of_them()
    {
        (GameClient client, ClientSession s) = await JoinAsync("Itseafood");
        using GameClient _ = client;
        const string done = "Delicious Seafood: done.";
        lock (Context.World.Sync)
        {
            s.Character.Quests.Add(new QuestProgress { Id = 742, Terms = QuestProgress.CurrentTerms });
            s.OnMonsterKilled(Creature("Turtle").Id);
        }
        Assert.True(await client.PumpUntilAsync(() => Heard("Delicious Seafood: still missing: 5 Crab Pincers.") == 1, Wait), All());
        Assert.Equal(0, Heard(done));
        lock (Context.World.Sync) s.DropLoot(Creature("Crab"), [(Pincers, 4)]);
        Assert.True(await client.PumpUntilAsync(() => Heard("You receive 4 [") == 1, Wait), All());
        Assert.Equal(0, Heard(done));
        lock (Context.World.Sync) s.DropLoot(Creature("Crab"), [(Pincers, 2)]);
        Assert.True(await client.PumpUntilAsync(() => Heard(done) == 1, Wait), All());
        lock (Context.World.Sync) s.DropLoot(Creature("Crab"), [(Pincers, 1)]);
        Assert.True(await client.PumpUntilAsync(() => Heard("You receive 1 [") == 1, Wait), All());
        Assert.Equal(1, Heard(done));
    }

    [Client070InstallFact]
    public async Task A_sure_trophy_is_not_called_missing()
    {
        (GameClient client, ClientSession s) = await JoinAsync("Ittrophy");
        using GameClient _ = client;
        lock (Context.World.Sync)
        {
            s.Character.Quests.Add(new QuestProgress { Id = 60701, Terms = QuestProgress.CurrentTerms });
            s.OnMonsterKilled(Creature("Anubis").Id);
        }
        Assert.True(await client.PumpUntilAsync(() => Heard("Anubis: done.") == 1, Wait), All());
        Assert.Equal(0, Heard("still missing"));
    }

    /// <summary>The log's link of an article leads to the creatures that carry it, and the article is not listed a second time.</summary>
    [Client070InstallFact]
    public async Task The_log_links_the_articles_of_a_hunt_to_their_creatures()
    {
        (GameClient client, ClientSession s) = await JoinAsync("Itpincers");
        using GameClient _ = client;
        lock (Context.World.Sync)
        {
            QuestDefinition quest = QuestBook.For(Context.Settings).Find(742)!;
            var row = new QuestProgress { Id = 742, Terms = QuestProgress.CurrentTerms };
            s.Character.Quests.Add(row);
            object sent = typeof(ClientSession).GetMethod("JournalTask", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(s, [quest, row])!;
            JsonElement task = JsonSerializer.SerializeToElement(sent);
            JsonElement[] hunts = task.GetProperty("Hunts").EnumerateArray().ToArray();
            Assert.Equal(["Turtle", "Crab Pincers"], hunts.Select(h => h.GetProperty("Name").GetString()));
            Assert.Equal("0/5  Crab Pincers", hunts[1].GetProperty("Line").GetString());
            Assert.Empty(task.GetProperty("Articles").EnumerateArray());
            var crabs = Context.Data.Monsters.Values.Where(m => m.Name.Contains("Crab", StringComparison.Ordinal)).Select(m => (m.Scene, m.X, m.Z)).ToHashSet();
            JsonElement[] spots = hunts[1].GetProperty("Spots").EnumerateArray().ToArray();
            Assert.NotEmpty(spots);
            Assert.All(spots, p => Assert.Contains((p.GetProperty("Scene").GetInt32(), p.GetProperty("X").GetSingle(), p.GetProperty("Z").GetSingle()), crabs));
            Assert.Contains(spots, p => p.GetProperty("Scene").GetInt32() / 1000 == 1024); // Athens, as the giver says
        }
    }

    [Client070InstallFact]
    public async Task Choosing_a_profession_names_it_and_its_route()
    {
        (GameClient client, ClientSession s) = await JoinAsync("Itprofession");
        using GameClient _ = client;
        lock (Context.World.Sync)
            foreach ((int route, string profession, string way) in new[] { (1, "Royal Military Officer", "Regius Army"), (2, "Imperial Guardian", "Cross Army"),
                (3, "Caribbean Pirate", "Sea Rover"), (4, "Treasure Hunter", "Hunter"), (5, "Armed Businessman", "Weapon Dealer") })
            {
                s.Character.WorkRoute = 0;
                Assert.StartsWith($"You chose {profession} and follow the {way} route. ", s.SelectWork(route));
            }
    }

    /// <summary>"Buy potions" sends the shelf of the potions first, which is the one the client opens on.</summary>
    [Client070InstallFact]
    public async Task Buy_potions_opens_on_the_potions()
    {
        (GameClient client, ClientSession s) = await JoinAsync("Itpotions");
        using GameClient _ = client;
        var atlas = OpenVCO.Bots.Knowledge.WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"), "generated");
        List<NpcDefinition> sellers = Context.Data.Npcs.Values.Where(n => n.Shop != null && n.Options.Any(o => o.Action == DialogueAction.Trade && o.Text == "Buy potions")).ToList();
        Assert.True(sellers.Count >= 40, $"{sellers.Count} potion sellers");
        lock (Context.World.Sync)
            foreach (NpcDefinition npc in sellers)
            {
                s.OpenShop(npc.Shop!, ClientSession.PromisedShelf(npc));
                var shop = (System.Collections.IDictionary)typeof(ClientSession).GetField("_shop", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(s)!;
                int first = shop.Keys.Cast<int>().First();
                Assert.True(first == ViewId.ShopItem && npc.Shop![first].Any(atlas.Restores), $"{npc.Id} {npc.Name} in {npc.Scene} opens on shelf {first}");
            }
        NpcDefinition tailor = Context.Data.Npcs.Values.First(n => n.Options.Any(o => o.Text == "Buy clothes"));
        Assert.Equal(0, ClientSession.PromisedShelf(tailor));
    }
}
