using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Sessions;

/// <summary>One kind of NPC ship a captain can meet: the ship at its weakest and at its strongest (the same ship when its
/// strength is fixed), where and how it is met, the rule that sizes it and where its data comes from.</summary>
public sealed record SeaRosterEntry(string Group, string Where, int Scene, SeaNpcDefinition Ship, SeaNpcDefinition Strongest, string Rule, string Source)
{
    /// <summary>Hull, sail and crew are the ship's own documented values (a world-map boss, a harbour ship, a siege), not the
    /// pirate ladder's.</summary>
    public bool OwnStats { get; init; }

    public bool Ranged => !ReferenceEquals(Ship, Strongest);
}

/// <summary>One line of what a sunk ship can leave: one of <see cref="Items"/> (an empty list: <see cref="Note"/> says what),
/// Min-Max of it, with this chance.</summary>
public sealed record SeaSpoil(IReadOnlyList<string> Items, int Min, int Max, double ChancePercent, string Kind, string Note = "");

/// <summary>
/// The roster of NPC ships (the Captain's Handbook "Sea enemies", Wiki/Export): every ship the server can put before a
/// captain, built by the same builders the spawners use (EncounterShip, WorldShip, BattlefieldShip / BattlefieldFlagship, the
/// sea instances' own ships, TrafficShip, BountyDirectory.ShipOf), so the handbook cannot drift from the game. A ship sized to
/// the captain (encounters, navy, smugglers, bounties) is one entry with its weakest and strongest form.
/// </summary>
public sealed partial class SeaWorld
{
    private const int FirstRosterId = 990_000;

