using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// How keen a persona is on the pursuits beyond its main trade (docs/bots.md "Activity coverage"): treasure hunting and
    /// exploring/discoveries, fishing. A weight the persona sets itself wins; otherwise the role's default below, so not every
    /// bot does everything: adventurers hunt treasure and explore, pirates dig what their prizes give them, gatherers fish.
    /// [server choice]
    /// </summary>
    public static class PursuitInterest
    {
        private static readonly Dictionary<string, Dictionary<string, double>> Defaults = new Dictionary<string, Dictionary<string, double>>(StringComparer.OrdinalIgnoreCase)
        {
            ["adventurer"] = new Dictionary<string, double> { ["Treasure"] = 0.8, ["Explore"] = 0.8, ["Fish"] = 0.15, ["Overland"] = 0.8 },
            ["pirate"] = new Dictionary<string, double> { ["Treasure"] = 0.5, ["Explore"] = 0.3, ["Fish"] = 0.05, ["Overland"] = 0.3 },
            ["grinder"] = new Dictionary<string, double> { ["Treasure"] = 0.3, ["Overland"] = 0.6 },
            ["gatherer"] = new Dictionary<string, double> { ["Treasure"] = 0.3, ["Fish"] = 0.7, ["Overland"] = 0.15 },
            ["socialite"] = new Dictionary<string, double> { ["Treasure"] = 0.2, ["Explore"] = 0.3, ["Fish"] = 0.2, ["Overland"] = 0.3 },
            ["trader"] = new Dictionary<string, double> { ["Treasure"] = 0.15, ["Explore"] = 0.3, ["Fish"] = 0.05, ["Overland"] = 0.2 },
            ["crafter"] = new Dictionary<string, double> { ["Treasure"] = 0.1, ["Fish"] = 0.2, ["Overland"] = 0.1 },
        };

        public static double Of(Persona? persona, string pursuit)
        {
            if (persona == null) return 0;
            if (persona.Weights.TryGetValue(pursuit, out double own)) return own;
            return Defaults.TryGetValue(persona.Key, out Dictionary<string, double>? weights) && weights.TryGetValue(pursuit, out double weight) ? weight : 0;
        }
    }

    /// <summary>
    /// Where a bot buys a gathering tool: a shop whose shelf lists it (the atlas), else, for the fishing nets, a shipyard: the
    /// Shipyard Boss sells them on the shipyard window's item tab (ClientSession.ShipPartsSoldHere, view 17) as players buy them.
    /// </summary>
    public static class ToolShops
    {
        /// <summary>ClientSession.FishingNets: Inferior Fishing Net, Fishing Net, High-level Fishing Net [server].</summary>
        public static readonly string[] Nets = { "IDName00003395", "S/Fishnet", "IDName00003396" };

        /// <summary>ClientSession ShipyardOption.Buy: the shipyard window with its item tab [server].</summary>
        public const int YardShopOption = 120;

        public static bool IsYard(AtlasNpc npc) => npc.Shop.ContainsKey(ViewId.Shipyard);

        /// <summary>The nearest NPC (fewest links on foot) that sells one of the tools.</summary>
        public static AtlasNpc? Find(BotContext c, IReadOnlyCollection<string> tools)
        {
            int scene = c.See.SceneId;
            AtlasNpc? Nearest(Func<AtlasNpc, bool> match) => c.Atlas.Npcs.Where(match)
                .Select(npc => (npc, route: c.Atlas.Route(scene, npc.Scene, false)))
                .Where(x => x.route != null)
                .OrderBy(x => x.route!.Count)
                .ThenBy(x => x.npc.Scene == scene ? c.See.DistanceTo(x.npc.X, x.npc.Z) : 0)
                .Select(x => x.npc).FirstOrDefault();
            AtlasNpc? shop = Nearest(npc => npc.Shop.Any(shelf => shelf.Key != ViewId.TradeGoods && tools.Any(shelf.Value.Contains)));
            if (shop == null && tools.Any(Nets.Contains)) shop = Nearest(IsYard);
            return shop;
        }

        /// <summary>The dialogue option that opens the shelf with the tool: the yard window at a shipyard, else Trade.</summary>
        public static int Option(AtlasNpc npc, NpcVisit visit, IReadOnlyCollection<string> tools)
        {
            if (IsYard(npc) && !npc.Shop.Any(shelf => shelf.Key != ViewId.TradeGoods && tools.Any(shelf.Value.Contains))) return YardShopOption;
            return visit.Offers(DialogueAction.Trade) ? (int)DialogueAction.Trade : visit.OptionContaining("buy");
        }
    }

    /// <summary>
    /// Digs up the treasure of a map it carries, as a player does (docs/systems-070.md "Treasure hunting"): right-clicks the
    /// map (the server shows it: script line "TreasureMap level material scene x z known"), travels to the place, uses the
    /// land Explore skill ("/explore", 20 SP) and follows its hints ("Something is strange in the east": a few steps that
    /// way; "Right location, try again": back to the mark) until it digs; guardians that rise are fought first. Maps whose
    /// place is unknown (level 2+ not yet read) wait for a map reader (the population's abstract tier pays for that).
    /// </summary>
    public sealed class TreasureHuntBehaviour : Behaviour
    {
        /// <summary>treasures.json Rules.MapItems [server data].</summary>
        public static readonly string[] MapItems = { "TreasureMap1", "TreasureMap2", "TreasureMap3", "TreasureMap4" };

        private const string ListenerKey = "Treasure.Listener";

        private sealed class MapSight
        {
            public int Scene;
            public float X, Z;
            public bool Known;
            public double At = double.NegativeInfinity;
        }

        private enum Stage { Read, Travel, Explore, Fight }

        private Stage _stage;
        private double _sentAt, _next, _quietSince;
        private int _tries;
        private float _goalX, _goalZ;
        private double _nextLook = double.NegativeInfinity;
        private readonly HashSet<string> _handled = new HashSet<string>();

        public int DugUp { get; private set; }

        private static MapSight Sight(BotContext c)
        {
            if (c.Memory.TryGetValue(ListenerKey, out object? value) && value is MapSight sight) return sight;
            var made = new MapSight();
            c.Memory[ListenerKey] = made;
            c.Client.ScriptReceived += message =>
            {
                string[] words = message.Text.Split(' ');
                if (words.Length < 7 || words[0] != "TreasureMap") return;
                if (!int.TryParse(words[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int scene)
                    || !float.TryParse(words[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                    || !float.TryParse(words[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) return;
                made.Scene = scene;
                made.X = x;
                made.Z = z;
                made.Known = words[6] == "1";
                made.At = c.Time;
            };
            return made;
        }

        private static ItemSlot? Map(BotContext c)
            => c.See.Bag.Concat(c.See.Items(ViewId.BagArticle)).FirstOrDefault(slot => Array.IndexOf(MapItems, slot.Name) >= 0);

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand || c.Time < _nextLook || c.Orders.PartyLeader != null || c.See.HpRatio < 0.6) return 0;
            return Map(c) != null ? 0.55 : 0;
        }

        public override void Start(BotContext c)
        {
            Sight(c);
            _stage = Stage.Read;
            _sentAt = double.NegativeInfinity;
            _tries = 0;
        }

        private BehaviourResult GiveUp(BotContext c, string why, double wait)
        {
            c.Log("treasure: " + why);
            _nextLook = c.Time + wait;
            return BehaviourResult.Failed;
        }

        /// <summary>New system lines since the last look (the perception keeps the last 30).</summary>
        private IEnumerable<string> Fresh(BotContext c)
        {
            var lines = new List<string>();
            foreach (string line in c.See.RecentSystemText)
            {
                string key = line + "#" + RuntimeHelpersId(line);
                if (_handled.Add(key)) lines.Add(line);
            }
            return lines;
        }

        private static int RuntimeHelpersId(string line) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(line);

        public override BehaviourResult Tick(BotContext c)
        {
            MapSight sight = Sight(c);
            switch (_stage)
            {
                case Stage.Read:
                {
                    ItemSlot? map = Map(c);
                    if (map == null) return BehaviourResult.Done;
                    if (sight.At >= _sentAt && _sentAt > double.NegativeInfinity)
                    {
                        if (!sight.Known) return GiveUp(c, "the map needs a reader", 3600);
                        _goalX = sight.X;
                        _goalZ = sight.Z;
                        _stage = Stage.Travel;
                        c.Log($"treasure map: scene {sight.Scene} ({sight.X:F0}, {sight.Z:F0})");
                        return BehaviourResult.Running;
                    }
                    if (_sentAt > double.NegativeInfinity && c.Time - _sentAt < 4) return BehaviourResult.Running;
                    if (++_tries > 2) return GiveUp(c, "the map shows nothing", 1800);
                    Fresh(c);
                    c.Client.UseItem(map.View, map.Index);
                    _sentAt = c.Time;
                    return BehaviourResult.Running;
                }
                case Stage.Travel:
                {
                    if (c.See.SceneId == sight.Scene && c.See.DistanceTo(_goalX, _goalZ) <= 2.5f && !c.See.IsMoving)
                    {
                        c.Nav.Stop();
                        _stage = Stage.Explore;
                        _tries = 0;
                        _next = 0;
                        return BehaviourResult.Running;
                    }
                    if (c.See.SceneId == sight.Scene) c.Nav.GoTo(_goalX, _goalZ, 1f);
                    else c.Nav.TravelTo(sight.Scene, _goalX, _goalZ);
                    NavStatus status = c.See.SceneId == sight.Scene ? c.Nav.Update() : (c.Nav.Update() == NavStatus.Failed ? NavStatus.Failed : c.Nav.TravelStatus);
                    if (status == NavStatus.Failed && c.See.DistanceTo(_goalX, _goalZ) > 6f) return GiveUp(c, "cannot reach the place", 1800);
                    if (status == NavStatus.Failed) _stage = Stage.Explore;
                    return BehaviourResult.Running;
                }
                case Stage.Explore:
                {
                    foreach (string line in Fresh(c))
                    {
                        if (line.StartsWith("Treasure! You dig up", StringComparison.Ordinal))
                        {
                            DugUp++;
                            c.Stats.Searches++;
                            c.Log(line);
                            _nextLook = c.Time + 60;
                            return BehaviourResult.Done;
                        }
                        if (line.Contains("guardians rise") || line.Contains("guardians stand over"))
                        {
                            _stage = Stage.Fight;
                            _quietSince = c.Time;
                            return BehaviourResult.Running;
                        }
                        if (line.StartsWith("Something is strange in the ", StringComparison.Ordinal))
                        {
                            // Compass4: east = +x, north = +z; a couple of metres that way
                            string way = line.Substring("Something is strange in the ".Length).TrimEnd('.');
                            float dx = way == "east" ? 2f : way == "west" ? -2f : 0, dz = way == "north" ? 2f : way == "south" ? -2f : 0;
                            (float x, float z) = c.See.Position;
                            c.Nav.GoTo(x + dx, z + dz, 0.6f);
                        }
                        else if (line.StartsWith("Right location", StringComparison.Ordinal)) c.Nav.GoTo(_goalX, _goalZ, 0.8f);
                        else if (line.StartsWith("You found the treasure, but your bag is full", StringComparison.Ordinal)) return GiveUp(c, "bag full", 900);
                        else if (line.StartsWith("Exploring takes", StringComparison.Ordinal)) _next = c.Time + 12;
                    }
                    if (c.Nav.Update() == NavStatus.Moving || c.Time < _next) return BehaviourResult.Running;
                    if (++_tries > 14) return GiveUp(c, "found nothing", 1800);
                    if (c.See.IsMoving) c.Client.Stop();
                    c.Client.Command("/explore");
                    _next = c.Time + 2.5;
                    return BehaviourResult.Running;
                }
                default:
                {
                    Entity? foe = c.See.Attacker ?? c.See.Monsters.Where(m => c.See.DistanceTo(m) < 25f && c.Hunts(m)).OrderBy(c.See.DistanceTo).FirstOrDefault();
                    if (c.See.HpRatio < 0.25) return GiveUp(c, "the guardians are too strong", 1800);
                    if (foe == null)
                    {
                        if (c.Time - _quietSince > 3)
                        {
                            _stage = Stage.Travel;
                            _next = 0;
                        }
                        return BehaviourResult.Running;
                    }
                    _quietSince = c.Time;
                    double swing = _next;
                    Fighting.Engage(c, foe, ref swing);
                    _next = swing;
                    return BehaviourResult.Running;
                }
            }
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }

    /// <summary>
    /// Takes discovery records and dug-up art treasures to a findings authenticator (Pascal and the port authenticators, the
    /// NPCs with the Authenticate option: ClientSession.IsIdentifier) and has them authenticated (option 690) for silver and reputation. Starts when the
    /// server told it to ("Take the ... to an identifier", "An identifier will authenticate it") or the population host
    /// hands over an Appraise activity (Memory[PendingKey]).
    /// </summary>
    public sealed class AppraiseBehaviour : ErrandBehaviour
    {
        public const string PendingKey = "Appraise.Pending";
        /// <summary>ClientSession.AuthenticateDiscoveriesOption [server].</summary>
        public const int AuthenticateOption = 690;
        private static bool Identifier(AtlasNpc npc) => npc.Options.Contains("Authenticate") || npc.Name == "Identifier" || npc.Name == "Pascal";

        private double _sentAt;
        private readonly HashSet<int> _seen = new HashSet<int>();

        public int Appraisals { get; private set; }

        private bool Pending(BotContext c)
        {
            foreach (string line in c.See.RecentSystemText)
                if (_seen.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(line))
                    && (line.Contains("to an identifier") || line.Contains("An identifier will authenticate")))
                    c.Memory[PendingKey] = true;
            return c.Memory.TryGetValue(PendingKey, out object? value) && value is bool pending && pending;
        }

        public override double Score(BotContext c) => c.See.OnLand && c.Orders.PartyLeader == null && Pending(c) ? 0.5 : 0;

        public override void Start(BotContext c)
        {
            _sentAt = 0;
            int port = WorldAtlas.PortOf(c.See.SceneId);
            AtlasNpc? identifier = NearestNpc(c, npc => Identifier(npc) && WorldAtlas.PortOf(npc.Scene) == port)
                                   ?? NearestNpc(c, Identifier);
            if (identifier != null) BeginErrand(identifier);
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (ErrandNpc == null)
            {
                c.Memory[PendingKey] = false;
                return BehaviourResult.Failed;
            }
            if (_sentAt > 0)
            {
                if (c.See.RecentSystemText.Any(line => line.Contains("authenticated:") || line.StartsWith("You carry nothing to authenticate", StringComparison.Ordinal)) || c.Time - _sentAt > 4)
                {
                    c.Memory[PendingKey] = false;
                    Appraisals++;
                    CloseDialogue(c, ErrandNpc.Id);
                    EndErrand();
                    return BehaviourResult.Done;
                }
                return BehaviourResult.Running;
            }
            BehaviourResult result = Errand(c, visit => AuthenticateOption, null);
            if (result == BehaviourResult.Done) _sentAt = c.Time;
            if (result == BehaviourResult.Failed) c.Memory[PendingKey] = false;
            return result == BehaviourResult.Done ? BehaviourResult.Running : result;
        }
    }

    /// <summary>
    /// Fishing for a bot that has learned it (SKILL_HALIEUTICS): the Harvest script (Autopilot.HarvestBehaviour) on a fishing
    /// ground of its port for a few minutes - it buys a net (shipyard item tab, ToolShops) when it has none, sails out, fishes
    /// from the ship and stores the catch - then lets the brain choose again.
    /// </summary>
    public sealed class FishBehaviour : Behaviour
    {
        private Autopilot.HarvestBehaviour? _harvest;
        private double _nextLook = double.NegativeInfinity;

        public int Minutes { get; set; } = 8;

        private static AtlasNode? Ground(BotContext c)
        {
            int port = WorldAtlas.PortOf(c.See.SceneId);
            return c.Atlas.Nodes.Where(n => n.Skill == "SKILL_HALIEUTICS" && c.Atlas.Route(c.See.SceneId, n.Scene, allowSea: true) != null)
                .OrderBy(n => WorldAtlas.PortOf(n.Scene) == port ? 0 : 1).FirstOrDefault();
        }

        public override double Score(BotContext c)
        {
            if (c.Time < _nextLook || c.Orders.PartyLeader != null || c.See.SkillLevel("SKILL_HALIEUTICS") <= 0 || c.See.BagFree <= 2) return 0;
            return Ground(c) != null ? 0.4 : 0;
        }

        public override void Start(BotContext c)
        {
            AtlasNode? ground = Ground(c);
            _harvest = ground == null ? null : new Autopilot.HarvestBehaviour(new Autopilot.HarvestSettings { Node = ground.Id, StopAfterMinutes = Minutes, BuyTools = true });
            _harvest?.Start(c);
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_harvest == null) return BehaviourResult.Failed;
            BehaviourResult result = _harvest.Tick(c);
            if (result != BehaviourResult.Running)
            {
                c.Stats.Gathered += _harvest.Gathered;
                _nextLook = c.Time + (result == BehaviourResult.Failed ? 1200 : 300);
            }
            return result;
        }

        public override void Stop(BotContext c) => _harvest?.Stop(c);
    }
}
