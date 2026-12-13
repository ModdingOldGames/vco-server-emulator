using System.Text;
using OpenVCO.Formats.Ui;

namespace OpenVCO.Formats.Tests;

public class UiTests
{
    [Fact]
    public void ParsesClientStyleXmlWithCommentsAndRecovery()
    {
        var doc = UiXmlDocument.Parse(Encoding.ASCII.GetBytes(
            "<?xml version=\"1.0\" encoding=\"GB2312\" ?>\r\n<!-- c -->\r\n<ui>\r\n <C3DWnd name=\"w\" left=\"3\" top='4'>\r\n  <!--x--><C3DButton name=\"b\" caption=\"A&amp;B\"/>\r\n </C3DWnd>\r\n</ui>"));
        Assert.Equal("GB2312", doc.DeclaredEncoding);
        Assert.Empty(doc.Warnings);
        var w = doc.Root.Children[0].Children[0];
        Assert.Equal("C3DWnd", w.Element);
        Assert.Equal("4", w["TOP"]);
        Assert.Equal("A&B", w.Children[0]["caption"]);
        Assert.Equal(5, w.Children[0].Line);
        var broken = UiXmlDocument.Parse("<ui><a><b></a></ui>");
        Assert.NotEmpty(broken.Warnings);
        Assert.Equal("b", broken.Root.Children[0].Children[0].Children[0].Element);
    }

    [Fact]
    public void ParsesRectsAndColours()
    {
        Assert.True(UiRect.TryParse("1,0,344,525", out var r));
        Assert.Equal(343, r.Width);
        Assert.Equal(525, r.Height);
        Assert.Equal(0xFFDFB943u, UiColor.Parse("255,223,185,67", 0));
        Assert.Equal(0xFFB2AD8Au, UiColor.Parse("0xffb2ad8a", 0));
        Assert.Equal(0u, UiColor.Parse(" ", 0));
    }

    [ClientFact]
    public void LoadsTheInstallTables()
    {
        var lib = UiLibrary.Load(ClientInstall.Locator);
        Assert.Equal("Free", lib.Text.Get("Other_00000515"));               // TextList.idres (English)
        Assert.Equal("Pirate", lib.Text.Get("IDName00004998"));            // namelist.idres
        var draw = lib.Draws.Get("Other_00000289");                        // select-character bar
        Assert.Equal(UiDrawKind.Texture, draw!.Kind);
        Assert.Equal(776, draw.Width);
        Assert.NotNull(lib.TexturePath(draw));
        Assert.Equal(12, lib.Fonts.HeightOf("ST12"));
        Assert.Equal(16, lib.Fonts.HeightOf("ST16"));
        Assert.Contains(lib.Dialogs, d => d.File.EndsWith("dlgChat.xml", StringComparison.OrdinalIgnoreCase));
    }

    [ClientFact]
    public void BuildsXmlWindowsWithTemplates()
    {
        var lib = UiLibrary.Load(ClientInstall.Locator);
        bool v070 = ClientVersion.Detect(ClientInstall.Path) == ClientVersion.V070;
        var goods = lib.Open("dlgRoleGoods")!;                               // inventory
        Assert.Equal(349, goods.Width);
        Assert.Equal(v070 ? 190 : 188, goods.Height);                        // 0.70's dlgRoleGoods is 2 px taller
        Assert.True(goods.AnchorRight && goods.AnchorBottom);              // tamode 192
        var tab = goods.Find("option0")!;                                  // RadioButton/Consortia template
        Assert.Equal(UiControlKind.RadioButton, tab.Kind);
        Assert.Equal("Equipment", tab.Caption);
        Assert.NotNull(tab.DrawDefault);
        var npc = lib.Open("dlgnpcmenu")!;
        Assert.Equal(UiControlKind.ListBox, npc.Kind);
        var bar = npc.Find("scrollbar")!;                                   // VScrollBar/NpcMenu with btn_sub/btn_track/btn_add
        Assert.Equal(3, bar.Children.Count);
    }

    [ClientFact]
    public void BuildsIniWindowsAndScreens()
    {
        var lib = UiLibrary.Load(ClientInstall.Locator);
        var login = lib.Open("login")!;
        var account = login.Find("wndAccount")!;
        var input = account.Find("Input_account")!;
        Assert.Equal(UiControlKind.InputBox, input.Kind);
        // beta 1.21: the control_En1-8.ow patch of [Login] (y 103); 0.70: its own control.ini layout (80, 62), docs/client-070-diff.md.
        Assert.Equal(ClientVersion.Detect(ClientInstall.Path) == ClientVersion.V070 ? 62 : 103, input.Y);
        var hud = lib.Open("hud")!;
        var panel = hud.Find("ControlPanel")!;
        // interface_main.ini [ControlPanel] Option0..6 (beta 1.21) / Option0..9 (0.70).
        Assert.Equal(ClientVersion.Detect(ClientInstall.Path) == ClientVersion.V070 ? 10 : 7, panel.Children.Count);
        Assert.All(panel.Children, c => Assert.Equal(UiControlKind.Button, c.Kind));
    }
}
