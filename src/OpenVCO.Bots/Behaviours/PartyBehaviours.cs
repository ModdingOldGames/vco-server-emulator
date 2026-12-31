using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Party membership and party chat. When the bot is in a team led by someone else it becomes a party member
    /// (<see cref="BotOrders.PartyLeader"/>) and obeys commands from the leader on the team channel: follow, stay,
    /// attack, assist, leave, status, help. The loot orders (loot normal|me|share|&lt;name&gt;) are the server's team-chat shortcuts
    /// (TeamDirectory.Chat): the leader's line sets the team's loot rule and never reaches the bots. Runs before <see cref="SocialReflex"/>, which ignores team lines.
    /// </summary>
    public sealed class PartyReflex : IReflex
    {
        public static readonly string[] Commands = { "follow", "stay", "attack", "assist", "loot", "leave", "status", "summon", "help" };

        private string? _knownLeader;
        /// <summary>"summon" heard while fighting: the time it was asked (bot time); NaN = none.</summary>
        private double _summonAsked = double.NaN;
        /// <summary>Longest a fight delays a summon.</summary>
        public const double SummonFightLimitSeconds = 45;

        public void Tick(BotContext c)
        {
            string? leader = c.See.TeamLeader;
            string self = c.See.Name;
            if (leader != null && string.Equals(leader, self, StringComparison.OrdinalIgnoreCase)) leader = null;
            if (!string.Equals(leader, _knownLeader, StringComparison.OrdinalIgnoreCase))
            {
                _knownLeader = leader;
                c.Orders.PartyLeader = leader;
                c.Orders.PartyStay = false;
                c.Orders.PartyTarget = 0;
                if (leader != null)
                {
                    c.Stats.PartiesJoined = Math.Max(c.Stats.PartiesJoined, 1);
                    c.Log($"joined the party of {leader}");
                    c.TeamSay($"Ready, {leader}. Say: follow, stay, attack, assist, summon, leave. Loot: loot normal/me/share/<name>.");
                }
                else c.Log("not in a party any more");
            }
            foreach (HeardLine line in c.See.TakeHeard(l => l.Team)) OnPartyLine(c, line);
            if (!double.IsNaN(_summonAsked))
            {
                if (c.Orders.PartyLeader == null) _summonAsked = double.NaN;
                else if (!InFight(c) || c.Time - _summonAsked > SummonFightLimitSeconds)
                {
                    _summonAsked = double.NaN;
                    GoToLeader(c, afterFight: true);
                }
            }
        }

        /// <summary>
        /// Fighting: hit in the last seconds (perception's attack memory), or, while a fight behaviour runs, a living monster in
        /// melee reach or the one it is shooting at. A summon waits for the end of it (docs/bots.md "Party summon").
        /// </summary>
        public static bool InFight(BotContext c)
        {
            if (c.See.UnderAttack) return true;
            string behaviour = c.Stats.Behaviour ?? "";
            bool fighting = behaviour == "Defend" || behaviour == "Grind" || behaviour == "Party" || behaviour == "Pirate" || behaviour == "Guard";
            if (!fighting) return false;
            // the monster the party was told to attack or the one it is shooting at, still alive and in sight; or one in melee reach
            int struck = Fighting.Striking(c);
            return c.See.Monsters.Any(m => m.Int("Dead", 0) == 0 && m.Int("HP", 1) > 0
                                           && ((m.Id == c.Orders.PartyTarget || m.Id == struck) && c.See.DistanceTo(m) <= 25f || c.See.DistanceTo(m) <= 5f));
        }

        /// <summary>The "summon" order: the host places the bot next to the leader (BotContext.SummonToLeader); without a host
        /// that can, the bot follows on foot.</summary>
        private void Summon(BotContext c)
        {
            if (InFight(c))
            {
                if (double.IsNaN(_summonAsked))
                {
                    _summonAsked = c.Time;
                    c.TeamSay(FightFirst(c));
                }
                return;
            }
            GoToLeader(c, afterFight: false);
        }

        private static string FightFirst(BotContext c)
        {
            string[] lines;
            switch (c.Persona?.Key ?? "")
            {
                case "grinder": lines = new[] { "finishing a fight, be right there", "1 sec, killing this", "almost dead, then omw" }; break;
                case "pirate": lines = new[] { "finishing this one off, then I'm there", "busy sinking someone, hold on", "after this fight" }; break;
                case "socialite": lines = new[] { "finishing a fight, be right there!", "just a sec, I'm in a fight :)", "fighting, coming right after" }; break;
                case "trader": lines = new[] { "finishing a fight, be right there", "one moment, something is chewing on me", "in a fight, then I come" }; break;
                default: lines = new[] { "finishing a fight, be right there", "in a fight, be there in a sec", "hold on, finishing this" }; break;
            }
            return lines[c.Random.Next(lines.Length)];
        }

        private static void GoToLeader(BotContext c, bool afterFight)
        {
            c.Orders.PartyStay = false;
            c.Orders.PartyTarget = 0;
            string result = c.SummonToLeader?.Invoke() ?? "";
            switch (result)
            {
                case "near":
                    c.TeamSay(c.Random.NextDouble() < 0.5 ? "I'm right here." : "Already here.");
                    break;
                case "prison":
                    c.TeamSay("The guards let nobody in there. I'll come as soon as you are out.");
                    break;
                case "placed":
                    c.Nav.Stop();
                    c.TeamSay(afterFight ? "Done, here now." : c.Random.NextDouble() < 0.5 ? "On my way... here." : "Here.");
                    c.Stats.Summoned++;
                    break;
                default:
                    c.TeamSay("Coming to you.");
                    break;
            }
            c.Log($"summoned by the party leader: {(result.Length > 0 ? result : "no host, follows")}");
        }

        private void OnPartyLine(BotContext c, HeardLine line)
        {
            if (c.Orders.PartyLeader == null || !string.Equals(line.Speaker, c.Orders.PartyLeader, StringComparison.OrdinalIgnoreCase)) return;
            string[] words = line.Text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return;
            string word = words[0].Trim('!', '?', '.', ',');
            // "all follow", "bots stay": the first word may address the party.
            if ((word == "all" || word == "bots" || word == "party" || word == "everyone" || word == c.See.Name.ToLowerInvariant()) && words.Length > 1)
                word = words[1].Trim('!', '?', '.', ',');
            switch (word)
            {
                case "summon":
                case "tp":
                    Summon(c);
                    break;
                case "follow":
                case "come":
                    c.Orders.PartyStay = false;
                    c.Orders.PartyTarget = 0;
                    c.TeamSay("Following.");
                    break;
                case "stay":
                case "hold":
                case "wait":
                    c.Orders.PartyStay = true;
                    c.Nav.Stop();
                    c.TeamSay("Holding here.");
                    break;
                case "attack":
                case "kill":
                {
                    c.Orders.PartyStay = false;
                    Entity? target = LeaderTarget(c) ?? NearestMonsterTo(c, line.Speaker, 15f);
                    c.Orders.PartyTarget = target?.Id ?? 0;
                    c.TeamSay(target != null ? $"Attacking the {target.Name}!" : "I see nothing to attack.");
                    break;
                }
                case "assist":
                    c.Orders.PartyTarget = 0;
                    c.Orders.PartyStay = false;
                    c.TeamSay("I'll hit whatever you hit.");
                    break;
                case "leave":
                case "dismiss":
                    c.TeamSay("Fair winds!");
                    c.Client.Command("FallOut");
                    break;
                case "status":
                    c.TeamSay(SocialReflex.Status(c));
                    break;
                case "help":
                    c.TeamSay("Party commands: follow, stay, attack, assist, summon, leave, status. Loot (the server's rule): loot normal, loot me, loot share or loot <name>.");
                    break;
            }
        }

        /// <summary>Remembered monster HP per id (shared by the party behaviour to read the leader's target).</summary>
        internal const string HpKey = "party-monster-hp";

        /// <summary>
        /// The monster the leader fights: one near him that lost HP in the last seconds, else one that is hitting him (a monster
        /// in arm's reach). Read from the scene's HP updates, as any player's client could.
        /// </summary>
        internal static Entity? LeaderTarget(BotContext c)
        {
            string? leaderName = c.Orders.PartyLeader;
            Entity? leader = leaderName != null ? c.See.FindPlayer(leaderName) : null;
            if (leader == null) return null;
            (float lx, float lz) = leader.PositionAt(GameClient.Now);
            Dictionary<int, (int Hp, double Dropped)> seen = HpMemory(c);
            Entity? best = null;
            double newest = double.NegativeInfinity;
            foreach (Entity monster in c.See.Monsters)
            {
                if (!monster.Visible || monster.Int("HP", 1) <= 0) continue;
                (float mx, float mz) = monster.PositionAt(GameClient.Now);
                float distance = (float)Math.Sqrt((mx - lx) * (mx - lx) + (mz - lz) * (mz - lz));
                if (distance > 14f) continue;
                if (seen.TryGetValue(monster.Id, out (int Hp, double Dropped) memory) && c.Time - memory.Dropped < 4 && memory.Dropped > newest)
                {
                    best = monster;
                    newest = memory.Dropped;
                }
            }
            return best;
        }

        internal static Dictionary<int, (int Hp, double Dropped)> HpMemory(BotContext c)
        {
            if (!(c.Memory.TryGetValue(HpKey, out object? value) && value is Dictionary<int, (int, double)> memory))
            {
                memory = new Dictionary<int, (int, double)>();
                c.Memory[HpKey] = memory;
            }
            return memory;
        }

        /// <summary>Updates the HP memory: a monster whose HP fell since the last look is marked with the time it fell.</summary>
        internal static void ObserveMonsters(BotContext c)
        {
            Dictionary<int, (int Hp, double Dropped)> memory = HpMemory(c);
            foreach (Entity monster in c.See.Monsters)
            {
                int hp = monster.Int("HP", -1);
                if (hp < 0) continue;
                if (memory.TryGetValue(monster.Id, out (int Hp, double Dropped) old))
                    memory[monster.Id] = hp < old.Hp ? (hp, c.Time) : (hp, old.Dropped);
                else memory[monster.Id] = (hp, double.NegativeInfinity);
            }
            if (memory.Count > 200) memory.Clear();
        }

        internal static Entity? NearestMonsterTo(BotContext c, string player, float radius)
        {
            Entity? who = c.See.FindPlayer(player);
            if (who == null) return null;
            (float px, float pz) = who.PositionAt(GameClient.Now);
            return c.See.Monsters.Where(m => m.Visible && m.Int("HP", 1) > 0)
                .Select(m => (m, d: Distance(m.PositionAt(GameClient.Now), (px, pz))))
                .Where(x => x.d <= radius).OrderBy(x => x.d).Select(x => x.m).FirstOrDefault();
        }

        internal static float Distance((float X, float Z) a, (float X, float Z) b)
            => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    }

    /// <summary>Shared by walking, sailing and summons. The captain is row zero in the team table.</summary>
    public static class PartyFormation
    {
        public static (float X, float Z) Slot(float x, float z, int heading, int index, bool atSea, bool retreat = false, NavGrid? grid = null, bool ocean = false)
        {
            if (grid == null || atSea || index < 1 || index > 4)
                return Offset(x, z, heading, index, atSea, retreat, ocean);

            // Compute earlier places in team order. Two blocked slots may otherwise resolve to
            // the same open cell. Using live bot positions here would bring back moving targets.
            Span<(float X, float Z)> places = stackalloc (float, float)[5];
            places[0] = (x, z);
            for (int i = 1; i <= index; i++)
            {
                var ideal = Offset(x, z, heading, i, false, retreat);
                places[i] = OpenPlace(grid, ideal, places.Slice(0, i));
            }
            return places[index];
        }

        /// <summary>
        /// How far astern of the captain the escorts sail. On the world map ships are drawn small (about 2 long) and sail about
        /// 1.6 a second: the 14 of the open sea put the escorts nine seconds behind him there (SEA-11).
        /// </summary>
        public static float Astern(bool ocean) => ocean ? 3.5f : 14f;

        private static (float X, float Z) OpenPlace(NavGrid grid, (float X, float Z) ideal, ReadOnlySpan<(float X, float Z)> taken)
        {
            static bool Clear((float X, float Z) spot, ReadOnlySpan<(float X, float Z)> occupied)
            {
                foreach (var other in occupied)
                    if (PartyReflex.Distance(spot, other) < 1.65f) return false;
                return true;
            }

            if (grid.IsWalkable(ideal.X, ideal.Z) && Clear(ideal, taken)) return ideal;
            var (cx, cz) = grid.Cell(ideal.X, ideal.Z);
            var best = taken[0];
            float nearest = float.MaxValue;
            for (int dz = -6; dz <= 6; dz++)
            for (int dx = -6; dx <= 6; dx++)
            {
                if (!grid.IsOpen(cx + dx, cz + dz)) continue;
                var cell = grid.Center(cx + dx, cz + dz);
                float distance = PartyReflex.Distance(ideal, cell);
                if (distance >= nearest || !Clear(cell, taken)) continue;
                if (!grid.LineOfSight(taken[0].X, taken[0].Z, cell.X, cell.Z)) continue;
                best = cell;
                nearest = distance;
            }
            return nearest < float.MaxValue ? best : grid.NearestWalkable(ideal.X, ideal.Z, 6) ?? taken[0];
        }

        private static (float X, float Z) Offset(float x, float z, int heading, int index, bool atSea, bool retreat, bool ocean = false)
        {
            // Heading is in tenths of a degree, clockwise from +Z. Never use a follower's
            // own bearing as the reference frame: every step would rotate its destination.
            double angle = heading * Math.PI / 1800.0;
            float forwardX = (float)Math.Sin(angle), forwardZ = (float)Math.Cos(angle);
            int rank = (index + 1) / 2;
            float side = (index % 2 == 1 ? -1 : 1) * rank * (ocean ? 2.1f : atSea ? 8.4f : 1.5f);
            float back = atSea ? Astern(ocean) : (retreat ? 6f : 2.5f) + (rank - 1) * 1.25f;
            return (x - forwardX * back + forwardZ * side, z - forwardZ * back - forwardX * side);
        }
    }

    /// <summary>
    /// A party member's whole day: keeps its slot in the formation behind the leader (on foot or as a ship in line at sea),
    /// follows him across scenes (through the exit he took, or to the scene the host reports when he teleported or entered an
    /// instance), fights his target or whatever attacks the party, uses its class stunts, falls back behind the leader when
    /// badly hurt, and honours the party's loot rule.
    /// </summary>
    public sealed class PartyBehaviour : Behaviour
    {
        private double _nextSwing;
        private double _lastSeen;
        private int _lastScene;
        private float _lastX, _lastZ;
        private AtlasLink? _chase;
        private int _travelScene;
        private double _travelSince;
        private bool _retreating;
        private bool _settled;
        private int _currentTarget;
        private int _scene;
        private bool _leaderJailed;
        /// <summary>Told to stay: the spot it holds.</summary>
        private (float X, float Z, int Scene)? _post;
        private double _nextCourse;

        /// <summary>Seconds of the captain's course an escort steers ahead of her place, and between two orders to her helm.</summary>
        private const float CourseAhead = 6f, CourseEvery = 1f;

        /// <summary>HP ratio under which the bot stops fighting and falls back behind the leader (and fights again above 0.6).</summary>
        public double RetreatBelow { get; set; } = 0.3;
        /// <summary>At sea: hull ratio under which she leaves the fight and falls back astern of the captain (back above 0.6).</summary>
        public double RetreatHullBelow { get; set; } = 0.45;

        public override double Score(BotContext c) => c.Orders.PartyLeader != null ? 1.05 : 0;

        public override void Start(BotContext c)
        {
            _lastSeen = c.Time;
            _settled = false;
            _chase = null;
            _travelScene = 0;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            string? name = c.Orders.PartyLeader;
            if (name == null) return BehaviourResult.Done;
            // Every scene change while in the party is one made to follow the leader.
            if (_scene != 0 && _scene != c.See.SceneId) c.Stats.ScenesFollowed++;
            _scene = c.See.SceneId;
            PartyReflex.ObserveMonsters(c);
            Entity? leader = c.See.PartyCaptain() ?? c.See.FindPlayer(name);
            if (c.Orders.PartyStay && c.See.OnLand)
            {
                HoldPost(c);
                return BehaviourResult.Running;
            }
            _post = null;
            if (c.Orders.PartyStay || c.See.AtSea && c.See.FreeSailing)
            {
                if (c.See.IsMoving) c.Nav.Stop();
                return BehaviourResult.Running;
            }
            if (leader == null) return FindLeader(c, name);
            _chase = null;
            _travelScene = 0;
            _leaderJailed = false;
            _lastSeen = c.Time;
            _lastScene = c.See.SceneId;
            (_lastX, _lastZ) = leader.PositionAt(GameClient.Now);

            // Hurt: fall back behind the leader until the HP has come back.
            if (_retreating && c.See.HpRatio > 0.6) _retreating = false;
            if (!_retreating && (c.See.OnLand ? c.See.HpRatio < RetreatBelow : c.See.HpRatio < RetreatHullBelow && c.See.PartyFocus > 0))
            {
                _retreating = true;
                c.Stats.Retreats++;
                c.TeamSay(c.See.OnLand ? "I'm hurt - falling back!" : "My ship is badly hit - falling back behind you!");
            }
            if (_retreating)
            {
                // at sea her own order takes the helm from the gunnery: the batteries still fire when they bear
                if (c.See.OnLand) BotCombatSkills.Sustain(c, fighting: true);
                else if (c.See.PartyFocus > 0) BotCombatSkills.Sea(c, new SeaPicture { Retreating = true, InFormation = true, Ammunition = false, Mines = false });
                _currentTarget = 0;
                KeepSlot(c, leader, retreat: true);
                return BehaviourResult.Running;
            }

            if (c.See.AtSea && c.See.PartyFocus > 0 && c.World.Find(c.See.PartyFocus) is { Visible: true } ship &&
                ship.Int("Dead") == 0 && ship.Int("RatioShipHP", 100) > 0)
            {
                if (_currentTarget != ship.Id || c.Time >= _nextSwing)
                {
                    if (_currentTarget != ship.Id)
                    {
                        c.Stats.PartyAssists++;
                        c.Nav.Stop();
                    }
                    _currentTarget = ship.Id;
                    _nextSwing = c.Time + 2;
                    c.Client.Interact(ship.Id);
                }
                // The server steers the battery and fires at its own rate.
                return BehaviourResult.Running;
            }
            Entity? target = Target(c);
            if (target != null && c.See.OnLand)
            {
                if (target.Id != _currentTarget)
                {
                    _currentTarget = target.Id;
                    c.Stats.MonstersEngaged++;
                    c.Stats.PartyAssists++;
                    c.Memory[Fighting.EngagedKey] = target.Id;
                }
                Fighting.Engage(c, target, ref _nextSwing);
                return BehaviourResult.Running;
            }
            _currentTarget = 0;
            if (c.Orders.PartyTarget != 0 && target == null) c.Orders.PartyTarget = 0;
            KeepSlot(c, leader);
            return BehaviourResult.Running;
        }

        /// <summary>
        /// "stay": it holds its spot, hurt or not, and goes back to it when it was pushed off. The server strikes back at whatever strikes it
        /// within reach (ClientSession.Retort) and names that one as its focus; here come the special skills, food and potions.
        /// </summary>
        private void HoldPost(BotContext c)
        {
            (float X, float Z) here = c.See.Position;
            if (_post is not { } post || post.Scene != c.See.SceneId) _post = post = (here.X, here.Z, c.See.SceneId);
            _currentTarget = 0;
            _retreating = false;
            c.Orders.PartyTarget = 0;
            BotCombatSkills.Sustain(c, fighting: c.See.UnderAttack || c.See.PartyFocus > 0);
            if (PartyReflex.Distance(here, (post.X, post.Z)) > 1f)
            {
                c.Nav.GoTo(post.X, post.Z, 0.4f);
                c.Nav.Update();
                return;
            }
            if (c.Nav.Goal != null || c.See.IsMoving) c.Nav.Stop();
            if (c.See.PartyFocus <= 0 || c.World.Find(c.See.PartyFocus) is not { Visible: true } foe || foe.Int("Dead") != 0) return;
            Gear.WearWeapon(c);
            if (c.See.DistanceTo(foe) <= Fighting.ServerReachOf(c)) BotCombatSkills.Fight(c, BotCombatSkills.Pve(c, foe));
        }

        /// <summary>Order of targets: the one the party was told to attack, the leader's, whatever attacks the bot.</summary>
        private Entity? Target(BotContext c)
        {
            if (c.Orders.PartyTarget != 0)
            {
                Entity? ordered = c.World.Find(c.Orders.PartyTarget);
                if (ordered != null && ordered.Visible && ordered.Int("HP", 1) > 0) return ordered;
            }
            if (c.See.PartyFocus > 0 && c.World.Find(c.See.PartyFocus) is { Visible: true } focus &&
                c.See.Monsters.Any(m => m.Id == focus.Id) && focus.Int("HP", 1) > 0 && focus.Int("Dead") == 0)
                return focus;
            if (_currentTarget != 0)
            {
                Entity? current = c.World.Find(_currentTarget);
                if (current != null && current.Visible && current.Int("HP", 1) > 0) return current;
            }
            return PartyReflex.LeaderTarget(c) ?? c.See.Attacker;
        }

        /// <summary>Stand (or sail) in this bot's formation slot: behind the leader, offset by its place in the team.</summary>
        private void KeepSlot(BotContext c, Entity leader, bool retreat = false)
        {
            var members = c.See.TeamMembers;
            int index = 1;
            while (index < members.Count && !string.Equals(members[index], c.See.Name, StringComparison.OrdinalIgnoreCase)) index++;
            if (index >= members.Count) return; // still waiting for the local team row
            bool sea = c.See.AtSea, ocean = sea && PortDirectory.IsHighSeas(c.See.SceneId);
            var grid = c.Nav.Grid;
            var slot = PartyFormation.Slot(_lastX, _lastZ, leader.Heading, index, sea, retreat, grid, ocean);
            if (sea && grid != null && grid.NearestWalkable(slot.X, slot.Z, 6) is { } open) slot = open;

            bool moving = leader.IsMoving(GameClient.Now);
            if (sea && moving)
            {
                // Under way she steers for where her place will be, on his course: aiming at the place itself she was always
                // late and turned for it anew several times a second. The server gives her his speed (ClientSession.EscortSpeed).
                if (c.Time >= _nextCourse)
                {
                    _nextCourse = c.Time + CourseEvery;
                    double angle = leader.Heading * Math.PI / 1800.0;
                    float ahead = leader.Speed * CourseAhead;
                    (float X, float Z) aim = (slot.X + (float)Math.Sin(angle) * ahead, slot.Z + (float)Math.Cos(angle) * ahead);
                    if (grid != null && !(grid.IsWalkable(aim.X, aim.Z) && grid.LineOfSight(slot.X, slot.Z, aim.X, aim.Z))) aim = slot;
                    c.Nav.GoTo(aim.X, aim.Z, ocean ? 0.5f : 2f);
                }
                c.Nav.Update();
                return;
            }
            _nextCourse = 0;
            float tolerance = sea ? PartyFormation.Astern(ocean) * 0.55f : moving ? 1.5f : _settled ? 0.9f : 0.6f;
            if (PartyReflex.Distance(c.See.Position, slot) > tolerance)
            {
                _settled = false;
                c.Nav.GoTo(slot.X, slot.Z, sea ? PartyFormation.Astern(ocean) * 0.3f : 0.4f);
                c.Nav.Update();
                return;
            }

            // Cancel a stale path (e.g. towards the last enemy) instead of running past our slot.
            if (c.Nav.Goal != null || c.Nav.Travelling || c.See.IsMoving)
            {
                if (!moving) c.Nav.Stop();
                else c.Nav.Update();
                return;
            }
            if (_settled || moving || sea) return;
            _settled = true;
            // Facing on foot uses a short step. Try once so a blocked turn cannot restart a walk.
            int delta = Math.Abs(c.See.Self.Heading - leader.Heading) % 3600;
            if (Math.Min(delta, 3600 - delta) > 180) IdleSpots.Face(c, leader.Heading, 0.2f);
        }

        /// <summary>The leader is out of sight: follow him through the exit he took, or to the scene the host reports.</summary>
        private BehaviourResult FindLeader(BotContext c, string name)
        {
            if (_chase != null && c.See.SceneId == _chase.TargetScene)
            {
                _chase = null;
                _lastSeen = c.Time;
                _lastScene = c.See.SceneId;
            }
            int? reported = c.LocatePlayer?.Invoke(name);
            // in prison: no way in, so wait here; the server brings the bot back to him when he is let out
            if (reported == WorldAtlas.PrisonScene)
            {
                if (!_leaderJailed) c.TeamSay($"The guards took you, {name}? I can't get in there. I'll wait outside until they let you out.");
                _leaderJailed = true;
                _chase = null;
                _travelScene = 0;
                c.Nav.Stop();
                return BehaviourResult.Running;
            }
            _leaderJailed = false;
            if (reported is int scene && scene != c.See.SceneId)
            {
                if (_travelScene != scene)
                {
                    _travelScene = scene;
                    _travelSince = c.Time;
                    c.Log($"{name} is in {c.Atlas.NameOf(scene)}: following");
                }
                c.Nav.TravelTo(scene);
                c.Nav.Update();
                if (c.Nav.TravelStatus == NavStatus.Arrived) _travelScene = 0;
                return BehaviourResult.Running;
            }
            if (_chase == null && _lastScene == c.See.SceneId && c.Time - _lastSeen < 10)
            {
                _chase = c.Atlas.LinksFrom(_lastScene).Where(l => !l.Sail)
                    .Select(l => (l, d: (float)Math.Sqrt((l.X - _lastX) * (l.X - _lastX) + (l.Z - _lastZ) * (l.Z - _lastZ))))
                    .Where(x => x.d <= Math.Max(8f, x.l.Radius + 6f)).OrderBy(x => x.d).Select(x => x.l).FirstOrDefault();
                if (_chase != null) c.Log($"{name} left through '{_chase.Name}': following");
            }
            if (_chase != null)
            {
                c.Nav.TravelTo(_chase.TargetScene);
                c.Nav.Update();
                if (c.Nav.TravelStatus == NavStatus.Failed) _chase = null;
            }
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c)
        {
            c.Memory.Remove(Fighting.EngagedKey);
            c.Nav.Stop();
        }
    }

    /// <summary>
    /// The old entry points of the bots' special skills, kept for the callers that only say "a fight is on" (FarmBehaviour,
    /// the arena behaviours): they hand over to the shared rotation in &lt;see cref="BotCombatSkills"/&gt;. Heal drinks a potion
    /// (Medicine, US_HEAL, is passive in 0.70: "the effective time of HP potions will last longer").
    /// </summary>
    public static class CombatStunts
    {
        /// <summary>One step of the rotation against the bot's current target (the engaged monster, else whoever attacks it).</summary>
        public static bool Strike(BotContext c)
        {
            Entity? target = Fighting.Engaged(c) is int id && id != 0 ? c.World.Find(id) : null;
            target ??= c.See.Attacker;
            return target != null && BotCombatSkills.Fight(c, BotCombatSkills.Pve(c, target));
        }

        /// <summary>One step of the rotation against a known target; pvp: a player (burst, interrupts, reserve).</summary>
        public static bool Strike(BotContext c, Entity target, bool pvp = false, bool heals = false, bool kiting = false)
            => BotCombatSkills.Fight(c, pvp ? BotCombatSkills.PvpFight(c, target, heals, kiting) : BotCombatSkills.Pve(c, target));

        /// <summary>A potion when hurt (BotCombatSkills.Sustain).</summary>
        public static bool Heal(BotContext c) => BotCombatSkills.Sustain(c, fighting: true);
    }
}
