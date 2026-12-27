using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>Which side a ship of a quest battle sails on (SeaWorld.QuestBattles).</summary>
public enum SeaBattleSide
{
    /// <summary>Not a quest-battle ship.</summary>
    None,
    /// <summary>Fights the captain (and his allies).</summary>
    Enemy,
    /// <summary>Sails with the captain: fights his enemies by herself, can be sunk, never by him.</summary>
    Ally,
}

/// <summary>A ship of a quest battle: an NPC ship of a pirate rank and kind (SeaContent.Pirate) under its own name.</summary>
public sealed class SeaBattleShip
{
    public string Name { get; set; } = "";
    public int Rank { get; set; } = 1;
    public string Kind { get; set; } = "Raiding";
    /// <summary>How many ships of this kind.</summary>
    public int Count { get; set; } = 1;
    /// <summary>False: she does not fight (salt boats, fishing boats, a merchant to be boarded).</summary>
    public bool Fights { get; set; } = true;
    /// <summary>The battle is won when every ship marked so is gone (sunk or taken). None marked: every fighting enemy.</summary>
    public bool MustFall { get; set; }
    /// <summary>The deck level of her crew and captain (0: her rank's); a smaller crew (0: her rank's).</summary>
    public int Level { get; set; }
    public int Sailors { get; set; }
    /// <summary>Hull and guns as a share of her rank and kind (100: as the same ships elsewhere).</summary>
    public int HullPercent { get; set; } = 100;
    public int CannonsPercent { get; set; } = 100;
    /// <summary>A 0.70 hull model other than her rank's (0: her rank's).</summary>
    public int Model { get; set; }
    /// <summary>The name of her captain on the boarding deck (empty: "Captain of ...", as for other ships).</summary>
    public string Captain { get; set; } = "";
    /// <summary>That captain's own 0.70 figure (0: her rank's, for some ranks a young woman).</summary>
    public int CaptainModel { get; set; }
    /// <summary>A ship to be boarded, not sunk: no cannon, ram, mine or fire takes her below 10 % hull and crew; there she lies
    /// still and can be boarded (SeaNpcDefinition.KeepAfloatPercent).</summary>
    public bool KeepAfloat { get; set; }
    /// <summary>"White" or "Black" sails (empty: white for allies and fishing boats, black for enemies that fight).</summary>
    public string Sails { get; set; } = "";
}

/// <summary>A wave of a quest battle: its ships come when the fighting ships of the wave before are gone, or on a trigger.</summary>
public sealed class SeaBattleWave
{
    public List<SeaBattleShip> Ships { get; set; } = [];
    /// <summary>Told to the captain when the wave comes.</summary>
    public string Message { get; set; } = "";
    /// <summary>The wave comes this many seconds after the one before at the latest (0: only when that one is beaten).</summary>
    public int AfterSeconds { get; set; }
    /// <summary>The wave comes as soon as the first shot of the battle has landed on an enemy ship.</summary>
    public bool OnFirstHit { get; set; }
    /// <summary>Seconds between the fighting ships of this wave: the first comes at once, each next one this much later
    /// (0: all at once). Spreads the enemy's fire for a weaker captain and lengthens the fight without more hull.</summary>
    public int StaggerSeconds { get; set; }
    /// <summary>The non-fighting enemy ships already afloat can no longer be fired on, and sail away.</summary>
    public bool Protect { get; set; }
    /// <summary>An ally that drops out of the fight when the wave comes (badly hit, not sunk), and what is told then.</summary>
    public string AllyOut { get; set; } = "";
    public string AllyOutMessage { get; set; } = "";
}

/// <summary>
/// A quest battle at sea (company quests: Battle steps, and the named ships of Board steps): the captain sails to the spot on
/// the world map, says yes, and fights it in a private open-sea copy with his party only. Data: data/game/sea-battles.json;
/// rules and pacing: docs/sea-combat.md "Quest battles".
/// </summary>
public sealed class SeaBattleDefinition
{
    /// <summary>The quest's TargetName: the battle's name ("the salt fleet off Corsica"), or the ship's name for a Board step.</summary>
    public string Name { get; set; } = "";
    /// <summary>"Battle" (won by the battle, QuestKind.Battle) or "Board" (one named ship to be taken, QuestKind.Board).</summary>
    public string Kind { get; set; } = "Battle";
    public int Map { get; set; } = 1000001;
    public float X { get; set; }
    public float Z { get; set; }
    /// <summary>How near the spot the captain must sail for the question (world-map units).</summary>
    public float Radius { get; set; } = 30f;
    public string Question { get; set; } = "";
    public string Begin { get; set; } = "";
    public string Won { get; set; } = "";
    /// <summary>Board: told when the ship sinks instead of being taken.</summary>
    public string Sunk { get; set; } = "";
    /// <summary>Seconds before the spot asks again after a battle that was not won (Board: after the ship sank).</summary>
    public int ReturnSeconds { get; set; } = 60;
    /// <summary>Seconds of breath between a beaten wave and the next one (its announcement comes at once).</summary>
    public int BreathSeconds { get; set; } = 8;
    /// <summary>Damage of the allies' broadsides in percent of the same guns' (the captain does the fighting).</summary>
    public int AllyDamagePercent { get; set; } = 50;
    public List<SeaBattleShip> Allies { get; set; } = [];
    public List<SeaBattleWave> Waves { get; set; } = [];
    public string Source { get; set; } = "";

    public bool Board => string.Equals(Kind, "Board", StringComparison.OrdinalIgnoreCase);
}

public sealed class SeaBattleBook
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, (DateTime Stamp, SeaBattleBook Book)> Loaded = [];

    private sealed class FileShape
    {
        public List<SeaBattleDefinition> Battles { get; set; } = [];
    }

    public List<SeaBattleDefinition> Battles { get; init; } = [];

    /// <summary>The battle or named ship a quest's TargetName names (QuestNames.Matches), or null.</summary>
    public SeaBattleDefinition? Find(string name)
        => name.Length == 0 ? null : Battles.FirstOrDefault(b => QuestNames.Matches(name, b.Name) || QuestNames.Matches(b.Name, name));

    /// <summary>The ship names a Board step can count (QuestCompletability, the journal).</summary>
    public IEnumerable<string> ShipNames => Battles.SelectMany(b => b.Waves).SelectMany(w => w.Ships).Select(s => s.Name).Where(n => n.Length > 0).Distinct();

    public static SeaBattleBook For(EmulatorSettings settings)
    {
        string path = settings.Resolve("data\\game\\sea-battles.json");
        lock (Gate)
        {
            DateTime stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (Loaded.TryGetValue(path, out var cached) && cached.Stamp == stamp) return cached.Book;
            var book = new SeaBattleBook();
            if (File.Exists(path))
            {
                try
                {
                    FileShape shape = JsonSerializer.Deserialize<FileShape>(File.ReadAllText(path), EmulatorSettings.Json) ?? new FileShape();
                    book = new SeaBattleBook { Battles = shape.Battles };
                }
                catch (Exception exception)
                {
                    Log.Warn("Sea", $"sea-battles.json unreadable: {exception.Message}");
                }
            }
            Loaded[path] = (stamp, book);
            return book;
        }
    }
}
