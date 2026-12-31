# Item model audit: weapons, tools, hats and clothes (icon and worn model)

Date: 2026-12-18. Scope: every worn article the 0.70 server serves (687 articles with a WearProp of RightHand, LeftHand,
BodyType or Hat). The trigger was a tester report: in the Captain's Handbook the worn pictures and bag icons of weapons and
clothes "don't seem right".

Outputs:
- `tools/analysis/item_model_audit.py` writes `data/game/research-070/items/item_model_audit_070.csv`. It has one row
  per article: current and audited icon, the male and female model, the colour, the rule that decided it, confidence,
  evidence and verdict. With `--apply-hand` it also writes the icons of hand-made articles into `data/game/items.json`.
- `data/game/research-070/items/bbo_hover_icons_070.csv` records the icon BBO itself shows for 250 articles, read from
  the BBO-Wiki hover screenshots. Each hover crop was matched to the 0.70 icon set with a tint-robust correlation.
  For 12 clothes the file also records an accepted body render match.
- [Almanac picture matches](../../data/game/research-070/items/almanac_apparel_070.csv) records the source table,
  picture name, SHA-256, two closest 0.70 icons, chosen icon and evidence type for each of 121 articles.
- `tools/OpenVCO.ContentGen/Generator.ItemModelAudit070.cs` applies the table after the wearable-appearance pass.
  Models go to ItemPropsResearch, and icons of generated articles are set in `data/game/generated/items.json`.
- `tests/OpenVCO.Integration.Tests/ItemModelAuditTests.cs` covers:
  - every audited row is what the server serves;
  - known pairs taken from the client data;
  - each shop weapon family has its own mesh, and each quest-weapon tier has its own model;
  - every audited model exists in the 0.70 install for both sexes, body pairs keep their parity, and CapColor stays in 0..2.
  
  `WearableAppearanceTests` now leaves the audited keys to the new tests.
