# BBO deep research: the sea

Findings from the research character's BBO-DeepResearch log, applied to Reborn. **Data up to checkpoint 20261221T1420Z**
(`BBO-DeepResearch/checkpoints/research-20261221T1420Z.sqlite`, commit 1aecf4a of that folder). Event and session ids
below refer to that database. BBO is a later version of 0.70: where its numbers are inflated we keep the documented 0.70
values; where a mechanic, formula or rate is observed we follow BBO. Every sample is one character on small ships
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
| Weapons on both sides: falchion 4000048 (AS 2), sword 4000039 (AS 4), gun 4000160 (AS 5), axe 4001230 (AS 1, held left); captains long gun 4000161 (left, AS 6; called a pistol here until 2026-12-26) | snapshots | MonsterArms by name / Sailor Scimitar | kit `SailorWeapons`, all drawn right-hand (our client's s_weapon); captain with the pistol 4000160, AS 5 (owner 2026-12-26; before, 4000161 with AS 5, a long gun held as a pistol) | high (BBO); left-hand / AS 6 not used |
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

- Do stopped ships in BBO eat less when sails are lowered or at anchor? The research character's stops kept the speed control at 1.0.
- Deck stats against bigger ships and other enemy ranks; crew models for other factions.
- The pothook HP (75) against our own deck damage scale; we kept total hook points.
- BBO's 255 LeaveState trigger (greyed after a hit or after a hook) is not fully separated.

# Checkpoint 20261225T0655Z

New data: sessions 255-805 of the main research character. The tables below use sessions 1-805 unless they say otherwise,
because the older sessions follow the same rules. Database: `BBO-DeepResearch/checkpoints/research-20261225T0655Z.sqlite`.
The second character (BBO-Gatherer, sessions 1-221) has **no sea data**: no naval hit, no chart visit under watch, no
demand, no ship experience.

This step changed documents and tables only. "Ours" is branch bundle-2 (9418aaaf). "Original" is the 0.70 client or a
2005-2009 source; "unknown" means that neither says it. The tables are in `data/game/research-070/bbo/*_1225.csv`.

## 6. Pirates and their demands

| Finding | Original | BBO | Ours | Sample | Certainty |
|---|---|---|---|---|---|
| Empty hold | the 0.70 text of task 6220201 says pirates come only for goods aboard | no demand at all | 20 % of the laden chance (`WithoutCargoPercent`) | 431 chart visits, 14.35 h under way | high |
| Laden hold, chance per 100 units sailed | unknown | 28 % on average | 2.5 % x danger (40 % on the open sea) | 146 demands, 52,430 units, about 9 h under way | high for the average |
| Where (laden, per 100 units) | unknown | Crete waters 0.7 % (1 demand), middle Mediterranean 18 % (21), North Sea 33 % (26), Gibraltar 54 % (92), West Africa 46 % (6) | battlefield regions full, open sea 40 % | same | medium: the boxes are ours, and cargo and ship differ between the seas |
| Who | IGG FAQ: Armed ships only in battlefields | Raiding ships and named captains only, never a smuggler | Smuggling (3) and Raiding (4) by weight | 146 | high |
| How many ships | flotilla names exist in the 0.70 namelist | always one | 1-3 from rank 3 | 119 linked battles | high for ranks 1-3 |
| Rank | unknown | tier 2 ship: ranks 1-2 only; tier 3 ship: ranks 1-3, also with goods of grade 4-5, and also off Gibraltar and in the North Sea | average goods grade, clamped to the region: Gibraltar 3-6, North Sea 4-5, Cape 6-11 | 20 and 126 | high that rank 4 never came to a tier 3 ship; the exact rule is not known |
| Time to answer | unknown | 15 s, then battle | 20 s | 129 unanswered, 14.7-15.4 s | high |
| Choices | IGG FAQ: bribe, attack, threaten | bribe, overwhelm, escape, attack | yes/no question | 146 | high |
| Bribe, one ship | FAQ: the rule, no amount | rank 1 365-674, rank 2 955-1,850, rank 3 2,094-3,975; the size of the cargo makes no difference | 200 / 375 / 625 | 15 / 80 / 42 | high |

Named captains asked 9 times: Barbarossa II 1, Emanuel Wynne 2, Klaus Stortebeker 1, Tom Estanbar Katharina 2, Francis
Drake 3. They came for goods of grade 2-5, even for a single crate. Drake and Katharina appeared within about 40 units of
the places we use. This supports our rule that any captain with cargo can meet them.

## 7. Pirate ships

| Ship | BBO hull / sails / crew / guns a side | Ours | Ships seen |
|---|---|---|---|
| Armed, ranks 1-3 | 400/480/20/5, 650/830/30/7, 1,000/1,300/45/8 | 403/480/26/2, 650/830/32/6, 1,001/1,300/44/12 | 229, 322, 51 |
| Armed, ranks 4, 5, 7 | 1,600/2,080/65/13, 2,250/3,030/85/14, 5,650/7,530/180/7 | 1,599/2,080/56/17, 2,249/3,030/76/22, 5,655/7,530/116/33 | 39, 7, 2 |
| **Armed, rank 8 (first sighting)** | **8,800/11,530/255/9** | **7,085/9,440/136/38 [estimate]** | 5 |
| Raiding, ranks 1-3 | 230/730/25/4, 400/1,230/40/6, 600/1,930/60/7 | 310/480/26/2, 500/830/32/5, 770/1,300/44/10 | 12, 69, 38 |
| Smuggling, rank 1 | 550/380/15/3 | 248/480/26/1 | 9 |

- A Raiding ship has about 0.6 of the Armed ship's hull, 1.5 of the sails and 1.3 of the crew. The Smuggling ship has 1.4
  of the hull, 0.8 of the sails and 0.75 of the crew. Ours differ in hull and guns only, and our smuggler is the weakest
  ship where BBO's has the most hull.
- Our ladder takes rank hull = BBO Armed hull / 1.3 and rank sails = BBO Armed sails. By that rule rank 8 would be hull
  6,770 (now 5,450) and sails 11,530 (now 9,440). Ranks 6, 9 and 10 were still not seen.
- Flagships: Crete, Madagascar and the Wandering Soul 3,735/4,931/303/5, Corsica 5,827/7,713/442/8. The named captains
  have 149,620 to 625,890 hull, about 30 times ours: recorded only.

## 8. Naval combat

| Finding | BBO | Ours | Sample | Certainty |
|---|---|---|---|---|
| Our own salvo | hull loss = sail loss; about 10-11 a ball, crew about 0.2 a ball | the same form | about 200 new volleys | high |
| Raiders ram | yes: about 29 / 59 / 101 hull at ranks 1 / 2 / 3 | only Armed ships ram; 3 x level x (1 + speed/10) | 33 rams (2 / 24 / 7) | high |
| Drake's ram | 231,904 hull, sunk at once | not compared | 1 | low |
| Raiders' guns against a ship with armour | 0-0.1 hull, 1-13 sails a volley on average | armour takes its part off both | 200 volleys | high |
| Leak | 100 hull a tick a stack, 30 s; Emergency ended it after about 5 s | not compared | 1 | low |
| Sea Battle experience | each hit pays its share of the hull x a fixed value of the ship; the sinking hit pays the full value. Value 2,772 / 7,222 / 13,180 at ranks 1-3, Smuggling rank 1 1,940 | 5 per point of hull and sails + half the hull for the sinking | 288 hits | high |
| Wrecks | rank 1 8-19 round shot, rank 2 16-30, rank 3 28; Raiding ships also silver (179, 214-484, 465) in 13 of 22; now and then a small gun, repair or medic kit, armour, drawing, figurehead | our own loot tables, not compared article by article | 66 wrecks | medium (rare articles seen once each) |
| Boarding | two of four new tries worked (0 and 1 sailor lost); both hooks on the Wandering Soul failed with 67 against 303 crew | docs above | 4 | low |

## 9. Ship experience and repair on a level-up

| Finding | Original | BBO | Ours | Sample | Certainty |
|---|---|---|---|---|---|
| Military Equipment from Sea Battle experience | unknown | 80 % | 80 % since 2026-12-25 (owner), before that 100 % | 316 pairs, none off | high |
| Structure from Eloquence experience | unknown | 80 % | 80 % | 75 pairs, none off | high: our estimate was right |
| Maneuverability from Voyage experience | Sina 2005: 5 x tier a tick | 1 % | 50 % of our tenth-rate tick (owner, 2026-12-23) | 10,215 pairs | high |
| Need per level | - | 50 (L+1)^3 on all three | the same | levels 1-27 | high |
| Gain per level | - | Military +10 hull +10 sails, Maneuver +20 sails, Structure +40 hull +5 load | the same | 66 level-ups | high |
| A level-up mends the ship | unknown | Military: hull and sails full again (11 of 11 damaged hulls, 15 of 15 sails). Maneuver: 4 of 5 hulls, 5 of 6 sails. Structure: never (0 of 3) | Military Equipment: hull and sails, since 2026-12-25 (owner), before that never. Not the armour, not a wreck. Maneuverability is not clear enough and mends nothing |  the damaged cases among 66 level-ups | high for Military and Structure |

## 10. Ship armour (record only: the owner has just decided our rules)

| Finding | BBO | Ours | Sample |
|---|---|---|---|
| Wear by a volley | up to 11 points, and 11 = the 6 hull + 5 sail points the armour takes off. It looks as if the armour loses what it stops | 20 % of the hull damage that gets through | 896 single volleys |
| Wear by a ram | one point per point of hull damage | the same 20 % | 30 rams |
| Repair price | 260 silver x missing share of the maximum, rounded down = 20 % of the 1,300 shop price | 2 a point, at most 50 % of a new set | 90 of 90 repairs fit exactly |
| Maximum lost by a repair | 15 % of the points mended, rounded down | at most 5 % | 90 of 90 repairs fit exactly |
| At 0 | not seen (lowest 407 of 563) | the armour is lost (owner, 2026-12-25) | - |

One set went from a maximum of 1,385 to 557 through these repairs.

## 11. Rebuilds and figureheads

- 18 shipyard offers for tiers 1-6 match ours in silver, materials, requirements and ship numbers. The three exceptions
  (Light Armed Galleon sails 1,000 against 1,100, Medium Raiding Ship 3,180 against 3,280, Heavy Escort Ship 88 guns
  against 90) are known, and the 2005-2009 source wins there.
- Four figureheads match ours in every number and in the experience cap (75,537 at level 1, 147,212 at level 2).
- Figureheads **learn** in BBO: they gain the same experience as the ship, one for one, until the cap (106 paired gains of
  10 or 23; one filled to the cap), and stay there until the shipyard raises them. Quoted for the next step: 449 silver, 1
  timber and 1 metal at level 1; 4,204 silver and 2 of each at level 2. Ours do not learn, because 0.70 gives no costs.

## 12. Storms, wind, provisions, sailors

- **Storms (record only).** No storm was entered after session 255. The 11 ticks of session 7 stay the only sample: about
  10.3 s apart, 23-53 hull and 17-43 sails under way, 3-5 and 2-3 at anchor, 0-2 injured. 574 chart fixes give clouds a
  drift of 0.2 units a second. These are the figures that branch walk-and-storm uses. Clouds often cover a port mark and
  make a captain wait or go round.
- **Wind.** Speed with the wind against speed into it: 1.46-1.50 at levels 5-8 (116 pairs), 1.56 from 17,189 readings in 15
  degree steps. Ours is 1.6. No change needed. The direction changed about 12 times in 115 h, 7 of
  them by less than 30 degrees. Ours holds 5-15 h and then takes any new direction.
- **Provisions.** 2,213 more meals, all 1 a sailor every 30.25 s, 34 of them on the second high-sea map (1000003). As ours.
- **Sailors.** Of 103 blows that hurt the crew, about 76 sailors were injured and 22 lost at once (about 1 in 4).

## 13. Findings, authentication, treasure

| Finding | BBO | Ours | Sample | Certainty |
|---|---|---|---|---|
| Authentication pay where our number has a source | the same | the same | 14 of 14 | high |
| Authentication pay where ours is a guess (land finds of grades 2-8) | grade 2 762/52 and 905/70, grade 4 1,741/320, grade 5 1,511/165 (3), grade 6 1,802/221, grade 8 2,032/270 | 905/70 (both), 1,351/137, 1,586/171, 1,821/205, 2,291/273 | 8 finds, 1 right | high for these 7 finds; ours is the estimate until 2026-12-25, now the BBO pay (see below) |
| Sea searches | 38 in all, 8 finds, about 24 ended by a casualty; a sailor lost about every 10 s without a find | base chance 92 - 7 (grade - 1) %, incidents by grade | 6 new | low |
| Flash over a find after it is made | gone for that captain | - | 57 passes, 5 places | medium |
| Treasure map price | 54,000 (6 pieces), 216,000 (12), 864,000 (24), 2.8 million (50); sea maps twice that, and 7.5 million for 50 | 1,500 x pieces squared: 54,000, 216,000, 864,000, 3.75 million | price list | high |
| Highest map | level 6 with 100 pieces | level 4, 60 pieces at most (2008 guide) | price list | high |
| Treasures dug up | 2 maps, 20 SP a dig; the pearl paid 94,750 silver and 4,738 reputation | the same pay and SP | 2 | high for the pay |
| Pieces | five drops of 4 in the Crete Maze | 1 % on land, one at a time | 20 pieces | low as a rate |

Changed on 2026-12-25: finds without a 0.70 or period price take the pay measured in BBO
(`bbo_authentications_1225.csv`) before our band by route and grade. Seven payments moved: 1000005, 1000038, 1000039,
1000040, 1000050, 1000082 and 4000901. Finds with a period price and finds nobody has measured are as before; the
`ours_*` columns of the table keep the values from before the change.

## 14. New places

Seen for the first time: the second high-sea map (1000003) with Mozambique, Mogadishu, Aden and Suez; Oslo, Stockholm,
Hamburg, Reykjavik, Barcelona, Las Palmas, Dakar, Accra; the offshore waters of Madagascar, Crete, Athens, Seville and
Algiers; the battlefields 1504013/23/43 and 1512033. The Suez Canal (1001071) joins Alexander Port and Suez Port in both
directions, without a toll.

## 15. Other pirate encounters: calculated for a decision, then built in part

### Built (owner's decision 2026-12-25)

| Rule | BBO | Ours before | Ours now |
|---|---|---|---|
| Rank of an attacker | never above the ship's level for ships of levels 2 and 3 (146 demands); the exact rule is not known | the goods' level within the region's ranks | the same, but never above the ship's level (a starter ship counts as 1) |
| Who attacks | Raiding ships (and named captains), one at a time | 3 of 7 smugglers; 1-3 ships from rank 3 | one Raiding ship |
| Hull of a Raiding ship | 0.58-0.62 of the Armed ship's | 0.77 | 0.6 (`HullPercent` 78, was 100) |
| Raiding ships ram | yes | no | no: merchants of levels 3 and 5 would lose nearly every fight off Gibraltar |
| Attack on an empty hold | none | a fifth of the laden chance | unchanged: hunters need not carry goods |
| Hull of a Smuggling ship | 1.4 of the Armed ship's | 0.6 | unchanged: tasks ask for smugglers |

Tasks: 26 open-sea tasks ask for Raiding ships and 13 for smugglers. The ones that would no longer attack are sighted
instead (docs/sea-combat.md section 4, "Ships for tasks"). A starter ship sights the Golden Eye Raiding ship of 817, 990502
and 5090200, the Iron Hand of 62204 and the smugglers of 62404, 63003, 63202, 814 and 4040050. Bounties are not touched: a
bounty ship is measured against its hunter's own ship. No guild order asks for a ship.

The same calculation with the built rules (share won, before -> now; attacks a round trip unchanged; the Peg Leg rank now fights
to the end in it, as on the server):

| Ship | Athens-Alexander | Barcelona-Lisbon | Lisbon-London | Luanda-Cape Town |
|---|---|---|---|---|
| Warship 1 | 100 -> 100 | 51 -> 100 | 36 -> 100 | 23 -> 100 |
| Warship 2 | 100 -> 100 | 86 -> 100 | 68 -> 100 | 21 -> 100 |
| Warship 3 | 100 -> 100 | 100 -> 100 | 95 -> 100 | 53 -> 100 |
| Warship 5 | none attack | 100 -> 100 | 100 -> 100 | 85 -> 100 |
| Merchant 1 | 100 -> 100 | 19 -> 100 | 23 -> 100 | 26 -> 100 |
| Merchant 2 | 99 -> 100 | 25 -> 100 | 25 -> 99 | 27 -> 98 |
| Merchant 3 | 100 -> 100 | 19 -> 62 | 5 -> 53 | 3 -> 63 |
| Merchant 5 | none attack | 16 -> 74 | 19 -> 82 | 17 -> 81 |

Hunting on the chart by waiting for attacks, laden, EXP an hour before -> now: warship 1 4,302 -> 3,778, 2 4,456 -> 3,823,
3 12,550 -> 5,300, 5 37,481 -> 15,626; merchant 1 3,907 -> 3,468, 2 3,665 -> 3,292, 3 3,879 -> 4,320, 5 7,683 -> 12,481 (they lose less often).

Task ships, won of 400 fights: Golden Eye Raiding ship: starter and warship 1 0 %, warship 2 100 %, merchant 3 5 %, merchant 4
98 %. Iron Hand Raiding ship: starter 0 %, warship 1 100 %, merchant 1 3 %, merchant 2 100 %. Steel Tooth Smuggling ship: starter
0 %, warship 1 100 %, merchant 2 70 %, merchant 3 100 %. Peg Leg Smuggling ship: 100 % for all.

**Task ships at the captain's rank** (ours, 2026-12-25; `QuestShipRankCappedByShip`): the ship keeps the task's name and look and
comes with the strength, experience and loot of a pirate of at most the captain's ship level. Share won in 2,000 seeded fights,
before -> now, solo, whole ship, standard guns, no ship armour, Sea Battle 10 x ship level:

| Ship | Golden Eye Raiding (817, 990502, 5090200) | Iron Hand Raiding (62204) | Steel Tooth Smuggling (814, 4040050) | Peg Leg Smuggling (62404, 63003, 63202) |
|---|---|---|---|---|
| Starter | 0 -> 100 | 0 -> 100 | 0 -> 100 | 100 |
| Warship 1 | 0 -> 100 | 100 -> 100 | 100 -> 100 | 100 |
| Warships 2-5 | 100 -> 100 | 100 | 100 -> 100 | 100 |
| Merchant 1 | 0 -> 100 | 4 -> 100 | 0 -> 100 | 100 |
| Merchant 2 | 0 -> 100 | 100 | 73 -> 100 | 100 |
| Merchant 3 | 5 -> 63 | 100 | 100 | 100 |
| Merchant 4 | 98 | 100 | 100 | 100 |
| Merchant 5 | 100 | 100 | 100 | 100 |

EXP of a won Golden Eye fight falls with the rank: warship 2 5,528 -> 2,657, warship 3 5,842 -> 3,746; a starter gets the 2,474 of
a rank 1 raider. The tasks' own rewards are unchanged.

### The calculation before the decision

Package: no attacks on an empty hold; the pirates' rank at most the ship's level; always one attacker, a Raiding ship; Raiding
ships ram; Raiding hull 0.6 and Smuggling hull 1.375 of the Armed ship. Seeded sea duels with the server's own formulas, 1,500
round trips a cell, goods of the ship's level both ways, standard guns and round shot, the ship's main attribute half way through
her level, repaired in port, every attack fought to the end (no bribe, no escape). Cells: share won now -> with the package ->
with the package but without ramming.

| Ship | Athens-Alexander | Barcelona-Lisbon | Lisbon-London | Luanda-Cape Town |
|---|---|---|---|---|
| Attacks a round trip (now and later) | 0.08 | 0.12-0.15 | 0.09-0.12 | 0.18-0.22 |
| Warship 1 | 100 -> 100 -> 100 | 53 -> 100 -> 100 | 33 -> 100 -> 100 | 27 -> 100 -> 100 |
| Warship 2 | 100 -> 100 -> 100 | 86 -> 100 -> 100 | 68 -> 100 -> 100 | 21 -> 100 -> 100 |
| Warship 3 | 100 -> 100 -> 100 | 100 -> 100 -> 100 | 95 -> 100 -> 100 | 53 -> 100 -> 100 |
| Warship 5 | none attack | 100 -> 100 -> 100 | 100 -> 100 -> 100 | 85 -> 100 -> 100 |
| Merchant 1 | 100 -> 100 -> 100 | 19 -> 100 -> 100 | 18 -> 100 -> 100 | 26 -> 100 -> 100 |
| Merchant 2 | 99 -> 84 -> 100 | 25 -> 82 -> 100 | 25 -> 81 -> 99 | 27 -> 82 -> 98 |
| Merchant 3 | 100 -> 100 -> 100 | 19 -> 1 -> 62 | 5 -> 1 -> 53 | 3 -> 0 -> 63 |
| Merchant 5 | none attack | 16 -> 1 -> 74 | 19 -> 21 -> 82 | 17 -> 30 -> 81 |

- Cargo: our server takes none from a sunk or boarded ship, before or after. The loss is time, reputation and the repair.
- Hunting by waiting for attacks, laden, an hour: warship 1 3,801 -> 3,260 EXP, 2 4,456 -> 3,810, 3 12,550 -> 5,285, 5 37,481 ->
  15,533. With an empty hold (now 821 / 1,025 / 2,987 / 7,266) nothing comes any more. The battlefields (Armed ships, not touched)
  give about 190,000 to 850,000 an hour with 45 s between two fights, so hunters keep their main ground.
- Quests: Peg Leg and Steel Tooth Smuggling ships (62404, 63003, 63202, 814, 4040050) would no longer come by themselves, only as
  the night smugglers of the chart (six a map at night, none by day): possible, but slower, and with about 2.2 times the hull.
  Gibraltar's Golden Eye Raiding ships (817, 990502, 5090200) come from encounters only and would need a ship of level 4, Crete's
  Iron Hand Raiding ships (62204) one of level 2. Every Raiding quest would need goods aboard.
- Not in the calculation: the captain's ship armour, ammunition other than round shot, stunts, bribes and flight.

## 16. Calculated only: the Armed ships' guns, crews and rank 8 (nothing of it is built)

Decided 2026-12-25: BBO's guns, crews and experience per ship are not taken, and Armed rank 8 stays as it is.

**One volley.** BBO: 941 incoming volleys with a known shooter, all but three with a ship's armour fitted. The armour takes its
points off once a volley (hull always 1 less than sails with an armour of 6/5), so the bare volley is the damage shown plus the
armour. At rank 1 many volleys were stopped whole; the range there is what the hidden ones allow.

| Armed ship | BBO guns, bare hull and sails, crew | BBO behind armour 6/5 | Ours guns, bare hull / sails, crew | Ours behind 6/5 | Volleys |
|---|---|---|---|---|---|
| rank 1 | 5, 6-7, 0.22 | 1.5 / 2.4 | 2, 14 / 14, 0.3 | 9 / 10 | 283 |
| rank 2 | 7, 11, 0.19 | 4.7 / 6.1 | 6, 53 / 53, 1.1 | 47 / 48 | 322 |
| rank 3 | 8, 11-13, 0.16 | 4.5 / 7.1 | 12, 119 / 119, 2.6 | 113 / 114 | 25 |
| rank 4 | 13, 24, 0.17 | 17.5 / 19.4 | 17, 283 / 94, 1.4 | 277 / 89 | 30 |
| rank 5 | 14, no volley seen | - | 22, 408 / 136, 1.9 | 402 / 131 | 0 |
| rank 7 | 7, no volley seen | - | 33, 743 / 248, 3.5 | 737 / 243 | 0 |

A pirate's ball does at most about 2.6 points in BBO against 14 of ours at rank 1 (the player's own ball does about 10 there
too). Raiding ships load for the sails: behind an armour of 6/5 no hull damage and 4.7 / 10 / 13 sails at ranks 1 / 2 / 3. Both
games fire every 5.2 / 5 s. So the gun count alone misleads: BBO's rank 1 has more guns and does half our damage.

