---
id: sea-combat
title: Sea combat
category: Sea
order: 80
related: [guide:ship-stats, guide:sailing, guide:instances, guide:pvp, guide:treasure-maps, skill:SKILL_SEABATTLE]
summary: Cannons, ammunition, firing arcs, stances, ramming, boarding, sinking, spoils and Sea Battle EXP.
---

# Sea combat

Every fight at sea is a broadside fight. You sail into range, turn your side to the enemy and fire whichever battery
bears. Battles happen in offshore waters, sea battlefields and open-sea battles. On the world map you only chase:
when you meet the ship you chase, the battle is fought on the open sea, in waters of its own with only the ships
involved.

Fighting at sea trains [[skill:SKILL_SEABATTLE|Sea Battle]]. Cannon Fight is the Sea Battle stunt that improves your
aim.

![Firing a broadside at a pirate ship on the high seas](shot:sea-combat-broadside.png)

## Cannons

Your ship carries her guns in gun ports, half on the larboard (left) side and half on the starboard (right) side. A
new captain starts with 2 cannons a side and 100 Cannon Balls. Each side fires as one battery, with as many balls as it
has cannons, as long as the balls last.

Cannons are fitted and taken off **in port only**. A cannon of grade N needs:
- Cannon Fight level N (grade 1 is always allowed);
- a ship of level N (grade 1 also fits the starter ship).

Each side carries one type of gun. When the shipyard fits a new type, it takes the old guns off first; to fit guns
yourself, empty that side first.

The shipyard sells one cannon: the grade-1 [[item:IDName00000579|Cannon]].

<!-- gen:sea-cannons shop -->
| Cannon | Grade | Attack | Range | Arc | Reload (s) | Price | Shipyards |
|---|---|---|---|---|---|---|---|
| [[item:IDName00000579\|Cannon]] | 1 | 10 | 150 | 90 | 5 | 50 | every shipyard |
| [[item:IDName00000585\|Light Howitzer]] | 2 | 11 | 195 | 60 | 5 | 400 | Athens |
| [[item:IDName00000600\|Light Quick Firer]] | 2 | 8 | 150 | 90 | 3 | 400 | Athens |
| [[item:IDName00000589\|Medium Howitzer]] | 3 | 12 | 195 | 60 | 5 | 1,500 | Algiers |
| [[item:IDName00000592\|Medium Cannon]] | 3 | 12 | 150 | 90 | 5 | 1,500 | Algiers |
| [[item:IDName00000601\|Medium Quick Firer]] | 3 | 6 | 150 | 90 | 2 | 1,500 | Algiers |
| [[item:IDName00000618\|Medium Buckshot Cannon]] | 3 | 12 | 150 | 160 | 5 | 1,500 | Algiers |
| [[item:IDName00000586\|Heavy Buckshot Cannon]] | 4 | 13 | 150 | 160 | 5 | 3,500 | Algiers |
| [[item:IDName00000593\|Heavy Howitzer]] | 4 | 13 | 195 | 60 | 5 | 3,500 | Algiers |
| [[item:IDName00000596\|Heavy Cannon]] | 4 | 13 | 150 | 90 | 5 | 3,500 | Algiers |
| [[item:IDName00000613\|Heavy Quick Firer]] | 4 | 10 | 150 | 90 | 3 | 3,500 | Algiers |
| [[item:IDName00000590\|Thunder Buckshot Cannon]] | 5 | 14 | 150 | 160 | 5 | 6,800 | Seville |
| [[item:IDName00000597\|Thunder Howitzer]] | 5 | 14 | 195 | 60 | 5 | 6,800 | Seville |
| [[item:IDName00000602\|Thunder Cannon]] | 5 | 14 | 150 | 90 | 5 | 6,800 | Seville |
| [[item:IDName00000616\|Thunder Quick Firer]] | 5 | 7 | 150 | 90 | 2 | 6,800 | Seville |
| [[item:IDName00000594\|Lightning Buckshot Cannon]] | 6 | 15 | 150 | 160 | 5 | 12,000 | Seville |
| [[item:IDName00000603\|Lightning Howitzer]] | 6 | 15 | 195 | 60 | 5 | 12,000 | Seville |
| [[item:IDName00000605\|Lightning Cannon]] | 6 | 15 | 150 | 90 | 5 | 12,000 | Seville |
| [[item:IDName00000619\|Lightning Quick Firer]] | 6 | 11 | 150 | 90 | 3 | 12,000 | Seville |
| [[item:IDName00000587\|Victory Quick Firer]] | 7 | 8 | 150 | 90 | 2 | 18,000 | Seville, Tortue |
| [[item:IDName00000598\|Victory Buckshot Cannon]] | 7 | 16 | 150 | 160 | 5 | 18,000 | Seville |
| [[item:IDName00000606\|Victory Howitzer]] | 7 | 16 | 195 | 60 | 5 | 18,000 | Seville, Tortue |
| [[item:IDName00000608\|Victory Cannon]] | 7 | 16 | 150 | 90 | 5 | 18,000 | Seville, Hamburg |
| [[item:IDName00000611\|Hurricane Cannon]] | 8 | 17 | 150 | 90 | 5 | 25,000 | Hamburg |
| [[item:IDName00000614\|Annihilator Cannon]] | 9 | 18 | 150 | 90 | 5 | 35,000 | Muscat |
| [[item:IDName00000617\|Dictator Cannon]] | 10 | 19 | 150 | 90 | 5 | 45,000 | Zhigu, Cruz, San Francisco |
<!-- /gen -->

