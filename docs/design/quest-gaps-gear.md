# OpenVCO equipment gap analysis (part 2)

Date 2026-12-22. Read-only analysis of `the server repository` data. Companion CSV: `gear-gaps.csv` (same folder; one row per band x type/slot, 180 rows, plus a 10th column `recommended_new_item`).

## Method

* **Item stats**: `data/game/itemprops.json` (hand-made, wins) + `data/game/generated/items.json` ItemProps for missing keys, then `ItemPropsResearch` overrides (same order as `ItemCatalog.ReadAll`). English names from `generated/strings.json`.
* **Equipment**: GoodsType Sword (73), Falchion (76), Axe (74), Gun (73), Clothes (236), Hat (137), Badge (30), Necklace (33), Ring (29). No other wearable slot exists (Telescope is a ship item).
* **Requirement** = NeedSkillLevel (or NeedAnySkillLevel). **Effective level** = max(requirement, the lowest gate of its realistic sources: quest MinLevel, instance MinLevel), so e.g. a req-0 "Purified" ring from a ML91 quest counts as a Lv 91 item, and Dark Gold Badge (req 93) from quest 880 (ML 120) counts as Lv 120.
* **Obtainable** mirrors `src/VoyageCentury.Core/Data/QuestCompletability.cs` in JS: starter kit, NPC shops (not npc-hidden.csv, not event NPCs, cash-shop keys removed per no-cash-shop.json) incl. `RecipeBook.PlaceDrawings` (drawings put on the shop page of their family; a drawing obtainable nowhere is un-gated), gathering nodes, wild seeds + planting (Crops070), land monster loot (`Gameplay.LootFor`: own table / model / tier), treasure digs, crafting fixpoint, quest rewards (fixpoint over prerequisites and needed articles). **Excluded**: quest-hidden.csv and the retired list of the brief (608-612, 872-875, 1500, 72, 778-780, the 16 Level quests). **Added beyond the server check** (they are real in play): sea loot tables (seacombat.json Loot) and the sea drawing drops (recipes.json DrawingDrops, mostly 2 % a sinking) that gate the command weapons. Event-window quests (`Event` MM-DD..MM-DD) are listed but **not** counted as realistic.
* Result: 619 of 761 equipment articles obtainable; 1,431 quests completable in the model.
* **Curves**: weapons = docs/gear-progression.md section 3 (plain - best variant per 10-level tier; command 96-100). Outfits/hats: that doc gives only Ares numbers, so the curve is the 0.70 ladder of the same armour line (plain shop article - best non-quest variant, i.e. the command "Infantry/Navy" uniforms and caps) at the band start (+4 levels so the 5/15/25 uniforms count). Jewellery: no shop ladder exists; curve = the BBO quest jewellery row of section 4 (3: 5/7/224 ... 93-95: 28/38/1012), interpolated. Jewellery score = AT + DF + HP/25.
* **Flags**: NO_ITEM; NO_UPGRADE = no new obtainable item (by effective level) in this band or the previous one; NO_NEW_IN_BAND (mild, info); BELOW_CURVE = best < 0.8 x curve at band start; OVER_CURVE = best > 1.15 x curve at band end; ABOVE_0.70_CONTENT = band 101-120 (0.70 equipment stops at req 100).

## Vocation -> weapon / armour line (docs/guides/professions.md, docs/research-vocation-070.md section 6)

| Vocation | Favoured skills | Weapons | Outfit/hat line (NeedSkill) |
|---|---|---|---|
| Royal Military Officer | Sea Battle, Sword | Sword (SKILL_SWORD) | SKILL_SEABATTLE ("Captain's Garment and Hat") |
| Imperial Guardian | Falchion, Axe, Sword | Falchion, Axe, Sword | SKILL_HAND (cavalry / plate armour, Infantry uniforms) |
| Caribbean Pirate | Falchion, Axe | Falchion, Axe | SKILL_NAVIGATE ("Ship Captain's Uniform") |
| Treasure Hunter | Shooting, Voyage | Gun (SKILL_SHOT) | SKILL_NAVIGATE (hide armour) |
| Armed Businessman | Shooting, Eloquence, Medicine, Mining/Timber/Fishing/Planting | Gun | SKILL_SPEECHCRAFT (gowns, gem armour) + Laborer uniforms (any gathering skill, +load) |

All 0.70 jewellery (Badge/Necklace/Ring) asks **SKILL_HAND** (bare-hand), whatever the vocation. Wearing gear does not check the vocation itself, only the skill.

## Gap list, ranked by severity

1. **CRITICAL - overpowered no-level jewellery from the Points Exchanger (NPC 28173, Athens 1024002), quests 437-474.** 23 pieces are bought with *Evidence of Hunt* (DJ002263), which drops 25 % from **any land monster** while the step is open (crabs included). 14 of them have **no requirement at all** (req 0, no quest MinLevel): e.g. Fighting Amulet AT 50 / DF 20 / HP 600 for 700 tokens (~2,800 kills of anything), Magical Defense Signet AT 35 / DF 60 / HP 850, Exploring Finger Ring AT 32 for only 50 tokens (~200 crab kills). That is a Lv 31-41 weapon's attack in a jewellery slot at Lv 1-5, and 3-6x the BBO quest jewellery curve. They also fill every jewellery band, hiding all other jewellery gaps (the tables below are computed *without* them). Fix: retire 437-474 like 608-612, or give each piece a NeedSkillLevel and a quest MinLevel from the curve (the Lv 95 / 115 "Thorned / Defensive / Cursed" pieces already have one, but their ML is 0). Full list in the appendix.
2. **HIGH - levels 101-120: no new weapon, outfit or hat for any type or line.** 0.70 gear stops at req 91-95 (eff. 95-100 for the ML100 quest hats). The best a Lv 120 player can hold: Sword Admiral Command Sword AT 230 (r91), Falchion Admiral Command Falchion AT 255 (r91, Foundry 91 + sea-captain drawing), Axe Longinus Spear AT 287 (r95, treasure), Gun Admiral Gun AT 315 (r91); outfits r95 quest Superior (DF 199-265), hats r95 quest Superior (DF 46-57). Jewellery has some 101-120 content only through the Hurricane Island instance (Rwan's amulet / Lens's eye / Inhumanity ring r110) and quest 880 (ML120). 20 levels with no upgrade for the most invested players.
3. **SOLVED - the Lv 96-100 "Dragon" command set can be had (40 articles).** Since the quest chain "The Order of the Dragon" (990601-990607, Istanbul, 96-100) all 40 are crafted from five quest patterns (OVR201-205), without "Refined" inputs; see `quest-gaps.md`, section 8. The state before that: the 20 Dragon armours/helmets (`IDName_XZB001081-1100`) have **no recipe and no source**: in 0.70 they came from the skill-total giveaways 608-612 ("Get your Flaming Dragon Suit" ... "Black Dragon Suit"), now retired (and their RewardItems were already empty). The 20 Dragon weapons (`IDName_XZB000011-015, 026-030, 041-045, 056-060`) have Foundry-100 recipes, but each needs a **"Refined ..." weapon** (Refined Pliable Spirit Sword, Refined Hacking falchion, Refined Poleax, Refined Smoothbore ...) that has no recipe or source (19 "Refined" weapons/helmets are unobtainable; the refining process is not implemented). So the doc's 96-100 command tier (AT 250-425) does not exist in play.
4. **HIGH - jewellery ladder holes (without the Points Exchanger).** No jewellery is sold or crafted anywhere; every piece is a quest/instance reward.
   * **Ring 21-60**: best stays Bronze Ring (r13, 6/8/202). The only Lv 43 rings, Gold Ring (Ordinary) `EspRes001005` and Green Diamond Ring (Ordinary) `EspRes001018`, came **only** from retired quest 835. Ring 81-100: stuck at Dark Ring (r63, eff. 70, quest 859). Glazed / Crystal / Dark Gold / Silk / Ruby Rings (r73-93) exist in itemprops but have no source.
   * **Badge 41-100**: stuck at Tungsten Steel Badge (r33, 15/19/388) until the Hurricane Island Rwan's amulet (r110). Glazed Badge (Superior) `EspRes001086` and Ruby Amulet (Superior) `EspRes001099` (r73) came **only** from retired quest 865. Dark Badge / Crystal Badge / Yellow Diamond / Glazed / Silk Amulets (r63-93) have no source. Dark Gold Badge (r93) is gated behind quest 880 at ML **120**.
   * **Necklace 71-90**: stuck at Dark Necklace (r63, quest 870); Glazed / Crystal / Ruby necklaces (r73-83) have no source; Dark Gold Necklace (r93) is again quest 880 ML 120.
5. **MEDIUM - quest weapons above the 0.70 best variant at Lv 31-50.** The "long" variants of the Merchant Guild / Rare Species prizes: Silver Long Blade (Ordinary) AT 55 at r31 (best 0.70 falchion 45, 1.22x), Tungsten Steel Long Blade AT 86 at r41 (70, 1.23x), Hunter's Long Spear AT 60 at r31 (gun 50, 1.20x), Repeating Long Spear AT 120 at r41 (gun 100, 1.20x). Quests 814 (ML31) and 827 (ML40), choice rewards. The Superior weapons Lv 61-81 sit at 1.05-1.11x (Purple/Dark/Glazed Sword 116/149/194 vs 105/135/175) - inside the doc's BBO taper, acceptable. Recommended caps: falchion 45/70, gun 50/100 at r31/r41.
6. **MEDIUM - quest armour above its line.** NAVIGATE quest outfits (Ship Captain's Uniform / Hide Armor lines, quests 810, 841, 847, 853, 864, 877) are 1.15-1.33x the NAVIGATE shop ladder (e.g. Falcon Ship Captain's Uniform DF 73 at r55 vs First Mate Uniform 55); HAND Superior armour 1.15x the Infantry uniforms (Heavy Cavalry DF 190 vs 165 at r75, Palmer Loricae 265 vs 230 at r95); SPEECHCRAFT Sapphire Armor DF 115 vs 100 (r55) and Silk Manteau 207 vs 180 (r95); SEABATTLE Iron-blooded Captain's Garment DF 109 vs 89 (r65) and Honored Captain's Hat DF 53 vs 46 (r95). They also add HP 244-630 and SP 95-304 that no shop article of the line carries. Not game-breaking (below the cross-line best of the same level in most cases), but new quest armour should be sized to the line's shop best, not to these.
7. **MEDIUM - jewellery "Pendant" line above the BBO curve.** Gold Pendant (r43) 17/23/465 vs 11/16/407; Purple Necklace (r53) 21/28/558; Dark Necklace (r63) 25/33/670 vs 16/22/586 (1.35-1.38x); Dark Gold Badge/Necklace (r93) 43/58/1157 vs 28/38/1012 (1.40x). Silver Pendant at r23 (10/14/323) is obtainable from quest 804 at **ML 0** (choice), Gold Pendant r43 from quest 830 at ML 20 (wearing still needs SKILL_HAND 23/43).
8. **LOW - Imperial Guardian's HAND armour line has no NPC-shop article at all** (54 obtainable HAND outfits/hats: 38 crafted Infantry uniforms/caps with Sewing, 16 quest pieces). Infantry Admiral Uniform/Cap (r91-95) are craftable (Level 10 Cloth from grown Ramie); Infantry Captain Uniform (r65) has **no recipe**, so HAND outfits 61-70 come only from quest 853/859-style rewards (Gold Knight Loricae r65). Other lines have 28-36 shop articles.
9. **LOW - band 31-40 quest outfits are event-only.** All r35 quest outfits (Cuirassier armor, Jade Gown, Golden Eye Ship Captain's Uniform, Dragon Lizard Hide Armor, Adventuring Captain's Garment) come only from quest 820 "Villagers' Panic" (event 12-15..01-15). Shop and craft articles cover the band, so it is a quest-reward gap, not a gear gap.
10. **LOW - Laborer uniform line (Armed Businessman gathering) ends at r51** (High-Level Laborer Uniform DF 55, load +150): nothing for gatherers Lv 61-120 (0.70 has no more).
11. **INFO - 0.70 "Refined" helmets/weapons, Punisher/Officer/Executer Suits, Timur Chain Mail, Royal Knight/Knight Templar/Ares Armor (plain) have no source.** Candidates if a band needs a filler from existing 0.70 articles (list per band in the CSV "cands" via the tables).

