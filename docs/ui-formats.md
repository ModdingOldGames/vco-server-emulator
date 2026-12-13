# Original UI: file formats and window catalogue (client 1.21, 2007)

Status: decoded and surveyed (0 parse failures over 679 UI files, every window builds). Readers live in
`src/OpenVCO.Formats/Ui/`; `tools/OpenVCO.Dump` renders windows to PNG (`ui2png`); the Unity client rebuilds them in
uGUI (`Assets/OpenVCO/Runtime/UI/`, entry `VcoUi.Open(name)`).

## Two UI systems

The 1.21 client draws its interface with **two** definition systems that share one primitive table and one text table.

| System | Definitions | Loaded by | Used for |
|---|---|---|---|
| INI templates | `resource/ini/window/control.ini` (+ `control_En1-8.ow`), `resource/ini/window/interface_main.ini` | `wn_3dwnd.dll` (control classes), `Login.dll`, `UILogic_Main.dll` | login, server select, character select/create (all placed in code by Login.dll), HUD control panel, character/ship sheets, many older dialogs |
| XML dialogs | `resource/UI/main/dlg/*.xml`, listed in `resource/UI/dlgload.xml`; templates `resource/UI/type/*.xml` | `UILogic_Main.dll` (string `resource/ui/dlgload.xml`) over `wn_3dwnd.dll` C3D* controls | most in-game windows (chat, minimap, inventory, NPC dialogue, shops, bank, mail, guild ...) |
| Shared | draw primitives: `resource/ini/window/draw.ini` (+ `draw_En1-8.ow`) and `resource/UI/draw/*.ini`; textures `resource/TEXTURES/interface/*.tga.tx`; text `resource/UI/lang/china/mapped/*.idres`; fonts `resource/ini/fonts.ini` | | |

`resource/ini/window_template/` is the untranslated (Chinese) copy of the data INIs in `ini/window/`
(Buffs, Tasks, skill, stuff ...); it carries no layout. Most other `ini/window/*.ini` files are **data tables used by
UI code** (skills, tasks, buffs, item maps, hotkeys, mouse cursors, NPC menu strings, scene-switch, map markers in
`map/*.ini`, suspend tooltips in `suspend/`) rather than layouts; they all parse with the generic `IniFile`.

All text files are GBK (or ASCII); XML declares `GB2312` (93 files) or `UTF-8` (13). Element and attribute names
are ASCII; Chinese appears in comments and in the `window_template`/`ui_template` originals.

## Draw primitives (draw.ini, UI/draw/*.ini)

One section per primitive (图元); later files patch earlier ones key by key, in this order:
`ini/window/draw.ini` (1022 sections), `ini/window/draw_En1-8.ow` (94 English-build rect patches),
`UI/draw/draw.ini` (555 sections added for the XML dialogs). Reader: `UiDrawTable`.

| key | meaning |
|---|---|
| `type` | `texture` (sub-rectangle of a texture) or `rect` (solid rectangle). The file header also names `ifl` (animated texture list) and `gm` (3D model); no 1.21 entry uses them. |
| `texture` | path under `resource/TEXTURES`, without `.tx` (`interface\part2.tga` -> `TEXTURES/interface/part2.tga.tx`). Some entries double the separator (`interface\\part4.tga`). |
| `rect` | `left,top,right,bottom` in texture pixels (right/bottom exclusive). For `rect` primitives it is `0,0,w,h` and gives the size. |
| `color` | `A,R,G,B`: modulate colour for textures (default white), fill for rects |
| `linecolor` / `lineColor` | `A,R,G,B` 1-pixel border of a rect primitive |

A control's size is its primitive's size unless it gives `width`/`height`. Names are `Other_000xxxxx` ids (the
localisation tool's keys; the Chinese comment after `//<OtherKey[...]->[...]` names them, e.g. `Other_00000289` =
选择人物窗口 "select character window") or readable names (`btn_logbook_normal`, `nation_amity_bg`).

**Missing textures.** 855 of 1274 texture primitives resolve. The rest point at files this install does not ship:
`interface\pirateUI.tga`, `pirateUI1/2/3.tga` (340 primitives; the "pirate" re-skin of later patches),
`nfront1/nfront.tga`, `ndljm01/02.tga`, `dljm2.tga`, `hl.tga`, `di.tga`, `zjm_part1.tga`, `2/3.tga`. Windows built only
from those (`dlgControlPanel.xml`, `dlgRole.xml`, `dlgRoleDatum.xml`, `dlgShip.xml`, `dlgDockyard.xml`, the close
button template `Button/CloseWindow`) are newer than this client: none of those files is listed in `dlgload.xml`, and `pirateUI_controlPanel` is not defined anywhere. Renderers draw a translucent magenta
placeholder for them.

## INI control system (control.ini, interface_main.ini)

