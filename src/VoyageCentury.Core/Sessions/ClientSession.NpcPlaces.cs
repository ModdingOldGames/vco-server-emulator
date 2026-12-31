using OpenVCO.Formats.Scenes;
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
            .Where(npc => SamePlace(StreetOf(npc.Scene), StreetOf(Scene)) && !(npc.Doorkeeper && OpensRooms) && RoomStates.Finds(this, npc) && !Context.Data.Scenes.IsSea(npc.Scene) && Events.Visible(npc) && !IsHiddenVaultChest(npc))
            .OrderBy(npc => npc.Scene).ThenBy(npc => npc.Id)
            .ToList();
    }

    /// <summary>One port; a story's room is a place of its own (the rooms' numbers follow each other).</summary>
    private bool SamePlace(int a, int b) => a == b || !RoomFile.IsRoom(a) && !RoomFile.IsRoom(b) && Gameplay.SamePort(a, b);

    /// <summary>
    /// The scene a house belongs to: for a company's house the one its door is in, so that the people of East India House are found
    /// from London's streets (by a client that can go in). The rooms of a story (a copy for each party) are not listed: they are found by the story.
    /// </summary>
    private int StreetOf(int scene)
        => (OpensRooms || IsBot) && RoomCatalog.Load(Context.Settings).Of(scene) is { Door: { } door } && !RoomCatalog.Private(scene) ? door.Scene : scene;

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
            Clip(npc.PersonalName), Clip(npc.Title), Clip(Companies.Of(npc.Id)?.Name ?? ""),
        }));
    }

    /// <summary>The table's strings carry at most 255 bytes.</summary>
    private static string Clip(string text) => text.Length <= 255 ? text : text.Substring(0, 255);
}
