# Dual wielding: rapier and pistol first

Design of 2026-12-23. **Any one-handed weapon in either hand is built since 2026-12-29: the next chapter holds. Everything after it is the way there: the pistol pair of
2026-12-26, the short blades of 2026-12-27 and the first design, kept for their reasons and measurements.**

Marks: **[fact]** read from code or data, file named. **[measured]** worked out offline from the 0.70 files for this document. **[estimate]** a number
nobody has a source for. **[proposal]** my suggestion.

## As built (2026-12-29): any one-handed weapon in either hand

The owner's goal: any combination of one-handed weapons in any hand, no articles made only for the off hand, a second weapon that gives stats, the special skills of both. One rule for
every pair, no table of pairs. 0.70 has no second weapon, so every number here is ours. Code: ClientSession.DualWield.cs, client UI/OffHand.cs; numbers: rules.json Combat and
docs/values/rules.csv.

| Point | Rule |
|---|---|
| Which weapons | Kind 5 to 8 without the item mark TwoHanded, in either hand, also two of a kind. The six short blades OVR811 to OVR816 are ordinary one-handed weapons under their old numbers |
| Unlocking | the skill of each weapon at 10 (OffHandSkillLevel; 40 until 2026-12-30, owner: "yes, from level 10"); two of a kind need only the one. Bots wait for 40 (OffHandBotSkillLevel) |
| Left shot below 40 | no cap (2026-12-30). It never kills a healthy ordinary monster of the captain's own level, with the accepted exceptions named here. A weak kind (120 HP at most) one to three levels below the captain may die: at 11 and 21, when a better pistol opens (calculated 135 % on a Reindeer of 35 HP, 123 % on a Poison Stinger of 85), and at 17 and 18 the Wild Wolf of level 15 (70 HP) by the Ensign Gun (highest roll 103 and 104 %, both also fired). That takes the best pistol, its highest roll and the quick second shot, once in 14 s, harms nothing, and a hidden cap would be one more rule to explain. And two pistols that ask for a company rank may kill on the own level: the Officer Gun the Reindeer and the Goat (40 HP) at 10, and the Ensign Gun the Scarecrow (64 HP) at 13, where both hits must roll their very highest: about one landed shot in 4,800. Any other kill is a fault. PairTableTests works out the highest roll at every level from 10 to 39 and fires the shots beside it; no ordinary monster lives at 16 to 19, so 17 and 18 are held against the nearest, 15 and 20 |
| Choosing the hand | right-click fills the empty hand, else replaces the main hand's; dragged onto a cell it goes there (command WearHand); the button on the off-hand cell, or dragging one onto the other, swaps them (SwapHands), which starts the pistol's reload afresh |
| Two-handed weapon put on | the second weapon goes to the bag; with a full bag nothing changes and the reason is said |
| Stats | attack and hit of a weapon count in its own blows and in the special skills of its school; HP, SP, dodge, defence, load, percent effects and item skills count from both |
| Blows | the main hand gives stance, reach and swing time. A blade in the off hand strikes after every third main blow (75 % on monsters, 85 % on players, takes 0.8 s). A pistol there fires every 14 s in place of a swing (150 / 180 %), up to 6 m, beside another pistol as far as that one |
| Price, the same for all | main blows 91 % on monsters and 100 % on players, special skills 90 / 70 %, armour 85 % |
| Special skills | each uses the weapon of its school, with two of a kind the main hand's. Thunder Hack, Defensive Stance and Rage of God work from either hand, the passive Block only with the axe in the main hand. A stance the off hand brought gives half its gain |
| Heavy weapons | great swords, long blades and every axe: own blows and special skills 115 % (HeavyWeaponPercent) |
| Experience | weapons of two schools share every blow and kill half and half, whichever hand struck (owner 2026-12-29); two of a school give it all to their one skill. Each skill has its own level gap. One more than 8 levels below the other (PairExperienceGap) earns at most its half of what an ordinary monster of its own level pays (BountyDirectory.WildAt), the rest is lost. The same in duels, for teammates' shares, bounty targets, boarding decks and simulated bots. Bare-handed Fighting learns once, vocation experience is unchanged; a broken second weapon learns nothing |
| Wear | each blow wears the weapon that dealt it |
| What others see | OffHandActionSet 2 falchion, 4 sword, 5 pistol, 8 axe, 0 none; ActionSet 8 for a one-handed axe in the main hand |
| Saves | the second weapon stays in worn cell 10. Saves of 0.3.2 load as they are |

### Below 40, measured 2026-12-30

PairTableTests at 10, 14, 20 and 30 with what a captain can come by at that level, average of the four. Here 100 is the best single one-handed weapon of the same gear and level,
whichever it is; worth = damage a second on monsters times toughness.

| Main + off hand | Ordinary gear: damage / worth | With expedition weapons: damage / worth |
|---|---:|---:|
| Sword + sword | 92 / 81 | 92 / 90 |
| Sword + falchion | 96 / 87 | 94 / 98 |
| Falchion + sword | 93 / 85 | 90 / 93 |
| Falchion + falchion | 96 / 92 | 86 / 96 |
| Sword + pistol | 93 / 68 | 86 / 62 |
| Falchion + pistol | 98 / 75 | 84 / 65 |
| Pistol + pistol | 85 / 50 | 64 / 32 |

The best at one level: sword + falchion of the expeditions at 14, worth 111 (accepted 2026-12-30). Two pistols are weak below 40; docs/backlog.md item 11.

### Measured 2026-12-29

PairTableTests, the server's own fighting code. Everybody wears bought or made gear of his level (a crafter's 15 %), average of the levels 40, 60, 80, 100 and 120. Damage a second on
monsters and toughness: the best single one-handed sword = 100. Duel: health the winner keeps, + for the pair or weapon named.

| Main + off hand | Damage | Toughness | Duel |
|---|---:|---:|---:|
| Falchion alone | 99 | 109 | -16 |
| Pistol alone | 100 | 64 | -43 |
| One-handed axe alone | 83 | 88 | -9 |
| Two-handed axe | 91 | 90 | +2 |
| Great sword | 93 | 92 | -33 |
| Long blade | 88 | 103 | -32 |
| Sword + sword | 93 | 108 | +2 |
| Sword + falchion | 98 | 111 | +7 |
| Falchion + sword | 99 | 111 | -1 |
| Falchion + falchion | 97 | 116 | -7 |
| Sword + pistol | 100 | 89 | -11 |
| Falchion + pistol | 102 | 93 | -19 |
| Pistol + sword | 101 | 89 | -23 |
| Pistol + falchion | 101 | 93 | -28 |
| Two pistols | 97 | 70 | -45 |
| Axe + sword | 83 | 100 | +2 |
| Sword + axe | 100 | 100 | +8 |
| Axe + falchion | 86 | 105 | 0 |
| Falchion + axe | 102 | 105 | -2 |
| Axe + pistol | 86 | 82 | -13 |
| Pistol + axe | 103 | 82 | -13 |
| Two axes | 83 | 94 | -7 |

So a pair is a style, not a must: no pair deals more than 3 % above one good sword, and blade pairs are up to 16 % tougher. Two pistols stay a fragile long-range style on purpose, still
tougher than one pistol.

