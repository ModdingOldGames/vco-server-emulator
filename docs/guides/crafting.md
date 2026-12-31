---
id: crafting
title: Crafting
category: Economy
order: 160
related: [guide:gathering, guide:trading, guide:banking, guide:skills, skill:SKILL_FOUNDRY, skill:SKILL_SEWING, skill:SKILL_ALCHEMY, skill:SKILL_SHIPBUILDING]
summary: Smelt and saw raw materials, then forge weapons, sew clothes, brew potions and build ship parts; drawings, success chance, fine work and stunts.
---

# Crafting

Crafting turns gathered materials into things captains need. There are four making skills and two refining steps:

- [[skill:SKILL_FOUNDRY|Foundry]]: swords, falchions, axes, guns, cannons and anchors.
- [[skill:SKILL_SEWING|Sewing]]: clothes, hats, sails and hawsers; it also weaves cloth from fibre.
- [[skill:SKILL_ALCHEMY|Alchemy]]: potions, antidotes and poisons.
- [[skill:SKILL_SHIPBUILDING|Ship-building]]: masts, helms, rams, figureheads, armour and shields.
- [[skill:SKILL_MINING|Mining]] smelts ore into metal and [[skill:SKILL_LUMBER|Timber-felling]] saws logs into timber.

<!-- gen:crafting-skills -->
| Skill | Recipes | Recipe levels | Base success | Need a drawing | Needs a tool |
|---|---|---|---|---|---|
| Foundry | 240 | 1-100 | 60% / 70% | 185 | yes |
| Sewing | 285 | 1-100 | 60% / 70% | 139 | yes |
| Alchemy | 111 | 1-85 | 60% | 109 | yes |
| Ship-building | 101 | 1-91 | 60% | 42 | yes |
| Mining | 10 | 1-91 | always | 0 | no |
| Timber-felling | 10 | 1-91 | always | 0 | no |
<!-- /gen -->

## Learning a craft

Every skill costs 1,000 silver at a Skill Tutor *(BBO; the 0.70 fees ran from 1,200 to 18,000)*. Some build on a
gathering skill:

| Craft | Needs first |
|---|---|
| Foundry | Mining 5 |
| Alchemy | Planting 3 |
| Sewing | Planting 5 |
| Ship-building | nothing |

On learning any of the four crafts the tutor also gives you its Inferior tool (Foundry and Ship-building share the
hammer), if you own none, and the drawing of its lowest recipe, if you do not know it or carry it already.

## How to make something

1. Have the materials in your bag. All four crafts also need their tool worn:
   the hammer in your **weapon hand**, the sewing kit or the vessel in one of the two **badge slots**. It can stay
   there beside a badge or an amulet.
   New: Ship-building needs a hammer too, as in 2008. Smelting, sawing and weaving cloth need no tool.
2. Open the **Command window** (Ctrl+A), go to the **On Land** tab and click the **Workshop** icon, or drag it to the
   shortcut bar. The Skills window has a **Skills Workshop** button too, and a click on a craft there opens the Workshop on
   that craft. Pick an article and press **Make**.
3. Composing takes 3 to 8 seconds depending on the recipe and costs 5 SP *(est.)*.

You can work anywhere, no building is needed. Tick **Use better materials when these run out** to let a higher-level
material of the same kind stand in when you run out of the one the recipe asks for.

### The Workshop window

New: one window for all six crafts, with a tab for each. **Left** is the list, in groups you can open and close, with a
search over all crafts. A tick means you can make it now, "!" that a material is missing, a cross that your skill is too
low, and a sheet that you have not learned the drawing. **Right** is the chosen article: skill, tool, chance of success,
skill EXP, time, what a failure costs, and the materials with what you need and what is in your bag.

A missing material says where to get it. Click the merchant, the place or the monster to go there; **Recipe** opens the
material's own recipe, and **Back to** returns. Materials in your storage do not count: fetch them first.

Choose how many: 1, 10, a number you type, or **Most**, which is what your bag allows. The needs are then shown for all
of them. **Stop** ends the work after the piece in hand. You may close the window meanwhile, and at sea the ship may sail
on: the work continues, and the window shows how far it is when you open it again. It ends early when a material, SP, the
tool or room in your bag is missing, when you die, or when you begin something else: walking off on land, fighting,
gathering or trading. The piece in hand is then put aside and no material is lost. The reason is shown.
If you are gathering, beginning to make something ends the gathering.

Keys: arrows choose the article and the number, Enter makes it, Tab goes to the next craft, F to the search, Esc closes.
The small **Compose** window of the original game is still there: Control Panel, **Classic talk and shop windows**.

<!-- gen:crafting-rules -->
| Rule | Value |
|---|---|
| SP per compose | 5 |
| Success above the recipe's level | +10% per skill level, at most 95% |
| Success of potions and ship parts | 60% at every skill level |
| Materials lost on a failure | 50% of each (Ship-building: 100%) |
| The same for clothes and arms made only of shop goods | nothing |
| EXP on a failure | a quarter of the recipe's work EXP |
| Tool wear per compose | 1 durability |
| Crafts that need a tool | Foundry, Ship-building, Sewing, Alchemy |
| Skill levels per product level | 10 |
| Fine work bonus | at least +1 on every weapon, outfit and hat; more by chance, see Fine work |
| Success stunts | Optimizing and Refining (Alchemy) +1% per level, Optimize manufacturing (Ship-building) +1% per level |
<!-- /gen -->

![The Compose window with a Foundry recipe](shot:crafting-compose-window.png)

## Success, failure and EXP

- **Success chance** = the recipe's base success (60% or 70%) + 10% for each skill level above the recipe's level,
  at most 95% *(guide)*. Optimizing and Refining (Alchemy) and Optimize manufacturing (Ship-building) add 1% per
  stunt level on top.
- **Potions and ship parts** are the exception: they succeed 60% of the time at every skill level, as on BBO. Only the stunts and the Knowledge of the craft raise that. Ship Chests follow the rule above.
- Smelting and sawing never fail. Weaving cloth (Sewing) can fail like any other recipe.
- A **failure** destroys half of each material (all of it in Ship-building) and gives a quarter of the EXP.
- A **success** gives the work EXP of the recipe's level.

<!-- gen:crafting-work-exp -->
| Recipe level | EXP on success | EXP on failure |
|---|---|---|
| 1 | 792 | 198 |
| 5 | 5,004 | 1,251 |
| 10 | 9,618 | 2,404 |
| 11 | 10,447 | 2,611 |
| 21 | 18,737 | 4,684 |
| 31 | 27,027 | 6,756 |
| 41 | 35,317 | 8,829 |
| 51 | 43,607 | 10,901 |
| 61 | 51,897 | 12,974 |
| 71 | 60,187 | 15,046 |
| 81 | 68,477 | 17,119 |
| 91 | 76,767 | 19,191 |
| 100 | 84,228 | 21,057 |
<!-- /gen -->

## Tools

Each tool reaches products up to a certain level: Inferior 1-3, plain 1-7, High-level all. A product's level is
(recipe level - 1) / 10 + 1, rounded down. The better tools also need skill 31 or 61 to use. Tools lose 1 durability per
compose *(est.)* and cannot be repaired.

