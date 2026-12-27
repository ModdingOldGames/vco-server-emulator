using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// NPC-01: Crete pirates look like red-shirted European pirates and carry their weapons; the Christmas Priest wears the 0.70
/// city priests' clerical robe (3201048), not the red-coat guard model.
/// </summary>
[Collection("server")]
public sealed class NpcLooksTests
{
    private readonly ServerFixture _fixture;

    public NpcLooksTests(ServerFixture fixture) => _fixture = fixture;

    private static string Ini(int model) => Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "objects", model + ".ini");

    [Client070InstallFact]
    public void Crete_pirates_wear_red_european_models_with_weapon_slots()
    {
        var monsters = _fixture.Server!.Context.Data.Monsters.Values;
        var expected = new Dictionary<string, int>
        {
            ["Pirate Swordsman"] = 3205066, ["Pirate Saberer"] = 3205069, ["Pirate Sharp Shooter"] = 3205070, ["Pirate King"] = 3205180,
        };
        foreach ((string name, int model) in expected)
        {
            var crete = monsters.Where(m => m.Name == name && (m.Scene == 1004999 || m.Scene == 1505999)).ToList();
            Assert.NotEmpty(crete);
            Assert.All(crete, m => Assert.Equal(model, m.Model));
            Assert.Contains("[RightWeapon]", File.ReadAllText(Ini(model)));
        }
    }

    [Client070InstallFact]
    public void Armed_monsters_carry_a_weapon_object_of_the_client()
    {
        var monsters = _fixture.Server!.Context.Data.Monsters.Values;
        Assert.Equal(new MonsterArms.Arms(MonsterArms.Pistol, 5), MonsterArms.Of("Pirate Sharp Shooter"));
        Assert.Null(MonsterArms.Of("Black Widow"));
        foreach (var m in monsters.Where(m => MonsterArms.Of(m.Name) != null).DistinctBy(m => m.Name))
        {
            var arms = MonsterArms.Of(m.Name)!.Value;
            Assert.True(arms.RightHand != 0 || arms.LeftHand != 0, m.Name);
            foreach ((int weapon, string slot) in new[] { (arms.RightHand, "[RightWeapon]"), (arms.LeftHand, "[LeftWeapon]") })
            {
                if (weapon == 0) continue;
                Assert.True(File.Exists(Ini(weapon)), $"{m.Name}: weapon {weapon} has no ini");
                Assert.True(File.ReadAllText(Ini(m.Model)).Contains(slot), $"{m.Name}: model {m.Model} has no {slot}");
            }
        }
    }

    [Client070InstallFact]
    public void Aiolia_stands_on_the_landing_above_the_athens_steps()
    {
        // REP-01: at the guide's map point (66.4, -60.1) he stood half off the lowest step (24.99 m over a 24.6 m tread)
        var king = _fixture.Server!.Context.Data.Npcs[29133];
        Assert.StartsWith("Aiolia", king.Name);
        Assert.InRange(king.Y, 25.0f, 25.2f);
        // rc10: 2.5 m back from the top step's edge (walk grid x - z = 126.5), facing straight down the steps (north-west)
        Assert.InRange(king.X - king.Z, 128.9f, 131.5f);
        Assert.Equal(3150, king.Facing);
    }

    [Fact]
    public void The_christmas_priest_wears_the_priests_robe()
    {
        var priest = _fixture.Server!.Context.Data.Npcs.Values.Where(n => n.Name == "Priest" && n.Event.Length > 0).ToList();
        Assert.NotEmpty(priest);
        Assert.All(priest, p => Assert.Equal(3201048, p.Model));
    }
}