- Before/after sheets are local only, outside the repo, in `workspace/audit-shots/item-models-audit/`:
  - `before_after_<category>_NN.png` shows our render of the old model, our render of the new model, the old icon, the new
    icon and BBO's hover icon when there is one;
  - `capture/` holds the re-captured handbook pictures (the rc8 player's ItemCapture) next to the rc8 pictures.

## What the client data holds

There is no item-to-model table in either client. The server sends WearModel, WearModelF and WearColor, and
neither the 0.70 nor the BBO install maps an article to them. What the clients do hold, read from files only:

- **objects/[weapon/0|1/]<id>.ini**
  - `MODEL=object\<mesh>`.
  - 0.70's weapon inis carry GBK name labels (`;[骑士短剑]`). A label found on a single mesh is reliable. Labels repeated
    on consecutive ids come from copied files and are not.
- **Icons**: `TEXTURES/prop/<id>.tga.tx`. The ids are the same in 0.70 and BBO.
- **BBO `ModelInfos.ini`**: 83 ChangeModel suits (icon to male and female BodyType). They are all BBO-era 1922xx-1926xx
  suits, none of them 0.70 articles.
- **BBO-Wiki** (read-only): the shop-slot icons and hover screenshots of BBO's own client, which give "the icon BBO shows for
  this article".

So the evidence is pictures. The original artists drew each icon from its model, and numbered icon runs and model runs in
the same order. We rendered every 0.70 mesh with our own exporter (OpenVCO.Dump gm2gltf/actor2gltf) and a software
rasteriser:
- 203 weapon and tool meshes;
- 599 body and colour variants;
- 219 hat and CapColor variants.

Each render was set beside the 0.70 icons on contact sheets. The original comparison used local files and saved pictures.

## Follow-up with numeric BBO previews

The English BBO name table contains the same keys for all 687 Reborn wearables. The names agree after collapsing
extra spaces in four entries. Several articles share a name, including two Male Warrior Hats and two Flintlocks.
Use the item key to distinguish them. A name match alone cannot establish what an item wears.

The local BBO tooltip displayed the numeric ArmType, Photo and Model for each readable preview. The pilot and the
Reborn-only Voyage Log pass yielded 103 distinct Reborn cards, covering 42 weapons and 61 outfits. A further
inventory tooltip matched the Inferior Timber-felling Axe (IDName00003400) by its unique English name and the
title bitmap from an earlier merchant observation. Its ArmType is 1 (weapon), Photo is 140570 and Model is
4001070. ArmType describes the equipment category. It does not specify which hand bone to use. The Reborn
gathering animation keeps its LeftHand attachment. Both clients' actor INIs resolve the visible meshes, and SHA-256 agrees
on all observed mesh and icon files. The screenshots stay local. The numbers and checksums are in
`data/game/research-070/items/bbo_model_observations_070.csv`.

Of 104 matches, 101 required no changes. The other three replace unresolved rows.

| Key | Article | Observed model | Photo |
|---|---|---:|---:|
| ZZB001710 | Male Honored Captain's Garment (Superior) | 3402083 | 190438 |
| ZZB001794 | Female Honored Captain's Garment (Superior) | 3402084 | 190438 |
| ZZB001846 | Female Carol Robe (Ordinary) | 3403253 | 191970 |

Both captain cuts have a single texture variant. The Carol Robe is female-only. Its unused male fallback is
3403245, observed on an equipped Male Carol Robe (Ordinary) with Photo 191970. The title appears under two
different BBO keys, so that male counterpart is excluded from the count. The tooltip supplied no colour
field. No stats, ranks or acquisition rules were imported. These observations are from BBO and may differ from
the historical 0.70 server.

The cross-client file check also covered all 382 model numbers currently assigned by Reborn including fallbacks. The two clients
have identical mesh paths and bytes for those numbers. This establishes asset compatibility only. The other
583 item assignments still lack a direct preview. The legacy IDName keys identify localized text and did not
produce usable preview cards in this test. Count missing cards as unknown. Do not assign a model from a
neighbouring grade or the last tooltip.

The local Reborn player now supports `-itemCaptureTrace` alongside `-itemCapture`. Its `wear-models.tsv`
records the model, actor include, mesh and actual bound texture for each item submesh, including items
sharing a picture. The 687 articles produced 697 worn views and 864 material slots. All matched the local
file comparison in BBO-Wiki. The client handles two broken texture references in the original data.
Hunter's Long Spear (Ordinary) requests `hang1ztqiang09.bmp` but the texture is a TGA. The effect
`2412_newgun5.gm` on four weapons needs `object/qingnewjian.tga.tx`. Both files exist in 0.70.

`-itemCaptureFront` produces front views for comparison. The local BBO-Wiki outfit review compares
59 shop outfits against 471 original body and texture variants. The chosen model and dye rank first
for 53 outfits and within the first five for the rest. The numeric cards remain the only direct observations.

## Officer ranks and armour

The local VCO Almanac 1.09 from 2008 includes named pictures in Grafik. Many come from the base 1.05
installation. The notebook compared 115 source pictures with the original 0.70 inventory sprites using
normalised RGB correlation over the central 26 pixels in each dimension and small alignment shifts.
Scores measure image similarity. Even a perfect match does not establish a model number or dye on a live server.
The model choices use the 0.70 renders and the numbered equipment series. None replace numeric BBO previews.

- 103 rows use the nearest icon for a named picture. The Female Navigator Hat picture shows a gold helmet,
  matched to icon 190521 and model 4000927 with CapColor 2. Both Navy lieutenant grades use the same coat
  for each sex. The female junior lieutenant uses 210402 and body 3401014 with TexColor 2.
- 12 senior officer caps share identical icon art. The pair 191033 and 191034 uses the two tricorn rigs
  4000937 and 4000938. Together the named and shared pictures cover all 80 Navy and Infantry articles.
- Six treasure outfits use the adjacent cut of the pictured item. The Punisher picture matches 190869.
  The female suit uses 190870 and 3403054 by inference. These rows have low confidence.
- The European gentleman and lady use the civilian coat and dress pair 3403095 and 3403096. Their exact
  English names lacked matching artwork. The pairing remains a visual reconstruction.

## Shared appearances

The `wardrobe-fit` rule uses spare 0.70 models for 21 outfits and ten hats. Twenty-nine items shared
a model number with another wearable. Two others changed to keep the corresponding male and female
outfits together. These choices are low-confidence visual estimates. Each has a matching original
icon. None has a recorded shop picture, numeric preview or named Almanac assignment in the audit.

The Chinese names connect the four upgraded armour lines to the refined helmets. In particular,
the English Paladin body and Knight Templar helmet share the same Chinese role. The new Knight set has
a red crest, the Templar has silver plate, the Lord has crimson and gold armour and Ares has a gold
version of the spiked armour. The silver plate uses 191360 for both cuts because 191361 is green.
The Honored Captain hats use the last tricorn in each seven-model block.

Counting each intended cut once, 49 model numbers still serve multiple clothing or hat items, down
from 72. All the remaining shared groups have numeric previews, shop icons or named pictures.
The notebook shows this evidence per item. The 31 changed items use distinct models and all the
existing direct preview assignments remain intact.

## Rules (in the order the script applies them)

1. **Quest weapon lines (ZZB005, 8 lines × 10 tiers).**
   - The icon rows 191777.. and the 0.70 "new weapon" models `object/xinwuqi` 4003012.. are the same ten weapons in the
     same order:
     - model = 4003012 + 10·row + tier − 1;
     - icon = 191777 + 10·row + tier − 1;
     - row per line in key order = falchion 0, long blade 1, sword 2, giant sword 3, pistol 6, long gun 7, axe 4, broad axe 5.
   - Tier comes from the key offset (GradeTier).
   - BBO hover icons agree on 26 of the 31 tiers seen. The 5 exceptions are near-identical neighbouring icons: Gold Sword
     against Gold Giant Sword, and three axe tiers against the broad axe row.
   - The old data gave every quest weapon its base article's model (CopyBase), and swapped the falchion and sword icon rows.
2. **Quest outfit lines (ZZB001, 168 keys per line: male body, male hat, female body, female hat).**
   - There are seven looks, look = ceil(tier/2).
   - Ship captain's uniform: icons 191858.., male 3403189..195, female 3403196..202.
   - Plate armour: 191914.., 3403217../3403224...
   - Hide armour: 191942.., 3403231../3403238...
   - Gem gowns: 191970.., 3403245../3403252...
   - The headgear review pairs 4003093/4003100, 4003121/4003128, 4003135/4003142 and 4003149/4003156
     with their respective seven-look rows. The captain headband art runs in reverse order to the inferred
     hover icons. The male brown band uses 191881 and the female gold band uses 191867.
   - Captain's garments (line 1673) follow BBO's hover icons, 190434/190436/190437, and the long-coat pairs 3402069/70.. that
     those icons draw.
3. **Shop weapon families.**
   - 0.70 has 20 one-hand melee families and 20 sword or falchion meshes, 10 axe families and 10 axe meshes, and 10 gun
     families and 10 gun meshes, paired one to one.
   - The pairing follows the unique 0.70 labels where they exist, and otherwise the family's BBO-evidenced shop icon,
     compared against our renders (table in the script, `FAMILIES`).
   - Quality variants (High-level, Light, Broad, Accurate, Rapid-fire, Refined) wear their family's model and icon.
   - Two notable fixes:
     - 4000208 had been worn by about 60 articles and 4000209 by about 58, across many sword and falchion families;
     - the Cutlass (icon 210001) now wears the broad straight blade 4000039. 4000041, the second ini that carries the
       copied label [短剑], has a broad curved blade. The Sabre keeps its labelled 4000209. `WeaponModelTests` follows
       this, and also the quest sword row and the Musket family of the Refined Smoothbore (滑膛枪);
     - Damascus Scimitar and Espandon Sword (follow-up after the in-game check). The first pass gave the curved 4000041 to
       the Damascus Scimitar, but its icon 210015 shows a slim straight sword. All 78 long thin 0.70 hand meshes were
       rendered and the hilt end was cropped at the icon's framing (45-65 % of the length, 45°). The crops were then scored
       against the icon for shape and colour. 210015 matches 4000047 (short red grip, short straight cross guard, slim
       straight blade): 0.65 at 50 %, against 0.54 for 4000209, whose knuckle bow the icon lacks. The match is plain on
       the contact sheet too, so confidence is high. The Espandon Sword's icon 210009 (long red grip, long cross guard
       with knobbed ends, broad blade under the guard) ranks 4000041 first. The curve of that blade lies outside the
       icon frame. So the two families swap: the Damascus Scimitar wears 4000047 and the Espandon Sword wears 4000041
       (medium confidence). Every sword and falchion mesh is still worn by exactly one family. The command and dragon
       swords that wear these icons follow them (Captain Command Sword 4000041, Golden Dragon Sacred Sword 4000047);
     - guns were shifted by one: Breech-loading, Musket, Harquebus, Revolver and Flintlock Gun wore their neighbour's
       mesh, and the Musket mesh 4000191 was unused.
   - **Gun stance (`gun_hold`).** The server shoulders a long gun (ActionSet 6) and fires a pistol from the right hand
     (5). It used to keep a list of three long-gun models, so the reassigned long guns fell out of it. Hunter's Long
     Spear (4003085), for example, was held like a pistol. The script now gives every gun the stance of its family:
     - the Long-barrel Gun, Breech-loading Gun and Musket families (1.21-1.34 m) are long guns;
     - quest gun row 7 (line 5211: Hunter's Long Spear, Repeating Long Spear..., 4003082..91, 1.19-1.50 m, icons 191847..)
       holds long guns, and row 6 (line 5169, including the "Copper/Dark/Death/Glazed Spear" names, 4003072..81,
       0.30-0.52 m, icons 191837..) holds pistols;
     - the named rifles of icons 191412..191414 (4002416..18, 1.38-1.41 m) are long guns.

     A gun whose model belongs to none of these stops the script. The generator writes LongGun (1/0), and
     `ClientSession.WornLongGun` reads it. `WeaponModelTests` checks every gun's LongGun against the length of the mesh
     its weapon ini names.
4. **Icon series.**
   - Named weapons: 191403..191414 ↔ 4002407..4002418, and 191461..191464 ↔ 4002538...
   - Gathering tools: 140510..140710 (step 10) ↔ 4001010..4001210. Hammers, vessels and sewing kits had been worn as the
     Broad Axe 4001220.
   - Hats: 190306..190389 ↔ 4000877..4000904, and 190451..190522 ↔ 4000905..4000928, each run repeated for CapColor 0, 1, 2.
     The legacy shop hats 210201..210224 ↔ 4000192..4000207 × CapColor.
   - Captain's garments: 190431..190440 ↔ 3402069/70...
5. **BBO hover icon.**
   - Where BBO's own client shows an icon for the article, that icon is used (majority of the screenshots, at least half
     of them), and the model follows it through the series above.
   - The tint of a hover crop is not reliable, because BBO's hover highlight is red. A hat's CapColor is therefore the one
     the tint-robust match picked.
   - The apparel pass handles the two cuts separately. In the first two numbered shop ranges the
     tints repeat every 40 icons. From icon 210434 they repeat every 50. Of 231 tested variants
     209 ranked first against their expected icon. The deputy captain pair reverses the order of the
     cuts. The female Royal Knight uses 3402048 because 3401030 is absent. Two weak shop matches
     (692 and 725) are explicitly low confidence. All 59 garment matches retain their vote counts.