### The one-handed axes

The owner chose them on 2026-12-29: 46 of the 77 axes, those whose SHOWN model is short. The shown model is the one of data/game/item-looks.json, where it names one, and only else the 0.70 model of the
item list; Generator.TwoHanded.cs (HandAxeModels) goes by it and a test in DualWieldTests checks it. The Broad Axe to Poleax line of the shops, the officers' and Dragon battle-axes and the Storm-Coast
Boarding Axe stay two-handed. No axe got a new model for this.

### For a later version

- **Long blades between 41 and 81.** Shops and recipes have none there, so whoever fights with them carries a weapon of level 41 for forty levels.
- **Axes above 100.** The best one-handed axes end at level 102, the shops' at 91. One axe alone does 90, 82, 106, 77 and 61 % of one sword's damage at levels 40, 60, 80, 100 and 120. That is a gap in the
  articles, not in the rule: a value that rises with the level was considered and left out (coordinator, 2026-12-29).
- **One-handed axes below 61 in shops.** The first is the Panheaded Axe (61); earlier ones come from expeditions, quests and monsters.

## The pistol pair (server, 2026-12-26)

The owner's decisions: both weapon skills at 40 and no new skill; sword + pistol and falchion + pistol first; axes, long guns and giant swords stay
two-handed; no duel skills, but the special skills of both worn weapons work; bots use the style too.

| Point | Design | Built | Why |
|---|---|---|---|
| Cell | 9 | 10 (`ViewId.OffHandSlot`) | 9 is the second badge cell since 2026-12-25 |
| Two-handed weapons | list | `TwoHanded` on 111 weapons (`Generator.TwoHanded.cs`) | |
| Special skills | sword's without Critical Stab, none of Shooting | all of both weapons; Shooting's reach 6 m from the off hand, cost a swing and restart the reload | owner |
| Price | blade 90 %, armour 90 % | on monsters the same, a falchion 83 % (2026-12-28: from level 100 the best falchion is above the sword, and its pair dealt 101 % of one falchion); on players ordinary blows 115 %, special skills 90 % | critical blows do not work between players and the shot is limited |
| Shot | 200 %, reload 14 s | 150 % on monsters, on players 260 % at level 40 falling to 140 % at 80, 14 s | Critical Stab stays; the owner's limits for one shot |
| Pistol's special skills | none | 90 % on monsters, 68 % on players | Sniping every 6 s would lift the pair above one sword |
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

400 duels each against one sword: health the winner keeps, + for the first named (measured again 2026-12-27; the table before had both sides mixed up in places):

| Level | Sword + pistol, blows only | Sword + pistol, all skills | Falchion + pistol, blows only | Falchion + pistol, all skills | Falchion alone, all skills |
|---:|---:|---:|---:|---:|---:|
| 40 | +6 | -11 | +4 | -21 | -10 |
| 70 | +1 | -5 | 0 | -14 | -16 |
| 100 | 0 | -2 | -9 | -15 | -21 |
| 120 | -1 | 0 | -9 | -18 | -22 |
| Average | **+2** | **-4** | **-4** | **-17** | **-17** |

Every pair is judged against its own main weapon alone: sword + pistol -5 to +3 on average, falchion + pistol -7 to 0 against one falchion (decided 2026-12-27). Three numbers against
players were raised for that, all ours and none of them original: the blade's ordinary blows 110 -> 115 %, Shooting's special skills from the off hand 60 -> 68 %, and the shot 260 % at
level 40, falling evenly to 140 % at 80 (140 % before at every level), because the early pistols are weak. Level 40 stays weak on purpose: even a shot of 400 % hardly helps there and breaks
the limit for one moment higher up. On monsters nothing changed.

The bounds: one shot at most 25 % of an equal's health, with one special skill 40 %. Worst case found at every fifth level from 40 to 120, highest roll: one shot 11 %, shot and Sniping
19 %, shot and Sword Dance 39.6 % (level 90). Buffs are not in it.

### Off-hand blades (built 2026-12-27; ordinary one-handed weapons since 2026-12-29)

Six short blades, OVR811 to OVR816 (`data/game/research-070/pair-weapons.json`), strike after every third blow of the main hand. Their model numbers are fixed:

| Article | Blade | Model | Sheath |
|---|---|---:|---:|
| OVR811 | Rigger's Dirk | 4900035 | 4900041 |
| OVR812 | Boat Hanger | 4900036 | 4900042 |
| OVR813 | Parrying Dagger | 4900037 | 4900043 |
| OVR814 | Ship Officer's Short Sabre | 4900038 | 4900044 |
| OVR815 | Main-Gauche | 4900039 | 4900045 |
| OVR816 | Duellist's Main-Gauche | 4900040 | 4900046 |

The server names only the blade (`item-looks.json`); the client finds the sheath through the blade's own file. Until the models are delivered,
`item-models.json` names a 0.70 sword for each. When the finished main-gauche comes, look at it at the belt and in the parry: its guard, sail and
flat lie in one plane, while the flat of the test model was turned by a quarter.

How hard it strikes: a share of an ordinary blow with its own skill and attack, growing in even steps with its skill from level 40 to 120
(`CombatRuleSet.OffHandBladeShare`). In the tooltip: "It strikes after every third blow of the main hand, and harder the higher its own skill."

| Main hand and short blade | at 40 | at 120 |
|---|---:|---:|
| Sword and sword | 70 % | 80 % |
| Sword and falchion | 50 % | 110 % |
| Falchion and sword | 50 % | 95 % |
| Falchion and falchion | 70 % | 130 % |

