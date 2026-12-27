using System.Numerics;
using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The way back from an arena (land, sea, team, cup and Roman; players' report 2026-12-24, ARENA-02: a fighter from Seville
/// came out in Athens). The place a fighter goes in from is kept with the character, so it also holds after a logout or a
/// crash inside. Where it is not known he comes out beside the Arena Manager, never in the start town.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Before the journey into an arena: remember where the fighter stands (scene, x, height, z).</summary>
    public void NoteArenaWayIn()
    {
        Character.ArenaReturn = null; // an old one must not lead this fighter elsewhere
        if (Copy != 0 || Mover == null) return;
        (float x, float z) = Mover.Now();
        Character.ArenaReturn = [Scene, x, Height, z];
    }

    /// <summary>Where the fighter comes out: the place he went in from, else beside the Arena Manager.</summary>
    public (int Scene, Vector3 At) ArenaWayOut()
    {
        if (Character.ArenaReturn is { Length: 4 } way && Context.Data.Scenes.Exists((int)way[0]))
            return ((int)way[0], new Vector3(way[1], way[2], way[3]));
        if (Context.Data.Npcs.Values.FirstOrDefault(npc => npc.Extra.Any(option => option.Option == ArenaLandOption)) is { } manager)
            return (manager.Scene, OnOpenGround(manager.Scene, new Vector3(manager.X, manager.Y, manager.Z + 2f)));
        int port = Character.LastPort != 0 && Context.Data.Scenes.Exists(Character.LastPort) ? Character.LastPort : WorldSettings.StartScene;
        return (port, Context.Data.Scenes.SpawnPoint(port));
    }

    /// <summary>A match is on: the arena's way out (generated for visitors, "To Athens Port", 10 units from the start) is shut, so
    /// that nobody leaves the match by sailing or walking across it. "Return home" still gives it up.</summary>
    private bool ArenaShut => Scene is ArenaDirectory.LandArena or ArenaDirectory.SeaArena && ArenaDirectory.Of(Context).MatchOf(this) != null;

    /// <summary>Out of the arena, back to the way in.</summary>
    public void LeaveArena()
    {
        (int scene, Vector3 at) = ArenaWayOut();
        ForceLand = false;
        Travel(scene, at);
        Character.ArenaReturn = null;
    }
}
