using System.Numerics;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>Two corrections the BBO survey of 2026-12-25 allows (docs/research/bbo-deep/quests.md, "Checkpoint 20261225T0655Z").</summary>
public sealed partial class Generator
{
    /// <summary>The deck a sea battle is boarded on. It is entered from the ship, never on foot.</summary>
    private const int BoardingDeck = 1016014;

    /// <summary>
    /// The deck is numbered like a room of Barcelona, so the fallback for scenes without an entrance gave it a door in the
    /// suburb. The links are taken out after all are numbered, so every other link keeps its id.
    /// </summary>
    private void RemoveBoardingDeckDoors()
    {
        int removed = _links.RemoveAll(l => l.Scene == BoardingDeck || l.TargetScene == BoardingDeck);
        _notes.Add($"boarding deck {BoardingDeck}: {removed} land doors removed (entered by boarding only)");
    }

    /// <summary>
    /// The Madagascar Cave: the 0.70 files mark neither the way out nor where one arrives, so both stood at the scene's centre.
    /// BBO's cave is the same map; its arrival point and exit are used where our walk grid allows them.
    /// </summary>
    private void PlaceMadagascarCaveDoor()
    {
        const int cave = 1503018;
        if (!_scenes.TryGetValue(cave, out SceneInfo? scene)) return;
        NavGrid? grid = SceneNavigation.ForMovement(_client.Resources.ResourceRoot, cave, atSea: false, camps: false);
        Vector3 arrive = scene.Ground(1.9f, 189.1f, scene.SpawnY), exit = scene.Ground(-6.28f, 206.64f, scene.SpawnY);
        LinkOut? old = _links.FirstOrDefault(l => l.TargetScene == cave);
        if (grid == null || old == null) return;
        bool open = grid.IsWalkable(arrive.X, arrive.Z), way = grid.FindPath(old.TargetX, old.TargetZ, arrive.X, arrive.Z) is { Count: > 0 };
        if (!open || !way || grid.NearestWalkable(exit.X, exit.Z, (int)MathF.Ceiling(3f / grid.CellSize)) == null)
        {
            _notes.Add($"Madagascar Cave: BBO's door not used (arrival walkable {open}, way to the centre {way})");
            return;
        }
        const string why = "position from BBO's cave, the same map (docs/research/bbo-deep/quests.md) [medium]";
        foreach (LinkOut into in _links.Where(l => l.TargetScene == cave))
        {
            (into.TargetX, into.TargetY, into.TargetZ) = (R2(arrive.X), R2(arrive.Y), R2(arrive.Z));
            into.Evidence += $"; arrival {why}";
        }
        foreach (LinkOut back in _links.Where(l => l.Scene == cave))
        {
            (back.X, back.Y, back.Z) = (R2(exit.X), R2(exit.Y), R2(exit.Z));
            back.Evidence = $"{why}; way back of link {old.Id}"; // a place now, no longer an invented one (Generator.ExitPins070)
        }
        _notes.Add("Madagascar Cave: arrival and exit at BBO's places");
    }
}
