using System.Reflection;
using System.Text.RegularExpressions;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The whole way of a spoil, measured (a player counted 7 map pieces after 5,000 kills): the kill, the roll, the spoils window and the one
/// who takes it, either the game's Auto loot (its rule, LootPanel.TakeAll) or the farm script. What was rolled, taken and lost comes from the
/// server's own log. VCO_SPOILS_KILLS sets the kills of each case (default: a short run); VCO_SPOILS_HAND those of a case by hand, VCO_SPOILS_MINUTES the longest a case may take.
/// </summary>
[Collection("server")]
public sealed class SpoilsWayTests
{
    private const int Scene = 1011999; // Lisbon Suburb: 84 monsters of level 15-34 that return in 44 s
    private static readonly int Kills = int.TryParse(Environment.GetEnvironmentVariable("VCO_SPOILS_KILLS"), out int kills) ? kills : 30;
    private static readonly double Minutes = double.TryParse(Environment.GetEnvironmentVariable("VCO_SPOILS_MINUTES"), out double minutes) ? minutes : 0.6;
    private static readonly MethodInfo WoundMethod = typeof(ClientSession).GetMethod("Wound", BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public SpoilsWayTests(ServerFixture fixture, ITestOutputHelper output) => (_fixture, _output) = (fixture, output);

    private World World => _fixture.Server!.Context.World;

    private sealed record Tally(int Finds, int Rolled, int Taken, int Lost, int PiecesRolled, int PiecesTaken, int PiecesLost, int Waiting, List<string> Missing);

    [ClientInstallTheory]
    [InlineData("near")] // one to five kills in one moment beside the captain, Auto loot
    [InlineData("afar")] // the same from 25 m, as a shot or an area skill kills: he walks over
    [InlineData("detour")] // from 25 m, also behind water or a wall: the corpse can go before he is there
    [InlineData("farm sword")] // the farm script fights and loots by itself
    [InlineData("farm gun")]
    public async Task What_a_kill_rolls_reaches_the_bag(string way)
    {
        string account = "spoils" + way.Replace(" ", "");
        using GameClient client = await JoinAsync(account);
        ClientSession Captain() => this.Captain(account);
        long offset = new FileInfo(_fixture.LogFile).Length;
        bool farm = way.StartsWith("farm", StringComparison.Ordinal);
        lock (World.Sync) InstanceBalanceTests.EquipFighter(Captain(), 0, way == "farm gun" ? "SKILL_SHOT" : "SKILL_SWORD", 95);
        if (farm)
        {
            // the weapon goes on the way a player's does, so that the client knows of it
            lock (World.Sync)
            {
                ClientSession s = Captain();
                Dictionary<int, ItemStack> worn = s.Bags[ViewId.Equipped];
                int held = worn.Single(p => ItemCatalog.Number(p.Value.Name, "Kind") is >= 5 and <= 8).Key;
                string weapon = worn[held].Name;
                worn.Remove(held);
                foreach (int slot in s.Bags[ViewId.BagEquip].Keys.ToList()) s.Bags[ViewId.BagEquip].Remove(slot);
                Assert.True(s.GiveItem(weapon, 1), "no room for " + weapon);
                Assert.True(s.MoveGear(ViewId.BagEquip, s.Bags[ViewId.BagEquip].Single(p => p.Value.Name == weapon).Key), "cannot wear " + weapon);
                Assert.Equal(way == "farm gun" ? "SKILL_SHOT" : "SKILL_SWORD", s.FightingSkill());
            }
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        }

        int killed = 0, asks = 0;
        string status = "";
        (float X, float Z) corpse = default, from = default;
        long pendingFrom = 0, noted = 0;
        var longWalks = new List<string>();
        PlayerAutopilot? pilot = null;
        if (farm)
        {
            pilot = new PlayerAutopilot(client, LazyAtlas.Value, TestEnvironment.ClientPath, _ => { }, seed: 11);
            FarmSettings f = pilot.Profile.Farm;
            (f.Radius, f.LevelsAbove, f.Rest, f.Flee, f.UsePotions, f.SkipTaken) = (150f, 99, false, false, false, false);
            Assert.True(pilot.StartFarm(), pilot.LastEnd);
        }
        else
        {
            // the rule of the client's LootPanel (AutoLoot = Yes), on the events the client gets
            var asked = new HashSet<int>();
            client.ItemsChanged += view =>
            {
                if (view.Id != FarmBehaviour.SpoilsView) return;
                if (client.World.View(FarmBehaviour.SpoilsView) is not { } spoils) { asked.Clear(); return; }
                foreach (int slot in spoils.Items.Keys.ToList())
                    if (asked.Add(slot)) { client.ClickItem(FarmBehaviour.SpoilsView, slot); asks++; }
            };
        }
        var random = new Random(7);
        DateTime until = DateTime.UtcNow.AddMinutes(Minutes);
        GameClock.SetSpeed(farm ? 8 : 10);
        try
        {
            for (int round = 0; killed < Kills && DateTime.UtcNow < until; round++)
            {
                lock (World.Sync)
                {
                    ClientSession s = Captain();
                    s.SetHp(s.MaxHp);
                    if ((way is "afar" or "detour") && s.LootPending)
                    {
                        (float hx, float hz) = s.Mover!.Now();
                        double waited = (GameClock.TickCount64 - pendingFrom) / 1000.0;
                        if (waited > 12 && pendingFrom != noted)
                        {
                            noted = pendingFrom;
                            longWalks.Add(FormattableString.Invariant($"after {waited:F0} s still {MathF.Sqrt((hx - corpse.X) * (hx - corpse.X) + (hz - corpse.Z) * (hz - corpse.Z)):F0} m from the corpse at {corpse.X:F0},{corpse.Z:F0}, he at {hx:F0},{hz:F0}, started at {from.X:F0},{from.Z:F0}, {s.RouteLegsLeft} legs and {s.Mover.SecondsLeft:F0} s left, attacks {s.AutoAttackTarget}"));
                        }
                    }
                    if (!farm && (way == "near" || !s.LootPending))
                    {
                        (float x, float z) = s.Mover!.Now();
                        List<MonsterDefinition> alive = _fixture.Server.Context.Data.Monsters.InScene(Scene).Where(m => Prey(m) && !World.Monster(m, s.Copy).Dead).ToList();
                        for (int burst = Math.Min(alive.Count, 1 + random.Next(5)); burst > 0 && killed < Kills; burst--)
                        {
                            MonsterDefinition prey = alive[random.Next(alive.Count)];
                            alive.Remove(prey);
                            MonsterState state = World.Monster(prey, s.Copy);
                            float away = way == "near" ? 1.5f : 25f;
                            double angle = random.NextDouble() * Math.PI * 2;
                            // "afar" has a clear line; round a wall or a bay the walk can take longer than the corpse lies there
                            for (int turn = 0; way == "afar" && turn < 72 && s.MovementGrid is { } grid && !grid.LineOfSightClear(x, z, x + away * (float)Math.Cos(angle), z + away * (float)Math.Sin(angle)); turn++) angle += Math.PI / 36;
                            (state.X, state.Z) = (x + away * (float)Math.Cos(angle), z + away * (float)Math.Sin(angle));
                            (corpse, from, pendingFrom) = ((state.X, state.Z), (x, z), GameClock.TickCount64);
                            WoundMethod.Invoke(s, [prey, state, state.Hp, 0xffff00u, true]);
                            killed++;
                        }
                    }
                }
                client.Pump();
                pilot?.Tick();
                if (pilot != null)
                {
                    killed = pilot.Farm.Kills;
                    if (round % 200 == 0) lock (World.Sync) status += $" | {pilot.Status} [{pilot.Farm.Status}] target {Captain().AutoAttackTarget} {Captain().FightingSkill()}";
                    if (pilot.Mode != AutopilotMode.Farm) Assert.True(pilot.StartFarm(), pilot.LastEnd);
                }
                if (round % 50 == 49)
                    lock (World.Sync) Empty(Captain());
                await Task.Delay(farm ? 12 : 25);
            }
            // the last corpses: the one who takes has as long as they lie there
            await Rest(client, pilot, account);
        }
        finally
        {
            GameClock.SetSpeed(1.0);
            pilot?.Dispose();
        }
        Tally t = Read(offset, account);
        foreach (string walk in longWalks) _output.WriteLine($"{way}: at most the walk waited: {walk}");
        _output.WriteLine($"{way}: at most {t.Waiting} articles waited at once; never seen again: {string.Join(", ", t.Missing)}");
        _output.WriteLine($"{way}: {killed} kills, {t.Finds} with spoils; articles rolled {t.Rolled}, taken {t.Taken}, lost with the corpse {t.Lost}, "
            + $"unaccounted {t.Rolled - t.Taken - t.Lost}; map piece finds rolled {t.PiecesRolled}, taken {t.PiecesTaken}, lost {t.PiecesLost}{(farm ? "" : $"; {asks} asked")}");
        Assert.True(killed >= Math.Min(Kills, 10), $"only {killed} kills{(pilot == null ? "" : $"; {status}")}");
        Assert.True(t.Rolled > 0, "nothing rolled");
        Assert.True(way == "detour" ? t.Taken == t.Rolled : t.Taken * 100 >= t.Rolled * 98, $"{t.Taken} of {t.Rolled} articles taken");
    }

    /// <summary>
    /// The hand's way, one case for each place a spoil could be lost. Every kill rolls one piece here, so each loss is counted, not estimated.
    /// Times are game time. "walks over": a shot from 25 m, then he waits. "next": he attacks another monster at once. "wanders off": he
    /// walks 25 m further away and shoots the next from there 8 s later. "leaves": as before, but nothing is attacked for 30 s (lost, before the spoils showed on steering away). "burst": eight fall in
    /// one moment. "by hand": Auto loot off, one click a second. "full": no slot is free in the bag.
    /// </summary>
    [ClientInstallTheory]
    [InlineData("close", 1)]
    [InlineData("walks over", 1)]
    [InlineData("next", 1)]
    [InlineData("wanders off", 1)]
    [InlineData("leaves", 1)]
    [InlineData("by hand leaves", 1)]
    [InlineData("burst", 8)]
    [InlineData("by hand", 1)]
    [InlineData("by hand burst", 8)]
    [InlineData("overloaded", 1)]
    [InlineData("full", 1)]
    public async Task Where_a_piece_is_lost_by_hand(string way, int burst)
    {
        string account = "hand" + way.Replace(" ", "");
        using GameClient client = await JoinAsync(account);
        int refusals = 0;
        client.SystemMessageReceived += m => { if (m.Text.Contains("bag is full", StringComparison.OrdinalIgnoreCase)) refusals++; };
        TreasureRules rules = TreasureBook.For(_fixture.Server!.Context.Settings).Rules;
        (double low, double high, int amount) = Pieces(rules);
        bool hand = way.StartsWith("by hand", StringComparison.Ordinal);
        bool afar = way is "walks over" or "next" or "wanders off" or "leaves" or "by hand leaves";
        if (!hand) TakeAll(client);
        long offset = new FileInfo(_fixture.LogFile).Length;
        var random = new Random(5);
        int kills = 0, wanted = int.TryParse(Environment.GetEnvironmentVariable("VCO_SPOILS_HAND"), out int n) ? n : 8;
        long load = 0, loadMax = 0;
        try
        {
            Pieces(rules, 100, 100, 1);
            lock (World.Sync)
            {
                ClientSession s = Captain(account);
                if (way == "overloaded") s.GiveItem(ItemCatalog.Names.First(i => ItemCatalog.Weight(i) >= 1f && !ClientSession.Wearable(i)), 100_000);
                if (way == "full")
                    foreach (string item in ItemCatalog.Names.Where(i => !ClientSession.Wearable(i) && !i.StartsWith("cbtsp", StringComparison.Ordinal)).Take(3000)) s.GiveItem(item, 1);
            }
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
            (load, loadMax) = (client.World.Self.Int("Load"), client.World.Self.Int("LoadMax"));
            GameClock.SetSpeed(way == "by hand burst" ? 3 : 12);
            DateTime until = DateTime.UtcNow.AddMinutes(1.2);
            while (kills < wanted && DateTime.UtcNow < until)
            {
                List<MonsterDefinition> alive;
                lock (World.Sync)
                {
                    ClientSession s = Captain(account);
                    s.SetHp(s.MaxHp);
                    s.StopAutoAttack();
                    alive = _fixture.Server.Context.Data.Monsters.InScene(Scene).Where(m => Prey(m) && !World.Monster(m, s.Copy).Dead).OrderBy(_ => random.Next()).ToList();
                    if (alive.Count > burst)
                    {
                        for (int i = 0; i < burst; i++) Kill(s, alive[i], afar ? 25f : 1.5f, random);
                        kills += burst;
                    }
                }
                (float x, float z) = Place(account);
                if (way == "next") client.Attack(alive[^1].Id);
                if (way is "wanders off" or "leaves" or "by hand leaves") client.MoveTo(x + (kills % 2 == 0 ? 25 : -25), z);
                await Pass(client, way switch { "leaves" or "by hand leaves" => 30_000, "wanders off" => 8_000, "walks over" => 12_000, "by hand burst" => 40_000, _ => 5_000 }, hand);
            }
            await Pass(client, 45_000, hand);
        }
        finally
        {
            GameClock.SetSpeed(1.0);
            Pieces(rules, low, high, amount);
        }
        Tally t = Read(offset, account);
        _output.WriteLine($"{way}: {kills} kills, rolled {t.PiecesRolled} pieces, taken {t.PiecesTaken}, lost with the corpse {t.PiecesLost} (of all {t.Rolled} articles {t.Taken} taken, {t.Lost} lost), "
            + $"no slot in the window {t.PiecesRolled - t.PiecesTaken - t.PiecesLost}; load {load}/{loadMax}, 'bag is full' said {refusals} times");
        Assert.True(kills >= Math.Min(wanted, 5), $"only {kills} kills");
        Assert.Equal(kills, t.PiecesRolled);
        // eight corpses at once may hold more than the window's 18 cells; a full bag takes nothing, and he is told
        if (way == "full") Assert.True(t.PiecesTaken == 0 && refusals > 0, $"{t.PiecesTaken} taken, told {refusals} times");
        else if (way != "by hand burst") Assert.Equal(kills, t.PiecesTaken);
    }

    /// <summary>A kill from afar: the spoils wait while he walks over by himself, show at once when he steers away (owner 2026-12-29), and stay
    /// behind with the area he leaves.</summary>
    [ClientInstallFact]
    public async Task A_distance_kill_shows_its_spoils_on_arrival_or_when_he_steers_away()
    {
        const string account = "spoilssteer";
        using GameClient client = await JoinAsync(account);
        TreasureRules rules = TreasureBook.For(_fixture.Server!.Context.Settings).Rules;
        (double low, double high, int amount) = Pieces(rules);
        bool Open() => client.World.View(FarmBehaviour.SpoilsView) is { Items.Count: > 0 };
        void Shoot()
        {
            lock (World.Sync)
            {
                ClientSession s = Captain(account);
                Kill(s, _fixture.Server.Context.Data.Monsters.InScene(Scene).Where(m => Prey(m) && !World.Monster(m, s.Copy).Dead).MinBy(m => m.Id)!, 25f, new Random(2));
                Assert.True(s.LootPending, "nothing is kept back for the walk");
            }
        }
        async Task<bool> Until(Func<bool> met, int milliseconds)
        {
            for (long end = GameClock.TickCount64 + milliseconds; GameClock.TickCount64 < end && !met();) await Pass(client, 50, false);
            return met();
        }
        try
        {
            Pieces(rules, 100, 100, 1);
            Shoot();
            await Pass(client, 600, false);
            Assert.False(Open(), "the spoils show before he is there");
            (float fromX, float fromZ) = Place(account);
            Assert.True(await Until(Open, 15_000), "he walked over and nothing showed");
            (float x, float z) = Place(account);
            Assert.True(MathF.Abs(x - fromX) + MathF.Abs(z - fromZ) > 8, "he did not walk");
            lock (World.Sync) Assert.False(Captain(account).LootPending);

            Shoot();
            await Pass(client, 300, false);
            (x, z) = Place(account);
            client.MoveTo(x + 6, z);
            Assert.True(await Until(() => client.World.View(FarmBehaviour.SpoilsView) is { } v && v.Items.Values.Count(i => i.Values.Any(p => p is string and ("cbtsp1" or "cbtsp2" or "cbtsp3" or "cbtsp4"))) == 2, 1_500),
                "the second kill's spoils did not join the window when he steered away");

            client.Say("/go 1024999");
            Assert.True(await Until(() => client.World.SceneId == 1024999, 10_000), "still there");
            await Pass(client, 500, false);
            Assert.False(Open(), "the window came along");
            lock (World.Sync) Assert.Empty(Captain(account).Spoils);
        }
        finally
        {
            Pieces(rules, low, high, amount);
        }
    }

    /// <summary>
    /// Who gets what in a team of the captain and his bots, each having the first hit in turn (owner 2026-12-29): the map pieces all go to
    /// the captain, under every loot rule, every other article by the rule as before. While he is elsewhere the rule stands for the pieces
    /// too, and bots without a player keep theirs.
    /// </summary>
    [ClientInstallTheory]
    [InlineData(0, 1, "here")]
    [InlineData(1, 1, "here")]
    [InlineData(2, 1, "here")]
    [InlineData(3, 1, "here")]
    [InlineData(0, 3, "here")]
    [InlineData(2, 3, "here")]
    [InlineData(4, 1, "here")] // the bot named as the one who gets the loot
    [InlineData(0, 1, "elsewhere")]
    [InlineData(2, 2, "bots alone")]
    public async Task Who_gets_the_pieces_in_a_team_with_bots(int rule, int bots, string captain)
    {
        string mine = $"tcap{rule}{bots}{captain[0]}";
        List<string> others = Enumerable.Range(0, bots).Select(i => $"tbot{rule}{bots}{captain[0]}{i}").ToList();
        bool alone = captain == "bots alone", away = captain == "elsewhere";
        var clients = new List<GameClient>();
        TreasureRules rules = TreasureBook.For(_fixture.Server!.Context.Settings).Rules;
        (double low, double high, int amount) = Pieces(rules);
        const int kills = 24;
        long offset;
        async Task Pump(int rounds)
        {
            for (int i = 0; i < rounds; i++)
            {
                foreach (GameClient each in clients) await Pass(each, 10, false);
            }
        }
        try
        {
            foreach (string name in others.Prepend(mine)) clients.Add(await JoinAsync(name));
            TakeAll(clients[0]);
            for (int i = 0; i < bots; i++)
            {
                clients[0].Command("TeamInvite " + others[i]);
                for (int wait = 0; wait < 60; wait++)
                {
                    await Pump(1);
                    lock (World.Sync) if (Captain(others[i]).TeamInviter != null) break;
                }
                clients[i + 1].AnswerTeamInvite(true);
                for (int wait = 0; wait < 60; wait++)
                {
                    await Pump(1);
                    lock (World.Sync) if (Captain(others[i]).Team != null) break;
                }
            }
            lock (World.Sync)
            {
                Assert.Equal(bots + 1, Captain(mine).Team!.Members.Count);
                foreach (string name in alone ? others.Prepend(mine) : others) Captain(name).IsBot = true;
                TeamDirectory.SetLoot(Captain(mine), Math.Min(rule, 3), rule == 4 ? others[0] : mine);
            }
            if (away)
            {
                // bots go where their captain goes, unless he tells them to stay
                lock (World.Sync) foreach (string name in others) typeof(ClientSession).GetProperty("PartyHold", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(Captain(name), true);
                clients[0].Say("/go 1024999");
                Assert.True(await clients[0].PumpUntilAsync(() => clients[0].World.SceneId == 1024999 && clients[0].World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "the captain did not leave");
            }
            if (away) lock (World.Sync) Assert.All(others, name => Assert.NotEqual(Captain(mine).Scene, Captain(name).Scene));
            offset = new FileInfo(_fixture.LogFile).Length;
            Pieces(rules, 100, 100, 1);
            var random = new Random(3);
            List<string> hunters = away ? others : [mine, .. others];
            for (int i = 0, made = 0; made < kills && i < 4000; i++)
            {
                lock (World.Sync)
                {
                    ClientSession s = Captain(hunters[made % hunters.Count]);
                    MonsterDefinition? prey = _fixture.Server.Context.Data.Monsters.InScene(Scene).Where(m => Prey(m) && !World.Monster(m, s.Copy).Dead).OrderBy(_ => random.Next()).FirstOrDefault();
                    if (prey != null)
                    {
                        World.Monster(prey, s.Copy).Owner = null;
                        Kill(s, prey, 1.5f, random);
                        made++;
                    }
                }
                await Pump(2);
            }
            await Pump(30);
        }
        finally
        {
            Pieces(rules, low, high, amount);
            lock (World.Sync)
                foreach (ClientSession s in World.Sessions.Where(s => s.Name == mine || others.Contains(s.Name))) s.IsBot = false;
            foreach (GameClient each in clients) each.Dispose();
        }
        Tally me = Read(offset, mine);
        List<Tally> them = others.Select(o => Read(offset, o)).ToList();
        int botPieces = them.Sum(t => t.PiecesTaken), botArticles = them.Sum(t => t.Taken - t.PiecesTaken), myArticles = me.Taken - me.PiecesTaken;
        _output.WriteLine($"team, rule {rule}, {bots} bot(s), captain {captain}: {kills} kills; pieces to the captain {me.PiecesTaken}, to bots {botPieces}; other articles to the captain {myArticles}, to bots {botArticles}");
        Assert.Equal(kills, me.PiecesTaken + botPieces);
        if (alone) Assert.Equal(kills * bots / (bots + 1), botPieces);
        else if (away) Assert.Equal((0, kills), (me.PiecesTaken, botPieces));
        else Assert.Equal((kills, 0), (me.PiecesTaken, botPieces));
        // the other articles: by the rule
        if (rule is 1 or 3) Assert.True(botArticles == 0 && myArticles > 0, "the leader's or the named captain's loot went elsewhere");
        else if (rule == 4) Assert.True(botArticles > 0 && myArticles == 0, "the named bot did not get the loot");
        else Assert.True(botArticles > 0 && (away ? myArticles == 0 : bots > 1 || myArticles > 0), "the other articles were not shared"); // six kills of his own may bring nothing
    }

    /// <summary>The captain's bag is full: a bot's map pieces wait in his spoils window, and he can take them once he has room.</summary>
    [ClientInstallFact]
    public async Task A_full_bag_leaves_a_bots_pieces_in_the_captains_window()
    {
        using GameClient client = await JoinAsync("tfullcap"), mate = await JoinAsync("tfullbot");
        client.Command("TeamInvite tfullbot");
        async Task Both(Func<bool> met)
        {
            for (int i = 0; i < 200; i++)
            {
                await Pass(client, 10, false);
                mate.Pump();
                lock (World.Sync) if (met()) return;
            }
            Assert.Fail("waited in vain");
        }
        await Both(() => Captain("tfullbot").TeamInviter != null);
        mate.AnswerTeamInvite(true);
        await Both(() => Captain("tfullcap").Team is { Members.Count: 2 });
        TreasureRules rules = TreasureBook.For(_fixture.Server!.Context.Settings).Rules;
        (double low, double high, int amount) = Pieces(rules);
        try
        {
            Pieces(rules, 100, 100, 4);
            lock (World.Sync)
            {
                ClientSession me = Captain("tfullcap"), bot = Captain("tfullbot");
                foreach (string item in ItemCatalog.Names.Where(i => !ClientSession.Wearable(i) && !i.StartsWith("cbtsp", StringComparison.Ordinal)).Take(3000)) me.GiveItem(item, 1);
                bot.IsBot = true;
                Kill(bot, _fixture.Server.Context.Data.Monsters.InScene(Scene).Where(m => Prey(m) && !World.Monster(m, bot.Copy).Dead).MinBy(m => m.Id)!, 1.5f, new Random(1));
                (string piece, int count) = Assert.Single(me.Spoils.Values);
                Assert.True(MapPieces.OfTreasureMaps(piece) && count == 4, $"{piece} x{count}");
            }
            await Both(() => client.World.View(FarmBehaviour.SpoilsView) is { Items.Count: 1 });
            int slot = client.World.View(FarmBehaviour.SpoilsView)!.Items.Keys.Single();
            int Mine() => Enumerable.Range(1, 4).Sum(i => Captain("tfullcap").Owned("cbtsp" + i));
            client.ClickItem(FarmBehaviour.SpoilsView, slot);
            await Pass(client, 500, false);
            lock (World.Sync)
            {
                Assert.Equal((0, 1), (Mine(), Captain("tfullcap").Spoils.Count));
                Empty(Captain("tfullcap"));
            }
            string said = "";
            client.SystemMessageReceived += m => said += " | " + m.Text;
            client.ClickItem(FarmBehaviour.SpoilsView, slot);
            for (int i = 0; i < 150; i++)
            {
                await Pass(client, 10, false);
                lock (World.Sync) if (Mine() == 4) return;
            }
            lock (World.Sync)
            {
                ClientSession me = Captain("tfullcap");
                Assert.Fail($"nothing received: {Mine()} pieces, spoils {string.Join(", ", me.Spoils)}, slot {slot}, bags {string.Join(", ", me.Bags.Select(b => $"{b.Key}: {b.Value.Count}"))}, said{said}");
            }
        }
        finally
        {
            Pieces(rules, low, high, amount);
            lock (World.Sync) Captain("tfullbot").IsBot = false;
        }
    }

    /// <summary>At sea the piece of a sunk ship goes the same way.</summary>
    [ClientInstallFact]
    public async Task A_sunk_ships_piece_goes_to_the_captain_not_to_his_bot()
    {
        using GameClient client = await JoinAsync("tseacap"), mate = await JoinAsync("tseabot");
        TreasureRules rules = TreasureBook.For(_fixture.Server!.Context.Settings).Rules;
        double sea = rules.SeaPieceDropPercent;
        MethodInfo spoils = typeof(ClientSession).GetMethod("ReceiveSeaSpoils", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var ship = new SeaNpcDefinition { Id = 1, Name = "Test Pirate", Rank = 1, Level = 1 };
        int Pieces(string name) => Enumerable.Range(1, 4).Sum(i => Captain(name).Owned("cbtsp" + i));
        try
        {
            rules.SeaPieceDropPercent = 100;
            lock (World.Sync)
            {
                Captain("tseabot").IsBot = true;
                spoils.Invoke(Captain("tseabot"), [ship]);
                Assert.Equal((0, 1), (Pieces("tseacap"), Pieces("tseabot")));
                Captain("tseabot").IsBot = false;
            }
            client.Command("TeamInvite tseabot");
            for (int i = 0; i < 100; i++)
            {
                await Pass(client, 10, false);
                mate.Pump();
                lock (World.Sync) if (Captain("tseabot").TeamInviter != null) break;
            }
            mate.AnswerTeamInvite(true);
            for (int i = 0; i < 100; i++)
            {
                await Pass(client, 10, false);
                mate.Pump();
                lock (World.Sync) if (Captain("tseacap").Team != null) break;
            }
            lock (World.Sync)
            {
                Captain("tseabot").IsBot = true;
                spoils.Invoke(Captain("tseabot"), [ship]);
                Assert.Equal((1, 1), (Pieces("tseacap"), Pieces("tseabot")));
            }
        }
        finally
        {
            rules.SeaPieceDropPercent = sea;
            lock (World.Sync) Captain("tseabot").IsBot = false;
        }
    }

    /// <summary>The corpse goes while he is still on his way to it: its spoils show now and wait, as without a corpse, until he takes them
    /// or leaves the area (owner 2026-12-29). What he had seen already still goes with its corpse.</summary>
    [ClientInstallFact]
    public async Task A_corpse_that_goes_before_he_is_there_leaves_its_spoils_in_the_window()
    {
        const string account = "spoilsgone";
        using GameClient client = await JoinAsync(account);
        TreasureRules rules = TreasureBook.For(_fixture.Server!.Context.Settings).Rules;
        (double low, double high, int amount) = Pieces(rules);
        MonsterDefinition Fell(float away, bool goes)
        {
            lock (World.Sync)
            {
                ClientSession s = Captain(account);
                MonsterDefinition prey = _fixture.Server.Context.Data.Monsters.InScene(Scene).Where(m => Prey(m) && !World.Monster(m, s.Copy).Dead).MinBy(m => m.Id)!;
                Kill(s, prey, away, new Random(2));
                Assert.Equal(away > 10, s.LootPending);
                if (goes) World.ClearCorpse(prey, s.Copy);
                return prey;
            }
        }
        int PiecesOpen() => client.World.View(FarmBehaviour.SpoilsView)?.Items.Values.Count(i => i.Values.Any(p => p is string and ("cbtsp1" or "cbtsp2" or "cbtsp3" or "cbtsp4"))) ?? 0;
        try
        {
            Pieces(rules, 100, 100, 1);
            Fell(25f, goes: true);
            lock (World.Sync) Assert.False(Captain(account).LootPending);
            await Pass(client, 500, false);
            Assert.Equal(1, PiecesOpen());

            // one he sees, lost with its corpse, does not take the waiting one along
            MonsterDefinition near = Fell(1.5f, goes: false);
            await Pass(client, 500, false);
            Assert.Equal(2, PiecesOpen());
            lock (World.Sync) World.ClearCorpse(near, Captain(account).Copy);
            await Pass(client, 500, false);
            Assert.Equal(1, PiecesOpen());

            // longer than any corpse lies there
            GameClock.SetSpeed(12);
            await Pass(client, 45_000, false);
            GameClock.SetSpeed(1.0);
            Assert.Equal(1, PiecesOpen());
            foreach (int slot in client.World.View(FarmBehaviour.SpoilsView)!.Items.Keys.ToList()) client.ClickItem(FarmBehaviour.SpoilsView, slot);
            await Pass(client, 800, false);
            lock (World.Sync)
            {
                Assert.Equal(1, Enumerable.Range(1, 4).Sum(i => Captain(account).Owned("cbtsp" + i)));
                Assert.Empty(Captain(account).Spoils);
            }

            // reached in the corpse's last moment: they stay too; seen for longer they go with it
            foreach ((int seen, int left) in new[] { (500, 1), (13_000, 0) })
            {
                MonsterDefinition late = Fell(25f, goes: false);
                lock (World.Sync) Captain(account).StopLootWalk();
                await Pass(client, seen, false);
                Assert.Equal(1, PiecesOpen());
                lock (World.Sync) World.ClearCorpse(late, Captain(account).Copy);
                await Pass(client, 500, false);
                Assert.Equal(left, PiecesOpen());
                foreach (int slot in client.World.View(FarmBehaviour.SpoilsView)?.Items.Keys.ToList() ?? []) client.ClickItem(FarmBehaviour.SpoilsView, slot);
                await Pass(client, 800, false);
                lock (World.Sync) Assert.Empty(Captain(account).Spoils);
            }

            Fell(25f, goes: true);
            lock (World.Sync) Assert.NotEmpty(Captain(account).Spoils);
            client.Say("/go 1024999");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024999 && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "still there");
            await Pass(client, 300, false);
            Assert.Equal(0, PiecesOpen());
            lock (World.Sync) Assert.Empty(Captain(account).Spoils);
        }
        finally
        {
            GameClock.SetSpeed(1.0);
            Pieces(rules, low, high, amount);
        }
    }

    /// <summary>What a full bag cannot take waits past the corpse (owner 2026-12-30), also beside the next kill's; it comes once, by itself as soon
    /// as there is room; what he had room for goes as before. The window is no second bag: with every cell taken the oldest gives way, and
    /// whoever leaves the area, into the same scene again or by logging out, finds nothing there.</summary>
    [ClientInstallFact]
    public async Task A_full_bag_leaves_spoils_in_the_window_until_there_is_room_or_he_leaves()
    {
        const string account = "spoilswait", waits = "Your bag is full: the spoils wait for you until you leave this area.";
        GameClient client = await JoinAsync(account);
        try
        {
            int told = 0, refused = 0;
            client.SystemMessageReceived += m => { if (m.Text == waits) told++; else if (m.Text == "Your bag is full.") refused++; };
            MethodInfo layOut = typeof(ClientSession).GetMethod("LayOut", BindingFlags.NonPublic | BindingFlags.Instance)!;
            MethodInfo show = typeof(ClientSession).GetMethod("SendSpoils", BindingFlags.NonPublic | BindingFlags.Instance)!;
            void Lies(int corpse, bool goes, params (string, int)[] articles)
            {
                lock (World.Sync)
                {
                    ClientSession s = Captain(account);
                    layOut.Invoke(s, [corpse, s.Copy, articles.ToList()]);
                    show.Invoke(s, []);
                    if (goes) s.ExpireSpoils(corpse, s.Copy);
                }
            }
            List<string> Waiting() { lock (World.Sync) return Captain(account).Spoils.Values.Select(s => s.Item).Order(StringComparer.Ordinal).ToList(); }
            string Owned() { lock (World.Sync) return string.Join(' ', Enumerable.Range(1, 4).Select(i => Captain(account).Owned("cbtsp" + i))); }
            void Fill()
            {
                lock (World.Sync)
                    foreach (string item in ItemCatalog.Names.Where(i => !ClientSession.Wearable(i) && !i.StartsWith("cbtsp", StringComparison.Ordinal)).Take(3000)) Captain(account).GiveItem(item, 1);
            }

            // with room, not taken: gone with the corpse, as before
            Lies(1, true, ("cbtsp4", 1));
            Assert.Empty(Waiting());

            Fill();
            Lies(1, true, ("cbtsp1", 1), ("cbtsp2", 3));
            Lies(2, true, ("cbtsp3", 1));
            await Pass(client, 500, false);
            Assert.Equal(["cbtsp1", "cbtsp2", "cbtsp3"], Waiting());
            Assert.Equal(3, client.World.View(FarmBehaviour.SpoilsView)?.Items.Count);
            Assert.Equal(1, told);
            foreach (int slot in client.World.View(FarmBehaviour.SpoilsView)!.Items.Keys.ToList()) client.ClickItem(FarmBehaviour.SpoilsView, slot);
            await Pass(client, 500, false);
            Assert.Equal((3, "0 0 0 0"), (Waiting().Count, Owned()));
            Assert.Equal(1, refused);
            GameClock.SetSpeed(12);
            await Pass(client, 60_000, false);
            GameClock.SetSpeed(1.0);
            Assert.Equal(3, Waiting().Count);

            // room again: the window comes up by itself, Auto loot takes each article once
            TakeAll(client);
            lock (World.Sync) Empty(Captain(account));
            await Pass(client, 3_000, false);
            Assert.Equal((0, "1 3 1 0"), (Waiting().Count, Owned()));
            foreach (int slot in new[] { 1, 2, 3 }) client.ClickItem(FarmBehaviour.SpoilsView, slot);
            await Pass(client, 2_000, false);
            Assert.Equal("1 3 1 0", Owned());

            // every cell taken: the oldest gives way, the map piece stays
            string[] names;
            lock (World.Sync)
            {
                Empty(Captain(account));
                names = ItemCatalog.Names.Where(i => !ClientSession.Wearable(i) && !i.StartsWith("cbtsp", StringComparison.Ordinal) && i != ClientSession.ProvisionItem).Take(3000).ToArray();
            }
            Fill();
            lock (World.Sync) names = names.Where(i => Captain(account).Owned(i) == 0).Take(ClientSession.SpoilsSlots).ToArray();
            Lies(1, true, [("cbtsp1", 1), .. names[..^1].Select(i => (i, 1))]);
            Assert.Equal(ClientSession.SpoilsSlots, Waiting().Count);
            Lies(2, true, (names[^1], 1));
            Assert.Equal(names[1..].Append("cbtsp1").Order(StringComparer.Ordinal), Waiting());

            // into the same area anew, then by logging out: nothing waits, nothing came along
            client.Say("/go " + Scene);
            await Pass(client, 1_500, false);
            Assert.Equal((0, "0 0 0 0"), (Waiting().Count, Owned()));
            Lies(1, true, ("cbtsp2", 1));
            Assert.Single(Waiting());
            client.Dispose();
            for (int i = 0; i < 1000; i++)
            {
                lock (World.Sync) if (World.Sessions.All(s => s.Name != account)) break;
                await Task.Delay(10);
            }
            client = await JoinAsync(account);
            Assert.Equal((0, "0 0 0 0"), (Waiting().Count, Owned()));
        }
        finally
        {
            GameClock.SetSpeed(1.0);
            client.Dispose();
        }
    }

    /// <summary>A sunk ship and a full bag: the captain is told of the map piece and of a trade captain's drawing too (owner 2026-12-29; both
    /// went without a word). With room he gets them, and nothing is said.</summary>
    [ClientInstallFact]
    public async Task A_full_bag_is_said_for_what_a_sunk_ship_leaves()
    {
        const string account = "seafull", lost = "Your bag is full: the spoils are lost.";
        using GameClient client = await JoinAsync(account);
        int said = 0;
        client.SystemMessageReceived += m => { if (m.Text == lost) said++; };
        SeaTrafficRules traffic = SeaWorld.Of(_fixture.Server!.Context).Combat.Traffic;
        int percent = traffic.DrawingPercent;
        MethodInfo piece = typeof(ClientSession).GetMethod("MaybeDropTreasurePiece", BindingFlags.NonPublic | BindingFlags.Instance)!;
        MethodInfo sunk = typeof(ClientSession).GetMethod("OnTrafficSunk", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var trader = new SeaNpcState(new SeaNpcDefinition { Id = 1, Name = "Test Trader", Nation = "England", Rank = 3, Level = 30 });
        string[] drawings = SeaWorld.CaptainDrawings(3);
        (int Pieces, int Drawings) Has() => (Enumerable.Range(1, 4).Sum(i => Captain(account).Owned("cbtsp" + i)), drawings.Sum(d => Captain(account).Owned(d)));
        async Task Sink((int, int) has, int messages)
        {
            lock (World.Sync)
            {
                piece.Invoke(Captain(account), [100.0, "(test)"]);
                sunk.Invoke(Captain(account), [trader]);
                Assert.Equal(has, Has());
            }
            await Pass(client, 500, false);
            Assert.Equal(messages, said);
        }
        try
        {
            traffic.DrawingPercent = 100;
            await Sink((1, 1), 0);
            lock (World.Sync)
            {
                Empty(Captain(account));
                foreach (string item in ItemCatalog.Names.Where(i => !ClientSession.Wearable(i) && !i.StartsWith("cbtsp", StringComparison.Ordinal) && !drawings.Contains(i)).Take(3000)) Captain(account).GiveItem(item, 1);
            }
            await Pass(client, 500, false);
            said = 0;
            await Sink((0, 0), 2);
        }
        finally
        {
            traffic.DrawingPercent = percent;
        }
    }

    /// <summary>What monsters roll with 0.3.2's rule (1 % and one piece) and today's: the roll alone, without the way to the bag.</summary>
    [ClientInstallFact]
    public async Task The_roll_gives_what_the_rules_say()
    {
        using GameClient client = await JoinAsync("spoilsroll");
        TreasureRules rules = TreasureBook.For(_fixture.Server!.Context.Settings).Rules;
        (double low, double high, int amount) = Pieces(rules);
        List<MonsterDefinition> all = _fixture.Server.Context.Data.Monsters.Values.Where(m => !m.Guard).ToList();
        try
        {
            foreach ((string name, double under, double over, int pieces) in new[] { ("0.3.2", 1.0, 1.0, 1), ("today", low, high, amount) })
                foreach ((string who, Func<MonsterDefinition, bool> which) in new (string, Func<MonsterDefinition, bool>)[]
                    { ("level 0-4", m => m.SummonedBy.Length == 0 && m.Level < 5), ("level 5-59", m => m.SummonedBy.Length == 0 && m.Level is >= 5 and < 60),
                      ("level 60 up", m => m.SummonedBy.Length == 0 && m.Level >= 60), ("summoned", m => m.SummonedBy.Length > 0) })
                {
                    Pieces(rules, under, over, pieces);
                    List<MonsterDefinition> kind = all.Where(which).ToList();
                    if (kind.Count == 0) continue;
                    int finds = 0, got = 0;
                    lock (World.Sync)
                    {
                        ClientSession s = Captain("spoilsroll");
                        for (int i = 0; i < 20_000; i++)
                            foreach ((string item, int count) in s.RollLoot(kind[i % kind.Count]))
                                if (item is "cbtsp1" or "cbtsp2" or "cbtsp3" or "cbtsp4") (finds, got) = (finds + 1, got + count);
                    }
                    _output.WriteLine($"roll {name}, {who} ({kind.Count} monsters, level floor {rules.LandPieceMinLevel}): {finds} finds and {got} pieces in 20,000 kills = {got / 4.0:0.#} pieces in 5,000");
                    Assert.Equal(who == "summoned", finds == 0);
                }
        }
        finally
        {
            Pieces(rules, low, high, amount);
        }
    }

    // by name, so that the same file measures the published 0.3.2, which knows one percentage and one piece only
    private static (double Low, double High, int Amount) Pieces(TreasureRules rules)
        => (rules.LandPieceDropPercent, typeof(TreasureRules).GetProperty("LandPieceHighPercent")?.GetValue(rules) as double? ?? rules.LandPieceDropPercent,
            typeof(TreasureRules).GetProperty("LandPieceAmount")?.GetValue(rules) as int? ?? 1);

    private static void Pieces(TreasureRules rules, double low, double high, int amount)
    {
        rules.LandPieceDropPercent = low;
        typeof(TreasureRules).GetProperty("LandPieceHighPercent")?.SetValue(rules, high);
        typeof(TreasureRules).GetProperty("LandPieceAmount")?.SetValue(rules, amount);
    }

    /// <summary>A hunt by hand with a sword: a click on the next monster near, blows until it falls, Auto loot on, the bag never emptied of pieces.
    /// Nothing is called from inside the server. VCO_SPOILS_PIECES sets the chance of a piece (default: the rules as they are).</summary>
    [ClientInstallTheory]
    [InlineData(1032999)] // level 0-26, 167 monsters
    [InlineData(1011999)] // level 15-34
    [InlineData(1509011)] // level 56-69, all aggressive
    public async Task A_sword_hunt_by_hand_brings_what_fell(int scene)
    {
        string account = "hunt" + scene;
        using GameClient client = await JoinAsync(account, scene);
        TreasureRules rules = TreasureBook.For(_fixture.Server!.Context.Settings).Rules;
        (double low, double high, int amount) = Pieces(rules);
        int shown = 0, clicked = 0, gains = 0, made = 0;
        var seen = new HashSet<int>();
        client.ItemsChanged += view =>
        {
            if (view.Id != FarmBehaviour.SpoilsView) return;
            if (client.World.View(FarmBehaviour.SpoilsView) is not { } spoils) { seen.Clear(); return; }
            foreach (int slot in spoils.Items.Keys.ToList())
                if (seen.Add(slot)) { shown++; client.ClickItem(FarmBehaviour.SpoilsView, slot); clicked++; }
        };
        client.SystemMessageReceived += m => { if (m.Text.Contains("You receive", StringComparison.Ordinal) && m.Text.Contains('[')) gains++; };
        var levels = new SortedDictionary<int, int>();
        int BagPieces() { lock (World.Sync) return Enumerable.Range(1, 4).Sum(i => Captain(account).Owned("cbtsp" + i)); }
        lock (World.Sync) InstanceBalanceTests.EquipFighter(Captain(account), 0, "SKILL_SWORD", 120);
        int before = BagPieces();
        long offset = new FileInfo(_fixture.LogFile).Length;
        List<MonsterDefinition> preys = _fixture.Server.Context.Data.Monsters.InScene(scene).Where(Prey).ToList();
        if (double.TryParse(Environment.GetEnvironmentVariable("VCO_SPOILS_PIECES"), System.Globalization.CultureInfo.InvariantCulture, out double chance)) Pieces(rules, chance, chance, 1);
        try
        {
            GameClock.SetSpeed(12);
            DateTime until = DateTime.UtcNow.AddMinutes(Minutes);
            MonsterDefinition? prey = null;
            long since = 0;
            for (int round = 0; made < Kills && DateTime.UtcNow < until; round++)
            {
                lock (World.Sync)
                {
                    ClientSession s = Captain(account);
                    s.SetHp(s.MaxHp);
                    if (prey != null && World.Monster(prey, s.Copy).Dead)
                    {
                        made++;
                        levels[prey.Level] = levels.GetValueOrDefault(prey.Level) + 1;
                        prey = null;
                    }
                    if (prey == null || GameClock.TickCount64 - since > 40_000)
                    {
                        (float x, float z) = s.Mover!.Now();
                        prey = preys.Where(m => m != prey && !World.Monster(m, s.Copy).Dead)
                            .MinBy(m => { MonsterState at = World.Monster(m, s.Copy); return (at.X - x) * (at.X - x) + (at.Z - z) * (at.Z - z); });
                        since = GameClock.TickCount64;
                        if (prey != null) client.Attack(prey.Id);
                    }
                    if (round % 200 == 199) Empty(s, pieces: false);
                }
                client.Pump();
                await Task.Delay(8);
            }
            await Pass(client, 25_000, false);
        }
        finally
        {
            GameClock.SetSpeed(1.0);
            Pieces(rules, low, high, amount);
        }
        Tally t = Read(offset, account);
        _output.WriteLine($"hunt in {scene}: {made} kills of level {levels.Keys.First()}-{levels.Keys.Last()}, {t.Finds} with spoils; articles rolled {t.Rolled}, shown {shown}, clicked {clicked}, taken {t.Taken}, "
            + $"[Gain] lines {gains}; map piece finds rolled {t.PiecesRolled} (rule {(chance > 0 ? chance : low)} %), taken {t.PiecesTaken}, pieces more in the bag {BagPieces() - before}");
        Assert.True(made >= Math.Min(Kills, 10), $"only {made} kills");
        Assert.True(t.Taken * 100 >= t.Rolled * 98, $"{t.Taken} of {t.Rolled} articles taken");
    }

    private ClientSession Captain(string name) => World.Sessions.Single(s => s.Name == name);

    private (float X, float Z) Place(string name)
    {
        lock (World.Sync) return Captain(name).Mover!.Now();
    }

    private async Task<GameClient> JoinAsync(string account, int scene = Scene)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, TimeSpan.FromSeconds(10)), "not in the world");
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "did not reach the scene");
        MonsterDefinition start = _fixture.Server.Context.Data.Monsters.InScene(scene).Where(Prey).MinBy(m => m.Id)!;
        client.Say(FormattableString.Invariant($"/tp {start.X} {start.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        return client;
    }

    /// <summary>The rule of the client's LootPanel with Auto loot on, on the events the client gets.</summary>
    private static void TakeAll(GameClient client)
    {
        var asked = new HashSet<int>();
        client.ItemsChanged += view =>
        {
            if (view.Id != FarmBehaviour.SpoilsView) return;
            if (client.World.View(FarmBehaviour.SpoilsView) is not { } spoils) { asked.Clear(); return; }
            foreach (int slot in spoils.Items.Keys.ToList())
                if (asked.Add(slot)) client.ClickItem(FarmBehaviour.SpoilsView, slot);
        };
    }

    private void Kill(ClientSession s, MonsterDefinition prey, float away, Random random)
    {
        MonsterState state = World.Monster(prey, s.Copy);
        (float x, float z) = s.Mover!.Now();
        double angle = random.NextDouble() * Math.PI * 2;
        (state.X, state.Z) = (x + away * (float)Math.Cos(angle), z + away * (float)Math.Sin(angle));
        WoundMethod.Invoke(s, [prey, state, state.Hp, 0xffff00u, true]);
    }

    /// <summary>Game time passes; a hand takes one article a second from the open window.</summary>
    private async Task Pass(GameClient client, int milliseconds, bool hand)
    {
        long end = GameClock.TickCount64 + milliseconds, click = GameClock.TickCount64 + 1000;
        while (GameClock.TickCount64 < end)
        {
            client.Pump();
            // he must not fall: a captain knocked out takes nothing, and that is another matter
            lock (World.Sync)
                foreach (ClientSession s in World.Sessions.Where(s => s.InWorld && s.Hp > 0)) s.SetHp(s.MaxHp);
            if (hand && GameClock.TickCount64 >= click && client.World.View(FarmBehaviour.SpoilsView) is { Items.Count: > 0 } open)
            {
                client.ClickItem(FarmBehaviour.SpoilsView, open.Items.Keys.Min());
                click = GameClock.TickCount64 + 1000;
            }
            await Task.Delay(8);
        }
        client.Pump();
    }

    private static bool Prey(MonsterDefinition m) => m.SummonedBy.Length == 0 && m.Boss.Length == 0 && !m.Guard && m.Bounty == null && m.Id < PetCatalog.FirstTamableId && m.OnlyCopy == 0;

    /// <summary>What was taken so far is put away: a full bag is another matter.</summary>
    private static void Empty(ClientSession s, bool pieces = true)
    {
        foreach (int view in new[] { ViewId.BagItems, ViewId.BagArticle, ViewId.BagEquip })
            foreach (string item in (view == ViewId.BagItems ? s.Items : s.Bags.GetValueOrDefault(view)) is { } bag ? bag.Values.Select(i => i.Name).Where(i => pieces || !i.StartsWith("cbtsp", StringComparison.Ordinal)).Distinct().ToList() : [])
                s.TakeOwned(item, int.MaxValue, "(put away)");
    }

    /// <summary>Until nothing waits any more, neither in the window nor kept back for the walk.</summary>
    private async Task Rest(GameClient client, PlayerAutopilot? pilot, string account)
    {
        long end = GameClock.TickCount64 + 40_000;
        bool Waiting()
        {
            lock (World.Sync) return Captain(account).Spoils.Count > 0;
        }
        while (GameClock.TickCount64 < end && Waiting())
        {
            client.Pump();
            pilot?.Tick();
            await Task.Delay(15);
        }
    }

    private Tally Read(long offset, string name)
    {
        using var stream = new FileStream(_fixture.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Seek(offset, SeekOrigin.Begin);
        using var reader = new StreamReader(stream);
        int finds = 0, rolled = 0, taken = 0, lost = 0, piecesRolled = 0, piecesTaken = 0, piecesLost = 0;
        bool fell = false;
        var open = new Dictionary<string, int>();
        int most = 0;
        while (reader.ReadLine() is { } line)
        {
            fell |= line.Contains($" {name} fell to ", StringComparison.Ordinal);
            if (Regex.Match(line, $" {name} (finds|takes|loses|loots) (.+)$") is not { Success: true } match) continue;
            string what = match.Groups[2].Value;
            int pieces = Regex.Matches(what, @"\bcbtsp[1-4] x").Count;
            foreach (Match article in Regex.Matches(what, @"\S+ x\d+"))
            {
                int by = match.Groups[1].Value switch { "finds" => 1, "takes" or "loses" => -1, _ => 0 };
                if (by != 0) open[article.Value] = open.GetValueOrDefault(article.Value) + by;
            }
            most = Math.Max(most, open.Values.Sum());
            switch (match.Groups[1].Value)
            {
                case "finds": finds++; rolled += Regex.Matches(what, @"\S+ x\d+(,| on the)").Count; piecesRolled += pieces; break;
                case "loots": taken += Regex.Matches(what, @"\S+ x\d+(,| from)").Count; piecesTaken += pieces; break;
                case "takes": taken++; piecesTaken += pieces; break;
                default: lost++; piecesLost += pieces; break;
            }
        }
        Assert.False(fell, name + " was knocked out: the count means nothing");
        return new Tally(finds, rolled, taken, lost, piecesRolled, piecesTaken, piecesLost, most, open.Where(p => p.Value > 0).Select(p => $"{p.Key} ({p.Value})").ToList());
    }
}
