using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The 0.70 research import (generated research070.json, written by tools/OpenVCO.ContentGen from
/// data/game/research-070, RESEARCH_REPORT_070.md): 2008-2009 rules that replace the server's own guesses. Every block keeps
/// the research row it came from (Source: "research &lt;table&gt; #row (url, version) [confidence]"). The defaults below are
/// the same research values, so a world without the file (beta 1.21 output) plays by the same rules.
/// docs/content-sources.md "0.70 research import".
/// </summary>
public sealed class Research070Rules
{
    public List<ProfessionRule> Professions { get; set; } = [];
    public List<StuntRule> Stunts { get; set; } = [];
    public List<ColonyTalentRule> ColonyTalents { get; set; } = [];
    public ColonyRule070 Colony { get; set; } = new();
    public FleetRule070 Fleets { get; set; } = new();
    public SailorBarRule070 SailorBar { get; set; } = new();
    public MarketRule070 Market { get; set; } = new();
    public RankingRule070 Rankings { get; set; } = new();
    public BuffRule070 Buffs { get; set; } = new();
    public ArenaRules070 Arenas { get; set; } = new();
    public List<InstanceRule070> Instances { get; set; } = [];
    public KeyRule070 Keys { get; set; } = new();
    public List<BossRule> Bosses { get; set; } = [];
    public PatchRule070 Patches { get; set; } = new();
    public List<EventRule070> Events { get; set; } = [];
    public List<ShipRule070> Ships { get; set; } = [];
    public List<string> Conflicts { get; set; } = [];

    public BossRule? Boss(string key) => key.Length == 0 ? null : Bosses.FirstOrDefault(b => b.Key == key);

    public ProfessionRule? Profession(int id) => Professions.FirstOrDefault(p => p.Id == id);

    public ColonyTalentRule? Talent(int route, string item) => ColonyTalents.FirstOrDefault(t => t.Route == route && t.Item == item);

    /// <summary>generated research070.json of the client version's folder, else data/game/generated, else the defaults.</summary>
    public static Research070Rules Load(EmulatorSettings settings)
    {
        foreach (string folder in new[] { GeneratedContent.Folder(settings), settings.Resolve(Path.Combine("data", "game", "generated")) }.Distinct())
        {
            string path = Path.Combine(folder, "research070.json");
            if (!File.Exists(path)) continue;
            try
            {
                return JsonSerializer.Deserialize<Research070Rules>(File.ReadAllText(path), EmulatorSettings.Json) ?? new Research070Rules();
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
            {
                Log.Warn("Content", $"Could not read {path}: {exception.Message}");
            }
        }
        return new Research070Rules();
    }
}

/// <summary>A profession (0.70 skill development route, WorkType 1-5): the profession levels that give a route point of each pool.</summary>
public sealed class ProfessionRule
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Window { get; set; } = "";
    public List<int> Land { get; set; } = [];
    public List<int> Sea { get; set; } = [];
    public List<int> Make { get; set; } = [];
    public int HpPerLevel { get; set; } = 10; // +10 HP a profession level, research secA #5 (vc.woniu.com/5d/5d.htm, 2008-05) [high]
    public int SpPerLevel { get; set; } = 5; // +5 SP a profession level, research secA #5 (vc.woniu.com/5d/5d.htm, 2008-05) [high]
    public List<int> FreeResetLevels { get; set; } = [];
    public string Source { get; set; } = "";

    /// <summary>Points of a pool ("Land", "Sea", other = "Make") earned at a profession level.</summary>
    public int Points(string pool, int level)
        => (pool switch { "Land" => Land, "Sea" => Sea, _ => Make }).Count(at => at <= level);
}

public sealed class StuntRule
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public int MaxLevel { get; set; }
    public int SpCost { get; set; }
    public int CooldownSeconds { get; set; }
    public int DurationSeconds { get; set; }
    public string Source { get; set; } = "";
}

