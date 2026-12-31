---
id: character-stats
title: Character stats
category: Character
order: 30
related: [guide:skills, guide:professions, guide:land-combat, guide:getting-started, skill:SKILL_HAND, skill:SKILL_LEECHCRAFT]
summary: Every number on the character window - HP, SP, attack, defence, hit, dodge, load and recovery - how each is worked out and what raises it.
---

# Character stats

Open the character window with **Ctrl+C**. Every number on it comes from three things: your **skill levels**, the
**gear** you wear and the **buffs** on you. Your profession level adds HP and SP once you have chosen a profession.

![The character window (Ctrl+C)](shot:character-stats-window.png)

## The base rules

<!-- gen:character-stats-rules -->
| Rule | Value |
|---|---|
| Base max HP | 100 |
| Max HP per Bare-handed Fighting level | +10 |
| Base max SP | 100 |
| Max SP per Medicine level | +10 |
| Max SP per level of a Spirit special skill | +5 |
| Max HP / SP per profession level (once you have a profession) | +10 / +5 |
| Base attack | 2 |
| Base hit rating | 80 |
| Lowest hit chance | 5 % |
| Base load | 100 |
| Load per level of a Practice special skill | +5 |
| You can only walk above | 90 % of your load |
| HP and SP recovery | 0.1678 % of max HP and 0.1897 % of max SP a second, but at least 1 HP every 1.5 s and 1 SP every 2.5 s |
| Weapon skill levels that add no attack | 1-11, then +1.1 a level |
| Recovery while resting (sitting) | 150 % of the standing speed |
| Recovery in a fight | none while standing: it waits 8 s after your last blow dealt or taken |
| Lasting potions restore | 5 HP or SP a second, +1 per Healing level |
| Reputation lost when you fall | 3 % |
<!-- /gen -->

## HP and SP

- **Max HP = 100 + 10 x Bare-handed Fighting level + 10 x profession level + gear HP bonus**
- **Max SP = 100 + 10 x Medicine level + 5 x the levels of your Spirit special skills + 5 x profession level + gear SP bonus**

The profession part only counts once you have chosen a profession. The Spirit special skills are Logger Spirit,
Miner Spirit, Fisherman Spirit, Apothecary Spirit, Tailor Spirit, Blacksmith Spirit and Shipbuilder Spirit, one for each
gathering and crafting skill. Buffs add flat HP or SP first, then a percentage of the total.

SP pays for active special skills (see [[guide:skills|Skills]]).

## Recovery

- You recover **0.17 % of your max HP** and **0.19 % of your max SP** a second, but never less than **1 HP every 1.5 s** and **1 SP every 2.5 s** (twice the BBO rate).
- The Bare-handed special skill **Restore concentration** adds 25 % per level to HP recovery.
- **No recovery in a fight**: standing recovery stops while you fight and comes back **8 s** after the last blow you dealt
  or took (against monsters and players alike). A blow also stands you up from a rest, so drink potions in a fight.
- **Resting** (sitting down) makes both 1.5 times as fast. You cannot rest at sea.
- **Lasting potions** pour their healing in over time: 5 points a second, +1 a second per level of the Medicine special
  skill Healing. Drinking another adds to what is still left. The Alchemy special skill Effectiveness Enhancement adds
  10 % per level to every lasting potion you drink.
- **Instant potions** heal all at once.

