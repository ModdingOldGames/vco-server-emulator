# Dual wielding: rapier and pistol first

Design of 2026-12-23. **Sword or falchion with a pistol is built since 2026-12-26 (server); where "As built" differs from the later sections, "As built" holds.**

Marks: **[fact]** read from code or data, file named. **[measured]** worked out offline from the 0.70 files for this document. **[estimate]** a number
nobody has a source for. **[proposal]** my suggestion.

## As built (server, 2026-12-26)

The owner's decisions: both weapon skills at 40 and no new skill; sword + pistol and falchion + pistol first; axes, long guns and giant swords stay
two-handed; no duel skills, but the special skills of both worn weapons work; bots use the style too.

| Point | Design | Built | Why |
|---|---|---|---|
| Cell | 9 | 10 (`ViewId.OffHandSlot`) | 9 is the second badge cell since 2026-12-25 |
| Two-handed weapons | list | `TwoHanded` on 111 weapons (`Generator.TwoHanded.cs`) | |
| Special skills | sword's without Critical Stab, none of Shooting | all of both weapons; Shooting's reach 6 m from the off hand, cost a swing and restart the reload | owner |
| Price | blade 90 %, armour 90 % | on monsters the same; on players ordinary blows 110 %, special skills 90 % | critical blows do not work between players and the shot is limited |
| Shot | 200 %, reload 14 s | 150 % on monsters, 140 % on players, 14 s | Critical Stab stays; the owner's limits for one shot |
| Pistol's special skills | none | 90 % on monsters, 60 % on players | Sniping every 6 s would lift the pair above one sword |
| Pistol's attack | its own | at most the blade's | guns have more attack than blades of their level |
| Reload shorter with Quick Hands, stagger | yes | no | simpler; Wounding Shot does not hold players today |

All numbers stand in `rules.json` Combat (OffHand..., Pair...) and in the value ledger. A two-handed weapon sends the pistol back to the bag, or is refused when the bag is
full. Taking the blade off moves the pistol to the weapon hand. A save that goes back to 0.2.0 keeps the pistol.

### Measured on the server

`DualWieldBalanceTests`: the server's own fighting code and real rolls, equal gear and level. The figures move by one or two points between runs.

Damage on monsters that never fall, 40 minutes each, one sword = 100 (soft / hard tenth of the monsters near the level):

| Level | Sword + pistol, blows only | Sword + pistol, all skills | Falchion + pistol, blows only | Falchion + pistol, all skills | Falchion alone, all skills |
|---:|---:|---:|---:|---:|---:|
| 40 | 89 / 88 | 87 / 84 | 90 / 90 | 95 / 93 | 103 / 100 |
| 70 | 89 / 88 | 89 / 89 | 91 / 91 | 97 / 96 | 102 / 101 |
| 100 | 91 / 89 | 93 / 93 | 88 / 88 | 95 / 94 | 94 / 92 |
| 120 | 87 / 89 | 95 / 94 | 83 / 85 | 93 / 92 | 88 / 87 |

400 duels each against one sword: health the winner keeps, + for the pair (in brackets the duels it won):

| Level | Sword + pistol, blows only | Sword + pistol, all skills | Falchion + pistol, blows only | Falchion + pistol, all skills |
|---:|---:|---:|---:|---:|
| 40 | -2 (44 %) | -2 (46 %) | -4 (41 %) | -1 (46 %) |
| 70 | -2 (37 %) | -1 (43 %) | -7 (32 %) | +1 (48 %) |
| 100 | -4 (34 %) | +5 (73 %) | -13 (14 %) | +3 (60 %) |
| 120 | -4 (22 %) | +7 (91 %) | -13 (7 %) | +4 (74 %) |
| Average | **-3** | **+2** | **-9** | **+2** |

The bounds (2026-12-26): duels within 10 on average and 20 at any level; one shot at most 25 % of an equal's health, with one special skill 40 %. Worst case found at every
fifth level from 40 to 120, highest roll: one shot 11 %, shot and Sniping 18 %, shot and Sword Dance 39.6 % (level 90). Buffs are not in it.

## Summary for the owner

**Does it fit?** Yes. A captain with a rapier in one hand and a pistol in the other suits the period, and it plays unlike anything we have: one
heavy shot while closing in, steel while the pistol is reloaded, then another shot.

**How it plays.** You need Sword-playing 40 and Shooting 40. The pistol goes in a new off-hand slot. When you attack, it fires by itself once you are
within 6 m, and again each time it is loaded: about every 14 seconds, down to 11 with training. The rapier does the rest.

**What it is good and bad at**, compared with a sword alone in equally good gear:

| | Rapier and pistol |
|---|---|
| Steady damage on monsters | 83-91 % from level 40 |
| First ten seconds | 86-99 % |
| Steady damage on another player | 99-107 %, plus a short stagger |
| Toughness | 94-95 % (a falchion has 109-111 %) |

So it is a duellist's and boarder's weapon, not the best way to hunt.

**Two weapons in general.** One rule covers every pair: *the main hand is you, the off hand is only an extra blow.* The off-hand weapon gives its own
blow and nothing else, no HP, hit, attack or item skill. Without that rule a second weapon would be a large jump in power.

**Which weapons are one-handed?** Most swords and falchions, and all pistols. Long guns, giant swords, long blades and **all axes** need both hands. Even
the "Hatchet" is a pole axe two metres long.

**Which pairs are worth having?** Rapier and pistol first. Falchion and pistol (the pirate) is nearly free afterwards. Sword and falchion is a possible
third. Two swords or two falchions would only copy that third pair, so I would leave them out, and you did say "different kinds".

**Animations** were the big worry, and they look manageable. 0.70 has no moves for sword and pistol, but its pistol arm can be mirrored onto the left arm
while the body goes on with the sword moves. I tried that offline for the man and the woman, and the poses look right in still pictures. All
four characters share these two skeletons.

**Old 0.70 client:** it keeps working. Its player probably sees ordinary sword blows; that needs a test.

**Smallest version worth releasing:** sword and pistol, the off-hand slot, the automatic shot, existing pistols, no new special skills. The four special
skills, new pistols and the quest come second. None of it should go into the coming release.

**Your decisions** are in section 12, each with my recommendation.

## 1. One-handed or two-handed?

**0.70 has a stance for each** [measured]. I measured the distance between the fists in every clip of both skeletons, in the default action set
(`resource/animation`, `system_set.ini` OldAction = 1). Fists that stay together mean a two-handed grip.

