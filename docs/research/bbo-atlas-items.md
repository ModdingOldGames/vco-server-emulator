# BBO Atlas item catalogue (2026-12) — what Reborn took and what it left

Source: the BBO Atlas item export (`BBO-Atlas/export/item-catalogue.zip`, 10,945 records, 629 observed on the live BBO
server with properties). BBO is a later version of the game, so it is treated as a **gap filler only**: 0.70 data and
earlier sourced values always win, and no BBO price or stat is ever applied (BBO numbers are inflated; see
[bbo-wiki-crossref-items.md](bbo-wiki-crossref-items.md) and the "BBO monster HP = 2x 0.70" rule).

Pipeline (re-runnable, nothing hand-edited in generated output):

1. `python -I tools/research/bbo_atlas_items.py --atlas <export>/items.json --client <0.70 voyage> --bbo <BBO voyage> --repo .`
   writes `data/game/research-070/bbo/bbo_atlas_items_070.csv` (key, name, property, ours, bbo, decision
   apply/match/conflict/skip, confidence, reason). Rows already applied keep the value they replaced, so a re-run after
   regeneration is stable.
2. `Generator.BboAtlas070` (runs after `ApplyShopIconAudit070`) applies only `apply` rows. Every value carries the source line
   `BBO Atlas item catalogue 2026-12 (BBO server observation) [confidence]: reason (was X)` in items.json `Sources`. An icon row
   is skipped if our value changed since the table was made.
3. `BboAtlasItemsTests` checks every applied row is served, that no price / stat / worn model / zero is ever applied, the
   vessel models and the tool requirements.

## Coverage

| | count |
|---|---|
| our item keys (generated + hand-made + pets) | 4,400 |
| of those, present in the scan (case-insensitive key, U+0003 kept) | 1,009 |
| matched and observed on the BBO server (with properties) | 191 |
| matched with an icon number / with a model number | 211 / 190 |
| scan records that are none of ours | 9,936 |
| our worn articles (687) with a BBO worn model in the scan | 17 |

The scan mostly covers BBO-era items; our 0.70 shop clothes and weapons are largely absent, so it cannot audit the wearable
table broadly.

## Do BBO numbers mean the same thing as 0.70?

- **Icons: yes, exactly.** Every icon id present in both installs (428) is byte-identical (SHA-256). 108 scan icons exist only in
  BBO, 5 in neither. Of our 191 observed items 104 already wore the BBO icon.
- **Worn models: yes on known pairs.** 12 of 17 worn articles agree exactly; all 26 BBO quest-weapon "(Old)" observations follow
  our quest-weapon-line rule (same model/icon as the Ordinary tier); the Male Carol Robe (3403245 / 191970) agrees.
  The 5 disagreements:
  - **Vessel / High-level Vessel swapped (fixed).** BBO: Vessel 4001030, High-level Vessel 4001020. Renders show 4001030 is the
    dark round flask of icon 140520 and 4001020 the light faceted bottle of icon 140530; ours had them crossed. Fixed in
    `tools/analysis/item_model_audit.py` (series table), `item_model_audit_070.csv` regenerated (only these two rows changed).
  - **The three hoes (open, owner decision).** BBO 4000120 (broad blade), ours 4000050 (approved in rc10 from the owner's BBO
    screenshots, `audit-shots/rc10-hoe`). 4000120's broad blade arguably fits icon 210023 better
    (`audit-shots/bbo-atlas-items/vessels_before_after.png`, bottom rows). Not changed.
- **Ground / display models** (drawing scroll 4000688, recipes 4000690, telescopes 4000053/060/061, cannons 25xxxxx, 4000118,
  4000152, 4002204, 2700001, jewellery drop 4002190, letters 4000000) are what BBO draws for an item lying on the ground or in a
  display. Reborn draws none of them, so they are not "unused worn models". **No previously unused worn model came into use**;
  the only unused worn model the scan ties to one of our items is the hoe's 4000120 (open above).

## Applied (gap fills)

