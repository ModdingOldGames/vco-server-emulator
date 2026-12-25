using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Ui;

namespace OpenVCO.Formats.Tests;

/// <summary>Every port dot of the sea charts has its name beside it (MAP-01: Genoa and Thassos were bare dots, because a name
/// without room to the right of its dot was hidden).</summary>
public class ChartLabelTests
{
    private const float TextHeight = 12f;

    [Fact]
    public void A_name_leaves_its_neighbour_free()
    {
        var dots = new (float X, float Y)[] { (100, 100), (120, 100), (195, 100) };
        var widths = new float[] { 40, 40, 40 };
        var spots = ChartLabels.Place(dots, widths, 200, 200);
        Assert.Equal(3, spots.Length);
        for (int i = 0; i < 3; i++)
            for (int k = 0; k < 3; k++)
                if (i != k)
                {
                    Assert.Equal(0f, ChartLabels.Overlap(dots[i].X + spots[i].X, dots[i].Y + spots[i].Y, 40, TextHeight, dots[k].X + spots[k].X, dots[k].Y + spots[k].Y, 40, TextHeight));
                    Assert.Equal(0f, ChartLabels.Overlap(dots[i].X + spots[i].X, dots[i].Y + spots[i].Y, 40, TextHeight, dots[k].X - 4, dots[k].Y - 4, 8, 8));
                }
        // at the edge of the chart the name turns inwards
        Assert.True(dots[2].X + spots[2].X + 40 <= 200, "the last name runs off the chart");
    }

    [Fact]
    public void A_name_with_room_stays_to_the_right_of_its_dot()
    {
        var spot = Assert.Single(ChartLabels.Place(new (float X, float Y)[] { (50, 50) }, new float[] { 40 }, 200, 200));
        Assert.True(spot.X > ChartLabels.Dot);
        Assert.Equal(-TextHeight / 2, spot.Y);
    }

    /// <summary>The two real charts at the size a 1024 x 768 screen shows them. A letter of the 12 px window font is 4.2 px wide
    /// on average (VcoFonts: 41 letters measure 171 px); 4.6 and 5.0 stand for wider names.</summary>
    [Theory]
    [InlineData(1000001, 4.2f)]
    [InlineData(1000003, 4.2f)]
    [InlineData(1000001, 4.6f)]
    [InlineData(1000003, 4.6f)]
    [InlineData(1000001, 5f)]
    [InlineData(1000003, 5f)]
    [InlineData(1000001, 3.8f)]
    public void Every_port_name_of_the_real_charts_can_be_read(int chart, float perLetter)
    {
        if (!ClientInstall.Available070) return;
        using var _ = ClientInstall.Use070();
        const float size = 728;
        IniFile ini = IniFile.Load(ClientInstall.Resource($"ini/window/map/{chart}.ini"));
        UiLibrary lib = UiLibrary.Load(ClientInstall.Locator);
        IniSection g = ini.Global;
        float cx = g.GetFloat("centerx") ?? 0, cz = g.GetFloat("centerz") ?? 0, w = g.GetFloat("width") ?? 1, h = g.GetFloat("height") ?? 1;
        var dots = new List<(float X, float Y)>();
        var names = new List<string>();
        for (int i = 0; i < (g.GetInt("mark_count") ?? 0); i++)
        {
            if (g.GetFloat($"mark{i}.x") is not { } x || g.GetFloat($"mark{i}.y") is not { } z) continue;
            string name = lib.Text.Get(g.Get($"mark{i}.name") ?? "") ?? "";
            Assert.True(name.Length > 0, $"mark {i} of {chart} has no name");
            // UiData.MapUv of the Unity client
            dots.Add(((1f - (x - cx) / w) * size, (1f - (z - cz) / h) * size));
            names.Add(name);
        }
        Assert.True(dots.Count >= 10, $"only {dots.Count} ports");
        float[] widths = names.Select(n => n.Length * perLetter).ToArray();
        var spots = ChartLabels.Place(dots, widths, size, size);
        Assert.Equal(dots.Count, spots.Length);
        var faults = new List<string>();
        for (int i = 0; i < spots.Length; i++)
        {
            float area = widths[i] * TextHeight, covered = 0;
            for (int k = 0; k < spots.Length; k++)
                if (k != i) covered += ChartLabels.Overlap(dots[i].X + spots[i].X, dots[i].Y + spots[i].Y, widths[i], TextHeight, dots[k].X + spots[k].X, dots[k].Y + spots[k].Y, widths[k], TextHeight);
            if (covered > area * 0.1f) faults.Add($"{names[i]}: {covered / area:P0} under other names");
            // nor may it stand at another port's dot ("Corsica" stood beside the dot of Bordeaux)
            float own = ChartLabels.Away(dots[i].X + spots[i].X, dots[i].Y + spots[i].Y, widths[i], TextHeight, dots[i]);
            for (int k = 0; k < spots.Length; k++)
                if (k != i && ChartLabels.Away(dots[i].X + spots[i].X, dots[i].Y + spots[i].Y, widths[i], TextHeight, dots[k]) is var other && other < own && other < 8f)
                    faults.Add($"{names[i]}: {other:0} px from the dot of {names[k]}, {own:0} px from its own");
            // nor may the line to a name that stands apart run over another dot (dots that all but touch apart)
            for (int k = 0; k < spots.Length; k++)
                if (k != i && own > ChartLabels.Dot + ChartLabels.Tied && Math.Max(Math.Abs(dots[k].X - dots[i].X), Math.Abs(dots[k].Y - dots[i].Y)) > 5f && ChartLabels.LineAway(spots[i].X, spots[i].Y, widths[i], TextHeight, (dots[k].X - dots[i].X, dots[k].Y - dots[i].Y)) < 3f)
                    faults.Add($"{names[i]}: its line runs over the dot of {names[k]}");
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }
}