**BBO's guns and crews in our formulas**, an Armed ship of the ship's own rank, no armour, 1,500 fights, 45 s between fights.
Ours -> BBO's guns and crew -> also BBO's ball:

| Ship | Won % | Seconds | Repair, silver a fight | EXP an hour (thousands) |
|---|---|---|---|---|
| Warship 1 | 100 -> 100 -> 100 | 25 | free | 215 -> 215 -> 215 |
| Warship 2 | 100 -> 100 -> 100 | 16 | 761 -> 856 -> 283 | 250 -> 251 -> 250 |
| Warship 3 | 100 -> 100 -> 100 | 15 | 1,502 -> 1,109 -> 411 | 362 -> 363 -> 363 |
| Warship 4 | 100 -> 100 -> 100 | 17 | 2,646 -> 2,122 -> 651 | 571 -> 572 -> 571 |
| Warship 5 | 100 -> 100 -> 100 | 17 | 3,793 -> 2,617 -> 813 | 852 -> 852 -> 852 |
| Merchant 1 | 100 -> 49 -> 100 | 109 -> 100 -> 109 | free | 90 -> 46 -> 91 |
| Merchant 2 | 35 -> 14 -> 100 | 89 -> 84 -> 98 | 5,717 -> 6,320 -> 1,609 | 37 -> 29 -> 91 |
| Merchant 3 | 0 -> 0 -> 100 | - -> 77 -> 106 | 10,104 -> 9,681 -> 2,543 | 26 -> 30 -> 121 |
| Merchant 4 | 0 -> 0 -> 82 | - -> - -> 119 | 10,441 -> 10,282 -> 5,461 | 41 -> 48 -> 121 |
| Merchant 5 | 0 -> 0 -> 61 | - -> - -> 122 | 13,368 -> 13,123 -> 8,366 | 54 -> 73 -> 130 |