| ActionSet | Weapon | Fists apart, standing (man / woman) | Fists apart, first attack (man) | Grip | Used by our server |
|---:|---|---|---|---|---|
| 1 | axe | 0.64 / 0.57 m, both on the haft | 0.22-0.51 m | two hands | yes, every axe |
| 8 | axe | 0.70 / 0.47 m, left hand free | 0.39-1.21 m | one hand | no |
| 2 | falchion | 0.70 / 0.47 m | 0.59-1.29 m | one hand | yes, every falchion |
| 9 | falchion | 0.13 / 0.08 m | 0.09-0.23 m | two hands | no |
| 4 | sword | 0.70 / 0.47 m | 0.24-1.21 m | one hand | yes, every sword |
| 10 | sword | 0.70 / 0.47 m | 0.59-1.29 m | one hand | no |
| 11 | sword | 0.13 / 0.08 m | 0.09-0.23 m | two hands | no |
| 5 | pistol | 0.51 / 0.51 m | 0.05-1.07 m, arm stretched out | one hand | yes |
| 6 | long gun | 0.45 / 0.38 m | 0.28-0.34 m | two hands | yes |

Set 1 stays 0.64 m apart because the fists hold different places on a long haft; `ActorFactory.CarriedTurn` notes the second fist about 1 cm from it
[fact]. The sets match the eight weapon lines of the 2012 Snail tables (`research-070/items/reference_equipment_tables.csv`): one- and two-handed
falchion, sword and giant sword, hand axe and broad axe, pistol and long gun [fact].

**The rule** [proposal]:

| Kind | One-handed, may be paired | Two-handed, never |
|---|---|---|
| Sword | all others, 0.65-1.51 m | Giant Sword line, Silver and Tungsten Steel Giant Sword, Gigantic Sword |
| Falchion | all others, 0.73-1.49 m | Silver and Tungsten Steel Long Blade, Muramasa (2.24 m), Multiple-tempered Falchion (2.06 m), Dragon Edge (gripped near the middle) |
| Axe | none | all; also halberds, maces, hammers and the Longinus Spear, which are axes in the data |
| Gun | every gun without the LongGun mark | every gun with it (1.21-1.47 m) |

There is no spear skill. The "Spear" quest prizes are guns, short or long by their mark [fact: `itemprops.json`].

**Doubtful cases:**

- **Giant Sword** (level 71): two-handed by name, but its model is only 0.74 m long.
- **Paladin Sword** (1.38 m) and the later quest swords (Gold to Glazed, 1.35-1.51 m): long, but in the one-handed line. Kept one-handed.
- **Katana** (1.31 m): one-handed here.
- **Axes.** Shop axes from Broad Axe to Poleax are 1.87-2.21 m. A few later ones (Panheaded, Overlord) are 1.20-1.29 m and held at the end, so set 8 would
  fit them. That would change how existing axes look, for a pair nobody asked for.
- **Storm-Coast Boarding Axe**: shown with a 0.74 m model, but animated with two hands today.

A new item mark, `TwoHanded`, should hold the list, checked by a test. Name or length alone is not reliable.

## 2. The pairs

The main hand always holds the blade. A pistol as main hand would be the gun style with a second shot, which removes the gun's weakness.

| Main + off hand | In one line | Good at | Bad at | Worth having? |
|---|---|---|---|---|
| Sword + pistol | the duellist | opening, duels, boarding | steady hunting, toughness | **yes, first** |
| Falchion + pistol | the pirate | a little more damage on monsters | hits less surely; no duel skills | **yes, second**; same rules and arm movement |
| Sword + falchion | the two-blade fencer | even damage, players | nothing sudden, no reach | maybe, third |
| Falchion + sword | the same, other way round | same | same | allowed with it, but a copy |
| Sword + sword | two rapiers | same | same | **no**, a copy with one skill less to train |
| Falchion + falchion | two sabres | same | same | **no**, a copy |
| Pistol + pistol | the gunslinger | range and burst | | **no**, it beats the gun at its own job |
| Anything two-handed | | | | never |

## 3. Rules

### For every pair [proposal]

1. **Requirements.** The level each weapon asks for, and at least 40 in both skills. No new "Dual wielding" skill (section 7).
2. **The main hand decides everything**: skill, swing time, reach, hit, dodge, stance and special skills.
3. **The off-hand weapon gives no stats.** No attack, HP, hit, dodge, defence, crafted bonus or item skill. Its attack counts only in its own blow. 0.70 has
   no set bonuses or gems on our server [fact: `ItemQuality.cs`]; if they ever come, an off-hand weapon must not count for them.
4. **The price.** Main blows do 90 % damage. Worn armour counts 90 %, and a falchion loses its extra 20 %. Critical Stab and Lightning Slash do not work.
5. **The off-hand blow.** A pistol fires when it is loaded and takes the place of one swing. A blade follows every third main blow at 50 %.
6. **Training.** Each blow trains the skill of the weapon that dealt it.
7. **Wear.** Each weapon wears only with its own blows. A broken off-hand weapon stops striking; the price stays until it is taken off.

I left out slower swings and an accuracy penalty. The server has one attack clock (`_nextAttackAt`) and the clips fit it, and two clear costs are easier to
explain than four. "Every third blow" rather than a chance keeps blow and picture together.

**Why rule 3 matters** [fact]: `WornSum` adds all stats of everything worn. A second level-120 sword would add over 300 attack and nearly 600 HP.

### The pistol [proposal]

| Point | Rule | Why |
|---|---|---|
| Range | 6 m | the gun keeps 12 m on monsters and 14 m on players |
| Reload | 14 s, less 0.4 s per level of Quick Hands, 10 s at best. The shot waits for the next swing, so in a fight it comes every 14 s down to 11.2 s | your 10-15 s |
| Start of a fight | loaded, if the last shot was a full reload ago | taking it off and on restarts the reload, so swapping gives no free shot |
| Damage | 200 % of a pistol blow by the normal formula, with Shooting and the pistol's own attack | at 150 % the pair fell to about 80 % of the sword |
| Hit | Shooting, with the gun's -17, plus your other gear | the shot can miss; the load is gone |
| Moving | fires during the last steps | "while closing in" |

The shot uses the ordinary formula, attack x attack / (attack + defence + 9), and cannot be a critical hit.

### Everything around it

