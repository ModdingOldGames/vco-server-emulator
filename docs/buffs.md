# Buffs and debuffs

The 0.70 client defines **856** buffs/debuffs (`resource/ini/window/Buffs.ini` + hover texts
`suspend/data/Buffs_suspend.ini`), beta 1.21 **103**. OpenVCO applies, times, persists and shows them.
Confidence marks as elsewhere: **[RE]** read from the client binaries, **[client]** client data, **[server]** our choice.

Code: `tools/OpenVCO.ContentGen/Generator.Buffs.cs` -> `data/game/generated/buffs.json` (`generated-121` for 1.21),
`src/VoyageCentury.Core/Data/Buffs.cs` (catalogue), `Sessions/ClientSession.Buffs.cs` (apply/tick/expire/show/persist),
`Persistence/CharacterRecord.Buffs.cs`. Tests: `tests/OpenVCO.Integration.Tests/BuffTests.cs`.

## 1. How the client receives buffs [RE]

wn_3dwnd.dll (0.70, `client\VOYAGE\wn_3dwnd\StateMan.cpp`; the beta has the same file names) keeps a set of
**text tables** of its own (registered in one function: 44 tables with id, column count, key column, per-object flag).
**Table 10** has 3 columns, key column 0 and is kept **per object**. It is filled by three script verbs (0x1b Script; the
first object id of the message is the row's owner):

| verb | text | effect |
|---|---|---|
| `ut` | `ut 10\b<key>\b<level>\b<seconds>` | add (or update) the row: cells are separated by 0x08; `strtok(" ")` takes the verb, `strtok("\b")` the table id and the cells |
| `dt` | `dt 10\b<key>` | remove the owner's row with that key |
| `ct` | `ct 10` | clear the owner's rows |

A table-10 row event goes to the **state views** (RoleState = own player, SelectObjState = selected target, TeamObjState x5 =
team members; layouts in `ini/window/objstate/*.ini`). A view whose object id equals the row owner adds the icon:
`Buffs.ini [key] Image` (or `interface\state\<key>.tga`), hover text from `Buffs_suspend.ini [key]`, and column 2
read with `atoi` as **seconds left**; the view counts them down itself every second and drops the icon at 0 (shown as
s / m / h). A second `ut` for a row that exists **increments a stack counter** drawn on the icon, so the server removes
a changed row (`dt`) before re-adding it. The own player's view uses the self object (id 1 on the wire).
When the player selects an object the client sends the command word **`csBuffTable`**; the server answers with that
player's rows. Column 1 is not read by the views; the server puts the stack count there.

Property-driven state icons (`ini/window/objstate.ini statelist`: LandProtect, SeaProtect, the US_* stunt states,
HealCondition, ToxicCondition...) are a separate, older mechanism and stay as they were.

## 2. Catalogue (buffs.json)

ContentGen reads every Buffs.ini section: `IsDebuff`, `IsShowTime`, title and text from Buffs_suspend.ini. The client
has no effect table, so the numbers are **parsed from the English hover text** [client text, parsed: medium]:

* stat changes: "Attack increases by 5 points", "Increase dodge by 25 points, defense by 100 points and maximum HP by
  1500", "Increases dodge, HP recovery, and Max HP by 45, 200%, and 2000" -> `Effects` (AT, DF, Dodge, Hit, MaxHP, MaxSP,
  their *Percent forms, AttackSpeedPercent, MoveSpeed, DamagePercent, CritPercent, ShipHitPercent, ShipDodgePercent,
  SailPower, RotSpeed, Hp/SpRegenPercent, ExpPercent); "reduces/decreases" makes them negative;
* periodic: "HP decreases by 20 points every 5 seconds", "2 sailors are wounded every 30 seconds", "The hull is damaged
  for 500 points every 30 seconds", "Generate 50 Sailors per 10 seconds" -> `Ticks`;
* instant: "Instantly recover 250 HP", urgent repair kits -> `Instant`;
* flags: Stun (vertigo), Cleanse ("clears all harmful effects"), Immune, KeepItems (guardian spells: no article loss on
  death), Poison, Slow; automatic practice scrolls / combat drills / encouragement -> `Practice` (a skill key);
