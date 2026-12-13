# Items research for VCO 0.70: recovered and consolidated

Recovered 2026-12-10 from an interrupted Antigravity run (main agent a3c817ae; three browser subagents 2d96e272 equipment, aa4d9e3c jewellery+ships, 450f0373 rules). All three subagents died on quota (429) before reporting; everything below was rebuilt from their saved page texts and the main agent's local client audit. Raw copies: antigravity-recovery/ in the session scratchpad.

Prompt: RESEARCH_PROMPT_ITEMS_070.md, list: missing_items_070.csv (1,548 keys).

## Files
| File | Rows | Content |
|---|---|---|
| items_found.csv | 257 | one row per item key with sourced facts (client quest/recipe source + web stats) |
| equipment_rules.csv | 68 | combat, durability, repair, death, slots, inventory, logbooks, choice quests, shipbuilding, figurehead upgrades |
| ship_equipment_tables.csv | 287 | armour 40, cannons 72, rams 10, grapples 52, mines 50, figureheads 48 + 1 upgrade, kits 9, ammo 5 |
| jewellery_tables.csv | 181 | 52pk 863902, colony Lv1-12, Tieba, Maya crafting, 52pk 2007, Fandom |
| reference_equipment_tables.csv | 1,095 | vc.igg.com 2007 Clothes 130 / Hat 110 / Falchion, Sword, Axe, Gun 25 each; vc.woniu 2012 ladders; 177 Fandom infoboxes |
| choice_reward_quests_070_client.csv | 58 | NewTask reward lines with keys + level conditions; 28 are true choose-one |
| web_choice_quests.csv | 16 | Chinese web choose-one quests |
| extra_world_facts.csv | 428 | world facts not in the delivered *_found.csv (incl. 2005 17173 table of 137 monsters WITH drop chances, 14 sea bosses with respawn, shop inventories, missing quest chains) |
| extra_item_facts_from_world_agents.csv | 102 | item facts the earlier world agents fetched |

Rows were spot-checked, not all verified against pages.

## Coverage (items_found.csv)
| Family | Keys | Rows | With stats | Notes |
|---|---|---|---|---|
| quest_armour_hat | 90 | 90 | 88 | vc.woniu 2012 profession pages (Chinese, later version, low) |
| quest_weapon | 42 | 42 | 15 | only Old + Superior grades; 27 Ordinary items no numbers |
| jewellery_or_relic | 57 | 29 | 3 | only Hurricane Island trio |
| named_weapon | 31 | 31 | 1 | Refined Overlord's Axe (Fandom 2013); icon URLs for 6 Refined |
| armour_hat | 24 | 8 | 2 | Refined Lord Helmet M/F: HP 270, Def 35, 900,000 silver, Sea battle 81 (vc.igg 2007) |
| ship_equipment | 6 | 5 | 5 | 4 figureheads + Ship Armour Lv1; IDName00004301 unresolved |
| material_or_misc | 151 | 41 | 0 | mast/helm/cloth recipes from client |
| quest_token_box_or_key | 63 | 11 | 3 | Poseidon Images = Lv10 figureheads |
| discovery_logbook | 1084 | 0 | - | not researched |

