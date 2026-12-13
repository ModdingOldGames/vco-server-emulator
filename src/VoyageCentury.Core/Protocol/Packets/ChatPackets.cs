namespace VoyageCentury.Core.Protocol.Packets;

public static class ChatPackets
{
    public static byte[] Chat(int speakerId, string text) => ServerPackets.Chat(speakerId, text);

    public static byte[] SystemMessage(string text, SystemMessageKind kind = SystemMessageKind.Information) => ServerPackets.SystemMessage(text, kind);

    public static byte[] Script(int objectId, string text, int secondObjectId = 0) => ServerPackets.Script(objectId, text, secondObjectId);

    public static byte[] Effect(int objectId, string effect, float x = 0, float y = 0, float z = 0)
        => ServerPackets.Effect(objectId, effect, x, y, z);

    public static byte[] FloatingText(int objectId, string text, uint colour, string? effect = null, float x = 0, float y = 0, float z = 0)
        => ServerPackets.FloatingText(objectId, text, colour, effect, x, y, z);

    public static byte[] MessageBox(string text) => Script(0, "MBox " + text);

    public static byte[] PlaySound(string name) => Script(0, "PlaySound " + name);

    public static byte[] ServiceChat(string sender, string text) => ServerPackets.ServiceChat(sender, text);

    /// <summary>NPC dialogue. Options go out as <see cref="DialogueEntry.PlainOption"/>: the beta prefixes type-2 options with
    /// numtostring.ini [DlgNpcMenu] ("|" in the English client), type 3 is the same clickable option without it.</summary>
    public static byte[] NpcDialogue(int objectId, IEnumerable<(DialogueEntry Type, int Number, string Text)> entries)
        => ServerPackets.NpcDialogue(objectId, entries.Select(entry => new DialogueLine(
            entry.Type == DialogueEntry.Option ? DialogueEntry.PlainOption : entry.Type, entry.Number, entry.Text)).ToList());

    /// <summary>Closes the NPC menu window (dialogue and the shop/warehouse windows opened from it).</summary>
    public static byte[] CloseMenu() => Script(0, "CloseMenu");
}
