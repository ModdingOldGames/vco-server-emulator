# BBO-Wiki cross-reference: item stats and gear

Domain: equipment stats (attack, defence, accuracy, dodge, HP/SP, durability, weight, level requirement, price) and the
item-mall / timed-article cleanup. Sources, read-only: the BBO-Wiki notebook (`stat-probes/equipment.csv` quest reward
previews; `wiki.sqlite` `field_stock` and `observations` shop tooltips; `fresh-bbo` item guide / sets / progression),
the 2009 Japanese wiki rows in `data/game/research-070/vcwiki/items_found.csv`, and the 0.70 client data.
Era rule: 0.70 > 2007-09 sources > BBO. The progression model built from this: [../gear-progression.md](../gear-progression.md).

Machine-readable tables (rebuilt by `python -I tools/research/bbo_wiki_gear.py --wiki <BBO-Wiki>/data --repo .`):

- `data/game/research-070/items/gear_bbo_wiki_crossref.csv`: every compared value (1,598 rows: key, property, ours, BBO
  consensus, 2009 wiki, BBO source);
- `data/game/research-070/items/gear_bbo_wiki_070.csv`: the 1,498 values ContentGen applies (old, new, source,
  confidence, decision).

## Coverage

727 worn articles (weapons, outfits, hats, rings, necklaces, badges); 273 with BBO evidence, 82 with a 2009 wiki row.
BBO tooltip OCR noise in durability ("7501" = 750/750, "6301630" = 630/630) is cleaned against the known durability set.

## Findings and decisions

| Property | Ours | BBO-Wiki | 0.70 / period | Decision | Count |
|---|---|---|---|---|---:|
| Shop attack | 0.70 itemprops | equal in 35/44 (rest: name collisions, e.g. two "Flintlock"s 152 / 10) | 2009 wiki equal | keep ours | 0 changed |
| Shop defence | 0.70 | equal in 104/108 | | keep ours | 0 |
| Load bonus | 0.70 | equal 16/16 | | keep | 0 |
| Shop price | 0.70 | equal in 155/167; telescopes differed (ours 1,000-81,000, BBO 300-73,100) | | telescopes now at the BBO prices (0.70 has none; High Wind estimated), bbo-wiki-crossref-ships.md 2.5 | 8 |
| Durability (DFGMax, DFG) | placeholder 100 | sword 750, falchion 1260, axe/gun 630, outfits 1260/1890, hats 1260, quest 5000/1500 | 2009 wiki same numbers | 2009 wiki (79), else BBO tooltip (249), else class model [estimate] (327) | 655 |
| Weight | placeholder 3 / 2 / 1 | weapons 20, outfits 10, hats 2, quest outfit 15, quest hat 5, jewellery 1 | 2009 wiki weapons 20.00 | 2009 wiki (79), BBO (245), class model [estimate] (364) | 688 |
| Quest weapon / outfit stats (ZZB) | 0.70-scale estimates | boosted at low level (Lv 1 AT 26 vs 0.70 shop 2-8) | none | BBO only as an upper bound | 17 lowered |
| Quest jewellery (EspRes001xxx, 24 seen) | forum-2010-based estimates | BBO previews | none | adopt BBO stats and level [medium] | 138 values |
| Quest jewellery, 32 unseen | forum 2010 | none | none | keep | 0 |
| Set bonuses, refinement, upgrades (fresh-bbo sets / progression) | none | BBO-only systems | not in 0.70 | not imported | 0 |

Two BBO quest-gear outliers are ignored (they are higher than ours, so the cap does not touch them): Bronze Falchion AT 558
(OCR or boosted) and the Female Carol Robe DF 635 (event outfit).

### Quest gear capped at BBO

| Article | Stat | Ours | Now (BBO) |
|---|---|---|---|
| ZZB005035 Purple Falchion (Superior) | HP | 636 | 558 |
| ZZB005036 Dark Falchion (Superior) | HP | 727 | 670 |
| ZZB005037 Glazed Falchion (Superior) | AT / HP | 227 / 818 | 221 / 804 |
| ZZB005119-121 Purple / Dark / Glazed Sword | HP | 636 / 727 / 818 | 558 / 670 / 804 |
| ZZB005188 Repeating Rifle (Ordinary) | AT | 135 | 128 |
| ZZB005203 Dark Spear (Superior) | AT / HP | 173 / 636 | 167 / 558 |
| ZZB005204 Death Spear (Superior) | AT / HP | 213 / 727 | 201 / 670 |
| ZZB005205 Glazed Spear (Superior) | AT / HP | 256 / 818 | 241 / 804 |
| ZZB005287-289 Purple / Dark / Glazed Axe | HP | 636 / 727 / 818 | 558 / 670 / 804 |

