# BBO deep research: economy, crafting and gathering

The research character's BBO field log (BBO-DeepResearch), compared with Reborn. **The findings cover data up to checkpoint
20261221T1420Z**, and the last section covers 20261225T0655Z (the frozen copy `checkpoints/research-20261221T1420Z.sqlite`, BBO-DeepResearch commit 1aecf4a). Table
names below are tables of that database. BBO is a later version of 0.70. Where BBO's numbers are inflated (rewards, XP,
trade income), Reborn keeps its 0.70 values. Where BBO shows a mechanic or a rate, Reborn now matches it, except that
gathering never becomes slower than it was (owner rule).

Confidence: **high** = hundreds of observations, one clear pattern; **medium** = tens; **low** = a handful or one character
and one place (all gathering is Athens Suburb 1024999 and Istanbul Suburb 1026999, grades 1-3, one character).

## Changed in Reborn

| # | Finding | Evidence | Old value | New value | Confidence |
|---|---|---|---|---|---|
| 1 | (Corrected in the last section: success does rise with skill.) Felling and mining succeed about 80% of the time on a grade the worker may take, at every level from 1 to 17, with no clear rise with skill. | `gathering`, outcome `success` vs `failed` (level-restricted strokes excluded): levels 1-7: 64 of 76 (84%); 8-14: 461 of 610 (76%); 15-17: 328 of 399 (82%); 853 of 1,085 in all (79%). Felling and mining agree within 5 points. | 60% at the grade's first skill level, +4% a level, at most 95% | the same formula with a floor of 80% (`GatheringRules.MinChancePercent`). It is never lower than before. 95% stays the cap, because Reborn already exceeds BBO's ~80% at high skill and the rule forbids slowing gathering. | high |
| 2 | Ore Study and Lumber Study alone open a grade. The skill level is not checked. | Iron Ore first at Mining 8 (session 28, the session Ore Study 2 was bought, `training_changes` trial 163); Level 2 log first at Timber-felling 9 (session 35, Lumber Study 2 in session 28); Impure Copper Ore at Mining 13 and Level 3 logs at 15, right after Study 3 (sessions 98 and 95). No level-restricted stroke after Study 3 (2 at the purchase level 12). | grade L needed skill 1 + 10(L-1) (grade 2 at 11, grade 3 at 21) **and** Study L | Study L alone (`StudyOpensGrade`). Study rank L still needs skill 6L-5 (7 for rank 2, 13 for rank 3) through the stunt rules. Fishing, which has no study stunt, keeps the skill threshold. The tool cap is unchanged. | high |
| 3 | A failed stroke gives no work EXP. | `gathering_xp`: 232 `failed` strokes, none with a skill or profession counter change. | a quarter of the success EXP | none (`FailureExperiencePercent` 0). Combined with #1, the expected EXP per stroke is still at least the old value at low skill (0.80 vs 0.70 of a success) and about 1% lower at the 95% cap. | high |
| 4 | Sowing never fails. | `crop_cycles` / `crop_rates`: 113 sowings at Planting 1-15, all took. | 60% + 4% a level, at most 95% | 100% (`MinChancePercentBySkill["SKILL_PLANTING"]`) | high |
| 5 | Picking a wild plant never fails. | `wild_harvests`: 28 picks, all listed loot. | the gathering chance (60-95%) | 100% (same entry) | medium (n=28) |
| 6 | Wording for a grade above the worker's Study or tool. | 115 `level restricted` notices, all "Your collection level is too low, and you are not able to collect any advanced resources." | "... and you are unable to collect advanced resources." | the BBO line (`ClientSession.AdvancedResourceMessage`) | high |
| 7 | The Compose timer falls with the craft skill level. | `craft_rates.timer_value` (the server's MakingItemTimer): Low-level Healing Potion 10000 / 5000 / 3000 ms at Alchemy 1 / 2 / 3, 2000 at 4-5, 1000 from 6 (46 attempts). Pig Iron and Level 1 Timber took 2000 at Mining / Timber-felling 4-5 and 1000 from 7 (213 crafts). Grade-2 metal and Level 2 Timber took 1000 at 11-17 (54 crafts). Send-to-output was timer + ~0.3 s. | the recipe's own time (3-8 s, generated) | `min(recipe time, BBO table by level)` for mining, timber and alchemy (`RecipeRules.CraftMilliseconds`): 3 s at levels 1-3 (BBO's 10/5/3 s would be slower), 2 s at 4-5, 1 s from 6. Foundry, sewing and ship building keep their recipe times (no BBO sample). | high for processing, medium for alchemy |

Bots in the population simulation use the same chance, failure EXP and grade rules. A bot now buys a plain tool once its
Study reaches 4.

## Checked and already matching (no change)

| Finding | Evidence | Reborn |
|---|---|---|
| Gathering cycle ~12.4 s | mean 12.37 s over 1,200 felling and mining strokes (sd ~0.1 s) | 12.0 s, kept: faster than BBO and must not get slower |
| Grade draw 60 / 30 / 10 | Restricted share with grade 3 locked: 10-11% (expected 10%). Successes with all grades open: mining 65/25/10 (n=224), felling 76/15/9 (n=197). | 60/30/10, kept (felling's grade 2 is low on a small sample) |
| Processing: 3 raw per Timber or Pig Iron, never fails, 5 SP | `craft_rates`: 267 processing crafts, 0 failures, consumed 3 raw each, debit 5 SP | the same |
| Skill XP curve | `xp_caps` for Mining, Timber-felling, Planting, Alchemy: 400, 1350, 3200, ... = 50(L+1)^3 | `ExperienceToNext` = 50(L+1)^3, identical |
| Crops ripen in 20 minutes; sowing costs 5 SP; 1 seed back | `crop_cycles`: first listing ~1,200 s after sowing, sow debit 5, seeds 1 in all 113 | the same |
| Skill lessons | Mining, Timber-felling, Planting 1,000 (`merchant_ledger`, Skill Tutor) | `LessonPrice` 1,000 |
| Merchant guild rewards 72402-72409 | `guild_payments`: 1,200 / 1,300 / 1,400 / 20,000 / 30,000 / 40,000 / 150,000 / 250,000 | identical silver |
| Trader buy prices | `trade_prices` buy side, 48 city-good pairs: most within ±8% of our local price (BBO grade 1 goods 23-26 vs our 26-28; grades 2-3 3-9% higher) | kept (0.70 FAQ prices). Exception below. |

## Kept at the 0.70 value although BBO differs (BBO inflated)

| Finding | Evidence | Ours | Why kept |
|---|---|---|---|
| Gathering work EXP is about 2x | `gathering_xp`: 1,584 / 3,712 / 6,348 per grade-1/2/3 stroke (profession +10%) | 792 / 1,781 / 2,854 | BBO XP inflation (no fast-XP) |
| Ironware buy price about 2.1x | Alexandria 298, London 307 (`trade_prices`, n=10) | 139 | single good, BBO rebalance; keeps trade income at 0.70 levels |
| Quest 72407 Mutton count | BBO took 20 Mutton (text said 12) (`guild_costs`) | 25, as the 2007 fandom table and our journal text | our count has a 2007 source; BBO's text and count disagree with each other |
| Quest 72409 | BBO took 25 Dye + 75 Marble (`guild_costs`: 2,775 = 25 x 111, 13,425 = 75 x 179) | 75 Marble | 0.70 source names only the Marble; low evidence (one run) |
| Harvest crops 0-2 | `crop_cycles`: 0 / 1 / 2 crops in 40 / 36 / 37 harvests (mean 1.0) | 1-2 (mean 1.5) | the BBO rule would make farming slower |

## Owner decisions (2026-12-21), now implemented

1. **Gathering SP cost 2 -> 4 (BBO).** BBO debits 4 SP per stroke (`gathering.cost`, mean 3.9 because a regeneration tick
   sometimes lands in the same update; n=1,200). BBO's own standing SP regeneration is 1 point per ~5.0 s and 3.33 s seated
   (`sp_recovery_ticks`, ~550 ticks); HP 1 per 3.0 s standing, ~2.0 s seated (362 ticks). Owner: rest and regeneration at
   **twice** BBO's, for SP and HP, standing and sitting. The land agent owns regeneration (`CharacterRules`
   HpRegenerationMilliseconds 1500, SpRegenerationMilliseconds 2500, RestRegenerationPercent 150; see land.md). Check:
   4 SP / 12 s = 0.33 SP/s against 1 SP / 2.5 s = 0.40 SP/s standing, so a worker never runs dry and keeps 300 strokes an
   hour, the same as before (2 SP against 5 % of max SP per 6 s). With BBO's undoubled 5 s he would have to sit. Test:
   `BboEconomyRulesTests.Felling_at_4_SP_with_doubled_regeneration_is_no_slower_than_before` (100 ms simulation of an
   hour, max SP 100 / 200 / 500). Confidence: high (cost), high (throughput, by simulation).
2. **Trade sale prices (BBO).** BBO traders pay 1.3x to 4.3x a good's price away from its producers: Banana Athens 24 ->
   Tripoli 111, Lobster Seville 125 -> London 467, Watch Lisbon 247 -> Athens 774, Marble -> Istanbul 664 (`trade_prices`
   sell side). Fit over 21 non-producer city-good pairs at 45-234 world-map units: ratio = 1 + 7.41 x d/1000 (through 1x at
   the producer), mean 2.24x, median 1.89x, max 4.27x. Producer sell-back, 18 pairs: two groups at ~35 % (11) and ~66 % (7),
   mean 48 %. `MarketRules`: SellBackPercent 80 -> 50; distance premium 10 % + 80 % per 1,000 units, at most 120 % ->
   10 % + 700 % per 1,000, at most 330 %. CrossMapDistance 1500 stays, so east-west goods reach the cap. Saturation (2 permille
   a unit, at most 40 %) and the trade tax are unchanged. Trade profit per voyage rises about 2-3x (owner accepted). Bot
   routes use the same `MarketRules.PremiumPercent` as the shop, so their prices move together. Confidence: medium (21 + 18
   pairs, one-unit quotes with low Eloquence; BBO prices drift over time).
3. **Special-skill prices 300 x N -> 200 / 2,700 / 20,200** for ranks 1 / 2 / 3 (Ore Study, Lumber Study, Purchasing,
   Botany Study, Optimizing and Refining...; 33 purchases in `training_changes`). `SkillRules.StuntPrices` [200, 2700,
   20200]; ranks above 3 follow 200 + 2,500 x (N-1)^3, which fits the three exactly [estimate past rank 3]. The client gets
   the same list in `usEffect`. Confidence: high for 1-3.
4. **Advanced lessons stay 1,000** (BBO 2,000: Alchemy, Foundry, Sewing, Ship-building, Medicine). Owner: keep ours.
5. **Alchemy stays ours** (60 % +10 % a level up to 95 %, a failure loses half the materials). BBO: Low-level Healing Potion
   flat ~65 % (30 of 46 at Alchemy 1-11), a failure lost both Mystic Fruit. One recipe only. Owner: keep ours. **Changed on 2026-12-25** with more samples: flat 60 %,
   see "The owner's decisions of 2026-12-25" below.
6. **Sailors 20 -> 150 a recruit, treatment 10 -> 75 at the docks.** BBO charged 300 a sailor (Docker, 10 hires) and 150 to
   treat an injured one (1,950 for 13). Owner: half of BBO. `ShipRules.SailorPrice` 150; `WoundedSailorCost` stays half a
   recruit at the docks (75) and a quarter at a tavern (37), so the tavern stays cheaper in proportion. Starter check: quest
   751 "Prepare for Sailing" asks for 50 sailors aboard (7,500 silver now, was 1,000); steps 740-750 pay 23,000 silver before
   it, plus the 1,000 start money, so a new captain can afford it. No quest grants sailors; 751 is the only one that wants
   them. Bots hire through the same shipyard option and pay the same price. Confidence: high (prices), owner-set ratio.

## Other observations (not implemented)

- Shop sell-back of used tools and loot is tiny in BBO: a 600-silver Inferior Pickaxe or Axe sold for 3, Turtle Shell 3,
  Spine 2 (`merchant_ledger`). We pay 50% of the base price. This was not compared item by item.
- Shipyard Boss: provisions 2 to buy at the Docker and 1 to sell back (340 for 340), cannon balls 3 / 1, Ship Armour 1,300,
  Low-level Repair Kit 500, Low-level Medic Kit 300, Grappling Hook 50, Forging Buckshot Cannon 200. Armour repair cost
  2-78 silver and cut the maximum durability by 2 per repair. These were not compared with our shop tables in this pass.
- Item moves: 214 transfers between the personal bag, the ship hold and the warehouse (`transfers`). All succeeded except
  "This scene allows no cabin operation" (2, at sea in a battle scene). Merging a stack into a matching hold stack, and
  splitting a stack into an empty warehouse slot, both worked. No rule gap was found against ours.
- Trade-good offers per city (`trade_prices`): Beirut's trader sells Tomato (24) for quest 72405. This is a
  quest-goods question for the city-life domain.

## Open questions

- Fishing and higher grades: the research character did not fish, and gathered only grades 1-3 in two suburbs. Whether the 80% floor holds for
  grades 4+ and fishing is unknown, so fishing keeps the old formula.
- Whether BBO's chance depends on the grade: failures carry no item, so per-grade rates cannot be split. The success mix
  suggests grade 2 felling succeeds less often than grade 1, but the sample is small.
- The BBO timer for foundry and sewing (no successful sample). Ship-building was answered by the checkpoint of 2026-12-25.

## Checkpoint 20261225T0655Z

New data: the first character's sessions 255-805 (the previous checkpoint ended at 254) and, for the first time, the second
character's own log (221 sessions, 22-25 December 2026, gathering and processing in Athens and Seville). Nothing in the game
was changed with this section. Tables: `data/game/research-070/bbo/bbo_*_1225.csv`; ledger rows in `docs/values/world.csv`
and `code-constants.csv`.

### Correction: gathering success does rise with skill

Row 1 of "Changed in Reborn" says there is no clear rise with skill. That came from 1,085 strokes at levels 1-17. The second
character's strokes (success / failed, level-restricted strokes left out) show a rise on grades 1-3 and a lower rate on grade 4:

| Skill level, Athens Suburb | Timber-felling | Mining |
|---|---|---|
| 1-7 | 26 / 9 (74%) | 35 / 9 (80%) |
| 8-12 | 133 / 38 (78%) | 130 / 28 (82%) |
| 13-16 | 233 / 58 (80%) | 237 / 80 (75%) |
| 17-20 | 491 / 104 (83%) | 498 / 92 (84%) |
| 21-25 | 862 / 141 (86%) | 776 / 114 (87%) |
| 33-36 | 1,854 / 97 (95%) | - |

| Place, grades taken | Result |
|---|---|
| Seville timber, grade 4 only, Timber-felling 25-33 | 984 / 446 (69%), no clear rise in that range |
| Seville ore, grades 3-4, Mining 25-32 | 1,014 / 376 (73%) |
| Las Palmas timber, grades 3-4, first character, Timber-felling 19-21 | 110 / 46 (70%) |

Ours: never below 80%, up to 95%. We are therefore more generous on grade 4, and that stays (gathering must not get slower).
Confidence: high.

### Ore grades were one step off in Reborn (fixed 2026-12-25)

| Ore | Our grade before | 2008 list (Almanac 1.09) | BBO |
|---|---|---|---|
| Impure Mineral (IDName00004591) | 1 | 1 | 1 |
| Ore (IDName00004592) | 2 | not listed | never found |
| Iron Ore (IDName00004593) | 3 | 2 | 2 |
| Impure Copper Ore (IDName00004594) | 4 | 3 | 3 |
| Brass Ore (IDName00004595) | 5 | 4 | 4 |
| Copper Ore up to Black Gold Ore (IDName00004596-4601) | 6-11 | 5-10 | not reached |

- BBO's ore finds by item in the new data: Athens gave Impure Mineral, Iron Ore and Impure Copper Ore (1,676 finds by the
  second character), Seville Impure Copper and Brass Ore (1,014). The generic Ore appeared in none.
- Cause: `OreNames` in `tools/OpenVCO.ContentGen/Generator.Gameplay.cs` counts the generic name as the second grade. The
  generic Log (IDName00004603) was left out of the timber list correctly.
- Effect: our grade-2 finds are an ore no recipe names. Iron Ore needs Ore Study 3 (Mining 13) where Study 2 (Mining 7)
  should do, although Pure Iron is a Mining 11 recipe. Impure Copper Ore is missing from Athens. The scene's grade bands
  themselves (Athens 1-3, Seville ore 3-5) are right.
- Confidence: high (a period source and BBO agree). The 0.70 client agrees too: the Basra quest 84701 asks for level 6 ore and
  means Impure Silver Ore, and the Seville bronze quest wants Ore Study 3 for Impure Copper Ore.
- Fixed on 2026-12-25: see "What was changed" below.

### Trader stock and prices

25 traders' shelves were read. The goods match ours in 22 cities.

- **Beirut and Genoa:** BBO sells Tomato and Jewelry in Beirut and Jewelry in Genoa. The merchants cross-reference calls these
  BBO additions. That is wrong: our own 2007 list (`data/game/fan/gamefaqs-vken85.json`) has them, under other spellings
  (Tomatoes, Jewellery). The same list has Marijuana in Malacca and Kimchi in Seoul, also misspelled and also missing in
  ours. BBO's Malacca and Seoul were not visited in this data; the older survey saw both goods there. Fixed 2026-12-25.
- **Aden Coffee:** ours 421, as in the 2007 list. The same list says 128 for the other two ports, and BBO's Aden shelf shows
  128 (one reading). 421 is also the Cabinet price, so the list probably has a slip. Fixed 2026-12-25: 128.
- **Amsterdam and Stockholm:** BBO's Stockholm again has our Amsterdam list. Decided 2026-12-17: ours stays.
- **Shelf prices:** BBO still shows the 2007 price in 85 of the 97 city-good pairs that have one. Exceptions: Ironware 280 (ours 139), Beef 122
  (162), Saffron 160 (170), Fruit Jam 112 (122) and small ones. Nineteen of our prices are guesses from the grade. Beside
  them BBO shows:

| Good | Ours (guess) | BBO shelf | Good | Ours (guess) | BBO shelf |
|---|---|---|---|---|---|
| Pendant Lamp | 194 | 416 | Bear's Gallbladder | 300 | 302 |
| Western Medical Liquor | 198 | 246 | Ivory Carving | 300 | 491 |
| Marijuana | 198 | 248 | Antler Decoration | 300 | 490 |
| Velvet | 198 | 211 | Sculpture | 300 | 566 |
| Hide | 198 | 247 | Pure White Lotus | 345 | 277 |
| Tobacco | 198 | 141 | Sword Ornaments | 345 | 514 |
| Snake Gall | 198 | 248 | Amber | 345 | 791 |
| Ginseng | 300 | 226 | Goldware | 390 | 610 |
| Tulip | 300 | 340 | Pilose Antler | 300 | 377 |
| Bronzeware | 300 | 377 | | | |

- **Access:** Purchasing rank N opens goods of grade N, with no exception in 1,284 shelf readings (1,096 quoted, 188 locked; ranks 1-6). Same as ours.
- **Discount:** about 10% off from Eloquence 6 / 16 / 26 for grades 1 / 2 / 3. Grade 4 still had none at 34. This fits our
  rule (10 x grade - 4).
- **Sale price away from the producer:** 46 city-good pairs, BBO mean 2.18 times the shelf price (median 1.85), our formula
  2.54 (2.38). Distance explains only part of it (correlation 0.6). Below 200 map units we pay more than BBO; at 200-260
  the two agree (2.58 and 2.65).
- **Sale price in a producing city:** 46 pairs, median 36% of the shelf price. Ours 50%, the owner's choice of 2026-12-21. The same
  good in the same city was seen at about 37% and about 67% at different times.
- **No price drop from selling:** Wool in Alexander stayed 423 through lots of 1, 20, 20 and 10; Istanbul Wool 372 through 1, 20,
  20 and 20. Ours falls 0.2% a unit, at most 40% (our estimate).
- **Sale XP:** 41 sales (`bbo_sale_rewards_1225.csv`). Eloquence XP follows the sale value of the good, not the profit; profession
  XP is half of it and ship Structure XP 80%. Ours pays by profit. Three sales, all worth 5,800 silver or more, also gave
  popularity and cards; sales up to 8,694 gave neither, so value alone does not decide it.

### Crafting

| Craft | BBO success | Ours |
|---|---|---|
| Low-level Healing Potion (level 1) | 47 of 77 (61%), Alchemy 1-13; 17 of 31 at 11-13 | 60% at level 1, 95% from level 5; flat 60% since 2026-12-25 |
| Low-level Antidote (level 12) | 7 of 17 (41%), Alchemy 12-15 | 60-90%; flat 60% since 2026-12-25 |
| Fire Swordfish Figurehead (level 1) | 12 of 20 (60%), Ship-building 1-16 | 60% at level 1, 95% from level 5; flat 60% since 2026-12-25 |
| Timber and metal, grades 1-4 | about 2,515 crafts, no failure | never fails |

- No rise with skill is visible in BBO. The owner kept our rising chance on 2026-12-21, when only one potion had been measured, and took BBO's flat rate on 2026-12-25.
- A failed craft gave the same XP as a success. Ours gives a quarter.
- Ship-building uses the same timer table as alchemy and processing (10 / 5 / 3 / 2 / 2 / 1 seconds at skill 1 to 6). Ours kept the
  recipe time there until 2026-12-25 and now uses the table. This answers the open question for ship-building; foundry and sewing still have no sample.
- Skill level and material count agree with ours for all 28 products whose recipe was opened.
- Processing XP is 1,584 / 3,562 / 5,708 / 7,858 for grades 1-4, exactly twice ours.

### Other gathering numbers

| What | BBO | Ours |
|---|---|---|
| Time per stroke | 12.37 s | 12.0 s |
| SP per stroke | 4 (9,275 of 9,939; the rest show 3 because of a regeneration tick) | 4 |
| Tool wear | 1 per stroke (2,810 readings, durability 250) | 1 |
| Grade draw | about 64 / 26 / 10 (from the level-restricted share, 36.4% and 10.3%, about 2,500 strokes each) | 60 / 30 / 10 |
| XP per success, grades 1-4 | 1,584 / 3,712 / 6,348 / 9,508 | half of it |
| Study rank 4 | 67,700 silver (2 purchases) | 67,700 (our curve, now confirmed) |
| Harvest | 112 harvests: 121 crops (mean 1.1), one seed back each | 1-2 crops (mean 1.5), kept |
| Spot exhausted | 11 notices in about 3,800 Seville strokes, none in Athens; what follows was not followed up | no such rule |
| Fishing | 7 catches off Seville (6 Cod, 1 provision), 5 SP a try; too few for a rate | - |

Profession XP per stroke was 5% of the skill XP for the second character and 10% for the first. The reason was not found.
Shops buy Timber and metal of grade 1 / 2 / 3 / 4 at 200 / 400 / 600 / 800 and Level 4 logs at 98.

### Items

`bbo_item_differences_1225.csv` lists 113 values that differ. A zero in the BBO record means "not sent" and is left out. Two groups
matter: crop articles that showed level 1 with us (fixed 2026-12-25: a crop shows its seed's level) while our own fields already treat them as higher (Rosemary and Catnip 2, Thymus
and Jute 3), and level needs on drawings that ours lack.

### What was changed on 2026-12-25 (branch econ-fixes-1225)

| Change | Before | Now | BBO | Earlier source |
|---|---|---|---|---|
| Grades of the nine ores after Impure Mineral | 3 to 11 | 2 to 10 | 2, 3 and 4 seen | 2 to 10 (Almanac 1.09, 2008) |
| Generic Ore (IDName00004592) | grade 2 in every low mine | no mine gives it; held stacks still sell and still replace Impure Mineral in a recipe | never found | not in the 2008 list |
| Beirut: Tomato, Jewelry; Genoa: Jewelry; Malacca: Marijuana; Seoul: Kimchi | missing | sold at 26, 256, 256, 198 and 142 | sold | in the 2007 list, spelled differently; no price for Marijuana (248 since the owner's decision below) |
| Coffee at Aden | 421 | 128 | 128 | 421 at Aden, 128 at Cape Town and Luanda |
| Kimchi base price | 167 (guess) | 142 | not read | 142 |
| Compose timer of ship-building | recipe time | timer table, never slower than the recipe time | the table | unknown |
| Level shown on 14 crops | 1 | level of the seed | same for the 7 crops seen | - |

- **Ore finds an hour** are the same everywhere: only the kind changes. Full list for all 42 mines:
  `data/game/research-070/bbo/econ-1225-ore-per-hour.csv` (300 strokes an hour, 60 / 30 / 10 draw, our success rule). At
  Athens with Mining 13: Impure Mineral 171, then 72 of grade 2 (was Ore, now Iron Ore) and 12 of grade 3 (was Iron Ore, now
  Impure Copper Ore) and 12 Normal Cold Iron as before. The Hurricane mine had three finds at two grades and now has two at
  one: Black Gold Ore 120 an hour from Ore Study 10; before, Violet Gold Ore 80, and Black Gold Ore only with Metal Mine Knowledge.
- **Nobody loses an ore.** Every kind needs one Study rank (6 Mining levels) less than before. The place can differ: Impure Copper
  Ore is no longer in Lisbon, Las Palmas and Reykjavik, but is now in Athens and in the 2-4 and 3-5 mines.
- **Prices of ore** are a third of the metal of the same grade, so they moved with the grade: Iron Ore 46 to 33, Silver Ore
  160 to 100, Gold Ore 126 to 160. Ore of grade N is worth what it was; a held stack of a named ore can be worth less (Gold Ore more).
- **First Pure Iron.** The second rebuild takes 10 Pure Iron, that is 30 Iron Ore. Mining only in Athens from level 1, a player has
  them and the needed Mining 11 after about 1.0 hour of strokes, against 4.3 hours before (calculated, SP rests not counted). The
  first rebuild takes Pig Iron and is not affected.
- **Quests.** The Seville bronze quest asks for Mining 21 instead of 31, and four labour quests ask for one grade less. Rewards are
  unchanged. Labour task 83501 keeps its level 61 gate, because it pays like the level 61 tasks.
- **Aden coffee and money.** At 128 it earns 1.9 times its price in Mogadishu and 3.1 times in Muscat, exactly like Aden's Olive,
  Cinnamon and Tobacco. A producing port buys at half price, so buying and selling in place always loses. At 421 the three nearest
  ports (up to 303 map units) paid less than it cost.

### The owner's decisions of 2026-12-25 (branch econ-balance-1225)

**Potions and ship parts succeed at a flat 60% at every skill level** (113 recipes: 15 potions, 98 ship parts). Before, they started at
60% and gained 10% a level up to 95%, a rule from a player's guide written after 2010.

- Secondary Healing Potion started at 70%, a leftover of our first guess. It is a potion, so it is 60% too.
- **Unchanged:** Foundry and Sewing (no sample), the three ship chests (our own articles, not in BBO), the stunts (+1% a level, at most
  +10%), the craft's Knowledge (+5%), what a failure costs (half the materials of a potion, all of a ship part) and its XP (a quarter).
- **Cost.** At the recipe's own level nothing changes. Five or more levels above it a finished potion takes about 30% more material than
  before and a finished ship part about 58% more. XP per attempt falls from 96% to 70% of a success.
- **Quests.** 66 tasks ask for such an article. The largest are 200 High-level Incitantia (81204: about 333 attempts instead of 211,
  materials 387,000 silver, pay 5,000,000) and 200 Secondary Healing Potion (83501: the same attempts, 1,067,000, pay 8,000,000).
  Every task that paid more than its materials cost still does.
- **Craft orders** pay half an article's base price and were never a business for bought materials: 39 of the 113 paid less than
  their materials cost before, 41 do now (new: the Fire and Wind Sea Horse Figurehead). The craft XP they give is unchanged.

**Nineteen trade goods cost what BBO's traders ask.** No 2007 list prices them; ours were guesses from the grade. The goods with a 2007
price keep it. Old and new price of each: `docs/values/world.csv`. 16 went up (Amber 345 to 791, Pendant Lamp 194 to 416, Sculpture 300
to 566, Goldware 390 to 610) and 3 went down (Tobacco 198 to 141, Ginseng 300 to 226, Pure White Lotus 345 to 277).

Trade income was calculated before the change for round trips between any two ports of one map up to 700 units apart: a merchant ship of the
tier, the skills it asks for (Purchasing opens the grades), its hold filled 70% or to the brim (slower), prices rising and falling with
every unit, 5 minutes in each port, the 10% purchase discount where Eloquence is high enough, tax, no amity and no fashion. Silver an hour:

| Merchant ship | Best round trip | Before | After | Mean of the 20 best, before | After |
|---|---|---|---|---|---|
| Tier 1 | Mogadishu - Suez | 7,814 | 7,814 | 7,233 | 7,233 |
| Tier 3 | London - Reykjavik | 89,770 | 90,567 (+1%) | 85,625 | 85,906 |
| Tier 5 | Edo - Quanzhou | 190,046 | 190,046 | 172,090 | 159,241 (-7%) |
| Tier 7 | Edo - Quanzhou | 263,860 | 263,860 | 242,107 | 221,506 (-9%) |

- With 3 or 8 minutes in port, and with Purchasing and Eloquence far above the ship, the best trip changes by 1% at most. With amity 10
  and each good in fashion in turn, the mean moves by -1.1% to +0.6%.
- On the western map alone the best trip of tier 5 falls by 12% (170,691 to 150,927), because Ginseng and Pure White Lotus are cheaper.
- Neighbouring ports (up to 150 units): unchanged with a ship's own skills. With grade 11 Purchasing the best one rises from 93,558 to
  104,005 at tier 5 (Bordeaux - London), half of what the best trip gives.
- **No money loop.** A port that makes a good buys it at half price, so selling any of the 19 in a port that makes it brings at most 74% of
  what it cost, with every discount. Two older goods, not touched here, can be sold at a small gain between two ports that both make them,
  with amity 10 and the full Eloquence bonus on both sides: Ironware (22%) and Spices (2%).
- **Side effects.** Planters get 25% less for Ginseng and 20% less for Pure White Lotus, and 13% more for Tulip. Hide, Snake Gall and Pilose
  Antler from animals are worth about 25% more (47 to 77 silver of base price apiece). Merchant tasks that ask for these goods still pay at least 9 times
  what the goods cost. The owner keeps the lower prices of Ginseng and Pure White Lotus (2026-12-25).

**Kimono costs 256** in Edo and Nagasaki, the price of the 2007 list, which spells it "Kimino". Ours was 194, a guess. BBO sells it at
both docks, but its price was not recorded. Calculated the same way, no best trip of tier 1, 3, 5 or 7 changes, neither does the mean of the 20
best, and no money loop appears. Nagasaki itself gains: Kimono to Tourane is now its best cargo, and its best round trip rises by about 8%
(5 minutes in port: tier 3 from 72,492 to 78,470 silver an hour, tier 5 from 126,284 to 136,625, tier 7 from 174,591 to 189,566). That is 87%,
72% and 72% of the best trip of the same ship elsewhere.

### Shops other than traders

53 shops in 31 city and port scenes were read, 49 of them with a counterpart of ours in the same scene (pet merchants left out).
Tables: `econ-1225-shop-shelves.csv` and `econ-1225-shop-prices.csv` in `data/game/research-070/bbo/`.

- **Smiths and alchemists:** nearly everything on our shelves is on BBO's too. BBO adds articles we know but do not sell there: moulds
  1 to 10, Level 1 to 7 Timber in some cities, and nine small articles (Telescope, Pilot, Guerrilla and so on).
- **London and Dakar weapon stores** have 9 and 8 articles with us and 71 and 69 with BBO. Ours lack the tools, metal and timber.
- **Algiers tailor:** BBO sells cloth of grade 1 to 6 there, ours moulds instead.
- **Shipyards:** BBO has one list everywhere (balls, nets, kits, mines, and cannons up to 50,000). Ours sells the plain cannon, balls,
  ram, hook, armour and medic kits. Ours stays: the 0.70 list wins.
- **Prices:** of the 194 articles in both games 129 cost the same. The rest: tools 600 (ours 80 or 15), cloth 2,000 to 14,000 (12 to
  220), moulds 2,500 to 1,280,000 (100 to 460), all drawings and recipes 10 (ours 100 to 877,500), medicine cabinets 2,500 / 10,000 /
  50,000 (100 / 400 / 900), Paint 80,000 (20,000).

### Wild plants and places of ore and trees

Tables: `econ-1225-wild-plants.csv` and `econ-1225-node-objects.csv`. The second character's record holds no plant or ore positions.

- **Wild plants:** the kinds agree in Athens, Istanbul, Beirut and Lemnos (28 spots). **Madagascar** has Cotton, Kendyr and Reishi in BBO
  (31 spots seen); ours has no wild plant there.
- **Ore:** the worked heaps at Athens and Istanbul lie within 25 of ours. Seville's is 139 away from ours.
- **Trees:** Seville's worked tree is ours to the metre. Athens is 66, Istanbul 99 and Las Palmas 182 away from ours. In Las Palmas BBO
  fells near where we mine, and mines near where we fell. Ours there are estimates ("on a walk patch"), so BBO's would be better.
- **Madagascar Cave:** BBO has 9 ore stacks inside; ours has none.

### Not covered

Warehouse prices and sizes were not compared. Fishing success, foundry and sewing success, and gathering above grade 4 have no
usable sample.

## Checkpoint 20261229T0550Z

Source: the finished copy `research-20261229T0550Z.sqlite` of the first research log (the second log holds next to nothing about
merchants). Tables: `data/game/research-070/bbo/bbo_*_1229.csv`, written by `tools/research/bbo_econ_1229.py`. Nothing in the game was
changed with this section. Trade goods have their own tables (1225).

| Matter | BBO | Samples | Ours |
|---|---|---|---|
| Merchants' prices | one price for an article in every city; only Provision and trade goods vary | 217 articles, 24,245 readings, 394 bought | 117 the same. The other 100: tools, drawings, metal, timber, cloth and moulds as in the 1225 section; new: the "Long Blade", "Giant Sword", "Long Spear", "Rifle" and "Axe" lines of levels 1, 2, 5 and 6 cost 13-54 % of ours |
| What merchants pay | a tenth of their own price (51 of the 56 articles seen on both sides; the others cost 10 or less) | 160 articles, 16,985 offers, 200 sold | half the price (`Economy.SellBackPercent`, decided 2026-12-21 from trade goods) |
| Worn pieces | paid by the share of durability left | 1,560 of 1,560 offers of 21 articles within 1 silver, down to a nearly worn-out piece | the full half |
| Repair, silver | 20 % of the new price x points missing / maximum, rounded down | 327 of 327 repairs of 5 pieces of ship armour exact | 2 a point, at most 50 % of a new set for ship armour |
| Repair, loss | the maximum falls by 15 % of the points mended, rounded down | 327 of 327 exact | at most 5 % |
| Tool wear | 1 point a stroke | 2,810 strokes (pickaxe 1,409, axe 1,393, net 5, hoe 3) | the same |

**Success of making things** (`bbo_craft_success_1229.csv`, by skill level):

| Article | Made | Failed | Skill |
|---|---|---|---|
| Metal grades 1-3 | 298 | 0 | 4-21 |
| Timber grades 1-3 | 234 | 0 | 4-21 |
| Low-level Healing Potion | 47 | 30 | 1-13 |
| Low-level Antidote | 12 | 17 | 12-18 |
| Fire Swordfish Figurehead | 12 | 8 | 1-16 |

No growth of the chance with the skill can be read from these: 13-30 pieces over a dozen levels are too few. Foundry and sewing still
have no sample (two attempts, no result seen).
