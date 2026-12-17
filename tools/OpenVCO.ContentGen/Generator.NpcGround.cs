using System.Text.RegularExpressions;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>
/// Last placement pass over the NPCs: every generated NPC of a land scene must stand where a person can stand
/// (<see cref="StandingGround"/>: open ground of the walk grid the server moves players on, no wall, post or stall counter
/// through the body). About 180 NPCs were placed near the scene spawn by guess, and map marks, which the 0.70 client draws
/// at shop signs and doors, put others inside buildings; in Athens Pamafes stood half inside the stall wall across from the
/// blacksmith (user report 2026-12-12). A guessed position is moved for any fault, including standing pressed against the
/// edge of the walk patch; a sourced one (a map mark, a position marked [high]) only when it is off the walk grid or inside
/// scene geometry, and its Source says so. The new spot is the nearest good one, more than
/// <see cref="HandClearance"/> from every hand-made NPC (the server drops a generated NPC standing within 6 m of one) and
/// <see cref="NpcSpacing"/> from the other NPCs. Hand-made NPCs (data/game/npcs.json) are only reported.
/// </summary>
public sealed partial class Generator
{
    private const float HandClearance = 6.5f;
    private const float NpcSpacing = 1.5f;

    private static readonly Regex SourcedPosition = new(@"(^|; )map mark '|position[^;]*\[high\]", RegexOptions.Compiled);

    /// <summary>
    /// Sourced NPCs whose pin is off the walk patch beside a raised walkway, where the nearest open ground (the rule below) is
    /// the walkway and not the street: the street-level spot next to the pin, read from the scene's walk patch.
    /// </summary>
    private static readonly Dictionary<(int Scene, string Name), (float X, float Z, string Why)> StreetSpots = new()
    {
        // Istanbul City map mark 1026001.ini mark1 (13, 62) is off the walk patch; the nearest open cell (14, 62) is the 2 m wide
        // walkway at 7.5 m above the 4.5 m street (rc8 report: the Warehouse Manager stood on a balcony above the street)
        [(1026001, "Warehouse Manager")] = (17f, 62f, "is off the walk patch next to a raised walkway (7.5 m) above the street (4.5 m)"),
    };

