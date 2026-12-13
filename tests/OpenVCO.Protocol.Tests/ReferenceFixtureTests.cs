using System.Text.Json;
using OpenVCO.Protocol;
using Xunit;

namespace OpenVCO.Protocol.Tests;

/// <summary>
/// Compares against packets produced by the C++ reference server (vco-game-server data/contracts/packet-fixtures.json),
/// read from the sibling checkout at test time. Skipped when the checkout is absent.
/// </summary>
public sealed class ReferenceFixtureTests
{
    private static readonly string? FixturePath = Find();

    private static string? Find()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "vco-game-server", "data", "contracts", "packet-fixtures.json");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static List<(string Operation, JsonElement Arguments, byte[] Bytes)> Fixtures()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(FixturePath!));
        return document.RootElement.EnumerateArray()
            .Select(item => (item.GetProperty("operation").GetString()!, item.GetProperty("arguments").Clone(), Convert.FromHexString(item.GetProperty("hex").GetString()!)))
            .ToList();
    }

    public sealed class ReferenceFactAttribute : FactAttribute
    {
        public ReferenceFactAttribute()
        {
            if (FixturePath == null) Skip = "vco-game-server checkout with data/contracts/packet-fixtures.json not found next to this repository";
        }
    }

    [ReferenceFact]
    public void Fixed_messages_match_reference_bytes()
    {
        var fixtures = Fixtures();
        Assert.Equal(fixtures.Single(f => f.Operation == "handshake").Bytes, ServerPackets.Handshake());
        Assert.Equal(fixtures.Single(f => f.Operation == "verify").Bytes, ServerPackets.VerifyPicture());
        Assert.Equal(fixtures.Single(f => f.Operation == "script").Bytes, ServerPackets.Script(0, "LogoutOK"));
        Assert.Equal(fixtures.Single(f => f.Operation == "play-action").Bytes, ServerPackets.PlayAction(1, 80, attack: true));
        Assert.Equal(fixtures.Single(f => f.Operation == "floating-text").Bytes, ServerPackets.FloatingText(200, "-12", 16744448, "wound", 18, 0.1f, 6));
        HandshakeMessage handshake = ServerMessages.Handshake(ServerPackets.Handshake());
        Assert.False(handshake.Scrambled);
    }

    [ReferenceFact]
    public void Placement_fixtures_parse_and_rebuild_identically()
    {
        var fixtures = Fixtures();
        byte[] place = fixtures.Single(f => f.Operation == "place").Bytes;
        PlacementMessage p = ServerMessages.Placement(place);
        Assert.Equal(place, ServerPackets.PlaceObject(p.ObjectId, p.X, p.Y, p.Z, p.DestX, p.DestZ, p.Speed + 0.001f, p.Action, p.Orient, p.DestOrient, p.Turn));

        byte[] move = fixtures.Single(f => f.Operation == "move").Bytes;
        PlacementMessage m = ServerMessages.Placement(move);
        Assert.Equal(move, ServerPackets.MoveObject(m.ObjectId, m.DestX, m.DestZ, m.Speed + 0.001f, m.DestOrient, m.Action, m.Turn));
    }

    [ReferenceFact]
    public void Table_fixtures_parse_and_rebuild_identically()
    {
        var fixtures = Fixtures();
        var tables = new Dictionary<string, TableDefinition>();
        int checkedCount = 0;
        foreach ((string operation, JsonElement arguments, byte[] bytes) in fixtures)
        {
            if (operation == "table-create")
            {
                TableDefinition table = ServerMessages.TableCreate(bytes).Table;
                Assert.Equal(bytes, ServerPackets.TableCreate(table));
                tables[table.Name] = table;
                checkedCount++;
            }
            else if (operation == "table-rows")
            {
                TableDefinition table = tables[arguments.GetProperty("name").GetString()!];
                TableRowsMessage rows = ServerMessages.TableRows(bytes, table);
                Assert.Equal(bytes, ServerPackets.TableRows(table, rows.Rows.ToList()));
                checkedCount++;
            }
            else if (operation == "table-cell")
            {
                TableDefinition table = tables[arguments.GetProperty("name").GetString()!];
                var cell = ServerMessages.TableCells(bytes, table).Cells.Single();
                Assert.Equal(bytes, ServerPackets.TableUpdateCell(table, cell.Row, cell.Column, cell.Value));
                checkedCount++;
            }
        }
        Assert.True(checkedCount >= 100, $"only {checkedCount} table fixtures checked");
    }

    [ReferenceFact]
    public void Character_list_and_create_info_fixtures_parse()
    {
        var fixtures = Fixtures();
        CharacterListMessage list = ServerMessages.CharacterList(fixtures.Single(f => f.Operation == "characters").Bytes);
        Assert.Equal("Parity_A", list.Slots[0]!.Name);
        CreateInfoMessage info = ServerMessages.CreateInfo(fixtures.Single(f => f.Operation == "create-info").Bytes);
        Assert.Equal(2, info.Roles.Count);
        Assert.True(info.Cities.Count > 0);
    }
}
