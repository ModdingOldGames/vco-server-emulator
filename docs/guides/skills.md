---
id: skills
title: Skills
category: Character
order: 40
related: [guide:professions, guide:character-stats, guide:land-combat, guide:sea-combat, guide:gathering, guide:crafting, guide:trading, npc:100]
summary: Every skill and what it does, skill levels and EXP, promotion past level 31, special skills and their points, skill titles and the Skill Tutors.
---

# Skills

Skills are the heart of your character. There are no character classes: you become a swordsman, a merchant or a
blacksmith by training that skill. Each skill rises from level 1 by use, and each has its own special skills.

![The skill window](shot:skills-window.png)

## The skill families

| Family | Skills | Trained by |
|---|---|---|
| Basic | [[skill:SKILL_NAVIGATE\|Voyage]], [[skill:SKILL_SEABATTLE\|Sea Battle]], [[skill:SKILL_SPEECHCRAFT\|Eloquence]], [[skill:SKILL_HAND\|Bare-handed Fighting]] | sailing, sea battles, trading, fighting |
| Fighting | [[skill:SKILL_SWORD\|Sword-playing]], [[skill:SKILL_FALCHION\|Falchion-playing]], [[skill:SKILL_AXE\|Axe-playing]], [[skill:SKILL_SHOT\|Shooting]] | hitting monsters with that weapon |
| Support | [[skill:SKILL_LEECHCRAFT\|Medicine]] | healing with potions and skills |
| Gathering | [[skill:SKILL_LUMBER\|Timber-felling]], [[skill:SKILL_MINING\|Mining]], [[skill:SKILL_PLANTING\|Planting]], [[skill:SKILL_HALIEUTICS\|Fishing]] | gathering resources, growing crops |
| Crafting | [[skill:SKILL_FOUNDRY\|Foundry]], [[skill:SKILL_SEWING\|Sewing]], [[skill:SKILL_ALCHEMY\|Alchemy]], [[skill:SKILL_SHIPBUILDING\|Ship-building]] | making items from recipes |

What each skill does for you:

- **Voyage** - sailing; its special skills speed your ship up and help you catch or escape others.
- **Sea Battle** - ship combat: cannon fire, ramming and boarding.
- **Eloquence** - trade: higher-level goods, better prices, selling from a stall.
- **Bare-handed Fighting** - your body: +10 max HP a level, and dodge and defence when you fight without a weapon.
- **Sword / Falchion / Axe / Shooting** - attack and hit rating with that weapon (see [[guide:land-combat|Land combat]]).
- **Medicine** - +10 max SP a level, stronger healing, poisons and rage.
- **Gathering skills** - what you can gather and how much you can carry.
- **Crafting skills** - which recipes you can make and how often they succeed.

## Learning a skill

New skills are taught by a **Skill Tutor** - there is one in nearly every city, e.g. [[npc:100|the Skill Tutor]] in
[[scene:1024001|Athens City]]. Each lesson costs 1,000 silver *(BBO)*. A few skills need another skill first.

