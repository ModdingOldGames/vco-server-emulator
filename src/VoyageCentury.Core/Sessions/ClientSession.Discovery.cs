using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Exploration (2007 GameFAQs FAQ, VKen85): glittering spots at sea are exploration points; the captain sends sailors to
/// explore (command tab, number of sailors) and makes a discovery after a while. Without a telescope only grade 1
/// discoveries are visible. A telescope, ship tier and Maneuverability determine the higher grades. The logbook is authenticated by a findings authenticator
/// (Athens: Pascal; one in each port of the 2007 directory, some of them standing in the tavern) for reputation and silver. Radius, timing, chances and rewards: server rules.
/// Land sightings and specimen collection use separate triggers (ClientSession.Survey). Every discovery reaches the client as the 0.70 script line
/// "Found finding_&lt;category&gt; &lt;section&gt;" (HUD notice icon, dlgFinding card) and as a task_finding row (logbook
/// Discoveries tab).
/// </summary>
public sealed partial class ClientSession
{
    public const float ExploreRadius = 45f;
    public const float IdentifierReach = 10f;
    /// <summary>Findings Authentication, the 2007 Artes dialogue [server option number].</summary>
    public const int AuthenticateDiscoveriesOption = 690;
    private const int ExploreCooldownMs = 6000;
    // Sight range and repeat interval are estimates for the world-map view.
    private const float GlintSightRange = 24f;
    private const float GlintExploreRange = 8f;
    private const int GlintBurstMs = 3500;
    private const int GlintRepeatMs = 60_000;

    private long _exploreReadyAt;
    private DiscoveryExpedition? _discoveryExpedition;
    private long _discoveryGlintReadyAt;
    private readonly Dictionary<int, long> _discoveryGlintDue = [];
    private (int Id, float X, float Z)? _lastDiscoveryGlint;

    private DiscoveryBook Discoveries => DiscoveryBook.For(Context.Settings);

    // Older saves recorded the find but did not keep separate authentication state.
    private SortedSet<int> AuthenticatedDiscoveries => Character.AuthenticatedDiscoveries ??= new(Character.Discoveries
        .Where(id => !Discoveries.ById.TryGetValue(id, out var d) || d.Route == "city" ||
            (Owned(d.Item) == 0 && (d.PreviousItem == null || Owned(d.PreviousItem) == 0))));

    private bool MissingRecord(DiscoveryDefinition d) => d.AtSea && Character.Discoveries.Contains(d.Id)
        && !AuthenticatedDiscoveries.Contains(d.Id) && Owned(d.Item) == 0 && (d.PreviousItem == null || Owned(d.PreviousItem) == 0);

    private static (float X, float Z)? DiscoveryWater(DiscoveryDefinition spot, NavGrid? grid) =>
        grid is { IsWaterLevel: true } ? Afloat(grid, spot.X, spot.Z) : (spot.X, spot.Z);

    private void TickDiscoveryGlint(long now)
    {
        if (IsBot || !OnOcean || SeaSunk || Copy != 0 || Mover == null || _discoveryExpedition != null || now < _discoveryGlintReadyAt) return;
        (float x, float z) = Mover.Now();
        int grade = DiscoveryGrade;
        bool pilot = PilotReady;
        int telescope = EquippedTelescopeLevel, move = ActiveShip.LevelMove;
        DiscoveryDefinition? closest = null;
        (float X, float Z) point = default;
        float best = GlintSightRange;
        var grid = MovementGrid;
        foreach (DiscoveryDefinition spot in Discoveries.ByScene[Scene])
        {
            if (!DiscoveryBook.CanSurvey(spot, grade, pilot, telescope, move) || Character.Discoveries.Contains(spot.Id)) continue;
            float distance = SeaDistance(x, z, spot.X, spot.Z);
            float gap = ShoreGap(spot.X, spot.Z);
            if (distance > best + gap) continue;

            // Some catalogue locations are inland. Show those from their reachable side of the coast.
            var water = DiscoveryWater(spot, grid);
            if (water is not { } position) continue;
            distance = SeaDistance(x, z, position.X, position.Z);
            if (distance >= best) continue;
            closest = spot;
            best = distance;
            point = position;
        }

        if (GlintPieceSpot(x, z, best, now)) return;
        if (closest == null || _discoveryGlintDue.GetValueOrDefault(closest.Id) > now) return;
        _discoveryGlintReadyAt = now + GlintBurstMs;
        _discoveryGlintDue[closest.Id] = now + GlintRepeatMs;
        _lastDiscoveryGlint = (closest.Id, point.X, point.Z);
        Send(UiPackets.DiscoveryGlint(Scene, closest.Id, point.X, point.Z), "(discovery glint)");
    }