/// <summary>One item of a colony development route (0.70 dlg*DevRoute): true highest level and prerequisite ("route:item").</summary>
public sealed class ColonyTalentRule
{
    public int Route { get; set; }
    public string Item { get; set; } = "";
    public string Name { get; set; } = "";
    public int Max { get; set; } = 1;
    public string Requires { get; set; } = "";
    public int RequiresLevel { get; set; }
    public string Effect { get; set; } = "";
    public string Source { get; set; } = "";
}

public sealed class ColonyRule070
{
    /// <summary>A new level-0 colony must reach level 1 within this many hours or it vanishes.</summary>
    public int FoundingDeadlineHours { get; set; } = 48; // research secD (gamesindustry.biz 2008-12-09; vc.woniu.com/2j/zmsd_1.htm) [high]
    /// <summary>A colony whose fund cannot pay its upkeep for this many hours in a row vanishes.</summary>
    public int UnpaidHours { get; set; } = 48; // research secD (gamesindustry.biz 2008-12-09) [high]
    /// <summary>Upkeep taken from the fund every hour, per colony level [server: the amount is not documented].</summary>
    public long HourlyUpkeepPerLevel { get; set; } = 5000;
    public int IndexPerLevel { get; set; } = 100;
    public int IndexMax { get; set; } = 1000;
    public long CornerstonePrice { get; set; } = 50_000_000; // research secD (vc.woniu.com/2j/zmsd_1.htm) [high]
    public List<int> TaxDecreasePercent { get; set; } = [3, 6];
    /// <summary>Level 12 colony materials that raise each development index when delivered.</summary>
    public Dictionary<string, List<string>> IndexMaterials { get; set; } = [];
    public int IndexPerMaterial { get; set; } = 1;
    public int SiegeMinutes { get; set; } = 120; // research secD (vc.woniu.com) [high]
    /// <summary>Days (0 Sunday .. 6 Saturday) of the weekend siege window (research secD #5 [high]: weekend only) and its
    /// start hour [server: no source gives the hour; the port sieges' Saturday 20:00].</summary>
    public List<int> SiegeDays { get; set; } = [6, 0];
    public int SiegeHour { get; set; } = 20;
    public int Sites { get; set; } = 33; // research secD; secA #1 (vc.woniu.com) [high]
    public string Source { get; set; } = "";
}

public sealed class FleetRule070
{
    public long CreateFee { get; set; } = 100_000; // research secF #0 (vc.woniu.com/jjzl/jd.html, 2008-05) [high]
    public int MaxMembers { get; set; } = 20; // research secF #0 (vc.woniu.com) [high]
    public int MaxPerGuild { get; set; } = 10; // research secF #0 (vc.woniu.com) [high]
    public long DailyUpkeep { get; set; } = 10_000; // research secF #0-1 (vc.woniu.com) [high]
    public int UpkeepHour { get; set; } = 20; // research secF #0-1 (vc.woniu.com) [high]
    public int UnpaidDays { get; set; } = 3; // research secF #0-1 (vc.woniu.com) [high]
    /// <summary>Oslo Fleet Contention (research secF #1 [high]): 20 bases; a Devil base scores 1 point a tick, a Hades base 5.</summary>
    public int Bases { get; set; } = 20;
    public int DevilPoints { get; set; } = 1;
    public int HadesPoints { get; set; } = 5;
    /// <summary>How many of the bases are Hades bases, the scoring tick, the weekly slot and its length, the winner's
    /// fund prize [server: the research gives the bases and points only].</summary>
    public int HadesBases { get; set; } = 4;
    public int ScoreSeconds { get; set; } = 60;
    public List<int> ContentionDays { get; set; } = [0];
    public int ContentionHour { get; set; } = 21;
    public int ContentionMinutes { get; set; } = 60;
    public long WinnerFund { get; set; } = 1_000_000;
    public string Source { get; set; } = "";
}

