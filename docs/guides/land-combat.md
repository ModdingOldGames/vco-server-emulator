---
id: land-combat
title: Land combat
category: Combat
order: 50
related: [guide:skills, guide:character-stats, guide:pvp, guide:instances, skill:SKILL_SWORD, skill:SKILL_HAND]
summary: How fights on foot work - damage, hits and misses, weapons, two weapons at once, putting weapons away (Z), special skills, debuffs, monsters, spoils and what happens when you fall.
---

# Land combat

Fights on foot are trained with five fighting skills: [[skill:SKILL_HAND|Bare-handed Fighting]],
[[skill:SKILL_SWORD|Sword-playing]], [[skill:SKILL_FALCHION|Falchion-playing]], [[skill:SKILL_AXE|Axe-playing]] and
[[skill:SKILL_SHOT|Shooting]]. The weapon in your hand decides which skill a fight trains. There are no classes: what you
hold and how you have trained it is all there is.

## Starting a fight

- Click a monster to attack it. Your character walks into reach and keeps swinging until the monster dies, you click
  elsewhere, or it gets too far away (you give up chasing after about 60 m).
- Melee weapons stop close to the target; a gun stops at the edge of its range and shoots from there.
- The first player to hit a monster **claims** it: its name turns yellow for everyone else. Only the claim holder (and
  his team) earns EXP and spoils from it. The claim lapses 20 s after the holder's last hit.
- **Automatic counter-attack** in the Control Panel (Ctrl+Q), off at first, makes you strike back when a monster attacks you while you stand idle. It never interrupts a walk, gathering, crafting, a trade or a talk, and it leaves the city guards alone.

## Weapons

Each fighting skill swings at its own pace and counts a different share of your armour's defence. Guns reach far but
leave you thinly protected; axes are slow but hit hard enough to make up for it.

<!-- gen:combat-weapons -->
| Fighting skill | Swing every | Reach (monsters) | Reach (players) | Hit rating bonus | Armour defence counted |
|---|---|---|---|---|---|
| [[skill:SKILL_HAND\|Bare-handed Fighting]] | 1.4 s | 2.5 m | 3.5 m | 0 | 100% |
| [[skill:SKILL_SWORD\|Sword-playing]] | 1.4 s | 2.5 m | 3.5 m | +16 | 100% |
| [[skill:SKILL_FALCHION\|Falchion-playing]] | 1.4 s | 2.5 m | 3.5 m | 0 | 120% |
| [[skill:SKILL_AXE\|Axe-playing]] | 1.7 s | 2.5 m | 3.5 m | 0 | 80% |
| [[skill:SKILL_SHOT\|Shooting]] | 2.1 s | 12 m | 14 m | -17 | 30% |
<!-- /gen -->

Reach against players is a little longer than the reach against monsters, to make up for players moving. Swing times
follow the BBO live game (Bounty Bay Online, 2026 log; bare hands as the light blades), reach is a server value *(est.)*.

## Two weapons

You can hold a one-handed weapon in each hand, in any combination: sword, falchion, pistol or one-handed axe, also two
of a kind. The skill of each weapon must be at 10. This style is Reborn's own; the original game had none.

Right-click a weapon in your bag and it fills the empty hand; with both hands full it takes the place of the one in the
main hand. Drag it onto a hand's cell in the Character window to choose the hand yourself. The small button on the
off-hand cell swaps both hands, and so does dragging one weapon onto the other.

- **Both weapons give their stats.** HP, dodge, defence and the skills on them count from both. The attack and hit of a
  weapon count for its own blows.
- **The main hand sets your stance, reach and speed.** A sword, falchion or axe in the off hand strikes after every
  third blow of the main hand, once the enemy is close enough.
- **A pistol in the off hand fires by itself** once you are within 6 m of your target, in place of one swing, and is
  loaded again after 14 s. The shot can miss.
- **Two pistols** are a long-range style: the second one reaches as far as the first. It is a fragile one. You take far
  more damage than with a blade in the main hand, so keep your distance.