`control.ini` has 612 sections; `interface_main.ini` 12 (`[chat]` colours, `[time]`, `[SkillState]`, `[publicmap]`
minimap marker shapes, `[MainMenu]`, `[Role]`, `[Ship]`, `[ShipChange]`, `[ControlPanel]`, `[LOG]`, `[TopPos]`,
`[SkillType]`). `control_En1-8.ow` patches `control.ini` for the English build (e.g. `[Login] Input_account.y=103`).
Reader: `UiControlIni` (overlay-merging), built by `UiLibrary.BuildIni`.

A section is a **control template** or a **window layout** (the same thing: a template with children):

| key | meaning |
|---|---|
| `draw_default`, `draw_mouseIn`, `draw_mouseDown`, `draw_disable` | primitive per state (a button has all four) |
| `x`, `y` (also `m_x`, `m_y`) | default position in the parent |
| `caption` / `Caption`, `help` | text id (see Text) and tooltip id |
| `font`, `color` / `Force_color` | font section (ST12, ST16, DIALOG) and text colour `A,R,G,B` |
| `maxword`, `password`, `char_left`, `char_top` | input box: max characters, mask, text inset |
| `RectWork`, `ScrollBar`(+`.x/.y`), `LineHeight`, `ColumnCount`, `ColumnWidth`, `ShowSelectBar`, `AutoScroll`, `ShowAutoScroll` | multi-line list box |
| `CenterX`, `CenterY` (bare flags) | centre in parent |
| `engross`, `AddWndList` | modal / add to the window list |
| `K = template` with `K.x`, `K.y` | **child control** named K built from section `template` (or, when no such section exists, a primitive of that name drawn as an image) |
| bare `K` with `K.prop = ...` lines | inline child control without template (e.g. a label: `Other_000002370.Caption = CtrlT00000204`) |
| `K.prop = v` | overrides `prop` of child K |

Control classes are not named in the INI; the code that instantiates a section decides. `UiLibrary` infers the
kind: scroll parts -> scroll bar; `RectWork`/`ScrollBar`/`LineHeight` -> list box; mouse-in/down states -> button;
`maxword`/`password` -> input box; caption -> label; children -> window; otherwise image.

Window-like sections (>= 3 positioned children) include: `Login`, `DLG_Bank`, `DLG_MailGoodsSend/Recv`,
`DLG_LEAVEWORDSEND/RECV(FORGOODS)`, `Dlg_Deal` (player trade), `Dlg_ShipChange`, `Dlg_ShipUpgrade`, `DLG_SKILLTUOR`,
`DLG_SHIPREBUILD`, `DLG_SHIPDECORATE`, `DlgCompose`, `DLG_PET`, `DLG_ATTACKCITY(GM)`, `Dlg_ConsFight`,
`DLG_Diplomatism`, `DlgConsortia_Other`, `BigMap`, `0`/`1`/`2` (generic message boxes with 4/3/2 buttons) and
`Other_00000580` 组队列表 team list, `Other_00000686` 指令界面 command, `Other_00000688` 好友界面 friends,
`Other_00000713` 航海日志界面 logbook (quest journal), `Other_00000716` system prompt, `Other_00000718` guild create,
`Other_00000731` join guild, `Other_00000737` 公会界面 guild, `Other_00000795` 系统设置界面 system settings,
`Other_00000803/805` online help, `Other_00000810` 交互界面 interaction. Their backgrounds are mostly drawn by code
(the section holds only the controls), so `ui2png` shows controls without the frame.
`interface_main.ini [Role]` (equipment slots `RoleEquip0..` and attribute rows) and `[Ship]` (ship attribute rows) are
the 1.21 character and ship sheets.

## XML dialog system

`resource/UI/dlgload.xml`: `<uiload><group name="Voy_UILogic_Main" rootwnd="InterFace_Main"><dialog createfile="..."/>`
(68 dialogs) and group `System3` (rootwnd `WndBack`, `dlgShip_LXJ.xml`, missing). `UI/main/dlgload.xml` is an older
49-entry copy. 12 XML files are not listed (dlgRole, dlgRoleDatum, dlgShip, dlgDockyard, dlgControlPanel,
dlgChatHistory, DlgNpcMenu, DlgPublicSea, DlgMsg, DlgSystemMessage, login/dlgAccount, TMPUI/dlgRole/RoleCity ...);
some are created directly by code (DlgNpcMenu, DlgMessageBox from Login.dll), the pirate-skin ones are unused.
Reader: `UiXmlDocument` (tolerant parser), `UiLibrary.BuildXml`.

Each file is `<ui>` with one (sometimes several) top-level `C3DWnd`; nesting = parent/child, coordinates relative
to the parent. Elements -> `UiControlKind`:

| element | kind | | element | kind |
|---|---|---|---|---|
| C3DWnd | Window | | C3DtMultiListBox, C3DMultiListBox | ListBox |
| C3DButton | Button | | C3DGrid, C3DImageGrid, C3DGridView, C3DTextGrid | Grid |
| C3DRadioButton / C3DCheckButton | RadioButton / CheckButton | | C3DScrollBar (children btn_sub, btn_track, btn_add) | ScrollBar |
| C3DLabel | Label | | C3DProgressBar | ProgressBar |
| C3DImageBox, C3DViewImageBox | Image | | C3DToolsBar | ToolBar |
| C3DtInputBox, CCmdInput | InputBox | | C3DModelBox | ModelView (3D preview) |
| C3DTEdit | Edit (multi-line) | | C3DComboBox | ComboBox |
| CFullMap | Map | | | |