| Subject | Proposal |
|---|---|
| Sword special skills | Stab and Launch Stab work with the main hand. Critical Stab does not. Sword Dance shares its cooldown with the duel ultimate |
| Shooting special skills | none, not even Wounding Shot: holding a player still for 3-4.8 s beside a rapier is too strong |
| Buffs | attack and hit buffs count for both weapons, damage buffs once per blow |
| Monster claims | the shot claims like any first hit; the 20 s claim does not change |
| Deck fights | allowed, same rules; crew and captains do not get the style at first |
| PvP | allowed wherever players may fight. Block and parry halve the shot like any blow |
| Town guards | no special case; the shot is an attack like any other |
| Arenas and duels | allowed. The pistol starts loaded for everybody |
| Professions | bonuses for one weapon follow the main hand only |

**Stagger and bosses.** A storm is cancelled when a boss is stunned (`StunnedUntil`, `World.Bosses.cs`) [fact]. A stagger every 30 seconds through that
field would make storms harmless. So it gets its own field: it delays the next blow of an ordinary monster or player, never touches `StunnedUntil`, and
does nothing to bosses, elites and deck captains. Players are immune for 15 s after a stagger.

## 4. Numbers

Worked out with the server's formulas and its item and monster data; script in the appendix. Both skills at the level, best weapon by the test party's rule
(4 x attack + HP), best clothes and hat, no jewellery, profession or buffs. The passive is as high as level and points allow. Numbers in brackets:
sword = 100.

- *Steady*: average damage a second in reach. *Low / high DF*: the softest and hardest tenth of monsters near that level.
- *First 10 s*: includes the opener and, from 40, the ultimate, without other stances. For pistol pairs it assumes the duel skills of section 5; those are
  for the sword only, so read the falchion + pistol figure as an upper limit.
- *Against a swordsman*: his armour and dodge. Passives do not work between players today [fact: `StrikePlayer`].
- *Toughness*: HP x undefended blow / defended blow, Block included. The gun's range is not in it.

| Level | Style | Steady, low DF | Steady, high DF | First 10 s | Steady against a swordsman | HP / DF | Toughness | Weapons |
|---:|---|---:|---:|---:|---:|---:|---:|---|
| 20 | sword | 15 (100) | 14 (100) | 155 (100) | 7 (100) | 600 / 36 | 1,474 (100) | Ensign Command Sword |
| 20 | falchion | 13 (90) | 12 (90) | 141 (90) | 5 (82) | 600 / 43 | 1,642 (111) | Ensign Command Falchion |
| 20 | axe | 10 (70) | 10 (70) | 113 (73) | 4 (68) | 600 / 29 | 1,389 (94) | Ensign Battle-axe |
| 20 | gun | 9 (61) | 9 (62) | 102 (66) | 4 (56) | 600 / 12 | 886 (60) | Ensign Gun |
| 20 | sword+pistol | 13 (91) | 13 (91) | 134 (86) | 6 (99) | 600 / 33 | 1,386 (94) | Ensign Command Sword + Ensign Gun |
| 20 | falchion+pistol | 13 (87) | 12 (87) | 129 (83) | 6 (85) | 600 / 33 | 1,386 (94) | Ensign Command Falchion + Ensign Gun |
| 20 | sword+falchion | 14 (94) | 13 (94) | 146 (94) | 7 (104) | 600 / 33 | 1,386 (94) | Ensign Command Sword + Ensign Command Falchion |
| 20 | falchion+sword | 14 (91) | 13 (91) | 141 (91) | 6 (91) | 600 / 33 | 1,386 (94) | Ensign Command Falchion + Ensign Command Sword |
| 40 | sword | 48 (100) | 43 (100) | 732 (100) | 16 (100) | 1,198 / 86 | 2,907 (100) | Silver Sword |
| 40 | falchion | 52 (109) | 48 (111) | 539 (74) | 17 (106) | 1,198 / 102 | 3,227 (111) | Silver Long Blade |
| 40 | axe | 34 (71) | 31 (71) | 551 (75) | 12 (73) | 1,397 / 70 | 3,372 (116) | Silver Broad Axe |
| 40 | gun | 30 (62) | 28 (64) | 327 (45) | 9 (54) | 1,198 / 30 | 1,789 (62) | Hunter's Long Spear |
| 40 | sword+pistol | 41 (86) | 37 (86) | 633 (86) | 16 (99) | 1,198 / 77 | 2,736 (94) | Silver Sword + Super Silver Spear |
| 40 | falchion+pistol | 45 (94) | 41 (95) | 691 (94) | 16 (97) | 1,198 / 77 | 2,736 (94) | Silver Falchion + Super Silver Spear |
| 40 | sword+falchion | 43 (90) | 39 (90) | 581 (79) | 17 (106) | 1,198 / 77 | 2,736 (94) | Silver Sword + Silver Falchion |
| 40 | falchion+sword | 47 (98) | 43 (98) | 630 (86) | 17 (105) | 1,198 / 77 | 2,736 (94) | Silver Falchion + High-Level Long Sword |
| 60 | sword | 106 (100) | 97 (100) | 1,596 (100) | 35 (100) | 1,720 / 172 | 4,614 (100) | Gold Sword |
| 60 | falchion | 106 (100) | 97 (101) | 1,093 (69) | 33 (95) | 1,720 / 203 | 5,140 (111) | Gold Falchion |
| 60 | axe | 59 (56) | 54 (55) | 968 (61) | 18 (52) | 1,920 / 140 | 5,368 (116) | Tungsten Steel Broad Axe |
| 60 | gun | 84 (79) | 78 (81) | 926 (58) | 24 (68) | 1,720 / 62 | 2,772 (60) | Lieutenant Colonel Gun |
| 60 | sword+pistol | 90 (85) | 83 (86) | 1,456 (91) | 36 (103) | 1,720 / 154 | 4,324 (94) | Gold Sword + Repeating Rifle |
| 60 | falchion+pistol | 99 (93) | 91 (94) | 1,574 (99) | 35 (99) | 1,720 / 154 | 4,324 (94) | Gold Falchion + Repeating Rifle |
| 60 | sword+falchion | 90 (85) | 83 (85) | 1,240 (78) | 38 (108) | 1,720 / 154 | 4,324 (94) | Gold Sword + Refined Katana |
| 60 | falchion+sword | 96 (91) | 89 (92) | 1,312 (82) | 36 (102) | 1,720 / 154 | 4,324 (94) | Gold Falchion + Gold Sword |
| 80 | sword | 178 (100) | 155 (100) | 2,548 (100) | 75 (100) | 2,455 / 244 | 5,351 (100) | Dark Sword |
| 80 | falchion | 185 (104) | 163 (105) | 1,829 (72) | 75 (100) | 2,455 / 289 | 5,878 (110) | Dark Falchion |
| 80 | axe | 139 (78) | 123 (80) | 2,237 (88) | 66 (88) | 2,455 / 200 | 5,676 (106) | Dark Axe |
| 80 | gun | 133 (75) | 118 (76) | 1,396 (55) | 47 (62) | 2,455 / 89 | 3,508 (66) | Death Spear |
| 80 | sword+pistol | 151 (85) | 132 (85) | 2,311 (91) | 76 (101) | 2,455 / 220 | 5,062 (95) | Dark Sword + Death Spear |
| 80 | falchion+pistol | 170 (95) | 150 (97) | 2,576 (101) | 75 (100) | 2,455 / 220 | 5,062 (95) | Dark Falchion + Death Spear |
| 80 | sword+falchion | 150 (84) | 131 (85) | 1,956 (77) | 80 (107) | 2,455 / 220 | 5,062 (95) | Dark Sword + Dark Falchion |
| 80 | falchion+sword | 167 (94) | 148 (95) | 2,179 (86) | 79 (106) | 2,455 / 220 | 5,062 (95) | Dark Falchion + Sword of Damocles |
| 100 | sword | 225 (100) | 192 (100) | 3,167 (100) | 88 (100) | 3,655 / 344 | 7,539 (100) | Glazed Sword |
| 100 | falchion | 221 (98) | 191 (99) | 2,138 (67) | 80 (91) | 3,655 / 407 | 8,245 (109) | Glazed Falchion |
| 100 | axe | 174 (77) | 151 (79) | 2,786 (88) | 74 (85) | 3,655 / 282 | 8,039 (107) | Glazed Axe |
| 100 | gun | 205 (91) | 182 (95) | 2,152 (68) | 75 (85) | 3,368 / 125 | 4,669 (62) | Black Dragon Fire Gun |
| 100 | sword+pistol | 203 (90) | 176 (91) | 3,149 (99) | 94 (107) | 3,655 / 310 | 7,151 (95) | Glazed Sword + Black Dragon Fire Gun |
| 100 | falchion+pistol | 218 (97) | 190 (99) | 3,356 (106) | 86 (98) | 3,655 / 310 | 7,151 (95) | Glazed Falchion + Black Dragon Fire Gun |
| 100 | sword+falchion | 193 (86) | 166 (86) | 2,491 (79) | 96 (109) | 3,655 / 310 | 7,151 (95) | Glazed Sword + Black Dragon Battle Falchion |
| 100 | falchion+sword | 208 (92) | 179 (93) | 2,673 (84) | 90 (102) | 3,655 / 310 | 7,151 (95) | Glazed Falchion + Black Dragon Sacred Sword |
| 120 | sword | 343 (100) | 317 (100) | 5,215 (100) | 148 (100) | 7,888 / 482 | 17,942 (100) | Storm-Coast Espada Ropera |
| 120 | falchion | 326 (95) | 302 (95) | 3,387 (65) | 135 (91) | 7,888 / 569 | 19,770 (110) | Storm-Coast Sabre |
| 120 | axe | 252 (73) | 235 (74) | 4,255 (82) | 123 (83) | 7,888 / 394 | 18,958 (106) | Storm-Coast Boarding Axe |
| 120 | gun | 256 (75) | 239 (76) | 2,831 (54) | 88 (59) | 7,888 / 175 | 11,544 (64) | Storm-Coast Arquebus |
| 120 | sword+pistol | 285 (83) | 264 (83) | 4,566 (88) | 146 (99) | 7,888 / 434 | 16,937 (94) | Storm-Coast Espada Ropera + Treasure Fleet Hand Cannon |
| 120 | falchion+pistol | 301 (88) | 279 (88) | 4,786 (92) | 136 (92) | 7,888 / 434 | 16,937 (94) | Storm-Coast Sabre + Treasure Fleet Hand Cannon |
| 120 | sword+falchion | 285 (83) | 263 (83) | 3,920 (75) | 156 (105) | 7,888 / 434 | 16,937 (94) | Storm-Coast Espada Ropera + Storm-Coast Sabre |
| 120 | falchion+sword | 299 (87) | 277 (87) | 4,103 (79) | 146 (99) | 7,888 / 434 | 16,937 (94) | Storm-Coast Sabre + Storm-Coast Espada Ropera |

