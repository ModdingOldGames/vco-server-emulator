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