    /// <summary>Highest discovery grade this captain, telescope and ship can see.</summary>
    public int DiscoveryGrade => Context.Settings.EffectiveClientVersion == "0.70"
        ? DiscoveryBook.HighestGrade(EquippedTelescopeLevel, ShipTier, ActiveShip.LevelMove)
        : 1 + EquippedTelescopeLevel;

    /// <summary>What a telescope asks of the ship: NeedShipLevel and NeedShipMove of itemprops.json (BBO blacksmith tooltips, about
    /// ten readings each [bbo]; the Golden Compasses only Maneuverability 91, 52PK treasure guide). It cannot be put on
    /// without them (MayWear); one worn already stays on without effect. Null when this ship can use it.</summary>
    public string? TelescopeRefusal(string name)
    {
        if (TelescopeFits(name, ShipTier, ActiveShip.LevelMove)) return null;
        (int level, int move) = TelescopeNeeds(name);
        string label = Context.Data.NameOf(name);
        return level > 0
            ? $"The {label} needs a ship of level {level} with Maneuverability {move}; yours has level {ShipTier} and Maneuverability {ActiveShip.LevelMove}."
            : $"The {label} needs a ship with Maneuverability {move}; yours has {ActiveShip.LevelMove}.";
    }

    public static (int Level, int Move) TelescopeNeeds(string name)
        => ItemCatalog.Text(name, "GoodsType") == "Telescope" ? (ItemCatalog.Number(name, "NeedShipLevel"), ItemCatalog.Number(name, "NeedShipMove")) : (0, 0);

    public static bool TelescopeFits(string name, int shipLevel, int maneuverability)
        => TelescopeNeeds(name) is var (level, move) && shipLevel >= level && maneuverability >= move;

    /// <summary>Login and change of ship: the telescope he wears does nothing on this ship. Said once when it stops working
    /// (CharacterRecord.IdleTelescope), and again only after it has worked in between.</summary>
    private void TellIdleTelescope()
    {
        string idle = Bags.GetValueOrDefault(ViewId.Equipped)?.Values.FirstOrDefault(item => TelescopeRefusal(item.Name) != null)?.Name ?? "";
        if (idle == Character.IdleTelescope) return;
        Character.IdleTelescope = idle;
        if (idle.Length > 0) SystemMessage(TelescopeRefusal(idle)!, SystemMessageKind.Prompt);
        Save();
    }

