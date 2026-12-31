# Item mechanics gap: BBO-Wiki and 0.70 item effects vs OpenVCO

Status 2026-12-17. Question asked: do items carry mechanics we are missing, for example ship items that widen the firing arc?

## Sources mined

- BBO-Wiki (read-only): `data/csv/items.csv`, `tooltips.csv`, `item_observations.csv`, `observations.csv`, `field_stock.csv`,
  `names.csv`, `notes.csv`, `data/fresh-bbo` (item guide, sets, progression) and `data/wiki.sqlite`.
- The 0.70 client:
  - `ini/window/suspend/data/suspend_goods.ini`. Its `[common]` section is the template for every item tooltip, so it lists
    every item property the 0.70 client can show.
  - `Suspend.ini`, `makingitem.ini`, `numtostring.ini` and `task.ini`.
  - The namelist.
  - `MODELS/object/armor` and `ini/objects/statuary`.
- Period pages already in `data/game/research-070`: WikiHouse 2007, 52pk international data pages and GameFAQs, plus BBO
  live tooltips.

There are 10,646 distinct item rows: 3,090 from 0.70 (VCO070) and 7,556 from BBO. Each item's effect text was sorted into
the categories below. Counts are given as 0.70 rows / BBO rows / live BBO tooltip hits.

## Effect catalogue

| Effect category | 0.70 / BBO / live | Example items | Our status |
|---|---|---|---|
| ship.hull_sail_max (hull/sail durability +) | 24 / 32 / 16 | Fire Dolphin Figurehead (+80 hull, +90 sail) | **implemented now** (figureheads) |
| ship.load (+ cargo) | 1 / 4 / 18 | Water figureheads (+51..463 load) | **implemented now** |
| ship.cannon_slots (+ cannons) | 1 / 7 / 0 | Fire Neptune (+22 cannons) | **implemented now** (half on each side) |
| ship.sailors_max | 0 / 3 / 0 | Wind figureheads (+5..126 sailors) | **implemented now** |
| ship.propulsion_turn (sail drive, oar, turning) | 15 / 21 / 0 | BBO figureheads "Turning Degree"; 0.70 template AddRotSpeed / AddSailDrive | 0.70 figurehead values are all 0, so nothing to add. Turning comes from the hull. |
| ship.storm_burn_smoke_resist | 4 / 7 / 0 | every figurehead: burn / smoke / storm % | **implemented now** (Stormproof, BurntResist, FogEffectResist) |
| ship.armour_dmg_reduction | 8 / 8 / 11 | Ship Armour, Cannonproof, Sail Shield, Ram Proof Lv1-10 | **implemented now** |
| ship.cannon_stats (AT, range, arc, reload, burn/smoke/light chance) | 15 / 99 / 250 | cannons, mortars, throwers | Already implemented (cannon data, SeaWeapons). The firing-arc bonus is below. |
| ship.ram_hook | 5 / 6 / 18 | rams, grappling hooks | Already implemented (SeaRam, grapple) |
| ship.repair_heal_kit | 113 / 120 / 100 | repair kits, sail cloth | Already implemented (RepairKit buffs) |
| ship.pirate_avoid | 13 / 14 / 0 | Protecting flags | Already implemented (ProtectingFlag). Timed versions are excluded. |
| ship.transform | 6 / 6 / 0 | mall ship transforms | Excluded (cash shop) |
| char.attack_def_hit_dodge | 278 / 535 / 30 | AddAT, AddDF, AddHitRatio, AddDodgeRatio | Already implemented |
| char.hp_sp | 243 / 327 / 0 | AddMaxHP, AddMaxSP | Already implemented |
| char.regen | 39 / 40 / 0 | AdjRenewHpSpeed / AdjRenewSpSpeed | data present, no mechanic (deferred) |
| char.crit | 78 / 232 / 1 | DoubleDamage | Already implemented. DoubleDamage0 is missing (deferred). |
| char.dmg_bonus_reduction | 193 / 446 / 288 | AddDamageScope, Ward, BdSkillHap | Partly implemented. AddWardRatio, BdSkillHap and AddDamageScope0 are missing (deferred). |
| char.attack_speed | 18 / 22 / 23 | AddFightRate | data present, no mechanic (deferred) |
| char.move_speed | 121 / 377 / 5 | Crystal Shoe IDName00004406 | data present, no mechanic (deferred) |
| char.proc_on_hit | 88 / 182 / 0 | PalsyRate, OnUSShot1Rate, HPReduceRate | data present, no mechanic (deferred) |
| char.status_immunity_cure | 43 / 61 / 18 | antidotes, cures | Already implemented (buff catalogue) |
| char.attributes | 138 / 334 / 42 | Physique, Backbone, Response | Already implemented |
| char.load | 20 / 122 / 19 | AddMaxLoad | Already implemented |
| char.skill_grant (books, drawings) | 627 / 932 / 0 | skill books, drawings | Already implemented |
| char.monster_avoid | 8 / 8 / 0 | repellents | Already implemented (buffs). Timed versions are excluded. |
| char.exp_boost | 192 / 222 / 0 | exp scrolls | Mostly mall or timed items, so excluded |
| econ.discount_tax | 0 / 21 / 0 | GoodsGiscount % | Exists only in the BBO later system and in the 0.70 template. No 0.70 item carries it. |
| gather.tool | 24 / 26 / 163 | GatherSkill tools, FishingScore / BaitLevel | Tools are implemented. Bait and fishing score are deferred. |
| explore.discovery | 11 / 26 / 0 | Golden Compasses IDName00004404 | Already implemented |
| pet | 116 / 340 / 97 | whistles, pet food | Already implemented (docs/pets.md) |
| refine_socket | 179 / 654 / 0 | refining stones, Hole_0-4 | later system (BBO) |
| teleport_return | 59 / 80 / 0 | return scrolls | Already implemented |
| guild_city | 173 / 176 / 0 | guild and city articles | Already implemented (alliance and colony) |
| timed_or_mall | 190 / 347 / 0 | expiring or cash-shop items | **excluded** (AGENTS.md: no timed, cash-shop or pay-to-win items) |

