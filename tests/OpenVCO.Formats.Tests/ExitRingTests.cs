using OpenVCO.Formats.Ui;
using Icon = OpenVCO.Formats.Ui.ExitRings.Icon;

namespace OpenVCO.Formats.Tests;

/// <summary>Every gate the server sends has one ring on the minimap and the town map, where it stands.</summary>
public class ExitRingTests
{
    private static List<(int Mark, int Gate)> Arrange((Icon, float, float, string)[] marks, params (float, float, string)[] gates) => ExitRings.Arrange(marks, gates);

    [Fact]
    public void A_gate_without_a_mark_gets_a_ring_and_the_others_stay() =>
        Assert.Equal(new[] { (-1, 1) }, Arrange(new[] { (Icon.Exit, 10f, 10f, "To Port"), (Icon.Other, 50f, 50f, "Skill Tutor") }, (11f, 10f, "To Port"), (51f, 50f, "To Istanbul Port")));

    [Fact]
    public void A_ring_far_from_its_gate_moves_to_it() =>
        Assert.Equal(new[] { (0, 0) }, Arrange(new[] { (Icon.Exit, -30f, -524f, "Go to  Semarang") }, (-48.8f, -430f, "Go to Semarang")));

    [Fact]
    public void Two_gates_of_one_name_keep_the_ring_each_is_nearest_to() =>
        Assert.Equal(new[] { (1, 0) }, Arrange(new[] { (Icon.Exit, 100f, 0f, "To City"), (Icon.Exit, 0f, 0f, "To City") }, (10f, 0f, "To City"), (101f, 0f, "To City")));

    [Fact]
    public void A_tavern_door_has_its_sign_and_no_ring() =>
        Assert.Empty(Arrange(new[] { (Icon.Building, 100f, 0f, "Tavern") }, (108f, 0f, "Tavern")));

    [Fact]
    public void Go_to_and_To_are_the_same_way() =>
        Assert.Equal(new[] { (0, 0) }, Arrange(new[] { (Icon.Exit, 4f, 1f, "Go to Beirut City") }, (40f, 18f, "To Beirut City")));

    [Fact]
    public void The_Docker_is_the_sign_of_the_door_to_the_sea_beside_him() =>
        Assert.Equal(new[] { (-1, 1) }, Arrange(new[] { (Icon.Docker, 0f, 0f, "Docker") }, (4f, 0f, "Set sail"), (9f, 0f, "To City")));

    [Fact]
    public void Icons_are_told_apart_by_their_place_in_the_picture()
    {
        Assert.Equal(Icon.Exit, ExitRings.IconOf(@"interface\part9.tga", new[] { 464, 1, 480, 17 }));
        Assert.Equal(Icon.Exit, ExitRings.IconOf(@"interface\part9.tga", ExitRings.Ring));
        Assert.Equal(Icon.Building, ExitRings.IconOf(@"interface\part9.tga", new[] { 369, 1, 386, 18 }));
        Assert.Equal(Icon.Other, ExitRings.IconOf(@"interface\part9.tga", new[] { 483, 1, 500, 18 }));
        Assert.Equal(Icon.Other, ExitRings.IconOf(null!, null!));
    }
}
