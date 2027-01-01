using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Treasure hunting after the player guide "TREASURES GUIDE" (IGG English forum, EmptySun 2008-02-17 [medium]; TreasureBook,
/// docs/systems-070.md "Treasure hunting"):
/// - map pieces of four kinds drop from land monsters and NPC ships and lie at the flashing places at sea (Explore there);
/// - the Barcelona Treasure Hunter puts at least 6 pieces of one kind together (at most 60) for 1,500 x pieces^2 silver:
///   6 make a level 1 map, 12+ may make level 2, 24+ level 3, 50+ level 4;
/// - using the map shows it (script line "TreasureMap", the 0.70 dlgTreasureMap); level 1 maps name the place, level 2+
///   only once an authenticator (Adatol, Philhouse, Cathelin, Butcher Li, Pamafes) has read it for 200,000;
/// - Explore on land (20 SP) answers "Something is strange in the &lt;direction&gt;" close to the cross, "Right location, try
///   again" elsewhere in the right place, "Seems to be nothing here" in a wrong one, and digs at the cross: guarded
///   treasures wake their guardians first;
/// - art treasures are discoveries (finding_conch) that an identifier pays the guide's Rep and Money for.
/// </summary>
public sealed partial class ClientSession
{
    public const int TreasureHunterOption = 660;
    public const int TreasureAuthenticateOption = 661;
    /// <summary>Put together all pieces (at most 60) of kind n: option FirstTreasureCombineOption + n (0-3).</summary>
    public const int FirstTreasureCombineOption = 662;
    private const float TreasureNpcReach = 12f;

    public TreasureBook Treasures => TreasureBook.For(Context.Settings);

    /// <summary>The map records, kept in step with the TreasureMap articles owned (maps traded, mailed or given by a GM get a
    /// treasure of their level when first looked at; maps gone from the bags lose their record).</summary>
    public List<TreasureMapRecord> TreasureMaps
    {
        get
        {
            TreasureBook book = Treasures;
            List<TreasureMapRecord> maps = Character.TreasureMaps;
            for (int level = 1; level <= book.Rules.MapItems.Count; level++)
            {
                int owned = Owned(book.Rules.MapItems[level - 1]);
                int recorded = maps.Count(m => m.Level == level);
                for (; recorded > owned; recorded--) maps.Remove(maps.Where(m => m.Level == level).OrderBy(m => m.Authenticated).First());
                for (; recorded < owned; recorded++)
                    if (NewTreasureMap(level, Random.Shared.Next(Math.Max(1, book.Rules.PieceItems.Count))) is { } made) maps.Add(made);
                    else break;
            }
            return maps;
        }
    }

    /// <summary>A treasure map that leaves the character takes along what it shows, read or not (a reading costs
    /// AuthenticateCost silver). Of several of one level the unread ones go first. Call it right before the maps are taken
    /// out of the bag.</summary>
    private ItemStack WithReadings(ItemStack part)
    {
        int level = Treasures.Present ? Treasures.MapLevel(part.Name) : 0;
        if (level <= 0) return part;
        part.Maps = TreasureMaps.Where(m => m.Level == level).OrderBy(m => m.Authenticated).Take(part.Amount).ToList();
        foreach (TreasureMapRecord map in part.Maps) Character.TreasureMaps.Remove(map);
        return part;
    }

    /// <summary>Maps arrived in the bag: their records are the character's now.</summary>
    private void KeepReadings(ItemStack arrived)
    {
        if (arrived.Maps == null) return;
        Character.TreasureMaps.AddRange(arrived.Maps.Take(arrived.Amount));
        arrived.Maps = null;
    }

    // guide: "Level of map does not equate level of treasure": own level, else lower [estimate: the split] (TreasureBook.NewMap,
    // shared with the population bots)
    private TreasureMapRecord? NewTreasureMap(int level, int material) => MapForTask(level, material, Random.Shared) ?? Treasures.NewMap(level, material, Random.Shared);

    private bool NearTreasureNpc(int target)
    {
        if (Mover == null || !Context.Data.Npcs.TryGetValue(target, out NpcDefinition? npc) || npc.Scene != Scene) return false;
        (float x, float z) = Mover.Now();
        return MathF.Sqrt((npc.X - x) * (npc.X - x) + (npc.Z - z) * (npc.Z - z)) <= TreasureNpcReach;
    }

    /// <summary>Treasure Hunter and authenticator options; true when handled.</summary>
    public bool HandleTreasureOption(int target, int option)
    {
        TreasureBook book = Treasures;
        int pieceKinds = book.Rules.PieceItems.Count;
        bool hunter = option == TreasureHunterOption || option >= FirstTreasureCombineOption && option < FirstTreasureCombineOption + pieceKinds;
        if (!hunter && option != TreasureAuthenticateOption) return false;
        if (!book.Present) return false;
        string reply;
        if (hunter && target != book.Npcs.Hunter || !hunter && !book.Npcs.Authenticators.Contains(target) || !NearTreasureNpc(target))
            reply = "Come closer.";
        else if (option == TreasureHunterOption)
        {
            ShowTreasureHunter(target);
            return true;
        }
        else if (hunter) reply = CombineTreasurePieces(option - FirstTreasureCombineOption);
        else reply = AuthenticateTreasureMap();
        Send(NpcMenuPacket(target,
        [
            (DialogueEntry.Text, 0, reply),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(treasure dialogue)");
        return true;
    }

    private void ShowTreasureHunter(int target)
    {
        TreasureRules rules = Treasures.Rules;
        var entries = new List<(DialogueEntry, int, string)>
        {
            (DialogueEntry.Text, 0, $"Bring me at least {rules.MinPieces} pieces of one kind and I put them together to a level 1 map. "
                + $"With {rules.LevelThresholds.ElementAtOrDefault(1)} pieces or more it may be a level 2 map, with {rules.LevelThresholds.ElementAtOrDefault(2)} level 3, with {rules.LevelThresholds.ElementAtOrDefault(3)} level 4. "
                + $"I take at most {rules.MaxPieces} pieces. "
                + $"My price grows with the pieces: {rules.Cost(rules.MinPieces):N0} silver for {rules.MinPieces}, {rules.Cost(rules.MaxPieces):N0} silver for {rules.MaxPieces}."),
        };
        for (int kind = 0; kind < rules.PieceItems.Count; kind++)
        {
            int owned = Owned(rules.PieceItems[kind]);
            if (owned < rules.MinPieces) continue;
            int used = Math.Min(owned, rules.MaxPieces);
            entries.Add((DialogueEntry.Option, FirstTreasureCombineOption + kind,
                $"Put together {used} {Context.Data.NameOf(rules.PieceItems[kind])} ({rules.Cost(used):N0} silver)"));
        }
        if (entries.Count == 1) entries.Add((DialogueEntry.Text, 0, "You carry no kind of piece six times over."));
        entries.Add((DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"));
        Send(NpcMenuPacket(target, entries), "(treasure hunter)");
    }

    /// <summary>Puts all pieces of one kind (at most 60) together into a treasure map.</summary>
    public string CombineTreasurePieces(int kind)
    {
        TreasureBook book = Treasures;
        TreasureRules rules = book.Rules;
        if (kind < 0 || kind >= rules.PieceItems.Count) return "I know no such pieces.";
        string piece = rules.PieceItems[kind];
        int pieces = Math.Min(Owned(piece), rules.MaxPieces);
        if (pieces < rules.MinPieces) return $"I need at least {rules.MinPieces} {Context.Data.NameOf(piece)} (you have {Owned(piece)}).";
        long cost = rules.Cost(pieces);
        if (Money < cost) return $"Putting {pieces} pieces together costs {cost:N0} silver coins; you have {Money:N0}.";
        int level = rules.RollMapLevel(pieces, Random.Shared);
        string map = rules.MapItems[Math.Min(level, rules.MapItems.Count) - 1];
        if (!HasRoomFor(map)) return "Your bag is full.";
        List<TreasureMapRecord> maps = TreasureMaps;
        TakeOwned(piece, pieces, "(treasure map pieces put together)");
        SetMoney(Money - cost);
        if (NewTreasureMap(level, kind) is not { } record) return "These pieces lead nowhere.";
        if (!ReceiveIntoBag(map, Context.Data.PhotoOf(map), 1, "(treasure map)")) return "Your bag is full.";
        maps.Add(record);
        AnnounceGain(map, 1);
        Save();
        Log.Info(Tag, $"{Name} puts {pieces} {piece} together for {cost} silver: level {level} map to {record.Treasure} (spot {record.Spot})");
        return $"Here is your treasure map: level {level}. " + (level <= 1
            ? "A level 1 map shows plainly where it leads: right-click it to look."
            : "A map of this level does not tell where it leads: an authenticator reads it for you, or compare it with your maps (Ctrl+M).");
    }

    /// <summary>The first unauthenticated map of level 2 or higher is read for 200,000 silver.</summary>
    public string AuthenticateTreasureMap()
    {
        TreasureRules rules = Treasures.Rules;
        TreasureMapRecord? map = TreasureMaps.Where(m => !m.Authenticated).OrderByDescending(m => m.Level).FirstOrDefault();
        if (map == null) return TreasureMaps.Count == 0 ? "You carry no treasure map." : "Your maps need no reading: they show where they lead.";
        if (Money < rules.AuthenticateCost) return $"I read a map for {rules.AuthenticateCost:N0} silver coins; you have {Money:N0}.";
        SetMoney(Money - rules.AuthenticateCost);
        map.Authenticated = true;
        Save();
        ShowTreasureMap(map);
        return $"Your level {map.Level} map leads to {TreasureMapPlace(map)}. Look for the yellow mark.";
    }

    private string TreasureMapPlace(TreasureMapRecord map)
    {
        if (!Treasures.Spots.TryGetValue(map.Spot, out TreasureSpot? spot)) return "nowhere I know";
        string key = Context.Data.SceneNameKeyOf(spot.Scene);
        string name = key.Length > 0 ? Context.Data.NameOf(key) : "";
        return $"{(name.Length > 0 && name != key ? name : "scene " + spot.Scene)} ({spot.X:F0}, {spot.Z:F0})";
    }

    /// <summary>Right-click on a treasure map: the 0.70 dlgTreasureMap window (script line
    /// "TreasureMap &lt;level&gt; &lt;material&gt; &lt;scene&gt; &lt;x&gt; &lt;z&gt; &lt;known&gt;").</summary>
    private bool TryViewTreasureMap(ItemStack item)
    {
        int level = Treasures.MapLevel(item.Name);
        if (level <= 0) return false;
        TreasureMapRecord? map = TreasureMaps.Where(m => m.Level == level).OrderByDescending(m => m.Authenticated).FirstOrDefault();
        if (map == null)
        {
            SystemMessage("The map is too worn to read.");
            return true;
        }
        ShowTreasureMap(map);
        return true;
    }

    private void ShowTreasureMap(TreasureMapRecord map)
    {
        if (!Treasures.Spots.TryGetValue(map.Spot, out TreasureSpot? spot)) return;
        bool known = map.Level <= 1 || map.Authenticated;
        Send(UiPackets.Custom(FormattableString.Invariant($"TreasureMap {map.Level} {map.Material} {spot.Scene} {spot.X:F1} {spot.Z:F1} {(known ? 1 : 0)}")), "(treasure map)");
        if (known) SystemMessage($"The map shows {TreasureMapPlace(map)}.", SystemMessageKind.Prompt);
    }

    /// <summary>True when the player stands within the dig radius of a treasure map's or a Dig quest's cross in this scene: the
    /// magnifier then digs there before it works the district he stands in (Storm Coast 3/5's cross in Seville City lies in a
    /// Timber Felling District, in-game check 2026-12-23).</summary>
    public bool AtACross()
    {
        if (Mover == null || AtSea || !Treasures.Present) return false;
        (float x, float z) = Mover.Now();
        float radius = Treasures.Rules.DigRadius;
        bool Near(TreasureSpot s) => s.Scene == Scene && MathF.Sqrt((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z)) <= radius;
        return OpenDigs().Any(d => Near(d.Spot)) || TreasureMaps.Any(m => Treasures.Spots.TryGetValue(m.Spot, out TreasureSpot? s) && Near(s));
    }

    /// <summary>True when a treasure map's or a Dig quest's cross lies near enough for a hint: the magnifier then looks for the treasure, not
    /// for the ore or wood of the district the player crosses.</summary>
    public bool NearACross()
    {
        if (Mover == null || AtSea || !Treasures.Present) return false;
        (float x, float z) = Mover.Now();
        float radius = Treasures.Rules.HintRadius;
        bool Near(TreasureSpot s) => s.Scene == Scene && MathF.Sqrt((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z)) <= radius;
        return OpenDigs().Any(d => Near(d.Spot)) || TreasureMaps.Any(m => Treasures.Spots.TryGetValue(m.Spot, out TreasureSpot? s) && Near(s));
    }

    /// <summary>Whole sentences: "in the {0}" with a translated direction reads wrong in most languages.</summary>
    internal static string StrangeIn(string direction) => direction switch
    {
        "north" => "Something is strange in the north.",
        "south" => "Something is strange in the south.",
        "east" => "Something is strange in the east.",
        _ => "Something is strange in the west.",
    };

    /// <summary>The land Explore skill: 20 SP, a hint, or the dig at the cross. False when there is nothing to explore for (no
    /// treasure map), so the magnifier keeps its plain search.</summary>
    public bool TreasureExplore(bool always)
    {
        if (Mover == null || AtSea) return false;
        TreasureBook book = Treasures;
        if (!book.Present) return false;
        List<TreasureMapRecord> maps = TreasureMaps;
        // a Dig quest's cross in this scene: Explore digs it like a map's (ClientSession.Quests DigForQuest)
        var digs = OpenDigs().ToList();
        if (maps.Count == 0 && digs.Count == 0 && !always) return false;
        if (Sp < book.Rules.ExploreSp)
        {
            SystemMessage($"Exploring takes {book.Rules.ExploreSp} SP.", SystemMessageKind.Prompt);
            return true;
        }
        SetSp(Sp - book.Rules.ExploreSp);
        (float x, float z) = Mover.Now();
        var quested = digs.Select(d => (d.Quest, d.Progress, d.Spot, Distance: MathF.Sqrt((d.Spot.X - x) * (d.Spot.X - x) + (d.Spot.Z - z) * (d.Spot.Z - z))))
            .OrderBy(d => d.Distance).FirstOrDefault();
        if (digs.Count > 0 && quested.Distance <= book.Rules.DigRadius)
        {
            PlayAction(Context.Data.Actions.IndexOf("302") is >= 0 and int digging ? digging : 0, "(dig)");
            DigForQuest(quested.Quest, quested.Progress, quested.Spot);
            return true;
        }
        var here = maps.Select(m => (Map: m, Spot: book.Spots.GetValueOrDefault(m.Spot)))
            .Where(p => p.Spot != null && p.Spot.Scene == Scene)
            .Select(p => (p.Map, Spot: p.Spot!, Distance: MathF.Sqrt((p.Spot!.X - x) * (p.Spot.X - x) + (p.Spot.Z - z) * (p.Spot.Z - z))))
            .OrderBy(p => p.Distance).ToList();
        if (here.Count == 0 || here[0].Distance > book.Rules.DigRadius)
        {
            // ActGroup 315 "search0": looking about (the dig at the cross is 302 "gather0", the ground worked by hand)
            PlayAction(Context.Data.Actions.IndexOf("315") is >= 0 and int search ? search : 0, "(explore)");
            Deed("hole");
            // the nearest cross, a map's or a Dig quest's, gives the hint
            (TreasureSpot Spot, float Distance)? near = here.Count > 0 ? (here[0].Spot, here[0].Distance) : null;
            if (digs.Count > 0 && (near == null || quested.Distance < near.Value.Distance)) near = (quested.Spot, quested.Distance);
            SystemMessage(near == null ? "Seems to be nothing here."
                : near.Value.Distance <= book.Rules.HintRadius ? StrangeIn(Compass4(near.Value.Spot.X - x, near.Value.Spot.Z - z))
                // a task's cross has no map to look at: which way to go on
                : digs.Count > 0 && near.Value.Spot == quested.Spot ? Compass4(near.Value.Spot.X - x, near.Value.Spot.Z - z) switch
                {
                    "north" => "Not here. It must be farther to the north.",
                    "south" => "Not here. It must be farther to the south.",
                    "east" => "Not here. It must be farther to the east.",
                    _ => "Not here. It must be farther to the west.",
                }
                : "Right location, try again.");
            return true;
        }
        PlayAction(Context.Data.Actions.IndexOf("302") is >= 0 and int dig ? dig : 0, "(dig)");
        DigTreasure(here[0].Map, here[0].Spot);
        return true;
    }

    private void DigTreasure(TreasureMapRecord map, TreasureSpot spot)
    {
        TreasureBook book = Treasures;
        if (spot.Guarded)
        {
            if (!map.GuardiansWoken)
            {
                map.GuardiansWoken = true;
                Save();
                int woken = Context.World.WakeTreasureGuardians(spot, Copy, this);
                if (woken > 0)
                {
                    SystemMessage("The ground trembles: the treasure's guardians rise to defend it!", SystemMessageKind.Battle);
                    return;
                }
            }
            if (Context.World.TreasureGuardiansAlive(spot, Copy) > 0)
            {
                SystemMessage("The guardians stand over the treasure: defeat them first.", SystemMessageKind.Prompt);
                return;
            }
        }
        if (!book.ByKey.TryGetValue(map.Treasure, out TreasureDefinition? treasure)) return;
        if (!HasRoomFor(treasure.Key))
        {
            SystemMessage("You found the treasure, but your bag is full.", SystemMessageKind.Prompt);
            return;
        }
        string mapItem = book.Rules.MapItems[map.Level - 1];
        Character.TreasureMaps.Remove(map);
        TakeOwned(mapItem, 1, "(treasure map used)");
        ReceiveIntoBag(treasure.Key, Context.Data.PhotoOf(treasure.Key), 1, "(treasure)");
        if (treasure.Discovery != 0 && Discoveries.ById.TryGetValue(treasure.Discovery, out DiscoveryDefinition? discovery))
        {
            // the treasure enters the logbook's Discoveries tab and shows its finding card
            _ = AuthenticatedDiscoveries;
            Character.Discoveries.Add(discovery.Id);
            Send(UiPackets.Found(discovery.Catalogue, discovery.Section), "(treasure found)");
            SendTable(ProgressTables.TaskFinding, [FindingRow(discovery)], clear: false);
        }
        Deed("dig");
        DeedMet("treasures", treasure.Key);
        AnnounceGain(treasure.Key, 1);
        SystemMessage($"Treasure! You dig up the {Context.Data.NameOf(treasure.Key)} (level {treasure.Level} treasure)."
            + (treasure.Kind == "art" ? " An identifier will authenticate it for reputation and silver." : ""), SystemMessageKind.Upgrade);
        Save();
        Log.Info(Tag, $"{Name} digs up {treasure.Key} at treasure spot {spot.Id} (level {map.Level} map)");
    }

    /// <summary>The kill roll's treasure map piece (ClientSession.Gameplay RollLoot): land monsters of LandPieceMinLevel and up,
    /// not summoned (guardians, boss adds), at LandPiecePercent, LandPieceAmount pieces of a random kind. They go to the spoils window
    /// with the monster's other loot ("Kill land monsters such as goats and wolves - random drop", treasure guide 2008-02-17
    /// line 7; "very rare", RU forum 2007-08 drop lists: Bellwether, Reindeer, Coyote, Wild Boar, Killer Bee, Tomb Raider
    /// Swordsman) [rate and amount: BBO live, docs/bbo-ingest-1229.md].</summary>
    private IEnumerable<(string Item, int Amount)> TreasurePieceLoot(MonsterDefinition monster)
    {
        TreasureRules rules = Treasures.Rules;
        // chests and other loot holders that are no spawned monster (Id 0) give none
        if (AtSea || rules.PieceItems.Count == 0 || monster.Id == 0 || monster.SummonedBy.Length > 0 || monster.Level < rules.LandPieceMinLevel) yield break;
        if (Random.Shared.NextDouble() * 100 >= rules.LandPiecePercent(monster)) yield break;
        yield return (rules.PieceItems[Random.Shared.Next(rules.PieceItems.Count)], Math.Max(1, rules.LandPieceAmount));
    }

    /// <summary>A drifter broken up by this captain can yield pieces and a telescope.</summary>
    private void SalvageDrifter(SeaNpcState ship)
    {
        SeaNpcDefinition definition = ship.Definition;
        TreasureDrifter? kind = Sea.DrifterKindOf(definition);
        TreasureRules rules = Treasures.Rules;
        Deed("salvage");
        SystemMessage($"You break up the {definition.Name}.");
        SeaEvent(definition.Id, "Sank", 0, 0, definition.Level);
        bool recoveredTelescope = kind != null && RecoverDrifterTelescope(kind);
        if (kind == null || rules.PieceItems.Count == 0 || Random.Shared.Next(100) >= Math.Clamp(kind.PieceChancePercent, 0, 100))
        {
            if (!recoveredTelescope)
            {
                SystemMessage("Your sailors find nothing of use in the wreckage.");
                Log.Info(Tag, $"{Name} breaks up {definition.Name} ({definition.Id}): nothing");
            }
            return;
        }
        string piece = rules.PieceItems[Random.Shared.Next(rules.PieceItems.Count)];
        int amount = Math.Max(1, Random.Shared.Next(Math.Max(1, kind.PiecesMin), Math.Max(kind.PiecesMin, kind.PiecesMax) + 1));
        if (!HasRoomFor(piece, amount) || !ReceiveIntoBag(piece, Context.Data.PhotoOf(piece), amount, "(drifter)"))
        {
            SystemMessage("Your bag is full: the sailors leave the pieces in the water.", SystemMessageKind.Prompt);
            return;
        }
        AnnounceGain(piece, amount);
        Save();
        Log.Info(Tag, $"{Name} breaks up {definition.Name} ({definition.Id}): {piece} x{amount}");
    }

    private bool RecoverDrifterTelescope(TreasureDrifter kind)
    {
        int maxLevel = Math.Clamp(kind.TelescopeMaxLevel, 0, 9);
        if (maxLevel == 0 || Random.Shared.Next(100) >= kind.TelescopeChancePercent) return false;
        int level = Random.Shared.Next(1, maxLevel + 1);
        string telescope = $"IDName{4797 + level:D8}";
        if (!ReceiveIntoBag(telescope, Context.Data.PhotoOf(telescope), 1, "(drifter telescope)"))
        {
            SystemMessage("Your bag is full: the sailors leave the telescope in the water.", SystemMessageKind.Prompt);
            return true;
        }
        AnnounceGain(telescope, 1);
        SystemMessage($"Your sailors recover {Context.Data.NameOf(telescope)} from the wreckage.");
        Save();
        Log.Info(Tag, $"{Name} recovers {telescope} from {kind.Name}");
        return true;
    }

    /// <summary>A treasure map piece of a random kind, by chance (NPC ships) [estimate: the rate].</summary>
    private void MaybeDropTreasurePiece(double percent, string note)
    {
        TreasureRules rules = Treasures.Rules;
        if (rules.PieceItems.Count == 0 || percent <= 0 || Random.Shared.NextDouble() * 100 >= percent) return;
        string piece = rules.PieceItems[Random.Shared.Next(rules.PieceItems.Count)];
        bool taken = HasRoomFor(piece) && ReceiveIntoBag(piece, Context.Data.PhotoOf(piece), 1, note);
        ShowSeaSpoils(0, 0, [(piece, Context.Data.PhotoOf(piece), 1, !taken)]);
        if (!taken)
        {
            SystemMessage("Your bag is full: the spoils are lost.", SystemMessageKind.Prompt);
            return;
        }
        AnnounceGain(piece, 1);
    }

    /// <summary>Explore at a flashing place at sea: one to three pieces, then the place rests (PieceSpotHours) for this
    /// captain. True when a place was in reach.</summary>
    private const int PieceGlintBase = 8000000;
    private readonly Dictionary<int, long> _pieceEcho = [];

    private bool GlintPieceSpot(float x, float z, float best, long now)
    {
        var spot = Treasures.PieceSpots.Where(s => s.Scene == Scene && SeaDistance(x, z, s.X, s.Z) < best
                && Character.TreasurePieceSpots.GetValueOrDefault(s.Id) <= GameClock.UtcNow)
            .OrderBy(s => SeaDistance(x, z, s.X, s.Z)).FirstOrDefault();
        if (spot == null) return false;
        int id = PieceGlintBase + spot.Id;
        // Two short bursts distinguish a temporary map fragment from a permanent finding.
        bool echo = _pieceEcho.TryGetValue(id, out long due) && now >= due && now < due + 3000;
        if (!echo && _discoveryGlintDue.GetValueOrDefault(id) > now) return true;
        _discoveryGlintReadyAt = now + GlintBurstMs;
        if (echo) _pieceEcho.Remove(id);
        else
        {
            _pieceEcho[id] = now + GlintBurstMs;
            _discoveryGlintDue[id] = now + Random.Shared.Next(45000, 75001);
        }
        Send(UiPackets.DiscoveryGlint(Scene, id, spot.X, spot.Z), "(map piece glint)");
        return true;
    }

    private bool TryExplorePieceSpot(float x, float z, float radius = ExploreRadius)
    {
        TreasureBook book = Treasures;
        DateTime now = GameClock.UtcNow;
        TreasurePieceSpot? spot = book.PieceSpots
            .Where(s => s.Scene == Scene && SeaDistance(x, z, s.X, s.Z) <= radius)
            .Where(s => !Character.TreasurePieceSpots.TryGetValue(s.Id, out DateTime again) || again <= now)
            .OrderBy(s => SeaDistance(x, z, s.X, s.Z)).FirstOrDefault();
        if (spot == null || book.Rules.PieceItems.Count == 0) return false;
        string piece = book.Rules.PieceItems[Random.Shared.Next(book.Rules.PieceItems.Count)];
        int amount = 1 + Random.Shared.Next(3);
        if (HasRoomFor(piece, amount) && ReceiveIntoBag(piece, Context.Data.PhotoOf(piece), amount, "(flashing place)"))
        {
            Character.TreasurePieceSpots[spot.Id] = now.AddHours(Math.Max(1, book.Rules.PieceSpotHours));
            if (_discoveryGlintDue.Remove(PieceGlintBase + spot.Id))
                Send(UiPackets.ClearDiscoveryGlint(PieceGlintBase + spot.Id), "(map piece recovered)");
            AnnounceGain(piece, amount);
            SystemMessage($"Your sailors search the flashing place and bring back {amount} {Context.Data.NameOf(piece)}.");
        }
        else SystemMessage("Your bag is full: the sailors leave the pieces behind.", SystemMessageKind.Prompt);
        Save();
        return true;
    }

    // ---------------------------------------------------------------- treasure articles with an effect

    /// <summary>Magical Flute (IDName00004403, a level 3 treasure): "lure mobs up to 35 meters away to you; cooling time 5
    /// seconds" (treasure guide 2008-02-17 line 213 [medium]; 52pk 2005-04-29 魔笛 "attracts monsters" [medium]).</summary>
    public const string MagicalFlute = "IDName00004403";
    public const float FluteRadius = 35f;
    public const int FluteCoolSeconds = 5;
    /// <summary>Devil's Flask (IDName00004405, a level 4 treasure): +100 HP a use (treasure guide 2008-02-17 line 223 "Potion of
    /// devils: +100 HP" [medium], 52pk 2005-04-29 魔怪之瓶 "+100 HP per use; 4000 uses" [medium]). It is not used up: the 4000
    /// uses are not counted [estimate]; 5 s between uses like the flute [estimate].</summary>
    public const string DevilsFlask = "IDName00004405";
    public const int FlaskHeal = 100;
    public const int FlaskCoolSeconds = 5;

    private readonly Dictionary<string, long> _treasureItemReadyAt = [];

    /// <summary>Right-click on a treasure article with an effect; false for every other article.</summary>
    private bool TryUseTreasureItem(ItemStack item)
    {
        if (item.Name != MagicalFlute && item.Name != DevilsFlask) return false;
        long now = GameClock.TickCount64;
        if (_treasureItemReadyAt.TryGetValue(item.Name, out long ready) && ready > now)
        {
            SystemMessage($"That article is cooling down: {(ready - now + 999) / 1000} seconds to go.", SystemMessageKind.Prompt);
            return true;
        }
        if (item.Name == MagicalFlute)
        {
            if (AtSea || Mover == null)
            {
                SystemMessage("The flute's tune is lost over the waves.", SystemMessageKind.Prompt);
                return true;
            }
            _treasureItemReadyAt[item.Name] = now + FluteCoolSeconds * 1000L;
            int lured = Context.World.LureMonsters(this, FluteRadius);
            SystemMessage(lured > 0 ? $"You play the Magical Flute: {lured} creature(s) come to the tune." : "You play the Magical Flute, but nothing comes.");
            return true;
        }
        if (Hp >= MaxHp)
        {
            SystemMessage("You are already at full health.");
            return true;
        }
        _treasureItemReadyAt[item.Name] = now + FlaskCoolSeconds * 1000L;
        int healed = Math.Min(FlaskHeal, MaxHp - Hp);
        SetHp(Hp + healed);
        ShowHeal(healed);
        return true;
    }

    private static string Compass4(float dx, float dz)
        => Math.Abs(dx) > Math.Abs(dz) ? (dx > 0 ? "east" : "west") : (dz > 0 ? "north" : "south");
}