Pairs cannot be used at level 20; those rows only show that there would be no early jump.

The monsters:

| Level | Monsters | Low / high DF | Attack | Dodge |
|---:|---:|---|---:|---:|
| 20 | 648 | 3/6 | 16 | 15 |
| 40 | 195 | 8/17 | 51 | 44 |
| 60 | 207 | 17/32 | 93 | 62 |
| 80 | 82 | 33/73 | 198 | 83 |
| 100 | 151 | 53/114 | 315 | 107 |
| 120 | 163 | 90/136 | 369 | 133 |

**What it shows:**

- Sword + pistol stays below the sword in steady damage at every level, and no pair reaches the falchion's toughness.
- **The strongest pair a player can find** stays below the best single weapon at every level from 40, at 87-92 %. I searched the strongest dozen or so weapons of
  each kind, not every possible combination:

| Level | sword + sword | falchion + falchion | Strongest pair found | Against the best sword | Against the best single weapon |
|---:|---:|---:|---|---:|---:|
| 20 | 92 | 89 | Ensign Command Sword + Ensign Command Falchion | 94 % | 94 % |
| 40 | 88 | 100 | Silver Falchion + Lieutenant Command Falchion | 100 % | 91 % |
| 60 | 82 | 95 | Refined Katana + Repeating Rifle | 103 % | 92 % |
| 80 | 82 | 97 | Dark Falchion + Halfmoon Scimitar | 97 % | 92 % |
| 100 | 85 | 94 | Black Dragon Battle Falchion + Black Dragon Fire Gun | 91 % | 87 % |
| 120 | 81 | 87 | Storm-Coast Sabre + Treasure Fleet Hand Cannon | 88 % | 88 % |

(Second and third column: steady damage on high DF, sword = 100.)

- At level 60 the best pair reaches 103 % of the best *sword*, because the best falchion there already beats the sword by more.
- Falchion + pistol does more damage to monsters than sword + pistol. The duel skills should therefore need a sword, or nobody would choose the rapier.
- **One loophole:** someone who never learned Critical Stab gains 1-13 % steady damage with sword + pistol. That is a beginner's gap, not a better build, but
  the guide should say it.