Better guns are forged with Foundry, a new grade every ten levels (level 1, 11, 21 ... 91). There are three lines:

- **Long guns** (the "Cannon" line): the longest reach, a narrow 45° arc and a slow 9 s reload.
- **Buckshot guns**: a wide 160° arc and a 6 s reload.
- **Dartling guns**: a short reach (175 at every grade) and light shot, but they reload in 3 s.

<!-- gen:sea-cannons forged -->
| Cannon | Grade | Attack | Range | Arc | Reload (s) | Price |
|---|---|---|---|---|---|---|
| [[item:IDName_XZB003001\|Forging Cannon]] | 1 | 11 | 225 | 45 | 9 | 200 |
| [[item:IDName_XZB003002\|Light Cannon]] | 2 | 12 | 250 | 45 | 9 | 1,000 |
| [[item:IDName_XZB003003\|Medium Cannon]] | 3 | 13 | 275 | 45 | 9 | 5,000 |
| [[item:IDName_XZB003004\|Heavy Cannon]] | 4 | 14 | 300 | 45 | 9 | 10,000 |
| [[item:IDName_XZB003005\|Thunder Cannon]] | 5 | 15 | 325 | 45 | 9 | 50,000 |
| [[item:IDName_XZB003006\|Lightning Cannon]] | 6 | 16 | 350 | 45 | 9 | 88,000 |
| [[item:IDName_XZB003007\|Victory Cannon]] | 7 | 17 | 375 | 45 | 9 | 132,000 |
| [[item:IDName_XZB003008\|Hurricane Cannon]] | 8 | 18 | 400 | 45 | 9 | 184,000 |
| [[item:IDName_XZB003009\|Annihilator Cannon]] | 9 | 19 | 425 | 45 | 9 | 257,000 |
| [[item:IDName_XZB003010\|Dictator Cannon]] | 10 | 21 | 450 | 45 | 9 | 331,000 |
| [[item:IDName_XZB003011\|Forging Buckshot Cannon]] | 1 | 11 | 175 | 160 | 6 | 200 |
| [[item:IDName_XZB003012\|Light Buckshot Cannon]] | 2 | 12 | 185 | 160 | 6 | 1,000 |
| [[item:IDName_XZB003013\|Medium Buckshot Cannon]] | 3 | 13 | 195 | 160 | 6 | 5,000 |
| [[item:IDName_XZB003014\|Heavy Buckshot Cannon]] | 4 | 14 | 205 | 160 | 6 | 10,000 |
| [[item:IDName_XZB003015\|Thunder Buckshot Cannon]] | 5 | 15 | 215 | 160 | 6 | 50,000 |
| [[item:IDName_XZB003016\|Lightning Buckshot Cannon]] | 6 | 16 | 225 | 160 | 6 | 88,000 |
| [[item:IDName_XZB003017\|Victory Buckshot Cannon]] | 7 | 17 | 235 | 160 | 6 | 132,000 |
| [[item:IDName_XZB003018\|Hurricane Buckshot Cannon]] | 8 | 18 | 245 | 160 | 6 | 184,000 |
| [[item:IDName_XZB003019\|Annihilator Buckshot Cannon]] | 9 | 19 | 255 | 160 | 6 | 257,000 |
| [[item:IDName_XZB003020\|Dictator Buckshot Cannon]] | 10 | 21 | 265 | 160 | 6 | 331,000 |
| [[item:IDName_XZB003021\|Forging Dartling Cannon]] | 1 | 5 | 175 | 90 | 3 | 200 |
| [[item:IDName_XZB003022\|Light Dartling Cannon]] | 2 | 6 | 175 | 90 | 3 | 1,000 |
| [[item:IDName_XZB003023\|Medium Dartling Cannon]] | 3 | 7 | 175 | 90 | 3 | 5,000 |
| [[item:IDName_XZB003024\|Heavy Dartling Cannon]] | 4 | 8 | 175 | 90 | 3 | 10,000 |
| [[item:IDName_XZB003025\|Thunder Dartling Cannon]] | 5 | 9 | 175 | 90 | 3 | 50,000 |
| [[item:IDName_XZB003026\|Lightning Dartling Cannon]] | 6 | 10 | 175 | 90 | 3 | 88,000 |
| [[item:IDName_XZB003027\|Victory Dartling Cannon]] | 7 | 11 | 175 | 90 | 3 | 132,000 |
| [[item:IDName_XZB003028\|Hurricane Dartling Cannon]] | 8 | 12 | 175 | 90 | 3 | 184,000 |
| [[item:IDName_XZB003029\|Annihilator Dartling Cannon]] | 9 | 13 | 175 | 90 | 3 | 257,000 |
| [[item:IDName_XZB003030\|Dictator Dartling Cannon]] | 10 | 15 | 175 | 90 | 3 | 331,000 |
<!-- /gen -->

