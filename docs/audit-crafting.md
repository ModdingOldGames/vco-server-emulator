# Crafting (production skills): audit against the 0.70 original

Audit of 2026-12-12. Every craft the 0.70 client offers in its Compose window, checked against the 0.70 client files and
the research tables, then fixed in the server, the content generator, the bots and the Unity client. Tags as elsewhere:
[client] read from the 0.70 files, [RE] read from the 0.70 binaries, [high]/[medium]/[low] research confidence,
[server] our own choice, [estimate] a number nobody has documented.

## 1. What 0.70 has

| Craft (skill) | Compose icon (fun.ini, commandtype 1) | makingitem.ini sections | Recipes the server builds | Tool worn |
|---|---|---|---|---|
| Sewing (SKILL_SEWING): clothes, hats, cloth, sails | fun6-9 (the four crafts) | 327 | 198 | sewing kit (Inferior / plain / High-level), badge slot |
| Forging / Foundry (SKILL_FOUNDRY): weapons, cannons, anchors, metal | fun6-9 | 220 (+20 "level 100 Foundry") | 164 | hammer (Inferior / plain / High-level), weapon hand |
| Alchemy (SKILL_ALCHEMY): potions, poisons | fun6-9 | 23 | 12 | vessel (Inferior / plain / High-level), badge slot |
| Ship building (SKILL_SHIPBUILDING): ship parts, figureheads, armour | fun6-9 | 118 | 30 | none |
| Mining (SKILL_MINING): smelting ore into metal | fun10 | 12 | 10 | none |
| Timber felling (SKILL_LUMBER): logs into timber | fun11 | 10 | 10 | none |

There is no Cooking or Carpentry skill in 0.70 (skill.ini). Planting has no compose recipes: its crops are the alchemy and
sewing materials, its stunt is Harvesting (section 6). "Fishing" cold-iron ingots (CJ0021xx), "Felting" (CJ001372/3) and 34
sections without a skill line (XZB / ZB keys) are later content and stay out. The web compound system of 2007-06-25
(IGGedwin GM post: 2 materials of level N -> 1 of N+1 in the item mall, a failure destroys one) was a web-shop feature, not
in-game processing; it is not emulated.

### How crafting starts (0.70 UI)

- dlgCompose.xml [client]: skill combo, article combo, product icon (GoodsIcon), product text, the needs box
  (mlboxMakeIntro), OK / Quit, and two check boxes: **cbxAuto** "Compound Automatically" (UITEXT208) and **cbxRecover**
  "Do you want to replace with high level materials or not?" (UITEXT2081).
- UILogic_Main.dll sends `QMI <item>` for the needs and `MakingItem <item>` / `MakingItem <item> 1` (cbxRecover ticked) [RE].
- formatstring.ini [client]: compose_condition1 "Need${2}Level${0}${1}(lack${3})", compose_ok "${0} Assembly succeed!",
  compose_error "${0} Assembly failed!".
