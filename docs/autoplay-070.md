# The 0.70 auto play and the OpenVCO scripts

The English 0.70 client (IGG, 2007) has a client-side auto play: the dlgAutoPlay window on the map frame (`btnAutoPlay`),
with three pages, and its settings in `AutoRecover.ini` next to the game. This page lists every option of it, what the
program does with it, and where the OpenVCO scripts (`src/OpenVCO.Bots/Autopilot`, the client's Autopilot settings window)
cover it.

Sources:

- **[data]** `resource/UI/main/dlg/dlgAutoPlay.xml`, `dlgAutoRecover.xml`, `dlgAutoCollect.xml`; the page art
  `TEXTURES/interface/AutoPlay.tga` (draw.ini `dlgAutoAttack` / `dlgAutoRecover` / `dlgAutoCollect`), whose baked-in
  captions are quoted below; `UI/lang/.../TextList.idres` (CtrlT00000474-478, 1482, 1483); `ini/window/AutoRecover.ini`,
  `ini/window/Drug.ini`; `ini/window/numtostring.ini` [OTHER] 6-8.
- **[RE]** `DLL/UILogic_Main.dll` (0.70) disassembled: dlgAutoPlay create 0x1010d729, OK handlers 0x1010e2f0 /
  0x1010e9xx, ini load / save 0x1010e5xx-0x1010f1e4, the 1.2 s tick 0x10110a90, Active Attack 0x10110160, recovery
  0x10110c60 (+ 0x10111130 / 0x10111200 / 0x10111370), pick-up filter 0x10110710, spoils window (dlgCollect)
  0x1007d510 / 0x1007d680.
- Bounty Bay Online 1.9 packs its UI (package.cfg) and ships an empty `AutoRecover.ini`; it was not needed.

"Confirmed" = read from the data or the disassembly. "Inferred" = the meaning is a reading of the code or the caption
and could be wrong in detail.

## How the 0.70 auto play runs

- Pressing **Yes** (the OK button of a page) saves the window to `AutoRecover.ini` and switches the auto play on. It is
  client-side only: it sends the same commands a player's clicks send. [RE, confirmed]
- Every **1.2 s** (0x4B0 ms), while the character has HP: Active Attack, then one Recovery row, then the pet rows. [RE,
  confirmed]
- Pick Up is not on the tick: it runs when the server fills the spoils window (item view 25) of a kill. [RE, confirmed]
  A kill further away than ClientSession.LootReach (3.5 m, a shot from afar) fills it only once the killer has walked to
  the corpse (rc8 tester; [server]).
  What the bag has no room for when the corpse goes stays in the window until he leaves the area (owner 2026-12-30): it comes up again once
  there is room, and with all 18 cells taken the oldest gives way. A sunk ship only says that the bag is full. The auto play asks twice for
  such an article, then every ten seconds [our addition].
- There are no stop conditions, no return to town, no avoiding players and nothing at sea except the Recovery rows for
  hull and sailors. Auto sail (`AutoDrive 1/0`, fun.ini fun4/fun5) and auto path (dlgAutoPath) are separate features.

## Options

### Page 1: Killing Monsters (`radioAutoAttack`, CtrlT00000474 "Killing Monsters")

| Control | Caption | What it does | |
|---|---|---|---|
| ckAutoAttack | Active Attack (Use TAB to locate monsters) | Every tick: keep attacking the current target; when its RatioHP has not changed for **60 s** (0xEA60 ms) give it up and take the **nearest** selectable monster (object type 3 with SelectState 1) **within 100 m** of the character. No level filter, no home spot. | confirmed |
| ckAttackLock | Auto-Attack (CtrlT00001482) | The check box is created but **never read** in 0.70: no effect. (A later client's `AutoRecover.ini` has [AutoAttack] AttackLock, IsAttackrange, AttackRange = 10; none of these strings is in the 0.70 DLLs.) | confirmed (no effect) |
| ckAutoDefence | Passive Attack (Attack any targets that attack you first, land targets only) | On a change sends "Switch Retort"; the game's own counter-attack switch (self property EnableRetort). | confirmed (command), inferred (server side; ours: `ClientSession.Retort.cs`) |

### Page 2: Recovery (`radioAutoRecover`, "Recovery"; columns Selection, Cordon, Medicine Selection, Time Interval(sec))

| Row (ini section) | Caption | Cordon | Interval | What it does | |
|---|---|---|---|---|---|
| HP1 | HP | yes | yes | Use the medicine when HP < cordon (and < MaxHP), at most once per interval. | confirmed |
| HP2 | HP FirstAid | yes | no | Same, no interval (each check while under the cordon). | confirmed |
| MP1 | SP | yes | yes | As HP for SP. | confirmed |
| MP2 | SP First Aid | yes | no | As HP FirstAid for SP. | confirmed |
| BUFF | Special State | no | yes | Use the item once per interval, whatever the state (Drug.ini: stimulants). | confirmed |
| BUFF2 | Other | no | yes | The same for the "other" list (Drug.ini BUFF2). | confirmed |
| SHIP | Hull Durability | yes | yes | Repair item when the ship's durability < cordon. | confirmed |
| SAILOR | Wounded Sailor | yes | yes | Sailor item when the **wounded** sailors (NumSailorBad) > cordon. | confirmed |
| AUTORECOVER | Open HP Auto-recovery | | | Master switch of the page. | confirmed |

Details [RE, confirmed]:

- The cordon is a **value**, not a percentage: HP / SP points, durability points, wounded sailors (a saved
  `AutoRecover.ini` holds `warningline = 3500` for HP1).
- The interval is in **seconds** (×1000 ms). A missing key reads as 4 s for HP / SP / ship / sailor rows and 4000 s for
  BUFF / BUFF2.
- One row is checked per tick, in turn (a bit mask of the ticked rows).
- The medicine is the row's `selectdrug` (a Drug.ini key), used by name. The combo box lists the row's Drug.ini section.

### Page 3: Pick Up (`radioAutoColloect`, "PickUp")

| Control / ini | Caption | What it does | |
|---|---|---|---|
| cbLoad + inLoad (LOAD) | Weight Warning Line | Take nothing once the load reaches the line (a load value); notice OTHER 6 "Your package load has reached the alert value of load. Pick the item up after clearing your package or modifying the alert value of load." | confirmed |
| ckException0 (Exception0) | Loot Everything Except White Gear | Leave equipment (ItemType 10) of QualityLevel 0 or 1. | confirmed |
| ckException1 | Loot Everything Except Green Gear | QualityLevel 2. | confirmed |
| ckException2 | Loot Everything Except Purple Gear | QualityLevel 3. | confirmed |
| ckException3 | Don't pick up the items that are heavy. (CtrlT00001483) | Leave every item whose Weight is above 0 (a fraction counts as 1). | confirmed |
| COLLECTMODE | (no control in dlgAutoPlay; the unused dlgAutoCollect had safe / auto mode radio buttons) | Safe mode, on by default: leave equipment when 2 or fewer slots are free in its bag tab, ItemType 12 when 4 or fewer; notice OTHER 7 "Your package doesn't have enough space. Pick the item up after clearing your package or changing auto pickup settings." (both: OTHER 8 "Not enough spaces or loads available!"). | confirmed (code), inferred (which bag tabs) |
| cbAutoCollect (AUTOCOLLECT) | Open Autoloot | While on, the spoils window does not open; each spoil that passes is taken ("Select 25 0 slot"). | confirmed |

### Outside the window

| ini | Where | What | |
|---|---|---|---|
| AutoFeedPet, AutoHealthPet, AutoHPPet | the pet window (dlgPet), not the auto play | Feed the pet / pet medicine (petmedicine001-004) below a line. | confirmed (strings), not part of the auto play |
| Drug.ini | | The medicine lists of the eight rows. | confirmed |
| autoRecoverIcon / autoCollectIcon | interface textures | Small status icons for recovery / autoloot. | inferred |

## OpenVCO

The HUD's auto play button (DlgMap.xml btnAutoPlay) opens the Scripts list, and the auto-track button (btnAutoPath) is
hidden. The client's old ports of both windows (AutoPlayPanel and AutoPathPanel, with the auto play half of the
`AutoPilot` helper) were removed once nothing reached them; the scripts cover them as follows. Settings: **Autopilot** window
(Ctrl+P, "Settings..." in the Scripts menu), tabs **Killing Monsters**, **Recovery**, **Pick Up**, **Sea battle**.

| 0.70 option | OpenVCO equivalent | Status |
|---|---|---|
| Active Attack | Farm script (`FarmBehaviour`), "Active Attack" (FarmSettings.ActiveAttack) | covered; OpenVCO adds the farming radius around the start spot, the level window, target priority, skipping taken monsters and packs |
| Give up a target unhurt for 60 s | "Give up a target unhurt for" (GiveUpSeconds, default 60) | **added** (the farm gave up any fight after 45 s before) |
| Nearest monster within 100 m | "Attack first: Nearest", "Farming radius" (10-200 m) | covered |
| Auto-Attack (no effect in 0.70) | "Keep to one kind of monster" (AttackLock; named "Auto-Attack" until 2026-12-29, which players took for the auto play itself): keep to the kind of monster selected at the start, else the first one attacked | **added** (OpenVCO meaning) |
| Passive Attack | "Attack any targets that attack you first" (FightBack) in the farm; "also when no script runs" (AutopilotProfile.PassiveAttack, also "Automatic counter-attack" in the Control Panel), told to the server with "Switch Retort": an idle captain on land strikes back, never while he walks, gathers, crafts, trades or talks | **added** outside the scripts; farm-only "Active Attack off" = passive farm, **added** |
| HP / SP | Recovery rows HP, SP: Cordon (%), Medicine Selection, Time Interval(sec) | covered; Medicine Selection and the interval **added** |
| HP FirstAid / SP First Aid | rows HP FirstAid, SP First Aid (no interval: each 1.2 s) | **added** |
| Special State / Other | rows Special State, Other (no cordon, once per interval; default 600 s) | **added** |
| Hull Durability | row Hull Durability (sea battle and routes: "Use repair and sailor items") | covered |
| Wounded Sailor | row Wounded Sailor: fit crew below the cordon % | covered (different trigger, see below) |
| Open HP Auto-recovery | "Open HP Auto-recovery" (AutopilotProfile.AutoRecover): the rows also run with no script, in Harvest and on trade routes | **added** |
| Cordon as a value | cordon as a percentage | different on purpose: a percentage keeps working as HP grows |
| Weight Warning Line | Pick Up "Weight Warning Line" + "alert at load" % (PickUpSettings.LoadCheck / LoadLine), notice OTHER 6 | **added**; different on purpose: treasure map pieces (cbtsp1-4) are taken all the same (owner 2026-12-29) |
| Except White / Green / Purple Gear | Pick Up "Loot Everything Except ... Gear" (SkipWhite / SkipGreen / SkipPurple; ItemType 10 by QualityLevel) | **added** (the server gives no QualityLevel yet: all gear counts as white) |
| Don't pick up heavy items | "Don't pick up the items that are heavy" (SkipHeavy: Weight above 0) | **added**; different on purpose: treasure map pieces (cbtsp1-4) are taken all the same (owner 2026-12-29) |
| COLLECTMODE safe mode | "Keep room in the bag" (SafeMode, default on), notices OTHER 7 / 8 | **added** |
| Open Autoloot | farm "Pick up loot" (with the filters); "Open Autoloot" (PickUpSettings.Always) with no script running | **added** outside the scripts; filters **added** to the farm |
| Auto sail (AutoDrive) | Auto navigate, trade routes | covered (separate 0.70 feature) |
| Auto-track window (dlgAutoPath): NPCs of the port | Find NPC... (city, port, suburbs and houses; talks on arrival) | covered |
| Auto-track: X / Z boxes and Move | "Go to X / Z, Move" in Find NPC (land) and "Sail to X / Z, Move" in Auto navigate (sea) | **added** (moved from the removed window) |
| Auto-track: tracking box off (only tell where the NPC is) | Find NPC shows the chosen NPC's scene and coordinates | covered |
| Pet feeding (pet window) | none | not part of the auto play; not done |

What OpenVCO adds beyond 0.70 (kept): rest between fights, running away, stop after kills / minutes / a knock-out, stunts
and Heal in fights, the sea auto battle, trade routes, harvest and planting.

Differences that stay:

- Cordons are percentages; the 0.70 window took points (and the Weight Warning Line a load value).
- Wounded Sailor fires when the fit crew falls below the cordon; 0.70 fired when the wounded count rose above it. Our
  server's sailor items add fit sailors, so the trigger follows what the item does.
- Recovery rows are checked every tick (one use per tick), not one row per 1.2 s in turn.

## Code and tests

- `AutopilotSettings.cs`: SupplyKind HpFirstAid / SpFirstAid / Special / Other, SupplyRule.Selected, FarmSettings
  ActiveAttack / AttackLock / GiveUpSeconds, PickUpSettings, AutopilotProfile.AutoRecover / PassiveAttack. Profiles saved
  before these get the new rows switched off.
- `Supplies.cs` (rows, intervals, selected medicine), `Looting.cs` (Pick Up filters and notices), `AutoPlayHelpers.cs`
  (recovery, autoloot and passive attack with no script running), `FarmBehaviour.cs` (Active Attack off, Auto-Attack lock,
  60 s give-up, filtered loot).
- Client: `UI/Panels/AutopilotPanel.cs` (the four tabs), `Game/Captain.cs` (Drug.ini rows and the install's
  AutoRecover.ini selectdrug as the first Medicine Selection; the selected monster for the lock).
- `tests/OpenVCO.Integration.Tests/AutoPlay070Tests.cs`: settings round trip and old profiles; recovery outside the
  scripts (selected medicine, first aid twice under the cordon, Other on its interval at full HP, master switch off);
  autoloot filters (white gear, heavy, weight line, then taken without filters); farm with Active Attack off attacks
  nothing, and the Auto-Attack lock keeps to one kind with two kinds around.