Sea bosses carry heavy guns of their own, and you may find them among a boss's spoils:

<!-- gen:sea-cannons boss -->
| Cannon | Grade | Attack | Range | Arc | Reload (s) | Price |
|---|---|---|---|---|---|---|
| BOSS Class One Cannons | 5 | 16 | 195 | 90 | 4 | 50,000 |
| BOSS Class Two Cannons | 7 | 19 | 195 | 90 | 4 | 132,000 |
| BOSS Class Three Cannons | 9 | 22 | 210 | 90 | 4 | 257,000 |
<!-- /gen -->

Ship guns do not wear out.

## Ammunition

Balls are bought at the shipyard in lots of 10. The table gives the price of one ball. Each ball multiplies the
volley's power against hull, sails and crew. Special balls can also cause a sea **accident** on the enemy: the base
chance is 10% per hitting volley, raised by that ball's route Knowledge passive. An accident lasts 10 s and stacks up to
5 times. The accidents are:

- Leak: the hull keeps losing durability.
- Ignite: hull, sails and crew burn.
- Chaos: sailors are killed and wounded.
- Smoke: the cannon hit rating drops.
- Damage Square Sail: the ship loses sail power.
- Damage Rudder: the ship turns more slowly.

<!-- gen:sea-ammunition -->
| Ammunition | Hull x | Sails x | Crew x | Accidents | Price per ball | Sold in lots of |
|---|---|---|---|---|---|---|
| [[item:IDName00000333\|Cannon Balls]] | 1.4 | 1.4 | 0.03 | - | 3 | 10 |
| [[item:IDName00000334\|Armor Piercing Ball]] | 2.1 | 0.7 | 0.01 | Leak, Smoke | 10 | 10 |
| [[item:IDName00000335\|Canister Ball]] | 0.7 | 0.7 | 0.06 | Ignite | 10 | 10 |
| [[item:IDName00000336\|Chain Canister Ball]] | 0.7 | 2.1 | 0.01 | Damage Square Sail, Damage Rudder | 10 | 10 |
| [[item:IDName00000337\|Quality Armor Piercing Ball]] | 2.8 | 0.4 | 0.01 | Leak, Smoke | 20 | 10 |
| [[item:IDName00000338\|Quality Canister Ball]] | 0.4 | 0.4 | 0.1 | Ignite, Chaos | 20 | 10 |
| [[item:IDName00000339\|Quality Chain Canister Ball]] | 0.4 | 2.8 | 0.01 | Damage Square Sail, Damage Rudder | 20 | 10 |
<!-- /gen -->

