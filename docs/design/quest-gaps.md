# Quest, equipment and XP gaps (owner task 2026-12-22)

What was wrong with the quest and gear ladder, what changed, and the pacing numbers the new content keeps to. The full
analyses are next to this file: [quest-gaps-gear.md](quest-gaps-gear.md) (equipment per band, slot and vocation) and
[quest-gaps-xp.md](quest-gaps-xp.md) (time to level per band). Every rate there is a model estimate from the server's own
rules, not a measurement in play.

## 1. Reward giveaways retired

53 quests paid gear, silver or EXP for reaching a level, for a skill total or for a points exchange, with no real objective.
They are hidden, not deleted: `data/game/quest-hidden.csv` rows whose reason starts with "retired (owner 2026-12-22, no
giveaways)". `QuestCompletability.Retired` reads those rows, so the completability check fails them, and
`QuestCompletabilityTests` keeps the list exact. Their NPCs, if they do nothing else, are in `npc-hidden.csv`.

| Quests | What they were | NPC hidden |
|---|---|---|
| 608-612 | Points Exchanger Zacharias (Athens): Flaming/Green/Golden/White/Black Dragon suits for skill totals | 28052 |
| 872-875 | Level 55/65/75/85 reward vouchers | - |
| 72 | Christmas Elk chat paying 10M silver (the real hunt is the event turn-in at Anna, Oslo) | - |
| 778-780 | Maltese battles: 8-30M EXP for a chat; no Malta battle exists in the server | 28184, 28185 |
| 781-786, 788, 790-792, 796, 798, 835, 865, 876, 886 | 0.70 hunts the server read as "reach level N" whose hunt is not implemented | - |
| 437-441, 457-474, 484 | Points Exchanger Matthaios (Athens Port): jewellery with no level, 3-6x the curve, for Evidence of Hunt (a 25 % drop from any land monster) | 28173 |

Eight more misread hunts had a hunt the server can play. They are kill quests again
(`research-070/quest-rewrites-reborn.json`, the 0.70 text kept under Original):

| Quest | Objective now |
|---|---|
| 812 | 7 Brown Bears |
| 816 | 1 Frenzied Bear |
| 817 | 15 Gibraltar Golden Eye Raiding Ships |
| 848 | William Dampier (lured captain) |
| 858 | Francis Drake (lured captain) |
| 868 | Hilton Laces (lured captain) |
| 869 | 10 Yellow Stone Golems, 10 Green Stone Golems, 10 Giants |
| 870 | 10 Ryukyu Tiger Armed Ships |

Dependencies checked: none of these are in the tutorial chain or a bot persona's script. The Codex and handbook list hidden
quests as not offered. Tests changed: `JournalObjectivesTests` (fewer Level steps, 781 no longer offered),
`QuestTextTargetConsistencyTests` (868's incidental name), `BotPursuitTests` (no "reach level" quest is offered any
more, so its level half is skipped). No offered quest is a "reach level N" step now.

Items that only came from retired quests: Gold Ring and Green Diamond Ring (835), Glazed Badge and Ruby Amulet (865). The
Assayer chain hands them out again (section 4). The Dragon armours IDName_XZB001081-1100 (608-612) are crafted since (section 8)
(owner decision, section 8).

## 2. Equipment gaps (summary of quest-gaps-gear.md)

