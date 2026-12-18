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

Each render was set beside the 0.70 icons on contact sheets. Every series below was checked picture by picture. No BBO
client was launched; no live server, launcher or patcher was contacted.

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
   - Hat icon rows: 191865 (male) / 191879 (female), 191921/191935, 191949/191963, 191977. BBO hover agrees on every tier
     seen.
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
       copied label [短剑], is a curved scimitar, so it goes to the Damascus Scimitar (icon 210015). The Sabre keeps its
       labelled 4000209. `WeaponModelTests` follows this, and also the quest sword row and the Musket family of the
       Refined Smoothbore (滑膛枪);
     - guns were shifted by one: Breech-loading, Musket, Harquebus, Revolver and Flintlock Gun wore their neighbour's
       mesh, and the Musket mesh 4000191 was unused.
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
   - Shop clothes take BBO's icon. The body model changes only where the male and female icons both match one 0.70 body
     pair, with a joint score of at least 0.6 and a margin of at least 0.05 over the next pair. Six outfits pass:
     - Arabian Battle Uniform → 3402005/06;
     - European Warrior Uniform → 3403137/38;
     - Vendor Suit → 3402009/10;
     - European Sail-controller Uniform → 3402023/24;
     - Cannon Operator Uniform → 3402017/18 TexColor 1;
     - Boatswain Uniform → 3402019/20.
6. **Command and dragon weapons (XZB)** have no picture of their own. They wear a shop icon, so they wear the model that
   icon draws ("icon-family", low to medium confidence).

## Counts (687 worn articles; verdict = the served state before this audit against the audited state)

| Category | correct | wrong model | wrong icon | wrong model+icon | wrong texture variant | wrong texture+icon | wrong icon (model unresolved) | unresolved | total |
|---|---|---|---|---|---|---|---|---|---|
| clothes: female | 2 | 30 | 0 | 7 | 1 | 0 | 16 | 57 | 113 |
| clothes: male | 3 | 29 | 0 | 8 | 0 | 0 | 17 | 66 | 123 |
| hat: female | 43 | 1 | 0 | 21 | 1 | 0 | 0 | 2 | 68 |
| hat: male | 41 | 5 | 4 | 17 | 0 | 1 | 0 | 1 | 69 |
| tool | 5 | 12 | 1 | 0 | 0 | 0 | 0 | 0 | 18 |
| weapon: axe | 18 | 12 | 25 | 0 | 0 | 0 | 0 | 2 | 57 |
| weapon: falchion | 8 | 30 | 8 | 17 | 0 | 0 | 0 | 0 | 63 |
| weapon: gun | 20 | 28 | 1 | 13 | 0 | 0 | 0 | 0 | 62 |
| weapon: quest line | 0 | 26 | 0 | 16 | 0 | 0 | 0 | 0 | 42 |
| weapon: sword | 10 | 42 | 4 | 16 | 0 | 0 | 0 | 0 | 72 |
| **all** | 150 | 215 | 43 | 115 | 2 | 1 | 33 | 128 | 687 |

Notes:
- **wrong model** covers wrong mesh and wrong gender variant. In the quest outfit lines the female articles wore the same
  base bodies as the male ones, and both wore a shop body, not the quest outfit.
- **wrong texture variant** means only the colour (TexColor or CapColor) was off.
- **wrong icon (model unresolved)**: the bag icon is now BBO's, but no 0.70 body render matched with confidence, so the
  worn model stays as it was.
- **unresolved** (128): mostly shop, casual and festival clothes with no BBO hover screenshot and a legacy 2106xx icon. Also:
  - 2 XZB battle-axes;
  - 3 hats of the captain's garment line whose tier has no BBO icon.

  For these, render matching of icon against body was tried, but our renders are too ambiguous to decide (the matcher's
  scores are kept in the scratch notes). Next step: view the bodies in-game against BBO's shop pictures.
- The quest weapon tiers 11-14 have no wearable rows in our data, so nothing was decided for them.

## Handbook pictures

The rc8 player's ItemCapture re-captured the 420 changed articles from a manifest built from the rc8 manifest, with the
audited Photo and the looks swapped in (`capture/manifest.tsv`). pictures in `capture/work2`; before/after pairs are
in `capture_before_after_*.png`. The release agent's handbook pictures are regenerated in the normal release flow
(Wiki/Export → capture-items.ps1) from the new server data. Our capture is only for checking.
