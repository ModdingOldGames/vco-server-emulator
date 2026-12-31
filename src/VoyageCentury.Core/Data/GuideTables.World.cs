using System.Globalization;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

// Guide tables about the world: exploration and discoveries (docs/guides/exploration.md), treasure maps (treasure-maps.md),
// events (events.md) and the bot population (bots.md).
public static partial class GuideTables
{
    // ---------------------------------------------------------------- exploration

    /// <summary>What each discovery grade needs (telescope, ship level, Maneuverability) and gives, from the discovery rules
    /// and the sea discoveries of discoveries.json (Pilot finds in their own row).</summary>
    [GuideTable("exploration-grades")]
    private static string ExplorationGrades(Context context, string args)
    {
        var sea = DiscoveryBook.For(context.Settings).Spots.Where(d => d.Route == "sea").ToList();
        string Pay(IEnumerable<DiscoveryDefinition> spots)
        {
            var worth = spots.Select(DiscoveryBook.AuthenticationWorth).ToList();
            if (worth.Count == 0) return "";
            int lo = worth.Min(w => w.Silver), hi = worth.Max(w => w.Silver), rlo = worth.Min(w => w.Reputation), rhi = worth.Max(w => w.Reputation);
            return (lo == hi ? Cell(lo) : $"{Cell(lo)}-{Cell(hi)}") + " silver, " + (rlo == rhi ? Cell(rlo) : $"{Cell(rlo)}-{Cell(rhi)}") + " rep";
        }
        var rows = new List<object?[]>();
        for (int grade = 1; grade <= 10; grade++)
        {
            var spots = sea.Where(d => !d.PilotTier && d.Grade == grade).ToList();
            rows.Add([grade, grade == 1 ? "none" : $"level {grade - 1}", DiscoveryBook.RequiredShipTier(grade),
                DiscoveryBook.RequiredManoeuvrability(grade), spots.Count, Pay(spots), DiscoveryBook.DiscoveryExperience(grade)]);
        }
        var pilot = sea.Where(d => d.PilotTier).ToList();
        if (pilot.Count > 0)
            rows.Add(["Pilot", "level 2", 3, 21, pilot.Count, Pay(pilot), $"{Cell(DiscoveryBook.DiscoveryExperience(pilot.Min(d => d.Grade)))}-{Cell(DiscoveryBook.DiscoveryExperience(pilot.Max(d => d.Grade)))}"]);
        return Table(["Grade", "Telescope", "Ship level", "Maneuverability", "Sea discoveries", "Authentication pays", "Navigation EXP"], rows);
    }

    /// <summary>Every kind of discovery (route of discoveries.json): how many, which grades, what an identifier pays.</summary>
    [GuideTable("exploration-kinds")]
    private static string ExplorationKinds(Context context, string args)
    {
        var spots = DiscoveryBook.For(context.Settings).Spots;
        (string Route, string Category, string Label)[] kinds =
        [
            ("sea", "", "Sightings at sea (sparkles)"),
            ("land", "animal", "Land creatures"),
            ("land", "", "Land plants and landmarks"),
            ("city", "", "Ports (recorded on your first visit)"),
            ("shell", "", "Beach shells"),
            ("art", "", "Art treasures (dug up, see Treasure maps)"),
        ];
        var rows = new List<object?[]>();
        foreach (var (route, category, label) in kinds)
        {
            var list = spots.Where(d => d.Route == route && (route != "land" || (category == "animal") == (d.Category == "animal"))).ToList();
            if (list.Count == 0) continue;
            string grades = list.Min(d => d.Grade) == list.Max(d => d.Grade) ? Cell(list.Min(d => d.Grade)) : $"{list.Min(d => d.Grade)}-{list.Max(d => d.Grade)}";
            string pay;
            if (route == "city") pay = "nothing (counts for tasks)";
            else if (route == "art") pay = "see Treasure maps";
            else
            {
                var worth = list.Select(DiscoveryBook.AuthenticationWorth).ToList();
                pay = $"{Cell(worth.Min(w => w.Silver))}-{Cell(worth.Max(w => w.Silver))} silver";
            }
            rows.Add([label, list.Count, grades, pay]);
        }
        return Table(["Kind", "How many", "Grades", "Authentication pays"], rows);
    }

