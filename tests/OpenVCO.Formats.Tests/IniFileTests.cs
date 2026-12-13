using System.Text;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Tests;

public class IniFileTests
{
    [Fact]
    public void ParsesSectionsFlagsDuplicatesAndComments()
    {
        var ini = IniFile.Parse("""
            ;comment line
            // also a comment
            CITY
            premodelnum = 2
            premodel1 =	object\4002031;object\
            premodel1 = duplicate

            [MODEL1]
            MainModel
            Visible
            LayerAdd=sun_trace:12;shadow:12
            FILENAME = 1001001
            U0=0.1
            """);
        Assert.True(ini.Global.HasFlag("city"));
        Assert.Equal(2, ini.Global.GetInt("premodelnum"));
        Assert.Equal(new[] { "object\\4002031;object\\", "duplicate" }, ini.Global.GetAll("PREMODEL1").ToArray());
        var model = ini["model1"]!;
        Assert.True(model.HasFlag("Visible"));
        Assert.Equal("sun_trace:12;shadow:12", model["layeradd"]);
        Assert.Equal(0.1f, model.GetFloat("U0"));
        Assert.Equal(2, ini.Sections.Count);
    }

    [Fact]
    public void GbkTrailBytesDoNotSplitTokens()
    {
        // Lead byte 0x81 followed by trail byte 0x5D (']') inside a section name, and 0x3D ('=') is not a GBK trail byte.
        var bytes = new List<byte>();
        bytes.AddRange(Encoding.ASCII.GetBytes("["));
        bytes.AddRange(new byte[] { 0x81, 0x5D });
        bytes.AddRange(Encoding.ASCII.GetBytes("]\r\nkey = "));
        bytes.AddRange(new byte[] { 0xC4, 0xE3 });
        bytes.AddRange(Encoding.ASCII.GetBytes("\r\n"));
        var ini = IniFile.Parse(bytes.ToArray());
        Assert.Equal(2, ini.Sections.Count);
        Assert.Equal(new byte[] { 0x81, 0x5D }, Latin1.GetBytes(ini.Sections[1].Name));
        Assert.Equal(new byte[] { 0xC4, 0xE3 }, Latin1.GetBytes(ini.Sections[1]["key"]!));
    }
}