public sealed class SailorBarRule070
{
    public int QuizMinLevel { get; set; } = 20; // research secF #4 (vc.woniu.com/jjzl/slz.html) [high]
    public List<string> BoatNames { get; set; } = [];
    public int StakeStep { get; set; } = 20; // research secF #4 (vc.woniu.com/jjzl/slz.html) [high]
    public int StakeMax { get; set; } = 200; // research secF #4 (vc.woniu.com/jjzl/slz.html) [high]
    public string Source { get; set; } = "";
}

public sealed class MarketRule070
{
    public long StallSilverCap { get; set; } = 2_100_000_000; // research secF #3 (vc.woniu.com 2009-09-17) [high]
    public int PointConsignmentCap { get; set; } = 750; // research secF #3 (vc.woniu.com 2009-09-17) [high]
    public string Source { get; set; } = "";
}

public sealed class RankingRule070
{
    public List<string> Categories { get; set; } = [];
    public int RefreshHour { get; set; }
    public string Source { get; set; } = "";
}

public sealed class BuffRule070
{
    /// <summary>A buff of the same line (same title without its rank) replaces a weaker or equal rank; a weaker one fails.</summary>
    public bool SameLineReplacesWeaker { get; set; } = true;
    public string Source { get; set; } = "";
}

public sealed class ArenaRules070
{
    public HonorArenaRule Honor { get; set; } = new();
    public RomanArenaRule Roman { get; set; } = new();
    public GloryArenaRule Glory { get; set; } = new();
}

/// <summary>Seville Honor Arena (Sep 2009 v0.70): the weekly 1-v-1 cups.</summary>
public sealed class HonorArenaRule
{
    public int MinLevel { get; set; } = 100; // research secE #2 (vc.woniu.com/jjzl/ryjjc.html, 2009-09) [high]
    public long Fee { get; set; } = 5_000_000; // research secE #2 [high]
    /// <summary>Weekday (0 Sunday .. 6 Saturday) and hour of the land and sea cups.</summary>
    public int LandDay { get; set; } = 4;
    public int LandHour { get; set; } = 19;
    public int SeaDay { get; set; }
    public int SeaHour { get; set; } = 14;
    public int Rounds { get; set; } = 3; // research secE #2 [high]
    public int PrepSeconds { get; set; } = 60; // research secE #2 [high]
    public int RoundSeconds { get; set; } = 300; // research secE #2 [high]
    public bool TimeoutByDamage { get; set; } = true;
    public bool PetsOnLand { get; set; } = true;
    public string Source { get; set; } = "";
}

public sealed class RomanArenaRule
{
    public List<int> Days { get; set; } = [5, 6, 0];
    public int StartHour { get; set; } = 20; // research secE #0 (vc.woniu.com/jjzl) [high]
    public int EndHour { get; set; } = 22; // research secE #0 (vc.woniu.com/jjzl) [high]
    public string Title { get; set; } = "European War God";
    public string TieBreak { get; set; } = "";
    public string Source { get; set; } = "";
}

public sealed class GloryArenaRule
{
    public List<int> TeamSizes { get; set; } = [1, 2, 5];
    /// <summary>The twice-weekly team cups (research: midweek and weekend evenings): days (0 Sunday .. 6 Saturday) and hour [server].</summary>
    public List<int> Days { get; set; } = [3, 6];
    public int Hour { get; set; } = 20;
    public int LosePoints { get; set; }
    public int Bracket { get; set; } = 16; // research secE #1 (vc.woniu.com/jjzl/grjjc.html) [high]
    public string Source { get; set; } = "";
}

public sealed class InstanceRule070
{
    public string Key { get; set; } = "";
    public string EntryItem { get; set; } = "";
    public long EntryPrice { get; set; }
    public string EliteItem { get; set; } = "";
    public int TeamMax { get; set; }
    public string Source { get; set; } = "";
}