Attributes (counts over all files): `left`/`top` (2440/2532; one file writes `letf`), `width`/`height` (one
`heght`), `name`, `type` (template), `draw_default`/`draw_mousein`/`draw_mousedown`/`draw_disable`, `caption`, `font`,
`caption_color`, `color_default/mouseIn/mouseDown/disable` (button text), `showwidth` (label width), `tamode`, `logic`
(comma list of logic handlers in UILogic_Main, e.g. `dlgRole,dlgRoleDatum,LogicTAB`), `visible`, `enable`,
`wndlist_open`, `adjust_parent`, `auto_fit`, `backcolor`, `linecolor`, list/grid layout (`viewrect`, `lineheight`,
`linecolnum`, `linerownum`, `maxcol`, `maxrow`, `offset_x/y`, `colwidth`, `colpos`, `rowpos`, `steprow`, `stepx/y`,
`draw_selectbar`, `draw_tile`, `draw_disabletile`), scroll/progress values (`minvalue`, `maxvalue`, `value`,
`stepvalue`, `waitvalue_time`, `changevalue_time`, `draw_value`, `style`, `mode`), input (`maxword`, `char_left`,
`char_top`, `draw_cur`, `force_color`, `readonly`), data binding (`datasource="role=Name"`, `database`), tooltips
(`suspend`, `suspendfile`, `suspendview`, `suspendtype`), tab pages (`Bakname`), `list_default` (comma list of text ids).
`wn_3dwnd.dll` reads the window attributes in one place (left, top, width, height, draw_default, name, logic,
wndlist_open, enable, visible, tamode, adjust_parent, showtype, mousecheck, draw_cover*, suspend*, mousefocus,
keyfocus, backcolor, linecolor, auto_fit, movetype) - confirmed in the disassembly.

