using System.Collections.Generic;
using System.Linq;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>The instanced or scheduled PvP activity a bot is in (docs/bots.md "Arena and battleground bots").</summary>
    public enum PvpMode
    {
        None,
        /// <summary>Land Battle Arena 1 against 1 (a queue match or an Honor cup pairing).</summary>
        Solo,
        /// <summary>Land Battle Arena team match (Glory 2v2 / 5v5, team cups).</summary>
        Team,
        /// <summary>Roman Arena: everybody against everybody, most knock-outs wins.</summary>
        Roman,
        /// <summary>Sea Battle Arena 1 against 1.</summary>
        SeaSolo,
        /// <summary>Sea Battle Arena team match.</summary>
        SeaTeam,
        /// <summary>Colony siege, on the besieging guild's side.</summary>
        SiegeAttack,
        /// <summary>Colony siege, on the owning guild's side.</summary>
        SiegeDefend,
    }

    /// <summary>
    /// What a fighter knows about the match it is in: the sides (what the arena windows and the match notices tell a player),
    /// the phase (preparation or fighting), the side's leader and healers, the target the side focuses and the objective of
    /// the mode. Filled by the host (the server's arena directory for in-process bots), refreshed about twice a second.
    /// </summary>
    public sealed class PvpPicture
    {
        public PvpMode Mode { get; set; }
        /// <summary>False during the preparation of a round (nobody can hurt anybody yet) and before a siege begins.</summary>
        public bool Fighting { get; set; }
        /// <summary>Standing team mates (not the bot itself).</summary>
        public List<string> Allies { get; set; } = new List<string>();
        /// <summary>Standing opponents.</summary>
        public List<string> Foes { get; set; } = new List<string>();
        /// <summary>The own side's leader (team captain, party leader) and the other side's.</summary>
        public string? AllyLeader { get; set; }
        public string? FoeLeader { get; set; }
        /// <summary>Fighters able to heal (the Heal stunt): protect the own ones, go for the other side's.</summary>
        public List<string> AllyHealers { get; set; } = new List<string>();
        public List<string> FoeHealers { get; set; } = new List<string>();
        /// <summary>The side's shared target: what the side's real player (the leader of the bots' side) attacks, else the
        /// weakest foe standing. Team bots focus it so the damage is not spread.</summary>
        public string? Focus { get; set; }
        /// <summary>Foes attacking the own side's leader or healer right now (peel them off).</summary>
        public List<string> Threats { get; set; } = new List<string>();
        /// <summary>Foes attacking this bot right now.</summary>
        public List<string> Attackers { get; set; } = new List<string>();
        /// <summary>Objective of the mode (siege: the colony's heart the defenders hold and the besiegers take).</summary>
        public bool HasObjective { get; set; }
        public float ObjectiveX { get; set; }
        public float ObjectiveZ { get; set; }
        public float ObjectiveRadius { get; set; } = 25f;
        /// <summary>Seconds left in the round / siege (0 = unknown).</summary>
        public double SecondsLeft { get; set; }

        public bool Sea => Mode == PvpMode.SeaSolo || Mode == PvpMode.SeaTeam;
        public bool Siege => Mode == PvpMode.SiegeAttack || Mode == PvpMode.SiegeDefend;
        public bool Land => Mode != PvpMode.None && !Sea;

        public bool IsFoe(string name) => Foes.Any(f => string.Equals(f, name, System.StringComparison.OrdinalIgnoreCase));

        public bool IsAlly(string name) => Allies.Any(f => string.Equals(f, name, System.StringComparison.OrdinalIgnoreCase));

        public override string ToString() => $"{Mode}{(Fighting ? "" : " (preparing)")}: {Allies.Count + 1} against {Foes.Count}" + (Focus != null ? $", focus {Focus}" : "");
    }

    /// <summary>Host-side knowledge of PvP activities (BotContext.Memory[<see cref="Pvp.IntelKey"/>]).</summary>
    public interface IPvpIntel
    {
        /// <summary>The bot's current PvP activity, null when it is in none. Called from the bot's loop.</summary>
        PvpPicture? Picture(string self);

        /// <summary>Item keys that restore HP (potions), best first.</summary>
        IReadOnlyList<string> HealItems { get; }

        /// <summary>Item keys that repair a hull at sea, best first.</summary>
        IReadOnlyList<string> RepairItems { get; }
    }

    /// <summary>Access to the host's <see cref="IPvpIntel"/> with a short cache, plus a perception-only fallback.</summary>
    public static class Pvp
    {
        public const string IntelKey = "pvp.intel";
        private const string CacheKey = "pvp.picture";
        private const string CacheAtKey = "pvp.picture.at";

        /// <summary>Seconds a picture is reused before the host is asked again.</summary>
        public const double Refresh = 0.5;

        public static IPvpIntel? Intel(BotContext c) => c.Memory.TryGetValue(IntelKey, out object? value) ? value as IPvpIntel : null;

        /// <summary>
        /// The bot's PvP picture: from the host's intel (cached <see cref="Refresh"/> s), else what perception alone gives (a 1v1
        /// arena opponent from the match notice; in a team match everybody outside the bot's team).
        /// </summary>
        public static PvpPicture? Picture(BotContext c)
        {
            IPvpIntel? intel = Intel(c);
            if (intel != null)
            {
                if (c.Memory.TryGetValue(CacheAtKey, out object? at) && at is double when && c.Time - when < Refresh)
                    return c.Memory.TryGetValue(CacheKey, out object? cached) ? cached as PvpPicture : null;
                PvpPicture? picture = intel.Picture(c.See.Name);
                c.Memory[CacheAtKey] = c.Time;
                if (picture == null) c.Memory.Remove(CacheKey);
                else c.Memory[CacheKey] = picture;
                return picture;
            }
            if (!c.See.InArenaMatch) return null;
            var guess = new PvpPicture { Mode = c.See.AtSea ? PvpMode.SeaSolo : PvpMode.Solo, Fighting = true };
            if (c.See.ArenaOpponent != null) guess.Foes.Add(c.See.ArenaOpponent);
            else
            {
                IReadOnlyList<string> team = c.See.TeamMembers;
                guess.Mode = c.See.AtSea ? PvpMode.SeaTeam : PvpMode.Team;
                guess.Allies.AddRange(team.Where(m => !string.Equals(m, c.See.Name, System.StringComparison.OrdinalIgnoreCase)));
                IEnumerable<string> others = (c.See.AtSea ? c.See.PlayerShips : c.See.Players).Where(p => p.Id != c.Self.Id).Select(p => p.Name);
                guess.Foes.AddRange(others.Where(n => !team.Contains(n)));
                guess.AllyLeader = c.See.TeamLeader;
            }
            return guess;
        }
    }
}