- **The special skills of both weapons work.** Each uses the weapon of its own kind; with two of a kind, the one in the
  main hand. Those of Shooting reach 6 m from the off hand and start the reload afresh. Block needs the axe in the main
  hand.
- **The price** is the same for every pair: blows of the main hand do 91 % of their damage to monsters, special skills
  90 % (against players 70 %), and your armour counts 85 %.
- Long guns, giant swords, long blades and most axes need both hands: put one on and the second weapon goes back to your
  bag. If the bag is full, everything stays as it was.
- Giant swords, long blades and all axes are heavy: their own blows and special skills deal 15 % more damage.
- **Training:** two weapons of different kinds share the experience of every blow and kill half and half, whichever hand
  struck. A skill more than 8 levels below the other gets at most what a monster of its own level would give it; the
  rest is lost. Two of a kind train their one skill in full.

There are six short blades too, light one-handed swords and falchions that go well with a second weapon:

- Blacksmiths sell the two simplest short blades, all six can be made with Foundry, and a few strong pirates drop one
  now and then.

What each is good for in the off hand:

- **Sword:** good for heavy blows: with Critical Stab some of them strike twice as hard. Beside a falchion it brings
  Sword Dance.
- **Falchion:** good for speed: with Lightning Slash some blows cut twice. Beside a sword it brings Fury Slash, which
  quickens both hands.
- **Axe:** good for hard blows: Thunder Hack, Defensive Stance and Rage of God work from either hand.
- **Pistol:** good for the opening: a heavy shot from up to 6 m before the blades cross, and Wounding Shot holds whoever
  runs.

## Putting your weapons away

Press **Z** to put your weapons away, and again to take them in hand. One-handed weapons hang at the hip across from
their hand, two-handed ones on your back.

- Attacking or using a fighting skill draws them at once and costs no time. Being hit does not draw them.
- After a fight they stay in hand until you press Z. The game remembers your choice when you log out.
- A gathering tool comes out for the work and goes back a few seconds later.

## Your attack, defence, hit and dodge

All four are worked out from your skill level and your gear (see [[guide:character-stats|Character stats]] for the full
list of gear bonuses):

- **Attack** = 2 + attack bonus of your gear; the fighting skill in use adds nothing up to level 11, then 1.1 a level above 11.
- **Defence** = defence of your gear x (weapon share from the table above + 1 % per level of the Defence Promotion
  special skill). Fighting bare-handed adds half your Bare-handed Fighting level before the share is applied. With a gun,
  the profession special skill Armor Knowledge raises the share to 50, 75 or 100 %.
- **Hit rating** = 80 + level of the fighting skill in use + the weapon's hit bonus + gear hit bonus.
- **Dodge rating** = level of the fighting skill in use + gear dodge bonus.
- **Max HP** = 100 + 10 x Bare-handed Fighting level + gear and profession bonuses.

Buffs add flat points first, then percentages. Gear that has worn down to 0 durability gives nothing until it is
repaired, and weapons and armour wear as you fight.

## Hit or miss

Every blow rolls once:

**Hit chance = your hit rating - the target's dodge rating, in %, never below 5 % and never above 100 %.**

So even a badly outclassed fighter lands one blow in twenty. Monsters roll the same way against your dodge.

## Damage

A blow that lands does

**Damage = Attack x Attack / (Attack + Defence + 9)**, varied at random by up to 10 % either way, and always at least 1.

Defence matters most when attack is low: a beginner with 10 attack barely scratches a target with 50 defence, while a
fighter with 400 attack loses only about an eighth of his damage to the same armour. Average damage of one ordinary blow:

<!-- gen:combat-damage -->
| Your attack | Defence 0 | Defence 10 | Defence 25 | Defence 50 | Defence 100 | Defence 200 | Defence 400 |
|---|---|---|---|---|---|---|---|
| 5 | 2 | 1 | 1 | 1 | 1 | 1 | 1 |
| 10 | 5 | 3 | 2 | 1 | 1 | 1 | 1 |
| 25 | 18 | 14 | 11 | 7 | 5 | 3 | 1 |
| 50 | 42 | 36 | 30 | 23 | 16 | 10 | 5 |
| 100 | 92 | 84 | 75 | 63 | 48 | 32 | 20 |
| 200 | 191 | 183 | 171 | 154 | 129 | 98 | 66 |
| 400 | 391 | 382 | 369 | 349 | 314 | 263 | 198 |
| 600 | 591 | 582 | 568 | 546 | 508 | 445 | 357 |
<!-- /gen -->

## Extra hits, criticals, blocks

| Effect | Who gets it | What it does |
|---|---|---|
| Critical hit | Sword fighters (Critical Stab, passive) and some buffs | 3 % chance per level; the blow does double damage |
| Second hit | Falchion (Lightning Slash) and gun (Rapid Fire), passive | 3 % chance per level of a second blow at half damage |
| Block | Axe fighters holding an axe (Block, passive) | 3 % chance per level that a blow on you does only half |
| Parry | Anyone with a parry rating (Swordplay with a sword, God Slaying, parry buffs) | the rating is the chance in % (at most 50 %) that a blow on you, from a monster or a player, does only half; the hit shows a parry flash instead of a wound |
| Counter | Falchion ultimate Soul of Sabre | for 20 s every blow you take is struck back at half its damage |
| Combo | Combo Hit (profession special skill) | for its duration each landed blow adds 3 more damage to the next; a miss resets it (Swift may keep it) |
| Morale | Morale (profession special skill) | with Morale active, SP soaks up blows: 1 SP for 2 HP |

Passive special skills work on their own once learned; the chances are server values *(est.)* scaled from the *(0.70)*
skill texts. "Half of the damage" for a parry is the *(0.70)* character window's own tooltip; reading the rating as a
chance in % and the 50 % cap are server values *(est.)*. Block and parry protect you against other players too.

## Special skills in combat

Each weapon skill has four special skills ("stunts"): an opener, a passive, a stance or burst, and an ultimate;
Bare-handed Fighting has three passives. Learn and raise them at a Skill Tutor with the skill's special-skill points (see
[[guide:skills|Skills]]). You must hold the matching weapon to use them, and a silenced character cannot use any.
Ultimates have one level and need the weapon skill at 40.