- PvP is close to even in steady damage. The stagger, about one lost blow every 30 s, is the real edge, and it is not in the table.

These are averages. Before release, `BossFightSim` must run the pairs with real rolls, deaths and boss mechanics.

## 5. Special skills [proposal]

They follow the existing pattern: 100 SP and 30 s for opener and stance, 200 SP and 120 s for the ultimate, ten levels except the ultimate. They need a one-handed
sword and a pistol.

| Skill | Type | Points from | What it does |
|---|---|---|---|
| **Point-Blank Shot** | opener | Shooting | within 3.5 m; needs a loaded pistol and uses the load. +5 % damage per level and a stagger of 1.0 s, 1.5 s at level 10 |
| **Quick Hands** | passive | Sword-playing | reload 0.4 s shorter per level |
| **En Garde** | stance | Sword-playing | for 20 s, parry +1.5 per level (15 at most, inside the 50 cap), own damage -10 % |
| **Coup de Grace** | ultimate | Shooting | both skills at 40: the pistol is loaded at once, one shot and three rapier blows |

- **Learned** at any Skill Tutor, at the usual prices. The later quest may give the first level of Point-Blank Shot.
- **Points.** A skill gives 1 point when learned and 1 every 4 levels: 11 at level 40, 31 at level 120. The four skills take them from both weapon skills, so
  a duellist gives up part of his sword or gun skills. No new kind of point.
- **Free resets** work as they do now, because each special skill belongs to one weapon skill (`ClientSession.SkillReset.cs`).
- Coup de Grace is weaker than Sword Dance's five blows unless the pistol is much better than the sword.

## 6. Items

**Qualifying main weapons:** every one-handed sword. The ones that look like rapiers are Long Sword (31), Double-edged Sword (41) and the Storm-Coast Espada Ropera
(120) [fact: models 4000044, 4000040, 4002135].

**Existing short pistols, usable in the off hand** [fact: `itemprops.json`, models measured at 0.30-0.78 m]:

| Level | Attack | Examples |
|---:|---:|---|
| 1-20 | 7-20 | Short Gun, Flintlock, Officer and Ensign Gun (below the requirement of 40, still usable) |
| 21-30 | 20-35 | Shocking Fire Gun, Lieutenant Junior Grade Gun |
| 31-60 | 50 / 100 / 128 | **only quest prizes** (31, 41, 51); every shop and command gun here is a long gun |
| 61-70 | 115-167 | Harquebus, Captain Gun, Dark Spear |
| 71-80 | 152-201 | Flintlock Gun, Rear Admiral Gun, Death Spear |
| 81-90 | 196-241 | Revolver, Vice Admiral Gun, Glazed Spear |
| 91-100 | 243-328 | Detonator Gun, Admiral Gun, the dragon guns |
| 101 / 111 | 376 / 394 | Hirado Horseman's Matchlock, Treasure Fleet Hand Cannon |
| 120 | none | the Storm-Coast Arquebus is a long gun |

**The gap is exactly where the style begins.** Three new pistols close it, none stronger than what a gunner has at that level [estimate]:

| New pistol | Level | Attack | Source |
|---|---:|---:|---|
| Plain Wheel-lock | 41 | 80 | crafted, Foundry 41; drawing from the quest |
| Nuremberg Wheel-lock | 51 | 110 | crafted, Foundry 51; drawing from Falcon Captains, like the Lieutenant Colonel Gun |
| Storm-Coast Wheel-lock | 120 | 412 | crafted, Foundry 100; Storm-Coast materials and a drawing from that chain |

- No HP or hit on the first two; the off hand would not count them anyway.
- Materials follow the command gun of the same step: six kinds of its metal and timber, 5 each at 41 and 6 each at 51, plus that step's special part [fact:
  `recipes.json`, IDName_XZB000050 and 051]. Success 60 %, like those recipes.
- No timed, cash-shop or paid items, and no pistol from a shop above level 40.

**Quest** [proposal], "The Left Hand": an old fencing master in Seville, open when both skills reach 40. Three slow steps: bring wheel-lock parts, win a boarding fight,
win three duels against bounty captains. Reward: the drawing for the Plain Wheel-lock. a5207a9cff634cdae should check it against the quest plan.

**Names** need a check against the period: "Revolver" and "Detonator Gun" are 0.70 names and stay.

## 7. One skill or two?

| | Both weapon skills at 40 | New skill "Dual wielding" |
|---|---|---|
| Work for the player | trains two skills he knows | a third to raise |
| 0.70 client | knows both | no name, icon or text |
| Saves, titles, tutors, resets | unchanged | all need the new skill |
| Meaning | "I am good with both" | clearer name |

**Recommendation: both at 40.** The name "Dual wielding" can still head the page in the guide.

## 8. Technology

### Where the off-hand weapon goes

[fact] The server has 8 worn cells (`ViewId.EquippedSlots`), and `GearClass` puts every weapon in cell 1. The 0.70 character window draws **11** cells
(`interface_main.ini` [Role]). RoleEquip8, server cell 9, is a second "prop" cell directly opposite the weapon. An older layout, commented out in the same file,
even had a cell of its own named 火枪, firearm. That shows somebody once planned a firearm beside the main weapon, no more.

| Option | For | Against |
|---|---|---|
| **A. New cell 9** | free, opposite the weapon, drawn by both clients; saves need no new format (a number per item) | `EquippedSlots` goes from 8 to 9, and everything that reads it must be checked |
| B. Reuse cell 4 or 8 | no new cell | telescopes and other gear live there; players would lose a slot |
| C. No cell, a "load pistol" command | small | invisible, easy to lose, no picture |

**Recommendation: A.** Only an off-hand weapon may go into cell 9, and `FreeGearSlot` must skip it. If the server is ever set back, `CompactBags` moves an item above the
limit to the bag, so nothing is lost [fact].

### What must change on the server

- `FightingSkill()` returns the first weapon it meets among the worn items: with two weapons that is luck. It must read cell 1. So must `CurrentActionSet`, `WornLongGun`
  and `WearWeapon`.
- `WornSum`, item skills and crafted bonuses must skip cell 9.
- An off-hand attack, hit and reload clock, used by both `Strike` (monsters) and `StrikePlayer`.
- A two-handed weapon in cell 1 sends the off-hand weapon back to the bag, or is refused with a clear message when the bag is full.

### What others see