    private void KeepNpcsOnOpenGround()
    {
        string resources = _client.Resources.ResourceRoot;
        List<HandNpc> hand = HandNpcs();
        int moved = 0, movedSourced = 0, stuck = 0, faced = 0, facedWall = 0;
        foreach (IGrouping<int, NpcOut> scene in _npcs.GroupBy(n => n.Scene).OrderBy(g => g.Key).ToList())
        {
            StandingGround? ground;
            try { ground = StandingGround.Build(resources, scene.Key); }
            catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException) { continue; }
            if (ground == null) continue;
            var handHere = hand.Where(h => h.Scene == scene.Key).ToList();
            foreach (HandNpc npc in handHere)
            {
                StandingGround.Fault fault = ground.Check(npc.X, npc.Z);
                if (fault == StandingGround.Fault.None) continue;
                string spot = ground.Nearest(npc.X, npc.Z) is { } open ? $"({open.X:F2}, {open.Z:F2})" : "none within 30 m";
                _notes.Add($"hand-made NPC {npc.Id} {npc.Name} ({scene.Key}) at ({npc.X}, {npc.Z}): {fault}; nearest good spot {spot} (edit data/game/npcs.json)");
            }
            foreach (HandNpc npc in handHere.Where(h => h.Facing < 0))
                _notes.Add($"hand-made NPC {npc.Id} {npc.Name} ({scene.Key}) has no Facing; open street: {ground.OpenFacing(npc.X, npc.Z)} (edit data/game/npcs.json)");
            foreach (NpcOut npc in scene.OrderBy(n => n.Id))
            {
                // the server drops a generated NPC that shares a hand-made one's name or spot: nothing to place
                if (handHere.Any(h => h.Name.Equals(npc.Name, StringComparison.OrdinalIgnoreCase))) continue;
                if (handHere.FirstOrDefault(h => Flat(h.X, h.Z, npc.X, npc.Z) <= 6f) is { } near)
                {
                    // a quest NPC on the spot of a hand-made NPC of another name would be dropped as its twin and its quests
                    // lose their giver (0.70 Traveling Explorer 28151, quests 189/190, pinned 4.9 m from the Athens Trader
                    // after the rc8 service pins): stand it just clear of the hand-made one instead
                    if (npc.Role != "quest") continue;
                    bool Clear(float x, float z) => handHere.All(h => Flat(h.X, h.Z, x, z) > HandClearance)
                        && scene.All(o => ReferenceEquals(o, npc) || Flat(o.X, o.Z, x, z) >= NpcSpacing);
                    if (ground.Nearest(npc.X, npc.Z, Clear) is not { } clear)
                    {
                        _notes.Add($"quest NPC {npc.Id} {npc.Name} ({scene.Key}) shares the spot of hand-made {near.Id} {near.Name} and has no free spot: the server drops it");
                        continue;
                    }
                    npc.Source += $"; the position ({npc.X:0.##}, {npc.Z:0.##}) was within 6 m of hand-made NPC {near.Id} {near.Name}: moved {Flat(npc.X, npc.Z, clear.X, clear.Z):0.0} m so the server keeps it [server]";
                    npc.X = clear.X;
                    npc.Z = clear.Z;
                    if (ground.FloorAt(clear.X, clear.Z) is float floor) npc.Y = MathF.Round(floor, 2);
                    moved++;
                    continue;
                }
                if (StreetSpots.TryGetValue((scene.Key, npc.Name), out (float X, float Z, string Why) street)
                    && ground.Check(street.X, street.Z) == StandingGround.Fault.None)
                {
                    npc.Source += $"; the position ({npc.X:0.##}, {npc.Z:0.##}) {street.Why}: moved to ({street.X:0.##}, {street.Z:0.##}) at street level [server, 0.70 walk patch]";
                    npc.X = street.X;
                    npc.Z = street.Z;
                    if (ground.FloorAt(street.X, street.Z) is float floor) npc.Y = MathF.Round(floor, 2);
                    moved++;
                    movedSourced++;
                    continue;
                }
                StandingGround.Fault fault = ground.Check(npc.X, npc.Z, npc.Y);
                bool sourced = SourcedPosition.IsMatch(npc.Source);
                if (fault == StandingGround.Fault.None || (sourced && fault == StandingGround.Fault.Tight)) continue;
                bool Free(float x, float z) => handHere.All(h => Flat(h.X, h.Z, x, z) > HandClearance)
                    && scene.All(o => ReferenceEquals(o, npc) || Flat(o.X, o.Z, x, z) >= NpcSpacing);
                if (ground.Nearest(npc.X, npc.Z, Free) is not { } spot)
                {
                    stuck++;
                    _notes.Add($"NPC {npc.Id} {npc.Name} ({scene.Key}) at ({npc.X}, {npc.Z}): {fault}, no good spot within 30 m");
                    continue;
                }
                float distance = Flat(npc.X, npc.Z, spot.X, spot.Z);
                string why = fault switch
                {
                    StandingGround.Fault.OffGrid => "off the walk patch (inside a building or wall)",
                    StandingGround.Fault.InsideGeometry => "inside scene geometry (wall, stall, post)",
                    _ => "pressed against the edge of the walk patch",
                };
                npc.Source += $"; {(sourced ? "the sourced position" : "the position")} ({npc.X:0.##}, {npc.Z:0.##}) was {why}: moved {distance:0.0} m to the nearest open ground [server, 0.70 walk patch and scene models]";
                npc.X = spot.X;
                npc.Z = spot.Z;
                if (ground.FloorAt(spot.X, spot.Z) is float y) npc.Y = MathF.Round(y, 2);
                moved++;
                if (sourced) movedSourced++;
            }
            // Facing: the 0.70 data has none (NPCs stood at heading 0, many with their nose in a wall: the Quanzhou tavern
            // keeper, user report 2026-12-12); each NPC looks into the most open direction, a wall never within 1.5 m ahead.
            foreach (NpcOut npc in scene.Where(n => n.Facing < 0))
            {
                if (ground.ClearAhead(npc.X, npc.Z, 0, npc.Y) < StandingGround.FacingClear) facedWall++;
                npc.Facing = ground.OpenFacing(npc.X, npc.Z, npc.Y);
                faced++;
            }
        }
        _notes.Add($"NPC standing ground: {moved} NPCs moved to open ground ({movedSourced} of them from sourced positions), {stuck} left without a spot; "
                   + $"{faced} NPCs turned to the open street ({facedWall} faced a wall within {StandingGround.FacingClear} m at heading 0)");
        Console.WriteLine($"NPC standing ground: {moved} moved ({movedSourced} sourced), {stuck} without a spot; {faced} faced, {facedWall} were facing a wall");
    }

    private static float Flat(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
}