<!-- gen:crafting-tools -->
| Skill | Tool | Levels | Skill to use | Durability | Price | Sold by |
|---|---|---|---|---|---|---|
| Foundry | [[item:IDName00003406\|Inferior Hammer]] | 1-3 | 1 | 250 | 80 | Blacksmith, Dockmaster, General Merchant, Weapon Merchant |
| Foundry | [[item:IDName00003408\|Hammer]] | 1-7 | 31 | 350 | 17,000 | Blacksmith, Weapon Merchant |
| Foundry | [[item:IDName00003409\|High-Level Hammer]] | all | 61 | 500 | 70,000 | Blacksmith, General Merchant, Weapon Merchant |
| Ship-building | [[item:IDName00003406\|Inferior Hammer]] | 1-3 | 1 | 250 | 80 | Blacksmith, Dockmaster, General Merchant, Weapon Merchant |
| Ship-building | [[item:IDName00003408\|Hammer]] | 1-7 | 31 | 350 | 17,000 | Blacksmith, Weapon Merchant |
| Ship-building | [[item:IDName00003409\|High-Level Hammer]] | all | 61 | 500 | 70,000 | Blacksmith, General Merchant, Weapon Merchant |
| Sewing | [[item:IDName00003703\|Inferior Sewing Kit]] | 1-3 | 1 | 250 | 80 | General Merchant, Tailor |
| Sewing | [[item:IDName00003705\|Sewing Kit]] | 1-7 | 31 | 350 | 17,000 | Black Market Merchant, General Merchant, Tailor |
| Sewing | [[item:IDName00003707\|High-Level Sewing Kit]] | all | 61 | 500 | 70,000 | Black Market Merchant, General Merchant, Tailor |
| Alchemy | [[item:IDName00003685\|Inferior Vessel]] | 1-3 | 1 | 250 | 15 | Alchemist, General Merchant |
| Alchemy | [[item:IDName00003687\|Vessel]] | 1-7 | 31 | 350 | 17,000 | Alchemist, General Merchant |
| Alchemy | [[item:IDName00003689\|High-level Vessel]] | all | 61 | 500 | 70,000 | Alchemist, General Merchant |
<!-- /gen -->

Every city with a shipyard sells the Inferior Hammer; where there is no smith, ask the Dockmaster.

## Drawings

Most recipes must be learned from a **drawing** first. Right-click the drawing in your bag to learn it; the drawing is
used up and the recipe is yours in the Workshop. You must know the drawing's skill, and a drawing you already
know is refused and stays in your bag.

- **Shops**: drawings are sold in the shops that sell the article they make (the Athens [[npc:104|Blacksmith]] sells
  weapon drawings beside the weapons).
- **Quests**: some drawings are quest rewards.
- **Monsters**: the ordinary monsters of the Hurricane Island mine cave (floor 1) drop [[item:OVR501|Unminted Silver]] often,
  and now and then the pattern for the four level-95 Captains' Hats (Sewing 95, 15 silver each). Alone, hunt the samurai
  of the Shogun's Residence instead: they carry it more rarely (about five hours for one hat). Both can be traded.
- **The Storm-Coast set (level 120)**: the quest chain of [[npc:28003|Lance]] on Hurricane Island gives the three patterns
  (arms for Foundry 100, coats and hats for Sewing 100); the monsters of floors 4 and 5 carry them very rarely too. The
  materials come from the deeper floors: [[item:OVR701|Storm-Lizard Hide]] from floor 2, [[item:OVR702|Barbarian War-Iron]]
  from floor 3 and [[item:OVR703|Hurricane Gold]] from floors 4 and 5. A party of five that clears floors 2-5 has a full set
  for each member after about eight runs. All of it can be traded.
- **Pirates**: sinking pirate ships can give drawings. Ranked pirates give one 2% of the time, the named pirate captains
  and flagships about 10% *(est.)*.

Recipes without a drawing, and recipes whose drawing cannot be had anywhere, are known as soon as you have the skill.