    public IReadOnlyList<SeaRosterEntry> Roster()
    {
        var list = new List<SeaRosterEntry>();
        int id = FirstRosterId;
        List<MarketPort> ports = GameplayData.For(_context.Settings).Ports;
        int topRank = Math.Max(1, Combat.Ranks.Count == 0 ? 1 : Combat.Ranks.Max(r => r.Rank));

        foreach (SeaNpcDefinition harbour in Data.Ships)
            list.Add(new SeaRosterEntry("Harbour", "", harbour.Scene, harbour, harbour, "", "seanpcs.json: the two pirates off Athens of the starter quests [server]") { OwnStats = true });

        // encounters: pirates of the waters, sized by the cargo's worth or, with an empty hold, by the captain's Sea Battle
        // level and ship (EncounterRank), within the region's ranks
        List<string> kinds = Combat.Kinds.Where(k => k.Weight > 0 && (Combat.Encounters.EncounterKinds.Count == 0
            || Combat.Encounters.EncounterKinds.Contains(k.Name, StringComparer.OrdinalIgnoreCase))).Select(k => k.Name).ToList();
        string sizing = "Its rank follows the worth of the cargo aboard; with an empty hold, the captain's Sea Battle level and ship tier. "
            + $"From rank {Math.Max(1, Combat.Encounters.GroupsFromRank)} they may come two or three together. "
            + "A pirate an open task asks for also comes when these waters hold it: as strong as the pirates that attack this captain, but named and dressed as the rank the task names.";
        foreach (SeaRegion region in Combat.Regions)
        {
            MarketPort? port = ports.FirstOrDefault(p => region.Ports.Contains(p.Place, StringComparer.OrdinalIgnoreCase) && p.Map != 0);
            int map = port?.Map ?? 1000001;
            (float x, float z) = port != null ? (port.X, port.Z) : (0f, 0f);
            foreach (string kind in kinds)
            {
                SeaNpcDefinition low = EncounterShip(false, region.ShipPrefix, region.MinRank, kind, id++, map, x, z, map, x, z);
                SeaNpcDefinition high = region.MaxRank > region.MinRank ? EncounterShip(false, region.ShipPrefix, region.MaxRank, kind, id++, map, x, z, map, x, z) : low;
                list.Add(new SeaRosterEntry("Encounter", region.Name + (region.Ports.Count > 0 ? " (" + string.Join(", ", region.Ports) + ")" : ""), map, low, high, sizing, region.Source));
            }
        }
        foreach (string kind in kinds)
        {
            SeaNpcDefinition low = EncounterShip(false, Combat.OpenSeaPrefix, 1, kind, id++, 1000001, 0, 0, 1000001, 0, 0);
            SeaNpcDefinition high = EncounterShip(false, Combat.OpenSeaPrefix, 4, kind, id++, 1000001, 0, 0, 1000001, 0, 0);
            list.Add(new SeaRosterEntry("Encounter", "High seas outside the pirate waters", 1000001, low, high, sizing, "seacombat.json Encounters [server]"));
        }
        if (Combat.Encounters.WantedMeetNavy)
        {
            SeaNpcDefinition low = EncounterShip(true, "", 2, "Armed", id++, 1000001, 0, 0, 1000001, 0, 0);
            SeaNpcDefinition high = EncounterShip(true, "", Math.Max(2, Combat.Ranks.Count), "Armed", id++, 1000001, 0, 0, 1000001, 0, 0);
            list.Add(new SeaRosterEntry("Navy", "Any sea, when the captain is a wanted pirate", 1000001, low, high,
                "Its rank is 2 plus the captain's notoriety.", "seacombat.json Encounters WantedMeetNavy [server]"));
        }

        // the world maps: lured bosses, flagships, world bosses and squadrons (EnsureWorldSpawns)
        foreach (WorldShipSpawn spawn in Combat.WorldSpawns)
        {
            if (spawn.Points.Count == 0 && spawn.RoutePorts.Count == 0) continue;
            if (ReplacedByBattlefield(spawn) || ReplacedByTraffic(spawn)) continue;
            MarketPort? first = spawn.RoutePorts.Select(place => ports.FirstOrDefault(p => string.Equals(p.Place, place, StringComparison.OrdinalIgnoreCase)))
                .FirstOrDefault(p => p != null);
            float[] at = first != null ? [first.X, first.Z] : spawn.Points[0];
            int map = spawn.Scene != 0 ? spawn.Scene : MapOf(ports, at);
            string where = spawn.Group switch
            {
                "LuredBoss" => "World map, comes for a ship carrying the goods it hunts",
                "WorldBoss" => spawn.RoutePorts.Count > 1 ? "World map, patrols " + string.Join(" - ", spawn.RoutePorts) : "World map",
                "Flagship" => "World map, flagship",
                "Squadron" => "World map, squadron",
                _ => "World map",
            };
            foreach (int rank in (spawn.Ranks.Count == 0 ? [1] : spawn.Ranks).Distinct())
            {
                SeaNpcDefinition ship = WorldShip(spawn, id++, map, at[0], at[1], rank, null);
                list.Add(new SeaRosterEntry("World map", where, map, ship, ship, "", Join(spawn.Source, spawn.Confidence)) { OwnStats = spawn.Hull > 0 });
            }
        }

        // sea battlefields: the ring ships of each entrance's rank (one rank lower in the outer band) and the flagship
        foreach (SeaBattlefield field in Combat.Battlefields)
        {
            var ranks = field.Entrances.SelectMany(e => new[] { e.Rank, Math.Max(1, e.Rank - 1) }).Distinct().OrderBy(r => r);
            foreach (int rank in ranks)
            {
                SeaNpcDefinition ship = BattlefieldShip(field, id++, field.Map, rank, field.MarkX, field.MarkZ);
                list.Add(new SeaRosterEntry("Battlefield", field.Name, field.Map, ship, ship, "", Join(field.Source, field.Confidence)));
            }
            if (field.Flagship is { } flag)
            {
                SeaNpcDefinition ship = BattlefieldFlagship(field, flag, id++, field.Map, field.MarkX, field.MarkZ);
                list.Add(new SeaRosterEntry("Battlefield", field.Name + ", flagship", field.Map, ship, ship, "", Join(flag.Source, field.Confidence)));
            }
        }

        // sea instances: their own ships (BuildInstances)
        foreach (SeaInstanceState instance in _instances)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (int shipId in instance.Ships)
            {
                if (!_ships.TryGetValue(shipId, out SeaNpcState? state)) continue;
                SeaNpcDefinition ship = state.Definition;
                if (!seen.Add($"{ship.Name}|{ship.Rank}|{ship.Hull}|{ship.Boss}")) continue;
                list.Add(new SeaRosterEntry("Sea instance", instance.Definition.Name, instance.Definition.Scene, ship, ship, "",
                    ship.Boss && instance.Definition.Boss is { } boss ? boss.Source : instance.Definition.Source));
            }
        }

