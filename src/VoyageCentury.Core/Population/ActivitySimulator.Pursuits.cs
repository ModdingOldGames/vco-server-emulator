using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// The abstract tier's share of the activities beyond grinding, gathering, crafting and trading (docs/bots.md "Activity
/// coverage"): treasure hunting (map pieces from kills and flashing places, the Barcelona Treasure Hunter, the map readers,
/// the dig with its guardians), discoveries (creatures on their first kill, exploring at sea, the identifiers'
/// authentication), the quest kinds a player meets (kills fought, quest articles hunted, level / skill / rank steps, event
/// quests in their window), the world events' turn-ins and arena matches between two characters. Every rule is the
/// session's own (TreasureBook, DiscoveryBook, QuestRewards, ArenaDirectory constants, EventTurnIn), applied to the
/// character record: nothing is handed out that a player would not get for the same deed.
/// </summary>
public sealed partial class ActivitySimulator
{
    public const string TreasureMap = "TreasureMap", Dig = "Dig", Explore = "Explore", Appraise = "Appraise";

    /// <summary>The other persistent abstract characters and their records (set by BotPopulation): arena opponents.</summary>
    public Func<IEnumerable<(PopulationBot Bot, CharacterRecord Record)>>? Peers { get; set; }

    private TreasureBook TreasureData => TreasureBook.For(_context.Settings);
    private DiscoveryBook DiscoveryData => DiscoveryBook.For(_context.Settings);

    private double Interest(PopulationBot bot, string pursuit) => OpenVCO.Bots.Behaviours.PursuitInterest.Of(PersonaOf(bot), pursuit);

    private static DateTime LocalTime(long t) => DateTimeOffset.FromUnixTimeSeconds(t).ToLocalTime().DateTime;

    /// <summary>Articles a bot never sells or auctions: provisions and the like (Keep), treasure map pieces and maps, art
    /// treasures, and a discovery record while its finding still waits to be authenticated. A record article the bot has had
    /// authenticated already is plain loot again (the Bellwether's Sheep horn, the wolves' fangs): kept for ever, they filled
    /// the bags of the hunting bots past the heavy line, so they unloaded every few minutes without shedding anything and
    /// never gathered again (MarketPricesTests price spike: logs stayed at the cap for want of lumberjacks).</summary>
    private bool KeepsArticle(CharacterRecord record, string item)
    {
        if (Keep.Contains(item) || item.StartsWith("OVR", StringComparison.Ordinal) && Roads.Trips.Any(t => t.Pieces.Exists(p => p.Item == item && p.Kind != "recipe"))) return true;
        TreasureRules rules = TreasureData.Rules;
        if (rules.PieceItems.Contains(item) || rules.MapItems.Contains(item) || TreasureData.Art(item) != null) return true;
        return DiscoveryData.Items.ContainsKey(item) && CanAppraise(record, item);
    }

    // ------------------------------------------------------------------ choice

    private void AddPursuits(List<(string Kind, double Weight)> options, PopulationBot bot, CharacterRecord record, long now)
    {
        double treasure = Interest(bot, "Treasure"), explore = Interest(bot, "Explore");
        if (TreasureData.Present)
        {
            if (DiggableMap(record) != null) options.Add((Dig, 0.4 + treasure));
            if (CombinableKind(bot, record) >= 0 || MapToRead(bot, record) != null) options.Add((TreasureMap, 0.3 + treasure));
        }
        // records are taken in a few at a time (an art treasure at once): one errand, not one a find
        // (nor fewer than five for good: they would hold the last slots of a full bag)
        bool full = Crowded(record);
        if (Appraisable(record).Sum(stack => TreasureData.Art(stack.Name) != null ? 5 : stack.Amount) >= (full ? 1 : 5)) options.Add((Appraise, (full ? 1.0 : 0.3) + 0.3 * explore));
        if (explore > 0 && _world.Ports.Count > 0 && record.Sailors > 0) options.Add((Explore, 0.2 * explore));
        AddOverland(options, bot, record, now);
    }

    private PopulationActivity? PlanPursuit(string kind, PopulationBot bot, CharacterRecord record, int scene, long now, Random random) => kind switch
    {
        Dig => PlanDig(record, now, random),
        TreasureMap => PlanTreasureMap(bot, record, scene, now, random),
        Appraise => PlanAppraise(record, scene, now, random),
        Explore => PlanExplore(record, scene, now, random),
        Overland => PlanOverland(record, now, random),
        _ => null,
    };

    private PopulationActivity? FinishPursuit(PopulationBot bot, CharacterRecord record, PopulationActivity a, long at, Random random)
    {
        switch (a.Kind)
        {
            case Dig:
                FinishDig(bot, record, a, at, random);
                return null;
            case TreasureMap:
                return FinishTreasureMap(bot, record, a, at, random);
            case Appraise:
                FinishAppraise(bot, record, at);
                return null;
            case Explore:
                FinishExplore(bot, record, a, at, random);
                return null;
            case Overland:
                return FinishOverland(bot, record, a, at, random);
            default:
                return null;
        }
    }

    private PopulationActivity AtNpc(string kind, NpcDefinition npc, long now, Random random, int minSeconds, int maxSeconds)
        => Place(kind, (npc.Scene, npc.X + random.Next(-2, 3), npc.Y, npc.Z + random.Next(-2, 3)), now, now + random.Next(minSeconds, maxSeconds));

    // ------------------------------------------------------------------ treasure: pieces, maps, digging

    /// <summary>A kill's extras (ClientSession.TreasurePieceLoot, DiscoverCreature): map pieces of a random kind from land
    /// monsters of LandPieceMinLevel and up, not summoned, at LandPiecePercent; the creature's discovery on its first kill.</summary>
    private void OnLandKill(PopulationBot bot, CharacterRecord record, MonsterDefinition prey, long at, Random random)
    {
        TreasureRules rules = TreasureData.Rules;
        if (rules.PieceItems.Count > 0 && prey.Id != 0 && prey.SummonedBy.Length == 0 && prey.Level >= rules.LandPieceMinLevel
            && random.NextDouble() * 100 < rules.LandPiecePercent(prey)
            && _progress.AddItem(record, rules.PieceItems[random.Next(rules.PieceItems.Count)], Math.Max(1, rules.LandPieceAmount)))
            bot.Count("map piece");
        if (DiscoveryData.Creatures.TryGetValue(prey.Name, out DiscoveryDefinition? creature) && !record.Discoveries.Contains(creature.Id))
            Discover(bot, record, creature, at);
    }

    /// <summary>A pirate sunk or boarded: a map piece at SeaPieceDropPercent (ClientSession.MaybeDropTreasurePiece).</summary>
    private void OnShipSunk(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        TreasureRules rules = TreasureData.Rules;
        if (rules.PieceItems.Count > 0 && random.NextDouble() * 100 < rules.SeaPieceDropPercent
            && _progress.AddItem(record, rules.PieceItems[random.Next(rules.PieceItems.Count)], 1))
            bot.Count("map piece");
    }