### Quest jewellery level change

BBO lists the quest jewellery 8 levels lower than our ladder (Iron Ring 3 not 11, Bronze 13 not 21, ..., Dark Gold 93 not
96). With no 0.70 or period source for these pieces, the BBO level is taken [medium]; the stats mostly drop (Yellow
Diamond Necklace AT 38 -> 12, Ruby Amulet AT 43 -> 14), a few rise slightly (Gold Ring AT 12 -> 14).

## No timed items, no cash shop

Design rule (AGENTS.md "No timed items, no cash shop, no pay-to-win"). Our item properties carry no expiry field (only
pets have an ExistTime, and that is a pet's lifetime, not an article's); the BBO `expiry_minutes` articles (for example
HZ000369 Christmas Revelry Jacket, DJ007953 Explorer's Chest) are not in our goods. The articles below stay defined (old
saves, tooltips) but are blocked by `data/game/no-cash-shop.json` + `CashShopPolicy`: they come off every shelf and starter
kit. Before this, 18 of them were on the shelf of the server-added Apothecary (NPC 131, which took the first 48 buff
articles by key) and the pet bag was sold by the Pet Merchants 160-163; the other 12 socket gems had no grant path but are
listed so a longer shelf cannot pick them up. The Apothecary now sells the 33 remaining buff articles. `NoCashShopTests` also checks that no quest, loot, treasure, event or recipe list grants one.

