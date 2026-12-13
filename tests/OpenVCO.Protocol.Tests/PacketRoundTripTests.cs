using OpenVCO.Protocol;
using Xunit;

namespace OpenVCO.Protocol.Tests;

public sealed class PacketRoundTripTests
{
    private static PropertySchema Schema()
    {
        var schema = new PropertySchema();
        schema.Define(
        [
            new PropertyDefinition { Name = "Name", Type = PropertyType.String },
            new PropertyDefinition { Name = "HP", Type = PropertyType.U32 },
            new PropertyDefinition { Name = "Level", Type = PropertyType.U16 },
            new PropertyDefinition { Name = "Dead", Type = PropertyType.U8 },
            new PropertyDefinition { Name = "PosX", Type = PropertyType.Float },
            new PropertyDefinition { Name = "Notes", Type = PropertyType.LongString },
        ]);
        return schema;
    }

    [Fact]
    public void Property_table_and_values_round_trip()
    {
        PropertySchema schema = Schema();
        byte[] table = ServerPackets.PropertyTable(schema.Definitions);
        var client = new PropertySchema();
        client.Define(ServerMessages.PropertyTable(table));
        Assert.Equal(schema.Definitions.Select(d => (d.Name, d.Type)), client.Definitions.Select(d => (d.Name, d.Type)));

        var values = new Dictionary<string, object> { ["Name"] = "Ana", ["HP"] = 120, ["Level"] = 7, ["Dead"] = 0, ["PosX"] = -1.5f, ["Notes"] = "x" };
        PropertiesMessage parsed = ServerMessages.Properties(ServerPackets.ObjectProperties(schema, 1234, values), client);
        Assert.Equal(1234, parsed.ObjectId);
        Assert.Equal("Ana", parsed.Values["Name"]);
        Assert.Equal(120L, parsed.Values["HP"]);
        Assert.Equal(7L, parsed.Values["Level"]);
        Assert.Equal(-1.5f, parsed.Values["PosX"]);
        Assert.Equal(ProtocolConstants.SelfObjectId, ServerMessages.Properties(ServerPackets.OwnProperties(schema, values), client).ObjectId);
    }

    [Fact]
    public void Character_list_round_trips()
    {
        var slot = new CharacterSlotInfo { Name = "Captain", Role = 3001001, Face = 3101001, Body = 3401001, Hat = 5, HairColor = 2, Hair = 1 };
        byte[] body = ServerPackets.CharacterList([slot]);
        Assert.Equal(ServerPackets.CharacterListSize, body.Length);
        CharacterListMessage list = ServerMessages.CharacterList(body);
        Assert.Equal(1, list.Count);
        Assert.Null(list.Slots[1]);
        Assert.Equal("Captain", list.Slots[0]!.Name);
        Assert.Equal(3101001, list.Slots[0]!.Face);
        Assert.Equal(1, list.Slots[0]!.Hair);
        Assert.Equal(-1, list.GamePoints);
    }

    [Fact]
    public void Bbo19_character_list_puts_slots_after_the_valid_string()
    {
        var slot = new CharacterSlotInfo { Name = "Captain", Role = 3001001, Face = 3101001 };
        byte[] body = ServerPackets.CharacterList([slot, slot], bbo19: true);
        Assert.Equal(0x2bb, body.Length);
        Assert.Equal(0, body[0x0f]); // empty role valid string
        Assert.Equal((byte)'C', body[0x13b]);
        Assert.Equal(3001001, BitConverter.ToInt32(body, 0x13b + 0x34));
        Assert.Equal(3101001, BitConverter.ToInt32(body, 0x13b + 0x38));
        Assert.Equal((byte)'C', body[0x13b + 0x60]);
        Assert.Equal(0, BitConverter.ToInt32(body, 0x13b + 0x5c)); // slot state: normal
    }