<!-- gen:crafting-drawing-drops -->
| Sunk ship | Chance | Drawings | For example |
|---|---|---|---|
| Pirate of rank 1 | 2% | 6 | Fire Swordfish Figurehead Drawing, Command Officer Sword Drawing, Command Officer Falchion Drawing, ... |
| Pirate of rank 2 | 2% | 6 | Fire Dolphin Figurehead Drawing, Ensign Command Sword  Drawing, Ensign Command Falchion Drawing, ... |
| Pirate of rank 3 | 2% | 5 | Fire Sea Horse Figurehead Drawing, Lieutenant, Junior Grade Command Sword  Drawing, Lieutenant, Junior Grade Command Falchion Drawing, ... |
| Pirate of rank 4 | 2% | 6 | Fire Lion Figurehead Drawing, Lieutenant Command Sword  Drawing, Lieutenant Command Falchion Drawing, ... |
| Pirate of rank 5 | 2% | 6 | Fire Beluga Figurehead Drawing, Lieutenant Commander Command Sword  Drawing, Lieutenant Commander Command Falchion Drawing, ... |
| Pirate of rank 6 | 2% | 6 | Fire Falcon Figurehead Drawing, Lieutenant Colonel Command Sword  Drawing, Lieutenant Colonel Command Falchion Drawing, ... |
| Pirate of rank 7 | 2% | 5 | Fire Mermaid Figurehead Drawing, Captain Command Sword  Drawing, Captain Command Falchion Drawing, ... |
| Pirate of rank 8 | 2% | 5 | Fire Angel Figurehead Drawing, Rear Admiral Command Sword  Drawing, Rear Admiral Command Falchion Drawing, ... |
| Pirate of rank 9 | 2% | 5 | Fire Titan Figurehead Drawing, Vice Admiral Command Sword Drawing, Vice Admiral Command Falchion Drawing, ... |
| Pirate of rank 10 | 2% | 5 | Fire Neptune Figurehead Drawing, Admiral Command Sword  Drawing, Admiral Command Falchion Drawing, ... |
| Pirate of rank 11 | 2% | 4 | Admiral Command Sword  Drawing, Admiral Command Falchion Drawing, Admiral Battle-axe Drawing, ... |
| Pirate of rank 12 | 2% | 4 | Admiral Command Sword  Drawing, Admiral Command Falchion Drawing, Admiral Battle-axe Drawing, ... |
| Pirate of rank 13 | 2% | 4 | Admiral Command Sword  Drawing, Admiral Command Falchion Drawing, Admiral Battle-axe Drawing, ... |
| Ali Rajah | 10% | 11 | Fire Mermaid Figurehead Drawing, Wind Mermaid Figurehead Drawing, Water Mermaid Figurehead Drawing, ... |
| Baltic Sea Pirate Flagship | 10% | 11 | Fire Neptune Figurehead Drawing, Wind Neptune Figurehead Drawing, Water Neptune Figurehead Drawing, ... |
| Barbarossa II | 10% | 10 | Fire Lion Figurehead Drawing, Wind Lion Figurehead Drawing, Water Lion Figurehead Drawing, ... |
| Bartholomew Roberts | 10% | 24 | Flame Dragon Sacred Sword Drawing, Green Dragon Sacred Sword Drawing, Golden Dragon Sacred Sword Drawing, ... |
| Cape of Good Hope Pirate Flagship | 10% | 12 | Fire Falcon Figurehead Drawing, Wind Falcon Figurehead Drawing, Water Falcon Figurehead Drawing, ... |
| Corsica Pirate Flagship | 10% | 4 | Fire Sea Horse Figurehead Drawing, Wind Sea Horse Figurehead Drawing, Water Sea Horse Figurehead Drawing, ... |
| Crete Pirate Flagship | 10% | 4 | Fire Dolphin Figurehead Drawing, Wind Dolphin Figurehead Drawing, Water Dolphin Figurehead Drawing, ... |
| Edward Teach (Blackbeard) | 10% | 11 | Fire Neptune Figurehead Drawing, Wind Neptune Figurehead Drawing, Water Neptune Figurehead Drawing, ... |
| Emanuel Wynne | 10% | 10 | Fire Beluga Figurehead Drawing, Wind Beluga Figurehead Drawing, Water Beluga Figurehead Drawing, ... |
| Francis Drake | 10% | 11 | Fire Angel Figurehead Drawing, Wind Angel Figurehead Drawing, Water Angel Figurehead Drawing, ... |
| Ganj-i-Sawai | 10% | 24 | Flame Dragon Sacred Sword Drawing, Green Dragon Sacred Sword Drawing, Golden Dragon Sacred Sword Drawing, ... |
| General Charlie Will | 10% | 24 | Flame Dragon Sacred Sword Drawing, Green Dragon Sacred Sword Drawing, Golden Dragon Sacred Sword Drawing, ... |
| General Cruz | 10% | 24 | Flame Dragon Sacred Sword Drawing, Green Dragon Sacred Sword Drawing, Golden Dragon Sacred Sword Drawing, ... |
| Gibraltar Pirate Flagship | 10% | 10 | Fire Lion Figurehead Drawing, Wind Lion Figurehead Drawing, Water Lion Figurehead Drawing, ... |
| Gothenburg | 10% | 24 | Flame Dragon Sacred Sword Drawing, Green Dragon Sacred Sword Drawing, Golden Dragon Sacred Sword Drawing, ... |
| Hilton Laces | 10% | 11 | Fire Titan Figurehead Drawing, Wind Titan Figurehead Drawing, Water Titan Figurehead Drawing, ... |
| John Hawkins | 10% | 24 | Flame Dragon Sacred Sword Drawing, Green Dragon Sacred Sword Drawing, Golden Dragon Sacred Sword Drawing, ... |
| Klaus Stortebeker | 10% | 11 | Fire Mermaid Figurehead Drawing, Wind Mermaid Figurehead Drawing, Water Mermaid Figurehead Drawing, ... |
| Murayama Toan | 10% | 11 | Fire Titan Figurehead Drawing, Wind Titan Figurehead Drawing, Water Titan Figurehead Drawing, ... |
| The Black Sea Pirate Flagship | 10% | 11 | Fire Neptune Figurehead Drawing, Wind Neptune Figurehead Drawing, Water Neptune Figurehead Drawing, ... |
| The Gulf of Aden Pirate Flagship | 10% | 11 | Fire Mermaid Figurehead Drawing, Wind Mermaid Figurehead Drawing, Water Mermaid Figurehead Drawing, ... |
| The North Sea Pirate Flagship | 10% | 10 | Fire Beluga Figurehead Drawing, Wind Beluga Figurehead Drawing, Water Beluga Figurehead Drawing, ... |
| The Ryukyu Islands Pirate Flagship | 10% | 11 | Fire Titan Figurehead Drawing, Wind Titan Figurehead Drawing, Water Titan Figurehead Drawing, ... |
| The South Sea Pirate Flagship | 10% | 11 | Fire Angel Figurehead Drawing, Wind Angel Figurehead Drawing, Water Angel Figurehead Drawing, ... |
| Thomas Tew | 10% | 11 | Fire Angel Figurehead Drawing, Wind Angel Figurehead Drawing, Water Angel Figurehead Drawing, ... |
| Tokisada Amakusa Shiro | 10% | 11 | Fire Neptune Figurehead Drawing, Wind Neptune Figurehead Drawing, Water Neptune Figurehead Drawing, ... |
| Tom Estanbar Katharina | 10% | 12 | Fire Falcon Figurehead Drawing, Wind Falcon Figurehead Drawing, Water Falcon Figurehead Drawing, ... |
| Wang Zhi | 10% | 11 | Fire Neptune Figurehead Drawing, Wind Neptune Figurehead Drawing, Water Neptune Figurehead Drawing, ... |
| William Dampier | 10% | 12 | Fire Falcon Figurehead Drawing, Wind Falcon Figurehead Drawing, Water Falcon Figurehead Drawing, ... |
| William Kidd | 10% | 11 | Fire Neptune Figurehead Drawing, Wind Neptune Figurehead Drawing, Water Neptune Figurehead Drawing, ... |
<!-- /gen -->

## Refining: smelting and sawing

Mining and Timber-felling turn 3 raw ore or logs into 1 metal or timber. These recipes need no drawing and no tool and
always succeed. Sewing likewise weaves 5 fibre (Linen, Wool, Cotton and so on) into 1 cloth, with no drawing and no tool,
but at its normal success chance.

<!-- gen:crafting-recipes SKILL_MINING -->
| Product | Skill level | Materials | Drawing | Base success | Seconds |
|---|---|---|---|---|---|
| [[item:IDName00003823\|Pig Iron]] | 1 | 3 Impure Mineral | none | always | 3 |
| [[item:IDName00003824\|Pure Iron]] | 11 | 3 Iron Ore | none | always | 3 |
| [[item:IDName00003825\|Bronze]] | 21 | 3 Impure Copper Ore | none | always | 4 |
| [[item:IDName00003826\|Brass]] | 31 | 3 Brass Ore | none | always | 4 |
| [[item:IDName00003827\|Copper]] | 41 | 3 Copper Ore | none | always | 5 |
| [[item:IDName00003828\|Green Silver]] | 51 | 3 Impure Silver Ore | none | always | 5 |
| [[item:IDName00003830\|Pure Silver]] | 61 | 3 Silver Ore | none | always | 6 |
| [[item:IDName00003507\|Gold]] | 71 | 3 Gold Ore | none | always | 6 |
| [[item:IDName00003831\|Purple Gold]] | 81 | 3 Violet Gold Ore | none | always | 7 |
| [[item:IDName00003833\|Black Gold]] | 91 | 3 Black Gold Ore | none | always | 7 |
<!-- /gen -->

