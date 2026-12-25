using System.Numerics;

namespace OpenVCO.ContentGen;

/// <summary>
/// Two suburb roads whose map marks lie far outside the walk patch (Semarang suburb 90 m, Mogadishu port 290 m). The server
/// moves these ends when it loads the links (SceneLinks.CorrectLandExits, same positions), but auto path and the bots read
/// the file itself (WorldAtlas) and walked at the old marks. The file now holds the corrected ends. Done last, when
/// the file is written: the monsters of a suburb are placed from its arrival and stay where they are. 0.70 [estimated
/// positions on the measured walk patches]. Both gates stand at their 0.70 world pin now (Generator.ExitPins070.cs); this only
/// catches an end that would still lie out there.
/// </summary>
public sealed partial class Generator
{
    /// <summary>The arrivals moved out of bushes and walls (<see cref="Curated.ArrivalSpots"/>).</summary>
    private void ArriveInTheOpen()
    {
        foreach (((int from, int to), Vector2 spot) in Curated.ArrivalSpots)
        {
            List<LinkOut> links = _links.Where(l => l.Scene == from && l.TargetScene == to).ToList();
            if (links.Count == 0) throw new InvalidOperationException($"arrival spot {from} -> {to}: no such link");
            foreach (LinkOut link in links)
            {
                float floor = GroundOf(_scenes[to])?.FloorAt(spot.X, spot.Y) ?? link.TargetY;
                (link.TargetX, link.TargetY, link.TargetZ) = (R2(spot.X), R2(floor), R2(spot.Y));
                link.Evidence += "; arrival moved to open ground [estimated]";
            }
        }
    }

    private void KeepGatesOnOpenGround()
    {
        foreach (LinkOut link in _links)
        {
            bool gate = false, arrival = false;
            switch (link.Scene, link.TargetScene)
            {
                case (1043002, 1043999) when link.X > 250: // Mogadishu port
                    (link.X, link.Y, link.Z) = (0, 5.17f, -35);
                    gate = true;
                    break;
                case (1043999, 1043002) when link.TargetX > 250:
                    (link.TargetX, link.TargetY, link.TargetZ) = (10, 5.25f, -35);
                    arrival = true;
                    break;
                case (1051999, 1051002) when link.Z < -450: // Semarang suburb
                    (link.X, link.Y, link.Z) = (-47.5f, 6.12f, -429);
                    gate = true;
                    break;
                case (1051002, 1051999) when link.TargetZ < -450:
                    (link.TargetX, link.TargetY, link.TargetZ) = (-41, 6.12f, -428);
                    arrival = true;
                    break;
            }
            if (gate || arrival) link.Evidence += $"; {(gate ? "gate" : "arrival")} moved onto the walk patch [estimated]";
        }
    }
}