With the armour of the ship's level the repairs fall by 8-13 % on warships of levels 2-5; merchant 1 wins 82 % instead of 49 % against BBO's guns.
Every fight starts with a whole ship here. Trips to the yard are not in the EXP an hour: with fewer guns a warship lasts longer
(level 3: 10.6 -> 13.6 fights to a lost hull, 4: 6.2 -> 7.6, 5: 5.4 -> 7.7). At five minutes a trip that would be about 8, 9 and 17 %
more EXP an hour.

**Armed rank 8 from the sighting** (5 ships; hull 8,801 and sails 11,530 instead of 7,085 and 9,440): warships 7, 8 and 9 still win
every fight, in 33 / 27 / 22 s instead of 32 / 26 / 21, and lose 3-6 % more hull. EXP a fight +5 / +5 / +8 %, an hour +4 / +4 / +6 %.
`ExperiencePercent` 77 instead of 80 would take that back. Merchants of levels 7-9 lose every fight either way.

**Sea Battle EXP of one sunk ship.** BBO: the hits share out the ship's value and the sinking hit pays it once more in full, so a
ship sunk from whole pays nearly twice the value.

| Rank | BBO value | BBO, whole ship (about) | Ours, Armed | Ours, Raiding (now) |
|---|---|---|---|---|
| 1 | 2,772 | 5,500 | 4,176 | 2,623 |
| 2 | 7,222 | 14,400 | 5,054 | 3,181 |
| 3 | 13,180 | 26,400 | 7,158 | 4,636 |

BBO pays the same for an Armed and a Raiding ship of a rank (93 and 171 hits); ours pays by hull and sails. BBO is well above
ours from rank 2 on: recorded, not taken (no faster experience).

## Open after this checkpoint

- What decides the rank (ship tier, captain level or something else): the character never sailed laden above tier 3.
- The chances of "Overwhelm" and "Escape" were not measured.
- Pirates of ranks 6, 9 and 10, Raiding ships above rank 3 and Smuggling ships above rank 1.
- Two payments of 10,000 silver to a privateer (sessions 334 and 694) came without a recorded demand.