| Severity | Gap | Done |
|---|---|---|
| critical | Points Exchanger jewellery with no requirement, 3-6x the curve | retired (437-474) |
| high | Levels 101-120: no new weapon, outfit or hat of any type | Wokou Ledger and Treasure Fleet chains: 24 items |
| high | Dragon set 96-100 was unobtainable (armour came from 608-612, weapons needed "Refined" weapons, and refining does not exist) | solved: crafted from the patterns OVR201-205 (section 8) |
| high | Rings stuck at the L13 Bronze Ring from level 21 to 60, badges at L33 from 41 to 100, no necklace 71-90 | Assayer chain: L43, L63, L73, L83 jewellery |
| medium | Quest weapons at 31-50 about 1.2x the curve (Silver/Tungsten Long Blade, Hunter's/Repeating Long Spear) | open (owner) |
| medium | Quest outfits 1.15-1.33x their line; Pendant jewellery 1.35-1.40x | open (owner) |
| low | Imperial Guardian HAND line has no shop article; Laborer uniforms stop at 51; L35 quest outfits are event-only | open |

By vocation: the Armed Businessman cannot wear jewellery, because every 0.70 jewellery piece needs bare hands. The
Pirate and the Treasure Hunter share the weak NAVIGATE armour line.

## 3. XP gaps and target hours (summary of quest-gaps-xp.md)

Total play time stays at today's pace: about 1,200 hours of grinding from 1 to 120. New chains replace part of the grind
in a band; they do not add EXP on top of it. A chain may pay at most what the grind pays in the chain's own play time.
Bands whose one-time quests already pay 35 % or more of the band get no new budget.

| Band | Target hours | Grind-only today | Quest share today | New chain budget (vocation EXP) | New chains |
|---|---|---|---|---|---|
| 1-10 | 2 | 2 | 100 % | none (overflow) | - |
| 11-20 | 16 | 16 | 100 % | none (overflow) | Agia Eleni (sea battle only, 0.6M Sea Battle EXP) |
| 21-30 | 32 | 32 | 100 % | none | Pillars of Hercules (sea battle only) |
| 31-40 | 52 | 52 | 100 % | none | Pillars of Hercules (2.85M Sea Battle EXP) |
| 41-50 | 74 | 74 | 78 % | none | Assayer 1-3 (0.4M) |
| 51-60 | 100 | 107 | 49 % | none | - |
| 61-70 | 120 | 127 | 47 % | none | Assayer 4-5 (1.3M) |
| 71-80 | 135 | 143 | 30 % | 6.2M | Assayer 6-7 (2.15M) |
| 81-90 | 150 | 151 | 16 % | 35.6M | Assayer 8-9 (3.3M) |
| 91-100 | 160 | 150 | 7 % | 74.3M | - (left for future chains) |
| 101-110 | 170 | 171 | 0 % | 122.7M | Wokou Ledger (12M + 6M Sea Battle) |
| 111-120 | 180 | 181 | 2 % | 134.7M | Treasure Fleet's Chart (22M + 9M Sea Battle) |

The new chains use well under the budget, so no band gets faster. Bands 81-120 stay mostly grind and have the most room
for more chains.

**Bands 18-43.** No new vocation EXP there: one-time quests already pay the whole band (the XP agent's "overflow").
The real wall in that stretch is the sea-battle ship ladder: the Jackal tasks need a tier-4 warship, about 35 hours of
pirate grinding after tier 3. The Pillars of Hercules chain (vocation 25-35) sits on it with 2.85M Sea Battle EXP, about
a third of the 8.6M. In the other direction, the bands are too generous: Fleet Quests 787/794/795 pay 3M Profession EXP
each at gate 20, and the merchant city chains pay up to 158M "vocation-equivalent" EXP with no level gate. Trimming those
is an owner decision (section 8).

Walls that quests cannot fix:
- **Maneuverability** comes only from passive sailing and discoveries. Move 31 (grade-4 discoveries) takes about 3,900 hours
  of sailing, and every discovery of grade 2 or above needs Maneuverability 11-91 (`DiscoveryBook`). For that reason the new
  chains only use grade-1 discoveries. This needs a rule change (owner, section 8).
- **Skill 105 gates** (quests 76-78) and the level 11/12 ships (Sea Battle 105/115) are grind-only.

## 4. New content: five chains (data/game/research-070/reborn-chains.json)

`Generator.RebornChains.cs` reads the table after the quest rewrites, so a rebuild keeps it. Every step has a written
offer, journal line and done line, and there are no escort steps. Givers are existing city NPCs. Kill counts are at most
10, and every chain mixes at least three kinds of objective.

| Chain | Levels | Where | Steps (kind) | Rewards |
|---|---|---|---|---|
| The Agia Eleni | 8-18 | Athens, Crete, Corsica | talk, sink 6 Peg Legs, talk, **discover the Colossus of Rhodes**, sink 6 Iron Hands, deliver a bill of sale, sink 4 Steel Tooths, talk -> **main quest 1051** | 0.6M Sea Battle EXP, silver |
| The Pillars of Hercules | 25-35 | Seville, Lisbon | talk, sink 5 Golden Eye raiders, sink 5 Jackals, deliver the corsair's pennant | 2.85M Sea Battle EXP |
| The Assayer | 43-85 | Venice, Crete, Istanbul, South Sea, Cape, Baltic | talk, **bring 12 false ducats (quest drop in Crete Inland)**, talk, deliver the die, sink 8 Tigers, talk, sink 8 Skeletons, sink 6 Devils, **named captain "Klaus Stortebeker" (lured by cargo)** | jewellery choices at L43 (Gold Ring / Green Diamond Ring), L63, L73 (Glazed Badge / Ruby Amulet / Glazed and Ruby Necklace), L83 |
| The Wokou Ledger | 100-110 | Quanzhou, Nagasaki, Malacca | talk, sink 10 Scorpions, talk, **named captain Wang Zhi (lured)**, deliver the ledger | L101 weapon, outfit and hat (choice per vocation line) |
| The Treasure Fleet's Chart | 110-120 | Malacca, Ryukyu (after the Wokou Ledger) | talk, sink 8 Nightmares, sink 6 Terrors, **named captain Murayama Toan (lured)**, deliver the silk chart | L111 outfit and hat, and the four Foundry **drawings** of the L111 weapons |

New items (24 wearables, 4 drawings, 6 quest articles; OVR keys with English names in `strings.json` and
`server-articles.json`). Stats follow quest-gaps-gear.md's targets: at most 0.95x the 0.70 command tier they extrapolate.

| Band | Sword | Falchion | Axe | Gun | Outfits (HAND / SEABATTLE / NAVIGATE / SPEECHCRAFT) | Hats |
|---|---|---|---|---|---|---|
| 101-110 (quest) | Ming Officer's Jian AT 245 | Wokou Dao 268 | Goto Island Boarding Axe 300 | Hirado Horseman's Matchlock 330 | DF 280 / 230 / 215 / 224 | DF 62 / 57 / 50 / 50 |
| 111-120 (Foundry 100, drawing from the quest) | Treasure Fleet Jian 295 | Willow-leaf Sabre 320 | Halberd 340 | Hand Cannon 370 | DF 300 / 247 / 231 / 240 | DF 66 / 61 / 53 / 53 |

HP is at most 560 (101) and 650 (111). The 111 weapons are crafted with the Admiral Command weapons' materials, so they
are a crafting goal rather than a gift.

Fallback models: the 0.70 models no item used before are 4002133, 4002137, 4002140, 4002141, 4002098, 4002136,
bodies 3402069-3402072, and hats 4000896, 4000932, 4000935, 4000936, 4000939, 4000940, 4000953 and 4000954. The rest wear
the model of the 0.70 article they copy. The unique-model brief is `<workspace>/VCO/NEW-ITEM-MODELS-PROMPT.md`
("New items" table).

Objective types the owner asked for that the server does not support as a quest objective (none was small enough to add
here):
- **winning a boarding:** no quest hook; `OnSeaNpcSunk` counts sinkings only;
- **a treasure dig as a step:** treasure maps exist (TreasureBook) but no quest kind waits for a dig;
- **handing in a crafted product:** possible as a Bring step, but not used at 100+ where fighters rarely craft;
- **discoveries of grade 2 or above:** blocked by the Maneuverability wall (section 3).

## 5. The Wandering Soul spike (BBO data point)

In BBO, the research character (vocation about 41, a level-2 Armed Patrol Ship with 68 sailors and hull 8,720) hit quest
1026 -> 1032 "sink Crete Wandering Soul". That ship has npc level 30, hull 3,735, crew 303 and a Leak debuff dealing 100-200
hull a second. It came right after a Crete Peg Leg (hull 400, crew 20). Grappling failed (68 against 303), and the research character had to
grind Military Equipment. Sources: BBO-DeepResearch JOURNAL.md S275-S291, research.sqlite ship_observations, read-only.

Our 0.70 data has neither the quest nor the ship; only the name Realship9067 exists. We have the same kind of cliff,
though. **Main quest 1051 "The Threshold of Destiny"** had no gate and asked for a rank-4 Golden Eye (crew 56, which
out-crews a starter ship's 30 and a tier-1 ship's 40). Winning that fight needs a tier-3 warship, which means Military
Equipment 20: about 2.2M Sea Battle EXP, roughly 480 sinkings or 15 hours of pure sea grinding. The one-time sea quests
before it paid only about 0.57M in total.

Smoothing (no retune of 0.70 ships):
- 1051 is now the follow-up of the Agia Eleni chain. The same story starts with Sotiris, ends with him, and leads into his
  quest. It climbs Peg Leg -> Iron Hand -> Steel Tooth with fewer than 20 sinkings, teaches range and repairs in its dialogue,
  says when to rebuild the ship, and reaches 1051 at vocation 18. It pays 0.6M Sea Battle EXP, about a quarter of the way
  to tier 3. The rest is ordinary sea play, at the same pace as before.
- The next cliff, the Jackal tasks (tier 4), has the Pillars of Hercules chain (2.85M, about a third).
- The XP agent's further proposal, crews no more than 1.2x what the quest expects, would change 0.70 ship data and is left
  to the owner.

## 6. Ship ladder and enemy ship variety

**Battle ships 8-12** exist in the data and the guide: Cruiser 8, Zheng He Official Ship 9, Armoured Battleship 10,
Minglun double mast gunboat 11 and Royal Multi Mast Armor Ship 12 are all in `docs/guides/ship-stats.md` ("Battle
ships"). The two level-12 merchant ships (Poseidon Merchant Ship and the merchant Guardian Multi Mast Vessel, CM0418) are
in the merchant table, as they should be. So there is no data gap and no generator fix to make. The battle path's real
gate is the skill wall at 11 and 12 (Voyage and Sea Battle 105/115). Adventure ships level by Maneuverability, so they
share the sailing wall of section 3.

**Variety:** 233 NPC ship types sail on only 16 hulls. The server picks a pirate's hull by rank alone, so Ryukyu wokou sail
the same European hulls as Baltic pirates. All six world bosses share one hull, and all 15 nations' patrols share another.
The client already supports sail-cloth, hull-colour and flag tints, so recolouring per faction is a cheap first step that
needs only server data. 37 unused 0.70 hulls exist, among them a ghost ship (2011024), a Chinese treasure ship (2011031)
and oared galleys. The modelling brief is `<workspace>/VCO/NEW-SHIP-MODELS-PROMPT.md`.

## 7. Bots, tests and translations

- Population bots could not do any sea kill quest: their prey list held only the two ships of seanpcs.json. Now they hunt
  every region's pirate ranks and the named world-map captains (`ActivitySimulator.LadderShips`), up to a rank whose level
  is at most Sea Battle + 3.
- `RebornChainTests`: for every chain, that it is offered and completable, has dialogue on every step, at most 10 kills a
  step, three or more kinds of objective, and EXP within its budget. A population bot plays every step on the fast simulated
  clock; a discovery step is marked authenticated, because the explorer pursuit itself is covered by `BotPursuitTests`. The
  gear-curve test checks the 24 items against the caps above.
- The chains' English text is in `data/i18n/en/quests.json`. **The de/fr/es/tr/zh translations are not made yet**
  (about 140 keys, flagged for the next translation batch: `python tools/i18n/todo.py export`). The item names are English
  in every language until then.

## 8. Owner decisions (answered 2026-12-23) and what was done

1. **Dragon set (96-100): craftable.** The 20 armours and helmets and the 20 weapons are made from five quest patterns,
   "Order of the Dragon Pattern: Flame / Green / Golden / White / Black" (OVR201-205). Each pattern teaches the colour's four
   weapons (Foundry) and its armour and helmet for both sexes (Sewing), at craft level 96-100. There is no "Refined" input:
   the materials are Black Gold (Mining 91), Horn of Palladium (Guardian Elf Tiger L98 and Guardian Beast L100 in the Beijing
   Imperial Mausoleum), Rare Cold Iron and Rare Eaglewood (level-10 gathering), Superfine Mould, level 9-10 cloth and leather,
   scaled with the colour. The patterns come from the new chain **The Order of the Dragon** (990601-990607, Istanbul, 96-100):
   a talk, boarding two Black Sea Hades ships, a guarded dig outside Istanbul, delivering the leaves, a grade 6 discovery
   (St. Sofia Cathedral), sinking the Black Sea Pirate Flagship, and the hand-over at the forge. Stats are on the curve below
   the 101 gear (hand-made data/game/itemprops.json): weapons Sword 233-244, Falchion 258-266, Axe 284-296, Gun 318-328
   (0.70: 250-425), HP 505-517; armour DF 200-212, HP 510-550, SP 230-250 (0.70: 280-465); helmets DF 45-49 (0.70: 70-130).
   The old per-weapon drawings (dropped by some sea bosses) no longer teach anything. Test: RebornChainTests
   The_Dragon_set_is_crafted_from_quest_patterns_without_refined_inputs_and_stays_under_the_101_gear.
2. **Points Exchanger: stays retired.** Evidence of Hunt no longer drops (the 24 quest drops are removed by
   reborn-pacing.json "RetiredDrops"); the exchange quests stay hidden and no visible quest, shop or loot table names it.
3. **Early overpay: trimmed** (data/game/research-070/reborn-pacing.json, Generator.RebornPacing.cs):
   - 787/794/795 pay at most two levels' worth at their gate 20 (3M -> 478,000 each).
   - 163 merchant city steps without a level gate now have one: the lowest level at which the step pays at most two levels'
     worth (for example 70101 -> 26, 74303 -> 84, 75803 -> 119).
   - Quest weapons at 31-50 (814/827 lines) to 1.10x the top of their tier; quest outfits 1.15-1.33x and the pendants of
     quests 804/816/830/844 brought to the curve (33 articles).
   - **Left as they are:** Dark Necklace (EspRes001033) and Dark Gold Necklace / Badge (EspRes001036/001088). They are also
     tier pieces of the jewel exchange, whose ladder must rise tier by tier (JewelExchangeTests); trimming them broke it.
     Quest 880 (gate 120) handing out a req-93 piece is not an overpay; 870 (gate 63) gives the tier-63 piece outright.
   - Progress check after the trims (one-time, gated quest vocation EXP by the band of its gate, against what the band
     needs): 11-20 11.8M (needs 1.23M), 21-30 27.8M (5.15M), 31-40 88.9M (13.7M), 41-50 130M (28.5M). The merchant steps moved
     from 1-10 into the bands they pay for; no band from 11 to 40 is short.
4. **Maneuverability: faster, earned by sailing and exploring.** A ship now trains Maneuverability only while under way
   (not at anchor): 50 % of the Voyage tick on battle and merchant ships, 100 % on adventure ships (rules.json
   Skills.ManeuverSharePercent / AdventureManeuverSharePercent; the old 5 x tier is the floor). A sea discovery pays
   5,000 x grade^2 (was 200 x grade^2), its authentication a quarter. Storms still double it. Hours of sailing to each gate
   (adventure ship rebuilt as soon as allowed):

   | Maneuverability | 11 | 21 | 24 | 31 | 41 | 51 | 61 | 71 | 81 | 91 |
   |---|---|---|---|---|---|---|---|---|---|---|
   | Before (5 x tier) | 102 | 740 | 1,080 | 2,455 | 5,799 | 11,326 | 19,591 | 31,148 | 46,554 | 66,363 |
   | After, adventure ship | 1.7 | 10.8 | 15.4 | 33.8 | 77 | 148 | 256 | 407 | 611 | 874 |
   | After, adventure ship + 2 discoveries an hour | 1.2 | 7.5 | 10.5 | 22.8 | 50 | 93 | 155 | 237 | 342 | 473 |
   | Play hours to the matching character level | 4 | 21 | 31 | 55 | 109 | 187 | 296 | 424 | 568 | 719 |

   A battle or merchant ship earns half the tick, so it needs about twice as long per level of the curve; it only needs
   Maneuverability for the discovery gates it chooses to chase. Grade 2+ discoveries are now quest steps: Ruins of the
   Temple of Artemis (grade 4, Assayer, 63), Mazu Temple (grade 5, Wokou, 100), The Ming Tombs (grade 6, Treasure Fleet,
   111), St. Sofia Cathedral (grade 6, Order of the Dragon, 98).
5. **Boss crews: unchanged.**
6. **New objective kinds: Board (12) and Dig (13).** Board counts an NPC ship of the quest's name taken on deck (her
   captain beaten or her wheel smashed; BoardingDirectory.End), for the captain and his party. Dig names a treasure spot
   (QuestDefinition.Spot): Explore finds and digs it like a map's cross, wakes its guardians on the first dig, and puts the
   quest's find (QuestDefinition.Item, optional) into the bag; the hand-in takes it. Both show in the Voyage Log with a
   tracker line and a Travel-to link (journal hunts), in the Codex and the guides; QuestCompletability checks the ship name,
   the spot and the article; population bots board (BoardOne) and dig (guardians fought with potions). Steps added:
   Agia Eleni 990104 (board an Iron Hand), Pillars 990505 (dig, Lisbon Suburb), Assayer 990210 (dig, Crete Inland) and
   990207 (board two Cape Skeletons), Wokou 990306 (dig, Ulleung), Treasure Fleet 990406 (dig, Madagascar), Order of the
   Dragon 990602 and 990603. No chain is mostly kill steps, and no kill step asks for more than 10.
   The high-level digs avoid the level 3-4 spots of Taiwan, Semarang and Beijing: their elite guardians are party content.
7. **Restored hunts 812, 816, 817, 848, 858, 868-870: one-time.** The cooldown is gone, their category is "Hunting
   Quest", and 817 asks for 10 raiders.
8. **Bag slots (owner addition):** the two chain steps that will give +2 bag slots per tab are The Assayer (11/11)
   "Störtebeker's Name" (990209, level 83, the middle of the journey) and The Treasure Fleet's Chart (7/7) "Home to
   Malacca" (990404, level 111, late). The reward field comes from the bag-slots work (vco-wt-bags).

## 9. The curve 95-120, the step at 95 and bounties per weapon (2026-12-23)

**The curve.** HP from the pieces (body, hat, weapon; worn item-skill HP included), per armour line:

| Gear | Body | Hat | Weapon | HP from pieces | Body DF (HAND / SEA / NAV / SPEECH) |
|---|---|---|---|---|---|
| 91-95 crafted | Admiral uniform 500 | Admiral cap 500 | none | about 1,000 | 230 / 185 / 173 / 180 |
| 95 quest 877 body | Superior 453-601 (+200 DF worn) | Admiral cap 500 | none | about 1,100 | 453 / 413 / 390 / 407 |
| **95 step hat (new)** | as above | **Captains' Hat 1,150** | none | **about 1,650-1,750** | as above |
| 98 Golden Dragon | 3,030 (2,500 worn) | 134 | 511 | 3,675 | 206 |
| 100 Golden body, Black helmet | 3,030 | 2,138 (2,000 worn) | 517 | 5,685 | 206 |
| 101 Reborn | 3,180 | 2,245 | 537 | 5,962 | 266 / 224 / 223 / 223 |
| 111 Reborn | 3,330 | 2,350 | 562 | 6,242 | 278 / 234 / 233 / 233 |

Weapon AT (Golden Dragon with its +35 → 101 → 111): sword 274 → 288 → 301, falchion 297 → 312 → 327, axe 325 → 341 → 358,
gun 358 → 376 → 394. RebornChainTests.Reborn_gear_stays_on_the_curve keeps every 101 and 111 piece between the best 0.70 piece of
its kind and a few per cent over the step before. The Superior body keeps its trade (more DF, far less HP); the Reborn bodies do
not copy its +200 DF (coordinator 2026-12-23).

**The step at 95.** Four unisex hats, one per armour line, need 95 in the line: Mine-Guard's Morion (HAND, DF 60), Gold-Coast
Corsair's Hat (SEABATTLE, DF 56), Prospector's Felt Hat (NAVIGATE, DF 52), Assayer's Velvet Cap (SPEECHCRAFT, DF 52), each
+1,150 HP and no item skill (OVR511-514, fallback models 4000943, 4000955, 4000929, 4000949, unused before). Sewing 95 from one
tradeable pattern (OVR502, Captains' Hats Pattern) that teaches all four, with 40 Level 9 and 40 Level 10 cloth, 5 of
IDName_CJ002165 and 15 Unminted Silver (OVR501, a tradeable material: the golden pirates' raw bars from the Hurricane mine, and
the Iwami silver the Shogun's men carry, cupelled but never struck into coin). The ordinary monsters of Hurricane floor 1 (mine
cave, levels 91-94) drop the silver at 50 % and the pattern at 2 % (reborn-chains.json LootDrops, so always, not only during a
quest): about 18 silver and 0.7 patterns a clear of the floor's 37 monsters, so about one hat a clear for a party. The Codex
lists both sources on the monsters' pages (loot tables).

- A party of five level-95 captains in level-94 gear clears the floor's monsters in about 66 minutes without a death
  (InstanceBalanceTests.A_level_95_party_clears_the_monsters_of_Hurricane_floor_1).
- **Solo** (coordinator: option (a)): instance monsters keep their party HP (a level-91 bug about 41,500, so a captain alone
  loses there). The Mountain, Forest and Wind Samurai of the Shogun's Residence (level 89, the open-world land monsters nearest
  the band: there are no others of 90-95 outside instances) drop the silver at 7 % and the pattern at 1 %. A level-95 sword
  alone needs about 82 s a kill with rests and walking, so one hat (15 silver and the pattern) in about 4.9 hours
  (InstanceBalanceTests.A_level_95_captain_alone_hunts_a_hat_in_four_to_six_hours), against about one hat a floor-1 clear
  (66 min) for a party, which also pays the 7,500,000 Swamp map.

**Bounties per weapon** (BountyBalanceTests.Every_weapon_wins_easy_sheets_with_or_without_a_profession; easy without potions /
medium with potions, five seeded boards in six cities). Professions are optional in Reborn. Measured before the board
rated the stance (below):

| Weapon | With its profession | Without a profession |
|---|---|---|
| Sword (Regius, Swordplay 5) | 100 / 100 at every row | 96-99 / 92-100 |
| Falchion (Cross Army, three passives) | 100 / 100 | 95-100 / 97-100 |
| Axe (Sea Rover, Battle Soul 3) | 98-100 / 97-100 from level 22 | 80-100 / 62-100 in 22-99; **25-70 / 28-49 from 103**; 45-64 / 54-79 at 6-18 and 55-58 |
| Gun (Hunter, Armor Knowledge 3) | 85-100 / 81-100 from level 22 | **0-64 / 0-54 everywhere, 0 from 78** |

**Where 0.3 comes from:** data/game/rules.json line 121, Combat.DefencePercent "SKILL_SHOT": -70, read by
ClientSession.StanceDefenceCoefficient. Source: data/game/research-070/items/equipment_rules.csv line 8 (weapon_defence_modifier,
gun def x0.30): WikiHouse "EquipmentItem" (Japanese wiki of the IGG English version, 2008, rated high, "銃(防御力70%減)") and
vc.woniu.com/2j/zyjn_9.htm (Snail 2008: "射击的附加特性是减少人物防御力70%"). Armor Knowledge's 0.5/0.75/1.0 is in the same file
(woniu 2j/bzlrlz.html, medium). Not our guess; it stays.

**The board rates the strength a captain fights with** (coordinator: option (a), Bounty Rules.StanceSharePercent 40). For
each weapon he owns, worn or in a bag, and has the skill for, the strength is that skill's level drawn down by lagging gear
(as before) and by the defence its stance takes away: x (1 - 0.4 x (1 - coefficient)), coefficient capped at 1 (gun 0.3 ->
0.72, axe 0.8 -> 0.92, Armor Knowledge 3 -> 1). The best weapon counts, and the board keeps the highest rating ever measured,
so taking gear off or changing weapon before the board never lowers it
(BountyBalanceTests.The_board_rates_the_best_set_up_and_no_undressing_lowers_it). Easier sheets pay less experience as
usual (their targets are lower). Ratings already stored from before stay (they only ever rise).

With the rating, from level 22 (easy without potions / medium with potions, five seeded boards in six cities): every weapon
with and without a profession wins easy 95-100 % and medium with potions 92-100 %, except the axe without a profession at
level 90 (76 / 95) and the gun without one at 82 (88 / 100). Below level 22 (no professions yet, the first weapons) the
axe without one wins 4-82 % at levels 3-18 and the gun 73-100 %; the test asserts from 22 (easy at least 75 %, medium with
potions at least 50 %).

**Reset and opening level (coordinator, 2026-12-23).** A skill erase, a profession-points reset or a demotion
(ClientSession.SkillReset ResetDone -> BountyDirectory.RatingReset) schedules a remeasure from the next daily reset: from then the
board measures the captain afresh and keeps the highest again. Nothing is lowered on the day of the reset, so undressing plus a
reset cannot buy an easy board for today (BountyBalanceTests.A_reset_lowers_the_rating_from_the_next_day). Land sheets open per
rated weapon at the level where every weapon wins easy at least 75 %: bounties.json LandOpensAtLevel, axe and gun 15 (axe
without a profession: 4 % at 3, 53 % at 6, 71 % at 10, 82 % at 15, 79 % at 18; gun: 75 / 95 / 73 / 100 / 91). Sword and falchion
open with the board. BountyBalanceTests.The_board_opens_land_sheets_where_easy_can_be_won, and the per-weapon test now asserts
easy >= 75 and medium with potions >= 50 at every open level. Nothing to migrate: the board was never released.

## 10. The level-120 Storm-Coast set (owner option A, 2026-12-23)

**Theme.** Hurricane Island read as the storm coast of the Spanish pilots' charts; the fifth-floor wreck is the San Telmo
(Seville 1554, an armourer's chest for the Cartagena garrison). Weapons: Espada Ropera (sword), Sabre (falchion), Boarding
Axe, Arquebus. Bodies: Conquistador's Cuirass (hand), Capitán's Coat (sea battle), Piloto Mayor's Coat (navigation),
Factor's Doublet (speechcraft). Hats: Cabasset, Capitán's Hat, Pilot's Cap, Factor's Bonnet. Unisex, level 120, no worn
skill, tradeable. Keys OVR601-604, OVR621-624, OVR631-634; materials OVR701-703; patterns OVR711-713.

**Stats** (reborn-chains.json): weapons AT 329/357/390/430, HP 593: x1.20 of the Golden Dragon weapons (274/297/325/358 with
their worn +35 AT) and x1.09 of the 111 weapons (301/327/358/394), so the PvP step from 111 stays small; bodies HP 3515, DF 320/270/268/268
(111: 3330, 278/234/233/233); hats HP 2480, DF 118 (111: 2350, 103). Bosses unchanged; test targets unchanged.

**Earning.** Patterns: the solo chain 990701-990705 of Lance on Hurricane Island (Talk, a boarding of a Cape of Good Hope
Scorpion armed ship for a corsair's log, a dig under the armourer's old forge in Seville City (spot 72) for the arms pattern,
a delivery to Hernando the Tailor in Seville for the cloth patterns, and back to Lance), 6.0M profession EXP of a 8M budget;
and 1 % each from the ordinary monsters of floors 4 and 5 for groups. Materials only from the ordinary monsters of floors 2-5
(Generator LootDrops Scenes: each floor gets its own copy of the shared 0.70 table): Storm-Lizard Hide 60 % on floor 2,
Barbarian War-Iron 60 % on floor 3, Hurricane Gold 30 % on floors 4-5. Nothing from floor 6, no boss drop, no limits.
Crafting: Foundry 100 (weapons: 20 iron ore L10, 5+5 CJ refined parts, 12 war-iron, 4 gold), Sewing 100 (bodies: 80+80 cloth,
3 CJ002180, 15 hide, 4 gold; hats: 40+40 cloth, 7 CJ002165, 8 hide, 2 gold).

**Hours.** One clear of floors 2-5 yields about 13.8 hides, 21 war-iron and 8.7 gold; a full set (weapon, body, hat) for each
of five members takes about 8.3 runs, roughly 19 h of group play (RebornChainTests.The_level_120_set_is_crafted_from_Hurricane_
floor_materials_and_the_Storm_Coast_patterns). The chain itself is a few hours solo. Solo players get the patterns alone and
buy or trade the materials: the floors use party HP (a level-91 bug has 41,512 HP), so materials are a group goal.

**Boss checks.** BossBalanceTests.A_geared_level_120_party_clears_every_Hurricane_and_Mayan_floor_boss_with_correct_play and
InstanceBalanceTests.A_geared_level_120_party_clears_every_Hurricane_and_Mayan_floor_within_the_copy_lifetime are green with
the set (Hurricane 182.1 of 240 min, Maya 124.1 of 160, 0 deaths, floor-3 TTK median 49 s inside 6-50).

**Copy lifetimes** (coordinator 2026-12-23: a full clear by the test party must keep a 20-25 % reserve for pauses, getting lost
and talk; InstanceBalanceTests now fails above 80 % of the lifetime). Both lifetimes were server choices, not original data:
data/game/instances.json line 21 (Hurricane, Source "[server]": raised from 120 to 180 once already when a level-120 clear took
~127 min) and line 46 (Maya, Source "lifetime and reset [server]"). Neither the 0.70 client (ebooktask.ini gives level, entry and
team only), the fandom pages nor the BBO screens give a lifetime. Changed to 240 min (Hurricane, 6 floors) and 160 min (Maya, 4
floors), 40 min a floor: reserve 24 % and 22 %. The weapons went back from x1.28 to x1.20 of the best 0.70 weapon; at x1.16 the
clear took ~187/127 min and Lens cost 2 deaths, at x1.20 182/124 min and no deaths. The other copies keep 120 min. New
BossBalanceTests.Lens_and_Patty_are_very_hard_in_the_111_gear: in the best gear up to 111, Lens costs 1-2 deaths on every
seed (Patty is cleared), so the 111 party does not clear both cleanly.

**Curve table** (BossBalanceTests.The_level_120_set_tops_the_curve_and_beats_the_Superior_body; level 120, skills 120, no
route passives; EHP against Hilton Lace, the hardest-hitting ordinary monster of floor 5, AT 360):

```
healer | 0.70: HP 8179, AT 395, DF 300, EHP 14829, skills 0 | 101: HP 8462, AT 409, DF 365, EHP 16832, skills 0 | 111: HP 8742, AT 422, DF 381, EHP 17768, skills 0 | 120: HP 9088, AT 450, DF 438, EHP 19875, skills 0
 melee  | 0.70: HP 8179, AT 395, DF 300, EHP 14829, skills 0 | 101: HP 8462, AT 409, DF 365, EHP 16832, skills 0 | 111: HP 8742, AT 422, DF 381, EHP 17768, skills 0 | 120: HP 9088, AT 450, DF 438, EHP 19875, skills 0
 melee  | 0.70: HP 8179, AT 418, DF 351, EHP 15959, skills 0 | 101: HP 8462, AT 433, DF 438, EHP 18506, skills 0 | 111: HP 8742, AT 448, DF 457, EHP 19569, skills 0 | 120: HP 9088, AT 478, DF 525, EHP 22018, skills 0
 ranged | 0.70: HP 8179, AT 479, DF 121, EHP 10861, skills 0 | 101: HP 8462, AT 497, DF 109, EHP 10962, skills 0 | 111: HP 8742, AT 515, DF 114, EHP 11443, skills 0 | 120: HP 9088, AT 551, DF 131, EHP 12314, skills 0
 tank   | 0.70: HP 8179, AT 446, DF 249, EHP 13698, skills 0 | 101: HP 8462, AT 462, DF 292, EHP 15158, skills 0 | 111: HP 8742, AT 479, DF 304, EHP 15944, skills 0 | 120: HP 9088, AT 511, DF 350, EHP 17708, skills 0
```

The tank in the 120 set with the Superior body (ZZB001206, DF 253 + Hidden Dragon) instead of the Storm-Coast cuirass: HP 6174,
DF 296, EHP 11,127, or 14,333 with Hidden Dragon (+2000 HP, +200 DF, -20 % damage) up 30 s of every 120 s; with the cuirass
HP 9088, DF 350, EHP 17,708 (+24 %). The trade stays: the 120 body has less DF than the Superior body with its +200 and far more HP.

**Models.** Fallbacks from unused 0.70 models (<workspace>/VCO/OpenVCO-ItemModels/unused-models.csv): weapons
4002135 (thin sword 1.18 m) and, for the axe, 4000051 (a long-hafted great axe: the in-game check of 2026-12-23 showed
it is no sabre); the sabre and the arquebus use used 0.70 models after the in-game checks of 2026-12-23 (4000120 is the farmer's
hoe, 4002139 a two-handed sword, not a gun; 4001430 the wide two-hand sword of the Giant Sword family): 4000209 (the 0.70
military sabre, long thin curved blade) and 4000161 (the 0.70 Long-barrel Gun); bodies 3403045/3403046,
3402077/3402078 and 3402085/3402086 (captain's coat family), 3403051/3403052; hats 4000944, 4000956, 4000950, 4000959.
(Earlier draft of this section: AT 351-458 to fit the old 180/120 min.) Rows for original models are in <workspace>/VCO/NEW-ITEM-MODELS-PROMPT.md.

**PvP** (BossBalanceTests.Pvp_steps_between_the_95_111_and_120_gear_stay_small; expected auto-attack duel time, ClientSession.Pvp
rules, mirror weapons, each captain at his level in the best gear up to it). The gear step of the set alone (level 120, 111 set
against 120 set): the 120 side wins 1.28-1.33 times faster than it loses (sword 1.30, falchion 1.30, axe 1.33, gun 1.28; test
bound 1.0-1.4). Level and gear together: 120 against 111 x1.59-1.81; 111 against 95 x4.7-5.5. The big step is 95 -> 101/111
(the reborn bodies' +2,000-3,000 HP: HP 4,555 at 95 against 8,562 at 111), not the 120 set; recorded, not changed.

**Other instances and world bosses** (BossBalanceTests.The_set_shortens_the_Hydra_and_the_Mausoleum_without_trivialising_them):
the party in the 111 gear clears the Hydra of the Flames (L120, 568,306 HP) in 11.8 min and the Mausoleum's Guardian Beast
(L100) in 6.2 min without a death; in the 120 set 10.7 and 5.6 min (x0.91). Mallorca, Crete, Madagascar and the Taj Mahal top
out at level 41-80 and are unaffected.

**Boarding with the set** (BossBalanceTests.A_captain_in_the_set_wins_the_deck_duels_of_the_highest_pirate_ranks; the captain
alone against the deck captain, the crews apart). Found and fixed a bug: BoardingDirectory.LandStats took the deck captain's
stats from the land monsters of the ship's level including the Hurricane and Mayan floors (party HP) and, above level 100 where
no open-world monster exists, widened the band to the Mausoleum's Guardian Beast: a Scorpion captain (L100) had 244,532 HP, a
Terror or Nightmare captain 742,000 HP and DF 1,554, unbeatable. Now the team floors are left out and ships above the highest
open-world level (about 100) take the top band (94-100) scaled by level: Scorpion 20,904 HP, Terror 21,572, Nightmare 23,536
(captain AT 484/499/544). Also lowers the deck captains of levels 90-100, which had the Hurricane bugs in their pool. Results
(won of 3 seeds, 111 gear / 120 set): sword and falchion 3/3 everywhere; axe 3/3 against Scorpion and Terror, Nightmare 1 -> 2;
gun Scorpion 1 -> 3, Terror 1 -> 2, Nightmare 0 -> 0. A gunner alone (DF 131 in the stance) needs his crew and potions against a
Nightmare captain; that is the gun's known trade (the bounty board rates it at 0.72 for the same reason). Decision for the
owner: leave it, or soften the Nightmare captain for guns.

## 11. Simulator task B: the bots trade, fight and quest by the session's rules (2026-12-23)

**One rule for session and simulator.** `src/VoyageCentury.Core/Sessions/TradeRules.cs` holds the trade and trade-voyage rules
both use: Purchasing gate (goods of level L need US_TRADE L), units by weight in the hold's free load, the hold's load
(hull + structure + figurehead + Fishing Study), the laden pirate rank, the turn-away margin, the bribe (less Negotiation), the
expected encounters by distance. ClientSession (MayTrade, RoomFor, ShipLoadMax) and SeaWorld (EncounterRank, BeginEncounter
bribe and turn-away) now call it; so does ActivitySimulator. The quest level window is one rule too:
`QuestBook.LevelWindowOpen` (a chain begun inside its window goes on past it), used by ClientSession.QuestAvailable and the
simulator's Eligible.

**What changed in the simulator**
1. Trade runs skip goods above the bot's Purchasing; units come from the hold's free load and the goods' weight (was: a third of
   the hull's load, in units). Eloquence points go to Purchasing, then Negotiation. A trade voyage meets pirates as a session
   does: encounters by distance (2.5 % per 100 units), rank by the goods' level within the destination's region, weak pirates
   turn away from a strong Sea Battle, otherwise fight (won: Sea Battle EXP as for a sunk ship), bribe (if the purse holds it)
   or lose a quarter of the cargo. Replaced: a flat 8 %/sqrt(Sea Battle) chance to lose a quarter.
2. Fights count the worn armour's DF in the weapon's stance (gun 0.3, axe 0.8, falchion 1.2) as ComputeStats does (was: 8 +
   bare-hands level). Prey is the best EXP per hour counting the rest its blows cost (none above 60 % HP a kill), not the
   highest level in reach.
3. The two bot-only quest rules are gone: the chain step past its level window is now allowed (shared rule), and the
   "gold above 20,000 x level" filter is removed. In its place a player's choice: a quest over 30 minutes is skipped when it pays
   under a third of the bot's own hunting rate (423 Support Front Line: 300 drops for 4,900 EXP had eaten 25-48 h), and Bring
   quests buy trade goods from a trader the bot may buy from (70702 Court Purchase: 150 Beer, Vodka, Jewelry, Leather), rather
   than hunting their odd drop (had eaten up to 156 h).
4. `TradeReplayTests`: two simulated days of four traders (312 purchases, Purchasing 1-5, goods levels 1-5) replayed at a real
   session with the same Purchasing: none refused, none over the hold's weight.

**30 days of 48 bots, before (154e46c) and after** (study test EconomyStudyTests, kept outside the repo; seeds 777 / 778)

| | before | after |
|---|---|---|
| Port goods with the price pinned at +40 % (bought out), of 266, day 10/20/30 | 69/80/82 · 83/89/97 | 6/13/18 · 21/25/28 |
| Gatherable auction lots at day 30 | 95 · 117 | 126 · 114 |
| Gathering EXP per bot over 30 days | 223k · 197k | 128k · 180k (a third run: 163k vs 195k) |
| Silver per bot at day 30 | 13.5M · 14.4M | 10.5M · 11.4M |
| Online time in Gather / Voyage / Quest (seed 777) | 4-6 % / 6-7 % / 18-21 % | 3-4 % / 2-3 % / 20-28 % |

The markets no longer run dry: the bought-out goods fall from about a third to under a tenth, because the Purchasing gate
spreads the buying over the low goods and the weight limit takes smaller loads. Gathering is **slower, by 9-43 %** depending on
the seed: no gathering rate changed; the gatherers spend part of their time on the quests the removed filters opened, and the
bribes, losses and stunt costs leave less silver. Options (not done): (a) give the gatherer persona less weight on quests and
more on gathering (a persona weight, not a rate); (b) let the quest-value rule compare against the bot's gathering rate as well
as its hunting rate, so a gatherer skips quests that pay less than gathering; (c) accept it, since the auction stock did not
fall.

**Three captains to vocation level 50, 74 % skill share, five seeds** (PacingStudyTests, kept outside the repo; always online;
hours of simulated play)

| | before | after |
|---|---|---|
| Fighter (grinder) | 40 at 245-374 h, 50 not reached in 400 h (5/5) | 50 at 282-345 h (4/5), 1 not in 400 h |
| Trader | 50 at 13-29 h | 50 at 215-226 h |
| Crafter | 50 at 38-79 h | 50 at 240-329 h |

Before, the trader and the crafter (who trades on the side) reached 50 in a day or two of play: unlimited goods levels and cargo
counted in units. After, all three land at 215-345 h, against the target of 176 h (quest-gaps-xp.md section 8: 2+16+32+52+74).
Where the fighter's time goes (after): quest objectives 51-59 % of his online time (and 80-96 % of his vocation EXP), hunting
12-17 %, Event 7-9 %, Idle 6-8 %, unloading 4-5 %. Sword about 30 at level 50, so the skill cap is not the wall; Speechcraft
(42) from the Merchant chains is his best skill. The study counts every online hour, Idle and Event included (about 15 %), while
the 176 h target is pure grind time with no travel or rest. Options: (1) rebase the target to the simulated play (about
1.6 x the pure-grind hours: 280 h to 50) and keep the rates; (2) count only active time (without Idle/Event): about 240-290 h,
still above 176; (3) if 176 h of play is wanted, shorten the longest Bring quests' counts (410 Provide Fish 80 Mackerel, 232
Cod of London 90 Cod) rather than raising EXP. No rate was changed.

**Merge fixes (2026-12-23).** After merging openvco b041ec1: the Storm-Coast Arquebus (OVR604) is a long gun (its model is 1.18 m,
LongGun 1, WeaponModelTests); the Hurricane copy test ages the copy past the new 240-minute lifetime; the bounty board gets a
top land row at power 120 (easy/medium/hard attack 130/94/75 %), because a level-120 captain in the Storm-Coast set measures
power 120 and won every sheet of the 118 row; with the row: 96/85/69 % won without potions. The row is steep: 1 % more attack
costs about 15 points of medium wins.

## 766 "Slay Pirates": what a novice can win (2026-12-23)

A seeded study used the character the bot has before 764: the starter hull rebuilt to 810 HP, 2 guns a side, Sea Battle 6, 30 sailors and US_HOOK 1. It ran 400 cannon duels per case (SeaBattleSim) and 132 real deck fights (BoardingDirectory) on a test server.

- **Crete Peg Leg Armed Ship (level 8), guns only.** The battlefield-ring ships fight to the end (FleePercent 0). The novice sinks one in 99 % of duels, in about 115 s, and keeps about 30 % of his hull. With Cannon Fight 6 it is 100 %, in 87 s, with 47 % of the hull left.
- **Crete Iron Fist / Iron Hand Armed Ship (level 15), guns only.** The starter ship loses every duel. The Light Armed Ship sold in Athens (tier 1, 3,000 silver, 9 guns a side, 1,660 HP) wins every one, in 43 s, with 64 % of its hull left. A player at 764 has about 239,000 silver.
- **Boarding a Peg Leg.** The novice lost all 100 bare-handed deck fights (deck attack 2). He also lost all 32 with a Cutlass and Sword 7 (deck attack 8), each in about 75 s. He ends the fight at 1 HP with about 11 sailors, and the ship comes home at 1 durability.

So the quest is winnable at that point: Peg Legs with the guns, Iron Fists with a cheap warship. Boarding is the losing choice. The bot used to board again and again, because its "board a crippled ship" flag skipped the half-hour pause it takes after a lost deck fight. Now it boards only with 90 % of its crew aboard. After a lost deck fight it waits half an hour and boards again only once its deck strength (level, attack, crew room) has changed; until then the guns finish the ship.

## Ship tasks back on the board (2026-12-23)

The board audit used to look up kill targets among the literal "Name" fields of seacombat.json. Pirate names are composed at run time ("{prefix} {rank} {kind} Ship"), so every quest naming a pirate class ("Falcon Armed Ship") counted as impossible.

The audit now composes the names the sea really puts afloat: the battlefield rings, the region encounters and the night smugglers. It gates by the rank's level.

Twenty-two quests come back:
- 804, 814 and 842, the Mentor's "choose one" tasks;
- 808, 824, 846, 855 and 862, his other daily ship tasks;
- 671, 676, 691, 692, 693 and 739, the Alliance bounty tasks;
- 206, 207, 228, 246, 258, 401 and 415, the 1.15 city tasks, now gated at 23-43.

13 rows left quest-hidden.csv. Their rewards are the 0.70 ones, except 739, which the audit pays for level 33 (98,000 EXP, 14,200 silver). 804 gets the level-20 gate of its NewTask group 7 (quest-givers-verne-070.json).

## Ship task pay (owner rule, 2026-12-23)

**How it was measured.** SeaBattleSim gives the EXP of each sinking for the warship that meets the rank, at Sea Battle level 10 × the ship level. Vocation pay is compared with the vocation share of that Sea Battle EXP (74 %).

**Result.** The 0.70 sea tasks pay 2-63 times the EXP of the sinkings they ask for, and this holds everywhere, also for the tasks that were never hidden. For example, 63802 pays 18.7 times, 64401 23 times and 64601 26 times. That is normal for our curve, and the owner wants well-paid tasks instead of stretches of pure pirate grinding. So the returned tasks keep their 0.70 pay.

**The one rule that stays.** A sea task never lifts a player more than one level at its gate. data/game/quest-reward-caps.csv enforces it (ContentGen pass ApplyRepeatableTaskPay070):

| Id | Task | 0.70 EXP | New EXP | Why |
|---|---|---|---|---|
| 401 | End of Jackals | 4,000,000 Sea Battle | 3,446,000 | 1.16 levels at Sea Battle 40, the level that meets Jackals (3,446,050 to the next) |
| 804 | Missing Goods | 300,000 vocation | 239,300 | 1.25 levels at its gate, profession level 20 (239,385 to the next) |

**Never-hidden sea tasks above one level at their minimum level** (listed for the coordinator, not changed). All of them are ungated, or gated at level 1, where the curve is tiny (vocation 1 → 2 needs 30 EXP, a low skill level 400). So "one level at the gate" says little for them until they get a real gate:
- 546 Revival of Mongolia (1/11) (SKILL_NAVIGATE, gate 0): 1,500 EXP = 50.00 levels at level 1
- 617 Practice Sea Battle (SKILL_SEABATTLE, gate 1): 9,600 EXP = 24.00 levels at level 1
- 757 King's Reward 2 (PROFESSION, gate 1): 71,445 EXP = 2381.50 levels at level 1
- 763 Take the First Action (PROFESSION, gate 1): 173,901 EXP = 5796.70 levels at level 1
- 766 Slay Pirates(Repeatable) (PROFESSION, gate 1): 69,279 EXP = 2309.30 levels at level 1
- 1051 The Threshold of Destiny (PROFESSION, gate 0): 250,000 EXP = 8333.33 levels at level 1
- 61601 Iron Hand Pirates (SKILL_SEABATTLE, gate 0): 105,000 EXP = 1.58 levels at level 1
- 61802 Improvement in Sea Battle Skill (SKILL_SEABATTLE, gate 0): 70,000 EXP = 175.00 levels at level 1
- 62406 Sea Battle Training (SKILL_SEABATTLE, gate 0): 14,400 EXP = 36.00 levels at level 1
- 62605 Eliminate Pirates (SKILL_SEABATTLE, gate 0): 20,400 EXP = 51.00 levels at level 1
- 63003 Attack Smuggling Ships (SKILL_SEABATTLE, gate 0): 40,000 EXP = 100.00 levels at level 1
- 63005 Attack Pirates (SKILL_SEABATTLE, gate 0): 3,000 EXP = 7.50 levels at level 1
- 63205 About Pirate (SKILL_SEABATTLE, gate 0): 18,000 EXP = 45.00 levels at level 1
- 63303 Iron Hand Armed Ship (SKILL_SEABATTLE, gate 0): 80,500 EXP = 1.21 levels at level 1
- 63402 Corsica Peg Leg Raiding Ship (SKILL_SEABATTLE, gate 0): 70,000 EXP = 175.00 levels at level 1
- 63403 Iron Hand Armed Ship (SKILL_SEABATTLE, gate 0): 84,000 EXP = 1.26 levels at level 1
- 4040050 Practice of Exploration for treature[seville] (1/2) (SKILL_NAVIGATE, gate 0): 900 EXP = 30.00 levels at level 1
- 4130101 Lamp of Aladdin (1/1) (SKILL_NAVIGATE, gate 0): 2,000 EXP = 66.67 levels at level 1
- 5080150 Rampant pirates: The mayor's trouble (2/2) (SKILL_NAVIGATE, gate 0): 2,000 EXP = 66.67 levels at level 1

**Daily gear.** The daily tasks listed in data/game/quest-items-once.csv hand out their gear the first time a character finishes them only (QuestDefinition.ItemsOnce). Later hand-ins pay the same silver and EXP. Taking a row out of the file switches that task back. The list:
- 804, 814 and 842, which came back with the board fix;
- 630, 810, 820, 830, 835, 841, 844, 847, 850, 853, 860, 864 and 878, which were live before; the owner still has to confirm these.

The reward line says "(the first time only)", and after the first hand-in it lists no articles. Both are translated into all six languages.

**Boarding at Sea Battle 6.** With BBO's deck rule (bbo-deep/sea.md, 7 boardings), each deck sailor has 3 HP for every healthy sailor aboard, half the captain's attack, and the captain's defence, hit and dodge. Thirty healthy sailors therefore give the crew HP but no blows: a novice's crew hits with an attack of 1-4 against a level-8 pirate captain. Losing every boarding at that point follows from the rule. Tasks 757 and 766 now carry a tip (QuestDefinition.Tip, translated): guns win where hooks lose, and for the Iron Fists the player should buy a Light Armed Ship at the Athens shipyard.


### Armed pirates the quests ask for, now at sea (2026-12-23)

The completability check counted every pirate kind in a region's rank band as afloat. A region's random encounters are of the encounter kinds only (Smuggling, Raiding), so the check now counts only those; Armed ships sail in the battlefield rings and the world spawns. That showed four Armed targets nothing put at sea. Each now has its own world spawn in seacombat.json (Group "Squadron", respawn 150 to 300 s):

| Spawn | Ships | For |
|---|---|---|
| cape-corsairs | Cape of Good Hope Scorpion and Skeleton Armed Ships | 990702 (board a Scorpion), 990207 (board 2 Skeletons) |
| cape-skeleton | one more Cape of Good Hope Skeleton Armed Ship | 990207 |
| ryukyu-scorpions | 3 Ryukyu Scorpion Armed Ships | 990302 (sink 10) |
| ryukyu-tigers | 2 Ryukyu Tiger Armed Ships | 0.70 task 870 Revenge (sink 10) |
| ryukyu-nightmares | 2 Ryukyu Nightmare Armed Ships | 990402 (sink 8) |
| ryukyu-terrors | 2 Ryukyu Terror Armed Ships | 990403 (sink 6) |
