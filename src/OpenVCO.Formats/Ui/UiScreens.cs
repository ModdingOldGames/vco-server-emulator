using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.Ui
{
    /// <summary>
    /// Screens assembled from several windows. The XML dialogs carry their own screen positions; the screens below are the
    /// ones the client builds in code (Login.dll, the HUD in UILogic_Main/wn_3dwnd), so their composition and placement
    /// is a table of facts taken from the data files (see docs/ui-formats.md for which parts are confirmed).
    /// </summary>
    public static class UiScreens
    {
        public static readonly IReadOnlyList<string> Names = new[] { "login", "charselect", "charcreate", "hud" };

        public static UiElement? Build(UiLibrary lib, string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "login": return Login(lib);
                case "charselect": return CharSelect(lib);
                case "charcreate": return CharCreate(lib);
                case "hud": return Hud(lib);
                default: return null;
            }
        }

        private static UiElement Screen(string name) => new UiElement(name, UiControlKind.Window, "screen", UiSource.Screen) { Width = 1024, Height = 768, Origin = "UiScreens." + name };

        private static void AddXml(UiLibrary lib, UiElement screen, string window, int? x = null, int? y = null)
        {
            var w = lib.Open(window);
            if (w == null) { lib.Warnings.Add("screen " + screen.Name + ": window " + window + " not found"); return; }
            if (x.HasValue) w.X = x.Value;
            if (y.HasValue) w.Y = y.Value;
            screen.Add(w);
        }

        private static UiElement? AddIni(UiLibrary lib, UiElement screen, string section, int x, int y, string? draw = null, string? name = null)
        {
            var w = lib.BuildIni(section, name);
            if (w == null) { lib.Warnings.Add("screen " + screen.Name + ": section " + section + " not found"); return null; }
            if (draw != null)
            {
                w.DrawDefault = draw;
                var d = lib.Draws.Get(draw);
                if (d != null) { w.Width = d.Width; w.Height = d.Height; }
            }
            w.X = x;
            w.Y = y;
            screen.Add(w);
            return w;
        }

        private static UiElement? Child(UiLibrary lib, UiElement? parent, string section, int x, int y, string? name = null)
        {
            if (parent == null) return null;
            var c = lib.BuildIni(section, name ?? section);
            if (c == null) { lib.Warnings.Add("screen child " + section + " not found"); return null; }
            c.X = x;
            c.Y = y;
            parent.Add(c);
            return c;
        }

        /// <summary>
        /// Login (Login.dll FUN_1001ab50, positions read from its disassembly): 3D scene resource/ini/scenes/login.ini behind;
        /// title art Other_00000538 at (9,64); account window Other_00000506 at x=0, vertically centred, holding the
        /// [Login] inputs (Input_account/Input_password/Input_verify, image_verify, btn_softkey; x/y from control.ini +
        /// control_En1-8.ow) and the buttons Other_00000254_Other_00000638 (39,240) and Other_00000254_Other_00000643 (134,240).
        /// (dlgAccount.xml is an unused XML version of the same box.)
        /// </summary>
        private static UiElement Login(UiLibrary lib)
        {
            var s = Screen("login");
            AddIni(lib, s, "Other_00000538", 9, 64, null, "imgTitle");
            var box = lib.Draws.Get("Other_00000506");
            var account = AddIni(lib, s, "Other_00000506", 0, (768 - (box?.Height ?? 313)) / 2, null, "wndAccount");
            var login = lib.Controls.Get("Login");
            if (account != null && login != null)
                foreach (string child in new[] { "Input_account", "Input_password", "Input_verify", "image_verify", "btn_softkey" })
                {
                    var props = login.ChildProperties(child);
                    var c = lib.BuildIni(login.Get(child) ?? child, child, props);
                    if (c != null) account.Add(c);
                }
            Child(lib, account, "Other_00000254_Other_00000638", 39, 240, "btnCancel");
            Child(lib, account, "Other_00000254_Other_00000643", 134, 240, "btnLogin");
            return s;
        }

        /// <summary>
        /// Character select (Login.dll): an 800x125 holder (Other_00000934) bottom-centre with the select bar
        /// Other_00000289 (DLJM03.tga, 776x38) along its top (vertical placement inside the holder not confirmed); bar buttons Other_00000254_Other_00000611 at x=64/535 and
        /// Other_00000254_Other_00000616 at x=169/639 (y=7); Other_00000254_Other_00000497 at (124,58)/(602,58) in the holder;
        /// the big arrow buttons Other_00000598/Other_00000602 at (0.448 W, 0.728 H) and (0.918 W, 0.728 H) of the screen.
        /// </summary>
        private static UiElement CharSelect(UiLibrary lib)
        {
            var s = Screen("charselect");
            var holder = AddIni(lib, s, "Other_00000934", (1024 - 800) / 2, 768 - 125, null, "wndSelect");
            var barDraw = lib.Draws.Get("Other_00000289");
            int barW = barDraw?.Width ?? 776, barH = barDraw?.Height ?? 38;
            var bar = Child(lib, holder, "Other_00000289", (800 - barW) / 2, 0, "wndBar");
            Child(lib, bar, "Other_00000254_Other_00000611", 64, 7, "btnRole0");
            Child(lib, bar, "Other_00000254_Other_00000616", 169, 7, "btnRole1");
            Child(lib, bar, "Other_00000254_Other_00000611", 535, 7, "btnRole2");
            Child(lib, bar, "Other_00000254_Other_00000616", 639, 7, "btnRole3");
            Child(lib, holder, "Other_00000254_Other_00000497", 124, 58, "btnLeft");
            Child(lib, holder, "Other_00000254_Other_00000497", 602, 58, "btnRight");
            AddIni(lib, s, "Other_00000598", (int)(1024 * 0.4482422f), (int)(768 * 0.7278646f), null, "btnTurnLeft");
            AddIni(lib, s, "Other_00000602", (int)(1024 * 0.9179688f), (int)(768 * 0.7278646f), null, "btnTurnRight");
            return s;
        }

        /// <summary>
        /// Character creation (Login.dll): new-character window Other_00000520 (383x512) right, vertically centred, with
        /// buttons Other_00000254_Other_00000634 (22,9) / Other_00000254_Other_00000625 (136,9), the name input
        /// Other_00000323_Other_00000511 and skill list Other_00000532 (own x/y), the role text list (54,62) and the [Login]
        /// head/hair arrows; birthplace window Other_00000521 left with its buttons at (73,432) / (237,432).
        /// </summary>
        private static UiElement CharCreate(UiLibrary lib)
        {
            var s = Screen("charcreate");
            var create = lib.Draws.Get("Other_00000520");
            int cw = create?.Width ?? 383, ch = create?.Height ?? 512;
            var win = AddIni(lib, s, "Other_00000520", 1024 - cw, (768 - ch) / 2, null, "wndCreate");
            if (win != null)
            {
                Child(lib, win, "Other_00000254_Other_00000634", 22, 9, "btnOk");
                Child(lib, win, "Other_00000254_Other_00000625", 136, 9, "btnCancel");
                var login = lib.Controls.Get("Login");
                if (login != null)
                    foreach (var (child, template) in login.Children())
                    {
                        if (!child.StartsWith("btn_Pre", StringComparison.OrdinalIgnoreCase) && !child.StartsWith("btn_Next", StringComparison.OrdinalIgnoreCase)) continue;
                        var c = lib.BuildIni(template ?? child, child, login.ChildProperties(child));
                        if (c != null) win.Add(c);
                    }
                Child(lib, win, "Other_00000241_Other_00000535", 54, 62, "listRoleIntro");
                var name = lib.BuildIni("Other_00000323_Other_00000511", "inputName");
                if (name != null) win.Add(name);
                var list = lib.BuildIni("Other_00000532", "listSkills");
                if (list != null) win.Add(list);
            }
            var birth = AddIni(lib, s, "Other_00000521", 0, (768 - 512) / 2, null, "wndBirthplace");
            Child(lib, birth, "Other_00000254_Other_00000634", 73, 432, "btnOk");
            Child(lib, birth, "Other_00000254_Other_00000625", 237, 432, "btnCancel");
            return s;
        }

        /// <summary>In-game HUD: minimap (dlgMap.xml, top-left), chat (dlgChat.xml, bottom-left) and the control panel
        /// (Other_00000864, part001.tga 726x142, bottom-right) with the round menu buttons of interface_main.ini [ControlPanel].</summary>
        private static UiElement Hud(UiLibrary lib)
        {
            var s = Screen("hud");
            AddXml(lib, s, "dlgMap");
            AddXml(lib, s, "dlgChat");
            var panel = lib.Draws.Get("Other_00000864");
            int pw = panel?.Width ?? 726, ph = panel?.Height ?? 142;
            var cp = AddIni(lib, s, "ControlPanel", 1024 - pw, 768 - ph, "Other_00000864");
            if (cp != null) { cp.AnchorRight = true; cp.AnchorBottom = true; }
            return s;
        }
    }
}
