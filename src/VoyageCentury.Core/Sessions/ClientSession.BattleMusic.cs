using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Battle music at sea (Soldier96 rc8 AUDIO-02: "the battle music didnt trigger"). Every 0.70 scene ini names a peace and a
/// battle track (SOUNDPEACE / SOUNDATTACK, e.g. scenes/1024003.ini 1011_1 / 1024_1; the open-sea scene 1900001 1042_1) and the
/// OpenVCO client plays the battle track while the server flags a battle with the script "BattleMusic 1" (VcoAudio.ServerBattle,
/// WorldController). The server never sent it. Now the flag is on while the ship is in a sea battle: off the world map, not
/// sunk, and an NPC ship is after her or she was attacked within LeaveSceneLockSeconds; off when that ends, when she sinks or
/// leaves the scene. [client data: the tracks; server: when a battle counts. The original client's DSceneMan never switched
/// to SOUNDATTACK in the traces of docs/original-client-reference.md, so this is an OpenVCO addition on 0.70 data.]
/// </summary>
public sealed partial class ClientSession
{
    private bool _battleMusic;
    private (int Scene, int Copy) _battleMusicScene;

    /// <summary>True while the client has been told to play the scene's battle track.</summary>
    public bool BattleMusicOn => _battleMusic;

    /// <summary>Whether the ship is in a sea battle now (see the class summary).</summary>
    public bool InSeaBattle
    {
        get
        {
            if (!InWorld || !AtSea || OnOcean || SeaSunk || AwaitingReturn || Mover == null) return false;
            if (_attackedAt != 0 && Environment.TickCount64 - _attackedAt < LeaveSceneLockSeconds * 1000L) return true;
            return Sea.InScene(Scene, Copy).Any(ship => !ship.Dead && !ship.Gone && ship.Target == this);
        }
    }

    /// <summary>Once a second: tells the client when the battle music starts or stops (only on a change, and again in each
    /// new scene, where the client starts with the peace track).</summary>
    public void TickBattleMusic()
    {
        bool on = InSeaBattle;
        bool moved = _battleMusicScene != (Scene, Copy);
        if (moved)
        {
            _battleMusicScene = (Scene, Copy);
            // a flag left on from the last scene is cleared (the client keeps the script flag over a scene change)
            if (_battleMusic && !on) Send(SeaPackets.BattleMusic(false), "(battle music ends: new scene)");
            _battleMusic = false;
        }
        if (on == _battleMusic) return;
        _battleMusic = on;
        Send(SeaPackets.BattleMusic(on), on ? "(battle music)" : "(battle music ends)");
    }
}
