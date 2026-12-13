# VCO 0.70 gap research: v3 report

Every row has a `game_version` column first. Confidence follows your rules: **medium** = Chinese 2005–09 source or IGG 2007; **low** = later IGG builds (2015–2017 videos and wiki) or a name match that I translated myself.

## Sources found in this round
- **vc.woniu.com/2j/** is the developer Snail's own guide for the Chinese server (©2008) and the biggest find. It has:
  - land-monster tables for levels 1–100 (attack, defence, hit, dodge, drop lists);
  - captain and pirate-ship tables, including HP;
  - appraiser NPCs for each city;
  - shop stock for each city;
  - quest tables (novice, fishing, pirate/Tortue, costume, refining, special);
  - combat and skill rules;
  - discovery coordinates for grades 1–9.
- **hhsj.17173.com mission DB:** Merchant, Ares and Labour reward tables.
- **voyagecentury.fandom.com (2017 edits):**
  - 20 pirate bosses with HP, attack, defence, attack speed, hit and dodge;
  - 43 item tooltips;
  - stunt descriptions.
- **cyberly.org IGG English walkthrough (Jan–Feb 2007):** monsters for each port, basic rules, and 5 shell locations.

## Coverage of your lists (rows added this round)
- **Quests:**
  - Merchant 90 of 91; Ares 18 of 19; Labour 61 of 63.
  - Tortue City Part I: 17 of 22. Quests 58–60, 65 and 66 are not in the source.
  - Fishing Day 15 of 15; 1.14 refining 16 of 22; 1.15 White Dragon 5 of 5.
  - Novice Task 7 of 7; Mooncake 8 of 8; 1.9 Stunt 1; 1.10 Task 3; Costume Day 1; Newbie Guide 1 (low).
  - In total, the quest file now holds 435 distinct quest ids.
- **Monsters:**
  - 147 land monsters now have attack, defence, hit and dodge, matched to your English names (all but 3 woniu names are on your list).
  - 13 captain grades have **HP**. These are the same numbers the 2017 wiki gives for named bosses, so they look stable across versions.
  - 13 raider-ship grades have hull, sail and sailor counts.
  - 20 named pirate bosses come from the wiki.
  - 107 spawn-area rows come from the 2007 guide.
- **Drops:** about 440 woniu drop-list rows (items only, no chances), plus captain blueprint drops and ship-spoil drops.
- **NPCs:**
  - 35 appraisers (one per city, some placed inside the tavern).
  - 120 shop-stock rows (blacksmith, tailor, alchemist, item seller, shipyard) by city.
- **Discoveries:** 20 more grade 7–8 animals and plants with coordinates, and 23 shells with fishing ports. Both rest on my own name translation, so check them. A raw file holds all 393 woniu grade 1–5 entries.
- **Rules:** 27 new rows, including:
  - weapon-class traits (falchion +20% defence, axe −20%, gun −70%);
  - every stunt effect;
  - +10 HP per bare-hand level;
  - 10% team exp share;
  - boarding-fight mechanics;
  - how logbooks work;
  - trade price behaviour.
- **Items:** 43 wiki tooltips with stats, attack speed, durability and price. None of them are on your missing-items list, so their `item_key` is empty.

## Still not found
- **HP for ordinary land monsters.** No text source gives it. The only exact values are the 2015–16 video readings already in the file.
- **Drop chances.** I couldn't find the 2005 17173 table of drop chances for 137 monsters.
- **Exact formulas:** hit, dodge and crit. Weapon speed in seconds is also missing; the wiki gives melee 20 and gun 50, but the unit isn't stated.
- **Unmatched quests:** event quests (Christmas, Valentine, May 1st, 1.15 Activities, Instance Daily) and most Story rewards.
- **Discoveries:** most grade-1 antiques, the grade-10 shells, and the monster "species" discoveries.

## Sources that were blocked
- Baidu Tieba (CAPTCHA).
- The workspace proxy for 52pk/17173.
- The fandom wiki through WebFetch (it worked in the browser).
- vc.igg.com, which is offline. Its 2012 event pages on the Wayback Machine had nothing on 0.70.

## Update – more Chinese guides (52pk, 2004–2007)
- **Story quests:** the 2005-10-08 '鬼武者' table gives the silver, skill exp, reputation, friendship and titles for 27 steps of the main chain. It covers Alliance with Britain, Helpless Love, Seek for rare treasure, the tax quests, Fall in Love with a Stranger, Politics & religion, Venice's spices, the Venice carnival, Comprehensive war of Europe, the Genghis Khan treasure and Revival of Mongolia (5461000: 9,999,999 silver, 100,000 exp in each of 3 skills, 999 reputation). The 2004-11-25 and 2004-12-12 guides cover Jarolim, Valuable Artwork, Dagama's wish, Change of fate, Tears of the bullfighter and Enroll sailors. **The id matching is mine**; chain parts without an id in your list are marked.
- **Events:** Women's Day (id 92), the Epochal Renovation Ship (74–76), Spring Festival 2007, the 2007 fishing festival, and the Costume festival 139–144.
- **Items:** treasure-map named weapons and accessories with their skill/level requirements and stats (Damocles, India Glass Sword, Muramasa, Hammer of Thunder, Axe of Minotor, Timur/Mulan, Lion Heart, Crown of Thorns, Crystal Shoe…), plus Pilot, Patroller and Punisher suit defence and dodge.
- **Drops:** jewellery drops for 22 land bosses (2007-04-15).
- **Rules:** refining-stone success rates, Tortue cannon respawn, 11 sea-boss locations, ship speed vs sailors, wine origins, and a Shogun fight observation (~50% hit, 50–80 dmg).

## Update 2 – more 52pk guides (2004–2007)
- **Hurricane Island dungeon (2007-05-22 guide):** boss HP agrees with the video readings, which makes them stronger.
  - Rowan ≈300k (video 321,436); golden-pirate miner ≈30k (video 30,352); golden-pirate supervisor ≈60k.
  - Lizard man Lens ≈310k; Mutant stormy lizard ≈4k (video 4,036); Patty's summoned barbarian warriors ≈240k; Dante's skeleton form ≈650k.
  - Also boss skills, drops and the entry/key rules.
- **Merchant quests:** 2007 tables give silver, exp and reputation for about 40 guild quests.
  - Most match your values (Industry Revival, Aboriginals' Handicraft, Medical Study, Gaojia Opera, Base Renovation, Diplomatic Present).
  - **Two differ:** Medicine Purchase 75102 is 10,000,000 silver / 20,000,000 exp (you have 4.5M / 9M); Plantation Expansion 74102 is 8,000,000 silver (you have 80,000,000).
- **Adventurer quests:** 2007-11-30 list gives the silver/exp/rep for 15 explorer quests. These are far higher than your values for the same ids (e.g. Pompeii and Salamanca, 95003: 540,000 silver / 134,640 exp vs your 1,440 / 6,300).
- **Labour quests:** 2007-11-30 list confirms 85001, 84304, 84502, 84401 and 85702; Sailing Preparation 80802 pays 100,000 (you have 150,000).
- **Events:** the Mid-Autumn 2007 mooncake recipes and items (ids 192–199), the Christmas 2006 elk quest (id 72: 10,000,000 silver, 20,000 rep, Christmas suit), and Certification of Aid A–D / Handicraftsman in Misfortune (67–71).
- **Story:** the Bordeaux chains (grapes, inferior wine, witch hunt), the ten-pearl chain, the Genghis Khan betrayal branch (20,000,000).
- **NPCs:** about 105 story-quest NPC positions, some with coordinates.
- **Drops:** full drop lists for 17 land bosses, and drops and respawn times for 14 sea bosses plus 6 patrol bosses.

## Update 3 – official Snail (vc.woniu.com) task encyclopedia + 52pk news
- **Adventurer (explorer) quests:** 168 of your 170 matched to the official 探盟任务 table (by city group + order – please spot-check). Official rewards are far higher than your values (e.g. 90101 Surtsey: 18,000 silver / 7,480 mobility exp / 200 rep vs your 800 / 3,750). Descriptions give rough sea coordinates for many targets → ~180 discovery-location rows.
- **Provenance finding:** 38 of 46 sampled Merchant quests in your list exactly match the official 商会任务 table – your Merchant values look sourced, not guessed.
- **Ares:** 15 of 19 matched (most match your values; differences: 64201 Cape Town stone golems 300,000 not 400,000; 65601/65602 Edo quests 3,000,000 and 1,500,000 silver).
- **Tortue City quests 45–64:** exact trade-voucher costs and rewards (Skull/Devil/Azrael sets, skill books, Flying Tiger set).
- **Labour newbie tasks** 824xx–832xx: official silver 3,000–10,000 per task (your 200–500).
- **Fishing Day 2007:** sturgeon 100 → 15,000,000 (matches 102), point values, success 40%→100% by Fishing level, flesh exchange choices.
- Inshore-fishing table by port (shell discoveries), Hurricane Island dungeon quests, treasure-trial quests, extra drops (Original Fox Devil, Jeju/Ulleung guardians).
- **Story chain (official table):** 62 rows with the official multi-step reward strings for nearly every story chain (Great Footprints, Galileo, Rampant pirates, Ambition to Venice branches, Comprehensive war A/B routes, Genghis Khan, Revival of Mongolia…). Multi-step rewards are kept verbatim in Chinese in the notes (not split, to avoid guessing which step is which id).
