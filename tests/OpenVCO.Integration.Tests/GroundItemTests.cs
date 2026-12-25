using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Articles put on the ground (docs/ground-items.md): who sees them, who may take them, and that none is ever lost or
/// doubled.</summary>
[Collection("server")]
public sealed class GroundItemTests(ServerFixture fixture)
{
    private const string Plain = "OVR301", Sword = "IDName00000342";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);

    private ServerContext Context => fixture.Server!.Context;
    private GroundDirectory Ground => GroundDirectory.Of(Context);

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Context.World.Sessions.First(s => s.Name == name));
    }

    private void Later(int seconds)
    {
        lock (Context.World.Sync) Ground.Advance(seconds);
    }

    private async Task<(GameClient Client, List<string> Notices)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", DrawsItemModels = true });
        var notices = new List<string>();
        client.SystemMessageReceived += m => { lock (notices) notices.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, Wait), "not in the world");
        return (client, notices);
    }

    private static bool Said(List<string> notices, string part)
    {
        lock (notices) return notices.Any(n => n.Contains(part, StringComparison.OrdinalIgnoreCase));
    }

    private static Entity? Lying(GameClient client, string name) => client.World.Entities.Values.FirstOrDefault(e => e.Kind == ObjectKind.Goods && e.Name == name && e.Visible);

    private static int Count(ClientSession s, string name)
        => s.Items.Values.Concat(s.Bags.Where(b => b.Key is ViewId.BagEquip or ViewId.BagArticle).SelectMany(b => b.Value.Values)).Where(i => i.Name == name).Sum(i => i.Amount);

    private static (int View, int Slot) Where(ClientSession s, string name)
    {
        foreach ((int view, Dictionary<int, ItemStack> slots) in s.Bags.Where(b => b.Key is ViewId.BagEquip or ViewId.BagArticle).Select(b => (b.Key, b.Value)).Append((ViewId.BagItems, s.Items)))
            foreach ((int slot, ItemStack item) in slots)
                if (item.Name == name) return (view, slot);
        return default;
    }

    private void ClearGround()
    {
        lock (Context.World.Sync) Ground.Advance(Ground.Rules.LifeSeconds);
    }

    [ClientInstallFact]
    public async Task Everybody_sees_it_first_its_owner_then_anyone_may_take_it()
    {
        ClearGround();
        var (ann, annSays) = await JoinAsync("groundann");
        var (ben, benSays) = await JoinAsync("groundben");
        using (ann)
        using (ben)
        {
            string shown = Context.Data.NameOf(Plain);
            (int view, int slot) = On("groundann", s => { s.Items.Clear(); Assert.True(s.GiveItem(Plain, 5)); return Where(s, Plain); });
            ann.DropItem(view, slot, 3, Plain);
            Assert.True(await ann.PumpUntilAsync(() => Lying(ann, shown) != null, Wait), "the owner sees nothing: " + string.Join(" | ", annSays));
            Assert.True(await ben.PumpUntilAsync(() => Lying(ben, shown) != null, Wait), "the other sees nothing");
            Entity seen = Lying(ben, shown)!;
            Assert.Equal((3, "groundann", 12), (seen.Int("Amount"), seen.Text("StallPlayerName"), seen.Int("SelectState")));
            Assert.Equal(4000222, seen.Model);
            Assert.True(OpenVCO.Bots.Autopilot.FarmBehaviour.PutDownByCaptain(seen), "the autopilot would sweep it up");
            Assert.Equal(2, On("groundann", s => Count(s, Plain)));
            float away = On("groundann", s => { (float x, float z) = s.Mover!.Now(); return MathF.Abs(x - seen.X) + MathF.Abs(z - seen.Z); });
            // not between the feet, where the captain himself would hide it
            Assert.True(away is > 0.5f and < 1.5f, $"{away} m from the feet");

            ben.Interact(seen.Id);
            Assert.True(await ben.PumpUntilAsync(() => Said(benSays, "belongs to groundann"), Wait), string.Join(" | ", benSays));
            Assert.Equal(0, On("groundben", s => Count(s, Plain)));

            Later(Ground.Rules.OwnerSeconds);
            Assert.True(await ben.PumpUntilAsync(() => Lying(ben, shown)?.Text("StallPlayerName") == "", Wait), "still private");
            Assert.True(OpenVCO.Bots.Autopilot.FarmBehaviour.PutDownByCaptain(Lying(ben, shown)!), "the autopilot would sweep it up");
            ben.Interact(seen.Id);
            Assert.True(await ben.PumpUntilAsync(() => On("groundben", s => Count(s, Plain)) == 3 && Lying(ben, shown) == null, Wait), string.Join(" | ", benSays));
            Assert.True(await ann.PumpUntilAsync(() => Lying(ann, shown) == null, Wait), "still drawn for the owner");
            Assert.Equal(2, On("groundann", s => Count(s, Plain)));
        }
    }

    [ClientInstallFact]
    public async Task The_owner_takes_it_back_with_the_pick_up_action_and_it_is_the_same_copy()
    {
        ClearGround();
        var (cat, says) = await JoinAsync("groundcat");
        using (cat)
        {
            (int view, int slot) = On("groundcat", s =>
            {
                Assert.True(s.GiveItem(Sword, 1));
                (int v, int i) = Where(s, Sword);
                ItemStack sword = s.Bags[v][i];
                sword.Wear = 7;
                sword.MaxLoss = 3;
                sword.Bonus = new() { ["AddAT"] = 4 };
                return (v, i);
            });
            int had = On("groundcat", s => Count(s, Sword));
            cat.DropItem(view, slot, 1, Sword);
            Assert.True(await cat.PumpUntilAsync(() => On("groundcat", s => Count(s, Sword)) == had - 1, Wait), string.Join(" | ", says));
            cat.Command("PickUp");
            Assert.True(await cat.PumpUntilAsync(() => On("groundcat", s => Count(s, Sword)) == had, Wait), string.Join(" | ", says));
            Assert.True(On("groundcat", s => s.Bags.Values.SelectMany(b => b.Values).Any(i => i.Name == Sword && i.Wear == 7 && i.MaxLoss == 3 && i.Bonus?["AddAT"] == 4)), "another copy came back");
        }
    }

    /// <summary>A whistle with a pet in it is put down only after a question that names the pet and what can happen; No keeps it, and
    /// so does a Yes that comes when the slot holds something else. An empty whistle is put down like any article.</summary>
    [ClientInstallFact]
    public async Task A_whistle_with_a_pet_asks_before_it_lies_on_the_ground()
    {
        ClearGround();
        var (pia, says) = await JoinAsync("groundpia");
        using (pia)
        {
            var asked = new List<string>();
            pia.ScriptReceived += m => { if (m.Text.StartsWith("Request ", StringComparison.Ordinal)) lock (asked) asked.Add(m.Text); };
            (string id, int slot, string whistle) = On("groundpia", s =>
            {
                PetRecord pet = s.GivePet("IDName_Pet0030", 40)!;
                int at = s.Items.First(p => p.Value.Pet?.Id == pet.Id).Key;
                return (pet.Id, at, s.Items[at].Name);
            });
            pia.DropItem(ViewId.BagItems, slot, 1, whistle);
            Assert.True(await pia.PumpUntilAsync(() => { lock (asked) return asked.Count > 0; }, Wait), "no question: " + string.Join(" | ", says));
            string script = asked[0], question = ScriptText.Untoken(script.Split(' ')[1]);
            Assert.EndsWith(" No", script); // the client's default answer
            Assert.Contains("level 40", question);
            Assert.Contains($"After {Ground.Rules.OwnerSeconds / 60} minutes", question);
            Assert.Contains($"After {Ground.Rules.LifeSeconds / 60} minutes", question);
            Localizer texts = Localizer.For(Context.Settings, Context.Data.Strings);
            foreach (string language in new[] { "de", "tr", "es", "fr", "zh" })
            {
                string? told = LocalizedPackets.TranslateScript(script, texts.Of(language), texts.BotsOf(language));
                Assert.True(told != null && told != script && told.EndsWith(" No", StringComparison.Ordinal), language);
            }

            On("groundpia", s =>
            {
                Assert.Empty(Ground.InScene(s.Scene));
                Assert.True(s.Answer(false), "no question");
                Assert.Equal(id, s.Items[slot].Pet?.Id);

                // the slot changed hands while the question was up
                s.DropItem(ViewId.BagItems, slot, 1, whistle);
                ItemStack mine = s.Items[slot];
                s.Items[slot] = new ItemStack { Name = Plain, Amount = 1 };
                Assert.True(s.Answer(true), "no question");
                Assert.Equal(1, s.Items[slot].Amount);
                s.Items[slot] = mine;
                Assert.Empty(Ground.InScene(s.Scene));

                s.DropItem(ViewId.BagItems, slot, 1, whistle);
                Assert.True(s.Answer(true), "no question");
                Assert.False(s.Items.ContainsKey(slot));
                Assert.Equal(id, Assert.Single(Ground.InScene(s.Scene)).Stack.Pet?.Id);
                return 0;
            });
            pia.Command("PickUp");
            Assert.True(await pia.PumpUntilAsync(() => On("groundpia", s => s.Items.Values.Any(i => i.Pet?.Id == id && i.Pet.Level == 40)), Wait), "the pet did not come back: " + string.Join(" | ", says));

            On("groundpia", s =>
            {
                int empty = Enumerable.Range(1, 18).First(i => !s.Items.ContainsKey(i));
                s.Items[empty] = new ItemStack { Name = whistle, Amount = 1 };
                Assert.True(s.DropItem(ViewId.BagItems, empty, 1, whistle));
                Assert.False(s.Answer(true), "an empty whistle asked");
                return 0;
            });
        }
        ClearGround();
    }

    [ClientInstallFact]
    public async Task What_may_not_be_dropped_stays_in_the_bag_and_says_why()
    {
        ClearGround();
        var (dan, says) = await JoinAsync("grounddan");
        using (dan)
        {
            string quest = ItemCatalog.Names.First(n => ItemCatalog.Text(n, "GoodsType") == "Task" && ItemCatalog.Number(n, "ItemType") == 13);
            string logbook = ItemCatalog.Names.First(n => ItemCatalog.Text(n, "GoodsType") == "Logbook");
            foreach ((string item, string why) in new[] { (quest, "quest article"), (logbook, "discovery logbook") })
            {
                (int view, int slot) = On("grounddan", s => { s.Items.Clear(); s.Items[1] = new ItemStack { Name = item, Amount = 1 }; return (ViewId.BagItems, 1); });
                dan.DropItem(view, slot, 1, item);
                Assert.True(await dan.PumpUntilAsync(() => Said(says, why), Wait), $"{item}: {string.Join(" | ", says)}");
                Assert.Equal(1, On("grounddan", s => Count(s, item)));
            }
            On("grounddan", s =>
            {
                s.Items.Clear();
                s.Items[1] = new ItemStack { Name = Plain, Amount = 5 };
                Assert.False(s.DropItem(ViewId.BagItems, 1, 6, Plain));
                Assert.False(s.DropItem(ViewId.BagItems, 1, 0, Plain));
                Assert.False(s.DropItem(ViewId.BagItems, 1, 1, Sword));
                Assert.False(s.DropItem(ViewId.BagItems, 2, 1, Plain));
                Assert.False(s.DropItem(ViewId.ShipArticle, 1, 1, Plain));
                Assert.False(s.Destroy(ViewId.BagItems, 1, 1, Sword));
                Assert.Equal(5, Count(s, Plain));
                // destroying a part of a stack
                Assert.True(s.Destroy(ViewId.BagItems, 1, 2, Plain));
                Assert.Equal(3, Count(s, Plain));
                Assert.Empty(Ground.InScene(s.Scene));

                // the limit of one captain
                s.Items[1] = new ItemStack { Name = Plain, Amount = 20 };
                for (int i = 0; i < Ground.Rules.PerCaptain; i++) Assert.True(s.DropItem(ViewId.BagItems, 1, 1, Plain), $"article {i}");
                Assert.False(s.DropItem(ViewId.BagItems, 1, 1, Plain));
                Assert.Equal(20 - Ground.Rules.PerCaptain, Count(s, Plain));
                List<GroundItem> lying = Ground.InScene(s.Scene);
                Assert.All(lying, a => Assert.All(lying.Where(b => b != a), b => Assert.True(MathF.Abs(a.X - b.X) + MathF.Abs(a.Z - b.Z) > 0.3f, "one on top of the other")));
                return 0;
            });
            Assert.True(await dan.PumpUntilAsync(() => Said(says, "already have 10 articles"), Wait), string.Join(" | ", says));

            // a minute before the end the captain is told, then all are gone
            Later(Ground.Rules.LifeSeconds - Ground.Rules.WarnSeconds);
            Assert.True(await dan.PumpUntilAsync(() => Said(says, "gone soon"), Wait), string.Join(" | ", says));
            Later(Ground.Rules.WarnSeconds);
            Assert.True(await dan.PumpUntilAsync(() => Lying(dan, Context.Data.NameOf(Plain)) == null, Wait), "still drawn");
            Assert.Equal(0, On("grounddan", s => Ground.InScene(s.Scene).Count));
        }
    }

    [ClientInstallFact]
    public async Task One_article_goes_to_one_captain_and_a_full_bag_leaves_it_there()
    {
        ClearGround();
        var (eve, _) = await JoinAsync("groundeve");
        var (fay, _) = await JoinAsync("groundfay");
        var (gus, gusSays) = await JoinAsync("groundgus");
        using (eve)
        using (fay)
        using (gus)
        {
            lock (Context.World.Sync)
            {
                ClientSession Session(string name) => Context.World.Sessions.First(s => s.Name == name);
                ClientSession e = Session("groundeve"), f = Session("groundfay"), g = Session("groundgus");
                foreach (ClientSession s in new[] { e, f, g }) s.Items.Clear();
                Assert.Equal((e.Scene, e.Scene), (f.Scene, g.Scene));
                e.Items[1] = new ItemStack { Name = Plain, Amount = 4 };
                Assert.True(e.DropItem(ViewId.BagItems, 1, 4, Plain));
                GroundItem item = Ground.InScene(e.Scene).Single();
                Ground.Advance(Ground.Rules.OwnerSeconds);
                (float x, float z) = e.Mover!.Now();
                foreach (ClientSession s in new[] { f, g })
                {
                    float speed = s.Mover!.Speed;
                    s.Mover.Speed = 1e9f;
                    s.Mover.MoveTo(x, z);
                    s.Mover.Speed = speed;
                }

                for (int slot = 1; slot <= g.BagCapacity; slot++) g.Items[slot] = new ItemStack { Name = "OVR302", Amount = 1, Wear = slot };
                Assert.True(g.OnGroundItemClicked(item.Id));
                Assert.Same(item, Ground.Find(item.Id));

                g.Items.Clear();
                Assert.True(f.OnGroundItemClicked(item.Id));
                Assert.True(g.OnGroundItemClicked(item.Id));
                Assert.Equal((0, 4, 0), (Count(e, Plain), Count(f, Plain), Count(g, Plain)));
                Assert.Null(Ground.Find(item.Id));
            }
            Assert.True(await gus.PumpUntilAsync(() => Said(gusSays, "enough space"), Wait), string.Join(" | ", gusSays));
        }
    }

    /// <summary>Every place a crash can fall between the two files.</summary>
    [Fact]
    public void After_a_crash_the_article_is_on_exactly_one_side()
    {
        var ann = new CharacterRecord { Name = "Ann" };
        var ben = new CharacterRecord { Name = "Ben" };
        CharacterRecord? Find(string name) => name == "Ann" ? ann : name == "Ben" ? ben : null;
        List<GroundItem> Settled(string takenBy = "") => GroundDirectory.Settle([new GroundItem { Number = 5, Dropper = "Ann", TakenBy = takenBy }], Find);

        // on the ground, but Ann's bag was saved with the article in it
        Assert.Empty(Settled());
        // saved on both sides: it lies there
        ann.GroundDropped.Add(5);
        Assert.Single(Settled());
        // Ben took it, his bag was not saved: it lies there again, taken by nobody
        Assert.Equal("", Assert.Single(Settled("Ben")).TakenBy);
        // his bag was saved: it is his
        ben.GroundTaken.Add(5);
        Assert.Empty(Settled("Ben"));
        // put down and taken before either bag was saved: Ann still has it
        ann.GroundDropped.Clear();
        ben.GroundTaken.Clear();
        Assert.Empty(Settled("Ben"));
    }

    [ClientInstallFact]
    public async Task It_still_lies_there_after_a_restart()
    {
        string work = TestFolders.New("ground");
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings Settings()
        {
            EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
            settings.ClientPath = TestEnvironment.ClientPath!;
            settings.BindAddress = settings.PublicAddress = "127.0.0.1";
            settings.ListPort = settings.GamePort = 0;
            settings.Bots.Enabled = false;
            settings.Bots.AutoProvision = true;
            settings.AccountsFile = Path.Combine(work, "accounts.json");
            settings.GuildsFile = Path.Combine(work, "guilds.json");
            settings.LegacyCharactersFile = Path.Combine(work, "none.json");
            settings.Logging.File = Path.Combine(work, "emulator.log");
            return settings;
        }
        int scene, left;
        var quiet = new EmbeddedServerOptions { ConfigureLogging = false };
        await using (EmbeddedServer server = await EmbeddedServer.StartAsync(Settings(), default, quiet))
        {
            using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "groundhal", Password = "secret", DrawsItemModels = true });
            await client.JoinAsync("groundhal");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait));
            lock (server.Context.World.Sync)
            {
                ClientSession s = server.Context.World.Sessions.Single(x => x.Name == "groundhal");
                s.Items.Clear();
                s.Items[1] = new ItemStack { Name = Plain, Amount = 9 };
                Assert.True(s.DropItem(ViewId.BagItems, 1, 7, Plain));
                scene = s.Scene;
                left = Count(s, Plain);
            }
        }
        await using (EmbeddedServer server = await EmbeddedServer.StartAsync(Settings(), default, quiet))
            lock (server.Context.World.Sync)
            {
                GroundItem item = Assert.Single(GroundDirectory.Of(server.Context).InScene(scene));
                Assert.Equal((Plain, 7, "groundhal", 2), (item.Stack.Name, item.Stack.Amount, item.Dropper, left));
                Assert.Equal(2, server.Context.Accounts.FindCharacter("groundhal")!.Items.Values.Where(i => i.Name == Plain).Sum(i => i.Amount));
            }
    }

    /// <summary>Every article a captain can carry has a model on the ground that the player's own files hold (or one of ours).</summary>
    [ClientInstallFact]
    public void Every_article_has_a_model_the_install_knows()
    {
        GroundItemRules rules = Ground.Rules;
        string objects = Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "objects");
        var missing = new List<string>();
        var folded = new HashSet<int>();
        foreach (string key in ItemCatalog.Names)
            foreach (bool man in new[] { true, false })
            {
                int model = rules.ModelOf(key, Context.Data.NameOf(key), man);
                if (ItemCatalog.Text(key, "GoodsType") == "Clothes") folded.Add(model);
                int plain = Context.ItemModels.For(model);
                // some helmets have a model and no recipe of their own: the client draws those from the model (ActorResolver)
                if (!File.Exists(Path.Combine(objects, plain + ".ini")) && !File.Exists(Path.Combine(TestEnvironment.ClientPath!, "resource", "MODELS", "object", plain + ".gm"))) missing.Add($"{key} {Context.Data.NameOf(key)}: {model}");
            }
        Assert.True(missing.Count == 0, string.Join("\n", missing.Distinct().Take(40)));
        // 0.70's own number of a woman's helmet has eight digits (MODELS/object/40023861.gm)
        Assert.Contains(ItemCatalog.Names, n => rules.ModelOf(n, Context.Data.NameOf(n), false) == 40023861);
        Assert.True(folded.Count > 90, $"only {folded.Count} different folded garments");
        Assert.Equal(4002330, rules.ModelOf(ItemCatalog.Names.First(n => ItemCatalog.Text(n, "GoodsType") == "Medicine" && Context.Data.NameOf(n).Contains("Healing")), "Healing Potion", true));
    }
}
