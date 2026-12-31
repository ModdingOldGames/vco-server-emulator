using System.Numerics;
using System.Text.Json.Serialization;

namespace OpenVCO.ContentGen;

public sealed class Mark
{
    public int Index { get; set; }
    public string Key { get; set; } = "";
    public string Text { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    /// <summary>npc, exit, building, area or unknown.</summary>
    public string Kind { get; set; } = "unknown";
    public string? Role { get; set; }
    public int? Target { get; set; }

    [JsonIgnore] public Vector3 Position => new(X, Y, Z);
}

public sealed class SceneInfo
{
    public int Id { get; set; }
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameKey { get; set; }
    public string Place { get; set; } = "";
    public bool Sea { get; set; }
    public bool City { get; set; }
    public bool Island { get; set; }
    public string? LoadingPicture { get; set; }
    public float? MapCenterX { get; set; }
    public float? MapCenterZ { get; set; }
    public float? MapWidth { get; set; }
    public bool WalkPatch { get; set; }
    public float SpawnX { get; set; }
    public float SpawnY { get; set; }
    public float SpawnZ { get; set; }
    public List<int> PreloadCreatures { get; set; } = new();
    /// <summary>Sea scenes: X/Z centre of the main (land) model's bounds, used to tell sea from shore.</summary>
    public float? LandCenterX { get; set; }
    public float? LandCenterZ { get; set; }
    public List<Mark> Marks { get; set; } = new();

    [JsonIgnore] public Surface? Surface { get; set; }
    [JsonIgnore] public int Group => Id / 1000;
    [JsonIgnore] public int Suffix => Id % 1000;
    [JsonIgnore] public Vector3 Spawn => new(SpawnX, SpawnY, SpawnZ);
    [JsonIgnore] public Vector2 MapCenter => new(MapCenterX ?? SpawnX, MapCenterZ ?? SpawnZ);

    public Vector3 Ground(float x, float z, float fallbackY = 0f)
    {
        if (Surface?.Snap(x, z) is Vector3 snapped) return new Vector3(x, snapped.Y, z);
        return new Vector3(x, Surface == null ? 0f : fallbackY, z);
    }