        // NPC traffic: each tier of each class, the smugglers of each base over its ranks (LaunchTraffic)
        SeaTrafficRules traffic = Combat.Traffic;
        if (traffic.Enabled)
            foreach (SeaTrafficClass type in traffic.Classes)
            {
                if (type.Role == RoleSmuggler)
                {
                    foreach (SeaTrafficBase home in type.Bases)
                    {
                        int min = Math.Max(1, home.MinRank), max = Math.Max(min, home.MaxRank);
                        SeaNpcDefinition low = TrafficShip(type, null, min, home.Prefix, home.Faction, [], "", home.Map, home.X, home.Z, id++);
                        SeaNpcDefinition high = max > min ? TrafficShip(type, null, max, home.Prefix, home.Faction, [], "", home.Map, home.X, home.Z, id++) : low;
                        list.Add(new SeaRosterEntry("Traffic", $"Smugglers out of the {home.Faction} base, at night", home.Map, low, high,
                            "Each smuggler is of a random rank of its base.", Join(home.Source.Length > 0 ? home.Source : type.Source, type.Confidence)));
                    }
                    continue;
                }
                MarketPort? port = type.Area.Length >= 3 ? null
                    : ports.FirstOrDefault(p => p.Map != 0 && traffic.Nations.ContainsKey(p.Place) && (type.Ports.Count == 0 || type.Ports.Contains(p.Place))
                        && (type.Lanes.Count == 0 || type.Lanes.Any(l => l.Contains(p.Place))));
                int map = type.Area.Length >= 3 ? MapOf(ports, [type.Area[0], type.Area[1]]) : port?.Map ?? 1000001;
                (float x, float z) = type.Area.Length >= 3 ? (type.Area[0], type.Area[1]) : port != null ? (port.X, port.Z) : (0f, 0f);
                foreach (SeaTrafficTier tier in type.Tiers)
                {
                    string nation = tier.Nations.FirstOrDefault() ?? (type.AreaNation.Length > 0 ? type.AreaNation
                        : port != null && traffic.Nations.TryGetValue(port.Place, out string? n) ? n : "");
                    SeaNpcDefinition ship = TrafficShip(type, tier, tier.Rank, "", nation, [], "", map, x, z, id++);
                    string where = (type.Role switch
                    {
                        RoleTrade => "Merchant ships between ports",
                        RoleConvoy => "Convoys between ports",
                        RolePatrol => "Navy patrols",
                        RoleEscort => "Convoy escorts",
                        _ => type.Key,
                    }) + (type.Area.Length >= 3 ? $" of {type.AreaNation} around Tortuga" : "")
                       + (type.Hostile ? "; attacks captains with notoriety or with negative amity with its nation" : "");
                    list.Add(new SeaRosterEntry("Traffic", where, map, ship, ship,
                        type.CityFleet ? "A city fleet: attacking one earns notoriety." : "", Join(type.Source, type.Confidence)));
                }
            }

        // wanted captains of the bounty boards: sized to the captain who takes the poster (BountyDirectory.RankFor)
        BountyDirectory bounties = BountyDirectory.Of(_context);
        int hardest = Math.Max(0, bounties.Rules.SeaHullPercent.Length - 1);
        foreach (PirateKind kind in Combat.Kinds)
        {
            SeaNpcDefinition Sheet(int rank, int difficulty, double scale)
            {
                ShipGrade grade = bounties.GradeOf(difficulty, scale);
                return bounties.ShipOf(new Bounty
                {
                    Kind = "sea", Name = $"Wanted {kind.Name} captain", Rank = rank, ShipKind = kind.Name, Scene = 1000001,
                    HullPercent = grade.HullPercent, CannonsPercent = grade.CannonsPercent, SailorsPercent = grade.SailorsPercent,
                });
            }
            list.Add(new SeaRosterEntry("Bounty", "Bounty boards: a wanted captain off a port", 1000001, Sheet(1, 0, 0.4), Sheet(topRank, hardest, 1.75),
                "Sized to the captain who takes the poster: the strongest rank he still beats as often as the poster's difficulty asks. No prize money: the poster pays.",
                "bounties.json [server]"));
        }

