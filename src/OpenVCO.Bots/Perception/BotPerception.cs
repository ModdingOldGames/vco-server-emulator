using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Perception
{
    /// <summary>A whisper or a nearby "say" line addressed to the bot.</summary>
    public sealed class HeardLine
    {
        public HeardLine(string speaker, string text, bool whisper, double time, bool team = false)
        {
            Speaker = speaker;
            Text = text;
            Whisper = whisper;
            Time = time;
            Team = team;
        }

        /// <summary>Said on the team channel (party chat): party commands come this way.</summary>
        public bool Team { get; }

        public string Speaker { get; }
        public string Text { get; }
        public bool Whisper { get; }
        public double Time { get; }

        public override string ToString() => (Whisper ? "[w] " : Team ? "[t] " : "") + Speaker + ": " + Text;
    }

    /// <summary>
    /// Something a player would notice around them (docs/bots.md "Interactivity"): another character's emote, level-up glow,
    /// knock-out, stall or work animation, a ship going down, the bot's own finds and level-ups, coming ashore after a voyage.
    /// Read by the event reflex (Behaviours/EventReactions.cs) with <see cref="BotPerception.TakeSightings"/>.
    /// </summary>
    public sealed class Sighting
    {
        public const string Action = "action", LevelUp = "levelup", KnockedOut = "knockedout", Sank = "sank", Stall = "stall",
            Treasure = "treasure", Received = "received", SelfLevelUp = "selflevel", Arrived = "arrived", MonsterDown = "monsterdown",
            Achieved = "achieved";

        public Sighting(string kind, string who, string detail, double time, int number = 0, int objectId = 0)
        {
            Kind = kind;
            Who = who;
            Detail = detail;
            Time = time;
            Number = number;
            ObjectId = objectId;
        }

        public string Kind { get; }
        /// <summary>The character it is about (empty for the bot's own finds).</summary>
        public string Who { get; }
        /// <summary>Action: the wire action index; Received: the amount; SelfLevelUp: the level; Arrived: seconds at sea.</summary>
        public int Number { get; }
        /// <summary>Sank: "player" or "npc"; Treasure / Received: the item name; Arrived: the place sailed from; Achieved: the achievement.</summary>
        public string Detail { get; }
        public int ObjectId { get; }
        public double Time { get; }

        public override string ToString() => $"{Kind} {Who} {Detail} {Number}";
    }

    /// <summary>A yes/no question box the server asked (team invitations): the commands answer it.</summary>
    public sealed class PendingQuestion
    {
        public PendingQuestion(string text, string yesCommand, string noCommand, double time)
        {
            Text = text;
            YesCommand = yesCommand;
            NoCommand = noCommand;
            Time = time;
        }

        public string Text { get; }
        public string YesCommand { get; }
        public string NoCommand { get; }
        public double Time { get; }
    }

    /// <summary>One item in a container view.</summary>
    public sealed class ItemSlot
    {
        public ItemSlot(int view, int index, IReadOnlyDictionary<string, object> properties)
        {
            View = view;
            Index = index;
            Properties = properties;
        }

        public int View { get; }
        public int Index { get; }
        public IReadOnlyDictionary<string, object> Properties { get; }
        public string Name => Text("Name");
        public int Amount => Number("Amount", 1);
        /// <summary>Price the open shop pays for it (0 = not sellable here).</summary>
        public int ShowPrice => Number("ShowPrice");
        public bool ArticleMaterial => Text("GoodsType") == "Material" && !Crops070.IsSeed(Name);
        public int Cost => Number("Cost");

        public int Number(string key, int fallback = 0)
        {
            if (!Properties.TryGetValue(key, out object? value)) return fallback;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch (Exception exception) when (exception is FormatException || exception is InvalidCastException || exception is OverflowException) { return fallback; }
        }

        public string Text(string key) => Properties.TryGetValue(key, out object? value) ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : "";

        public override string ToString() => $"{View}:{Index} {Name} x{Amount}";
    }

    /// <summary>Level and experience of one skill as the client's Skill table shows it.</summary>
    public readonly struct SkillState
    {
        public SkillState(string name, int level, long experience, long experienceMax)
        {
            Name = name;
            Level = level;
            Experience = experience;
            ExperienceMax = experienceMax;
        }

        public string Name { get; }
        public int Level { get; }
        public long Experience { get; }
        public long ExperienceMax { get; }
    }

    /// <summary>
    /// Shared perception of one bot: everything a player could read off the screen, from the headless client's world
    /// state plus the event stream (whispers, question boxes, system notices, floating damage, crafting results). Built
    /// once per bot; behaviours read it each tick. Only touched from the bot's own loop.
    /// </summary>
    public sealed class BotPerception
    {
        private const double AttackMemorySeconds = 6;
        private readonly GameClient _client;
        private readonly Func<double> _clock;
        private readonly List<(string To, string Text, double Time)> _sentWhispers = new List<(string, string, double)>();
        private readonly Dictionary<int, double> _monsterSwings = new Dictionary<int, double>();
        private readonly Queue<string> _notices = new Queue<string>();

        public BotPerception(GameClient client, WorldAtlas atlas, Func<double> clock)
        {
            _client = client;
            Atlas = atlas;
            _clock = clock;
            client.ChatReceived += OnChat;
            client.SystemMessageReceived += OnSystemMessage;
            client.ScriptReceived += OnScript;
            client.ActionPlayed += OnAction;
            client.DialogueOpened += message => LastDialogueAt = _clock();
            client.EntityDespawned += OnDespawned;
            client.EntityUpdated += OnEntityUpdated;
            client.SceneEntered += scene => { PartyFocus = 0; OnSceneEntered(scene); SceneEnteredAt = _clock(); ScenesEntered++; LastAttackedAt = double.NegativeInfinity; };
            client.StatsChanged += OnStats;
        }

        public WorldAtlas Atlas { get; }
        public WorldState World => _client.World;
        public Entity Self => _client.World.Self;
        public double Now => _clock();

        // ---- body ---------------------------------------------------------------------------------------------------------

        public bool AtSea => Self.Kind == ObjectKind.SeaSelf || Self.Kind == ObjectKind.OceanSelf;
        public int Hp => Self.Int("HP");
        public int MaxHp => Math.Max(1, Self.Int("MaxHP", 1));
        public double HpRatio => AtSea ? ShipHullRatio : Math.Min(1.0, (double)Hp / MaxHp);
        /// <summary>Hull in percent of the maximum while sailing (100 when unknown).</summary>
        public double ShipHullRatio => Self.Int("RatioShipHP", 100) / 100.0;
        public int Money => Self.Int("Money");
        public int TotalLevel => Self.Int("Level");
        public string Name => Self.Name;
        public int SceneId => World.SceneId;
        public SceneKind SceneKind => Atlas.KindOf(World.SceneId);
        public bool OnLand => !AtSea && World.InScene;
        public (float X, float Z) Position => Self.PositionAt(GameClient.Now);
        public bool IsMoving => Self.IsMoving(GameClient.Now);

        // ---- world --------------------------------------------------------------------------------------------------------

        public float DistanceTo(Entity entity)
        {
            (float x, float z) = Position;
            (float ex, float ez) = entity.PositionAt(GameClient.Now);
            return (float)Math.Sqrt((ex - x) * (ex - x) + (ez - z) * (ez - z));
        }

        public float DistanceTo(float x, float z)
        {
            (float px, float pz) = Position;
            return (float)Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z));
        }

        /// <summary>Visible living monsters (a corpse keeps Dead = 1 until the server removes it).</summary>
        /// <summary>Every living monster in sight, also those that look like people (Entity.IsFoe). What a bot hunts of its own accord is
        /// narrower: BotContext.Hunts.</summary>
        public IEnumerable<Entity> Monsters => World.Foes.Where(m => m.Visible && m.Int("Dead") == 0);
        public IEnumerable<Entity> Npcs => World.Npcs.Where(n => n.Visible);
        public IEnumerable<Entity> Players => World.Players.Where(p => p.Visible);
        /// <summary>Sea NPC ships (pirates and merchants) in this sea scene.</summary>
        /// <summary>Other players' ships in a sea scene (object kind SeaPlayer).</summary>
        public IEnumerable<Entity> PlayerShips => World.Entities.Values.Where(e => e.Visible && (e.Kind == ObjectKind.SeaPlayer || e.Kind == ObjectKind.OceanPlayer));

        public IEnumerable<Entity> SeaNpcs => World.Entities.Values.Where(e => e.Visible && (e.Kind == ObjectKind.SeaNpc || e.Kind == ObjectKind.OceanNpc) && !IsStorm(e));

        /// <summary>The storms adrift on the world map (server SeaWorld.Storms): to be sailed round, never a target.</summary>
        public IEnumerable<Entity> Storms => World.Entities.Values.Where(e => e.Visible && IsStorm(e));

        private static bool IsStorm(Entity e) => (e.Model != 0 ? e.Model : e.Int("Model")) == Navigation.PortDirectory.StormCloud;

        public Entity? NearestPlayer(float within = float.MaxValue)
            => Players.Where(p => DistanceTo(p) <= within).OrderBy(DistanceTo).FirstOrDefault();

        public Entity? FindPlayer(string name) => Players.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>A visible NPC of this scene known (atlas) to offer the dialogue option, nearest first.</summary>
        public Entity? NpcOffering(string option)
        {
            var known = new HashSet<int>(Atlas.NpcsIn(SceneId).Where(n => n.Options.Contains(option)).Select(n => n.Id));
            return Npcs.Where(n => known.Contains(n.Id)).OrderBy(DistanceTo).FirstOrDefault();
        }

        public Entity? NpcSelling(int shopView, Func<AtlasNpc, bool>? filter = null)
        {
            var known = new HashSet<int>(Atlas.NpcsIn(SceneId)
                .Where(n => n.Shop.TryGetValue(shopView, out List<string>? shelf) && shelf.Count > 0 && (filter == null || filter(n))).Select(n => n.Id));
            return Npcs.Where(n => known.Contains(n.Id)).OrderBy(DistanceTo).FirstOrDefault();
        }

        public AtlasNpc? Known(Entity npc) => Atlas.Npcs.FirstOrDefault(n => n.Id == npc.Id && n.Scene == SceneId);

        // ---- inventory ----------------------------------------------------------------------------------------------------

        public IEnumerable<ItemSlot> Items(int view)
        {
            ItemView? items = World.View(view);
            if (items == null) yield break;
            foreach (KeyValuePair<int, Dictionary<string, object>> pair in items.Items.OrderBy(p => p.Key))
                yield return new ItemSlot(view, pair.Key, pair.Value);
        }

        public IEnumerable<ItemSlot> Bag => Items(ViewId.BagItems);
        // Keep logbooks out of the ordinary goods bots sell or store.
        public IEnumerable<ItemSlot> BagAndMaterials => Bag.Concat(Items(ViewId.BagArticle).Where(i => i.ArticleMaterial));
        // Planting can yield both seeds (Item) and crops (Article) in one pickup window.
        public bool CanStackHarvest(ItemSlot drop) => drop.ArticleMaterial
            ? ArticleFree > 0 || Items(ViewId.BagArticle).Any(stack => stack.Name == drop.Name)
            : BagFree > 0 || Bag.Any(stack => stack.Name == drop.Name);

        public int ArticleFree => Math.Max(0, (World.View(ViewId.BagArticle)?.Capacity ?? ViewId.BagBaseSlots) - Items(ViewId.BagArticle).Count());

        /// <summary>The ship's Article page, where the catch goes (server ClientSession.FishHold), and its free slots.</summary>
        public IEnumerable<ItemSlot> ShipArticle => Items(ViewId.ShipArticle);
        public int ShipArticleFree => Math.Max(0, (World.View(ViewId.ShipArticle)?.Capacity ?? ViewId.ShipArticleBaseSlots) - ShipArticle.Count());

        /// <summary>The ship's load as a share of its Loading Capacity (Ship view, flagship row: S/Load, S/LoadMax); 0 when unknown.</summary>
        public float HoldShare
        {
            get
            {
                ItemSlot? flagship = Items(ViewId.Ship).FirstOrDefault(slot => slot.Index == 1);
                int max = flagship?.Number("S/LoadMax") ?? 0;
                return max > 0 ? flagship!.Number("S/Load") / (float)max : 0f;
            }
        }
        public IEnumerable<ItemSlot> GearBag => Items(ViewId.BagEquip);
        public IEnumerable<ItemSlot> Worn => Items(ViewId.Equipped);
        public IEnumerable<ItemSlot> Cargo => Items(ViewId.Cargo);
        /// <summary>Trade goods (item type 14) in the cabin and in the bag: gathered, looted and quest goods lie in the bag, and
        /// a Trader buys them from there.</summary>
        public IEnumerable<ItemSlot> Goods => Cargo.Concat(Bag.Where(i => i.Number("ItemType") == 14));
        /// <summary>Copies carried: item, equipment and article tabs (gear arrives in the equipment tab) and the cabin, as the
        /// server's ClientSession.Owned counts them.</summary>
        public int CountOf(string item) => Bag.Concat(GearBag).Concat(Items(ViewId.BagArticle)).Concat(Items(ViewId.ShipArticle)).Concat(Cargo).Where(i => i.Name == item).Sum(i => i.Amount);
        public int BagFree => Math.Max(0, (World.View(ViewId.BagItems)?.Capacity ?? ViewId.BagBaseSlots) - Bag.Count());

        /// <summary>The goods-shelf views of the shop that is open now (empty when none).</summary>
        public IEnumerable<ItemSlot> ShopShelf(int view) => Items(view);

        public bool ShopOpen(int view) => World.View(view) != null && World.View(view)!.Items.Count > 0;

        // ---- skills -------------------------------------------------------------------------------------------------------

        public List<SkillState> Skills()
        {
            var result = new List<SkillState>();
            ClientTable? table = World.Table("Skill");
            if (table == null) return result;
            int name = table.ColumnIndex("Name"), level = table.ColumnIndex("Level"), exp = table.ColumnIndex("Exp"), max = table.ColumnIndex("ExpMax");
            foreach (object[] row in table.Rows)
            {
                if (name < 0 || row[name] == null) continue;
                result.Add(new SkillState(Convert.ToString(row[name], CultureInfo.InvariantCulture) ?? "",
                    level >= 0 ? ToInt(row[level]) : 0, exp >= 0 ? ToLong(row[exp]) : 0, max >= 0 ? ToLong(row[max]) : 0));
            }
            return result;
        }

        public int SkillLevel(string key) => Skills().Where(s => s.Name == key).Select(s => s.Level).FirstOrDefault();

        /// <summary>
        /// One number that only grows with progress: per skill, level * 1,000,000 + experience. Compare two readings to see
        /// whether the bot gained experience (levels reset experience, so the level term dominates).
        /// </summary>
        public long ExperienceScore() => Skills().Sum(s => s.Level * 1_000_000L + Math.Min(999_999L, s.Experience));

        private static int ToInt(object? value)
        {
            if (value == null) return 0;
            return int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out int result) ? result : 0;
        }

        private static long ToLong(object? value)
        {
            if (value == null) return 0;
            return long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out long result) ? result : 0;
        }

        // ---- events -------------------------------------------------------------------------------------------------------

        /// <summary>Unhandled whispers and lines said to the bot, oldest first. Behaviours take them with <see cref="TakeHeard"/>.</summary>
        public List<HeardLine> Heard { get; } = new List<HeardLine>();
        public PendingQuestion? Question { get; set; }

        /// <summary>The last question whether the player pays a price (server ClientSession.PayAnswerCommand).</summary>
        public PendingQuestion? PriceAsked { get; private set; }
        /// <summary>Name of the player who asked to trade most recently.</summary>
        public string? TradeRequestFrom { get; set; }
        /// <summary>The server refused to sail because the own ship is a wreck (cleared by a repair).</summary>
        public bool ShipWrecked { get; set; }
        public double TradeRequestAt { get; private set; } = double.NegativeInfinity;
        private readonly Dictionary<string, (bool Trade, double At)> _refusals = new Dictionary<string, (bool, double)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>What a player's settings refused this bot since <paramref name="since"/>: true a trade request, false a team invitation, null
        /// nothing ("X refuses team invitations." / "X refuses trade requests.").</summary>
        public bool? RefusedBy(string player, double since) => _refusals.TryGetValue(player, out var said) && said.At >= since ? said.Trade : (bool?)null;
        public double LastDialogueAt { get; private set; } = double.NegativeInfinity;
        public double SceneEnteredAt { get; private set; }
        public int ScenesEntered { get; private set; }
        public double LastAttackedAt { get; private set; } = double.NegativeInfinity;
        public int DamageTaken { get; private set; }
        /// <summary>Equipment wear notice seen since the last repair.</summary>
        public bool EquipmentWorn { get; set; }
        public int Kills { get; private set; }
        public int GoldLooted { get; private set; }
        public int KnockOuts { get; private set; }
        public int LevelUps { get; private set; }
        public string LastCrafted { get; private set; } = "";
        public int CraftedCount { get; private set; }
        public string LastCraftFailed { get; private set; } = "";
        public int CraftFailures { get; private set; }
        /// <summary>Skill tutor's lesson prices (skill key -> silver) from the last tutor visit.</summary>
        public Dictionary<string, int> LessonPrices { get; } = new Dictionary<string, int>();
        /// <summary>Trade-goods shelf slots (1-based) the bot's trading skill allows it to buy, from the last GoodsInfo.</summary>
        public HashSet<int> TradeableSlots { get; } = new HashSet<int>();
        public double GoodsInfoAt { get; private set; } = double.NegativeInfinity;
        public double CraftTimerUntil { get; private set; }
        /// <summary>Ingredient lines of the last recipe query: (name, needed, still missing).</summary>
        public List<(string Item, int Amount, int Missing)> RecipeNeeds { get; } = new List<(string, int, int)>();
        public double RecipeNeedsAt { get; private set; } = double.NegativeInfinity;
        /// <summary>The last ship rebuild requirement lines (RebuildShipNeed): "+" met / "-" missing, then the text.</summary>
        public List<string> RebuildNeeds { get; } = new List<string>();
        public double RebuildNeedsAt { get; private set; } = double.NegativeInfinity;
        /// <summary>The shipwright's answer to the last rebuild (RebuildShipResult).</summary>
        public string RebuildResult { get; private set; } = "";
        public double RebuildResultAt { get; private set; } = double.NegativeInfinity;
        /// <summary>"BuyInfo view index cost most": the shop offered this many at that price.</summary>
        public (int View, int Index, int Cost, int Most, double Time)? BuyOffer { get; set; }
        public string LastSeaNotice { get; private set; } = "";
        public double LastSeaNoticeAt { get; private set; } = double.NegativeInfinity;
        public int MoneyGained { get; private set; }
        public int MoneySpent { get; private set; }
        public List<string> RecentSystemText { get; } = new List<string>();
        /// <summary>When the last system text (<see cref="RecentSystemText"/>) came.</summary>
        public double LastSystemTextAt { get; private set; } = double.NegativeInfinity;
        /// <summary>The player this bot is duelling (system notices "The duel between A and B begins!"), null when none.</summary>
        public string? DuelOpponent { get; set; }
        /// <summary>The arena opponent of a 1-v-1 match ("Arena match: A against B!"), null outside a match.</summary>
        public string? ArenaOpponent { get; set; }
        /// <summary>Inside a running arena match (from its start notice until the result / time-up notice).</summary>
        public bool InArenaMatch { get; set; }
        /// <summary>Monsters killed, by name (from the server's "You defeated the X" notices).</summary>
        public Dictionary<string, int> KillsByName { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public int DuelsFought { get; private set; }
        public int DuelsWon { get; private set; }
        public int PlayerDeaths { get; private set; }
        /// <summary>Last player who attacked this bot outside a duel ("X attacks you!" / "X attacks your ship!").</summary>
        public string? PlayerAttacker { get; set; }
        public double PlayerAttackedAt { get; private set; } = double.NegativeInfinity;
        /// <summary>Last time the server refused a PvP attack (safe scene, protection, PK switch off), with its text.</summary>
        public double PvpRefusedAt { get; private set; } = double.NegativeInfinity;
        public string LastPvpRefusal { get; private set; } = "";

        /// <summary>Monster that swung at the bot most recently (within a few seconds), if it is still here.</summary>
        public Entity? Attacker
        {
            get
            {
                double now = _clock();
                if (now - LastAttackedAt > AttackMemorySeconds) return null;
                Entity? best = null;
                double newest = double.NegativeInfinity;
                foreach (KeyValuePair<int, double> swing in _monsterSwings)
                {
                    if (now - swing.Value > AttackMemorySeconds || swing.Value <= newest) continue;
                    Entity? monster = World.Find(swing.Key);
                    if (monster == null || !monster.Visible || !monster.IsFoe || monster.Int("Dead") != 0) continue;
                    if (DistanceTo(monster) > 12f) continue;
                    best = monster;
                    newest = swing.Value;
                }
                // a blow nothing showed (the server only says the scene is locked for being attacked): the nearest monster
                if (best == null && now - _sceneLockedAt <= AttackMemorySeconds)
                    best = Monsters.Where(m => DistanceTo(m) <= 40f).OrderBy(DistanceTo).FirstOrDefault();
                return best;
            }
        }

        private double _sceneLockedAt = double.NegativeInfinity;

        /// <summary>When the server last refused to let this character leave the scene after an attack ("You are allowed to leave
        /// if you can keep ..."); that message also stamps LastAttackedAt, so a reader can tell it from a real blow.</summary>
        public double SceneLockedAt => _sceneLockedAt;

        /// <summary>When the server last refused goods for a full hold ("Your ship cannot carry ...", SHIP-10).</summary>
        public double HoldFullAt { get; private set; } = double.NegativeInfinity;

        /// <summary>Names in the team table (the leader first), empty outside a team.</summary>
        public IReadOnlyList<string> TeamMembers
        {
            get
            {
                ClientTable? table = World.Table("Team");
                if (table == null) return Array.Empty<string>();
                return table.Rows.Where(row => row.Length > 0 && row[0] != null).Select(row => Convert.ToString(row[0], CultureInfo.InvariantCulture) ?? "")
                    .Where(name => name.Length > 0).ToList();
            }
        }

        public bool InTeam => TeamMembers.Count > 1;

        /// <summary>The team leader (first row of the team table), null outside a team.</summary>
        public string? TeamLeader => InTeam ? TeamMembers[0] : null;

        public bool UnderAttack => _clock() - LastAttackedAt < AttackMemorySeconds && Attacker != null;

        public List<HeardLine> TakeHeard(Func<HeardLine, bool> match)
        {
            List<HeardLine> taken = Heard.Where(match).ToList();
            foreach (HeardLine line in taken) Heard.Remove(line);
            return taken;
        }

        /// <summary>Remember a whisper the bot sent, so its server echo is not mistaken for an incoming one.</summary>
        public void NoteWhisperSent(string to, string text) => _sentWhispers.Add((to, text, _clock()));

        private void OnChat(ChatLine line)
        {
            double now = _clock();
            // The server delivers a whisper as private-channel chat ("c 5 sender title text") and echoes the sender's own
            // whisper as "c 0 receiver text" (ChatKind.Whisper here), which is never an incoming line.
            if (line.Kind == ChatKind.Channel && line.Channel == (int)ChatChannel.Private)
            {
                Add(new HeardLine(line.Speaker, line.Text.Trim(), true, now));
            }
            else if (line.Kind == ChatKind.Channel && line.Channel == (int)ChatChannel.Team && line.Speaker.Length > 0
                     && !string.Equals(line.Speaker, Name, StringComparison.OrdinalIgnoreCase))
            {
                Add(new HeardLine(line.Speaker, line.Text.Trim(), false, now, team: true));
            }
            else if (line.Kind == ChatKind.Whisper)
            {
                _sentWhispers.RemoveAll(w => now - w.Time > 10);
                int echo = _sentWhispers.FindIndex(w => string.Equals(w.To, line.Speaker, StringComparison.OrdinalIgnoreCase));
                if (echo >= 0) _sentWhispers.RemoveAt(echo);
            }
            else if (line.Kind == ChatKind.Say && line.SpeakerId != ProtocolConstants.SelfObjectId && line.Speaker.Length > 0)
            {
                Entity? speaker = World.Find(line.SpeakerId);
                if (speaker != null && speaker.Category == EntityCategory.Player && DistanceTo(speaker) <= 15f)
                    Add(new HeardLine(line.Speaker, line.Text, false, now));
            }
        }

        // ---- sightings (docs/bots.md "Interactivity") ----------------------------------------------------------------------

        /// <summary>Things noticed around the bot since the event reflex last looked, oldest first.</summary>
        public List<Sighting> Sightings { get; } = new List<Sighting>();

        public List<Sighting> TakeSightings()
        {
            List<Sighting> taken = Sightings.ToList();
            Sightings.Clear();
            return taken;
        }

        private void Notice(Sighting sighting)
        {
            Sightings.Add(sighting);
            if (Sightings.Count > 40) Sightings.RemoveAt(0);
        }

        /// <summary>Other players' health as they see it: last RatioHP, when it was last low, when they were last wounded.</summary>
        private readonly Dictionary<int, (double LowAt, double WoundAt)> _health = new Dictionary<int, (double, double)>();
        private int _scene;
        private double _sceneAt;
        private string _lastPort = "";

        /// <summary>The last land place the bot was in before this scene (for "back from X").</summary>
        public string LastPort => _lastPort;

        private void OnSceneEntered(int scene)
        {
            double now = _clock();
            bool fromSea = _scene != 0 && WorldAtlas.IsSeaKind(Atlas.KindOf(_scene));
            SceneKind kind = Atlas.KindOf(scene);
            if (fromSea && (kind == SceneKind.Dock || kind == SceneKind.City) && now - _sceneAt >= 0)
                Notice(new Sighting(Sighting.Arrived, "", _lastPort, now, (int)(now - _voyageStart)));
            if (!WorldAtlas.IsSeaKind(kind) && kind != SceneKind.Unknown)
            {
                if (Atlas.Scenes.TryGetValue(scene, out AtlasScene? info) && info.Place.Length > 0) _lastPort = info.Place;
            }
            else if (_scene == 0 || !WorldAtlas.IsSeaKind(Atlas.KindOf(_scene)))
            {
                _voyageStart = now;
            }
            _scene = scene;
            _sceneAt = now;
            _health.Clear();
        }

        private double _voyageStart;

        private void OnEntityUpdated(Entity entity, IReadOnlyDictionary<string, object> changes)
        {
            double now = _clock();
            if (entity.Category == EntityCategory.Player)
            {
                if (changes.ContainsKey("RatioHP") && entity.Int("RatioHP", 100) <= 40)
                {
                    _health.TryGetValue(entity.Id, out var h);
                    _health[entity.Id] = (now, h.WoundAt);
                }
                if (changes.ContainsKey("SelectState") && entity.Int("SelectState") == 21)
                    Notice(new Sighting(Sighting.Stall, entity.Name, entity.Text("StallInfo"), now, 0, entity.Id));
            }
            else if (changes.ContainsKey("Dead") && entity.Int("Dead") != 0)
            {
                if (entity.Kind == ObjectKind.SeaPlayer || entity.Kind == ObjectKind.OceanPlayer)
                    Notice(new Sighting(Sighting.Sank, entity.Name, "player", now, 0, entity.Id));
                else if (entity.Kind == ObjectKind.SeaNpc || entity.Kind == ObjectKind.OceanNpc)
                    Notice(new Sighting(Sighting.Sank, entity.Name, "npc", now, 0, entity.Id));
                else if (entity.IsFoe)
                    Notice(new Sighting(Sighting.MonsterDown, entity.Name, "", now, 0, entity.Id));
            }
        }

        private void NoticeEffect(ScriptMessage message, double now)
        {
            if (message.ObjectId == ProtocolConstants.SelfObjectId) return;
            Entity? who = World.Find(message.ObjectId);
            if (who == null || who.Category != EntityCategory.Player) return;
            Dictionary<string, string> block = ScriptText.ParseBlock(message.Text);
            if (!block.TryGetValue("weff", out string? effect)) return;
            if (effect.StartsWith("uplevel", StringComparison.Ordinal)) Notice(new Sighting(Sighting.LevelUp, who.Name, effect, now, 0, who.Id));
            else if (effect == "wound")
            {
                _health.TryGetValue(who.Id, out var h);
                _health[who.Id] = (h.LowAt, now);
            }
        }

        private void Add(HeardLine line)
        {
            Heard.Add(line);
            if (Heard.Count > 40) Heard.RemoveAt(0);
        }

        private void OnSystemMessage(SystemTextMessage message)
        {
            string text = _client.English(message.Text);
            RecentSystemText.Add(text);
            if (RecentSystemText.Count > 30) RecentSystemText.RemoveAt(0);
            double now = _clock();
            LastSystemTextAt = now;
            if (text.StartsWith("[Whisper] ", StringComparison.Ordinal))
            {
                int colon = text.IndexOf(": ", StringComparison.Ordinal);
                if (colon > 10) Add(new HeardLine(text.Substring(10, colon - 10), text.Substring(colon + 2), true, now));
            }
            else if (text.StartsWith("Your ship is a wreck", StringComparison.Ordinal))
            {
                ShipWrecked = true;
            }
            else if (text.StartsWith("Your ship has been repaired", StringComparison.Ordinal) || text.StartsWith("You cannot pay a full repair", StringComparison.Ordinal))
            {
                ShipWrecked = false;
            }
            else if (text.Contains(" wants to trade with you"))
            {
                TradeRequestFrom = text.Substring(0, text.IndexOf(" wants to trade with you", StringComparison.Ordinal));
                TradeRequestAt = now;
            }
            else if (text.EndsWith(" refuses team invitations.", StringComparison.Ordinal) || text.EndsWith(" refuses trade requests.", StringComparison.Ordinal))
            {
                if (_refusals.Count > 50) _refusals.Clear();
                _refusals[text.Substring(0, text.IndexOf(" refuses ", StringComparison.Ordinal))] = (text.EndsWith("requests.", StringComparison.Ordinal), now);
            }
            else if (text.StartsWith("You defeated the ", StringComparison.Ordinal))
            {
                Kills++;
                string killed = text.Substring(17);
                int end = killed.IndexOf(" and found ", StringComparison.Ordinal);
                killed = (end > 0 ? killed.Substring(0, end) : killed).TrimEnd('.');
                KillsByName[killed] = (KillsByName.TryGetValue(killed, out int seen) ? seen : 0) + 1;
                int found = text.IndexOf(" and found ", StringComparison.Ordinal);
                if (found > 0)
                {
                    string rest = text.Substring(found + 11);
                    int space = rest.IndexOf(' ');
                    if (space > 0 && int.TryParse(rest.Substring(0, space), out int gold)) GoldLooted += gold;
                }
            }
            else if (text.StartsWith("You sank ", StringComparison.Ordinal) || text.StartsWith("You take ", StringComparison.Ordinal))
            {
                // a sunk or boarded-and-taken NPC ship counts toward a quest's sea targets (the server's OnSeaNpcSunk) like a land
                // kill; "the" stands before most names, not before one with an owner ("Quint's Hired Ship")
                string sunk = text.Substring(9);
                if (sunk.StartsWith("the ", StringComparison.Ordinal)) sunk = sunk.Substring(4);
                int end = sunk.IndexOf(text.StartsWith("You take ", StringComparison.Ordinal) ? " and salvage " : " and salvaged ", StringComparison.Ordinal);
                sunk = (end > 0 ? sunk.Substring(0, end) : sunk).TrimEnd('.');
                KillsByName[sunk] = (KillsByName.TryGetValue(sunk, out int seen) ? seen : 0) + 1;
            }
            else if (text.StartsWith("Your ship cannot carry ", StringComparison.Ordinal)) HoldFullAt = now;
            else if (text.StartsWith("You are allowed to leave if you can keep ", StringComparison.Ordinal))
            {
                // the server refused to let the bot leave the scene because something keeps attacking it (SceneLocked)
                _sceneLockedAt = now;
                LastAttackedAt = now;
            }
            else if (text.Contains("equipment is worn out") || text.Contains("equipment is badly worn"))
            {
                EquipmentWorn = true;
            }
            else if (text.StartsWith("You were knocked out", StringComparison.Ordinal) || text.StartsWith("You were killed by ", StringComparison.Ordinal))
            {
                KnockOuts++;
                if (text.StartsWith("You were killed by ", StringComparison.Ordinal)) PlayerDeaths++;
            }
            else if (text.StartsWith("Arena match: ", StringComparison.Ordinal))
            {
                // "Arena match: A against B! 5 minutes; ..." (team matches name the teams: no single opponent)
                InArenaMatch = true;
                ArenaOpponent = null;
                int bang = text.IndexOf('!');
                string names = bang > 13 ? text.Substring(13, bang - 13) : "";
                int against = names.IndexOf(" against ", StringComparison.Ordinal);
                if (against > 0 && !names.Contains("("))
                {
                    string a = names.Substring(0, against), b = names.Substring(against + 9);
                    ArenaOpponent = string.Equals(a, Name, StringComparison.OrdinalIgnoreCase) ? b : a;
                }
            }
            else if (text.Contains(" in the arena!") || text.Contains("arena match is a draw") || text.Contains("team match is a draw")
                || text.Contains("wins the team match") || text.Contains("left the arena") || text.Contains("out of the arena"))
            {
                if (!text.Contains("out of the arena") || text.Contains(" " + Name + " out of")) { InArenaMatch = false; ArenaOpponent = null; }
            }
            else if (text.StartsWith("The duel between ", StringComparison.Ordinal) && text.Contains(" begins"))
            {
                // "The duel between A and B begins! (n seconds)"
                string names = text.Substring(17, text.IndexOf(" begins", StringComparison.Ordinal) - 17);
                int and = names.IndexOf(" and ", StringComparison.Ordinal);
                if (and > 0)
                {
                    string a = names.Substring(0, and), b = names.Substring(and + 5);
                    DuelOpponent = string.Equals(a, Name, StringComparison.OrdinalIgnoreCase) ? b : a;
                    DuelsFought++;
                }
            }
            else if (text.Contains("wins the duel") || text.Contains("duel is over") || text.Contains("is a draw") || text.Contains("ran from the duel"))
            {
                if (text.Contains(Name + " wins")) DuelsWon++;
                DuelOpponent = null;
            }
            else if (text.EndsWith(" attacks you!", StringComparison.Ordinal) || text.EndsWith(" attacks your ship!", StringComparison.Ordinal))
            {
                PlayerAttacker = text.Substring(0, text.IndexOf(" attacks ", StringComparison.Ordinal));
                PlayerAttackedAt = now;
            }
            else if (text.Contains("PK is forbidden") || text.Contains("protected") || text.Contains("Turn on your PK switch") || text.Contains("cannot attack"))
            {
                PvpRefusedAt = now;
                LastPvpRefusal = text;
            }
            else if (text.StartsWith("Your skill reached level", StringComparison.Ordinal))
            {
                LevelUps++;
                string rest = text.Substring(25);
                int end = 0;
                while (end < rest.Length && char.IsDigit(rest[end])) end++;
                Notice(new Sighting(Sighting.SelfLevelUp, "", "", now, end > 0 && int.TryParse(rest.Substring(0, end), out int level) ? level : 0));
            }
            else if (text.StartsWith("Treasure! You dig up the ", StringComparison.Ordinal))
            {
                string found = text.Substring(25);
                int cut = found.IndexOf(" (", StringComparison.Ordinal);
                Notice(new Sighting(Sighting.Treasure, "", cut > 0 ? found.Substring(0, cut) : found.TrimEnd('.'), now));
            }
            else if (text.StartsWith("You receive ", StringComparison.Ordinal) && text.Contains(" ["))
            {
                // "You receive 2 [Sabre]." (AnnounceGain)
                int open = text.IndexOf(" [", StringComparison.Ordinal), close = text.LastIndexOf(']');
                if (close > open && int.TryParse(text.Substring(12, open - 12), out int amount))
                    Notice(new Sighting(Sighting.Received, "", text.Substring(open + 2, close - open - 2), now, amount));
            }
            else if (text.Contains("out of range") || text.Contains("firing arc") || text.Contains("out of cannonballs") || text.Contains("no cannons")
                     || text.Contains("no grappling hook") || text.Contains("no ram fitted"))
            {
                LastSeaNotice = text;
                LastSeaNoticeAt = now;
            }
        }

        public int PartyFocus { get; private set; }
        /// <summary>SP a captain's Medic keeps for his next healing (server, ClientSession.KeepSpForHealing); 0 for everybody else.</summary>
        public int HealReserve { get; private set; }
        public bool FreeSailing { get; private set; }
        public Entity? PartyCaptain()
        {
            var t = World.Table("Team");
            if (t == null || t.Rows.Count == 0 || t.Rows[0].Length < 3) return null;
            string key = Convert.ToString(t.Rows[0][2], CultureInfo.InvariantCulture) ?? "";
            return int.TryParse(key.Split('.')[0], out int id) && World.Find(id) is { Visible: true } captain ? captain : null;
        }

        private void OnScript(ScriptMessage message)
        {
            string text = message.Text;
            double now = _clock();
            if (text.StartsWith("BigDeed ", StringComparison.Ordinal))
            {
                string[] words = text.Split(' ');
                if (words.Length > 2) Notice(new Sighting(Sighting.Achieved, ScriptText.Untoken(words[1]), ScriptText.Untoken(words[2]), now));
            }
            else if (text.StartsWith("PartyFocus ", StringComparison.Ordinal) && int.TryParse(text.Substring(11), out int focus))
                PartyFocus = focus;
            else if (text.StartsWith("HealReserve ", StringComparison.Ordinal) && int.TryParse(text.Substring(12), out int keep))
                HealReserve = keep;
            else if (text.StartsWith("PartyStatus ", StringComparison.Ordinal))
                FreeSailing = text.Split(' ').ElementAtOrDefault(3) == "1";
            else if (text.StartsWith("ShowQBox ", StringComparison.Ordinal))
            {
                string[] parts = text.Substring(9).Split(ScriptText.FieldSeparator);
                Question = new PendingQuestion(parts[0], parts.Length > 1 ? parts[1] : "", parts.Length > 2 ? parts[2] : "", now);
                if (Question.YesCommand.StartsWith("PayAnswer ", StringComparison.Ordinal)) PriceAsked = Question;
            }
            else if (text.StartsWith("ShowRequest ", StringComparison.Ordinal))
            {
                string[] parts = text.Split(' ');
                string kind = parts.Length > 2 ? ScriptText.Untoken(parts[2]) : "";
                if (kind.Length > 0) Question = new PendingQuestion(parts.Length > 1 ? ScriptText.Untoken(parts[1]) : "", kind + " 1", kind + " 0", now);
            }
            else if (text.StartsWith("MakingItemTimer ", StringComparison.Ordinal))
            {
                if (int.TryParse(text.Substring(16), out int ms)) CraftTimerUntil = ms > 0 ? now + ms / 1000.0 : 0;
            }
            else if (text.StartsWith("MakingItemOK ", StringComparison.Ordinal))
            {
                LastCrafted = ScriptText.Untoken(text.Substring(13));
                CraftedCount++;
                CraftTimerUntil = 0;
            }
            else if (text.StartsWith("MakingItemFailed ", StringComparison.Ordinal))
            {
                LastCraftFailed = ScriptText.Untoken(text.Substring(17));
                CraftFailures++;
                CraftTimerUntil = 0;
            }
            else if (text.StartsWith("MIRes", StringComparison.Ordinal))
            {
                RecipeNeeds.Clear();
                string[] words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 1; i + 3 < words.Length; i += 4)
                {
                    int.TryParse(words[i + 1], out int amount);
                    int.TryParse(words[i + 3], out int missing);
                    RecipeNeeds.Add((words[i + 2], amount, missing));
                }
                RecipeNeedsAt = now;
            }
            else if (text.StartsWith("RebuildShipNeed", StringComparison.Ordinal))
            {
                // the rebuild window's requirement lines, one token each: "+" met / "-" missing (ClientSession.RebuildNeeds)
                RebuildNeeds.Clear();
                string[] words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 1; i < words.Length; i++) RebuildNeeds.Add(ScriptText.Untoken(words[i]));
                RebuildNeedsAt = now;
            }
            else if (text.StartsWith("RebuildShipResult ", StringComparison.Ordinal))
            {
                string[] words = text.Split(new[] { ' ' }, 3);
                RebuildResult = words.Length > 2 ? ScriptText.Untoken(words[2]) : "";
                RebuildResultAt = now;
            }
            else if (text.StartsWith("laSkill ", StringComparison.Ordinal))
            {
                string[] words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 1; i + 1 < words.Length; i += 2)
                    if (int.TryParse(words[i + 1], out int price)) LessonPrices[words[i]] = price;
            }
            else if (text.StartsWith("GoodsInfo ", StringComparison.Ordinal))
            {
                // "GoodsInfo tax p1 p2 ...": one mark per trade-goods shelf slot, 0 = the bot's trading skill is too low.
                string[] words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                TradeableSlots.Clear();
                for (int i = 2; i < words.Length; i++)
                    if (int.TryParse(words[i], out int mark) && mark > 0) TradeableSlots.Add(i - 1);
                GoodsInfoAt = now;
            }
            else if (text.StartsWith("BuyInfo ", StringComparison.Ordinal))
            {
                string[] words = text.Split(' ');
                if (words.Length >= 5 && int.TryParse(words[1], out int view) && int.TryParse(words[2], out int index)
                    && int.TryParse(words[3], out int cost) && int.TryParse(words[4], out int most))
                    BuyOffer = (view, index, cost, most, now);
            }
            else if (text.StartsWith("3DA", StringComparison.Ordinal) && message.ObjectId != ProtocolConstants.SelfObjectId)
            {
                NoticeEffect(message, now);
            }
            else if (text.StartsWith("3DA", StringComparison.Ordinal) && message.ObjectId == ProtocolConstants.SelfObjectId)
            {
                Dictionary<string, string> block = ScriptText.ParseBlock(text);
                if (block.TryGetValue("info", out string? info) && info.StartsWith("-", StringComparison.Ordinal)
                    && int.TryParse(info.Substring(1), out int damage))
                {
                    DamageTaken += damage;
                    LastAttackedAt = now;
                }
                // a blow that missed or was absorbed is still an attack (the server locks the scene for 30 s after each,
                // ClientSession.SceneLocked): the bot fights back instead of asking the docker again and again
                else if (info is "Miss" or "Absorb") LastAttackedAt = now;
            }
        }

        private void OnAction(ActionMessage action)
        {
            Entity? actor = World.Find(action.ObjectId);
            if (actor != null && actor.Category == EntityCategory.Player && action.Kind == ServerMsg.PlayAction && action.ObjectId != ProtocolConstants.SelfObjectId
                && !string.Equals(actor.Name, Name, StringComparison.OrdinalIgnoreCase))
                Notice(new Sighting(Sighting.Action, actor.Name, "", _clock(), action.Action, actor.Id));
            if (actor == null || !actor.IsFoe) return;
            if (action.Kind != ServerMsg.AttackAction && action.Kind != ServerMsg.TimedAttackAction && action.Kind != ServerMsg.PlayAction) return;
            if (DistanceTo(actor) > 8f) return;
            _monsterSwings[action.ObjectId] = _clock();
        }

        private void OnDespawned(Entity entity)
        {
            _monsterSwings.Remove(entity.Id);
            // A player who was being wounded and low on health vanishes on the spot: knocked out (the server sends him home).
            if (entity.Category == EntityCategory.Player && _health.TryGetValue(entity.Id, out var h))
            {
                double now = _clock();
                if (now - h.LowAt <= 5 && now - h.WoundAt <= 5) Notice(new Sighting(Sighting.KnockedOut, entity.Name, "", now, 0, entity.Id));
                _health.Remove(entity.Id);
            }
        }

        private void OnStats(IReadOnlyDictionary<string, object> changes)
        {
            if (!changes.TryGetValue("Money", out object? value)) return;
            int now;
            try { now = Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch (Exception exception) when (exception is FormatException || exception is InvalidCastException || exception is OverflowException) { return; }
            if (_lastMoney >= 0)
            {
                if (now > _lastMoney) MoneyGained += now - _lastMoney;
                else MoneySpent += _lastMoney - now;
            }
            _lastMoney = now;
        }

        private int _lastMoney = -1;
    }
}
