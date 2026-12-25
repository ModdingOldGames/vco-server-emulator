# Character inventory tabs in 0.70

## Evidence

The English 0.70 localization in `resource/UI/lang/china/mapped/namelist.idres` pairs Arms with Equipment Column, Stuffs with Article Column and Tools with Item Column. It names IDName00004657 Turtle Shell and IDName00004658 Crab Pincers. The labels in `resource/UI/main/dlg/DlgRoleGoods.xml` resolve through ui.idres and TextList.idres. Some internal button names disagree with the visible labels. UILogic_Main.dll contains separate Stuffs and Tools grid names. These observations identify the UI. We have not recovered a complete item-to-tab table from the binaries.

The [2009 StrategyWiki adventurer guide](https://strategywiki.org/wiki/Voyage_Century/Adventurer_Quests) places sea discovery logbooks in the character's Article column. [Sina's 2005 equipment guide](https://games.sina.com.cn/o/z/hhsj/2005-04-26/223460.shtml) describes the worn equipment area, including hand tools and telescopes. Neither source specifies a tab for Turtle Shell. The 0.70 quest instructions in `resource/ini/window/task.ini` explicitly direct players to use seeds from Item.

## Emulator rule

| Destination | Contents |
| --- | --- |
| Equipment (1) | Wearable gear, with the existing Item overflow rule |
| Article (2) | Stackable materials including animal drops, ore, wood, harvested crops and fish. Sea discovery logbooks keep their existing separate handling. |
| Item (3) | Seeds, medicine, drawings and other ordinary items |
| Ship supplies (7) and Cargo (8) | Provisions and trade goods respectively |

**Estimate, medium confidence.** Based on the player report and localization, use the catalogue's `GoodsType = Material` except for seeds. The catalogue contains reconstructed classifications. All dyes and Paint are materials: BBO lists them on the material shelf, and 0.70 has no separate class for them. The green, black, white and yellow dyes and Paint had no class until 2026-12-24 and fell on the Item page; login moves them. Matching numeric ItemType 11 alone would also catch ship parts. The Turtle model 3300006 has a Turtle Shell drop in the emulator's model loot table. Its icon is still an approximate match.

At login, move legacy material stacks from Item to Article, combining ordinary stacks where possible. If there is no space, keep the old stack in Item. Recipes and quest hand-ins count both locations. A full destination leaves new loot in the pickup window. The server tracks both the tab and the slot when a player sells or transfers a stack.

See `tests/OpenVCO.Integration.Tests/MaterialBagTests.cs` for pickup, capacity, market, hand-in, exchange and save migration checks.
