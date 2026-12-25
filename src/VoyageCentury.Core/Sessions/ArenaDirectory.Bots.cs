using OpenVCO.Bots.Behaviours;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Ephemeral bots for instanced and scheduled PvP (docs/bots.md "Arena and battleground bots"). Whenever a real player
/// waits in an arena queue (solo or team, land or sea) for PopulationSettings.ArenaFillSeconds without a real opponent,
/// enters an arena cup that is about to start short of entrants, is in the Roman Arena, or fights a colony siege, the
/// population makes throwaway characters of the player's level band (BotPopulation.SpawnEphemeral: grown like the town crowd,
/// so their weapons, armour, stunts and ship are what a character of that level bought in the shops) and sends them in: a
/// rival, a rival party of the same size, team mates for a player who queues a team match alone, cup entrants, Roman Arena
/// fighters, siege mercenaries for the short side. Their brains get an <see cref="IPvpIntel"/> (the sides, the phase, the
/// side's focus target, threats to the leader and healers, the siege objective) and fight with OpenVCO.Bots'
/// ArenaFightBehaviour / ArenaSeaBehaviour. When their match, cup, Roman evening or siege is over they log out and are
/// discarded with their accounts; nothing of them is saved (the match history keeps their names as the players' opponents).
/// </summary>
public sealed partial class ArenaDirectory
{
    /// <summary>Most seconds a fill may take (growing and logging in) before it is given up [server].</summary>
    public static int BotFillTimeoutSeconds { get; set; } = 180;

    /// <summary>HP potions an arena bot carries into its fight, bought from the shops with its own silver [server estimate].</summary>
    public static int BotPotions { get; set; } = 8;

    private sealed class BotFill
    {
        public string Purpose { get; init; } = "";
        public string For { get; init; } = "";
        public int Wanted { get; init; }
        public List<string> Names { get; } = [];
        public int Failed { get; set; }
        public long Since { get; } = GameClock.TickCount64;
        public Action<List<ClientSession>> Ready { get; init; } = _ => { };
        public bool Fired { get; set; }
    }

    private sealed class BotDuty
    {
        public string Purpose { get; init; } = "";
        public string Real { get; init; } = "";
        public long ReadyAt { get; set; }
        public long IdleSince { get; set; }
    }

    private readonly List<BotFill> _fills = [];
    private readonly Dictionary<string, BotDuty> _duties = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<object, long> _waitingSince = new(ReferenceEqualityComparer.Instance);
    private ArenaIntel? _intel;
    private long _romanEmptySince;

    private BotPopulation? FillPopulation => BotPopulation.Find(_context) is { Host: not null, Settings.ArenaBots: true } population ? population : null;

