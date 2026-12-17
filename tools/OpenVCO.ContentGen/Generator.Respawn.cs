using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// Land monster respawn. Measured (data/game/research/gaps3_respawn, RESEARCH_GAPS3.md Q2: frame-by-frame stopwatch of uncut
/// 2010-2011 VCO/BBO videos and 2005-2008 17173 guides): beach crabs 16-23 s (corpse 17-23 s), the Depressed Poet 26-38 s per
/// slot (corpse 35-38 s), suburb goats / bellwethers / reindeer / foxes / pheasants / hares / hedgehogs / sea turtles 35-60 s,
/// Minotaur and the Sea Demon King "fast" 60-180 s, the Pirate Lair's five mini-bosses 1-10 min until Harold VII dies (also
/// inside the instance copy), the 2008 Pyramid mini-bosses about 1 h, at most 3 kills a run. Everything else keeps the band
/// estimate below (no source prints those timers): normal 30-90 s by level band, elites 10 min, field bosses 5-20 min
/// [estimate]. Per-party instance floors (instances.json) and summoned adds get no timer: a copy stays cleared until it resets.
/// The server draws each respawn between RespawnSeconds and RespawnMaxSeconds, shortens it with the players in the scene and
/// keeps the corpse CorpseSeconds (World.ScheduleRespawn).
/// </summary>
public sealed partial class Generator
{
    /// <summary>Respawn seconds of an open-world land monster by tier (0 normal, 1 elite, 2 boss) and level [estimate].</summary>
    public static int LandRespawnSeconds(int tier, int level) => tier switch
    {
        2 => level < 30 ? 300 : level < 60 ? 600 : 1200,
        1 => 600,
        _ => level < 30 ? 30 : level < 60 ? 45 : level < 90 ? 60 : 90,
    };

    private sealed record RespawnRule(int Min, int Max, int? Corpse, int? Limit, int Row, string Why);

    private static readonly HashSet<string> SuburbFauna = new(StringComparer.Ordinal)
        { "Turtle", "Goat", "Bellwether", "Reindeer", "Red Fox", "Pheasant", "Hare", "Hedgehog" };

    private static readonly HashSet<string> PoetLike = new(StringComparer.Ordinal)
        { "Depressed Poet", "Mad Blacksmith", "Greedy Merchant", "Evil Alchemist" };

    /// <summary>The gaps3 rule of a spawn, null = the band estimate.</summary>
    private RespawnRule? Gaps3Respawn(MonsterOut monster)
    {
        if (monster.Name == "Crab") return new RespawnRule(16, 23, 20, null, 0, "beach crabs: respawn 16-23 s, corpse 17-23 s (stopwatch)");
        if (SuburbFauna.Contains(monster.Name))
            return new RespawnRule(35, 60, null, null, monster.Name == "Turtle" ? 1 : monster.Name is "Goat" or "Bellwether" or "Reindeer" ? 2 : 3,
                "suburb fauna: no return inside 30-36 s stationary windows, est. 35-60 s");
        if (monster.Name == "Depressed Poet") return new RespawnRule(26, 38, 36, null, 4, "Depressed Poet: 26-38 s a slot, corpse 35-38 s (stopwatch)");
        if (PoetLike.Contains(monster.Name)) return new RespawnRule(26, 38, 36, null, 4, "level-10 suburb mini-boss like the Depressed Poet [estimate by analogy]");
        if (monster.Name is "Minotaur" or "King Sea Serpent") return new RespawnRule(60, 180, null, null, 5, "Minotaur / Sea Demon King: fast, sustains a 5-player party (~1-3 min)");
        if (Is070 && monster.Scene is 1032021 or 1032022 && monster.Tier == 2 && monster.Name != "Lord of Pharaoh")
            return new RespawnRule(3600, 3600, null, 3, 7, "2008 Pyramid mini-boss: ~1 h after its death, at most 3 kills a run");
        return null;
    }

    private void AssignRespawn()
    {
        // Per-party instance floors (hand-made instances.json, InstanceDirectory); the 2007 open-world dungeons are not copies.
        // SharedFloors instances (the 0.70 "old copy" portals, Soldier96 rc8 INST-01) keep their floors as the shared dungeon
        // for every other entrance, so those floors respawn as usual (World.cs: a copy only respawns RespawnInCopies spots).
        var copies = new HashSet<int>();
        if (File.Exists(Path.Combine(_gameFolder, "instances.json")))
            foreach (JsonElement instance in ReadJson("instances.json").GetProperty("Instances").EnumerateArray())
                if (!(instance.TryGetProperty("SharedFloors", out JsonElement shared) && shared.ValueKind == JsonValueKind.True))
                    foreach (JsonElement floor in instance.GetProperty("Floors").EnumerateArray())
                    copies.Add(floor.GetInt32());
        List<ResearchRow> rows = _research?.Gaps3Respawn ?? new List<ResearchRow>();
        string Cite(int row) => row < rows.Count ? rows[row].Cite() : "research gaps3_respawn (missing)";
        // Hurricane 6F (Harold's camp, the Pirate Lair): the five mini-bosses come back in the copy until Harold VII falls.
        bool lair = Is070 && _monsters.Any(m => m.Scene == 1601025 && m.Name == "Harold VII");
        foreach (MonsterOut monster in _monsters)
        {
            monster.RespawnSeconds = null;
            if (monster.SummonedBy != null) continue;
            if (copies.Contains(monster.Scene))
            {
                if (lair && monster.Scene == 1601025 && monster.Tier == 1)
                {
                    monster.RespawnSeconds = 60;
                    monster.RespawnMaxSeconds = 600;
                    monster.RespawnInCopies = true;
                    monster.RespawnUntil = "Harold VII";
                    monster.Source += "; respawn 60-600 s (usually 300) in the copy until Harold VII is killed: " + Cite(6);
                }
                continue;
            }
            if (rows.Count > 0 && Gaps3Respawn(monster) is { } rule)
            {
                monster.RespawnSeconds = rule.Min;
                monster.RespawnMaxSeconds = rule.Max > rule.Min ? rule.Max : null;
                monster.CorpseSeconds = rule.Corpse;
                monster.RespawnLimit = rule.Limit;
                monster.Source += $"; respawn {rule.Min}{(rule.Max > rule.Min ? "-" + rule.Max : "")} s{(rule.Corpse is int c ? $", corpse {c} s" : "")}{(rule.Limit is int l ? $", at most {l} kills a run" : "")}: {rule.Why}, {Cite(rule.Row)}";
                continue;
            }
            monster.RespawnSeconds = LandRespawnSeconds(monster.Tier, monster.Level);
        }
    }
}
