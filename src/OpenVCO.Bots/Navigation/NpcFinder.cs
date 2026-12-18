using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Navigation
{
    /// <summary>The service groups of the "Find NPC" picker, in listing order.</summary>
    public enum NpcGroup
    {
        Shops,
        BankWarehouse,
        ShipyardDocker,
        SkillTutors,
        GuildOfficials,
        QuestGivers,
        Tavern,
        Others,
    }

    /// <summary>One NPC of the city group as the "Find NPC" picker lists it.</summary>
    public sealed class NpcListing
    {
        public AtlasNpc Npc { get; set; } = new AtlasNpc();
        public string Name => Npc.Name;
        public int Id => Npc.Id;
        public int Scene => Npc.Scene;
        public float X => Npc.X;
        public float Z => Npc.Z;
        public NpcGroup Group { get; set; }
        /// <summary>Short service label ("Smithy", "Bank", "Skill Tutor", "Quests", ...).</summary>
        public string Service { get; set; } = "";
        public string SceneName { get; set; } = "";
        /// <summary>Walk distance from the player along the atlas route (straight legs between exits); negative = no route.</summary>
        public float Distance { get; set; } = -1f;
        public bool Reachable => Distance >= 0f;
        /// <summary>An accepted journal quest is handed in to / targets this NPC (its name is in <see cref="JournalQuest"/>).</summary>
        public bool InJournal { get; set; }
        public string JournalQuest { get; set; } = "";
        /// <summary>The NPC offers this player a task now (the server's Quest_Offers table, the dialogue's own rule).</summary>
        public bool QuestAvailable { get; set; }
        public string AvailableQuest { get; set; } = "";
        /// <summary>An accepted task is ready to hand in to this NPC (Quest_Offers state 2).</summary>
        public bool QuestReady { get; set; }
        public string ReadyQuest { get; set; } = "";

        public override string ToString() => $"{Name} #{Id} ({Service}) in {SceneName} {Distance:F0} m";
    }

    /// <summary>One row of the server's Quest_Offers table: an NPC with a task for this player.</summary>
    public sealed class QuestMark
    {
        public int Npc { get; set; }
        public int Quest { get; set; }
        /// <summary><see cref="QuestMarks.Available"/> or <see cref="QuestMarks.Ready"/>.</summary>
        public int State { get; set; }
        public string Name { get; set; } = "";
    }

    /// <summary>
    /// The quest marks the server sends (Quest_Offers, VoyageCentury.Core ClientSession.QuestMarks): the NPCs whose dialogue
    /// offers this player a task now, and those an accepted task is ready to hand in to. The client never works this out
    /// from its own quest data: the server's rule (level, skills, chain step, repeat timer, events ...) is the only one.
    /// </summary>
    public static class QuestMarks
    {
        public const string Table = "Quest_Offers";
        public const int Available = 1;
        public const int Ready = 2;

        /// <summary>The marks, or null when the server sends no such table (an older server: then nothing is marked).</summary>
        public static List<QuestMark>? From(ClientTable? table)
        {
            if (table == null) return null;
            var marks = new List<QuestMark>();
            foreach (object[] row in table.Rows)
            {
                if (row == null || row.Length < 3 || row[0] == null || row[1] == null || row[2] == null) continue;
                try
                {
                    marks.Add(new QuestMark
                    {
                        Npc = Convert.ToInt32(row[0], CultureInfo.InvariantCulture),
                        Quest = Convert.ToInt32(row[1], CultureInfo.InvariantCulture),
                        State = Convert.ToInt32(row[2], CultureInfo.InvariantCulture),
                        Name = row.Length > 3 ? Convert.ToString(row[3], CultureInfo.InvariantCulture) ?? "" : "",
                    });
                }
                catch (FormatException) { }
                catch (InvalidCastException) { }
                catch (OverflowException) { }
            }
            return marks;
        }

        public static List<QuestMark>? From(GameClient client) => From(client.World.Table(Table));

        /// <summary>Changes whenever the table does (a cheap check for a window that shows the marks).</summary>
        public static int Signature(ClientTable? table)
        {
            if (table == null) return -1;
            unchecked
            {
                int hash = table.Rows.Count;
                foreach (object[] row in table.Rows)
                    if (row != null && row.Length >= 3)
                        hash = hash * 31 + (row[0]?.GetHashCode() ?? 0) * 7 + (row[1]?.GetHashCode() ?? 0) * 3 + (row[2]?.GetHashCode() ?? 0);
                return hash;
            }
        }

        /// <summary>The ids of the tasks offered now (state Available); null without the table.</summary>
        public static HashSet<int>? Offered(GameClient client)
            => From(client)?.Where(mark => mark.State == Available).Select(mark => mark.Quest).ToHashSet();
    }

    /// <summary>
    /// The NPCs of a city group for "Find NPC" (OpenVCO feature): every NPC of the scenes sharing the current scene's
    /// place group (<see cref="WorldAtlas.PortOf"/>: the city, its port, suburbs/outskirts and interiors; sea scenes and
    /// instances left out), from the server's NPC data (the atlas), grouped by service, with the journal's quest NPCs and
    /// the givers of available quests marked. No discovery needed.
    /// </summary>
    public static class NpcDirectory
    {
        public static string Title(NpcGroup group) => group switch
        {
            NpcGroup.Shops => "Shops",
            NpcGroup.BankWarehouse => "Bank / Warehouse",
            NpcGroup.ShipyardDocker => "Shipyard / Docker",
            NpcGroup.SkillTutors => "Skill Tutors",
            NpcGroup.GuildOfficials => "Guild / Officials / Nobility",
            NpcGroup.QuestGivers => "Quest Givers",
            NpcGroup.Tavern => "Tavern",
            _ => "Others",
        };

        /// <summary>A land scene of a city group: not the sea, the open ocean or an instance copy.</summary>
        public static bool IsLandScene(WorldAtlas atlas, int scene)
        {
            SceneKind kind = atlas.KindOf(scene);
            return !WorldAtlas.IsSeaKind(kind) && kind != SceneKind.Instance && !PortDirectory.IsHighSeas(scene);
        }

        /// <summary>The land scenes of the scene's city group (the scene itself first).</summary>
        public static List<int> GroupScenes(WorldAtlas atlas, int scene)
        {
            int group = WorldAtlas.PortOf(scene);
            var list = new List<int>();
            if (IsLandScene(atlas, scene)) list.Add(scene);
            foreach (int id in atlas.Scenes.Keys.Concat(atlas.Npcs.Select(n => n.Scene)).Distinct().OrderBy(id => id))
                if (id != scene && WorldAtlas.PortOf(id) == group && IsLandScene(atlas, id)) list.Add(id);
            return list;
        }

        private static bool Has(string name, params string[] words)
            => words.Any(w => name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>Service group and label of an NPC from its dialogue options and its title.</summary>
        public static (NpcGroup Group, string Service) Classify(AtlasNpc npc)
        {
            string n = npc.Name ?? "";
            HashSet<string> o = npc.Options;
            if (o.Contains("SkillTutor") || Has(n, "Skill Tutor", "Instructor")) return (NpcGroup.SkillTutors, "Skill Tutor");
            if (o.Contains("Bank") || Has(n, "Bank")) return (NpcGroup.BankWarehouse, "Bank");
            if (o.Contains("Warehouse") || o.Contains("Mail") || Has(n, "Warehouse")) return (NpcGroup.BankWarehouse, "Warehouse");
            if (Has(n, "Shipyard", "Shipwright")) return (NpcGroup.ShipyardDocker, "Shipyard");
            if (o.Contains("Sail") || Has(n, "Docker", "Harbour", "Harbor")) return (NpcGroup.ShipyardDocker, "Docker");
            if (Has(n, "Tavern", "Bartender", "Barmaid", "Innkeeper", "Sailor Bar")) return (NpcGroup.Tavern, "Tavern");
            if (o.Contains("Guild") || Has(n, "Guild Manager")) return (NpcGroup.GuildOfficials, "Guild");
            if (o.Contains("Nobility") || Has(n, "Official", "King ", "King of", "Queen", "Governor", "Minister", "Mayor", "Consul", "Arena Manager"))
                return (NpcGroup.GuildOfficials, o.Contains("Nobility") ? "Nobility" : "Official");
            if (o.Contains("Trade") || o.Contains("Pet"))
            {
                if (Has(n, "Blacksmith", "Smith", "Weapon", "Armour", "Armor")) return (NpcGroup.Shops, "Smithy");
                if (Has(n, "Tailor", "Clothier")) return (NpcGroup.Shops, "Tailor");
                if (Has(n, "Alchemist", "Apothecary", "Herbalist", "Doctor")) return (NpcGroup.Shops, "Alchemist");
                if (Has(n, "Item", "Provision", "Grocer", "General")) return (NpcGroup.Shops, "Provisions");
                if (Has(n, "Black Market")) return (NpcGroup.Shops, "Black Market");
                if (Has(n, "Trader", "Merchant", "Market")) return (NpcGroup.Shops, "Trader");
                return (NpcGroup.Shops, "Shop");
            }
            if (o.Contains("Quests")) return (NpcGroup.QuestGivers, "Quests");
            if (Has(n, "Priest", "Missionary", "Bishop")) return (NpcGroup.Others, "Church");
            return (NpcGroup.Others, "");
        }

        /// <summary>
        /// Every NPC of the city group of <paramref name="scene"/>, sorted by group, then this scene first, then distance.
        /// accepted: the journal (Task_Accepted quest ids). marks: the server's quest marks (<see cref="QuestMarks"/>);
        /// without them no NPC is marked as having a task (the client's quest data cannot tell what the dialogue offers).
        /// </summary>
        public static List<NpcListing> Build(WorldAtlas atlas, int scene, float x, float z, ICollection<int>? accepted = null, IReadOnlyList<QuestMark>? marks = null)
        {
            accepted ??= Array.Empty<int>();
            var scenes = new HashSet<int>(GroupScenes(atlas, scene));
            var journal = new Dictionary<int, string>();
            foreach (int id in accepted)
            {
                if (!atlas.Quests.TryGetValue(id, out AtlasQuest? q)) continue;
                // who the quest sends the player to: the hand-in NPC and the target (the giver only when the quest returns to him)
                foreach (int npc in new[] { q.ReturnTo, q.Target })
                    if (npc != 0 && !journal.ContainsKey(npc)) journal[npc] = q.Name;
            }
            // what the server's dialogue offers (first task of each NPC, in the server's order) and what is ready to hand in
            var offers = new Dictionary<int, string>();
            var ready = new Dictionary<int, string>();
            foreach (QuestMark mark in marks ?? (IReadOnlyList<QuestMark>)Array.Empty<QuestMark>())
            {
                Dictionary<int, string>? into = mark.State == QuestMarks.Available ? offers : mark.State == QuestMarks.Ready ? ready : null;
                if (into == null || into.ContainsKey(mark.Npc)) continue;
                into[mark.Npc] = mark.Name.Length > 0 ? mark.Name : atlas.Quests.TryGetValue(mark.Quest, out AtlasQuest? q) ? q.Name : "a task";
            }
            var list = new List<NpcListing>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (AtlasNpc npc in atlas.Npcs)
            {
                if (!scenes.Contains(npc.Scene) || string.IsNullOrWhiteSpace(npc.Name)) continue;
                if (!seen.Add(npc.Scene + "|" + npc.Name + "|" + Math.Round(npc.X) + "|" + Math.Round(npc.Z))) continue;
                (NpcGroup group, string service) = Classify(npc);
                var listing = new NpcListing
                {
                    Npc = npc,
                    Group = group,
                    Service = service,
                    SceneName = atlas.NameOf(npc.Scene),
                    Distance = WalkDistance(atlas, scene, x, z, npc.Scene, npc.X, npc.Z),
                };
                if (journal.TryGetValue(npc.Id, out string? jq)) { listing.InJournal = true; listing.JournalQuest = jq; }
                if (offers.TryGetValue(npc.Id, out string? aq)) { listing.QuestAvailable = true; listing.AvailableQuest = aq; }
                if (ready.TryGetValue(npc.Id, out string? rq)) { listing.QuestReady = true; listing.ReadyQuest = rq; }
                if (listing.Service.Length == 0) listing.Service = listing.QuestAvailable ? "Quests" : "";
                list.Add(listing);
            }
            list.Sort((a, b) =>
            {
                int c = a.Group.CompareTo(b.Group);
                if (c != 0) return c;
                c = (a.Scene == scene ? 0 : 1).CompareTo(b.Scene == scene ? 0 : 1);
                if (c != 0) return c;
                float da = a.Reachable ? a.Distance : float.MaxValue, db = b.Reachable ? b.Distance : float.MaxValue;
                c = da.CompareTo(db);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        /// <summary>Walk distance along the atlas route over walk-in exits only (straight legs); negative when unreachable on foot.</summary>
        public static float WalkDistance(WorldAtlas atlas, int fromScene, float x, float z, int toScene, float tx, float tz)
        {
            if (fromScene == toScene) return Distance(x, z, tx, tz);
            List<RouteStep>? route = atlas.Route(fromScene, toScene, allowSea: false);
            if (route == null) return -1f;
            float total = 0f, px = x, pz = z;
            foreach (RouteStep step in route)
            {
                AtlasLink? link = step.Link;
                if (link == null) { total += Distance(px, pz, tx, tz); break; }
                total += Distance(px, pz, link.X, link.Z);
                px = link.TargetX;
                pz = link.TargetZ;
                if (Math.Abs(px) < 0.01f && Math.Abs(pz) < 0.01f && atlas.Scenes.TryGetValue(link.TargetScene, out AtlasScene? s))
                {
                    px = s.SpawnX;
                    pz = s.SpawnZ;
                }
            }
            return total;
        }

        /// <summary>"35 m" / "1.2 km".</summary>
        public static string Metres(float distance)
        {
            if (distance < 0f) return "no route";
            if (distance < 1000f) return Math.Round(distance).ToString(CultureInfo.InvariantCulture) + " m";
            return (distance / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " km";
        }

        private static float Distance(float ax, float az, float bx, float bz)
            => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
    }

    public enum FindNpcState
    {
        Idle,
        Walking,
        /// <summary>Next to the NPC, waiting for the dialogue to open.</summary>
        Talking,
        /// <summary>Stopped by an attack, the player, death or a failure; stays stopped until Resume or Cancel.</summary>
        Stopped,
        Arrived,
    }

    public enum FindNpcStop
    {
        None,
        /// <summary>Hit, swung at by a monster close by, or attacked by a player.</summary>
        Attacked,
        /// <summary>The player moved or clicked in the world.</summary>
        Manual,
        /// <summary>The route could not be followed (a scene change failed, no way found).</summary>
        Failed,
        Died,
        /// <summary>The player ended up at sea / on a ship.</summary>
        AtSea,
        Cancelled,
    }

    /// <summary>
    /// "Find NPC" (OpenVCO feature): walks to an NPC of the city group over the playerbot <see cref="Navigator"/> (walk grid
    /// inside a scene, walk-in exits and doors between scenes), stops next to him and opens the dialogue (or only walks).
    /// Any hit, a monster swinging close by, a player's attack, a world order of the player's own (the client calls
    /// <see cref="Interrupt"/>), a failed scene change, death or going to sea stops it at once and it stays stopped: only
    /// <see cref="Resume"/> walks on. Call <see cref="Update"/> every frame / tick.
    /// </summary>
    public sealed class NpcFinder : IDisposable
    {
        /// <summary>How close to the NPC the walk ends (metres; the server's use range is larger).</summary>
        public const float TalkDistance = 2.5f;
        private const double TalkTimeout = 3.0;
        private const int TalkTries = 3;

        private readonly GameClient _client;
        private readonly BotPerception _see;
        private readonly Navigator _nav;
        private readonly Action<string> _log;
        private int _lastHp = -1;
        private double _attackMark;
        private double _talkSentAt;
        private int _talkTries;
        private double _stillSince;

        public NpcFinder(GameClient client, BotPerception perception, Navigator navigator, Action<string>? log = null)
        {
            _client = client;
            _see = perception;
            _nav = navigator;
            _log = log ?? (_ => { });
            _client.DialogueOpened += OnDialogue;
            _client.ActionPlayed += OnAction;
            _client.SystemMessageReceived += OnSystem;
        }

        public FindNpcState State { get; private set; } = FindNpcState.Idle;
        public FindNpcStop StopKind { get; private set; } = FindNpcStop.None;
        /// <summary>Why it stopped, ended or was refused (player-facing).</summary>
        public string Reason { get; private set; } = "";
        public NpcListing? Target { get; private set; }
        /// <summary>Open the dialogue on arrival (false: just walk there).</summary>
        public bool Talk { get; private set; } = true;
        public bool DialogueOpened { get; private set; }
        public double StartedAt { get; private set; }
        public int Stops { get; private set; }
        public Navigator Navigator => _nav;
        public bool Busy => State == FindNpcState.Walking || State == FindNpcState.Talking;
        public bool CanResume => State == FindNpcState.Stopped && Target != null;

        /// <summary>Raised on every state change (start, stop, resume, arrival, dialogue, cancel).</summary>
        public event Action<NpcFinder>? Changed;

        public bool Start(NpcListing target, bool talk = true)
        {
            if (Busy) _nav.Stop();
            Target = target;
            Talk = talk;
            if (!Ready(out string why))
            {
                State = FindNpcState.Idle;
                StopKind = FindNpcStop.None;
                Reason = why;
                Target = null;
                Changed?.Invoke(this);
                return false;
            }
            Stops = 0;
            Begin("Find NPC: walking to " + target.Name + (target.Scene != _see.SceneId ? " (" + target.SceneName + ")" : ""));
            return true;
        }

        /// <summary>Walks on after a stop (the player's choice; nothing resumes by itself).</summary>
        public bool Resume()
        {
            if (!CanResume) return false;
            if (!Ready(out string why))
            {
                Reason = why;
                Changed?.Invoke(this);
                return false;
            }
            Begin("Find NPC: walking to " + Target!.Name + " again");
            return true;
        }

        public void Cancel(string why = "Find NPC cancelled")
        {
            if (State == FindNpcState.Idle && StopKind == FindNpcStop.Cancelled) return;
            if (Busy) _nav.Stop();
            State = FindNpcState.Idle;
            StopKind = FindNpcStop.Cancelled;
            Reason = why;
            Target = null;
            _log(why);
            Changed?.Invoke(this);
        }

        /// <summary>Stops now (the walk stops too); it stays stopped until <see cref="Resume"/>.</summary>
        public void Interrupt(FindNpcStop kind, string why)
        {
            if (!Busy) return;
            _nav.Stop();
            State = FindNpcState.Stopped;
            StopKind = kind;
            Reason = why;
            Stops++;
            _log($"stopped ({kind}): {why}");
            Changed?.Invoke(this);
        }

        public void Update()
        {
            if (!Busy || Target == null) return;
            Entity self = _see.Self;
            if (self.Int("Dead") != 0 || (self.Int("MaxHP") > 0 && self.Properties.ContainsKey("HP") && self.Int("HP") <= 0))
            {
                Interrupt(FindNpcStop.Died, "You were knocked out: Find NPC stopped.");
                return;
            }
            if (_see.AtSea)
            {
                Interrupt(FindNpcStop.AtSea, "You are at sea: Find NPC stopped.");
                return;
            }
            int hp = self.Int("HP", -1);
            bool hurt = _lastHp >= 0 && hp >= 0 && hp < _lastHp;
            if (hp >= 0) _lastHp = hp;
            if (hurt || _see.LastAttackedAt > _attackMark || _see.PlayerAttackedAt > _attackMark)
            {
                string by = _see.Attacker?.Name ?? NearestMonster()?.Name ?? _see.PlayerAttacker ?? "";
                Interrupt(FindNpcStop.Attacked, (by.Length > 0 ? by + " attacks you" : "You are under attack") + ": Find NPC stopped.");
                return;
            }

            if (State == FindNpcState.Talking)
            {
                UpdateTalk();
                return;
            }

            NavStatus status;
            try { status = _nav.Update(); }
            catch (Exception exception)
            {
                Interrupt(FindNpcStop.Failed, "Find NPC failed: " + exception.Message);
                return;
            }
            if (!_nav.Travelling && _nav.TravelStatus == NavStatus.Failed)
            {
                Interrupt(FindNpcStop.Failed, "Find NPC stopped: " + _nav.LastFailure);
                return;
            }
            if (_see.SceneId == Target.Scene)
            {
                Entity? npc = NpcEntity();
                float near = npc != null ? _see.DistanceTo(npc) : _see.DistanceTo(Target.X, Target.Z);
                bool travelDone = !_nav.Travelling && (status == NavStatus.Arrived || _nav.TravelStatus == NavStatus.Arrived || status == NavStatus.Idle);
                if (near <= TalkDistance || travelDone)
                {
                    _nav.Stop();
                    Reached();
                    return;
                }
            }
            if (!_nav.Travelling && status == NavStatus.Failed) Interrupt(FindNpcStop.Failed, "Find NPC stopped: " + _nav.LastFailure);
        }

        public void Dispose()
        {
            _client.DialogueOpened -= OnDialogue;
            _client.ActionPlayed -= OnAction;
            _client.SystemMessageReceived -= OnSystem;
        }

        // ---- helpers ------------------------------------------------------------------------------------------------------

        private bool Ready(out string why)
        {
            why = "";
            Entity self = _see.Self;
            if (self.Int("Dead") != 0)
            {
                why = "You are knocked out.";
                return false;
            }
            if (_see.AtSea || !_see.World.InScene)
            {
                why = "Find NPC works only on land.";
                return false;
            }
            if (WorldAtlas.PortOf(_see.SceneId) != WorldAtlas.PortOf(Target!.Scene) && _see.SceneId != Target.Scene)
            {
                why = Target.Name + " is in another city.";
                return false;
            }
            if (_see.SceneId != Target.Scene && _see.Atlas.Route(_see.SceneId, Target.Scene, allowSea: false) == null)
            {
                why = "No way to " + Target.SceneName + " is known from here.";
                return false;
            }
            return true;
        }

        private void Begin(string what)
        {
            NpcListing t = Target!;
            _nav.Stop();
            if (t.Scene == _see.SceneId) _nav.GoTo(t.X, t.Z, TalkDistance - 0.5f);
            else _nav.TravelTo(t.Scene, t.X, t.Z);
            State = FindNpcState.Walking;
            StopKind = FindNpcStop.None;
            Reason = what;
            DialogueOpened = false;
            StartedAt = _see.Now;
            _lastHp = _see.Self.Int("HP", -1);
            _attackMark = Math.Max(_see.LastAttackedAt, _see.PlayerAttackedAt);
            if (double.IsNegativeInfinity(_attackMark)) _attackMark = double.MinValue;
            _log(what);
            Changed?.Invoke(this);
            // already beside him
            if (t.Scene == _see.SceneId && _see.DistanceTo(t.X, t.Z) <= TalkDistance)
            {
                _nav.Stop();
                Reached();
            }
        }

        private Entity? NearestMonster()
            => _see.Monsters.Where(m => m.Int("Dead") == 0 && _see.DistanceTo(m) <= 8f).OrderBy(m => _see.DistanceTo(m)).FirstOrDefault();

        private Entity? NpcEntity()
        {
            if (Target == null) return null;
            Entity? byId = _see.Npcs.FirstOrDefault(n => n.Id == Target.Id);
            return byId ?? _see.Npcs
                .Where(n => string.Equals(n.Name, Target.Name, StringComparison.Ordinal))
                .OrderBy(n => _see.DistanceTo(n))
                .FirstOrDefault();
        }

        private void Reached()
        {
            if (!Talk)
            {
                Arrive("Arrived at " + Target!.Name);
                return;
            }
            State = FindNpcState.Talking;
            _talkTries = 0;
            _talkSentAt = double.NegativeInfinity;
            _stillSince = _see.IsMoving ? double.NaN : _see.Now;
            Reason = "Beside " + Target!.Name + ": opening the dialogue";
            _log(Reason);
            Changed?.Invoke(this);
        }

        private void UpdateTalk()
        {
            if (DialogueOpened)
            {
                Arrive("Talking to " + Target!.Name);
                return;
            }
            double now = _see.Now;
            // an Interact sent while still walking was not answered: wait until the walk has stopped
            if (_see.IsMoving) { _stillSince = double.NaN; return; }
            if (double.IsNaN(_stillSince)) _stillSince = now;
            if (now - _stillSince < 0.4) return;
            if (now - _talkSentAt < TalkTimeout) return;
            Entity? npc = NpcEntity();
            if (npc == null)
            {
                if (now - _stillSince < 3.0) return; // the scene may still be filling in
                Arrive("Arrived, but " + Target!.Name + " is not here right now");
                return;
            }
            if (_talkTries >= TalkTries)
            {
                Arrive("Arrived beside " + Target!.Name + " (no answer)");
                return;
            }
            _talkTries++;
            _talkSentAt = now;
            _client.Interact(npc.Id);
        }

        private void Arrive(string why)
        {
            State = FindNpcState.Arrived;
            StopKind = FindNpcStop.None;
            Reason = why;
            _log(why);
            Changed?.Invoke(this);
        }

        private void OnDialogue(NpcDialogueMessage message)
        {
            if (State != FindNpcState.Talking || Target == null) return;
            Entity? npc = NpcEntity();
            if (npc != null && message.ObjectId != npc.Id && message.ObjectId != 0) return;
            DialogueOpened = true;
            Arrive("Talking to " + Target.Name);
        }

        private void OnAction(ActionMessage action)
        {
            if (!Busy) return;
            if (action.Kind != ServerMsg.AttackAction && action.Kind != ServerMsg.TimedAttackAction) return;
            Entity? actor = _see.World.Find(action.ObjectId);
            if (actor == null || actor.Category != EntityCategory.Monster || !actor.Visible) return;
            if (_see.DistanceTo(actor) > 8f) return;
            Interrupt(FindNpcStop.Attacked, (string.IsNullOrEmpty(actor.Name) ? "A monster" : actor.Name) + " attacks you: Find NPC stopped.");
        }

        private void OnSystem(SystemTextMessage message)
        {
            if (!Busy) return;
            string text = message.Text ?? "";
            if (text.IndexOf("attacks you", StringComparison.OrdinalIgnoreCase) >= 0)
                Interrupt(FindNpcStop.Attacked, Shorten(text) + " Find NPC stopped.");
        }

        private static string Shorten(string text)
        {
            int cut = text.IndexOfAny(new[] { '.', '!' }, Math.Min(text.Length, 5));
            return cut > 0 && cut < text.Length - 1 ? text.Substring(0, cut + 1) : text;
        }
    }
}