Rules of thumb:
- Armor Piercing breaks hulls.
- Chain shot strips sails, which slows the enemy.
- Canister cuts down the crew, which silences the enemy's guns and wins boarding fights.

## Range, arcs and firing

- **Range:** the target must be within the gun's range. Land between you and the target blocks the shot: "Land is in
  the way of your guns".
- **Arc:** a battery bears only when the target is within half the gun's arc of that side's beam, plus 3°. If you order
  a shot outside the arc, your ship steers to bring the guns to bear, unless you have taken the helm yourself.
- **Reload:** each side reloads on its own clock. Reload time = the gun's reload x (100% + reload bonuses), and never
  less than 25% of the gun's own reload.
- **Crew:** the guns need hands. With no healthy sailors aboard, your guns fall silent.

**Auto fire** is the cannon toggle on the sea shortcut bar (F11 by default). While it is on, each battery fires on its own
whenever it is loaded and an enemy is in its arc and range. It fires at:
- your current target first;
- then ships that are hunting you;
- then the nearest enemy.

Auto fire never starts a fight with a merchant or a nation's ships, not even when that nation is your enemy. It returns their fire once they have attacked you, and it goes on firing at a ship you attacked yourself. Drifters and other captains' encounters are left alone.

## Hitting and damage

Hit chance against NPC ships:

- Accuracy = 60 + 3 x Cannon Fight level, plus bonuses, minus 15 under Pursuit (at most 250).
- Hit % = accuracy - the target's dodge, kept between 0 and 100. NPC ships do not dodge.

Every cannon of the volley rolls to hit. For the balls that hit:

- Power = hits x cannon attack.
- Hull damage = power x the ball's hull factor - the target's hull armour, but at least 1 per hit.
- Sail damage = power x the ball's sail factor - the target's sail armour, but at least 1 per hit.
- Sailors hit = power x the ball's crew factor. A fraction is a chance at one more sailor.

Example: 2 grade-1 Cannons with Cannon Balls, both hit. Power is 20, so the volley does 28 hull and 28 sail damage, and
has a 60% chance to wound a sailor.

Sailors who are hit are **wounded**, not killed. See "Crew losses and medicine" below.

## Stances

Three Voyage stunts change how your ship fights. Each costs 100 SP and has a 120 s cooldown. Guard and Pursuit work
only in battle waters; Full Speed also works on the world map.

| Stance | Lasts | Effect |
|---|---|---|
| **Guard** | 30 + 5 x level s | Your damage x1.2, hull damage you take x0.8. Your sails are set to the lowest setting. |
| **Pursuit** | 10 + 2 x level s | Needs a target. Your ship chases it at speed x1.25. Hit -15, and you take x1.2 hull damage. |
| **Full Speed** | 10 + 2 x level s | Speed x1.5. Only while sail durability is below 60%. Firing a gun cancels it. |

## Ramming and boarding

Both are Sea Battle stunts. Each costs 100 SP, has a 20 s cooldown, and works only in battle waters (offshore,
battlefields, open-sea battles), not on the world map.

**Ramming** needs:
- a ram fitted to the ship;
- the Ramming level at least the ram's level.

The target must be within 500 units. Your ship steers for it at her usual speed for up to 60 s. She turns no faster than usual, so point the bow at the enemy first. After 3 s a click on the sea breaks the charge off; a press of Left or Right does so at once.
- Damage = your speed x your ship's largest hull / 75, a little more with a better ram, and 10% more for every Ramming level after the first. At most 13.3 of speed count, so a big ship hits hardest. One ram never takes more than half of a captain's whole hull.
- Only the hull is hurt: no sails, no sailors.
- Your own ship takes no harm.
- The ram wears with each blow.

**Grappling** (boarding) needs:
- a grappling hook fitted;
- the Grappling level at least the hook's level;
- healthy sailors;
- the target within 25 units;
- a successful roll.

