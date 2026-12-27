using System.Numerics;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>
/// The marker of a land exit (the 0.70 gate 4000190 with its anchor and ring of light, or the door's own model) stands on the
/// ground a player walks on. Several map marks lie in the wall or the doorway of their building, a little off the walk patch:
/// the ring was drawn half inside the wall, and with no ground under it the Unity client had no height of its own for it
/// (owner report 2026-12-23: the Quanzhou Port tavern's ring hung about 2 m up the door). A marker off the walk patch, on a
/// closed cell of the movement grid or with scenery through it moves to the nearest place where a person can stand and that the
/// arrivals of the scene reach [our addition: 0.70 draws no marker on land]. Markers that already stand on open ground, on
/// steps, slopes, piers and bridges too, stay where they are; every marker takes the height of the walk patch under it.
/// </summary>
public sealed partial class Generator
{
    /// <summary>Metres a marker may move to open ground; further away it would be another place.</summary>
    private const float MarkerReach = 8f;

    private void StandMarkersOnTheGround()
    {
        int moved = 0;
        foreach (IGrouping<int, LinkOut> group in _links.Where(l => !l.Sail && (l.Radius > 0f || l.Model > 0) && IsLandScene(l.Scene))
                     .GroupBy(l => l.Scene).OrderBy(g => g.Key).ToList())
        {
            SceneInfo scene = _scenes[group.Key];
            if (scene.Surface is not { } surface) continue;
            var arrivals = _links.Where(l => l.TargetScene == group.Key).Select(l => (l.TargetX, l.TargetZ)).Append((scene.SpawnX, scene.SpawnZ)).ToList();
            SpawnGround? ground;
            try { ground = SpawnGround.Build(_client.Resources.ResourceRoot, group.Key, arrivals, camps: false); }
            catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException) { continue; }
            if (ground == null) continue;
            // a floor at sea level (islands, a few rooms) does not bound the players' moves: only the walk patch itself counts
            bool bounded = SceneNavigation.ForMovement(_client.Resources.ResourceRoot, group.Key, atSea: false, camps: false) != null;
            foreach (LinkOut link in group.OrderBy(l => l.Id))
            {
                float? floor = surface.HeightAt(link.X, link.Z);
                if (floor is { } y && (!bounded || ground.Body.Check(link.X, link.Z, y) is StandingGround.Fault.None or StandingGround.Fault.Tight))
                {
                    if (MathF.Abs(link.Y - y) > 0.05f) link.Y = R2(y);
                    continue;
                }
                // room for the whole ring (1 m) when there is some close by, else for a person
                bool clear(float x, float z) => !_npcs.Any(n => n.Scene == link.Scene && Vector2.Distance(new(n.X, n.Z), new(x, z)) < 1.5f);
                bool stands(float x, float z) => surface.HeightAt(x, z) != null && clear(x, z);
                Vector2? spot = !bounded ? NearestFloor(surface, link.X, link.Z, clear)
                    : (ground.Nearest(link.X, link.Z, 1f, stands, 3f) ?? ground.Nearest(link.X, link.Z, 0.5f, stands, MarkerReach)) is { } at ? new Vector2(at.X, at.Z) : null;
                if (spot is not { } open)
                {
                    _notes.Add($"marker {link.Id} '{link.Name}' ({link.Scene} -> {link.TargetScene}) at ({link.X}, {link.Z}) has no open ground within {MarkerReach} m");
                    continue;
                }
                string was = $"({link.X}, {link.Z})";
                (link.X, link.Y, link.Z) = (R2(open.X), R2(surface.HeightAt(open.X, open.Y)!.Value), R2(open.Y));
                link.Evidence += $"; marker moved from {was} (in a wall or off the walk patch) to the open ground beside it [our addition]";
                moved++;
                StepOutOf(link, ground.Grid, scene);
            }
        }
        _notes.Add($"land exits: {moved} markers moved out of a wall or from beside the walk patch onto open ground");
    }

    /// <summary>The nearest point with walk patch under it and half a metre around it.</summary>
    private static Vector2? NearestFloor(Surface surface, float x, float z, Func<float, float, bool> accept)
    {
        for (float r = 0.25f; r <= MarkerReach; r += 0.25f)
            for (int i = 0; i < 32; i++)
            {
                float px = x + r * MathF.Cos(i * MathF.PI / 16f), pz = z + r * MathF.Sin(i * MathF.PI / 16f);
                bool floor = surface.HeightAt(px, pz) != null;
                for (int k = 0; floor && k < 8; k++) floor = surface.HeightAt(px + 0.5f * MathF.Cos(k * MathF.PI / 4f), pz + 0.5f * MathF.Sin(k * MathF.PI / 4f)) != null;
                if (floor && accept(px, pz)) return new Vector2(px, pz);
            }
        return null;
    }

    /// <summary>The ways into a scene must not set the player down inside the circle of an exit that has moved.</summary>
    private void StepOutOf(LinkOut door, NavGrid grid, SceneInfo scene)
    {
        if (door.Radius <= 0f) return;
        foreach (LinkOut back in _links.Where(l => l.Scene == door.TargetScene && l.TargetScene == door.Scene && !l.Sail))
        {
            Vector2 arrival = new(back.TargetX, back.TargetZ), centre = new(door.X, door.Z);
            float distance = Vector2.Distance(arrival, centre);
            if (distance > door.Radius + 0.5f) continue;
            Vector2 away = distance < 0.1f ? Vector2.UnitX : Vector2.Normalize(arrival - centre);
            // straight away from the door first, then to either side (a cave mouth leaves only one way)
            foreach ((int turn, float step) in new[] { 0, 30, -30, 60, -60, 90, -90, 120, -120, 150, -150, 180 }
                         .SelectMany(t => Enumerable.Range(0, 10).Select(i => (t, door.Radius + 1.5f + 0.5f * i))))
            {
                Vector2 p = centre + Vector2.Transform(away, Matrix3x2.CreateRotation(turn * MathF.PI / 180f)) * step;
                if (!grid.IsWalkable(p.X, p.Y) || !grid.LineOfSight(door.X, door.Z, p.X, p.Y)) continue;
                // not into somebody (the Cruz Docker stands by his gate)
                if (_npcs.Any(n => n.Scene == back.TargetScene && Vector2.Distance(new(n.X, n.Z), p) < 1.5f)) continue;
                Vector3 ground = scene.Ground(p.X, p.Y, back.TargetY);
                (back.TargetX, back.TargetY, back.TargetZ) = (R2(ground.X), R2(ground.Y), R2(ground.Z));
                back.Evidence += "; arrival outside the moved door circle [our addition]";
                break;
            }
        }
    }
}
