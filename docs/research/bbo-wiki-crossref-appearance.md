# Wearable appearance: exact icon and 3D model per article

Domain: icons and worn 3D models of weapons, tools, clothes and hats. Testers reported wrong weapon models and recycled
icons (one icon for a whole weapon or uniform family). This page covers the method, the sources, the decisions and what is
still open.

- **Mapping (stable path, generator input):** `data/game/research-070/items/wearable_appearance_070.csv`. One row per
  wearable article with a model (664 rows). It holds the current and the new icon/model/colour, the source and confidence of
  each, the evidence text and a verdict.
- **Producer:** `tools/analysis/wearable_appearance.py`, with helpers `wearable_icons.py` (icon matcher) and
  `wearable_render.py` (software renderer and body matcher).
- **Applied by:** `tools/OpenVCO.ContentGen/Generator.WearableAppearance070.cs`. Models go to `ItemPropsResearch`
  (WearModel, WearModelF, WearColor). Icons of generated articles are set in generated goods. Icons of hand-made articles are
  set in `data/game/items.json`, written by `--apply-hand`.
- **Test:** `tests/OpenVCO.Integration.Tests/WearableAppearanceTests.cs`.
- **Other input:** `data/game/research-070/items/fandom_icon_matches.csv` (wiki icon URLs and their 0.70 icon match; text
  only, no images).

## Why pictures

The 0.70 client has no table from an equipment item to its icon or its model. Our hand data came from the legacy emulator
and gave whole families one icon each: every cutlass showed 210002, every uniform 2106xx. BBO-Wiki's `appearance.csv` and
`models.csv` describe characters, not article-to-icon links. So the evidence has to be pictures of the article next to
its name.

Icon ids are the same in 0.70 and BBO: all 174 BBO icon ids we matched exist, pixel-identical, in the 0.70
`TEXTURES/prop` set (see also content-sources.md).

## Evidence, strongest first

| kind | source | how | confidence |
|---|---|---|---|
| icon `fandom` | IGG-era Voyage Century wiki (voyagecentury.fandom.com), the article's own icon picture (period source) | 42 pictures downloaded before the CDN refused; matched exactly (score 1.00) to the 0.70 icon set | high (25 articles) |
| icon `bbo-shop` | BBO-Wiki `field_stock` (BBO live shop: slot title and 32x32 slot crop) | NCC on the G/B channels (robust to the red "cannot use" tint), +-2 px shifts, colour term when untinted; score >= 0.95; majority >= 60 % of observations; tinted-only observations need a margin of 0.03 | medium with 2+ observations (91), low with 1 (18) |
| icon `family` | quality variants (High-level / Light / Broad / Accurate / Rapid-fire / Refined: Chinese prefixes 高级 轻巧 宽刃 精准 速射 真 破旧) | wear the base article's icon. Every wiki and shop sample of a variant does this. Weapons only | medium or low, following the base |
| icon `tier-series` | 0.70 icon set draws each gathering tool three times in a row (inferior, normal, high-level) | the BBO shop shows members of each series (Pickaxe 140550, Inferior Vessel 140510) | medium (4) |
| model `label` | 0.70 weapon inis carry a GBK comment naming the weapon (`;[短剑]`) | the article's Chinese base name must equal the label | high (50; all already right, as ART-02 fixed them) |
| model `render` | our software render of every 0.70 body model and TexColor (611 renders) against the article's verified icon | silhouette IoU and colour, with a search over the knee crop. Accepted only when the male and the female article land, independently, on a sibling pair (male odd, female = male + 1) with both scores >= 0.5 | medium (10) or low (4) |

Weapon models could not be matched from pictures. Icons crop and perspective-draw the weapon, and a benchmark on labelled
weapons ranked the right model anywhere from 1st to 50th. Weapon models are therefore taken from labels only. Hats were not
image-matched: their models are kept and only their icons are fixed.

## Counts (664 wearable articles)

| verdict | count | meaning |
|---|---|---|
| changed | 112 | evidence differs from ours: 106 icons and 13 models (7 articles had both) |
| verified | 3 | icon and model both confirmed unchanged |
| partly verified | 23 | icon or model confirmed unchanged, the other unproven |
| unverified | 54 | no evidence, but the icon is not shared across families |
| ambiguous | 472 | no evidence and the icon is still shared by several families (recycled), or the render contradicts our body model without pair confirmation |

### Examples of changes

- **Swords and falchions:**
  - Cutlass and its variants: 210002 to 210001 (BBO shop x many; wiki: Broad Cutlass).
  - Knight Cutlass: 210004 to 210005.
  - Espandon: 210008 to 210009 (wiki).
  - Kryss: 210011 to 210008.
  - Infantry Falchion: 210016 to 210010.
  - Sailor Scimitar: 210018 to 210007.
  - Light Giant Sword: 210018 (wiki).
  - Flame Dragon Battle Falchion: 191403 (wiki).
