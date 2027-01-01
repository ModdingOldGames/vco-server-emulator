using System;
using System.Collections.Generic;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;

namespace OpenVCO.Bots
{
    /// <summary>
    /// Decision logic of one bot. <see cref="Tick"/> is called on the bot's loop after the client was pumped, so the world
    /// state is current and only touched from that loop. Act through <see cref="BotContext.Client"/>.
    /// </summary>
    public interface IBotBrain
    {
        void Tick(BotContext context);
    }

    /// <summary>What a brain sees each tick.</summary>
    public sealed class BotContext
    {
        internal BotContext(string name, GameClient client, Random random, Action<string> log, WorldAtlas? atlas = null, string? clientPath = null)
        {
            Name = name;
            Client = client;
            Random = random;
            _log = log;
            Atlas = atlas ?? WorldAtlas.Empty();
            ClientPath = clientPath;
            See = new BotPerception(client, Atlas, () => Time);
            Nav = new Navigator(client, See, clientPath, Log);
        }

        private readonly Action<string> _log;

        public string Name { get; }

        /// <summary>The headless client: actions (MoveTo, Say, Interact, Attack, UseSkill, Command...) and events.</summary>
        public GameClient Client { get; }

        public WorldState World => Client.World;

        public Entity Self => Client.World.Self;

        public Random Random { get; }

        /// <summary>Seconds since the bot entered the world.</summary>
        public double Time { get; internal set; }

        /// <summary>Seconds since the previous tick.</summary>
        public double DeltaTime { get; internal set; }

        public int TickCount { get; internal set; }

        /// <summary>The player's position on the first tick in the world.</summary>
        public (float X, float Z) Spawn { get; internal set; }

        /// <summary>Free storage for brains (blackboard).</summary>
        public Dictionary<string, object> Memory { get; } = new Dictionary<string, object>();

        /// <summary>Where the player is now (extrapolated).</summary>
        public (float X, float Z) Position => Self.PositionAt(GameClient.Now);

        public void Log(string message) => _log($"[{Name}] {message}");

        /// <summary>World knowledge beyond the current scene (exits, NPC services, hunting grounds); empty when not configured.</summary>
        public WorldAtlas Atlas { get; }

        /// <summary>The original client install used for navigation grids (null = straight-line movement).</summary>
        public string? ClientPath { get; }

        /// <summary>Shared perception: body, surroundings, inventory, skills, whispers, questions and notices.</summary>
        public BotPerception See { get; }

        /// <summary>Hunts monsters that look like people too, of its own accord (server setting Population.HuntPeopleShapedMonsters). It fights them in
        /// any case for its captain and when they attack it.</summary>
        public bool HuntsPeopleShaped { get; set; }

        /// <summary>A bot of the world: it leaves others their prey and tree and its neighbour some room (HuntBoard). The player's own autopilot does
        /// not: it keeps to the nearest, as its window says.</summary>
        public bool KeepsApart { get; set; } = true;

        /// <summary>Level of both weapon skills from which it takes a second weapon out of the bag: bots at 40 (rules.json Combat.OffHandBotSkillLevel), a
        /// player's autopilot as early as the player himself may (Combat.OffHandSkillLevel).</summary>
        public int SecondWeaponFrom { get; set; } = 40;

        /// <summary>Whether this bot would choose such a monster as its prey by itself.</summary>
        public bool Hunts(Entity monster) => HuntsPeopleShaped || monster.Category == EntityCategory.Monster;

        /// <summary>Path-following and cross-scene travel.</summary>
        public Navigator Nav { get; }

        /// <summary>Progress counters (read by hosts and tests).</summary>
        public BotStats Stats { get; } = new BotStats();

        /// <summary>Standing orders from players (follow, stay...), set by the social reflex.</summary>
        public BotOrders Orders { get; } = new BotOrders();

        /// <summary>The persona this bot plays, when it was created from one.</summary>
        public Personas.Persona? Persona { get; set; }

        /// <summary>Longest chat line the server accepts from a player (longer lines are cut), and from a bot's account.</summary>
        public const int ChatLineLength = 64, WholeLineLength = 240;

        /// <summary>
        /// The outbox splits longer texts between words into several lines of this length. A bot of the runner sends whole
        /// lines: a part of a sentence is in no language table, so the player would read it in English.
        /// </summary>
        public int LineLength { get; set; } = ChatLineLength;

        /// <summary>Seconds between two whispers / two "say" lines (the server refuses faster chat).</summary>
        public const double WhisperInterval = 1.15, SayInterval = 2.1;

        private readonly Queue<(string? To, string Text)> _outbox = new Queue<(string?, string)>();
        private double _nextWhisper, _nextSay;

        /// <summary>
        /// Optional host hint: the scene a player is in (null = unknown or offline). Hosts that run inside the server process
        /// (the population host) set it so party bots can follow a leader who teleported or entered an instance; bots without it
        /// guess the exit from where the leader was last seen.
        /// </summary>
        public Func<string, int?>? LocatePlayer { get; set; }

