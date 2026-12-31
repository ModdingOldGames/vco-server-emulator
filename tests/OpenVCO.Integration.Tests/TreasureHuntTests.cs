using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Treasure hunting end to end (player guide "TREASURES GUIDE", EmptySun 2008-02-17; docs/systems-070.md "Treasure
/// hunting"): pieces put together by the Barcelona Treasure Hunter for 1,500 x pieces^2, the map window line, an
/// authenticator reading a level 3 map for 200,000, the land Explore hints, the dig waking the guardians, the treasure with
/// its Found notice, its authentication for the guide's Rep and Money, and pieces from a flashing place at sea.</summary>
[Collection("server")]
public sealed class TreasureHuntTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly List<string> _messages = [];
    private readonly List<string> _scripts = [];

    public TreasureHuntTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        client.SystemMessageReceived += message => { lock (_messages) _messages.Add(message.Text); };
        client.ScriptReceived += message => { lock (_scripts) _scripts.Add(message.Text.Trim()); };
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private int MessageCount { get { lock (_messages) return _messages.Count; } }

    private bool HeardSince(int from, string fragment)
    {
        lock (_messages) return _messages.Skip(from).Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private string? ScriptStarting(string prefix)
    {
        lock (_scripts) return _scripts.LastOrDefault(text => text.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z}"));
        await Pump(client);
    }

    private static async Task<string> OptionAsync(GameClient client, int npc, int option)
    {
        NpcDialogueMessage? dialogue = null;
        void Opened(NpcDialogueMessage message)
        {
            if (message.ObjectId == npc) dialogue = message;
        }
        client.DialogueOpened += Opened;
        try
        {
            client.ChooseOption(npc, option);
            Assert.True(await client.PumpUntilAsync(() => dialogue != null, Wait), $"NPC {npc} did not answer option {option}");
            return string.Join(" | ", dialogue!.Entries.Select(e => $"{e.Number}:{e.Text}"));
        }
        finally
        {
            client.DialogueOpened -= Opened;
        }
    }

    private string _player = "Ittreasure";

    private T OnServer<T>(Func<ClientSession, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context.World.FindPlayer(_player)!);
    }

    private async Task<string> ExploreAsync(GameClient client)
    {
        OnServer(session => { session.SetSp(session.MaxSp); return 0; });
        int from = MessageCount;
        client.Command("Explore 20");
        string[] answers = ["Seems to be nothing here", "Right location, try again", "Something is strange in the", "guardians", "Treasure!"];
        Assert.True(await client.PumpUntilAsync(() => answers.Any(a => HeardSince(from, a)), Wait), "no answer to Explore");
        lock (_messages) return string.Join(" / ", _messages.Skip(from));
    }

    /// <summary>The scenes whose monsters and treasure spots moved with the corrected doors: everything there is reached on foot from
    /// where a captain steps in, and a map record holds the spot's number only, so an older map leads to the new place.</summary>
    [Client070InstallFact]
    public void Moved_spots_and_monsters_are_reached_on_foot()
    {
        ServerContext context = _fixture.Server!.Context;
        TreasureBook book = TreasureBook.For(context.Settings);
        var links = SceneLinks.Load(context.Settings);
        Assert.Equal(1503018, book.Spots[44].Scene);
        Assert.Equal(1505006, book.Spots[81].Scene);
        var bad = new List<string>();
        foreach (int scene in new[] { 1503018, 1505006 })
        {
            var grid = ContentFixes.LandGrid(context.Settings, scene)!;
            var doors = links.Links.Where(l => l.TargetScene == scene).Select(l => (l.TargetX, l.TargetZ)).Distinct().ToList();
            Assert.NotEmpty(doors);
            var points = book.Spots.Values.Where(s => s.Scene == scene).Select(s => ($"spot {s.Id}", s.X, s.Z))
                .Concat(context.Data.Monsters.Values.Where(m => m.Scene == scene).Select(m => ($"{m.Name} {m.Id}", m.X, m.Z))).ToList();
            foreach ((string what, float x, float z) in points)
            {
                if (!grid.IsWalkable(x, z)) bad.Add($"{scene} {what} ({x}, {z}) off open ground");
                else if (!doors.Any(d => grid.FindPath(d.TargetX, d.TargetZ, x, z)?.LastOrDefault() is { } end && MathF.Abs(end.X - x) + MathF.Abs(end.Z - z) < 3f)) bad.Add($"{scene} {what} ({x}, {z}) not reached");
            }
            _output.WriteLine($"{scene}: {points.Count} points, {doors.Count} arrival points");
        }
        foreach (string b in bad) _output.WriteLine(b);
        Assert.Empty(bad);
    }

    [ClientInstallTheory]
    [InlineData(44)]
    [InlineData(81)]
    public async Task A_map_held_before_the_spot_moved_is_dug_at_the_new_place(int id)
    {
        TreasureBook book = TreasureBook.For(_fixture.Server!.Settings);
        TreasureSpot spot = book.Spots[id];
        _player = "Itoldmap" + id;
        using GameClient hunter = await JoinAsync(_player.ToLowerInvariant());
        int level = book.ByKey[spot.Treasure].Level;
        hunter.Say($"/give {book.Rules.MapItems[level - 1]} 1");
        Assert.True(await hunter.PumpUntilAsync(() => OnServer(s => s.TreasureMaps.Count) == 1, Wait), "map not recorded");
        OnServer(s => { TreasureMapRecord m = s.TreasureMaps.Single(); (m.Spot, m.Treasure, m.Authenticated) = (spot.Id, spot.Treasure, true); return 0; });
        await GoAsync(hunter, spot.Scene);
        await TeleportAsync(hunter, spot.X, spot.Z);
        Assert.Contains("guardians rise", await ExploreAsync(hunter));
    }

    /// <summary>The magnifier in a mining district, held by somebody who has never mined: a search, no talk of a skill he lacks.</summary>
    [ClientInstallFact]
    public async Task The_magnifier_searches_where_the_player_has_no_trade()
    {
        _player = "Itscanner";
        using GameClient hunter = await JoinAsync("itscanner");
        ResourceNode ore = GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Skill == "SKILL_MINING" && n.Tools.Count > 0);
        await GoAsync(hunter, ore.Scene);
        await TeleportAsync(hunter, ore.X, ore.Z);
        Assert.NotNull(OnServer(s => s.CannotGather(ore)));
        int from = MessageCount;
        hunter.Command("scan");
        Assert.True(await hunter.PumpUntilAsync(() => HeardSince(from, "You search the area but find nothing"), Wait), "the magnifier did not search");
        Assert.False(HeardSince(from, "You need"));
    }

    [ClientInstallFact]
    public async Task Pieces_make_a_map_that_is_authenticated_explored_dug_up_guarded_and_paid_for()
    {
        TreasureBook book = TreasureBook.For(_fixture.Server!.Settings);
        Assert.True(book.Present, "treasures.json missing");
        GameData data = _fixture.Server!.Context.Data;
        Assert.Equal(54_000, book.Rules.Cost(6));
        Assert.Equal(5_400_000, book.Rules.Cost(60));
        using GameClient hunter = await JoinAsync("ittreasure");

        // 1. 15 Slate pieces put together at the Barcelona Treasure Hunter (guide: 15 recommended for level 2)
        NpcDefinition hunterNpc = data.Npcs[book.Npcs.Hunter];
        Assert.Equal(1016001, hunterNpc.Scene);
        OnServer(session => { session.SetMoney(10_000_000); return 0; });
        string slate = book.Rules.PieceItems[1];
        hunter.Say($"/give {slate} 15");
        Assert.True(await hunter.PumpUntilAsync(() => OnServer(s => s.Owned(slate)) == 15, Wait), "pieces not given");
        await GoAsync(hunter, hunterNpc.Scene);
        await TeleportAsync(hunter, hunterNpc.X + 1.5f, hunterNpc.Z);
        string menu = await OptionAsync(hunter, hunterNpc.Id, ClientSession.TreasureHunterOption);
        Assert.Contains($"{ClientSession.FirstTreasureCombineOption + 1}:Put together 15", menu);
        string made = await OptionAsync(hunter, hunterNpc.Id, ClientSession.FirstTreasureCombineOption + 1);
        _output.WriteLine("hunter: " + made);
        Assert.Contains("Here is your treasure map: level", made);
        Assert.Equal(10_000_000 - 1500 * 15 * 15, OnServer(s => s.MoneyWithoutAchievements()));
        Assert.Equal(0, OnServer(s => s.Owned(slate)));
        TreasureMapRecord combined = OnServer(s => s.TreasureMaps.Single());
        Assert.InRange(combined.Level, 1, 2);
        Assert.Equal(1, combined.Material);

        // 2. a level 3 map: its window line hides the place until an authenticator has read it
        hunter.Say($"/give {book.Rules.MapItems[2]} 1");
        Assert.True(await hunter.PumpUntilAsync(() => OnServer(s => s.TreasureMaps.Count) == 2, Wait), "level 3 map not recorded");
        // the test digs a guarded art treasure in a suburb
        // (never the place of the first map, which is drawn at random: the dig would then use up that map)
        TreasureSpot spot = book.Spots.Values.Where(s => s.Id != combined.Spot && s.Guarded && s.Scene % 1000 == 999 && book.ByKey[s.Treasure].Kind == "art" && book.ByKey[s.Treasure].Discovery != 0)
            .OrderBy(s => s.Id).First();
        TreasureDefinition treasure = book.ByKey[spot.Treasure];
        OnServer(s => { TreasureMapRecord m = s.TreasureMaps.Single(x => x.Level == 3); m.Spot = spot.Id; m.Treasure = spot.Treasure; return 0; });
        int mapSlot = OnServer(s => s.Items.First(p => p.Value.Name == book.Rules.MapItems[2]).Key);
        hunter.UseItem(ViewId.BagItems, mapSlot);
        Assert.True(await hunter.PumpUntilAsync(() => ScriptStarting("TreasureMap 3 ") != null, Wait), "no TreasureMap window line");
        Assert.EndsWith(" 0", ScriptStarting("TreasureMap 3 "));
        Assert.Contains($" {spot.Scene} ", ScriptStarting("TreasureMap 3 "));

        NpcDefinition reader = book.Npcs.Authenticators.Select(id => data.Npcs.GetValueOrDefault(id)).First(n => n != null)!;
        await GoAsync(hunter, reader.Scene);
        await TeleportAsync(hunter, reader.X + 1.5f, reader.Z);
        long before = OnServer(s => s.MoneyWithoutAchievements());
        string read = await OptionAsync(hunter, reader.Id, ClientSession.TreasureAuthenticateOption);
        _output.WriteLine($"{reader.Name}: {read}");
        Assert.Contains("leads to", read);
        Assert.Equal(before - book.Rules.AuthenticateCost, OnServer(s => s.MoneyWithoutAchievements()));
        Assert.True(OnServer(s => s.TreasureMaps.Single(m => m.Level == 3).Authenticated));
        Assert.True(await hunter.PumpUntilAsync(() => ScriptStarting("TreasureMap 3 ")?.EndsWith(" 1") == true, Wait), "the read map does not show its place");

        // 3. Explore on land: wrong place, right place, close by, then the dig
        Assert.Contains("Seems to be nothing here", await ExploreAsync(hunter));
        await GoAsync(hunter, spot.Scene);
        await TeleportAsync(hunter, spot.X - 15f, spot.Z);
        string close = await ExploreAsync(hunter);
        Assert.Contains("Something is strange in the east", close);
        int sp = OnServer(s => s.Sp);
        Assert.Equal(OnServer(s => s.MaxSp) - book.Rules.ExploreSp, sp);
        // the magnifier of the Command window does the same here, whatever district the place lies in
        int scanned = MessageCount;
        hunter.Command("scan");
        Assert.True(await hunter.PumpUntilAsync(() => HeardSince(scanned, "Something is strange in the east"), Wait), "the magnifier gave no hint");
        await TeleportAsync(hunter, spot.X, spot.Z + 60f);
        string far = await ExploreAsync(hunter);
        Assert.True(far.Contains("Right location, try again") || far.Contains("Something is strange in the south"), far);
        await TeleportAsync(hunter, spot.X, spot.Z);
        Assert.Contains("guardians rise", await ExploreAsync(hunter));
        Assert.Equal(spot.Guardians.Count, OnServer(s => s.Context.World.TreasureGuardiansAlive(spot, 0)));
        Assert.True(await hunter.PumpUntilAsync(() => spot.Guardians.All(id => hunter.World.Find(id) is { } e && e.Int("Dead") == 0), Wait), "guardians not shown");
        Assert.Contains("defeat them first", await ExploreAsync(hunter));
        OnServer(s =>
        {
            foreach (int id in spot.Guardians) s.Context.World.Monster(s.Context.Data.Monsters[id]).Dead = true;
            return 0;
        });
        string dug = await ExploreAsync(hunter);
        _output.WriteLine("dig: " + dug);
        Assert.Contains("Treasure!", dug);
        DiscoveryDefinition finding = DiscoveryBook.For(_fixture.Server!.Settings).ById[treasure.Discovery];
        Assert.True(await hunter.PumpUntilAsync(() => ScriptStarting($"Found {finding.Catalogue} {finding.Section}") != null, Wait), "no Found notice");
        Assert.Equal(1, OnServer(s => s.Owned(treasure.Key)));
        Assert.Equal(0, OnServer(s => s.Owned(book.Rules.MapItems[2])));
        Assert.DoesNotContain(OnServer(s => s.TreasureMaps.ToList()), m => m.Level == 3);

        // 4. an identifier pays the guide's Rep and Money for the treasure
        NpcDefinition identifier = data.Npcs.Values.Where(ClientSession.IsIdentifier).OrderBy(n => n.Id).First();
        await GoAsync(hunter, identifier.Scene);
        await TeleportAsync(hunter, identifier.X + 1.5f, identifier.Z);
        (long money, int reputation) = OnServer(s => (s.MoneyWithoutAchievements(), s.Character.Reputation));
        hunter.Command("Authenticate");
        Assert.True(await hunter.PumpUntilAsync(() => OnServer(s => s.Owned(treasure.Key)) == 0, Wait), "treasure not authenticated");
        Assert.Equal(money + treasure.Silver, OnServer(s => s.MoneyWithoutAchievements()));
        Assert.Equal(reputation + treasure.Reputation, OnServer(s => s.Character.Reputation));
        _output.WriteLine($"{treasure.Name}: +{treasure.Reputation} reputation, +{treasure.Silver} silver at {identifier.Name}");

        // 5. a flashing place at sea gives pieces, then rests
        DiscoveryBook discoveries = DiscoveryBook.For(_fixture.Server!.Settings);
        TreasurePieceSpot place = book.PieceSpots.Where(p => p.Scene / 1000 == 1000 && !discoveries.ByScene[p.Scene]
            .Any(d => MathF.Abs(d.X - p.X) < 60 && MathF.Abs(d.Z - p.Z) < 60)).OrderBy(p => p.Id).First();
        await GoAsync(hunter, place.Scene, ship: true);
        await TeleportAsync(hunter, place.X, place.Z);
        int pieces = OnServer(s => book.Rules.PieceItems.Sum(s.Owned));
        int from = MessageCount;
        hunter.Command("Explore 20");
        Assert.True(await hunter.PumpUntilAsync(() => HeardSince(from, "flashing place"), Wait), "no pieces from the flashing place");
        Assert.InRange(OnServer(s => book.Rules.PieceItems.Sum(s.Owned)) - pieces, 1, 3);
        Assert.True(OnServer(s => s.Character.TreasurePieceSpots.ContainsKey(place.Id)));
    }

    /// <summary>Second run of the loop, without GM pieces where the game gives them: a goat's spoils window holds a piece (the
    /// land rate is lifted for the test; a level 0-1 monster gives pieces too, as the VCO Almanac 1.09 (2008) lists for the Red Fox
    /// and the Crab), a Wreckage Drifter broken
    /// up at sea gives 1-3 pieces at its own rate, the Treasure Hunter refuses too few pieces and too little silver and puts 6
    /// together into a level 1 map (54,000), the map shows its place at once (no reading needed, the authenticator says so),
    /// Explore digs it up, the identifier pays the guide's Rep and Money; the Magical Flute brings the monsters within 35 m.</summary>
    [ClientInstallFact]
    public async Task Kill_and_drifter_pieces_make_a_level_one_map_that_is_dug_up_and_paid_for()
    {
        TreasureBook book = TreasureBook.For(_fixture.Server!.Settings);
        GameData data = _fixture.Server!.Context.Data;
        TreasureRules rules = book.Rules;
        // the upgrade curve: 12 pieces 26 %, 15 pieces 95 % (2007 RU / 2009 FR guides), level 3 at 30, level 4 never 95 %
        Assert.Equal(26, rules.UpgradeChance(12, 12));
        Assert.Equal(95, rules.UpgradeChance(15, 12));
        Assert.Equal(95, rules.UpgradeChance(30, 24));
        Assert.InRange(rules.UpgradeChance(60, 50), 26, 94);
        Assert.Equal(0, rules.UpgradeChance(11, 12));
        Assert.Contains(rules.Drifters, d => d.Name == "IDName00000325");
        _player = "Itpieces";
        using GameClient hunter = await JoinAsync("itpieces");
        hunter.Say("/exp SKILL_HAND 3000000");
        int Pieces() => OnServer(s => rules.PieceItems.Sum(s.Owned));

        // 1. a goat (level 10) killed by hand: the piece waits in the spoils window with the goat's loot
        MonsterDefinition goat = data.Monsters.Values.Where(m => m.Name == "Goat" && m.SummonedBy.Length == 0 && m.Level >= rules.LandPieceMinLevel)
            .OrderBy(m => m.Id).First();
        // the Almanac lists Map Pieces for the level 1 Red Fox and Crab: the level floor is 0 (every land monster)
        Assert.Equal(0, rules.LandPieceMinLevel);
        MonsterDefinition fox = data.Monsters.Values.Where(m => m.Scene == goat.Scene && m.Level <= 1 && m.SummonedBy.Length == 0).OrderBy(m => m.Id).First();
        double rate = rules.LandPieceDropPercent;
        try
        {
            rules.LandPieceDropPercent = 100;
            Assert.Contains(OnServer(s => s.RollLoot(fox)), d => rules.PieceItems.Contains(d.Item));
            // four of one kind in a find, and strong monsters give them more often (BBO live)
            Assert.Equal(4, Assert.Single(OnServer(s => s.RollLoot(goat)), d => rules.PieceItems.Contains(d.Item)).Amount);
            Assert.Equal((100.0, 4.4), (rules.LandPiecePercent(59), rules.LandPiecePercent(60)));
            double Of(string name) => rules.LandPiecePercent(data.Monsters.Values.First(m => m.Name == name && m.SummonedBy.Length == 0));
            Assert.All(new[] { "Bewitched Mummy", "Giant Arm Mummy", "Dry Mummy", "Stinky Mummy" }, name => Assert.Equal(2.0, Of(name)));
            Assert.All(new[] { "Black Spider", "Skeletal Knight", "Minotaur" }, name => Assert.Equal(4.4, Of(name)));
            Assert.Equal((100.0, 100.0), (Of("Skeleton Swordsman"), Of("Anubis")));
            Assert.All(rules.LandPieceKinds.SelectMany(k => k.Names), name => Assert.Contains(data.Monsters.Values, m => m.Name == name));
            // the silver BBO's captains found on these two
            (int, int) Silver(string name) => data.Monsters.Values.Where(m => m.Name == name && m.SummonedBy.Length == 0).Select(m => (m.Gold, m.GoldMax)).Distinct().Single();
            Assert.Equal(((3300, 4100), (3660, 4260)), (Silver("Skeleton Swordsman"), Silver("Anubis")));
            await GoAsync(hunter, goat.Scene);
            OnServer(s => { s.SetHp(s.MaxHp); return 0; });
            int kills = 0;
            for (int round = 0; round < 6 && !OnServer(s => s.Spoils.Values.Any(v => rules.PieceItems.Contains(v.Item))); round++)
            {
                Entity? target = hunter.World.Monsters.Where(m => m.Name == "Goat" && m.Int("Dead") == 0).OrderBy(m => m.Id).FirstOrDefault();
                if (target == null) { await Pump(hunter, 1000); continue; }
                await TeleportAsync(hunter, target.X + 1f, target.Z);
                bool Gone() => hunter.World.Find(target.Id) is not { } e || e.Int("Dead") != 0;
                for (int swing = 0; swing < 30 && !Gone(); swing++)
                {
                    OnServer(s => { s.SetHp(s.MaxHp); return 0; });
                    hunter.Attack(target.Id);
                    await hunter.PumpUntilAsync(Gone, TimeSpan.FromMilliseconds(800));
                }
                if (Gone()) kills++;
            }
            Assert.True(kills > 0, "no goat killed");
            var spoils = OnServer(s => s.Spoils.ToList());
            _output.WriteLine($"{kills} goat(s), spoils: {string.Join(", ", spoils.Select(p => $"{p.Key}={p.Value.Item}"))}");
            (int slot, (string piece, int amount)) = spoils.First(p => rules.PieceItems.Contains(p.Value.Item));
            int had = Pieces();
            int from = MessageCount;
            hunter.ClickItem(25, slot);
            Assert.Equal(4, amount);
            Assert.True(await hunter.PumpUntilAsync(() => Pieces() == had + 4, Wait), "the four pieces were not taken from the spoils window");
            Assert.True(await hunter.PumpUntilAsync(() => HeardSince(from, "[" + data.NameOf(piece) + "]"), Wait), "no [Gain] notice for the piece");
        }
        finally
        {
            rules.LandPieceDropPercent = rate;
        }

        // 2. a Wreckage Drifter in an offshore scene: it holds still, does not fight back, breaks up into 1-3 pieces
        int sea = 1026003;
        await GoAsync(hunter, sea, ship: true);
        SeaWorld world = SeaWorld.Of(_fixture.Server!.Context);
        SeaNpcState? wreck = null;
        Assert.True(await hunter.PumpUntilAsync(() => (wreck = OnServer(_ => world.InScene(sea).FirstOrDefault(x => SeaWorld.IsDrifter(x.Definition)
            && x.Definition.Loot == "IDName00000325" && !x.Dead))) != null, Wait), "no Wreckage Drifter afloat");
        Assert.Equal(rules.Drifters.Sum(d => d.PerScene), OnServer(_ => world.InScene(sea).Count(x => SeaWorld.IsDrifter(x.Definition))));
        Assert.True(await hunter.PumpUntilAsync(() => hunter.World.Find(wreck!.Definition.Id) != null, Wait), "the drifter is not shown");
        Assert.Equal("Wreckage Drifters", wreck!.Definition.Name);
        Assert.Equal(0, wreck.Definition.Cannons);
        (float wx, float wz) = wreck.Position;
        await TeleportAsync(hunter, wx + 30f, wz);
        int beforeWreck = Pieces();
        int fromWreck = MessageCount;
        OnServer(s => { s.DamageSeaNpc(wreck, 10); return 0; });
        Assert.Null(OnServer(_ => wreck.Target));
        OnServer(s => { s.DamageSeaNpc(wreck, wreck.Definition.Hull); return 0; });
        Assert.True(await hunter.PumpUntilAsync(() => HeardSince(fromWreck, "You break up the Wreckage Drifters"), Wait), "no break-up line");
        Assert.True(wreck.Dead);
        Assert.InRange(Pieces() - beforeWreck, 1, 3);
        Assert.True(await hunter.PumpUntilAsync(() => HeardSince(fromWreck, "You receive"), Wait), "no [Gain] notice for the drifter's pieces");

        // 3. the Treasure Hunter: too few, too poor, then 6 of one kind -> a level 1 map for 54,000
        string kind = rules.PieceItems.OrderByDescending(p => OnServer(s => s.Owned(p))).First();
        int index = rules.PieceItems.IndexOf(kind);
        int owned = OnServer(s => s.Owned(kind));
        // the rest of the six by GM: the rates are slow on purpose
        if (owned < 5) { hunter.Say($"/give {kind} {5 - owned}"); Assert.True(await hunter.PumpUntilAsync(() => OnServer(s => s.Owned(kind)) == 5, Wait), "pieces not given"); }
        NpcDefinition hunterNpc = data.Npcs[book.Npcs.Hunter];
        await GoAsync(hunter, hunterNpc.Scene);
        await TeleportAsync(hunter, hunterNpc.X + 1.5f, hunterNpc.Z);
        if (OnServer(s => s.Owned(kind)) < 6)
        {
            string few = await OptionAsync(hunter, hunterNpc.Id, ClientSession.TreasureHunterOption);
            Assert.DoesNotContain($"{ClientSession.FirstTreasureCombineOption + index}:", few);
            Assert.Contains("I need at least 6", await OptionAsync(hunter, hunterNpc.Id, ClientSession.FirstTreasureCombineOption + index));
            hunter.Say($"/give {kind} {6 - OnServer(s => s.Owned(kind))}");
            Assert.True(await hunter.PumpUntilAsync(() => OnServer(s => s.Owned(kind)) >= 6, Wait), "sixth piece not given");
        }
        int six = OnServer(s => s.Owned(kind));
        long price = rules.Cost(Math.Min(six, rules.MaxPieces));
        OnServer(s => { s.SetMoney((int)price - 1); return 0; });
        Assert.Contains("costs", await OptionAsync(hunter, hunterNpc.Id, ClientSession.FirstTreasureCombineOption + index));
        Assert.Equal(six, OnServer(s => s.Owned(kind)));
        OnServer(s => { s.SetMoney((int)price + 1000); return 0; });
        long earlier = OnServer(s => s.Money - s.MoneyWithoutAchievements()); // paid before the purse was set, so not in it
        string made = await OptionAsync(hunter, hunterNpc.Id, ClientSession.FirstTreasureCombineOption + index);
        _output.WriteLine("hunter: " + made);
        Assert.Contains("level 1", made);
        Assert.Equal(1000, OnServer(s => s.MoneyWithoutAchievements()) + earlier);
        TreasureMapRecord map = OnServer(s => s.TreasureMaps.Single());
        Assert.True(map.Authenticated);
        Assert.Equal(index, map.Material);
        // a level 1 map needs no reading
        NpcDefinition reader = book.Npcs.Authenticators.Select(id => data.Npcs.GetValueOrDefault(id)).First(n => n != null)!;
        await GoAsync(hunter, reader.Scene);
        await TeleportAsync(hunter, reader.X + 1.5f, reader.Z);
        Assert.Contains("need no reading", await OptionAsync(hunter, reader.Id, ClientSession.TreasureAuthenticateOption));
        Assert.Equal(1000, OnServer(s => s.MoneyWithoutAchievements()) + earlier);

        // 4. the map's own place, shown at once; Explore at the cross digs (an unguarded level 1 art treasure in a town)
        TreasureSpot spot = book.Spots.Values.Where(s => !s.Guarded && s.Treasure.Length > 0 && book.ByKey[s.Treasure].Level == 1 && book.ByKey[s.Treasure].Kind == "art"
            && book.ByKey[s.Treasure].Discovery != 0).OrderBy(s => s.Id).First();
        TreasureDefinition treasure = book.ByKey[spot.Treasure];
        OnServer(s => { s.TreasureMaps.Single().Spot = spot.Id; s.TreasureMaps.Single().Treasure = spot.Treasure; return 0; });
        int mapSlot = OnServer(s => s.Items.First(p => p.Value.Name == rules.MapItems[0]).Key);
        hunter.UseItem(ViewId.BagItems, mapSlot);
        Assert.True(await hunter.PumpUntilAsync(() => ScriptStarting($"TreasureMap 1 {index} {spot.Scene} ")?.EndsWith(" 1") == true, Wait), "the level 1 map does not show its place");
        await GoAsync(hunter, spot.Scene);
        await TeleportAsync(hunter, spot.X, spot.Z);
        string dug = await ExploreAsync(hunter);
        _output.WriteLine("dig: " + dug);
        Assert.Contains("Treasure!", dug);
        Assert.Equal(1, OnServer(s => s.Owned(treasure.Key)));
        Assert.Empty(OnServer(s => s.TreasureMaps.ToList()));
        NpcDefinition identifier = data.Npcs.Values.Where(ClientSession.IsIdentifier).OrderBy(n => n.Id).First();
        await GoAsync(hunter, identifier.Scene);
        await TeleportAsync(hunter, identifier.X + 1.5f, identifier.Z);
        (long money, int reputation) = OnServer(s => (s.MoneyWithoutAchievements(), s.Character.Reputation));
        hunter.Command("Authenticate");
        Assert.True(await hunter.PumpUntilAsync(() => OnServer(s => s.Owned(treasure.Key)) == 0, Wait), "treasure not authenticated");
        Assert.Equal(money + treasure.Silver, OnServer(s => s.MoneyWithoutAchievements()));
        Assert.Equal(reputation + treasure.Reputation, OnServer(s => s.Character.Reputation));

        // 5. the Magical Flute: monsters within 35 m walk up and fight; nothing farther comes
        await GoAsync(hunter, goat.Scene);
        hunter.Say($"/give {ClientSession.MagicalFlute} 1");
        Assert.True(await hunter.PumpUntilAsync(() => OnServer(s => s.Owned(ClientSession.MagicalFlute)) == 1, Wait), "no flute");
        World land = _fixture.Server!.Context.World;
        MonsterDefinition lured = data.Monsters.Values.Where(m => m.Scene == goat.Scene && m.SummonedBy.Length == 0 && !OnServer(_ => land.Monster(m).Dead))
            .OrderBy(m => m.Id).First();
        await TeleportAsync(hunter, OnServer(_ => land.Monster(lured).X) + 20f, OnServer(_ => land.Monster(lured).Z));
        OnServer(s => { s.SetHp(s.MaxHp); return 0; });
        int fluteSlot = OnServer(s => s.Items.First(p => p.Value.Name == ClientSession.MagicalFlute).Key);
        int fromFlute = MessageCount;
        hunter.UseItem(ViewId.BagItems, fluteSlot);
        Assert.True(await hunter.PumpUntilAsync(() => HeardSince(fromFlute, "Magical Flute"), Wait), "no flute line");
        Assert.True(OnServer(s => land.Monster(lured).Target == s), "the monster 20 m away did not come");
        Assert.All(data.Monsters.Values.Where(m => m.Scene == goat.Scene && OnServer(_ => land.Monster(m).Target) != null),
            m => Assert.True(OnServer(s => MathF.Sqrt(MathF.Pow(land.Monster(m).X - s.Mover!.Now().X, 2) + MathF.Pow(land.Monster(m).Z - s.Mover!.Now().Z, 2))) < 3f));
        Assert.Equal(1, OnServer(s => s.Owned(ClientSession.MagicalFlute)));
        int fromAgain = MessageCount;
        hunter.UseItem(ViewId.BagItems, fluteSlot);
        Assert.True(await hunter.PumpUntilAsync(() => HeardSince(fromAgain, "cooling down"), Wait), "the flute did not cool down");
    }
}