[fact] `WornLook` already sends a LeftHand and a RightHand model to everybody, and the 0.70 body file `3001001.ini` has a [LeftWeapon] entry using the same weapon files.
So the pistol should appear in the left hand of players and bots without a new message.

| Viewer | Standing and running | The shot |
|---|---|---|
| Our client | own left-arm pose | left arm aims, flash and smoke at the muzzle, sound |
| 0.70 client | pistol in the left hand, angle **not tested** | an ordinary sword blow and the damage number |

The shot goes out as the ordinary attack action, and our client gets one extra property saying "off hand". The 0.70 client gets nothing it does not know. The new special
skills are not sent to it, since what it does with unknown ones is **not tested**; it still has the automatic shot.

### The player's screen

- **Character window:** the off-hand cell opposite the weapon, greyed with a lock and a reason when the main weapon needs two hands.
- **Hotbar:** the four skills like all others. Point-Blank Shot shows the reload as its cooldown ring.
- **Pistol state:** a small icon beside the health bar, full or refilling.
- **Tooltips:** one line, "Off hand: yes" in green or "Off hand: no, needs Shooting 40" in red, then "In the off hand: gives its shot only, no HP or hit". `ItemUsability.cs`
  already decides can and can't use from skill and level, so this extends it.
- **Comparison:** hovering a pistol compares it with the off-hand one.

## 9. Animations and models

### What 0.70 has

[measured] Frames of the default set, man / woman, at 15 frames a second. The four playable characters are two skeletons, 3001001 and 3001002, with different bodies [fact:
`creation.json`]. Every move is needed twice, not four times.

| Move (ActGroup code) | Sword, set 4 | Pistol, set 5 | Long gun, set 6 |
|---|---|---|---|
| Standing (104) | 6727-6758 / 4637-4679 | 5227-5252 / 5569-5611 | 5267-5295 / 5635-5663 |
| Sitting (105) | 7093-7211 / 8560-8680 | 6081-6199 / 8940-9060 | 5902-6020 / 8751-8871 |
| Running (111) | 9162-9174 / 5224-5234 | 9267-9279 / 7076-7086 | 9232-9244 / 5895-5905 |
| Being hit (304) | 15869-15878 / 14190-14200 | 5723-5732 / 7130-7144 | 5798-5807 / 7221-7235 |
| Attack 1 (307) | 15556-15579 / 13878-13901 | 6405-6433 / 12365-12395 | 5304-5334 / 12330-12360 |
| Attack 2 (308) | 15582-15597 / 13904-13919 | same as 1 | same as 1 |
| Reload (314) | none | 5546-5576 / 11966-11996 | 5336-5350 / 12010-12040 |
| Warding off (305) | 15879-15896 / 14201-14218 | not in this set | not in this set |

Chairs use set 7 (`sitting7`, 10472-10579 / 1947-2054), as our town seats do. The newer set `animation_new` has the same names with other frames, and there the pistol is fired
with both hands; its one-handed shot is `skill5_1` (3751-3771 / 3768-3788).

**Holding a pistol exists in 0.70**, in the right hand only. BBO shows ship captains with pistol 4000161 in the *left* hand (`docs/research/bbo-deep/sea.md`), in the
long-gun stance. I found no fighting style with two weapons in 0.70 or in the BBO notes. The text search did not cover the BBO client's packed files.

### How to make it

[fact] Our client already lays our own movement over 0.70 clips: seats blend in `sitting7` with `ActorAnimator.Overlay`; porters and pipe smokers (`TownSmoking.cs`, branch
town-devout) bend the arm bones after the clip has played.

[proposal] The same for the left arm: legs, body and right arm play the sword clip; the left arm (bones 21-24) takes the pistol arm of set 5, **mirrored**.

| Movement | Source |
|---|---|
| Running, standing and sword blows with the pistol low | set 4, left arm from the start of `attack5_1`, mirrored |
| The shot | `attack5_1`, mirrored, for about a second; muzzle flash from its own event |
| Being hit, sitting, dying | set 4 as it is, pistol in the fist |
| Reload | `load5` needs both hands. Cheapest: the arm drops and an icon shows the reload. Better later: a new short move |
| Sword + falchion | falchion `attack2_1` mirrored for every third blow; set 10 suits two blades |

One layer therefore serves all pistol pairs, and a second one all blade pairs. **Really new**: nothing for the first version, a reload move later.

**Tried offline** [measured]: man and woman, aiming, and for the man also running and striking. The arms sit right and the pistol lies in the fist. Not checked: movement between the
poses, wide sleeves and coats, the other bodies, the 0.70 client. The picture contains 0.70 material, stays on this machine and must never be published:
`<workspace>/audit-shots/duellist/rapier-pistol-offline-poses.png`.

### Models

[measured] Short pistols in use: 4000160, 4001330, 4001340, 4001360, 4001370, 4001380, 4001390 and 4003072-4003080. **No weapon uses** 4003081, a short pistol 0.52 m long, which could be
the Storm-Coast Wheel-lock. The files 4002418 and 4002464-4002478 are labelled "short gun" but show 1.4 m long guns. The two other wheel-locks can share 4001330 or get models
of our own (aa2a4dc0ee360410a). No 0.70 file goes into git.

## 10. Bots, languages, guide, tests

- **Bots:** `BotCombatSkills` and `CombatBehaviours` read the weapon from ActionSet, which stays the sword's, so bots do not break. Later, a few with both skills at 40 may wear a
  pistol, at most one in ten. `RecordProgress` must know cell 9.
- **Languages:** about 45 short texts (skills, tooltips, refusals, items) plus the quest, through the translation tables in English, German, Turkish, Spanish, French and Chinese.
- **Guide and Codex:** a section in land-combat, the skill tables, a page "Two weapons", and "one hand / two hands" on every weapon page. The Codex already names a left hand
  (`CodexPages.cs`).
- **Tests:**
  1. Cell 9 takes only what it may; a two-handed weapon clears it; saves survive in both directions.
  2. Off-hand weapons add no stat, bonus or item skill.
  3. `FightingSkill` is the main hand's, whatever the order of the worn items.
  4. Range, reload and miss of the shot; no free shot after swapping.
  5. Each blow trains and wears its own weapon.
  6. A stagger never cancels a boss storm.
  7. Balance: every pair at 40-120 stays under the best single weapon in steady damage and under the falchion in toughness; the deck and bounty fights of `BossBalanceTests` and the
     level bands of `InstanceBalanceTests` also run with sword + pistol.
  8. A 0.70 client logs in, sees and fights a duellist.