On monsters the main hand's special skills count 110 % and the short blade's 80 %; on players 90 % and 50 %, (a falchion in both hands: its short blade's ordinary blows count 104 % on players, 2026-12-28) so no single special skill hits a player
harder than with one weapon. The main hand's ordinary blows count 120 % on players, where critical blows do not work. Armour counts 90 %.

Measured with `DualWieldBalanceTests` on 2026-12-27, everybody with all special skills (sword and sword still at 75 % at every level). Steady damage on
monsters, one sword = 100, two defence values a level:

| Level | One falchion | Sword+sword | Sword+falchion | Falchion+sword | Falchion+falchion |
|---:|---:|---:|---:|---:|---:|
| 41 | 104 / 104 | 97 / 97 | 96 / 95 | 99 / 98 | 101 / 101 |
| 70 | 102 / 101 | 98 / 97 | 94 / 95 | 100 / 100 | 98 / 96 |
| 100 | 92 / 93 | 99 / 96 | 99 / 99 | 99 / 99 | 94 / 93 |
| 120 | 88 / 86 | 94 / 93 | 94 / 93 | 89 / 89 | 84 / 84 |

Duels against one sword, health the winner keeps on average over the levels: sword+sword -2, sword+falchion -5, falchion+sword -22, falchion+falchion
-24. **One falchion alone loses by 18 already**, so its pairs are held against that and not against the sword.

## The way to any one-handed weapon in either hand

Written 2026-12-28, built 2026-12-29 (first chapter). The owner's words, 2026-12-28:

> "what I want ideally is any combination of 1hand weapons in any hand, without a dedicated off-hand items. the ones we already have can just be used to create new 1h items thats cool. 2nd weapon should give
> stats and wielding weapons from different schools lets you use abilities of both. but we can do tht in next version."

### Sword pair movement sample (two-weapons branch only)

This is work for the update after the big release. The player bridge command
`twoswords on` previews a second copy of the equipped one-handed sword on the local
captain. It is off by default. `twoswords off` restores the replicated look. Changing
the primary weapon also clears the preview. Neither command changes the character's
inventory, the pairing rules, combat statistics or the save format.

`twoswords series` rehearses three right and three left attacks in turn, using the
ordinary left attack selector. It sends no attack to the server. The right clips
come from 0.70 set 4. The left arm uses our runtime reconstruction from the same
source, with a third path based on `attack4_2` in the usual set and
`attack4_5` in the newer one. The two model bounds give the
reach from each grip. Our guard adjustment reads both wrist sockets after blending
and moves the defending arm to make room for the attacking sword. The offline
checks also exercise a 1.51 m blade on both sides. That length is a test case.
The leading wrist pitches up if its point would scrape the ground.

ClientChecks at 7aa06fa5 sampled both sexes and both movement sets with those
test blades. Minimum distances in centimetres were 9.1 between blade axes,
7.8 above ground, 8.3 to the opposite forearm, 25.1 to the torso centre line
and 11.0 to a leg bone. These measurements cover the stance and attacks.
See the draw sample in sheathing.md for the filmed case and its limits.
The test bridge rehearses the sequence without a server fight.

With the local bridge active, `twoswords trace` adds a weapons.tsv file to each
film with the pose and the visible weapon endpoints in figure space at each frame.
`twoswords quiet` turns recording off. These local measurements stay out of git.

### Sword and falchion in either hand

On branch `two-weapons`, `twoswords on` also duplicates a one-handed falchion.
Use `twoswords sword` or `twoswords falchion` for the Glazed Superior model
in the left hand (ZZB005121 or ZZB005037 from ItemPropsResearch). The bridge
supplies OffHandActionSet in the local appearance. The main hand keeps its
own stance (2 or 4) and the other hand uses its own school for skill clips.

The 0.70 right attacks are unchanged at source. Our runtime wrist adjustment
turns the blade away from the ribs during the newer male falchion backswing.
For the usual left falchion we take the body movement of attack2_2, attack2_6
and the transverse sweep built on attack4_2. The other four original falchion
sources failed the timing or leg checks when mirrored. The newer set uses
attack2_1 and attack2_5 plus attack2_4 for men or attack2_3 for women.

ClientChecks at efebbc24 sampled standing, guard, walk, run, six right blows
and three left blows per pairing on both rigs and both movement sets.
With 1.51 m test blades the minimum distances were 9.0 cm between blade
axes, 7.5 cm above the ground, 8.1 cm to the other forearm, 21.2 cm to the
torso centre line and 10.4 cm to a leg bone. These are bone and axis tests.
Cloth, blade widths and the handoffs during Z are outside those measurements.

At 3a1437bf the same checks include the right-hand skill clips (five for
falchion, four for sword) and wounds with the flinch arm. Across all 172
clearance runs the minima in the same order are 5.1, 7.5, 6.9, 18.5 and
9.6 cm. The left skill borrows the second selected blow and keeps the
existing skill clock. See the later sampled event checks under Mixed skills and reactions. The local
bridge accepts `town off` and `town on` to clear pedestrians from a shot
and restore them. It changes no saved settings.

The opt-in agent bridge at b52ce881 accepts `twoswords skill left 82`
and `twoswords skill right 82` with weapons drawn. The last number is an
action ID from the local 0.70 ActGroup.ini. The command looks up the
equipped school and rejects a missing clip. Right uses PlayAction and
left issues the arm's Strike directly. With `twoswords trace`, the local
film records actual asub and pat events in contacts.tsv by frame and
hand. Compare these with the reported strike times and shots.tsv. This
tests client animation only. It cannot establish server eligibility or
damage. The sampled player results appear under Mixed skills and reactions.

### Existing short blade and pistol pairings on two-weapons

The local bridge can run `twoswords series` with an equipped pair.
It rehearses movements without applying game damage or testing the reload
rules. The pistol uses model X for the barrel and each blade uses model Z.
Our final pose adjustment can open the guarding elbow around a cut and
turn a lowered muzzle away from a shin. The raised barrel keeps its aim.

ClientChecks at 9a935d63 use the sex-specific palm offsets, the off-hand
pistol's aiming axis, and its own rest, walk, run and flinch tracks.
The estimates below use 1.51 m for the main blade, 65 cm for a short
blade and 52 cm for a pistol. They include both sets on both rigs, the
six right attacks, right skills and the selected left attacks.

| Off hand | Runs | Between weapons | Above floor | Other arm | Torso | Leg |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Pistol | 140 | 9.0 cm | 7.6 cm | 10.1 cm | 18.0 cm | 9.9 cm |
| Short blade | 156 | 8.8 cm | 7.8 cm | 9.0 cm | 18.0 cm | 9.9 cm |
| Long blade | 172 | 8.8 cm | 7.5 cm | 9.0 cm | 18.0 cm | 9.9 cm |

The pistol check compares the barrel tip before and after the clearance
adjustment on the shot frame. It does not simulate target tracking.

### Pistol in the right hand with a blade on the left

On two-weapons, a paired pistol rests in 0.70's wider
attacking4 stance. The narrower attacking5 footing made the hips turn
72 degrees on the usual man's left attack4_6. With the new choice
they turn 18 degrees against 21 in the source blow. Walking, running
and wounds keep the pistol clips. Switching feet for the stock shot
and back moved the ankle up to 24 cm in one 30 Hz frame. For shots
and skills with pat39, we now keep the 0.70 firing arm in character
space and use the original clock and events. We generate the weight
shift and knee bend over the same paired stance as the left attack.
Single pistols keep the original clips. We also adjust the guarding
arm and lowered barrel.

ClientChecks measures both sexes and both movement sets with the
length estimates above. The 98 long-blade and 90 short-blade sequences
include the pistol locomotion clips, right attacks and skills and our
left attacks. Both groups have minima of 9.0 cm between weapon axes,
7.5 cm above the floor, 10.6 cm to the other arm, 21.9 cm to the
torso and 11.8 cm to a leg. These are bone and segment measurements.
The test requires the tip to stay within 1 mm of the original aim
at each distinct pat39 frame. The 144 right-hand shot sequences across
all three off-hand lengths include volleys of up to six shots.
At f504329f the shot checks measured at most 0.2 cm of ankle
movement to the nearest millimetre, 3.9 degrees of hip rotation and
0.00 degrees of change in firing wrist orientation to two decimal
places. The newer files have no skill5_2.

With a pistol equipped, the local bridge accepts `twoswords sword`,
`falchion`, `dirk`, `hanger`, `dagger`, `sabre`, `gauche`, `duellist`
or `pistol` as the second model. Use `twoswords off` to clear it.
This changes only the test character's appearance. The server still
decides which items can be worn and which actions are legal.

Client 7468a8f2 changes the standing Z transition with a pistol in
the right hand and a second weapon. The original 0.70 standing0 and
attacking4 positions are far apart. Blending them over 0.20 seconds
slid both feet at once, by as much as 51 cm. Our 0.48 second transition
moves one foot at a time, reverses the order on return and lowers the
hips up to 3.5 cm. The leg solver holds the support foot during the
other step. Attacks can still interrupt the transition immediately.

In the 32 standing draws and returns with pistol right and sword,
falchion, dirk or pistol left, the supporting toe moved less than
1 cm horizontally during each half step. This measures the toe.
The heel can turn by about 3 cm as the 0.70 guard settles. See
the paired draw measurements in sheathing.md.

Client db339dcb retraces the current step on a second Z. The arm
clocks and offsets in 6d6c6fd5 and fa1f6e9e follow that reversal.
See the reversal measurements in sheathing.md. The ordinary attack
and hit rules remain the same.

For seated Z, clients 9679f886 and d73e50ac lift a single weapon
over the knees only when there is no second item. Paired grips keep
the simultaneous paths measured in sheathing.md. The Broad Axe
in the seated comparison uses the ordinary two-handed item.

### Paired pistols

The local bridge can give the same model to both hands. Equip the
Ship Officer's Pistol (OVR802, 4900031), then use `twoswords pistol`.
The original right-hand gunfire and our off-hand muzzle use separate
holders. With `twoswords trace`, a film writes the event frame and hand
in shots.tsv alongside the per-frame barrel positions in weapons.tsv.

The 0.70 pat39 events set the times of a volley. The left arm samples
the mirrored 0.70 movement at 30 Hz, with the original clip speed.
Previously the last shot supplied the aim for the whole volley. At
20be02ad every shot supplies a direction in the collar's local space.
We interpolate these directions between discharges, preserving the
kick of the animated arm. The usual woman's skill5_6 has two shots
just one source frame apart at 25.5 frames per second. The aim moves
at a constant angular speed across that short interval.

ClientChecks samples the reference motion on both skeletons and sets
for skill5_5 to skill5_8, including all 16 volleys. The usual set has
two, three, four and five shots. The newer set has two, four, six and
six. The 82 paired-pistol clearance trials use 52 cm for both guns.
Minimum distances in centimetres were 10.2 between barrel axes,
14.8 above the ground, 8.3 to the other arm, 21.9 to the torso and
10.9 to a leg. Those trials cover right attacks and skills, left
automatic shots, stances, locomotion and wound clips.

At 08e2f27c, the first display tick crossing a shot marker uses that
marker's pose. Playback time continues normally. The right muzzle flash
uses the posed wrist. In two 30 Hz recordings of skill5_8 on the usual
man the five events in each hand stayed on film frames 15, 23, 32, 41
and 50. Previously the first displayed shot was already in recoil,
44.4 degrees off forward on the left and 45.5 on the right. All five
now measure 2.8 degrees on the left and 9.5 on the right. These are
the directions of the rendered model axes on an untargeted preview.
The right automatic shots still use their source elevations.

### Short blades in the right hand

Client 2a67caa5 adds a two-argument test form, `twoswords dirk sword`
for example. The first argument replaces only the displayed primary
with one of dirk, hanger, dagger, sabre, gauche or duellist. Equip the
matching school first. Boat Hanger and Ship Officer's Short Sabre are
falchions by item data. The other four use the sword school. The
hanger and sabre also use the cut school on the left, even though
all six JSON files have the generic stance 4 mount. The second
argument takes the same six names plus sword, falchion or pistol.
`twoswords off` ends the preview. Inventory, replicated properties
and server equipment rules are unchanged.

The sb2 films use the isolated 7b36fc23 runtime and the usual male
movement set. We tried each short blade as primary, with a sword,
falchion, pistol or another short blade as the partner. Each take
has three turns per hand. Both pistol pairs fired on frames 62, 152
and 242 of each 30 Hz attack recording. In the front view of the
dirk and sword the hip and leg joints stayed within 0.19 cm of the
previous sword pair over the matching 306 frames. The same bound held
for hanger and falchion compared to two falchions. These are isolated
preview movements, without combat packets. Server restrictions remain.

### The movements as they are now (two-weapons-polish)

This section describes the present state. The dated sections below it record how it came about; where they differ, this one holds.

**From 0.70 [fact]:** the clips give the length of a blow, the frame of its hit, the stance of the feet, the reach of an arm, and the limits
of what an arm does. We measured the one-handed clips of both captains in both movement sets: the elbow is a hinge about one axis, the wrist
bends at most 76 to 95 degrees by figure (28 in half of all attack frames), and the upper arm is rolled only within a range that depends on where it points.
The right hand's single blows with a sword, falchion or pistol are 0.70's own clips, unchanged. The newer set's sword lunges reach their
target within one frame of the clip (15 to 17 m/s at the hand); that is how 0.70 made them.

**Ours [design]:**

- **Guard** (`PairGuard`): three holds that change by themselves every 5 to 9 seconds, never the same twice running, with breathing and a slow shift
  of weight. The elbow hangs down and a little out, the forearm and the cutting edge face the enemy. A stance with one shoulder far back is squared up from the waist.
  A pistol is upright beside the face in all three, in either hand and beside any partner **[owner, 2027-01-01]**; only in a fight the left one goes level while the other hand strikes.
- **One pistol** (`PistolUp`), no second weapon: outside a fight he stands with it upright beside the face in both hands **[owner, 2027-01-01]**. 0.70 does not: its
  `standing5` lets the pistol hang, in both movement sets, and every version up to 0.4.0 showed that. The arms are 0.70's own, from the fighting stance `attacking5` of the
  newer set (`animation_new`), read from the player's files and laid over the standing clip; without these files the pistol hangs as before. Walking, running and the shot are 0.70's.
- **Both weapons at once** (`JointStrike`): three strikes by turns. Weight goes back, then forward and down; pelvis, chest and weapon follow one another;
  the second hand lands a few frames after the first. With two blades the front foot takes one step of 22 cm and goes back. Only the picture steps, the figure's place is the server's.
- **By turns** (`OtherSide`): the left hand strikes with a body movement taken from a 0.70 clip. The arm that does not strike stays in the guard.
  Every blow ends in the guard, so no end pose is held. After a pistol shot the left hand cocks the weapon while the rest of the body is already in the guard.
- **One-handed axes** (action set 8, `HandAxe`): recognised by their action set and fitted by the measured length and grip of the model, without a list of models.
  Put away they hang at the hip opposite the hand, head down like a sabre, because a long axe carried upright would hit the arm.

Unchanged by all this: the moment of the hit, the rhythm, damage, and which hand the server counts.

**Shoulders** (`ShoulderRange`, limits of ours, tighter than 0.70's extremes): the collar bone stays with the chest instead of being squared to the
enemy, the upper arm does not go behind the line of the back or flat across the chest, and the chest itself squares up a side-on stance so that the arms
need not reach round it. In the guard the arms follow the whole turn of the chest. The left arm is limited once more at the very end
(`OffhandArm.KeepShoulder`), because after a shot it belongs to the cocking clip and not to the guard. Not while walking: there the arms swing as in 0.70.
The turn of the pistol arm towards the enemy stays until the arm is down and goes into the crossfade; from the last aimed frame on the guard takes the arm.
While the arms cross to draw or put away, both elbows hang and the forearms reach, the left one in front (`DrawStroke.Hanging`, `Crossing`).

**Checked** by `tools/ClientChecks` on all four figures: elbow, wrist and upper arm against 0.70's own range (`ArmLimits`), direction of the upper arm and turn of the collar bone (`ShoulderLimits`), edge towards the enemy, order of pelvis, chest and weapon,
no standing still after a blow for more than 0.13 s, feet and hips, room between weapons, body and ground, and that a guard needs next to no correction to keep the weapons apart.
Cloth is not part of these measurements.

**Limits widened with the shoulder repair (2026-12-29).** All of them are values of ours, none comes from 0.70. They were widened because the kept
shoulders left a few cases just outside; the pictures were judged by eye. They are not proof that the case is as good as before.

| Check | Before | Now | Worst case | Cases that need it | Why (our reading, not measured separately) |
|---|---|---|---|---|---|
| Elbow down and out (alignment) | .85 | .78 | .797 | 127 of 9,552, right arm, for example pistol + sword and newer man's sword pairs in joint strike 3 | the upper arm may no longer go behind the back, so the elbow stands further out |
| Way the left tip still goes after the hit | 2 cm | 3.2 cm | 2.8 cm | 20 of 4,032, for example the newer man's pistol + sword | the kept shoulder brings the left blade forward a little later; the moment of the hit is the same |
| Longest standing still after a blow | 100 ms | 133 ms | 133 ms | 5 of 4,032, all the woman's sword + pistol, joint strike 3 | two ticks of 1/60 s more; accepted as too short to be seen, not tested by itself |
| Room between arm and weapon | 6.5 cm | 6.4 cm | about 6.5 cm | 3 of 31,128, the man's axe + pistol, left shot | rounding at the edge |
| Turn of the upper arm about itself against 0.70 | 28 degrees | 38 degrees | 37 degrees | 8 of 3,880 before the quiet pistol arm (below), the pistol arm while it aims and pistol + sword | 28 was a first guess; widened in three steps (33, 36, 38) as the repair moved the aiming arm; the films with these limits show no crushed shoulder |

**The quiet pistol arm.** While the right hand strikes, a pistol in the left hand is held level and forward and is cocked only after the blow. The arm
hangs from the shoulder, up to 60 degrees against the bowed chest (`PairGuard.Hangs`); past that it goes along. Before, it followed the chest, and in deep
blows the elbow came up behind the back. `ShoulderLimits` checks where the upper arm points in the figure's own space, in every blow of the right hand.
These limits are ours and were **set after measuring**, by the worst case:

| Blow of the right hand | Upper arm at least down | At most back | Worst case back |
|---|---|---|---|
| Axe, pistol | .80 | .35 | .13 (axe) |
| Sword, falchion (0.70's deep lunges) | .60 | .45 | .40 |
| Newer figures' sixth falchion blow, the deepest lunge | .60 | .70 | .66 (woman; it was .98 when the arm followed the chest), man .55 |

**After the blow and while cocking (two-weapons-polish-2).** A blow of the right hand ends the cocking of the left pistol for good: before, the rest of that
clip came back after the blow and pushed the elbow out. The pistol stays level until the next strike, 3 seconds at most. In a stance that faces the enemy the
cocking clip brought the barrel in front of the face. Now the shoulder turns out by up to 15 degrees and the elbow opens by up to 45 (`PairGuard.Out`, `Down`),
only as much as is needed, so that he cocks at the chest or beside the face. Turning the shoulder alone needed 72 degrees; lowering the whole arm pushed the elbow
behind him. `ShoulderLimits` checks it on all four figures with every weapon in the right hand: barrel below the chin or at least 12 cm beside the middle of the face
(ours, measured at least 14), and the same shoulder limits as the guards and blows.

**Cocking a pistol.** 0.70 has no sound for it, and no clip of a right hand that shows it. The sound is our own, made in code from noise and short steel resonances
(client `tools/weapon-sounds/make_sounds.py`, `cock-pistol.wav`, 0.21 s): a small tick for the half cock, the spring under load, 0.12 s later the snap. No recording and nothing of 0.70 is
in it. The owner chose it by ear on 31 December 2026 (letter J). Left pistol: at the "cock" frame of `reload` or `recock`, only while that movement is seen. Right pistol, alone or
together with the left one: 0.4 s before a plain shot, on the way up (`OtherSide.Hammer`). Once for each shot, and once when both hands do it at one moment (`HammerClick`). Never in a guard, nor
inside the volleys of special skills. Volume 0.5 (`OtherSide.CockLoudness`), far quieter than the shot; other captains are heard as when they draw (`SheathedWeapon.Near`).

**The lock of a musket (single weapon, noted here beside the pistol).** Ours as well, made the same way and chosen with it (letter K, `cock-musket.wav`, 0.21 s): deeper and heavier. Heard 0.4 s before
each plain shot of a long gun, by the same rules. Nothing is heard after the shot: no bolt and no ramrod.

SE3015, 0.70's sound of putting on a gun, stays the sound of drawing one ([sheathing.md](sheathing.md)); it is not used for cocking. `HammerClickChecks` in the client pins both files, their moment and their number.

**Two weapons of one kind.** In the first joint strike the second hand lands one clip frame later than with a mixed pair (`JointStrike.Lag`), if the clip has room for it. The third has
no room: there the hand would not be back in the guard in time.

### Simultaneous normal attacks on two-weapons

At the owner's request both hands can strike together. The client
uses every third primary automatic swing for this variation. The
frequency is a presentation choice. A left turn stays a left turn.
No extra combat request, hit, damage, ammunition or cooldown is added.
Skills keep their own animations. The local bridge command `twoswords both`
plays the first variation directly on the equipped or preview pair.

The 0.70 ActGroup entries 307 and 308 supply the primary clock and
events. We use its pat39 for a pistol or the blade strike marker
for a thrust or cut. Both arms extend on this frame. The other pistol
gets its own local muzzle effect and report. The joint movement is ours.
We sample an extended arm from each school's original attack, mirror
the left in bind space, square the shoulders and fold both elbows on
approach and recovery. Each cut rises outside its own shoulder before
turning down. A thrust drives straight through and a pistol kicks up.
We keep the feet of standing2 or standing4 for blades and attacking4
for a paired pistol primary. Starting a sword pair in attacking4 from
standing4 had slid an ankle 49 cm in the first filmed preview.

ClientChecks exercised 792 joint movements at 60 Hz with the runtime
at 7b36fc23. These cover 81 ordered pairs and 18 extra 65 cm bounds,
including both primary variants on both captains and both sets.
After wrist clearance corrections both weapon directions had forward
components of at least 0.997 at contact. Maximum measured ankle travel
within the movement was 0.1 cm and hip turn 3.9 degrees. Estimated
minimum distances in cm were 18.5 between weapons, 12.8 over ground,
18.5 to the opposite arm, 32.9 to the torso and 29.3 to a leg.
These are segment measurements, without cloth or the transition from
a previous attack. The 1.51 m long blade and 52 cm pistol are test bounds.

The local film j2_together_LOCAL.mp4 shows eight pairs from two angles
with the usual man. In all 16 takes the two tips reached their maximum
forward distance on the same recorded frame. With two pistols this
was frame 47 at 30 Hz. The two pistol reports occurred on frame 48 of
both takes, with forward components 0.999 at each muzzle. The pistol
on the left fired on frame 36 with the Duellist and frame 31 with
the Hanger. Across all sixteen takes the smallest weapon separation
was 18.9 cm from grip to tip, and the smallest knee gap 24.8 cm.
The pistol primary entered the attack from a moving guard, with up
to 3.03 cm of ankle movement including the transition. Sword pair
ankle travel was 0.11 cm in the front view. These are isolated bridge
previews. In the isolated client, six normal attacks each with two pistols
and two swords used both hands on attacks three and six. Both pistol events
landed on frame 43, matching the single shots. This checks local playback.
Server pairing rules and damage remain separate decisions.

### Mixed skills and reactions in the isolated player

Across clients cc7e485f and 3a1104b8, 54 captures on the two rigs and
both movement sets checked 18 hit reactions and 36 individual skill
activations. These use the preview command for the pair and the original
0.70 skill numbers for each hand. The right skill uses the normal actor
path. Our left skill follows the original event clock. Each take checked
both attachments, the selected clip, the number of source contacts and
the hand that produced each hit or shot. The observed contact times were
within one 30 Hz frame of the expected times. This samples the weapon
families and does not exercise every skill on every pair.

The usual falchion skill2_2 strike corresponds to skill2_3 on the newer
set. The man's usual skill5_4 has a head effect with no firing event.
The skill5_8 volleys gave five shots on the usual set and six on the
newer set, with matching flash events. No attack or shot was added to
a source skill that lacks the corresponding marker.

### One-handed axe preview on two-weapons

Client 84d41f5f with c679eb07 and 12abc8ba supplies a visual sample. All 77 axe entries remain two-handed.
The bridge substitutes Bronze Axe 4003054 or Fighter Axe 4001300 on the captain.
Use `twoswords bronze sword` or `twoswords fighter pistol` with a one-handed
falchion equipped to supply the right socket. A single argument puts the preview
axe on the left. The preview does not edit the inventory.

The first trial blended the original 0.70 set 8 directly into the other guards.
It failed the transition checks with hip rotations up to 174 degrees. The revised
sample uses the 0.70 attacking2 stance, the original set 8 extension and strike
marker for a right cut, and a paired falchion cut on the left. The forward arc,
elbow fold and weight shift are ours. The tests include the 24 cm and 12 cm
shaft ends below the Bronze and Fighter grips.

The guard now checks the entire handle. It adjusts the shoulder and elbow
while compensating at the wrist to keep the weapon aimed. In the usual male
set the closest sword pommel to leg measurement went from 4.6 to 10.3 cm
with the Bronze Axe on the left. Across eight filmed pairings the smallest
distance between weapon axes was 9.4 cm and between forearms was 18.7 cm.
These are centre lines. Axe head width and cloth can still cause clipping.
See ax2_long, ax2_axes, ax3_mixed and ax3_left in Screenshots/TwoWeapons_LOCAL/review
(each ends in _LOCAL.mp4).

ClientChecks passed 47,828 checks including 1,144 simultaneous attack trials
across both rigs and both movement sets. Left blade skills now retain the
original 0.70 clock and all source contacts in the stationary and moving
paths. The checks cover 24 source clips with contact markers.

### Axe and cutting blade follow-through

The owner identified a thrust in the preview. The earlier series above
is superseded for cutting movements. Client 0d1d1ff2 gives the paired
axe a high wind-up, elbow lead and downward or diagonal follow-through.
Client 2cc20051 turns the grip so the cutting edge leads. The arc and roll
are ours. The 0.70 clips provide the impact clock and arm proportions.
The left-hand cut uses the weapon's cut flag even when the underlying
weight shift comes from attack4_2. The simultaneous attack chooses the
stroke separately for each hand. Falchions and cutting short blades sweep,
thrusting blades retain their point-first delivery and pistols still shoot.
The one-handed axes remain visual samples only.

52,066 ClientChecks passed. The new checks measure the change in shaft
direction through contact and the alignment of the cutting edge. On the
usual male rig with Bronze right and Fighter left, the six alternating
hits at frames 24, 72, 120, 162, 212 and 252 showed drops of 71 to 128 cm
at the shaft ends from two frames before to two after. Both chopped on
frame 24 in the extra attack. The minimum separation of handle axes
was 10.1 cm alternating and 42.2 cm together. This does not measure
the full blade surfaces. The mixed retakes are described below.
See Screenshots/TwoWeapons_LOCAL/review/chop2_Axes_LOCAL.mp4.

Client 79a071ef also checks the six original right-hand falchion attacks
on each of the four rigs. The check tracks an 86 cm reference blade
relative to the moving root. As the tip first comes within 10 cm of
maximum forward reach, it measures the larger lateral and vertical
displacement over the two source-frame intervals ending there and one
frame later. This includes the downward chop before the newer sixth
attack holds low. The minimum required displacement in that plane is
60 cm. An independent read of the owner's 0.70 files gave 1.12 to
2.21 m across the 24 attacks. This checks the source swing only.
It does not establish edge orientation on every mesh.

### Carrying the axe through a cut

Client b87b873a supersedes ed4c3a87. At 0:09 in mixed05 the man's
Bronze Axe hung almost straight down. The angle between the forearm
and the wrist-to-grip line measured 90.6 degrees. Our revised cut
moves the shoulder and elbow ahead of the descending edge and rolls
the haft back across the palm in recovery. At the same instant in
the retake that angle measures 1.6 degrees. The highest value in
the axe and sword take is 35.8 degrees. These are geometric measures
of the rendered grip. The source of timing remains the 0.70 clip.

58,565 ClientChecks passed. The 1,972 additional checks cover the
generated cuts of axes, falchions and cutting short blades. At the
sampled keys the maximum bend was 43.4 degrees, and 30.8 degrees
from the second key after contact. The checks exclude the separate
blend into the original guard. In the newer woman's two-axe take
the starting guard reached 50.9 degrees on the right. Thrusting
weapons, gun grips and the original right-hand sword lunge are unchanged.

The isolated player repeated seven pairs at 30 Hz from two angles,
alternating and simultaneous. The Bronze Axe on the right dropped
57.6 cm across four frames around contact. The Fighter Axe on the
left with a pistol on the right dropped 97.8 cm. The pistol events
remained at frames 24 and 31 respectively. Local comparison in
Screenshots/TwoWeapons_LOCAL/review/wrist09_LOCAL.png and the
frame-reviewed film mixed07_Axes_LOCAL.mp4 in the same folder.

### Elbow correction after the mixed axe preview

Client ed4c3a87 supersedes 48df1c87. At 0:16 in mixed04, the usual
man's right elbow folded upward after the chop. The most extended
0.70 arm sample gave an unreliable hinge near full extension. We now
sample the hinge from a bent frame of the same attack and guide the
elbow down and outward relative to the reach. The weapon still takes
its orientation from the extended sample. This affects both arms in
simultaneous attacks, right preview axe blows and the generated left
blade and axe swings. Original single right sword attacks are unchanged.

56,593 ClientChecks passed, including 3,520 elbow direction checks.
The player repeated eight combinations in two views, alternating and
simultaneous, for 32 takes. The right elbow at the indicated frame
changed from 173 to 37 degrees from down toward the outside in the
plane perpendicular to reach. The 30 Hz capture still shows the shot
on frame 24. See Screenshots/TwoWeapons_LOCAL/review/mixed05_Axes_LOCAL.mp4
and elbow16_LOCAL.png in the same folder. The original newer female
right sword lunge still moves very quickly in the alternating series.

### Local handoff for the following update

Client 48df1c87 passed 53,073 ClientChecks with the local 0.70 files.
Use the paired attack previews below for the cutting motion. The solo
stride adjustments in sheathing.md affect free arms and gun stocks.
They leave simultaneous paired grips, alternating attacks, the third
primary swing variation and both skill clocks intact. Server eligibility,
stats and the choice of one-handed axes remain separate decisions.

### Mixed axe retakes

Client 503a6e7d recorded 28 takes at 30 Hz. Each pairing has two
views of six alternating contacts and one simultaneous attack. The
usual man used Bronze Axe with sword or pistol and Fighter Axe with
falchion or dirk. The newer woman used sword with Bronze Axe, pistol
with Fighter Axe and Fighter Axe with Bronze Axe. Minimum separation
between weapon centre lines including handles was 9.0 cm alternating
and 36.4 cm simultaneous. The width of the axe head is excluded.

In simultaneous attacks, the left pistol fired on the right chop at
frame 24 and the right pistol fired on the left chop at frame 31.
Across the four frame intervals around those contacts the axe tips
descended 87 and 132 cm respectively. With sword left and Bronze Axe
right the corresponding drops were 10 and 87 cm. The original attack
clock remains specific to the main hand.

See Screenshots/TwoWeapons_LOCAL/review/mixed04_Axes_LOCAL.mp4 for
these three simultaneous attacks from two angles. A passing guard
blocked one view of the falchion take so it was omitted from the film.

### The main question: what does a full second weapon cost?

If the second weapon simply adds all its stats, a pair beats every single weapon by far. Best one-handed sword worn twice against the best sword alone, with the formulas of the appendix, no price, and
**without** a single extra blow from the left hand [estimate, soft / hard tenth of the monsters]:

| Level | Attack, one / two swords | Damage a second | HP | For comparison: the best axe today |
|---:|---:|---:|---:|---:|
| 40 | 69 / 104 | 161 / 166 % | 116 % | 71 % |
| 60 | 136 / 216 | 168 / 173 % | 117 % | 55 % |
| 80 | 227 / 376 | 176 / 185 % | 127 % | 78 % |
| 100 | 294 / 488 | 178 / 184 % | 121 % | 77 % |
| 120 | 451 / 780 | 187 / 192 % | 107 % | 73 % |

First thoughts [proposal]; one of them, or a mix:

1. **Each weapon's attack counts in its own blows, everything else counts for both** (HP, hit, dodge, defence, item skills). The server already works out the left blow that way (`OffHandAttack`). The second weapon
   gives real stats and the damage stays near today's. The extra HP, up to a quarter, still needs a price, for example the armour share of 90 % going down further. **My recommendation as the start.**
2. **All stats add up and every blow is weakened**, to about 55 % at level 120 and 60 % at level 40. Easy to say, but the number has to move with every new weapon, and a weak second weapon would make you worse.
3. **Two-handed weapons get stronger.** To match a free pair a great sword would need 1.6 to 1.9 times its damage and an axe 2.3 to 3.1 times. One-handed weapons worn alone would be left behind, and monsters,
   duels and bots would all have to be balanced again. A smaller step makes sense together with 1: axes do the least damage of all blades already, and they cannot take a second weapon.

Whatever is chosen, `DualWieldBalanceTests` must compare each pair with the best single **and** the best two-handed weapon.

### What in today's code speaks against it

| Today | Where | What has to change |
|---|---|---|
| Only a sword or falchion (Kind 5 or 6) in the main hand, only a pistol or a short blade beside it | `ClientSession.MayPair`; the client has the same rule again in `UI/OffHand.cs` | both weapons one-handed, nothing else |
| The off hand gives no stats | `ClientSession.StatGear`, used by `WornSum`, buffs and `RecordProgress`; item skills leave the cell out by themselves (`ClientSession.ItemSkills.cs`) | see the main question |
| Six articles are for the off hand only | item mark `OffHandBlade`, set by `Generator.PairWeapons.cs`; asked for in `MainWeapon`, `MoveGear`, the Codex, tooltips and bots | take the mark away; the articles stay |
| A right-click decides the hand by the kind of weapon | `GoesToOffHand`, `MayHoldOffHandBlade` | with two equal swords the player must choose: drag onto a cell, or a second right-click |
| The numbers know two cases, "beside a pistol" and "beside a short blade" | `PairDamagePercent`, `PairBlade...`, `OffHandBlade...` in `rules.json`, four shares for sword and falchion (`OffHandBladeShare`) | no row for axes or for a pistol in the main hand; one rule for all would be better than a table of sixteen pairs |
| The pistol's attack is held to the blade's | `OffHandAttackCapPercent` | does not fit when a pistol is the main weapon |
| Special skills of both weapons | **works already**, with shares of its own for the off hand | axe skills in the left hand; Shooting's from a main-hand pistol |
| Left blows were made and checked with short blades: 0.36 to 0.55 m from grip to tip on the five measured, 0.30 to 0.75 m allowed by the model check | `offhand_blade.*.json`, `OtherSide.cs`, `LeftBlowChecks.cs`, `ItemModelCheck/Rules.cs` | a full sword is 0.6 to 1.5 m. The blow itself is 0.70's own, mirrored, so it should carry over; clearance from body, right arm and right blade, the guard, walking, running, and the place at the right hip must be checked again |
| Second weapon in the figure's left hand only in the stances of falchion and sword | `OffhandArm.Paired` (ActionSet 2 and 4) | stances for a pistol and an axe in the main hand |
| **Pistol in the main hand, blade in the left**: the pistol stance stretches the right arm out and turns the body | set 5; no left blade movement for it | movements of their own, or the pair stands and walks like a swordsman and only the shot uses the pistol's arm |
| **Two pistols** | the shot replaces a swing and reloads for 14 s | who fires when? Range 12 m for one and 6 m for the other; section 2 left this pair out because it beats the gun at its own job |
| Our own models know their hand | `"slot": "LeftHand"` in the six blades' files; other blades must be 0.6 m or longer | one model for both hands, and the length limit by article |
| Bots | `ActivitySimulator.Pairs.cs`, `Behaviours/Gear.cs`: they buy a short blade or a pistol as the second weapon and never a sword | choose by the new rule, and not all of them two weapons |
| 0.70 client | it already gets a LeftHand and a RightHand model | nothing known; look at an axe in its left hand |

### Which axes could be one-handed at all?

**Correction 2026-12-29:** this table measures 0.70's models. Many expedition axes are shown with models of our own (item-looks.json), some much longer or shorter than the 0.70 stand-in named here; the list in
the first chapter goes by what is shown.

All 77 axes were two-handed on 2026-12-28. In the hand it matters how much shaft stands out below the fist [measured on 0.70's models; levels are the skill they need]:

| Axes | Length | Below the grip | One hand? |
|---|---:|---:|---|
| Overlord Axe line (91-95) | 1.20 m | 0.08 m | **yes** |
| Panheaded Axe line (61-65) | 1.29 m | 0.12 m | **yes** |
| Fighter Axe line (81) | 1.48 m | 0.12 m | **yes**, as long as the longest one-handed swords |
| Axe (1), Pharaoh's Mace (75), Hammer of Thunder (81), Axe of Minotor (95) | 1.10-1.35 m | 0.15-0.21 m | **yes** |
| Heaven's Halberd (95) | 1.15 m | 0.20 m | by its size yes, by its name no |
| Hook Stab Axe line (71-75) | 1.51 m | 0.25 m | doubtful |
| Goto Island Boarding Axe (101), our model | 1.08 m | 0.41 m | a boarding axe should be; it is gripped in the middle and needs a new grip point |
| Storm-Coast Boarding Axe (120), our model | 1.68 m | 0.46 m | no, unless the model gets shorter |
| Shop axes from Broad Axe to Poleax (1-51), the officers' and Dragon battle-axes, Treasure Fleet Halberd, Longinus Spear | 1.77-2.49 m | 0.30-0.61 m | no |
| Bronze Axe (21) | 1.04 m | 0.24 m | **yes**, it is the shortest of all |
| Silver Axe (31), Tungsten Steel Axe (41) | 1.19, 1.30 m | 0.33, 0.46 m | short enough, but gripped far up the shaft: only with a new grip point nearer the end |
| Gold, Purple, Dark, Glazed Axe (51-81) | 1.49-1.64 m | 0.47-0.63 m | no |
| Silver and Tungsten Steel Broad Axe (31, 41) | 1.91, 2.08 m | 0.33, 0.45 m | no |

So between Axe-playing 11 and 60 only the Bronze Axe fits as it is, and the Silver and Tungsten Steel Axe with a new grip point; none of the three is an ordinary shop axe, so a few new ones would be needed there. 0.70 has a one-handed axe stance for them (set 8), which nothing uses yet; the left blow could be mirrored from it as
from the sword's.

### Saves made with this release

Checked in the code on 2026-12-28, not with a test: nothing stands in the way.

- A worn or carried short blade is saved like any other article: name, picture number, amount, wear and the crafter's bonus (`ItemStack`). No field says "off hand". The mark `OffHandBlade` is read from the
  catalogue each time, so without it OVR811 to OVR816 are ordinary one-handed weapons at the next login, under the same numbers.
- The second weapon lies in the worn cell 10 (`ViewId.OffHandSlot`). That cell must keep its number. On loading, `RehomeOffHand` leaves a permitted pair as it is and puts anything else into the bag, or into
  the warehouse when the bag is full.
- Going back from the next version to this one, the second of two ordinary swords is put into the bag the same way. A short blade in the **main** hand would stay in cell 1, but this version does not take it for a weapon:
  he would fight with bare hands until he changes it. Nothing is lost.
- Attack, price, durability, level and skill are those of the 0.70 shop weapon of the same level (OVR811 = Double-edged Sword). As main weapons they are neither a gift nor a loss, and prices and recipes can stay.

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
| Falchion | all others, 0.73-1.49 m | Silver and Tungsten Steel Long Blade, Muramasa and Multiple-tempered Falchion (2.24 m) |
| Axe | none | all; also halberds, maces, hammers and the Longinus Spear, which are axes in the data |
| Gun | every gun without the LongGun mark | every gun with it (1.21-1.47 m) |

There is no spear skill. The "Spear" quest prizes are guns, short or long by their mark [fact: `itemprops.json`].

**Doubtful cases:**

- **Giant Sword** (level 71): two-handed by name; 1.39 m long since 2026-12-27 (it wore the 0.74 m Bayonet).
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

**The left blow, as built** (2026-12-28, local). The client reads the captain's own
`mainman.ani` or `mainwoman.ani` and the matching skeleton in the selected movement set.
`World/OffhandArm.cs` alternates the two attacks for the second weapon. The main weapon
determines which guard the feet start from, including when a sword and falchion are paired.

| Second weapon | Usual set, both | Newer set, man | Newer set, woman |
|---|---|---|---|
| Cutting blade | `attack2_2`, `attack2_6` | `attack2_1`, `attack2_4` | `attack2_1`, `attack2_5` |
| Thrusting blade | `attack4_6`, `attack4_3` | `attack4_1`, `attack4_3` | `attack4_1`, `attack4_3` |
| Pistol | `attack5_1`, `attack5_3` | `attack5_1`, `attack5_3` | `attack5_1`, `attack5_3` |

`World/OtherSide.cs` keeps a supporting foot under the usual blade attacks and adapts
the other foot's step. For the newer spinning attacks the left foot stays planted and
the right steps from the guard. Both feet stay in position for a pistol shot, which
starts five animation frames before the report. The pelvis moves into the blow with
a nominal 30 degree limit. The blended pose has a 3 degree test tolerance. The waist and chest wind up and the shoulder comes forward.
The same movement serves trousers, coats and skirts. No outfit list or mesh test is needed.

Each knee bends about an axis taken from the strongest bend in that leg's source clip.
`World/LeftBlow.cs` blends in over 0.13 s and out over 0.17 s. The knee is solved again
during blending to keep the ankle on its path and preserve the foot angle. A new
right blow, a step or a fall releases the body. The blade arm takes its extension
from the mirrored clip, sweeps through the target at the strike marker and folds
at the elbow on the way back. Clearance checks sample the arm's separate blend
to and from the low guard at 60 Hz, including the fist, forearm and blade.
Blade trails follow their own hand. Pistols have no blade trail.

Stationary left skills with a strike or gunfire marker borrow a weight shift timed to
the first impact. The skill keeps its events and duration, including successive shots.
Walking and running keep control of the legs. Server combat timing is unchanged.

**Regression checks.** With the local 0.70 files, ClientChecks exercises 48 combinations
of body, movement set, second weapon, attack and main guard. It samples each blow alone,
after each of six main-hand attacks and interrupted by each of those attacks. It compares
joint motion and foot movement with original clips on the same skeleton. The tests require
at least two thirds of the original pelvic travel, knee bend and chest sweep. They also
check support-foot movement, a second step, return to the moving guard, ankle targets,
blade reach at impact and clearance between blades and from the body and ground. Garment appearance still needs a visual comparison with the same outfit
in the original right attack.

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