## Firing arcs: what widens them in 0.70

- **No 0.70 figurehead or other ship item carries a firing-arc bonus.**
  - The 0.70 `suspend_goods.ini` template has "Plus Firing Angle ${FireAngle_f}" and "Plus Firing Range ${Flight_f}"
    lines, but they appear only on the cannon tooltip.
  - The bonus they show comes from the profession route stunts:
    - Cannon Frame Improvement, WORK_USKILL_PJGL: "Increases the canon firing-angle by 3/6/9 points";
    - Trajectory Research, WORK_USKILL_DDYJ: cannon range +5..25;
    - WORK_USKILL_PS: a temporary +25 range.
  - The server already applied these stunts (`ClientSession.RouteStunts.cs`, `CannonFireAngle` and `CannonRange`).
- **Gap found and fixed: the client never saw the bonus.**
  - The OpenVCO HUD and the sea arcs (`FiringArcs.cs`, `HudScreen.cs`) already read the self properties
    `AddFireAngle` and `AddCannonFlight`, as 0.70 UILogic_Main does. The server never sent them, and they were not in
    `data/game/properties.json`.
  - Now the server sends both properties, and the cannons in the Ship Property window carry `FireAngle_f` and
    `Flight_f`, so the tooltip shows "Plus Firing Angle 6".
- **Cannon types already differ in arc** (wikihouse 2007): standard 90, howitzer 60, buckshot / mortar / dispersion 160,
  remote 45. These are already in the cannon data.
- **Soldier96 remembers figureheads changing the arc.** The likely source is the BBO figurehead line "Turning Degree", or
  the later Highwind figureheads and the Navigation Star. All of these are later or cash-shop items, so they are listed
  under later systems.

## The main 0.70 gap: figureheads and ship armour

0.70 has both item families, but we had no mechanic for either. The evidence:

- **Namelist.**
  - 30 figureheads: Fire, Wind and Water × Swordfish .. Neptune, each with a drawing.
  - 80 armour names: 8 families × 10.
- **Ship Property window cells:** cell 1 is S/ArmArmor and cell 3 is S/ArmStatuary.
- **Suspend.ini:** "By installing Figurehead, you can improve the Ship Attributes"; "Reconstruction and Figurehead will
  increase Ship Total Cannon Amount".
- **Ship Building recipes** in `makingitem.ini`.
- **Models:** `MODELS/object/armor/armor2410001-2440010` and `ini/objects/statuary/2330001-2330016`.

Our data had only research rows: 4 figureheads and 2 armours with ad-hoc property names, which no code read.

### What is implemented

The work splits into the stat table, the items and recipes, and the mechanics.