- **Axes:**
  - Broad Axe: 210023 to 210150.
  - Hatchet: 210024 to 210151.
  - Broadax: 210025 to 210152.
  - The wiki's axe series 210153 to 210159 shifted one step: Battle-axe, Double Edge, Poleax, Panheaded, Fighter, Overlord.
- **Guns:**
  - Short Gun: 210104 to 210101.
  - Flintlock: 210105 to 210104.
  - Musket and Breech-loading Gun swapped (210103 and 210106; wiki).
- **Tools:**
  - Pickaxe: 140540 to 140550.
  - Hoe: 140560 to 210023 (BBO shop).
  - Inferior Vessel: 140401 (a potion) to 140510.
- **Clothes (icon):**
  - European Male Battle Uniform 210341.
  - Female Peddler Dress 210503.
  - Patrolling and Guardian Captain's Garment 190436.
- **Clothes (model):**
  - European Sailor Uniform 3402017/18 to 3401017/18 in colour 1.
  - European Female Sail-controller Uniform: colour 1.
  - Golden Eye Ship Captain's Uniform 3403189/90.
  - Armored Cavalry and Cuirassier armour 3403217/18.
  - Steel Plate Armor 3403219/20.
  - Agate and Jade gowns 3403247/48 (male) and 3403245/46 (female), low.
  - Patrolling and Guardian Captain's Garment 3402079/80, low.
- **Hats (icon, BBO shop, mostly low):**
  - Male Sailor Hat 190362.
  - Male Warrior Hat 190365.
  - Helmsman Hat 190310.
  - Female Warrior Hat 190331.
  - Female Explorer Hat 190376.

## Ambiguous (472): recycled icons with no evidence

These keep the current icon and model. The full list is the CSV rows with `verdict=ambiguous`. The largest groups, by
the icon they still share:

- **Weapons:**
  - 210017: Hacking Falchion, Kukri, Admiral and Ensign Command Falchion (14).
  - 210016: Bayonet, Dragon Fang Sabre, Command Officer Falchion (12).
  - 210018: Katana, dragon battle falchions, Captain Command Falchion (11).
  - 210003: Damascus Scimitar, Sabre, Lieutenant Command Falchion (10).
  - 210107: Harquebus family, Captain Gun, Green Dragon Fire Gun (7).
  - 210109: Revolver family, Vice Admiral Gun (7).
  - 210009: Pliable Spirit Sword, Captain Command Sword (6).
  - 210155: Hook Stab Axe, Rear Admiral Battle-axe (6).
  - 210102: Long-barrel Gun family, Lieutenant Gun (6).
  - Command weapons of the navy and infantry ranks share the icon of a shop weapon in every case.
- **Clothes:**
  - 210622/210623: Ares, Black/Flame/Golden/Green Dragon armour, Executer Suit (13 + 13).
  - 210600/210610: Brave Man Leather, Challenger, First Mate, Guardian, High-Level Laborer (9 + 8).
  - 191971/191973: captain garments and gowns (Ordinary/Superior).
  - Every navy/infantry rank uniform shares a 2106xx icon with a shop outfit.
- **Hats:**
  - 210216/210222: dragon and Ares helmets, Financier Hat (11 + 11).
  - 210201 to 210221: rank caps share a shop hat's icon.

The unused 0.70 icons that most likely belong to them are 2103xx to 2105xx (garments), 191852 to 191990 (armour, hats,
captain garments) and 210019 to 210031 (weapons). A source that names them is needed: more wiki pictures, a BBO
item-guide screenshot with the slot, or the 0.70 shop. To add evidence, add rows to `fandom_icon_matches.csv` or new
`field_stock` runs in BBO-Wiki, then rerun the script.

## Rerun

```
python tools/analysis/wearable_appearance.py --client <0.70 voyage> --bbo-wiki <BBO-Wiki> \
    --dump tools/OpenVCO.Dump/bin/Debug/net9.0/OpenVCO.Dump.exe --work <scratch> --apply-hand
dotnet run --project tools/OpenVCO.ContentGen -c Release -- generate --client <0.70 voyage>
```

The script keeps each row's `cur_*` columns from the previous table, so a rerun after the generator has applied it still
reports the original state. Renders (about 600 body GLBs and PNGs) go to the scratch folder and are not committed. No 0.70
or BBO image is committed; the wiki CSV holds URLs only.

## Decisions against the era rule

- BBO shop icons are accepted because BBO uses the 0.70 icon set unchanged: ids and pixels are identical.
- Where the 2007-09 wiki and BBO disagree, the wiki wins. This happened for none of the 25 wiki articles that also had a
  BBO slot.
- Low-confidence rows (a single BBO slot, a family copied from a low base, an unpaired render) are applied but tagged
  `[low]` in the item's sources. Treat them as estimates.