    /// <summary>
    /// The pieces a bot waits for before it pays the Treasure Hunter: a keen treasure hunter (persona weight "Treasure" of 0.8
    /// and up) with the silver for it saves 15 (the guides' "15 pieces about 95 %" level 2 map) and has the map read; everyone
    /// else goes with the six of a level 1 map. At most two maps waiting to be dug.
    /// </summary>
    private int PiecesWanted(PopulationBot bot, CharacterRecord record)
    {
        TreasureRules rules = TreasureData.Rules;
        int keen = Math.Max(rules.MinPieces, rules.LevelThresholds.ElementAtOrDefault(1) + 3);
        // pieces come in four kinds: a keen hunter whose pieces are spread (the keen count in all) settles for a level 1 map
        bool spread = rules.PieceItems.Sum(item => _progress.Count(record, item)) >= keen + rules.MinPieces;
        return !spread && Interest(bot, "Treasure") >= 0.8 && Purse(bot, record) >= rules.Cost(keen) + rules.AuthenticateCost * 3 / 2 ? keen : rules.MinPieces;
    }

    private int CombinableKind(PopulationBot bot, CharacterRecord record)
    {
        TreasureRules rules = TreasureData.Rules;
        if (record.TreasureMaps.Count >= 2 || _progress.FreeSlots(record) <= 0 || Interest(bot, "Treasure") <= 0) return -1;
        int wanted = PiecesWanted(bot, record);
        for (int kind = 0; kind < rules.PieceItems.Count; kind++)
        {
            int pieces = Math.Min(_progress.Count(record, rules.PieceItems[kind]), rules.MaxPieces);
            if (pieces >= wanted && Purse(bot, record) >= rules.Cost(pieces) * 6 / 5) return kind;
        }
        return -1;
    }

    /// <summary>A level 2+ map nobody has read yet, when the reading (200,000) leaves the bot a third of it to spare.</summary>
    private TreasureMapRecord? MapToRead(PopulationBot bot, CharacterRecord record)
        => Purse(bot, record) >= TreasureData.Rules.AuthenticateCost * 3 / 2 ? record.TreasureMaps.FirstOrDefault(m => !m.Authenticated) : null;

    private PopulationActivity? PlanTreasureMap(PopulationBot bot, CharacterRecord record, int scene, long now, Random random)
    {
        TreasureBook book = TreasureData;
        int kind = CombinableKind(bot, record);
        if (kind >= 0 && Data.Npcs.TryGetValue(book.Npcs.Hunter, out NpcDefinition? hunter))
        {
            PopulationActivity at = AtNpc(TreasureMap, hunter, now, random, 180, 420);
            at.Target = "combine:" + kind;
            return at;
        }
        return MapToRead(bot, record) != null ? ReadMapAt(scene, now, random) : null;
    }

    /// <summary>The map reader (authenticator) nearest the bot's scene group.</summary>
    private PopulationActivity? ReadMapAt(int scene, long now, Random random)
    {
        NpcDefinition? reader = TreasureData.Npcs.Authenticators.Select(id => Data.Npcs.GetValueOrDefault(id)).OfType<NpcDefinition>()
            .OrderBy(npc => Math.Abs(npc.Scene / 1000 - scene / 1000)).FirstOrDefault();
        if (reader == null) return null;
        PopulationActivity at = AtNpc(TreasureMap, reader, now, random, 120, 300);
        at.Target = "read";
        return at;
    }

    /// <summary>ClientSession.CombineTreasurePieces and AuthenticateTreasureMap on the record.</summary>
    private PopulationActivity? FinishTreasureMap(PopulationBot bot, CharacterRecord record, PopulationActivity a, long at, Random random)
    {
        TreasureBook book = TreasureData;
        TreasureRules rules = book.Rules;
        if (a.Target == "read")
        {
            TreasureMapRecord? unread = record.TreasureMaps.Where(m => !m.Authenticated).OrderByDescending(m => m.Level).FirstOrDefault();
            if (unread == null || record.Money < rules.AuthenticateCost) return null;
            _progress.AddMoney(record, -rules.AuthenticateCost);
            unread.Authenticated = true;
            bot.Count("map read");
            bot.Note($"had a level {unread.Level} treasure map read", at);
            return null;
        }
        if (!a.Target.StartsWith("combine:", StringComparison.Ordinal) || !int.TryParse(a.Target.AsSpan(8), out int kind) || kind < 0 || kind >= rules.PieceItems.Count) return null;
        string piece = rules.PieceItems[kind];
        int pieces = Math.Min(_progress.Count(record, piece), rules.MaxPieces);
        long cost = rules.Cost(pieces);
        if (pieces < rules.MinPieces || record.Money < cost || _progress.FreeSlots(record) <= 0) return null;
        int level = rules.RollMapLevel(pieces, random);
        string mapItem = rules.MapItems[Math.Min(level, rules.MapItems.Count) - 1];
        if (book.NewMap(level, kind, random) is not { } map) return null;
        _progress.RemoveItem(record, piece, pieces);
        _progress.AddMoney(record, -cost);
        if (!_progress.AddItem(record, mapItem, 1)) return null;
        record.TreasureMaps.Add(map);
        bot.Count("map made");
        bot.Note($"put {pieces} map pieces together: a level {level} treasure map", at);
        return !map.Authenticated && MapToRead(bot, record) != null ? ReadMapAt(a.Scene, at, random) : null;
    }

    private IEnumerable<MonsterDefinition> Guardians(TreasureSpot spot)
        => spot.Guarded ? Data.Monsters.Values.Where(m => m.SummonedBy == spot.GuardianKey) : [];

    /// <summary>A map the bot can read (level 1 or authenticated) whose spot it can reach and whose guardians it dares (each
    /// at most two levels over the monsters it hunts [estimate: a little bolder for a treasure]).</summary>
    private (TreasureMapRecord Map, TreasureSpot Spot)? DiggableMap(CharacterRecord record)
    {
        TreasureBook book = TreasureData;
        int dare = MaxMonsterLevel(record) + 2;
        foreach (TreasureMapRecord map in record.TreasureMaps)
        {
            if (!(map.Level <= 1 || map.Authenticated) || !book.Spots.TryGetValue(map.Spot, out TreasureSpot? spot) || !book.ByKey.ContainsKey(map.Treasure)) continue;
            if (!Data.Scenes.Exists(spot.Scene)) continue;
            if (Guardians(spot).Any(g => g.Level > dare)) continue;
            return (map, spot);
        }
        return null;
    }

    private PopulationActivity? PlanDig(CharacterRecord record, long now, Random random)
    {
        if (DiggableMap(record) is not { } found) return null;
        (TreasureMapRecord map, TreasureSpot spot) = found;
        // the walk out, Explore's hints ("something is strange in the east") to the cross, and the guardians' fight
        double fight = Guardians(spot).Sum(g => Fight(record, g).KillSeconds);
        long seconds = (long)((random.Next(240, 600) + fight) / Math.Max(0.1, _settings.Pacing));
        PopulationActivity a = Place(Dig, (spot.Scene, spot.X + random.Next(-1, 2), 0, spot.Z + random.Next(-1, 2)), now, now + seconds);
        a.Target = map.Spot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return a;
    }