    /// <summary>Seconds a search party needs, by grade and party size (ExpeditionRules.Seconds with the world's base time).</summary>
    [GuideTable("exploration-search-time")]
    private static string ExplorationSearchTime(Context context, string args)
    {
        int basis = Math.Clamp(context.Settings.World.SeaExpeditionBaseSeconds, 5, 600);
        int[] parties = [5, 10, 20, 50, 100];
        var rows = Enumerable.Range(1, 10).Select(grade =>
        {
            var row = new List<object?> { grade };
            row.AddRange(parties.Select(sailors => (object?)ExpeditionRules.Seconds(basis, grade, sailors)));
            return (IReadOnlyList<object?>)row;
        });
        return Table(["Grade", .. parties.Select(p => $"{p} sailors (s)")], rows);
    }

    /// <summary>Chance (percent) that a search party comes back with the discovery (ExpeditionRules.Chance).</summary>
    [GuideTable("exploration-chance")]
    private static string ExplorationChance(Context context, string args)
    {
        var rows = Enumerable.Range(1, 10).Select(grade => (IReadOnlyList<object?>)new object?[]
        {
            grade,
            ExpeditionRules.Chance(grade, 0, false, false, false, false) + " %",
            ExpeditionRules.Chance(grade, 0, true, false, false, false) + " %",
            ExpeditionRules.Chance(grade, 10, false, false, false, false) + " %",
            ExpeditionRules.Chance(grade, 0, false, true, false, false) + " %",
        });
        return Table(["Grade", "At the sparkle", "With a fresh trail", "10 units off", "Golden Compasses"], rows);
    }

    /// <summary>The telescopes (0.70 IDName00004798-4806 and the Golden Compasses), their level and where they come from
    /// (NPC shops, quest rewards, drifter salvage).</summary>
    [GuideTable("exploration-telescopes")]
    private static string ExplorationTelescopes(Context context, string args)
    {
        context.LoadItems();
        var drifters = TreasureBook.For(context.Settings).Rules.Drifters;
        var keys = Enumerable.Range(4798, 9).Select(n => $"IDName{n:D8}").Append(ExpeditionRules.Compass).ToList();
        var rows = new List<object?[]>();
        foreach (string key in keys)
        {
            int level = ClientSession.TelescopeLevel(key, context.Data.NameOf);
            var where = new List<string>();
            var smiths = new HashSet<int>();
            foreach (var npc in context.Data.Npcs.Values.Where(n => n.Hidden.Length == 0 && n.Event.Length == 0 && n.Shop != null && n.Shop.Values.Any(v => v.Contains(key))))
            {
                if (npc.Name is "Blacksmith" or "Weapon Store") { smiths.Add(npc.Scene / 1000); continue; }
                string place = $"{npc.Called}, {context.Scene(npc.Scene)}";
                if (!where.Contains(place)) where.Add(place);
            }
            if (where.Count > 3) where = [.. where.Take(3), "..."];
            if (smiths.Count > 0) where.Insert(0, $"blacksmiths and weapon stores in {smiths.Count} cities");
            var quests = context.Quests.Quests.Where(q => !context.Quests.IsHidden(q.Id) && q.RewardItems.Any(i => i.Name == key)).ToList();
            if (quests.Count > 0) where.Add("reward of " + string.Join(", ", quests.Take(3).Select(q => Link("quest", q.Id, q.Name))) + (quests.Count > 3 ? " ..." : ""));
            if (drifters.Any(d => d.TelescopeChancePercent > 0 && Math.Clamp(d.TelescopeMaxLevel, 0, 9) >= level && key != ExpeditionRules.Compass))
                where.Add("salvage from " + string.Join(" / ", drifters.Where(d => d.TelescopeChancePercent > 0 && d.TelescopeMaxLevel >= level).Select(d => context.Name(d.Name))));
            if (key == ExpeditionRules.Compass) where.Add("level 1 treasure (see Treasure maps)");
            (int ship, int move) = ClientSession.TelescopeNeeds(key);
            string note = key == ExpeditionRules.Compass ? "Maneuverability 91; +50 % search chance" : $"ship level {ship}, Maneuverability {move}";
            rows.Add([Link("item", key, context.Name(key)), level, Math.Min(10, level + 1), note, string.Join("; ", where)]);
        }
        return Table(["Telescope", "Level", "Sees up to grade", "Needs", "Where to get it"], rows);
    }

