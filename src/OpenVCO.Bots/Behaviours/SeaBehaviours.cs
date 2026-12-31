using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Sails out to waters where sea NPCs (pirates) roam, brings a target abeam and fires broadsides (clicking a sea NPC fires
    /// the battery on the side it is on, if it is in range and inside the firing arc). Breaks off and goes home to the
    /// shipyard when the hull is low.
    /// </summary>
    public sealed class PirateBehaviour : ErrandBehaviour
    {
        private enum Stage { ToSea, Hunt, Home, Repair, Restock, Provision }

        /// <summary>Provisions (the Docker's; the crew eats them on the world map, docs/research/bbo-deep/sea.md).</summary>
        private const string ProvisionItem = "IDName00004590";
        /// <summary>Minutes of provisions left at which the hunt goes home, and the minutes the Docker visit buys up to: a crew
        /// eats about half a provision a sailor a minute (BotProfessionChain764: thirty sailors ate 288 in twenty minutes on
        /// 766's pirate hunt, then starved to none).</summary>
        private const int ProvisionHomeMinutes = 12, ProvisionBuyMinutes = 60;
        private int _provisionsAsked;

        private static int Supply(BotContext c) => c.Self.Int("SupplySum", -1);
        private static int CrewEats(BotContext c, int minutes) => Math.Max(1, c.Self.Int("NumSailor", 10)) * minutes / 2;

        /// <summary>The Docker of the port that sells provisions, when they run short of an hour's worth.</summary>
        private AtlasNpc? ProvisionShop(BotContext c, int scene)
        {
            int supply = Supply(c);
            if (supply < 0 || supply >= CrewEats(c, ProvisionBuyMinutes / 2)) return null;
            return c.Atlas.Npcs.Where(n => WorldAtlas.PortOf(n.Scene) == WorldAtlas.PortOf(scene) && n.Sells(ProvisionItem) && !n.Name.Contains("Black Market"))
                .OrderBy(n => n.Scene == scene ? 0 : 1).FirstOrDefault();
        }

        /// <summary>Plain Cannon Balls (the shipyard's own, 3 silver; seanpcs.json Ammunition, sold in lots of 10).</summary>
        private const string Balls = "IDName00000333";
        private const int AmmunitionLot = 10, MagazineView = 9, RestockBelow = 100, RestockLots = 50;
        /// <summary>Crew below which the yard visit makes it up when the ship's berths are unknown; the ask the yard caps.</summary>
        private const int MinCrew = 20, MaxCrewAsk = 500;
        private double _ballsShort = double.NegativeInfinity;

        /// <summary>Rounds in the magazine (ammunition view 9).</summary>
        private static int Magazine(BotContext c) => c.See.Items(MagazineView).Sum(i => i.Amount);

        private Stage _stage;
        private int _huntScene;
        private AtlasSeaGround? _battlefield;
        private double _leaveAsked;
        private int _homeScene;
        private int _target;
        private double _nextShot;
        private double _nextSteer;
        private float _range = 40f;
        private int _circle = 1;
        private double _noticeSeen;
        private int _sailOffsBefore;
        private readonly Dictionary<int, int> _lowestHull = new Dictionary<int, int>();
        private double _repairAt;
        private double _armourHomeAt = -1000;
        private int _aimedAt;
        private float _lastDistance;

        public double RetreatBelow { get; set; } = 0.35;

        /// <summary>Why the hunt cannot go on for now (a hull he cannot pay for); empty while it can.</summary>
        public string CannotHunt { get; private set; } = "";

        /// <summary>Hull left, 0 to 1, from the ship's own sheet: the ratio on the captain is told at sea only.</summary>
        private static double Hull(BotContext c)
        {
            if (c.See.AtSea || c.See.Items(ViewId.Ship).FirstOrDefault(slot => slot.Index == 1) is not { } ship) return c.See.ShipHullRatio;
            int most = ship.Number("S/MaxHP");
            return most > 0 ? Math.Min(1.0, (double)ship.Number("S/HP", most) / most) : 1.0;
        }

        /// <summary>Only ships whose name this accepts are prey, and only the waters where they sail are hunted (a quest's sea
        /// targets: QuestBehaviour); null hunts whatever the bot can take.</summary>
        public Func<string, bool>? Wanted { get; set; }

        public override double Score(BotContext c)
        {
            if (_stage == Stage.Hunt && c.See.AtSea) return 0.85;
            if (_stage is Stage.Home or Stage.Repair or Stage.Restock or Stage.Provision) return 0.85;
            if (c.See.AtSea) return 0.6;
            return c.Atlas.SeaNpcs.Count > 0 ? 0.5 : 0;
        }

        public override void Start(BotContext c)
        {
            CannotHunt = "";
            if (_stage is Stage.Home or Stage.Repair or Stage.Restock or Stage.Provision) return;
            _stage = c.See.AtSea && c.See.SeaNpcs.Any() ? Stage.Hunt : Stage.ToSea;
            if (_homeScene == 0 && !c.See.AtSea) _homeScene = c.See.SceneId;
            _sailOffsBefore = c.Nav.SailOffs;
            _huntScene = PickHuntScene(c);
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (c.Nav.SailOffs > _sailOffsBefore)
            {
                c.Stats.Voyages += c.Nav.SailOffs - _sailOffsBefore;
                _sailOffsBefore = c.Nav.SailOffs;
            }
            switch (_stage)
            {
                case Stage.ToSea:
                    if (_huntScene == 0) return BehaviourResult.Failed;
                    if (c.See.SceneId == _huntScene && c.See.AtSea)
                    {
                        _stage = Stage.Hunt;
                        c.Log($"at sea in {(_battlefield != null ? _battlefield.Name : c.Atlas.NameOf(_huntScene))}, hunting");
                        return BehaviourResult.Running;
                    }
                    if (c.See.ShipWrecked && !c.See.AtSea)
                    {
                        c.Log("the ship is a wreck, going to the shipyard first");
                        _stage = Stage.Home;
                        return BehaviourResult.Running;
                    }
                    // no use in sailing out with a hull that turns back at the first look: the yard here first
                    if (c.See.OnLand && Hull(c) < RetreatBelow && ShipRepairer(c) != null)
                    {
                        c.Log($"hull at {Hull(c):P0}, to the shipyard first");
                        _stage = Stage.Home;
                        return BehaviourResult.Running;
                    }
                    // a battlefield: sail to its anchor mark on the world map and stop in it (the server takes the ship in)
                    if (_battlefield != null)
                    {
                        // the guide's anchor marks lie a little inland at some entrances: the server moves each onto the
                        // nearest water (SeaWorld.EntranceAt), and so does the bot once it sails the world map
                        (float X, float Z) mark = (_battlefield.EntranceX, _battlefield.EntranceZ);
                        if (c.See.SceneId == _battlefield.EntranceMap && c.Nav.Grid is { } grid && !grid.IsWalkable(mark.X, mark.Z)
                            && grid.NearestWalkable(mark.X, mark.Z, 40) is { } water)
                            mark = water;
                        // in sight of the anchor mark (a door object the server sends on the world map): click it like a player,
                        // which sets the course into the entrance (SeaWorld.OnBattlefieldMarkClicked); a ship that only
                        // stops there is taken in for the server's own captains alone
                        if (c.See.SceneId == _battlefield.EntranceMap && AnchorMark(c, mark.X, mark.Z) is { } anchor)
                        {
                            if (c.Time - _markClicked > 6)
                            {
                                c.Nav.Stop();
                                c.Client.Interact(anchor);
                                _markClicked = c.Time;
                            }
                            return BehaviourResult.Running;
                        }
                        c.Nav.TravelTo(_battlefield.EntranceMap, mark.X, mark.Z);
                    }
                    else c.Nav.TravelTo(_huntScene);
                    c.Nav.Update();
                    return c.Nav.TravelStatus == NavStatus.Failed ? BehaviourResult.Failed : BehaviourResult.Running;

                case Stage.Hunt:
                    if (!c.See.AtSea) { _stage = Stage.ToSea; return BehaviourResult.Running; }
                    if (c.See.ShipHullRatio < RetreatBelow)
                    {
                        c.Log($"hull at {c.See.ShipHullRatio:P0}, heading home for repairs");
                        _stage = Stage.Home;
                        return BehaviourResult.Running;
                    }
                    // the armour breaks apart and is lost at 0: home to the yard while it holds (once in ten minutes, so a captain
                    // without the silver for it keeps hunting)
                    if (_target == 0 && c.Time - _armourHomeAt > 600 && Gear.ShipArmourWorn(c))
                    {
                        _armourHomeAt = c.Time;
                        c.Log("ship armour badly worn, heading home for repairs");
                        _stage = Stage.Home;
                        return BehaviourResult.Running;
                    }
                    // the crew is eating the last provisions: home before it starves (the Docker sells more)
                    if (Supply(c) >= 0 && Supply(c) < CrewEats(c, ProvisionHomeMinutes) && _target == 0)
                    {
                        c.Log($"provisions low ({Supply(c)}), heading home for more");
                        _stage = Stage.Home;
                        return BehaviourResult.Running;
                    }
                    // the magazine ran dry ("You are out of cannonballs."): home to the shipyard for more
                    if (c.See.LastSeaNotice.Contains("out of cannonballs") && c.See.LastSeaNoticeAt > _ballsShort)
                    {
                        _ballsShort = c.See.LastSeaNoticeAt;
                        c.Log("out of cannonballs, heading home for more");
                        _stage = Stage.Home;
                        return BehaviourResult.Running;
                    }
                    // a quest hunt whose ships are above the bot's sea level needs a sound hull (Prey): a hull patched to half
                    // would cruise the waters for ever without a fight, so it goes home to the yard first
                    if (Wanted != null && c.See.ShipHullRatio <= 0.8 && _target == 0
                        && c.See.SeaNpcs.Any(ship => ship.Int("Dead") == 0 && Wanted(ship.Name) && ship.Int("Level") > SeaLevel(c) + 5))
                    {
                        c.Log($"hull at {c.See.ShipHullRatio:P0}, too weak for the wanted ships: heading home for repairs");
                        _stage = Stage.Home;
                        return BehaviourResult.Running;
                    }
                    return Hunt(c);

                case Stage.Home:
                {
                    // breaking off at sea: Full Speed and Combat repairing on the way out (BotCombatSkills)
                    if (c.See.AtSea) BotCombatSkills.Sea(c, new SeaPicture { Retreating = true });
                    // in a battlefield the way out is the Leave button (LeaveGroup), refused until the ship has been left
                    // alone for 30 seconds: ask every five seconds while sailing away from the fight
                    if (c.Atlas.IsBattlefieldScene(c.See.SceneId))
                    {
                        if (c.Time - _leaveAsked >= 5)
                        {
                            _leaveAsked = c.Time;
                            c.Client.Command("LeaveGroup");
                        }
                        return BehaviourResult.Running;
                    }
                    int home = _homeScene != 0 ? _homeScene : c.Atlas.Links.Where(l => l.Sail && l.TargetScene == c.See.SceneId).Select(l => l.Scene).FirstOrDefault();
                    AtlasNpc? yard = c.Atlas.Npcs.FirstOrDefault(n => n.Scene == home && n.Shop.ContainsKey(ViewId.Shipyard))
                        ?? c.Atlas.Npcs.FirstOrDefault(n => WorldAtlas.PortOf(n.Scene) == WorldAtlas.PortOf(home) && n.Shop.ContainsKey(ViewId.Shipyard));
                    // ashore, wherever the wreck was brought in: the yard of this port. The home port's may lie across the sea, and a
                    // wreck does not sail (a bot sunk far from home asked the Docker of London for hours, 2026-12-29)
                    if (c.See.OnLand && ShipRepairer(c) is { } here) yard = here;
                    if (yard == null) { _stage = Stage.ToSea; return BehaviourResult.Failed; }
                    BeginErrand(yard);
                    _stage = Stage.Repair;
                    _repairAt = 0;
                    return BehaviourResult.Running;
                }

                case Stage.Repair:
                {
                    if (_repairAt > 0)
                    {
                        if (c.Time - _repairAt < 2) return BehaviourResult.Running;
                        c.Stats.Repairs++;
                        AtlasNpc yard = ErrandNpc!;
                        CloseDialogue(c, yard.Id);
                        EndErrand();
                        _stage = Stage.ToSea;
                        if (Hull(c) < RetreatBelow)
                        {
                            CannotHunt = $"no silver for the whole repair (hull {Hull(c):P0})";
                            c.Log(CannotHunt + ": no hunting with this ship yet");
                            return BehaviourResult.Failed;
                        }
                        if (Magazine(c) < RestockBelow && c.See.Money >= RestockLots * AmmunitionLot * 3)
                        {
                            BeginErrand(yard);
                            _stage = Stage.Restock;
                            return BehaviourResult.Running;
                        }
                        return ToProvisions(c, yard.Scene);
                    }
                    BehaviourResult result = Errand(c, RepairOption);
                    if (result == BehaviourResult.Failed) { _stage = Stage.ToSea; return result; }
                    if (result == BehaviourResult.Done)
                    {
                        // The option only shows the fee (RepairShipInfo); RepairShip does the repair.
                        c.Client.Command("RepairShip");
                        _repairAt = c.Time;
                        // crew lost in the fights is made up at the same yard (the guns want hands); the server hires no
                        // more than the berths and charges each sailor
                        int sailors = c.Self.Int("NumSailor") + c.Self.Int("NumSailorBad"), berths = c.Self.Int("NumSailorMax");
                        // (the berths are not always in the bot's view of its ship: then it asks for plenty and the yard caps it)
                        if (berths > 0 ? sailors < berths / 2 : sailors < MinCrew)
                        {
                            int wanted = berths > 0 ? berths - sailors : MaxCrewAsk;
                            c.Log($"hiring up to {wanted} sailors ({sailors} aboard)");
                            c.Client.HireSailors(wanted);
                        }
                    }
                    return BehaviourResult.Running;
                }

                case Stage.Restock:
                {
                    // the shipyard window (ToolShops.YardShopOption) sells the balls by the lot, straight into the magazine
                    BehaviourResult result = Errand(c, _ => ToolShops.YardShopOption, () => Shopping.Find(c, Balls) != null);
                    if (result == BehaviourResult.Running) return result;
                    if (result == BehaviourResult.Done && Shopping.Buy(c, Balls, RestockLots) is > 0 and int lots)
                        c.Log($"buying {lots * AmmunitionLot} cannonballs");
                    int scene = ErrandNpc?.Scene ?? c.See.SceneId;
                    if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                    EndErrand();
                    _stage = Stage.ToSea;
                    return ToProvisions(c, scene);
                }

                case Stage.Provision:
                {
                    if (_provisionsAsked > 0)
                    {
                        if (c.Time - _repairAt < 3) return BehaviourResult.Running;
                        c.Log($"provisions now {Supply(c)}");
                        if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                        EndErrand();
                        _provisionsAsked = 0;
                        _stage = Stage.ToSea;
                        return BehaviourResult.Done;
                    }
                    BehaviourResult result = Errand(c, visit => TradeOption(visit), () => Shopping.Find(c, ProvisionItem) != null);
                    if (result == BehaviourResult.Running) return result;
                    if (result == BehaviourResult.Done && Shopping.Find(c, ProvisionItem) is { } slot)
                    {
                        int price = Math.Max(1, slot.Cost);
                        int want = Math.Min(CrewEats(c, ProvisionBuyMinutes) - Math.Max(0, Supply(c)), (int)(c.See.Money / 4 / price));
                        if (want > 0 && Shopping.Buy(c, ProvisionItem, want) is > 0 and int bought)
                        {
                            c.Log($"buying {bought} provisions ({Supply(c)} aboard)");
                            _provisionsAsked = bought;
                            _repairAt = c.Time;
                            return BehaviourResult.Running;
                        }
                    }
                    if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                    EndErrand();
                    _stage = Stage.ToSea;
                    return BehaviourResult.Done;
                }
            }
            return BehaviourResult.Failed;
        }

        /// <summary>After the yard: the Docker for provisions when they run short, else back to sea.</summary>
        private BehaviourResult ToProvisions(BotContext c, int scene)
        {
            if (ProvisionShop(c, scene) is not { } docker) return BehaviourResult.Done;
            c.Log($"provisions short ({Supply(c)}): to {docker.Name}");
            BeginErrand(docker);
            _provisionsAsked = 0;
            _stage = Stage.Provision;
            return BehaviourResult.Running;
        }

        private double _markClicked = double.NegativeInfinity;

        /// <summary>The battlefield anchor mark in sight nearest the entrance (within 30 m of it).</summary>
        private static Entity? AnchorMark(BotContext c, float x, float z)
            => c.World.Entities.Values
                .Where(e => e.Visible && e.Id != c.Self.Id && e.Name.IndexOf("Battlefield", StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(e => (e, d: Distance(e, x, z))).Where(m => m.d <= 30f).OrderBy(m => m.d).Select(m => m.e).FirstOrDefault();

        private static float Distance(Entity e, float x, float z)
        {
            (float ex, float ez) = e.PositionAt(GameClient.Now);
            return (float)Math.Sqrt((ex - x) * (ex - x) + (ez - z) * (ez - z));
        }

        /// <summary>Sea Battle level of the bot (1 when the skill sheet is not known yet).</summary>
        private static int SeaLevel(BotContext c) => Math.Max(1, c.See.SkillLevel("SKILL_SEABATTLE"));

        /// <summary>
        /// Where to hunt: the pirate waters of a sea instance the bot is strong enough for (the highest such, to farm its
        /// fleets), else the nearest scene with NPC ships of a level it can take. Ties go to the shorter route.
        /// </summary>
        private int PickHuntScene(BotContext c)
        {
            int level = SeaLevel(c);
            _battlefield = null;
            // a battlefield is reached through its world map (its own scene has no sea route)
            var grounds = c.Atlas.SeaGrounds
                .Where(g => g.MinLevel <= level + (Wanted != null ? 7 : 0) && (Wanted == null || g.ShipNames.Any(Wanted)))
                .Select(g => (ground: g, rank: g.MinLevel, route: c.See.SceneId == g.Scene ? new List<RouteStep>()
                    : c.Atlas.Route(c.See.SceneId, g.EntranceMap != 0 ? g.EntranceMap : g.Scene)))
                .Where(x => x.route != null)
                .OrderBy(x => Wanted != null ? x.rank : -x.rank).ThenBy(x => x.route!.Count)
                .Select(x => x.ground).ToList();
            if (grounds.Count > 0)
            {
                if (grounds[0].EntranceMap != 0) _battlefield = grounds[0];
                return grounds[0].Scene;
            }
            return c.Atlas.SeaNpcs
                .Where(s => s.Level <= level + 12 && (Wanted == null || Wanted(s.Name)))
                .Select(s => s.Scene).Distinct()
                .Select(scene => (scene, route: c.Atlas.Route(c.See.SceneId, scene)))
                .Where(x => x.route != null)
                .OrderBy(x => x.route!.Count)
                .Select(x => x.scene).FirstOrDefault();
        }

        /// <summary>A sea NPC worth attacking: afloat, not far above the bot's level, and a boss only on a sound hull. Ambient
        /// traffic: a nation's navy is never prey (notoriety, amity, and every patrol after the bot); its merchants only for the
        /// pirate persona, who raids them for their cargo (amity with their nation falls, the pirates' rises).</summary>
        private bool Prey(BotContext c, Entity ship)
        {
            if (ship.Int("Dead") != 0) return false;
            if (Wanted != null && !Wanted(ship.Name)) return false;
            TrafficShips.Role role = TrafficShips.RoleOf(ship.Name);
            if (role == TrafficShips.Role.Navy) return false;
            if (role == TrafficShips.Role.Merchant && c.Persona?.Key != "pirate") return false;
            int level = ship.Int("Level");
            if (level > SeaLevel(c) + 12) return false;
            return level <= SeaLevel(c) + 5 || c.See.ShipHullRatio > 0.8;
        }

        private readonly Dictionary<int, double> _spared = new Dictionary<int, double>();
        private bool _pkOn;
        private double _refusalSeen = double.NegativeInfinity;

        /// <summary>A player ship to attack: only for personas allowed to (host config PlayerBots.AttackPlayers, off by
        /// default) and only where the server's PK rules allow; a refused attack spares that player for two minutes.</summary>
        private Entity? PlayerPrey(BotContext c)
        {
            if (Wanted != null || c.Persona?.AttacksPlayers != true || !c.See.AtSea) return null;
            if (!_pkOn)
            {
                c.Client.Command("PKSwitch 1");
                _pkOn = true;
            }
            return c.See.PlayerShips.Where(p => p.Int("Dead") == 0 && !(_spared.TryGetValue(p.Id, out double until) && c.Time < until))
                .OrderBy(c.See.DistanceTo).FirstOrDefault(p => c.See.DistanceTo(p) < 250f);
        }

        private BehaviourResult Hunt(BotContext c)
        {
            if (c.See.PvpRefusedAt > _refusalSeen)
            {
                _refusalSeen = c.See.PvpRefusedAt;
                if (_target != 0 && c.See.PlayerShips.Any(p => p.Id == _target))
                {
                    _spared[_target] = c.Time + 120;
                    c.Log($"server refused the attack ({c.See.LastPvpRefusal}); sparing that ship");
                    _target = 0;
                }
            }
            Entity? target = _target != 0 ? c.World.Find(_target) : null;
            if (target == null || !target.Visible || target.Int("Dead") != 0)
            {
                if (target != null && target.Int("Dead") != 0) c.Log($"{target.Name} is sinking");
                target = PlayerPrey(c) ?? c.See.SeaNpcs.Where(s => Prey(c, s)).OrderBy(s => s.Int("Level")).ThenBy(c.See.DistanceTo).FirstOrDefault();
                _target = target?.Id ?? 0;
                if (target == null)
                {
                    // Nothing afloat here now: cruise a little and wait for a respawn.
                    if (c.Nav.Update() != NavStatus.Moving)
                    {
                        (float x, float z) = c.See.Position;
                        double angle = c.Random.NextDouble() * Math.PI * 2;
                        c.Nav.GoTo(x + (float)Math.Cos(angle) * 40f, z + (float)Math.Sin(angle) * 40f, 4f);
                    }
                    return BehaviourResult.Running;
                }
                c.Log($"target {target.Name} (level {target.Int("Level")})");
            }

            int hull = target.Int("RatioShipHP", 100);
            if (_lowestHull.TryGetValue(target.Id, out int lowest))
            {
                if (hull < lowest)
                {
                    c.Stats.SeaTargetsHit++;
                    _lowestHull[target.Id] = hull;
                }
            }
            else _lowestHull[target.Id] = hull;

            if (c.See.LastSeaNoticeAt > _noticeSeen)
            {
                _noticeSeen = c.See.LastSeaNoticeAt;
                if (c.See.LastSeaNotice.Contains("out of range")) _range = Math.Max(10f, _range * 0.8f);
                if (c.See.LastSeaNotice.Contains("firing arc")) _nextSteer = 0;
            }

            float distance = c.See.DistanceTo(target);
            (float x0, float z0) = c.See.Position;
            (float tx, float tz) = target.PositionAt(GameClient.Now);
            float dx = tx - x0, dz = tz - z0;
            float length = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dz * dz));
            // special skills and cannonballs for this target (ram, board a crippled ship, repair, pursuit, ammunition)
            bool fleeing = distance > _range && distance > _lastDistance + 0.05f;
            _lastDistance = distance;
            BotCombatSkills.Sea(c, new SeaPicture
            {
                Target = target, Pvp = c.See.PlayerShips.Any(p => p.Id == target.Id), Range = _range, Aimed = _aimedAt == target.Id,
                TargetFleeing = fleeing, Boarding = target.Int("RatioShipHP", 100) <= 40 && BotCombatSkills.MayBoard(c),
            });
            if (c.Time >= _nextSteer)
            {
                _nextSteer = c.Time + 2.5;
                if (distance > _range * 0.8f)
                {
                    // Close in to a point on our side of the target, inside cannon range.
                    float stand = _range * 0.55f;
                    c.Nav.GoTo(tx - dx / length * stand, tz - dz / length * stand, 3f);
                }
                else
                {
                    // Sail across the line of sight so the target sits abeam.
                    float px = -dz / length * _circle, pz = dx / length * _circle;
                    c.Nav.GoTo(x0 + px * 30f, z0 + pz * 30f, 3f);
                }
            }
            c.Nav.Update();

            if (distance <= _range && c.Time >= _nextShot && Abeam(c, dx, dz))
            {
                c.Client.Interact(target);
                _aimedAt = target.Id;
                c.Stats.Broadsides++;
                if (c.See.PlayerShips.Any(p => p.Id == target.Id)) c.Stats.PlayerAttacks++;
                _nextShot = c.Time + 1.2;
            }
            else if (distance <= _range && c.Time >= _nextShot + 6)
            {
                // Long without a shot: try the other circling direction.
                _circle = -_circle;
                _nextShot = c.Time;
            }
            return BehaviourResult.Running;
        }

        /// <summary>True when the target is within ~35 degrees of either beam, judging our heading from our course.</summary>
        private static bool Abeam(BotContext c, float dx, float dz)
        {
            Entity self = c.Self;
            float hx = self.DestX - self.X, hz = self.DestZ - self.Z;
            if (hx * hx + hz * hz < 0.01f) return true;
            double heading = Math.Atan2(hx, hz) * 180 / Math.PI;
            double bearing = Math.Atan2(dx, dz) * 180 / Math.PI;
            double relative = ((bearing - heading) % 360 + 540) % 360 - 180;
            return Math.Abs(Math.Abs(relative) - 90) < 35;
        }

        public override void Stop(BotContext c)
        {
            base.Stop(c);
            if (_stage == Stage.Repair) _stage = Stage.Home;
        }
    }
}
