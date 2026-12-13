using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// Land monster HP fit (docs/content-sources.md "Land monster HP fit"; coefficients in
/// data/game/research/land_monster_hp_fit.json, written by tools/analysis/land_monster_hp_fit.py). Fitted on the 22 distinct
/// documented 2007 land-combat HP lines with their attack and defence (boarding captains, battlefield flagship captains,
/// patrol world-boss captains; 52pk 2007-03-26, 17173 2007-04-12/2007-11-27):
/// ln HP = Intercept + AttackExp ln(Atk) + DefenceExp ln(Def + 1), with attack and defence clamped to the fit's upper bounds
/// and never below the old rule 20 + 8 Atk + 4 Def (the fit's lower bound is Atk 45; the newbie band below it keeps the old
/// rule). Bosses x BossFactor (world-boss captains over the captain lines at equal stats). The 0.70 Hurricane / Mayan
/// population (Stats070 stats) takes the Family070 factors fitted on its documented lines (Hurricane 1F miners, floor bosses)
/// instead. Documented HP always wins (applied after this). [estimate]
/// </summary>
public static class LandHpFit
{
    private sealed class FitFile
    {
        public double Intercept { get; set; }
        public double AttackExp { get; set; }
        public double DefenceExp { get; set; }
        public double BossFactor { get; set; }
        public Factors Family070 { get; set; } = new();
        public Range FitRange { get; set; } = new();
        public double LooRmseLn { get; set; }
    }

    private sealed class Factors
    {
        public double Normal { get; set; }
        public double Elite { get; set; }
        public double Boss { get; set; }
    }

    private sealed class Range
    {
        public int AttackMin { get; set; }
        public int AttackMax { get; set; }
        public int DefenceMin { get; set; }
        public int DefenceMax { get; set; }
    }

    private static FitFile? _fit;

    /// <summary>The gaps3 open-world fit (data/game/research/land_monster_hp_fit_gaps3.json, tools/analysis/land_monster_hp_fit_gaps3.py):
    /// fitted on the 136 open-world land monsters of the 2005 17173 table (RESEARCH_GAPS3.md Q1), for the land monsters that
    /// table does not list; also the kill EXP curve.</summary>
    private sealed class OpenWorldFile
    {
        public string Chosen { get; set; } = "";
        public Dictionary<string, double> Terms { get; set; } = new();
        public double MiniBoss { get; set; }
        public double AreaBoss { get; set; }
        public int LevelMax { get; set; } = 120;
        public double LooRmseLn { get; set; }
        public double RmseLn { get; set; }
        public KillExpFile KillExp { get; set; } = new();
    }

    private sealed class KillExpFile
    {
        public SortedDictionary<int, int> Normal { get; set; } = new();
        public double MiniBossFactor { get; set; } = 5;
        public double AreaBossFactor { get; set; } = 7.5;
    }

    private static OpenWorldFile? _open;

    /// <summary>True once the gaps3 open-world fit is loaded.</summary>
    public static bool OpenWorldLoaded => _open != null;

    /// <summary>True once land_monster_hp_fit.json is loaded; without it the old rules apply (20 + 8 Atk + 4 Def, x2.5 boss;
    /// 0.70 x3 elite, x8 boss).</summary>
    public static bool Loaded => _fit != null;

    public static void Load(string gameFolder, List<string> notes)
    {
        string path = Path.Combine(gameFolder, "research", "land_monster_hp_fit.json");
        if (!File.Exists(path))
        {
            _fit = null;
            notes.Add("land_monster_hp_fit.json missing (data/game/research): monsters keep the old HP rule 20+8Atk+4Def");
            return;
        }
        _fit = JsonSerializer.Deserialize<FitFile>(File.ReadAllText(path)) ?? throw new FormatException("empty " + path);
        string open = Path.Combine(gameFolder, "research", "land_monster_hp_fit_gaps3.json");
        _open = File.Exists(open) ? JsonSerializer.Deserialize<OpenWorldFile>(File.ReadAllText(open)) : null;
        if (_open == null) notes.Add("land_monster_hp_fit_gaps3.json missing (data/game/research): open-world monsters keep the 2007 captain fit and no kill EXP");
    }

    /// <summary>ln HP of the gaps3 open-world fit: the named terms of the chosen model (ln(level+1) and its powers, ln Atk,
    /// ln(Def+1)), + the mini-boss term for bosses, + half of it for elites [estimate].</summary>
    private static double OpenWorldLn(int level, int attack, int defence, int rank)
    {
        OpenWorldFile f = _open!;
        double l = Math.Log(Math.Clamp(level, 0, f.LevelMax) + 1);
        double sum = 0;
        foreach ((string term, double value) in f.Terms)
            sum += value * term switch
            {
                "Intercept" => 1,
                "LnLevel1" => l,
                "LnLevel1Sq" => l * l,
                "LnLevel1Cube" => l * l * l,
                "LnAtk" => Math.Log(Math.Max(1, attack)),
                "LnDef1" => Math.Log(Math.Max(0, defence) + 1),
                _ => throw new FormatException("unknown fit term " + term),
            };
        return sum + rank switch { 2 => f.MiniBoss, 1 => f.MiniBoss / 2, _ => 0 };
    }