* duration: "within 2 minutes", "for 10 minutes", "(for 6 hours)", "lasts for 30 seconds"; else the hover text of the
  article that gives it (`suspend_goods.ini`, e.g. 168 hours for the Great Blessed pellet); else **300 s [server]**;
  "measured in real time" / "whether online or not" -> `RealTime` (the clock runs while offline).

0.70: 856 buffs, 127 debuffs, 586 with parsed effects (was 524), 71 given by articles (was 62), 36 with procs. 1.21: 103 / 15 / 68 / 10.

Added in Dec 2026 [client text, parsed: medium]: "+2 Dodge Rating" / "<stat> increases 15%" forms (stones, Fusillade),
bombardment typos ("bombarment"), "probability of being hit by the enemy cannon reduced" (= cannon dodge), new stats
Parry, Technique, Physique, Reaction, Willpower (0.70 sheet rows), PassivePercent ("Passive Skill Hap", "triggering rate of
passive skills", "Damage Frequency"), CritResistPercent ("chance to be critically hit", Anti-Critical), DamageTakenPercent
("damage taken" was read as dealt damage before), DropPercent ("Double drop rate" 100, "increase item drop chance" 50
[server]), Shield ("counteract 1000 damage"), SailPower ("Instantly increase Triangular Sail Propulsion to 50"), instant
experience ("Gives the user 300000 Profession Exp", key `Exp:<skill>`), "restores 30 health every sec" ticks. A span that
lowers *the target's* stats ("10% chance to reduce the target's damage by 50% and defense by 100") belongs to a proc and no
longer leaks into the buff's own effects (Crazy Sword Dance, Bladeslay, Divine Snipe had +DF and -damage on the caster).
**Procs** ("N% chance to ...", `Procs`): Bleed (extra damage: "bleed for 150", "lose 1200 health and also bleed for 300
every sec for 5 sec" = 2700), Weaken (the target's DF/AT/Hit/damage/crit for N s), Stun, Double, Dodge, Immobile (sea: "15%
chance of forcing a boat to become immobile for 5 seconds", "3% chance to ground the target" = 10 s), SeaDebuff.
Curated articles [client names, by meaning]: the phase-3 "Assaulting Potion / Urgent Rapair Kit / Evading ... Naval Ship"
articles DJ003656-58, 62-64, 68-70 give the buffs titled "Assault Potion / Urgent Repair Kit / Evade ..." (BF0831-33,
BF0837-39, BF0843-45).

**Articles**: a buff whose title is an article's English name (namelist.idres) is applied by using that article (Guardian
spells DJ003156-58, Physical strengthening / Swiftness / Windspeed medicines DJ003159-63, blessed pellets DJ003164-67,
Sailor-summoning Flag DJ003168, Scuding / High Wind spells DJ003192-93, phase-3 practice scrolls DJ0036xx, ...). Articles
the server did not know get medicine item properties and 20,000 silver [server].
**Pictures**: `data/game/item-pictures.json` gives each of these articles its picture number, with the source: the picture
0.70 names for the effect (`Buffs.ini` Image), the stones' pictures from BBO's `ArmHole.ini`, else our choice from the 0.70
set. Only an article missing there shows the red healing potion (140101); a test fails when the Apothecary sells one.
Curated mappings for articles the server already sold [server, by meaning]: Rage/Defence/Speedup Liquid Medicine (NEW_004-006)
-> AT1/DF1/Dodge1, Taibao pills (NEW_007/008) -> MaxHP1 / HuiChunShu1 (Rejuvenation), Low/Secondary/High Incitantia ->
BF0514 "Incitants Potion" for 60/120/180 s. The **Apothecary** (server NPC 131, Athens city, next to the Alchemist) sells
the DJ buff articles; in the original many came from the item mall. Those (blessed pellets, Wish/Prayer Rollers, guardian
spells, automatic practice scrolls, socket gems) are never sold or granted: `data/game/no-cash-shop.json` lists them with
their evidence and `CashShopPolicy` takes them off every shelf (AGENTS.md "No timed items, no cash shop, no pay-to-win").

## 3. Rules [server unless marked]

* **Stacking**: the same buff again refreshes its duration (the longer end wins); `stack` callers add a stack up to 3,
  each multiplying the effect. **Same line, other rank** ("Deadly Sword (Rank 3)" vs "(Rank 1)", "Savage Totems lv2",
  "Level 1 ... skill": the title without its rank): a stronger or equal rank replaces the active one, a weaker one fails
  (research-070 secF #7 [high]; `ClientSession.BuffRank/BuffLine`). Different lines on one stat add up. Two experience
  buffs give at most +100 %.
* **Durations from the research**: 33 buffs whose client text states the time in a form the parser missed ("Lasts 30
  sec.", "in 25 second", "Lasts 336 hours") take it from research-070 secF_buffs_856_070 [high] instead of the 300 s
  default (buffs.json `SecondsSource` = the research row). The other "server-controlled / aura" rows of that table give no
  duration; 533 buffs keep the default.
* **Boss effects** (not buffs; World.Bosses.cs): sleep (no blows, no stunts), silence (no special skills) and a timed
  defence loss come from the instance floor bosses (docs/instances-colonies-arenas.md "Floor bosses").
* **Immune** buffs refuse new debuffs; **Cleanse** removes all debuffs when applied.
* **Stat effects** feed `ComputeStats` (flat, then percent): MaxHP, MaxSP, AT, DF, HitRatio, DodgeRatio; attack speed
  shortens the swing interval, DamagePercent scales dealt damage, Hp/SpRegenPercent scale regeneration, MoveSpeed (one point
  = 0.1 unit/s) and MoveSpeedPercent the land running speed, ShipHitPercent/ShipDodgePercent the cannon hit chance (NPC and
  PvP volleys). ExpPercent (double-EXP pellets and scrolls) and Practice (automatic practice scrolls) are parsed for the
  tooltips only: only item-mall articles carry them, so the server gives no extra or practice experience (AGENTS.md).
* **Ticks** run every second of the buff's age: HP (never below 1), SP, hull (can sink the ship), sail, sailors
  (wounded, never the last man; positive = recruited).
* **Practice** buffs give the skill 0.5 % of its next level's experience per minute.
* **Stun**: no land attacks, no stunts. **KeepItems**: no article drop when killed by a player.
* **Expiry**: "<title> has worn off." + `dt`. **Persistence**: active buffs are saved with the character (real-time
  ones as an end time, others as seconds left) and shown again on login and after every scene change (`ct` + `ut` rows).
* **Watchers**: rows of a player go to himself (object 1), his team members and whoever has him selected (object = his id).

* **Instant articles** (kits, repair kits, sailor calls) change the value once and leave no row; at full health, or on a ship
  without damage, the article is kept. A row such an article left in an older save is dropped at login
  (BuffDefinition.InstantOnly).
* **Requirements**: only the three Medicine Cabinets (DJ007091-93) name a profession in 0.70 ("Requires Level 1 / 51 / 101
  Armed Businessman", suspend_goods.ini): NeedWork 5 and NeedWorkLevel in itemprops, checked by the healing stunts, basic
  dressing and bots, red in the client. The First-aid Kits for Low / Mid / High-level Infantry name none: anybody can use them.
* **Where we differ from the effect's text** (Generator.Buffs.cs `BuffChanges`, owner 2026-12-25): the Poisoning Potion gives 30 attack
  and the High-level Carronade order 30 % cannon hits, as their article texts say (the effect texts say 150 and 40). The
  Low-level and Secondary Assault Potions add 0.25 and 0.5 movement (`MoveSpeedHundredths`). Windspeed Medicine (flag `Party`)
  also reaches the living team members in the same scene and copy. The client shows the corrected numbers (RebornTips).
* **Bombardment Evading** (BF0021, 20 navy hats): "Bombardment Hitting Rate reduced by 15%" is the enemy's rate, so it is
  `ShipDodgePercent` 15. Until 2026-12-26 it was -15 on the wearer's own guns (Soldier96).
* **Skills of articles in the tooltip** (506 articles, 106 skills): the client writes under "Skill: ..." what the skill does and how it
  is used, from the effect values (`article-skills.json`, OpenVCO.Formats `ArticleSkill`; test ArticleSkillTests). Where 0.70
  promises more than the server does, the sentence keeps to what the server does:
  - The debuff chance of 12 weapon skills (BF0783-0785, 0789, 0791, 0793, 0798-0800, 0804-0806: 10 % to weaken the target for 15 s) and
    the immunity of BF0180 and BF0190 do not work while worn: a worn skill gives its stats only.
  - Physique, Willpower and Reaction (Dragon's Stamina, BF2129-2136) stand on the character sheet, no fight reads them.
  - BF0100 lacks its 100 % HP recovery: its 0.70 text says "revovery" and the parser misses it.
  - BF2132 and BF2136 have Physique 200 and 400 where the row of ranks gives 20 and 40; the 0.70 text has the slip.
  - Attack speed does not count against players.
* **Christmas foods** (Christmas Elk Hunt only, never on a shelf): the cake restores 1,500 HP at once; Gingerbread gives BF0751,
  60 s immune, but debuffs another player causes get through (flag `NotInPvp`, `ApplyBuff(byPlayer)`); the pudding does nothing,
  and its tooltip says so instead of promising that nothing is lost on death.
* **Medicine Cabinets** heal 250 / 500 / 1,000 (their article text) before the stunt's own factor.
* **Maltese Glory** (300,000 profession and Sea Battle EXP) is on no shelf (no-cash-shop.json). Pieces already owned still work.
* **Not drinkable**: the socket stones, Release Curfew, and names that are also a buff title but no article of 0.70 ("Guard",
  "Chip", "Treasure Chest", "Sailors") give no buff. Tests: ConsumableTests.

## 3a. Route passives, procs and combat effects

Code: `Sessions/ClientSession.Effects.cs`, `Data/WorkStunts.cs` (`Passive`, `LevelValues`). Tests: `Effects070Tests.cs`.

* **Passive route stunts** (Suspend.ini WORK_USKILL tree text "Skill type: Positive/Passive skills", 65 of them): the
  number of each "Level N: ..." line is the stunt's value at that level [client text]. `BuffEffect(stat)` adds the learned
  passives (so every hook that reads buffs reads them too). Mapping [server reading of the introduction text]:
  Powder Knowledge -> ShipHitPercent, Dodge -> ShipDodgePercent, Loading Training -> cannon reload time -N %, Additional
  Armor / Compound Sail / Medical Room -> hull / sail / sailor damage taken -N %, Damage Control -> N % chance to shrug off a
  sea debuff, Swordplay (sword) -> Hit, Dodge, Parry +N, Falchion Skill (falchion) -> AT, DF +N, Battle Soul (axe) -> DF,
  Enhanced Axe-playing (axe) -> damage +N % and damage taken -N %, Enhanced Gun Skill (gun) -> critical and critical
  resistance +N %, Revenge / Haleness -> Max HP, Passion -> Max SP, Mind's Eye -> Technique, Intrepidress -> Physique,
  Reaction, Willpower, First-aid Master / Repair Master -> medic and first-aid kits / repair kits +N % (instant HP, sailors,
  hull, sail of article buffs), Medical Knowledge -> healing of stunt buffs +N %. Procs: Fury (N % on a landed blow:
  "Frenzy" for 30 s, buff titled Frenzy or BF2029 Fury), Heart Impairing (N % on a blow that hits a player: BF2023 on him
  for 5 s).
* **Stunt modifiers** (`Sessions/ClientSession.RouteStunts.cs`, `RouteStuntModifiers`; 26 of the other 43 passives): the
  level number changes the stunt it names. Sea: Underwater Armor (ram damage taken -N %, NPC and player rams), Ramming (own
  ram +N %), Trajectory Research (cannon range +N units), Cannon Frame Improvement (firing arc +N degrees), Rapid Firing
  (Potshot cooldown -N s), Lengthens Pothook (grapple reach +N %), Raid / Tough Defense (boarding: own sailors hit +N %, lose
  -N %, against NPC and player boarders), Strengthens Chase (Pursuit speed +N %), Speed Acceleration (Full speed allowed
  below 70/80/90 % sail, any sail at level 4; +5 % speed a level). Land: Enhanced Critical Stab (sword passive critical
  damage +N %), Enhanced Stab / Power Slash / Hack (Stab / Power Slash / Thunder Hack reduction +N %), Enhanced Sword Dance
  (hits +10 %, half the damage spread [server]), Enhanced Fury Slash (defence loss halved), Lightning Slash Enhancement
  (falchion second hit +N %), Enhanced Rapid Fire (gun second hit +10 % [server]), Enhanced Soul of Saber (damage taken -N %
  while it is up), Enhanced Block (blocked share +N %), Enhanced Rage of God (+10 % [server]), Enhanced Sniping (+N %),
  Longer Shot Range (gun reach +N), Armor Knowledge (gun defence coefficient at least 0.5/0.75/1.0; the stance alone is 0.3),
  Eagle Eye (Disclosure cooldown -N s), Strengthens Defense (Guard shield +N %).
  **Mechanics of their own** (the last 17, `RouteStuntModifiers` too; `RouteStuntsNotSimulated` is now empty): sea -
  Canister / Chain Canister / Armour Piercing Ball Knowledge (accident chance of their ball +N %, stacks = level),
  Splash Attack (a volley also hits ships within N units of its target for 50 % [server]), Aim (Potshot under way), Greek
  Fire (Fire Thrower burn +N %), Waterproof Cabin (mine damage taken -N %), Rapidly Lay Mines (lay interval 5 s [server]
  -N s), Enhanced Water Mines (+50/100/150 %), Shock Wave (radius +10/30/50 %) - all in docs/sea-combat.md section 6d;
  land (`Sessions/ClientSession.LandStunts.cs`) - Enhanced Launch Stab (Launch Stab slows the swings by 20 % [server]
  unless learned; learned, it raises attack by 17 % + 1 % a level instead of 20 % + 2 %; the gain counts for ordinary
  blows only, not for skill blows, and counts the target's defence up to 20 % of the own attack [server]), Swift (Combo Hit, 20 s: +3 damage a landed blow, a miss clears it - 50 % chance to keep it with
  Swift), Enhanced Defensive Stance / Enhanced Kiss of the Holy Gun (the stance / Holy Gun state holds while moving; the
  Holy Gun stops the gun's Rapid Fire second hit unless enhanced), Courage (Morale, 60 s: damage paid with SP at 2 HP a
  point, Courage 3/4/5), Proficiency (Tornado Slash: every enemy within 6 units [server] for 70/80/90 %, +3/6/9 % with a
  sword; Union Spirit BF3051 +1 level), Enhanced Wounding Shot (Wounding Shot holds a monster - no running off - for 3 s
  [server] + 2.5 s a level, level-% paralysis for 2 s [server]). Tally: 20 stat passives + 2 procs + 43 modifiers = **65 of
  65**. Not modelled: Wounding Shot / Tornado Slash against players (monsters only), Damage Rudder's turning (slows instead).
  Tests: `Effects070Tests.Every_passive_route_stunt_is_applied_or_documented`, `RouteMechanicsTests` (7).
* **Critical strikes**: CritPercent (buffs, stones, Enhanced Gun Skill) is now rolled on every land blow (monster and
  PvP; the target's CritResistPercent is taken off) for CriticalDamagePercent, besides the sword's passive.
* **Passive chance**: PassivePercent scales the passive stunts' trigger chances (Critical Stab, Lightning Slash / Rapid Fire
  second hits, Block).
* **Damage taken**: DamageTakenPercent (negative = less) and the axe passive's reduction on every monster and PvP blow;
  **Shield** buffs absorb their amount, then wear off ("Absorb" shown).
* **Procs** roll on every landed land blow (monster: Bleed adds damage, Weaken sets the monster's weakened DF/AT/Hit for
  N s, Stun keeps it from striking, Double doubles; PvP: Bleed / Double add damage, Stun applies the vertigo debuff) and
  on every broadside that hits an NPC ship (Immobile: the ship stops sailing for N s). Last proc: `ClientSession.LastProc`.
* **Drops**: DropPercent multiplies every loot chance. **SailPower** adds to the ship's propulsion (speed).
* **Sheet**: Parry, Technique, Physique, Reaction, Willpower buffs add to the 0.70 sheet rows (Ward, SkillHap, Physique,
  Response, Backbone).

## 4. Sources

| source | buffs |
|---|---|
| articles (right-click in the bag) | see section 2 |
| antidotes (Low/Secondary/High Antidote; also IDName00003657, the Secondary Antidote that Alchemy makes) | cure every Poison-flagged debuff |
| land monsters (a landed blow) | snakes, spiders, scorpions, widows, toads...: Poisoned (ZhongDu1) 15 %; crabs, turtles, frogs, slime...: Slow down (HuanMan1) 15 %; instance/floor bosses (Leader, King, Chieftain, Dante, Harold, Minotaur, T-Rex...): Ripping / wounded / Armor Broken / Vertigo blow (3 s) 10 % [server: the client names these debuffs, not their casters] |
| sea | ships of rank 6+ hitting you: Billow attack (hull) or Cyclone attack (sail) Lv1-3 by rank, 10 %, 60 s |
| food | a crew with no provisions left catches scurvy: Blood poisoning Lv1 (2 sailors wounded / 30 s, 10 min) |
| events | on login: Rose rain (Feb 7-21), Cherry blossom rain (Mar 20 - Apr 30), 1 h, cosmetic. Snowflake (VIP003): only by standing in the Athens Port snow (1024002) while the Christmas event runs (calendar or `/event force christmas`), 1 h, given when missing and not reset while it runs; it keeps its icon and time after the player leaves, and draws no snow of its own (`ClientSession.HolidaySnow`, docs/sea-and-sky.md "Holiday snow") |
| GM | `/buff <key> [seconds]`, `/buff off <key>`, `/buff list` |

## 5. Gaps

* BF0010-BF0240 (Concentration, Assault, the dragon souls) have parsed effects but no source: no 0.70 work stunt, article
  or NPC carries their titles. BF0780-BF0827 and BF0846-BF0878 (Accurate Stab, Crazy Sword Dance, Bladeslay, ... Holy
  Defense) likewise have no article of their name; they work through `/buff` and would work from any future source. The
  phase-3 infantry/naval articles now give theirs (section 2).
* Fog (MiWu) is not tied to the weather; procs on monsters' own blows (monsters have no buff rows) are not modelled.
* Pets' and other players' buffs on monsters (target debuffs) are not shown: monsters have no buff rows.
* The beta 1.21 handling of `ut` was not RE-checked separately (same wn_3dwnd source files); live check on the original
  client pending (the 0.70 install was in use by the audit agent).

## Equipment item skills (2026-12-05)

The 0.70 article texts name a skill for many weapons and armours (suspend_goods.ini `Skill:<title>`, e.g. Male Black Dragon
Armor "Power of Black Drangon", Refined dragon squama armor "Soaraway Dragon"). ContentGen matches the title to the Buffs.ini
buff of that title (exactly, else within 2 edits; buffs with stat effects only) and writes `buffs.json ItemSkills` (506
articles on 0.70, 120 on beta 1.21). While such an article is worn (and not broken) `ClientSession.ItemSkillEffect` adds the
buff's **stat effects** to `BuffEffect` (Max HP, defence, attack, hit, dodge, passive chance...); the buff's flags and procs
are not the wearer's (a weapon's stun skill does not stun its owner). Unmatched titles (e.g. the "Anger of ... Dragon"
weapons, 69 lines) give nothing. This is the 0.70 progression the server lacked: the best catalogue armour and helmet add
+2,000 HP each (docs/instances-colonies-arenas.md "Fighting the floor bosses").

**Active item skills (2026-12-23)**: a skill whose 0.70 text gives a cooldown and an SP cost ("Hidden Dragon (Rank 4):
Increases health by 2000, defense by 200, dodge rating by 20 and Damage Reduction by 20. Lasts 30 sec. 120 sec cooldown.
Costs 100 SP." - the Superior quest armours, Dragon's Stamina helmets, Deadly Sword / God Slaying / Ghostly Howling / Evil
Light weapons, Concentration caps; 49 buffs) is **used, not worn**: ContentGen writes `Cooldown` and `SpCost`, and
`ItemSkillEffect` leaves it out of the worn stats. No 0.70 control for using it is known (suspend_goods.ini only names the
skill and its effect, skillitem.ini is the potion skills, the BBO research has nothing), so (owner request):
* **Players**: the worn piece's skill is a row of the UniqueSkill table after the learned stunts (Name = buff key, Level 1,
  Value 1 = the Command window's On Land grid, Skill = the article). The skills window, the Command window and the shortcut
  bar show and use it like a stunt ("UseUniqueSkill row"; SP, cooldown "UniqueSkillReload key ms", "usEffect" with SP,
  cooldown and effect for the tooltip; our client shows the worn piece's picture). It goes to a free cell of the land bar
  when the piece is put on and leaves the bar when the piece comes off (offered again when worn again). The cooldown belongs
  to the skill: changing gear does not reset it. Usable on land and in a boarding fight. The original 0.70 client gets the
  same row (no picture of its own) [not checked in that client].
* **Bots** [server rule]: `ClientSession.UseItemSkills` uses it for them as a player would: a guarding skill (HP, defence,
  dodge, damage reduction, parry) when a blow comes while below 70 % HP, a striking skill on their own blow; SP paid,
  cooldown kept. `BossFightSim` uses the same rule (`SimFighter.Skills`).
While it runs it is an ordinary buff (icon, 30 s); when it ends Max HP falls back and HP above the new maximum is lost.
Skills whose text states no duration (the dragon armours' Power / Soul of ... Dragon, the squama armours) stay worn stats
[client text: no cooldown given; whether 0.70 made them active as well is **unknown**].

**Damage reduction cap**: all "damage taken" effects together (Damage Reduction, damage taken, Enhanced Soul of Saber) take
at most 75 % off a blow (`CombatRules.MaxDamageReducePercent`, `CombatRules.Taken`, session and BossFightSim) [server
rule]; shields and Morale come after it.

**Effects of worn gear (2026-12-28)**: six whole percents an article may carry beside AddAT, or a copy in its bonus
(`Data/GearEffects.cs`; the words are in `OpenVCO.Formats/I18n/GearPoints.cs`). All worn pieces are added, then cut to the ceiling
(`CombatRuleSet.Gear...Cap`) where the value is used. The weapons of both hands count; broken pieces give none.

| Property | Most | What it does |
|---|---|---|
| AddCritical | 10 | added to the critical chance of buffs, less the target's resistance; ordinary blows of the main hand |
| AddDamagePercent | 10 | added to the Damage Bonus of buffs; ordinary blows of both hands |
| AddReduction | 10 | multiplies with the buffs' damage taken; both together at most 75 % |
| AddParry | 15 | added to the parry chance of buffs, 50 % together at most; an axe's Block is rolled first |
| AddHpRecovery, AddSpRecovery | 50 | added to the recovery buffs; standing only outside a fight, as all recovery |

Special skills and extra blows (Rapid Fire, Lightning Slash, the counter blow) get neither critical nor damage percent, from buffs as
from gear. Players, bots that are online and fights between players use the same formulas; fights on a boarding deck are fights on
foot and count them, cannon and ramming do not. The original has the effects (0.70 tooltip lines DoubleDamage, AddDamageScope,
AddDamageScope0, Ward, AdjRenewHpSpeed, AdjRenewSpSpeed) but no source says how gear counts: the sums, the multiplying and the
ceilings are ours; what BBO measured stands in docs/values/code-constants.csv. No article of 0.70 or BBO in our data carries the six
names, so gear from before 2026-12-28 fights as it did.

**Damage words (2026-12-23)**: "Damage Reduction by N" is N % less damage **taken** (`DamageReducePercent`, ReduceTaken), not
less dealt; "Damage Bonus" / "increases damage" is `DamagePercent` (dealt). Cannon damage / defence, sailor / sail / hull /
mine / ramming damage, Damage Control and healing effects get their own keys (`CannonDamagePercent`, `CannonDefencePercent`,
`SailorsTakenPercent`, `SailTakenPercent`, `HullTakenPercent`, `MineRamTakenPercent`, `DamageControl`, `HealPercent`)
and no longer change the land blow; damage over time ("suffers damage by 3500", "damages the target by 500 per sec") is not a
damage modifier; a stat span without a verb of its own takes the direction of the one before ("Reduces hit rating by 70, dodge
rating by 40" lowers both). BuffTests.Buff_texts_and_effect_signs_agree reads every text against the signs.