    /// <summary>The bots made for PvP that are in the world or coming (name -> purpose), for tests and /who.</summary>
    public IReadOnlyDictionary<string, string> PvpBots => _duties.ToDictionary(d => d.Key, d => d.Value.Purpose, StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the session is an ephemeral PvP bot of this directory.</summary>
    public bool IsPvpBot(string name) => _duties.ContainsKey(name);

    private static bool Real(ClientSession session) => session.InWorld && !session.IsBot;

    /// <summary>The intel every PvP bot's brain reads (one per server).</summary>
    public IPvpIntel Intel => _intel ??= new ArenaIntel(_context);

    // ---------------------------------------------------------------- making bots

    /// <summary>What one bot is grown to: a total level and, for a fight on land, the player it is to match.</summary>
    private readonly record struct Order(int Level, FighterMark? Like);

    /// <summary>Orders for <paramref name="count"/> bots around a real player: his total level by the crowd's band rule, on land also his
    /// health and weapon skill (ActivitySimulator.ShapeFighter).</summary>
    private static List<Order> Levels(BotPopulation population, ClientSession player, int count, bool sea = false)
    {
        (int level, int range) = population.LevelBand(player.Character);
        FighterMark? mark = sea ? null : new FighterMark(player.MaxHp, player.SkillLevel(player.FightingSkill()), player.SkillLevel("SKILL_LEECHCRAFT"),
            player.Character.WorkRoute != 0 ? player.ProfessionPoints070Level : 0);
        return Enumerable.Range(0, count).Select(_ => new Order(Math.Max(1, level + Random.Shared.Next(-range, range + 1)), mark)).ToList();
    }

    /// <summary>Where a bot made for a player logs in: beside the player in the open world, else the world's start town.</summary>
    private (int Scene, float X, float Y, float Z) PlaceFor(ClientSession player, int index)
    {
        if (player is { InWorld: true, Copy: 0, AtSea: false, Mover: not null })
        {
            (float x, float z) = player.Mover.Now();
            double angle = 0.9 * index + Random.Shared.NextDouble() * 0.5;
            float radius = 4f + index % 3;
            return (player.Scene, x + radius * (float)Math.Cos(angle), player.Height, z + radius * (float)Math.Sin(angle));
        }
        var world = _context.Settings.World;
        return (world.StartScene, world.StartX + index * 1.5f, world.StartY, world.StartZ);
    }

    /// <summary>Starts a fill: <paramref name="levels"/>.Count bots for <paramref name="purpose"/>; <paramref name="ready"/> runs
    /// (under the world lock) once all of them are in the world.</summary>
    private BotFill? Fill(string purpose, ClientSession player, IReadOnlyList<Order> levels, Action<List<ClientSession>> ready)
    {
        if (FillPopulation is not { } population || levels.Count == 0) return null;
        if (_fills.FirstOrDefault(f => f.Purpose == purpose && !f.Fired) is { } running) return running;
        var fill = new BotFill { Purpose = purpose, For = player.Name, Wanted = levels.Count, Ready = ready };
        _fills.Add(fill);
        Log.Info("Arena", $"{purpose}: making {levels.Count} bot(s) of level {string.Join("/", levels.Select(o => o.Level))} for {player.Name}");
        string real = player.Name;
        for (int i = 0; i < levels.Count; i++)
        {
            int index = i;
            population.SpawnEphemeral(new BotPopulation.EphemeralOrder
            {
                For = real,
                Level = levels[i].Level,
                Like = levels[i].Like,
                Memory = new Dictionary<string, object> { [Pvp.IntelKey] = Intel },
                Place = () => _fills.Contains(fill) && !fill.Fired ? PlaceFor(_context.World.FindPlayer(real) ?? player, index) : null,
                Kit = (bot, record) => Kit(population, record),
                Done = bot =>
                {
                    if (bot == null)
                    {
                        fill.Failed++;
                        return;
                    }
                    fill.Names.Add(bot.Name);
                    _duties[bot.Name] = new BotDuty { Purpose = purpose, Real = real };
                },
            });
        }
        return fill;
    }

    private bool Filling(string purpose) => _fills.Any(f => f.Purpose == purpose && !f.Fired);

    /// <summary>
    /// A fighter's kit on top of what its head start bought (weapon and armour of its level from the shops, stunts, ship with
    /// its cannons): <see cref="BotPotions"/> HP potions, the missing ones of the best kind it can afford from the shops, paid
    /// with its own silver. More than that stays at home, the weakest first: a bot that grew by hunting brought up to 23,
    /// and fighters of one level then healed faster than they were hit.
    /// </summary>
    private void Kit(BotPopulation population, CharacterRecord record)
    {
        var potions = _context.Data.Items.Goods.Where(g => g.Value.Heal > 0 && population.World.ShopItems.Contains(g.Key))
            .OrderBy(g => g.Value.Price).ToList();
        if (potions.Count == 0) return;
        var pick = potions.Where(g => (long)g.Value.Price * BotPotions <= record.Money / 3).OrderByDescending(g => g.Value.Heal).FirstOrDefault();
        if (pick.Key == null) pick = potions[0];
        int have = record.Items?.Values.Where(s => _context.Data.HealOf(s.Name) > 0).Sum(s => s.Amount) ?? 0;
        int buy = (int)Math.Min(BotPotions - have, record.Money / Math.Max(1, pick.Value.Price));
        foreach ((int slot, ItemStack stack) in (record.Items ?? []).Where(i => _context.Data.HealOf(i.Value.Name) > 0).OrderBy(i => _context.Data.HealOf(i.Value.Name)).ToList())
        {
            int less = Math.Min(stack.Amount, have - BotPotions);
            if (less <= 0) break;
            have -= less;
            stack.Amount -= less;
            if (stack.Amount <= 0) record.Items!.Remove(slot);
        }
        if (buy <= 0) return;
        if (!population.Progress.AddItem(record, pick.Key, buy)) return;
        population.Progress.AddMoney(record, -(long)buy * pick.Value.Price);
    }

    // ---------------------------------------------------------------- the tick

    /// <summary>One second of the fill: finished fills, waiting real players, cups, the Roman Arena, sieges, idle bots.</summary>
    private void TickBots()
    {
        if (BotPopulation.Find(_context) is not { } population) return;
        long tick = GameClock.TickCount64;
        foreach (BotFill fill in _fills.ToList())
        {
            if (fill.Fired)
            {
                _fills.Remove(fill);
                continue;
            }
            List<ClientSession> arrived = fill.Names.Select(n => _context.World.FindPlayer(n)).Where(s => s is { InWorld: true, Mover: not null }).Select(s => s!).ToList();
            if (fill.Failed == 0 && arrived.Count == fill.Wanted)
            {
                fill.Fired = true;
                foreach (ClientSession bot in arrived)
                    if (_duties.TryGetValue(bot.Name, out BotDuty? duty)) duty.ReadyAt = tick;
                Log.Info("Arena", $"{fill.Purpose}: {string.Join(", ", arrived.Select(b => b.Name))} ready");
                try
                {
                    fill.Ready(arrived);
                }
                catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or KeyNotFoundException)
                {
                    Log.Warn("Arena", $"{fill.Purpose}: {exception.Message}");
                }
                continue;
            }
            if (fill.Failed > 0 && fill.Names.Count + fill.Failed >= fill.Wanted || tick - fill.Since > BotFillTimeoutSeconds * 1000L)
            {
                Log.Warn("Arena", $"{fill.Purpose}: gave up ({fill.Names.Count}/{fill.Wanted} made, {fill.Failed} failed)");
                fill.Fired = true;
                foreach (string name in fill.Names)
                {
                    population.Dismiss(name);
                    _duties.Remove(name);
                }
            }
        }
        if (FillPopulation != null)
        {
            int wait = Math.Max(0, population.Settings.ArenaFillSeconds) * 1000;
            FillQueues(population, tick, wait);
            FillCups(population);
            FillRoman(population, tick);
            FillSieges(population);
        }
        DismissIdle(population, tick);
    }