<!-- gen:combat-stunts -->
| Special skill | Skill | Use | Top level | At level 1 | At top level |
|---|---|---|---|---|---|
| [[skill:US_HAND1\|Muscle Promotion]] | Bare-handed Fighting | passive | 10 | load +5 | load +50 |
| [[skill:US_HAND2\|Defence Promotion]] | Bare-handed Fighting | passive | 10 | defence +1% | defence +10% |
| [[skill:US_HAND3\|Restore concentration]] | Bare-handed Fighting | passive | 10 | HP recovery +25% | HP recovery +250% |
| [[skill:US_SWORD1\|Stab]] | Sword-playing | 100 SP, every 30 s | 10 | one ordinary blow; the target's hit rate -2% for 20 s | one ordinary blow; the target's hit rate -20% for 20 s |
| [[skill:US_SWORD2\|Critical Stab]] | Sword-playing | passive | 10 | 3% chance that a sword blow is a Critical Stab (200% damage) | 30% chance that a sword blow is a Critical Stab (200% damage) |
| [[skill:US_SWORD3\|Launch Stab]] | Sword-playing | 100 SP, every 30 s | 10 | attack +22% for 20 s; attacks 20% slower meanwhile (with Enhanced Launch Stab: attack +18%, not slower) | attack +40% for 20 s; attacks 20% slower meanwhile (with Enhanced Launch Stab: attack +27%, not slower) |
| [[skill:US_SWORD4\|Sword Dance]] | Sword-playing | 200 SP, every 120 s | 1 | 5 blows at once, each an ordinary attack |  |
| [[skill:US_FALCHION1\|Power Slash]] | Falchion-playing | 100 SP, every 30 s | 10 | one ordinary blow; the target's defence -2% for 20 s | one ordinary blow; the target's defence -20% for 20 s |
| [[skill:US_FALCHION2\|Lightning Slash]] | Falchion-playing | passive | 10 | 3% chance of a second falchion blow at 50% damage | 30% chance of a second falchion blow at 50% damage |
| [[skill:US_FALCHION3\|Fury Slash]] | Falchion-playing | 100 SP, every 30 s | 10 | attacks 15% faster, hit rating +2, own defence -2% for 20 s | attacks 15% faster, hit rating +20, own defence -20% for 20 s |
| [[skill:US_FALCHION4\|Soul of Sabre]] | Falchion-playing | 200 SP, every 120 s | 1 | for 20 s every blow taken is struck back at 50% damage (no experience) |  |
| [[skill:US_AXE1\|Thunder Hack]] | Axe-playing | 100 SP, every 30 s | 10 | one ordinary blow; the target's dodge -2% for 20 s | one ordinary blow; the target's dodge -20% for 20 s |
| [[skill:US_AXE2\|Block]] | Axe-playing | passive | 10 | 3% chance to block a blow with an axe: it does 50% damage | 30% chance to block a blow with an axe: it does 50% damage |
| [[skill:US_AXE3\|Defensive Stance]] | Axe-playing | 100 SP, every 30 s | 10 | for 20 s the axe's defence penalty is gone; moving ends it | for 20 s the axe's defence penalty is gone and defence +18; moving ends it |
| [[skill:US_AXE4\|Rage of God]] | Axe-playing | 200 SP, every 120 s | 1 | one blow at 300% damage that ignores defence |  |
| [[skill:US_SHOT1\|Wounding Shot]] | Shooting | 100 SP, every 30 s | 10 | one ordinary shot; the target cannot move for 3 s | one ordinary shot; the target cannot move for 4.8 s |
| [[skill:US_SHOT2\|Rapid Fire]] | Shooting | passive | 10 | 3% chance of a second shot at 50% damage | 30% chance of a second shot at 50% damage |
| [[skill:US_SHOT3\|Sniping]] | Shooting | 30 SP, every 6 s | 10 | one aimed shot at 110% damage | one aimed shot at 200% damage |
| [[skill:US_SHOT4\|Kiss of Holy Gun]] | Shooting | 200 SP, every 120 s | 1 | every shot hits for 30 s (no Rapid Fire meanwhile); moving ends it |  |
<!-- /gen -->

SP costs are *(0.70)*; cooldowns are server values *(est.)*. A few notes the table cannot hold:

- **Launch Stab** raises your attack, slows your swings a little and rules out Critical Stab while it lasts. Its enhanced form keeps your speed but raises your attack less. Only your ordinary blows gain from it, not Sword Dance or Stab, and a very strong defence does not raise the gain any further.
- **Defensive Stance** ends as soon as you move, not when you strike; it also cancels the axe's defence penalty while it lasts.
- **Fury Slash** costs you defence for faster swings and extra hit rating.
- **Kiss of Holy Gun** makes every shot land for 30 s but turns off Rapid Fire unless enhanced.
- **Rage of God** strikes for triple damage and ignores defence.

## Skills in your gear

Some weapons, clothes and hats have a **skill of their own**. It does nothing until you press it. Put the piece on, and its
skill lies on your shortcut bar (F1-F12). If the bar is full, drag it there from the skills window.

- **Skills for the blow** (more attack or hit rating): press them when a hard fight begins.
- **Skills for your protection** (more defence and HP, less damage taken): press them when you are hurt.
- Each works for 30 s and costs SP. It can be used again after 60 s, the strong protective ones after 120 s. Changing the
  piece does not shorten the wait.
- Different skills add up. Of two ranks of the same skill only the higher one counts. A broken piece gives none.

From about level 60 to 95 these skills can decide a hard fight, so look at the tooltip of every new piece.