**Found on the way, not changed:** `docs/guides/land-combat.md` says the hit chance never falls below 33 % and that dodge comes from Bare-handed Fighting. The rules have a floor of 5 %
(`rules.json` HitFloorPercent) and dodge from the skill of the weapon in hand.

## 11. Order, effort, risks

Time is my own writing time, reckoned from the expected amount of text and code [estimate]. Test runs, the queue for the Unity editor and your own look at it come on top; I have no
measurement for those.

| Step | Contents | Writing |
|---:|---|---|
| 1 | Server: cell 9, two-handed mark, main hand decides, automatic shot, training, wear, tests | about 8 min |
| 2 | Client: cell, tooltips, pistol icon, mirrored arm, flash, sound | about 7 min |
| 3 | Check with the 0.70 client; six languages; guide and Codex | about 4 min |
| | **Smallest version worth releasing: steps 1-3, sword + pistol** | **about 20 min** |
| 4 | Falchion + pistol | about 1 min |
| 5 | Four duel skills with icons and texts | about 6 min |
| 6 | Three pistols, recipes, drawings, the quest | about 5 min |
| 7 | Sword + falchion with its own arm layer | about 4 min |
| 8 | Bots, reload move | about 4 min |

Start after the coming release, on a fresh branch.

| Risk | Guard |
|---|---|
| Too strong in PvP: opening shot, stagger and ultimate together | 15 s stagger immunity; duel simulation before release; the shot's 200 % is one number in the rules |
| Everybody feels forced to use two weapons | single weapons keep passives, full armour and higher steady damage |
| `EquippedSlots` is read in many places | step 1 begins with a test for each |
| The mirrored arm looks stiff in motion | look at it in the game before anything else is built on it |
| 0.70 client dislikes cell 9 or draws the pistol wrongly | test early; if needed do not send the cell or the LeftHand model to it |

## 12. Your decisions

| # | Question | My recommendation |
|---:|---|---|
| 1 | Build it at all, and when? | yes, after the coming release |
| 2 | New skill, or both weapon skills at 40? | both at 40 |
| 3 | Two weapons of the same kind (two swords)? | no, only copies |
| 4 | Do all axes stay two-handed? | yes |
| 5 | Giant Sword: two-handed although its model is short? | yes, by its name |
| 6 | Falchion and pistol as well? | yes, right after the rapier, but the duel skills stay with the sword |
| 7 | Sword and falchion later? | decide once you have played the first pair |
| 8 | May the pistol be used in PvP and arenas from the start? | yes, after the duel simulation |
| 9 | First version without the four special skills? | yes, to see first whether it is fun |
| 10 | Does the shot fire by itself, or by a key? | by itself; Point-Blank Shot is the key later |

## Where I left your first idea

- **The shot fires again during the fight**, not only as an opening. With one shot per fight the pair would have fallen far behind in longer ones.
- **The rapier does 90 % and loses Critical Stab.** Losing only the critical hits would have made the pair too strong between players, where they do not work anyway.
- **Bosses ignore the stagger** instead of being interrupted, for the reason in section 3.
- **Existing pistols count.** That gives a first version without new items.

## Appendix: the script behind the tables

Reads `data/game` and copies the formulas of `CombatRules.cs` and `ComputeStats`. Run from the repository root with `python -I`; settings can be changed on the command line,
for example `shot=1.75`.

