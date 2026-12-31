using OpenVCO.Bots.Knowledge;
using OpenVCO.Formats.Misc;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Personal names and titles of the NPCs (docs/npc-names.md, data/game/npc-names.csv): every person has a name, the 0.70
/// name stays the key, a name is not given twice in one city, and the lookups that match 0.70 names keep working.
/// </summary>
[Collection("server")]
public sealed class NpcNamesTests(ServerFixture fixture)
{
    private static string TablePath => Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", NpcNameTable.FileName);

    private static List<NpcNameRow> Table => NpcNameTable.Read(TablePath);

    [Fact]
    public void Table_round_trips_and_quotes_commas()
    {
        var rows = new List<NpcNameRow>
        {
            new() { Id = "29133", City = "Athens", Scene = 1024001, Original = "Aiolia, King of Athens", Name = "Aiolia", Title = "King of Athens", Source = "0.70 name" },
            new() { Id = "event:x", City = "Oslo", Scene = 1001001, Original = "Say \"hi\"", Name = "", Title = "", Source = "not a person" },
        };
        string path = TestFolders.New("npcnames", ".csv");
        try
        {
            NpcNameTable.Write(path, rows);
            List<NpcNameRow> back = NpcNameTable.Read(path);
            Assert.Equal(rows.Select(r => (r.Id, r.City, r.Scene, r.Original, r.Name, r.Title, r.Source)), back.Select(r => (r.Id, r.City, r.Scene, r.Original, r.Name, r.Title, r.Source)));
        }
        finally { File.Delete(path); }
        Assert.Equal("Nico, Skill Tutor", NpcNameTable.Label("Nico", "Skill Tutor", "Skill Tutor"));
        Assert.Equal("Nico the Skill Tutor", NpcNameTable.Called("Nico", "Skill Tutor", "Skill Tutor"));
        Assert.Equal("Jarolim", NpcNameTable.Label("Jarolim", "", "Jarolim"));
        Assert.Equal("Skill Tutor", NpcNameTable.Label("", "", "Skill Tutor"));
    }

    [Fact]
    public void Every_person_has_a_name_unique_in_his_city_and_a_title_or_none_on_purpose()
    {
        List<NpcNameRow> table = Table;
        Assert.NotEmpty(table);
        Assert.All(table, r => Assert.True(r.Original.Length > 0, r.Id + " has no 0.70 name"));
        Assert.Equal(table.Count, table.Select(r => r.Id).Distinct().Count());
        foreach (NpcNameRow r in table)
        {
            if (r.Source == "not a person") { Assert.Equal("", r.Name); continue; }
            Assert.True(r.Name.Length > 0, $"{r.Id} {r.Original} has no personal name");
            Assert.True(r.Name.All(c => c < 128), $"{r.Id} {r.Name}: the 0.70 fonts have ASCII only");
            // a pooled name stands for a role: that role is his title
            if (r.Source.StartsWith("pool", StringComparison.Ordinal)) Assert.True(r.Title.Length > 0, $"{r.Id} {r.Original} has no title");
        }
        // a name is given once per city; a 0.70 person listed twice (or as the ruler at his court) is the same person
        foreach (var same in table.Where(r => r.Name.Length > 0).GroupBy(r => (r.City, r.Name.ToLowerInvariant())).Where(g => g.Count() > 1))
            Assert.True(same.All(r => !r.Source.StartsWith("pool", StringComparison.Ordinal)), $"{same.First().Name} twice in {same.Key.City}: {string.Join(", ", same.Select(r => r.Id + " " + r.Original))}");
    }

    [ClientInstallFact]
    public void The_server_names_every_NPC_and_keeps_the_070_name()
    {
        GameData data = fixture.Server!.Context.Data;
        var rows = Table.ToDictionary(r => r.Id);
        // the bounty boards are things, not persons; the people of the companies' stories (898...) bring name and title along in companies.json
        foreach (NpcDefinition npc in data.Npcs.Values.Where(n => n.Board.Length == 0 && n.Id / 1000 != 898
                     && n.Id is not (>= OverlandBook.FirstPerson and <= OverlandBook.LastFoe))) // the people of the expeditions: their road's file names them
        {
            Assert.True(npc.Name.Length > 0);
            string id = data.Events.NpcIds.TryGetValue(npc.Id, out var e) ? "event:" + e.Npc.Key : npc.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(rows.TryGetValue(id, out NpcNameRow? row), $"{npc.Id} {npc.Name} is not in {NpcNameTable.FileName}");
            Assert.True(row!.Original == npc.Name && row.Name == npc.PersonalName && row.Title == npc.Title,
                $"{npc.Id} {npc.Name} in {npc.Scene}: named {npc.PersonalName}, {npc.Title}; the table has {row.Original} in {row.Scene}: {row.Name}, {row.Title}");
        }
        // Athens: the 0.70 names stay the keys, players see the person
        NpcDefinition tutor = data.Npcs[100];
        Assert.Equal("Skill Tutor", tutor.Name);
        Assert.Equal("Skill Tutor", tutor.Title);
        Assert.NotEqual(tutor.Name, tutor.Shown);
        Assert.Equal($"{tutor.PersonalName}, Skill Tutor", tutor.Label);
        Assert.Equal($"{tutor.PersonalName} the Skill Tutor", tutor.Called);
        NpcDefinition verne = Assert.Single(data.Npcs.Values, n => n.Name == "Verne (Profession Mentor)");
        Assert.Equal("Verne", verne.PersonalName);
        Assert.Equal("Profession Mentor", verne.Title);
        // the Apothecary, made by the server, is named too
        Assert.False(string.IsNullOrEmpty(data.Npcs[GameData.ApothecaryId].PersonalName));
    }