**Stat table:** `src/VoyageCentury.Core/Data/ShipFittingTables.cs`. Data comes from
`data/game/research-070/items/ship_equipment_tables.csv`.
- **Figureheads.** Source: 52pk international data [medium]; the BBO live Fire Dolphin tooltip is identical.
  - Each element has its own focus:
    - Fire: cannons and hull/sail;
    - Wind: sailors and storm;
    - Water: load and hull.
  - Example: Fire Swordfish is +2 cannons, +19 hull, +44 sail, +2 sailors, burn 7 %, smoke 10 %, storm 7 %.
  - Example: Water Neptune is +8 cannons, +463 load, +4548 hull.
- **Armour.** Source: WikiHouse 2007 [high]; the BBO live shipyard tooltips are identical.
  - Ship Armour Lv1 takes 6 off hull and 5 off sail, with durability 1385.
  - Cannonproof leans to hull, Sail Shield to sail, and Ram Proof takes 20..56 off ramming.
  - The other 4 families (Defense, Fireproof, Smokeproof, Light Reflective) have no stats, icons or models in any source, so
    they are not built.

**Items and recipes:**
- `Data/ShipFittings.cs` registers the goods and the 0.70 tooltip properties at runtime: AddShipMaxHP, AddSailHP,
  AddShipLoad, AddMaxSailor, AddMaxCannon, BurntResist, FogEffectResist, Stormproof, NeedShipLevel, CanRebuild,
  ShipExpMax, DDShip, DDSail, DDBump and DFG.
  - The 0.70 tooltip template renders these properties directly, and they are added to `properties.json`.
  - Icons follow the level's animal, 190621-190632 [estimate]. Armour icons are 130301 + 10 × family + level [estimate].
- ContentGen `Generator.ShipFittings070.cs` makes the items known before `BuildRecipes`. As a result, the
  `makingitem.ini` Ship Building recipes and drawings for figureheads and armour are generated. Before this they were
  skipped as unknown products.

**Mechanics** (`Sessions/ClientSession.ShipFittings.cs`):
- **Fitting.** Right-click in port fits the item into cell 3 or cell 1, and right-click on the cell takes it off into the bag.
  - The ship's level must be at least the item's level.
  - A swap is refused if the guns, sailors or cargo would no longer fit.
  - Both items are saved in `CharacterRecord.ShipFigurehead` and `ShipArmour`.
- **Figurehead stats** are added to `FleetHullMax`, `FleetSailMax`, `FleetLoadMax`, `FleetSailorsMax` and
  `FleetCannonsPerSide` (half the cannons on each side). These feed the Ship Property window (S/MaxHP, CabinCannonMax,
  NumSailorMax, S/LoadMax).
- **Figurehead resists:**
  - Stormproof % cuts storm battering;
  - BurntResist % cuts thrower burn damage;
  - FogEffectResist % cuts the smoke stacks that take hold.
- **Armour reductions:**
  - DDShip and DDSail come off every volley: NPC volleys (`TakeSeaVolley`) and PvP broadsides, through the same
    `CombatRules.Volley` armour arguments that NPC ships use.
  - DDBump comes off every ram.
- **Armour wear.** Armour loses one durability point per ball that hits [estimate]. Once broken it protects no more. It is
  repaired with the hull at the shipyard and is included in the repair bill.
- **Visuals.** The server sends S/ArmStatuary (2330000 + level [estimate]) and S/ArmArmor (2410000 + 10000 × family +
  level [estimate: family order]) on the ship object. The client's ShipFactory already draws both.
- **Shipyard.** The shipyard sells plain Ship Armour: Lv1 everywhere, plus the yard's top two levels. This follows the BBO
  live pattern (Athens Lv1-2, Hamburg Lv7-8) and WikiHouse (Algiers Lv3-4). The other families and all figureheads are
  crafted from drawings. Per 0.70 task.ini, the Fire Swordfish drawing comes from the Skill Tutor; the higher drawings drop
  from high-level monsters and pirate captains.

Tests: `tests/OpenVCO.Integration.Tests/ShipFittingTests.cs` covers the tables, figurehead fit/unfit and maxima, resists,
armour volley/ram reduction, wear and repair bill, and the arc bonus sent to the client.

## Follow-up from the ship-stats cross-reference (docs/research/bbo-wiki-crossref-ships.md section 3)

The ship-stats agent put data in place for six mechanics and flagged one price. Each is resolved as follows.

- **Figurehead price.**
  - The 52pk "value" column is ten times the shop price: BBO sells the Fire Dolphin for 3,784 where 52pk lists 37,836, and
    the stats are identical.
  - The table now stores value / 10: Swordfish 404, Dolphin 3,784 ... Neptune 361,023. Level 2 is [bbo-live]; the other
    levels are scaled the same way [estimate].