<!-- gen:skills-lessons -->
| Skill | New captains have it | Lesson | Needs | The tutor also gives |
|---|---|---|---|---|
| [[skill:SKILL_NAVIGATE\|Voyage]] | yes, already promoted |  |  |  |
| [[skill:SKILL_SEABATTLE\|Sea Battle]] | yes |  |  |  |
| [[skill:SKILL_SPEECHCRAFT\|Eloquence]] | yes |  |  |  |
| [[skill:SKILL_HAND\|Bare-handed Fighting]] | yes |  |  |  |
| [[skill:SKILL_SWORD\|Sword-playing]] | yes (for the starter weapon) |  |  |  |
| [[skill:SKILL_MINING\|Mining]] |  | 1,000 silver |  | [[item:IDName00003397\|Inferior Pickaxe]], special skill Ore Study level 1 |
| [[skill:SKILL_LUMBER\|Timber-felling]] |  | 1,000 silver |  | [[item:IDName00003400\|Inferior Timber-felling Axe]], special skill Log Study level 1 |
| [[skill:SKILL_PLANTING\|Planting]] |  | 1,000 silver |  | [[item:IDName00003403\|Inferior Hoe]], special skill Botany Study level 1 |
| [[skill:SKILL_HALIEUTICS\|Fishing]] |  | 1,000 silver |  | [[item:IDName00003395\|Inferior Fishing Net]] |
| [[skill:SKILL_FOUNDRY\|Foundry]] |  | 1,000 silver | Mining level 5 | [[item:IDName00003406\|Inferior Hammer]], its first recipe drawing |
| [[skill:SKILL_ALCHEMY\|Alchemy]] |  | 1,000 silver | Planting level 3 | [[item:IDName00003685\|Inferior Vessel]], its first recipe drawing |
| [[skill:SKILL_SEWING\|Sewing]] |  | 1,000 silver | Planting level 5 | [[item:IDName00003703\|Inferior Sewing Kit]], its first recipe drawing |
| [[skill:SKILL_SHIPBUILDING\|Ship-building]] |  | 1,000 silver |  | [[item:IDName00003406\|Inferior Hammer]], its first recipe drawing |
| [[skill:SKILL_FALCHION\|Falchion-playing]] |  | 1,000 silver |  |  |
| [[skill:SKILL_AXE\|Axe-playing]] |  | 1,000 silver |  |  |
| [[skill:SKILL_SHOT\|Shooting]] |  | 1,000 silver |  |  |
| [[skill:SKILL_LEECHCRAFT\|Medicine]] |  | 1,000 silver | any fighting skill at level 4 |  |
<!-- /gen -->

## Skill levels and EXP

**EXP to the next level = 50 x (level + 1)^3** *(est.)*. So level 1 to 2 costs 400 EXP, level 30 to 31 about 1.5
million.

<!-- gen:skills-exp 10 -->
| Skill level | EXP to the next level | Total EXP to reach it |
|---|---|---|
| 1 | 400 | 0 |
| 2 | 1,350 | 400 |
| 3 | 3,200 | 1,750 |
| 4 | 6,250 | 4,950 |
| 5 | 10,800 | 11,200 |
| 10 | 66,550 | 151,200 |
| 20 | 463,050 | 2,204,950 |
| 30 | 1,489,550 | 10,811,200 |
| 31 | 1,638,400 | 12,300,750 |
| 40 | 3,446,050 | 33,619,950 |
| 50 | 6,632,550 | 81,281,200 |
| 60 | 11,349,050 | 167,444,950 |
| 70 | 17,895,550 | 308,761,200 |
| 80 | 26,572,050 | 524,879,950 |
| 90 | 37,678,550 | 838,451,200 |
| 100 | 51,515,050 | 1,275,124,950 |
| 110 | 68,381,550 | 1,863,551,200 |
| 120 | top level | 2,635,379,950 |
<!-- /gen -->

Where skill EXP comes from:

