# Client 0.70 (Sept 2009) vs beta 1.21 (2007)

OpenVCO now targets the **0.70 client** (the newest full client on ModDB, files dated up to Aug 2009). Beta 1.21 stays
supported. This page lists what changed, with counts. Sources: a file-by-file comparison of the two installs (name and
size), `OpenVCO.Dump survey` on both, ContentGen on both (`data/game/generated` = 0.70, `data/game/generated-121` =
1.21), and strings in the DLLs. No client files are copied into the repositories.

Neither install carries a version string. `OpenVCO.Formats.ClientVersion.Detect` tells them apart by files only 0.70
has: `resource/animation_new`, `DLL/VoyCli.dll` and `DLL/UIEdit.dll`.

## Size

| | 1.21 | 0.70 |
|---|---|---|
| files | 34,113 | 42,750 |
| bytes | 3.10 GB | 4.58 GB |

Most of the growth is new models (+2,231, 676 MB) and textures (+4,765, 743 MB).

| folder | added | changed | removed |
|---|---|---|---|
| DLL | 3 | 26 | 0 |
| resource/MODELS | 2,231 | 80 | 0 |
| resource/TEXTURES | 4,765 | 50 | 0 |
| resource/animation (+ animation_new) | 198 (+4) | 12 | 1 |
| resource/ini/objects | 805 | 119 | 18 (the `dockship/objects` copies) |
| resource/ini/scenes | 41 | 15 | 0 |
| resource/ini/window | 326 (40 map/, 256 map2/) | 74 | 4 |
| resource/PATH | 15 | 35 | 0 |
| resource/UI/main (XML dialogs) | 61 | 31 | 2 |
| resource/sound | 50 | 1 | 0 |
| resource/motive | 116 | 2 | 0 |

## Formats

Every reader handles 0.70 unchanged (survey: 0 failures over 22,256 TX, 7,653 GM, 543 BON, 177 AN, 288 ANI, 3,943
object inis, 5,194 INIs, 249 scene INIs, 1,078 UI files, 210 PATH, 64 GRS and 1,609 folderinfo files). New variants:

- **COL**: five 0.70 files are damaged. Their size is not a multiple of 4, for example `scene/011/001/SENG_3.COL` lost
  two bytes partway through. The full list is `scene/011/001/SENG_3`, `011/002/SENG_0`, `011/002/SENG_4`,
  `601/002/LEAF_4` and `701/002/TREE_0`. `ColFile` now reads them leniently and drops the trailing partial colour.
  There are also 51 stale COLs whose colour count differs from the GM (1.21: 16).
- **PATH** grids are no longer all 128x128. 0.70 has 167 at 128, 21 at 256, 19 at 512 and 3 at 1024 (1058001,
  1058999, 1521001); 1.21 has 197 at 128. `NavGrid` already scales by `[Path] width / columns`.
- **GM**: two new vertex types appear. Type 2 (stride 52) is in 9 files and type 3 (stride 60) in 1. Both were already
  handled by the type bits.
- **animation_new**: a second, smaller action set for the main characters (`man.an` 3.1 MB vs 8.0 MB,
  `woman.an`, `mainman.ani` with 293 clips vs 768, `mainwoman.ani`). It uses the same skeletons and the same BON
  files, which stay in `animation/`. `Animation.dll` picks the set from `system_set.ini [game] OldAction`. The
  shipped value is 1, which means the old set. `ResourceLocator.NewActions` / `FindAnimation` follow the same rule.
- **UI overlays**: `control_En1-8.ow` / `draw_En1-8.ow` are gone. `control_En113.ow`, `draw_En113.ow`,
  `Na115_*.ow` and `UI/draw_En113.ow` replace them. No DLL names an `.ow` file. In 1.21, `control.ini` already
  contained the `.ow` values. In 0.70, `control.ini` has its own newer layout (for example `[Login] Input_account`
  is at (80,62); 1.21 had (63,103)). So the `.ow` files are left-overs of the localisation tool and are not applied.

## Scenes and world (+41 scene INIs, 207 -> 248; every 1.21 scene still exists)

| scenes | what |
|---|---|
| 1601002, 1601020-1601025 | **Hurricane Island**: a beach port (on world map 1000001, east of the Azores) and six instances: beach, lizard cave, Cliff Valley, Ancient Grave, Giant Ship, Secret Cave |
| 1603001-1603004, 1603011-1603012 | **New World**: six ports, each a sea scene with its own Docker. They are Seward, Cruz, Salinas, Magellan Supply Station, San Francisco and San Diego, and world map 1000003 marks each one (x -3100 .. -4450) |
| 1602101-1602104 | rain-forest chain from Salinas to Cruz: Rain Forest Relic, Deep Forest, Lost World, Grave City |
| 1602201, 1602303 | an unnamed instance and The Cave of Flames |
| 1602400, 1602401 | Sea Battle Arena and Land Battle Arena |
| 1701xxx-1704xxx (16) | **player colonies**: four colony styles with four scenes each, loading pictures `zming01-05` (殖民 = colony), music 1046-1052. The XML dialogs `DlgChooseColonieHafenStyle` and `DlgChooseCityName` belong to this feature. The client gives these scenes no names |
| 1099006 | a church that `ini/CamPos/campos_BigChurch_*` / `SmallChurch_*` camera paths fly through (ceremony scene) |
| 1001000, 1058022, 1900201 | Oslo instance 0, a second Stockholm Offshore copy in the Beijing group, a Crete Offshore prologue copy |

