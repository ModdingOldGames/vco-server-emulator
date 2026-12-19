using System.Numerics;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>
/// A door into an interior (tavern, church, shop room) whose map mark sits inside the building, off the walk grid the server
/// moves players on: the server widens the reach of such a link to the nearest open ground plus a coast margin
/// (ClientSession.LinkReach, made for harbour exits), so a player walking at the door from the street in front of it never
/// "enters" its circle and nothing happens (rc10: five stand-in taverns, Bordeaux, Lisbon, Hormuz, Calicut and Nagasaki).
/// The door point moves to the nearest open ground within its radius, which is the doorstep of the same building [our
/// addition: 0.70 draws the mark at the sign]; the way back out, if it now lands inside the door circle, steps out of it.
/// </summary>
public sealed partial class Generator
{
    private void KeepDoorsOnOpenGround()
    {
        string resources = _client.Resources.ResourceRoot;
        int moved = 0;
        foreach (IGrouping<int, LinkOut> group in _links.Where(l => !l.Sail && l.Radius > 0f && string.IsNullOrEmpty(l.Instance)
                     && _scenes.TryGetValue(l.TargetScene, out SceneInfo? to) && to.Kind == "interior"
                     && _scenes.TryGetValue(l.Scene, out SceneInfo? from) && from.Kind is not ("ocean" or "offshore"))
                     .GroupBy(l => l.Scene).OrderBy(g => g.Key).ToList())
        {
            NavGrid? grid;
            try { grid = SceneNavigation.ForMovement(resources, group.Key, atSea: false); }
            catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException) { continue; }
            if (grid == null) continue;
            SceneInfo scene = _scenes[group.Key];
            foreach (LinkOut door in group.OrderBy(l => l.Id))
            {
                if (grid.IsWalkable(door.X, door.Z)) continue;
                int cells = (int)MathF.Ceiling(door.Radius / grid.CellSize);
                if (grid.NearestWalkable(door.X, door.Z, cells) is not { } open
                    || Vector2.Distance(new(open.X, open.Z), new(door.X, door.Z)) > door.Radius)
                {
                    _notes.Add($"door {door.Id} '{door.Name}' ({door.Scene} -> {door.TargetScene}) at ({door.X}, {door.Z}) is off the walk grid with no open ground within its radius");
                    continue;
                }
                Vector3 at = scene.Ground(open.X, open.Z, door.Y);
                string was = $"({door.X}, {door.Z})";
                (door.X, door.Y, door.Z) = (R2(at.X), R2(at.Y), R2(at.Z));
                door.Evidence += $"; moved from {was} inside the building to the open ground in front of it [our addition]";
                moved++;
                // the room's way back must not set the player down inside the door circle
                foreach (LinkOut back in _links.Where(l => l.Scene == door.TargetScene && l.TargetScene == door.Scene && !l.Sail))
                {
                    Vector2 arrival = new(back.TargetX, back.TargetZ), centre = new(door.X, door.Z);
                    float distance = Vector2.Distance(arrival, centre);
                    if (distance > door.Radius + 0.5f) continue;
                    Vector2 away = distance < 0.1f ? Vector2.UnitX : Vector2.Normalize(arrival - centre);
                    for (float step = door.Radius + 1.5f; step <= door.Radius + 6f; step += 0.5f)
                    {
                        Vector2 p = centre + away * step;
                        if (!grid.IsWalkable(p.X, p.Y)) continue;
                        Vector3 ground = scene.Ground(p.X, p.Y, back.TargetY);
                        (back.TargetX, back.TargetY, back.TargetZ) = (R2(ground.X), R2(ground.Y), R2(ground.Z));
                        back.Evidence += "; arrival outside the moved door circle [our addition]";
                        break;
                    }
                }
            }
        }
        _notes.Add($"interior doors: {moved} moved from inside their building onto the open ground in front of it");
    }
}