    [Fact]
    public void Placement_dialogue_chat_and_tables_round_trip()
    {
        PlacementMessage place = ServerMessages.Placement(ServerPackets.PlaceObject(1001, 1, 2, 3, 10, 20, 4f, 14, 100, 200, 0));
        Assert.Equal((1001, 1f, 2f, 3f, 10f, 20f, 4f, 14, 100, 200), (place.ObjectId, place.X, place.Y, place.Z, place.DestX, place.DestZ, place.Speed, place.Action, place.Orient, place.DestOrient));

        PlacementMessage move = ServerMessages.Placement(ServerPackets.MoveObject(7, 5, 6, 1.6f, 300, 12, 0));
        Assert.Equal((7, 5f, 6f, 12), (move.ObjectId, move.DestX, move.DestZ, move.Action));
        Assert.False(move.HasPosition);

        NpcDialogueMessage dialogue = ServerMessages.NpcDialogue(ServerPackets.NpcDialogue(120,
            [new DialogueLine(DialogueEntry.Text, 0, "Ahoy"), new DialogueLine(DialogueEntry.Option, 3, "Goodbye")]));
        Assert.Equal(120, dialogue.ObjectId);
        Assert.Equal("Goodbye", dialogue.Entries[1].Text);
        Assert.Equal(3, dialogue.Entries[1].Number);

        Assert.Equal("hi there", ServerMessages.Chat(ServerPackets.Chat(1000, "hi there")).Text);

        var table = new TableDefinition(27, "Skill", [new("Name", PropertyType.String), new("Level", PropertyType.U32)]);
        TableDefinition parsedTable = ServerMessages.TableCreate(ServerPackets.TableCreate(table)).Table;
        Assert.Equal("Skill", parsedTable.Name);
        TableRowsMessage rows = ServerMessages.TableRows(ServerPackets.TableRows(table, [new object[] { "Fencing", 3 }]), parsedTable);
        Assert.Equal("Fencing", rows.Rows[0][0]);
        Assert.Equal(3L, rows.Rows[0][1]);
        TableCellsMessage cells = ServerMessages.TableCells(ServerPackets.TableUpdateCell(table, 2, 1, 9), parsedTable);
        Assert.Equal((2, 1, (object)9L), cells.Cells[0]);
    }

    [Fact]
    public void Client_packets_parse_back()
    {
        Assert.Equal(("Pat", 1), (ClientMessages.EnterWorld(ClientPackets.EnterWorld("Pat", 1)).Account, ClientMessages.EnterWorld(ClientPackets.EnterWorld("Pat", 1)).Slot));
        Assert.Equal((4.5f, -2f), ClientMessages.Move(ClientPackets.Move(4.5f, -2f)));
        Assert.Equal((120, 0), ClientMessages.Interact(ClientPackets.Interact(120)));
        Assert.Equal((120, 3), ClientMessages.DialogueOption(ClientPackets.DialogueOption(120, 3)));
        TextRequest command = ClientMessages.Text(ClientPackets.Command("3DST 1.5 2", 77));
        Assert.Equal(("3DST 1.5 2", 77), (command.Text, command.TargetObjectId));
        Assert.Equal("hello", ClientMessages.Text(ClientPackets.Text("hello")).Text);
        TextRequest path = ClientMessages.Text(ClientPackets.NativePath([(1f, 2f), (3f, 4f)]));
        Assert.Equal([(1f, 2f), (3f, 4f)], path.Path!);
        CreateCharacterRequest create = ClientMessages.CreateCharacter(ClientPackets.CreateCharacter("Nina", 1, 2, 3, 4, 5));
        Assert.Equal("Nina", create.Name);
        Assert.Equal(new byte[] { 0, 1, 2, 3, 4, 5 }, create.Choices);
        Assert.Equal("Stop 1 2", "Stop " + TextCommands.Stop(1, 2)[5..]);
    }

    [Fact]
    public void Channel_chat_script_parses()
    {
        Assert.True(ScriptText.TryParseChannelChat("c 4 Old\u0003Sailor - Fair winds to all", out ChannelChatLine line));
        Assert.Equal((4, "Old Sailor", "", "Fair winds to all"), (line.Channel, line.Sender, line.Title, line.Text));
        Assert.True(ScriptText.TryParseChannelChat("c 0 Bob see you", out line));
        Assert.Equal((0, "Bob", "see you"), (line.Channel, line.Sender, line.Text));
    }
}
