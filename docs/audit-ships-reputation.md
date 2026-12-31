# Audit: ships (buying, docking, rebuilding) and reputation / noble titles

Audit of OpenVCO against Voyage Century Online 0.70 (IGG, 2007-09), December 2026. The evidence is the 0.70 install's data
files (resource/ini, resource/UI), the era web sources already used by data/game (IGG 2008-2009 guides, 17173 / Tristan
2007, the sfvc and swichblade rebuild tables, woniu ship classes), and the research tables under data/research.
Numbers that no source gives are marked **estimate**.

## A. Ships

### What 0.70 does

| Topic | 0.70 behaviour | Evidence |
| --- | --- | --- |
| Shipyard sales | The shipwright sells the beginner ship only; better hulls come from rebuilding | UITEXT40, 2007 FAQ, IGG 2008 city pages |
| Buy dialogue | dlgBuyShipAsk: price question, name (16 letters, UITEXT41), "Change the new ship to flagship?" (UITEXT42) | DlgBuyShipAsk.xml, formatstring [BuyShip] |
| Selling a ship | There is no ship sale or trade-in in 0.70 (no NPC menu entry, no window, no formatstring) | npc_menu/*.ini, NpcMenuStr.ini |
| Selling a ship here | Ours (owner's decision 2026-12-26): the Shipyard Boss buys a docked ship for 20 % of the silver spent on her. Materials and ships received for free bring nothing; never the flagship, only in the port where she lies. Old saves do not say that a captain's first ship was free: she may bring up to 200 silver too much | ClientSession.ShipSale.cs, Data/ShipSale.cs |
| Dock | The Docker (gnnpc001.ini -40001 "Dock", NpcTxt00000028) keeps the other ships; dlgDock shows "Current Ship" and the docked ships, "Take out Ship"; a ship is taken out in the port where she was left | DlgDock.xml, NpcTxt00000009, formatstring [shipplace] "X is located at Y" |
| Equipment of a docked ship | 0.70: not recorded. BBO: each ship keeps her own ("Fittings followed their own hulls", field notes of 24 December 2026, London; armour, hook, figurehead, net and guns also on 21 December, Athens); crew, cabin goods and ammunition go with the captain; crew over the berths of the new ship is lost | BBO live [high] |
| Equipment of a docked ship here | As BBO (owner's decision 2026-12-27): figurehead, armour, ram, hook, thrower, net and mines stay on her like her cannons. Before, one set was shared by all ships. Old saves: the set stays on the ship in use. Ours: a piece of a ship docked in the same port can be brought to the ship in use, and a sold ship gives everything back | ClientSession.ShipGear.cs, Persistence/ShipGear.cs |
| Rebuild | dlgShipRebuild: class radios Battle / Merchant / Adventure, 3D model (current / after), up to five ships, "Requirement for reconstruction", "Rebuild Effect" | DlgShipRebuild.xml |
| Rebuild requirement | Silver, timber and metal of three levels, the mast and helm of the new level, Voyage (and Eloquence / Sea Battle) skill, and the ship attribute of the new ship's class: Structure (merchant), Maneuverability (adventure), Military Equipment (warship) | IGG aid=1073/1074 (2009), 17173 / Tristan 2007 |
| Rebuild ports | Levels 1: Athens, Beirut, Alexander, Istanbul (and any yard for level 1); 2 Genoa; 3-4 Algiers; 5-6 Seville; 7-8 Hamburg, Tortue; 9 Muscat, Seoul, Tortue; 10 Beijing, Seoul, Zhigu, Tortue, Ulleung, Jejudo | sfvc table, swichblade levels by port, igg-site ship_rebuild |
| Fleet size | Up to four ships in the original; **eight** here (owner's decision 2026-12-26). Simulated captains keep four | FleetRules.FleetMax, BotFleetMax (era guides) |
| Figurehead | Separate window dlgShipDecorate (figurehead upgrade) | dlgShipDecorate.xml |

### What OpenVCO did and what changed

| # | Finding | Fix |
| --- | --- | --- |
| A1 | The shipyard sold every hull up to the port's tier at **estimated** prices. | ships.json Rules.SoldTiers = [0]: only the beginner ship is offered (ShipsSoldHere). The beginner ship costs 1000 (was 800). |
| A2 | The rebuild check passed when **any** of the three ship attributes reached the level. | ClientSession.RebuildAttribute: the attribute of the target class is checked (Structure / Maneuverability / Military Equipment), and the refusal names it. |
| A3 | Rebuild ports were missing Tortue, Zhigu, Ulleung and Jejudo, and "Alexandria" did not match the yard's place name "Alexander". | ships.json Rebuilds.Cities updated. |
| A4 | Every bought ship was docked in "Athens" (FleetRules.Port), and a docked ship could be taken out in any port. | Bought ships and the old flagship are docked in this port (HerePort: the shipyard's place, else the market's). ChangeShip refuses a ship docked elsewhere: "X is located at Y". Ships of old saves without a port can be taken out anywhere. |
| A5 | The Docker had no dock option; only the shipyard's fleet menu opened the dock. | Talk(): NPCs with the Sail action get "Dock" (FleetOption.DockerDock 246), which opens the dock with the 0.70 Docker text. |
| A6 | The client had no dock window: view 19 fell into the shop window. | Client DockPanel (dlgDock.xml): current ship, two docked rows with scroll, location line, Take out Ship -> ChangeShip. |
| A7 | The client had no rebuild window: ShowRebuildShip and view 28 reached nobody. | Client RebuildPanel (dlgShipRebuild.xml): class radios, 3D preview of current / new hull (ShipDoll with a model override), five ship slots, requirement list, effect line, Rebuild -> RebuildShip. The server now also sends RebuildShipNeed (one token per requirement, "+" met / "-" missing) and ShipModel on the view-28 items. |
| A8 | The dye option sent ShowShipDye, a beta window no client opens. | The colour lists go to the shipyard dialogue (ShowDyeChoices); ClientSession.SendDyeTables switches the old script back on. |
| A9 | Bots never rebuilt: the population still bought hulls the shipyards no longer sell, and the playing bots never touched a ship. | ShipRebuildRules holds the rebuild rules for both. The population's captains rebuild under them towards the class of their role (docs/bots.md "Ship"): ship attribute experience as a player's flagship, silver set aside, materials bought, crafted or gathered and kept, a voyage to a rebuild port. Playing bots have a Rebuild behaviour (the rebuild window, the supply list, the item tab). The supply list names the two materials as the 0.70 namelist does (Level 1 Timber, Pig Iron). BotShipRebuildTests. |

### Checked and correct (code only)

- Buying: the name is 1-16 Latin-1 letters, the price is paid at the shipyard and the siege tax is collected; the new ship
  starts without cannons and with plain sail cloth.
- Changing ships saves the old flagship's hull, sail, sail cloth, cannons and cannon kind, and loads the new one's; sailors
  above the new ship's crew size are cut down.
- The rebuild consumes silver, timber, metal and the mast and helm of the new level, and keeps the ship's name and
  attribute experience.
- Cannon and armour slots follow ships.json per class (CannonsPerSide; armour, two cannon, three assistant, figurehead
  and ram cells on the Ship Property sheet).

### A ship brought from another port (2026-12-28)

0.70 has the field Pierage in the dock view, but no source gives a fee (**unknown**). BBO asks it for a ship that lies in
another port and brings her at once: 10,000 x level x level shown (levels 1, 2, 3, 4 and 10), 90,000 really paid once for a
level 3 ship (Athens to London). Ours (owner's decision): the same fee, by the same rule at the levels BBO did not show; a
level 0 starter ship costs 10,000. She does not arrive at once but needs the sailing time of the measured way
(`sea-distances.json`) with her own sails, a full crew and an empty hold, also while the captain is offline. One ship at a
time, no calling back, no refund, nothing lost. Company ships the same way. Simulated captains do not use it. If the clock
is set back, she never needs longer than the whole trip. All 50 ports have measured ways to each other; the three colony
places lie on no chart, so a ship is neither brought there nor from there, and the order is refused without payment. Code:
`ClientSession.ShipVoyage.cs`.

### Not fixed (open)

- **Figurehead upgrade** (dlgShipDecorate): RebuildStatuary is still a stub.
- **ShipServiceCommands** still registers stub commands that FleetCommands overrides (dead code).
- Rebuild silver per level and material counts come from the sfvc table; level 10's 45,000,000 silver is that table's
  figure and has no second source.

## B. Reputation and noble titles

### How reputation is earned (server today)

Quest rewards (task.ini reputation, ClientSession.Quests), discovery and treasure appraisal (ClientSession.Discovery),
event turn-ins (ClientSession.Events) and PvP kills (3 % of the victim's reputation is destroyed, 5 % of the rest goes to
the killer). Death costs Rule.Character.DeathReputationLossPercent. Amity is kept per nation (docs/titles-reputation.md):
quest rewards credit the nation they name, sea traffic and murders lower the victim's nation, trade discounts use the
port's nation.

### Titles

- Ranks 1-12 need 50 x R^4 reputation, 4 + 8R amity and a fee of 200 x R^4 silver (rules.json Nobility, the research
  table sec3_nobility_ranks).
- The nation's ruler grants the title of the nation's ladder: European, Japanese, Chinese, Korean or Pirate
  (rules.json Nobility.Courts / NationLadders), checked against the amity with that nation. City Officials only name the
  ruler.
- The title goes to Character.Titles and is picked in the Society tab of the character window (TitleList table).

| # | Finding | Fix |
| --- | --- | --- |
| B1 | The Japanese and Korean title ladders did not match the 0.70 namelist. | rules.json FactionTitles: Japanese Samurai ... Shogun, Tenno; Korean "Grand Guards" and "Bu Jiang". |
| B2 | The official's texts were made up. | 0.70 NpcMenuStr: NpcTxt137 (no higher title), NpcTxt139 (not enough money), NpcTxt138 ("Congratulations on your new Title! You can select your new title from the Society tab on your character screen.", sent as an upgrade message). |

| B3 | Amity was one number; the title check, trade discount and quests used it. | Amity per nation (CharacterRecord.NationAmity, Data.Nations); starting amity at creation (Ottoman 30, Greece/Spain/Tunisia/Merchant Alliance 20, Crete pirates -100); old records migrated once (AmityVersion), old value kept. |
| B4 | Titles came from a generated Official in about 40 cities. | The 0.70 menus put the title option (-45081) on ten rulers; the Almanac rulers at their 0.70 pins fill the other nations (22 courts). Officials point to the court. |
| B5 | The Society tab's "Amity with other countries" list was empty. | CountryAmity table (id 33) fills the 0.70 textgridRoleCity list. |

### Not fixed (open)

- **Title rewards**: no 0.70 source names a salary, item or access reward for a rank. The title is cosmetic plus the
  reputation itself (**no reward implemented, none found**).
- **Nationality**, the pirate ladder's start at -100, amity gates on quests, prison demotion and buying amity: see
  docs/titles-reputation.md "Open questions".

## Tests

tests/OpenVCO.Integration.Tests/ShipsReputationTests.cs covers the rebuild attribute per class, the 0.70 shipyard rules
and title names, the beginner-only shipyard, docked ships staying in their port, and the King of Athens's 0.70 messages with the Greece amity check.
TitlesReputationTests covers the courts at their pins, the ladders (12 ranks, no 13), quest amity by nation, a court
checking its own nation's amity and granting its ladder, the Official's directions, and the migration.
ShipEquipmentTests (rebuild parts), Research2007Tests.Nobility_ranks and
OriginalClientAuditTests.Shipyard_buy_window_backs_all_four_tabs still pass.