- **Mechanical Hook series** (IDName00003594-3603). These are WikiHouse ShipItem/Grappling 2007 items [research high],
  fitted in the grappling slot.
  - Range is 10 + 3 a level. On an NPC ship the catch is the "Hooked" accident on SpeedFactor; on a player ship it is
    `TakeHook` and `HookedSpeedFactor` in `ShipSpeed`.
  - The slow lasts 4 s at level 1 to 6 s at level 10 (WikiHouse: "about 6 s, level 1 observed 4 s").
  - The slow takes off 50 % of the speed [estimate: no source gives the amount].
- **Tracer Thrower series** (IDName00003624-3633), WikiHouse [research high]. Range is 10 + 3 a level. A thrown tracer
  marks the target, and the thrower's own cannon accuracy rises by 10..18 / 20 % for 20..40 s (`TracerHitBonus` in
  `CannonAccuracy`).
- **Cannon Fight N.** This was already enforced when buying at the shipyard and when fitting from the bag
  (`FitSalvagedCannon`).
- **Mines as merchant-ship equipment.** WikiHouse lists each mine as needing a "Level N Merchant ship" [research high].
  - Laying a mine now needs a merchant ship (Kind 1) whose level is at least the mine's level. This replaces the former
    Sea Battle level rule [server].
  - The class-less novice boat may lay level-1 mines [server].
  - The tooltip shows NeedShipLevel.
- **Telescope.**
  - The plain Telescope (IDName00004798) helps surveys only on a level-2 ship with Maneuverability 11 [bbo-live].
  - The other telescopes need their NeedShipLevel.
- **Tier-12 rebuild.** The other two attributes must also reach 61 (`RebuildStep.SecondaryAttributeLevel`, set by
  Generator.Ships070; tier 12 falls back to 61) [bbo-live]. The rebuild window lists the line.
- **Not built: the quality balls' "Damage Radius 10M" splash.** It is only a BBO tooltip, with no rule for how much of the
  damage neighbouring ships take.

## Deferred (0.70, but not built)

- **Figurehead experience and reconstruction** (ShipExp, RebuildStatuary, "Possible upgrade failure number 5"). 0.70 gives
  no costs or rules for the upgrade. The ShipExpMax and CanRebuild properties are shown, but nothing raises them.
- **The four armour families without stats** (Defense / Body, Fireproof, Smokeproof, Light Reflective). No source has
  numbers, icons or models for them.
- **Drawing drops from pirate captains and high-level monsters.** These touch the sea and loot tables, which other agents
  own. The drawings are still placed by `RecipeBook.PlaceDrawings`.
- **Character procs and minor stats:** PalsyRate, OnUSShot1Rate, HPReduceRate, AddFightRate, AddWardRatio, BdSkillHap,
  DoubleDamage0, AddDamageScope0, AdjRenewHp/SpSpeed, and the Crystal Shoe move speed. They are in the 0.70 template, but
  we have no period numbers for how they trigger.
  - Built 2026-12-28 under names of our own, for the finds of the expeditions: critical, damage, reduction, parry and HP / SP
    recovery of worn gear (docs/buffs.md "Effects of worn gear"). The original articles still do not carry them.
- **Fishing BaitLevel / FishingScore and AdjBaseSailors.** (AddStallBuyMax/SellMax: built 2026-12-25 for the ten Eloquence outfits.)

## Later systems (BBO, not 0.70: not added)

- Equipment set bonuses, refining and refinement stones, sockets (Hole_0-4 is only a template line in 0.70) and figurehead
  refine stones.
- Navigation Star; Griffon, Pegasus, Flame and Highwind figureheads (not in the 0.70 namelist); the Cannon Control Device;
  GoodsGiscount trade-discount gear.
- All timed, expiring and cash-shop items: exp scrolls, mall ship transforms and timed protection flags.

## Item skills without a stated duration (2026-12-23)

The 0.70 hover texts of the dragon armours' skills (Golden Dragon Armour "Power of Golden Dragon": dodge +35, health +2500;
Black Dragon Helmet +2000 HP; the squama armours) give no duration, cooldown or SP cost, unlike Hidden Dragon or God Slaying
("Lasts 30 sec. 120 sec cooldown. Costs 100 SP."). OpenVCO keeps them as worn stats (docs/buffs.md "Active item skills").
**Unknown**: whether the 0.70 server made them timed skills as well; no capture, decompile line or BBO page settles it.
