# Rare Gold (DJ007069): what it is for

rc10 owner request. Rare Gold dropped from the 0.70 instance dailies, the level 90/100 choose-one rewards, the Mid-Autumn
festival, the voyage-log milestones and the team-copy floor bosses, but nothing in our world took it. This page records
what 0.70 players used it for and how the server now implements it.

## Findings

| What | Source | Confidence |
|---|---|---|
| Purpose: "Can be used to redeem good jewelries with the Seville Gold Exchange Staff and Mayan Jeweler at the Rain Forest Relic." | 0.70 client `suspend_goods.ini`, DJ007069 tooltip | high |
| NPC names `dhnpc1003` Gold Exchange Staff, `dhnpc1004` Mayan Jeweler, menu lines `rule_1006` "Gold Exchange", `rule_1007` "I want to see your precious!", articles CJ002333 Pearl, CJ002334 Black Pearl. All in one namelist block with DJ007069. | 0.70 client namelist | high |
| The Gold Exchange Staff stands in Seville Port at (-37.9, 30.8) | 0.70 `map2/1012002.ini` map pin | high |
| Prices and pieces for every tier (table below). Gold Exchange Staff, Seville Port [-38 / 30], levels 63-93. Mayan Jeweler, Salinas Suburb [-122 / -126], levels 103-120. | IGG forum "Jewelry guide", topic 53779 (2012-03-02; a 2020 note says the NPCs were later removed and the post is kept "for history's sake"), read through the Wayback Machine | medium |
| Level 120 cost: 600 Rare Gold + 50 Black Pearls + 400 million at the Mayan Jeweler, 萨利纳斯郊外 (雨林遗迹) (-122,-128) | Snail 2008 encyclopedia vc.woniu.com/2j/hccj_4.htm (already in `research-070/items/jewellery_tables.csv`) | medium |
| Pearl and Black Pearl: "Material for crafting equipment, obtained by offshore fishing" | BBO 1.9 client `DarkEquipUpdate.ini` | low (BBO) |
| Jewel stats, levels 63-93 and some 103 pieces | BBO-Wiki stat probe `data/stat-probes/equipment.csv` (25 of the 42 pieces) | low (BBO) |
| Jewel stats for the other 17 pieces | extrapolated at x1.2 a tier from the probe; the woniu Icecap necklace (35/50/25/18, SP 300) matches the extrapolation | estimate |

No 0.70 or BBO source puts Rare Gold into a recipe, shop, refining or colony system. The jewel exchange is its only
use, and the only sink for its large late-game amounts.

## Exchange (data/game/jewel-exchange.json)

| Levels | NPC | Per piece |
|---|---|---|
| 63 | Gold Exchange Staff, Seville Port | 10 Rare Gold, 1 Pearl, 1,000,000 silver |
| 73 | Gold Exchange Staff | 20 Rare Gold, 2 Pearls, 2,000,000 |
| 83 | Gold Exchange Staff | 40 Rare Gold, 4 Pearls, 4,000,000 |
| 93 | Gold Exchange Staff | 80 Rare Gold, 8 Pearls, 8,000,000 |
| 103 | Mayan Jeweler, Rain Forest Relic | 150 Rare Gold, 2 Black Pearls, 50,000,000 |
| 113 | Mayan Jeweler | 300 Rare Gold, 10 Black Pearls, 100,000,000 |
| 120 | Mayan Jeweler | 600 Rare Gold, 50 Black Pearls, 400,000,000 |

Each tier offers six Superior pieces: ring, necklace and badge of the land line, and ring, necklace and amulet of the sea line.

Land line:

| Level | Ring | Necklace | Badge |
|---|---|---|---|
| 63 | Dark Ring(Superior) (EspRes001007) BBO probe | Dark Necklace(Superior) (EspRes001033) BBO probe | Dark Badge(Superior) (EspRes001085) BBO probe |
| 73 | Glazed Ring(Superior) (EspRes001008) BBO probe | Glazed Necklace(Superior) (EspRes001034) BBO probe | Glazed Badge(Superior) (EspRes001086) BBO probe |
| 83 | Crystal Ring(Superior) (EspRes001009) BBO probe | Crystal Necklace(Superior) (EspRes001035) BBO probe | Crystal Badge(Superior) (EspRes001087) BBO probe |
| 93 | Dark Gold Ring(Superior) (EspRes001010) BBO probe | Dark Gold Necklace(Superior) (EspRes001036) BBO probe | Dark Gold Badge(Superior) (EspRes001088) BBO probe |
| 103 | Sea-Soul Ring(Superior) (EspRes001011) est. | Sea-Soul Pendant(Superior) (EspRes001037) BBO probe | Sea-Soul Badge(Superior) (EspRes001089) est. |
| 113 | Dictator's Ring(Superior) (EspRes001012) est. | Dictator's Pendant(Superior) (EspRes001038) est. | Dictator's Badge(Superior) (EspRes001090) est. |
| 120 | Polar Region(Superior) (EspRes001013) est. | Grey Dragon(Superior) (EspRes001039) est. | Dominate(Superior) (EspRes001091) est. |