- City maps add named-NPC marks drawn with `interface\part34.tga` (35 marks). Examples are Evaluation Masters,
  Merchant's Alliance principals, the Fleet Combat Trainer and the Maltese envoys. ContentGen classifies them as
  `person`, not as exits.
- `ini/window/map2/` (256 files) is a second set of map INIs. `mapcity.ini` (32 sections) and `mapsea.ini` (15) are
  new map tables.
- ContentGen: 0.70 gives 474 links (1.21: 410), 809 NPCs / 334 shops (692 / 266), 911 monster spawns in 57 scenes
  (866 / 50), and 220 creature models (152).

## Models, ships, monsters

- `ini/objects` by id family (1.21 -> 0.70):
  - 20xxxxx ships 52 -> 62 (new hulls 2011061-2011070; `shipinfo.ini` 40 -> 43 sections: 2011061-063)
  - 31 heads 28 -> 36
  - 33 creatures 149 -> 217
  - 34 bodies/garments 267 -> 403
  - new families 35xxxxx (10), 10xxxxx (5 scene props), 70xxxxx (3)
  - 40 items 1,172 -> 1,334
  - 60 props 101 -> 114
- 68 new creature models, mostly `3324045-3324297`. Most have no client name link; the ones that do include Wolf Cub
  variants, Gladiator and Wolf Lord. The 0.70 ebook (`ebooktask.ini [EB030501]`) names who lives where: 203
  scene/creature pairs resolve.
- MODELS growth: `object/ship` +299, `object/actor` +232, `object/xinwuqi` (new weapons) +122, and scenes 602/603
  (+325) and 701-704 (+314).
- `animation/` +198 files (new BON/AN/ANI for the new creatures and actors).

## Tables

| table | 1.21 | 0.70 |
|---|---|---|
| `ini/window/Tasks.ini` (quest journal sections) | 74 | **597** (InstanceDailyQuest 144, MainQuests 49, Christmas 31, 1.13-1.15 tasks 160, Tortue City 22, Round-the-island 18, Fishing Day 15, Valentine 14, ...) |
| `ini/window/task.ini` (lines) | 8,873 | 9,091 |
| `ini/window/makingitem.ini` (recipes) | 741 | 780 |
| `ini/window/buyview.ini` (trade goods) | 114 | 210 |
| `ini/window/Buffs.ini` | 103 | **856** |
| `ini/window/stuffmap.ini` | 7 | 17 |
| `ini/SpecialEffect.ini` / `particles.ini` | 119 / 351 | 181 / 481 |
| `suspend/data/Suspend.ini` / `Buffs_suspend.ini` (tooltips) | 420 / 102 | 912 / 856 |
| `ini/window/ebooktask.ini` (in-game e-book) | - | 507 |
| `common_table.ini` / `role_prop.ini` (property schemas) | - | 207 / 4 |
| `Drug.ini`, `AutoRecover.ini`, `AntiWallow.ini` | - | 8, 12, 3 |
| `skill.ini`, `finding_*.ini`, `NpcMenuStr.ini`, `AttackCity.ini` | | unchanged section counts |

- Generated (ContentGen): 2,195 goods/props (1.21: 2,097), 415 recipes (413), 699 quests (698), 46 shipyards (44), 64
  gathering nodes (59), 14,799 strings (9,418), 59 stunt tooltips with SP costs (`catalog-tooltips.json`).
- The 0.70 Tasks.ini journal (597 entries) is catalogued in `catalog-quests.json`, but not yet turned into runnable
  quests beyond the 1.21 set.
- `ebooktask.ini` is a rich 0.70-only source. It holds the monster distribution per scene (imported), ship stats and
  driving requirements per hull, the ship-modification ports per tier, the level 1-61 ability quests per port, and the
  nobility ranks.

## Text

| | 1.21 | 0.70 |
|---|---|---|
| `namelist.idres` | 9,431 | 14,874 |
| `TextList.idres` | 368 | 562 |
| `ui.idres` | 214 | 299 |
| `NewTask.idres` | - | 2,444 |
| `ebooktask.idres` | - | 55 |
| idres strings, all (survey) | 10,595 | 29,371 |
| UI display strings (en) | 10,075 | 15,797 |