    /// <summary>The findings authenticators (identifiers): Pascal and the port authenticators (ClientSession.IsIdentifier).</summary>
    [GuideTable("exploration-identifiers")]
    private static string ExplorationIdentifiers(Context context, string args)
    {
        var rows = context.Data.Npcs.Values
            .Where(n => n.Hidden.Length == 0 && n.Event.Length == 0 && ClientSession.IsIdentifier(n))
            .OrderBy(n => context.Scene(n.Scene), StringComparer.Ordinal)
            .Select(n => (IReadOnlyList<object?>)new object?[] { Link("npc", n.Id, n.Label), Link("scene", n.Scene, context.Scene(n.Scene)) });
        return Table(["Identifier", "Where"], rows);
    }

    /// <summary>Adventurer Alliance assignments (quests with a Maneuverability requirement) by the master who gives them.</summary>
    [GuideTable("exploration-alliance")]
    private static string ExplorationAlliance(Context context, string args)
    {
        var rows = context.Quests.Quests.Where(q => q.MoveRequired > 0 && q.Giver != 0 && !context.Quests.IsHidden(q.Id))
            .GroupBy(q => q.Giver)
            .Where(g => context.Data.Npcs.TryGetValue(g.Key, out var npc) && npc.Hidden.Length == 0)
            .Select(g => (Npc: context.Data.Npcs[g.Key], Quests: g.ToList()))
            .OrderBy(p => p.Quests.Min(q => q.MoveRequired)).ThenBy(p => context.Scene(p.Npc.Scene), StringComparer.Ordinal)
            .Select(p => (IReadOnlyList<object?>)new object?[]
            {
                Link("npc", p.Npc.Id, p.Npc.Label), Link("scene", p.Npc.Scene, context.Scene(p.Npc.Scene)), p.Quests.Count,
                p.Quests.Min(q => q.MoveRequired) == p.Quests.Max(q => q.MoveRequired) ? Cell(p.Quests.Min(q => q.MoveRequired)) : $"{p.Quests.Min(q => q.MoveRequired)}-{p.Quests.Max(q => q.MoveRequired)}",
                p.Quests.Min(q => q.Gold) == p.Quests.Max(q => q.Gold) ? Cell(p.Quests.Min(q => q.Gold)) : $"{Cell(p.Quests.Min(q => q.Gold))}-{Cell(p.Quests.Max(q => q.Gold))}",
            });
        return Table(["Master", "Where", "Assignments", "Maneuverability", "Silver"], rows);
    }

    // ---------------------------------------------------------------- treasure maps