        /// <summary>
        /// Optional host hint: the market price of an article key lately (the server's market ledger, what the 0.70 market
        /// window shows a player; 0 = unknown). Bots answer "how much is X" with it.
        /// </summary>
        public Func<string, long>? MarketPrice { get; set; }

        /// <summary>
        /// Optional host hint: whether the named player has this bot on its friend list (the population host reads the
        /// player's friend list). Friends are remembered longer and greeted warmer (docs/bots.md "Interactivity").
        /// </summary>
        public Func<string, bool>? FriendOf { get; set; }

        /// <summary>Host hint for the party "summon" order: places the bot next to its party leader and returns "placed",
        /// "near" (already close) or why not. Null when the host can't teleport (the bot then follows on foot).</summary>
        public Func<string>? SummonToLeader { get; set; }

        /// <summary>Host hint: the piece of its profession's outfit the bot would buy now (OutfitBehaviour). Null when the merchants
        /// sell none.</summary>
        public Func<Behaviours.OutfitWish?>? NextOutfit { get; set; }

        /// <summary>Optional local-model voice for chat replies (docs/bots.md "Local model option"; null = template lines only).</summary>
        public Behaviours.IChatComposer? ChatComposer { get; set; }

        private const string TeamAddress = "\u0001team";

        /// <summary>Say a line on the team channel (queued and paced like <see cref="Say"/>).</summary>
        public void TeamSay(string text)
        {
            foreach (string line in Wrap(text)) _outbox.Enqueue((TeamAddress, line));
        }

        /// <summary>Whisper a player (queued, wrapped to the server's line length and paced to its chat interval).</summary>
        public void Whisper(string player, string text)
        {
            foreach (string line in Wrap(text)) _outbox.Enqueue((player, line));
        }

        /// <summary>Say a line to everyone nearby (queued and paced like <see cref="Whisper"/>).</summary>
        public void Say(string text)
        {
            foreach (string line in Wrap(text)) _outbox.Enqueue((null, line));
            Stats.LinesSaid++;
        }

        /// <summary>Lines waiting to be sent.</summary>
        public int PendingChat => _outbox.Count;

        /// <summary>Sends queued chat when the server's interval allows (BotRunner calls this every tick).</summary>
        public void FlushChat()
        {
            if (_outbox.Count == 0) return;
            (string? to, string text) = _outbox.Peek();
            if (to == TeamAddress)
            {
                if (Time < _nextSay) return;
                _outbox.Dequeue();
                Client.SayOn(OpenVCO.Protocol.ChatChannel.Team, text);
                _nextSay = Time + SayInterval;
            }
            else if (to != null)
            {
                if (Time < _nextWhisper) return;
                _outbox.Dequeue();
                See.NoteWhisperSent(to, text);
                Client.Whisper(to, text);
                _nextWhisper = Time + WhisperInterval;
            }
            else
            {
                if (Time < _nextSay) return;
                _outbox.Dequeue();
                Client.Say(text);
                _nextSay = Time + SayInterval;
            }
        }

        private IEnumerable<string> Wrap(string text)
        {
            text = text.Replace('\n', ' ').Trim();
            while (text.Length > LineLength)
            {
                int cut = text.LastIndexOf(' ', LineLength);
                if (cut < LineLength / 2) cut = LineLength;
                yield return text.Substring(0, cut).TrimEnd();
                text = text.Substring(cut).TrimStart();
            }
            if (text.Length > 0) yield return text;
        }
    }
}

namespace OpenVCO.Bots
{
    /// <summary>What players told the bot to do.</summary>
    public sealed class BotOrders
    {
        /// <summary>Player to follow (null = none).</summary>
        public string? Follow { get; set; }
        public double FollowSince { get; set; }
        /// <summary>Stay put until this time (seconds of bot time).</summary>
        public double HoldUntil { get; set; }
        /// <summary>Player the bot has time for right now, until when, how near it comes to him (0 = stands) and what it does then
        /// (WaitForPlayerBehaviour).</summary>
        public string WaitFor { get; set; } = "";
        public double WaitUntil { get; set; } = double.NegativeInfinity;
        public float WaitReach { get; set; }
        public Action? WaitThen { get; set; }
        /// <summary>Player who asked for help against monsters, and until when.</summary>
        public string? Assist { get; set; }
        public double AssistUntil { get; set; }

        /// <summary>Team leader the bot follows and fights for (set when it joins a team; null = not in a party).</summary>
        public string? PartyLeader { get; set; }
        /// <summary>Party order "stay": hold this spot, strike back at what attacks it within reach, go after nobody.</summary>
        public bool PartyStay { get; set; }
        /// <summary>Monster the leader told the party to attack (0 = pick the leader's target).</summary>
        public int PartyTarget { get; set; }
    }
}