## Debuffs monsters put on you

Some monsters leave something behind when their blow lands:

<!-- gen:combat-debuffs -->
| Cast by | Debuff | Effect | Lasts | Chance |
|---|---|---|---|---|
| Venomous monsters (snakes, spiders, scorpions, toads, wasps...) | Poisoned | HP decreases by 20 points every 5 seconds for 1 minute. | 60 s | 15% of blows |
| Crabs, turtles, frogs, slimes, jellyfish, octopus | Slow down | Moving speed decreases by 5 points within 2 minutes. | 120 s | 15% of blows |
| Bosses and leaders | Ripping | HP will decrease by 500 points per 2 seconds | 15 s | 10% of blows (one of the four) |
| Bosses and leaders | wounded | Attack, defense, accuracy and hit rate will decrease by 100 | 15 s | 10% of blows (one of the four) |
| Bosses and leaders | Armor Broken | Reduces defense by 1000 | 15 s | 10% of blows (one of the four) |
| Bosses and leaders | Vertigo blow | In vertigo | 3 s | 10% of blows (one of the four) |
<!-- /gen -->

The same debuff stacks up to three times. Immunity buffs (first-aid kits and similar) refuse new debuffs, and cleansing
items remove them. Bosses of instances have stronger tricks of their own - see [[guide:instances|Instances]].

## Monsters

<!-- gen:combat-monster-rules -->
| Rule | Value |
|---|---|
| An aggressive monster attacks you within | 10 m |
| Outside the dungeons it gives up on you beyond | 14 m |
| In a dungeon it follows you until it has not caught up with you for | 30 s |
| Chase speed | 3.5 m/s |
| A monster strikes every | 2.5 s |
| A timid monster runs away below | 25% HP, 25 m away |
| Out of a fight it recovers | 10% of its HP every 6 s |
| Idle monsters wander up to | 7 m from their spot |
| Peaceful animals in the suburbs wander up to | 12 m from their spot |
| Your claim on a monster (yellow name) lasts | 20 s after your last hit |
| A corpse (and its spoils) stays | 20 s (some monsters longer) |
| Respawn is faster with more players in the area | -10% per extra player, at most -50% |
<!-- /gen -->

- **Aggressive** monsters attack anyone who comes near; the rest wait until you hit them. Several monsters prefer the
  closest player; a few switch to whoever has the least HP left.
- **Timid** monsters run away when badly hurt and come back once they have healed. Finish them fast or let them go.
- **In dungeons** a monster that has noticed you follows you round every corner, and more join in as you run past
  them. So you can gather a crowd and strike them all with one area skill - or be overrun by it. Whoever walks slowly
  and fights on the way meets only a few at a time. They give up when they have not caught up with you for a while, or
  when you leave the floor.
- Monsters respawn on their own timers, sooner when many players hunt in the same area. Most instance monsters do
  not respawn while your party's copy is open.

The first monsters you will meet live on the docks and in the suburbs of Athens:

<!-- gen:combat-beginners -->
| Monster | Where | Level | HP | Attack | Defence | Kill EXP | Silver | Attacks first |
|---|---|---|---|---|---|---|---|---|
| [[monster:200\|Crab]] | [[scene:1024002\|Athens Port]] | 0 | 20 | 3 | 0 | 196 | 20-22 | no |
| [[monster:205\|Turtle]] | [[scene:1024002\|Athens Port]] | 0 | 20 | 3 | 0 | 196 | 20-22 | no |
| [[monster:210\|Pheasant]] | [[scene:1024999\|Athens Suburb]] | 1 | 35 | 5 | 2 | 330 | 40-47 | no |
| [[monster:220\|Red Fox]] | [[scene:1024999\|Athens Suburb]] | 1 | 45 | 5 | 2 | 330 | 40-47 | no |
| [[monster:240\|Bellwether]] | [[scene:1024999\|Athens Suburb]] | 10 | 50 | 9 | 2 | 504 | 60-70 | no |
| [[monster:260\|Depressed Poet]] | [[scene:1024999\|Athens Suburb]] | 10 | 175 | 22 | 5 | 2,520 | 120-140 | yes |
| [[monster:230\|Goat]] | [[scene:1024999\|Athens Suburb]] | 10 | 40 | 9 | 2 | 504 | 60-70 | no |
| [[monster:250\|Reindeer]] | [[scene:1024999\|Athens Suburb]] | 10 | 35 | 10 | 3 | 504 | 60-70 | no |
<!-- /gen -->