    /// <summary>ClientSession.TreasureExplore / DigTreasure: guardians fought first (knocked out: the map waits), then the
    /// treasure into the bag (a full bag: it stays in the ground), the map used up; an art treasure is a discovery.</summary>
    private void FinishDig(PopulationBot bot, CharacterRecord record, PopulationActivity a, long at, Random random)
    {
        TreasureBook book = TreasureData;
        TreasureMapRecord? map = record.TreasureMaps.FirstOrDefault(m => m.Spot.ToString(System.Globalization.CultureInfo.InvariantCulture) == a.Target);
        if (map == null || !book.Spots.TryGetValue(map.Spot, out TreasureSpot? spot) || !book.ByKey.TryGetValue(map.Treasure, out TreasureDefinition? treasure)) return;
        string skill = _progress.FightSkill(record);
        foreach (MonsterDefinition guardian in Guardians(spot))
        {
            map.GuardiansWoken = true;
            double hpShare = Fight(record, guardian).DamagePerKill / Math.Max(1, MaxHp(record));
            if (!KillOne(bot, record, guardian, hpShare, skill, at, random))
            {
                bot.Note($"the guardians of a treasure near {Data.SceneNameKeyOf(spot.Scene)} were too strong", at);
                return;
            }
        }
        if (_progress.FreeSlots(record) <= 0) return;
        string mapItem = book.Rules.MapItems[Math.Clamp(map.Level, 1, book.Rules.MapItems.Count) - 1];
        if (!_progress.AddItem(record, treasure.Key, 1, FoundGoods.Is(treasure.Key))) return;
        record.TreasureMaps.Remove(map);
        _progress.RemoveItem(record, mapItem, 1);
        if (treasure.Discovery != 0) record.Discoveries.Add(treasure.Discovery);
        bot.Count("treasure dug");
        AchievementMeasures.Count(record, "dig");
        AchievementMeasures.Meet(record, "treasures", treasure.Key);
        bot.Count($"treasure L{treasure.Level}");
        bot.Note($"dug up the {Data.NameOf(treasure.Key)} (level {treasure.Level} treasure)", at);
    }

    // ------------------------------------------------------------------ discoveries