```python
import json, math, sys
R='data/game/'  # run from the repository root
a=json.load(open(R+'itemprops.json',encoding='utf-8-sig')); g=json.load(open(R+'generated/items.json',encoding='utf-8'))
S=json.load(open(R+'generated/strings.json',encoding='utf-8')); S=S.get('Strings',S)
it={}
for k,v in g['ItemProps'].items(): it.setdefault(k,{}).update(v)
for k,v in a.items(): it[k]=dict(v)
for k,v in g['ItemPropsResearch'].items():
    if k in it: it[k].update(v)
C=json.load(open(R+'rules.json',encoding='utf-8-sig'))['Combat']
sp=json.load(open(R+'generated/monsters.json',encoding='utf-8'))['Spawns']
KIND={5:'sword',6:'falchion',7:'axe',8:'gun'}; SK={'sword':'SKILL_SWORD','falchion':'SKILL_FALCHION','axe':'SKILL_AXE','gun':'SKILL_SHOT'}
TWO={4001430:'sword',4003045:'sword',4003046:'sword',4002412:'sword',4003025:'falchion',4003026:'falchion',4002538:'falchion',4002539:'falchion',4002540:'falchion'}
n=lambda v,k:int(v.get(k) or 0)
def name(k): s=S.get(k,k); return s if isinstance(s,str) else str(s)
def lvl(v): return max(n(v,'NeedSkillLevel'),n(v,'NeedAnySkillLevel'))
W=[]
for k,v in it.items():
    kd=KIND.get(v.get('Kind'))
    if kd and str(v.get('NeedSkill','')).startswith('SKILL') and n(v,'AddAT'):
        two = kd=='axe' or (kd=='gun' and bool(v.get('LongGun'))) or TWO.get(v.get('WearModel'))==kd
        W.append(dict(k=k,name=name(k),kind=kd,two=two,l=lvl(v),at=n(v,'AddAT'),hp=n(v,'AddMaxHP'),hit=n(v,'AddHitRatio'),dg=n(v,'AddDodgeRatio'),df=n(v,'AddDF')))
def best(rows,f): return max(rows,key=f) if rows else None
def gear(L):
    out=[]
    for prop in ('BodyType','Hat'):
        c=[v for v in it.values() if v.get('WearProp')==prop and lvl(v)<=L]
        b=best(c,lambda v:n(v,'AddMaxHP')+4*n(v,'AddDF'))
        if b: out.append(b)
    return {p:sum(n(v,p) for v in out) for p in ('AddAT','AddDF','AddMaxHP','AddHitRatio','AddDodgeRatio')}
raw=lambda A,D:max(1,A*A/(A+max(0,D)+C['DefenceOffset']))
hitp=lambda h,d:min(100,max(C['HitFloorPercent'],h-d))/100
skillat=lambda L:max(0,L-C['WeaponSkillAttackFromLevel'])*C['WeaponSkillAttackPercent']/100
passive=lambda L:min(10,1+(L-1)//6,1+L//4)
P=dict(main=.90,df=90,bladeEvery=3,blade=.50,shot=2.00,reload0=14.0,reload1=.4)
P.update({k:float(v) for k,v in (x.split('=') for x in sys.argv[1:] if '=' in x)})
def foes(L):
    m=[x for x in sp if abs(x['Level']-L)<=8 and not x.get('SummonedBy') and x['Defence']>0]
    if L>=120: m=[x for x in sp if x['Level']>=105 and x['Defence']>0]
    d=sorted(x['Defence'] for x in m); A=sorted(x['Attack'] for x in m); dg=sorted(x['Dodge'] for x in m)
    q=lambda s,p:s[min(len(s)-1,int(p*len(s)))]
    return q(d,.1),q(d,.9),q(A,.75),q(dg,.5),len(m)
def fighter(L,main,off=None):
    G=gear(L); base=C['BaseAttack']+G['AddAT']+skillat(L)
    f=dict(main=main,off=off,A=base+main['at'],B=base+off['at'] if off else 0,
      hp=100+10*L+G['AddMaxHP']+main['hp'],hit=C['BaseHitRatio']+L+C['HitBonus'].get(SK[main['kind']],0)+G['AddHitRatio']+main['hit'],
      hitB=C['BaseHitRatio']+L+C['HitBonus'].get(SK[off['kind']],0)+G['AddHitRatio']+main['hit'] if off else 0,dodge=L+G['AddDodgeRatio']+main['dg'])
    pct=C['DefencePercent'].get(SK[main['kind']],0)
    if off: pct=min(0,pct)   # a pair never keeps the falchion's armour bonus
    f['df']=(G['AddDF']+main['df'])*(100+pct+min(10,passive(L)))/100*(P['df']/100 if off else 1)
    f['ms']=C['AttackMilliseconds'][SK[main['kind']]]/1000; return f
def cycle(L): return math.ceil((P['reload0']-P['reload1']*passive(L))/1.4)
def dps(L,f,D,dg,pvp=False):
    p=0 if pvp else passive(L)*.03; k=f['main']['kind']; h=hitp(f['hit'],dg); m=raw(f['A'],D)*h
    if not f['off']:
        return m*{'sword':1+p,'falchion':1+.5*p,'axe':1,'gun':1+.5*p}[k]/f['ms']
    hb=hitp(f['hitB'],dg); b=raw(f['B'],D)*hb
    if f['off']['kind']=='gun':
        c=cycle(L); return (m*P['main']*(c-1)+b*P['shot'])/c/f['ms']
    return (m*P['main']+b*P['blade']/P['bladeEvery'])/f['ms']
def burst(L,f,D,dg):
    # first 10 s in reach: ordinary blows + ultimate (level 40) and opener; axe Rage of God ignores defence
    k=f['main']['kind']; h=hitp(f['hit'],dg); m=raw(f['A'],D)*h; o=dps(L,f,D,dg)*10; u=L>=40
    if not f['off']: return o+m+(0 if not u else {'sword':5*m,'axe':3*raw(f['A'],-C['DefenceOffset'])*h,'falchion':0,'gun':0}[k])+(m*.0)
    b=raw(f['B'],D)*hitp(f['hitB'],dg)
    if f['off']['kind']=='gun': return o+.5*b+(u and (b*P['shot']+3*m*P['main']))
    return o+m*P['main']+(u and 2*(m*P['main']+b*P['blade']))
def ehp(f,A,block=0): return f['hp']*raw(A,0)/raw(A,f['df'])/(1-block)
def fmt(L,tag,f,lo,hi,A,dg,ref=None):
    d1,d2=dps(L,f,lo,dg),dps(L,f,hi,dg); pv=dps(L,f,PV['df'],PV['dodge'],True); e=ehp(f,A,passive(L)*.015 if f['main']['kind']=='axe' else 0)
    r=(d1,d2,burst(L,f,hi,dg),pv,e)
    c=lambda i,x:f"{x:,.0f}"+(f" ({100*x/ref[i]:.0f})" if ref else " (100)")
    print(f"| {L} | {tag} | {c(0,d1)} | {c(1,d2)} | {c(2,r[2])} | {c(3,pv)} | {f['hp']:,} / {f['df']:.0f} | {c(4,e)} | {f['main']['name']}"+(' + '+f['off']['name'] if f['off'] else '')+' |'); return r
print(P)
for L in (20,40,60,80,100,120):
    lo,hi,A,dg,cnt=foes(L); rows=[w for w in W if w['l']<=L]; ok=lambda k,t=None:[w for w in rows if w['kind']==k and (t is None or w['two']==t)]
    sc=lambda w:4*w['at']+w['hp']
    print(f"\nL{L} foes n={cnt} DF {lo}/{hi} AT {A} dodge {dg}; passive level {passive(L)}, shot every {cycle(L)} swings")
    sword=fighter(L,best(ok('sword'),sc)); PV=sword; ref=fmt(L,'sword',sword,lo,hi,A,dg)
    singles=[ref]
    for k in ('falchion','axe','gun'): singles.append(fmt(L,k,fighter(L,best(ok(k),sc)),lo,hi,A,dg,ref))
    one={k:ok(k,False) for k in ('sword','falchion','gun')}
    pairs=[('sword','gun'),('falchion','gun'),('sword','falchion'),('falchion','sword'),('sword','sword'),('falchion','falchion')]
    for m,o in pairs:
        fm=best(one[m],sc); fo=best([w for w in one[o] if w is not fm],lambda w:w['at'])
        fmt(L,m+'+'+('pistol' if o=='gun' else o),fighter(L,fm,fo),lo,hi,A,dg,ref)
    # exhaustive: strongest pair a player could find
    allp=[(dps(L,fighter(L,x,y),hi,dg),x['name'],y['name']) for x in sorted(one['sword'],key=sc)[-6:]+sorted(one['falchion'],key=sc)[-6:]+sorted(one['sword']+one['falchion'],key=lambda w:w['at'])[-6:] for y in sorted(one['sword']+one['falchion'],key=lambda w:w['at'])[-6:]+sorted(one['gun'],key=lambda w:w['at'])[-4:] if x is not y]
    b=max(allp); bs=max((dps(L,fighter(L,x),hi,dg),x['name'],x['kind']) for x in rows); sw=max(dps(L,fighter(L,x),hi,dg) for x in ok('sword')); print(f"strongest pair steady {b[0]:.0f} = {100*b[0]/sw:.0f}% of the hardest-hitting single sword, {100*b[0]/bs[0]:.0f}% of the hardest-hitting single weapon ({bs[1]} {bs[0]:.0f}): {b[1]} + {b[2]}")
```