<!-- gen:crafting-recipes SKILL_LUMBER -->
| Product | Skill level | Materials | Drawing | Base success | Seconds |
|---|---|---|---|---|---|
| [[item:IDName00003846\|Level 1 Timber]] | 1 | 3 Level 1 log | none | always | 3 |
| [[item:IDName00003847\|Level 2 Timber]] | 11 | 3 Level 2 log | none | always | 3 |
| [[item:IDName00003848\|Level 3 Timber]] | 21 | 3 Level 3 log | none | always | 4 |
| [[item:IDName00003849\|Level 4 Timber]] | 31 | 3 Level 4 log | none | always | 4 |
| [[item:IDName00003850\|Level 5 Timber]] | 41 | 3 Level 5 log | none | always | 5 |
| [[item:IDName00003851\|Level 6 Timber]] | 51 | 3 Level 6 log | none | always | 5 |
| [[item:IDName00003852\|Level 7 Timber]] | 61 | 3 Level 7 log | none | always | 6 |
| [[item:IDName00003853\|Level 8 Timber]] | 71 | 3 Level 8 log | none | always | 6 |
| [[item:IDName00003854\|Level 9 Timber]] | 81 | 3 Level 9 log | none | always | 7 |
| [[item:IDName00003855\|Level 10 Timber]] | 91 | 3 Level 10 log | none | always | 7 |
<!-- /gen -->

## Recipes

A few recipes of each band of levels; the Workshop lists them all.

### Foundry

<!-- gen:crafting-recipes SKILL_FOUNDRY 10 -->
| Product | Skill level | Materials | Drawing | Base success | Seconds |
|---|---|---|---|---|---|
| [[item:IDName00000440\|Broad Broad Axe]] | 1 | 1 Pig Iron, 1 Level 1 Timber | none | 60% | 3 |
| [[item:IDName00000346\|Broad Cutlass]] | 1 | 1 Pig Iron, 1 Level 1 Timber | Cutlass Drawing | 60% | 3 |
| [[item:IDName00000393\|Broad Infantry Falchion]] | 1 | 1 Pig Iron, 1 Level 1 Timber | Infantry Falchion Drawing | 60% | 3 |
| [[item:IDName00000444\|Broad Hatchet]] | 11 | 2 Pure Iron, 2 Level 2 Timber, 2 Pig Iron, 2 Level 1 Timber | none | 60% | 3 |
| [[item:IDName00000350\|Broad Knight Cutlass]] | 11 | 2 Pure Iron, 2 Level 2 Timber, 2 Pig Iron, 2 Level 1 Timber | Knight Cutlass Drawing | 60% | 3 |
| [[item:IDName00000397\|Broad Kukri]] | 11 | 2 Pure Iron, 2 Level 2 Timber, 2 Pig Iron, 2 Level 1 Timber | Kukri Drawing | 60% | 3 |
| [[item:IDName00000448\|Broad Broadax]] | 21 | 3 Bronze, 3 Level 3 Timber, 3 Pure Iron, 3 Level 2 Timber, 3 Pig Iron, 3 Level 1 Timber | Broad Axe Drawing | 60% | 4 |
| [[item:IDName00000401\|Broad Sailor Scimitar]] | 21 | 3 Bronze, 3 Level 3 Timber, 3 Pure Iron, 3 Level 2 Timber, 3 Pig Iron, 3 Level 1 Timber | Sailor Scimitar Drawing | 60% | 4 |
| [[item:IDName00000354\|Broad Western Sword]] | 21 | 3 Bronze, 3 Level 3 Timber, 3 Pure Iron, 3 Level 2 Timber, 3 Pig Iron, 3 Level 1 Timber | Western Sword Drawing | 60% | 4 |
| [[item:IDName00000452\|Broad Battle-axe]] | 31 | 4 Brass, 4 Level 4 Timber, 4 Bronze, 4 Level 3 Timber, 4 Pure Iron, 4 Level 2 Timber | Battle-axe Drawing | 60% | 4 |
| [[item:IDName00000358\|Broad Long Sword]] | 31 | 4 Brass, 4 Level 4 Timber, 4 Bronze, 4 Level 3 Timber, 4 Pure Iron, 4 Level 2 Timber | Long Sword Drawing | 60% | 4 |
| [[item:IDName00000405\|Broad Sabre]] | 31 | 4 Brass, 4 Level 4 Timber, 4 Bronze, 4 Level 3 Timber, 4 Pure Iron, 4 Level 2 Timber | Sabre Drawing | 60% | 4 |
| [[item:IDName00000409\|Broad Bayonet]] | 41 | 5 Copper, 5 Level 5 Timber, 5 Brass, 5 Level 4 Timber, 5 Bronze, 5 Level 3 Timber | Bayonet Drawing | 60% | 5 |
| [[item:IDName00000456\|Broad Double Edge Axe]] | 41 | 5 Copper, 5 Level 5 Timber, 5 Brass, 5 Level 4 Timber, 5 Bronze, 5 Level 3 Timber | Double Edge Axe Drawing | 60% | 5 |
| [[item:IDName00000362\|Broad Double-edged Sword]] | 41 | 5 Copper, 5 Level 5 Timber, 5 Brass, 5 Level 4 Timber, 5 Bronze, 5 Level 3 Timber | Double-edged Sword Drawing | 60% | 5 |
| [[item:IDName00000366\|Broad Espandon Sword]] | 51 | 6 Green Silver, 6 Level 6 Timber, 6 Copper, 6 Level 5 Timber, 6 Brass, 6 Level 4 Timber | Espandon Sword Drawing | 60% | 5 |
| [[item:IDName00000413\|Broad Hacking Falchion]] | 51 | 6 Green Silver, 6 Level 6 Timber, 6 Copper, 6 Level 5 Timber, 6 Brass, 6 Level 4 Timber | Hacking Falchion Drawing | 60% | 5 |
| [[item:IDName00000460\|Broad Poleax]] | 51 | 6 Green Silver, 6 Level 6 Timber, 6 Copper, 6 Level 5 Timber, 6 Brass, 6 Level 4 Timber | Poleax Drawing | 60% | 5 |
| [[item:IDName00000417\|Broad Katana]] | 61 | 7 Pure Silver, 7 Level 7 Timber, 7 Green Silver, 7 Level 6 Timber, 7 Copper, 7 Level 5 Timber | Katana Drawing | 60% | 6 |
| [[item:IDName00000464\|Broad Panheaded Axe]] | 61 | 7 Pure Silver, 7 Level 7 Timber, 7 Green Silver, 7 Level 6 Timber, 7 Copper, 7 Level 5 Timber | Panheaded Axe Drawing | 60% | 6 |
| [[item:IDName00000370\|Broad Pliable Spirit Sword]] | 61 | 7 Pure Silver, 7 Level 7 Timber, 7 Green Silver, 7 Level 6 Timber, 7 Copper, 7 Level 5 Timber | Pliable Spirit Sword Drawing | 60% | 6 |
| [[item:IDName00000422\|Broad Damascus Scimitar]] | 71 | 8 Gold, 8 Level 8 Timber, 8 Pure Silver, 8 Level 7 Timber, 3 Green Silver, 8 Level 6 Timber | Damascus Scimitar Drawing | 60% | 6 |
| [[item:IDName00000375\|Broad Giant Sword]] | 71 | 8 Gold, 8 Level 8 Timber, 8 Pure Silver, 8 Level 7 Timber, 8 Green Silver, 8 Level 6 Timber | none | 60% | 6 |
| [[item:IDName00000469\|Broad Hook Stab Axe]] | 71 | 8 Gold, 8 Level 8 Timber, 8 Pure Silver, 8 Level 7 Timber, 8 Green Silver, 8 Level 6 Timber | none | 60% | 6 |
| [[item:IDName_XZB003019\|Annihilator Buckshot Cannon]] | 81 | 5 Purple Gold, 5 Level 9 Timber, 1 Level 9 Mould, 1 High-level Cold Iron, 1 High-level Eaglewood | Annihilator Buckshot Cannon Drawing | 60% | 7 |
| [[item:IDName_XZB003009\|Annihilator Cannon]] | 81 | 5 Purple Gold, 5 Level 9 Timber, 1 Level 9 Mould, 1 High-level Cold Iron, 1 High-level Eaglewood | Annihilator Cannon Drawing | 60% | 7 |
| [[item:IDName_XZB003029\|Annihilator Dartling Cannon]] | 81 | 5 Purple Gold, 5 Level 9 Timber, 1 Level 9 Mould, 1 High-level Cold Iron, 1 High-level Eaglewood | Annihilator Dartling Cannon Drawing | 60% | 7 |
| [[item:IDName_XZB000040\|Admiral Battle-axe]] | 91 | 10 Black Gold, 10 Purple Gold, 10 Gold, 10 Level 10 Timber, 10 Level 9 Timber, 10 Level 8 Timber, 1 Level 10 Mould, 5 Rare Cold Iron, 5 Rare Eaglewood | Admiral Battle-axe Drawing | 60% | 7 |
| [[item:IDName_XZB000025\|Admiral Command Falchion]] | 91 | 10 Black Gold, 10 Purple Gold, 10 Gold, 10 Level 10 Timber, 10 Level 9 Timber, 10 Level 8 Timber, 1 Level 10 Mould, 5 Rare Cold Iron, 5 Rare Eaglewood | Admiral Command Falchion Drawing | 60% | 7 |
| [[item:IDName_XZB000010\|Admiral Command Sword]] | 91 | 10 Black Gold, 10 Purple Gold, 10 Gold, 10 Level 10 Timber, 10 Level 9 Timber, 10 Level 8 Timber, 1 Level 10 Mould, 5 Rare Cold Iron, 5 Rare Eaglewood | Admiral Command Sword  Drawing | 60% | 7 |
<!-- /gen -->

