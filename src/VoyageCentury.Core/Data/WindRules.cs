namespace VoyageCentury.Core.Data;

/// <summary>
/// The wind at sea (Sessions.SeaWind; docs/research/bbo-deep/sea.md section 4). The field research log, checkpoint 20261221T1420Z:
/// on the high seas (1000001) the WindLevel drifts by one step about every 100 s between 5 and 9 (time-weighted readings
/// 26 / 34 / 33 / 5 / 1 %), the WindOrient holds for hours (228 deg for about 15 h, 213 deg for 5.5 h, 278 deg for 5 h+), and
/// a ship's speed is proportional to the level (60 back-to-back readings: 5 to 6 x1.20, 6 to 7 x1.167, 5 to 7 x1.40; level 8
/// and 9 no faster than about 8) and linear in the angle from the wind (18 controlled reversals: with the wind 1.59 x against
/// it, i.e. +/-23 %; 74 wind pairs 1.45-1.52; bins of 4,198 readings 1.17 / 1.00 / 0.83). Battle and offshore maps keep one
/// level (7, BBO) and one direction each, and show the same heading curve (Crete 1505033: 6.2 across, 9.95 with the wind).
/// The 0.70 scale of WindLevel is 0-12 (WeatherSound.ini levels to 12, Login.ini WINDLEVEL 3): BBO's 5-9 sit on it.
/// </summary>
public sealed class WindRules
{
    /// <summary>Wind moves ships (false: speed as before, the HUD still shows the wind).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The level at which a ship sails at her rated speed: the speeds of before the wind are those of level 6, the
    /// commonest (and the middle) of BBO's readings, so a voyage takes about as long on average as before.</summary>
    public int ReferenceLevel { get; set; } = 6;

    /// <summary>Levels above this one sail no faster (BBO: level 8 x1.50, level 9 x1.59 of level 5 instead of x1.60 / x1.80).</summary>
    public int SpeedCapLevel { get; set; } = 8;

    /// <summary>Speed with the wind dead astern, over a beam wind: 1 + this; dead against it 1 - this; linear in between
    /// (BBO: 0.23 from the 18 controlled reversals, 0.19 from the wind pairs, 0.17 from the binned readings).</summary>
    public float HeadingBonus { get; set; } = 0.23f;

    /// <summary>High-seas levels and how often each is seen (BBO 1000001 readings: 1,158 / 1,550 / 1,490 / 245 / 52).</summary>
    public List<int> OceanLevels { get; set; } = [5, 6, 7, 8, 9];
    public List<int> LevelWeights { get; set; } = [26, 34, 33, 5, 1];

    /// <summary>Seconds between level changes on the high seas, one step up or down each (BBO: 85 changes, 66 of one step,
    /// about every 100 s).</summary>
    public int LevelChangeMinSeconds { get; set; } = 60;
    public int LevelChangeMaxSeconds { get; set; } = 140;

    /// <summary>Real hours the high-seas wind direction holds before it turns to a new one (BBO: 15 h, 5.5 h, 5 h+).</summary>
    public double DirectionHoldMinHours { get; set; } = 5;
    public double DirectionHoldMaxHours { get; set; } = 15;

    /// <summary>The level on offshore, battle and instance sea maps (BBO: 7 on Crete 1505033 / 1505043, Istanbul offshore
    /// 1026003 and 1900001; one direction per map). Only the heading curve moves ships there: a level that never changes
    /// cannot be told from the ship's own speed, so the speeds of the sea battles stay as they were.</summary>
    public int OffshoreLevel { get; set; } = 7;

    /// <summary>The level shown on land (0.70 scale 0-12: 3, a breeze; the 0..4 scale's 1 of before).</summary>
    public int LandLevel { get; set; } = 3;
}