    /// <summary>Uses the same telescope and ship requirements as ClientSession.DiscoveryGrade.</summary>
    private int SurveyTelescope(CharacterRecord record)
    {
        int telescope = 0;
        if (record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn))
            foreach (ItemStack item in worn.Values)
                if (ClientSession.TelescopeFits(item.Name, FlagshipTier(record), Flagship(record).LevelMove))
                    telescope = Math.Max(telescope, ClientSession.TelescopeLevel(item.Name, Data.NameOf));
        return telescope;
    }

    private int DiscoveryGrade(CharacterRecord record)
    {
        int telescope = SurveyTelescope(record);
        if (_context.Settings.EffectiveClientVersion != "0.70" || telescope == 0) return 1 + telescope;
        OwnedShip ship = Flagship(record);
        return DiscoveryBook.HighestGrade(telescope, _world.Yard.Find(ship.Model)?.Tier ?? 1, ship.LevelMove);
    }

    /// <summary>ClientSession.Discover: the logbook (needs a free Article slot), the Navigation experience, the record.</summary>
    private void Discover(PopulationBot bot, CharacterRecord record, DiscoveryDefinition spot, long at)
    {
        string item = spot.Item.Length > 0 ? spot.Item : spot.Key;
        if (!_progress.AddItem(record, item, 1)) return;
        record.AuthenticatedDiscoveries ??= new(record.Discoveries);
        record.Discoveries.Add(spot.Id);
        if (spot.AtSea && FlagshipTier(record) >= DiscoveryBook.RequiredShipTier(spot.Grade)) _progress.GainShipExperience(record, ShipAttribute.Move, DiscoveryBook.DiscoveryManeuver(spot.Grade));
        _progress.GainExperience(record, "SKILL_NAVIGATE", DiscoveryBook.DiscoveryExperience(spot.Grade));
        bot.Count("discovery");
        bot.Note($"discovered {spot.Name} (grade {spot.Grade})", at);
    }

    /// <summary>
    /// A cruise out of the bot's port to a glitter on the world map it can see (grade up to its telescope's) or a flashing
    /// place whose pieces have grown back: the sail there (Voyage experience on the way, as every voyage) and a few tries of
    /// the sailors (ClientSession.Explore, ExpeditionRules).
    /// </summary>
    private PopulationActivity? PlanExplore(CharacterRecord record, int scene, long now, Random random)
    {
        TradePort? port = _world.PortNear(scene);
        if (port == null) return null;
        int map = port.Market.Map, grade = DiscoveryGrade(record);
        float Distance(float x, float z) => MathF.Sqrt((x - port.Market.X) * (x - port.Market.X) + (z - port.Market.Z) * (z - port.Market.Z));
        DateTime utc = DateTimeOffset.FromUnixTimeSeconds(now).UtcDateTime;
        int telescope = SurveyTelescope(record), move = Flagship(record).LevelMove;
        bool pilot = telescope >= 2 && FlagshipTier(record) >= 3 && move >= 21;
        var targets = DiscoveryData.ByScene[map].Where(s => DiscoveryBook.CanSurvey(s, grade, pilot, telescope, move) && !record.Discoveries.Contains(s.Id))
            .Select(s => (Target: "d" + s.Id, s.X, s.Z))
            .Concat(TreasureData.PieceSpots.Where(p => p.Scene == map && (!record.TreasurePieceSpots.TryGetValue(p.Id, out DateTime again) || again <= utc))
                .Select(p => (Target: "p" + p.Id, p.X, p.Z)))
            .OrderBy(t => Distance(t.X, t.Z)).Take(6).ToList();
        if (targets.Count == 0) return null;
        var (target, x, z) = targets[random.Next(targets.Count)];
        int search = target[0] == 'd' ? ExpeditionRules.Seconds(_context.Settings.World.SeaExpeditionBaseSeconds,
            DiscoveryData.ById[int.Parse(target.AsSpan(1))].Grade, record.Sailors / 2) : 6;
        long seconds = SailingSeconds(record, Distance(x, z)) + search;
        return new PopulationActivity
        {
            Kind = Explore, Scene = map, X = port.Market.X, Z = port.Market.Z, ToX = x, ToZ = z, AtSea = true,
            Start = now, End = now + seconds, ToScene = port.Scene, Target = target,
        };
    }

    private void FinishExplore(PopulationBot bot, CharacterRecord record, PopulationActivity a, long at, Random random)
    {
        if (_world.Ports.FirstOrDefault(p => p.Scene == a.ToScene) is { } home) record.LastPort = home.Scene;
        if (a.Target.Length < 2 || !int.TryParse(a.Target.AsSpan(1), out int id)) return;
        if (a.Target[0] == 'p')
        {
            // ClientSession.TryExplorePieceSpot: one to three pieces of a random kind, then the place rests PieceSpotHours
            TreasureRules rules = TreasureData.Rules;
            if (rules.PieceItems.Count == 0) return;
            record.TreasurePieceSpots[id] = DateTimeOffset.FromUnixTimeSeconds(at).UtcDateTime.AddHours(Math.Max(1, rules.PieceSpotHours));
            int amount = 1 + random.Next(3);
            if (_progress.AddItem(record, rules.PieceItems[random.Next(rules.PieceItems.Count)], amount)) bot.Count("map piece", amount);
            bot.Count("flashing place");
            return;
        }
        if (!DiscoveryData.ById.TryGetValue(id, out DiscoveryDefinition? spot) || record.Discoveries.Contains(id)) return;
        var gear = record.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values.Select(v => v.Name).ToHashSet() ?? [];
        int move = Flagship(record).LevelMove;
        bool pilot = DiscoveryGrade(record) >= 2 && move >= 21 && FlagshipTier(record) >= 3 && SurveyTelescope(record) >= 2;
        if (!spot.AtSea || !DiscoveryBook.CanSurvey(spot, DiscoveryGrade(record), pilot, SurveyTelescope(record), move) || record.Sailors < 1) return;
        int sailors = Math.Max(1, record.Sailors / 2);
        bool clue = false, rescued = false, provisioned = false;
        int protection = gear.Sum(key => ItemCatalog.Number(key, "ReduceSailorDamage"));
        for (int step = 1; step < ExpeditionRules.Steps && sailors > 0; step++)
        {
            var incident = ExpeditionRules.Incident(spot.Grade, random.Next(1000));
            switch (incident)
            {
                case ExplorationEvent.Missing:
                case ExplorationEvent.Injury:
                case ExplorationEvent.Animals:
                case ExplorationEvent.Fight:
                    int affected = ExpeditionRules.Casualties(sailors, spot.Grade, protection, random.Next(1, 4));
                    int lost = incident == ExplorationEvent.Missing ? affected :
                        incident == ExplorationEvent.Fight ? (affected + 1) / 2 : 0;
                    int healed = incident == ExplorationEvent.Fight ? (affected - lost) / 2 : 0;
                    record.SailorsWounded += affected - lost - healed;
                    record.Sailors -= affected - healed;
                    sailors -= affected - healed;
                    if (sailors == 0 && step < ExpeditionRules.Steps - 1) sailors = record.Sailors;
                    break;
                case ExplorationEvent.Provisions:
                    if (!provisioned) _progress.AddItem(record, ClientSession.ProvisionItem, ExpeditionRules.Supplies(spot, 0));
                    provisioned = true;
                    break;
                case ExplorationEvent.Fish:
                    _progress.AddItem(record, ExpeditionRules.Fish, 1);
                    break;
                case ExplorationEvent.Recruits:
                    int cap = _world.Yard.Find(Flagship(record).Model)?.Sailors ?? 0;
                    int n = Math.Min(cap - record.Sailors - record.SailorsWounded, random.Next(1, spot.Grade + 2));
                    if (n > 0) { record.Sailors += n; clue = true; }
                    break;
                case ExplorationEvent.Damage when spot.Grade >= 3:
                    if (record.ShipHull > 0) record.ShipHull = Math.Max(1, record.ShipHull - spot.Grade);
                    if (record.ShipSail > 0) record.ShipSail = Math.Max(1, record.ShipSail - spot.Grade);
                    break;
                case ExplorationEvent.Trail: clue = true; break;
                case ExplorationEvent.Rescue: rescued = true; break;
            }
        }
        int chance = ExpeditionRules.Chance(spot.Grade, 0, clue, gear.Contains(ExpeditionRules.Compass) && move >= 91,
            gear.Contains(ExpeditionRules.Ring), gear.Contains(ExpeditionRules.Necklace));
        if (sailors == 0 || !rescued && random.Next(100) >= chance) return;
        Discover(bot, record, spot, at);
        if (rescued && record.Discoveries.Contains(id))
        {
            _progress.AddItem(record, ExpeditionRules.HighKit, ExpeditionRules.RescueKits);
            _progress.AddItem(record, ExpeditionRules.RescueGift, 1);
            _progress.AddMoney(record, ExpeditionRules.RescueSilver);
        }
    }

    private bool CanAppraise(CharacterRecord record, string key) =>
        TreasureData.Art(key) != null || DiscoveryData.Pending(key, record.Discoveries,
            record.AuthenticatedDiscoveries ??= new(record.Discoveries)) != null;

    /// <summary>Discovery records and art treasures in the bag, which an identifier authenticates.</summary>
    private IEnumerable<ItemStack> Appraisable(CharacterRecord record)
        => (record.Items?.Values ?? Enumerable.Empty<ItemStack>()).Where(s => s.Amount > 0 && CanAppraise(record, s.Name));

    private PopulationActivity? PlanAppraise(CharacterRecord record, int scene, long now, Random random)
    {
        // the findings authenticators (ClientSession.IsIdentifier), the nearest by scene group
        NpcDefinition? identifier = Data.Npcs.Values.Where(npc => npc.Event.Length == 0 && ClientSession.IsIdentifier(npc) && !Data.Scenes.IsSea(npc.Scene))
            .OrderBy(npc => Math.Abs(npc.Scene / 1000 - scene / 1000)).ThenBy(npc => npc.Id).FirstOrDefault();
        return identifier == null ? null : AtNpc(Appraise, identifier, now, random, 120, 360);
    }

    /// <summary>ClientSession.Authenticate on the record: every record and art treasure in the bag for its silver and reputation.</summary>
    private void FinishAppraise(PopulationBot bot, CharacterRecord record, long at)
    {
        long silver = 0, reputation = 0;
        int records = 0;
        foreach ((int slot, ItemStack stack) in record.Items!.Where(p => CanAppraise(record, p.Value.Name)).ToList())
        {
            var authenticated = record.AuthenticatedDiscoveries ??= new(record.Discoveries);
            int units = 1;
            if (TreasureData.Art(stack.Name) is { } art)
            {
                units = stack.Amount;
                silver += (long)art.Silver * units;
                reputation += (long)art.Reputation * units;
                record.Discoveries.Add(art.Discovery);
                authenticated.Add(art.Discovery);
            }
            else
            {
                var finding = DiscoveryData.Pending(stack.Name, record.Discoveries, authenticated);
                if (finding == null) continue;
                authenticated.Add(finding.Id);
                var (paid, fame) = DiscoveryBook.AuthenticationWorth(finding);
                silver += paid;
                reputation += fame;
                if (finding.Route == "sea" && FlagshipTier(record) >= DiscoveryBook.RequiredShipTier(finding.Grade)) _progress.GainShipExperience(record, ShipAttribute.Move, DiscoveryBook.AppraisalExperience(finding.Grade));
            }
            records += units;
            if ((stack.Amount -= units) == 0) record.Items!.Remove(slot);
        }
        if (records == 0) return;
        _progress.AddMoney(record, silver);
        record.Reputation = (int)Math.Min(int.MaxValue, record.Reputation + reputation);
        bot.SilverEarned += silver;
        bot.Count("appraised", records);
        bot.Note($"had {records} discovery record(s) authenticated: {silver} silver, {reputation} reputation", at);
    }

    // ------------------------------------------------------------------ quests: the objective as a player does it

    private bool EventQuestOpen(QuestDefinition quest, long now)
        => _settings.WorldEvents && !Quiet && ClientSession.EventWindowOpen(Data.Rules.Pvp, quest.Event, LocalTime(now));

    /// <summary>A skill's level for quest minimums: special skills (merchant tasks' US_TRADE) at least 1 once known, as ClientSession.QuestAvailable.</summary>
    private int QuestSkillLevel(CharacterRecord record, string key)
        => key.StartsWith("US_", StringComparison.Ordinal) ? Math.Max(1, record.UniqueSkills.FirstOrDefault(e => e.Key == key)?.Level ?? 0) : _progress.SkillLevel(record, key);

    /// <summary>Sea Battle reach for pirate ships of a quest: a rank whose level is at most Sea Battle + 3 [estimate, docs/design/quest-gaps.md].</summary>
    private int SeaReach(CharacterRecord record) => 3 + _progress.SkillLevel(record, "SKILL_SEABATTLE");

    private List<SeaNpcDefinition>? _ladderShips;

    /// <summary>
    /// The pirates a player meets at sea, by the names quests ask for: every region's ranks in every kind ("Crete Peg Leg Armed
    /// Ship", seacombat.json Regions / Ranks / Kinds) and the named world-map ships (lured captains, flagships, world bosses with
    /// their documented hulls). seanpcs.json alone holds only the two generic pirates, so sea quests were out of a bot's reach.
    /// </summary>
    private List<SeaNpcDefinition> LadderShips()
    {
        if (_ladderShips != null) return _ladderShips;
        SeaCombatData combat = SeaContent.Load(_context.Settings);
        var ships = new List<SeaNpcDefinition>();
        int id = 980_000;
        foreach (SeaRegion region in combat.Regions)
            for (int rank = region.MinRank; rank <= region.MaxRank; rank++)
                foreach (PirateKind kind in combat.Kinds)
                    ships.Add(SeaContent.Pirate(combat, id++, 0, region.ShipPrefix, rank, kind.Name, 0, 0));
        foreach (WorldShipSpawn spawn in combat.WorldSpawns.Where(s => s.Name.Length > 0))
        {
            SeaNpcDefinition ship = SeaContent.Pirate(combat, id++, 0, spawn.Prefix, spawn.Ranks.Count > 0 ? spawn.Ranks[0] : 1, spawn.Kind, 0, 0, spawn.Name,
                spawn.Boss ? combat.Boss : spawn.Elite ? combat.Elite : null);
            if (spawn.Hull > 0) { ship.Hull = spawn.Hull; ship.HitExperiencePercent = 100; }
            ships.Add(ship);
        }
        return _ladderShips = ships;
    }


    private readonly Dictionary<string, (MonsterDefinition[] Land, SeaNpcDefinition[] Sea)> _preyByName = new(StringComparer.Ordinal);

    /// <summary>The land monsters and sea NPCs a quest target name means (QuestNames.Matches), strongest first; cached by name.</summary>
    private (MonsterDefinition[] Land, SeaNpcDefinition[] Sea) PreyNamed(string name)
    {
        if (_preyByName.TryGetValue(name, out var known)) return known;
        var found = (_world.Grounds.SelectMany(g => g.Monsters).Where(m => QuestNames.Matches(name, m.Name)).Distinct().OrderByDescending(m => m.Level).ToArray(),
            SeaNpcs.Load(_context.Settings).Ships.Concat(LadderShips()).Where(s => QuestNames.Matches(name, s.Name)).OrderByDescending(s => s.Level).ToArray());
        _preyByName[name] = found;
        return found;
    }

    private List<(MonsterDefinition? Land, SeaNpcDefinition? Sea, int Count)>? KillTargets(CharacterRecord record, QuestDefinition quest)
    {
        var wanted = quest.Targets.Count > 0
            ? quest.Targets.Select(t => (t.Name, Math.Max(1, t.Amount))).ToList()
            : [(Data.Monsters.TryGetValue(quest.Target, out MonsterDefinition? byId) ? byId.Name : quest.TargetName, Math.Max(1, quest.Count))];
        int max = MaxMonsterLevel(record), sea = SeaReach(record);
        var result = new List<(MonsterDefinition?, SeaNpcDefinition?, int)>();
        foreach ((string name, int count) in wanted)
        {
            if (name.Length == 0) return null;
            (MonsterDefinition[] lands, SeaNpcDefinition[] ships) = PreyNamed(name);
            // only what counts for this target, not for another one of the quest (849: no Viking Lords for the "Vikings")
            bool Meant(string prey) => quest.Targets.Count < 2 || QuestNames.CountsFor(quest, name, prey);
            MonsterDefinition? land = lands.FirstOrDefault(m => m.Level <= max && Meant(m.Name));
            if (land != null) { result.Add((land, null, count)); continue; }
            SeaNpcDefinition? ship = ships.FirstOrDefault(s => s.Level <= sea && Meant(s.Name));
            if (ship == null) return null;
            result.Add((null, ship, count));
        }
        return result;
    }

    private List<(string Item, int Count)> BringItems(QuestDefinition quest)
        => quest.Requires.Count > 0 ? quest.Requires.Select(i => (i.Name, Math.Max(1, i.Amount))).ToList() : [(quest.Item, Math.Max(1, quest.Count))];

    /// <summary>The land monsters a quest article drops from (QuestDrop: its scenes, or any land monster), in reach.</summary>
    private (MonsterDefinition Monster, int Chance)? DropPrey(CharacterRecord record, QuestDefinition quest, string item)
    {
        int max = MaxMonsterLevel(record);
        QuestDrop? drop = quest.Drops.FirstOrDefault(d => d.Item == item && d.ChancePercent > 0);
        if (drop != null)
            return _world.Grounds.Where(g => drop.Scenes.Count == 0 || drop.Scenes.Contains(g.Scene)).SelectMany(g => g.Monsters)
                .Where(m => m.Level <= max && (drop.Monster.Length == 0 || TargetNames.SameCreature(drop.Monster, m.Name))).OrderByDescending(m => m.Level).FirstOrDefault() is { } prey ? (prey, Math.Max(1, drop.ChancePercent)) : null;
        // the monsters' own loot (742 Crab Pincers from the crabs, 745 wool from the goats): the weakest in reach that drops it
        return _world.Grounds.SelectMany(g => g.Monsters).Where(m => m.Level <= max)
            .Select(m => (Monster: m, Drop: _world.Gameplay.LootFor(m).FirstOrDefault(d => d.Item == item && d.ChancePercent > 0)))
            .Where(x => x.Drop != null).OrderBy(x => x.Monster.Level).ThenBy(x => x.Monster.Id)
            .Select(x => ((MonsterDefinition, int)?)(x.Monster, Math.Max(1, x.Drop!.ChancePercent))).FirstOrDefault();
    }

    private bool QuestDoable(CharacterRecord record, QuestDefinition quest) => quest.Kind switch
    {
        // a lesson at the Skill Tutor costs a simulated captain no more than a talk
        QuestKind.Talk or QuestKind.Visit or QuestKind.Deliver or QuestKind.Learn => true,
        QuestKind.Discovery when quest.RaiderTier > 0 => _world.Yard.Find(Flagship(record).Model)?.Kind == 2
            && FlagshipTier(record) >= quest.RaiderTier,
        QuestKind.Discovery => quest.Id != 95103 && quest.Findings.Count > 0 && quest.Requires.Count == 0
            && quest.Findings.All(id => record.AuthenticatedDiscoveries?.Contains(id) == true)
            && quest.Ports.All(record.Discoveries.Contains),
        QuestKind.Kill => KillTargets(record, quest) != null && (quest.Requires.Count == 0 || ArticlesObtainable(record, quest)),
        QuestKind.Bring => ArticlesObtainable(record, quest),
        // a boarding: a ship of the name in reach, a hook, crew to send over (ClientSession: US_HOOK and the deck fight)
        QuestKind.Board => BoardPrey(record, quest) != null,
        // a dig: the cross exists and its guardians are no match for the bot's level
        QuestKind.Dig => DigGuardians(record, quest) != null,
        // a deposit at the bank: the simulated captain keeps the silver anyway
        QuestKind.Deposit => record.Money + record.Bank >= quest.Count,
        _ => QuestDoableRest(record, quest),
    };

    private bool ArticlesObtainable(CharacterRecord record, QuestDefinition quest) => BringItems(quest).All(need =>
        {
            int missing = need.Count - _progress.Count(record, need.Item);
            return missing <= 0 || MarketPrice(record, need.Item) is { } market && market * missing <= record.Money / 3
                   || DropPrey(record, quest, need.Item) != null
                   || _world.ShopItems.Contains(need.Item) && (long)Data.PriceOf(need.Item) * missing <= record.Money / 3;
        });

    /// <summary>
    /// The cheapest a trader sells the goods for, when the bot may buy them (TradeRules.MayPurchase: Purchasing): a player
    /// buys a Bring quest's trade goods (70702 Court Purchase: 150 Beer, Vodka, Jewelry, Leather) rather than hunting the odd
    /// drop of them. Null when no trader sells them to him.
    /// </summary>
    private long? MarketPrice(CharacterRecord record, string item)
    {
        if (!TradeRules.MayPurchase(item, Learned(record, "US_TRADE"))) return null;
        var prices = _world.Ports.Where(p => p.Market.Produces.ContainsKey(item)).Select(p => (long)BuyPrice(p, item)).ToList();
        return prices.Count == 0 ? null : prices.Min();
    }

    private bool QuestDoableRest(CharacterRecord record, QuestDefinition quest) => quest.Kind switch
    {
        // a simulated captain worth twice the sum has earned it on the way (nothing notes his wealth when he takes the task)
        QuestKind.Earn when quest.Gain => (long)record.Money + record.Bank >= 2L * quest.Count,
        QuestKind.Earn => record.Money >= quest.Count,
        QuestKind.Skill => QuestSkillLevel(record, quest.Skill) >= quest.Count,
        QuestKind.Level => (quest.Skill == "TOTAL" ? _progress.TotalLevel(record) : _progress.VocationLevel(record)) >= quest.Count,
        QuestKind.Rank => record.Rank >= quest.Count,
        _ => false,
    };

    /// <summary>A Board quest's ship in the bot's sea reach (the deck fight is fought against her captain and crew).</summary>
    private SeaNpcDefinition? BoardPrey(CharacterRecord record, QuestDefinition quest)
        => quest.TargetName.Length == 0 ? null : PreyNamed(quest.TargetName).Sea.FirstOrDefault(s => s.Level <= SeaReach(record));

    /// <summary>A Dig quest's guardians (none for an unguarded cross), or null when the cross is unknown or they outclass the bot.</summary>
    private List<MonsterDefinition>? DigGuardians(CharacterRecord record, QuestDefinition quest)
    {
        if (!TreasureBook.For(_context.Settings).Spots.TryGetValue(quest.Spot, out TreasureSpot? spot)) return null;
        var guards = Guardians(spot).ToList();
        return guards.All(m => m.Level <= MaxMonsterLevel(record) + 2) ? guards : null;
    }

    /// <summary>Minutes of hunting a quest asks for: its kills, or the kills until its quest articles drop.</summary>
    private double QuestHuntMinutes(CharacterRecord record, QuestDefinition quest)
    {
        double seconds = 0;
        if (quest.Kind == QuestKind.Kill && KillTargets(record, quest) is { } targets)
            foreach ((MonsterDefinition? land, SeaNpcDefinition? _, int count) in targets)
                seconds += count * (land != null ? Fight(record, land).KillSeconds : 240);
        if (quest.Kind == QuestKind.Board) seconds += Math.Max(1, quest.Count) * 360;
        if (quest.Kind == QuestKind.Dig && DigGuardians(record, quest) is { } guardians)
            seconds += 120 + guardians.Sum(m => Fight(record, m).KillSeconds);
        if (quest.Kind == QuestKind.Bring || quest.Kind == QuestKind.Kill && quest.Requires.Count > 0)
            foreach ((string item, int count) in BringItems(quest))
            {
                int missing = count - _progress.Count(record, item);
                if (missing > 0 && MarketPrice(record, item) is { } market && market * missing <= record.Money) { seconds += 1200; continue; }
                if (missing <= 0 || DropPrey(record, quest, item) is not { } source) continue;
                seconds += missing * 100.0 / source.Chance * Fight(record, source.Monster).KillSeconds;
            }
        return seconds / 60;
    }

    /// <summary>
    /// The quest's objective as ClientSession plays it out: Kill quests fight every kill (CountKill: the targets' names, land
    /// or sea), Bring quests hunt the quest articles that drop (RollQuestDrops), buy what shops sell and hand everything in
    /// (CompleteQuest takes the articles). False when the bot was knocked out or sunk, or the articles did not drop.
    /// </summary>
    private bool DoQuestObjective(PopulationBot bot, CharacterRecord record, QuestDefinition quest, long at, Random random)
    {
        string skill = _progress.FightSkill(record);
        if (quest.Kind == QuestKind.Kill)
        {
            if (KillTargets(record, quest) is not { } targets) return false;
            foreach ((MonsterDefinition? land, SeaNpcDefinition? ship, int count) in targets)
                for (int i = 0; i < count; i++)
                    if (land != null ? !KillOne(bot, record, land, Fight(record, land).DamagePerKill / Math.Max(1, MaxHp(record)), skill, at, random)
                                     : !SinkOne(bot, record, ship!, at, random))
                        return false;
            // the target's own trophy comes with the kill (60701: the head of Anubis)
            foreach (QuestDrop drop in quest.Drops.Where(d => d.Monster.Length > 0 && random.Next(100) < d.ChancePercent && _progress.Count(record, d.Item) == 0))
                _progress.AddItem(record, drop.Item, 1, FoundGoods.Is(drop.Item));
            // the articles to bring along (742 Crab Pincers, 745 wool) are had like a Bring quest's
            if (quest.Requires.Count == 0) return true;
        }
        else if (quest.Kind == QuestKind.Board)
        {
            if (BoardPrey(record, quest) is not { } ship) return false;
            for (int i = 0; i < Math.Max(1, quest.Count); i++)
                if (!BoardOne(bot, record, ship, at, random)) return false;
            return true;
        }
        else if (quest.Kind == QuestKind.Dig)
        {
            // the cross reached, its guardians fought (ClientSession.DigForQuest wakes them at the first dig), the find taken home
            if (DigGuardians(record, quest) is not { } guardians) return false;
            // a player stocks up before a dig and drinks through the guardians' fight (the guardians come together)
            StockPotions(record);
            foreach (MonsterDefinition guard in guardians)
            {
                double share = Fight(record, guard).DamagePerKill / Math.Max(1, MaxHp(record));
                bot.Hp = Math.Max(bot.Hp, 0.85);
                while (bot.Hp < share * 1.5 && DrinkHpPotion(record)) bot.Hp += 1;
                bool won = KillOne(bot, record, guard, share, skill, at, random);
                bot.Hp = Math.Min(bot.Hp, 1);
                if (!won)
                {
                    bot.Note($"the guardians of quest {quest.Id}'s dig (L{guard.Level}, {Fight(record, guard).DamagePerKill / Math.Max(1, MaxHp(record)):P0} of its HP a kill) were too strong", at);
                    return false;
                }
            }
            bot.Note($"dug at treasure spot {quest.Spot} for quest {quest.Id}", at);
            return true;
        }
        else if (quest.Kind != QuestKind.Bring) return true;
        List<(string Item, int Count)> items = BringItems(quest);
        foreach ((string item, int count) in items)
        {
            int missing = count - _progress.Count(record, item);
            if (missing > 0 && MarketPrice(record, item) is { } market && market * missing <= record.Money)
            {
                // bought from a trader (a short voyage at most: QuestHuntMinutes) and handed straight in
                _progress.AddMoney(record, -market * missing);
                _progress.AddItem(record, item, missing);
                missing = 0;
            }
            if (missing > 0 && DropPrey(record, quest, item) is { } source)
            {
                (MonsterDefinition prey, int chance) = source;
                double hpShare = Fight(record, prey).DamagePerKill / Math.Max(1, MaxHp(record));
                for (int kill = 0; missing > 0 && kill < count * 300 / chance + 5; kill++)
                {
                    if (!KillOne(bot, record, prey, hpShare, skill, at, random)) return false;
                    if (random.Next(100) < chance && _progress.AddItem(record, item, 1)) missing--;
                }
            }
            if (missing > 0)
            {
                long price = (long)Data.PriceOf(item) * missing;
                if (!_world.ShopItems.Contains(item) || price > record.Money) return false;
                // bought at a shop and handed straight in
                _progress.AddMoney(record, -price);
            }
        }
        foreach ((string item, int count) in items)
            _progress.RemoveItem(record, item, count);
        return true;
    }

    /// <summary>A pirate ship of a quest sunk: its hull in Sea Battle experience (SeaBattleExperiencePerDamage), its silver,
    /// a piece now and then; a small risk of going down instead (the sea hunt's).</summary>
    private bool SinkOne(PopulationBot bot, CharacterRecord record, SeaNpcDefinition ship, long at, Random random)
    {
        int sea = Math.Max(1, _progress.SkillLevel(record, "SKILL_SEABATTLE"));
        if (random.NextDouble() < 0.03 / Math.Sqrt(sea))
        {
            bot.Sinkings++;
            bot.Hp = 0.3;
            AchievementMeasures.Count(record, "wrecked");
            bot.Note($"sunk by the {ship.Name}", at);
            return false;
        }
        _progress.GainExperience(record, "SKILL_SEABATTLE", (long)ship.Hull * Skills.SeaBattleExperiencePerDamage * Math.Max(0, ship.HitExperiencePercent) / 100);
        _progress.AddMoney(record, ship.Gold);
        bot.SilverEarned += ship.Gold;
        record.ShipsSunk++;
        DeedSunk(record, ship);
        OnShipSunk(bot, record, at, random);
        return true;
    }

    /// <summary>One lasting HP potion out of the bag (StockPotions' kind), false when none is left.</summary>
    private bool DrinkHpPotion(CharacterRecord record)
    {
        ItemStack? potion = record.Items?.Values.FirstOrDefault(s => s.Amount > 0 && Data.Items.Goods.TryGetValue(s.Name, out GoodsDefinition? g) && g.Heal > 0 && !g.Instant);
        if (potion == null) return false;
        _progress.RemoveItem(record, potion.Name, 1);
        return true;
    }

    /// <summary>An NPC ship of a Board quest taken on deck: a sinking's pay (her hull in Sea Battle EXP, her silver) with the
    /// deck fight's greater risk: the boarding lost, the bot is taken back to port with a battered crew.</summary>
    private bool BoardOne(PopulationBot bot, CharacterRecord record, SeaNpcDefinition ship, long at, Random random)
    {
        int sea = Math.Max(1, _progress.SkillLevel(record, "SKILL_SEABATTLE"));
        if (random.NextDouble() < 0.06 / Math.Sqrt(sea))
        {
            bot.Sinkings++;
            bot.Hp = 0.3;
            AchievementMeasures.Count(record, "wrecked");
            bot.Note($"beaten on the deck of the {ship.Name}", at);
            return false;
        }
        _progress.GainExperience(record, "SKILL_SEABATTLE", (long)ship.Hull * Skills.SeaBattleExperiencePerDamage * Math.Max(0, ship.HitExperiencePercent) / 100);
        _progress.AddMoney(record, ship.Gold);
        bot.SilverEarned += ship.Gold;
        record.ShipsSunk++;
        DeedSunk(record, ship);
        AchievementMeasures.Count(record, "boarding");
        bot.Note($"boarded and took the {ship.Name}", at);
        return true;
    }

    // ------------------------------------------------------------------ world events: the turn-ins

    private static string PeriodKey(string once, DateTime now) => once switch
    {
        "day" => now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        "month" => now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
        "event" => now.ToString("yyyy", System.Globalization.CultureInfo.InvariantCulture),
        _ => "",
    };

    /// <summary>
    /// At a running event's NPC (ClientSession.TurnIn): a turn-in the bot can make alone - not done this period, its articles
    /// carried, its event monsters hunted (fought here, as the event's hunt) - for the turn-in's articles, silver, reputation and
    /// experience. A bot that cannot make one only looks in.
    /// </summary>
    private void FinishEvent(PopulationBot bot, CharacterRecord record, PopulationActivity a, long at, Random random)
    {
        DateTime now = LocalTime(at);
        string year = now.ToString("yyyy", System.Globalization.CultureInfo.InvariantCulture);
        int max = MaxMonsterLevel(record) + 2;
        var choices = new List<(GameEventDefinition Event, int Index)>();
        foreach (GameEventDefinition definition in EventDirectory.Of(_context).Running)
            for (int index = 0; index < definition.TurnIns.Count; index++)
            {
                EventTurnIn turnIn = definition.TurnIns[index];
                string period = PeriodKey(turnIn.Once, now);
                if (turnIn.Party > 0 || period.Length > 0 && record.EventProgress.GetValueOrDefault($"turnin:{definition.Key}:{index}") == period) continue;
                if (turnIn.Needs.Any(n => _progress.Count(record, n.Key) < n.Value)) continue;
                if (turnIn.Kills.Any(k => definition.Monsters.FirstOrDefault(m => m.Key == k) is not { } m || !Data.Monsters.TryGetValue(m.Id, out MonsterDefinition? md) || md.Level > max)) continue;
                choices.Add((definition, index));
            }
        if (choices.Count == 0)
        {
            bot.Note("looked in at the event", at);
            return;
        }
        (GameEventDefinition ev, int pick) = choices[random.Next(choices.Count)];
        EventTurnIn chosen = ev.TurnIns[pick];
        string skill = _progress.FightSkill(record);
        foreach (string key in chosen.Kills)
        {
            if (record.EventProgress.GetValueOrDefault($"kill:{ev.Key}:{key}") == year) continue;
            MonsterDefinition prey = Data.Monsters[ev.Monsters.First(m => m.Key == key).Id];
            if (!KillOne(bot, record, prey, Fight(record, prey).DamagePerKill / Math.Max(1, MaxHp(record)), skill, at, random)) return;
            record.EventProgress[$"kill:{ev.Key}:{key}"] = year;
        }
        var gifts = new Dictionary<string, int>(chosen.Items);
        if (chosen.ItemsBySex.TryGetValue(CharacterSex.IsFemale(record) ? "Female" : "Male", out Dictionary<string, int>? bySex))
            foreach ((string item, int count) in bySex) gifts[item] = gifts.GetValueOrDefault(item) + count;
        if (chosen.RandomItem.Count > 0)
        {
            string item = chosen.RandomItem[random.Next(chosen.RandomItem.Count)];
            gifts[item] = gifts.GetValueOrDefault(item) + 1;
        }
        if (gifts.Count > 0 && _progress.FreeSlots(record) < gifts.Count) return;
        foreach ((string item, int count) in chosen.Needs) _progress.RemoveItem(record, item, count);
        foreach ((string item, int count) in gifts) _progress.AddItem(record, item, count, FoundGoods.Is(item));
        if (chosen.Silver > 0)
        {
            _progress.AddMoney(record, chosen.Silver);
            bot.SilverEarned += chosen.Silver;
        }
        record.Reputation += chosen.Reputation;
        foreach ((string key, long amount) in chosen.Experience) _progress.GainExperience(record, key, amount);
        string done = PeriodKey(chosen.Once, now);
        if (done.Length > 0) record.EventProgress[$"turnin:{ev.Key}:{pick}"] = done;
        bot.Count("event turn-in");
        bot.Note($"turned in at the {ev.Title}", at);
    }

    // ------------------------------------------------------------------ arena: a match against another character

    /// <summary>A fighter's weight in a match [estimate]: the fighting skill twice, the bare hands, the weapon's attack and the
    /// worn defence, as the land arena's damage race (CombatRules.Raw of attack against defence) rewards them.</summary>
    private double ArenaStrength(CharacterRecord record)
    {
        string fight = _progress.FightSkill(record);
        return 2.0 * _progress.SkillLevel(record, fight) + _progress.SkillLevel(record, "SKILL_HAND") + _progress.WeaponAttack(record)
               + _progress.WornDefence(record, 2) + _progress.WornDefence(record, 3) + 10;
    }

    /// <summary>
    /// A 1-v-1 land match (ArenaDirectory.Join / Finish) against another online abstract character of the same level band
    /// (total level within 20 %, at least 5): the winner takes WinPoints and WinSilver, the loser LosePoints, both records count
    /// the result, and a live match goes into the arena history (the 0.70 arena windows). Nobody in the band: no match.
    /// </summary>
    private void FightArena(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        int mine = _progress.TotalLevel(record);
        int band = Math.Max(5, mine / 5);
        (PopulationBot Bot, CharacterRecord Record) rival = (Peers?.Invoke() ?? [])
            .Where(p => p.Bot != bot && p.Bot.Online && p.Record != record && Math.Abs(_progress.TotalLevel(p.Record) - mine) <= band && _progress.TotalLevel(p.Record) >= 20)
            .OrderBy(_ => random.Next()).FirstOrDefault();
        if (rival.Bot == null)
        {
            bot.Note("waited in the arena queue: nobody of its level", at);
            return;
        }
        double a = ArenaStrength(record), b = ArenaStrength(rival.Record);
        bool won = random.NextDouble() < a * a / (a * a + b * b);
        (CharacterRecord winner, CharacterRecord loser) = won ? (record, rival.Record) : (rival.Record, record);
        winner.ArenaPoints += ArenaDirectory.WinPoints;
        winner.ArenaWins++;
        _progress.AddMoney(winner, ArenaDirectory.WinSilver);
        loser.ArenaPoints += ArenaDirectory.LosePoints;
        loser.ArenaLosses++;
        bot.Count(won ? "arena win" : "arena loss");
        rival.Bot.Count(won ? "arena loss" : "arena win");
        if (won) bot.SilverEarned += ArenaDirectory.WinSilver;
        else rival.Bot.SilverEarned += ArenaDirectory.WinSilver;
        bot.Note($"{(won ? "beat" : "lost to")} {rival.Record.Name} in the arena", at);
        rival.Bot.Note($"{(won ? "lost to" : "beat")} {record.Name} in the arena", at);
        // the arena history window lists live matches (not head starts and catch-ups, which would flood it)
        if (!Quiet && at >= CapFrom)
            Systems070Directory.Of(_context).RecordMatch(0, [record.Name], [rival.Record.Name], won ? 1 : 2, won ? 1 : 0, won ? 0 : 1);
    }
}