### Sewing

<!-- gen:crafting-recipes SKILL_SEWING 10 -->
| Product | Skill level | Materials | Drawing | Base success | Seconds |
|---|---|---|---|---|---|
| [[item:IDName00003754\|Arabic Gentleman's Casual Garment]] | 1 | 3 Level 1 Cloth | none | 70% | 3 |
| [[item:IDName00003755\|Arabic Lady's Casual Garment]] | 1 | 3 Level 1 Cloth | none | 70% | 3 |
| [[item:IDName00000660\|European Female Sailor Uniform]] | 1 | 1 Level 1 Cloth | none | 60% | 3 |
| [[item:IDName00000672\|European Female Sail-controller Uniform]] | 11 | 2 Level 2 Cloth, 2 Level 1 Cloth | none | 60% | 3 |
| [[item:IDName00000671\|European Male Sail-controller Uniform]] | 11 | 2 Level 2 Cloth, 2 Level 1 Cloth | none | 60% | 3 |
| [[item:IDName_XZB001044\|Female Infantry Ensign Cap]] | 11 | 6 Level 1 Cloth, 6 Level 2 Cloth, 1 Level2 Leather, 1 Level 2 Mould | none | 60% | 3 |
| [[item:IDName00000537\|Female Helmsman Hat]] | 21 | 3 Level 3 Cloth, 3 Level 2 Cloth, 3 Level 1 Cloth | Helmsman Hat Drawing | 60% | 4 |
| [[item:IDName00000682\|Female Helmsman Uniform]] | 21 | 5 Level 3 Cloth, 5 Level 2 Cloth, 5 Level 1 Cloth | Helmsman Dress Drawing | 60% | 4 |
| [[item:IDName_XZB001046\|Female Infantry Lieutenant, Junior Grade Cap]] | 21 | 9 Level 1 Cloth, 9 Level 2 Cloth, 9 Level 3 Cloth, 1 Level3 Leather, 1 Level 3 Mould | none | 60% | 4 |
| [[item:IDName00000540\|Female Cannon Operator Hat]] | 31 | 4 Level 4 Cloth, 4 Level 3 Cloth, 4 Level 2 Cloth | Cannoneer Hat Drawing | 60% | 4 |
| [[item:IDName00000690\|Female Cannon Operator Uniform]] | 31 | 8 Level 1 Cloth, 8 Level 3 Cloth, 8 Level 2 Cloth | Cannoneer Uniform Drawing | 60% | 4 |
| [[item:IDName00000539\|Female Explorer Hat]] | 31 | 4 Level 4 Cloth, 4 Level 3 Cloth, 4 Level 2 Cloth | Explorer Hat Drawing | 60% | 4 |
| [[item:IDName00000543\|Female Boatswain Hat]] | 41 | 6 Level 5 Cloth, 6 Level 4 Cloth, 6 Level 3 Cloth | Boatswain Hat Drawing | 60% | 5 |
| [[item:IDName00000700\|Female Boatswain Uniform]] | 41 | 12 Level 5 Cloth, 12 Level 1 Cloth, 12 Level 3 Cloth | Boatswain Uniform Drawing | 60% | 5 |
| [[item:IDName_XZB001050\|Female Infantry Lieutenant Commander Cap]] | 41 | 20 Level 3 Cloth, 20 Level 4 Cloth, 20 Level 5 Cloth, 1 Level5 Leather, 1 Level 5 Mould | none | 60% | 5 |
| [[item:IDName00000546\|Female First Mate Hat]] | 51 | 10 Level 6 Cloth, 10 Level 5 Cloth, 10 Level 1 Cloth | First Mate Hat Drawing | 60% | 5 |
| [[item:IDName00000712\|Female First Mate Uniform]] | 51 | 20 Level 6 Cloth, 20 Level 5 Cloth, 20 Level 1 Cloth | First Mate Uniform Drawing | 60% | 5 |
| [[item:IDName00000766\|Female High-Level Laborer Uniform]] | 51 | 130 Level 6 Cloth, 1 Advanced Hide | none | 70% | 5 |
| [[item:IDName00000549\|Female Deputy Captain Hat]] | 61 | 15 Level 7 Cloth, 15 Level 6 Cloth, 15 Level 5 Cloth | Deputy Captain Hat Drawing | 60% | 6 |
| [[item:IDName00000724\|Female Deputy Captain Uniform]] | 61 | 30 Level 7 Cloth, 30 Level 6 Cloth, 30 Level 5 Cloth | none | 60% | 6 |
| [[item:IDName_XZB001054\|Female Infantry Captain Cap]] | 61 | 30 Level 5 Cloth, 30 Level 6 Cloth, 30 Level 7 Cloth, 1 Level7 Leather, 1 Level 7 Mould, 2 Secondary Cold Iron, 2 Secondary Eaglewood | none | 60% | 6 |
| [[item:IDName00000552\|Female Captain Hat]] | 71 | 20 Level 8 Cloth, 20 Level 7 Cloth, 20 Level 6 Cloth | Captain Hat Drawing | 60% | 6 |
| [[item:IDName00000736\|Female Captain Uniform]] | 71 | 40 Level 8 Cloth, 40 Level 7 Cloth, 40 Level 6 Cloth | Captain Uniform Drawing | 60% | 6 |
| [[item:IDName_XZB001056\|Female Infantry Rear Admiral Cap]] | 71 | 35 Level 6 Cloth, 35 Level 7 Cloth, 35 Level 8 Cloth, 1 Level8 Leather, 1 Level 8 Mould, 3 Superior Cold Iron, 3 Superior Eaglewood | none | 60% | 6 |
| [[item:IDName00000555\|Female Admiral Hat]] | 81 | 25 Level 9 Cloth, 25 Level 8 Cloth, 25 Level 7 Cloth | Naval Captain Hat Drawing | 60% | 7 |
| [[item:IDName00000748\|Female Admiral Uniform]] | 81 | 50 Level 9 Cloth, 50 Level 8 Cloth, 50 Level 7 Cloth | none | 60% | 7 |
| [[item:IDName00000746\|Female Economist Dress]] | 81 | 50 Level 9 Cloth, 50 Level 8 Cloth, 50 Level 7 Cloth | Economist  Suit Drawing | 60% | 7 |
| [[item:IDName00000557\|Female Ares Helmet]] | 91 | 35 Level 10 Cloth, 35 Level 9 Cloth, 35 Level 8 Cloth | Ares Helmet Drawing | 60% | 7 |
| [[item:IDName00000559\|Female Financier Hat]] | 91 | 35 Level 10 Cloth, 35 Level 9 Cloth, 35 Level 8 Cloth | Financier Hat Drawing | 60% | 7 |
| [[item:IDName00000758\|Female Honorable Financier Dress]] | 91 | 70 Level 10 Cloth, 70 Level 9 Cloth, 70 Level 8 Cloth | none | 60% | 7 |
<!-- /gen -->

#### Bags

Three bags open more slots in every bag tab, for good. You know these recipes as soon as your Sewing is high enough; there is no
drawing to find. How they work: [[guide:banking|Bank, warehouse and mail]], under Bag space.

<!-- gen:bag-crafts Bag -->
| Product | Skill level | Slots | Materials |
|---|---|---|---|
| [[item:OVR301\|Small Bag]] | Sewing 11 | +2 | 12 Level 1 Cloth, 12 Level 2 Cloth, 1 Level2 Leather |
| [[item:OVR302\|Medium Bag]] | Sewing 45 | +2 | 40 Level 3 Cloth, 40 Level 4 Cloth, 40 Level 5 Cloth, 1 Level5 Leather |
| [[item:OVR303\|Large Bag]] | Sewing 85 | +2 | 80 Level 7 Cloth, 80 Level 8 Cloth, 80 Level 9 Cloth, 3 Level9 Leather |
<!-- /gen -->

### Alchemy

<!-- gen:crafting-recipes SKILL_ALCHEMY -->
| Product | Skill level | Materials | Drawing | Base success | Seconds |
|---|---|---|---|---|---|
| [[item:IDName00003637\|Low-level Healing Potion]] | 1 | 2 Sage (Affine Cudweed) | Low-level Healing Potion Recipe | 60% | 3 |
| [[item:IDName00003643\|Low-level Poison]] | 4 | 5 Langdu | Low-level Poison Recipe | 60% | 3 |
| [[item:OVR1312\|Beans from the Embers]] | 8 | 1 Bag of Canal Beans, 1 Olive Oil, 1 Lemon | Recipe: Beans from the Embers | 60% | 3 |
| [[item:OVR1411\|Flask of Clear Water]] | 12 | 1 White Pebbles, 2 Level 2 Timber | Recipe: Clear Glass | 60% | 3 |
| [[item:IDName00003655\|Low-level Antidote]] | 12 | 4 Catnip | Low-level Antidote Recipe | 60% | 3 |
| [[item:OVR1412\|Sardines in Vinegar]] | 12 | 3 Sardine, 1 Anchovy | Recipe: Sardines in Vinegar | 60% | 3 |
| [[item:OVR11512\|Porridge for Six]] | 21 | 2 Wheat, 1 Honey | Recipe: Porridge for Six | 60% | 3 |
| [[item:OVR11513\|Tar Burner's Beer]] | 21 | 2 Beer, 1 Honey | Recipe: Tar Burner's Beer | 60% | 3 |
| [[item:OVR11613\|Dram for the Ice]] | 22 | 2 Vodka, 1 Honey | Recipe: Dram for the Ice | 60% | 3 |
| [[item:OVR14814\|Bark Dye]] | 32 | 5 Strip of Redwood Bark, 1 Hairy Root | Recipe: Bark Dye | 60% | 3 |
| [[item:OVR14114\|Colours for New Year]] | 32 | 3 Cake of Canal Blue, 2 Sheet of Print Paper | Recipe: Colours for New Year | 60% | 3 |
| [[item:OVR14815\|Creek Salmon]] | 32 | 1 Fresh Salmon, 2 Alder Chips | Recipe: Creek Salmon | 60% | 3 |
| [[item:OVR12514\|Palm Nut Soup]] | 44 | 2 Palm Nuts, 2 Yam | Recipe: Palm Nut Soup | 60% | 3 |
| [[item:IDName00003657\|Secondary Antidote recipe]] | 44 | 8 Notoginseng | Secondary Antidote Recipe | 60% | 5 |
| [[item:OVR12614\|Dried Meat]] | 48 | 4 Meat, 3 Pan Salt | Recipe: Dried Meat | 60% | 3 |
| [[item:OVR12714\|Covered Dish]] | 52 | 1 Rice, 1 Jar of Clear Butter | Recipe: The Covered Dish | 60% | 3 |
| [[item:OVR12715\|Evening Incense]] | 52 | 2 Grain of Sweet Resin, 1 Ambergris | Recipe: Evening Incense | 60% | 3 |
| [[item:OVR12814\|Fish in Palm Oil]] | 62 | 3 Fish, 1 Gourd of Palm Oil, 1 Chip of Rock Salt | Recipe: Fish in Palm Oil | 60% | 3 |
| [[item:OVR12815\|Red Camwood Powder]] | 62 | 3 Billet of Camwood, 1 Gourd of Palm Oil | Recipe: Red Camwood Powder | 60% | 3 |
| [[item:IDName00003641\|High-Level Healing Potion]] | 65 | 8 Ginseng | High-level Healing Potion Recipe | 60% | 6 |
| [[item:IDName00003653\|High-level Recovery Potion]] | 75 | 20 Reishi | High-level Recovery Potion Recipe | 60% | 6 |
| [[item:IDName00003659\|High-Level Antidote]] | 80 | 12 Pure White Lotus | none | 60% | 7 |
| [[item:IDName00003665\|High-Level Incitantia]] | 85 | 10 Bloodthirsty Flower | none | 60% | 7 |
<!-- /gen -->

### Ship-building

<!-- gen:crafting-recipes SKILL_SHIPBUILDING 10 -->
| Product | Skill level | Materials | Drawing | Base success | Seconds |
|---|---|---|---|---|---|
| [[item:IDName00004072\|Cannonproof Armor]] | 1 | 1 Pig Iron, 1 Level 1 Timber | none | 60% | 3 |
| [[item:IDName00003992\|Fire Swordfish Figurehead]] | 1 | 3 Pig Iron, 3 Level 1 Timber | Fire Swordfish Figurehead Drawing | 60% | 3 |
| [[item:IDName00003938\|Level 1 Helm]] | 1 | 1 Pig Iron, 1 Level 1 Timber | none | 60% | 3 |
| [[item:IDName00003994\|Fire Dolphin Figurehead]] | 11 | 6 Pure Iron, 6 Level 2 Timber, 6 Pig Iron, 6 Level 1 Timber | Fire Dolphin Figurehead Drawing | 60% | 3 |
| [[item:IDName00003920\|Level 2  Mast]] | 11 | 1 Pure Iron, 1 Level 2 Timber, 1 Pig Iron, 1 Level 1 Timber | none | 60% | 3 |
| [[item:IDName00003940\|Level 2 Helm]] | 11 | 1 Pure Iron, 1 Level 2 Timber, 1 Pig Iron, 1 Level 1 Timber | none | 60% | 3 |
| [[item:IDName00004076\|Enhanced Cannonproof Shield]] | 21 | 3 Bronze, 3 Level 3 Timber, 3 Pure Iron, 3 Level 2 Timber, 3 Pig Iron, 3 Level 1 Timber | none | 60% | 4 |
| [[item:IDName00004196\|Enhanced Ram Proof Shield]] | 21 | 3 Bronze, 3 Level 3 Timber, 3 Pure Iron, 3 Level 2 Timber, 3 Pig Iron, 3 Level 1 Timber | none | 60% | 4 |
| [[item:IDName00004116\|Enhanced Sail Shield]] | 21 | 3 Bronze, 3 Level 3 Timber, 3 Pure Iron, 3 Level 2 Timber, 3 Pig Iron, 3 Level 1 Timber | Enhanced Sail Shield Drawing | 60% | 4 |
| [[item:IDName00000925\|Alloy Ram]] | 31 | 4 Brass, 4 Level 4 Timber, 4 Bronze, 4 Level 3 Timber, 4 Pure Iron, 4 Level 2 Timber | Alloy Ram Drawing | 60% | 4 |
| [[item:IDName00003998\|Fire Lion Figurehead]] | 31 | 12 Brass, 12 Level 4 Timber, 12 Bronze, 12 Level 3 Timber, 12 Pure Iron, 12 Level 2 Timber | Fire Lion Figurehead Drawing | 60% | 4 |
| [[item:IDName00003924\|Level 4  Mast]] | 31 | 1 Brass, 1 Level 4 Timber, 1 Bronze, 1 Level 3 Timber, 1 Pure Iron, 1 Level 2 Timber | none | 60% | 4 |
| [[item:IDName00004000\|Fire Beluga Figurehead]] | 41 | 15 Copper, 15 Level 5 Timber, 15 Brass, 15 Level 4 Timber, 15 Bronze, 15 Level 3 Timber | Fire Beluga Figurehead Drawing | 60% | 5 |
| [[item:IDName00003926\|Level 5  Mast]] | 41 | 1 Copper, 1 Level 5 Timber, 1 Brass, 1 Level 4 Timber, 1 Bronze, 1 Level 3 Timber | none | 60% | 5 |
| [[item:IDName00003946\|Level 5 Helm]] | 41 | 1 Copper, 1 Level 5 Timber, 1 Brass, 1 Level 4 Timber, 1 Bronze, 1 Level 3 Timber | none | 60% | 5 |
| [[item:IDName00004002\|Fire Falcon Figurehead]] | 51 | 18 Green Silver, 18 Level 6 Timber, 18 Copper, 18 Level 5 Timber, 18 Brass, 18 Level 4 Timber | Fire Falcon Figurehead Drawing | 60% | 5 |
| [[item:IDName00004082\|Iron Cannonproof Shield]] | 51 | 6 Green Silver, 6 Level 6 Timber, 6 Copper, 6 Level 5 Timber, 6 Brass, 6 Level 4 Timber | none | 60% | 5 |
| [[item:IDName00004202\|Iron Ram Proof Shield]] | 51 | 6 Green Silver, 6 Level 6 Timber, 6 Copper, 6 Level 5 Timber, 6 Brass, 6 Level 4 Timber | none | 60% | 5 |
| [[item:IDName00004084\|Alloy Cannonproof Shield]] | 61 | 7 Pure Silver, 7 Level 7 Timber, 7 Green Silver, 7 Level 6 Timber, 7 Copper, 7 Level 5 Timber | none | 60% | 6 |
| [[item:IDName00004204\|Alloy Ram Proof Shield]] | 61 | 7 Pure Silver, 7 Level 7 Timber, 7 Green Silver, 7 Level 6 Timber, 7 Copper, 7 Level 5 Timber | none | 60% | 6 |
| [[item:IDName00004124\|Alloy Sail Shield]] | 61 | 7 Pure Silver, 7 Level 7 Timber, 7 Green Silver, 7 Level 6 Timber, 7 Copper, 7 Level 5 Timber | Alloy Sail Shield Drawing | 60% | 6 |
| [[item:IDName00004006\|Fire Angel Figurehead]] | 71 | 24 Gold, 24 Level 8 Timber, 24 Pure Silver, 24 Level 7 Timber, 24 Green Silver, 24 Level 6 Timber | Fire Angel Figurehead Drawing | 60% | 6 |
| [[item:IDName00004086\|Heavy Cannonproof Shield]] | 71 | 8 Gold, 8 Level 8 Timber, 8 Pure Silver, 8 Level 7 Timber, 8 Green Silver, 8 Level 6 Timber | none | 60% | 6 |
| [[item:IDName00004206\|Heavy Ram Proof Shield]] | 71 | 8 Gold, 8 Level 8 Timber, 8 Pure Silver, 8 Level 7 Timber, 8 Green Silver, 8 Level 6 Timber | none | 60% | 6 |
| [[item:IDName00004008\|Fire Titan Figurehead]] | 81 | 27 Purple Gold, 27 Level 9 Timber, 27 Gold, 27 Level 8 Timber, 27 Pure Silver, 27 Level 7 Timber | Fire Titan Figurehead Drawing | 60% | 7 |
| [[item:OVR313\|Large Ship Chest]] | 81 | 35 Pure Silver, 35 Purple Gold, 35 Level 7 Timber, 35 Level 8 Timber, 35 Level 9 Timber | none | 60% | 7 |
| [[item:IDName00003954\|Level 9 Helm]] | 81 | 1 Purple Gold, 1 Level 9 Timber, 1 Gold, 1 Level 8 Timber, 1 Pure Silver, 1 Level 7 Timber | none | 60% | 7 |
| [[item:IDName00004010\|Fire Neptune Figurehead]] | 91 | 30 Black Gold, 30 Level 10 Timber, 30 Purple Gold, 30 Level 9 Timber, 30 Gold, 30 Level 8 Timber | Fire Neptune Figurehead Drawing | 60% | 7 |
| [[item:IDName00004090\|Golden Cannonproof Shield]] | 91 | 10 Black Gold, 10 Level 10 Timber, 10 Purple Gold, 10 Level 9 Timber, 10 Gold, 10 Level 8 Timber | none | 60% | 7 |
| [[item:IDName00004210\|Golden Ram Proof Shield]] | 91 | 10 Black Gold, 10 Level 10 Timber, 10 Purple Gold, 10 Level 9 Timber, 10 Gold, 10 Level 8 Timber | none | 60% | 7 |
<!-- /gen -->

Masts and helms make a ship a little better and are never needed. What they do, and the full list for all ten levels:
[[guide:ship-stats|Ship stats and rebuilding]], under Masts and helms.

#### Ship chests

Three chests open more slots on the Article page of your ship, for good and on every ship you sail. You know these recipes as
soon as your Ship-building is high enough.

<!-- gen:bag-crafts ShipChest -->
| Product | Skill level | Slots | Materials |
|---|---|---|---|
| [[item:OVR311\|Small Ship Chest]] | Ship-building 11 | +6 | 12 Pig Iron, 12 Pure Iron, 12 Level 1 Timber, 12 Level 2 Timber |
| [[item:OVR312\|Medium Ship Chest]] | Ship-building 41 | +6 | 15 Bronze, 15 Brass, 15 Copper, 15 Level 3 Timber, 15 Level 4 Timber, 15 Level 5 Timber |
| [[item:OVR313\|Large Ship Chest]] | Ship-building 81 | +6 | 35 Pure Silver, 35 Purple Gold, 35 Level 7 Timber, 35 Level 8 Timber, 35 Level 9 Timber |
<!-- /gen -->

## Fine work

Every weapon, outfit and hat you make is better than the shop's: at least +1 on attack (weapons) or defence (clothes and
hats). With luck it is more. The chance grows with your lead, that is your skill above the recipe's level. So does the most
possible, up to 15% of the piece's own attack or defence and never less than +2. On a high recipe the same lead counts for
less. Small bonuses are common, the largest are rare. The Workshop shows the chance and the most possible before you start.
The bonus stays with the article through trades, mail, the auction house and the warehouse.

The chance of more than +1 and the most possible, for a weapon of middle strength:

<!-- gen:crafting-fine-work -->
| Recipe level | Attack of the piece | Your skill the same | 5 above | 10 above | 20 above | 40 above |
|---|---|---|---|---|---|---|
| 1 | 8 | 5%, +2 | 27%, +2 | 49%, +2 | 93%, +2 | 95%, +2 |
| 10 | 11 | 5%, +2 | 23%, +2 | 41%, +2 | 77%, +2 | 95%, +2 |
| 30 | 35 | 5%, +2 | 18%, +2 | 31%, +2 | 56%, +3 | 95%, +5 |
| 50 | 75 | 5%, +2 | 15%, +2 | 25%, +3 | 45%, +5 | 85%, +9 |
| 70 | 138 | 5%, +2 | 13%, +2 | 21%, +4 | 38%, +8 | 70%, +15 |
| 100 | 293 | 5%, +2 | 11%, +4 | 18%, +7 | 31%, +13 | - |
<!-- /gen -->

Broad, Light, High-Level, Rapid-fire and Accurate weapons hit harder than the plain weapon of their line. To put one on you
need about the skill its recipe asks for.

## Crafting stunts

<!-- gen:crafting-stunts -->
| Stunt | Skill | Max level | Use | Level 1 | Top level |
|---|---|---|---|---|---|
| Rapid Repair: Weapons | Foundry | 10 | active, 200 SP, 300 to 120 s | all weapons like new, again after 300 s | all weapons like new, again after 120 s |
| Hammer Attack | Foundry | 10 | active, 100 SP, 180 s | 25% chance to stun the target for 3 s | 70% chance to stun the target for 3 s |
| Blacksmith Spirit | Foundry | 10 | passive | max SP +5 | max SP +50 |
| Weapon Maintenance | Foundry | 10 | passive | 5% of the wear on weapons is spared | 50% of the wear on weapons is spared |
| Rapid Repair: Clothes | Sewing | 10 | active, 200 SP, 300 to 120 s | clothes and hats like new, again after 300 s | clothes and hats like new, again after 120 s |
| Split | Sewing | 10 | active, 100 SP, 10 s | takes a worn outfit or hat apart into half its materials | takes a worn outfit or hat apart into half its materials |
| Tailor Spirit | Sewing | 10 | passive | max SP +5 | max SP +50 |
| Armor Maintenance | Sewing | 10 | passive | 5% of the wear on clothes and hats is spared | 50% of the wear on clothes and hats is spared |
| Poison | Alchemy | 10 | active, 100 SP, 300 s | uses one alchemy poison: 5 blows of (5 + Alchemy level / 2) x 1 every 2 s to every enemy within 8 m of the target | uses one alchemy poison: 5 blows of (5 + Alchemy level / 2) x 10 every 2 s to every enemy within 8 m of the target |
| Apothecary Spirit | Alchemy | 10 | passive | max SP +5 | max SP +50 |
| Optimizing and Refining | Alchemy | 10 | passive | alchemy success +1% | alchemy success +10% |
| Effectiveness Enhancement | Alchemy | 10 | passive | lasting potions on yourself work 10% more | lasting potions on yourself work 100% more |
| Battle Repairing | Ship-building | 10 | active, 100 SP, 300 s | the hull mends 0.5% every 2 s for 20 s, under way | the hull mends 5% every 2 s for 20 s, under way |
| Urgent Repair | Ship-building | 10 | active, 100 SP, 900 s | in a boarding fight the hull mends 5% a second for 10 s | in a boarding fight the hull mends 9.5% a second for 10 s |
| Shipbuilder Spirit | Ship-building | 10 | passive | max SP +5 | max SP +50 |
| Optimize manufacturing | Ship-building | 10 | passive | ship building success +1% | ship building success +10% |
<!-- /gen -->

- The **Spirit** stunts raise your maximum SP, so you compose longer before resting.
- Weapon and Armor Maintenance spare your gear wear; the two Rapid Repairs mend all you wear at once, Foundry's
  the weapons, Sewing's the clothes and hats, and each level brings the next use 20 seconds nearer.
- Each craft's profession **Knowledge** special skill adds +5 % success to its articles: Foundry to weapons and heavy
  armour, Sewing to light armour, Ship-building to ship arms and equipment, Alchemy to potions and chemicals.
- Split gives back half the materials of an article; Hammer Attack and Poison are combat stunts.

Stunts are learned from a Skill Tutor; level L needs the skill at 6 x L - 5, and Hammer Attack, Split, Poison and
Urgent Repair need the skill at 60 at least (see [[guide:skills|Skills]]).

## Tips

- A crafter whose skill reaches an article's recipe level repairs it fully at their stall, lost maximum durability
  included (see [[guide:trading|Trading]]).
- Mend your own work for free: click the **Repair** icon in the Command window (Ctrl+A), then a worn article that you could make yourself. Every 10 seconds it gets back as much durability as your level in the craft; lost maximum durability comes back last. It does not work while you move, during a fight or right beside a townsperson *(guide)*.
- The plain weapons and the tools sold in shops cannot be repaired *(0.70)*; weapons made by a crafter can.
- Craft weapons and clothes a few levels above their recipe before you make them for sale: the chance is higher and the fine-work bonus bigger.
- Keep materials in the account storage so your gatherer and your crafter can share them (see
  [[guide:banking|Banking]]).
