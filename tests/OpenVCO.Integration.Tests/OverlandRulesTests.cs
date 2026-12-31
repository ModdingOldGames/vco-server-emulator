using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The rules of the overland expeditions that need no server: how a run is drawn, what a check's chance is, what a pack must have.</summary>
public sealed class OverlandRulesTests
{
    /// <summary>A country as every city must have one: 4 fights and 8 others of its own, 4 shared ones, 2 camps, 2 last stops.</summary>
    internal static OverlandTrip Country()
    {
        var trip = new OverlandTrip { Key = "test", Name = "Test", Level = 10 };
        void Add(string key, string kind, bool shared = false) => trip.Stops.Add(new OverlandStop { Key = key, Kind = kind, Shared = shared, Landform = "form" + trip.Stops.Count % 12, Hearsay = "?" });
        for (int i = 1; i <= 4; i++) Add("fight" + i, "fight");
        for (int i = 1; i <= 4; i++) Add("people" + i, "people");
        Add("find1", "find"); Add("find2", "find"); Add("riddle1", "riddle"); Add("rest1", "rest");
        Add("sharedfight", "fight", true); Add("sharedpeople", "people", true); Add("sharedfind", "find", true); Add("sharedrest", "rest", true);
        Add("camp1", "camp"); Add("camp2", "camp"); Add("last1", "last"); Add("last2", "last");
        return trip;
    }

    [Theory]
    [InlineData(5, 4, 1, 0)]
    [InlineData(10, 8, 2, 1)]
    [InlineData(15, 12, 3, 2)]
    public void A_run_never_repeats_and_keeps_its_rhythm_whatever_the_captain_chooses(int length, int encounters, int sharedMost, int camps)
    {
        OverlandTrip trip = Country();
        for (int seed = 1; seed <= 400; seed++)
        {
            var choice = new Random(seed);
            var last = new List<List<string>>();
            // three runs one after another: the last two weigh on the third
            for (int run = 0; run < 3; run++)
            {
                List<string> recent = last.Take(2).SelectMany(r => r).ToList();
                var met = new List<string>();
                var all = new List<OverlandStop>();
                for (int stop = 1; stop <= length; stop++)
                {
                    List<OverlandStop> ways = OverlandDraw.Ways(trip, length, stop, seed * 10 + run, met, recent, _ => true);
                    Assert.InRange(ways.Count, 1, 2);
                    Assert.Equal(ways.Select(w => w.Key), OverlandDraw.Ways(trip, length, stop, seed * 10 + run, met, recent, _ => true).Select(w => w.Key));
                    Assert.True(ways.Count(w => w.Shared) <= 1);
                    OverlandStop way = ways[choice.Next(ways.Count)];
                    all.Add(way);
                    if (way.Kind is not ("camp" or "last")) met.Add(way.Key);
                }
                Assert.Equal(encounters, met.Count);
                Assert.Equal(met.Count, met.Distinct().Count());
                Assert.True(met.Count(k => trip.Stop(k)!.Shared) <= sharedMost);
                Assert.Equal(camps, all.Count(s => s.Kind == "camp"));
                Assert.Equal("last", all[^1].Kind);
                Assert.True(OverlandDraw.Allowed(string.Concat(met.Select(k => trip.Stop(k)!.IsFight ? 'F' : '-')), encounters));
                foreach (List<string> block in met.Chunk(4).Select(c => c.ToList())) Assert.InRange(block.Count(k => trip.Stop(k)!.IsFight), 1, 2);
                if (last.Count > 0) Assert.NotEqual(last[0][^1], all[^1].Key);
                last.Insert(0, [.. met, all[^1].Key]);
            }
        }
    }

