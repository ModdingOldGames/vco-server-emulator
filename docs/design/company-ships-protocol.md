# Company ships: messages between server and client

2026-12-26. The design is `organisations.md` section 8. Everything here is ours: 0.70 has no companies and no such window. The
original client needs no support. Server: `ClientSession.CompanyShips.cs`; data: `data/game/company-ships.json`.

## 1. Numbers

| Company | Key | Number | Head hall | Shipwright (NPC) | Sail (S/SailTex) | Class |
|---|---|---|---|---|---|---|
| East India Company | eic | 1 | 1990001, London | 898022 Isaac Tarrant | 2990001 | merchant (1) |
| Astrolabe Society | astrolabe | 2 | 1990002, Lisbon | 898113 Filipa Quaresma | 2990002 | adventure (2) |
| Black Pennant Company | blackpennant | 3 | 1990003, Genoa | 898213 Agnese Boero | 2990003 | warship (0) |

Every ship has a model of our own (owner's decision 2026-12-26). `Model`, `ShipModel` and the lists carry these ids:

| Grade | East India | Astrolabe | Black Pennant |
|---|---|---|---|
| I to V | 2019021 to 2019025 | 2019031 to 2019035 | 2019041 to 2019045 |

The last digit is the grade. Until a model exists, and for clients that do not draw ours, the normal 0.70 ship of the same size stands
in (`item-models.json`, the client's `fallbacks.json`); hull size and picture come from it too. The values never depend on the hull:

| Grade | Size (S/Level) | East India | Astrolabe | Black Pennant |
|---|---|---|---|---|
| I | 2 | 2011018 | 2011006 | 2011034 |
| II | 4 | 2011026 | 2011020 | 2011029 |
| III | 6 | 2011014 | 2011015 | 2011005 |
| IV | 8 | 2011030 | 2011003 | 2011010 |
| V | 9 | 2011027 | 2011023 | 2011009 |

## 2. How a ship looks

**One new object property: `S/Company`** (U32, end of `properties.json`) = company number x 10 + grade, so 11 to 35; 0 = a normal
ship. Company figurehead, pennant colour and tooltip come from it.

- `S/SailTex` carries the company's cloth as any other cloth. A company ship always wears it: her sails cannot be dyed, her
  hull can be painted (`S/Color`).
- `S/ArmStatuary` still names the fitted 0.70 figurehead with its stats. When `S/Company` is not 0, ours is drawn instead,
  also when none is fitted. A hull without a row in the client's table shows the fitted one.
- `S/Flag` stays 0. It is an index into 0.70's flag pictures and has no company pennant; the colour comes from `S/Company`.

Where it is sent:

| Where | Message |
|---|---|
| Own ship and other captains at sea and on the ocean | the ship's object properties, and the rigging set after she is shown |
| Ship at the city dock, own ship window | the ship view's entry (`ViewId.Ship`, item 1), beside `S/SailTex` and `S/Color` |
| Fleet, dock and sale list | `scFleetList`, head line, see below |

`scFleetList`: the head line gets a sixth cell. `serial,mode,most,port,parts,companies`. `parts` belongs to the masts and helms
(`mast:percent:helm:percent` a ship, joined with ";"). `companies` holds the `S/Company` number of every ship in the order of the rows,
joined with ";": `7,dock,8,London,0:3:0:3;4:3:0:3,0;11`. The rows do not change; a row's cloth cell already belongs to that ship.

## 3. Opening the window

The shipwright's ordinary talk page has the answer **698**, "Show me the company ships". The server answers with a `Window` message
and closes nothing: the client opens the window in place of the conversation. Leaving the hall, talking to somebody else or
`CloseMenu` ends it.

JSON answers go out like the Workshop's: `CompanyShip <kind> <offset> <length> <piece>`, base64 of UTF-8 JSON in pieces.
Kinds: `Window`, `Done`, `Refused`. Names of companies and cities come translated; everything else is a code or a number, and
the client has the words.

### Window

```json
{
  "Serial": 12, "Npc": 898213, "Company": 3, "Key": "blackpennant", "Name": "Black Pennant Company", "City": "Genoa",
  "Rank": 6, "Owned": 2, "ShipName": "Red Widow", "ShipPort": "Genoa", "Sailing": true, "Fitted": false, "Next": 3,
  "Fleet": 3, "FleetMax": 8, "Join": "",
  "Yard": { "Npc": 0, "Scene": 0, "X": 0, "Z": 0 },
  "Now": { "Grade": 2, "Hull": 6870, "Sail": 2690, "Load": 495, "Cannons": 60, "Sailors": 95, "Fight": 34, "Structure": 12, "Move": 9 },
  "Grades": [ {
    "Grade": 3, "Rank": 6, "Tier": 6, "Model": 2019043, "Type": "IDName00004720", "Look": 33, "SailTex": 2990003, "Color": 0,
    "MastFront": 0, "MastMiddle": 0, "MastBack": 0, "NewName": "",
    "Values": { "Grade": 3, "Hull": 10460, "Sail": 5270, "Load": 675, "Cannons": 90, "Sailors": 145, "Fight": 50, "Structure": 12, "Move": 9 },
    "State": "upgrade", "Missing": "", "Have": 0, "Want": 0,
    "Needs": [ { "Kind": "rank", "Skill": "", "Have": 6, "Want": 6, "Met": true } ],
    "Materials": [ { "Kind": "timber", "Item": "IDName00003848", "Level": 3, "Want": 120, "Have": 131, "Bag": 31, "Hold": 0, "Warehouse": 100, "Account": 0 } ],
    "Take": { "Bag": 420, "Hold": 260, "Warehouse": 0, "Account": 1000 },
    "ExpLost": 500
  } ]
}
```

- `Owned`: grade of the captain's ship of this company, 0 = none. `Next`: the grade that can come next, 0 after grade V.
- `Now`: the company ship, or the ship the captain sails when he has none (`Grade` 0). Without figurehead, mast and helm, as
  repaired. `Fight` is Military Equipment, `Structure` Structure, `Move` Maneuverability.
- `Values`: what this captain would really have, his levels counted. For the grade he owns it equals `Now`.
- `Grades` always has all five.
- `Needs`: `rank`, `skill` (with the skill's key), `voyage`, `silver`. For the Astrolabe Society the main skill is Voyage, so there is
  one line, `skill`, with the higher number, and a second `skill` line, Sea Battle, which every ship of that class and size asks of its captain.
- `Have` of a material is the sum of the four places. `Take` says how many pieces would leave each place, for the question
  before paying. It is filled only for `buy` and `upgrade`.
- `Yard`: the Shipyard Master in the port, for "marks the way". `Join`: who takes new members, translated, for `member`.
- `ExpLost`: experience towards the next level of the main attribute that ends with this upgrade, 0 = none. `Fitted`: masts or a
  helm are fitted that the upgrade loses. The question before paying says both.
- `NewName`: the name a bought ship gets. She can be renamed at a shipyard like any other.

**State** of a grade, first match wins:

| State | Meaning | Numbers |
|---|---|---|
| `own` | this is his ship | - |
| `top` | this is his ship and the highest grade | - |
| `had` | a lower grade than his | - |
| `member` | not a member | - |
| `away` | owns the ship but has left, or is sworn to another company | - |
| `rank` | rank too low | Have, Want |
| `order` | an earlier grade comes first | Want = that grade |
| `missing` | skill, silver or material missing; `Missing` = `skill`, `voyage`, `silver`, `timber` or `metal` (`Want` and `Have` of it) | Have, Want |
| `place` | no free place in the fleet, first ship only | Have, Want = ships, places |
| `port` | the ship lies in another port, `ShipPort` | - |
| `sea` | the ship is at sea | - |
| `buy` | can be bought | - |
| `upgrade` | can be upgraded | - |
| `closed` | not released yet (`OpenGrades` in the data, 5 today) | - |

"Sworn to another company": rank 7 or more there and less than rank 7 here.

## 4. Buying and upgrading

`CompanyShip take <serial> <grade>`: buys grade I or upgrades to the grade. The serial is that of the last `Window`. Each `Window` has a new
one, and a used or old serial pays nothing: the server answers with a fresh `Window` only. So a double click buys once.

The server checks everything again, then takes silver and materials and changes the ship in one step, all or nothing.

- **`Done`** `{ "Grade": 3, "Bought": false, "ShipName": "Red Widow", "Port": "Genoa" }`, then a fresh `Window`. A bought ship waits in the
  dock of the hall's port; an upgraded ship stays where and what she was, flagship or docked.
- **`Refused`** `{ "State": "missing", "Missing": "silver", "Have": 5, "Want": 40000 }`, then a fresh `Window`. States as above, and `busy`: a
  trade, a stall, a fight, a duel, or an article in the hand.

The same result also comes as an ordinary line in the chat, in the captain's language.

`CompanyShip look` asks for a fresh `Window` (after a skill level, for example). `CompanyShip close` ends it.