| Key | Name | Why | Effect | Evidence |
|---|---|---|---|---|
| `DJ003164` | Great blessed pellet | item mall; timed booster | 168 h of double EXP (and no drop on death), time runs offline too | IGG forum GM post tid 24362 (2008-01-29, MYL05): 'item mall/auction item' [high] (research-070/igg-forum/rules_found.csv) |
| `DJ003165` | Blessed pill | item mall; timed booster | double EXP for 6 h | same family as the Great blessed pellet (IGG GM post 2008-01) [medium]; Zephyrus forum 2008-02 'Double-XP scroll ... item mall' [medium] |
| `DJ003166` | Small Blessed pellet | item mall; timed booster | 12 h double EXP, no drop on death; 'the valid time will be deducted whether you are online or not' | client tooltip (BBO-Wiki csv/items.csv); family of the Great blessed pellet [medium] |
| `DJ003167` | Blessed pellet | item mall; timed booster | 24 h double EXP | family of the Great blessed pellet (IGG GM post 2008-01) [medium] |
| `DJ003197` | Wish Roller | item mall; booster | double drop rate until logout | item-mall booster family (Buffs.ini text); no in-game source in any 0.70 or period table [medium] |
| `DJ003198` | Prayer Roller | item mall; booster | double EXP until logout | item-mall booster family (Buffs.ini text); no in-game source in any 0.70 or period table [medium] |
| `DJ003156` | Guardian spell (1 hour) | item mall; timed | no item loss on death for one real hour | client tooltip 'the valid time is one hour' (BBO-Wiki csv/items.csv); item-mall protection [medium] |
| `DJ003157` | Guardian spell (2 hours) | item mall; timed | no item loss on death for two real hours | as Guardian spell (1 hour) [medium] |
| `DJ003158` | Guardian spell (4 hours) | item mall; timed | no item loss on death for four real hours | as Guardian spell (1 hour) [medium] |
| `DJ003602` | Phase 3 Automatic skill practice scroll of voyage (for 3 hours) | item mall; timed booster | skill EXP every 10 s while idle, offline too | IGG item mall 2009 'Training Aids' (vc.igg.com/mall/item.php?item_type=8, Wayback 2009): the Phase 3 automatic practice scrolls at 27 points [high] |
| `DJ003603` | Phase 3 Automatic skill practice scroll of trade (for 3 hours) | item mall; timed booster | as above | IGG item mall 2009 Training Aids [high] |
| `DJ003604` | Phase 3 Automatic skill practice scroll of sea battle (for 3 hours) | item mall; timed booster | as above | IGG item mall 2009 Training Aids [high] |
| `DJ003605` | Phase 3 Automatic skill practice scroll of medicine (for 3 hours) | item mall; timed booster | as above | IGG item mall 2009 Training Aids [high] |
| `DJ003606` | Phase 3 Automatic skill practice scroll of bare-handed fighting (for 3 hours) | item mall; timed booster | as above | IGG item mall 2009 Training Aids [high] |
| `DJ003622` | Phase 3 Automatic skill practice scroll of medicine (for 6 hours) | item mall; timed booster | as above | IGG item mall 2009 Training Aids, 27 points (same name) [high] |
| `petpackage001` | Pet enlargement Bag | item mall | +1 pet bag slot per use | IGG item mall 2009 'Pets' tab, 15 points (research-070/pet_items.csv, Wayback 2009-09-17) [high] |
| `DJ006677` | Dodge Stone (Old) | item mall | socket gem | IGG item mall 2009 'Refining' tab sells the gem packages (Attack/Defense/Accuracy/Dodge Package, Compound Stones, Crystal Bags); BBO tooltip of the stones: 'Can be obtained from Item Mall and Logistics Exchange' [medium] |
| `DJ006685` | Attack Power Stone | item mall | socket gem | as Dodge Stone (Old) [medium] |
| `DJ006686` | Defense Stone | item mall | socket gem | as Dodge Stone (Old) [medium] |
| `DJ006687` | Accuracy Stone | item mall | socket gem | BBO tooltip DJ006687 'Can be obtained from Item Mall and Logistics Exchange' (BBO-Wiki item-guide effects.csv) [medium] |
| `DJ006688` | Dodge Stone | item mall | socket gem | as Dodge Stone (Old) [medium] |
| `DJ006689` | Health Stone | item mall | socket gem | as Dodge Stone (Old) [medium] |
| `DJ006691` | Damage Bonus Stone | item mall | socket gem | as Dodge Stone (Old) [medium] |
| `DJ006692` | Damage Reduction Stone | item mall | socket gem | as Dodge Stone (Old) [medium] |
| `DJ006693` | Critical Stone | item mall | socket gem | as Dodge Stone (Old) [medium] |
| `DJ006694` | Anti-Critical Stone | item mall | socket gem | IGG item mall 2009 Refining tab 'Anti-Critical Crystal Bag' [medium] |
| `DJ006695` | Parry Stone | item mall | socket gem | IGG item mall 2009 Refining tab 'Parry Crystal Bag', 'Compound Stone (Parry)' [medium] |
| `DJ006696` | Technique Stone | item mall | socket gem | IGG item mall 2009 Refining tab 'Technique Crystal Bag' [medium] |
| `DJ006697` | Physique Stone | item mall | socket gem | IGG item mall 2009 Refining tab 'Physique Crystal Bag' [medium] |
| `DJ006698` | Reaction Stone | item mall | socket gem | IGG item mall 2009 Refining tab 'Reaction Crystal Bag', 'Compound Stone (Reaction)' [medium] |
| `DJ006699` | Willpower Stone | item mall | socket gem | IGG item mall 2009 Refining tab 'Willpower Crystal Bag', 'Compound Stone (Willpower)' [medium] |

Kept on purpose: the cosmetic weather spells (Rose Rain, Cherry Blossom Rain, Snowflake: no advantage, and no mall
evidence for 0.70), the battle medicines and infantry/naval kits (no mall evidence), pet capture foods and first-aid kits
(core taming consumables the 0.70 pet trader sells), DJ003193 High Wind Spell (quest 365 needs and gives it) and DJ006671
Cracked Magic Stone (quest 494 reward). Already left out before this work: second-generation pets, taming sticks
(docs/pets.md), the item mall window ("The item mall is not available on this server.").

Evidence pages: IGG English item mall, Wayback captures from 2009 of `vc.igg.com/mall/item.php` (item types 1, 2, 5, 6, 8,
9: costumes, event keys, repair bags, skill manuals, automatic practice scrolls, promoting books, magic stones, crystal
bags, compound stones, gem packages, siege depot ships, treasure boxes, taming sticks); IGG forum GM post tid 24362
(2008-01); Zephyrus guild forum (2008-02).