    /// <summary>Kill EXP of a land monster the 17173 table does not list: the table's normal kill EXP of the level (linear
    /// between listed levels, the last slope past the last one), bosses x5 (the table's mini-boss rule), elites x sqrt(5)
    /// [estimate]. 0 without the gaps3 fit file.</summary>
    public static int KillExp(int level, int rank)
    {
        if (_open == null || _open.KillExp.Normal.Count < 2) return 0;
        var points = _open.KillExp.Normal.ToList();
        int lo = 0;
        while (lo < points.Count - 2 && points[lo + 1].Key < level) lo++;
        (int l0, int e0) = (points[lo].Key, points[lo].Value);
        (int l1, int e1) = (points[lo + 1].Key, points[lo + 1].Value);
        double normal = level <= points[0].Key ? points[0].Value : e0 + (e1 - e0) * (double)(level - l0) / (l1 - l0);
        double factor = rank switch { 2 => _open.KillExp.MiniBossFactor, 1 => Math.Sqrt(_open.KillExp.MiniBossFactor), _ => 1 };
        return (int)Math.Round(normal * factor);
    }

    /// <summary>Source note of a fitted kill EXP.</summary>
    public static string KillExpNote(int rank)
        => "kill EXP: 17173 2005 normal kill EXP of the level" + (rank == 2 ? " x5 (mini-boss rule)" : rank == 1 ? " x sqrt 5 elite" : "") + " [estimate]";

    private static double Base(int attack, int defence)
    {
        FitFile f = _fit!;
        double a = Math.Clamp(attack, 1, f.FitRange.AttackMax), d = Math.Clamp(defence, 0, f.FitRange.DefenceMax);
        return Math.Max(Math.Exp(f.Intercept + f.AttackExp * Math.Log(a) + f.DefenceExp * Math.Log(d + 1)), 20 + 8 * attack + 4 * defence);
    }

    /// <summary>HP of an open-world land monster the 17173 table does not list: the gaps3 open-world fit (by level; rank 0
    /// normal, 1 elite, 2 boss); without it the 2007 captain fit (elite = sqrt of the boss factor [estimate]).</summary>
    public static int Land(int level, int attack, int defence, int rank)
    {
        if (_open != null) return Math.Max(1, (int)Math.Round(Math.Exp(OpenWorldLn(level, attack, defence, rank))));
        if (_fit == null)
        {
            int hp = 20 + 8 * attack + 4 * defence;
            return rank switch { 2 => hp * 5 / 2, 1 => hp * 3 / 2, _ => hp };
        }
        double factor = rank switch { 2 => _fit.BossFactor, 1 => Math.Sqrt(_fit.BossFactor), _ => 1.0 };
        return (int)Math.Round(Base(attack, defence) * factor);
    }

    /// <summary>HP of a 0.70 Hurricane / Mayan population monster (Stats070 stats): rank 0 normal, 1 elite, 2 floor boss.</summary>
    public static int Family070(int attack, int defence, int rank)
    {
        if (_fit == null)
        {
            int hp = 20 + 8 * attack + 4 * defence;
            return hp * rank switch { 1 => 3, 2 => 8, _ => 1 };
        }
        double factor = rank switch { 2 => _fit.Family070.Boss, 1 => _fit.Family070.Elite, _ => _fit.Family070.Normal };
        return (int)Math.Round(Base(attack, defence) * factor);
    }

    /// <summary>The 2007 captain-line base HP of attack and defence (before the Family070 factor); the old rule without the fit.</summary>
    public static double Family070Base(int attack, int defence) => _fit == null ? 20 + 8 * attack + 4 * defence : Base(attack, defence);

    /// <summary>The Family070 factor of a rank (0 normal, 1 elite, 2 boss) in land_monster_hp_fit.json (1/3/8 without it).</summary>
    public static double Family070Factor(int rank) => _fit == null ? rank switch { 1 => 3, 2 => 8, _ => 1 }
        : rank switch { 2 => _fit.Family070.Boss, 1 => _fit.Family070.Elite, _ => _fit.Family070.Normal };

    /// <summary>Source note of a fitted land HP.</summary>
    public static string LandNote(int rank)
        => _open != null
            ? "HP fit (2005 17173 open-world table, " + _open.Chosen + ", LOO RMSE " + _open.LooRmseLn.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")"
              + (rank == 2 ? " boss" : rank == 1 ? " elite" : "") + " [estimate]"
            : _fit == null
            ? "HP = 20+8Atk+4Def" + (rank == 2 ? " x2.5 boss" : "") + " [low]"
            : "HP fit (2007 captain lines, ln-linear in Atk/Def, LOO RMSE " + _fit.LooRmseLn.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")"
              + (rank == 2 ? " x" + _fit.BossFactor.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " boss" : rank == 1 ? " x sqrt(boss) elite" : "") + " [estimate]";

    /// <summary>Source note of a fitted 0.70 population HP.</summary>
    public static string Family070Note(int rank)
    {
        if (_fit == null) return "HP = (20+8Atk+4Def)" + (rank == 2 ? " x8" : rank == 1 ? " x3" : "") + " [server]";
        double factor = rank switch { 2 => _fit.Family070.Boss, 1 => _fit.Family070.Elite, _ => _fit.Family070.Normal };
        return "HP fit x" + factor.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " (0.70 " + (rank == 2 ? "boss" : rank == 1 ? "elite" : "normal")
               + " factor of the documented Hurricane/Mayan lines) [estimate]";
    }
}