    /// <summary>Where map pieces come from, with the server's rates (treasures.json Rules).</summary>
    [GuideTable("treasure-sources")]
    private static string TreasureSources(Context context, string args)
    {
        var book = TreasureBook.For(context.Settings);
        var r = book.Rules;
        List<object?[]> rows =
        [
            new object?[] { $"Land monsters below level {r.LandPieceHighLevel}", $"{Cell(r.LandPieceDropPercent)} % a kill", $"{r.LandPieceAmount} of one kind" },
            new object?[] { $"Land monsters of level {r.LandPieceHighLevel} and up", $"{Cell(r.LandPieceHighPercent)} % a kill", $"{r.LandPieceAmount} of one kind" },
            .. r.LandPieceKinds.Select(own => new object?[] { string.Join(", ", own.Names), $"{Cell(own.Percent)} % a kill", $"{r.LandPieceAmount} of one kind" }),
            new object?[] { "NPC ships sunk or boarded", $"{Cell(r.SeaPieceDropPercent)} %", "1" },
            new object?[] { $"Flashing places at sea ({book.PieceSpots.Count})", $"always, then the place rests {r.PieceSpotHours} h for you", "1-3" },
        ];
        foreach (var d in r.Drifters)
            rows.Add([$"{context.Name(d.Name)} (break them up)", $"{d.PieceChancePercent} %", d.PiecesMin == d.PiecesMax ? Cell(d.PiecesMin) : $"{d.PiecesMin}-{d.PiecesMax}"]);
        return Table(["Source", "Chance", "Pieces"], rows);
    }

    /// <summary>Drifters and Wreckage Drifters: hull, how many float where, yields and return time.</summary>
    [GuideTable("treasure-drifters")]
    private static string TreasureDrifterTable(Context context, string args)
    {
        var rows = TreasureBook.For(context.Settings).Rules.Drifters.Select(d => (IReadOnlyList<object?>)new object?[]
        {
            context.Name(d.Name), d.Hull, d.PerScene, d.PerMap,
            $"{d.PieceChancePercent} % for {(d.PiecesMin == d.PiecesMax ? Cell(d.PiecesMin) : $"{d.PiecesMin}-{d.PiecesMax}")}",
            d.TelescopeChancePercent > 0 ? $"{d.TelescopeChancePercent} % (level 1-{d.TelescopeMaxLevel})" : "no",
            $"{d.RespawnSeconds / 60}-{d.RespawnMaxSeconds / 60} min",
        });
        return Table(["Drifter", "Hull", "Per offshore area", "Per world map", "Map pieces", "Telescope", "Floats back after"], rows);
    }

    /// <summary>The Treasure Hunter's price and the map level n pieces make (TreasureRules.Cost, UpgradeChance, RollMapLevel).</summary>
    [GuideTable("treasure-combine")]
    private static string TreasureCombine(Context context, string args)
    {
        var r = TreasureBook.For(context.Settings).Rules;
        var counts = new SortedSet<int> { r.MinPieces, r.MaxPieces };
        foreach (int t in r.LevelThresholds.Where(t => t >= r.MinPieces && t <= r.MaxPieces)) counts.Add(t);
        foreach (int extra in new[] { 15, 30 }) if (extra > r.MinPieces && extra < r.MaxPieces) counts.Add(extra);
        int levels = r.LevelThresholds.Count;
        var rows = new List<object?[]>();
        foreach (int pieces in counts)
        {
            // RollMapLevel: from the highest threshold down, each passed by its own roll, else level 1
            var chance = new double[levels + 1];
            double left = 1;
            for (int top = levels; top >= 2; top--)
            {
                int threshold = r.LevelThresholds[top - 1];
                if (pieces < threshold) continue;
                double c = r.UpgradeChance(pieces, threshold) / 100.0;
                chance[top] = left * c;
                left *= 1 - c;
            }
            chance[1] = left;
            var row = new List<object?> { pieces, r.Cost(pieces) };
            for (int level = 1; level <= levels; level++) row.Add(chance[level] > 0 ? Math.Round(chance[level] * 100) + " %" : "-");
            rows.Add([.. row]);
        }
        return Table(["Pieces", "Cost (silver)", .. Enumerable.Range(1, levels).Select(l => $"Level {l} map")], rows);
    }