New key prefixes include `CJ6xxxxx` (0.70 instance names), `NPC0xxxx` (named NPCs on maps) and `IDName_Pet04xx`
(the elk pets).

## UI

- XML dialogs: 106 -> 167 files, and 80 -> 141 windows built. New dialogs include auto-play/auto-path/auto-collect,
  auto-recover, colony style/city name, e-book, task navigation, try-on room, port browser, skill development routes
  (military/trade/industry/gathering/hunter/sea rover/regius army...), arena queries (battle/hero/confront), celebrity
  lists, chat channel manager, booth finder, login password/modify password, sailor bar, captain appointment, war,
  pet shortcuts and prelude. `dlgAccount.xml` was removed.
- `draw.ini` 1,034 -> 2,023 sections, `control.ini` 612 -> 673. `draw_ko.ini` (Korean, 993 sections) is new. It
  is the only file that defines the `DLG_NewPlayerGuild*` draws, so the English 0.70 UI has 64 unresolved references
  where 1.21 had 20.
- **pirateUI textures**: `interface\pirateui.tga`, `pirateui1/2/3.tga` are still missing in 0.70 (340 draw
  references), and so are `nfront1` and `ndljm01/02`. The generated replacement frames are still needed.
- `TEXTURES/interface` +680 and `TEXTURES/ad` +14 (in-game ad textures, see ADClient below).

## DLLs and executables

- **VoyCli.dll** (new, 905 KB): a network layer (`\Source\VoyCli\DNetWork.cpp`, `DGameMan`, `DSocketSet`;
  WS2_32 + WinInet, socks proxy support). `VoyClient.dll` loads it. The protocol migration covers it (docs/protocol.md).
- **ADClient.dll** (new, 397 KB): an in-game advertising client (`INGAMEAD_CLIENT::IGAClient`, `AdSpot`,
  `AdSpotImpression`, `AdTextureData`, `GNetLogin*`; reads `login.ini`; `TEXTURES/ad`). `GameProj.dll` loads
  it. It is not needed offline.
- **UIEdit.dll** (new, 238 KB, a debug build from `client\Rubbish\UIEdit`): a developer UI editor
  (`CWndSystem`). It is not needed.
- 26 of the 1.21 DLLs and `Core.exe` changed. New root files: `BugReport.exe/.ini`, `dbghelp.dll`,
  `Login_set.INI`, `WebLink.ini` (e-book/shop/blog web panels, `[AgentMode] mode = aborad`), `cam.ini`,
  `AutoRecover.ini` and `ActEditor/` (stored emote acts, `DlgActEditor.xml`).

## Sound and music

- 7 new music tracks `1046_1.ogg`-`1052_1.ogg` (only 1046 is used, by the colonies of styles 1 to 3; the others by no scene) and 43 new effects
  `5371_1.wav`-`5413_1.wav`.
- `ini/sound.ini` 196 -> 211 sections; `Soundeffect.ini` 360 -> 407 lines.

## What OpenVCO does with it

- Server: `EmulatorSettings.ClientVersion` (`"auto"` by default) is detected from `ClientPath` and selects
  `data/game/generated` (0.70) or `data/game/generated-121`. Bots and tests follow the same choice.
- ContentGen: the default output follows the detected client. The 0.70 rules are in `Generator.Client070.cs` (New World
  ports, colonies, server-entered scenes, `person` marks). `Generator.Placement.cs` holds the ebook monster
  distribution and pack placement, and `Generator.Tooltips.cs` the stunt and buff texts.
- Formats tests run every bulk reader against both installs (`VCO_CLIENT_PATH_070`, `Client070Tests`). Tests that pin beta
  1.21's own numbers (`...121`) read `VCO_CLIENT_PATH_121`, never `VCO_CLIENT_PATH`, which is the 0.70 install in a full run.

## Server side of the 0.70 content

docs/instances-colonies-arenas.md: Hurricane Island (beach + six floors) and the Mayan instance as per-party copies with
entry rules, floor gates, lifetime and reset, populated from the 0.70 namelist (279 monsters); all 597 journal entries
runnable (NewTask.idres navigation for turn-in NPCs and rewards, parsed objectives, chains, dailies with cooldowns);
guild colonies 1701-1704 (IGG 2008 founding and levelling rules); land and sea arenas (1-v-1, penalty-free); New World
traders, band and shipyards. The six sea instances still have no scenes in 0.70.

## Open

- Auto-play/auto-path, the try-on room, the new skill development routes, the e-book ability quests (D0304) and the
  1602201 / 1602303 instances (Cave of Flames) have no server side.
- The client has no names for colony scenes; the generated names ("Colony n stage m") are made up.
- The arena query dialogs and the data feeds (`sc*` verbs, tables) of the route, fleet, auction and sailor-bar windows;
  the server answers their command words with messages (docs/systems-070.md). Buffs: docs/buffs.md.