    /// <summary>
    /// One person per spot: two NPCs of the same name (0.70 name or the name players see) never stand together in one
    /// scene. The server-placed rulers (rules.json Nobility.Courts) once stood on top of the 0.70 story NPC of the same
    /// person (Prince Toulson 958001 on Toulson 29206 in Istanbul; Mandin, Queen Elizabeth, Gustav, Takahisa Tokugawa).
    /// </summary>
    [ClientInstallFact]
    public void No_two_identical_NPCs_stand_at_the_same_spot()
    {
        GameData data = fixture.Server!.Context.Data;
        static string Key(string text) => text.Trim().ToLowerInvariant();
        var twins = new List<string>();
        foreach (var scene in data.Npcs.Values.Where(npc => npc.Hidden.Length == 0).GroupBy(npc => npc.Scene))
        {
            NpcDefinition[] here = scene.OrderBy(npc => npc.Id).ToArray();
            for (int i = 0; i < here.Length; i++)
                for (int j = i + 1; j < here.Length; j++)
                {
                    NpcDefinition a = here[i], b = here[j];
                    bool sameName = Key(a.Name) == Key(b.Name) || Key(a.Shown) == Key(b.Shown) && a.Title == b.Title;
                    float distance = MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
                    // on an expedition two mules or two guests may stand side by side, and one man may be there before and after something happens
                    if (a.Id >= OverlandBook.FirstPerson && a.Id <= OverlandBook.LastFoe && (a.Model != b.Model || distance > 1f || !Together(a.When, b.When))) continue;
                    if (sameName && distance < 3f) twins.Add($"{a.Id} and {b.Id} {a.Label} in {scene.Key}, {distance:0.0} m apart");
                }
        }
        Assert.True(twins.Count == 0, "the same person twice at one spot: " + string.Join("; ", twins));
        // every ruler is one NPC that keeps both jobs: the title option and his 0.70 story tasks
        foreach (int id in new[] { 29206, 29193, 29239, 29246, 29251 })
        {
            NpcDefinition ruler = data.Npcs[id];
            Assert.True(data.Courts.ContainsKey(id), $"{id} {ruler.Name} holds no court");
            Assert.Contains(ruler.Options, option => option.Action == DialogueAction.Nobility);
            Assert.Contains(ruler.Options, option => option.Action == DialogueAction.Quests);
        }
    }

    /// <summary>Whether both conditions can hold at once: no state is asked for with values that share none.</summary>
    private static bool Together(OpenVCO.Formats.Scenes.RoomWhen a, OpenVCO.Formats.Scenes.RoomWhen b) =>
        !a.Terms.Any(x => b.Terms.Any(y => x.State == y.State && !x.Values.Intersect(y.Values).Any()));

    [ClientInstallFact]
    public void Quest_texts_name_the_quest_NPCs_as_players_see_them()
    {
        GameData data = fixture.Server!.Context.Data;
        NpcDefinition docker = data.Npcs.Values.First(n => n.Name == "Docker" && n.PersonalName.Length > 0);
        Assert.Equal($"Ask {docker.PersonalName} the Dockmaster about ships.", NpcNames.Personalize("Ask the Docker about ships.", [docker]));
        Assert.Equal($"Ask {docker.PersonalName} the Dockmaster.", NpcNames.Personalize($"Ask {docker.PersonalName} the Dockmaster.", [docker]));
        Assert.Equal("Dockers everywhere.", NpcNames.Personalize("Dockers everywhere.", [docker]));
    }

    [Fact]
    public void Bots_read_the_names_and_still_find_NPCs_by_their_070_names()
    {
        WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"));
        Assert.Contains(atlas.Npcs, n => n.Name == "Skill Tutor" && n.Scene == 1024001);
        AtlasNpc tutor = atlas.Npcs.First(n => n.Name == "Skill Tutor" && n.Scene == 1024001);
        Assert.False(string.IsNullOrEmpty(tutor.PersonalName));
        Assert.Equal("Skill Tutor", tutor.Title);
        Assert.StartsWith(tutor.PersonalName, tutor.Label);
        Assert.Contains(atlas.NpcsIn(1024001), n => n.Name == "Docker" || n.Name == "Skill Tutor");
    }
}