    /// <summary>The level of the treasure a map of each level leads to (TreasureLevelPercents, clamped at level 1).</summary>
    [GuideTable("treasure-map-levels")]
    private static string TreasureMapLevels(Context context, string args)
    {
        var r = TreasureBook.For(context.Settings).Rules;
        int levels = r.MapItems.Count;
        var rows = new List<object?[]>();
        for (int map = 1; map <= levels; map++)
        {
            var share = new int[levels + 1];
            for (int step = 0; step < r.TreasureLevelPercents.Count; step++) share[Math.Max(1, map - step)] += r.TreasureLevelPercents[step];
            var row = new List<object?> { $"Level {map}", map <= 1 ? "shows the place" : $"{Cell(r.AuthenticateCost)} silver to read" };
            for (int level = 1; level <= levels; level++) row.Add(share[level] > 0 ? share[level] + " %" : "-");
            rows.Add([.. row]);
        }
        return Table(["Map", "Reading", .. Enumerable.Range(1, levels).Select(l => $"Level {l} treasure")], rows);
    }

    /// <summary>Art treasures by level: how many, what an identifier pays (treasures.json Treasures, kind "art").</summary>
    [GuideTable("treasure-art")]
    private static string TreasureArt(Context context, string args)
    {
        var rows = TreasureBook.For(context.Settings).Treasures.Where(t => t.Kind == "art" && t.Silver > 0)
            .GroupBy(t => t.Level).OrderBy(g => g.Key)
            .Select(g =>
            {
                var best = g.OrderByDescending(t => t.Silver).First();
                return (IReadOnlyList<object?>)new object?[]
                {
                    g.Key, g.Count(),
                    g.Min(t => t.Silver) == g.Max(t => t.Silver) ? Cell(g.Min(t => t.Silver)) : $"{Cell(g.Min(t => t.Silver))}-{Cell(g.Max(t => t.Silver))}",
                    g.Min(t => t.Reputation) == g.Max(t => t.Reputation) ? Cell(g.Min(t => t.Reputation)) : $"{Cell(g.Min(t => t.Reputation))}-{Cell(g.Max(t => t.Reputation))}",
                    Link("item", best.Key, context.Name(best.Key)),
                };
            });
        return Table(["Treasure level", "Art treasures", "Silver", "Reputation", "Best paid"], rows);
    }

    /// <summary>Equipment and other usable treasures (kind "equipment") with their dig places.</summary>
    [GuideTable("treasure-gear")]
    private static string TreasureGear(Context context, string args)
    {
        var book = TreasureBook.For(context.Settings);
        var rows = book.Treasures.Where(t => t.Kind != "art").OrderBy(t => t.Level).ThenBy(t => context.Name(t.Key), StringComparer.Ordinal)
            .Select(t =>
            {
                var spots = t.Spots.Select(id => book.Spots.GetValueOrDefault(id)).Where(s => s != null).ToList();
                return (IReadOnlyList<object?>)new object?[]
                {
                    t.Level, Link("item", t.Key, context.Name(t.Key)),
                    string.Join(", ", spots.Select(s => context.Scene(s!.Scene)).Distinct()),
                    spots.Any(s => s!.Guarded),
                };
            });
        return Table(["Level", "Treasure", "Dug up in", "Guarded"], rows);
    }

    /// <summary>The treasure NPCs: the Treasure Hunter and the map authenticators.</summary>
    [GuideTable("treasure-npcs")]
    private static string TreasureNpcList(Context context, string args)
    {
        var book = TreasureBook.For(context.Settings);
        var rows = new List<object?[]>();
        void Add(int id, string service)
        {
            if (!context.Data.Npcs.TryGetValue(id, out var npc) || npc.Hidden.Length > 0) return;
            rows.Add([Link("npc", npc.Id, npc.Label), Link("scene", npc.Scene, context.Scene(npc.Scene)), service]);
        }
        Add(book.Npcs.Hunter, $"puts {book.Rules.MinPieces}-{book.Rules.MaxPieces} pieces of one kind together into a map");
        foreach (int id in book.Npcs.Authenticators) Add(id, $"reads a level 2-4 map for {Cell(book.Rules.AuthenticateCost)} silver");
        return Table(["NPC", "Where", "Service"], rows);
    }

