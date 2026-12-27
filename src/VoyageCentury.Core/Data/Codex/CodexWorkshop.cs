using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data.Codex;

/// <summary>One place an article comes from, for the Workshop window (ClientSession.Workshop.cs). <see cref="Kind"/>: "sell" (Name the
/// merchant's own name, Title his trade), "hunt" (a creature), "gather" (Name the skill's key), "quest" (its title), "pirates"
/// or "codex" (the item's Codex page says more). <see cref="Go"/> leads there, for the client's Find NPC.</summary>
public sealed class WorkshopSource
{
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    public string Place { get; set; } = "";
    public int Level { get; set; }
    public CodexGo? Go { get; set; }
}

public sealed partial class CodexBook
{
    /// <summary>Scenes of one port and its suburb are near, then the ports by their distance on the world map, then the other
    /// map, then places without a port. On the high seas the ship's own position counts.</summary>
    private float FarFrom(int scene, int from, float x, float z)
    {
        if (scene == from) return 0;
        string place = PlaceOf(scene);
        if (_gameplay.SamePort(scene, from) || place == PlaceOf(from)) return 1;
        MarketPort? Port(int s, string name) => _gameplay.PortOf(s) ?? _gameplay.Ports.Find(p => p.Place == name);
        if (Port(scene, place) is not { } there) return 1_000_000;
        (int map, float hx, float hz) = Port(from, PlaceOf(from)) is { } here ? (here.Map, here.X, here.Z) : (from, x, z);
        if (there.Map != map) return 100_000;
        return 2 + MathF.Sqrt((there.X - hx) * (there.X - hx) + (there.Z - hz) * (there.Z - hz));
    }

    /// <summary>Where an article comes from, the nearest place of each kind first: merchant, field or vein, creature, task. What
    /// only the Codex page can tell (events, chests, shipyards ...) is one entry that leads there. Empty when nothing is known.</summary>
    public List<WorkshopSource> WorkshopSources(string item, int scene, float x, float z)
    {
        var found = new List<WorkshopSource>();
        float Far(int s) => FarFrom(s, scene, x, z);
        if (_soldBy.TryGetValue(item, out var sellers))
        {
            NpcDefinition npc = sellers.Select(s => _data.Npcs[s.Npc]).OrderBy(n => Far(n.Scene)).ThenBy(n => n.Id).First();
            found.Add(new WorkshopSource
            {
                Kind = "sell", Name = npc.Shown, Title = npc.Title.Length > 0 ? npc.Title : npc.Shown, Place = ClientSession.PortShown(PlaceOf(npc.Scene)),
                Go = new CodexGo { Id = npc.Id, Name = npc.Shown, Scene = npc.Scene, X = npc.X, Z = npc.Z },
            });
        }
        if (_gatheredAt.TryGetValue(item, out var nodes))
        {
            // the craft that works most places for it: ore is mined, and only now and then fished up
            var skill = nodes.GroupBy(n => n.Skill).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First();
            var near = skill.OrderBy(n => Far(n.Scene)).ToList();
            found.Add(new WorkshopSource
            {
                Kind = "gather", Name = skill.Key, Place = ClientSession.PortShown(PlaceOf(near[0].Scene)),
                Level = near[0].Gives.Where(g => g.Item == item).Select(g => g.Level).DefaultIfEmpty(1).Min(),
                Go = new CodexGo { Name = Name(item), Spots = near.Take(40).Select(n => new CodexSpot { Scene = n.Scene, X = n.X, Z = n.Z, Name = Name(item) }).ToArray() },
            });
        }
        var hunted = (_droppedBy.TryGetValue(item, out var drops) ? drops.Select(d => (d.Group, Chance: (double)d.Chance)) : [])
            .Concat(_drawingDrops.TryGetValue(item, out var papers) ? papers.Select(d => (d.Group, Chance: (double)d.Chance)) : [])
            .Concat(_outfitDrops.TryGetValue(item, out var worn) ? worn : [])
            .Select(d => (d.Chance, Spawns: _monsterGroups[d.Group].Where(m => !m.Guard && m.SummonedBy.Length == 0).ToList()))
            .Where(d => d.Spawns.Count > 0).ToList();
        if (hunted.Count > 0)
        {
            List<MonsterDefinition> spawns = hunted.OrderBy(d => d.Spawns.Min(m => Far(m.Scene))).ThenByDescending(d => d.Chance).ThenBy(d => d.Spawns[0].Level).First().Spawns
                .OrderBy(m => Far(m.Scene)).ToList();
            string name = Name(spawns[0].Name);
            found.Add(new WorkshopSource
            {
                Kind = "hunt", Name = name, Place = ClientSession.PortShown(PlaceOf(spawns[0].Scene)), Level = spawns[0].Level,
                Go = new CodexGo { Name = name, Spots = spawns.Take(40).Select(m => new CodexSpot { Scene = m.Scene, X = m.X, Z = m.Z, Name = name }).ToArray() },
            });
        }
        if (_rewardOf.TryGetValue(item, out var quests) && _quests.Find(quests[0]) is { } quest)
            found.Add(new WorkshopSource { Kind = "quest", Name = QuestTitle(quest), Go = quest.Giver > 0 && _data.Npcs.TryGetValue(quest.Giver, out NpcDefinition? giver) && NpcShown(giver)
                ? new CodexGo { Id = giver.Id, Name = giver.Shown, Scene = giver.Scene, X = giver.X, Z = giver.Z } : null });
        if (_shipLoot.ContainsKey(item)) found.Add(new WorkshopSource { Kind = "pirates" });
        if (_otherSources.ContainsKey(item)) found.Add(new WorkshopSource { Kind = "codex" });
        return found;
    }
}
