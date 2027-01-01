using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>What a special skill (stunt) is for, in the rotation.</summary>
    public enum StuntRole
    {
        /// <summary>One blow with a debuff (Stab, Power Slash, Thunder Hack, Wounding Shot).</summary>
        Strike,
        /// <summary>A state on oneself for a while (Launch Stab, Fury Slash, Defensive Stance).</summary>
        Stance,
        /// <summary>The weapon's 200 SP termination (Sword Dance, Soul of Sabre, Rage of God, Kiss of the Holy Gun).</summary>
        Ultimate,
        /// <summary>Cheap and quick: Sniping (30 SP, 6 s).</summary>
        Filler,
        /// <summary>Hammer: a chance to stun the target.</summary>
        Stun,
        /// <summary>Every enemy around (Tornado Slash, a route active).</summary>
        Area,
        Ram,
        Grapple,
        /// <summary>Combat repairing: hull mended under way.</summary>
        Repair,
        /// <summary>Alert: harder broadsides, less hull damage taken, lowest speed.</summary>
        Guard,
        /// <summary>Pursuit: faster after the sea target.</summary>
        Pursuit,
        /// <summary>Full Speed: run (sails below 60 %).</summary>
        Sprint,
    }

    /// <summary>A stunt as the bot knows it: the numbers of docs/special-skills.md (SP from the 0.70 Suspend.ini texts
    /// [client], cooldowns the server's [server]).</summary>
    public sealed class StuntInfo
    {
        public StuntInfo(string key, StuntRole role, int sp, double cooldown, string weapon = "", bool sea = false, bool offshoreOnly = false,
            double seconds = 0, bool breaksOnMove = false)
        {
            Key = key;
            Role = role;
            Sp = sp;
            Cooldown = cooldown;
            Weapon = weapon;
            Sea = sea;
            OffshoreOnly = offshoreOnly;
            Seconds = seconds;
            BreaksOnMove = breaksOnMove;
        }

        public string Key { get; }
        public StuntRole Role { get; }
        public int Sp { get; }
        public double Cooldown { get; }
        /// <summary>Fighting skill the weapon in hand must give ("" = any).</summary>
        public string Weapon { get; }
        public bool Sea { get; }
        /// <summary>Usable offshore only, not on the high sea (the voyage stunts, Combat repairing).</summary>
        public bool OffshoreOnly { get; }
        /// <summary>How long a stance lasts (0 = instant).</summary>
        public double Seconds { get; }
        /// <summary>Moving ends it (Defensive Stance, Kiss of the Holy Gun).</summary>
        public bool BreaksOnMove { get; }
    }

    /// <summary>What the caller knows about a land fight; built by the behaviours (PvE: <see cref="BotCombatSkills.Pve"/>,
    /// PvP: <see cref="BotCombatSkills.PvpFight"/>).</summary>
    public sealed class FightPicture
    {
        public Entity? Target { get; set; }
        /// <summary>The target is a player (duel, arena, siege, PK).</summary>
        public bool Pvp { get; set; }
        /// <summary>The target can heal (holds the heal stunt): interrupt it.</summary>
        public bool TargetHeals { get; set; }
        /// <summary>The bot is opening the range (a gunner kiting).</summary>
        public bool Kiting { get; set; }
        /// <summary>Enemies within reach of an area stunt (6 m), the target included.</summary>
        public int EnemiesClose { get; set; }
        /// <summary>A long fight ahead: a boss, a monster at the top of the bot's range, several at once, any player.</summary>
        public bool Tough { get; set; }
        /// <summary>Not worth SP: a monster far below the bot, or one that is nearly dead.</summary>
        public bool Trivial { get; set; }
        /// <summary>Potions allowed (not in a friendly spar).</summary>
        public bool Potions { get; set; } = true;
    }

    /// <summary>What the caller knows about a sea fight.</summary>
    public sealed class SeaPicture
    {
        public Entity? Target { get; set; }
        public bool Pvp { get; set; }
        /// <summary>The bot is breaking off (running for port or opening the range).</summary>
        public bool Retreating { get; set; }
        /// <summary>Breaking off to a place behind the party's captain, not running from the field: no Full Speed.</summary>
        public bool InFormation { get; set; }
        /// <summary>The target is pulling away (distance growing outside the guns' range).</summary>
        public bool TargetFleeing { get; set; }
        /// <summary>The bot means to board (grapple) this target: shoot the crew down first.</summary>
        public bool Boarding { get; set; }
        /// <summary>The guns' range as the behaviour has learnt it.</summary>
        public float Range { get; set; } = 40f;
        /// <summary>The bot has already fired at (selected) the target, so the server knows the sea target.</summary>
        public bool Aimed { get; set; }
        /// <summary>Pick the cannonball for the target (off for a player's own autopilot, whose ammunition is the player's choice).</summary>
        public bool Ammunition { get; set; } = true;
        /// <summary>The ship the bot is running from (SeaEvadeBehaviour): a mine goes into its path.</summary>
        public Entity? Pursuer { get; set; }
        /// <summary>Lay mines from the mine cell (off for a player's own autopilot).</summary>
        public bool Mines { get; set; } = true;
    }

    /// <summary>
    /// Shared use of special skills (stunts), potions and cannonballs for every bot: population bots (GrindBehaviour,
    /// DefendBehaviour, PartyFollow, PirateBehaviour), the arena / siege PvP behaviours, the autopilot, ephemeral crowd bots.
    /// Everything goes through the protocol a player's client uses ("UseUniqueSkill row", "Select" on the bag or the
    /// ammunition view), so clips, effects, SP, cooldowns and floaters are the server's.
    /// <para>
    /// Rules (docs/bots.md "Special skills"): only stunts the UniqueSkill table holds (learned, with their level), only those
    /// the weapon in hand allows; exact cooldowns from the server's "UniqueSkillReload key ms" script, refusals from its
    /// system lines back the stunt off. SP is budgeted: an ultimate is saved for, Hammer is kept in reserve in PvP, and
    /// stunts are not spent on trivial or nearly dead monsters. One stunt at most every <see cref="Gap"/> seconds (the clip).
    /// </para>
    /// </summary>
    public static class BotCombatSkills
    {
        /// <summary>Seconds between two stunts (a stunt clip plays about a second and a half).</summary>
        public const double Gap = 1.6;

        /// <summary>Seconds between two potions of any kind (the server cools each article down as well).</summary>
        public const double PotionGap = 3;

        /// <summary>Reach of an area stunt (ClientSession.TornadoRadius) [server].</summary>
        public const float AreaReach = 6f;

        /// <summary>Server SkillReach: a strike stunt finds a target this far away [server].</summary>
        public const float StuntReach = 12f;

        /// <summary>Ramming reaches 18, grappling 25 (PvpRules RamReach / GrappleReach) [server]; the bot asks a little closer.</summary>
        public const float RamReach = 16f, GrappleReach = 22f;

        /// <summary>A boarding fight lasts this long after the grappling hooks fly (ClientSession.BoardingFightSeconds) [server].</summary>
        public const double BoardingFightSeconds = 30;

        private static readonly StuntInfo[] Catalog =
        {
            new StuntInfo("US_SWORD1", StuntRole.Strike, 100, 30, "SKILL_SWORD", seconds: 20),
            new StuntInfo("US_SWORD3", StuntRole.Stance, 100, 30, "SKILL_SWORD", seconds: 20),
            new StuntInfo("US_SWORD4", StuntRole.Ultimate, 200, 120, "SKILL_SWORD"),
            new StuntInfo("US_FALCHION1", StuntRole.Strike, 100, 30, "SKILL_FALCHION", seconds: 20),
            new StuntInfo("US_FALCHION3", StuntRole.Stance, 100, 30, "SKILL_FALCHION", seconds: 20),
            new StuntInfo("US_FALCHION4", StuntRole.Ultimate, 200, 120, "SKILL_FALCHION", seconds: 20),
            new StuntInfo("US_AXE1", StuntRole.Strike, 100, 30, "SKILL_AXE", seconds: 20),
            new StuntInfo("US_AXE3", StuntRole.Stance, 100, 30, "SKILL_AXE", seconds: 20, breaksOnMove: true),
            new StuntInfo("US_AXE4", StuntRole.Ultimate, 200, 120, "SKILL_AXE"),
            new StuntInfo("US_SHOT1", StuntRole.Strike, 100, 30, "SKILL_SHOT", seconds: 3),
            new StuntInfo("US_SHOT3", StuntRole.Filler, 30, 6, "SKILL_SHOT"),
            new StuntInfo("US_SHOT4", StuntRole.Ultimate, 200, 120, "SKILL_SHOT", seconds: 30, breaksOnMove: true),
            new StuntInfo("US_FOUNDRY4", StuntRole.Stun, 100, 180),
            // Tornado Slash: a route active (Systems070 work stunt XFZ), close-combat weapons only, every enemy within 6 m;
            // 0.70 tree text "uses up 200 SP and takes 3 minutes to cool down" [client].
            new StuntInfo("WORK_USKILL_XFZ", StuntRole.Area, 200, 180),
            new StuntInfo("US_BUMP", StuntRole.Ram, 100, 20, sea: true),
            new StuntInfo("US_HOOK", StuntRole.Grapple, 100, 20, sea: true),
            new StuntInfo("US_SHIPBUILDING3", StuntRole.Repair, 100, 300, sea: true, offshoreOnly: true, seconds: 20),
            // Urgent Repair: only in a boarding fight (the server's 30 s after grappling hooks fly), 5 %+ hull a second for 10 s
            new StuntInfo("US_SHIPBUILDING4", StuntRole.Repair, 100, 900, sea: true, seconds: 10),
            new StuntInfo("US_ATTACK", StuntRole.Guard, 100, 120, sea: true, offshoreOnly: true, seconds: 30),
            new StuntInfo("US_CHASE", StuntRole.Pursuit, 100, 120, sea: true, offshoreOnly: true, seconds: 10),
            new StuntInfo("US_SPEEDUP", StuntRole.Sprint, 100, 120, sea: true, offshoreOnly: true, seconds: 10),
            // sea route actives (0.70 route trees; server ClientSession.SeaRouteStunts.cs, sea stunts audit 2026-12-17)
            new StuntInfo("WORK_USKILL_TB", StuntRole.Guard, 300, 600, sea: true, seconds: 15),
            new StuntInfo("WORK_USKILL_JD", StuntRole.Guard, 100, 180, sea: true, seconds: 30),
            new StuntInfo("WORK_USKILL_PS", StuntRole.Guard, 100, 180, sea: true, seconds: 30),
            new StuntInfo("WORK_USKILL_XLPJ", StuntRole.Guard, 300, 600, sea: true),
        };

        /// <summary>The stunts the bots know how to use (docs/special-skills.md; the ones still without an effect are left out).</summary>
        public static IReadOnlyList<StuntInfo> Known => Catalog;

        public static StuntInfo? Info(string key) => Catalog.FirstOrDefault(s => s.Key == key);

        // ------------------------------------------------------------------ per-bot state

        /// <summary>What one bot remembers about its stunts (BotContext.Memory["combat.skills"]).</summary>
        public sealed class State
        {
            internal readonly Dictionary<string, double> ReadyAt = new Dictionary<string, double>(StringComparer.Ordinal);
            internal readonly Dictionary<string, double> ActiveUntil = new Dictionary<string, double>(StringComparer.Ordinal);
            /// <summary>Target id -> time its debuff strike lands (Stab / Power Slash / Thunder Hack last 20 s).</summary>
            internal readonly Dictionary<int, double> Debuffed = new Dictionary<int, double>();
            internal double NextAny;
            /// <summary>The off-hand pistol's blow counter as last seen, and when it changed: the pistol is empty from then on.</summary>
            internal int OffHandBlow;
            internal double OffHandShotAt = double.MinValue;
            internal double NextPotion;
            internal double NextAmmo;
            internal double NextMine;
            /// <summary>The server refused the bot's mines for its ship (not a merchant ship of the mine's level): no more tries.</summary>
            internal double NoMinesUntil;
            internal int MineTarget;
            internal (float X, float Z) MineTargetSeen;
            internal double MineTargetSeenAt;
            /// <summary>Mines laid (tests and the status line).</summary>
            public int MinesLaid { get; internal set; }
            /// <summary>When grappling hooks last flew between the bot's ship and another (its own boarding or one against it):
            /// the boarding fight in which Urgent Repair works.</summary>
            internal double BoardedAt = double.MinValue;
            /// <summary>After a lost deck fight (the ship counts as sunk, docs/research/boarding.md) the bot sinks its targets
            /// with the guns for a while instead of boarding them again: a novice lost every boarding of 766's Peg Legs.</summary>
            internal double NoBoardingUntil;
            /// <summary>The captain's deck strength (level, attack, crew room) when he last lost a deck fight: he boards again
            /// only once it has changed, not unchanged into the same defeat (766's Peg Legs beat a bare-handed novice every time;
            /// docs/research/boarding.md). Empty: no deck fight lost.</summary>
            internal string LostBoardingAs = "";
            internal string? Pending;
            internal double PendingAt;
            /// <summary>Target marked debuffed by the strike about to be used (Mark), then by the pending one (Use): a refused
            /// strike never landed, so its mark goes again (OnSystem).</summary>
            internal int MarkedNow;
            internal int PendingMark;

            /// <summary>Uses per stunt key, potions per article, refusals: for hosts, tests and the status line.</summary>
            public Dictionary<string, int> Used { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
            public Dictionary<string, int> Potions { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
            public int HpPotions { get; internal set; }
            public int SpPotions { get; internal set; }
            /// <summary>Stunts the server refused (SP, cooldown, weapon, reach...): the rotation should keep this low.</summary>
            public int Refused { get; internal set; }
            public string LastRefusal { get; internal set; } = "";
            /// <summary>Refusals for want of SP: the budget should keep this at 0.</summary>
            public int SpRefusals { get; internal set; }
            /// <summary>Times a stunt was held back on a trivial or nearly dead monster.</summary>
            public int Spared { get; internal set; }
            /// <summary>Times an area stunt was used with two or more enemies close.</summary>
            public int AreaUses { get; internal set; }
            public int AmmoSwitches { get; internal set; }
            public string Ammo { get; internal set; } = "";
            /// <summary>The last stunt used.</summary>
            public string LastStunt { get; internal set; } = "";

            public int Uses(string key) => Used.TryGetValue(key, out int n) ? n : 0;

            public int Total => Used.Values.Sum();

            public override string ToString()
                => $"stunts {string.Join(", ", Used.OrderBy(p => p.Key).Select(p => p.Key + "x" + p.Value))}; potions HP {HpPotions} SP {SpPotions}; " +
                   $"refused {Refused}{(LastRefusal.Length > 0 ? " (" + LastRefusal + ")" : "")}; spared {Spared}; area {AreaUses}; ammo {Ammo} ({AmmoSwitches} switches)";
        }

        private const string StateKey = "combat.skills";

        public static State Of(BotContext c)
        {
            if (c.Memory.TryGetValue(StateKey, out object? value) && value is State state) return state;
            state = new State();
            c.Memory[StateKey] = state;
            State s = state;
            c.Client.ScriptReceived += message => OnScript(c, s, message.Text);
            c.Client.SystemMessageReceived += message => OnSystem(c, s, c.Client.Notice(message.Text));
            return state;
        }

        /// <summary>"UniqueSkillReload key ms": the server's own cooldown of the stunt just used.</summary>
        private static void OnScript(BotContext c, State s, string text)
        {
            if (!text.StartsWith("UniqueSkillReload ", StringComparison.Ordinal)) return;
            string[] parts = text.Split(' ');
            if (parts.Length < 3 || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double ms)) return;
            s.ReadyAt[parts[1]] = c.Time + ms / 1000.0;
            if (s.Pending == parts[1]) { s.Pending = null; s.PendingMark = 0; }
        }

        /// <summary>The server's refusals: back the stunt off (a cooldown it names, SP, the weapon, a missing ram or hook).</summary>
        private static void OnSystem(BotContext c, State s, string text)
        {
            // the server's boarding lines: "Grappling hooks fly: you board the ...", "... boards your ship!", "Pirates of the ... board your ship!"
            if (text.Contains("you board the") || text.Contains("boards your ship") || text.Contains("board your ship")) s.BoardedAt = c.Time;
            if (text.Contains("Your ship is sunk: you are taken back to port"))
            {
                s.NoBoardingUntil = c.Time + 1800;
                s.LostBoardingAs = DeckStrength(c);
            }
            string? key = s.Pending;
            if (key == null || c.Time - s.PendingAt > 3) return;
            double backoff;
            if (text.StartsWith("That special skill is ready again in ", StringComparison.Ordinal))
            {
                string number = new string(text.Substring(37).TakeWhile(char.IsDigit).ToArray());
                backoff = double.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out double seconds) ? seconds : 10;
            }
            else if (text.StartsWith("That special skill needs ", StringComparison.Ordinal))
            {
                backoff = 8;
                s.SpRefusals++;
            }
            else if (text.Contains("not holding the weapon") || text.Contains("can only be used")) backoff = 60;
            else if (text.Contains("no ram fitted") || text.Contains("no grappling hook") || text.Contains("passive") || text.Contains("no effect")) backoff = 900;
            else if (text.Contains("no enemy within reach") || text.Contains("needs a target") || text.Contains("too far away") || text.Contains("cannot reach")
                     || text.Contains("needs no repair") || text.Contains("does not need any repair") || text.Contains("Durability is lower") || text.Contains("must not move") || text.Contains("healthy sailors")
                     || text.Contains("You are stunned") || text.Contains("silenced"))
                backoff = 4;
            else return;
            s.ReadyAt[key] = Math.Max(s.ReadyAt.TryGetValue(key, out double at) ? at : 0, c.Time + backoff);
            // the refused strike did not land: no debuff on the target (an opener refused while stunned is tried again once
            // the stun is over, not 18 s later)
            if (s.PendingMark != 0) s.Debuffed.Remove(s.PendingMark);
            s.PendingMark = 0;
            s.Refused++;
            s.LastRefusal = key + ": " + text;
            s.Pending = null;
            c.Log($"stunt {key} refused: {text}");
        }

        // ------------------------------------------------------------------ what the bot has

        /// <summary>The fighting skill of the weapon in hand, from the ActionSet the server shows (0 hands, 1 axe, 2 falchion,
        /// 4 sword, 5 pistol, 6 long gun; ActGroup.ini) [client].</summary>
        public static string Weapon(BotContext c) => c.Self.Int("ActionSet") switch
        {
            1 => "SKILL_AXE",
            8 => "SKILL_AXE", // held in one hand
            2 => "SKILL_FALCHION",
            4 => "SKILL_SWORD",
            5 => "SKILL_SHOT",
            6 => "SKILL_SHOT",
            _ => "SKILL_HAND",
        };

        public static bool Gun(BotContext c) => Weapon(c) == "SKILL_SHOT";

        /// <summary>Reach of the pistol in the off hand (server Combat.OffHandReach 6), a little inside it.</summary>
        public const float OffHandReach = 5.5f;

        /// <summary>A Shooting special skill from the off hand starts the pistol's reload again (14 s): it costs least right after a shot.</summary>
        public const double OffHandWindow = 4;

        public static int Sp(BotContext c) => c.Self.Int("SP");

        public static int MaxSp(BotContext c) => Math.Max(1, c.Self.Int("MaxSP", 100));

        /// <summary>Row of a learned stunt in the UniqueSkill table (the row the server's UseUniqueSkill takes), -1 when not learned.</summary>
        public static int Row(BotContext c, string key)
        {
            ClientTable? table = c.World.Table("UniqueSkill");
            if (table == null) return -1;
            for (int row = 0; row < table.Rows.Count; row++)
                if (table.Rows[row].Length > 0 && string.Equals(Convert.ToString(table.Rows[row][0], CultureInfo.InvariantCulture), key, StringComparison.Ordinal))
                    return row;
            return -1;
        }

        /// <summary>Level of a learned stunt (0 = not learned).</summary>
        public static int Level(BotContext c, string key)
        {
            ClientTable? table = c.World.Table("UniqueSkill");
            int row = Row(c, key);
            if (table == null || row < 0 || table.Rows[row].Length < 2) return 0;
            return Convert.ToInt32(table.Rows[row][1], CultureInfo.InvariantCulture);
        }

        public static bool Learned(BotContext c, string key) => Row(c, key) >= 0;

        /// <summary>The weapon's stunt of a role (US_SWORD1 / 3 / 4 ...), null when the weapon has none (bare hands).</summary>
        public static string? WeaponStunt(BotContext c, StuntRole role)
        {
            string weapon = Weapon(c);
            return Catalog.Where(s => s.Weapon == weapon && s.Role == role).Select(s => s.Key).FirstOrDefault();
        }

        /// <summary>A stance of the bot running now: the server's state property where it is shown, else the bot's own clock.</summary>
        public static bool Active(BotContext c, string key)
        {
            State s = Of(c);
            if (!s.ActiveUntil.TryGetValue(key, out double until) || c.Time >= until) return false;
            string? property = key switch
            {
                "US_SWORD3" => "IsUSSword3", "US_FALCHION3" => "IsUSFalchion3", "US_FALCHION4" => "IsUSFalchion4",
                "US_AXE3" => "IsUSAxe3", "US_SHOT4" => "IsUSShot4", _ => null,
            };
            // a stance the server has ended (moving ends Defensive Stance and Holy Gun) shows 0
            return property == null || !c.Self.Properties.ContainsKey(property) || c.Self.Int(property) != 0;
        }

        /// <summary>Learned, ready (own clock and the server's cooldown), affordable, the right weapon and place.</summary>
        public static bool Ready(BotContext c, string key, int spReserve = 0)
        {
            StuntInfo? info = Info(key);
            if (info == null || Row(c, key) < 0) return false;
            State s = Of(c);
            if (s.ReadyAt.TryGetValue(key, out double at) && c.Time < at) return false;
            if (info.Sea != c.See.AtSea) return false;
            if (info.OffshoreOnly && c.See.SceneKind == SceneKind.Ocean) return false;
            if (info.Weapon.Length > 0 && info.Weapon != Weapon(c) && !(info.Weapon == "SKILL_SHOT" && Gear.OffHandPistol(c) != null) && info.Weapon != Gear.OffHandBladeSkill(c)) return false;
            if (info.Role == StuntRole.Area && (Gun(c) || Weapon(c) == "SKILL_HAND")) return false;
            // a captain's Medic keeps his next healing; below that he strikes and shoots as usual, without special skills
            return Sp(c) - spReserve - (info.Sea ? 0 : c.See.HealReserve) >= info.Sp;
        }

        /// <summary>Uses a stunt now (UseUniqueSkill row): the server plays its clip, takes the SP and starts the cooldown.</summary>
        public static bool Use(BotContext c, string key, string why = "")
        {
            int row = Row(c, key);
            if (row < 0) return false;
            State s = Of(c);
            StuntInfo? info = Info(key);
            c.Client.UseSkill(row);
            c.Stats.StuntsUsed++;
            s.Used[key] = s.Uses(key) + 1;
            s.Pending = key;
            s.PendingAt = c.Time;
            s.PendingMark = s.MarkedNow;
            s.MarkedNow = 0;
            s.NextAny = c.Time + Gap;
            // the server's UniqueSkillReload replaces this with its own number
            s.ReadyAt[key] = c.Time + Math.Max(2, info?.Cooldown ?? 10);
            if (info != null && info.Seconds > 0) s.ActiveUntil[key] = c.Time + info.Seconds;
            s.LastStunt = key;
            c.Log($"stunt {key}{(why.Length > 0 ? " (" + why + ")" : "")}, SP {Sp(c)}/{MaxSp(c)}");
            return true;
        }

        // ------------------------------------------------------------------ land

        /// <summary>Monsters within reach of an area stunt around the bot (the bot's target included).</summary>
        public static int EnemiesAround(BotContext c, float radius = AreaReach)
            => c.See.Monsters.Count(m => m.Int("HP", 1) > 0 && c.See.DistanceTo(m) <= radius);

        /// <summary>The PvE picture of a fight with a monster (or a player, when the target is one).</summary>
        public static FightPicture Pve(BotContext c, Entity target)
        {
            bool player = c.See.Players.Any(p => p.Id == target.Id);
            if (player) return PvpFight(c, target);
            int level = target.Int("Level");
            int max = Fighting.MaxMonsterLevel(c);
            int close = EnemiesAround(c);
            int ratio = target.Int("RatioHP", 100);
            AtlasMonster? known = c.Atlas.Monsters.FirstOrDefault(m => m.Id == target.Id);
            bool boss = known != null && known.Hp >= 2000 || target.Name.IndexOf("Boss", StringComparison.OrdinalIgnoreCase) >= 0;
            // blows still needed: the atlas HP left over a blow of about 0.6 AT (A^2 / (A + D + 9) with a defence near half the
            // attack) [estimate]; unknown monsters count by level
            double blow = Math.Max(1.0, Math.Max(1, c.Self.Int("AT", 10)) * 0.6);
            double blowsLeft = known != null && known.Hp > 0 ? known.Hp * ratio / 100.0 / blow : level >= max - 2 ? 10 : 4;
            return new FightPicture
            {
                Target = target,
                EnemiesClose = close,
                // a long fight: many blows left, the top of the bot's range, a boss, or more than one at once
                Tough = boss || close >= 2 || blowsLeft >= 8 || level >= max - 2 && blowsLeft >= 4,
                // a plain swing or two does it: nearly dead, far below the bot, or a weakling
                Trivial = !boss && close < 2 && (ratio <= 25 || level <= max - 8 || blowsLeft <= 2.5),
            };
        }

        /// <summary>The PvP picture of a fight with a player.</summary>
        public static FightPicture PvpFight(BotContext c, Entity target, bool heals = false, bool kiting = false, bool potions = true)
            => new FightPicture
            {
                Target = target,
                Pvp = true,
                TargetHeals = heals,
                Kiting = kiting,
                EnemiesClose = c.See.Players.Count(p => p.Id != c.Self.Id && c.See.DistanceTo(p) <= AreaReach),
                Tough = true,
                Potions = potions,
            };

        /// <summary>
        /// One step of the land rotation: at most one stunt, when the target is in reach. Order: survive (Defensive Stance,
        /// Hammer on what hurts), interrupt a healer (Hammer), area stunts with several enemies close, the PvP burst on a low
        /// target, then the weapon's rotation (opener debuff, stance before the termination, the termination on a long fight,
        /// Sniping as the gunner's filler). Returns true when a stunt was used.
        /// </summary>
        public static bool Fight(BotContext c, FightPicture f)
        {
            if (!c.See.OnLand || f.Target == null) return false;
            State s = Of(c);
            if (c.Self.Int("OffHandBlow") is int blows && blows != s.OffHandBlow) (s.OffHandBlow, s.OffHandShotAt) = (blows, c.Time);
            if (c.Time < s.NextAny) return false;
            Entity target = f.Target;
            if (target.Int("Dead") != 0) return false;
            string weapon = Weapon(c);
            bool gun = weapon == "SKILL_SHOT";
            float distance = c.See.DistanceTo(target);
            float reach = gun ? Math.Min(StuntReach - 1, Fighting.ShotReach + 2) : Fighting.Reach + 1.5f;
            if (distance > reach) return false;
            int ratio = target.Int("RatioHP", 100);
            double hp = c.See.HpRatio;
            bool standing = !c.See.IsMoving && !f.Kiting;
            string? strike = WeaponStunt(c, StuntRole.Strike);
            string? stance = WeaponStunt(c, StuntRole.Stance);
            string? ultimate = WeaponStunt(c, StuntRole.Ultimate);
            int reserve = Reserve(c, f, ultimate);

            // 1. survive: dig in with the axe, stun what is hitting us
            if (hp < 0.4 && weapon == "SKILL_AXE" && standing && !Active(c, "US_AXE3") && Ready(c, "US_AXE3")) return Use(c, "US_AXE3", "low HP, standing");
            if (hp < 0.4 && f.Tough && Ready(c, "US_FOUNDRY4")) return Use(c, "US_FOUNDRY4", "low HP: stun");

            // 2. interrupt: Hammer on a healer (players) or a boss (monsters), before the heal / the big blow lands
            if (f.TargetHeals && Ready(c, "US_FOUNDRY4")) return Use(c, "US_FOUNDRY4", "interrupt the healer");

            // 3. several enemies close: area stunts and the stances that pay off against many
            if (f.EnemiesClose >= 2 && !f.Pvp)
            {
                if (Ready(c, "WORK_USKILL_XFZ")) { s.AreaUses++; return Use(c, "WORK_USKILL_XFZ", $"{f.EnemiesClose} enemies close"); }
                if (weapon == "SKILL_FALCHION" && f.EnemiesClose >= 3 && !Active(c, "US_FALCHION4") && Ready(c, "US_FALCHION4"))
                { s.AreaUses++; return Use(c, "US_FALCHION4", "retaliate against the crowd"); }
                if (weapon == "SKILL_AXE" && standing && !Active(c, "US_AXE3") && Ready(c, "US_AXE3", reserve))
                { s.AreaUses++; return Use(c, "US_AXE3", $"{f.EnemiesClose} on me"); }
            }

            // 4. nothing for a trivial or nearly dead monster
            if (f.Trivial)
            {
                s.Spared++;
                s.NextAny = c.Time + Gap;
                return false;
            }

            // 5. PvP burst: a low target goes down now (the reserve is for this)
            if (f.Pvp && ratio <= 35)
            {
                if (ultimate != null && ultimate != "US_FALCHION4" && ultimate != "US_SHOT4" && Ready(c, ultimate)) return Use(c, ultimate, $"burst at {ratio} %");
                if (gun && Ready(c, "US_SHOT3")) return Use(c, "US_SHOT3", $"burst at {ratio} %");
                if (strike != null && Ready(c, strike)) return Use(c, strike, $"burst at {ratio} %");
            }

            // 6. gunner: Wounding Shot holds a foe closing in while kiting; Sniping is the cheap filler
            if (gun)
            {
                if (f.Kiting && distance < 6f && Ready(c, "US_SHOT1", reserve)) return Use(c, "US_SHOT1", "hold the foe off");
                if (f.Tough && standing && ratio >= 50 && !Active(c, "US_SHOT4") && Ready(c, "US_SHOT4", reserve)) return Use(c, "US_SHOT4", "steady aim for a long fight");
                if (f.Tough && ratio >= 60 && !Debuffed(c, s, target) && Ready(c, "US_SHOT1", reserve + 30)) { Mark(c, s, target); return Use(c, "US_SHOT1", "opener"); }
                // beside the main pistol a blade in the off hand strikes in reach only
                string left = Gear.OffHandBladeSkill(c);
                if (f.Tough && left.Length > 0 && distance <= Fighting.Reach + 1.5f && ratio > 20 && Ready(c, $"US_{left["SKILL_".Length..]}1", reserve)) return Use(c, $"US_{left["SKILL_".Length..]}1", "off hand");
                if (ratio > 20 && Ready(c, "US_SHOT3", reserve)) return Use(c, "US_SHOT3", "filler");
                return false;
            }

            if (!f.Tough) return false;

            // a pistol in the off hand has just fired: Wounding Shot and Sniping while it is empty anyway
            if (distance <= OffHandReach && ratio > 20 && c.Time - s.OffHandShotAt < OffHandWindow)
            {
                if (f.Pvp && Ready(c, "US_SHOT1", reserve + 30)) return Use(c, "US_SHOT1", "off hand: hold the foe");
                if (Ready(c, "US_SHOT3", reserve)) return Use(c, "US_SHOT3", "off hand");
            }

            // a blade of another kind in the off hand brings its own strike
            string second = Gear.OffHandBladeSkill(c);
            if (second.Length > 0 && second != weapon && ratio > 20 && Ready(c, $"US_{second["SKILL_".Length..]}1", reserve)) return Use(c, $"US_{second["SKILL_".Length..]}1", "off hand");

            // 7. opener: the debuff strike on a fresh tough target (it lasts 20 s; renewed when it has run out)
            bool canUlt = ultimate != null && Row(c, ultimate) >= 0 && MaxSp(c) >= 200;
            if (strike != null && !Debuffed(c, s, target) && ratio >= 40 && Ready(c, strike, reserve)) { Mark(c, s, target); return Use(c, strike, "opener"); }

            // 8. the stance: Launch Stab only right before Sword Dance (it slows the swings but lifts the dance's blows);
            //    Fury Slash on a long fight; Defensive Stance when standing in melee and hurt
            if (weapon == "SKILL_SWORD" && stance != null && canUlt && Ready(c, "US_SWORD4") && Sp(c) >= 300 && !Active(c, stance) && Ready(c, stance))
                return Use(c, stance, "before the dance");
            if (weapon == "SKILL_FALCHION" && stance != null && ratio >= 40 && !Active(c, stance) && Ready(c, stance, reserve)) return Use(c, stance, "long fight");
            if (weapon == "SKILL_AXE" && stance != null && standing && hp < 0.7 && !Active(c, stance) && Ready(c, stance, reserve)) return Use(c, stance, "standing in melee");

            // 9. the termination on a target with plenty of HP left (in PvE a monster near death is not worth 200 SP)
            if (canUlt && ultimate != null && ratio >= (f.Pvp ? 0 : 35) && Ready(c, ultimate))
            {
                if (ultimate == "US_FALCHION4" && !Active(c, ultimate)) return Use(c, ultimate, "termination");
                if (ultimate != "US_FALCHION4") return Use(c, ultimate, "termination");
            }
            return false;
        }

        /// <summary>SP the rotation keeps back: Hammer in PvP (an interrupt when a healer shows), the termination on a long fight
        /// while it is coming off cooldown, Combat repairing at sea.</summary>
        private static int Reserve(BotContext c, FightPicture f, string? ultimate)
        {
            State s = Of(c);
            int reserve = 0;
            if (f.Pvp && Row(c, "US_FOUNDRY4") >= 0 && !(s.ReadyAt.TryGetValue("US_FOUNDRY4", out double hammer) && hammer - c.Time > 20)) reserve = 100;
            if (f.Tough && ultimate != null && Row(c, ultimate) >= 0 && MaxSp(c) >= 200)
            {
                double wait = s.ReadyAt.TryGetValue(ultimate, out double at) ? at - c.Time : 0;
                if (wait < 25) reserve = Math.Max(reserve, 200);
            }
            return reserve;
        }

        private static bool Debuffed(BotContext c, State s, Entity target) => s.Debuffed.TryGetValue(target.Id, out double until) && until > c.Time;

        private static void Mark(BotContext c, State s, Entity target)
        {
            s.Debuffed[target.Id] = c.Time + 18;
            s.MarkedNow = target.Id;
            if (s.Debuffed.Count > 64)
                foreach (int old in s.Debuffed.Where(p => p.Value < c.Time).Select(p => p.Key).ToList()) s.Debuffed.Remove(old);
        }

        // ------------------------------------------------------------------ potions

        /// <summary>
        /// Potions in a fight: an HP potion below the line (55 % in PvP, 45 % in PvE; at once below 30 %), the smallest that
        /// covers most of what is missing, instant ones only in an emergency, never while a lasting one still runs (the
        /// HealCondition state); an SP potion on a tough fight when the SP will not pay for the next stunt. Medicine works
        /// through them (its levels make lasting potions stronger on the server). One potion every <see cref="PotionGap"/> s.
        /// </summary>
        public static bool Sustain(BotContext c, bool fighting, bool pvp = false, bool tough = true, bool hpPotions = true)
        {
            if (!c.See.OnLand) return false;
            State s = Of(c);
            if (c.Time < s.NextPotion) return false;
            double hp = c.See.HpRatio;
            bool emergency = hp < 0.3;
            double line = !fighting ? 0.35 : pvp ? 0.55 : 0.45;
            bool healing = c.Self.Int("HealCondition") != 0;
            if (hpPotions && hp < line && (!healing || emergency))
            {
                int missing = Math.Max(1, c.See.MaxHp - c.See.Hp);
                ItemSlot? pick = c.See.Bag.Where(slot => slot.Amount > 0 && c.Atlas.HealOf(slot.Name) > 0)
                    .Where(slot => emergency || !c.Atlas.IsInstant(slot.Name))
                    .OrderBy(slot => c.Atlas.HealOf(slot.Name) >= missing * 0.6 ? 0 : 1)
                    .ThenBy(slot => c.Atlas.HealOf(slot.Name) >= missing * 0.6 ? c.Atlas.HealOf(slot.Name) : -c.Atlas.HealOf(slot.Name))
                    .FirstOrDefault()
                    ?? (emergency ? null : c.See.Bag.Where(slot => slot.Amount > 0 && c.Atlas.HealOf(slot.Name) > 0).OrderByDescending(slot => c.Atlas.HealOf(slot.Name)).FirstOrDefault());
                if (pick != null) return Drink(c, s, pick, hp: true);
            }
            if (fighting && tough && c.Self.Int("FreshCondition") == 0)
            {
                int cheapest = CheapestStunt(c);
                if (cheapest > 0 && Sp(c) < cheapest && MaxSp(c) >= cheapest)
                {
                    int missing = MaxSp(c) - Sp(c);
                    ItemSlot? pick = c.See.Bag.Where(slot => slot.Amount > 0 && c.Atlas.SpOf(slot.Name) > 0)
                        .OrderBy(slot => Math.Abs(c.Atlas.SpOf(slot.Name) - missing)).FirstOrDefault();
                    if (pick != null) return Drink(c, s, pick, hp: false);
                }
            }
            return false;
        }

        /// <summary>SP of the cheapest land stunt the bot could use with the weapon in hand (0 = none).</summary>
        private static int CheapestStunt(BotContext c)
        {
            string weapon = Weapon(c);
            return Catalog.Where(s => !s.Sea && (s.Weapon == weapon || s.Weapon.Length == 0) && s.Role != StuntRole.Area && Row(c, s.Key) >= 0)
                .Select(s => s.Sp).DefaultIfEmpty(0).Min();
        }

        private static bool Drink(BotContext c, State s, ItemSlot slot, bool hp)
        {
            c.Client.UseItem(slot.View, slot.Index);
            s.NextPotion = c.Time + PotionGap;
            s.Potions[slot.Name] = (s.Potions.TryGetValue(slot.Name, out int n) ? n : 0) + 1;
            if (hp) s.HpPotions++;
            else s.SpPotions++;
            c.Log($"potion {slot.Name} ({(hp ? $"HP {c.See.HpRatio:P0}" : $"SP {Sp(c)}/{MaxSp(c)}")})");
            return true;
        }

        // ------------------------------------------------------------------ sea

        /// <summary>
        /// One step at sea: the cannonball for the target (armour piercing to sink, chain against a ship pulling away, canister
        /// before boarding), Combat repairing below half hull, Full Speed when running, Ramming when the bot's hull is the
        /// sounder and the target is close, Grappling a crippled ship, Pursuit after one pulling away, Alert when slugging it out
        /// hurt. At most one stunt per step.
        /// </summary>
        public static bool Sea(BotContext c, SeaPicture p)
        {
            if (!c.See.AtSea) return false;
            State s = Of(c);
            if (p.Ammunition) ChooseAmmunition(c, s, p);
            if (p.Mines) LayMine(c, s, p);
            if (c.Time < s.NextAny) return false;
            double own = c.See.ShipHullRatio;
            Entity? t = p.Target;
            bool inBattle = t != null || p.Retreating;
            // Urgent Repair while the ships are grappled (server: 30 s after the hooks fly), before the hull goes under
            if (c.Time - s.BoardedAt < BoardingFightSeconds - 2 && own < 0.6 && Ready(c, "US_SHIPBUILDING4")) return Use(c, "US_SHIPBUILDING4", $"boarding fight, hull {own:P0}");
            if (inBattle && own < 0.5 && Ready(c, "US_SHIPBUILDING3")) return Use(c, "US_SHIPBUILDING3", $"hull {own:P0}");
            // Iron Wall (dodge, ram and mine damage taken) when the hull is low, Maneuverability (dodge) when it is going
            if (inBattle && own < 0.5 && Ready(c, "WORK_USKILL_TB")) return Use(c, "WORK_USKILL_TB", $"iron wall, hull {own:P0}");
            if (inBattle && own < 0.7 && Ready(c, "WORK_USKILL_JD")) return Use(c, "WORK_USKILL_JD", $"manoeuvre, hull {own:P0}");
            if (p.Retreating)
                return !p.InFormation && Ready(c, "US_SPEEDUP") && Use(c, "US_SPEEDUP", "running");
            if (t == null || t.Int("Dead") != 0) return false;
            float distance = c.See.DistanceTo(t);
            double theirs = t.Int("RatioShipHP", 100) / 100.0;
            // Long Shot (+25 range) for a target just out of reach
            if (distance > p.Range && distance < p.Range + 25f && Ready(c, "WORK_USKILL_PS")) return Use(c, "WORK_USKILL_PS", "long shot");
            if (!p.Aimed) return false; // the server rams / grapples / pursues its sea target: fire at it first
            // Reserving Cannon Hit: the next broadside does 200 / 300 % against a sound target in range
            if (distance <= p.Range && theirs > 0.3 && Ready(c, "WORK_USKILL_XLPJ")) return Use(c, "WORK_USKILL_XLPJ", "reserve a broadside");
            // ramming costs the rammer a tenth of the blow (server recoil): against a player only from the sounder hull, against an
            // NPC ship whenever the bot's own hull is sound
            bool favourable = own > 0.4 && (own >= theirs + 0.1 || !p.Pvp && own >= 0.6);
            if (distance <= RamReach && favourable && Ready(c, "US_BUMP")) return Use(c, "US_BUMP", $"ram ({own:P0} against {theirs:P0})");
            int crew = c.Self.Int("NumSailor"), crewMax = Math.Max(1, c.Self.Int("NumSailorMax", crew));
            // board a crippled ship with a full crew (the deck crew's HP is 3 a healthy sailor aboard), never straight after a
            // lost deck fight and never again unchanged into the same defeat: then the guns finish it
            bool mayBoard = MayBoard(c);
            if (distance <= GrappleReach && (p.Boarding || theirs <= 0.4) && mayBoard && own >= 0.5 && crew * 10 >= crewMax * 9 && Ready(c, "US_HOOK"))
                return Use(c, "US_HOOK", $"board ({theirs:P0} hull left)");
            if (p.TargetFleeing && distance > p.Range * 0.9f && distance < p.Range * 2.5f && Ready(c, "US_CHASE", 100)) return Use(c, "US_CHASE", "after it");
            if (distance <= p.Range && own < 0.7 && theirs > 0.3 && !Active(c, "US_ATTACK") && Ready(c, "US_ATTACK", Learned(c, "US_SHIPBUILDING3") ? 100 : 0))
                return Use(c, "US_ATTACK", "slugging it out");
            return false;
        }

        /// <summary>The bot may grapple now: not within half an hour of a lost deck fight, nor unchanged since it.</summary>
        public static bool MayBoard(BotContext c)
        {
            State s = Of(c);
            return c.Time >= s.NoBoardingUntil && (s.LostBoardingAs.Length == 0 || s.LostBoardingAs != DeckStrength(c));
        }

        /// <summary>What the captain brings to a deck fight as the bot can see it: his level, attack and crew room.</summary>
        private static string DeckStrength(BotContext c) => $"{c.Self.Int("Level")}/{c.Self.Int("AT")}/{c.Self.Int("NumSailorMax")}";

        /// <summary>Picks the cannonball for the target from what the magazine holds (ammunition view 9, a left click selects
        /// a kind for both batteries) [server ClientSession.SelectAmmunition].</summary>
        private static void ChooseAmmunition(BotContext c, State s, SeaPicture p)
        {
            if (c.Time < s.NextAmmo || p.Target == null || c.Atlas.Ammunition.Count == 0) return;
            s.NextAmmo = c.Time + 8;
            List<(ItemSlot Slot, AtlasAmmunition Kind)> aboard = c.See.Items(AmmunitionView)
                .Where(slot => slot.Amount >= 10)
                .Select(slot => (slot, kind: c.Atlas.Ammunition.FirstOrDefault(a => a.Name == slot.Name)))
                .Where(x => x.kind != null)
                .Select(x => (x.slot, x.kind!)).ToList();
            if (aboard.Count == 0) return;
            Func<AtlasAmmunition, double> worth = p.Boarding ? (a => a.Sailor) : p.TargetFleeing ? (a => a.Sail) : (a => a.Hull);
            (ItemSlot slot, AtlasAmmunition best) = aboard.OrderByDescending(x => worth(x.Kind)).ThenBy(x => x.Kind.Name, StringComparer.Ordinal).First();
            int current = c.Self.Int("AmmoIndexL", -1);
            if (current == slot.Index || s.Ammo == best.Name && current < 0) return;
            c.Client.ClickItem(AmmunitionView, slot.Index);
            s.Ammo = best.Name;
            s.AmmoSwitches++;
            c.Log($"cannonballs: {best.Name} ({(p.Boarding ? "crew" : p.TargetFleeing ? "sails" : "hull")})");
        }

        /// <summary>The ship's ammunition view (SeaPackets.AmmunitionView).</summary>
        public const int AmmunitionView = 9;

        /// <summary>The ship window; mines lie in any of its three auxiliary cells, so they are found by article.</summary>
        public const int ShipEquipmentView = 10;

        /// <summary>How far from the ship the bot places a mine: well inside the server's default reach of 100 (seanpcs.json
        /// Rules.MineReach) so a smaller configured reach still mostly takes it.</summary>
        public const float MineThrow = 45f;

        /// <summary>The mine series of a mine key (IDName00004807-4856: Time, Mechanical, Sticky, Half-submerge, Cross Wave, ten
        /// levels each) [server SeaWeapons].</summary>
        public static string MineSeries(string key)
        {
            if (key.Length < 7 || !int.TryParse(key.Substring(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < 4807 || n > 4856) return "";
            return ((n - 4807) / 10) switch { 0 => "Time", 1 => "Mechanical", 2 => "Sticky", 3 => "Half-submerge", _ => "Cross Wave" };
        }

        /// <summary>
        /// Mines from the mine cell (server "csPutDownBomb x z", the aimed placement): a contact mine (Mechanical, Half-submerge)
        /// across the path of a ship chasing the bot or closing on it; a sticky mine close to the pursuer or target (it fastens
        /// to the nearest hostile ship and goes off 10 s later); a timed mine (Time, Cross Wave: 20 s fuse) only under a target
        /// that has held still for five seconds. One every eight seconds (the server's lay interval is 5 s); a ship the server
        /// refuses mines to (not a merchant ship of the mine's level) stops trying for ten minutes.
        /// </summary>
        private static void LayMine(BotContext c, State s, SeaPicture p)
        {
            if (c.Time < s.NextMine || c.Time < s.NoMinesUntil) return;
            ItemSlot? cell = c.See.Items(ShipEquipmentView).FirstOrDefault(slot => MineSeries(slot.Name).Length > 0 && slot.Amount > 0);
            if (cell == null) return;
            if (c.See.RecentSystemText.Count > 0)
            {
                string last = c.See.RecentSystemText[c.See.RecentSystemText.Count - 1];
                if (last.Contains("merchant ship") || last.Contains("merchant-ship") || last.Contains("offshore waters"))
                {
                    s.NoMinesUntil = c.Time + 600;
                    return;
                }
            }
            string series = MineSeries(cell.Name);
            bool contact = series == "Mechanical" || series == "Half-submerge", sticky = series == "Sticky";
            Entity? foe = p.Pursuer ?? p.Target;
            if (foe == null || foe.Int("Dead") != 0) return;
            (float x, float z) = c.See.Position;
            (float fx, float fz) = foe.PositionAt(GameClient.Now);
            float dx = fx - x, dz = fz - z, d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d < 1f) return;
            float at;
            if (sticky)
            {
                if (d > MineThrow + 10f) return;
                at = Math.Min(d, MineThrow);
            }
            else if (contact)
            {
                // across its path: half way when it is close, never further than the throw
                if (d > 120f || p.Pursuer == null && d > 70f) return;
                at = Math.Min(MineThrow, d * 0.5f);
            }
            else
            {
                if (p.Pursuer != null || d > MineThrow) return;
                // a timed mine only under a ship that is not going anywhere
                if (s.MineTarget != foe.Id || Math.Abs(s.MineTargetSeen.X - fx) + Math.Abs(s.MineTargetSeen.Z - fz) > 3f)
                {
                    s.MineTarget = foe.Id;
                    s.MineTargetSeen = (fx, fz);
                    s.MineTargetSeenAt = c.Time;
                    return;
                }
                if (c.Time - s.MineTargetSeenAt < 5) return;
                at = d;
            }
            float mx = x + dx / d * at, mz = z + dz / d * at;
            c.Client.Command("csPutDownBomb " + mx.ToString("0.##", CultureInfo.InvariantCulture) + " " + mz.ToString("0.##", CultureInfo.InvariantCulture));
            s.NextMine = c.Time + 8;
            s.MinesLaid++;
            c.Log($"mine ({series}) {at:0} towards {foe.Name}");
        }
    }
}