/// <summary>Hurricane keys: 4 Guardian's Hearts make a Key to grave; the 6F chests (1 free at the entrance, a key each else).</summary>
public sealed class KeyRule070
{
    public string HeartItem { get; set; } = "propDJ3133";
    public int HeartsPerKey { get; set; } = 4; // research secC #3 (hhsj.52pk.com 2008-03) [high]
    public string KeyItem { get; set; } = "Prop00018";
    public int ChestScene { get; set; } = 1601025;
    public string ChestKey { get; set; } = "Prop00021";
    public int Chests { get; set; } = 5; // research secC #6 (hhsj.52pk.com 2008-03) [high]
    public int ChestFailPercent { get; set; } = 25; // [server]
    public string Source { get; set; } = "";
}

/// <summary>An instance floor boss: research HP and mechanics, applied by the world's boss tick (World.TickBosses).</summary>
public sealed class BossRule
{
    public string Key { get; set; } = "";
    public int Scene { get; set; }
    public string Name { get; set; } = "";
    public int Level { get; set; }
    public int Hp { get; set; }
    /// <summary>Documented minimap spot (research secI), when the research gives one.</summary>
    public float? X { get; set; }
    public float? Z { get; set; }
    public string? SummonKey { get; set; }
    public int SummonCount { get; set; }
    public int SummonEverySeconds { get; set; }
    /// <summary>Waves start once the boss is below this share of its HP (100 = from the first blow).</summary>
    public int SummonBelowPercent { get; set; } = 100;
    public int SummonHp { get; set; }
    /// <summary>The dormant add is the boss's second phase: it rises where the boss falls.</summary>
    public bool SummonOnDeath { get; set; }
    /// <summary>A blow on a target below this HP kills it outright.</summary>
    public int ExecuteBelowHp { get; set; }
    public int AoePerSecond { get; set; }
    public int AoeSeconds { get; set; }
    public int AoeEverySeconds { get; set; }
    /// <summary>The storm's reach round the spot the boss stood on when it began to gather power; players beyond it take
    /// nothing [server: the research gives the damage, not the area].</summary>
    public float AoeRadius { get; set; } = 12f;
    /// <summary>Warning before the storm: the boss gathers power (announced); a stun landing on it meanwhile breaks the cast
    /// [server: the counter the research's "interrupt/positioning" strategy needs].</summary>
    public int AoeWarningSeconds { get; set; } = 3;
    public bool AoeInterruptible { get; set; } = true;
    public int SleepSeconds { get; set; }
    public int SilenceSeconds { get; set; }
    /// <summary>Defence the players of the copy lose (for DefenceLossSeconds) when the second phase rises.</summary>
    public int DefenceLoss { get; set; }
    public int DefenceLossSeconds { get; set; }
    public string Source { get; set; } = "";
}

public sealed class PatchRule070
{
    public int SkillCap { get; set; } = 120; // research secA #2 (0.30 Doom Treasure, 2008-01-19) [high]
    public int CannonHitCap { get; set; } = 250; // research secA #10 (vc.woniu.com 2009-09-17) [high]
    public int PyramidBossDropMultiplier { get; set; } = 2; // research secA #10 (vc.woniu.com 2009-09-17) [high]
    public long MayanTicketPrice { get; set; } = 17_500_000; // research secA #10: halved 35M -> 17.5M (vc.woniu.com 2009-09-17) [high]
    public string Source { get; set; } = "";
}

/// <summary>A 2008-2009 event: months it ran, where, steps, items and rewards.</summary>
public sealed class EventRule070
{
    public string Name { get; set; } = "";
    public List<int> Months { get; set; } = [];
    public string When { get; set; } = "";
    public string Where { get; set; } = "";
    public string Steps { get; set; } = "";
    public string Items { get; set; } = "";
    public string Rewards { get; set; } = "";
    public string Source { get; set; } = "";
}

public sealed class ShipRule070
{
    public int Model { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int Tier { get; set; }
    public int Crew { get; set; }
    public int Cannons { get; set; }
    public int SkillLevel { get; set; }
    public string Where { get; set; } = "";
    public string Source { get; set; } = "";
}