| property | applied | match | conflict (reported) | skip |
|---|---|---|---|---|
| Photo | 72 | 104 | 15 | 0 |
| Level | 8 | 62 | 46 | 75 |
| NeedSkill | 4 | 0 | 0 | 0 |
| NeedSkillLevel | 4 | 41 | 15 | 58 |
| Weight | 8 | 136 | 10 | 37 |
| DFGMax | 8 | 81 | 20 | 0 |
| WearModel | 0 | 12 | 5 | 0 |
| Price | 0 | 21 | 48 | 122 |
| stats (AddAT, AddDF, AddMaxHP, AddMaxSP, Hit, Dodge, MaxLoad) | 0 | — | 123 | — |

- **72 icons** where ours was an estimate or a placeholder (family/tier guess, 140802 letter, 140817 medal, 140101, 190101),
  the article is generated (not hand-made, not in the model or shop-icon audits) and the icon is byte-identical in 0.70 and
  BBO. Mostly the Purified / Thorned / Defensive / Cursed / Starring jewellery, the Ordinary/Superior ring, pendant, necklace
  and badge lines, the figurehead drawings (now the blueprint 190122), Sheep horn, Crab Pincers, Impure Mineral, Grappling
  Hook, Rare Gold, the guild/fleet/alliance reward scrolls. Before/after: `audit-shots/bbo-atlas-items/icons_before_after_0{1,2,3}.png`.
- **Gathering tool tiers** (were hand defaults Level 1, Weight 1, no requirement): Pickaxe / Timber Felling Axe / Hammer
  Level 4, High-level ones Level 7, Vessel 4 / High-level Vessel 7; Pickaxe and Timber Felling Axe need Mining / Lumbering 31,
  High-level ones 61; weight 5 (Inferior Hammer 2). BBO's tool numbers equal the 2007 Hoe tooltip pattern (1/4/7, 1/31/61).
  The first tier (Inferior) keeps **no** requirement: BBO asks for skill level 1, which in our server means a learned skill,
  and novices gather with it before learning anything (skipped on purpose; `EquipRulesTests` now uses the Inferior Pickaxe as
  its "no requirement" tool). Hammers' BBO requirement is "ShipbuildingOrFoundry", which we do not model (skipped).
- **Telescopes** (Pilot … Starry Night, 8): DFGMax 30 where we had none (durability; lower than the old default, no creep).

## Conflicts (BBO differs from a sourced value; not applied)

### Icons (15) — ours is hand-made or audited
| key | name | property | ours | BBO | note |
|---|---|---|---|---|---|
| EspRes001008 | Glazed Ring(Superior) | Photo | 191177 | 192022 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001009 | Crystal  Ring(Superior) | Photo | 191178 | 192023 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001010 | Dark Gold Ring(Superior) | Photo | 191179 | 192024 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001012 | Dictator's Ring(Superior) | Photo | 191181 | 192026 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001034 | Glazed Necklace(Superior) | Photo | 191597 | 192035 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001035 | Crystal  Necklace(Superior) | Photo | 191598 | 192036 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001037 | Sea-Soul Pendant(Superior) | Photo | 191600 | 192038 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001085 | Dark Badge(Superior) | Photo | 191145 | 191737 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001087 | Crystal  Badge(Superior) | Photo | 191147 | 192038 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001098 | Yellow Diamond Amulet(Superior) | Photo | 191158 | 191737 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001100 | Glazed Amulet(Superior) | Photo | 191160 | 192038 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001101 | Silk Amulet(Superior) | Photo | 191161 | 192041 | hand-made icon (data/game/items.json or pets.json) kept |
| EspRes001103 | Purple Amulet(Superior) | Photo | 191163 | 192043 | hand-made icon (data/game/items.json or pets.json) kept |
| IDName00003399 | High-level Pickaxe | Photo | 210024 | 140560 | our icon is sourced: gathering tool (namelist name); photo of the inferior tool [low]; price 70000 vcwiki (was 400 [low]): research items_fo |
| IDName00004806 | Starry Night | Photo | 190650 | 190649 | hand-made icon (data/game/items.json or pets.json) kept |