### Quest-only items that only came from the retired giveaways

| Item | Key | Slot | Req | Stats | Only from (retired) |
|---|---|---|---|---|---|
| Gold Ring (Ordinary) | `EspRes001005` | Ring | 43 | 14/19/349 | 835 Missing Terra Treasures:Discovery |
| Green Diamond Ring (Ordinary) | `EspRes001018` | Ring | 43 | 7/9/186 SP 60 | 835 |
| Glazed Badge (Superior) | `EspRes001086` | Badge | 73 | 30/40/804 | 865 Favorable Weather |
| Ruby Amulet (Superior) | `EspRes001099` | Badge | 73 | 14/20/0 SP 121 | 865 |
| Supporting Box of Imperial Navy | `DJ007118` | box (Task) | - | contents not modelled | 778/779/780 |
| Rewards for the Merchant's Alliance | `DJ007126` | box (Task) | - | contents not modelled | 781/782/783/790/791/796 |
| Rewards for the Guild | `DJ007127` | box (Task) | - | contents not modelled | 784/785/786/886 |
| Flame/Green/Golden/White/Black Dragon Armor + Helmet (20) | `IDName_XZB001081-1100` | Outfit/Hat | 96-100 | DF 280-465 / 70-130 | 608-612 by name (no RewardItems in data); now crafted from the patterns OVR201-205 (quests 990601-990607) |

Still obtainable elsewhere: Boatswain Uniform Drawing (72: shop + quest), Rare Gold (778-780: loot/instance/quests), Rewards for the Fleet (788/798: 3 other quests). 608-612, 872-875, 1500, 792, 876 had no item rewards.

## Recommended targets for new quest rewards (one per gap)

Rule: at or a little below (0.95x) the 0.70 best variant of the level; quest jewellery on the BBO quest row. 101-120 extrapolates to the 96/98 command values (the top of 0.70), not beyond.