    // ---------------------------------------------------------------- events

    private static readonly string[] WorldMonthNames = CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames;
    private static readonly string[] WorldDayNames = ["Sundays", "Mondays", "Tuesdays", "Wednesdays", "Thursdays", "Fridays", "Saturdays"];

    private static string WorldEventWhen(GameEventDefinition e)
    {
        string months = e.Months.Count >= 12 ? "every month" : string.Join(", ", e.Months.OrderBy(m => m).Select(m => WorldMonthNames[Math.Clamp(m, 1, 12) - 1]));
        if (e.Days is { Count: 2 } days) months = e.Months.Count == 1 ? $"{WorldMonthNames[Math.Clamp(e.Months[0], 1, 12) - 1]} {days[0]}-{days[1]}" : $"{months}, days {days[0]}-{days[1]}";
        if (e.Weekdays is { Count: > 0 } week) months += ", " + string.Join(" and ", week.OrderBy(d => d == 0 ? 7 : d).Select(d => WorldDayNames[Math.Clamp(d, 0, 6)]));
        return months;
    }

    /// <summary>The calendar of the world events (events.json): when each runs and where its NPCs stand.</summary>
    [GuideTable("events-calendar")]
    private static string EventsCalendar(Context context, string args)
    {
        var rows = context.Data.Events.Events.Select(e =>
        {
            var places = e.Npcs.Select(n => context.Data.Npcs.TryGetValue(n.Id, out var npc) && n.Id > 0 ? context.Scene(npc.Scene) : n.Place)
                .Distinct().ToList();
            string where = places.Count > 4 ? $"{string.Join(", ", places.Take(4))} and {places.Count - 4} more" : string.Join(", ", places);
            string npcs = string.Join(", ", e.Npcs.Select(n => n.Name).Distinct());
            return (IReadOnlyList<object?>)new object?[] { e.Title, WorldEventWhen(e), npcs, where };
        });
        return Table(["Event", "When", "Who", "Where"], rows);
    }

    /// <summary>Every event exchange (turn-in) and the regatta prizes: what you bring, what you get, how often.</summary>
    [GuideTable("events-rewards")]
    private static string EventsRewards(Context context, string args)
    {
        string Items(Dictionary<string, int> items) => string.Join(", ", items.Select(i => $"{i.Value} {context.Name(i.Key)}"));
        var rows = new List<object?[]>();
        foreach (var e in context.Data.Events.Events)
        {
            foreach (var group in e.TurnIns.GroupBy(t => (t.Text, Needs: Items(t.Needs), Gives: Items(t.Items), t.Silver, t.Reputation, t.Once)))
            {
                var t = group.First();
                var needs = new List<string>();
                if (t.Needs.Count > 0) needs.Add(Items(t.Needs));
                if (t.Kills.Count > 0) needs.Add($"hunt all {t.Kills.Count} event creatures");
                if (t.Party > 0) needs.Add($"a party of {t.Party}");
                var gives = new List<string>();
                if (t.Silver > 0) gives.Add($"{Cell(t.Silver)} silver");
                if (t.Reputation > 0) gives.Add($"{Cell(t.Reputation)} reputation");
                if (t.Items.Count > 0) gives.Add(Items(t.Items));
                foreach (var (sex, items) in t.ItemsBySex) gives.Add($"{Items(items)} ({sex.ToLowerInvariant()})");
                if (t.RandomItem.Count > 0) gives.Add("one of " + string.Join(" / ", t.RandomItem.Select(context.Name)));
                foreach (var (skill, amount) in t.Experience) gives.Add($"{Cell(amount)} {(skill == "SKILL_NAVIGATE" ? "Navigation" : context.Name(skill))} EXP");
                string often = t.Once switch { "day" => "once a day", "month" => "once a month", "event" => "once per event", _ => "any number of times" };
                string text = group.Count() > 1 ? $"{t.Text} (at any of {group.Count()} NPCs)" : t.Text;
                rows.Add([e.Title, text, needs.Count == 0 ? "-" : string.Join("; ", needs), string.Join(", ", gives), often]);
            }
            if (e.Race is { } race)
            {
                string prizes = string.Join(", ", race.Prizes.Select((p, i) => $"{i + 1}. {Cell(p)}"));
                rows.Add([e.Title, $"Sail {string.Join(", ", race.Checkpoints)} and back", "no teleport on the way",
                    $"silver by place: {prizes}" + (race.Item.Length > 0 ? $"; every finisher: 1 {context.Name(race.Item)}" : ""), "once a race day"]);
            }
        }
        return Table(["Event", "Exchange", "You bring", "You get", "How often"], rows);
    }