6. **Command and dragon weapons (XZB)** have no picture of their own. They wear a shop icon, so they wear the model that
   icon draws ("icon-family", low to medium confidence).

7. **Apparel reconstructions.** When no shop icon or card identified the piece, use matching local cuts
   for the named garment, role and rank. These are estimates. Clothing and headwear now also carry Photo
   in ItemPropsResearch so a saved stack with an old picture gets the current icon in its outgoing packet.
   Stats, wear, ownership and the stored stack are unchanged.
   - The five Dragon colours use the plate series 3403157–66 and helmets 191370–79. The female
     black helmet ships as hat/40023861.ini. The White Dragon pair uses 4002377 and 4002378.
   - The inventory can select a more accurate local icon without changing the source Photo. The green
     plate icon 191356 depicts dark armour. The quest outfits share a picture across cuts, including
     the observed female Dragon Lizard Hide Armor (3403239 with Photo 191943). Reborn draws these
     locally where the corresponding cut has no sprite. Female captain coats have their own 19044x art.
   - The Bronze Axe, Dark Axe and Dark Falchion all agree with the recorded Model and Photo. The
     rectangles came from rendering TECHNIC 8 glow planes as ordinary geometry. The client now
     reads the motive placement, scales the planes with their track and blends them additively.

## Counts against the original baseline

