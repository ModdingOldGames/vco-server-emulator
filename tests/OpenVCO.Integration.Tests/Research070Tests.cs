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

/// <summary>
/// The 0.70 research import (data/game/research-070 -> generated research070.json; docs/content-sources.md "0.70 research
/// import"): a few tests per section A-I for the rules that replaced the server's own numbers.
/// </summary>
[Collection("server")]
public sealed class Research070Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<ScriptMessage>> _scripts = new();
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public Research070Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        var scripts = new List<ScriptMessage>();
        var notices = new List<string>();
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message); };
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _scripts[client] = scripts;
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private ClientSession Session(GameClient client) => Find(client.Options.Account)!;

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Session(client));
    }

    private bool Got(GameClient client, Func<ScriptMessage, bool> match)
    {
        lock (_scripts[client]) return _scripts[client].Any(match);
    }

    private Task<bool> GetAsync(GameClient client, string text) => client.PumpUntilAsync(() => Got(client, m => m.Text == text), Wait);

    private void Forget(GameClient client)
    {
        lock (_scripts[client]) _scripts[client].Clear();
        lock (_notices[client]) _notices[client].Clear();
    }

    private async Task<bool> HearAsync(GameClient client, string fragment)
        => await client.PumpUntilAsync(() => { lock (_notices[client]) return _notices[client].Any(t => t.Contains(fragment, StringComparison.OrdinalIgnoreCase)); }, Wait);

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static TextRow? Row(GameClient client, int table, string key) => client.World.TextTables.Rows(table, 0).FirstOrDefault(r => r.Key == key);

    
    private Research070Rules Research => Context.Data.Research070;

    // ---------------------------------------------------------------- A) patch deltas

    [Client070InstallFact]
    public async Task A_the_0_70_skill_cap_is_120_and_the_ticket_prices_follow_the_2008_2009_patches()
    {
        Assert.Equal(120, Research.Patches.SkillCap);
        Assert.Equal(250, Research.Patches.CannonHitCap);
        Assert.Contains("research secA_patches_2007_2009", Research.Patches.Source);
        Assert.Equal(7_500_000, Context.Data.PriceOf("Prop00017"));
        Assert.Equal(17_500_000, Context.Data.PriceOf("Prop00251"));
        using GameClient client = await JoinAsync("r70cap");
        Assert.Equal(120, OnServer(client, s => { s.Character.AdvancedSkills.Add("SKILL_SWORD"); return s.SkillCap("SKILL_SWORD"); }));
    }

    // ---------------------------------------------------------------- B) professions and route points

    [ClientInstallFact]
    public void B_route_points_come_from_the_profession_level()
    {
        Assert.Equal(5, Research.Professions.Count);
        ProfessionRule officer = Research.Profession(1)!, guardian = Research.Profession(2)!, pirate = Research.Profession(3)!;
        Assert.Equal((20, 35, 5), (officer.Points("Land", 120), officer.Points("Sea", 120), officer.Points("Make", 120)));
        Assert.Equal((35, 20, 5), (guardian.Points("Land", 120), guardian.Points("Sea", 120), guardian.Points("Make", 120)));
        Assert.Equal((28, 28, 5), (pirate.Points("Land", 120), pirate.Points("Sea", 120), pirate.Points("Make", 120)));
        // Worked examples of the report: Make(15) = 0, Make(30) = 1, Make(60) = 2; Officer Sea(15) = 0, Sea(18) = 1.
        Assert.Equal((0, 1, 2), (officer.Points("Make", 15), officer.Points("Make", 30), officer.Points("Make", 60)));
        Assert.Equal((0, 1), (officer.Points("Sea", 15), officer.Points("Sea", 18)));
        Assert.Equal((10, 5), (officer.HpPerLevel, officer.SpPerLevel));
        Assert.Equal([30, 60, 90, 120], pirate.FreeResetLevels);
    }

    [Client070InstallFact]
    public async Task B_a_chosen_profession_gives_its_points_and_hp_by_level()
    {
        using GameClient client = await JoinAsync("r70prof");
        (int before, int after, int sea, int land) = OnServer(client, s =>
        {
            Research070Helpers.SetSkill(Context, s, "SKILL_SEABATTLE", 120);
            Research070Helpers.SetVocation(Context, s, 120);
            s.SelectWork(2);
            int guardianHp = s.MaxHp;
            s.Character.WorkRoute = 0; // the test compares two routes; a player chooses once
            s.SelectWork(1);
            return (guardianHp, s.MaxHp, s.WorkPoints("Sea"), s.WorkPoints("Land"));
        });
        Assert.Equal(before, after);
        Assert.Equal((35, 20), (sea, land));
        int noRoute = OnServer(client, s => { s.Character.WorkRoute = 0; return s.WorkPointsEarned("Sea"); });
        Assert.Equal(0, noRoute);
    }

    [Client070InstallFact]
    public void B_the_research_stunt_trees_agree_with_the_client_tooltips()
    {
        var both = Research.Stunts.Where(r => r.MaxLevel > 0 && WorkStuntCatalog.Find(r.Key) != null).ToList();
        Assert.True(both.Count > 50, $"only {both.Count} research stunts known to the catalogue");
        var differ = both.Where(r => WorkStuntCatalog.Find(r.Key)!.MaxLevel != r.MaxLevel).Select(r => $"{r.Key} {r.MaxLevel}/{WorkStuntCatalog.Find(r.Key)!.MaxLevel}").ToList();
        _output.WriteLine($"{both.Count} stunts, {differ.Count} differ: " + string.Join(", ", differ));
        Assert.True(differ.Count * 10 <= both.Count, "more than a tenth of the highest levels differ: " + string.Join(", ", differ));
    }

    // ---------------------------------------------------------------- C) instances and bosses

    [Client070InstallFact]
    public void C_floor_bosses_carry_the_research_hp_and_their_adds_sleep_until_summoned()
    {
        MonsterDefinition Boss(string key) => Context.Data.Monsters.Values.Single(m => m.Boss == key);
        // the research HP (300,000 / 310,000 / 790,000 / 1,000,000) at the floors' MonsterHpPercent 50 (30984c4, owner
        // decision 2026-12-21: BBO swing pace, docs/research/bbo-deep/land.md)
        Assert.Equal(150_000, Boss("hurricane-1f").Hp);
        Assert.Equal(155_000, Boss("hurricane-2f").Hp);
        Assert.Equal(395_000, Boss("maya-1f").Hp);
        Assert.Equal(500_000, Boss("maya-2f").Hp);
        Assert.Equal(4000, Research.Boss("hurricane-3f")!.ExecuteBelowHp);
        Assert.Equal((40, 15), (Research.Boss("maya-2f")!.SleepSeconds, Research.Boss("maya-2f")!.SilenceSeconds));
        // Only one Cliff Valley Guardian a copy (4 runs per Key to grave), one Hound beside Catalina and Peter Hoiin.
        Assert.Single(Context.Data.Monsters.Values, m => m.Scene == 1601022 && m.Name == Context.Data.NameOf("IDNAME_FightNpc04054"));
        Assert.Single(Context.Data.Monsters.Values, m => m.Scene == 1601024 && m.Name == Context.Data.NameOf("IDNAME_FightNpc04086"));

        MonsterDefinition lens = Boss("hurricane-2f");
        List<MonsterDefinition> lizards = Context.Data.Monsters.Values.Where(m => m.SummonedBy == "hurricane-2f").ToList();
        Assert.Equal(10, lizards.Count);
        const int copy = 987_001;
        lock (World.Sync)
        {
            try
            {
                Assert.All(lizards, l => Assert.True(World.Monster(l, copy).Dead));
                // 6 a wave since 2026-12-28 (bounty refit, owner decision "the middle way"); the next wave wakes those that still lie
                Assert.Equal(6, World.Summon(lens, Research.Boss("hurricane-2f")!, copy, null));
                Assert.Equal(6, lizards.Count(l => !World.Monster(l, copy).Dead));
                Assert.Equal(4, World.Summon(lens, Research.Boss("hurricane-2f")!, copy, null));
                Assert.Equal(0, World.Summon(lens, Research.Boss("hurricane-2f")!, copy, null));
                // Dante's skeleton is his second phase: it rises where he falls with the research's 650,000 HP at the floor's
                // MonsterHpPercent 50: 325,000.
                MonsterDefinition dante = Boss("hurricane-4f");
                MonsterDefinition skeleton = Context.Data.Monsters.Values.Single(m => m.SummonedBy == "hurricane-4f");
                Assert.Equal(325_000, skeleton.Hp);
                Assert.True(World.Monster(skeleton, copy).Dead);
                Assert.Equal(1, World.Summon(dante, Research.Boss("hurricane-4f")!, copy, null));
                Assert.Equal(325_000, World.Monster(skeleton, copy).Hp);
            }
            finally
            {
                World.ForgetCopy(copy);
            }
        }
    }

    [Client070InstallFact]
    public async Task C_four_guardian_hearts_make_a_grave_key_and_the_first_6f_chest_is_free()
    {
        Assert.Equal(("Prop00251", 5), (Context.Data.Research070.Instances.Single(i => i.Key == "maya").EntryItem, Context.Data.Research070.Instances.Single(i => i.Key == "maya").TeamMax));
        using GameClient client = await JoinAsync("r70keys");
        Assert.Contains("Bring me 4", OnServer(client, s => s.ExchangeGuardianHearts()));
        OnServer(client, s => s.GiveItem("propDJ3133", 4));
        Assert.Contains("Key to grave", OnServer(client, s => s.ExchangeGuardianHearts()));
        Assert.Equal((0, 1), OnServer(client, s => (s.OwnedAnywhereOf("propDJ3133"), s.OwnedAnywhereOf("Prop00018"))));

        client.Say("/go 1601025");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1601025, Wait), "not on 6F");
        var chests = Context.Data.Npcs.Values.Where(n => n.Scene == 1601025 && n.Extra.Any(o => o.Option == 607)).ToArray();
        Assert.Equal(5, chests.Length);
        Assert.All(chests, chest => Assert.Equal(4000223, chest.Model));
        Assert.Equal(4, chests.Count(chest => chest.Y > 19));
        int entrance = chests.Single(n => n.Name == "Treasure Chest (entrance)").Id;
        int platform = Context.Data.Npcs.Values.First(n => n.Scene == 1601025 && n.Name == "Treasure Chest 1").Id;
        Assert.Contains("locked", OnServer(client, s => s.OpenTreasureChest(platform)));
        Assert.Contains("Key to Treasure Chest", OnServer(client, s => s.OpenTreasureChest(entrance)));
        Assert.Contains("empty", OnServer(client, s => s.OpenTreasureChest(entrance)));
        Assert.Equal(1, OnServer(client, s => s.OwnedAnywhereOf("Prop00021")));
        Assert.Contains("no chest", OnServer(client, s => s.OpenTreasureChest(-999)));
        for (int i = 1; i <= 4; i++)
        {
            int id = Context.Data.Npcs.Values.Single(n => n.Scene == 1601025 && n.Name == $"Treasure Chest {i}").Id;
            Assert.Contains(i == 4 ? "last treasure" : $"Chest {i + 1}", OnServer(client, s => s.OpenTreasureChest(id)));
            Assert.Contains("empty", OnServer(client, s => s.OpenTreasureChest(id)));
        }
        Assert.Equal(0, OnServer(client, s => s.OwnedAnywhereOf("Prop00021")));
        OnServer(client, s =>
        {
            var dir = InstanceDirectory.Of(Context);
            var boss = Context.Data.Monsters.Values.Single(m => m.Scene == 1601025 && m.Name == "Harold VII");
            int vault = s.Copy;
            Assert.True(Context.World.Monster(boss, vault).Dead);
            s.Travel(1601002);
            var messenger = Context.Data.Npcs.Values.Single(n => n.Scene == 1601002 && n.Name == "Hell Messenger");
            s.Talk(messenger);
            s.HandleContent070Option(messenger.Id, ClientSession.PirateLairOption);
            Assert.Equal(1601002, s.Scene);
            s.Character.LearnedSkills["SKILL_HAND"] = 100;
            foreach (var skill in s.Character.Skills)
                if (skill.Id == Context.Data.Creation.Skills.IndexOf("SKILL_HAND")) skill.Level = 100;
            s.HandleContent070Option(messenger.Id, ClientSession.PirateLairOption);
            Assert.True(dir.IsLair(s.Copy));
            Assert.NotEqual(vault, s.Copy);
            Assert.False(Context.World.Monster(boss, s.Copy).Dead);
            Assert.Contains("no chest", s.OpenTreasureChest(entrance));
            return true;
        });
    }

    // ---------------------------------------------------------------- D) colonies

    [Client070InstallFact]
    public void D_the_32_talents_have_their_true_highest_levels_and_prerequisites()
    {
        ColonyDirectory colonies = ColonyDirectory.Of(Context);
        Assert.Equal(32, Research.ColonyTalents.Count);
        Assert.Equal(32, ColonyDirectory.RouteItems.Sum(r => r.Length));
        Assert.Equal(4, colonies.ItemMax(0, 0));   // Blueprint R&D (Invention Drawing)
        Assert.Equal(1, colonies.ItemMax(0, 1));   // Advanced R&D
        Assert.Equal(2, colonies.ItemMax(1, 2));   // Reduced Tax
        Assert.Equal(5, colonies.ItemMax(2, 0));   // Ore Market
        Assert.Equal(4, colonies.ItemMax(3, 1));   // Cannon Ball Expert
        var colony = new ColonyRecord { Guild = "r70nobody", Name = "Prereq Isle" };
        Assert.Contains("needs", colonies.PrerequisiteRefusal(colony, 1, 2)); // Reduced Tax needs Professional Supply of Goods 3
        colony.DevRoutes[1] = [1, 3, 0, 0, 0];
        Assert.Equal("", colonies.PrerequisiteRefusal(colony, 1, 2));
        Assert.Equal([3, 6], Research.Colony.TaxDecreasePercent);
    }

    [Client070InstallFact]
    public void D_colonies_vanish_by_the_two_48_hour_rules()
    {
        ColonyDirectory colonies = ColonyDirectory.Of(Context);
        long now = GameClock.UnixSeconds;
        var late = new ColonyRecord { Guild = "r70late", Name = "Late Isle", Level = 0, FoundedAt = now - 49 * 3600, LevelledAt = now - 49 * 3600 };
        var broke = new ColonyRecord { Guild = "r70broke", Name = "Broke Isle", Level = 2, Fund = 0, FoundedAt = now - 60 * 3600, LevelledAt = now - 50 * 3600 };
        var rich = new ColonyRecord { Guild = "r70rich", Name = "Rich Isle", Level = 1, Fund = 1_000_000, FoundedAt = now - 10 * 3600, LevelledAt = now - 3 * 3600 - 60 };
        lock (World.Sync)
        {
            try
            {
                colonies.Add(late);
                colonies.Add(broke);
                colonies.Add(rich);
                colonies.TickUpkeep();
                Assert.Null(colonies.Find("Late Isle"));
                Assert.Null(colonies.Find("Broke Isle"));
                Assert.NotNull(colonies.Find("Rich Isle"));
                Assert.Equal(1_000_000 - 3 * Research.Colony.HourlyUpkeepPerLevel, rich.Fund);
            }
            finally
            {
                foreach (ColonyRecord c in new[] { late, broke, rich })
                    if (colonies.Find(c.Name) is { } left) colonies.Remove(left);
            }
        }
    }

    // ---------------------------------------------------------------- E) arenas

    [ClientInstallFact]
    public void E_honor_cups_meet_on_thursday_and_sunday_and_defeats_cost_nothing()
    {
        ArenaDirectory arenas = ArenaDirectory.Of(Context);
        var from = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Local); // a Saturday
        DateTime land = DateTimeOffset.FromUnixTimeSeconds(arenas.NextHonorCup(false, from)).LocalDateTime;
        DateTime sea = DateTimeOffset.FromUnixTimeSeconds(arenas.NextHonorCup(true, from)).LocalDateTime;
        Assert.Equal((DayOfWeek.Thursday, 19), (land.DayOfWeek, land.Hour));
        Assert.Equal((DayOfWeek.Sunday, 14), (sea.DayOfWeek, sea.Hour));
        Assert.Equal(0, ArenaDirectory.LosePoints);
        Assert.Equal((100, 5_000_000L, 3, 60, 300), (Research.Arenas.Honor.MinLevel, Research.Arenas.Honor.Fee, Research.Arenas.Honor.Rounds, Research.Arenas.Honor.PrepSeconds, Research.Arenas.Honor.RoundSeconds));
        Assert.Equal([1, 2, 5], Research.Arenas.Glory.TeamSizes);
        Assert.Equal("European War God", Research.Arenas.Roman.Title);
    }

    [Client070InstallFact]
    public async Task E_a_solo_match_is_best_of_three_and_a_time_out_goes_to_the_higher_damage()
    {
        using GameClient a = await JoinAsync("r70arenaa");
        using GameClient b = await JoinAsync("r70arenab");
        ArenaDirectory arenas = ArenaDirectory.Of(Context);
        try
        {
            ArenaDirectory.SoloRounds = 3;
            lock (World.Sync)
            {
                arenas.Join(Session(a), false);
                arenas.Join(Session(b), false);
            }
            Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == ArenaDirectory.LandArena, Wait), "A not in the arena");
            Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == ArenaDirectory.LandArena && OnServer(b, s => arenas.Opponents(Session(a), s)), Wait), "no match");
            lock (World.Sync)
            {
                ArenaDirectory.ArenaMatch match = arenas.MatchOf(Session(a))!;
                long fightFrom = match.FightFrom;
                match.FightFrom = GameClock.TickCount64 + 60_000;
                Assert.False(arenas.Opponents(Session(a), Session(b)), "blows count during the preparation");
                match.FightFrom = fightFrom;
                arenas.Damage(Session(a), Session(b), 500);
                arenas.Damage(Session(b), Session(a), 200);
                match.EndsAt = 0;
                arenas.Tick();
                Assert.False(match.Over, "a time-out round ended the best of three");
                bool aFirst = match.FirstSide.Contains(Session(a));
                Assert.Equal((1, 0, 2), (aFirst ? match.RoundsA : match.RoundsB, aFirst ? match.RoundsB : match.RoundsA, match.Round));
                Assert.True(arenas.KnockOut(Session(a), Session(b)));
                Assert.True(match.Over, "two round wins did not end the match");
                Assert.Equal((ArenaDirectory.WinPoints, 0), (Session(a).Character.ArenaPoints, Session(b).Character.ArenaPoints));
            }
        }
        finally
        {
            ArenaDirectory.SoloRounds = 1;
        }
    }

    /// <summary>The loser of a sea round began the next one with torn sails and nobody fit to man a gun.</summary>
    [Client070InstallFact]
    public async Task E_a_new_round_at_sea_begins_with_whole_ships_and_fit_crews()
    {
        using GameClient a = await JoinAsync("r70seaa");
        using GameClient b = await JoinAsync("r70seab");
        ArenaDirectory arenas = ArenaDirectory.Of(Context);
        try
        {
            ArenaDirectory.SoloRounds = 3;
            lock (World.Sync)
            {
                arenas.Join(Session(a), true);
                arenas.Join(Session(b), true);
            }
            Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == ArenaDirectory.SeaArena && OnServer(b, s => s.AtSea && arenas.Opponents(Session(a), s)), Wait), "no match at sea");
            lock (World.Sync)
            {
                ClientSession loser = Session(b);
                int crew = loser.Character.Sailors + loser.Character.SailorsWounded;
                Assert.True(crew > 0, "a ship without a crew shows nothing");
                loser.SetShipHull(1);
                loser.SetShipSail(1);
                loser.SetSailors(0, crew);
                Assert.True(arenas.KnockOut(Session(a), loser));
                Assert.Equal(2, arenas.MatchOf(loser)!.Round);
                Assert.Equal((loser.ShipHullMax, loser.FleetSailMax, crew, 0), (loser.ShipHull, loser.ShipSail, loser.Character.Sailors, loser.Character.SailorsWounded));
                arenas.Leave(loser);
            }
        }
        finally
        {
            ArenaDirectory.SoloRounds = 1;
        }
    }

    /// <summary>Ships started 12 (sides) and 2 (own ships) apart, so the hulls lay in each other.</summary>
    [Client070InstallFact]
    public void E_no_hull_touches_another_at_the_start_of_a_sea_match()
    {
        ShipHulls hulls = SeaWorld.Of(Context).Hulls;
        using var sizes = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", ShipHulls.File)));
        List<ShipHull> all = sizes.RootElement.GetProperty("Hulls").EnumerateObject().Select(ship => hulls.Of(int.Parse(ship.Name))).OfType<ShipHull>().ToList();
        Assert.True(all.Count > 20, $"only {all.Count} hulls");
        var spawn = Context.Data.Scenes.SpawnPoint(ArenaDirectory.SeaArena);
        const int count = 5, east = 900, west = 2700;
        var places = new[] { -1, 1 }.SelectMany(side => Enumerable.Range(0, count).Select(i => (Side: side, At: ArenaDirectory.SeaStart(spawn.X, spawn.Z, side, i, count)))).ToList();
        Assert.Equal(spawn.X, places.Average(p => p.At.X), 0.1f);
        Assert.Equal(spawn.Z, places.Average(p => p.At.Z), 0.1f);
        foreach (var (a, b) in places.SelectMany((a, i) => places.Skip(i + 1).Select(b => (a, b))))
            foreach (ShipHull one in all)
                foreach (ShipHull two in all)
                    Assert.True(ShipHulls.Clearance(one, a.At.X, a.At.Z, a.Side < 0 ? east : west, two, b.At.X, b.At.Z, b.Side < 0 ? east : west) > 0f,
                        $"{one} at {a} touches {two} at {b}");
    }

    /// <summary>The visitors' way out lies 10 units from the start: sailing over it asked for the dock and led out of the match.</summary>
    [Client070InstallFact]
    public async Task E_the_way_out_of_the_sea_arena_is_shut_during_a_match()
    {
        using GameClient a = await JoinAsync("r70shuta");
        using GameClient b = await JoinAsync("r70shutb");
        ArenaDirectory arenas = ArenaDirectory.Of(Context);
        lock (World.Sync)
        {
            arenas.Join(Session(a), true);
            arenas.Join(Session(b), true);
        }
        Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == ArenaDirectory.SeaArena && OnServer(b, s => s.AtSea && arenas.MatchOf(s) != null), Wait), "no match at sea");
        SceneLink way = SceneLinks.Load(Context.Settings).InScene(ArenaDirectory.SeaArena).Single(link => !link.Sail);
        lock (World.Sync)
        {
            ClientSession one = Session(a), two = Session(b);
            (float ax, float az) = one.Mover!.Now();
            (float bx, float bz) = two.Mover!.Now();
            Assert.Equal(ArenaDirectory.SeaStartApart, Math.Abs(ax - bx), 1f);
            Assert.Equal(az, bz, 1f);
            Assert.Equal(1800, Math.Abs(one.Mover.HeadingNow() - two.Mover.HeadingNow()));
            one.TeleportTo(way.X, way.Z);
            Assert.Null(one.ShortWay(toPort: true));
            Assert.False(one.TakeShortWay(toPort: true));
        }
        await a.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3)); // the once-a-second look at the exits
        Assert.DoesNotContain(_scripts[a], message => message.ToString()!.Contains("ShowShortWay"));
        Assert.Null(a.World.Find(way.Id));
        lock (World.Sync)
        {
            Assert.NotNull(arenas.MatchOf(Session(a)));
            Assert.Equal(ArenaDirectory.SeaArena, Session(a).Scene);
            arenas.Leave(Session(a));
        }
    }

    // ---------------------------------------------------------------- F) fleets, sailor bar, buffs

    [ClientInstallFact]
    public async Task F_fleets_are_founded_in_a_guild_hold_20_and_disband_after_three_unpaid_days()
    {
        using GameClient a = await JoinAsync("r70fleet");
        Assert.Equal(20, Systems070Directory.Of(Context).FleetLimit);
        a.Command("AskFleetOpen Lonely");
        Assert.True(await HearAsync(a, "inside a guild"), "a fleet without a guild");
        OnServer(a, s => Research070Helpers.FoundGuild(Context, s, "R70Guild").Name);
        long money = OnServer(a, s => (long)s.Money);
        await a.PayAsync(() => a.Command("AskFleetOpen Gannets"));
        Assert.True(await HearAsync(a, "open the fleet Gannets"), "fleet not opened");
        Systems070Directory systems = Systems070Directory.Of(Context);
        lock (World.Sync)
        {
            FleetGroup fleet = systems.Fleet("Gannets")!;
            Assert.Equal((100_000L, "R70Guild"), (fleet.Fund, fleet.Guild));
            Assert.Equal(money - 100_000, Session(a).Money);
            fleet.Fund = 15_000;
            DateTime evening = DateTime.Today.AddHours(21);
            systems.TickFleets(evening.AddDays(1));
            Assert.Equal((5_000L, 0), (fleet.Fund, fleet.UnpaidDays));
            systems.TickFleets(evening.AddDays(2));
            systems.TickFleets(evening.AddDays(3));
            Assert.NotNull(systems.Fleet("Gannets"));
            List<FleetGroup> gone = systems.TickFleets(evening.AddDays(4));
            Assert.Contains(gone, f => f.Name == "Gannets");
            Assert.Null(systems.Fleet("Gannets"));
        }
    }

    [ClientInstallFact]
    public async Task F_the_quiz_wants_level_20_the_boats_carry_the_client_names_and_same_line_buffs_replace()
    {
        using GameClient client = await JoinAsync("r70bar");
        Assert.Contains("level 20", OnServer(client, s => s.QuizQuestion()));
        List<string> names = Research.SailorBar.BoatNames;
        Assert.Equal(8, names.Count);
        Assert.Equal("The Swiftness", names[0]);
        lock (World.Sync)
        {
            BoatRaceDirectory race = BoatRaceDirectory.Of(Context);
            while (race.State != BoatRaceDirectory.Phase.Betting) race.Tick();
            if (Context.Data.Strings.ContainsKey("SHIP_NAME_1")) Assert.Equal(names, race.Boats.Select(b => b.Name).ToList());
        }
        if (Context.Data.Buffs.Find("BF2075") is { } rank3 && Context.Data.Buffs.Find("BF2073") != null && Context.Data.Buffs.Find("BF2077") != null)
        {
            Assert.Contains("Rank 3", rank3.Title);
            Assert.True(OnServer(client, s => s.ApplyBuff("BF2075")));
            Assert.False(OnServer(client, s => s.ApplyBuff("BF2073")), "a weaker rank of the same line applied");
            Assert.True(OnServer(client, s => s.ApplyBuff("BF2077")));
            Assert.Equal((false, true), OnServer(client, s => (s.HasBuff("BF2075"), s.HasBuff("BF2077"))));
            Assert.Equal(30, Context.Data.Buffs.Find("BF2077")!.Seconds); // "Lasts 30 sec." (research secF buffs; was the 300 s default)
        }
    }

    // ---------------------------------------------------------------- G, H, I) New World, events, spawn spots

    [Client070InstallFact]
    public void G_H_ships_2011061_2011070_and_the_2008_2009_events_are_imported()
    {
        Assert.Contains(Research.Ships, s => s.Model == 2011061 && s.Tier == 11 && s.Code == "CM0404");
        Assert.Contains(Research.Ships, s => s.Model == 2011068 && s.Crew == 840 && s.Cannons == 54);
        Assert.Equal(7, Research.Events.Count);
        Assert.Contains(VoyageCentury.Core.Commands.Commands.EventCommands.Running(Research, 12), e => e.Name.Contains("Christmas"));
        Assert.Contains(VoyageCentury.Core.Commands.Commands.EventCommands.Running(Research, 5), e => e.Name.Contains("May Day"));
        Assert.All(Research.Events, e => Assert.Contains("research secH_events_2008_2009", e.Source));
    }

    [Client070InstallFact]
    public void I_bosses_stand_at_their_documented_minimap_spots_when_the_ground_allows()
    {
        MonsterDefinition rowan = Context.Data.Monsters.Values.Single(m => m.Boss == "hurricane-1f");
        MonsterDefinition lens = Context.Data.Monsters.Values.Single(m => m.Boss == "hurricane-2f");
        // The documented spot is kept unless the server's open-ground check moves the boss off blocked ground (a few metres).
        Assert.True(MathF.Abs(rowan.X - -12f) < 20f && MathF.Abs(rowan.Z - 34f) < 20f, $"Rowan at {rowan.X},{rowan.Z}");
        Assert.True(MathF.Abs(lens.X - 18f) < 20f && MathF.Abs(lens.Z - -42f) < 20f, $"Lens at {lens.X},{lens.Z}");
        // The dormant lizards wait beside their boss.
        Assert.All(Context.Data.Monsters.Values.Where(m => m.SummonedBy == "hurricane-2f"), l => Assert.True(MathF.Abs(l.X - lens.X) < 20f && MathF.Abs(l.Z - lens.Z) < 20f));
    }
}