    /// <summary>Real players waiting alone in a solo queue, and real parties in a team queue, get bot rivals.</summary>
    private void FillQueues(BotPopulation population, long tick, int wait)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (bool sea in new[] { false, true })
        {
            foreach (ClientSession waiting in _queues[sea].Where(Real).ToList())
            {
                seen.Add(waiting);
                long since = _waitingSince.TryGetValue(waiting, out long at) ? at : _waitingSince[waiting] = tick;
                if (tick - since < wait || Filling("solo:" + waiting.Name)) continue;
                bool seaMatch = sea;
                ClientSession player = waiting;
                Fill("solo:" + waiting.Name, waiting, Levels(population, waiting, 1, sea), bots =>
                {
                    if (!_queues[seaMatch].Contains(player) || MatchOf(player) != null) return;
                    string reply = Join(bots[0], seaMatch);
                    if (reply.Length > 0) Log.Info("Arena", $"{bots[0].Name}: {reply}");
                });
            }
            foreach (TeamEntry entry in _teamQueues[sea].ToList())
            {
                if (!Real(entry.Leader) && !entry.Party.Members.Any(Real)) continue;
                seen.Add(entry);
                long since = _waitingSince.TryGetValue(entry, out long at) ? at : _waitingSince[entry] = tick;
                string purpose = "team:" + entry.Label;
                if (tick - since < wait || Filling(purpose)) continue;
                ClientSession anchor = entry.Party.Members.FirstOrDefault(Real) ?? entry.Leader;
                // one rival per member, in the band of that member if real, else of the real player (bot mates were made in his band)
                List<Order> levels = entry.Party.Members.SelectMany(m => Levels(population, Real(m) ? m : anchor, 1, sea)).ToList();
                bool seaMatch = sea;
                TeamEntry rival = entry;
                Fill(purpose, anchor, levels, bots =>
                {
                    if (!_teamQueues[seaMatch].Contains(rival)) return;
                    if (!FormParty(bots)) return;
                    string reply = JoinTeam(bots[0], seaMatch);
                    if (reply.Length > 0) Log.Info("Arena", $"{bots[0].Name}: {reply}");
                });
            }
        }
        foreach (object gone in _waitingSince.Keys.Where(k => !seen.Contains(k)).ToList()) _waitingSince.Remove(gone);
    }

    /// <summary>Puts the bots in one party, the first one leading. False when that did not work out.</summary>
    private static bool FormParty(List<ClientSession> bots)
    {
        ClientSession leader = bots[0];
        foreach (ClientSession member in bots.Skip(1))
        {
            if (member.Team != null && member.Team == leader.Team) continue;
            TeamDirectory.Invite(leader, member.Name);
            TeamDirectory.Answer(member, true);
        }
        return leader.Team != null && bots.All(b => b.Team == leader.Team);
    }

    /// <summary>
    /// A real player without a full party asks for a team match (or a team cup): bots of their band join the player's party
    /// until it has <paramref name="size"/> members, then <paramref name="then"/> runs for the player. False when no bots can be made.
    /// </summary>
    public bool FillMates(ClientSession player, int size, Action<ClientSession> then, out string reply, bool sea = false)
    {
        reply = "";
        if (FillPopulation is not { } population) return false;
        Team? team = player.Team;
        if (team != null && team.Leader != player) return false;
        int missing = size - (team?.Members.Count ?? 1);
        if (missing <= 0) return false;
        string name = player.Name;
        BotFill? fill = Fill("mates:" + name, player, Levels(population, player, missing, sea), bots =>
        {
            ClientSession? leader = _context.World.FindPlayer(name);
            if (leader is not { InWorld: true } || leader.Copy != 0 || MatchOf(leader) != null) return;
            foreach (ClientSession bot in bots)
            {
                TeamDirectory.Invite(leader, bot.Name);
                TeamDirectory.Answer(bot, true);
            }
            if (leader.Team == null || leader.Team.Members.Count < size)
            {
                leader.SystemMessage("Your arena team could not be completed.", SystemMessageKind.System);
                return;
            }
            then(leader);
        });
        if (fill == null) return false;
        reply = $"Looking for {missing} fighter(s) of your level to complete your team of {size}...";
        return true;
    }

    /// <summary>A cup with a real entrant that starts within CupFillLeadSeconds is filled up to CupFillTo entrants.</summary>
    private void FillCups(BotPopulation population)
    {
        int fillTo = Math.Clamp(population.Settings.CupFillTo, 2, CupMaxEntrants);
        foreach (ArenaCup cup in Store.Cups.Where(c => c.State == ArenaCup.Signup).ToList())
        {
            if (cup.StartsAt - Now > Math.Max(0, population.Settings.CupFillLeadSeconds) || cup.Entrants.Count >= fillTo) continue;
            string purpose = "cup:" + cup.Id;
            if (Filling(purpose) || _duties.Values.Any(d => d.Purpose == purpose && d.ReadyAt == 0)) continue;
            ClientSession? real = cup.Entrants.Select(e => _context.World.FindPlayer(e.Leader)).FirstOrDefault(s => s != null && Real(s));
            if (real == null) continue;
            int size = cup.Team ? Math.Max(TeamMin, real.Team?.Members.Count ?? TeamMin) : 1;
            int entrants = fillTo - cup.Entrants.Count;
            List<Order> levels = Enumerable.Range(0, entrants).SelectMany(_ => Levels(population, real, size, cup.Sea)).ToList();
            int cupId = cup.Id;
            Fill(purpose, real, levels, bots =>
            {
                if (Cup(cupId) is not { State: ArenaCup.Signup } open) return;
                for (int i = 0; i + size <= bots.Count; i += size)
                {
                    List<ClientSession> unit = bots.Skip(i).Take(size).ToList();
                    if (open.Team && !FormParty(unit)) continue;
                    string label = open.Team ? TeamLabel(unit[0]) : unit[0].Name;
                    if (open.Entrant(label) != null || open.Entrants.Count >= CupMaxEntrants) continue;
                    // Fillers pay no Honor Arena fee: they exist for this cup only and take nothing out of the world [server].
                    open.Entrants.Add(new CupEntrant { Label = label, Leader = unit[0].Name, EnteredAt = Now });
                }
                Store.Save();
                Announce($"{string.Join(", ", bots.Where((_, i) => i % size == 0).Select(b => open.Team ? TeamLabel(b) : b.Name))} entered the {TypeName(open.Type)} arena cup.");
            });
        }
    }

    /// <summary>True while bots are being made for the cup (its start waits for them, at most BotFillTimeoutSeconds).</summary>
    private bool CupFillPending(ArenaCup cup) => Filling("cup:" + cup.Id);

    /// <summary>The open Roman Arena keeps RomanArenaBots bots in it while a real player fights there.</summary>
    private void FillRoman(BotPopulation population, long tick)
    {
        if (_roman == null) return;
        List<ClientSession> inside = _context.World.Sessions.Where(InRoman).ToList();
        ClientSession? real = inside.FirstOrDefault(Real);
        if (real == null || Filling("roman")) return;
        int bots = inside.Count(s => _duties.ContainsKey(s.Name));
        int missing = Math.Max(0, population.Settings.RomanArenaBots) - bots;
        if (missing <= 0) return;
        Fill("roman", real, Levels(population, real, missing), arrived =>
        {
            foreach (ClientSession bot in arrived)
            {
                string reply = EnterRoman(bot);
                if (reply.Length > 0) Log.Info("Arena", $"{bot.Name}: {reply}");
            }
        });
    }

    /// <summary>A running colony siege with a real fighter in the colony: each side filled up to SiegeSideSize with mercenaries.</summary>
    private void FillSieges(BotPopulation population)
    {
        ColonyDirectory colonies = ColonyDirectory.Of(_context);
        foreach (ColonyRecord colony in colonies.Colonies.Where(colonies.SiegeRunning).ToList())
        {
            List<ClientSession> inside = colonies.InColony(colony).ToList();
            List<ClientSession> real = inside.Where(Real).ToList();
            if (real.Count == 0) continue;
            int realAttackers = real.Count(s => GuildDirectory.Same(colonies.SideOf(s) ?? "", colony.Besieger));
            int realDefenders = real.Count(s => GuildDirectory.Same(colonies.SideOf(s) ?? "", colony.Guild));
            int want = Math.Max(Math.Max(0, population.Settings.SiegeSideSize), Math.Max(realAttackers, realDefenders));
            foreach (string side in new[] { colony.Besieger, colony.Guild })
            {
                string purpose = $"siege:{colony.Name}:{side}";
                if (Filling(purpose)) continue;
                int present = inside.Count(s => GuildDirectory.Same(colonies.SideOf(s) ?? "", side))
                    + _duties.Values.Count(d => d.Purpose == purpose && d.ReadyAt == 0);
                if (present >= want) continue;
                string guild = side, name = colony.Name;
                Fill(purpose, real[0], Levels(population, real[0], want - present), bots =>
                {
                    if (colonies.Find(name) is not { } target || !colonies.SiegeRunning(target)) return;
                    foreach (ClientSession bot in bots)
                    {
                        colonies.Mercenaries[bot.Name] = guild;
                        string reply = colonies.Visit(bot, target);
                        if (reply.Length > 0) Log.Info("Arena", $"{bot.Name}: {reply}");
                        else bot.SystemMessage($"You fight for {guild} in the siege of {target.Name}.", SystemMessageKind.System);
                    }
                });
            }
        }
    }

    /// <summary>A bot whose activity is over logs out (and is discarded): match ended, out of the cup, the Roman Arena empty
    /// of real players or closed, the siege over or the mercenary knocked out of the colony.</summary>
    private void DismissIdle(BotPopulation population, long tick)
    {
        ColonyDirectory colonies = ColonyDirectory.Of(_context);
        bool romanHasReal = _roman != null && _context.World.Sessions.Any(s => Real(s) && InRoman(s));
        if (romanHasReal || _roman == null) _romanEmptySince = 0;
        else if (_romanEmptySince == 0) _romanEmptySince = tick;
        foreach ((string name, BotDuty duty) in _duties.ToList())
        {
            if (duty.ReadyAt == 0) continue;
            ClientSession? bot = _context.World.FindPlayer(name);
            if (bot == null)
            {
                if (population.Bot(name) == null || tick - duty.ReadyAt > 60_000)
                {
                    _duties.Remove(name);
                    colonies.Mercenaries.Remove(name);
                }
                continue;
            }
            bool busy = Busy(bot, duty, tick, colonies);
            if (busy)
            {
                duty.IdleSince = 0;
                continue;
            }
            if (duty.IdleSince == 0) duty.IdleSince = tick;
            if (tick - duty.IdleSince < 3000) continue;
            foreach (List<ClientSession> queue in _queues.Values) queue.Remove(bot);
            foreach (List<TeamEntry> queue in _teamQueues.Values) queue.RemoveAll(t => t.Party.Members.Contains(bot));
            colonies.Mercenaries.Remove(name);
            _duties.Remove(name);
            population.Dismiss(name);
        }
    }

    private bool Busy(ClientSession bot, BotDuty duty, long tick, ColonyDirectory colonies)
    {
        if (MatchOf(bot) != null) return true;
        string purpose = duty.Purpose;
        bool queued = _queues.Values.Any(q => q.Contains(bot)) || _teamQueues.Values.Any(q => q.Any(t => t.Party.Members.Contains(bot)));
        if (queued)
        {
            // waiting with a real player (team mates), or for a short while for one to pair with
            if (bot.Team?.Members.Any(Real) == true) return true;
            return tick - duty.ReadyAt < 60_000 && (_queues.Values.Any(q => q.Any(Real)) || _teamQueues.Values.Any(q => q.Any(t => t.Party.Members.Any(Real))));
        }
        if (purpose.StartsWith("mates:", StringComparison.Ordinal))
            // a team mate stays with the player while the party waits for its match (the rival fill comes)
            return tick - duty.ReadyAt < 10_000 || bot.Team?.Members.Any(m => Real(m) && (MatchOf(m) != null || Queued(m))) == true;
        if (purpose.StartsWith("cup:", StringComparison.Ordinal) && int.TryParse(purpose[4..], out int cupId))
        {
            if (Cup(cupId) is not { } cup || cup.State == ArenaCup.Done) return false;
            if (cup.State == ArenaCup.Signup) return true;
            string label = cup.Team && bot.Team != null ? TeamLabel(bot.Team.Leader) : bot.Name;
            CupEntrant? entrant = cup.Entrants.FirstOrDefault(e => e.Leader.Equals(bot.Name, StringComparison.OrdinalIgnoreCase)
                                                                  || e.Label.Equals(label, StringComparison.OrdinalIgnoreCase));
            if (entrant == null && bot.Team?.Leader is { } leader) entrant = cup.Entrants.FirstOrDefault(e => e.Leader.Equals(leader.Name, StringComparison.OrdinalIgnoreCase));
            if (entrant == null) return false;
            // out once it lost a decided pairing
            for (int u = 1; u < cup.Units.Count; u++)
                if (cup.Units[u].Winner != 0 && cup.LoserOf(u).Equals(entrant.Label, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
        if (purpose == "roman") return _roman != null && InRoman(bot) && (_romanEmptySince == 0 || tick - _romanEmptySince < 30_000);
        if (purpose.StartsWith("siege:", StringComparison.Ordinal))
            return colonies.ColonyAt(bot) is { } colony && colonies.SiegeRunning(colony) && colonies.InColony(colony).Any(Real);
        return tick - duty.ReadyAt < 10_000;
    }

    private bool Queued(ClientSession session)
        => _queues.Values.Any(q => q.Contains(session)) || _teamQueues.Values.Any(q => q.Any(t => t.Party.Members.Contains(session)));

    // ---------------------------------------------------------------- what the bots know

    /// <summary>
    /// The PvP picture of a bot, read under the world lock from the arena directory (match sides, phase, leaders, healers,
    /// the side's focus: the side's real player's target, else the weakest foe standing; threats to the leader and healers),
    /// the Roman Arena (everybody else in it) and the colony sieges (sides by guild or mercenary contract; the colony's heart
    /// as the objective). What a player learns from the arena windows and the match notices, gathered for the bot.
    /// </summary>
    private sealed class ArenaIntel : IPvpIntel
    {
        private readonly ServerContext _context;

        public ArenaIntel(ServerContext context)
        {
            _context = context;
            HealItems = context.Data.Items.Goods.Where(g => g.Value.Heal > 0).OrderByDescending(g => g.Value.Heal).Select(g => g.Key).ToList();
        }

        public IReadOnlyList<string> HealItems { get; }

        public IReadOnlyList<string> RepairItems { get; } = [];

        private static bool Healer(ClientSession s) => s.Character.UniqueSkills.Any(e => e.Key == "US_HEAL");

        private static int Aim(ClientSession s) => s.AtSea ? (s.SeaAutoFireTarget != 0 ? s.SeaAutoFireTarget : s.SeaTarget) : s.AutoAttackTarget;

        public PvpPicture? Picture(string self)
        {
            lock (_context.World.Sync)
            {
                ClientSession? me = _context.World.FindPlayer(self);
                if (me is not { InWorld: true }) return null;
                ArenaDirectory arenas = Of(_context);
                long now = GameClock.TickCount64;
                if (arenas.MatchOf(me) is { } match && match.Standing(me))
                {
                    List<ClientSession> own = match.SideOf(me)!.Where(match.Standing).ToList();
                    List<ClientSession> other = match.OtherSide(me)!.Where(match.Standing).ToList();
                    var picture = new PvpPicture
                    {
                        Mode = match.Sea ? (match.Team ? PvpMode.SeaTeam : PvpMode.SeaSolo) : (match.Team ? PvpMode.Team : PvpMode.Solo),
                        Fighting = now >= match.FightFrom,
                        SecondsLeft = Math.Max(0, (match.EndsAt - now) / 1000.0),
                        AllyLeader = match.SideOf(me)![0].Name,
                        FoeLeader = match.OtherSide(me)![0].Name,
                    };
                    Sides(picture, me, own, other);
                    return picture;
                }
                if (arenas.InRoman(me))
                {
                    List<ClientSession> others = _context.World.Sessions.Where(s => s != me && arenas.InRoman(s)).ToList();
                    var picture = new PvpPicture { Mode = PvpMode.Roman, Fighting = true };
                    picture.Foes.AddRange(others.Select(s => s.Name));
                    picture.Attackers.AddRange(others.Where(s => Aim(s) == me.ObjectId).Select(s => s.Name));
                    picture.FoeHealers.AddRange(others.Where(Healer).Select(s => s.Name));
                    return picture;
                }
                ColonyDirectory colonies = ColonyDirectory.Of(_context);
                if (colonies.ColonyAt(me) is { } colony && colony.Besieger.Length > 0 && colonies.SideOf(me) is { } side)
                {
                    bool attacking = GuildDirectory.Same(side, colony.Besieger);
                    if (!attacking && !GuildDirectory.Same(side, colony.Guild)) return null;
                    string foeSide = attacking ? colony.Guild : colony.Besieger;
                    List<ClientSession> inside = colonies.InColony(colony).Where(s => s.Scene == me.Scene).ToList();
                    List<ClientSession> own = inside.Where(s => s != me && GuildDirectory.Same(colonies.SideOf(s) ?? "", side)).ToList();
                    List<ClientSession> other = inside.Where(s => GuildDirectory.Same(colonies.SideOf(s) ?? "", foeSide)).ToList();
                    var heart = _context.Data.Scenes.SpawnPoint(me.Scene);
                    long unix = GameClock.UnixSeconds;
                    var picture = new PvpPicture
                    {
                        Mode = attacking ? PvpMode.SiegeAttack : PvpMode.SiegeDefend,
                        Fighting = colonies.SiegeRunning(colony),
                        SecondsLeft = Math.Max(0, colony.SiegeEnds - unix),
                        HasObjective = true,
                        ObjectiveX = heart.X,
                        ObjectiveZ = heart.Z,
                        ObjectiveRadius = 25f,
                        AllyLeader = own.FirstOrDefault(Real)?.Name,
                        FoeLeader = other.FirstOrDefault(Real)?.Name,
                    };
                    own.Insert(0, me);
                    Sides(picture, me, own, other);
                    return picture;
                }
                return null;
            }
        }

        /// <summary>Allies, foes, healers, the side's focus, threats to the leader and healers, the bot's attackers.</summary>
        private void Sides(PvpPicture picture, ClientSession me, List<ClientSession> own, List<ClientSession> other)
        {
            picture.Allies.AddRange(own.Where(s => s != me).Select(s => s.Name));
            picture.Foes.AddRange(other.Select(s => s.Name));
            picture.AllyHealers.AddRange(own.Where(s => s != me && Healer(s)).Select(s => s.Name));
            picture.FoeHealers.AddRange(other.Where(Healer).Select(s => s.Name));
            // The side's focus: what its real player attacks (the "team leader target"), else the weakest foe standing.
            ClientSession? lead = own.Where(Real).Select(s => other.FirstOrDefault(o => o.ObjectId == Aim(s))).FirstOrDefault(o => o != null);
            lead ??= other.OrderBy(o => o.AtSea ? o.ShipHull * 100 / Math.Max(1, o.ShipHullMax) : o.Hp * 100 / Math.Max(1, o.MaxHp)).ThenBy(o => o.Name, StringComparer.Ordinal).FirstOrDefault();
            picture.Focus = lead?.Name;
            var guarded = own.Where(s => s.Name == picture.AllyLeader || Healer(s)).Select(s => s.ObjectId).ToHashSet();
            picture.Threats.AddRange(other.Where(o => guarded.Contains(Aim(o))).Select(o => o.Name));
            picture.Attackers.AddRange(other.Where(o => Aim(o) == me.ObjectId).Select(o => o.Name));
        }
    }
}