A refused throw (no hook, a hook above your Grappling level, too little SP, out of range, no healthy sailors) costs
nothing. A resisted throw spends the SP and the cooldown, and you are told the hooks missed.

When the hooks hold against a pirate ship, the ships are hauled alongside and you fight on her deck:
- You go aboard as yourself, with your own level, gear and skills. Up to 5 of your sailors go with you. Each stands for
  a fifth of your healthy crew, so a bigger crew hits harder and lasts longer. Wounded sailors stay behind.
- The enemy captain and up to 5 of his sailors stand against you.
- Order your sailors with the three buttons at the top of the screen: **Attack the sailors**, **Attack the Wheel** or
  **Attack the grappling hooks**. The enemy's steering wheel has as many points as her hull; smash it and she drifts
  helpless with her hull nearly gone, unable to get away from your guns. What is left of your own wheel is your hull. With no enemy sailors left, sailors told to attack the sailors turn on their captain.
- Sea Battle, your own fighting level, Raid and Tough Defense make your sailors stronger.
- Your ships are held while you fight: no guns fire on them.
- Your sailors on deck are on your side. The mouse shows the plain arrow over them, and a click selects them: you see
  their health and buffs, and you cannot hit them. Your healing skills work on them as on a teammate: First Aid, Quick
  Heal and Purify on the one you select, Group Healing and Shield on those within 5 m of you, and Basic dressing with
  a medicine cabinet (Armed Businessmen only). You cannot heal or buff the enemy's sailors. Buffs on sailors end with
  the fight.
- On the right of the screen, portraits show both crews with their health: **Your crew** (you and your sailors) at the
  top, **Enemy** (their captain and his sailors) below. A fallen sailor stays greyed out in his place. Click one of your
  own portraits to choose him for a heal or buff (your own portrait: yourself). Click an enemy portrait to attack him, as
  if you clicked him on the deck. The portraits go away when the fight ends.

The fight ends in one of these ways:
- **Their captain is defeated.** Her spoils, Sea Battle EXP and reputation are yours, as when she sinks. Quests that
  ask you to defeat a ship captain count him, and quests that ask you to board and take a ship count her.
- **You are defeated.** The boarding is lost, and that counts as your ship sunk: her durability drops to 1, you lose
  reputation as in a sinking, and you are taken back to your last port (not back to sea). Have her repaired before you
  sail again.
- **Her steering wheel is smashed.** She drifts helpless and cannot get away. Nobody wins the ship, but a quest that asks
  you to board and take her counts her as taken.
- A task that asks you to board a ship counts her only when you win on her deck. Its line in the tracker begins with **Board**, and the journal says what you still lack: the stunt Grappling, a hook, or healthy sailors. A ship of that name you sink instead doesn't count.
- **All hooks are cut.** The ships drift apart and the sea fight goes on.

Otherwise, afterwards you are back aboard your ship, where you were. Sailors who fell on deck come home wounded, or a quarter of
them dead. A sailor still standing but hurt brings part of his men home wounded, by the health he lost, so healing your
sailors on deck saves crew. A deck fight takes from half a minute to a minute and a half. If you log out or are disconnected on the
deck, you wake up in your last port.
- Each boarding wears the hook by 65.

Grappling another player's ship is still settled at once, in up to 5 boarding rounds: boarding power 100 + 5 x Sea
Battle level + 10 x Grappling level on each side.
- Each boarding wears the hook by 65.

Rams, hooks and throwers are fitted in port. A ram needs the Ramming stunt at its own level, a hook or thrower the Grappling stunt. The hook slot holds **a grappling hook or a thrower**, never both: the Greek Fire Thrower, Smoke Thrower, Mechanical Hook or Tracer Thrower. A thrower throws its load instead of grappling, so without a hook you cannot board.

Two Ship-building stunts repair your ship during a fight:
- **Battle Repairing:** offshore only, 300 s cooldown. It mends 0.5% x level of hull and sails every 2 s for 20 s.
- **Urgent Repair:** during a boarding fight, 900 s cooldown. It mends 5% of the hull a second for 10 s, plus 0.5% a
  second for each level above 1.

## Mines

Captains of merchant ships can lay mines in offshore waters. There are five kinds: Time, Mechanical, Sticky,
Half-submerge and Cross Wave mines, each at levels 1-10.