## Key findings
- Dark = Black Gold (乌金), Lv71 tier for melee: Purple from NewTask-36-850 (Level 60), Dark from NewTask-47-860-B "Practical Quest" (Level 71: Dark Falchion ZZB005036, Dark Sword ZZB005120, Dark Axe ZZB005288, Death Spear ZZB005204), Glazed from NewTask-55-868 (Level 80). Key positions = tiers 7/8/9 = Lv61/71/81.
- Guns differ: Dark Spear ZZB005203 = Lv61 tier (暗金 is the Lv61 gun), Death Spear = Lv71.
- NewTask-39-870 "Revenge" labels EspRes001033 "Black Gold Necklace". EspRes001036 ambiguous (quest text Black Gold, item name Dark Gold; NewTask-60-880 Level 120).
- Choice rewards: 28 of 58 lines are choose-one (starter weapons: The Birth of New Hero x2, Collect Production Tools, Grant's Supplies; Bronze 21 / Silver 31 / Purple 60 / Dark 71 / Glazed 80 weapon tiers; 10-option armour sets; jewellery pairs; weapon-dependent enhancement; Eos' Thanks M/F). Others are fixed bundles.
- Ships: WikiHouse (IGG English Jan-May 2007) Lv1-10 armour/cannons/rams/grapples/mines. Figurehead prices (52pk): Fire Dolphin 37,836; Water Sea Horse 152,613; Water Lion 381,922; Fire Falcon 1,206,430. Helm = rudder. Masts/helms crafted with Ship Building (Lv1 at 1 .. Lv10 at 91, Black Gold); use in shipbuilding not found. Ragingflame/Windstorm/Divine-power Poseidon Image = Lv10 special figureheads (Ship Building 91, Black gold, Cold iron of deepsea, Eaglewood; medium). Figurehead upgrade: 6th failure after 5 destroys it.
- Rules: land damage = 0.9*Atk^2/(Atk+2*Def)*(1+inc%-red%) (fitted to 2012 calculator; floor page says 25%, observed 30%). Weapon vs defence: sword x1, falchion +20%, axe -20%, gun -70%. Guns: longest range, very low hit, no personal ammo (cannonballs in 6-slot ship ammo column). Durability: weapons per hit dealt, armour per hit taken; tools unrepairable, stop at 1; charms/beliefs never wear; NPC repair lowers max durability; guns no wear before 0.76 (inference). Death equipment drop depends on infamy. Inventory: right-click uses; 3 bag tabs; load limit.
- Jewellery (need Sea Battle 110 + Bare-hand 110): Rwan's amulet atk 40 def 50 hit 25 dodge 10 HP 1000 SP 100 passive +5 dmg cap +5 paralysis 5%/10s move +15%; Lens's eye same base + crit +5; Inhumanity ring atk 25 def 35 hit 20 dodge 10 HP 500 SP 50 dmg cap +5 DoT atk speed +5. Purification only for Black Skeleton jewellery (holy water, NPC 圣徒 Seville).

## Sources
vc.igg.com Equipment.php (Wayback 2007); vc.woniu.com jjzl/zbdj_* (2011-12), live (2013), 2j/ (2008); WikiHouse voyage wiki; hhsj.52pk.com 1113xx-1114xx, 116075, 142451, 863902; hhsj.17173.com; Baidu Tieba p/560131521; StrategyWiki; tristansguide; voyagecentury.fandom.com; local NewTask.idres, makingitem.ini. Unreachable: RageZone (Cloudflare), 2009 vc.igg.com snapshots (503), vc.woniu fzrw.html.

## GAP LIST
Per family:
- quest_weapon: no 0.70 stats; 27 Ordinary no numbers; no durability/price; long-weapon sub-lines name-matched only; EspRes001036.
- quest_armour_hat: only Chinese 2012 numbers, no M/F split; no durability/price.
- named_weapon: no stats for 14 Treasure + 15 of 16 Refined; no special skills, prices, icons.
- armour_hat: no stats Refined Knight / Knight Templar / Ares helmets; 14 suits nothing.
- jewellery: no metal/gem ladder stats; 8 named sets not found; Purified relics; Exploring Finger Ring, Far-watching Necklace named only; Pure Gold Mask; no prices/durability.
- ship_equipment: IDName00004301; cannon price/durability; ram price; battle kits.
- material_or_misc: 110 keys nothing.
- tokens/boxes: 52 keys nothing; no box contents / right-click behaviour.
- discovery logbooks: not researched; icons unconfirmed.
- icons: only some later-version Fandom URLs.
Per rules topic:
- combat: 0.70 formula unconfirmed; hit/dodge/crit formulas; gun range metres / hit rate.
- durability: loss per hit/gather/death; repair prices; max-durability loss per repair; behaviour at 0; Almighty Repair Kit price.
- inventory: right-click equip of gear unconfirmed; stack sizes; full-bag behaviour.
- quest rewards: IGG English choose-one list; starter weapon names on Chinese page.
- ships: mast/helm use; cannon + ram prices; battle kits; figurehead upgrade costs above Sea Horse.
- jewellery: ladder + set tables; Hurricane relic purification.
Next sources: Wayback vc.igg.com 2009; forum.vc.igg.com t=14898 (figureheads); RageZone v0.5 thread (needs human for Cloudflare); hhsj.17173.com item pages 03-08; 52pk 111292-series; other tooltip INI files in the 0.70 client.
