using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Party membership and party chat. When the bot is in a team led by someone else it becomes a party member
    /// (<see cref="BotOrders.PartyLeader"/>) and obeys commands said on the team channel by any member: follow, stay,
    /// attack, assist, loot me|you|share, leave, status, help. Runs before <see cref="SocialReflex"/>, which ignores team lines.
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
                    c.TeamSay($"Ready, {leader}. Say: follow, stay, attack, assist, summon, loot me/you/share, leave.");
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
        /// Fighting: hit in the last seconds (perception's attack memory), or a living monster in melee reach while a fight
        /// behaviour runs. A summon waits for the end of it (docs/bots.md "Party summon").
        /// </summary>
        public static bool InFight(BotContext c)
        {
            if (c.See.UnderAttack) return true;
            string behaviour = c.Stats.Behaviour ?? "";
            bool fighting = behaviour == "Defend" || behaviour == "Grind" || behaviour == "Party" || behaviour == "Pirate" || behaviour == "Guard";
            if (!fighting) return false;
            // the monster the party was told to attack, still alive and in sight; or one in melee reach
            return c.See.Monsters.Any(m => m.Int("Dead", 0) == 0 && m.Int("HP", 1) > 0
                                           && (m.Id == c.Orders.PartyTarget && c.See.DistanceTo(m) <= 25f || c.See.DistanceTo(m) <= 5f));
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
            if (c.Orders.PartyLeader == null) return;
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
                case "loot":
                {
                    string rule = words.Length > 1 ? words[words.Length - 1] : "";
                    if (rule == "me" || rule == "you" || rule == "share")
                    {
                        // "loot me" from the leader means: the leader takes the loot (the bot leaves killing blows).
                        c.Orders.PartyLoot = rule == "me" ? "you" : rule == "you" ? "me" : "share";
                        c.TeamSay(c.Orders.PartyLoot == "you" ? "Your kills, your loot - I'll leave the last blow to you."
                            : c.Orders.PartyLoot == "me" ? "Alright, I take what I kill." : "We share: every other kill.");
                    }
                    else c.TeamSay("Loot rules: loot me, loot you, loot share.");
                    break;
                }
                case "leave":
                case "dismiss":
                    c.TeamSay("Fair winds!");
                    c.Client.Command("FallOut");
                    break;
                case "status":
                    c.TeamSay(SocialReflex.Status(c));
                    break;
                case "help":
                    c.TeamSay("Party commands: follow, stay, attack, assist, summon, loot me/you/share, leave, status.");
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
        private int _killsSeen;
        private int _currentTarget;
        private int _scene;

        /// <summary>HP ratio under which the bot stops fighting and falls back behind the leader (and fights again above 0.6).</summary>
        public double RetreatBelow { get; set; } = 0.3;

        public override double Score(BotContext c) => c.Orders.PartyLeader != null ? 1.05 : 0;

        public override void Start(BotContext c)
        {
            _lastSeen = c.Time;
            _chase = null;
            _travelScene = 0;
            _killsSeen = c.See.Kills;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            string? name = c.Orders.PartyLeader;
            if (name == null) return BehaviourResult.Done;
            // Every scene change while in the party is one made to follow the leader.
            if (_scene != 0 && _scene != c.See.SceneId) c.Stats.ScenesFollowed++;
            _scene = c.See.SceneId;
            PartyReflex.ObserveMonsters(c);
            Entity? leader = c.See.FindPlayer(name);
            if (leader == null) return FindLeader(c, name);
            _chase = null;
            _travelScene = 0;
            _lastSeen = c.Time;
            _lastScene = c.See.SceneId;
            (_lastX, _lastZ) = leader.PositionAt(GameClient.Now);

            // Hurt: fall back behind the leader until the HP has come back.
            if (_retreating && c.See.HpRatio > 0.6) _retreating = false;
            if (!_retreating && c.See.HpRatio < RetreatBelow && c.See.OnLand)
            {
                _retreating = true;
                c.Stats.Retreats++;
                c.TeamSay("I'm hurt - falling back!");
            }
            if (_retreating)
            {
                BotCombatSkills.Sustain(c, fighting: true);
                KeepSlot(c, leader, behind: 6f);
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
                if (HoldBlow(c, target)) return BehaviourResult.Running;
                Fighting.Engage(c, target, ref _nextSwing);
                return BehaviourResult.Running;
            }
            _currentTarget = 0;
            if (c.Orders.PartyTarget != 0 && target == null) c.Orders.PartyTarget = 0;
            if (c.Orders.PartyStay) return BehaviourResult.Running;
            KeepSlot(c, leader, behind: c.See.AtSea ? 14f : 2.5f);
            return BehaviourResult.Running;
        }

        /// <summary>Order of targets: the one the party was told to attack, the leader's, whatever attacks the bot.</summary>
        private Entity? Target(BotContext c)
        {
            if (c.Orders.PartyTarget != 0)
            {
                Entity? ordered = c.World.Find(c.Orders.PartyTarget);
                if (ordered != null && ordered.Visible && ordered.Int("HP", 1) > 0) return ordered;
            }
            if (_currentTarget != 0)
            {
                Entity? current = c.World.Find(_currentTarget);
                if (current != null && current.Visible && current.Int("HP", 1) > 0) return current;
            }
            return PartyReflex.LeaderTarget(c) ?? c.See.Attacker;
        }

        /// <summary>Loot rule "you" (and every other kill under "share"): stop swinging at a monster that is nearly dead so the
        /// leader lands the killing blow and takes the spoils.</summary>
        private bool HoldBlow(BotContext c, Entity target)
        {
            if (c.See.Kills != _killsSeen) _killsSeen = c.See.Kills;
            string rule = c.Orders.PartyLoot;
            bool leaderTakes = rule == "you" || (rule == "share" && c.See.Kills % 2 == 1);
            if (!leaderTakes) return false;
            int hp = target.Int("HP", -1), ratio = target.Int("RatioHP", 100);
            if (hp < 0 || ratio > 25) return false;
            if (c.See.IsMoving) c.Client.Stop();
            return true;
        }

        /// <summary>Stand (or sail) in this bot's formation slot: behind the leader, offset by its place in the team.</summary>
        private static void KeepSlot(BotContext c, Entity leader, float behind)
        {
            (float lx, float lz) = leader.PositionAt(GameClient.Now);
            IReadOnlyList<string> members = c.See.TeamMembers;
            int index = Math.Max(1, members.ToList().FindIndex(m => string.Equals(m, c.See.Name, StringComparison.OrdinalIgnoreCase)));
            // Heading of the leader: from his last move target, else from us to him.
            (float x, float z) = c.See.Position;
            float dx = x - lx, dz = z - lz;
            float length = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dz * dz));
            float ux = dx / length, uz = dz / length;
            // Slots fan out left and right behind the leader: 1 left, 2 right, 3 further left ...
            float side = (index % 2 == 1 ? -1 : 1) * (float)Math.Ceiling(index / 2.0) * behind * 0.6f;
            float sx = lx + ux * behind + -uz * side, sz = lz + uz * behind + ux * side;
            float apart = (float)Math.Sqrt((sx - x) * (sx - x) + (sz - z) * (sz - z));
            if (apart > (c.See.AtSea ? 8f : 1.5f) && c.See.DistanceTo(leader) > behind * 0.7f) c.Nav.GoTo(sx, sz, c.See.AtSea ? 4f : 1f);
            c.Nav.Update();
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