- A mine of level N needs a merchant ship of level N or higher. The starter ship may lay level-1 mines.
- Fit mines in port into one of the three auxiliary slots of the ship window (the round shields), or keep them in the bag.
- At sea, press the Lay mine action (F10 on the sea bar; it shows how many mines are left), right-click the mine
  cell, or use a mine from the bag. Pressing Lay mine again cancels. The cursor becomes the mine and a green disc shows
  where it will go. The disc only appears within 100 units of your ship. Left-click to lay the mine there; right-click
  to cancel.
- Each mine laid uses one charge. A mine arms after 2 s, and you can lay one mine every 5 s.
- Time and Cross Wave mines go off when their fuse runs out (Time: 20 s). Mechanical and Half-submerge mines wait up to
  180 s and go off when an enemy ship comes within half their blast radius. The blast then hits every ship within the
  full radius. A Half-submerge mine is hidden from other captains until they come close. A Sticky mine fastens to the
  nearest enemy ship.
- Mines cannot be laid where land lies between your ship and the spot.

Mines are sold on the shipyard's item tab.

## Pirates and NPC ships

Pirates come in thirteen ranks, from Peg Leg up to Nightmare. Each rank is one of three kinds:
- **Smuggling** ships are weaker (80% hull, 75% guns) but carry cargo and 130% silver.
- **Raiding** ships are light (78% hull) and fast (115% speed), and try to board you.
- **Armed** ships are tough (130% hull, 125% guns, 150% armour) and ram.

**Elite** ships have twice the hull, x1.5 guns, and give three times the silver and EXP. **Bosses** have five times the
hull and x2.5 crew, and give ten times the silver and EXP.

Pirate hulls and sails follow what Bounty Bay Online's pirates show *(BBO)*: light hulls, sails about a third stronger
than the hull. Fights are short, so the **EXP %** column pays a fight less than when the hulls were heavier (about half at
ranks 2-6): a minute of fighting pays about what it did *(est.)*.

<!-- gen:sea-pirate-ranks -->
| Rank | Pirate | Level | Hull | Sails | Sailors | Cannons | Hit % | Armour | Speed | Silver | Reputation | EXP % |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Peg Leg Ship Captain | 8 | 310 | 480 | 26 | 2 | 50 | 0 | 9 | 150 | 10 | 95 |
| 2 | Iron Hand Ship Captain | 15 | 500 | 830 | 32 | 5 | 57 | 4 | 9.5 | 450 | 20 | 70 |
| 3 | Steel Tooth Ship Captain | 25 | 770 | 1,300 | 44 | 10 | 59 | 8 | 10 | 870 | 30 | 65 |
| 4 | Golden Eye Ship Captain | 35 | 1,230 | 2,080 | 56 | 14 | 61 | 12 | 10.5 | 1,380 | 40 | 65 |
| 5 | Jackal Ship Captain | 45 | 1,730 | 3,030 | 76 | 18 | 63 | 16 | 11 | 1,970 | 50 | 70 |
| 6 | Falcon Ship Captain | 55 | 2,650 | 4,580 | 92 | 22 | 65 | 20 | 11.5 | 2,640 | 60 | 70 |
| 7 | Tiger Ship Captain | 65 | 4,350 | 7,530 | 116 | 27 | 67 | 24 | 12 | 3,370 | 70 | 75 |
| 8 | Skeleton Ship Captain | 75 | 5,450 | 9,440 | 136 | 31 | 69 | 28 | 12.5 | 4,180 | 80 | 80 |
| 9 | Devil Ship Captain | 85 | 6,710 | 11,630 | 160 | 34 | 71 | 32 | 13 | 5,050 | 90 | 90 |
| 10 | Hades Ship Captain | 95 | 8,210 | 14,220 | 192 | 39 | 73 | 36 | 13.5 | 5,970 | 100 | 95 |
| 11 | Scorpion Ship Captain | 100 | 10,130 | 17,550 | 264 | 43 | 75 | 40 | 14 | 6,960 | 110 | 100 |
| 12 | Terror Ship Captain | 110 | 11,650 | 20,180 | 304 | 50 | 77 | 44 | 14.5 | 7,990 | 120 | 100 |
| 13 | Nightmare Ship Captain | 120 | 13,400 | 23,220 | 349 | 57 | 79 | 48 | 15 | 9,090 | 130 | 100 |
<!-- /gen -->

