using VoyageCentury.Core.Data;
using System.Numerics;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Trails;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The outdoor maps of the overland expeditions: their file, their ground, and that nobody gets stuck on a map that ships.</summary>
public sealed class TrailTests
{
    /// <summary>12 x 12 metres, a step up in the east too steep to climb.</summary>
    private static RoomGround Field()
    {
        const int n = 13;
        var high = new float[n * n]; var closed = new bool[(n - 1) * (n - 1)];
        for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) high[r * n + c] = c >= 9 ? 2.5f : c * 0.1f;
        for (int r = 0; r < n - 1; r++) for (int c = 0; c < n - 1; c++) closed[r * (n - 1) + c] = c == 8;
        return new RoomGround(-6, -6, 1, n, n, high, closed);
    }

    [Fact]
    public void Ground_survives_its_text_and_is_walked_on_as_it_lies()
    {
        var room = new RoomFile { Room = 1995998, Name = "test-field", Kind = "trail", Ground = Field() };
        room.Places.Add(new RoomPlace { Name = "entrance", X = -4, Z = 0 });
        RoomFile again = RoomFile.Parse(room.Write().Split('\n'));
        Assert.True(again.IsTrail);
        for (float x = -5.9f; x < 5.9f; x += 0.37f)
            for (float z = -5.9f; z < 5.9f; z += 0.53f)
            {
                Assert.Equal(room.HeightAt(x, z) is null, again.HeightAt(x, z) is null);
                if (room.HeightAt(x, z) is float h) Assert.Equal(h, again.HeightAt(x, z)!.Value, 2);
            }
        Assert.Equal(0.25f, again.HeightAt(-3.5f, 1.2f)!.Value, 2);
        Assert.Null(again.HeightAt(2.5f, 0)); // the steep square
        NavGrid grid = again.Grid();
        Assert.True(grid.IsWalkable(-3.5f, 0));
        Assert.False(grid.IsWalkable(2.5f, 0));
        Assert.Null(grid.FindPath(-4, 0, 5, 0, goalSnapCells: 0)); // the step is a wall
    }

    [Fact]
    public void A_trail_file_reads_back_as_it_was_written()
    {
        var t = new TrailFile { Scene = 1995998, Name = "test-field", Title = "A Field", Hour = 16, Haze = 0.2f, Music = "1006_1.ogg", People = new Vector3(0.7f, 0.65f, 0.6f), Room = "room 1995998 test-field\n" };
        foreach (TrailLand land in new[] { t.Land, t.Around })
        {
            (land.X, land.Z, land.Step, land.Columns, land.Rows) = (-1, -1, 1, 3, 3);
            land.Height = [0, 10, -20, 30, 400, 50, 60, 70, -3000]; land.Light = Enumerable.Repeat(0xff808080u, 9).ToArray(); land.Hole = new bool[4];
            land.Layers.Add(new TrailLayer { Texture = "a.bmp", Folders = "SCENE", Metres = 4 });
            land.Layers.Add(new TrailLayer { Texture = "b.bmp", Folders = "SCENE", Metres = 5, Side = true, Share = [0, 255, 0, 128, 255, 0, 0, 0, 255] });
        }
        var body = new TrailMesh { Texture = "stone.bmp", Folders = "SCENE/024", When = "slab=there", Camera = true };
        for (int i = 0; i < 4; i++) { body.Add(new Vector3(i * 1.5f, i % 2, -i), Vector3.UnitY, new Vector2(i, i * 0.5f)); body.Rgba.Add(0xff402010u * 1); }
        body.Tri(0, 1, 2); body.Tri(1, 3, 2);
        t.Bodies.Add(body);
        t.Props.Add(new TrailProp { Id = "chest", When = "chest=shut|open", Thing = new TrailThing { Model = "object/4002036.gm", Folders = "object" }, At = new Vector3(1, 2, 3), Turn = 30, Scale = 0.8f, Camera = true, Light = [0xff808080, 0xffc0c0c0] });
        t.Lamps.Add(new TrailLamp { Kind = "flames", When = "fire=lit", At = Vector3.One, Range = 0.9f, Strength = 1 });
        t.Sounds.Add(new TrailSound { Sound = "SE4052", At = Vector3.One, Radius = 40 });
        t.Clicked["chest"] = 0;
        string path = Path.Combine(Path.GetTempPath(), "openvco-trail-" + Guid.NewGuid().ToString("N") + TrailFile.Extension);
        try
        {
            t.Save(path);
            Assert.Equal(t.Scene, TrailFile.SceneOf(path));
            TrailFile again = TrailFile.Load(path);
            Assert.Equal((t.Name, t.Title, t.Hour, t.Haze, t.Music, t.People, t.Room), (again.Name, again.Title, again.Hour, again.Haze, again.Music, again.People, again.Room));
            Assert.Equal(t.Land.Height, again.Land.Height);
            Assert.True(again.Land.Layers[1].Side);
            TrailMesh back = Assert.Single(again.Bodies);
            Assert.Equal((body.Texture, body.When, body.Camera, body.Cutout), (back.Texture, back.When, back.Camera, back.Cutout));
            Assert.Equal(body.Index, back.Index);
            for (int i = 0; i < 4; i++) Assert.True(Vector3.Distance(body.Pos[i], back.Pos[i]) < 0.001f);
            Assert.Equal(("chest=shut|open", 30f, 0.8f), (again.Props[0].When, again.Props[0].Turn, again.Props[0].Scale));
            Assert.Equal(("flames", "fire=lit"), (again.Lamps[0].Kind, again.Lamps[0].When));
            Assert.Equal(0, again.Clicked["chest"]);
            // a cliff's picture: one set of corners for the game, one for each side in a drawing without its shader
            Assert.Equal(5, again.Land.Meshes()[1].Side);
            Assert.True(again.Land.Meshes(flat: true)[1].Pos.Count >= again.Land.Meshes()[1].Pos.Count);
        }
        finally { File.Delete(path); }
    }

    /// <summary>Every map that ships: from the way in one gets to everybody, everything and every enemy's place, and no thing is out of reach.</summary>
    [Fact]
    public void Nobody_gets_stuck_on_a_trail_that_ships()
    {
        string folder = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "rooms", "trails");
        string[] files = Directory.GetFiles(folder, "*" + RoomFile.Extension, SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        var bad = new List<string>();
        foreach (string file in files)
        {
            RoomFile room = RoomFile.Parse(File.ReadAllLines(file));
            void Bad(string what) => bad.Add($"{room.Name}: {what}");
            if (!room.IsTrail || room.Ground == null) { Bad("is no trail"); continue; }
            if (room.Place("entrance") is not { } way || room.Place("packmaster") == null) { Bad("no entrance or no Packmaster"); continue; }
            NavGrid grid = room.Grid();
            bool[] home = OverlandReach.Home(grid, way);
            // a thing is looked at from beside it (a pot two metres wide), a place is stood on, but somebody may lie in a bed or sit in a pool:
            // he is spoken to from beside it (docs/design/expedition-writing.md, in=yes)
            foreach ((string name, float x, float z, int snap, float near) in room.Places.Select(p => (p.Name, p.X, p.Z, 5, 2.4f)).Concat(room.Triggers.Select(t => (t.Id, t.X, t.Z, 5, 2.4f))))
            {
                if (grid.FindPath(way.X, way.Z, x, z, goalSnapCells: snap) is not { } path)
                {
                    // behind a shut cage or door (the chief of Tourane): one speaks to him through the bars, from as near as to anybody else
                    if (!Enumerable.Range(0, home.Length).Any(i => home[i] && Vector2.Distance(new(grid.Center(i % grid.Width, i / grid.Width).X, grid.Center(i % grid.Width, i / grid.Width).Z), new(x, z)) <= near)) Bad($"no way to {name}");
                    continue;
                }
                (float X, float Z) end = path.Count > 0 ? path[^1] : (way.X, way.Z);
                if (Vector2.Distance(new(end.X, end.Z), new(x, z)) > near) Bad($"the way to {name} ends too far off");
            }
        }
        Assert.Empty(bad);
    }
}