<!-- gen:character-stats-potions -->
| Article | HP | SP | Works |
|---|---|---|---|
| [[item:NEW_004\|Rage Liquid Medicine]] | 30 |  | over time |
| [[item:NEW_005\|Defence Liquid Medicine]] | 30 |  | over time |
| [[item:NEW_006\|Speedup Liquid Medicine]] | 30 |  | over time |
| [[item:NEW_007\|Taibao Pill of Life-prolonging]] | 60 |  | over time |
| [[item:OVR1013\|Olive Soap]] |  | 60 | over time |
| [[item:OVR1112\|Coffee with Cardamom]] |  | 60 | over time |
| [[item:OVR11813\|Saffron Water]] |  | 60 | over time |
| [[item:OVR11913\|Butter Couscous]] |  | 60 | over time |
| [[item:OVR12012\|Pilgrim's Water Skin]] |  | 60 | over time |
| [[item:OVR12112\|Ginger and Coffee Husks]] |  | 60 | over time |
| [[item:OVR1213\|Mulberry Syrup]] |  | 60 | over time |
| [[item:OVR12212\|Halwa with Rose Water]] |  | 60 | over time |
| [[item:OVR12312\|Cream with Date Syrup]] |  | 60 | over time |
| [[item:OVR1313\|Tamarind Water]] |  | 60 | over time |
| [[item:OVR14313\|Crab with Lemon]] |  | 60 | over time |
| [[item:OVR14412\|Chocolate for People]] |  | 60 | over time |
| [[item:OVR14513\|Fish with Banana]] |  | 60 | over time |
| [[item:OVR1411\|Flask of Clear Water]] |  | 80 | over time |
| [[item:OVR1512\|Lemon Peel in Sugar]] |  | 85 | over time |
| [[item:OVR1611\|Pair of Cork Soles]] |  | 85 | over time |
| [[item:OVR1711\|Orange Blossom Loaf]] |  | 85 | over time |
| [[item:OVR1811\|Candied Orange]] |  | 90 | over time |
| [[item:OVR1912\|Gofio with Honey]] |  | 90 | over time |
| [[item:OVR11011\|Molasses Cake]] |  | 95 | over time |
| [[item:IDName00003649\|Low-Level Recovery Potion]] |  | 100 | over time |
| [[item:NEW_008\|Taibao Pill of Life-recovery]] | 100 |  | over time |
| [[item:IDName00003637\|Low-level Healing Potion]] | 150 |  | over time |
| [[item:OVR1014\|Honey Cake]] | 200 |  | over time |
| [[item:OVR11113\|Vintager's Cordial]] |  | 200 | over time |
| [[item:OVR1113\|Iced Sherbet]] | 200 |  | over time |
| [[item:OVR11812\|Date Bread]] | 200 |  | over time |
| [[item:OVR11912\|Fig Cake]] | 200 |  | over time |
| [[item:OVR12013\|Manna Bread]] | 200 |  | over time |
| [[item:OVR12113\|Millet Porridge with Butter]] | 200 |  | over time |
| [[item:OVR1212\|Carob Bread]] | 200 |  | over time |
| [[item:OVR12213\|Boiled Dates]] | 200 |  | over time |
| [[item:OVR12313\|Fish and Rice for Nine]] | 200 |  | over time |
| [[item:OVR1312\|Beans from the Embers]] | 200 |  | over time |
| [[item:OVR14312\|Boucan Pork]] | 200 |  | over time |
| [[item:OVR14413\|Red Almonds]] | 200 |  | over time |
<!-- /gen -->

## Attack

**Attack = 2 + attack bonus of your gear + 1.1 for every level of the fighting skill you are using above 11**

The weapon in your hand decides the skill: a sword trains and uses Sword-playing, a falchion Falchion-playing, an axe
Axe-playing, a gun Shooting, and empty hands Bare-handed Fighting. A gathering tool held as a weapon swings like an axe;
a fishing net counts as bare hands. The sword special skill Launch Stab raises attack by 20 % and 2 % more a level while it lasts.

## Defence

**Defence = (defence of your gear + half your Bare-handed level when bare-handed) x (the share your weapon allows + 1 %
per level of the Bare-handed special skill Defence Promotion)**. With a gun, the profession special skill Armor Knowledge
raises the share to 50, 75 or 100 %.

<!-- gen:character-stats-weapons -->
| Fighting with | Hit rating bonus | Armour defence that counts |
|---|---|---|
| [[skill:SKILL_HAND\|Bare-handed Fighting]] | 0 | 100 % |
| [[skill:SKILL_SWORD\|Sword-playing]] | +16 | 100 % |
| [[skill:SKILL_FALCHION\|Falchion-playing]] | 0 | 120 % |
| [[skill:SKILL_AXE\|Axe-playing]] | 0 | 80 % |
| [[skill:SKILL_SHOT\|Shooting]] | -17 | 30 % |
<!-- /gen -->

- The axe special skill Defensive Stance cancels the axe's defence penalty while it lasts and adds 2 defence per level
  above 1.
- The falchion special skill Fury Slash trades defence for faster swings and hit rating while it lasts.

## Hit and dodge

- **Hit rating (Accuracy) = 80 + level of the fighting skill you are using + weapon bonus (table above) + gear hit bonus**
- **Dodge rating (Dodging) = level of the fighting skill you are using + gear dodge bonus**

When you swing, your chance to hit is your hit rating minus the target's dodge, in %, but never below 5 % or above
100 %. See [[guide:land-combat|Land combat]] for damage.

## Load

**Load = 100 + 5 x levels of your Practice special skills + gear load bonus**

The Practice skills are Muscle Promotion (Bare-handed), Timber Felling Practice, Mining practice and Planting Practice.
Everything in your bag weighs something. Above 90 % of your load you can only walk, not run. Provisions and
everything in your ship's cabin do not count. Trade goods you find on land weigh only 0.5 each, in your bag
as in both storages. Only quest articles, drawings, recipes and the parts of monsters weigh nothing;
a piece of a treasure map weighs 0.1.

## The other rows of the window

| Row | What it shows |
|---|---|
| Level | your profession level |
| Shocking Strike | critical-hit chance: 3 % per level of Critical Stab while you use a sword, plus buffs; a critical hit does double damage |
| Critical Strike Resist | always 0 for now |
| Damage Bonus | damage buffs on you |
| Damage Reduction | while you use an axe with Block: the share of damage a block stops (50 %) |
| Parry | the chance that a blow on you does only half damage: 3 % per level of Block while you use an axe, plus parry from Swordplay and buffs (at most 50 % *(est.)*) |
| Technique | your fighting skill level + weapon hit bonus + buffs |
| Physique | Bare-handed Fighting level + buffs |
| Reaction | your dodge rating + buffs |
| Willpower | Medicine level + buffs |

Rare gear can add to these rows: critical hits and damage of ordinary blows (not of special skills or extra
blows), less damage taken, parry, and faster recovery of HP and SP outside a fight. All worn pieces together
count at most 10 % each for critical hits, damage and damage taken, 15 % for parry and 50 % for each recovery.
The weapon in your left hand gives none of these.

Technique, Physique, Reaction and Willpower are shown for information; the numbers that count in a fight are attack,
defence, hit, dodge, HP and the chances above.

## Gear

Weapons, armour and accessories (rings, pendants, badges) add attack, defence, hit, dodge, HP, SP or load as their
description says. Gear wears out as you fight: at **0 durability** a piece gives nothing until it is repaired. You
need the skill level a piece asks for to wear it.

## Starter clothes

Your character starts in simple clothes: the [[item:OVR321|European Starter Clothes]] or the
[[item:OVR322|Arabian Starter Clothes]], cut for a man or a woman. They are an ordinary article:

- Right-click them on the character window to take them off, and in your bag to put them on again. Without any clothes you stand there in your underwear.
- They give no bonuses, weigh nothing and never wear out.
- You can store them, trade them with other players or throw them away. No shop pays for them, and they cannot go up for auction. Lost yours? Any tailor sells them for 100 silver.
- A character from before this change gets them once at the next login: worn if you wear no other clothes, otherwise in your bag. If the Equipment page is full, they come as soon as a slot is free.

## Falling in battle

If a monster defeats you, you lose 3 % of your reputation. See [[guide:reputation|Reputation]].

## Quick ways to grow

| You want more | Train or get |
|---|---|
| HP | Bare-handed Fighting, profession levels, HP gear |
| SP | Medicine, the Spirit special skills, profession levels |
| Attack | your weapon skill, a better weapon |
| Defence | better armour, Defence Promotion, a falchion (more of your armour counts) |
| Hit | your weapon skill, a sword |
| Dodge | your weapon skill, dodge gear |
| Load | Muscle Promotion and the Practice skills |
| Recovery | Restore concentration, resting, potions |
