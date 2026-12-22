# BBO deep research: the sea

Findings from the tester's BBO field research log, applied to Reborn. **Data up to checkpoint 20261221T1420Z**
(`the field research log/checkpoints/research-20261221T1420Z.sqlite`, commit 1aecf4a of that folder). Event and session ids
below refer to that database. BBO is a later version of 0.70: where its numbers are inflated we keep the documented 0.70
values; where a mechanic, formula or rate is observed we follow BBO. Every sample is one character (the tester) on small ships
(Caraoelle Sailboat, Light Merchant Ship, Light Armed Ship) against the Crete and Gibraltar pirates, so treat the scope as
narrow.

## 1. Boarding deck (most important)

### How BBO chooses the deck scene

| Finding | Evidence | Old | New | Confidence |
|---|---|---|---|---|
| Every boarding uses **one** deck scene: instance/model **1016014**, SceneSerial **CJ000014** (the "template 1000014"), Name `HookInBattle`, SceneKind 18. The "two map ids" are the instance id and its template id, **not** two deck halves chosen by ship type. | All 9 deck visits (522, 523, 610, 632, 633, 640, 657, 670, 790; sessions 169-250), `scene_states`; Peg Leg and Iron Fist targets, Light Merchant Ship boarder | 1016014 | 1016014 (kept) | high for these ships; other ship types unseen |
| Both ships are part of the one 1016014 model: the boarder's ship is the x 15-25 half, the boarded ship the x -1..5 half (higher deck, wheel at y 4.72). | deck-169-1797832615814370.json, deck-169-1797832682372198.json | same | same | high |
| The **boarder** stands on the x 15-25 ship (locator side 0) | 7/7 fresh entries | `AttackerOnStart` true, "no observation" | true, now observed | high |
| Boarder arrives at **(24.51, 2.77, -25.09)** by his own steering wheel; the enemy captain stands at (0.35, 2.78, -14.6) by his | `positions` first fix of 7/7 entries; captain 3348/93608 | starts (15.97, 4.763, -12.4) / (2.737, 2.688, -6.986) | BBO points | high (positions); in-game check for our walk grid |
| Ten crew places are exactly our man01-10 marks | deck snapshots | man01-10 | unchanged (confirmed) | high |
| Scene name "Close Fighting" (0.70 mapped.ini [HookInBattle] = 肉搏) | `scenes` 1016014 | "Boarding" | "Close Fighting" | high |

### Deck actors

