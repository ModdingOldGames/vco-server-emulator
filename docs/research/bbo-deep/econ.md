# BBO deep research: economy, crafting and gathering

The tester's BBO field log (BBO-DeepResearch), compared with Reborn. **The findings cover data up to checkpoint
20261221T1420Z** (the frozen copy `checkpoints/research-20261221T1420Z.sqlite`, BBO-DeepResearch commit 1aecf4a). Table
names below are tables of that database. BBO is a later version of 0.70. Where BBO's numbers are inflated (rewards, XP,
trade income), Reborn keeps its 0.70 values. Where BBO shows a mechanic or a rate, Reborn now matches it, except that
gathering never becomes slower than it was (owner rule).

Confidence: **high** = hundreds of observations, one clear pattern; **medium** = tens; **low** = a handful or one character
and one place (all gathering is Athens Suburb 1024999 and Istanbul Suburb 1026999, grades 1-3, one character).

## Changed in Reborn

| # | Finding | Evidence | Old value | New value | Confidence |
|---|---|---|---|---|---|
| 1 | Felling and mining succeed about 80% of the time on a grade the worker may take, at every level from 1 to 17, with no clear rise with skill. | `gathering`, outcome `success` vs `failed` (level-restricted strokes excluded): levels 1-7: 64 of 76 (84%); 8-14: 461 of 610 (76%); 15-17: 328 of 399 (82%); 853 of 1,085 in all (79%). Felling and mining agree within 5 points. | 60% at the grade's first skill level, +4% a level, at most 95% | the same formula with a floor of 80% (`GatheringRules.MinChancePercent`). It is never lower than before. 95% stays the cap, because Reborn already exceeds BBO's ~80% at high skill and the rule forbids slowing gathering. | high |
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

## Needs owner decision

1. **Gathering SP cost 4 vs our 2.** BBO debits 4 SP per stroke (`gathering.cost`, mean 3.9 because a regeneration tick
   sometimes lands in the same update; n=1,200). Standing SP regeneration was 1 point per ~5 s (`sp_recovery_ticks`), so
   BBO gatherers run dry and must sit down, at net -1.5 SP a stroke. With 4 SP, Reborn gatherers would rest twice as often:
   fewer strokes per hour. That breaks "never slower", so it is unchanged.
2. **Trade sale premiums.** BBO traders pay 1.3x to 4.3x a good's price away from its producers: Banana Athens 24 ->
   Tripoli 111, Lobster Seville 125 -> London 467, Watch Lisbon 247 -> Athens 774, Marble -> Istanbul 664 (`trade_prices`
   sell side, 31 pairs). Reborn's distance premium stops at +10..28% on those routes (at most +120%). Matching BBO
   would roughly double or triple trade profit per voyage, which is gold inflation and against the slow journey. The selling
   back to producers at BBO was 30-66% of the local price (one-unit quotes, Eloquence low) vs our 80%. A cut to ~60% would
   be a BBO match and a gold sink. Both are unchanged.
3. **Stunt (special skill) prices 200 / 2,700 / 20,200** for ranks 1 / 2 / 3 (Ore Study, Lumber Study, Purchasing, Botany
   Study, Optimizing and Refining...; 33 purchases in `training_changes`). That is 200 + 2,500 (N-1)^3. Ours: 300 x N
   (300 / 600 / 900). The BBO curve is a large silver sink from rank 3, and a big balance change. Unchanged.
4. **Advanced lessons 2,000** (Alchemy, Foundry, Sewing, Ship-building, Medicine at the BBO tutor) vs our flat 1,000.
   This is a small sink. Unchanged.
5. **Alchemy success is flat at ~65%.** BBO's Low-level Healing Potion succeeded 30 of 46 times at Alchemy 1-11, with no
   rise (8 of 13 at level 10). A failure spent both Mystic Fruit, 5 SP, 1 vessel wear and still gave XP. Ours: 60% +10% a
   level up to 95%, and a failure loses half the materials. It is one recipe, so the sample is too narrow to re-rate all
   alchemy. Unchanged. Also, the first five BBO requests were refused until the WORK_MAKE_LJS knowledge was learned.
6. **Hire and treatment prices.** BBO charged 300 a sailor (Docker, 10 hires) and 150 to treat an injured sailor (1,950 for
   13). Our `SailorPrice` is 20. BBO is 15x: inflated or a deliberate sink. Owner call.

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

- Fishing and higher grades: the tester did not fish, and gathered only grades 1-3 in two suburbs. Whether the 80% floor holds for
  grades 4+ and fishing is unknown, so fishing keeps the old formula.
- Whether BBO's chance depends on the grade: failures carry no item, so per-grade rates cannot be split. The success mix
  suggests grade 2 felling succeeds less often than grade 1, but the sample is small.
- The BBO timer for foundry, sewing and ship building (no successful sample: `craft_rates` has refusals only).