## Experience and spoils

- Every landed blow gives EXP to the fighting skill in use, in proportion to the share of the monster's HP it took off;
  the killing blow pays the monster's full kill EXP instead. **Bare-handed Fighting** gets its own share (0.8 times the amount)
  of every fight, whatever weapon you hold, so your HP grows with any style.
- Your profession gets 30 % of the kill EXP (45 % with a weapon your profession is good at).
- Teammates within about 40 m get 30 % of the kill EXP and of the profession share.
- **Far below your level** monsters teach you less *(est.)*: from weapon skill 30 on, a monster more than 8 levels below the
  skill of the weapon in your hand gives 5 points less for each further level: 90 % of its EXP at 10 levels, 65 % at 15,
  40 % at 20, never under 10 %. In a team each counts with their own weapon. Silver, spoils, quest kills, bounty targets
  and fights on deck pay in full.
- The monster's silver goes straight into the purse of whoever gets its spoils.

When a monster dies its corpse stays for about 20 s, and the **spoils** window (up to 18 slots) opens as soon as you
stand within a few metres of it; after a kill from afar the game walks you over (steer away and the window opens at
once). Only the credited player (or the teammate the team's loot rule names) gets the spoils. Anything left vanishes
with the corpse or when you leave the area. If the corpse goes while you are still on your way to it, its spoils stay in
the window until you take them or leave the area. What your bag has no room for waits there too: make room and the
window comes back; with all slots taken, the oldest gives way to new spoils. Treasure map pieces that would go to a bot
go to the team's captain instead, whatever the loot rule, as long as he is in the same area.

![Silver, loot and Vocation EXP after a kill](shot:land-combat-spoils.png)

## Resting and recovery

- You recover 0.17 % of your max HP and 0.19 % of your max SP a second, but never less than 1 HP every 1.5 seconds and 1 SP every 2.5 seconds. The Restore concentration special skill raises HP recovery
  by a quarter per level.
- Standing recovery stops in a fight and comes back 8 s after the last blow you dealt or took.
- Click the **Rest** icon in the Command window to sit down: you recover one and a half times as fast. Rest only works on land.
- Potions and food heal at once or over time (see [[guide:crafting|Crafting]] for cooking and medicine).

## Falling in battle

When a monster knocks you out you fall where you stand and lose 3 % of your reputation. You do not lose EXP, silver,
items or cargo.

- A teammate within 25 m who knows **Revival** can raise you with 20 % of your HP within 20 seconds.
- Otherwise click **Teleport Back** beside the minimap: you wake with full HP in the last port you visited.
- After a fight with another player you cannot be revived; return to your homeland instead (see [[guide:pvp|PvP]]).

## Prison

Prison is not a combat penalty: you only go there for attacking or killing other players, or for crossing a nation you
are at war with. The term counts only time you are online. See [[guide:pvp|PvP]].

## Tips

- Train against monsters whose dodge you can beat; against a far stronger one only one blow in twenty lands.
- Fight with a weapon, but keep an eye on Bare-handed Fighting: it is your HP.
- With a gun, get into the habit of stepping back after nearly every shot. The enemy has to come after you and strikes less
  often. If you stand still, every blow meets a third of your armour.
- Some enemies carry a gun and shoot after you when you step back. A shot costs less than a blow, but drink in time or bring a
  companion.
- Repair before a long hunt; broken gear counts for nothing.
- Carry a cure for poison when you hunt snakes, spiders or scorpions.