How pirate ships behave:
- They notice you within 70 + 6 x rank units.
- They flee at 20% hull (bosses and Peg Leg pirates never do).
- A raider boards you when it has at least 130% of your healthy crew, after 45 s of fighting or once your hull is
  below half. You then fight its boarders on your own deck, as above.

**Telling ships apart.** The hull, the sails and the flag show who is coming, and roughly how strong:
- Pirates fly a skull. Corsairs of the Mediterranean, the Black Sea and the Gulf of Aden fly a white sabre.
- Corsairs sail galiots, then xebecs, then great Ottoman ships. In the north it is cogs and fluyts, in the Caribbean sloops and brigantines.
- In East Asian waters the small ones are rowed raiders of the wokou, the great ones war junks.
- Off the Cape of Good Hope strong captains sail ghost ships.
- Ships of a nation fly its flag. Bounty captains have a sail and a flag of their own.

**Random encounters.** While you sail, pirates may show up.
- The chance is 2.5% per 100 units sailed, times the danger of the waters (40% on the open sea).
- If you carry no trade goods, the chance drops to a fifth.
- After an encounter there is a 120 s quiet spell before the next one.
- Only Raiding ships attack, and always one at a time. Smugglers leave you alone.
- With cargo aboard, their rank follows the level of your goods. Without cargo, it follows your Sea Battle level.
- Their rank is never higher than your ship's level. A starter ship meets rank 1 only.

When they hail you, you may **pay them off** within 20 s:
- Bribe = 25 x their level.
- Negotiation takes 5% off per level, up to 50%.

Pirates 20 or more levels below your Sea Battle level turn away instead. To escape, put 320 units between you and them.
Encounter ships you leave untouched sail off after 300 s.

Wanted pirate captains meet the navy instead.

**Ships for your tasks.** Some tasks ask for a pirate that would not attack you, such as a smuggler or a rank above your ship's level. While such a task is open, you may sight that ship in its own waters, with or without cargo. It keeps its distance and demands nothing. Give chase to fight it, or let it sail on. If you do not answer, it sails on. It bears the name your task asks for, but it is never stronger than a pirate of your ship's level, and its experience and loot are those of that level.

**Sea battlefields** are pirate strongholds marked on the world map. Their entrances lead to waters of different pirate
ranks:
- 8 ships per entrance, which come back 90-180 s after they sink;
- an Armed flagship in the hardest waters.

You can leave a battlefield after 10 s without being attacked.

<!-- gen:sea-battlefields -->
| Battlefield | Pirates | Entrance ranks | Flagship |
|---|---|---|---|
| Crete Battlefield | Crete Pirates | 1, 2, 5 | Crete Pirate Flagship (rank 4) |
| Corsica Battlefield | Corsica Pirates | 1, 2, 3 | Corsica Pirate Flagship (rank 4) |
| Gibraltar Battlefield | Gibraltar Pirates | 3, 4, 5, 6 | Gibraltar Pirate Flagship (rank 6) |
| North Sea Battlefield | North Sea Pirates | 4, 5, 6 | The North Sea Pirate Flagship (rank 7) |
| Cape of Good Hope Battlefield | Cape of Good Hope Pirates | 6, 7 | Cape of Good Hope Pirate Flagship (rank 8) |
| Aden Bay Battlefield | Aden Pirates | 5, 6 | The Gulf of Aden Pirate Flagship (rank 7) |
| South China Sea Battlefield | South Seas Pirates | 6, 7 | The South Sea Pirate Flagship (rank 8) |
| Ryukyu Battlefield | Ryukyu Pirates | 8, 9 | The Ryukyu Islands Pirate Flagship (rank 9) |
| Black Sea Battlefield | Black Sea Pirates | 9, 10 | The Black Sea Pirate Flagship (rank 10) |
| Baltic Sea Battlefield | Baltic Sea Pirates | 9, 10 | Baltic Sea Pirate Flagship (rank 10) |
<!-- /gen -->