| Finding | Evidence | Old | New | Confidence |
|---|---|---|---|---|
| **Five** sailors a side whatever the crew (24-33 vs 20-30) | `boarding_comparison`, 7 boardings | 5 | 5 (confirmed) | high |
| **Each** sailor has **3 HP a healthy sailor** aboard his ship (not a share): 25→75, 32→96, 31→93, 26→78, 24→72; pirates 20→60, 30→90 | 7 boardings, both sides | land-mob HP × crew share (40 HP at Peg Leg) | `SoldierHpPerSailor` 3 × healthy crew | high |
| Sailor **attack = half the captain's** (12→6, 18→9, 16→8, 64→32; pirate captains 8→4, 15→7); **defence, hit, dodge = the captain's** (15/644/772/654) | same | land-mob stats of the sailors' level | captain-derived (`CrewFromCaptain`, `SoldierAttackPercent` 50) | high |
| NPC captain: Peg Leg 87 HP / 8 AT / 5 DF / 108 hit / 10 dodge (5 visits), Iron Hand 194 / 15 / 9 / 80 / 20 (4) | `boarding_sailors` side other | 0.70 estimate: Peg Leg L8 160 HP / 14 AT / 4 DF | **kept** (0.70 levels; BBO NPC levels differ, BBO captain HP not used) | — |
| Models: enemy sailors all 3201053; own sailors drawn from 3201053/79/80/81/82/84; Peg Leg captain 3201018, Iron Hand captain 3201056. All are **0.70 people models** with a 0.70 ini, weapon points and portrait icon | snapshots, 66 actor rows | Pirate Saberer/Swordsman/Sharp Shooter monsters; stock roles in Sailor Uniform | BBO models (`NpcCaptainModelByRank` {2: 3201056}) | high |
| Weapons on both sides: falchion 4000048 (AS 2), sword 4000039 (AS 4), gun 4000160 (AS 5), axe 4001230 (AS 1, held left); captains pistol 4000161 (left, AS 6) | snapshots | MonsterArms by name / Sailor Scimitar | kit `SailorWeapons`, all drawn right-hand (our client's s_weapon); captain pistol with AS 5 | high (BBO); left-hand / AS 6 not used |
| Four "pothooks" of the boarder, 75 HP each, on his own rail (x 14.8-16.6) | snapshots | 3 lines at the seam x 9.5, 3 × (400 + 100 × grade) | 4 lines at BBO places, 4 × (300 + 75 × grade): same total points | high (count, places); points ours |
| A "steering wheel" (4000274, invisible helm marker with effect *duo*) per ship with **HP = hull** (2,088/2,090; 400/400) | snapshots | order 1 = mast with sail HP | **order 1 = the enemy wheel at BBO's place, HP = hull** (owner decision 2) | high (HP), outcome estimated |
| Crews fight without an order; no order was needed for any of the 7 wins | journal 1197 | default order 0 | unchanged | high |
| ~10 s automatic return after victory | journal 1197 | `ExitSeconds` 10 | unchanged (confirmed) | high |
| Loot: captain parcel 190-199 silver (Peg Leg), 303-320 (Iron Fist) + drawings; the wreck afterwards gives ammunition | `boarding_loot`, `sea_loot`, 7 wins | ship pays as sunk | unchanged (sample small) | low |
| Crew cost of a boarding: at defence 644/772 each boarding cost 1 of the roster; at defence 15, 10 lost and 7 injured | `boarding_returns`, 6 trials | KilledPercent 25 of fallen shares | unchanged (no fixed rule established) | low |
| Hook: 100 SP, success from 20-30 estimated units, one failure at 37 units with 27 vs 30 crew | `boarding_attempts`, 12 attempts | 25 units, base 100 % | unchanged (distance estimates unreliable) | low |
| A boarding win did not count for "kill N Peg Leg Armed Ships" (1943) | journal 1211, 1319 | 760 counts captains only | consistent | medium |

Effect in Reborn (integration test, Peg Leg rank 1, 26 crew): pirate sailors 78 HP, 7 AT, 4 DF (captain 160/14/4); the
player's five sailors 3 × his healthy crew in HP with half his land attack and his own defence. A well-armoured captain's
crew now barely gets hurt (as in BBO: 1 man lost at DF 644), a weak captain's crew suffers (BBO: 17 men at DF 15).
Wheel and hook blows still scale with each sailor's share of the crew.

## 2. Provisions

| Finding | Evidence | Old | New | Confidence |
|---|---|---|---|---|
| One meal every **30 s**, **1 provision a sailor**, healthy and wounded alike | `provision_usage`: 628/628 meals equal healthy + wounded; mean interval 30.06 s | 30 s, 1 per 10 sailors | 30 s, **1 per sailor** (`SailorsPerProvision` 1; also the 17173 2007 "each time = current sailors") | high |
| Stopped ships eat full meals | 195/195 meals with a stopped last course | stopped = sails lowered (9 %) | **unchanged** (BBO stops kept the speed control at 1.0; lowered sails/anchor not isolated), see open questions | medium |
| The crew eats **on the high seas only** (map 1000001); no meal in Crete battlefield, pirate battles or smuggler instances | `provisions` by scene: 1000001 only | every sea scene | high seas only (`OnOcean`) | high |
| Provision weighs **0.1** (BaseWeight; 300 = 30) | `items` IDName00004590 | 1 | 0.1: the hold carries as much food weight per minute as before | high |
| Ship sheet: SupplyCost = whole crew; SupplyDay = **ceil(provisions / (2 × SupplyCost))** | `provision_readings` 1,748/1,749 | provisions × 10 / (crew × 48) | BBO formula (`SupplyDayMeals` 2); "less than two days" now means < 4 meals | high |
| Price 2 silver a provision at the Athens Docker; Shipyard Boss buys at 1 | FIELD_NOTES | 2 | unchanged | high |
| The starter ship carries 300 provisions | `provision_readings` baseline, sessions 1-2 | 30 (3 meals for 10 sailors at the new rate, below the 6-meal minimum to sail) | 300 (items.json StarterItems) | high |

Cost: a 30-crew ship now eats 60 provisions (120 silver) a minute on the high seas instead of 6 (12 silver).

## 3. Leaving a sea battle

| Finding | Evidence | Old | New | Confidence |
|---|---|---|---|---|
| LeaveState goes to 1 about **10 s** after entering a battle (10.1-10.5 s typical), and greyed spans after hits last 10 s or more | 75 LeaveState transitions, sessions 17-207 | `LeaveQuietSeconds` 30 | **10** (also the 0.70 grey tooltip Other_00001057) | medium |
| Withdrawal worked with other ships firing (not hitting) | FIELD_NOTES, event 11464 | — | consistent with 10 s | medium |

## 4. Wind and ship speed (implemented 2026-12-21, owner decision)

| Finding | Evidence | Old | New | Confidence |
|---|---|---|---|---|
| High-seas (1000001) WindLevel drifts by ±1 about every 100 s between 5 and 9 | 85 changes, 66 single steps; `wind_changes`; time-weighted readings 5: 1,158, 6: 1,550, 7: 1,490, 8: 245, 9: 52 | always 1 (storm 4) | random walk 5-9 in those shares (26/34/33/5/1 %), a step every 60-140 s (WindRules) | high |
| High-seas direction holds for hours, then turns | `wind_readings` by scene: 228° 0-14.7 h, 213° 15.3-20.9 h, 278° 21-26 h (+15°, +65°) | 0 | holds 5-15 real hours, then a new random direction | medium (3 changes) |
| Speed is proportional to the level | 60 back-to-back readings, any heading: 5→6 ×1.20, 6→7 ×1.167, 5→7 ×1.40; means 1.267/1.517/1.765/1.901/2.012 for 5-9 (8 and 9 below proportional) | no effect | × level / 6, no faster above 8 | high to 7, low for 8-9 |
| Speed is linear in the angle from the wind (WindOrient = the direction it blows towards: relative = heading/10 − WindOrient°) | 18 controlled reversals `wind_reversals` (same ship state): with/against 1.59; 74 `wind_pairs` 1.45-1.52; 4,198 readings binned by 15°: 1.17 / 1.11 / 1.00 / 0.90 / 0.83 at 0/45/90/135/180° | no effect | × (1 + 0.23 (1 − angle/90°)): 1.23 with, 1.00 across, 0.77 against | medium (bonus 0.17-0.23 by method; the controlled one taken) |
| Battle/offshore maps: one level (7) and one direction each, the same heading curve | 1505033 (277°): 6.2 across, 9.95 with the wind; 1505043, 1900001, 1026003 all level 7 | no effect | fixed level 7 and a fixed direction per map; heading factor only (a level that never changes cannot be told from the ship's own speed, so sea-battle speeds stay as before) | medium |
| WindLevel scale | 0.70 WeatherSound.ini levels to 12, Login.ini WINDLEVEL 3, BBO 5-9 | 0..4 (land 1, storm 4) | 0-12: sea per model, land 3, storm 12; the OpenVCO client divides by 3 for its water/sound/rigging (SceneEnvironment.VisualWind), the HUD shows the raw level ("Wind Power Level 6") | high |

**Formula** (Sessions/SeaWind.cs): `speed = rated × min(level, 8) / 6 × (1 + 0.23 × (1 − |relative| / 90°))` on the high
seas, `rated × (1 + 0.23 × (1 − |relative| / 90°))` offshore. Applied to every straight leg, manoeuvre chord and route leg
of a player's or server bot's ship (MoveLeg, ReissueShipMove, SailChord); a wind change re-sends the scene state to all on
that map and re-issues a moving ship's leg at the new speed. Offscreen bots (ActivitySimulator) time a same-map voyage with
the wind on the port-to-port course as it blows when they leave, a voyage between maps with the mean. NPC ships are not
affected (open question).

**Mean change vs before the wind** (SeaWind.Averages, test `Voyages_take_about_as_long_on_average_as_before`): over all
courses alike with the level drawn from BBO's shares, mean speed ×1.032, mean voyage time ×1.008 (**+0.8 %**). Extremes:
against a level-5 wind ×0.64 of today's speed (a leg takes 1.56× as long), before a level-8 wind ×1.64. A level-6 wind
across the course is exactly today's speed.

## 5. Sea combat, crew, rebuilds (checked, mostly unchanged)

| Finding | Evidence | Ours | Change |
|---|---|---|---|
| Crete Peg Leg Armed Ship 400 hull / 480 sails / 20 crew / 5 cannons a side; Iron Fist 650 / 830 / 30 / 7 | `pirate_roster` | rank 1 310/480/26/2, rank 2 500/830/32/5 (4a6e693: hull = BBO / 1.3, sails = BBO) | none: the sails match, hull follows 4a6e693 |
| Outgoing hull and sail damage per volley are equal (75/75 Peg Leg, 141/141 Iron Fist, ~10 a ball); crew 0.1-0.2 a ball | `sea_hits` out, 88 volleys | hull = sail = power × 1.4 - armour; crew 0.03 × power | none |
| Incoming per volley with ship armour: Peg Leg 2.3/3.2/0.2, Iron Fist 6/7/0.2 | 451 volleys | — | none (armour of the sample not modelled) |
| Docker treats 13 injured for 1,950 (150 each); a sailor hire costs 300; medic kit 300 | journal | — | economy domain (bbo-deep/econ.md: SailorPrice 150 by owner decision) |
| Light Merchant Ship rebuild: Structure 10, Eloquence 5, Voyage 11, 10,000 silver, 10 each L1/L2 timber, Pig Iron, Pure Iron; done in **Istanbul** (1026002) | trial 413 | same requirements, Genoa only | tier 2 also in **Istanbul** |
| Starter → Light Armed Ship: 500 silver, 2 Pig Iron, 2 L1 Timber, in Athens | trial 1820 | same | none |
| Berths 30 / 35 / 45 / 60 (Light Freighter / Light Merchant / Light Armed Galleon / Medium Freighter) | shipyard previews, session 19 | same | none |
| Rebuild keeps all crew, every stack, the fitted armour at its durability; stowed cannons refit 3 a side | trial 413 | same | none |
| Cabin transfers refused in suburbs ("This scene allows no cabin operation") | journal 146 | Docker range rule | none |

## Owner decisions (2026-12-21)

1. **Wind: built** (section 4), BBO's curve, mean voyage time +0.8 %.
2. **Deck order 1 target: BBO's steering wheel** (model 4000274 positions from deck-169: boarder (24.42, 2.72, -24.24),
   boarded (-0.01, 4.72, -13.79)), points = the ship's hull (was the mast with the sails' points). A blow still takes
   `WheelHitPermille` 6 ‰ of the full points, so smashing a sound wheel takes as long as felling the mast did (~70 s for five
   reps); BBO's own blows on the wheel were never seen. What is left of the wheel is the hull after the fight. A wheel
   smashed does what the mast hacked down did (BBO never showed it): hull 1, sails 0, she cannot get away, no prize, no
   captain credit. Panel: "Attack the Wheel", status "Wheel n/m". NPCs still never choose order 1 (unchanged AI).
3. **Food: BBO rate kept** (1 a sailor every 30 s on the high seas).

## Open questions

- NPC ships (pirates, traders) sail at their rated speed: BBO's pirates were seen only in battles (8.2-9.9 local); whether
  their speed follows the wind is not in the data.
- The 8-9 cap rests on 297 readings; BBO's direction changes on 3 occasions only.

- Do stopped ships in BBO eat less when sails are lowered or at anchor? the tester's stops kept the speed control at 1.0.
- Deck stats against bigger ships and other enemy ranks; crew models for other factions.
- The pothook HP (75) against our own deck damage scale; we kept total hook points.
- BBO's 255 LeaveState trigger (greyed after a hit or after a hook) is not fully separated.