        // port sieges (SiegeDirectory.Begin)
        SiegeRules siege = _context.Data.Rules.Siege;
        if (siege.Enabled)
        {
            var barbette = new SeaNpcDefinition { Id = id++, Model = siege.BarbetteModel, Name = "Port Barbette", Level = 10, Hull = siege.BarbetteHull,
                Sail = siege.BarbetteHull / 4, Sailors = siege.BarbetteSailors, Cannons = siege.BarbetteCannons, HitPercent = siege.BarbetteHitPercent, Gold = 0 };
            var defender = new SeaNpcDefinition { Id = id++, Model = siege.DefenderModel, Name = "Port Defender", Level = 6, Hull = siege.DefenderHull,
                Sail = siege.DefenderSail, Sailors = siege.DefenderSailors, Cannons = siege.DefenderCannons, HitPercent = 65, Gold = 500 };
            list.Add(new SeaRosterEntry("Siege", "Off a besieged port (" + string.Join(", ", siege.Ports) + ")", 0, barbette, barbette, "", "siege rules (rules.json Siege) [server]") { OwnStats = true });
            list.Add(new SeaRosterEntry("Siege", "Off a besieged port, guarding the barbette", 0, defender, defender, "", "siege rules (rules.json Siege) [server]") { OwnStats = true });
        }
        return list;
    }

    /// <summary>A source with its confidence as the closing mark ("... [high (timers, routes)]").</summary>
    private static string Join(string source, string confidence) => confidence.Length == 0 ? source : source + " [" + confidence + "]";

    /// <summary>What sinking the ship can leave beside its silver (ClientSession.ReceiveSeaSpoils, keep in step): its named loot
    /// table, a captain's or rank's drawing (Kind "rank drawing" when the list follows the ship's rank), trade goods from a smuggler, cloth from other pirates, a treasure map piece.</summary>
    public IReadOnlyList<SeaSpoil> SpoilsOf(SeaNpcDefinition definition)
    {
        var spoils = new List<SeaSpoil>();
        if (definition.Loot.Length > 0 && Combat.Loot.TryGetValue(definition.Loot, out List<SeaLootDrop>? table))
            foreach (SeaLootDrop drop in table.Where(d => d.Item.Length > 0))
                spoils.Add(new SeaSpoil([drop.Item], Math.Max(1, drop.Amount), Math.Max(1, drop.Amount), Math.Clamp(drop.ChancePercent, 0, 100), "loot"));
        RecipeBook recipes = RecipeBook.For(_context.Settings);
        bool traffic = IsTraffic(definition);
        // RollSeaDrawing tries the lists in turn and stops at the first that gives: a later list only rolls when the earlier ones did not
        double left = 1;
        foreach (DrawingDrop drop in recipes.DrawingDrops)
        {
            bool mine = drop.Target == "ship:" + definition.Name || !traffic && definition.Rank > 0 && drop.Target == "rank:" + definition.Rank;
            if (!mine) continue;
            double chance = Math.Clamp(drop.ChancePercent, 0, 100);
            List<string> live = drop.Drawings.Where(recipes.IsDrawing).ToList();
            if (live.Count > 0) spoils.Add(new SeaSpoil(live, 1, 1, left * chance, drop.Target.StartsWith("rank:", StringComparison.Ordinal) ? "rank drawing" : "drawing", drop.Source));
            left *= 1 - chance / 100;
        }
        // the goods and cloth of a rank as the sinking gives them (Data/SeaSpoils, shared with ReceiveSeaSpoils and the Codex)
        if (definition.Rank > 0 && definition.CarriesCargo)
        {
            List<string> goods = SeaSpoils.GoodsOf(_context.Data, definition.Rank);
            if (goods.Count > 0) spoils.Add(new SeaSpoil(goods, 1, SeaSpoils.GoodsMax, 100, "goods", $"trade goods of level {SeaSpoils.LevelOf(definition.Rank)}"));
        }
        else if (definition.Rank > 0 && !traffic)
        {
            spoils.Add(new SeaSpoil([SeaSpoils.ClothOf(definition.Rank)], 1, SeaSpoils.ClothMax, Math.Clamp(Combat.MaterialPercent, 0, 100), "cloth"));
            spoils.AddRange(SeaSpoils.FindsOf(Combat, definition.Rank, definition.Kind));
        }
        // OnTrafficSunk: the hold's goods (those of the port it sailed from) and now and then its captain's command-weapon drawing
        if (traffic && definition.CargoAmount > 0)
            spoils.Add(new SeaSpoil(definition.CargoGoods, 1, definition.CargoAmount, 100, "goods", "goods of the port it sailed from"));
        if (traffic && Combat.Traffic.DrawingPercent > 0)
        {
            List<string> drawings = CaptainDrawings(definition.Rank).Where(d => ItemCatalog.Find(d) != null).ToList();
            if (drawings.Count > 0) spoils.Add(new SeaSpoil(drawings, 1, 1, Math.Clamp(Combat.Traffic.DrawingPercent, 0, 100), "rank drawing", "captain's drawing of its rank"));
        }
        TreasureRules treasure = TreasureBook.For(_context.Settings).Rules;
        if (definition.Rank > 0 && treasure.PieceItems.Count > 0 && treasure.SeaPieceDropPercent > 0)
            spoils.Add(new SeaSpoil(treasure.PieceItems, 1, 1, treasure.SeaPieceDropPercent, "map piece"));
        return spoils;
    }
}
