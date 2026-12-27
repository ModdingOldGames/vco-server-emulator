namespace OpenVCO.ContentGen;

/// <summary>
/// Ordinary monsters for the Jejudo Suburb, which had only its three tamable tigers (owner's decision 2026-12-26;
/// docs/content-sources.md "Fury Wolves of Jejudo"). Kinds, level, attack, defence, accuracy and dodge: VCO Almanac 1.09 (2008)
/// #130-132. Where they stand: the 17173 guide of 2007-01-25 (entrance, most at 11 o'clock, around the centre, few at 7 o'clock,
/// scattered, two at a time). Number, health, silver, respawn and experience are ours, after our other monsters of that level;
/// look and spoils are the Wild Wolf's. On the scene map right is -X and up is -Z.
/// </summary>
public sealed partial class Generator
{
    private const int FuryWolfLevel = 97;                                     // Almanac 1.09
    private const int FuryWolfHp = 5000;                                      // ours: level 98 has 4,755-5,555
    private const int FuryWolfGold = 3900;                                    // ours, up to FuryWolfGoldMax
    private const int FuryWolfGoldMax = 4500;
    private const int FuryWolfRespawnSeconds = 90;                            // ours: as every ordinary monster of the level

    private void AddJejudoWolves070()
    {
        const int scene = 1059999, wolf = 3300028;
        (string Name, int Row, int Attack, int Defence, int Hit, int Dodge)[] kinds =
        {
            ("Fury Grey Wolf", 130, 300, 58, 166, 91), ("Fury White Wolf", 131, 298, 66, 176, 91), ("Fury Silver Wolf", 132, 305, 70, 152, 92),
        };
        // the middles of the twelve pairs
        (float X, float Z, string Where)[] pairs =
        {
            (52f, 292f, "11 o'clock"), (30f, 284f, "11 o'clock"), (18f, 280f, "11 o'clock"), (40f, 318f, "11 o'clock"), (60f, 338f, "11 o'clock"),
            (0f, 392f, "centre"), (-66f, 396f, "centre"), (-6f, 432f, "centre"), (-62f, 428f, "centre"),
            (-74f, 520f, "entrance"), (-78f, 446f, "entrance"),
            (22f, 530f, "7 o'clock"),
        };
        if (GroundOf(scene) is not { } ground) { _notes.Add("Jejudo wolves: no walk grid"); return; }
        int id = _monsters.Max(m => m.Id) + 1, placed = 0, exp = LandHpFit.KillExp(FuryWolfLevel, 0);
        for (int p = 0; p < pairs.Length; p++)
        {
            (string name, int row, int attack, int defence, int hit, int dodge) = kinds[p % kinds.Length];
            (float px, float pz, string where) = pairs[p];
            List<(float X, float Y, float Z)> two = new();
            for (int ring = 0; ring <= 6 && two.Count < 2; ring++)
                for (int turn = 0; turn < (ring == 0 ? 1 : 8) && two.Count < 2; turn++)
                    two = MonsterGroups.Members(ground, px + ring * 2f * (float)Math.Cos(turn * Math.PI / 4), pz + ring * 2f * (float)Math.Sin(turn * Math.PI / 4), 2, 7f, 4f, ClearanceOf(wolf), p);
            foreach ((float x, float y, float z) in two)
            {
                _monsters.Add(new MonsterOut
                {
                    Id = id++, Scene = scene, Model = wolf, Name = name, Level = FuryWolfLevel, Hp = FuryWolfHp, RespawnSeconds = FuryWolfRespawnSeconds, KillExp = exp,
                    Attack = attack, Defence = defence, Hit = hit, Dodge = dodge, Aggressive = true, Gold = FuryWolfGold, GoldMax = FuryWolfGoldMax,
                    Further = true, Loot = "research:Wild Wolf", X = R2(x), Y = R2(y), Z = R2(z),
                    Source = $"VCO Almanac 1.09 (2008) Gegner.data #{row} '{name}' (Jejudo): level, attack, defence, accuracy, dodge [medium]; place: {where}, 17173 guide 2007-01-25 "
                        + "(gaps2_spawn_locations) [medium]; health, silver, respawn, number and pairs' exact places [estimate]; kill EXP by level (LandHpFit), not the Almanac's 45,165; look and spoils of the Wild Wolf [owner 2026-12-26]",
                });
                placed++;
            }
        }
        _notes.Add($"Jejudo wolves: {placed} of {pairs.Length * 2}, kill EXP {exp}");
    }
}