The verdicts measure differences from the frozen baseline. The confidence and evidence columns
distinguish reconstructed assignments from direct observations.

| Category | Unchanged | Model | Icon | Model and icon | Dye | Dye and icon | Unresolved | Total |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Clothes | 8 | 67 | 0 | 158 | 1 | 2 | 0 | 236 |
| Hats | 0 | 16 | 0 | 115 | 1 | 5 | 0 | 137 |
| Tools | 5 | 12 | 1 | 0 | 0 | 0 | 0 | 18 |
| Weapons | 56 | 138 | 38 | 62 | 0 | 0 | 2 | 296 |
| All | 69 | 233 | 39 | 335 | 2 | 7 | 2 | 687 |

Two rank battle-axes remain unresolved. The quest weapon tiers 11–14 have no wearable rows.
The initial apparel review changed the model, colour or icon fields of 243 entries relative to the preceding
preview pass. It covered 236 outfits and 137 hats. The subsequent Almanac review changed 120 appearances,
including some of the same entries. Three more rows gained evidence without changing their appearance.
The exported wearable models gained 21 previously unseen bodies and three headgear models.
Original assets, captures, comparison pages and
the pre-review snapshots stay in the local research notebook.

## Shop icons (ICON-01, 2026-12-18)

The audit above covers the 687 worn articles. Consumables and other goods (medicine, pet goods, letter paper, telescopes,
ammunition, cannons, drawings, moulds, materials) kept icons guessed by family ("icon mapping by family [estimate]"): the
Big Medicine Cabinet wore a red potion, the pet first aid kits a grain sack, the Ordinary letter paper a uniform.
`tools/analysis/shop_icon_audit.py` checks every served article that BBO-Wiki saw on a shop shelf (`field_stock`, 2946
slots, 32 x 32 crops, matched to item keys by name through the BBO and 0.70 name tables) against the 0.70 icon set: per-channel
normalised cross-correlation over a +-2 px shift (the shop crops sit 1 px low and many are tinted red when the player cannot
use the article). Icons are the same ids in 0.70 and BBO. Confidence: high = an untinted crop scoring 0.98 or more, medium
= 0.85 or more with a 0.03 margin over the next icon, else low (left alone unless a family member of the same last two name
words matched high, e.g. the cannon tiers).

