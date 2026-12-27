using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The land monsters by id, and those of one scene without a search through all of them (<see cref="InScene"/>): the monster
/// tick, the area stunts and the pets ask for a scene many times a second. A monster's scene does not change once it is in
/// here; deck fights and bounties add and remove theirs while the server runs.
/// </summary>
public sealed class MonsterTable : IReadOnlyDictionary<int, MonsterDefinition>
{
    private readonly Dictionary<int, MonsterDefinition> _byId = [];
    private readonly Dictionary<int, MonsterDefinition[]> _byScene = [];

    public MonsterTable() { }

    public MonsterTable(IReadOnlyDictionary<int, MonsterDefinition> monsters)
    {
        foreach ((int id, MonsterDefinition monster) in monsters) _byId.Add(id, monster);
        foreach (IGrouping<int, MonsterDefinition> scene in _byId.Values.GroupBy(m => m.Scene)) _byScene[scene.Key] = scene.ToArray();
    }

    /// <summary>The monsters of a scene in the order they were added. The array is replaced, never changed, when one comes or
    /// goes: a loop over it may add and remove monsters.</summary>
    public IReadOnlyList<MonsterDefinition> InScene(int scene) => _byScene.TryGetValue(scene, out MonsterDefinition[]? monsters) ? monsters : [];

    public MonsterDefinition this[int id]
    {
        get => _byId[id];
        set
        {
            Remove(id);
            _byId[id] = value;
            _byScene[value.Scene] = [.. InScene(value.Scene), value];
        }
    }

    public bool Remove(int id)
    {
        if (!_byId.Remove(id, out MonsterDefinition? monster)) return false;
        _byScene[monster.Scene] = InScene(monster.Scene).Where(m => !ReferenceEquals(m, monster)).ToArray();
        return true;
    }

    public int Count => _byId.Count;
    public Dictionary<int, MonsterDefinition>.KeyCollection Keys => _byId.Keys;
    public Dictionary<int, MonsterDefinition>.ValueCollection Values => _byId.Values;
    IEnumerable<int> IReadOnlyDictionary<int, MonsterDefinition>.Keys => _byId.Keys;
    IEnumerable<MonsterDefinition> IReadOnlyDictionary<int, MonsterDefinition>.Values => _byId.Values;
    public bool ContainsKey(int id) => _byId.ContainsKey(id);
    public bool TryGetValue(int id, [MaybeNullWhen(false)] out MonsterDefinition monster) => _byId.TryGetValue(id, out monster);
    public IEnumerator<KeyValuePair<int, MonsterDefinition>> GetEnumerator() => _byId.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