    public override string ToString() => $"{Id} {Name} ({Kind})";
}

public sealed class LinkOut
{
    public int Id { get; set; }
    public int Scene { get; set; }
    public string Name { get; set; } = "";
    public int Model { get; set; }
    public int ModelId { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Orient { get; set; }
    public float[]? WorldMapRingPosition { get; set; }
    public float[]? WorldMapBeaconPosition { get; set; }
    public float Radius { get; set; }
    public bool Sail { get; set; }
    public int TargetScene { get; set; }
    public float TargetX { get; set; }
    public float TargetY { get; set; }
    public float TargetZ { get; set; }
    public string Message { get; set; } = "";
    /// <summary>Item the traveller must carry to pass (e.g. the Key of the Pyramid).</summary>
    public string? RequiredItem { get; set; }
    /// <summary>Silver charged to pass (e.g. the Goree Island dungeon).</summary>
    public int? Fee { get; set; }
    /// <summary>Quests that let their captain pass without the fee while the step is open.</summary>
    public List<int>? FreeFor { get; set; }
    /// <summary>Land instance this portal opens a team copy of (data/game/instances.json key, 0.70 "old copy" portals).</summary>
    public string? Instance { get; set; }
    public string Evidence { get; set; } = "";
}

public sealed class OptionOut
{
    public string Action { get; set; } = "";
    public string Text { get; set; } = "";
}

/// <summary>Raw dialogue option numbers of the 0.70 systems (server NpcDefinition.Extra).</summary>
public sealed class ExtraOptionOut
{
    public int Option { get; set; }
    public string Text { get; set; } = "";
}

public sealed class NpcOut
{
    public int Id { get; set; }
    public int Scene { get; set; }
    public int Model { get; set; }
    /// <summary>Dialogue portrait (interface/icon/&lt;Photo&gt;.tga) when the model has no icon of its own; null = the model id.</summary>
    public int? Photo { get; set; }
    /// <summary>The 0.70 name: the key every lookup matches on (Generator.NpcNames.cs).</summary>
    public string Name { get; set; } = "";
    /// <summary>Personal name players see ("Nico"; data/game/npc-names.csv); null = the 0.70 name.</summary>
    public string? PersonalName { get; set; }
    /// <summary>Title under the personal name ("Skill Tutor"); null = none.</summary>
    public string? Title { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public string Greeting { get; set; } = "";
    /// <summary>Heading faced (tenths of a degree, 0 = +Z, clockwise); -1 = not set. See Generator.NpcGround.cs.</summary>
    public int Facing { get; set; } = -1;
    public List<OptionOut> Options { get; set; } = new();
    public SortedDictionary<int, List<string>>? Shop { get; set; }
    public int StuntCap { get; set; } = 10;
    public string Role { get; set; } = "";
    public string Source { get; set; } = "";
    public Dictionary<string, string>? ShopSources { get; set; }
    public List<ExtraOptionOut>? Extra { get; set; }
    /// <summary>Ids this person also had before two entries became one (Generator.StoryJournal070 MergeDoubledPersons070).</summary>
    public List<int>? FormerIds { get; set; }
}

public sealed class MonsterOut
{
    public int Id { get; set; }
    public int Scene { get; set; }
    public int Model { get; set; }
    public string Name { get; set; } = "";
    public int Level { get; set; }
    public int Hp { get; set; }
    /// <summary>Seconds before an open-world kill returns (tier and level band, Generator.Respawn.cs [estimate]); absent: the
    /// server's World.RespawnSeconds. Instance copies and summoned adds never return (server rule).</summary>
    public int? RespawnSeconds { get; set; }
    /// <summary>Upper end of the respawn: the server draws RespawnSeconds..RespawnMaxSeconds (gaps3 stopwatch ranges).</summary>
    public int? RespawnMaxSeconds { get; set; }
    /// <summary>Kills that return before the spot stays empty for the run (Pyramid mini-bosses: 3); absent = no limit.</summary>
    public int? RespawnLimit { get; set; }
    /// <summary>Also returns inside an instance copy (the Pirate Lair's mini-bosses), until the monster named RespawnUntil dies.</summary>
    public bool? RespawnInCopies { get; set; }
    public string? RespawnUntil { get; set; }
    /// <summary>Seconds the corpse stays on the ground (gaps3 stopwatch); absent = the server rule.</summary>
    public int? CorpseSeconds { get; set; }
    /// <summary>Kill EXP (2005 17173 table, else the gaps3 kill EXP curve by level and rank): paid on the kill, and per hit as
    /// damage / max HP x kill EXP (RESEARCH_GAPS3.md Q3).</summary>
    public int? KillExp { get; set; }
    /// <summary>AI target priority 血少: turns on the lowest-HP player in reach (else the nearest / the attacker).</summary>
    public bool? TargetLowestHp { get; set; }
    /// <summary>Poison level of the 17173 table (0 = does not poison); absent = unknown (the server's name rule).</summary>
    public int? PoisonLevel { get; set; }
    /// <summary>0 normal, 1 elite, 2 boss: the HP factor and the respawn tier (not written).</summary>
    [JsonIgnore] public int Tier { get; set; }
    public int Attack { get; set; }
    public int Defence { get; set; }
    public int Hit { get; set; }
    public int Dodge { get; set; }
    public bool Aggressive { get; set; }
    /// <summary>Added to fill the wilds (MonsterDefinition.Further); absent = no.</summary>
    public bool? Further { get; set; }
    public bool Flees { get; set; }
    public int Gold { get; set; }
    /// <summary>Upper end of the silver drop (research ranges); the server rolls Gold..GoldMax.</summary>
    public int? GoldMax { get; set; }
    /// <summary>Own loot table in resources.json (research drops).</summary>
    public string? Loot { get; set; }
    /// <summary>Key of the boss rule (research070.json Bosses) the server's boss tick applies to this monster.</summary>
    public string? Boss { get; set; }
    /// <summary>Dormant add: stays away until the boss of this key summons it (wave or second phase); never respawns.</summary>
    public string? SummonedBy { get; set; }
    /// <summary>The quests this one counts for (MonsterDefinition.OnlyFor); absent = all.</summary>
    public List<int>? OnlyFor { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public string Source { get; set; } = "";
}

public sealed class CreatureOut
{
    public int Model { get; set; }
    public string Name { get; set; } = "";
    public string? NameKey { get; set; }
    public string NameSource { get; set; } = "";
    public string? Animation { get; set; }
    public float? Height { get; set; }
    public float? Radius { get; set; }
}

public sealed class GoodsOut
{
    public int Photo { get; set; }
    public int Price { get; set; }
    public int Heal { get; set; }
    /// <summary>Stamina it gives (articles of our own that give any); null = none.</summary>
    public int? Sp { get; set; }
    /// <summary>What an NPC shop charges when it differs from Price (gatherables at the BBO live price, Generator.BotEconomy070); null = Price.</summary>
    public int? ShopPrice { get; set; }
}
