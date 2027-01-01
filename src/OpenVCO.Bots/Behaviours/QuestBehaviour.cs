using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Takes and completes quests of the server's quest book (the atlas reads data/game quests.json + generated): talk,
    /// deliver, visit, land and sea kill, lesson, skill, bring and deposit quests whose giver it can reach. Accepts at the giver
    /// (Quests option, then the quest's line), does the objective, returns to the NPC the quest is handed in to. A bring step's
    /// articles are bought where a shop sells them (another port by sea if need be), else taken from the monsters that drop
    /// them; goods for the hold are bought and handed in trip by trip; sailors the step wants are hired at the shipyard and a
    /// deposit is paid in at a bank clerk. Sea targets are hunted in the battlefield or waters where they sail
    /// (PirateBehaviour.Wanted). Progress comes from the journal tables the server sends (Task_Accepted / Task_Completed), so
    /// it resumes quests accepted in earlier sessions.
    /// </summary>
    public sealed class QuestBehaviour : ErrandBehaviour
    {
        /// <summary>Memory key of the profession (int, 1-5) the population drew for the bot.</summary>
        public const string ProfessionKey = "Profession";

        private enum Stage { Pick, ToGiver, Choose, Confirm, Work, Sailors, HandIn, Repair }

        private Stage _stage;
        private AtlasQuest? _quest;
        private double _stageAt;
        private NpcDialogueMessage? _paged;
        private int _pages;
        private bool _acceptSent;
        private double _startedAt;
        private int _target;
        private int _huntTravelFailures;
        private double _nextPick;
        private double _homeboundLogged = double.NegativeInfinity;
        private double _nextSwing;
        private readonly Dictionary<string, int> _killsAt = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, double> _avoid = new Dictionary<int, double>();
        // fights lost to a quest's prey (the bot driven off below 35 % HP): a side step the bot cannot win yet is set aside
        private readonly Dictionary<string, (int Lost, int Kills)> _lost = new Dictionary<string, (int, int)>(StringComparer.OrdinalIgnoreCase);
        private const int LossesBeforeSettingAside = 3;
        /// <summary>The server asks a player before a task takes this much (ClientSession.AskSilverFrom); a bot never pays it.</summary>
        private const int LargeFee = 100_000;
        private const double SetAsideSeconds = 1800;
        // buying a bring step's articles: the shop, the article, what was carried before the last purchase
        private AtlasNpc? _shop;
        private string _buying = "";
        // healing potions laid in before a tough kill step (owner decision 2026-12-21): the article, its Apothecary, done
        private string? _potion;
        private AtlasNpc? _potionShop;
        private double _potionBoughtAt;
        private double _potionRetryAt;
        private int _carriedBefore;
        private double _boughtAt;
        private int _fruitless;
        private bool _asked;
        // goods handed in trip by trip (the server's carrying quests): what this bot delivered so far
        /// <summary>Articles handed in on earlier trips (goods ride in the hold, so a big step goes in trip by trip).</summary>
        private Dictionary<string, int> _handed = new Dictionary<string, int>();
        /// <summary>The articles handed in so far, per step (a step taken up again keeps its count; the server keeps it too).</summary>
        private readonly Dictionary<int, Dictionary<string, int>> _handedByQuest = new Dictionary<int, Dictionary<string, int>>();
        private readonly Dictionary<string, int> _carriedAtHandIn = new Dictionary<string, int>();
        private double _holdFullSeen = double.NegativeInfinity;
        private int _sailorsBefore;
        private bool _madeRoom;
        /// <summary>Spawn points of the step's prey the navigator could not reach (off the walkable ground).</summary>
        private readonly HashSet<(int Scene, float X, float Z)> _unreachableSpawns = new HashSet<(int Scene, float X, float Z)>();
        /// <summary>The crew at which the shipyard hired no more (the ship's berths): no new trip there unless it shrank.</summary>
        private int _berthsFull = -1;
        private PirateBehaviour? _sea;
        private string _seaWanted = "";
        private const int MaxSeaFailures = 3;
        private const double SeaRetrySeconds = 10;
        private int _seaFailures;
        private double _seaRetryAt;
        private double _leaveAsked;
        private double _hiredAt;
        private double _depositAt;
        private int _handInMisses;

        /// <summary>Kinds the bot knows how to do.</summary>
        public static readonly string[] Kinds = { "Talk", "Deliver", "Visit", "Kill", "Learn", "Skill", "Deposit", "Bring" };

        /// <summary>Skills a bot learns for a Learn step that names none (cheap gathering lessons, each with its starter tool).</summary>
        private static readonly string[] LessonChoices = { "SKILL_MINING", "SKILL_LUMBER", "SKILL_PLANTING" };
        private double _lessonAt;
        private string? _lessonKey;
        private int _lessonLevel;
        private double _askedAt;

        public double GiveUpSeconds { get; set; } = 600;

        /// <summary>A step that hunts at sea or buys over several voyages may take this long.</summary>
        public double LongGiveUpSeconds { get; set; } = 7200;

        public override double Score(BotContext c)
        {
            ReserveQuestArticles(c);
            if (_quest != null && _stage != Stage.Pick) return 0.75;
            if (c.Time < c.Orders.HoldUntil) return 0;
            if (Accepted(c).Any(id => c.Atlas.Quests.TryGetValue(id, out AtlasQuest? q) && Doable(c, q, accepted: true))) return 0.6;
            // left in a battlefield with steps still open (the last ship of a sea step sunk, the next step on land): out first
            // (or out on the open sea with nothing to do there: back to port, where the steps are)
            if (c.See.AtSea && Accepted(c).Any(id => c.Atlas.Quests.ContainsKey(id))) return 0.55;
            return c.See.OnLand && Candidates(c).Any() ? 0.5 : 0;
        }

        public override void Start(BotContext c)
        {
            // a wreck ashore is mended before any plan goes on (Pick sees to it)
            if (_quest != null && _stage != Stage.Pick && !(c.See.OnLand && c.See.ShipWrecked))
            {
                // Resumed after another behaviour interrupted (Stop ended the errand): walk to the NPC again.
                if (_stage is Stage.ToGiver or Stage.Choose or Stage.Confirm && Npc(c, _quest.Giver) is { } giver) { BeginErrand(giver); _stage = Stage.ToGiver; }
                else if (_stage == Stage.HandIn && Npc(c, _quest.ReturnTo) is { } to) BeginErrand(to);
                else if (_stage == Stage.Sailors) HandIn(c);
                else if (_stage == Stage.Work)
                {
                    // a shop or bank visit starts over; a sea hunt goes on where it was
                    EndErrand();
                    _shop = null;
                    _asked = false;
                    if (_sea != null && _seaWanted.Length > 0) _sea.Start(c);
                }
                return;
            }
            _stage = Stage.Pick;
            _quest = null;
        }

        private static HashSet<int> Ids(BotContext c, string table)
            => new HashSet<int>(c.World.Table(table)?.Rows.Select(row => Convert.ToInt32(row[0])) ?? Enumerable.Empty<int>());

        private static HashSet<int> Accepted(BotContext c) => Ids(c, "Task_Accepted");

        /// <summary>
        /// Keeps the articles of the accepted quests out of the unload and loot sales (SellLootBehaviour.ReservedKey): a step's
        /// plants or wool sold at the auction house before the hand-in would have to be found again.
        /// </summary>
        private void ReserveQuestArticles(BotContext c)
        {
            if (!(c.Memory.TryGetValue(SellLootBehaviour.ReservedKey, out object? value) && value is HashSet<string> reserved))
                c.Memory[SellLootBehaviour.ReservedKey] = reserved = new HashSet<string>();
            var wanted = new HashSet<string>();
            foreach (int id in Accepted(c))
                if (c.Atlas.Quests.TryGetValue(id, out AtlasQuest? q))
                    foreach ((string item, int _) in q.Needs.Concat(q.Collect)) wanted.Add(item);
            // a finished step's articles are free to sell again (the ones this behaviour reserved)
            foreach (string item in _questReserved.Where(item => !wanted.Contains(item)).ToList())
            {
                reserved.Remove(item);
                _questReserved.Remove(item);
            }
            foreach (string item in wanted)
                if (reserved.Add(item)) _questReserved.Add(item);
        }

        /// <summary>The articles ReserveQuestArticles put into the shared reserved set.</summary>
        private readonly HashSet<string> _questReserved = new HashSet<string>();

        private static HashSet<int> Completed(BotContext c) => Ids(c, "Task_Completed");

        private bool Doable(BotContext c, AtlasQuest q, bool accepted)
        {
            if (q.Gated || !Kinds.Contains(q.Kind) || (_avoid.TryGetValue(q.Id, out double until) && c.Time < until)) return false;
            // a bot that takes no profession yet (the population says so with a 0) leaves the choice of one alone
            if (q.Kind == "Talk" && q.Skill == "PROFESSION" && c.Self.Int("WorkType", -1) == 0 && c.Memory.TryGetValue(ProfessionKey, out object? due) && due is 0) return false;
            if (!accepted && q.Giver == 0) return false;
            AtlasNpc? giver = Npc(c, accepted ? q.ReturnTo : q.Giver);
            // a step can take the bot to sea and other ports (a sea hunt, goods from another market): the way back may sail
            if (giver == null || c.Atlas.Route(c.See.SceneId, giver.Scene) == null) return false;
            // a story purchase takes its silver at the hand-in: only with the purse for it
            if (q.Fee > 0 && (c.See.Money < q.Fee || q.Fee >= LargeFee)) return false;
            switch (q.Kind)
            {
                case "Talk":
                case "Deliver":
                    // a story's people live in several ports (0.70 528: Alexandria, Seville, Athens, Algiers): its errands sail
                    return Npc(c, q.Target) is { } target && c.Atlas.Route(giver.Scene, target.Scene, allowSea: q.Story) != null;
                case "Visit":
                    return q.Scene != 0 && c.Atlas.Route(giver.Scene, q.Scene, allowSea: q.Story) != null;
                case "Kill":
                {
                    // every land prey within the bot's strength; at sea one class it can take (the stronger ones as it learns)
                    List<(string Name, int Amount)> targets = Targets(q);
                    List<string> sea = targets.Select(t => t.Name).Where(name => IsSeaTarget(c, name)).ToList();
                    return targets.Where(t => !sea.Contains(t.Name)).All(t => HuntScene(c, t.Name) != 0)
                        && (sea.Count == 0 || sea.Any(name => SeaHuntable(c, name)))
                        && q.Collect.All(need => c.See.CountOf(need.Item) >= need.Amount || Dropper(c, need.Item) != null || Seller(c, need.Item) != null);
                }
                case "Learn":
                    return Tutor(c) != null && LessonKey(c, q) != null;
                case "Skill":
                {
                    string key = SkillKey(q);
                    int level = KnownLevel(c, key);
                    // a tutor teaches the first level of a skill or the next of a stunt; higher skill levels come with use
                    return level >= q.Count || (key.Length > 0 && Tutor(c) != null && (level == 0 || key.StartsWith("US_", StringComparison.Ordinal)));
                }
                case "Deposit":
                    return Bank(c) != null;
                case "Bring":
                    return q.Needs.Count > 0 && q.Needs.All(need => c.See.CountOf(need.Item) >= need.Amount
                        || Seller(c, need.Item) != null || Dropper(c, need.Item) != null || WildPlant(q, need.Item) is { } plant && PlantScene(c, plant) != 0);
                default:
                    return false;
            }
        }

        private IEnumerable<AtlasQuest> Candidates(BotContext c)
        {
            HashSet<int> accepted = Accepted(c), completed = Completed(c);
            // the server's quest marks say what the givers offer this bot now (the players' rule); an older server sends
            // none, then the atlas' prerequisites guess
            HashSet<int>? offered = QuestMarks.Offered(c.Client);
            int port = WorldAtlas.PortOf(c.See.SceneId);
            return c.Atlas.Quests.Values
                .Where(q => !accepted.Contains(q.Id) && !completed.Contains(q.Id))
                .Where(q => offered != null ? offered.Contains(q.Id)
                    : q.Prerequisites.All(completed.Contains) && (q.PrerequisiteAny.Count == 0 || q.PrerequisiteAny.Any(completed.Contains)))
                .Where(q => Npc(c, q.Giver) is { } giver && WorldAtlas.PortOf(giver.Scene) == port)
                .Where(q => Doable(c, q, accepted: false))
                .OrderBy(q => Array.IndexOf(Kinds, q.Kind)).ThenBy(q => q.Category == "Story" ? 1 : 0).ThenBy(q => q.Id);
        }

        private static AtlasNpc? Tutor(BotContext c)
        {
            int port = WorldAtlas.PortOf(c.See.SceneId);
            // at sea (no port here) the nearest by any route, as Bank does
            return NearestNpc(c, npc => npc.Options.Contains("SkillTutor") && WorldAtlas.PortOf(npc.Scene) == port)
                ?? NearestNpc(c, npc => npc.Options.Contains("SkillTutor"), allowSea: true);
        }

        /// <summary>The lesson a Learn step asks for: its skill, else one this bot does not know yet.</summary>
        private static string? LessonKey(BotContext c, AtlasQuest q)
            => q.TargetName.Length > 0 ? q.TargetName : LessonChoices.FirstOrDefault(key => c.See.SkillLevel(key) <= 0);

        private static AtlasNpc? Npc(BotContext c, int id) => id == 0 ? null : c.Atlas.Npcs.FirstOrDefault(n => n.Id == id);

        /// <summary>The weakest land monster in reach whose loot holds the article (a Kill step's Collect).</summary>
        private static string? Dropper(BotContext c, string item)
        {
            int max = QuestPreyLevel(c);
            return c.Atlas.DroppersOf(item).Where(m => m.Level <= max).Select(m => m.Name).FirstOrDefault(name => HuntScene(c, name) != 0);
        }



        /// <summary>The nearest land scene with monsters of that name the bot can take (another port's suburb by sea: 0.70 761
        /// sends the Athens novice to the Genoese suburbs).</summary>
        private static int HuntScene(BotContext c, string prey)
        {
            int max = QuestPreyLevel(c);
            return c.Atlas.Monsters
                .Where(m => TargetNames.SameCreature(prey, m.Name) && m.Level <= max && !WorldAtlas.IsSeaKind(c.Atlas.KindOf(m.Scene)))
                .Select(m => m.Scene).Distinct()
                .Select(scene => (scene, land: c.Atlas.Route(c.See.SceneId, scene, allowSea: false), any: c.Atlas.Route(c.See.SceneId, scene)))
                .Where(x => x.any != null)
                .OrderBy(x => x.land != null ? 0 : 1).ThenBy(x => x.any!.Count)
                .Select(x => x.scene).FirstOrDefault();
        }

        /// <summary>
        /// The strongest monsters a quest sends the bot after: the grinding limit (Fighting.MaxMonsterLevel, a sixth of the
        /// total level), or its vocation level and five more, whichever is higher. The 0.70 chains send a vocation-7 novice
        /// after level-10 goats and a vocation-19 one after level-15 wolves [server choice]; the bot rests when hurt.
        /// </summary>
        private static int QuestPreyLevel(BotContext c) => Math.Max(Fighting.MaxMonsterLevel(c), c.Self.Int("WorkLevel") + 5);

        /// <summary>A kill step's prey: its Targets, else TargetName x Count.</summary>
        private static List<(string Name, int Amount)> Targets(AtlasQuest q)
            => q.Targets.Count > 0 ? q.Targets : new List<(string Name, int Amount)> { (q.TargetName, q.Count) };

        /// <summary>A ship class (sea battlefield pirates, the atlas' sea NPCs) rather than a land monster.</summary>
        private static bool IsSeaTarget(BotContext c, string name)
            => !c.Atlas.Monsters.Any(m => TargetNames.SameCreature(name, m.Name))
               && (c.Atlas.SeaGrounds.Any(g => g.ShipNames.Any(ship => TargetNames.Matches(name, ship))) || c.Atlas.SeaNpcs.Any(s => TargetNames.Matches(name, s.Name)));

        /// <summary>Waters with ships of that class within the bot's reach (a battlefield entrance on the world map, or a sea scene
        /// with a route), and a ship to sail.</summary>
        private static bool SeaHuntable(BotContext c, string name)
        {
            // the pirate hunter's own limits: ships up to 12 levels above the bot's Sea Battle (a ground's MinLevel is its ships'
            // level less five)
            int level = Math.Max(1, c.See.SkillLevel("SKILL_SEABATTLE"));
            return c.Atlas.SeaGrounds.Any(g => g.MinLevel <= level + 7 && g.ShipNames.Any(ship => TargetNames.Matches(name, ship))
                       && c.Atlas.Route(c.See.SceneId, g.EntranceMap != 0 ? g.EntranceMap : g.Scene) != null)
                   || c.Atlas.SeaNpcs.Any(s => s.Level <= level + 12 && TargetNames.Matches(name, s.Name) && c.Atlas.Route(c.See.SceneId, s.Scene) != null);
        }

        /// <summary>
        /// The kills (and sinkings) since the step began, counted against its targets as the server counts them (CountKill):
        /// each kill to the target that names it best (TargetNames.Best), if that one has room left.
        /// </summary>
        private Dictionary<string, int> Counted(BotContext c, AtlasQuest q) => Counted(Targets(q), c.See.KillsByName, _killsAt);

        public static Dictionary<string, int> Counted(List<(string Name, int Amount)> targets, IEnumerable<KeyValuePair<string, int>> kills, IReadOnlyDictionary<string, int> killsBefore)
        {
            var counted = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach ((string name, int _) in targets) counted[name] = 0;
            foreach (KeyValuePair<string, int> pair in kills)
            {
                int fresh = pair.Value - (killsBefore.TryGetValue(pair.Key, out int before) ? before : 0);
                List<string> meant = TargetNames.Best(targets.Select(t => t.Name), pair.Key);
                foreach ((string name, int amount) in targets)
                {
                    if (fresh <= 0) break;
                    if (!meant.Contains(name)) continue;
                    int take = Math.Min(fresh, amount - counted[name]);
                    if (take <= 0) continue;
                    counted[name] += take;
                    fresh -= take;
                }
            }
            return counted;
        }

        /// <summary>The targets still short of their count.</summary>
        private List<string> Missing(BotContext c, AtlasQuest q)
        {
            Dictionary<string, int> counted = Counted(c, q);
            return Targets(q).Where(t => counted[t.Name] < t.Amount).Select(t => t.Name).ToList();
        }

        /// <summary>The skill or stunt a Skill step asks for.</summary>
        private static string SkillKey(AtlasQuest q) => q.TargetName.StartsWith("SKILL_", StringComparison.Ordinal) || q.TargetName.StartsWith("US_", StringComparison.Ordinal) ? q.TargetName : q.Skill;

        /// <summary>A skill's level from the skill sheet, a stunt's from the stunt table.</summary>
        private static int KnownLevel(BotContext c, string key)
            => key.StartsWith("US_", StringComparison.Ordinal) ? BotCombatSkills.Level(c, key) : c.See.SkillLevel(key);

        /// <summary>The skill a stunt belongs to, as far as the bots know it (the sea stunts: Sea Battle).</summary>
        private static string? StuntSkill(string key)
            => BotCombatSkills.Info(key) is { Sea: true } ? "SKILL_SEABATTLE" : null;

        private static AtlasNpc? Bank(BotContext c)
        {
            int port = WorldAtlas.PortOf(c.See.SceneId);
            return NearestNpc(c, npc => npc.Options.Contains("Bank") && WorldAtlas.PortOf(npc.Scene) == port)
                ?? NearestNpc(c, npc => npc.Options.Contains("Bank"), allowSea: true);
        }

        /// <summary>The nearest NPC whose shelves list the article (this port first, else the nearest port by sea).</summary>
        private static AtlasNpc? Seller(BotContext c, string item)
        {
            int scene = c.See.SceneId;
            return c.Atlas.Npcs.Where(npc => npc.Sells(item) && !npc.Name.Contains("Black Market"))
                .Select(npc => (npc, land: c.Atlas.Route(scene, npc.Scene, allowSea: false), any: c.Atlas.Route(scene, npc.Scene)))
                .Where(x => x.any != null)
                .OrderBy(x => x.land != null ? 0 : 1).ThenBy(x => x.any!.Count)
                .ThenBy(x => x.npc.Scene == scene ? c.See.DistanceTo(x.npc.X, x.npc.Z) : 0)
                .Select(x => x.npc).FirstOrDefault();
        }

        private void Next(BotContext c, Stage stage)
        {
            _stage = stage;
            _stageAt = c.Time;
        }

        private BehaviourResult GiveUp(BotContext c, string why)
        {
            if (_quest != null)
            {
                // a failure while under attack (the scene locked: doors and the open sea shut for 30 s) is the fight's, not the
                // quest's: back to it soon
                // (a wrecked ship likewise: the repair behaviour takes it to the yard)
                bool passing = c.Time - c.See.LastAttackedAt < 30 || c.See.ShipWrecked && c.Nav.LastFailure == Navigator.WreckFailure;
                _avoid[_quest.Id] = c.Time + (passing ? 60 : 900);
                c.Log($"quest {_quest} given up: {why}");
            }
            _quest = null;
            _stage = Stage.Pick;
            EndErrand();
            c.Nav.Stop();
            return BehaviourResult.Failed;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_quest != null && c.Time - _startedAt > (LongStep(_quest) ? LongGiveUpSeconds : GiveUpSeconds)) return GiveUp(c, "too long");
            if (_quest != null && Completed(c).Contains(_quest.Id) && !Accepted(c).Contains(_quest.Id))
            {
                c.Stats.QuestsCompleted++;
                c.Log($"quest {_quest} completed");
                _quest = null;
                _stage = Stage.Pick;
                EndErrand();
                return BehaviourResult.Done;
            }
            switch (_stage)
            {
                case Stage.Pick:
                {
                    if (LeaveWaters(c)) return BehaviourResult.Running;
                    // a wrecked ship sails nowhere ("Your ship is a wreck"): the yard first, as a player would
                    if (c.See.OnLand && c.See.ShipWrecked && ShipRepairer(c) is { } wreckYard)
                    {
                        c.Log("the ship is a wreck: to the shipyard first");
                        BeginErrand(wreckYard);
                        _repairAt = 0;
                        _stage = Stage.Repair;
                        return BehaviourResult.Running;
                    }
                    HashSet<int> accepted = Accepted(c);
                    // the steps of a storyline first (the mentor's chain leads on), then the oldest task; a 0.70 story (it sails
                    // from port to port) only when nothing nearer waits
                    _quest = accepted.Select(id => c.Atlas.Quests.TryGetValue(id, out AtlasQuest? q) ? q : null)
                        .Where(q => q != null).Select(q => q!)
                        .OrderBy(q => q.Story ? 1 : 0).ThenBy(q => q.Prerequisites.Count > 0 ? 0 : 1).ThenBy(q => q.Id)
                        .FirstOrDefault(q => Doable(c, q, accepted: true));
                    _startedAt = c.Time;
                    if (_quest != null)
                    {
                        c.Log($"resuming quest {_quest}");
                        c.Stats.QuestsTaken++;
                        StartWork(c);
                        return BehaviourResult.Running;
                    }
                    _quest = Candidates(c).FirstOrDefault();
                    if (_quest == null)
                    {
                        // at sea with steps open that are done ashore: sail to the port of the NPC who takes one in
                        if (c.See.AtSea && accepted.Select(id => c.Atlas.Quests.TryGetValue(id, out AtlasQuest? q) ? Npc(c, q.ReturnTo) : null)
                                .FirstOrDefault(n => n != null && c.Atlas.Route(c.See.SceneId, n.Scene) != null) is { } port)
                        {
                            if (c.Time - _homeboundLogged > 60) { c.Log($"back to port: {c.Atlas.NameOf(port.Scene)}"); _homeboundLogged = c.Time; }
                            c.Nav.TravelTo(port.Scene, port.X, port.Z);
                            c.Nav.Update();
                            return BehaviourResult.Running;
                        }
                        return BehaviourResult.Failed;
                    }
                    c.Log($"taking quest {_quest}");
                    BeginErrand(Npc(c, _quest.Giver)!);
                    _pages = 0;
                    _paged = null;
                    Next(c, Stage.ToGiver);
                    return BehaviourResult.Running;
                }
                case Stage.ToGiver:
                {
                    BehaviourResult r = Errand(c, visit => visit.Offers(DialogueAction.Quests) ? (int)DialogueAction.Quests : 0,
                        () => QuestOption(c) > 0 || MoreOption(c) > 0);
                    if (r == BehaviourResult.Failed) return GiveUp(c, "giver unreachable or offers nothing");
                    if (r == BehaviourResult.Done) Next(c, Stage.Choose);
                    return BehaviourResult.Running;
                }
                case Stage.Choose:
                {
                    int option = QuestOption(c);
                    if (option <= 0)
                    {
                        // a long list: the next page ("More tasks..."), once per new dialogue
                        if (c.World.Dialogue == _paged) return c.Time - _stageAt > 6 ? GiveUp(c, "not offered") : BehaviourResult.Running;
                        int more = MoreOption(c);
                        if (more <= 0 || ++_pages > 20) return GiveUp(c, "not offered");
                        _paged = c.World.Dialogue;
                        c.Client.ChooseOption(_quest!.Giver, more);
                        return BehaviourResult.Running;
                    }
                    c.Client.ChooseOption(_quest!.Giver, option);
                    c.Stats.QuestsTaken++;
                    _acceptSent = false;
                    Next(c, Stage.Confirm);
                    return BehaviourResult.Running;
                }
                case Stage.Confirm:
                    if (Accepted(c).Contains(_quest!.Id) || Completed(c).Contains(_quest.Id))
                    {
                        CloseDialogue(c, _quest.Giver);
                        EndErrand();
                        StartWork(c);
                        return BehaviourResult.Running;
                    }
                    // the task's details page: Accept
                    if (!_acceptSent && c.World.Dialogue is { } details && details.ObjectId == _quest.Giver && QuestDialogue.Accept(details) is > 0 and int accept)
                    {
                        c.Client.ChooseOption(_quest.Giver, accept);
                        _acceptSent = true;
                    }
                    return c.Time - _stageAt > 6 ? GiveUp(c, "not accepted") : BehaviourResult.Running;
                case Stage.Work:
                    return Work(c);
                case Stage.Repair:
                    return RepairWreck(c);
                case Stage.Sailors:
                    return HireSailors(c);
                case Stage.HandIn:
                {
                    AtlasQuest q = _quest!;
                    // goods for the hold go in trip by trip: talking to the NPC with part of them aboard hands that part in
                    bool delivered = _carriedAtHandIn.Any(pair => c.See.CountOf(pair.Key) < pair.Value);
                    BehaviourResult r = Errand(c, visit => (int)DialogueAction.Bye, () => Completed(c).Contains(q.Id) || delivered);
                    if (delivered && !Completed(c).Contains(q.Id))
                    {
                        foreach (KeyValuePair<string, int> pair in _carriedAtHandIn)
                            _handed[pair.Key] = _handed.GetValueOrDefault(pair.Key) + Math.Max(0, pair.Value - c.See.CountOf(pair.Key));
                        c.Log($"handed in part of {q}: {string.Join(", ", _handed.Select(pair => $"{pair.Value} x {pair.Key}"))} so far");
                        _carriedAtHandIn.Clear();
                        EndErrand();
                        // back to the choice between trips: a storyline step that opened meanwhile goes first (Pick's order)
                        _quest = null;
                        _stage = Stage.Pick;
                        return BehaviourResult.Running;
                    }
                    if (r == BehaviourResult.Failed && q.Kind is "Kill" or "Bring" && c.See.SceneId == ErrandNpc?.Scene && ++_handInMisses <= 3)
                    {
                        // talked and the server took nothing: kills the bot miscounted or an article short, back to work
                        c.Log($"{q} not accepted yet; working on");
                        EndErrand();
                        // count afresh from here: the server's tally is what counts
                        _killsAt.Clear();
                        foreach (KeyValuePair<string, int> pair in c.See.KillsByName) _killsAt[pair.Key] = pair.Value;
                        Next(c, Stage.Work);
                        return BehaviourResult.Running;
                    }
                    // a scene locked by an attack (30 s without being hit, BotPerception) keeps the door shut: not the hand-in's fault
                    if (r == BehaviourResult.Failed && c.Time - c.See.LastAttackedAt < 30) _stageAt = c.Time;
                    if (r == BehaviourResult.Failed) return c.Time - _stageAt > 60 ? GiveUp(c, "hand-in failed") : Restart(c);
                    return BehaviourResult.Running;
                }
            }
            return BehaviourResult.Failed;
        }

        /// <summary>Steps that sail (sea targets, goods from another port, trip-by-trip deliveries) or wait on harvests.</summary>
        private bool LongStep(AtlasQuest q) => q.Kind is "Kill" or "Bring" or "Skill" || q.Story;

        private BehaviourResult Restart(BotContext c)
        {
            EndErrand();
            AtlasNpc? to = Npc(c, _quest!.ReturnTo);
            if (to == null) return GiveUp(c, "no hand-in NPC");
            BeginErrand(to);
            return BehaviourResult.Running;
        }

        private int QuestOption(BotContext c)
        {
            NpcDialogueMessage? dialogue = c.World.Dialogue;
            if (dialogue == null || _quest == null || dialogue.ObjectId != _quest.Giver) return 0;
            string name = _quest.Name;
            return QuestDialogue.Task(dialogue, text => QuestDialogue.IsTitle(text, name) || (name.Length == 0 && text.Length > 0));
        }

        private int MoreOption(BotContext c)
            => c.World.Dialogue is { } dialogue && _quest != null && dialogue.ObjectId == _quest.Giver ? QuestDialogue.More(dialogue) : 0;

        private void StartWork(BotContext c)
        {
            _target = 0;
            _unreachableSpawns.Clear();
            _killsAt.Clear();
            foreach (KeyValuePair<string, int> pair in c.See.KillsByName) _killsAt[pair.Key] = pair.Value;
            _lessonAt = 0;
            _lessonKey = null;
            _shop = null;
            _buying = "";
            _asked = false;
            _fruitless = 0;
            _potion = null;
            _potionShop = null;
            _potionBoughtAt = 0;
            _potionRetryAt = 0;
            _weapon = null;
            _weaponShop = null;
            _weaponBoughtAt = 0;
            // what earlier trips handed in stays counted when the step is taken up again (the server keeps it too)
            int step = _quest?.Id ?? 0;
            if (!_handedByQuest.TryGetValue(step, out Dictionary<string, int>? handed)) _handedByQuest[step] = handed = new Dictionary<string, int>();
            _handed = handed;
            _carriedAtHandIn.Clear();
            _seaWanted = "";
            _hiredAt = 0;
            _depositAt = 0;
            _handInMisses = 0;
            // 0.70 "The Birth of New Hero": the development route is chosen (Ctrl+S, SelectWork) before it is handed in; the
            // route by persona as the population's characters choose it (ActivitySimulator)
            if (_quest!.Kind == "Talk" && _quest.Skill == "PROFESSION" && c.Self.Int("WorkType", -1) == 0)
            {
                int route = c.Memory.TryGetValue(ProfessionKey, out object? drawn) && drawn is int profession ? profession : c.Persona?.Key switch { "grinder" => 1, "socialite" => 2, "pirate" => 3, "adventurer" => 4, _ => 5 };
                c.Log($"choosing development route {route}");
                c.Client.Command("SelectWork " + route);
            }
            if (_quest!.Kind is "Talk" or "Deliver") HandIn(c);
            else Next(c, Stage.Work);
        }

        private void HandIn(BotContext c)
        {
            AtlasNpc? to = Npc(c, _quest!.ReturnTo);
            if (to == null) return;
            EndErrand();
            // sailors the step wants aboard are hired at a shipyard first (0.70 751 "recruit enough sailors")
            if (_quest.Sailors > 0 && Sailors(c) < SailorsWanted(c, _quest) && _stage != Stage.Sailors && (_berthsFull < 0 || Sailors(c) < _berthsFull) && Yard(c) is { } yard)
            {
                BeginErrand(yard);
                _hiredAt = 0;
                Next(c, Stage.Sailors);
                return;
            }
            _carriedAtHandIn.Clear();
            foreach ((string item, int _) in _quest.Needs.Concat(_quest.Collect)) _carriedAtHandIn[item] = c.See.CountOf(item);
            BeginErrand(to);
            Next(c, Stage.HandIn);
        }

        private double _repairAt;

        /// <summary>Repairs a wrecked ship at the yard (its "Repair hull" option shows the fee; RepairShip does it).</summary>
        private BehaviourResult RepairWreck(BotContext c)
        {
            if (_repairAt > 0)
            {
                if (c.Time - _repairAt < 2) return BehaviourResult.Running;
                if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                EndErrand();
                _stage = Stage.Pick;
                return BehaviourResult.Running;
            }
            BehaviourResult r = Errand(c, RepairOption);
            if (r == BehaviourResult.Failed)
            {
                EndErrand();
                _stage = Stage.Pick;
                return BehaviourResult.Failed;
            }
            if (r == BehaviourResult.Done)
            {
                c.Client.Command("RepairShip");
                c.Log("repairing the wreck");
                _repairAt = c.Time;
            }
            return BehaviourResult.Running;
        }

        /// <summary>Crew aboard, the wounded included (they take a berth and count for a step, ClientSession.SailorsAboard).</summary>
        private static int Sailors(BotContext c) => c.Self.Int("NumSailor") + c.Self.Int("NumSailorBad");

        /// <summary>The sailors a step wants, no more than the ship holds (the server's SailorsAboard).</summary>
        private static int SailorsWanted(BotContext c, AtlasQuest q)
        {
            int most = c.Self.Int("NumSailorMax");
            return most > 0 ? Math.Min(q.Sailors, most) : q.Sailors;
        }

        private static AtlasNpc? Yard(BotContext c)
        {
            int port = WorldAtlas.PortOf(c.See.SceneId);
            return NearestNpc(c, npc => ToolShops.IsYard(npc) && WorldAtlas.PortOf(npc.Scene) == port) ?? NearestNpc(c, ToolShops.IsYard, allowSea: true);
        }

        /// <summary>Hire the sailors a step wants at the shipyard (its "Hire sailors" option, then BuySailor n).</summary>
        private BehaviourResult HireSailors(BotContext c)
        {
            AtlasQuest q = _quest!;
            int wanted = SailorsWanted(c, q);
            if (Sailors(c) >= wanted)
            {
                if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                c.Log($"{Sailors(c)} sailors aboard");
                HandIn(c);
                return BehaviourResult.Running;
            }
            if (_hiredAt > 0 && c.Time - _hiredAt > 8)
            {
                // the server hires no more than the ship's berths (FleetSailorsMax), and the step asks no more than that
                // (ClientSession.SailorsAboard): the ship is full, so the hand-in decides
                if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                c.Log($"{Sailors(c)} sailors aboard ({Sailors(c) - _sailorsBefore} hired), the ship is full");
                _berthsFull = Sailors(c);
                HandIn(c);
                return BehaviourResult.Running;
            }
            if (_hiredAt > 0) return BehaviourResult.Running;
            BehaviourResult r = Errand(c, visit => visit.Dialogue != null && visit.Dialogue.Entries.Any(e => e.Type == DialogueEntry.Option && e.Number == HireSailorsOption)
                ? HireSailorsOption : visit.OptionContaining("sailor") is > 0 and int o ? o : ToolShops.YardShopOption);
            if (r == BehaviourResult.Failed) return GiveUp(c, "shipyard unreachable");
            if (r == BehaviourResult.Done)
            {
                c.Log($"hiring {wanted - Sailors(c)} sailors");
                _sailorsBefore = Sailors(c);
                c.Client.HireSailors(wanted - Sailors(c));
                _hiredAt = c.Time;
            }
            return BehaviourResult.Running;
        }

        /// <summary>ClientSession ShipyardOption.HireSailors [server].</summary>
        private const int HireSailorsOption = 122;

        /// <summary>Learn: walk to this port's Skill Tutor and take one lesson ("Skill 1 key"), then report back.</summary>
        private BehaviourResult Learn(BotContext c, AtlasQuest q)
        {
            _lessonKey ??= LessonKey(c, q);
            if (_lessonKey == null) return GiveUp(c, "nothing left to learn");
            if (_lessonAt > 0 && c.See.SkillLevel(_lessonKey) > 0)
            {
                if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                EndErrand();
                HandIn(c);
                return BehaviourResult.Running;
            }
            if (_lessonAt > 0) return c.Time - _lessonAt > 8 ? GiveUp(c, $"the tutor did not teach {_lessonKey}") : BehaviourResult.Running;
            if (ErrandNpc == null)
            {
                AtlasNpc? tutor = Tutor(c);
                if (tutor == null) return GiveUp(c, "no Skill Tutor in this port");
                BeginErrand(tutor);
            }
            BehaviourResult result = Errand(c, visit => visit.Offers(DialogueAction.SkillTutor) ? (int)DialogueAction.SkillTutor : visit.OptionContaining("skill"));
            if (result == BehaviourResult.Failed) return GiveUp(c, "Skill Tutor unreachable");
            if (result == BehaviourResult.Done)
            {
                c.Client.Command(TextCommands.Skill(1, _lessonKey));
                _lessonAt = c.Time;
            }
            return BehaviourResult.Running;
        }

        private BehaviourResult Work(BotContext c)
        {
            AtlasQuest q = _quest!;
            switch (q.Kind)
            {
                case "Visit":
                    if (c.See.SceneId == q.Scene)
                    {
                        HandIn(c);
                        return BehaviourResult.Running;
                    }
                    c.Nav.TravelTo(q.Scene);
                    c.Nav.Update();
                    return c.Nav.TravelStatus == NavStatus.Failed ? GiveUp(c, "cannot reach the scene") : BehaviourResult.Running;
                case "Learn":
                    return Learn(c, q);
                case "Skill":
                    return SkillStep(c, q);
                case "Deposit":
                    return DepositStep(c, q);
                case "Bring":
                {
                    PickUpSpoils(c, q);
                    BehaviourResult? procuring = Procure(c, q, q.Needs, preferDrops: false);
                    if (procuring != null) return procuring.Value;
                    HandIn(c);
                    return BehaviourResult.Running;
                }
            }
            // Kill: its targets (land monsters, or ships at sea) until each count is reached, then the articles to bring along
            List<string> missing = Missing(c, q);
            List<string> sea = missing.Where(name => IsSeaTarget(c, name)).ToList();
            if (sea.Count > 0)
            {
                List<string> now = sea.Where(name => SeaHuntable(c, name)).ToList();
                return now.Count > 0 ? SeaHunt(c, now) : GiveUp(c, $"{string.Join(", ", sea)} too strong yet");
            }
            if (LeaveWaters(c)) return BehaviourResult.Running;
            PickUpSpoils(c, q);
            if (missing.Count > 0)
            {
                string? prey = missing.FirstOrDefault(name => HuntScene(c, name) != 0);
                return prey != null ? Hunt(c, prey) : GiveUp(c, $"{string.Join(", ", missing)} too strong yet");
            }
            BehaviourResult? collecting = Procure(c, q, q.Collect, preferDrops: true);
            if (collecting != null) return collecting.Value;
            HandIn(c);
            return BehaviourResult.Running;
        }

        /// <summary>The spoils window (view 25): take the articles the step wants (a kill step's Collect, a bring step's drops).</summary>
        private void PickUpSpoils(BotContext c, AtlasQuest q)
        {
            if (c.Time < _nextPick || (q.Collect.Count == 0 && q.Needs.Count == 0)) return;
            // only what the step still lacks: a surplus of goods would fill the hold and leave no room for the rest
            foreach (ItemSlot spoil in c.See.Items(FarmBehaviour.SpoilsView)
                         .Where(i => q.Collect.Concat(q.Needs).Any(n => n.Item == i.Name && Carried(c, q, i.Name) < n.Amount)).ToList())
                c.Client.ClickItem(FarmBehaviour.SpoilsView, spoil.Index);
            _nextPick = c.Time + 1.5;
        }

        /// <summary>Hunts land monsters of that name: the nearest in sight, else travels to the nearest scene they live in.</summary>
        private BehaviourResult Hunt(BotContext c, string prey)
        {
            // wounded: rest first (RestBehaviour). Only ashore: at sea HpRatio is the hull, and a battered ship on its way back
            // to a land hunt returned Done at every tick while Rest never runs at sea, so the bot drifted on the world map
            // until the test's end (BotProfessionChainTests at 744 after 617's sea fights left the hull at 4 %)
            if (c.See.OnLand && c.See.HpRatio < 0.35)
            {
                if (_target != 0 && _quest != null && LostTo(c, prey) is BehaviourResult aside) return aside;
                return BehaviourResult.Done;
            }
            // a weapon in hand before a tough one, then healing potions when the prey is tough or the bag runs low (kill targets
            // and the droppers of wanted articles)
            if (_target == 0 && ArmUp(c, prey) is BehaviourResult arming) return arming;
            if (_target == 0 && StockPotions(c, prey) is BehaviourResult stocking) return stocking;
            // a tough one (a boss such as 749's Depressed Poet) is taken on at full strength: with no recovery in a fight the bot
            // set on him at 37 % HP, fled, and he was whole again by the time it came back
            if (c.See.OnLand && c.See.HpRatio < 0.9 && !c.See.UnderAttack && Tough(c, prey))
            {
                _target = 0;
                if (!c.Memory.ContainsKey(RestBehaviour.BeforeFightKey)) c.Log($"resting to full before {prey} ({c.See.Hp}/{c.See.MaxHp} HP)");
                c.Memory[RestBehaviour.BeforeFightKey] = true;
                return BehaviourResult.Done;
            }
            Entity? target = _target != 0 ? c.World.Find(_target) : null;
            if (target == null || !target.Visible || target.Int("Dead") != 0)
            {
                target = c.See.Monsters.Where(m => TargetNames.SameCreature(prey, m.Name) && m.Visible && c.Hunts(m)).OrderBy(c.See.DistanceTo).FirstOrDefault();
                _target = target?.Id ?? 0;
                if (target != null) _huntTravelFailures = 0;
                if (target == null)
                {
                    int scene = HuntScene(c, prey);
                    if (scene == 0) return GiveUp(c, $"no hunting ground for {prey}");
                    if (scene != c.See.SceneId)
                    {
                        c.Nav.TravelTo(scene);
                        c.Nav.Update();
                        if (c.Nav.TravelStatus != NavStatus.Failed) return BehaviourResult.Running;
                        // a route can fail once on a busy server (a scene change that timed out): try again before the
                        // quest is set aside (BotProfessionChain740 in a full run gave 744 up after one failed leg)
                        if (++_huntTravelFailures < 3)
                        {
                            c.Log($"route to the hunting ground of {prey} failed, trying again ({_huntTravelFailures})");
                            c.Nav.Stop();
                            return BehaviourResult.Running;
                        }
                        _huntTravelFailures = 0;
                        return GiveUp(c, "cannot reach the hunting ground");
                    }
                    List<AtlasMonster> spawns = c.Atlas.Monsters.Where(m => m.Scene == scene && TargetNames.SameCreature(prey, m.Name))
                        .OrderBy(m => c.See.DistanceTo(m.X, m.Z)).ToList();
                    // a spawn point off the walkable ground (the navigator fails at once: "is not on open ground") is tried once:
                    // asked again every tick, the bot stood still until the step's two-hour limit (BotProfessionChainTests:
                    // 5180200's pirate on Thassos, the chain waiting behind it)
                    AtlasMonster? spawn = spawns.FirstOrDefault(m => !_unreachableSpawns.Contains((m.Scene, m.X, m.Z)));
                    if (spawn == null && spawns.Count > 0) return GiveUp(c, $"no {prey} ground within reach in {c.Atlas.NameOf(scene)}");
                    if (spawn != null && c.Nav.Update() != NavStatus.Moving && c.See.DistanceTo(spawn.X, spawn.Z) > 8f)
                    {
                        c.Nav.GoTo(spawn.X, spawn.Z, 4f);
                        if (c.Nav.Status == NavStatus.Failed) _unreachableSpawns.Add((spawn.Scene, spawn.X, spawn.Z));
                    }
                    return BehaviourResult.Running;
                }
            }
            Fighting.Engage(c, target, ref _nextSwing);
            return BehaviourResult.Running;
        }

        /// <summary>Sea targets: the pirate hunter (PirateBehaviour) limited to the wanted ship classes, in the waters where they
        /// sail; it repairs at a shipyard when the hull is low and sails out again.</summary>
        private BehaviourResult SeaHunt(BotContext c, List<string> wanted)
        {
            string key = string.Join("|", wanted);
            if (_sea == null) _sea = new PirateBehaviour();
            if (key != _seaWanted)
            {
                _seaWanted = key;
                _seaFailures = 0;
                _seaRetryAt = 0;
                _sea.Wanted = ship => wanted.Any(name => TargetNames.Matches(name, ship));
                c.Log($"sea hunt: {string.Join(", ", wanted)}");
                _sea.Start(c);
            }
            if (c.Time < _seaRetryAt) return BehaviourResult.Running;
            if (c.See.AtSea) _seaFailures = 0;
            BehaviourResult r = _sea.Tick(c);
            // a repair errand ends Done: sail out again; a failed voyage is retried a little later, a few times and no more
            if (r == BehaviourResult.Done) _sea.Start(c);
            else if (r == BehaviourResult.Failed)
            {
                if (_sea.CannotHunt.Length > 0) return GiveUp(c, _sea.CannotHunt);
                if (++_seaFailures >= MaxSeaFailures) return GiveUp(c, $"the ship could not get out to the pirates {_seaFailures} times: {c.Nav.LastFailure}");
                _seaRetryAt = c.Time + SeaRetrySeconds;
                if (c.Time - _stageAt > 120) return GiveUp(c, "cannot reach the pirates' waters");
                _sea.Start(c);
            }
            else _stageAt = c.Time;
            return BehaviourResult.Running;
        }

        /// <summary>Out of a battlefield after a sea hunt: its Leave button (LeaveGroup), asked every five seconds while it
        /// refuses (no fighting for 30 s first). True while still inside.</summary>
        private bool LeaveWaters(BotContext c)
        {
            if (_seaWanted.Length > 0)
            {
                _seaWanted = "";
                _sea?.Stop(c);
            }
            if (!c.See.AtSea || !c.Atlas.IsBattlefieldScene(c.See.SceneId)) return false;
            if (c.Time - _leaveAsked >= 5)
            {
                _leaveAsked = c.Time;
                c.Client.Command("LeaveGroup");
            }
            return true;
        }

        /// <summary>Carried toward a need: in the bag, hold and cabin, plus what earlier trips handed in, plus the shipyard's gear
        /// aboard that the server counts too (ClientSession.QuestHeld): rounds in the magazine (view 9), the fitted armour and the
        /// mounted guns (ship equipment view 10).</summary>
        private int Carried(BotContext c, AtlasQuest q, string item)
            => Aboard(c, item) + _handed.GetValueOrDefault(item);

        private static int Aboard(BotContext c, string item)
            => c.See.CountOf(item) + c.See.Items(MagazineView).Concat(c.See.Items(ShipEquipmentView)).Where(i => i.Name == item).Sum(i => i.Amount);

        private const int MagazineView = 9, ShipEquipmentView = 10, AmmunitionLot = 10;

        /// <summary>
        /// Gets the articles a step wants: bought from the nearest shop that sells them, else taken from the monsters that
        /// drop them (a kill step's articles: the droppers first). Null once everything is carried.
        /// </summary>
        private BehaviourResult? Procure(BotContext c, AtlasQuest q, List<(string Item, int Amount)> needs, bool preferDrops)
        {
            (string item, int amount) = needs.FirstOrDefault(n => Carried(c, q, n.Item) < n.Amount);
            if (item == null) return null;
            int shortBy = amount - Carried(c, q, item);
            if (WildPlant(q, item) is { } plant && Seller(c, item) == null) return PickPlant(c, plant, shortBy);
            string? dropper = Dropper(c, item);
            if (dropper != null && (preferDrops || Seller(c, item) == null) && _buying != item)
            {
                // the hold is full ("Your ship cannot carry ..."): hand in what is aboard, then come back for the rest
                if (c.See.HoldFullAt > _holdFullSeen && needs.Any(n => c.See.CountOf(n.Item) > 0))
                {
                    _holdFullSeen = c.See.HoldFullAt;
                    c.Log("the hold is full: handing in what is aboard");
                    HandIn(c);
                    return BehaviourResult.Running;
                }
                if (ErrandNpc != null && _shop != null) { CloseDialogue(c, ErrandNpc.Id); EndErrand(); _shop = null; }
                return Hunt(c, dropper);
            }
            return Buy(c, q, item, shortBy);
        }

        /// <summary>The kind of a crop a beginner's task asks for: anyone on it can pick the plant where it grows wild (server
        /// ClientSession.QuestPlants); null for every other article or task.</summary>
        private static CropKind? WildPlant(AtlasQuest q, string item) => Crops070.BeginnersTask(q.MaxLevel) ? Crops070.ByCrop(item) : null;

        /// <summary>The nearest land scene where this plant grows wild (0: none within reach).</summary>
        private static int PlantScene(BotContext c, CropKind plant)
            => Crops070.WildScenesOf(plant.Seed).Select(scene => (scene, route: c.Atlas.Route(c.See.SceneId, scene))).Where(x => x.route != null)
                .OrderBy(x => x.route!.Count).Select(x => x.scene).FirstOrDefault();

        private int _plant;
        private double _plantAt, _noPlantSince;

        /// <summary>Goes to the nearest standing plant of the kind, as the task log's link takes a player, and picks it.</summary>
        private BehaviourResult PickPlant(BotContext c, CropKind kind, int shortBy)
        {
            if (ErrandNpc != null) { CloseDialogue(c, ErrandNpc.Id); EndErrand(); _shop = null; }
            int scene = PlantScene(c, kind);
            if (scene == 0) return GiveUp(c, $"no way to where {kind.Crop} grows");
            if (c.See.SceneId != scene)
            {
                _plant = 0;
                c.Nav.TravelTo(scene);
                c.Nav.Update();
                return c.Nav.TravelStatus == NavStatus.Failed ? GiveUp(c, "cannot reach the plants") : BehaviourResult.Running;
            }
            Entity? plant = _plant != 0 ? c.World.Find(_plant) : null;
            if (plant == null || !plant.Visible || plant.Model != kind.Model || c.Time - _plantAt > 90)
            {
                plant = c.World.Entities.Values.Where(e => Crops070.IsWildPlantObject(e.Id) && e.Visible && e.Model == kind.Model && e.Id != _plant)
                    .OrderBy(e => c.KeepsApart && HuntBoard.Claimed(c.See.Name, scene, e.Id) ? 1 : 0).ThenBy(e => c.See.DistanceTo(e)).FirstOrDefault();
                _plant = plant?.Id ?? 0;
                _plantAt = c.Time;
                _nextPick = 0;
                if (plant != null) c.Log($"picking {kind.Crop} ({shortBy} to go)");
            }
            if (plant == null)
            {
                // all picked: they grow again within minutes
                if (_noPlantSince == 0) _noPlantSince = c.Time;
                return c.Time - _noPlantSince > 600 ? GiveUp(c, $"no {kind.Crop} grows here") : BehaviourResult.Running;
            }
            _noPlantSince = 0;
            if (c.KeepsApart) HuntBoard.Claim(c.See.Name, scene, plant.Id);
            if (c.See.DistanceTo(plant) > 3f)
            {
                c.Nav.GoTo(plant.X, plant.Z, 2f);
                c.Nav.Update();
                return BehaviourResult.Running;
            }
            if (c.Time >= _nextPick)
            {
                c.Client.Interact(plant.Id);
                _nextPick = c.Time + 4;
            }
            return BehaviourResult.Running;
        }

        private BehaviourResult Buy(BotContext c, AtlasQuest q, string item, int shortBy)
        {
            if (_shop == null || _buying != item)
            {
                _shop = Seller(c, item);
                if (_shop == null) return GiveUp(c, $"nobody sells {item}");
                _buying = item;
                _asked = false;
                _madeRoom = false;
                _boughtAt = 0;
                _fruitless = 0;
                c.Log($"buying {shortBy} x {item} from {_shop.Name} in {c.Atlas.NameOf(_shop.Scene)}");
                BeginErrand(_shop);
            }
            if (_boughtAt > 0)
            {
                if (Aboard(c, item) > _carriedBefore)
                {
                    _boughtAt = 0;
                    _asked = false;
                    _fruitless = 0;
                    return BehaviourResult.Running;
                }
                if (c.Time - _boughtAt < 5) return BehaviourResult.Running;
                _boughtAt = 0;
                _asked = false;
                if (++_fruitless >= 2)
                {
                    // the hold or the purse is full: a trip-by-trip delivery hands in what is aboard and comes back
                    CloseDialogue(c, _shop.Id);
                    _shop = null;
                    _buying = "";
                    if (q.Kind == "Bring" && q.Needs.Any(n => Aboard(c, n.Item) > 0))
                    {
                        HandIn(c);
                        return BehaviourResult.Running;
                    }
                    return GiveUp(c, $"could not buy {item} (money {c.See.Money})");
                }
            }
            AtlasNpc shop = _shop;
            BehaviourResult r = Errand(c, visit => BuyOption(shop, visit, item), () => Shopping.Find(c, item) != null);
            if (r == BehaviourResult.Failed) return GiveUp(c, $"{shop.Name} unreachable or not selling {item}");
            if (r != BehaviourResult.Done) return BehaviourResult.Running;
            ItemSlot? slot = Shopping.Find(c, item);
            if (slot == null) return GiveUp(c, $"{item} not on the shelf");
            int count = shortBy;
            if (slot.View == ViewId.TradeGoods || slot.View == ViewId.Provision)
            {
                // other goods in the hold (loot carried home, an earlier step's surplus): sold here first to make room, as a
                // player would; the articles of accepted steps (ReserveQuestArticles) stay aboard
                if (!_madeRoom)
                {
                    HashSet<string> keep = c.Memory.TryGetValue(SellLootBehaviour.ReservedKey, out object? kept) && kept is HashSet<string> set ? set : new HashSet<string>();
                    List<ItemSlot> other = c.See.Goods.Where(s => s.ShowPrice > 0 && s.Name != item && !keep.Contains(s.Name)).ToList();
                    if (other.Count > 0)
                    {
                        foreach (ItemSlot cargo in other) Shopping.Sell(c, cargo);
                        c.Log($"selling {other.Count} other goods to make room for {item}");
                        _madeRoom = true;
                        _asked = false;
                        return BehaviourResult.Running;
                    }
                }
                // goods for the hold: click them like a player, the shop answers how many fit the hold and the purse (BuyInfo)
                if (!_asked)
                {
                    c.See.BuyOffer = null;
                    c.Client.Command(TextCommands.Select(slot.View, 0, slot.Index));
                    _asked = true;
                    _askedAt = c.Time;
                    return BehaviourResult.Running;
                }
                var answer = c.See.BuyOffer;
                bool answered = answer != null && answer.Value.View == slot.View && answer.Value.Index == slot.Index;
                if (!answered && c.Time - _askedAt < 4) return BehaviourResult.Running;
                if (answered) count = Math.Min(count, answer!.Value.Most);
            }
            _carriedBefore = Aboard(c, item);
            // the shipyard's ammunition shelf sells by the lot of 10 rounds (seanpcs.json Ammunition Lot)
            if (slot.View == Shopping.YardAmmunition) count = (count + AmmunitionLot - 1) / AmmunitionLot;
            int bought = count > 0 ? Shopping.Buy(c, item, count) : 0;
            if (bought > 0) c.Log($"buying {bought} x {item} at {slot.Cost}");
            _boughtAt = c.Time;
            return BehaviourResult.Running;
        }

        /// <summary>
        /// One more fight lost to the prey: driven off below 35 % HP with no kill of it since the last time (a hunt that wears
        /// the bot down while it still kills is slow, not lost). After three in a row, with other quests open, this one is set
        /// aside for half an hour: with no recovery in a fight (owner decision 2026-12-21) a novice beaten again and again by
        /// the Bellwethers of side task 615 never got to 744's pheasants (BotProfessionChainTests). The only open quest is kept:
        /// the bot rests, stocks potions and tries again.
        /// </summary>
        private BehaviourResult? LostTo(BotContext c, string prey)
        {
            _target = 0;
            int kills = c.See.KillsByName.TryGetValue(prey, out int k) ? k : 0;
            int lost = _lost.TryGetValue(prey, out var was) && was.Kills == kills ? was.Lost + 1 : 1;
            _lost[prey] = (lost, kills);
            if (lost < LossesBeforeSettingAside || _quest == null || Accepted(c).Count(id => id != _quest.Id) == 0) return null;
            _lost.Remove(prey);
            int id = _quest.Id;
            BehaviourResult result = GiveUp(c, $"lost {lost} fights to {prey}: set aside");
            _avoid[id] = c.Time + SetAsideSeconds;
            return result;
        }

        /// <summary>HP potions a bot wants in the bag before a tough kill step, and the share of its silver it spends on them.</summary>
        public const int PotionsWanted = 8, PotionBudgetPercent = 25;

        private int HpPotionsCarried(BotContext c) => c.See.Bag.Where(slot => c.Atlas.HealOf(slot.Name) > 0).Sum(slot => slot.Amount);

        /// <summary>A boss or elite, or anything that could take half the bot's HP: an aggressive monster with 100+ HP, or HP
        /// near the bot's own.</summary>
        private static bool Tough(BotContext c, string prey)
            => c.Atlas.Monsters.Where(m => m.Name == prey).Any(m => m.Aggressive && m.Hp >= 100 || m.Hp * 2 >= Math.Max(1, c.See.MaxHp));

        /// <summary>
        /// Before a tough kill step (or with no potion left), healing potions from the nearest Apothecary that sells them, at its
        /// normal price, up to &lt;see cref="PotionsWanted"/&gt; and at most &lt;see cref="PotionBudgetPercent"/&gt; % of the silver
        /// (owner decision 2026-12-21: no standing recovery in a fight, so the slow-journey bot fights as a player does, with
        /// potions; Fighting / BotCombatSkills.Sustain drinks them under the server's cooldowns). Again when the bag runs low
        /// (under 2), at most every 4 minutes; a shop that cannot be reached or sells none is skipped. Null when nothing (more) is to be bought.
        /// </summary>
        private BehaviourResult? StockPotions(BotContext c, string prey)
        {
            if (c.See.AtSea || _potion == null && c.Time < _potionRetryAt) return null;
            int carried = HpPotionsCarried(c);
            if (_potion == null && (carried >= PotionsWanted || carried >= 2 && !Tough(c, prey))) return null;
            if (_potion == null || _potionShop == null)
            {
                int scene = c.See.SceneId, maxHp = Math.Max(1, c.See.MaxHp);
                var choice = c.Atlas.HealItems.Where(item => !c.Atlas.IsInstant(item))
                    .Select(item => (item, heal: c.Atlas.HealOf(item), shop: c.Atlas.Npcs.Where(npc => npc.Sells(item) && !npc.Name.Contains("Black Market"))
                        .Select(npc => (npc, route: c.Atlas.Route(scene, npc.Scene, allowSea: false))).Where(x => x.route != null)
                        .OrderBy(x => x.route!.Count).ThenBy(x => x.npc.Scene == scene ? c.See.DistanceTo(x.npc.X, x.npc.Z) : 0).Select(x => x.npc).FirstOrDefault()))
                    .Where(x => x.shop != null)
                    // the smallest that heals a quarter of the bot, else the largest on sale
                    .OrderBy(x => x.heal >= maxHp / 4 ? 0 : 1).ThenBy(x => x.heal >= maxHp / 4 ? x.heal : -x.heal).ThenBy(x => c.Atlas.ShopPriceOf(x.item))
                    .FirstOrDefault();
                if (choice.shop == null)
                {
                    c.Log("no Apothecary within reach for healing potions");
                    _potionRetryAt = c.Time + 600;
                    return null;
                }
                (_potion, _potionShop) = (choice.item, choice.shop);
                c.Log($"stocking healing potions ({_potion}, {carried} carried) at {_potionShop.Name} in {c.Atlas.NameOf(_potionShop.Scene)} before {prey}");
                BeginErrand(_potionShop);
            }
            string potion = _potion;
            if (_potionBoughtAt > 0)
            {
                if (c.Time - _potionBoughtAt < 3) return BehaviourResult.Running;
                c.Log($"potions now {HpPotionsCarried(c)}");
                return EndPotions(c);
            }
            BehaviourResult r = Errand(c, visit => TradeOption(visit), () => Shopping.Find(c, potion) != null);
            if (r == BehaviourResult.Failed) { c.Log($"no potions from {_potionShop.Name}"); return EndPotions(c); }
            if (r != BehaviourResult.Done) return BehaviourResult.Running;
            ItemSlot? slot = Shopping.Find(c, potion);
            int price = Math.Max(1, slot?.Cost ?? 0);
            int count = slot == null ? 0 : Math.Min(PotionsWanted - carried, (int)((long)c.See.Money * PotionBudgetPercent / 100 / price));
            if (count <= 0) { c.Log($"no potions bought (silver {c.See.Money}, price {price})"); return EndPotions(c); }
            int bought = Shopping.Buy(c, potion, count);
            c.Log($"buying {bought} x {potion} at {price}");
            _potionBoughtAt = c.Time;
            return BehaviourResult.Running;
        }

        private string? _weapon;
        private AtlasNpc? _weaponShop;
        private double _weaponBoughtAt, _weaponRetryAt;

        /// <summary>
        /// Before a tough prey with no weapon it may wield (worn or carried), the strongest one on sale within reach that its
        /// learned skills allow, for at most 40 % of its silver. A novice fought 749's Depressed Poet bare-handed (one point a
        /// blow against his 175 HP): with no recovery in a fight that could not be won.
        /// </summary>
        private BehaviourResult? ArmUp(BotContext c, string prey)
        {
            if (c.See.AtSea || _weapon == null && (c.Time < _weaponRetryAt || !Tough(c, prey))) return null;
            if (_weapon == null)
            {
                if (c.See.Worn.Any(Gear.IsWeapon) || c.See.GearBag.Concat(c.See.Bag).Any(slot => Gear.IsWeapon(slot) && Gear.Usable(slot) && Gear.MayWield(c, slot.Name)))
                    return null;
                int scene = c.See.SceneId;
                long budget = (long)c.See.Money * 40 / 100;
                var choice = c.Atlas.Weapons.Where(item => Gear.MayWield(c, item) && c.Atlas.ShopPriceOf(item) is int price && price > 0 && price <= budget)
                    .Select(item => (item, attack: c.Atlas.WeaponOf(item)!.Value.Attack, shop: c.Atlas.Npcs.Where(npc => npc.Sells(item) && !npc.Name.Contains("Black Market"))
                        .Select(npc => (npc, route: c.Atlas.Route(scene, npc.Scene, allowSea: false))).Where(x => x.route != null)
                        .OrderBy(x => x.route!.Count).Select(x => x.npc).FirstOrDefault()))
                    .Where(x => x.shop != null).OrderByDescending(x => x.attack).ThenBy(x => c.Atlas.ShopPriceOf(x.item)).FirstOrDefault();
                if (choice.shop == null)
                {
                    c.Log($"no weapon within reach or purse before {prey}");
                    _weaponRetryAt = c.Time + 900;
                    return null;
                }
                (_weapon, _weaponShop) = (choice.item, choice.shop);
                c.Log($"buying a weapon ({_weapon}) at {_weaponShop.Name} in {c.Atlas.NameOf(_weaponShop.Scene)} before {prey}");
                BeginErrand(_weaponShop);
            }
            string weapon = _weapon;
            if (_weaponBoughtAt > 0)
            {
                if (c.Time - _weaponBoughtAt < 3) return BehaviourResult.Running;
                Gear.WearWeapon(c);
                return EndWeapon(c);
            }
            BehaviourResult r = Errand(c, visit => TradeOption(visit), () => Shopping.Find(c, weapon) != null);
            if (r == BehaviourResult.Failed) { c.Log($"no {weapon} from {_weaponShop!.Name}"); return EndWeapon(c); }
            if (r != BehaviourResult.Done) return BehaviourResult.Running;
            int bought = Shopping.Find(c, weapon) != null ? Shopping.Buy(c, weapon, 1) : 0;
            c.Log($"bought {bought} x {weapon}");
            _weaponBoughtAt = c.Time;
            return BehaviourResult.Running;
        }

        private BehaviourResult? EndWeapon(BotContext c)
        {
            if (_weaponShop != null) CloseDialogue(c, _weaponShop.Id);
            EndErrand();
            _weapon = null;
            _weaponShop = null;
            _weaponBoughtAt = 0;
            _weaponRetryAt = c.Time + 300;
            return null;
        }

        private BehaviourResult? EndPotions(BotContext c)
        {
            if (_potionShop != null) CloseDialogue(c, _potionShop.Id);
            EndErrand();
            // once a step, and again when the bag runs low (a shop out of reach or a thin purse: not before 4 minutes)
            _potion = null;
            _potionShop = null;
            _potionRetryAt = c.Time + 240;
            _potionBoughtAt = 0;
            return null;
        }

        /// <summary>The option that opens the shelf with the article: the shipyard window (ShipyardOption.Buy) for the yard's
        /// own goods, else Trade.</summary>
        private static int BuyOption(AtlasNpc npc, NpcVisit visit, string item)
            => npc.Shop.TryGetValue(ViewId.Shipyard, out List<string>? yard) && yard.Contains(item) ? ToolShops.YardShopOption : TradeOption(visit);

        /// <summary>Skill: the skill or stunt at the level asked. A tutor teaches the first level of a skill and the next level of
        /// a stunt (its skill learned first); higher skill levels come with use, which the bot does not wait for here.</summary>
        private BehaviourResult SkillStep(BotContext c, AtlasQuest q)
        {
            string key = SkillKey(q);
            if (KnownLevel(c, key) >= q.Count)
            {
                if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                EndErrand();
                HandIn(c);
                return BehaviourResult.Running;
            }
            if (KnownLevel(c, key) > 0 && !key.StartsWith("US_", StringComparison.Ordinal)) return GiveUp(c, $"{key} must rise by use to {q.Count}");
            // a stunt's skill comes first (US_HOOK: Sea Battle)
            string lesson = key.StartsWith("US_", StringComparison.Ordinal) && StuntSkill(key) is { } skill && c.See.SkillLevel(skill) <= 0 ? skill : key;
            int kind = lesson.StartsWith("US_", StringComparison.Ordinal) ? 3 : 1;
            if (_lessonAt > 0)
            {
                if (_lessonKey == lesson && KnownLevel(c, lesson) > _lessonLevel) { _lessonAt = 0; return BehaviourResult.Running; }
                return c.Time - _lessonAt > 8 ? GiveUp(c, $"the tutor did not teach {lesson}") : BehaviourResult.Running;
            }
            if (ErrandNpc == null)
            {
                AtlasNpc? tutor = Tutor(c) ?? NearestNpc(c, npc => npc.Options.Contains("SkillTutor"), allowSea: true);
                if (tutor == null) return GiveUp(c, "no Skill Tutor");
                BeginErrand(tutor);
            }
            BehaviourResult result = Errand(c, visit => visit.Offers(DialogueAction.SkillTutor) ? (int)DialogueAction.SkillTutor : visit.OptionContaining("skill"));
            if (result == BehaviourResult.Failed) return GiveUp(c, "Skill Tutor unreachable");
            if (result == BehaviourResult.Done)
            {
                _lessonKey = lesson;
                _lessonLevel = KnownLevel(c, lesson);
                c.Log($"lesson: {lesson}");
                c.Client.Command(TextCommands.Skill(kind, lesson));
                _lessonAt = c.Time;
            }
            return BehaviourResult.Running;
        }

        /// <summary>Deposit: pay the amount in at a bank clerk (its Bank option opens the bank window; DepositMoney).</summary>
        private BehaviourResult DepositStep(BotContext c, AtlasQuest q)
        {
            int amount = Math.Max(1, q.Count);
            if (c.Self.Int("BankMoney") >= amount)
            {
                if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                EndErrand();
                HandIn(c);
                return BehaviourResult.Running;
            }
            if (_depositAt > 0) return c.Time - _depositAt > 8 ? GiveUp(c, "the deposit did not arrive") : BehaviourResult.Running;
            if (ErrandNpc == null)
            {
                AtlasNpc? bank = Bank(c);
                if (bank == null) return GiveUp(c, "no bank clerk");
                BeginErrand(bank);
            }
            BehaviourResult result = Errand(c, visit => visit.Offers(DialogueAction.Bank) ? (int)DialogueAction.Bank : visit.OptionContaining("deposit"));
            if (result == BehaviourResult.Failed) return GiveUp(c, "bank clerk unreachable");
            if (result == BehaviourResult.Done)
            {
                int pay = amount - c.Self.Int("BankMoney");
                if (c.See.Money < pay) return GiveUp(c, $"{pay} silver to deposit, {c.See.Money} carried");
                c.Log($"depositing {pay} silver");
                c.Client.DepositMoney(pay);
                _depositAt = c.Time;
            }
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c)
        {
            base.Stop(c);
            _sea?.Stop(c);
        }
    }
}
