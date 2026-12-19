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
    /// deliver, visit and land kill quests whose giver it can reach. Accepts at the giver (Quests option, then the quest's
    /// line), does the objective, returns to the NPC the quest is handed in to. Progress comes from the journal tables the
    /// server sends (Task_Accepted / Task_Completed), so it resumes quests accepted in earlier sessions.
    /// </summary>
    public sealed class QuestBehaviour : ErrandBehaviour
    {
        private enum Stage { Pick, ToGiver, Choose, Confirm, Work, HandIn }

        private Stage _stage;
        private AtlasQuest? _quest;
        private double _stageAt;
        private NpcDialogueMessage? _paged;
        private int _pages;
        private bool _acceptSent;
        private double _startedAt;
        private int _target;
        private double _nextPick;
        private double _nextSwing;
        private int _killsAtStart;
        private readonly Dictionary<int, double> _avoid = new Dictionary<int, double>();

        /// <summary>Kinds the bot knows how to do.</summary>
        public static readonly string[] Kinds = { "Talk", "Deliver", "Visit", "Kill", "Learn" };

        /// <summary>Skills a bot learns for a Learn step that names none (cheap gathering lessons, each with its starter tool).</summary>
        private static readonly string[] LessonChoices = { "SKILL_MINING", "SKILL_LUMBER", "SKILL_PLANTING" };
        private double _lessonAt;
        private string? _lessonKey;

        public double GiveUpSeconds { get; set; } = 600;

        public override double Score(BotContext c)
        {
            if (_quest != null && _stage != Stage.Pick) return 0.75;
            if (c.Time < c.Orders.HoldUntil) return 0;
            if (Accepted(c).Any(id => c.Atlas.Quests.TryGetValue(id, out AtlasQuest? q) && Doable(c, q, accepted: true))) return 0.6;
            return c.See.OnLand && Candidates(c).Any() ? 0.5 : 0;
        }

        public override void Start(BotContext c)
        {
            if (_quest != null && _stage != Stage.Pick)
            {
                // Resumed after another behaviour interrupted (Stop ended the errand): walk to the NPC again.
                if (_stage is Stage.ToGiver or Stage.Choose or Stage.Confirm && Npc(c, _quest.Giver) is { } giver) { BeginErrand(giver); _stage = Stage.ToGiver; }
                else if (_stage == Stage.HandIn && Npc(c, _quest.ReturnTo) is { } to) BeginErrand(to);
                return;
            }
            _stage = Stage.Pick;
            _quest = null;
        }

        private static HashSet<int> Ids(BotContext c, string table)
            => new HashSet<int>(c.World.Table(table)?.Rows.Select(row => Convert.ToInt32(row[0])) ?? Enumerable.Empty<int>());

        private static HashSet<int> Accepted(BotContext c) => Ids(c, "Task_Accepted");

        private static HashSet<int> Completed(BotContext c) => Ids(c, "Task_Completed");

        private bool Doable(BotContext c, AtlasQuest q, bool accepted)
        {
            if (q.Gated || !Kinds.Contains(q.Kind) || (_avoid.TryGetValue(q.Id, out double until) && c.Time < until)) return false;
            if (!accepted && q.Giver == 0) return false;
            AtlasNpc? giver = Npc(c, accepted ? q.ReturnTo : q.Giver);
            if (giver == null || c.Atlas.Route(c.See.SceneId, giver.Scene, allowSea: false) == null) return false;
            switch (q.Kind)
            {
                case "Talk":
                case "Deliver":
                    return Npc(c, q.Target) is { } target && c.Atlas.Route(giver.Scene, target.Scene, allowSea: false) != null;
                case "Visit":
                    return q.Scene != 0 && c.Atlas.Route(giver.Scene, q.Scene, allowSea: false) != null;
                case "Kill":
                    return HuntScene(c, q.TargetName) != 0 && q.Collect.All(need => c.See.CountOf(need.Item) >= need.Amount || Dropper(c, need.Item) != null);
                case "Learn":
                    return Tutor(c) != null && LessonKey(c, q) != null;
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
            return NearestNpc(c, npc => npc.Options.Contains("SkillTutor") && WorldAtlas.PortOf(npc.Scene) == port);
        }

        /// <summary>The lesson a Learn step asks for: its skill, else one this bot does not know yet.</summary>
        private static string? LessonKey(BotContext c, AtlasQuest q)
            => q.TargetName.Length > 0 ? q.TargetName : LessonChoices.FirstOrDefault(key => c.See.SkillLevel(key) <= 0);

        private static AtlasNpc? Npc(BotContext c, int id) => id == 0 ? null : c.Atlas.Npcs.FirstOrDefault(n => n.Id == id);

        /// <summary>The weakest land monster in reach whose loot holds the article (a Kill step's Collect).</summary>
        private static string? Dropper(BotContext c, string item)
        {
            int max = Fighting.MaxMonsterLevel(c);
            return c.Atlas.DroppersOf(item).Where(m => m.Level <= max).Select(m => m.Name).FirstOrDefault(name => HuntScene(c, name) != 0);
        }

        /// <summary>What a Kill step hunts now: its target until the kills are made, then the droppers of an article still missing;
        /// null when everything is done.</summary>
        private string? Prey(BotContext c, AtlasQuest q)
        {
            if ((c.See.KillsByName.TryGetValue(q.TargetName, out int killed) ? killed : 0) - _killsAtStart < q.Count) return q.TargetName;
            foreach ((string item, int amount) in q.Collect)
                if (c.See.CountOf(item) < amount) return Dropper(c, item) ?? q.TargetName;
            return null;
        }

        private static int HuntScene(BotContext c, string prey)
        {
            int max = Fighting.MaxMonsterLevel(c);
            return c.Atlas.Monsters
                .Where(m => m.Name.Equals(prey, StringComparison.OrdinalIgnoreCase) && m.Level <= max && !WorldAtlas.IsSeaKind(c.Atlas.KindOf(m.Scene)))
                .Select(m => m.Scene).Distinct()
                .Where(scene => c.Atlas.Route(c.See.SceneId, scene, allowSea: false) != null)
                .OrderBy(scene => c.Atlas.Route(c.See.SceneId, scene, allowSea: false)!.Count).FirstOrDefault();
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
                _avoid[_quest.Id] = c.Time + 900;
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
            if (_quest != null && c.Time - _startedAt > GiveUpSeconds) return GiveUp(c, "too long");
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
                    HashSet<int> accepted = Accepted(c);
                    _quest = accepted.Select(id => c.Atlas.Quests.TryGetValue(id, out AtlasQuest? q) ? q : null)
                        .FirstOrDefault(q => q != null && Doable(c, q, accepted: true));
                    _startedAt = c.Time;
                    if (_quest != null)
                    {
                        c.Log($"resuming quest {_quest}");
                        c.Stats.QuestsTaken++;
                        StartWork(c);
                        return BehaviourResult.Running;
                    }
                    _quest = Candidates(c).FirstOrDefault();
                    if (_quest == null) return BehaviourResult.Failed;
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
                case Stage.HandIn:
                {
                    BehaviourResult r = Errand(c, visit => (int)DialogueAction.Bye, () => Completed(c).Contains(_quest!.Id));
                    if (r == BehaviourResult.Failed) return c.Time - _stageAt > 60 ? GiveUp(c, "hand-in failed") : Restart(c);
                    return BehaviourResult.Running;
                }
            }
            return BehaviourResult.Failed;
        }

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
            _killsAtStart = c.See.KillsByName.TryGetValue(_quest!.TargetName, out int k) ? k : 0;
            _lessonAt = 0;
            _lessonKey = null;
            if (_quest!.Kind is "Talk" or "Deliver") HandIn(c);
            else Next(c, Stage.Work);
        }

        private void HandIn(BotContext c)
        {
            AtlasNpc? to = Npc(c, _quest!.ReturnTo);
            if (to == null) return;
            BeginErrand(to);
            Next(c, Stage.HandIn);
        }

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
            if (q.Kind == "Visit")
            {
                if (c.See.SceneId == q.Scene)
                {
                    HandIn(c);
                    return BehaviourResult.Running;
                }
                c.Nav.TravelTo(q.Scene);
                c.Nav.Update();
                return c.Nav.TravelStatus == NavStatus.Failed ? GiveUp(c, "cannot reach the scene") : BehaviourResult.Running;
            }
            if (q.Kind == "Learn") return Learn(c, q);
            // Kill: hunt monsters of that name until the count is reached (counted from our own kill notices), then the
            // monsters that drop the articles to bring along
            // the spoils window (view 25): take the articles to bring along
            if (q.Collect.Count > 0 && c.Time >= _nextPick)
            {
                foreach (ItemSlot spoil in c.See.Items(FarmBehaviour.SpoilsView).Where(i => q.Collect.Any(n => n.Item == i.Name)).ToList())
                    c.Client.ClickItem(FarmBehaviour.SpoilsView, spoil.Index);
                _nextPick = c.Time + 1.5;
            }
            string? prey = Prey(c, q);
            if (prey == null)
            {
                HandIn(c);
                return BehaviourResult.Running;
            }
            if (c.See.HpRatio < 0.35) return BehaviourResult.Done;
            Entity? target = _target != 0 ? c.World.Find(_target) : null;
            if (target == null || !target.Visible || target.Int("Dead") != 0)
            {
                target = c.See.Monsters.Where(m => m.Name.Equals(prey, StringComparison.OrdinalIgnoreCase) && m.Visible).OrderBy(c.See.DistanceTo).FirstOrDefault();
                _target = target?.Id ?? 0;
                if (target == null)
                {
                    int scene = HuntScene(c, prey);
                    if (scene == 0) return GiveUp(c, "no hunting ground");
                    if (scene != c.See.SceneId)
                    {
                        c.Nav.TravelTo(scene);
                        c.Nav.Update();
                        return c.Nav.TravelStatus == NavStatus.Failed ? GiveUp(c, "cannot reach the hunting ground") : BehaviourResult.Running;
                    }
                    AtlasMonster? spawn = c.Atlas.Monsters.FirstOrDefault(m => m.Scene == scene && m.Name.Equals(prey, StringComparison.OrdinalIgnoreCase));
                    if (spawn != null && c.Nav.Update() != NavStatus.Moving && c.See.DistanceTo(spawn.X, spawn.Z) > 8f) c.Nav.GoTo(spawn.X, spawn.Z, 4f);
                    return BehaviourResult.Running;
                }
            }
            Fighting.Engage(c, target, ref _nextSwing);
            return BehaviourResult.Running;
        }
    }
}
