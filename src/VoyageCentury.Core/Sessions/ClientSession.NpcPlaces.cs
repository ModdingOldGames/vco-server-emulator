using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Find NPC (OpenVCO feature): the server tells the client where it shows the NPCs of the player's city group (every land
/// scene sharing the scene's place number: the city, its port, suburbs and interiors), as the Npc_Places table
/// (ProgressTables.NpcPlaces). The client's own copy of the content may be older than the server's (a regenerated set
/// moves NPCs and shifts their ids) or missing (a remote server), and it lacks the NPCs only the server makes (event
/// envoys, the Apothecary, rulers at their map pins). Sent on entering a scene (EnterScene) when the list differs from
/// what the client has.
/// </summary>
public sealed partial class ClientSession
{
    private string _npcPlacesSent = "";

    /// <summary>The NPCs of this scene's city group the player can see and talk to (event NPCs only while their event runs).</summary>
    public List<NpcDefinition> GroupNpcs()
    {
        int group = Scene / 1000;
        if (Scene <= 0 || group == 1000) return [];
        return Context.Data.Npcs.Values
            .Where(npc => Gameplay.SamePort(npc.Scene, Scene) && !(npc.Doorkeeper && OpensRooms) && RoomStates.Finds(this, npc) && !Context.Data.Scenes.IsSea(npc.Scene) && Events.Visible(npc) && !IsHiddenVaultChest(npc))
            .OrderBy(npc => npc.Scene).ThenBy(npc => npc.Id)
            .ToList();
    }

    public void SendNpcPlaces()
    {
        List<NpcDefinition> npcs = GroupNpcs();
        string signature = string.Join(";", npcs.Select(npc => $"{npc.Id}:{npc.Scene}:{npc.X:F1}:{npc.Z:F1}:{npc.PersonalName}:{npc.Title}"));
        if (signature == _npcPlacesSent) return;
        _npcPlacesSent = signature;
        SendTable(ProgressTables.NpcPlaces, npcs.Select(npc => new object[]
        {
            npc.Id, npc.Scene, npc.X, npc.Z, Clip(npc.Name),
            Clip(string.Join(",", npc.Options.Select(option => option.Action.ToString()).Distinct())),
            Clip(npc.PersonalName), Clip(npc.Title),
        }));
    }

    /// <summary>The table's strings carry at most 255 bytes.</summary>
    private static string Clip(string text) => text.Length <= 255 ? text : text.Substring(0, 255);
}