| Gap | Band | Recommended new item |
|---|---|---|
| Sword (no upgrade above r95) | 101-110 | AT 237 (<= Lv96 command 250), HP <= 550 |
| Sword (no upgrade above r95) | 111-120 | AT 294 (<= Lv98 command 310), HP <= 650 |
| Falchion (no upgrade above r95) | 101-110 | AT 261 (<= Lv96 command 275), HP <= 550 |
| Falchion (no upgrade above r95) | 111-120 | AT 318 (<= Lv98 command 335), HP <= 650 |
| Axe (no upgrade above r95) | 101-110 | AT 280 (<= Lv96 command 295), HP <= 550 |
| Axe (no upgrade above r95) | 111-120 | AT 332 (<= Lv98 command 350), HP <= 650 |
| Gun (no upgrade above r95) | 101-110 | AT 308 (<= Lv96 command 325), HP <= 550 |
| Gun (no upgrade above r95) | 111-120 | AT 356 (<= Lv98 command 375), HP <= 650 |
| Outfit SEABATTLE | 101-110 | DF 230 (+8% over best r95 213; <= 0.95 x Lv96 dragon 280), HP <= 550 |
| Outfit SEABATTLE | 111-120 | DF 247 (+16% over best r95 213; <= 0.95 x Lv97 dragon 315), HP <= 650 |
| Outfit HAND | 101-110 | DF 266 (+8% over best r95 265; <= 0.95 x Lv96 dragon 280), HP <= 550 |
| Outfit HAND | 111-120 | DF 299 (+16% over best r95 265; <= 0.95 x Lv97 dragon 315), HP <= 650 |
| Outfit NAVIGATE | 101-110 | DF 215 (+8% over best r95 199; <= 0.95 x Lv96 dragon 280), HP <= 550 |
| Outfit NAVIGATE | 111-120 | DF 231 (+16% over best r95 199; <= 0.95 x Lv97 dragon 315), HP <= 650 |
| Outfit SPEECHCRAFT | 101-110 | DF 224 (+8% over best r95 207; <= 0.95 x Lv96 dragon 280), HP <= 550 |
| Outfit SPEECHCRAFT | 111-120 | DF 240 (+16% over best r95 207; <= 0.95 x Lv97 dragon 315), HP <= 650 |
| Hat SEABATTLE | 101-110 | DF 57 (+8% over best r95 53; <= 0.95 x Lv96 dragon 70), HP <= 550 |
| Hat SEABATTLE | 111-120 | DF 61 (+16% over best r95 53; <= 0.95 x Lv97 dragon 85), HP <= 650 |
| Hat HAND | 101-110 | DF 62 (+8% over best r95 57; <= 0.95 x Lv96 dragon 70), HP <= 550 |
| Hat HAND | 111-120 | DF 66 (+16% over best r95 57; <= 0.95 x Lv97 dragon 85), HP <= 650 |
| Hat NAVIGATE | 101-110 | DF 50 (+8% over best r95 46; <= 0.95 x Lv96 dragon 70), HP <= 550 |
| Hat NAVIGATE | 111-120 | DF 53 (+16% over best r95 46; <= 0.95 x Lv97 dragon 85), HP <= 650 |
| Hat SPEECHCRAFT | 101-110 | DF 50 (+8% over best r95 46; <= 0.95 x Lv96 dragon 70), HP <= 550 |
| Hat SPEECHCRAFT | 111-120 | DF 53 (+16% over best r95 46; <= 0.95 x Lv97 dragon 85), HP <= 650 |
| Ring | 41-50 | AT 11/DF 16/HP 407 (BBO quest jewellery Lv43); existing unsourced 0.70 pieces: Gold Ring(Ordinary) `EspRes001005` AT 14/DF 19/HP 349; Green Diamond Ring(Ordinary) `EspRes001018` AT 7/DF 9/HP 186 |
| Ring | 51-60 | AT 14/DF 19/HP 497 (BBO quest jewellery Lv53) |
| Ring | 81-90 | AT 23/DF 32/HP 844 (BBO quest jewellery Lv83); existing unsourced 0.70 pieces: Crystal Ring(Superior) `EspRes001009` AT 29/DF 39/HP 723; Glazed Ring(Superior) `EspRes001022` AT 14/DF 19/HP 386 |
| Ring | 91-100 | AT 28/DF 37/HP 997 (BBO quest jewellery Lv93); existing unsourced 0.70 pieces: Dark Gold Ring(Superior) `EspRes001010` AT 35/DF 46/HP 868; Silk Ring(Superior) `EspRes001023` AT 17/DF 23/HP 463 |
| Ring | 101-110 | AT 30/DF 40/HP 1050 (just over the Lv93-95 BBO row 28/38/1012; Rwan's amulet r110 is 40/50/1000); existing unsourced 0.70 pieces: Sea-Soul Ring(Superior) `EspRes001011` AT 42/DF 55/HP 1042; Diamond Ring(Superior) `EspRes001024` AT 20/DF 28/HP 556 |
| Ring | 111-120 | AT 32/DF 43/HP 1100; existing unsourced 0.70 pieces: Dictator's Ring(Superior) `EspRes001012` AT 50/DF 66/HP 1250; Polar Region(Superior) `EspRes001013` AT 60/DF 79/HP 1500; Purple Ring(Superior) `EspRes001025` AT 24/DF 34/HP 667; Snowy Mountain(Superior) `EspRes001026` AT 29/DF 41/HP 800 |
| Badge | 51-60 | AT 14/DF 19/HP 497 (BBO quest jewellery Lv53) |
| Badge | 61-70 | AT 16/DF 22/HP 586 (BBO quest jewellery Lv63); existing unsourced 0.70 pieces: Dark Badge(Superior) `EspRes001085` AT 25/DF 33/HP 670; Yellow Diamond Amulet(Superior) `EspRes001098` AT 12/DF 17/HP 0 |
| Badge | 71-80 | AT 20/DF 27/HP 715 (BBO quest jewellery Lv73); existing unsourced 0.70 pieces: Glazed Badge(Superior) `EspRes001086` AT 30/DF 40/HP 804; Ruby Amulet(Superior) `EspRes001099` AT 14/DF 20/HP 0 |
| Badge | 81-90 | AT 23/DF 32/HP 844 (BBO quest jewellery Lv83); existing unsourced 0.70 pieces: Crystal Badge(Superior) `EspRes001087` AT 36/DF 48/HP 965; Glazed Amulet(Superior) `EspRes001100` AT 17/DF 24/HP 0 |
| Badge | 91-100 | AT 28/DF 37/HP 997 (BBO quest jewellery Lv93); existing unsourced 0.70 pieces: Silk Amulet(Superior) `EspRes001101` AT 20/DF 29/HP 0 |
| Badge | 111-120 | AT 32/DF 43/HP 1100; existing unsourced 0.70 pieces: Dictator's Badge(Superior) `EspRes001090` AT 62/DF 84/HP 1666; Dominate(Superior) `EspRes001091` AT 74/DF 101/HP 1999; Purple Amulet(Superior) `EspRes001103` AT 29/DF 42/HP 0; Hidden Dragon(Superior) `EspRes001104` AT 35/DF 50/HP 0 |
| Necklace | 71-80 | AT 20/DF 27/HP 715 (BBO quest jewellery Lv73); existing unsourced 0.70 pieces: Glazed Necklace(Superior) `EspRes001034` AT 30/DF 40/HP 804; Ruby Necklace(Superior) `EspRes001047` AT 14/DF 20/HP 0 |
| Necklace | 81-90 | AT 23/DF 32/HP 844 (BBO quest jewellery Lv83); existing unsourced 0.70 pieces: Crystal Necklace(Superior) `EspRes001035` AT 36/DF 48/HP 965; Glazed Necklace(Superior) `EspRes001048` AT 17/DF 24/HP 0 |
| Necklace | 91-100 | AT 28/DF 37/HP 997 (BBO quest jewellery Lv93); existing unsourced 0.70 pieces: Silk Necklace(Superior) `EspRes001049` AT 20/DF 29/HP 0 |
| Necklace | 111-120 | AT 32/DF 43/HP 1100; existing unsourced 0.70 pieces: Dictator's Pendant(Superior) `EspRes001038` AT 62/DF 83/HP 1667; Grey Dragon(Superior) `EspRes001039` AT 74/DF 100/HP 2000; Purple Necklace(Superior) `EspRes001051` AT 29/DF 42/HP 0; Icecap(Superior) `EspRes001052` AT 35/DF 50/HP 0 |
| Note | - | The "existing unsourced 0.70 pieces" carry the 2010 forum values, often 1.2-1.5x the BBO row (e.g. Crystal Badge 36/48/965 vs 23/32/844): if one is reused as a reward, scale it down to the recommended row first. |
| Quest weapon caps (gap 5) | 31-40 / 41-50 | Falchion AT <= 45 / 70, Gun AT <= 50 / 100, Sword <= 35 / 55, Axe <= 45 / 75 (HP <= 200 / 250) |
| Points Exchanger jewellery (gap 1) | - | gate each piece: e.g. Fighting Amulet 50/20/600 belongs at Lv ~110+ (BBO row 93-95 is 28/38/1012); Exploring/Starring Finger Ring AT 32 at Lv ~95+; or retire 437-474 |

## Per-vocation notes

* **Royal Military Officer** (Sword + SEABATTLE armour): best-served line. Swords: shop ladder every 10 levels + crafted Command Swords (sea-captain drawings, ~2 % per sinking; quest 65601/63501 also give some) + quest swords up to Glazed Sword (r81) + treasure Gigantic Sword (r91, AT 215). SEABATTLE outfits/hats: 28 shop, 35 craft, 10 loot, 9 treasure, 16 quest. Gaps: only 101-120 (no sword or armour after r91/r95) and jewellery (gap 4).
* **Imperial Guardian** (Falchion/Axe/Sword + HAND armour): weapons fine to 100 (three types to choose); the Long Blade quest falchions are over curve (gap 5). Armour: HAND line has **no NPC shop article**; all from Sewing (Infantry uniforms, need drawings for some) or quests; r65 Infantry Captain Uniform has no recipe. HAND quest armour (Cavalry/Plate) is the strongest outfit line in the game (DF 265 at r95, 1.15x). 101-120: nothing.
* **Caribbean Pirate** (Falchion/Axe + NAVIGATE armour): weapons as Imperial Guardian; axes have treasure options (Pharaoh's Mace r75, Hammer of Thunder r81, Longinus Spear r95). NAVIGATE shop outfits are the weakest line (DF 55 at r51, 101 at r71, no command uniform), so pirates lean on quest outfits (which are 1.2-1.3x their line). Admiral Uniform (r81) is craft; Honorable Navigator Dress (r91) craft with Level 10 Cloth. 101-120: nothing.
* **Treasure Hunter** (Gun + NAVIGATE armour): guns fine 1-100 (shop + Command Guns + quest spears; Lieutenant Commander Gun r41 and Lieutenant Colonel Gun r51 are craftable via sea drawings). Repeating/Hunter's Long Spear over curve. Same NAVIGATE armour notes as the pirate. 101-120: nothing.
* **Armed Businessman** (Gun + SPEECHCRAFT armour + Laborer uniforms): SPEECHCRAFT has a full shop ladder (Peddler ... Economist, Financier hat), Navy command uniforms by Sewing, and gem-armour quest pieces (Sapphire/Silk slightly over curve). Gatherers' Laborer uniforms stop at r51. Jewellery needs SKILL_HAND, which a trader rarely trains, so the jewellery ladder is effectively closed to a pure Businessman.
* **Trade/craft vocations**: 0.70 has no separate craft vocation; crafting skills (Foundry, Sewing) are how command weapons/uniforms enter play, so every combat vocation depends on a crafter for its best-variant gear (drawings from sea captains / quests).

## Overpowered items (obtainable, > 1.15x the curve at their effective level; male/female pairs merged)

| Item | Slot/line | Req / eff. | Stats | Curve | Ratio | Source |
|---|---|---|---|---|---|---|
| Female Carol Robe (Ordinary) (`ZZB001846`) | Outfit/NAVIGATE | 15 | DF 9 HP 44 SP 17 | DF 6-6 (0.70 NAVIGATE line, plain-best variant ≤19) | 1.50x | quest: quest 752 "The First Order" ML1 |
| Dark Gold Necklace(Superior) (`EspRes001036`) | Necklace/HAND | 93 / 120 | AT 43/DF 58/HP 1157 | AT 28/DF 38/HP 1012 (BBO quest jewellery, top at 93-95) | 1.38x | quest: quest 880 "Great Crusade" ML120 |
| Dark Gold Badge(Superior) (`EspRes001088`) | Badge/HAND | 93 / 120 | AT 43/DF 58/HP 1157 | AT 28/DF 38/HP 1012 (BBO quest jewellery, top at 93-95) | 1.38x | quest: quest 880 "Great Crusade" ML120 |
| Dark Necklace(Superior) (`EspRes001033`) | Necklace/HAND | 63 | AT 25/DF 33/HP 670 | AT 16/DF 22/HP 586 (BBO quest jewellery) | 1.38x | quest: quest 870 "Revenge" ML63 (choice) |
| Gold Pendant(Ordinary) (`EspRes001031`) | Necklace/HAND | 43 | AT 17/DF 23/HP 465 | AT 11/DF 16/HP 407 (BBO quest jewellery) | 1.35x | quest: quest 830 "Carnival's PreparationII" ML20 (choice) |
| Purple Necklace(Ordinary) (`EspRes001032`) | Necklace/HAND | 53 / 54 | AT 21/DF 28/HP 558 | AT 14/DF 19/HP 505 (BBO quest jewellery) | 1.34x | quest: quest 844 "Gathering the pieces of Open-sea Treasure Map" ML54 (choice) |
| Tungsten Steel Badge(Ordinary) (`EspRes001082`) | Badge/HAND | 33 | AT 15/DF 19/HP 388 | AT 10/DF 13/HP 365 (BBO quest jewellery) | 1.32x | quest: quest 816 "Researches on Bears" ML32 (choice) |
| Male Steel Tooth Ship Captain Uniform(Ordinary) (`ZZB001017`) | Outfit/NAVIGATE | 25 | DF 17 HP 87 SP 27 | DF 13-13 (0.70 NAVIGATE line, plain-best variant ≤29) | 1.31x | quest: quest 810 "A member of Ares Warrior Alliance" ML20 (choice) |
| Female Steel Tooth Ship Captain's Uniform(Ordinary) (`ZZB001101`) | Outfit/NAVIGATE | 25 | DF 17 HP 87 SP 27 | DF 13-13 (0.70 NAVIGATE line, plain-best variant ≤29) | 1.31x | quest: quest 810 "A member of Ares Warrior Alliance" ML20 (choice) |
| Male Jackal Hide Armor (Ordinary) (`ZZB001521`) | Outfit/NAVIGATE | 25 | DF 17 HP 87 SP 27 | DF 13-13 (0.70 NAVIGATE line, plain-best variant ≤29) | 1.31x | quest: quest 810 "A member of Ares Warrior Alliance" ML20 (choice) |
| Male Tiger Ship Captain's Uniform(Superior) (`ZZB001035`) | Outfit/NAVIGATE | 65 | DF 99 HP 290 SP 116 | DF 77-77 (0.70 NAVIGATE line, plain-best variant ≤69) | 1.29x | quest: quest 853 "Rewards from Adventurers Alliance: Elf-tighter" ML64 (choice) |
| Male White Tiger Hide Armor (Superior) (`ZZB001539`) | Outfit/NAVIGATE | 65 | DF 99 HP 290 SP 116 | DF 77-77 (0.70 NAVIGATE line, plain-best variant ≤69) | 1.29x | quest: quest 853 "Rewards from Adventurers Alliance: Elf-tighter" ML64 (choice) |
| Male Skeleton Ship Captain's Uniform(Superior) (`ZZB001036`) | Outfit/NAVIGATE | 75 | DF 129 HP 345 SP 145 | DF 101-101 (0.70 NAVIGATE line, plain-best variant ≤79) | 1.28x | quest: quest 864 "Fighting with Elite" ML75 (choice) |
| Female Skeleton Ship Captain Uniform(Superior) (`ZZB001120`) | Outfit/NAVIGATE | 75 | DF 129 HP 345 SP 145 | DF 101-101 (0.70 NAVIGATE line, plain-best variant ≤79) | 1.28x | quest: quest 864 "Fighting with Elite" ML75 (choice) |
| Male Green Dragon Hide Armor (Superior) (`ZZB001540`) | Outfit/NAVIGATE | 75 | DF 129 HP 345 SP 145 | DF 101-101 (0.70 NAVIGATE line, plain-best variant ≤79) | 1.28x | quest: quest 864 "Fighting with Elite" ML75 (choice) |
| Tungsten Steel Long Blade (Ordinary) (`ZZB005061`) | Falchion/Falchion | 41 | AT 86 HP 250 | AT 47-70 (tier 41) | 1.23x | quest: quest 827 "Rare Species" ML40 (choice) |
| Male Iron-blooded Captain's Garment (Superior) (`ZZB001707`) | Outfit/SEABATTLE | 65 | DF 109 HP 318 SP 127 | DF 89-89 (0.70 SEABATTLE line, plain-best variant ≤69) | 1.22x | quest: quest 853 "Rewards from Adventurers Alliance: Elf-tighter" ML64 (choice) |
| Silver Long Blade (Ordinary) (`ZZB005060`) | Falchion/Falchion | 31 | AT 55 HP 200 | AT 30-45 (tier 31) | 1.22x | quest: quest 814 "Merchant Guild Prize:Monopoly" ML31 (choice) |
| Rwan's amulet (`EspRes000208`) | Badge/SEABATTLE | 110 | AT 40/DF 50/HP 1000 | AT 28/DF 38/HP 1012 (BBO quest jewellery, top at 93-95) | 1.22x | instance: Taskmaster Rowan L100 @1601020 [Hurricane Island] 35% |
| Lens's eye (`EspRes000209`) | Necklace/SEABATTLE | 110 | AT 40/DF 50/HP 1000 | AT 28/DF 38/HP 1012 (BBO quest jewellery, top at 93-95) | 1.22x | instance: Lizard man Lens L105 @1601021 [Hurricane Island] 35% |
| Hunter's Long Spear(Ordinary) (`ZZB005228`) | Gun/Gun | 31 | AT 60 HP 200 | AT 36-50 (tier 31) | 1.20x | quest: quest 814 "Merchant Guild Prize:Monopoly" ML31 (choice) |
| Repeating Long Spear(Ordinary) (`ZZB005229`) | Gun/Gun | 41 | AT 120 HP 250 | AT 56-100 (tier 41) | 1.20x | quest: quest 827 "Rare Species" ML40 (choice) |
| Silver Pendant(Ordinary) (`EspRes001029`) | Necklace/HAND | 23 | AT 10/DF 14/HP 323 | AT 8/DF 10/HP 323 (BBO quest jewellery) | 1.19x | quest: quest 804 "Missing Goods" ML0 (choice) |
| Male Palmer Loricae (Superior) (`ZZB001206`) | Outfit/HAND | 95 | DF 265 HP 630 SP 304 | DF --230 (0.70 HAND line, plain-best variant ≤99) | 1.15x | quest: quest 877 "The Adult Ceremony" ML90 (choice) |
| Male Honored Captain's Hat (Superior) (`ZZB001752`) | Hat/SEABATTLE | 95 / 100 | DF 53 HP 132 SP 64 | DF 46-46 (0.70 SEABATTLE line, plain-best variant ≤99) | 1.15x | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) |
| Male Heavy Cavalry Armor (Superior) (`ZZB001204`) | Outfit/HAND | 75 | DF 190 HP 506 SP 212 | DF --165 (0.70 HAND line, plain-best variant ≤79) | 1.15x | quest: quest 864 "Fighting with Elite" ML75 (choice) |
| Male Hades Ship Captain's Uniform(Superior) (`ZZB001038`) | Outfit/NAVIGATE | 95 | DF 199 HP 474 SP 228 | DF 173-173 (0.70 NAVIGATE line, plain-best variant ≤99) | 1.15x | quest: quest 877 "The Adult Ceremony" ML90 (choice) |
| Male Phantom Lord's War Breastplate (Superior) (`ZZB001542`) | Outfit/NAVIGATE | 95 | DF 199 HP 474 SP 228 | DF 173-173 (0.70 NAVIGATE line, plain-best variant ≤99) | 1.15x | quest: quest 877 "The Adult Ceremony" ML90 (choice) |

## Tables: best obtainable item per band (realistic sources only, event quests and Points Exchanger jewellery excluded)

Read "Req / eff." as NeedSkillLevel / effective level. "Best NPC-shop item" = the best article an NPC sells at or below the band end.

### Sword (Royal Military Officer; Imperial Guardian)

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Command Officer Sword (`IDName_XZB000001`) | AT 8 HP 50 | 1 | craft: SKILL_FOUNDRY 1 drawing IDName_XDJ001009 | Cutlass AT 4 | AT 2-8 (tier 1) | OK |
| 11-20 | Ensign Command Sword (`IDName_XZB000002`) | AT 15 HP 100 | 11 | craft: SKILL_FOUNDRY 11 drawing IDName_XDJ001010 | Knight Cutlass AT 7 | AT 7-15 (tier 11) | OK |
| 21-30 | High-level Western Sword (`IDName00000352`) | AT 21 | 27 | loot: Gobbling Frog L23 @1508008 30% | Western Sword AT 14 | AT 14-20 (tier 21) | OK |
| 31-40 | High-Level Long Sword (`IDName00000356`) | AT 35 | 37 | loot: Frenzied Bear L32 @1508011 30% | Long Sword AT 26 | AT 26-35 (tier 31) | OK |
| 41-50 | Lieutenant Commander Command Sword (`IDName_XZB000005`) | AT 55 HP 250 | 41 | craft: SKILL_FOUNDRY 41 drawing IDName_XDJ001013 | Double-edged Sword AT 41 | AT 41-55 (tier 41) | OK |
| 51-60 | Lieutenant Colonel Command Sword (`IDName_XZB000006`) | AT 80 HP 300 | 51 | craft: SKILL_FOUNDRY 51 drawing IDName_XDJ001014 | Espandon Sword AT 60 | AT 60-80 (tier 51) | OK |
| 61-70 | Purple Sword (Superior) (`ZZB005119`) | AT 116 HP 558 | 61 | quest: quest 850 "Super Bounty Hunting" ML60 (choice) | Pliable Spirit Sword AT 83 | AT 83-105 (tier 61) | OK |
| 71-80 | Sword of Damocles (`IDName00000373`) | AT 150 HP 50 | 75 | treasure: treasure dig L2 | Giant Sword AT 109 | AT 109-135 (tier 71) | OK |
| 81-90 | Glazed Sword (Superior) (`ZZB005121`) | AT 194 HP 804 | 81 | quest: quest 868 "The last round" ML80 (choice) | Kryss AT 141 | AT 141-175 (tier 81) | OK |
| 91-100 | Admiral Command Sword (`IDName_XZB000010`) | AT 230 HP 500 | 91 | craft: SKILL_FOUNDRY 91 drawing IDName_XDJ001018 | Paladin Sword AT 175 | AT 175-230 (tier 91) | OK |
| 101-110 | Admiral Command Sword (`IDName_XZB000010`) | AT 230 HP 500 | 91 | craft: SKILL_FOUNDRY 91 drawing IDName_XDJ001018 | Paladin Sword AT 175 | AT 250 (0.70 top tier 96 command; no ladder above 100) | NO_NEW_IN_BAND, ABOVE_0.70_CONTENT |
| 111-120 | Admiral Command Sword (`IDName_XZB000010`) | AT 230 HP 500 | 91 | craft: SKILL_FOUNDRY 91 drawing IDName_XDJ001018 | Paladin Sword AT 175 | AT 250 (0.70 top tier 96 command; no ladder above 100) | NO_UPGRADE, ABOVE_0.70_CONTENT |

### Falchion (Imperial Guardian; Caribbean Pirate)

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Command Officer Falchion (`IDName_XZB000016`) | AT 8 HP 50 | 1 | craft: SKILL_FOUNDRY 1 | Infantry Falchion AT 5 | AT 5-8 (tier 1) | OK |
| 11-20 | Ensign Command Falchion (`IDName_XZB000017`) | AT 15 HP 100 | 11 | craft: SKILL_FOUNDRY 11 drawing IDName_XDJ001020 | Kukri AT 8 | AT 8-15 (tier 11) | OK |
| 21-30 | High-Level Sailor Scimitar (`IDName00000399`) | AT 25 | 27 | loot: Tomb Raider Leader L26 @1032999 30% | Sailor Scimitar AT 16 | AT 16-25 (tier 21) | OK |
| 31-40 | Silver Long Blade (Ordinary) (`ZZB005060`) | AT 55 HP 200 | 31 | quest: quest 814 "Merchant Guild Prize:Monopoly" ML31 (choice) | Sabre AT 30 | AT 30-45 (tier 31) | OVER_CURVE |
| 41-50 | Tungsten Steel Long Blade (Ordinary) (`ZZB005061`) | AT 86 HP 250 | 41 | quest: quest 827 "Rare Species" ML40 (choice) | Bayonet AT 47 | AT 47-70 (tier 41) | OVER_CURVE |
| 51-60 | Lieutenant Colonel Command Falchion (`IDName_XZB000021`) | AT 95 HP 300 | 51 | craft: SKILL_FOUNDRY 51 drawing IDName_XDJ001024 | Hacking Falchion AT 69 | AT 69-95 (tier 51) | OK |
| 61-70 | Purple Falchion (Superior) (`ZZB005035`) | AT 138 HP 558 | 61 | quest: quest 850 "Super Bounty Hunting" ML60 (choice) | Katana AT 96 | AT 96-125 (tier 61) | OK |
| 71-80 | Dark Falchion (Superior) (`ZZB005036`) | AT 183 HP 670 | 71 | quest: quest 860 "Practical Quest" ML71 (choice) | Damascus Scimitar AT 126 | AT 126-165 (tier 71) | OK |
| 81-90 | Glazed Falchion (Superior) (`ZZB005037`) | AT 221 HP 804 | 81 | quest: quest 868 "The last round" ML80 (choice) | Dragon Fang Sabre AT 162 | AT 162-205 (tier 81) | OK |
| 91-100 | Admiral Command Falchion (`IDName_XZB000025`) | AT 255 HP 500 | 91 | craft: SKILL_FOUNDRY 91 drawing IDName_XDJ001028 | Vague-Moon Scimitars AT 201 | AT 201-255 (tier 91) | OK |
| 101-110 | Admiral Command Falchion (`IDName_XZB000025`) | AT 255 HP 500 | 91 | craft: SKILL_FOUNDRY 91 drawing IDName_XDJ001028 | Vague-Moon Scimitars AT 201 | AT 275 (0.70 top tier 96 command; no ladder above 100) | NO_NEW_IN_BAND, ABOVE_0.70_CONTENT |
| 111-120 | Admiral Command Falchion (`IDName_XZB000025`) | AT 255 HP 500 | 91 | craft: SKILL_FOUNDRY 91 drawing IDName_XDJ001028 | Vague-Moon Scimitars AT 201 | AT 275 (0.70 top tier 96 command; no ladder above 100) | NO_UPGRADE, ABOVE_0.70_CONTENT |

### Axe (Imperial Guardian; Caribbean Pirate)

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Officer Battle-axe (`IDName_XZB000031`) | AT 8 HP 50 | 1 | craft: SKILL_FOUNDRY 1 drawing IDName_XDJ001029 | Broad Axe AT 6 | AT 3-8 (tier 1) | OK |
| 11-20 | Ensign Battle-axe (`IDName_XZB000032`) | AT 15 HP 100 | 11 | craft: SKILL_FOUNDRY 11 drawing IDName_XDJ001030 | Hatchet AT 9 | AT 9-15 (tier 11) | OK |
| 21-30 | Lieutenant Junior Grade Battle-axe (`IDName_XZB000033`) | AT 30 HP 150 | 21 | craft: SKILL_FOUNDRY 21 drawing IDName_XDJ001031 | Broadax AT 18 | AT 18-30 (tier 21) | OK |
| 31-40 | High-Level Battle-axe (`IDName00000450`) | AT 45 | 37 | instance: Vampire Bat L38 @1508018 [Mallorca Instance] 30% | Battle-axe AT 33 | AT 33-45 (tier 31) | OK |
| 41-50 | Lieutenant Commander Battle-axe (`IDName_XZB000035`) | AT 75 HP 250 | 41 | craft: SKILL_FOUNDRY 41 drawing IDName_XDJ001033 | Double Edge Axe AT 51 | AT 51-75 (tier 41) | OK |
| 51-60 | Lieutenant Colonel Battle-axe (`IDName_XZB000036`) | AT 105 HP 300 | 51 | craft: SKILL_FOUNDRY 51 drawing IDName_XDJ001034 | Poleax AT 76 | AT 76-105 (tier 51) | OK |
| 61-70 | Purple Axe (Superior) (`ZZB005287`) | AT 146 HP 558 | 61 | quest: quest 850 "Super Bounty Hunting" ML60 (choice) | Panheaded Axe AT 105 | AT 105-135 (tier 61) | OK |
| 71-80 | Dark Axe(Superior) (`ZZB005288`) | AT 195 HP 670 | 71 | quest: quest 860 "Practical Quest" ML71 (choice) | Hook Stab Axe AT 138 | AT 138-180 (tier 71) | OK |
| 81-90 | Glazed Axe(Superior) (`ZZB005289`) | AT 248 HP 804 | 81 | quest: quest 868 "The last round" ML80 (choice) | Fighter Axe AT 178 | AT 178-230 (tier 81) | OK |
| 91-100 | Longinus Spear (`IDName00000479`) | AT 287 HP 400 | 95 | treasure: treasure dig L4 | Overlord Axe AT 221 | AT 221-280 (tier 91) | OK |
| 101-110 | Longinus Spear (`IDName00000479`) | AT 287 HP 400 | 95 | treasure: treasure dig L4 | Overlord Axe AT 221 | AT 295 (0.70 top tier 96 command; no ladder above 100) | NO_NEW_IN_BAND, ABOVE_0.70_CONTENT |
| 111-120 | Longinus Spear (`IDName00000479`) | AT 287 HP 400 | 95 | treasure: treasure dig L4 | Overlord Axe AT 221 | AT 295 (0.70 top tier 96 command; no ladder above 100) | NO_UPGRADE, ABOVE_0.70_CONTENT |

### Gun (Treasure Hunter; Armed Businessman)

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Officer Gun (`IDName_XZB000046`) | AT 15 HP 50 | 1 | craft: SKILL_FOUNDRY 1 drawing IDName_XDJ001039 | Short Gun AT 7 | AT 7-15 (tier 1) | OK |
| 11-20 | Ensign Gun (`IDName_XZB000047`) | AT 20 HP 100 | 11 | craft: SKILL_FOUNDRY 11 drawing IDName_XDJ001040 | Flintlock AT 10 | AT 10-20 (tier 11) | OK |
| 21-30 | Lieutenant Junior Grade Gun (`IDName_XZB000048`) | AT 35 HP 150 | 21 | craft: SKILL_FOUNDRY 21 drawing IDName_XDJ001041 | Shocking Fire Gun AT 20 | AT 20-35 (tier 21) | OK |
| 31-40 | Hunter's Long Spear(Ordinary) (`ZZB005228`) | AT 60 HP 200 | 31 | quest: quest 814 "Merchant Guild Prize:Monopoly" ML31 (choice) | Long-barrel Gun AT 36 | AT 36-50 (tier 31) | OVER_CURVE |
| 41-50 | Repeating Long Spear(Ordinary) (`ZZB005229`) | AT 120 HP 250 | 41 | quest: quest 827 "Rare Species" ML40 (choice) | Breech-loading Gun AT 56 | AT 56-100 (tier 41) | OVER_CURVE |
| 51-60 | Lieutenant Colonel Gun (`IDName_XZB000051`) | AT 135 HP 300 | 51 | craft: SKILL_FOUNDRY 51 drawing IDName_XDJ001044 | Musket AT 83 | AT 83-135 (tier 51) | OK |
| 61-70 | Dark Spear(Superior) (`ZZB005203`) | AT 167 HP 558 | 61 | quest: quest 850 "Super Bounty Hunting" ML60 (choice) | Harquebus AT 115 | AT 115-160 (tier 61) | OK |
| 71-80 | Death Spear(Superior) (`ZZB005204`) | AT 201 HP 670 | 71 | quest: quest 860 "Practical Quest" ML71 (choice) | Flintlock AT 152 | AT 152-195 (tier 71) | OK |
| 81-90 | Glazed Spear(Superior) (`ZZB005205`) | AT 241 HP 804 | 81 | quest: quest 868 "The last round" ML80 (choice) | Revolver AT 196 | AT 196-235 (tier 81) | OK |
| 91-100 | Admiral Gun (`IDName_XZB000055`) | AT 315 HP 500 | 91 | craft: SKILL_FOUNDRY 91 drawing IDName_XDJ001048 | Detonator Gun AT 243 | AT 243-315 (tier 91) | OK |
| 101-110 | Admiral Gun (`IDName_XZB000055`) | AT 315 HP 500 | 91 | craft: SKILL_FOUNDRY 91 drawing IDName_XDJ001048 | Detonator Gun AT 243 | AT 325 (0.70 top tier 96 command; no ladder above 100) | NO_NEW_IN_BAND, ABOVE_0.70_CONTENT |
| 111-120 | Admiral Gun (`IDName_XZB000055`) | AT 315 HP 500 | 91 | craft: SKILL_FOUNDRY 91 drawing IDName_XDJ001048 | Detonator Gun AT 243 | AT 325 (0.70 top tier 96 command; no ladder above 100) | NO_UPGRADE, ABOVE_0.70_CONTENT |

### Outfit - SEABATTLE (Royal Military Officer)

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | European Male Battle Uniform (`IDName00000651`) | DF 4 | 1 | shop: Tailor @1024001 | European Male Battle Uniform DF 4 | DF 4-4 (0.70 SEABATTLE line, plain-best variant ≤5) | OK |
| 11-20 | European Male Warrior Uniform (`IDName00000663`) | DF 8 | 11 | shop: Tailor @1024001 | European Male Warrior Uniform DF 8 | DF 8-8 (0.70 SEABATTLE line, plain-best variant ≤15) | OK |
| 21-30 | Male Pursuing Captain's Garment (Ordinary) (`ZZB001689`) | DF 21 HP 104 SP 32 | 25 | quest: quest 810 "A member of Ares Warrior Alliance" ML20 (choice) | Male Officer Uniform DF 16 | DF 20-20 (0.70 SEABATTLE line, plain-best variant ≤25) | OK |
| 31-40 | High-Level Male Exploration Armor (`IDName00000685`) | DF 28 | 31 | loot: Anubis L29 @1032022 15% | Male Officer Uniform DF 16 | DF 28-28 (0.70 SEABATTLE line, plain-best variant ≤35) | OK |
| 41-50 | Male Pilot Suit (`IDName00000695`) | DF 58 | 48 | treasure: treasure dig L1 | Male Lansquenet Leather Uniform DF 43 | DF 50-50 (0.70 SEABATTLE line, plain-best variant ≤45) | OK |
| 51-60 | Male Guardian Captain's Garment (Superior) (`ZZB001706`) | DF 82 HP 272 SP 106 | 55 / 57 | quest: quest 847 "Empire Force's Appeal: Medicine" ML57 (choice) | Male Brave Man Leather Uniform DF 62 | DF 70-70 (0.70 SEABATTLE line, plain-best variant ≤55) | OK |
| 61-70 | Male Iron-blooded Captain's Garment (Superior) (`ZZB001707`) | DF 109 HP 318 SP 127 | 65 | quest: quest 853 "Rewards from Adventurers Alliance: Elf-tighter" ML64 (choice) | Male Brave Man Leather Uniform DF 62 | DF 89-89 (0.70 SEABATTLE line, plain-best variant ≤65) | OK |
| 71-80 | Male Brave Captain's Garment (Superior) (`ZZB001708`) | DF 140 HP 374 SP 157 | 75 | quest: quest 864 "Fighting with Elite" ML75 (choice) | Male Brave Man Leather Uniform DF 62 | DF 125-125 (0.70 SEABATTLE line, plain-best variant ≤75) | OK |
| 81-90 | High-Level Female Warrior Lord Armor (`IDName00000742`) | DF 160 | 81 | loot: Animated Golden Buddha L83 @1051999 10% | Male Lord Armor DF 140 | DF 160-160 (0.70 SEABATTLE line, plain-best variant ≤85) | OK |
| 91-100 | Male Honored Captain's Garment (Superior) (`ZZB001710`) | DF 213 HP 507 SP 244 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | Male Lord Armor DF 140 | DF 210-210 (0.70 SEABATTLE line, plain-best variant ≤95) | OK |
| 101-110 | Male Honored Captain's Garment (Superior) (`ZZB001710`) | DF 213 HP 507 SP 244 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | Male Lord Armor DF 140 | DF 210-210 (0.70 SEABATTLE line, plain-best variant ≤99) | NO_NEW_IN_BAND, ABOVE_0.70_CONTENT |
| 111-120 | Male Honored Captain's Garment (Superior) (`ZZB001710`) | DF 213 HP 507 SP 244 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | Male Lord Armor DF 140 | DF 210-210 (0.70 SEABATTLE line, plain-best variant ≤99) | NO_UPGRADE, ABOVE_0.70_CONTENT |

### Hat - SEABATTLE (Royal Military Officer)

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Male Navy officer Cap (`IDName_XZB001061`) | DF 3 HP 50 SP 15 | 1 | craft: SKILL_SEWING 1 | Male Battling Hat DF 2 HP 30 | DF 2-3 (0.70 SEABATTLE line, plain-best variant ≤5) | OK |
| 11-20 | Male Navy Ensign Cap (`IDName_XZB001063`) | DF 6 HP 100 SP 30 | 11 | craft: SKILL_SEWING 11 | Male Warrior Hat DF 3 HP 60 | DF 3-6 (0.70 SEABATTLE line, plain-best variant ≤15) | OK |
| 21-30 | Male Navy Lieutenant, Junior Grade Cap (`IDName_XZB001065`) | DF 9 HP 150 SP 45 | 21 | craft: SKILL_SEWING 21 | Male Military Officer Hat DF 4 HP 90 | DF 4-9 (0.70 SEABATTLE line, plain-best variant ≤25) | OK |
| 31-40 | Male Navy Lieutenant Cap (`IDName_XZB001067`) | DF 12 HP 200 SP 60 | 31 | craft: SKILL_SEWING 31 | Male Explorer Hat DF 7 HP 120 | DF 7-12 (0.70 SEABATTLE line, plain-best variant ≤35) | OK |
| 41-50 | Male Navy Lieutenant Commander Cap (`IDName_XZB001069`) | DF 15 HP 250 SP 75 | 41 | craft: SKILL_SEWING 41 | Male Private Hat DF 11 HP 150 | DF 11-15 (0.70 SEABATTLE line, plain-best variant ≤45) | OK |
| 51-60 | Male Guardian Captain's Hat (Ordinary) (`ZZB001734`) | DF 18 HP 45 SP 12 | 55 / 58 | quest: quest 848 "Warriors' Confrontation" ML58 (choice) | Male Private Hat DF 11 HP 150 | DF 16-18 (0.70 SEABATTLE line, plain-best variant ≤55) | OK |
| 61-70 | Male Royal Knight Helmet (`IDName00000518`) | DF 21 HP 210 | 61 | craft: SKILL_SEWING 61 drawing IDName00003809 | Male Private Hat DF 11 HP 150 | DF 21-21 (0.70 SEABATTLE line, plain-best variant ≤65) | OK |
| 71-80 | Male Knight Templar Helmet (`IDName00000521`) | DF 28 HP 240 | 71 | craft: SKILL_SEWING 71 | Male Private Hat DF 11 HP 150 | DF 28-28 (0.70 SEABATTLE line, plain-best variant ≤75) | OK |
| 81-90 | Male Lord Helmet (`IDName00000524`) | DF 35 HP 270 | 81 | shop: Items Store (Ifrah) @1043002 | Male Lord Helmet DF 35 HP 270 | DF 35-35 (0.70 SEABATTLE line, plain-best variant ≤85) | OK |
| 91-100 | Male Honored Captain's Hat (Superior) (`ZZB001752`) | DF 53 HP 132 SP 64 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | Male Lord Helmet DF 35 HP 270 | DF 46-46 (0.70 SEABATTLE line, plain-best variant ≤95) | OVER_CURVE |
| 101-110 | Male Honored Captain's Hat (Superior) (`ZZB001752`) | DF 53 HP 132 SP 64 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | Male Lord Helmet DF 35 HP 270 | DF 46-46 (0.70 SEABATTLE line, plain-best variant ≤99) | NO_NEW_IN_BAND, OVER_CURVE, ABOVE_0.70_CONTENT |
| 111-120 | Male Honored Captain's Hat (Superior) (`ZZB001752`) | DF 53 HP 132 SP 64 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | Male Lord Helmet DF 35 HP 270 | DF 46-46 (0.70 SEABATTLE line, plain-best variant ≤99) | NO_UPGRADE, OVER_CURVE, ABOVE_0.70_CONTENT |

### Outfit - HAND (Imperial Guardian (melee))

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Male Infantry officer Uniform (`IDName_XZB001001`) | DF 10 HP 50 | 5 | craft: SKILL_SEWING 5 | none | DF --10 (0.70 HAND line, plain-best variant ≤5) | OK |
| 11-20 | Male Infantry Ensign Uniform (`IDName_XZB001003`) | DF 25 HP 100 | 15 | craft: SKILL_SEWING 15 | none | DF --25 (0.70 HAND line, plain-best variant ≤15) | OK |
| 21-30 | Male Infantry Lieutenant Junior Grade Uniform (`IDName_XZB001005`) | DF 40 HP 150 | 25 | craft: SKILL_SEWING 25 | none | DF --40 (0.70 HAND line, plain-best variant ≤25) | OK |
| 31-40 | Male Infantry Lieutenant Uniform (`IDName_XZB001007`) | DF 60 HP 200 | 35 | craft: SKILL_SEWING 35 | none | DF --60 (0.70 HAND line, plain-best variant ≤35) | OK |
| 41-50 | Male Steel Plate Armor (Ordinary) (`ZZB001187`) | DF 80 HP 335 SP 89 | 45 / 48 | quest: quest 841 "Zeus' Avatar" ML48 (choice) | none | DF --80 (0.70 HAND line, plain-best variant ≤45) | OK |
| 51-60 | Male Silver Knight Loricae (Superior) (`ZZB001202`) | DF 126 HP 420 SP 163 | 55 / 57 | quest: quest 847 "Empire Force's Appeal: Medicine" ML57 (choice) | none | DF --110 (0.70 HAND line, plain-best variant ≤55) | OK |
| 61-70 | Male Gold Knight Loricae (Superior) (`ZZB001203`) | DF 155 HP 452 SP 180 | 65 | quest: quest 853 "Rewards from Adventurers Alliance: Elf-tighter" ML64 (choice) | none | DF --135 (0.70 HAND line, plain-best variant ≤65) | OK |
| 71-80 | Male Heavy Cavalry Armor (Superior) (`ZZB001204`) | DF 190 HP 506 SP 212 | 75 | quest: quest 864 "Fighting with Elite" ML75 (choice) | none | DF --165 (0.70 HAND line, plain-best variant ≤75) | OVER_CURVE |
| 81-90 | Male Infantry Vice Admiral Uniform (`IDName_XZB001017`) | DF 195 HP 450 | 85 | craft: SKILL_SEWING 85 | none | DF --195 (0.70 HAND line, plain-best variant ≤85) | OK |
| 91-100 | Male Palmer Loricae (Superior) (`ZZB001206`) | DF 265 HP 630 SP 304 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | none | DF --230 (0.70 HAND line, plain-best variant ≤95) | OVER_CURVE |
| 101-110 | Male Palmer Loricae (Superior) (`ZZB001206`) | DF 265 HP 630 SP 304 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | none | DF --230 (0.70 HAND line, plain-best variant ≤99) | NO_NEW_IN_BAND, OVER_CURVE, ABOVE_0.70_CONTENT |
| 111-120 | Male Palmer Loricae (Superior) (`ZZB001206`) | DF 265 HP 630 SP 304 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | none | DF --230 (0.70 HAND line, plain-best variant ≤99) | NO_UPGRADE, OVER_CURVE, ABOVE_0.70_CONTENT |

### Hat - HAND (Imperial Guardian (melee))

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Male Infantry officer Cap (`IDName_XZB001041`) | DF 5 HP 50 | 1 | craft: SKILL_SEWING 1 | none | DF --5 (0.70 HAND line, plain-best variant ≤5) | OK |
| 11-20 | Male Infantry Ensign Cap (`IDName_XZB001043`) | DF 10 HP 100 | 11 | craft: SKILL_SEWING 11 | none | DF --10 (0.70 HAND line, plain-best variant ≤15) | OK |
| 21-30 | Male Infantry Lieutenant, Junior Grade Cap (`IDName_XZB001045`) | DF 15 HP 150 | 21 | craft: SKILL_SEWING 21 | none | DF --15 (0.70 HAND line, plain-best variant ≤25) | OK |
| 31-40 | Male Infantry Lieutenant Cap (`IDName_XZB001047`) | DF 20 HP 200 | 31 | craft: SKILL_SEWING 31 | none | DF --20 (0.70 HAND line, plain-best variant ≤35) | OK |
| 41-50 | Male Infantry Lieutenant Commander Cap (`IDName_XZB001049`) | DF 25 HP 250 | 41 | craft: SKILL_SEWING 41 | none | DF --25 (0.70 HAND line, plain-best variant ≤45) | OK |
| 51-60 | Male Silver Helmet (Ordinary) (`ZZB001230`) | DF 32 HP 80 SP 22 | 55 / 58 | quest: quest 848 "Warriors' Confrontation" ML58 (choice) | none | DF --30 (0.70 HAND line, plain-best variant ≤55) | OK |
| 61-70 | Male Infantry Captain Cap (`IDName_XZB001053`) | DF 35 HP 350 | 61 | craft: SKILL_SEWING 61 | none | DF --35 (0.70 HAND line, plain-best variant ≤65) | OK |
| 71-80 | Male Infantry Rear Admiral Cap (`IDName_XZB001055`) | DF 40 HP 400 | 71 | craft: SKILL_SEWING 71 | none | DF --40 (0.70 HAND line, plain-best variant ≤75) | OK |
| 81-90 | Male Infantry Vice Admiral Cap (`IDName_XZB001057`) | DF 45 HP 450 | 81 | craft: SKILL_SEWING 81 | none | DF --45 (0.70 HAND line, plain-best variant ≤85) | OK |
| 91-100 | Male Palmer Helmet (Superior) (`ZZB001248`) | DF 57 HP 144 SP 69 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | none | DF --50 (0.70 HAND line, plain-best variant ≤95) | OK |
| 101-110 | Male Palmer Helmet (Superior) (`ZZB001248`) | DF 57 HP 144 SP 69 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | none | DF --50 (0.70 HAND line, plain-best variant ≤99) | NO_NEW_IN_BAND, ABOVE_0.70_CONTENT |
| 111-120 | Male Palmer Helmet (Superior) (`ZZB001248`) | DF 57 HP 144 SP 69 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | none | DF --50 (0.70 HAND line, plain-best variant ≤99) | NO_UPGRADE, ABOVE_0.70_CONTENT |

### Outfit - NAVIGATE (Caribbean Pirate; Treasure Hunter)

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | European Male Sailor Uniform (`IDName00000659`) | DF 3 | 1 | shop: Tailor @1024001 | European Male Sailor Uniform DF 3 | DF 3-3 (0.70 NAVIGATE line, plain-best variant ≤5) | OK |
| 11-20 | Female Carol Robe (Ordinary) (`ZZB001846`) | DF 9 HP 44 SP 17 | 15 | quest: quest 752 "The First Order" ML1 | European Male Sail-controller Uniform DF 6 | DF 6-6 (0.70 NAVIGATE line, plain-best variant ≤15) | OK |
| 21-30 | Male Steel Tooth Ship Captain Uniform(Ordinary) (`ZZB001017`) | DF 17 HP 87 SP 27 | 25 | quest: quest 810 "A member of Ares Warrior Alliance" ML20 (choice) | Male Helmsman Uniform DF 13 | DF 13-13 (0.70 NAVIGATE line, plain-best variant ≤25) | OK |
| 31-40 | Male Cannon Operator Uniform (`IDName00000689`) | DF 24 | 31 | shop: Tailor (Jeronimo) @1036001 | Male Cannon Operator Uniform DF 24 | DF 24-24 (0.70 NAVIGATE line, plain-best variant ≤35) | OK |
| 41-50 | Male Jackal Ship Captain's Uniform(Ordinary) (`ZZB001019`) | DF 45 HP 187 SP 50 | 45 / 48 | quest: quest 841 "Zeus' Avatar" ML48 (choice) | Male Boatswain Uniform DF 38 | DF 38-38 (0.70 NAVIGATE line, plain-best variant ≤45) | OK |
| 51-60 | Male Falcon Ship Captain's Uniform(Superior) (`ZZB001034`) | DF 73 HP 244 SP 95 | 55 / 57 | quest: quest 847 "Empire Force's Appeal: Medicine" ML57 (choice) | Male First Mate Uniform DF 55 | DF 55-55 (0.70 NAVIGATE line, plain-best variant ≤55) | OK |
| 61-70 | Male Tiger Ship Captain's Uniform(Superior) (`ZZB001035`) | DF 99 HP 290 SP 116 | 65 | quest: quest 853 "Rewards from Adventurers Alliance: Elf-tighter" ML64 (choice) | Male Deputy Captain Uniform DF 77 | DF 77-77 (0.70 NAVIGATE line, plain-best variant ≤65) | OK |
| 71-80 | Male Skeleton Ship Captain's Uniform(Superior) (`ZZB001036`) | DF 129 HP 345 SP 145 | 75 | quest: quest 864 "Fighting with Elite" ML75 (choice) | Male Captain Uniform DF 101 | DF 101-101 (0.70 NAVIGATE line, plain-best variant ≤75) | OK |
| 81-90 | Male Admiral Uniform (`IDName00000747`) | DF 130 | 81 | craft: SKILL_SEWING 81 | Male Captain Uniform DF 101 | DF 130-130 (0.70 NAVIGATE line, plain-best variant ≤85) | OK |
| 91-100 | Male Hades Ship Captain's Uniform(Superior) (`ZZB001038`) | DF 199 HP 474 SP 228 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | Male Captain Uniform DF 101 | DF 173-173 (0.70 NAVIGATE line, plain-best variant ≤95) | OVER_CURVE |
| 101-110 | Male Hades Ship Captain's Uniform(Superior) (`ZZB001038`) | DF 199 HP 474 SP 228 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | Male Captain Uniform DF 101 | DF 173-173 (0.70 NAVIGATE line, plain-best variant ≤99) | NO_NEW_IN_BAND, OVER_CURVE, ABOVE_0.70_CONTENT |
| 111-120 | Male Hades Ship Captain's Uniform(Superior) (`ZZB001038`) | DF 199 HP 474 SP 228 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | Male Captain Uniform DF 101 | DF 173-173 (0.70 NAVIGATE line, plain-best variant ≤99) | NO_UPGRADE, OVER_CURVE, ABOVE_0.70_CONTENT |

### Hat - NAVIGATE (Caribbean Pirate; Treasure Hunter)

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Female Sailor Hat (`IDName00000531`) | DF 1 HP 15 SP 15 | 1 | shop: Tailor @1024001 | Female Sailor Hat DF 1 HP 15 SP 15 | DF 1-1 (0.70 NAVIGATE line, plain-best variant ≤5) | OK |
| 11-20 | Male Sail-controller Hat (`IDName00000504`) | DF 2 HP 30 SP 30 | 11 | shop: Tailor (Nasir) @1030001 | Male Sail-controller Hat DF 2 HP 30 SP 30 | DF 2-2 (0.70 NAVIGATE line, plain-best variant ≤15) | OK |
| 21-30 | Helmsman Hat (`IDName00000507`) | DF 3 HP 45 SP 45 | 21 | shop: Tailor (Lorenzo) @1018001 | Helmsman Hat DF 3 HP 45 SP 45 | DF 3-3 (0.70 NAVIGATE line, plain-best variant ≤25) | OK |
| 31-40 | Male Cannon Operator Hat (`IDName00000510`) | DF 6 HP 60 SP 60 | 31 | shop: Tailor (Jeronimo) @1036001 | Male Cannon Operator Hat DF 6 HP 60 SP 60 | DF 6-6 (0.70 NAVIGATE line, plain-best variant ≤35) | OK |
| 41-50 | Male Boatswain Hat (`IDName00000513`) | DF 9 HP 75 SP 75 | 41 | shop: Tailor (Gregorio) @1037001 | Male Boatswain Hat DF 9 HP 75 SP 75 | DF 9-9 (0.70 NAVIGATE line, plain-best variant ≤45) | OK |
| 51-60 | Male Falcon Ship Captain's Hat(Ordinary) (`ZZB001062`) | DF 16 HP 40 SP 11 | 55 / 58 | quest: quest 848 "Warriors' Confrontation" ML58 (choice) | Male First Mate Hat DF 14 HP 90 SP 90 | DF 14-14 (0.70 NAVIGATE line, plain-best variant ≤55) | OK |
| 61-70 | Male Deputy Captain Hat (`IDName00000519`) | DF 19 HP 105 SP 105 | 61 | shop: Items Store (Gabriel) @1035001 | Male Deputy Captain Hat DF 19 HP 105 SP 105 | DF 19-19 (0.70 NAVIGATE line, plain-best variant ≤65) | OK |
| 71-80 | Male Captain Hat (`IDName00000522`) | DF 25 HP 120 SP 120 | 71 | shop: Items Store (Pili) @1042002 | Male Captain Hat DF 25 HP 120 SP 120 | DF 25-25 (0.70 NAVIGATE line, plain-best variant ≤75) | OK |
| 81-90 | Male Admiral Hat (`IDName00000525`) | DF 32 HP 135 SP 135 | 81 | craft: SKILL_SEWING 81 | Male Captain Hat DF 25 HP 120 SP 120 | DF 32-32 (0.70 NAVIGATE line, plain-best variant ≤85) | OK |
| 91-100 | Male Hades Ship Captain's Hat(Superior) (`ZZB001080`) | DF 46 HP 115 SP 55 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | Male Captain Hat DF 25 HP 120 SP 120 | DF 40-40 (0.70 NAVIGATE line, plain-best variant ≤95) | OK |
| 101-110 | Male Hades Ship Captain's Hat(Superior) (`ZZB001080`) | DF 46 HP 115 SP 55 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | Male Captain Hat DF 25 HP 120 SP 120 | DF 40-40 (0.70 NAVIGATE line, plain-best variant ≤99) | NO_NEW_IN_BAND, ABOVE_0.70_CONTENT |
| 111-120 | Male Hades Ship Captain's Hat(Superior) (`ZZB001080`) | DF 46 HP 115 SP 55 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | Male Captain Hat DF 25 HP 120 SP 120 | DF 40-40 (0.70 NAVIGATE line, plain-best variant ≤99) | NO_UPGRADE, ABOVE_0.70_CONTENT |

### Outfit - SPEECHCRAFT (Armed Businessman)

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Male Navy officer Uniform (`IDName_XZB001021`) | DF 10 HP 50 | 5 | craft: SKILL_SEWING 5 drawing IDName_XDJ001079 | Male Peddler Dress DF 3 | DF 3-10 (0.70 SPEECHCRAFT line, plain-best variant ≤5) | OK |
| 11-20 | Male Navy Ensign Uniform (`IDName_XZB001023`) | DF 20 HP 100 | 15 | craft: SKILL_SEWING 15 drawing IDName_XDJ001080 | Male Vendor Suit DF 6 | DF 6-20 (0.70 SPEECHCRAFT line, plain-best variant ≤15) | OK |
| 21-30 | Male Navy Lieutenant, Junior Grade Uniform (`IDName_XZB001025`) | DF 40 HP 150 | 25 | craft: SKILL_SEWING 25 | Male Merchant Suit DF 13 | DF 13-40 (0.70 SPEECHCRAFT line, plain-best variant ≤25) | OK |
| 31-40 | Male Navy Lieutenant Uniform (`IDName_XZB001027`) | DF 60 HP 200 | 35 | craft: SKILL_SEWING 35 drawing IDName_XDJ001082 | Male Merchant Suit DF 13 | DF 24-60 (0.70 SPEECHCRAFT line, plain-best variant ≤35) | OK |
| 41-50 | Male Emerald Armor (Ordinary) (`ZZB001355`) | DF 80 HP 335 SP 89 | 45 / 48 | quest: quest 841 "Zeus' Avatar" ML48 (choice) | Male Magnate Dress DF 38 | DF 38-80 (0.70 SPEECHCRAFT line, plain-best variant ≤45) | OK |
| 51-60 | Male Sapphire Armor (Superior) (`ZZB001370`) | DF 115 HP 382 SP 148 | 55 / 57 | quest: quest 847 "Empire Force's Appeal: Medicine" ML57 (choice) | Male Tycoon Dress DF 55 | DF 55-100 (0.70 SPEECHCRAFT line, plain-best variant ≤55) | OVER_CURVE |
| 61-70 | Male Topaz Armor (Superior) (`ZZB001371`) | DF 138 HP 402 SP 160 | 65 | quest: quest 853 "Rewards from Adventurers Alliance: Elf-tighter" ML64 (choice) | Male Plutocrat Dress DF 77 | DF 77-120 (0.70 SPEECHCRAFT line, plain-best variant ≤65) | OK |
| 71-80 | Male Rube Armor (Superior) (`ZZB001372`) | DF 161 HP 429 SP 180 | 75 | quest: quest 864 "Fighting with Elite" ML75 (choice) | Male Trader Dress DF 101 | DF 101-140 (0.70 SPEECHCRAFT line, plain-best variant ≤75) | OK |
| 81-90 | Male Rube Armor (Superior) (`ZZB001372`) | DF 161 HP 429 SP 180 | 75 | quest: quest 864 "Fighting with Elite" ML75 (choice) | Male Economist Dress DF 130 | DF 130-160 (0.70 SPEECHCRAFT line, plain-best variant ≤85) | OK |
| 91-100 | Male Silk Manteau (Superior) (`ZZB001374`) | DF 207 HP 493 SP 238 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | Male Economist Dress DF 130 | DF 161-180 (0.70 SPEECHCRAFT line, plain-best variant ≤95) | OVER_CURVE |
| 101-110 | Male Silk Manteau (Superior) (`ZZB001374`) | DF 207 HP 493 SP 238 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | Male Economist Dress DF 130 | DF 161-180 (0.70 SPEECHCRAFT line, plain-best variant ≤99) | NO_NEW_IN_BAND, OVER_CURVE, ABOVE_0.70_CONTENT |
| 111-120 | Male Silk Manteau (Superior) (`ZZB001374`) | DF 207 HP 493 SP 238 | 95 | quest: quest 877 "The Adult Ceremony" ML90 (choice) | Male Economist Dress DF 130 | DF 161-180 (0.70 SPEECHCRAFT line, plain-best variant ≤99) | NO_UPGRADE, OVER_CURVE, ABOVE_0.70_CONTENT |

### Hat - SPEECHCRAFT (Armed Businessman)

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Male Peddler Hat (`IDName00000502`) | DF 1 SP 30 | 1 | shop: Tailor @1024001 | Male Peddler Hat DF 1 SP 30 | DF 1-1 (0.70 SPEECHCRAFT line, plain-best variant ≤5) | OK |
| 11-20 | Male Vendor Hat (`IDName00000505`) | DF 2 SP 60 | 11 | craft: SKILL_SEWING 11 | Male Peddler Hat DF 1 SP 30 | DF 2-2 (0.70 SPEECHCRAFT line, plain-best variant ≤15) | OK |
| 21-30 | Male Merchant Hat (`IDName00000508`) | DF 3 SP 90 | 21 | shop: Tailor (Ismail) @1033001 | Male Merchant Hat DF 3 SP 90 | DF 3-3 (0.70 SPEECHCRAFT line, plain-best variant ≤25) | OK |
| 31-40 | Merchant Prince Hat (`IDName00000511`) | DF 6 SP 120 | 31 | shop: Tailor (Adao) @1011001 | Merchant Prince Hat DF 6 SP 120 | DF 6-6 (0.70 SPEECHCRAFT line, plain-best variant ≤35) | OK |
| 41-50 | Male Magnate Hat (`IDName00000514`) | DF 9 SP 150 | 41 | craft: SKILL_SEWING 41 drawing IDName00003805 | Merchant Prince Hat DF 6 SP 120 | DF 9-9 (0.70 SPEECHCRAFT line, plain-best variant ≤45) | OK |
| 51-60 | Male Sapphire Headdress (Ordinary) (`ZZB001398`) | DF 16 HP 40 SP 11 | 55 / 58 | quest: quest 848 "Warriors' Confrontation" ML58 (choice) | Male Tycoon Hat DF 14 SP 180 | DF 14-14 (0.70 SPEECHCRAFT line, plain-best variant ≤55) | OK |
| 61-70 | Male Plutocrat Hat (`IDName00000520`) | DF 19 SP 210 | 61 | shop: Items Store (Jochem) @1008001 | Male Plutocrat Hat DF 19 SP 210 | DF 19-19 (0.70 SPEECHCRAFT line, plain-best variant ≤65) | OK |
| 71-80 | Male Trader Hat (`IDName00000523`) | DF 24 SP 240 | 71 | shop: Items Store (Yahya) @1050002 | Male Trader Hat DF 24 SP 240 | DF 24-24 (0.70 SPEECHCRAFT line, plain-best variant ≤75) | OK |
| 81-90 | Male Economist Hat (`IDName00000526`) | DF 32 SP 270 | 81 | shop: Items Store (Salim) @1045002 | Male Economist Hat DF 32 SP 270 | DF 32-32 (0.70 SPEECHCRAFT line, plain-best variant ≤85) | OK |
| 91-100 | Male Silk Headdress (Superior) (`ZZB001416`) | DF 46 HP 127 SP 35 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | Male Economist Hat DF 32 SP 270 | DF 40-40 (0.70 SPEECHCRAFT line, plain-best variant ≤95) | OK |
| 101-110 | Male Silk Headdress (Superior) (`ZZB001416`) | DF 46 HP 127 SP 35 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | Male Economist Hat DF 32 SP 270 | DF 40-40 (0.70 SPEECHCRAFT line, plain-best variant ≤99) | NO_NEW_IN_BAND, ABOVE_0.70_CONTENT |
| 111-120 | Male Silk Headdress (Superior) (`ZZB001416`) | DF 46 HP 127 SP 35 | 95 / 100 | quest: quest 878 "Transcend the fabric of space and time" ML100 (choice) | Male Economist Hat DF 32 SP 270 | DF 40-40 (0.70 SPEECHCRAFT line, plain-best variant ≤99) | NO_UPGRADE, ABOVE_0.70_CONTENT |

### Badge (all (needs SKILL_HAND))

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Pig Iron Badge(Ordinary) (`EspRes001079`) | AT 5/DF 7/HP 224 | 3 | quest: quest 750 "Businessman's First Try" ML1 | none | AT 5/DF 7/HP 224 (BBO quest jewellery) | OK |
| 11-20 | Bronze Badge(Ordinary) (`EspRes001080`) | AT 7/DF 10/HP 269 | 13 | quest: quest 762 "Genoa is seeking help 2" ML1 | none | AT 6/DF 8/HP 264 (BBO quest jewellery) | OK |
| 21-30 | Bronze Badge(Ordinary) (`EspRes001080`) | AT 7/DF 10/HP 269 | 13 | quest: quest 762 "Genoa is seeking help 2" ML1 | none | AT 8/DF 10/HP 313 (BBO quest jewellery) | NO_NEW_IN_BAND |
| 31-40 | Tungsten Steel Badge(Ordinary) (`EspRes001082`) | AT 15/DF 19/HP 388 | 33 | quest: quest 816 "Researches on Bears" ML32 (choice) | none | AT 9/DF 12/HP 357 (BBO quest jewellery) | OVER_CURVE |
| 41-50 | Tungsten Steel Badge(Ordinary) (`EspRes001082`) | AT 15/DF 19/HP 388 | 33 | quest: quest 816 "Researches on Bears" ML32 (choice) | none | AT 11/DF 15/HP 399 (BBO quest jewellery) | NO_NEW_IN_BAND |
| 51-60 | Tungsten Steel Badge(Ordinary) (`EspRes001082`) | AT 15/DF 19/HP 388 | 33 | quest: quest 816 "Researches on Bears" ML32 (choice) | none | AT 13/DF 18/HP 479 (BBO quest jewellery) | NO_UPGRADE |
| 61-70 | Tungsten Steel Badge(Ordinary) (`EspRes001082`) | AT 15/DF 19/HP 388 | 33 | quest: quest 816 "Researches on Bears" ML32 (choice) | none | AT 16/DF 21/HP 568 (BBO quest jewellery) | NO_UPGRADE |
| 71-80 | Tungsten Steel Badge(Ordinary) (`EspRes001082`) | AT 15/DF 19/HP 388 | 33 | quest: quest 816 "Researches on Bears" ML32 (choice) | none | AT 19/DF 26/HP 689 (BBO quest jewellery) | NO_UPGRADE, BELOW_CURVE |
| 81-90 | Tungsten Steel Badge(Ordinary) (`EspRes001082`) | AT 15/DF 19/HP 388 | 33 | quest: quest 816 "Researches on Bears" ML32 (choice) | none | AT 22/DF 31/HP 818 (BBO quest jewellery) | NO_UPGRADE, BELOW_CURVE |
| 91-100 | Tungsten Steel Badge(Ordinary) (`EspRes001082`) | AT 15/DF 19/HP 388 | 33 | quest: quest 816 "Researches on Bears" ML32 (choice) | none | AT 27/DF 36/HP 966 (BBO quest jewellery) | BELOW_CURVE |
| 101-110 | Rwan's amulet (`EspRes000208`) | AT 40/DF 50/HP 1000 | 110 | instance: Taskmaster Rowan L100 @1601020 [Hurricane Island] 35% | none | AT 28/DF 38/HP 1012 (BBO quest jewellery, top at 93-95) | OVER_CURVE, ABOVE_0.70_CONTENT |
| 111-120 | Dark Gold Badge(Superior) (`EspRes001088`) | AT 43/DF 58/HP 1157 | 93 / 120 | quest: quest 880 "Great Crusade" ML120 | none | AT 28/DF 38/HP 1012 (BBO quest jewellery, top at 93-95) | OVER_CURVE, ABOVE_0.70_CONTENT |

### Necklace (all (needs SKILL_HAND))

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Pig Iron Pendant(Ordinary) (`EspRes001027`) | AT 5/DF 7/HP 224 | 3 | quest: quest 746 "Collect Special Plants" ML1 | none | AT 5/DF 7/HP 224 (BBO quest jewellery) | OK |
| 11-20 | Bronze Pendant(Ordinary) (`EspRes001028`) | AT 7/DF 10/HP 269 | 13 | quest: quest 759 "Enhance Morale 2" ML1 | none | AT 6/DF 8/HP 264 (BBO quest jewellery) | OK |
| 21-30 | Silver Pendant(Ordinary) (`EspRes001029`) | AT 10/DF 14/HP 323 | 23 | quest: quest 804 "Missing Goods" ML0 (choice) | none | AT 8/DF 10/HP 313 (BBO quest jewellery) | OK |
| 31-40 | Silver Pendant(Ordinary) (`EspRes001029`) | AT 10/DF 14/HP 323 | 23 | quest: quest 804 "Missing Goods" ML0 (choice) | none | AT 9/DF 12/HP 357 (BBO quest jewellery) | NO_NEW_IN_BAND |
| 41-50 | Gold Pendant(Ordinary) (`EspRes001031`) | AT 17/DF 23/HP 465 | 43 | quest: quest 830 "Carnival's PreparationII" ML20 (choice) | none | AT 11/DF 15/HP 399 (BBO quest jewellery) | OVER_CURVE |
| 51-60 | Purple Necklace(Ordinary) (`EspRes001032`) | AT 21/DF 28/HP 558 | 53 / 54 | quest: quest 844 "Gathering the pieces of Open-sea Treasure Map" ML54 (choice) | none | AT 13/DF 18/HP 479 (BBO quest jewellery) | OVER_CURVE |
| 61-70 | Dark Necklace(Superior) (`EspRes001033`) | AT 25/DF 33/HP 670 | 63 | quest: quest 870 "Revenge" ML63 (choice) | none | AT 16/DF 21/HP 568 (BBO quest jewellery) | OVER_CURVE |
| 71-80 | Dark Necklace(Superior) (`EspRes001033`) | AT 25/DF 33/HP 670 | 63 | quest: quest 870 "Revenge" ML63 (choice) | none | AT 19/DF 26/HP 689 (BBO quest jewellery) | NO_NEW_IN_BAND |
| 81-90 | Dark Necklace(Superior) (`EspRes001033`) | AT 25/DF 33/HP 670 | 63 | quest: quest 870 "Revenge" ML63 (choice) | none | AT 22/DF 31/HP 818 (BBO quest jewellery) | NO_UPGRADE |
| 91-100 | Dark Necklace(Superior) (`EspRes001033`) | AT 25/DF 33/HP 670 | 63 | quest: quest 870 "Revenge" ML63 (choice) | none | AT 27/DF 36/HP 966 (BBO quest jewellery) | OK |
| 101-110 | Lens's eye (`EspRes000209`) | AT 40/DF 50/HP 1000 | 110 | instance: Lizard man Lens L105 @1601021 [Hurricane Island] 35% | none | AT 28/DF 38/HP 1012 (BBO quest jewellery, top at 93-95) | OVER_CURVE, ABOVE_0.70_CONTENT |
| 111-120 | Dark Gold Necklace(Superior) (`EspRes001036`) | AT 43/DF 58/HP 1157 | 93 / 120 | quest: quest 880 "Great Crusade" ML120 | none | AT 28/DF 38/HP 1012 (BBO quest jewellery, top at 93-95) | OVER_CURVE, ABOVE_0.70_CONTENT |

### Ring (all (needs SKILL_HAND))

| Band | Best obtainable (key) | Stat | Req / eff. | Source | Best NPC-shop item | Curve (0.70) | Flags |
|---|---|---|---|---|---|---|---|
| 1-10 | Iron Ring(Ordinary) (`EspRes001001`) | AT 4/DF 6/HP 168 | 3 | quest: quest 742 "Delicious Seafood" ML1 | none | AT 5/DF 7/HP 224 (BBO quest jewellery) | BELOW_CURVE |
| 11-20 | Bronze Ring(Ordinary) (`EspRes001002`) | AT 6/DF 8/HP 202 | 13 | quest: quest 754 "Business Knowledge" ML1 | none | AT 6/DF 8/HP 264 (BBO quest jewellery) | OK |
| 21-30 | Bronze Ring(Ordinary) (`EspRes001002`) | AT 6/DF 8/HP 202 | 13 | quest: quest 754 "Business Knowledge" ML1 | none | AT 8/DF 10/HP 313 (BBO quest jewellery) | NO_NEW_IN_BAND, BELOW_CURVE |
| 31-40 | Bronze Ring(Ordinary) (`EspRes001002`) | AT 6/DF 8/HP 202 | 13 | quest: quest 754 "Business Knowledge" ML1 | none | AT 9/DF 12/HP 357 (BBO quest jewellery) | NO_UPGRADE, BELOW_CURVE |
| 41-50 | Bronze Ring(Ordinary) (`EspRes001002`) | AT 6/DF 8/HP 202 | 13 | quest: quest 754 "Business Knowledge" ML1 | none | AT 11/DF 15/HP 399 (BBO quest jewellery) | NO_UPGRADE, BELOW_CURVE |
| 51-60 | Bronze Ring(Ordinary) (`EspRes001002`) | AT 6/DF 8/HP 202 | 13 | quest: quest 754 "Business Knowledge" ML1 | none | AT 13/DF 18/HP 479 (BBO quest jewellery) | NO_UPGRADE, BELOW_CURVE |
| 61-70 | Dark Ring(Superior) (`EspRes001007`) | AT 20/DF 27/HP 502 | 63 / 70 | quest: quest 859 "Motivational Quest" ML70 (choice) | none | AT 16/DF 21/HP 568 (BBO quest jewellery) | OK |
| 71-80 | Dark Ring(Superior) (`EspRes001007`) | AT 20/DF 27/HP 502 | 63 / 70 | quest: quest 859 "Motivational Quest" ML70 (choice) | none | AT 19/DF 26/HP 689 (BBO quest jewellery) | NO_NEW_IN_BAND |
| 81-90 | Dark Ring(Superior) (`EspRes001007`) | AT 20/DF 27/HP 502 | 63 / 70 | quest: quest 859 "Motivational Quest" ML70 (choice) | none | AT 22/DF 31/HP 818 (BBO quest jewellery) | NO_UPGRADE, BELOW_CURVE |
| 91-100 | Dark Ring(Superior) (`EspRes001007`) | AT 20/DF 27/HP 502 | 63 / 70 | quest: quest 859 "Motivational Quest" ML70 (choice) | none | AT 27/DF 36/HP 966 (BBO quest jewellery) | BELOW_CURVE |
| 101-110 | Inhumanity ring (`EspRes000210`) | AT 25/DF 35/HP 500 | 110 | instance: Taskmaster Rowan L100 @1601020 [Hurricane Island] 35% | none | AT 28/DF 38/HP 1012 (BBO quest jewellery, top at 93-95) | BELOW_CURVE, ABOVE_0.70_CONTENT |
| 111-120 | Inhumanity ring (`EspRes000210`) | AT 25/DF 35/HP 500 | 110 | instance: Taskmaster Rowan L100 @1601020 [Hurricane Island] 35% | none | AT 28/DF 38/HP 1012 (BBO quest jewellery, top at 93-95) | NO_NEW_IN_BAND, BELOW_CURVE, ABOVE_0.70_CONTENT |

## Appendix: Points Exchanger jewellery (quests 437-474, Evidence of Hunt DJ002263 at 25 % from any land monster)

| Item | Slot | Req | Stats | Quest | Tokens | x BBO curve at req |
|---|---|---|---|---|---|---|
| Exploring Finger Ring (`EspRes000419`) | Ring | 0 | AT 32/DF 0/HP 0 | 437 | 50 | 1.5x |
| Far-watching Necklace (`EspRes000420`) | Necklace | 0 | AT 0/DF 0/HP 330 | 438 | 100 | 0.6x |
| Fighting Necklace (`EspRes000427`) | Necklace | 0 | AT 50/DF 20/HP 600 | 460 | 700 | 4.5x |
| Fighting Amulet (`EspRes000428`) | Badge | 0 | AT 50/DF 20/HP 600 | 461 | 700 | 4.5x |
| Fighting Ring (`EspRes000429`) | Ring | 0 | AT 40/DF 10/HP 300 | 462 | 500 | 3.0x |
| Magical Defense Necklace (`EspRes000430`) | Necklace | 0 | AT 35/DF 60/HP 850 | 463 | 700 | 6.2x |
| Magical Defense Signet (`EspRes000431`) | Badge | 0 | AT 35/DF 60/HP 850 | 464 | 700 | 6.2x |
| Magical Defense Finger Ring (`EspRes000432`) | Ring | 0 | AT 25/DF 50/HP 550 | 465 | 500 | 4.6x |
| Starring Necklace (`EspRes000436`) | Necklace | 0 | AT 0/DF 0/HP 330 | 469 | 300 | 0.6x |
| Starring Signet (`EspRes000437`) | Badge | 0 | AT 0/DF 22/HP 0 | 470 | 300 | 1.0x |
| Starring Finger Ring (`EspRes000438`) | Ring | 0 | AT 32/DF 0/HP 0 | 471 | 200 | 1.5x |
| Favored Necklace (`EspRes000439`) | Necklace | 0 | AT 15/DF 60/HP 500 | 472 | 200 | 4.5x |
| Favored Signet (`EspRes000440`) | Badge | 0 | AT 15/DF 60/HP 500 | 473 | 200 | 4.5x |
| Favored Finger Ring (`EspRes000441`) | Ring | 0 | AT 10/DF 30/HP 250 | 474 | 150 | 2.4x |
| Thorned Necklace (`EspRes000421`) | Necklace | 95 | AT 0/DF 0/HP 300 | 439 | 700 | 0.1x |
| Thorned Amulet (`EspRes000422`) | Badge | 95 | AT 0/DF 20/HP 0 | 440 | 700 | 0.2x |
| Thorned Finger Ring (`EspRes000423`) | Ring | 95 | AT 29/DF 0/HP 0 | 441 | 500 | 0.3x |
| Defensive Necklace (`EspRes000424`) | Necklace | 95 | AT 20/DF 80/HP 850 | 457 | 300 | 1.3x |
| Defensive Signet (`EspRes000425`) | Badge | 95 | AT 20/DF 80/HP 850 | 458 | 300 | 1.3x |
| Defensive Finger Ring (`EspRes000426`) | Ring | 95 | AT 15/DF 40/HP 550 | 459 | 200 | 0.7x |
| Cursed Necklace (`EspRes000433`) | Necklace | 115 | AT 40/DF 70/HP 500 | 466 | 2000 | 1.2x |
| Cursed Signet (`EspRes000434`) | Badge | 115 | AT 40/DF 70/HP 500 | 467 | 2000 | 1.2x |
| Cursed Finger Ring (`EspRes000435`) | Ring | 115 | AT 30/DF 60/HP 250 | 468 | 1500 | 0.9x |

## Files

* Analysis scripts were run in the REPL only (no repo files touched). Inputs: data/game/{itemprops,items,npcs,monsters,recipes,quests,quest-hidden.csv,npc-hidden.csv,no-cash-shop,instances,seacombat}.json, data/game/generated/{items,strings,npcs,monsters,resources,recipes,quests,scenes,treasures}.json, src/OpenVCO.Bots/Knowledge/Crops070.cs, docs/gear-progression.md, docs/guides/professions.md.