- No NPC or workbench: compose anywhere, with the drawing learned and the tool worn (vc.woniu.com cjwt FAQ, 17173 guide
  13 [medium]). The hammer is held in the weapon hand (ru-forum 2007-07 craft guide "hammer in hands, right-click the
  recipe, press F" [medium]; BBO's item records give all three hammers ArmType 1, as the pickaxe).
- The sewing kit and the vessel go to the **badge slot** (cell 4), not the hand: seen live in BBO, reported by the owner
  2026-12-24; BBO's item records give all three vessels ArmType 6 (no record of a sewing kit), and Sina's equipment guide
  (games.sina.com.cn, 2005-04-26) names a cell for auxiliary articles, "sewing kit, telescope", beside the weapon cell for
  weapons, hoe, pickaxe, axe and hammer. Up to rc12 they went to the
  weapon hand, which was our estimate from the hammer. An older save's copy moves to the badge slot, else to the bag, else
  to the warehouse with a notice (RehomeWornAccessories).
- Second badge cell (cell 9, RoleEquip8): 0.70's interface_main.ini draws it with the badge cell's picture and Suspend.ini gives both
  the hover text "Auxiliary Articles Equipped Here". A vessel, sewing kit or telescope goes there and leaves the badge on; a
  badge goes to cell 4 only, never two at once (owner 2026-12-25). Until then a second badge or a telescope landed in cell 8,
  the outfit's (RoleEquip7 "ChangeSuite"); an older save's copy moves to its own cell, the bag or the warehouse.
- Animation: ActGroup.ini has no compose action; the craft tools' weapon models (ini/objects/weapon/0/4001220-4001280)
  all point to object\4999999, a hidden carrier [client]. So the 0.70 character shows no craft clip and no visible tool:
  nothing to fix in the client beyond the window. The timer (MakingItemTimer) is the only feedback.

## 2. Gaps found and what was done

| # | Gap | Fix | Where |
|---|---|---|---|
| 1 | `MakingItem <item> 1` (cbxRecover) was refused: the command took 2 words only, so the original client could not compose with the box ticked | 3-word form accepted; with "1" higher-level materials of the same family stand in, nearest first | CraftingCommands.cs, ClientSession.Crafting.cs MaterialPlan |
| 2 | No material families | generated recipes.json "Families": Metal / Timber (stuffmap.ini), Cloth, Ore, Log, Crop; ingredient Level = place on its ladder (the needs box now says "Need Timber Level 2 3" like the 2007 error text) | Generator.Crafting070.cs |
| 3 | No SP cost | 5 SP a compose, refused below ("You do not have enough SP to compose.") | RecipeRules.SpCost; smelting 5 SP [high], others [estimate] |
| 4 | No tool check; no craft tool items at all (Inferior Hammer was a "UseCount" article) | 9 tools (hammer / sewing kit / vessel x Inferior, plain, High-level): worn (hammer in the weapon hand, sewing kit and vessel in the badge slot), DFG 250/350/500, unrepairable, CraftLevelMax 3/7/any, plain needs skill 31, High-level 61; product level = (recipe level - 1) / 10 + 1; 1 DFG a compose | items.json, itemprops.json, ClientSession.Crafting.cs |
| 5 | Tools sold nowhere | the fan shop lists already name "Hammer", "Sewing Kit", "Vessel" and tiers: with the items known they fill 8-45 shops each (smiths, tailors, item stores, alchemists) | generator (no code change) |
| 6 | Learning a craft gave nothing | Foundry, Sewing, Alchemy give the Inferior tool and the drawing of the craft's first recipe (ru-forum 2007-07: "a sledgehammer and a recipe drop into the bag" [medium]) | rules.json GrantedTools, ClientSession.Skills.cs GrantSkill |
| 7 | No drawings: every recipe of every craft was known | recipes carry their drawing (namelist key before the product, else the family name: "Cutlass Drawing" teaches Broad / Light / High-level Cutlass); right-click learns it (consumed [estimate]), the Compose list shows only learned recipes; drawings are sold on the shop pages that sell their article (wikihouse Athens Blacksmith [medium]), price 1.5x the article [estimate]. 153 drawings matched; 40 have a seller and gate 97 recipes (Foundry 82, Sewing 7, Ship building 5, Alchemy 3); the 113 nobody sells (clothes and hats are in no 0.70 shop) gate nothing, so nothing became uncraftable | Generator.Crafting070.cs, Recipes.cs PlaceDrawings, ClientSession.Crafting.cs TryLearnDrawing, CharacterRecord.Drawings |
| 8 | Ship building failure lost half the materials | loses all ("failed ship-building compound: materials are lost", vc.igg.com Production Skills 2009 [medium-high]); others keep losing half [estimate] | RecipeRules.FailureLossPercentBySkill |
| 9 | US_ALCHEMY2 Optimize refine and US_SHIPBUILDING2 Optimized Manufacture did nothing | +1 % success a level (Suspend.ini text for alchemy; ship building's 1 % is an estimate) | RecipeRules.SuccessStunts |
| 10 | Crafted gear was always the catalogue copy | a crafted weapon may roll up to +1 AddAT, an outfit or hat +1 AddDF, per 3 skill levels above the recipe's, max 20, kept per copy (ItemStack.Bonus: tooltip, stats, mail and warehouse keep it) (ru-forum t508 2007-06-16 "the higher the producer's level, the higher the bonuses", "+20 attack" [low-medium]; step [estimate]); since 2026-12-29 at least +1 on every made piece and a chance of more by lead and recipe level (docs/guides/crafting.md, Fine work; owner's decision, ours) | ClientSession.Crafting.cs CraftBonus, Combat.cs WornSum |
| 11 | Crafted weapons and clothes stacked in the item tab | gear goes to the equipment tab one per slot (woniu: "the product appears in the equipment bag" [medium]) | CraftStore |
| 12 | Messages | "There are not enough resources to compose [X]: need [Y] n, but there is a lack of m." (ru-forum 2007-07 wording), "[Gain] You receive 1 [X]", "The work failed and the materials are lost." | ClientSession.Crafting.cs |
| 13 | Smelting recipes for Pure Iron, Copper, Purple Gold (and Thyme / Langdu / Catnip potions) missing: the English makingitem.ini words those materials unlike the namelist ("Iron Ore level 1", "Red Copper Ore") | materials read from the Chinese window_template/makingitem.ini (names match mapped.ini exactly) when the English fails: Mining 7 -> 10 recipes, Alchemy 7 -> 12 | Generator.Gameplay.cs, Generator.Crafting070.cs |
| 14 | Client: cbxAuto / cbxRecover dead; prompts "Crafted X." / "Crafting failed."; Mining and Timber missing from the skill picker | both boxes work (mark inside the XML button; Recover sends " 1", Auto composes again while nothing is lacking); prompts are the 0.70 "X Assembly succeed!" / "X Assembly failed!"; picker lists the six compose skills of fun.ini | client WorkPanels.cs ComposePanel, GameWindows.cs |
| 15 | Bots (population sim) crafted any recipe with no tool, drawing or loss rule | same rules: drawing learned or bought (shop), tool owned or bought (shop, skill requirement), success with the stunt, failure loss per craft | ActivitySimulator.cs |
| 16 | Network bots (CraftBehaviour) | study drawings in the bag, buy the tool first, wear it before composing, treat the new refusals | OpenVCO.Bots EconomyBehaviours.cs |

Unchanged and checked: success = 60 % at the recipe level, +10 % a level above, max 95 % (Steam guide [medium]);
smelting and timber processing never fail (SuccessPercent 0: igg 2008 Mining "3 ores -> 1 metal, never fails, 5 SP"
[high]); compose time 3 s + 1 s per 20 recipe levels [estimate]; XP WorkExperienceAt(recipe level), a quarter on failure.

## 3. Stunts (docs/special-skills.md)

| Stunt | 0.70 text (Suspend.ini) | Now |
|---|---|---|
| US_PLANTING3 Harvesting | "gather nearby plants, every single upgrade can collect one more crop" | harvests up to 1 + level ripe plants within 15 at once into one Pick Up window [radius estimate] |
| US_SEWING4 Split | "split the armor into cloth and material, consume 100 SP" | the outfit or hat picked (else the first in the equipment tab) gives half of each recipe material, else its level's cloth [estimate] |
| US_ALCHEMY4 Poison | "select the target, right click the special poison ... lasting poisoning damage ... increases with alchemy" | uses one alchemy poison (High / Secondary / Low-level Poison), 5 blows every 2 s of (5 + Alchemy / 2) x level to every enemy within 8 of the target [estimate] |
| US_ALCHEMY2 / US_SHIPBUILDING2 | passive success | +1 % a level |

## 4. Tests

tests/OpenVCO.Integration.Tests/CraftingAuditTests.cs: forging needs the drawing, then the hammer in hand, refuses the
higher metal without the flag and takes it with "MakingItem <item> 1", costs SP, wears the hammer, gives the [Gain] line;
ship building loses everything on failure and refuses without SP; every gated recipe's drawing and the tool tiers are on
sale; Harvesting takes 1 + level plants and Split returns the materials; Poison needs a poison and reaches the enemies.
OriginalClientAudit3Tests now wears the tutor's sewing kit before sewing.

## 5. Checked in play mode (Unity client, local server)

Character with Foundry / Sewing / Alchemy / Mining / Timber-felling learned (GM `/skill`): the tutor's tools and first
drawings arrive; Compose window lists the six compose skills; Pig Iron (3 Impure Mineral) and Level 1 Timber (3 logs)
composed; Broad Cutlass refused before the Cutlass Drawing was learned ("You have not learned the Cutlass Drawing yet."),
learned by right-click in the bag, refused without the hammer in hand, composed with it ("Fine work: attack +1"), the
product in the equipment tab; Male Sailor Hat with the sewing kit ("defence +1"); Low-level Healing Potion with the
vessel after its recipe; both check boxes tick. The compose window was tidied after a user report: the text boxes write
inside their XML viewrects, the scroll bars' stray track art is hidden, the two check box captions are no longer cut
("Auto-compound", "Use better materials"), and the needs box follows compose_condition1 ("Need 10 Level 9 Timber").
Not seen in play mode (tests only): ship building, failure loss, SP refusal, the three stunts, bots.

## 6. Open

- Left-out makingitem.ini sections: a second recipe pass (Generator.CraftingProducts070, data/game/research-070/items/
  crafting_products_070.csv, one row per section with its source and confidence) builds 50 more recipes (582 in all; 44
  new product articles: quality gun variants, High-Level outfits, casual garments, Full Dress / Wedding Gown, cannons,
  sails / hawsers / anchors, Secondary Healing Potion, Level 5 Cloth). 130 stay out, each with its reason in summary.json
  ("recipes still out"): Cold Iron of Deep Sea / Eaglewood and the level-N shells have no article (Wildwolf..Aeneas line,
  intensified and labour suits), refined and quest weapons as materials (dragon gear), the Level 7 clothing pattern
  (captain uniforms), Special Effect potions (siege prizes, timed buffs), 13 ship fittings left to the ship-equipment work.
  "Level 6 pieces of Cloth" and the misspelt materials now resolve. 11 dragon recipes that the client lists are built but
  wait for refined and legendary weapons (no refining yet). Details: docs/research/bbo-wiki-crossref-crafting.md.
- The tools' own handbooks (Container / Sewing Kit / Hammer Handbook, namelist) are not recipes in makingitem.ini.
- Drawings from quests and pirates are wired (data/game/research-070/items/drawing_sources_070.csv,
  Generator.DrawingSources070): 68 quest rewards added (97 quests now give a drawing), sea drawing drops for the 13 captain
  ranks and 30 named bosses / flagships / fleet leaders (recipes.json DrawingDrops, rolled in ReceiveSeaSpoils; rates are
  estimates: 2 % a captain, 10 % a boss). A drawing no shop sells keeps gating its recipes when a quest, loot table or
  pirate gives it; only drawings with no source at all leave their recipes ungated (Level 1-10 Mast / Helm, rams, 23
  sewing drawings such as the Level 1-10 Sail and Hawser ones).
- Bonus on other stats (hit, dodge), and a bonus that grows with how often one item was made (ru-forum "the more I made the
  same weapon the more +"), are not modelled.
- Fixed since: copies sold through stalls, auctions and player trades (and gear from parcels and the warehouse) keep their
  crafted bonus and wear, and the market prices it (docs/market-prices.md section 6a).