Sea line:

| Level | Ring | Necklace | Amulet |
|---|---|---|---|
| 63 | Yellow Diamond Ring(Superior) (EspRes001020) BBO probe | Yellow Diamond Necklace(Superior) (EspRes001046) BBO probe | Yellow Diamond Amulet(Superior) (EspRes001098) BBO probe |
| 73 | Ruby Ring(Superior) (EspRes001021) BBO probe | Ruby Necklace(Superior) (EspRes001047) BBO probe | Ruby Amulet(Superior) (EspRes001099) BBO probe |
| 83 | Glazed Ring(Superior) (EspRes001022) BBO probe | Glazed Necklace(Superior) (EspRes001048) BBO probe | Glazed Amulet(Superior) (EspRes001100) BBO probe |
| 93 | Silk Ring(Superior) (EspRes001023) BBO probe | Silk Necklace(Superior) (EspRes001049) BBO probe | Silk Amulet(Superior) (EspRes001101) BBO probe |
| 103 | Diamond Ring(Superior) (EspRes001024) est. | Diamond Necklace(Superior) (EspRes001050) est. | Diamond Amulet(Superior) (EspRes001102) est. |
| 113 | Purple Ring(Superior) (EspRes001025) est. | Purple Necklace(Superior) (EspRes001051) est. | Purple Amulet(Superior) (EspRes001103) est. |
| 120 | Snowy Mountain(Superior) (EspRes001026) est. | Icecap(Superior) (EspRes001052) est. | Hidden Dragon(Superior) (EspRes001104) est. |

Item data is in the hand-made `data/game/itemprops.json` (all 42 pieces, coherent ladder) and `data/game/items.json`
(goods rows for the 34 pieces and the 2 pearls that the 0.70 generated data lacks). Icons are the 0.70 `TEXTURES/prop`
jewel icons (photo = family base + 7 + tier). The pearls use 0.70 look-alike icons, because the 0.70 install has no
192333/192334 [estimate].

## Implementation

- `JewelExchangeCatalog` (src/VoyageCentury.Core/Data/JewelExchange.cs) loads the JSON and places the two NPCs on open
  ground (ids 959990/959991). Each tier is one menu line. Raw dialogue options are 760 + group, 780 + offer and
  840 + offer (confirm).
- `ClientSession.JewelExchange.cs` handles the menu. The player must be in the NPC's scene and close to the NPC. Before
  taking anything, the server checks the articles (bag and bank), the silver and the bag space. Each NPC sells only its
  own tiers.
- Fishing: each successful offshore catch (SKILL_HALIEUTICS at sea) can also bring up a Pearl (2%) or a Black Pearl
  (0.5%) [estimate; BBO names offshore fishing as their source].
- The Codex shows "Exchanged for jewels" on Rare Gold and the pearls, "Exchanged at" on the jewels and "Fished" on the
  pearls.
- Tests: tests/OpenVCO.Integration.Tests/JewelExchangeTests.cs.

## Open points

- The Mayan Jeweler stands just inside the Rain Forest Relic (Mayan instance floor 1, entered from Salinas). Reaching
  them needs the instance's entry (level 120 and its Crystal Stone ticket). In 0.70 they stood at the same coordinates
  in the Salinas suburb, before the relic became an instance in our layout.
- The sea pieces keep the SKILL_HAND requirement of the existing jewel family. Their BBO cannon and sailor bonuses are
  not modelled.
- Rare Gold keeps its 0.70 shop price of 1,000. It is an exchange currency, not a sell item.
- Pearl and Black Pearl prices (1,000 / 5,000) and fishing rates are estimates.