    /// <summary>The seasonal quests (quests.json Event windows "MM-DD..MM-DD"), grouped by window, with their givers.</summary>
    [GuideTable("events-seasonal-quests")]
    private static string EventsSeasonalQuests(Context context, string args)
    {
        static int Order(string window) => window.Length >= 5 && int.TryParse(window.AsSpan(0, 2), out int m) && int.TryParse(window.AsSpan(3, 2), out int d) ? m * 100 + d : 9999;
        string Day(string md) => md.Length == 5 && int.TryParse(md.AsSpan(0, 2), out int m) && int.TryParse(md.AsSpan(3, 2), out int d)
            ? $"{WorldMonthNames[Math.Clamp(m, 1, 12) - 1]} {d}" : md;
        var rows = context.Quests.Quests.Where(q => q.Event.Length > 0 && !context.Quests.IsHidden(q.Id))
            .GroupBy(q => q.Event).OrderBy(g => Order(g.Key))
            .Select(g =>
            {
                string[] parts = g.Key.Split("..");
                string window = parts.Length == 2 ? $"{Day(parts[0])} - {Day(parts[1])}" : g.Key;
                var givers = g.Select(q => q.Giver).Distinct()
                    .Where(id => context.Data.Npcs.TryGetValue(id, out var npc) && npc.Hidden.Length == 0)
                    .Select(id => context.Data.Npcs[id]).ToList();
                string who = string.Join(", ", givers.Take(5).Select(n => $"{Link("npc", n.Id, n.Label)} ({context.Scene(n.Scene)})")) + (givers.Count > 5 ? $" and {givers.Count - 5} more" : "");
                string examples = string.Join(", ", g.Select(q => q.Name).Where(n => n.Length > 0).Distinct().Take(4));
                return (IReadOnlyList<object?>)new object?[] { window, g.Count(), examples, who };
            });
        return Table(["Window", "Quests", "For example", "Given by"], rows);
    }

    // ---------------------------------------------------------------- bots

    /// <summary>The population's persona mix (Population.PersonaMix) with what each persona mostly does.</summary>
    [GuideTable("bots-personas")]
    private static string BotsPersonas(Context context, string args)
    {
        var what = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["grinder"] = "hunts monsters, sells the loot, learns Medicine",
            ["trader"] = "buys and sells trade goods between ports, builds ships",
            ["gatherer"] = "fells, mines, fishes and plants, then crafts with it",
            ["crafter"] = "crafts from its own materials and sells the results",
            ["adventurer"] = "does quests, explores, hunts treasure, keeps pets",
            ["pirate"] = "hunts ships at sea",
            ["socialite"] = "chats, strolls about town, joins parties readily",
        };
        var mix = context.Settings.Population.PersonaMix;
        double total = Math.Max(0.0001, mix.Values.Sum());
        var rows = mix.OrderByDescending(p => p.Value).Select(p => (IReadOnlyList<object?>)new object?[]
        {
            CultureInfo.InvariantCulture.TextInfo.ToTitleCase(p.Key), Math.Round(100 * p.Value / total) + " %", what.GetValueOrDefault(p.Key, ""),
        });
        return Table(["Persona", "Share", "Mostly"], rows);
    }
}