    private bool PilotReady => EquippedTelescopeLevel >= 2 && ShipTier >= 3 && ActiveShip.LevelMove >= 21;
    private int EquippedTelescopeLevel
    {
        get
        {
            int telescope = 0;
            if (Character.Bags != null && Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn))
                foreach (ItemStack item in worn.Values)
                {
                    if (TelescopeRefusal(item.Name) != null) continue;
                    telescope = Math.Max(telescope, TelescopeLevel(item.Name));
                }
            return telescope;
        }
    }

    /// <summary>He wears a telescope that would do, but this ship cannot use it: what the ship lacks.</summary>
    private string? WornTelescopeRefusal(int level)
        => Character.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values.Where(item => TelescopeLevel(item.Name) >= level).Select(item => TelescopeRefusal(item.Name)).FirstOrDefault(words => words != null);

    /// <summary>The nine telescope levels of the 0.70 namelist (IDName00004798-4806: Telescope, Pilot, Guerrilla, Look Over,
    /// High Wind, Nightingale, Dawn, Dark Pupil, Starry Night = telescope 1-9, sfvc forum guide 2008 rows 11-19). Only the first
    /// has "Telescope" in its name, so the level comes from the key; other items named "... Telescope" count by their Level.
    /// The item metadata and acquisition sources are recorded in docs/audit-discoveries-sea.md.</summary>
    public int TelescopeLevel(string item) => TelescopeLevel(item, Context.Data.NameOf);

    /// <summary>The telescope level of an article (see the instance overload), for callers without a session (population).</summary>
    public static int TelescopeLevel(string item, Func<string, string> nameOf)
    {
        if (item == "IDName00004404") return 9; // Golden Compasses, Move 91
        if (item.StartsWith("IDName0000", StringComparison.Ordinal) && int.TryParse(item.AsSpan(10), out int number) && number is >= 4798 and <= 4806)
            return number - 4797;
        return nameOf(item).Contains("Telescope", StringComparison.OrdinalIgnoreCase) ? Math.Clamp(ItemCatalog.Number(item, "Level", 1), 1, 9) : 0;
    }

    /// <summary>Sends sailors out to explore around the ship (0 = half the healthy crew).</summary>
    public void Explore(int sailors)
    {
        if (Mover == null) return;
        if (!AtSea)
        {
            var here = Mover.Now();
            bool digging = TreasureMaps.Any(m => Treasures.Spots.TryGetValue(m.Spot, out var s) && s.Scene == Scene
                && SeaDistance(here.Item1, here.Item2, s.X, s.Z) <= Treasures.Rules.DigRadius);
            if (digging || !SurveyLand()) TreasureExplore(always: true);
            return;
        }
        if (SeaSunk) return;
        long now = GameClock.TickCount64;
        if (Mover.SpeedNow > 0f || RouteLegsLeft > 0)
        {
            ExplorationPrompt("Stop your ship before exploring.");
            return;
        }
        if (_discoveryExpedition != null && Reinforce(_discoveryExpedition, sailors)) return;
        if (_discoveryExpedition != null || now < _exploreReadyAt)
        {
            ExplorationPrompt(_discoveryExpedition != null ? "Your sailors are still exploring." : "Wait a moment before exploring again.");
            return;
        }
        EnsureShipState();
        int crew = Character.Sailors;
        if (crew <= 0)
        {
            SystemMessage("You have no healthy sailors to send.");
            return;
        }
        sailors = Math.Clamp(sailors <= 0 ? Math.Max(1, crew / 2) : sailors, 1, crew);
        (float x, float z) = Mover.Now();
        int grade = DiscoveryGrade;
        bool pilot = PilotReady;
        int telescope = EquippedTelescopeLevel, move = ActiveShip.LevelMove;
        List<DiscoveryDefinition> near = Discoveries.ByScene[Scene]
            .Where(spot => SeaDistance(x, z, spot.X, spot.Z) <= ExploreRadius + ShoreGap(spot.X, spot.Z)
                && (!Character.Discoveries.Contains(spot.Id) || MissingRecord(spot)))
            .OrderBy(spot => SeaDistance(x, z, spot.X, spot.Z) - ShoreGap(spot.X, spot.Z)).ToList();
        _exploreReadyAt = now + ExploreCooldownMs;
        if (TryExplorePieceSpot(x, z, Math.Min(GlintExploreRange, near.Count == 0 ? ExploreRadius :
            SeaDistance(x, z, near[0].X, near[0].Z)))) return;
        if (near.Count == 0)
        {
            if (TryExplorePieceSpot(x, z)) return;
            DiscoveryDefinition? hint = Discoveries.ByScene[Scene].Where(spot => !Character.Discoveries.Contains(spot.Id) && DiscoveryBook.CanSurvey(spot, grade, pilot, telescope, move))
                .OrderBy(spot => SeaDistance(x, z, spot.X, spot.Z)).FirstOrDefault();
            StartDiscoveryExpedition(new DiscoveryDefinition { Scene = Scene, X = x, Z = z, Grade = 1 }, sailors, x, z, now);
            ExplorationPrompt(hint == null
                ? "Your sailors find nothing worth noting in these waters."
                : $"Nothing here. Your lookout sees something glitter to the {Compass(hint.X - x, hint.Z - z)}, about {SeaDistance(x, z, hint.X, hint.Z):F0} units away.");
            return;
        }
        DiscoveryDefinition? found = null;
        if (_lastDiscoveryGlint is { } glint && SeaDistance(x, z, glint.X, glint.Z) <= GlintExploreRange)
            found = near.FirstOrDefault(spot => spot.Id == glint.Id && DiscoveryBook.CanSurvey(spot, grade, pilot, telescope, move));
        found ??= near.FirstOrDefault(spot => DiscoveryBook.CanSurvey(spot, grade, pilot, telescope, move));
        if (found == null)
        {
            int needed = near.Min(spot => spot.Grade);
            if (near.Any(s => s.PilotTier))
            {
                SystemMessage("This discovery needs Pilot, a tier 3 ship and Maneuverability 21.");
                return;
            }
            if (needed > 10)
                SystemMessage("Your sailors cannot identify anything in these waters.");
            else if (EquippedTelescopeLevel < needed - 1)
                SystemMessage(WornTelescopeRefusal(needed - 1) ?? $"Something glitters here, but it stays hidden: you need a telescope of level {needed - 1} or better.");
            else
                SystemMessage($"You need a level {DiscoveryBook.RequiredShipTier(needed)} ship with Maneuverability {DiscoveryBook.RequiredManoeuvrability(needed)} to discover what is here.");
            return;
        }
        StartDiscoveryExpedition(found, sailors, x, z, now);
    }

    // Existing saves put sea logbooks in the character's item tab. Move the actual stack at login,
    // before sending either view. A full Article tab leaves the original record usable in place.
    private void MoveSeaLogbooksToShip()
    {
        if (Character.Discoveries.Count == 0) return;
        var articles = Bags[ViewId.BagArticle];
        foreach (var (slot, stack) in Items.ToArray())
        {
            if (ItemCatalog.Text(stack.Name, "GoodsType") != "Logbook" || !Discoveries.Proofs[stack.Name].Any(d => d.AtSea && Character.Discoveries.Contains(d.Id))) continue;
            int destination = FreeSlotIn(ViewId.BagArticle);
            if (destination == 0) break;
            articles[destination] = stack;
            Items.Remove(slot);
        }
    }

    private bool GiveDiscoveryRecord(string item)
    {
        int photo = Context.Data.PhotoOf(item);
        if (!AtSea) return ReceiveIntoBag(item, photo, 1, "(discovery record)");
        var articles = Bags[ViewId.BagArticle];
        int slot = FreeSlotIn(ViewId.BagArticle);
        if (slot == 0) return false;
        var record = new ItemStack { Name = item, Photo = photo, Amount = 1 };
        articles[slot] = record;
        Send(ViewPackets.AddItem(ViewId.BagArticle, slot, ItemProperties(record, slot)), "(ship discovery logbook)");
        return true;
    }

    private void Discover(DiscoveryDefinition spot)
    {
        string item = spot.Item.Length > 0 ? spot.Item : spot.Key;
        // sea logbooks go to the bag's Article tab (GiveDiscoveryRecord); the ship's own Article page holds its supplies
        string inventory = AtSea ? "your bag's Article tab" : "your bag";
        if (!GiveDiscoveryRecord(item))
        {
            SystemMessage($"You found {spot.Name}. Free a slot in {inventory} and try again to record it.", SystemMessageKind.Prompt);
            return;
        }
        _ = AuthenticatedDiscoveries;
        if (!Character.Discoveries.Add(spot.Id))
        {
            SystemMessage($"You recovered the missing record for {spot.Name}.");
            Save();
            return;
        }
        if (_discoveryGlintDue.Remove(spot.Id))
            Send(UiPackets.ClearDiscoveryGlint(spot.Id), "(discovery glint cleared)");
        if (_lastDiscoveryGlint?.Id == spot.Id) _lastDiscoveryGlint = null;
        GainSkillExperience("SKILL_NAVIGATE", DiscoveryBook.DiscoveryExperience(spot.Grade));
        if (AtSea && ShipTier >= DiscoveryBook.RequiredShipTier(spot.Grade)) GainShipExperience(ShipAttribute.Move, DiscoveryBook.DiscoveryManeuver(spot.Grade));
        // "Found" plays soundlist.ini SE3010 ("found object") itself and queues the HUD notice icon
        Send(UiPackets.Found(spot.Catalogue, spot.Section), "(discovery)");
        SendTable(ProgressTables.TaskFinding, [FindingRow(spot)], clear: false);
        SystemMessage($"Discovery! {spot.Name} (grade {spot.Grade}, {spot.Category})."
            + $" {Context.Data.NameOf(item)} added to {inventory}. Take it to an identifier such as Pascal in Athens City. Choose Findings Authentication for silver and reputation.",
            SystemMessageKind.Upgrade);
        Save();
        Log.Info(Tag, $"{Name} discovers {spot.Name} ({spot.Id})");
    }

    private object[] FindingRow(DiscoveryDefinition spot) => [spot.Key, AuthenticatedDiscoveries.Contains(spot.Id) ? 1 : 0];

    /// <summary>The logbook's Discoveries tab: finding name key and identifier status.</summary>
    public void SendDiscoveries(bool clear = true)
    {
        _ = AuthenticatedDiscoveries;
        IReadOnlyDictionary<int, DiscoveryDefinition> byId = Discoveries.ById;
        SendTable(ProgressTables.TaskFinding, Character.Discoveries.Where(byId.ContainsKey).Select(id => FindingRow(byId[id])), clear);
    }

    /// <summary>
    /// The findings authenticators: Pascal in Athens and the one of each port of the 2007 directory (StrategyWiki
    /// "Authenticators", data/game/research/sec5_authenticators.csv: Artes, Geremi, ... in city, tavern, dock or port), which
    /// carry the Findings Authentication option. In the 0.70 client only their dialogue menus hold "I want to authenticate
    /// findings" (npc_menu npc01625 / npc01825 / npc02425, -45091 = NpcTxt00000676) [client]; tavern keepers and Adventurer
    /// Alliance masters do not authenticate (rc8 tester report; until rc9 every one of them did [server shortcut]).
    /// </summary>
    public static bool IsIdentifier(NpcDefinition npc)
        => npc.Extra.Any(option => option.Option == AuthenticateDiscoveriesOption) || npc.Name is "Identifier" or "Pascal";

    private static string Compass(float dx, float dz)
    {
        string[] names = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];
        double angle = (Math.Atan2(dx, dz) * 180.0 / Math.PI + 360.0 + 22.5) % 360.0;
        return names[(int)(angle / 45.0) % 8];
    }
}