| Skill | You earn EXP by |
|---|---|
| Fighting skills | every blow: (damage dealt / the monster's max HP) x its kill EXP, plus its full kill EXP for the killing blow - a solo kill pays about twice its kill EXP |
| Bare-handed Fighting | fighting bare-handed, and 80 % of the EXP your weapon skill earns while you fight armed |
| Voyage | every 10 s at sea while you move (or are on the open ocean) with provisions aboard; discoveries and surveys |
| Sea Battle | 5 EXP per point of damage your ship deals, plus a reward for each ship you defeat |
| Eloquence | 10 EXP per silver of profit when you sell trade goods |
| Medicine | 5 EXP per HP or SP your lasting potions restore |
| Gathering and crafting | every success; a failure pays a quarter (table below) |
| Any skill | quest rewards |

Gathering, planting and crafting EXP by the level of what you gather or make:

<!-- gen:skills-work-exp 10 -->
| Level of the resource or recipe | EXP on success | EXP on failure |
|---|---|---|
| 1 | 792 | 198 |
| 2 | 1,781 | 445 |
| 3 | 2,854 | 713 |
| 4 | 3,929 | 982 |
| 5 | 5,004 | 1,251 |
| 6 | 6,052 | 1,513 |
| 7 | 7,017 | 1,754 |
| 8 | 7,921 | 1,980 |
| 9 | 8,789 | 2,197 |
| 10 | 9,618 | 2,404 |
<!-- /gen -->

Voyage EXP per sailing tick grows with the level of your ship once you leave the coastal waters:

<!-- gen:skills-voyage-exp -->
| Ship | Voyage EXP every 10 s | Adventure ship |
|---|---|---|
| Starter ship, or any ship offshore | 50 | 50 |
| Level 1 ship on the high seas | 103 | 309 |
| Level 2 ship on the high seas | 232 | 695 |
| Level 3 ship on the high seas | 371 | 1,113 |
| Level 4 ship on the high seas | 511 | 1,533 |
| Level 5 ship on the high seas | 651 | 1,952 |
| Level 6 ship on the high seas | 771 | 2,312 |
| Level 7 ship on the high seas | 891 | 2,672 |
| Level 8 ship on the high seas | 1,011 | 3,032 |
| Level 9 ship on the high seas | 1,130 | 3,391 |
| Level 10 ship on the high seas | 1,250 | 3,751 |
<!-- /gen -->

EXP buffs can at most double what you earn. EXP you earn in a non-fighting skill also counts towards your profession
level (see [[guide:professions|Professions]]).

## Promotion: going past level 31

A skill stops at **level 31**. The message "Visit a Skill Tutor to open its second phase" tells you it is time: talk to
a Skill Tutor and promote the skill. A promoted skill can rise to the top level.

- You can hold **7 promoted skills**, and Voyage is promoted from birth.
- Your first promotions are free; only the 7th costs 5,000,000 silver.
- All your skill levels together may not pass 1,700. Gaining a level beyond that lowers your lowest skill by one.
- You can change your mind: a Skill Tutor **demotes** a promoted skill, free of charge. The place is yours again, and if it cost you 5,000,000 silver, you get them back. But the skill falls to level 31: the levels above and their experience are lost, and its special skills are erased with their lessons paid back. Voyage cannot be demoted.

<!-- gen:skills-rules -->
| Rule | Value |
|---|---|
| Highest level before promotion | 31 |
| Highest level of a promoted skill | 120 |
| Promoted skills you can hold | 7 (including Voyage, promoted from birth) |
| Promotions that cost nothing | the first 5 you take |
| Every promotion after those | 5,000,000 silver |
| Total of all your skill levels | at most 1,700 |
| Learning a new skill | 1,000 silver |
| Special-skill points of a skill | 1 when learned, +1 every 4 skill levels |
| Skill level a special-skill level N needs | 6 x N - 5 |
| Top level of a special skill | 10 (ultimate skills 1) |
| Ultimate special skills open at skill level | 40 |
| Late crafting special skills open at skill level | 60 |
| Price of special-skill level 1, 2, 3 | 200 / 2,700 / 20,200 silver |
| Price of special-skill level N above that | 200 + 2,500 x (N - 1)³ silver |
| Erasing special skills at a Skill Tutor | free, and the price of the lessons comes back |
| Taking profession points back at a Skill Tutor | free |
| Demoting a promoted skill to level 31 | free, and its promotion fee comes back |
<!-- /gen -->

![Promoting a skill at the Skill Tutor](shot:skills-tutor-promote.png)

## Special skills

Each skill has three or four **special skills** (stunts). Some are passive and always work; others are used from the
shortcut bar for SP and then recharge.

- **Points**: a skill gives 1 special-skill point when you learn it and one more every 4 levels. Each level of a
  special skill uses one point of its own skill. The character window's Skill tab shows them as **Stunt Points**, free / earned.
- **Skill level needed**: special-skill level N needs the skill at level **6 x N - 5** (level 1 at 1, level 2 at 7,
  level 10 at 55). The fighting skills' fourth (ultimate) skills open at skill level 40 and have only one level; the
  crafting skills' fourth skills open at 60.
- **Cost**: a special skill costs 200 silver for level 1, 2,700 for level 2 and 20,200 for level 3 at a Skill Tutor
  (BBO's prices); higher levels 200 + 2,500 x (N - 1)³.
- **Tutor limit**: each tutor teaches only up to a certain level (table at the end). The Mediterranean tutors stop at
  level 3 or 5; only Seoul and Zhigu teach up to 10.
- Some special skills come free with the skill: Ore Study with Mining, Log Study with Timber-felling, Botany Study
  with Planting.

### Taking points back

You can spread your points anew as often as you like, and it is **free**. Open the **Reset** tab at any Skill Tutor and choose one special
skill, all of one skill, or all you have. The points come back and so does all the silver you paid for the lessons.

- Levels that cost you nothing give no silver. Ore Study, Log Study and Botany Study stay at level 1, so you can still gather.
- Lessons bought before the prices rose give back the old price. The difference becomes **lesson credit**, which pays for new special skills, so you can learn as much again as you had.
- The points of your profession come back on the same tab, by land, sea and production or all together.
- The tutor will not do it during a fight, or while you wear gear or carry cannons that need the skill.
- Not every tutor teaches every level: see the table below before you erase a high special skill.

<!-- gen:skills-stunts -->
| Special skill | Skill | Use | Top level | Skill level needed (first / top) | Level 1 | Top level |
|---|---|---|---|---|---|---|
| Stab | Sword-playing | 100 SP, every 30 s | 10 | 1 / 55 | one ordinary blow; the target's hit rate -2% for 20 s | one ordinary blow; the target's hit rate -20% for 20 s |
| Launch Stab | Sword-playing | 100 SP, every 30 s | 10 | 1 / 55 | attack +22% for 20 s; attacks 20% slower meanwhile (with Enhanced Launch Stab: attack +18%, not slower) | attack +40% for 20 s; attacks 20% slower meanwhile (with Enhanced Launch Stab: attack +27%, not slower) |
| Sword Dance | Sword-playing | 200 SP, every 120 s | 1 | 40 | 5 blows at once, each an ordinary attack |  |
| Critical Stab | Sword-playing | passive | 10 | 1 / 55 | 3% chance that a sword blow is a Critical Stab (200% damage) | 30% chance that a sword blow is a Critical Stab (200% damage) |
| Power Slash | Falchion-playing | 100 SP, every 30 s | 10 | 1 / 55 | one ordinary blow; the target's defence -2% for 20 s | one ordinary blow; the target's defence -20% for 20 s |
| Fury Slash | Falchion-playing | 100 SP, every 30 s | 10 | 1 / 55 | attacks 15% faster, hit rating +2, own defence -2% for 20 s | attacks 15% faster, hit rating +20, own defence -20% for 20 s |
| Soul of Sabre | Falchion-playing | 200 SP, every 120 s | 1 | 40 | for 20 s every blow taken is struck back at 50% damage (no experience) |  |
| Lightning Slash | Falchion-playing | passive | 10 | 1 / 55 | 3% chance of a second falchion blow at 50% damage | 30% chance of a second falchion blow at 50% damage |
| Thunder Hack | Axe-playing | 100 SP, every 30 s | 10 | 1 / 55 | one ordinary blow; the target's dodge -2% for 20 s | one ordinary blow; the target's dodge -20% for 20 s |
| Defensive Stance | Axe-playing | 100 SP, every 30 s | 10 | 1 / 55 | for 20 s the axe's defence penalty is gone; moving ends it | for 20 s the axe's defence penalty is gone and defence +18; moving ends it |
| Rage of God | Axe-playing | 200 SP, every 120 s | 1 | 40 | one blow at 300% damage that ignores defence |  |
| Block | Axe-playing | passive | 10 | 1 / 55 | 3% chance to block a blow with an axe: it does 50% damage | 30% chance to block a blow with an axe: it does 50% damage |
| Wounding Shot | Shooting | 100 SP, every 30 s | 10 | 1 / 55 | one ordinary shot; the target cannot move for 3 s | one ordinary shot; the target cannot move for 4.8 s |
| Sniping | Shooting | 30 SP, every 6 s | 10 | 1 / 55 | one aimed shot at 110% damage | one aimed shot at 200% damage |
| Kiss of Holy Gun | Shooting | 200 SP, every 120 s | 1 | 40 | every shot hits for 30 s (no Rapid Fire meanwhile); moving ends it |  |
| Rapid Fire | Shooting | passive | 10 | 1 / 55 | 3% chance of a second shot at 50% damage | 30% chance of a second shot at 50% damage |
| Guard | Voyage | 100 SP, every 120 s | 10 | 1 / 55 | for 35 s: cannon damage 120%, hull damage taken 80%, slowest speed | for 80 s: cannon damage 120%, hull damage taken 80%, slowest speed |
| Pursuit | Voyage | 100 SP, every 120 s | 10 | 1 / 55 | for 12 s: speed x1.25 towards the target, hit rate -15, hull damage taken 120% | for 30 s: speed x1.25 towards the target, hit rate -15, hull damage taken 120% |
| Full Speed | Voyage | 100 SP, every 120 s | 10 | 1 / 55 | for 12 s: speed x1.5, no cannon fire; only while the sails are below 60% | for 30 s: speed x1.5, no cannon fire; only while the sails are below 60% |
| Ramming | Sea Battle | 100 SP, every 20 s | 10 | 1 / 55 | ram damage +0%; rams up to level 1 | ram damage +90%; rams up to level 10 |
| Grappling | Sea Battle | 100 SP, every 20 s | 10 | 1 / 55 | boarding strength +10; grappling hooks up to level 1 | boarding strength +100; grappling hooks up to level 10 |
| Cannon Fight | Sea Battle | passive | 10 | 1 / 55 | cannon accuracy +3; cannons up to grade 1 | cannon accuracy +30; cannons up to grade 10 |
| Harvesting | Planting | 10 SP, every 10 s | 10 | 1 / 55 | harvests up to 2 ripe plants within 15 m at once | harvests up to 11 ripe plants within 15 m at once |
| Planting Practice | Planting | passive | 10 | 1 / 55 | load +5 | load +50 |
| Botany Study | Planting | passive | 10 | 1 / 55 | crops up to level 1 can be planted | crops up to level 10 can be planted |
| Rapid Repair: Clothes | Sewing | 200 SP, every 300 to 120 s | 10 | 1 / 55 | clothes and hats like new, again after 300 s | clothes and hats like new, again after 120 s |
| Split | Sewing | 100 SP, every 10 s | 10 | 60 / 60 | takes a worn outfit or hat apart into half its materials | takes a worn outfit or hat apart into half its materials |
| Tailor Spirit | Sewing | passive | 10 | 1 / 55 | max SP +5 | max SP +50 |
| Armor Maintenance | Sewing | passive | 10 | 1 / 55 | 5% of the wear on clothes and hats is spared | 50% of the wear on clothes and hats is spared |
| Rapid Repair: Weapons | Foundry | 200 SP, every 300 to 120 s | 10 | 1 / 55 | all weapons like new, again after 300 s | all weapons like new, again after 120 s |
| Hammer Attack | Foundry | 100 SP, every 180 s | 10 | 60 / 60 | 25% chance to stun the target for 3 s | 70% chance to stun the target for 3 s |
| Blacksmith Spirit | Foundry | passive | 10 | 1 / 55 | max SP +5 | max SP +50 |
| Weapon Maintenance | Foundry | passive | 10 | 1 / 55 | 5% of the wear on weapons is spared | 50% of the wear on weapons is spared |
| Battle Repairing | Ship-building | 100 SP, every 300 s | 10 | 1 / 55 | the hull mends 0.5% every 2 s for 20 s, under way | the hull mends 5% every 2 s for 20 s, under way |
| Urgent Repair | Ship-building | 100 SP, every 900 s | 10 | 60 / 60 | in a boarding fight the hull mends 5% a second for 10 s | in a boarding fight the hull mends 9.5% a second for 10 s |
| Shipbuilder Spirit | Ship-building | passive | 10 | 1 / 55 | max SP +5 | max SP +50 |
| Optimize manufacturing | Ship-building | passive | 10 | 1 / 55 | ship building success +1% | ship building success +10% |
| Poison | Alchemy | 100 SP, every 300 s | 10 | 60 / 60 | uses one alchemy poison: 5 blows of (5 + Alchemy level / 2) x 1 every 2 s to every enemy within 8 m of the target | uses one alchemy poison: 5 blows of (5 + Alchemy level / 2) x 10 every 2 s to every enemy within 8 m of the target |
| Apothecary Spirit | Alchemy | passive | 10 | 1 / 55 | max SP +5 | max SP +50 |
| Optimizing and Refining | Alchemy | passive | 10 | 1 / 55 | alchemy success +1% | alchemy success +10% |
| Effectiveness Enhancement | Alchemy | passive | 10 | 1 / 55 | lasting potions on yourself work 10% more | lasting potions on yourself work 100% more |
| Purchasing | Eloquence | passive | 10 | 1 / 55 | goods up to level 1 can be bought | goods up to level 10 can be bought |
| Negotiation | Eloquence | passive | 10 | 1 / 55 | pirates ask 5% less silver | pirates ask 50% less silver |
| Vendition | Eloquence | passive | 10 | 1 / 55 | your booth sells and buys 5 kinds of articles | your booth sells and buys 14 kinds of articles |
| Muscle Promotion | Bare-handed Fighting | passive | 10 | 1 / 55 | load +5 | load +50 |
| Defence Promotion | Bare-handed Fighting | passive | 10 | 1 / 55 | defence +1% | defence +10% |
| Restore concentration | Bare-handed Fighting | passive | 10 | 1 / 55 | HP recovery +25% | HP recovery +250% |
| Timber Felling Practice | Timber-felling | passive | 10 | 1 / 55 | load +5 | load +50 |
| Log Study | Timber-felling | passive | 10 | 1 / 55 | logs up to level 1 can be felled | logs up to level 10 can be felled |
| Logger Spirit | Timber-felling | passive | 10 | 1 / 55 | max SP +5 | max SP +50 |
| Mining practice | Mining | passive | 10 | 1 / 55 | load +5 | load +50 |
| Ore Study | Mining | passive | 10 | 1 / 55 | ores up to level 1 can be mined | ores up to level 10 can be mined |
| Miner Spirit | Mining | passive | 10 | 1 / 55 | max SP +5 | max SP +50 |
| Fisherman Spirit | Fishing | passive | 10 | 1 / 55 | max SP +5 | max SP +50 |
| Fishing Practice | Fishing | passive | 10 | 1 / 55 | ship load +20 | ship load +200 |
| Fishing Net Maintenance | Fishing | passive | 10 | 1 / 55 | 5% of casts do not wear the fishing net | 50% of casts do not wear the fishing net |
| Healing | Medicine | passive | 10 | 1 / 55 | lasting potions restore 6 HP/SP a second | lasting potions restore 15 HP/SP a second |
| Poisoning | Medicine | passive | 10 | 1 / 55 | the Poison stunt strikes 5 times; a cure wards off poison for 10 s | the Poison stunt strikes 10 times; a cure wards off poison for 100 s |
| Blood Rage | Medicine | passive | 10 | 1 / 55 | Incitantia last 10 s longer | Incitantia last 100 s longer |
<!-- /gen -->

## Skill titles

When a skill reaches level 11, 31, 51, 71 and 91 you may apply to the Skill Tutor (Title tab) for that skill's next
title. Titles are taken in order. Each costs a fee and brings reputation; titles give no other bonus.

<!-- gen:skills-title-fees -->
| Skill level | Fee | Reputation |
|---|---|---|
| 11 | 3,500 silver | 35 |
| 31 | 60,000 silver | 600 |
| 51 | 280,000 silver | 2,800 |
| 71 | 840,000 silver | 8,400 |
| 91 | 1,800,500 silver | 18,000 |
<!-- /gen -->

<!-- gen:skills-titles -->
| Skill | Level 11 | Level 31 | Level 51 | Level 71 | Level 91 |
|---|---|---|---|---|---|
| [[skill:SKILL_SEABATTLE\|Sea Battle]] | Challenger | Guardian | Chastener | Exterminator | Law Executor |
| [[skill:SKILL_HAND\|Bare-handed Fighting]] | Boxer | Martial Performer | Wrestler | Martial Artist | Martial Tao Master |
| [[skill:SKILL_SPEECHCRAFT\|Eloquence]] | Merchant | Profiteer | Merchant Prince | Tycoon | Sea Trading King |
| [[skill:SKILL_NAVIGATE\|Voyage]] | Wanderer | Discoverer | Explorer | Adventurer | Navigator |
| [[skill:SKILL_FALCHION\|Falchion-playing]] | Falchion Warrior | Swift Falchion Warrior | Falchion Man | Falchion Master | Heaven Falchion |
| [[skill:SKILL_SWORD\|Sword-playing]] | Sword Fighter | Sword Scholar | Swordsman | Sword Master | Sword Saint |
| [[skill:SKILL_AXE\|Axe-playing]] | Butcher | Executioner | Barbarian | Gladiator | Mad Warrior |
| [[skill:SKILL_SHOT\|Shooting]] | Musketeer | Proficient Gunman | First Class Gunman | Sniper | Accurate Shooter |
| [[skill:SKILL_LEECHCRAFT\|Medicine]] | Intern Paramedic | Paramedic | Doctor | Doctor in Charge | Sage |
| [[skill:SKILL_MINING\|Mining]] | Miner | Professional Miner | Mining Specialist | Mining Master | Mining Great Master |
| [[skill:SKILL_LUMBER\|Timber-felling]] | Logger | Professional Logger | Felling Specialist | Felling Master | Felling Great Master |
| [[skill:SKILL_HALIEUTICS\|Fishing]] | Fisherman | Professional Fisherman | Capture Specialist | Capture Master | Capture Great Master |
| [[skill:SKILL_PLANTING\|Planting]] | Farmer | Professional Farmer | Planting Specialist | Planting Master | Planting Great Master |
| [[skill:SKILL_FOUNDRY\|Foundry]] | Blacksmith | Professional Blacksmith | Forging Specialist | Forging Master | Forging Great Master |
| [[skill:SKILL_ALCHEMY\|Alchemy]] | Alchemist | Professional Alchemist | Alchemy Specialist | Alchemy Master | Alchemy Great Master |
| [[skill:SKILL_SHIPBUILDING\|Ship-building]] | Shipbuilder | Professional Shipbuilder | Shipbuilding Specialist | Shipbuilding Master | Shipbuilding Great Master |
| [[skill:SKILL_SEWING\|Sewing]] | Tailor | Professional Tailor | Sewing Specialist | Sewing Master | Sewing Great Master |
<!-- /gen -->

## Skill Tutors

You must stand close to the tutor (within about 10 m) to learn, promote or buy special skills. The tutor in Athens only teaches
special skills up to level 3; go to a bigger city for more.

<!-- gen:skills-tutors -->
| Where | Tutor | Teaches special skills up to level |
|---|---|---|
| [[scene:1032001\|Alexander City]] | [[npc:20199\|Ilyas, Skill Tutor]] | 3 |
| [[scene:1024001\|Athens City]] | [[npc:100\|Andreas, Skill Tutor]] | 3 |
| [[scene:1030001\|Beirut City]] | [[npc:20184\|Ghalib, Skill Tutor]] | 3 |
| [[scene:1026001\|Istanbul City]] | [[npc:20166\|Ismail, Skill Tutor]] | 3 |
| [[scene:1011001\|Lisbon City]] | [[npc:20084\|Cristovao, Skill Tutor]] | 3 |
| [[scene:1034001\|Algiers City]] | [[npc:20227\|Shakir, Skill Tutor]] | 5 |
| [[scene:1016001\|Barcelona City]] | [[npc:20123\|Jaume, Skill Tutor]] | 5 |
| [[scene:1018001\|Genoa City]] | [[npc:20138\|Zuane, Skill Tutor]] | 5 |
| [[scene:1003001\|Hamburg City]] | [[npc:20022\|Simon, Skill Tutor]] | 7 |
| [[scene:1037001\|Las Palmas City]] | [[npc:20266\|Fabian, Skill Tutor]] | 7 |
| [[scene:1007001\|London City]] | [[npc:20049\|Josiah, Skill Tutor]] | 7 |
| [[scene:1036001\|Madeira City]] | [[npc:20253\|Inacio, Skill Tutor]] | 7 |
| [[scene:1001001\|Oslo City]] | [[npc:20005\|Eirik, Skill Tutor]] | 7 |
| [[scene:1004001\|Reykjavik City]] | [[npc:20036\|Loftur, Skill Tutor]] | 7 |
| [[scene:1012001\|Seville City]] | [[npc:20105\|Nicolas, Skill Tutor]] | 7 |
| [[scene:1035001\|Stockholm City]] | [[npc:20236\|Staffan, Skill Tutor]] | 7 |
| [[scene:1044002\|Aden Port]] | [[npc:20360\|Mubarak, Skill Tutor]] | 8 |
| [[scene:1056002\|Edo Dock]] | [[npc:20509\|Kyusuke, Skill Tutor]] | 9 |
| [[scene:1055002\|Nagasaki Dock]] | [[npc:20495\|Zenbei, Skill Tutor]] | 9 |
| [[scene:1054001\|Seoul Port]] | [[npc:20475\|Baek Sundol, Skill Tutor]] | 10 |
| [[scene:1057002\|Zhigu Port]] | [[npc:20523\|Wang Dezhong, Skill Tutor]] | 10 |
<!-- /gen -->