Sea instances (pirate waters with fleets, elites and a boss) are covered in [[guide:instances|Instances]].

**Sea traffic.** Trade ships, convoys, patrols and frigates of the nations sail the seas. Attacking one has a cost:
- it lowers your amity with that nation;
- firing on a city fleet ship makes you a pink-named attacker;
- sinking a city fleet ship raises your notoriety further.

The guards of a nation you made an enemy of arrest you in its ports. See [[guide:pvp|PvP]] and
[[guide:reputation|Reputation]].

If she attacks you first, you may defend yourself and even sink her at no cost: no lost amity, no notoriety, no
prison. Her first volley, ram or boarding counts, even if it misses. If you began the fight, or fired first on another
ship of her nation in the same battle, you pay the full cost.

There are **no sea monsters** in the game yet. Strong pirates (rank 6 and up) sometimes hit you with Billow or Cyclone
attacks: for a minute your hull or sails lose 100 points every 30 s (500 from rank 8, 2,000 from rank 11).

## Sinking an enemy and spoils

A ship whose hull reaches 0 sinks. Her spoils go straight into your bag, or into your hold for trade goods:

- **Silver** and **reputation** of her rank (more for smugglers, elites and bosses).
- **Sea Battle EXP** = her hull x 50% x her rank's EXP % (table above), times 3 for an elite or 10 for a boss. Party
  members get 30% of it.
- Elites and bosses: valuables, drawings, cloth (elites) and sometimes boss cannons.
- A **drawing** (a recipe for a weapon, uniform or figurehead) now and then.
- From smugglers, **1-3 trade goods** of their rank level.
- From other pirates, a 30% chance of **1-2 cloth** of their rank level (Level 1 Cloth up to Level 10 Cloth).
- **Pirates** also leave round shot, which goes straight into your magazine. Now and then you find other shot, a cannon, a figurehead, a plate of ship armour or a grappling hook of their rank. One **Raiding** ship in four also has provisions for half her crew (13 at rank 1, 38 at rank 5, 96 at rank 10), which go into your ship's stores.
- A 3% chance of a **treasure map piece** (see [[guide:treasure-maps|Treasure maps]]).

If your bag or your hold is too full for something, you are told, and it is lost. A small list at the left edge shows all of it for ten seconds, what was lost in red; drag it by its title, or switch it off in the Control Panel (Game Functions, Spoils of the sea).

When someone sinks a boss, the whole server is told.

Every point of hull and sail damage you deal gives **5 Sea Battle EXP** x the pirate rank's EXP % (other ships 100%),
except against drifting wrecks. 80% of your Sea
Battle EXP also trains your ship's Military Equipment (see [[guide:ship-stats|Ship stats]]).

## Wrecks and salvage

Drifting wrecks float on the world map. Click one and your ship sails alongside:
- If the wreck holds nothing, the crew breaks it up on the spot.
- Otherwise your ship enters the wreck's waters, where each find floats as its own crate. Click a crate to sail to it,
  or turn on **Pick Up** (F12 on the sea bar) and the crew fishes out crate after crate.

Once the last crate is aboard, you sail on from where you found the wreck. The Leave button sails on at once.

## Crew losses and medicine

Wounded sailors don't work: with too few healthy hands your ship slows down, and with none left your guns fall silent.

Wounded sailors recover every 30 s, as a share of your crew limit (at least one sailor):
- 25% in port;
- 5% at sea, once you have gone 20 s without being attacked;
- plus 1% for each level of your [[skill:SKILL_LEECHCRAFT|Medicine]] skill.

To heal them at once, use the Docker's or the Tavern Keeper's **Sailors** menu:
- the docks charge half a sailor's wage (10 silver) per wounded sailor;
- the tavern charges a quarter (5 silver).

New sailors cost 20 silver each.

## Losing your ship

Your ship is lost when her hull is gone, or when boarders beat your last healthy sailor. Once she has gone down, the
**Teleport Back** button takes you to the last port you visited.

- Your ship is saved, with her hull at 1.
- She keeps her cannons.
- You come back with at least a quarter of your crew limit.
- You lose 1% of your reputation. This does not apply when another captain sank you.

Have the ship repaired before you sail again. If you cannot pay, the shipyard patches her to 25% hull for whatever
silver you have.