    /// <summary>A wish that two stops stay apart is kept wherever there is a choice, and no journey ever gets shorter through it, not even when everything quarrels with everything.</summary>
    [Theory]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(15)]
    public void Stops_that_should_stay_apart_do_and_no_journey_gets_shorter_through_it(int length)
    {
        OverlandTrip some = Country(), hopeless = Country();
        (OverlandStop fight, OverlandStop serious, OverlandStop last) = (some.Stop("fight1")!, some.Stop("people1")!, some.Stop("last1")!);
        fight.NotWith = ["last1"];
        serious.NotNextTo = ["merry", "fight2"];
        some.Stop("find1")!.Mood = some.Stop("rest1")!.Mood = "merry";
        foreach (OverlandStop stop in hopeless.Stops)
            (stop.NotWith, stop.NotNextTo, stop.Mood) = ([.. hopeless.Stops.Where(s => s != stop).Select(s => s.Key)], ["merry"], "merry");
        int runs = 0, together = 0, beside = 0;
        foreach (OverlandTrip trip in new[] { some, hopeless })
            for (int seed = 1; seed <= 400; seed++)
            {
                var choice = new Random(seed);
                List<string> met = [], recent = [], all = [];
                for (int run = 0; run < 2; run++, recent = [.. all], met = [], all = [])
                    for (int stop = 1; stop <= length; stop++)
                    {
                        List<OverlandStop> ways = OverlandDraw.Ways(trip, length, stop, seed * 10 + run, met, recent, _ => true);
                        Assert.InRange(ways.Count, 1, 2);
                        Assert.Contains(ways, w => w.Need == null);
                        OverlandStop way = ways[choice.Next(ways.Count)];
                        all.Add(way.Key);
                        if (way.Kind is not ("camp" or "last")) met.Add(way.Key);
                        if (stop < length || trip != some) continue;
                        runs++;
                        if (all.Contains(fight.Key) && all.Contains(last.Key)) together++;
                        if (all.Zip(all.Skip(1)).Any(pair => OverlandDraw.Quarrel(trip.Stop(pair.First)!, trip.Stop(pair.Second)!))) beside++;
                    }
            }
        Assert.True(together == 0 && beside * 100 <= runs * (length == 15 ? 1 : 0), $"{length} stops: together in {together}, beside each other in {beside} of {runs}");
    }

    [Fact]
    public void Every_encounter_comes_up_and_a_run_of_five_has_mostly_two_ways()
    {
        OverlandTrip trip = Country();
        var seen = new HashSet<string>();
        int two = 0, all = 0;
        for (int seed = 1; seed <= 500; seed++)
        {
            var met = new List<string>();
            for (int stop = 1; stop <= 5; stop++)
            {
                List<OverlandStop> ways = OverlandDraw.Ways(trip, 5, stop, seed, met, [], _ => true);
                seen.UnionWith(ways.Select(w => w.Key));
                if (stop is > 1 and < 5) { all++; if (ways.Count == 2) two++; }
                if (stop < 5) met.Add(ways[0].Key);
            }
        }
        Assert.Equal(trip.Stops.Where(s => s.Kind != "camp").Select(s => s.Key).Order(), seen.Order());
        Assert.True(two > all * 95 / 100, $"{two} of {all} forks have two ways");
    }

    [Theory]
    [InlineData("SKILL_TRADE", "", 10, 4, 0, 60)]
    [InlineData("SKILL_TRADE", "", 10, 0, 0, 40)]
    [InlineData("SKILL_TRADE", "easy", 10, 4, 10, 85)]
    [InlineData("SKILL_TRADE", "hard", 10, 0, 0, 20)]
    [InlineData("SKILL_TRADE", "", 118, 0, 0, 10)]
    [InlineData("SKILL_TRADE", "", 10, 90, 0, 95)]
    [InlineData("SKILL_SWORD", "", 10, 15, 0, 70)]
    public void A_check_is_reckoned_as_the_design_says(string skill, string hard, int level, int have, int help, int percent)
        => Assert.Equal(percent, OverlandChance.Percent(new OverlandRules(), new OverlandCheck { Skills = [skill], Hard = hard }, skill, have, level, help));

    /// <summary>69 effects of twelve files stood where the server never looks, and nobody noticed: no player ever got them.</summary>
    [Fact]
    public void Nothing_in_a_story_stands_where_the_server_never_reads_it()
    {
        var bad = new List<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "overland"), "*.json"))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            Type type = name switch { "rules" => typeof(OverlandRules), "effects" => typeof(OverlandEffects), "gear" => typeof(OverlandGearFile), _ => name.StartsWith("shared-", StringComparison.Ordinal) ? typeof(List<OverlandStop>) : typeof(OverlandTrip) };
            using var data = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file), new() { AllowTrailingCommas = true, CommentHandling = System.Text.Json.JsonCommentHandling.Skip });
            bad.AddRange(OverlandCheckup.Unread(data.RootElement, type).Select(b => name + b));
        }
        Assert.Empty(bad);
    }

    /// <summary>What an effect does is said before one chooses, but never beside the answers of a riddle: that told everybody which one was right.</summary>
    [Fact]
    public void No_hint_gives_a_riddle_away()
    {
        EmulatorSettings settings = EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"));
        OverlandBook book = OverlandBook.For(settings);
        List<string> Hints(string kind) => (from stop in book.Trips.SelectMany(t => t.Stops) where (stop.Kind == "riddle") == (kind == "riddle")
            from page in stop.Talk from answer in page.Answers where answer.Check == null
            from hint in VoyageCentury.Core.Sessions.ClientSession.RoadHints(book.Effects, stop, answer) select $"{stop.Key} {page.Id}: {answer.Text}").ToList();
        Assert.Empty(Hints("riddle"));
        Assert.NotEmpty(Hints("other"));
    }

    [Fact]
    public void The_shipped_numbers_are_whole_and_every_open_country_is_complete()
    {
        EmulatorSettings settings = EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"));
        Assert.False(settings.World.OverlandUnfinished);
        OverlandBook book = OverlandBook.For(settings);
        Assert.Equal([5, 10, 15], book.Rules.Lengths.Select(l => l.Stops));
        Assert.All(book.Trips.Where(t => t.Open), trip => Assert.Empty(OverlandCheckup.Of(trip, book.Rules, book.Effects).Concat(OverlandCheckup.Writing(trip))));
    }

    [Theory]
    [InlineData(4998191, 0, true)]
    [InlineData(4998192, 4, true)]
    [InlineData(4998193, 5, false)]
    [InlineData(4998193, -1, false)]
    [InlineData(3201055, 0, true)]
    [InlineData(3201055, 1, false)]
    [InlineData(4998901, 1, false)]
    public void Only_an_animal_of_ours_carries_a_load(int model, int load, bool right)
    {
        Assert.Equal(right, OwnAnimals.Wrong(model, load).Length == 0);
        var stop = new OverlandStop { Key = "x", Kind = "camp", People = [new OverlandPerson { Id = "mule", Model = model, PackLoad = load }] };
        Assert.Equal(right, !OverlandCheckup.Of(stop).Any(p => p.Contains("PackLoad")));
    }

    /// <summary>The first expedition has all its texts and ways; what may still be missing are maps. Its articles exist and stay with their captain.</summary>
    /// <summary>Numbers kept for the pieces of the expeditions (docs/design/expedition-new-models.md): a model that is not delivered is
    /// never sent to a client, and no other article has its number.</summary>
    [Fact]
    public void Planned_models_keep_their_numbers_and_are_not_worn_yet()
    {
        var looks = ItemLooks.Load(EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json")));
        var planned = looks.Where(l => l.Value.Planned > 0).ToList();
        Assert.Equal((4900047, 4950030, 4950530, 3490105, 3490106), (looks["OVR1001"].Model, looks["OVR1003"].Model, looks["OVR1003"].ModelF, looks["OVR1004"].Model, looks["OVR1004"].ModelF));
        Assert.Equal(planned.Count, planned.Select(l => l.Value.Planned).Distinct().Count());
        foreach ((string key, ItemLook look) in planned)
        {
            Assert.True(look.Planned is >= 4900047 and <= 4900064 || look.Planned is >= 3490105 and <= 3490121 && look.PlannedF == look.Planned + 1 && look.Planned % 2 == 1 || look.Planned is >= 4950030 and <= 4950038 && look.PlannedF == look.Planned + 500, key);
            Assert.DoesNotContain(looks.Values, l => l.Model == look.Planned || l.ModelF == look.Planned);
            Assert.Equal(0, look.Model);
        }
    }

    [Fact]
    public void The_Honey_Road_is_written_to_the_end()
    {
        EmulatorSettings settings = EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"));
        OverlandTrip trip = OverlandBook.For(settings).Trip("athens-honey-road")!;
        Assert.Empty(trip.Problems);
        Assert.Equal((5, true, "exp-first-"), (trip.Fixed.Count, trip.Free, trip.Remember));
        Assert.Equal(1, ItemCatalog.Number(trip.Keepsake, "Binding"));
        var articles = ItemCatalog.Names.ToHashSet(); // by name: a recipe weighs nothing
        foreach (OverlandTrip any in OverlandBook.For(settings).Trips)
        {
            foreach (string item in any.Pieces.Select(p => p.Item).Concat(any.Stops.SelectMany(s => s.Ends.Values.SelectMany(e => e.Goods).Concat(s.Talk.SelectMany(t => t.Do.Give))).Select(g => g.Item)))
                Assert.True(articles.Contains(item), $"{any.Key}: no article {item}");
            foreach (OverlandPiece piece in any.Pieces.Where(p => p.Kind != "recipe")) Assert.Equal(1, ItemCatalog.Number(piece.Item, "Binding"));
        }
    }

    [Fact]
    public void A_stop_may_go_without_a_piece_only_when_it_says_so()
    {
        const string wrong = "is not one of the set";
        OverlandTrip trip = new() { Key = "x", Name = "x", Region = "a", Level = 8, Pieces = [new() { Item = "P" }], Stops = [new() { Key = "grave", Kind = "people", Piece = "none" }] };
        Assert.DoesNotContain(OverlandCheckup.Of(trip, new(), new()), p => p.Contains(wrong));
        trip.Stops[0].Piece = "";
        Assert.Contains(OverlandCheckup.Of(trip, new(), new()), p => p.Contains(wrong));
    }

    /// <summary>Every weapon, coat and hat of a country looks like nothing else in the game: a model of its own, or one we have in colours of its own
    /// (client tools/item-colours).</summary>
    [Fact]
    public void Every_piece_of_an_expedition_has_a_look_of_its_own()
    {
        EmulatorSettings settings = EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"));
        var looks = ItemLooks.Load(settings);
        var worn = looks.Where(l => l.Value.Model > 0).ToLookup(l => (l.Value.Model, l.Value.Color), l => l.Key);
        foreach (OverlandTrip trip in OverlandBook.For(settings).Trips)
            foreach (OverlandPiece piece in trip.Pieces.Where(p => p.Kind != "recipe"))
            {
                Assert.True(looks.TryGetValue(piece.Item, out ItemLook? look), $"{trip.Key}: {piece.Item} has no line in item-looks.json");
                if (look!.Model > 0) Assert.Equal([piece.Item], worn[(look.Model, look.Color)]);
                else Assert.True(look.Planned > 0, piece.Item);
            }
    }

    /// <summary>Whoever or whatever no captain could ever meet is a fault: that is how thirteen maps without a state of the fight are found.</summary>
    [Fact]
    public void A_person_a_thing_and_an_enemy_nobody_can_ever_meet_are_found()
    {
        var room = new RoomFile();
        room.States.Add(new RoomState { Name = "fight", Values = ["off", "on", "won"] });
        room.States.Add(new RoomState { Name = "door", Values = ["shut", "open"] });
        room.Triggers.Add(new RoomTrigger { Id = "chest", When = RoomWhen.Parse("fight=won") });
        OverlandStop stop = new() { Key = "test", Kind = "last", Things = { ["chest"] = "chest" } };
        stop.People.Add(new OverlandPerson { Id = "robber", Page = "robber", When = "fight=off" });
        stop.People.Add(new OverlandPerson { Id = "guest", Page = "guest", When = "door=open" });
        stop.Talk.Add(new OverlandPage { Id = "robber", Answers = { new OverlandAnswer { Text = "Draw.", To = "draw" } } });
        stop.Talk.Add(new OverlandPage { Id = "guest" });
        stop.Talk.Add(new OverlandPage { Id = "draw", Do = new OverlandDeed { Fight = "all" } });
        stop.Talk.Add(new OverlandPage { Id = "won", Do = new OverlandDeed { Learn = "over", End = "treasure" } });
        stop.Talk.Add(new OverlandPage { Id = "chest" });
        stop.Fights["all"] = new OverlandFight { Won = "won", Foes = [new OverlandFoe { Name = "Robber" }, new OverlandFoe { Name = "His Shadow", Unless = "!over" }] };

        List<string> never = OverlandReach.Never(stop, room).ToList();
        Assert.Equal(2, never.Count);
        Assert.Contains(never, n => n.StartsWith("guest is never seen"));
        Assert.Contains(never, n => n.Contains("His Shadow never appears"));

        stop.Talk[1].Do.Learn = "met";
        stop.Talk[3].Do.Set["door"] = "open"; // the door opens after the fight
        stop.Fights["all"].Foes.RemoveAt(1);
        Assert.Empty(OverlandReach.Never(stop, room));
        room.States.RemoveAt(0); // the old fault: no state of the fight
        Assert.Contains(OverlandReach.Never(stop, room), n => n.StartsWith("robber is never seen"));
    }

    /// <summary>A tide that comes in with the story closes the way to somebody and to an enemy's place: the check says in which state.</summary>
    [Fact]
    public void What_a_change_of_the_map_puts_out_of_reach_is_told()
    {
        var room = RoomFile.Parse([
            "room 1 1990001 test trail", "state fight copy off|on|won", "state tide copy out|in",
            "walk -10 0 -10 -10 0 10 10 0 10", "walk -10 0 -10 10 0 10 10 0 -10",
            "place entrance 0 0 -8 0 0", "place packmaster 2 0 -8 0 0", "place guest 0 0 7 0 0", "place foe1 3 0 7 0 0",
            "block closed 0 0 12 1 0 -1 2 tide=in"]);
        OverlandStop stop = new() { Key = "test", Kind = "fight" };
        stop.People.Add(new OverlandPerson { Id = "guest", Page = "guest" });
        stop.Talk.Add(new OverlandPage { Id = "guest", Do = new OverlandDeed { Fight = "all" } });
        stop.Talk.Add(new OverlandPage { Id = "won", Do = new OverlandDeed { Learn = "over", End = "done" } });
        stop.Fights["all"] = new OverlandFight { Won = "won", Foes = [new OverlandFoe { Name = "Robber", Place = "foe1" }] };
        Assert.Empty(OverlandReach.Cut(stop, room)); // the tide never comes in this story

        stop.Talk[0].Do.Set["tide"] = "in";
        List<string> cut = OverlandReach.Cut(stop, room);
        Assert.Contains(cut, c => c.StartsWith("guest at") && c.Contains("tide=in"));
        Assert.Contains(cut, c => c.StartsWith("the enemy's place foe1") && c.Contains("fight=on") && c.Contains("tide=in"));
        Assert.DoesNotContain(cut, c => c.Contains("tide=out"));
    }

    /// <summary>The two goods of the last chest come as often and as many as the country's list says, and are never the same twice.</summary>
    [Fact]
    public void The_last_chest_keeps_to_the_chances_and_amounts_of_its_list()
    {
        var trip = new OverlandTrip { Goods = [new() { Item = "often", Amount = 2, AmountMax = 5, ChancePercent = 60 }, new() { Item = "seldom", Amount = 1, ChancePercent = 20 }, new() { Item = "rare", Amount = 1, AmountMax = 3, ChancePercent = 5 }] };
        var dice = new Random(7);
        var times = new Dictionary<string, int>();
        var amounts = new Dictionary<string, HashSet<int>>();
        for (int i = 0; i < 4000; i++)
        {
            List<(string Item, int Amount)> found = OverlandFinds.Chest(trip, dice);
            Assert.Equal(2, found.Select(f => f.Item).Distinct().Count());
            foreach ((string item, int amount) in found) { times[item] = times.GetValueOrDefault(item) + 1; (amounts.TryGetValue(item, out HashSet<int>? seen) ? seen : amounts[item] = []).Add(amount); }
        }
        // of two draws without putting back: 0.97, 0.81 and 0.22 of the chests [reckoned from 60 : 20 : 5]
        Assert.InRange(times["often"], 3780, 3960);
        Assert.InRange(times["seldom"], 3150, 3500);
        Assert.InRange(times["rare"], 620, 1000);
        Assert.Equal([2, 3, 4, 5], amounts["often"].Order());
        Assert.Equal([1], amounts["seldom"]);
        Assert.Equal([1, 2, 3], amounts["rare"].Order());
        Assert.Empty(OverlandFinds.Chest(new OverlandTrip(), dice));
    }

    /// <summary>What is missing comes first, the piece of the stop before the others; with everything found only a drawing is left, which can be sold.</summary>
    [Fact]
    public void A_piece_that_is_missing_comes_before_all_others()
    {
        var trip = new OverlandTrip { Pieces = [new() { Item = "sword", Kind = "weapon" }, new() { Item = "hat", Kind = "hat" }, new() { Item = "drawing", Kind = "recipe" }] };
        var stop = new OverlandStop { Piece = "hat" };
        var past = new VoyageCentury.Core.Persistence.OverlandPast();
        var dice = new Random(3);
        Assert.Equal("hat", OverlandFinds.Piece(trip, stop, past, 5, dice)!.Item);
        OverlandFinds.Remember(past, "hat", 5);
        for (int i = 0; i < 50; i++) Assert.NotEqual("hat", OverlandFinds.Piece(trip, stop, past, 5, dice)!.Item);
        OverlandFinds.Remember(past, "sword", 15);
        OverlandFinds.Remember(past, "drawing", 5);
        for (int i = 0; i < 50; i++) Assert.Equal("drawing", OverlandFinds.Piece(trip, stop, past, 15, dice)!.Item);
        Assert.Equal((5, 15), (past.Longest["hat"], past.Longest["sword"]));
    }

    [Fact]
    public void The_checkup_names_what_is_wrong_with_an_encounter()
    {
        var stop = new OverlandStop
        {
            Key = "x", Kind = "people", Hearsay = "?", Map = 1998999, People = [new() { Id = "a", Name = "A" }], Ends = new() { ["good"] = new(), ["never"] = new() },
            Talk =
            [
                new() { Id = "start", Who = "a", Says = "?", Answers = [new() { Text = "try", To = "won", Check = new() { Skills = ["SKILL_TRADE"] } }, new() { Text = "gone", To = "nowhere" }] },
                new() { Id = "won", Who = "b", Says = "!", Do = new() { End = "good" } }, new() { Id = "lost", Who = "a", Says = "?" },
            ],
        };
        string all = string.Join("\n", OverlandCheckup.Of(stop));
        foreach (string part in new[] { "map 1998999", "nowhere", "a check needs a skill and a page", "nobody is called \"b\"", "\"lost\" is never read", "\"never\" is never reached", "no ending without a check" }) Assert.Contains(part, all);
    }
}