**Templates (UI/type/*.xml).** `<uitype>` lists named controls (`name="Button/Default"`, `"VScrollBar/NpcMenu"`,
`"User/nation"` ...; 397 keys). An instance's `type="X"` copies X's attributes (instance wins) and X's children; an
instance child with the same element and name refines the template child. Templates may chain. Matching is by
element + name, then name alone (the same name is reused across element types, e.g. `Button/Default` for buttons and
radio buttons).

**tamode** (130 uses, values 0,1,2,3,8,9,10,36,40,192): bit 0 = centre horizontally in the parent, bit 1 = centre
vertically (labels/images inside dialogs; confirmed visually: titles land centred). On top-level windows the higher
bits dock to screen edges: 8 and 64 keep the right-edge distance, 32 and 128 the bottom-edge distance (`dlgRole`
tamode 8 at left 682 = right-aligned 342-wide; `dlgRoleGoods` 192 at 675,439 349x188 = bottom-right above the panel;
`dlgChat` 36 at 0,713 = bottom-left). This higher-bit reading is a hypothesis from the data (the flag is stored at
window+0x168 but its consumers were not traced). Positions are in 1024x768 screen pixels.

**Sizes.** `width`/`height`, else the `draw_default` primitive's size, else (labels) `showwidth` x font height,
else the bounds of the children. Scroll bars place `btn_sub` at the top, `btn_track` below it and `btn_add` at the
bottom unless the XML positions them (or `btn_*_x/_y` attributes).

## Text

| file | keys | content |
|---|---|---|
| `UI/lang/china/mapped/TextList.idres` | 368 | `CtrlT000xxxxx` control captions, some `Other_*` |
| `UI/lang/china/mapped/ui.idres` | 214 | `UITEXTn`, `combo_*`, `consortia_*`, `stuff_all` |
| `UI/lang/china/mapped/namelist.idres` | 9431 | `IDName000xxxxx` (names of items, NPCs, places used in UI), item codes (`NEW_001`, `DJ*`, `ZB*` ...) |
| `ui_template/lang/china/mapped/{TextList,ui}.idres` | 368 / 214 | the same keys in the original Chinese (GBK) |
| install root `Language.ini [LanguageText]` | | launcher/patcher messages (`TEXT_*`) |
| `ini/window/MAPPED/{mapped,mappedname,rule}.ini` | 7251 | Chinese term -> table/property mapping for data tables |

Format: `[KEY]` + `name=Text`. Despite the `china` folder name the `UI/lang` files hold the English text of
this build; byte 0x03 stands for a space (`Selling\x03Column`). A `caption` that is not a key is literal text.
Reader: `UiTextTable` (10075 strings loaded).

## Fonts (fonts.ini)

Sections `DIALOG` (14 px), `ST12` (12 px), `ST16` (16 px): system font SimSun (`window_fontname = 宋体`) rasterised
by the client into a 1024/512 texture, with shadow settings. `INTERFACE` (26 px, `fonts\interface normal font
rus.tga`, 512x256) and `SUBHP` (`fonts\subhp.tga`) are bitmap fonts with `char_X = x,y,w,h` glyph rects
(lower-case keys carry a trailing `_`). Reader: `UiFontTable`.

## Screens built in code (UiScreens)

The login flow is assembled by `Login.dll` (`FUN_1001ab50`), which loads sections of `control.ini` and places them
with immediate coordinates. Read from its disassembly (facts, no code):

| screen | parts and positions |
|---|---|
| login | 3D scene `ini/scenes/login.ini` (music 1025_1.ogg); title art `Other_00000538` (font.tga) at (9,64); account window `Other_00000506` (DLJM03.tga 225x313) at x=0, y=(H-h)/2, holding `[Login]` Input_account/Input_password/Input_verify (`Other_00000508_*` input templates, positions from `control_En1-8.ow`), image_verify, btn_softkey, buttons `Other_00000254_Other_00000638` (39,240) and `..._00000643` (134,240). `dlgAccount.xml` is an unused XML version of this box. |
| server select | list `Other_00000647` (own x/y 80,225), buttons `..._00000650` (699,393), `..._00000649` (699,733), `..._00000634` (67,429), `..._00000630` (240,429) - not built as a screen yet |
| charselect | holder `Other_00000934` (800x125 transparent), bar `Other_00000289` (776x38) with buttons `..._00000611` at x 64/535 and `..._00000616` at x 169/639 (y 7), `..._00000497` at (124,58)/(602,58); arrows `Other_00000598`/`Other_00000602` at (0.448 W, 0.728 H) / (0.918 W, 0.728 H). Holder placement and the bar's vertical position inside it are computed at run time and approximated (bottom-centre, bar on top). Two character slots (left/right). |
| charcreate | `Other_00000520` (383x512) right edge, vertically centred: buttons `..._00000634` (22,9), `..._00000625` (136,9), name input `Other_00000323_Other_00000511` (220,152), skill list `Other_00000532` (68,232), role text `Other_00000241_Other_00000535` (54,62), `[Login]` head/hair arrows; birthplace map `Other_00000521` left with buttons (73,432)/(237,432); city buttons `Other_00000537` (per-city x,y in control.ini). |
| hud | minimap `dlgMap.xml` (top-left), chat `dlgChat.xml` (bottom-left), control panel `Other_00000864` (part001.tga 726x142) bottom-right with `interface_main.ini [ControlPanel]` Option0..6 (logbook, role, ship, interaction, command, system, help buttons around the wheel) |

## Window catalogue

By function (file under `resource/`; XML unless noted):

| function | definition |
|---|---|
| login | `control.ini` `Other_00000506` + `[Login]` (screen `login`) |
| character select / create | `control.ini` `Other_00000934`, `Other_00000289`, `Other_00000520`, `Other_00000521` (screens `charselect`, `charcreate`) |
| HUD | `dlgMap.xml`, `dlgChat.xml`, `control.ini`/`interface_main.ini [ControlPanel]` (screen `hud`); shortcut bar & HP bars: draw primitives `Other_00000857/858` (code-placed) |
| chat | `DlgChat.xml`, `DlgChatHistory.xml` |
| inventory | `DlgRoleGoods.xml` (`dlgRoleGoods`, tabs Equipment/Article/Item) |
| character | `interface_main.ini [Role]` + `control.ini [DlgRole]` (1.21); `dlgRole.xml`/`dlgRoleDatum.xml` = later pirate skin |
| skills | `control.ini` `grid_skillbase/fight/gather`, `DLG_SKILLTUOR`; `DlgSkillTutor.xml` (skill trainer) |
| ship | `interface_main.ini [Ship]`, `DlgShipGoods.xml` (cargo), `DlgDock.xml`, `DlgShipRebuild.xml`, `DlgShipDecorate.xml`, `DlgShipChangeName.xml`, `DlgShipCoreChange.xml`, `DlgVictuals.xml` (provisions), `DlgSailorConscribe/Dismiss.xml` |
| map | `DlgMap.xml` (minimap), `DlgBigMap.xml`, `DlgPublicSea.xml`, `interface_main.ini [publicmap]`, `ini/window/map/*.ini` |
| NPC dialogue | `DlgNpcMenu.xml` (`dlgnpcmenu`, logic dlgNpc; list font DIALOG), menu strings `ini/window/NpcMenuStr.ini`, `npc_menu/` |
| shop | `DlgBuyGoods.xml`, `DlgBuy.xml`, `DlgSell.xml`, `DlgRoleBuy.xml`, `DlgBourse.xml` (exchange), `DlgBuyShipGoods.xml`, `DlgBuyShipAsk.xml` |
| trade | player trade `control.ini [Dlg_Deal]`; stalls `DlgBooth*.xml`; `dlgDeal.xml` = submit goods |
| bank | `DlgBank.xml`, `dlgBankKeepingBox.xml`, `DlgDepot.xml` |
| mail | `DlgMailGoodsSend/Recv.xml`, `dlgLeaveWordSend/Recv.xml` (+ INI `DLG_MailGoods*`, `DLG_LEAVEWORD*`) |
| guild | `DlgConsortia.xml`, `DlgConsortiaApply.xml`, `DlgConsortiaCreate.xml`, `DlgCreateDept.xml`, `dlgConleaveword.xml`, `dlgConfightReport.xml`, `DlgAttackCity.xml` |
| quest journal | `DlgLog.xml` (logbook, `ini/window/task*.ini`), `control.ini Other_00000713`; novice: `DlgNewPlayerTask.xml`, `dlgNewPlayerGuild0-8.xml` |
| system | `DlgSystem.xml`, `DlgExit.xml`, `DlgLogOut.xml`, `DlgMessageBox.xml`, `DlgSelect.xml`, `DlgSystemInfo.xml`, `DlgCS.xml` (help) |
| other | `DlgCollect.xml` (pick up), `DlgFinding.xml` (discoveries), `dlgCompose.xml` (crafting), `dlgPet.xml`, `dlgReward.xml`, `dlgTreasureMap.xml`, `DlgCommand.xml`, `dlgBuyGamePoint/GameGoods.xml`, `DlgSellGamePoint.xml` |

Every XML window (generated with `OpenVCO.Dump ui-list --md`; title = English caption of `lblTitle` or the first ST16 label):

| Window | File | Logic | Size | Title (English text table) | dlgload |
|---|---|---|---|---|---|
| dlgAttackCity | UI/main/dlg/DlgAttackCity.xml | dlgAttackCity | 346x421 | Run for the territory supervisory right | yes |
| dlgBank | UI/main/dlg/DlgBank.xml | dlgBank | 347x270 | Bank | yes |
| dlgBankKeepingBox | UI/main/dlg/dlgBankKeepingBox.xml | dlgBankKeepingBox | 347x269 | safe case of bank | yes |
| dlgBigMap | UI/main/dlg/DlgBigMap.xml | dlgBigMap | 1024x768 |  | yes |
| dlgBooth | UI/main/dlg/DlgBooth.xml | dlgBooth | 349x511 |  | yes |
| dlgBoothBuy | UI/main/dlg/DlgBoothBuy.xml | dlgBoothBuy | 346x421 |  | yes |
| dlgBoothOther | UI/main/dlg/DlgBoothOther.xml | dlgBoothOther | 347x269 |  | yes |
| dlgBoothSell | UI/main/dlg/DlgBoothSell.xml | dlgBoothSell | 346x421 |  | yes |
| dlgBourse | UI/main/dlg/DlgBourse.xml | dlgBourse | 346x421 |  | yes |
| dlgBuy | UI/main/dlg/DlgBuy.xml | dlgBuy | 298x151 |  | yes |
| dlgBuyGameGoods | UI/main/dlg/dlgBuyGameGoods.xml | DlgBuyGameGoods | 347x269 | Items Trading (point card) | yes |
| dlgBuyGamePoint | UI/main/dlg/dlgBuyGamePoint.xml | dlgBuyGamePoint | 347x269 | trade of point card. | yes |
| dlgBuyGoods | UI/main/dlg/DlgBuyGoods.xml | dlgBuyGoods | 347x269 |  | yes |
| dlgBuyShipAsk | UI/main/dlg/DlgBuyShipAsk.xml | dlgBuyShipAsk | 298x151 |  | yes |
| dlgBuyShipGoods | UI/main/dlg/DlgBuyShipGoods.xml | dlgBuyShipGoods | 347x269 |  | yes |
| dlgChat | UI/main/dlg/DlgChat.xml | dlgChat | 330x55 |  | yes |
| dlgChatHistory | UI/main/dlg/DlgChatHistory.xml | dlgChatHistory,LogicTAB | 310x485 |  | no |
| dlgCollect | UI/main/dlg/DlgCollect.xml | dlgCollect | 347x269 |  | yes |
| dlgCommand | UI/main/dlg/DlgCommand.xml | dlgCommand | 349x511 |  | yes |
| dlgCompose | UI/main/dlg/dlgCompose.xml | dlgCompose | 346x421 |  | yes |
| dlgConfightReport | UI/main/dlg/dlgConfightReport.xml | dlgConfightReport | 505x307 |  | yes |
| dlgConleaveword | UI/main/dlg/dlgConleaveword.xml | dlgConleaveword | 338x454 |  | yes |
| dlgConsortia | UI/main/dlg/DlgConsortia.xml | dlgConsortia_Affair_OfferTurn,dlgConsortia_Affair_ModifyTenet,dlgConsortia_Affair_Diplomatism,dlgConsortia_Affair_Apply,dlgConsortia_Affair_Adjust,dlgConsortia_Affair_Quash,dlgConsortia_Affair_Job,dlgConsortia_Affair_MemmberRemove,dlgConsortia_Affair_MemmberIncept,dlgConsortia_Guild_Affair,dlgConsortia_Guild_Guild,dlgConsortia_Guild_Fight,dlgConsortia_Guild_Member,dlgConsortia_Guild,dlgConsortia_Team,dlgConsortia_Friend,dlgConsortia_Other,dlgConsortia,LogicTAB | 349x511 | Guild Battle: | yes |
| dlgConsortiaApply | UI/main/dlg/DlgConsortiaApply.xml | dlgConsortiaApply | 346x421 | Join Guild | yes |
| dlgConsortiaCreate | UI/main/dlg/DlgConsortiaCreate.xml | dlgConsortiaCreate | 347x270 | Create a Guild | yes |
| dlgControlPanel | UI/main/dlg/dlgControlPanel.xml | dlgControlPanel | 853x165 |  | no |
| dlgCreateDept | UI/main/dlg/DlgCreateDept.xml | dlgCreateDept | 346x421 |  | yes |
| dlgCS | UI/main/dlg/DlgCS.xml | dlgCS | 300x208 | Voyage Century Online Help | yes |
| dlgDeal | UI/main/dlg/dlgDeal.xml | dlgDeal | 347x269 | Submit Goods | yes |
| dlgDepot | UI/main/dlg/DlgDepot.xml | dlgDepot | 347x269 |  | yes |
| dlgDock | UI/main/dlg/DlgDock.xml | dlgDock | 347x270 |  | yes |
| dlgDockyard | UI/main/dlg/dlgDockyard.xml | dlgDockyard,LogicTAB | 342x576 |  | no |
| dlgExit | UI/main/dlg/DlgExit.xml | dlgExit | 298x151 |  | yes |
| dlgFinding | UI/main/dlg/DlgFinding.xml | dlgFinding | 296x435 |  | yes |
| dlgLeaveWordRecv | UI/main/dlg/dlgLeaveWordRecv.xml | dlgLeaveWordRecv | 360x226 |  | yes |
| dlgLeaveWordSend | UI/main/dlg/dlgLeaveWordSend.xml | dlgLeaveWordSend | 360x226 |  | yes |
| dlgLog | UI/main/dlg/DlgLog.xml | dlgLog | 348x512 | title | yes |
| dlgLogOut | UI/main/dlg/DlgLogOut.xml | dlgLogOut | 661x459 | please waiting... | yes |
| dlgMailGoodsRecv | UI/main/dlg/DlgMailGoodsRecv.xml | dlgMailGoodsRecv | 347x269 | Receive Articles | yes |
| dlgMailGoodsSend | UI/main/dlg/DlgMailGoodsSend.xml | dlgMailGoodsSend | 347x269 | Post Article | yes |
| dlgMap | UI/main/dlg/DlgMap.xml | dlgMap | 178x185 |  | yes |
| dlgMessageBox | UI/main/dlg/DlgMessageBox.xml | dlgMessageBox | 298x151 |  | yes |
| dlgExit | UI/main/dlg/DlgMsg.xml | dlgExit | 298x151 |  | no |
| dlgNewPlayerGuild0 | UI/main/dlg/dlgNewPlayerGuild0.xml | dlgNewPlayerGuild | 200x400 | Function Interface Help | yes |
| dlgNewPlayerGuild1 | UI/main/dlg/dlgNewPlayerGuild1.xml | dlgNewPlayerGuild | 200x300 | Function Interface Help | yes |
| dlgNewPlayerGuild2 | UI/main/dlg/dlgNewPlayerGuild2.xml | dlgNewPlayerGuild | 200x300 | Function Interface Help | yes |
| dlgNewPlayerGuild3 | UI/main/dlg/dlgNewPlayerGuild3.xml | dlgNewPlayerGuild | 200x300 | Function Interface Help | yes |
| dlgNewPlayerGuild4 | UI/main/dlg/dlgNewPlayerGuild4.xml | dlgNewPlayerGuild | 200x300 | Function Interface Help | yes |
| dlgNewPlayerGuild5 | UI/main/dlg/dlgNewPlayerGuild5.xml | dlgNewPlayerGuild | 200x300 | Function Interface Help | yes |
| dlgNewPlayerGuild6 | UI/main/dlg/dlgNewPlayerGuild6.xml | dlgNewPlayerGuild | 200x300 | Function Interface Help | yes |
| dlgNewPlayerGuild7 | UI/main/dlg/dlgNewPlayerGuild7.xml | dlgNewPlayerGuild | 200x300 | Function Interface Help | yes |
| dlgNewPlayerGuild8 | UI/main/dlg/dlgNewPlayerGuild8.xml | dlgNewPlayerGuild | 200x300 | Novice Operation Prompt | yes |
| dlgNewPlayerTask | UI/main/dlg/DlgNewPlayerTask.xml | dlgNewPlayerTask | 300x208 | Novice Guide | yes |
| dlgnpcmenu | UI/main/dlg/DlgNpcMenu.xml | dlgNpc | 350x255 | Title | no |
| wndMain | UI/main/dlg/dlgPet.xml | dlgPet | 346x421 | Pet interface | yes |
| dlgBigMap | UI/main/dlg/DlgPublicSea.xml | dlgBigMap | 1024x768 |  | no |
| wndReward | UI/main/dlg/dlgReward.xml | dlgReward | 346x421 |  | yes |
| dlgRole | UI/main/dlg/dlgRole.xml | dlgRole,dlgRoleDatum,LogicTAB | 342x576 |  | no |
| dlgRoleBuy | UI/main/dlg/DlgRoleBuy.xml | dlgRoleBuy | 346x421 |  | yes |
| dlgRoleDatum | UI/main/dlg/dlgRoleDatum.xml | dlgRoleDatum,LogicTAB | 342x576 |  | no |
| dlgRoleGoods | UI/main/dlg/DlgRoleGoods.xml | dlgRoleGoods,LogicTAB | 349x188 |  | yes |
| dlgSailorConscribe | UI/main/dlg/DlgSailorConscribe.xml | dlgSailorConscribe | 298x151 |  | yes |
| dlgSailorDismiss | UI/main/dlg/DlgSailorDismiss.xml | dlgSailorDismiss | 298x151 |  | yes |
| dlgSelect | UI/main/dlg/DlgSelect.xml | dlgSelect | 298x151 |  | yes |
| dlgSell | UI/main/dlg/DlgSell.xml | dlgSell | 298x151 |  | yes |
| dlgSellGamePoint | UI/main/dlg/DlgSellGamePoint.xml | dlgSellGamePoint | 298x151 |  | yes |
| dlgShip | UI/main/dlg/dlgShip.xml | dlgShip,LogicTAB | 344x576 |  | no |
| dlgShipChangeName | UI/main/dlg/DlgShipChangeName.xml | dlgShipChangeName | 298x151 |  | yes |
| dlgShipCoreChange | UI/main/dlg/DlgShipCoreChange.xml | dlgShipCoreChange | 347x270 |  | yes |
| dlgShipDecorate | UI/main/dlg/DlgShipDecorate.xml | dlgShipDecorate | 346x421 | Ship Dye | yes |
| dlgShipGoods | UI/main/dlg/DlgShipGoods.xml | dlgShipGoods,LogicTAB | 349x188 |  | yes |
| dlgShipRebuild | UI/main/dlg/DlgShipRebuild.xml | dlgShipRebuild | 346x421 | Ship Rebuild | yes |
| dlgSkillTutor | UI/main/dlg/DlgSkillTutor.xml | dlgSkillTutor | 346x421 |  | yes |
| dlgSystem | UI/main/dlg/DlgSystem.xml | dlgSystem | 349x511 |  | yes |
| dlgSystemInfo | UI/main/dlg/DlgSystemInfo.xml | dlgSystemInfo | 297x155 |  | yes |
| dlgSystemMessage | UI/main/dlg/DlgSystemMessage.xml | dlgSystemMessage | 297x56 |  | no |
| dlgTreasureMap | UI/main/dlg/dlgTreasureMap.xml | dlgTreasureMap | 250x232 |  | yes |
| dlgVictuals | UI/main/dlg/DlgVictuals.xml | dlgVictuals | 347x269 | Provision | yes |
| dlgAccount | UI/main/login/dlgAccount.xml | dlgLogin | 225x313 |  | no |
| textgridRoleCity | UI/TMPUI/dlgRole/RoleCity.xml |  | 184x80 |  | no |
| login | (screen, UiScreens) | | 1024x768 | | |
| charselect | (screen, UiScreens) | | 1024x768 | | |
| charcreate | (screen, UiScreens) | | 1024x768 | | |
| hud | (screen, UiScreens) | | 1024x768 | | |
83 xml names, 69 dlgload entries, 397 type keys, 1537 draws, 619 ini sections, 10075 strings

## Tools

- `OpenVCO.Dump ui2png <window|screen|file.xml|section> <out.png> [--screen] [--outline] [--state mousein|mousedown|disable]`
  composites a window from its definition and the interface textures (captions in SimSun at the font's pixel size,
  missing textures magenta).
- `OpenVCO.Dump ui-tree <window>` prints the resolved tree (kind, name, position, size, primitive, caption, logic).
- `OpenVCO.Dump ui-list [--md]`, `OpenVCO.Dump survey --only ui`.

## Unity builder (OpenVCO2007Client, Assets/OpenVCO/Runtime/UI)

`VcoUi.Open(name)` builds a window with the same `UiLibrary` into one Screen Space Overlay canvas (CanvasScaler
1024x768, match height). Controls are RectTransforms anchored top-left with the original pixel rects; top-level
windows with right/bottom docking bits anchor to that edge. Texture primitives become sprites (interface textures
uploaded once, RGBA32, rows flipped, no mips); rect primitives are tinted white sprites with 1-px borders; buttons
use sprite swap (mouse-in = highlighted, mouse-down = pressed, disable = disabled); labels/inputs use the legacy
`Text`/`InputField` with the font's pixel size. Window manager: open/raise/close/visibility, drag by background,
z-order = sibling order. Hooks: `VcoUi.Clicked (window, control)`, `VcoWindow.Clicked`, `VcoWindow.On(control, handler)`,
`TextSubmitted`, `SetText/GetText/SetVisible/SetInteractable` by control name.

## Client 0.70

- The 0.70 client has 167 XML files (1.21: 106), 141 XML windows built (80), `draw.ini` 2,023 sections (1,034) and
  `control.ini` 673 (612). The full list of new dialogs is in [client-070-diff.md](client-070-diff.md#ui).
- `control.ini` carries 0.70's own layouts (`[Login] Input_account` at (80,62); 1.21 had (63,103)). The
  `*_En113.ow` / `Na115_*.ow` overlays are not applied: no DLL names them, and in 1.21 `control.ini` already held
  the overlay values.
- `draw_ko.ini` (Korean) is the only file that defines the `DLG_NewPlayerGuild*` draws, so the English 0.70 build
  has 64 unresolved draw/ini references (1.21: 20).
- **pirateUI** (`interface\pirateui*.tga`), `nfront1` and `ndljm01/02` are still missing in 0.70, so the
  generated frames stay.
- Tooltip texts: `suspend/data/Suspend.ini` has 912 sections (1.21: 420) and `Buffs_suspend.ini` 856 (102).
  ContentGen exports them to `catalog-tooltips.json`.

## 0.70 minimap (dlgMap) [RE]

What UILogic_Main 0.70 draws for `dlgMap` on top of its XML (`UI/main/dlg/DlgMap.xml`, background `Other_00000423` =
part003 317,219-495,404 with the compass rose, N/E/S/W letters and the ribbon). Read from the 0.70 binary; the Unity
HudScreen follows it.

| Piece | Source | Placement |
|---|---|---|
| map disc | `interface/map/<scene>.bmp`, map ini `centerx/centerz` (= minimum corner), `width/height` | circle radius 54 around (88, 90) in the window |
| brass ring | part9 399,26-511,138 (112 x 112) | centred on the disc, every scene |
| fleur | part9 435,183-456,200 | on the ring at radius 54 + 7, on the camera's side of the player (angle from the camera yaw), turned to point outward |
| wind arrow | part003 261,281-277,373 | disc centre, turned by WindOrient + pi (0 = pointing down); maptype 1..3 |
| broadside arcs | filled fans, ARGB 0x885357AB | disc centre, maptype 1/2/5 with guns in ship equipment slot 4 / 5: centred on each beam, the gun's FireAngle wide, radius range / eyeshot x 54, at most 51 |
| reload rings | part9 triangle circles (66,240), (203,240), (340,240), radius 62 | maptype 2/5 only, while a battery reloads |
| coordinates | fonts.ini [INTERFACE] bitmap font (`fonts/interface normal font rus.tga`, glyph shadow +2,+2), "%4.1f" | x 12 and 118, y 0 |
| scene name | lblSenceName (ST12) | pure green (0,255,0) in the 0.70 captures |

Objects use `interface_main.ini [publicmap]` shapes by object kind (1 land self: part9 197,135-211,155; 4 / 104 sea and
ocean self: part9 185,131-194,155; 5 sea player 243,139-249,157; 6 sea NPC 227,140-232,157; 2 land player 6x6
ARGB 255,245,220,70; 3 land NPC 6x6 255,235,230,220; 8 goods 3x3 cyan; 105 ocean player 3x3 green; 120 / 121 war /
merchant ship 3x3), pictures with `Eddy = 1` turned by the heading; an object is drawn only while its rect lies wholly
inside the disc. Map ini marks (`markN.image/rect/x/y/name`) are drawn the same way, named on hover.

View radius ("eyeshot", world metres per 54 px): maptype 0 (land, harbours, default) 10; 3 (high seas 1000001 /
1000003) 50; 1 (offshore, 52 maps with NotShowMap), 2 (instance seas 19000xx) and 5: the longer gun range (Flight +
AddCannonFlight) + 60, or 100 without guns. The map texture is drawn unless maptype is 1 or 2 or the map ini has the
NotShowMap flag. On a drawn map the view centre is clamped to stay eyeshot inside the map's edges, so the disc is always
filled and the player marker moves off the centre near an edge (no empty disc parts).

## Open points

- tamode bits above 1/2 and the exact runtime placement of the character-select holder are inferred, not traced.
- INI windows whose frame is painted by code (logbook, guild, friends, system settings, character/ship sheets) render
  without background; the frame primitive for each still has to be matched (UILogic_Main/wn_3dwnd).
- Grids, list rows, progress values, tooltips (`suspend*`), combo lists and 3D model boxes are not populated (data
  binding is left to game code).
- Fonts are approximated with SimSun/Unity's built-in font; the client's bitmap fonts (INTERFACE, SUBHP) are parsed
  but not used yet.