Result (`data/game/research-070/items/shop_icon_audit_070.csv`), 253 served articles seen on sale:

| Verdict | Rows | What happens |
|---|---:|---|
| ok | 36 | the served icon is the shop's |
| wrong icon | 121 | fixed: 53 hand-made photos (items.json, itemprops.json, pets.json) by `--apply-hand`, the rest of the generated goods by `Generator.ShopIconAudit070.cs` |
| worn: model audit | 91 | worn articles: the model audit above decides; disagreements listed below |
| check | 5 | Grappling Hook x4, Wood Ram: the crops match no icon well; left as they are |

Pet first aid kits are not sold in BBO, so no crop exists: they take the three 0.70 first-aid boxes 192440-192442 (small,
middle, large) [estimate]. Worn articles whose untinted BBO shop crop is a different icon from the model audit's choice
(not changed here, for the model audit to settle): Male Battling Hat IDName00000500 (audit 190307, shop 190335), Male
Peddler Hat 00000502 (210223 / 210222), Arabian Male Sailor Uniform 00000661 (210385 / 210425), Male Vendor Suit 00000669
(210387 / 210347), Arabian Female Sail-controller 00000674 (210352 / 210432). Tests: `ShopIconAuditTests`.

Re-run 2026-12-19 (Cod rc8: "Ordinary Letter Paper icon is a dress, audit all shop icons again"). The letter paper already
served 190993 (the sheets and quill; 190801 is a dress) since ICON-01, and a fresh run over the same crops finds every
decided icon served, so the rows read "ok" now. New: articles on our NPC shelves that no BBO shelf showed take the one picture
their seen family shares (`unseen_families`, confidence "medium (family)", 35 rows): drawings by what they make (the base
article's NeedSkill, or BodyType / Hat; a drawing without a makingitem.ini recipe by its name: "... Uniform / Armor / Suit /
Dress Drawing" clothes, "... Hat / Helmet Drawing" hats), e.g. the Double-edged Sword Drawing 190119 like the Cutlass Drawing,
the Captain Hat Drawing 190123 like the Battle Hat Drawing, instead of the generic 140802 / 140817; and grades of one article
(the name without Low-level / Secondary / High-level / Small / Middle / Big / Large): the Secondary and High-level Medic Kit
190255 like the Low-level one. A grade that already wears another picture of the family's own run keeps it (High-Level
Healing Potion 140103 beside the Low-level's 140101).

## Weapons of another kind (2026-12-27)

Soldier96: the Dragon Edge looked like a gun. The icon series says which model a picture draws, not which weapon owns it. The
BBO server sends a kind with the bone set: 191461 / 4002538 falchion, 191462 / 4002539 **sword**, 191463 / 4002540 **gun**,
191464 / 4002541 axe. Two shop families were crossed as well: BBO's Bayonet wears 4001430 and its Espandon Sword 4000047.

| Weapon | Icon | Model | Was | Certainty |
|---|---|---|---|---|
| Dragon Edge | 191405 | 4002409 | the bone gun | our choice: the sabre with the ring pommel its Chinese name speaks of |
| Mutiple-tempered Falchion | 191461 | 4002538 | the bone sword | our choice; Muramasa has the same |
| Sword of Damocles | 191408 | 4002412 | a falchion | our choice |
| Gigantic Sword | 191462 | 4002539 | 4002412, 1.15 m | our choice: a sword of 2.06 m |
| Pharaoh's Mace | 191409 | 4002413 | a falchion | our choice: the one blunt head; the Hammer of Thunder has the same |
| Flame, Green, Golden Dragon Sacred Sword | 191406, 191408, 191407 | 4002410, 4002412, 4002411 | Bayonet, Katana, Damascus Scimitar | our choice, until they get a model of their own |
| Black Dragon Sacred Sword | 210011 | 4000049 | Sabre | our choice, until it gets a model of its own |
| Bayonet (4) | 210013 | 4001430 | 4000819 | BBO server |
| Espandon Sword (4) | 210009 | 4000047 | 4000041 | BBO server |
| Giant Sword (4) | 210018 | 4000819 | 4001430 | inferred: the blade left over |
| Damascus Scimitar (5) | 210015 | 4000041 | 4000047 | inferred: the blade left over; its hilt in the icon also fits 4000047 |

Six of our own models had a 0.70 stand-in of another kind (`data/game/item-models.json`, the same in the client's
`fallback_070_model`; seen only where our model cannot be drawn). The first four now stand in as their article's own 0.70 model, the two hangers as the slim sabre:

| Our model | Stand-in | Was |
|---|---|---|
| 4900010 officers' command sword | 4000208, sword | 4001321, a falchion |
| 4900019 Storm-Coast Sabre | 4000209, falchion | 4000051, an axe |
| 4900020 Storm-Coast Boarding Axe | 4000051, axe | 4000120, a pick |
| 4900021 Storm-Coast Arquebus | 4000161, gun | 4002139, a rapier |
| 4900036 Boat Hanger, 4900038 Ship Officer's Short Sabre | 4001320, falchion | 4002135, a straight sword |

The Dragon Edge is one-handed now, the Gigantic and the Giant Sword stay two-handed. The bone gun 191463 / 4002540 and the
rifle 191414 / 4002418 belong to nobody. To change a row: `NAMED` in `tools/analysis/item_model_audit.py`, its row in the
table, the icon in `data/game/item-pictures.json` "Articles" (stored copies follow it), then the generator.

`data/game/research-070/items/weapon_kinds.csv` lists every weapon model and picture with its kind;
`WeaponModelTests.Every_weapon_wears_a_model_and_a_picture_of_its_own_kind` holds all weapons against it.