### Worn models (5)
| key | name | property | ours | BBO | note |
|---|---|---|---|---|---|
| IDName00003403 | Inferior Hoe | WearModel | 4000050 | 4000120 | worn model: decided in item_model_audit.py (see docs/research/bbo-atlas-items.md) |
| IDName00003404 | Hoe | WearModel | 4000050 | 4000120 | worn model: decided in item_model_audit.py (see docs/research/bbo-atlas-items.md) |
| IDName00003405 | High-Level Hoe | WearModel | 4000050 | 4000120 | worn model: decided in item_model_audit.py (see docs/research/bbo-atlas-items.md) |
| IDName00003687 | Vessel | WearModel | 4001020 | 4001030 | worn model: decided in item_model_audit.py (see docs/research/bbo-atlas-items.md) |
| IDName00003689 | High-level Vessel | WearModel | 4001030 | 4001020 | worn model: decided in item_model_audit.py (see docs/research/bbo-atlas-items.md) |

(Vessels are listed against the pre-fix value; after the fix they match.)

### Level, requirement, weight, durability (91)
| key | name | property | ours | BBO | note |
|---|---|---|---|---|---|
| CJ002234 | Lobster specimen | Level | 1 | 10 | ours kept |
| DJ007091 | Small Medicine Cabinet | Weight | 1 | 0.10 | ours kept |
| DJ007092 | Middle Medicine Cabinet | Weight | 1 | 0.10 | ours kept |
| DJ007093 | Big Medicine Cabinet | Weight | 1 | 0.10 | ours kept |
| EspRes000401 | Purified Rwan's amulet | DFGMax |  | 5000 | none in ours; BBO durability on an article without one is not taken |
| EspRes000401 | Purified Rwan's amulet | Level | 9 | 11 | ours kept |
| EspRes000402 | Purified Lens's eye | DFGMax |  | 5000 | none in ours; BBO durability on an article without one is not taken |
| EspRes000402 | Purified Lens's eye | Level | 9 | 11 | ours kept |
| EspRes000403 | Purified Inhumanity ring | DFGMax |  | 5000 | none in ours; BBO durability on an article without one is not taken |
| EspRes000403 | Purified Inhumanity ring | Level | 9 | 11 | ours kept |
| EspRes000419 | Exploring Finger Ring | DFGMax | 5000 | 100 | ours kept |
| EspRes000419 | Exploring Finger Ring | Level | 9 | 1 | ours kept |
| EspRes000420 | Far-watching Necklace | DFGMax | 5000 | 100 | ours kept |
| EspRes000420 | Far-watching Necklace | Level | 9 | 1 | ours kept |
| EspRes000421 | Thorned Necklace | DFGMax |  | 5000 | none in ours; BBO durability on an article without one is not taken |
| EspRes000421 | Thorned Necklace | Level | 10 | 1 | ours kept |
| EspRes000422 | Thorned Amulet | DFGMax |  | 5000 | none in ours; BBO durability on an article without one is not taken |
| EspRes000422 | Thorned Amulet | Level | 10 | 1 | ours kept |
| EspRes000423 | Thorned Finger Ring | DFGMax |  | 5000 | none in ours; BBO durability on an article without one is not taken |
| EspRes000423 | Thorned Finger Ring | Level | 10 | 1 | ours kept |
| EspRes000424 | Defensive Necklace | Level | 10 | 1 | ours kept |
| EspRes000425 | Defensive Signet | Level | 10 | 1 | ours kept |
| EspRes000426 | Defensive Finger Ring | Level | 10 | 1 | ours kept |
| EspRes000427 | Fighting Necklace | Level | 8 | 1 | ours kept |
| EspRes000428 | Fighting Amulet | Level | 8 | 1 | ours kept |
| EspRes000429 | Fighting Ring | Level | 8 | 1 | ours kept |
| EspRes000430 | Magical Defense Necklace | Level | 8 | 1 | ours kept |
| EspRes000431 | Magical Defense Signet | Level | 8 | 1 | ours kept |
| EspRes000432 | Magical Defense Finger Ring | Level | 8 | 1 | ours kept |
| EspRes000433 | Cursed Necklace | Level | 12 | 1 | ours kept |
| EspRes000434 | Cursed Signet | Level | 12 | 1 | ours kept |
| EspRes000435 | Cursed Finger Ring | Level | 12 | 1 | ours kept |
| EspRes000436 | Starring Necklace | Level | 9 | 1 | ours kept |
| EspRes000437 | Starring Signet | Level | 9 | 1 | ours kept |
| EspRes000438 | Starring Finger Ring | Level | 9 | 1 | ours kept |
| EspRes000439 | Favored Necklace | Level | 9 | 1 | ours kept |
| EspRes000440 | Favored Signet | Level | 9 | 1 | ours kept |
| EspRes000441 | Favored Finger Ring | Level | 9 | 1 | ours kept |
| EspRes000451 | Attractive Chest badge | DFGMax |  | 5000 | none in ours; BBO durability on an article without one is not taken |
| EspRes000451 | Attractive Chest badge | Level | 9 | 12 | ours kept |
| EspRes000452 | Attractive Pendant | DFGMax |  | 5000 | none in ours; BBO durability on an article without one is not taken |
| EspRes000452 | Attractive Pendant | Level | 9 | 12 | ours kept |
| EspRes000453 | Attractive Finger Ring | Level | 9 | 12 | ours kept |
| EspRes000456 | Courage Necklace | DFGMax |  | 5000 | none in ours; BBO durability on an article without one is not taken |
| EspRes000456 | Courage Necklace | Level | 2 | 8 | ours kept |
| EspRes000459 | Valiancy Necklace | DFGMax |  | 5000 | none in ours; BBO durability on an article without one is not taken |
| EspRes000459 | Valiancy Necklace | Level | 5 | 9 | ours kept |
| IDName00000333 | Cannon Balls | Weight | 1 | 7.44 | ours kept |
| IDName00000334 | Armor Piercing Ball | Weight | 1 | 0.70 | ours kept |
| IDName00003398 | Pickaxe | DFGMax | 500 | 5000 | ours kept |
| IDName00003399 | High-level Pickaxe | DFGMax | 1000 | 15000 | ours kept |
| IDName00003400 | Inferior Timber-felling Axe | DFGMax | 200 | 250 | ours kept |
| IDName00003401 | Timber Felling Axe | DFGMax | 500 | 5000 | ours kept |
| IDName00003402 | High-level Timber-Felling Axe | DFGMax | 1000 | 15000 | ours kept |
| IDName00003403 | Inferior Hoe | DFGMax | 2000 | 250 | ours kept |
| IDName00003405 | High-Level Hoe | DFGMax | 10000 | 15000 | ours kept |
| IDName00003405 | High-Level Hoe | Level | 8 | 7 | ours kept: Level 8: planting video 2007 [medium] Hoe, this tier [estimate: tier level = first seed level it adds, Planting 1 + (L - 1) x 10, |
| IDName00003405 | High-Level Hoe | NeedSkillLevel | 71 | 61 | ours kept |
| IDName00003637 | Low-level Healing Potion | Weight | 1 | 0.50 | ours kept |
| IDName00003638 | Secondary Healing Potion Recipe | Level | 1 | 3 | ours kept |
| IDName00003638 | Secondary Healing Potion Recipe | NeedSkillLevel |  | 32 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00003648 | Low-level Recovery Potion Recipe | NeedSkillLevel |  | 8 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00003649 | Low-Level Recovery Potion | Weight | 1 | 0.40 | ours kept |
| IDName00003654 | Low-level Antidote Recipe | Level | 1 | 2 | ours kept |
| IDName00003654 | Low-level Antidote Recipe | NeedSkillLevel |  | 12 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00003660 | Low-level Incitantia Recipe | Level | 1 | 2 | ours kept |
| IDName00003660 | Low-level Incitantia Recipe | NeedSkillLevel |  | 16 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00003714 | Long Sword Drawing | Level | 1 | 4 | ours kept |
| IDName00003714 | Long Sword Drawing | NeedSkillLevel |  | 31 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00003721 | Infantry Falchion Drawing | NeedSkillLevel |  | 1 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00003722 | Kukri Drawing | Level | 1 | 2 | ours kept |
| IDName00003722 | Kukri Drawing | NeedSkillLevel |  | 11 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00003744 | Long Barrel Gun Drawing | Level | 1 | 4 | ours kept |
| IDName00003744 | Long Barrel Gun Drawing | NeedSkillLevel |  | 31 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00003838 | Level 4 Cloth | Weight | 1 | 0.50 | ours kept |
| IDName00003993 | Fire Dolphin Figurehead Drawing | Level | 1 | 2 | ours kept |
| IDName00003993 | Fire Dolphin Figurehead Drawing | NeedSkillLevel |  | 11 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00003995 | Fire Sea Horse Figurehead Drawing | Level | 1 | 3 | ours kept |
| IDName00003995 | Fire Sea Horse Figurehead Drawing | NeedSkillLevel |  | 21 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00004013 | Wind Dolphin Figurehead Drawing | Level | 1 | 2 | ours kept |
| IDName00004013 | Wind Dolphin Figurehead Drawing | NeedSkillLevel |  | 11 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00004015 | Wind Sea Horse Figurehead Drawing | Level | 1 | 3 | ours kept |
| IDName00004015 | Wind Sea Horse Figurehead Drawing | NeedSkillLevel |  | 21 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00004033 | Water Dolphin Figurehead Drawing | Level | 1 | 2 | ours kept |
| IDName00004033 | Water Dolphin Figurehead Drawing | NeedSkillLevel |  | 11 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00004035 | Water Sea Horse Figurehead Drawing | Level | 1 | 3 | ours kept |
| IDName00004035 | Water Sea Horse Figurehead Drawing | NeedSkillLevel |  | 21 | ours kept (drawings and recipes take their requirement from the recipe tables) |
| IDName00004052 | Ship Armour | DFGMax | 1385 | 1338 | ours kept |
| IDName00004391 | Ordinary letter paper | Level |  | 1 | ours kept |
| IDName00004658 | Crab Pincers | Weight | 1 | 72 | ours kept |
| IDName_XZB003011 | Forging Buckshot Cannon | Weight | 5 | 120 | ours kept |

### Prices (48) and stats (123)
Never applied. BBO prices run 20-50x ours (Pig Iron 90 → 2000, Ordinary letter paper 20 → 500, Moulds up to 1.28M); BBO
jewellery stats are BBO-era power (e.g. EspRes000401 +1000 HP at level 11). Full rows in the CSV (decision = conflict).

## Ordinary letter paper
IDName00004391 serves 190993 (paper and quill), the icon the BBO server sends. The old wrong icon (a uniform) was fixed by the
2026-12-19 shop-icon audit; this scan confirms it and would have caught it (an estimate vs a byte-identical BBO icon).

## Skipped categories (not added, by design)
| scan prefix / kind | why |
|---|---|
| newpetskill, seapetskill, totemSkillBook | BBO pet / sea-pet / totem skill systems |
| ChangeModelSuit, HZTY, HZ | appearance-change and cash-shop suits, charms |
| DH | BBO stat transfer |
| AtlantisCard, AtlBoxCard, NFBCard, SWARCard, aidetaskcard, TSCtaskcard, JWtaskcard, workcard | BBO card systems |
| bkboatbox, rankbox, hw, HwDJ | gift packs / cash-shop boxes |
| petactive taming sticks, FightFlag, "(for 7 days)", "(30 days)" | timed / expiring items (no timed items) |
| DownGood | BBO instance drop placeholders |
| JD | BBO blueprints |
| TZB / RZB / XZB / ZZB "(Old)" gear | BBO-era gear lines (power creep); only used to confirm our model rule |
| Belief, medal, Newwhistle, shiphelp, ship parts, CM ships, DY ammo | BBO-only systems / ships / ammunition |

No new items were added.

## Open
- **Hoes**: 4000050 (rc10, owner-approved) vs BBO 4000120. Owner to decide.
- **Hand-made icon conflicts**: 13 Superior quest jewellery icons (EspRes001008/9/10/12/34/35/37/85/87/98/100/101/103) and
  Starry Night (190650 vs 190649) differed from BBO; ours were set by hand. Since 2026-12-25 they show BBO's number (next section).
- **Items referenced but missing** (would take the scan icon if ever added): event rewards in events.json (DJ007136, ZB005019,
  DJ007200-7203, DJ007104, propDJ3210/3212/3223/3226/3227, DJ007038-040, the propDJ3187-3191 vouchers, PropDJ3198,
  IDName00004557/4558) currently get placeholder icon 140817 at runtime; catalog-recipes refers to IDName_DJ001556…, seanpcs to
  IDName00013259 Shrapnel, research070.json to ZB005xxx rank weapons and ZZB Superior lines. Most lack server properties in
  the scan; not added (no stats to source, several are BBO-era).

## 2026-12-25: for pictures the BBO server decides

Owner's rule: where the BBO server sends a picture number for an article of ours, we take it, also against the older audits and the
"conflict" rows above. It is about pictures only, not prices, stats or worn models.

- `data/game/research-070/bbo/bbo_server_icons_070.csv` (key, photo): the 690 articles of ours seen there, now or in the Atlas export above. Every number has the same
  picture file in 0.70, byte for byte. `ItemPictureTests` checks that all of them are what we serve.
- `data/game/item-pictures.json` "Articles": what changed, with the number before (`Was`) and a class: `bbo-server` (sent for this
  article), `bbo-name` (sent for an article of the same name), `bbo-row` (the rest of a row whose first members were seen),
  `bbo-screenshot` (BBO by screenshot: seen in its shop, no number sent; owner's decision 2026-12-25), `chosen`
  (our choice, not seen). The server applies it last, over items.json, itemprops.json, seanpcs.json and recipes.json, and stored
  copies show it too (`GeneratedContent.DecidedPictures`). Original, BBO's and our number are in docs/values/item-pictures.csv.
- Superior jewellery: the server gives rings, necklaces, badges and amulets one picture a level. The 13 it was seen sending and nine
  unseen ones between or beside them (`bbo-row`) follow that; one of our hand-set necklaces had shown a ring.
- Pilose Antler keeps 170412: the server sells it as a trade good (item type 14) with that number eleven times; 110249 was one
  sighting of it as a material (type 15).
- Screenshots go by article, never by name alone: `bbo/bbo_screenshot_icons_070.csv` (key, level, photo, number of places, sure) matches a
  shop tooltip by name and required level. `items/bbo_hover_icons_070.csv` and `items/shop_icon_audit_070.csv` go by name and mixed up
  the two Flintlocks and the two Male and Female Warrior Hats; read their counts, and the "BBO shows icon" remarks of
  item_model_audit_070.csv, with that in mind. The red highlight of a slot is one fixed blend (each channel times 0.46 to 0.48, red plus 114), so with
  it taken out the colour of a picture can be told as well.
- BBO sells many clothes and hats in up to three colours under one name, a different one per port. If ours is one of them it stays.
  Eight articles were only seen in another colour than ours and follow BBO (each matched by name and level, one article of that name):
  Male Tycoon Hat, Female Sailor, First Mate and Plutocrat Hat, Male Cannon Operator Uniform, Female Deputy Captain Uniform, Male
  Trader Dress, Female Captain Uniform. The worn models keep their colour. For the Tycoon and the Plutocrat Hat three colours fit the
  screenshot nearly equally well (error 3.8 to 4.9 and 3.9 to 6.4), so the closest one is likely, not certain.
- Changed by screenshot: Superfine Mould (showed a drawing), Female Helmsman Hat (the 2008 Almanac shows our old 190343; the worn hat
  still follows that), Male and Female Warrior Hat for Sea Battle 51 (worn hats unchanged) and both Falcon hats.
- Level 1 Timber: 0.70's own list (ini/window/stuff.ini) says 190182, the BBO server 190192; the server's number is used.
