---
id: ship-stats
title: Ships and their stats
category: Sea
order: 90
related: [guide:company-ships, guide:sea-combat, guide:sailing, guide:crafting, skill:SKILL_NAVIGATE, skill:SKILL_SHIPBUILDING]
summary: Ship classes and levels, hull, sails, crew, load, speed and turning, rebuilding, fittings, repair and dyes.
---

# Ships and their stats

Your ship is your home at sea. Every captain starts with a
[[ship:IDName00004695|Light Double Mast Lateen Sail Ship]]. Better ships are never bought: you **rebuild** your ship
level by level as you and she gain experience. This is a slow road, and it is meant to be.

## Your fleet

- You can own up to **8 ships**. Only the active one sails. The others wait in the dock where you left them.
- **My ships** on the Ship window (Ctrl+Z) lists them all: where each one lies, her hull, sails, hold and cannons, and how
  many places are free.
- You change ships in port, through the Docker's **Dock**, for example [[npc:120|the Docker of Athens]]. A docked ship can
  only be taken out in the port where you left her.
- **Have a ship brought to you:** at the Docker, choose a ship that lies in another port and click **Have her brought
  here**. It costs 10,000 x level x level silver, for example 90,000 for a level 3 ship, paid at once. She then sails the
  way in her own time, also while you are offline, with all her equipment aboard. **My ships** shows the minutes left.
  Only one ship can be under way like this, and she can't be called back. Nobody sails to or from a colony for you:
  fetch a ship that lies there yourself.
- **Every ship keeps her own equipment:** cannons, figurehead, armour, ram, grappling hook or thrower, fishing net and
  mines stay on her when you change ships. Crew, cargo, ammunition and your telescope come with you. The small
  pictures in **My ships** and in the dock show what each ship carries. In the port where a ship lies, click a piece
  to bring it to your flagship.
- Shipyards sell only the starter ship (1,000 silver). Every larger ship comes from a rebuild.
- A Shipyard Boss buys a ship you no longer want: **Sell a ship**, in the port where she lies. He pays 20 % of the silver
  spent on her, that is the purchase and the fee of each rebuild. Timber and metal bring nothing, and neither does a ship
  you got for free, like your first one. Your flagship can't be sold. Her cannons and the rest of her
  equipment go onto your flagship's Equip page, or into your warehouse when that is full; with no room for them she is
  not sold. Her attribute levels are lost, and a sale can't be undone.
- Renaming your ship is free, at a Shipyard Boss as well as in the ship window.

![The shipyard window with its equipment, powder, item and sail tabs](shot:ship-stats-shipyard.png)

## What the numbers mean

- **Hull:** the ship's durability. At 0 she sinks. A damaged hull also turns more slowly.
- **Sails:** sail durability. Torn sails slow you down (see the speed formula below).
- **Sailors:** the crew limit. Sailors sail the ship, man the guns and fight boarding actions. Wounded sailors don't
  count.
- **Load:** what the hold carries: trade goods, provisions, ammunition and ship gear.
- **Cannons:** gun ports, half on each side.
- **Drive:** the sail and oar power of the ship type. 60 is the starter's.
- **Turning:** how fast she comes about.

## Ship classes

From level 1 on, every ship belongs to one of three classes:

- **Battle ships:** more guns and hull. You need Voyage and Sea Battle to command them.
- **Merchant ships:** the biggest holds. You need Voyage and Eloquence. Only merchant ships lay mines (the starter ship may lay level-1 mines).
- **Adventure ships:** fast and nimble, and they earn far more Voyage EXP (see below). You need Voyage and Sea Battle.

You need the ship's **Voyage** level and its **second skill** level to command her. These are the last two columns of
the tables below.

### Battle ships

<!-- gen:sea-ship-types battle -->
| Ship | Class | Level | Cannons | Hull | Sails | Sailors | Load | Drive | Turning | Voyage | Second skill |
|---|---|---|---|---|---|---|---|---|---|---|---|
| [[ship:IDName00004695\|Light Double Mast Lateen Sail Ship]] | Starter | 0 | 4 | 400 | 300 | 30 | 300 | 60 | 5 | 0 | - |
| [[ship:IDName00004715\|Light Armed Ship]] | Battle | 1 | 18 | 1,660 | 650 | 40 | 330 | 73 | 6 | 1 | - |
| [[ship:IDName00004716\|Armed Patrol Ship]] | Battle | 2 | 32 | 3,060 | 1,020 | 55 | 360 | 80 | 6 | 11 | Sea Battle 5 |
| [[ship:IDName00004717\|Light Frigate Ship]] | Battle | 3 | 46 | 4,500 | 1,500 | 70 | 400 | 86 | 6 | 21 | Sea Battle 10 |
| [[ship:IDName00004718\|Light Escort Ship]] | Battle | 4 | 60 | 6,100 | 2,200 | 95 | 440 | 93 | 7 | 31 | Sea Battle 15 |
| [[ship:IDName00004719\|Medium Armed Battleship]] | Battle | 5 | 74 | 7,660 | 2,870 | 115 | 510 | 100 | 7 | 41 | Sea Battle 20 |
| [[ship:IDName00004720\|Heavy Escort Ship]] | Battle | 6 | 90 | 9,530 | 4,100 | 145 | 620 | 106 | 7 | 51 | Sea Battle 25 |
| [[ship:IDName00004721\|Destroyer]] | Battle | 7 | 102 | 11,930 | 6,300 | 170 | 800 | 113 | 8 | 61 | Sea Battle 30 |
| [[ship:IDName00004722\|Cruiser]] | Battle | 8 | 114 | 14,700 | 9,200 | 200 | 1,000 | 119 | 8 | 71 | Sea Battle 35 |
| [[ship:IDName00004723\|Zheng He Offical Ship]] | Battle | 9 | 130 | 18,000 | 13,300 | 240 | 1,130 | 126 | 8 | 81 | Sea Battle 40 |
| [[ship:IDName00004724\|Armoured Battleship]] | Battle | 10 | 144 | 22,200 | 18,500 | 330 | 1,380 | 133 | 10 | 91 | Sea Battle 45 |
| [[ship:NEWCM001\|Intensified armed Warship]] | Battle | 10.5 | 204 | 26,800 | 20,500 | 410 | 1,580 | 139 | 11 | 95 | Sea Battle 45 |
| [[ship:IDNAME_CM0404\|Minglun double mast gunboat]] | Battle | 11 | 154 | 70,000 | 20,000 | 530 | 1,800 | 125 | 10 | 105 | Sea Battle 105 |
| [[ship:CM0414\|Royal Multi Mast Armor Ship]] | Battle | 12 | 190 | 119,030 | 42,100 | 490 | 1,650 | 125 | 10 | 115 | Sea Battle 115 |
<!-- /gen -->

### Merchant ships

<!-- gen:sea-ship-types merchant -->
| Ship | Class | Level | Cannons | Hull | Sails | Sailors | Load | Drive | Turning | Voyage | Second skill |
|---|---|---|---|---|---|---|---|---|---|---|---|
| [[ship:IDName00004695\|Light Double Mast Lateen Sail Ship]] | Starter | 0 | 4 | 400 | 300 | 30 | 300 | 60 | 5 | 0 | - |
| [[ship:IDName00004736\|Light Freighter]] | Merchant | 1 | 4 | 820 | 450 | 30 | 500 | 66 | 6 | 1 | - |
| [[ship:IDName00004737\|Light Merchant Ship]] | Merchant | 2 | 6 | 1,320 | 700 | 35 | 740 | 72 | 6 | 11 | Eloquence 5 |
| [[ship:IDName00004738\|Light Armed Galleon]] | Merchant | 3 | 8 | 1,880 | 1,100 | 45 | 940 | 78 | 6 | 21 | Eloquence 10 |
| [[ship:IDName00004739\|Medium Freighter]] | Merchant | 4 | 10 | 2,670 | 1,480 | 60 | 1,140 | 84 | 6 | 31 | Eloquence 15 |
| [[ship:IDName00004740\|Medium Trading Ship]] | Merchant | 5 | 12 | 3,400 | 1,930 | 70 | 1,300 | 90 | 6 | 41 | Eloquence 20 |
| [[ship:IDName00004741\|Medium Armed Merchant Ship]] | Merchant | 6 | 14 | 4,620 | 2,760 | 90 | 1,450 | 96 | 6 | 51 | Eloquence 25 |
| [[ship:IDName00004742\|Heavy Freighter]] | Merchant | 7 | 16 | 6,620 | 4,300 | 120 | 1,600 | 102 | 6 | 61 | Eloquence 30 |
| [[ship:IDName00004743\|Heavy Trading Ship]] | Merchant | 8 | 18 | 9,000 | 6,100 | 150 | 1,700 | 108 | 6 | 71 | Eloquence 35 |
| [[ship:IDName00004744\|Armed Trading Ship]] | Merchant | 9 | 20 | 12,600 | 8,800 | 190 | 1,800 | 114 | 6 | 81 | Eloquence 40 |
| [[ship:IDName00004745\|Zheng He Treasure Ship]] | Merchant | 10 | 24 | 17,100 | 12,400 | 205 | 1,950 | 120 | 6 | 91 | Eloquence 45 |
| [[ship:NEWCM003\|Ocean armed Trade Ship]] | Merchant | 10.5 | 32 | 20,400 | 14,300 | 250 | 2,150 | 125 | 7 | 95 | Eloquence 45 |
| [[ship:CM0406\|Ocean Multi Mast Trade Ship]] | Merchant | 11 | 64 | 48,200 | 17,300 | 280 | 3,300 | 125 | 5 | 105 | Eloquence 105 |
| [[ship:Poseidon Merchant Ship\|Poseidon Merchant Ship]] | Merchant | 12 | 48 | 100,900 | 34,000 | 850 | 3,600 | 110 | 7 | 110 | Eloquence 110 |
| [[ship:CM0418\|Guardian Multi Mast Vessel]] | Merchant | 12 | 54 | 100,900 | 34,000 | 300 | 3,600 | 110 | 7 | 115 | Eloquence 115 |
<!-- /gen -->

### Adventure ships

<!-- gen:sea-ship-types adventure -->
| Ship | Class | Level | Cannons | Hull | Sails | Sailors | Load | Drive | Turning | Voyage | Second skill |
|---|---|---|---|---|---|---|---|---|---|---|---|
| [[ship:IDName00004695\|Light Double Mast Lateen Sail Ship]] | Starter | 0 | 4 | 400 | 300 | 30 | 300 | 60 | 5 | 0 | - |
| [[ship:IDName00004725\|Light Raiding Ship]] | Adventure | 1 | 18 | 410 | 710 | 50 | 315 | 86 | 7 | 1 | - |
| [[ship:IDName00004726\|Multi Mast Raiding Ship]] | Adventure | 2 | 20 | 570 | 1,120 | 70 | 335 | 93 | 8 | 11 | Sea Battle 5 |
| [[ship:IDName00004727\|Fast Raiding Ship]] | Adventure | 3 | 22 | 770 | 1,630 | 90 | 360 | 100 | 9 | 21 | Sea Battle 10 |
| [[ship:IDName00004728\|Lateen Raiding Ship]] | Adventure | 4 | 24 | 1,100 | 2,430 | 120 | 385 | 108 | 10 | 31 | Sea Battle 15 |
| [[ship:IDName00004729\|Medium Raiding Ship]] | Adventure | 5 | 26 | 1,400 | 3,280 | 150 | 450 | 115 | 11 | 41 | Sea Battle 20 |
| [[ship:IDName00004730\|Medium Fast Raiding Ship]] | Adventure | 6 | 28 | 1,960 | 4,550 | 190 | 550 | 122 | 12 | 51 | Sea Battle 25 |
| [[ship:IDName00004731\|Armed Raiding Ship]] | Adventure | 7 | 34 | 2,960 | 7,000 | 240 | 720 | 129 | 13 | 61 | Sea Battle 30 |
| [[ship:IDName00004732\|Armed Fast Raiding Ship]] | Adventure | 8 | 38 | 4,270 | 11,200 | 300 | 900 | 136 | 14 | 71 | Sea Battle 35 |
| [[ship:IDName00004734\|Colossal Mediterranean Oar Sailboat]] | Adventure | 9 | 44 | 6,080 | 14,690 | 390 | 1,120 | 144 | 15 | 81 | Sea Battle 40 |
| [[ship:IDName00004735\|Colossal Korean Turtle Shaped Ship]] | Adventure | 10 | 58 | 8,500 | 20,630 | 490 | 1,220 | 151 | 17 | 91 | Sea Battle 45 |
| [[ship:NEWCM002\|Giant armed Oared Sailboat]] | Adventure | 10.5 | 74 | 11,400 | 24,300 | 570 | 1,400 | 158 | 19 | 95 | Sea Battle 45 |
| [[ship:CM0405\|Armored Multi Mast Raiding Ship]] | Adventure | 11 | 94 | 48,200 | 48,100 | 780 | 1,800 | 175 | 10 | 100 | Sea Battle 100 |
| [[ship:CM0420\|Caraoelle Sailboat]] | Adventure | 12 | 50 | 74,330 | 80,310 | 820 | 1,830 | 177 | 11 | 110 | Sea Battle 110 |
| [[ship:CM0415\|Guardian Multi Mast Vessel]] | Adventure | 12 | 104 | 75,920 | 75,820 | 880 | 1,800 | 177 | 11 | 115 | Sea Battle 115 |
| [[ship:CM0416\|Multi Mast Ghost Ship]] | Adventure | 12 | 134 | 86,030 | 69,050 | 830 | 1,800 | 175 | 11 | 115 | Sea Battle 115 |
| [[ship:CM0417\|Royal Multi Mast Armor Ship]] | Adventure | 12 | 74 | 61,050 | 96,060 | 580 | 1,900 | 179 | 12 | 115 | Sea Battle 115 |
<!-- /gen -->

The level 12 flagships for the professions are offered only to captains of that profession.

## Ship attributes

Every ship you own has three attributes. Each starts at level 1 and levels up on the same EXP curve as your skills.

| Attribute | Trained by | Effect per level above 1 |
|---|---|---|
| **Maneuverability** | Sailing (see below), sea discoveries and appraisals | +20 sails |
| **Military Equipment** | 80% of the Sea Battle EXP you earn | +10 hull, +10 sails |
| **Structure** | 80% of the Eloquence EXP you earn | +40 hull, +5 load |

An attribute can go no higher than 10 x ship level + 1 (11 on a starter or level-1 ship).

When Military Equipment gains a level, your crew mends hull and sails completely. Ship armour keeps its wear, and a wreck still needs the shipyard.

Your ship's real maximums are:

- Hull = type hull + 10 x (Military Equipment - 1) + 40 x (Structure - 1) + figurehead hull
- Sails = type sails + 20 x (Maneuverability - 1) + 10 x (Military Equipment - 1) + figurehead sails
- Load = type load + 5 x (Structure - 1) + figurehead load + 20 x your Fishing Practice stunt level
- Sailors = type sailors + figurehead sailors
- Cannons a side = type cannons / 2 + figurehead cannons / 2

## Speed and turning

Speed is worked out from the ship, her sails, crew and cargo:

- Speed = 14 x drive x sail setting x cloth x crew x cargo x stance, and never below 3.
- Drive = 1 + (ship drive - 60) / 60 x 0.5. Bonuses to sail power count in the ship drive.
- Sail setting: from 0.3 to 1.0, in nine settings.
- Cloth = 1 while sail durability is at least 66%. Below that it is 0.3 + 0.7 x (sail share / 0.66).
- Crew = healthy sailors / (42% of the crew limit + 1), kept between 0.3 and 1.
- Cargo = 1 up to 70% of your load. It then falls steadily to 0.5 at a full hold.
- Stance: Pursuit x1.25, Full Speed x1.5 (see [[guide:sea-combat|Sea combat]]).

A crew without provisions sails at the minimum speed of 3.

Turning:

- Turn rate = turning x 30 x (0.7 + 0.3 x hull share), in tenths of a degree per second.
- So a ship close to sinking turns at only about 70% of her rate.

## Rebuilding

Rebuilding turns your ship into one of the next level. To rebuild you need:

- the target ship's **main attribute** at the level in the table. Battle ships use Military Equipment, merchant ships
  Structure, adventure ships Maneuverability. Level 12 also needs the other two attributes;
- your **Voyage** and the second skill at the new ship's levels;
- the **silver** and **materials**: timber and metal of every level listed, the stated number of each;
- a **shipyard that rebuilds that level**. Level 1 is done at any shipyard.

<!-- gen:sea-rebuilds -->
| To level | Silver | Timber and metal | Other materials | Main attribute | Other attributes | Where |
|---|---|---|---|---|---|---|
| 1 | 500 | 2 of each: Timber level 1, metal level 1 | - | 1 | - | Any shipyard |
| 2 | 10,000 | 10 of each: Timber level 1-2, metal level 1-2 | - | 10 | - | Athens, Istanbul, Beirut, Alexander, Tripoli, Venice, Barcelona, Genoa |
| 3 | 45,000 | 25 of each: Timber level 1-3, metal level 1-3 | - | 20 | - | Athens, Istanbul, Beirut, Alexander, Tripoli, Venice, Barcelona, Genoa, Algiers, Lisbon |
| 4 | 150,000 | 40 of each: Timber level 2-4, metal level 2-4 | - | 30 | - | Athens, Istanbul, Beirut, Alexander, Tripoli, Venice, Barcelona, Genoa, Algiers, Lisbon |
| 5 | 350,000 | 60 of each: Timber level 3-5, metal level 3-5 | - | 40 | - | Tripoli, Venice, Barcelona, Genoa, Algiers, Lisbon, Seville, Las Palmas, Madeira, Bordeaux, London, Amsterdam |
| 6 | 720,000 | 80 of each: Timber level 4-6, metal level 4-6 | - | 50 | - | Algiers, Lisbon, Seville, Las Palmas, Madeira, Bordeaux, London, Amsterdam |
| 7 | 1,250,000 | 110 of each: Timber level 5-7, metal level 5-7 | - | 60 | - | Seville, Las Palmas, Madeira, Bordeaux, London, Amsterdam, Hamburg, Oslo, Stockholm, Reykjavik, Accra, Cape Town, Mogadishu, Aden, Suez, Muscat, Basra, Malacca, Bombay, Dakar, Luanda, Mozambique, Sri Lanka, Semarang, Tourane, Quanzhou, Zhigu, Nagasaki, Edo, Seoul, Tortue |
| 8 | 2,000,000 | 150 of each: Timber level 6-8, metal level 6-8 | - | 70 | - | Seville, Las Palmas, Madeira, Bordeaux, London, Amsterdam, Hamburg, Oslo, Stockholm, Reykjavik, Accra, Cape Town, Mogadishu, Aden, Suez, Muscat, Basra, Malacca, Bombay, Dakar, Luanda, Mozambique, Sri Lanka, Semarang, Tourane, Quanzhou, Zhigu, Nagasaki, Edo, Seoul, Tortue |
| 9 | 3,000,000 | 170 of each: Timber level 7-9, metal level 7-9 | - | 80 | - | Hamburg, Oslo, Stockholm, Reykjavik, Accra, Cape Town, Mogadishu, Aden, Suez, Muscat, Basra, Malacca, Bombay, Dakar, Luanda, Mozambique, Sri Lanka, Semarang, Tourane, Quanzhou, Zhigu, Nagasaki, Edo, Seoul, Tortue |
| 10 | 45,000,000 | 200 of each: Timber level 8-10, metal level 8-10 | - | 90 | - | Hamburg, Oslo, Stockholm, Reykjavik, Accra, Cape Town, Mogadishu, Aden, Suez, Muscat, Basra, Malacca, Bombay, Dakar, Luanda, Mozambique, Sri Lanka, Semarang, Tourane, Quanzhou, Zhigu, Nagasaki, Edo, Seoul, Tortue, Ulleung, Jejudo |
| 10.5: Intensified armed Warship | 50,000,000 | 300 of each: Timber level 10, metal level 10 | 100 x Rare Cold Iron, 100 x Rare Eaglewood, 25 x Sapphire, 25 x obsidian | 95 | - | Tortue |
| 10.5: Ocean armed Trade Ship | 50,000,000 | 300 of each: Timber level 10, metal level 10 | 100 x Rare Cold Iron, 100 x Rare Eaglewood, 25 x Sapphire | 95 | - | Tortue |
| 10.5: Giant armed Oared Sailboat | 50,000,000 | 300 of each: Timber level 10, metal level 10 | 100 x Rare Cold Iron, 100 x Rare Eaglewood, 25 x Sapphire, 25 x Olivine | 95 | - | Tortue |
| 11 | 50,000,000 | 220 of each: Timber level 9-10, metal level 9-10 | 20 x Norland Timber, 20 x Truesilver Ore | 100 | - | Seward, San Francisco, San Diego |
| 12 | 50,000,000 | 250 of each: Timber level 10, metal level 10 | 40 x Dutch Angle Timber, 40 x Titaniumgold Ore | 100 | 61 | Seward, San Francisco, San Diego |
<!-- /gen -->

The rebuild window lists every ship this yard builds, class by class. You can look at all of them: values, price, materials and skills. Only the next level of your own ship can be built. If this yard does not build it, the window names the nearest ones that do.

The nearest yards are sorted by the time your ship needs to sail there, round the land, and the minutes stand beside them. They are reckoned for your ship as she is loaded now, with a full crew and whole sails. Encounters, storms and stops come on top.

**Between level 10 and 11** lies level 10.5, one ship for each class: the Intensified armed Warship, the Ocean armed Trade Ship and the Giant armed Oared Sailboat. Only the shipyard of **Tortue City** builds them, and only out of a level 10 ship. The Jeweler Bertrand in Tortue City sells the Sapphires, Obsidian and Olivines. You can also go straight from level 10 to 11, or from 10.5 to 11.

A level 11 adventure ship also needs 100 grade-10 sea discoveries.

A rebuild does three things to your ship:
- it fully repairs her;
- it puts plain sails back on;
- it takes off cannons the new ship has no ports for.

It also uses up the old ship's mast and helm, if she had any fitted.

Timber and metal come from lumbering and mining (see [[guide:gathering|Gathering]]). The shipyard sells
[[item:IDName00003846|Level 1 Timber]] and [[item:IDName00003823|Pig Iron]] for 2,000 silver each.

![The shipyard's rebuild and refit menu](shot:ship-stats-rebuild.png)

### Masts and helms

New: a shipwright can fit a better mast and a better helm. You never need them, not for a rebuild either.

- **Mast:** 3% more sail health.
- **Helm:** 3% faster turn.

How it works:
- Carry a mast or helm of your ship's level in your bag, talk to the Shipyard Boss and choose *Rebuild and refit*. Fitting is free.
- Level 11 and 12 ships take the Level 10 parts. The beginner ship takes none.
- The part is used up and belongs to that ship, one mast and one helm each. Your other ships need their own.
- It lasts until her next rebuild. If you carry parts for the new ship, the shipwright offers them right after it.

Shipbuilders make them, without a drawing. No shop sells them: build them yourself or buy them from players and bots.

<!-- gen:sea-ship-parts -->
| Ship level | Mast | Helm | Ship-building | Materials for each |
|---|---|---|---|---|
| 1 | [[item:IDName00003918\|Level 1 Mast]] | [[item:IDName00003938\|Level 1 Helm]] | 1 | 1 Pig Iron, 1 Level 1 Timber |
| 2 | [[item:IDName00003920\|Level 2  Mast]] | [[item:IDName00003940\|Level 2 Helm]] | 11 | 1 Pure Iron, 1 Level 2 Timber, 1 Pig Iron, 1 Level 1 Timber |
| 3 | [[item:IDName00003922\|Level 3  Mast]] | [[item:IDName00003942\|Level 3 Helm]] | 21 | 1 Bronze, 1 Level 3 Timber, 1 Pure Iron, 1 Level 2 Timber, 1 Pig Iron, 1 Level 1 Timber |
| 4 | [[item:IDName00003924\|Level 4  Mast]] | [[item:IDName00003944\|Level 4 Helm]] | 31 | 1 Brass, 1 Level 4 Timber, 1 Bronze, 1 Level 3 Timber, 1 Pure Iron, 1 Level 2 Timber |
| 5 | [[item:IDName00003926\|Level 5  Mast]] | [[item:IDName00003946\|Level 5 Helm]] | 41 | 1 Copper, 1 Level 5 Timber, 1 Brass, 1 Level 4 Timber, 1 Bronze, 1 Level 3 Timber |
| 6 | [[item:IDName00003928\|Level 6  Mast]] | [[item:IDName00003948\|Level 6 Helm]] | 51 | 1 Green Silver, 1 Level 6 Timber, 1 Copper, 1 Level 5 Timber, 1 Brass, 1 Level 4 Timber |
| 7 | [[item:IDName00003930\|Level 7  Mast]] | [[item:IDName00003950\|Level 7 Helm]] | 61 | 1 Pure Silver, 1 Level 7 Timber, 1 Green Silver, 1 Level 6 Timber, 1 Copper, 1 Level 5 Timber |
| 8 | [[item:IDName00003932\|Level 8 Mast]] | [[item:IDName00003952\|Level 8 Helm]] | 71 | 1 Gold, 1 Level 8 Timber, 1 Pure Silver, 1 Level 7 Timber, 1 Green Silver, 1 Level 6 Timber |
| 9 | [[item:IDName00003934\|Level 9 Mast]] | [[item:IDName00003954\|Level 9 Helm]] | 81 | 1 Purple Gold, 1 Level 9 Timber, 1 Gold, 1 Level 8 Timber, 1 Pure Silver, 1 Level 7 Timber |
| 10-12 | [[item:IDName00003936\|Level 10 Mast]] | [[item:IDName00003956\|Level 10 Helm]] | 91 | 1 Black Gold, 1 Level 10 Timber, 1 Purple Gold, 1 Level 9 Timber, 1 Gold, 1 Level 8 Timber |
<!-- /gen -->

## Equipment and fittings

All ship gear is fitted and taken off in port. Gear bought at the shipyard is fitted at once when it can be; otherwise it
waits on your ship's Equip page, not in your bag.

- **Cannons and ammunition:** see [[guide:sea-combat|Sea combat]].
- **Figureheads:** they add guns, hull, sails, sailors and load, and resist burning, smoke and storms. There are Fire,
  Wind and Water figureheads at levels 1-10. A figurehead needs a ship of at least its level. Figureheads are built
  with [[skill:SKILL_SHIPBUILDING|Ship-building]] and never wear out. Upgrading figureheads is not in the game yet.

<!-- gen:sea-figureheads -->
| Figurehead | Element | Level | Cannons | Hull | Sails | Sailors | Load | Burn res. | Smoke res. | Storm res. | Price |
|---|---|---|---|---|---|---|---|---|---|---|---|
| [[item:IDName00003992\|Fire Swordfish Figurehead]] | Fire | 1 | 2 | 19 | 44 | 2 | 0 | 7 | 10 | 7 | 404 |
| [[item:IDName00003994\|Fire Dolphin Figurehead]] | Fire | 2 | 2 | 80 | 90 | 7 | 0 | 8 | 12 | 10 | 3,784 |
| [[item:IDName00003996\|Fire Sea Horse Figurehead]] | Fire | 3 | 4 | 155 | 147 | 12 | 0 | 10 | 14 | 14 | 15,261 |
| [[item:IDName00003998\|Fire Lion Figurehead]] | Fire | 4 | 6 | 276 | 237 | 19 | 18 | 11 | 16 | 18 | 38,192 |
| [[item:IDName00004000\|Fire Beluga Figurehead]] | Fire | 5 | 6 | 388 | 321 | 24 | 34 | 13 | 18 | 21 | 73,806 |
| [[item:IDName00004002\|Fire Falcon Figurehead]] | Fire | 6 | 8 | 594 | 476 | 34 | 63 | 14 | 20 | 23 | 120,643 |
| [[item:IDName00004004\|Fire Mermaid Figurehead]] | Fire | 7 | 10 | 963 | 752 | 50 | 112 | 17 | 24 | 27 | 175,898 |
| [[item:IDName00004006\|Fire Angel Figurehead]] | Fire | 8 | 14 | 1,446 | 1,115 | 68 | 166 | 20 | 28 | 30 | 237,635 |
| [[item:IDName00004008\|Fire Titan Figurehead]] | Fire | 9 | 18 | 2,115 | 1,616 | 88 | 231 | 22 | 32 | 35 | 299,775 |
| [[item:IDName00004010\|Fire Neptune Figurehead]] | Fire | 10 | 22 | 3,005 | 2,284 | 93 | 270 | 25 | 36 | 38 | 361,023 |
| [[item:IDName00004032\|Water Swordfish Figurehead]] | Water | 1 | 0 | 68 | 19 | 0 | 51 | 5 | 5 | 5 | 404 |
| [[item:IDName00004034\|Water Dolphin Figurehead]] | Water | 2 | 0 | 160 | 50 | 2 | 123 | 6 | 6 | 8 | 3,784 |
| [[item:IDName00004036\|Water Sea Horse Figurehead]] | Water | 3 | 0 | 273 | 88 | 5 | 188 | 7 | 7 | 10 | 15,261 |
| [[item:IDName00004038\|Water Lion Figurehead]] | Water | 4 | 2 | 454 | 148 | 9 | 247 | 8 | 8 | 13 | 38,192 |
| [[item:IDName00004040\|Water Beluga Figurehead]] | Water | 5 | 2 | 622 | 204 | 12 | 296 | 9 | 9 | 15 | 73,806 |
| [[item:IDName00004042\|Water Falcon Figurehead]] | Water | 6 | 2 | 931 | 307 | 18 | 340 | 10 | 10 | 17 | 120,643 |
| [[item:IDName00004044\|Water Mermaid Figurehead]] | Water | 7 | 2 | 1,484 | 491 | 28 | 378 | 12 | 12 | 19 | 175,898 |
| [[item:IDName00004046\|Water Angel Figurehead]] | Water | 8 | 4 | 2,209 | 733 | 38 | 409 | 14 | 14 | 22 | 237,635 |
| [[item:IDName00004048\|Water Titan Figurehead]] | Water | 9 | 6 | 3,212 | 1,067 | 50 | 432 | 16 | 16 | 25 | 299,775 |
| [[item:IDName00004050\|Water Neptune Figurehead]] | Water | 10 | 8 | 4,548 | 1,513 | 54 | 463 | 18 | 18 | 28 | 361,023 |
| [[item:IDName00004012\|Wind Swordfish Figurehead]] | Wind | 1 | 0 | 2 | 52 | 5 | 0 | 10 | 7 | 10 | 404 |
| [[item:IDName00004014\|Wind Dolphin Figurehead]] | Wind | 2 | 0 | 53 | 103 | 11 | 0 | 12 | 8 | 15 | 3,784 |
| [[item:IDName00004016\|Wind Sea Horse Figurehead]] | Wind | 3 | 2 | 116 | 166 | 18 | 0 | 14 | 10 | 20 | 15,261 |
| [[item:IDName00004018\|Wind Lion Figurehead]] | Wind | 4 | 2 | 217 | 267 | 27 | 14 | 16 | 11 | 25 | 38,192 |
| [[item:IDName00004020\|Wind Beluga Figurehead]] | Wind | 5 | 4 | 310 | 360 | 34 | 30 | 18 | 13 | 30 | 73,806 |
| [[item:IDName00004022\|Wind Falcon Figurehead]] | Wind | 6 | 4 | 482 | 532 | 47 | 60 | 20 | 14 | 33 | 120,643 |
| [[item:IDName00004024\|Wind Mermaid Figurehead]] | Wind | 7 | 8 | 789 | 839 | 68 | 108 | 24 | 17 | 38 | 175,898 |
| [[item:IDName00004026\|Wind Angel Figurehead]] | Wind | 8 | 8 | 1,192 | 1,242 | 92 | 162 | 28 | 20 | 43 | 237,635 |
| [[item:IDName00004028\|Wind Titan Figurehead]] | Wind | 9 | 12 | 1,749 | 1,799 | 119 | 225 | 32 | 22 | 50 | 299,775 |
| [[item:IDName00004030\|Wind Neptune Figurehead]] | Wind | 10 | 16 | 2,491 | 2,541 | 126 | 250 | 36 | 25 | 55 | 361,023 |
<!-- /gen -->

- **Armour:** each piece takes a flat amount off the hull and sail damage of every broadside that hits you:
  - Ship Armour protects hull and sails;
  - Cannonproof protects mostly the hull;
  - Sail Shield protects mostly the sails;
  - Ram Proof protects against rams, both a pirate's and another captain's (and a little against shot).

  Armour loses durability whenever your ship takes hull damage: a fifth of the damage from every broadside, ram, mine
  or fire, from players, pirates and sea monsters alike. Boarding parties don't wear it. One fight never takes more
  than a third of a set, however long it lasts. You are warned at 25 % and 10 %. **At 0 the armour breaks apart and is lost for good**, so have it mended at a shipyard first. The shipyard
  mends it with the hull, at 2 silver a point, and a full repair never costs more than half the price of a new set.
  Sea repair kits mend the hull and sails, not the armour. The shipyard sells level-1 Ship Armour and the top two
  levels it builds.

<!-- gen:sea-armour -->
| Armour | Type | Level | Hull | Sails | Ram | Durability | Price |
|---|---|---|---|---|---|---|---|
| [[item:IDName00004052\|Ship Armour]] | Ship Armour | 1 | 6 | 5 | 0 | 1,385 | 1,300 |
| [[item:IDName00004054\|Light Ship Armor]] | Ship Armour | 2 | 10 | 8 | 0 | 1,980 | 12,500 |
| [[item:IDName00004056\|Enhanced Ship Armor]] | Ship Armour | 3 | 15 | 12 | 0 | 2,715 | 51,000 |
| [[item:IDName00004058\|Thickened Ship Armor]] | Ship Armour | 4 | 22 | 18 | 0 | 3,900 | 127,000 |
| [[item:IDName00004060\|Ship Armor V]] | Ship Armour | 5 | 29 | 23 | 0 | 4,985 | 245,000 |
| [[item:IDName00004062\|Iron Ship Armor]] | Ship Armour | 6 | 42 | 34 | 0 | 6,700 | 400,000 |
| [[item:IDName00004064\|Alloy Ship Armor]] | Ship Armour | 7 | 65 | 52 | 0 | 10,600 | 585,000 |
| [[item:IDName00004066\|Heavy Ship Armor]] | Ship Armour | 8 | 95 | 76 | 0 | 15,300 | 800,000 |
| [[item:IDName00004068\|Steel Ship Armor]] | Ship Armour | 9 | 137 | 110 | 0 | 21,800 | 1,000,000 |
| [[item:IDName00004070\|Golden Ship Armor]] | Ship Armour | 10 | 193 | 154 | 0 | 30,500 | 1,200,000 |
| [[item:IDName00004072\|Cannonproof Armor]] | Cannonproof | 1 | 9 | 2 | 0 | 1,385 | 1,300 |
| [[item:IDName00004074\|Light Cannonproof Shield]] | Cannonproof | 2 | 15 | 4 | 0 | 1,980 | 12,500 |
| [[item:IDName00004076\|Enhanced Cannonproof Shield]] | Cannonproof | 3 | 22 | 6 | 0 | 2,715 | 51,000 |
| [[item:IDName00004078\|Thickened Cannonproof Shield]] | Cannonproof | 4 | 33 | 9 | 0 | 3,900 | 127,000 |
| [[item:IDName00004080\|Reinforced Cannonproof Shield]] | Cannonproof | 5 | 44 | 12 | 0 | 4,985 | 245,000 |
| [[item:IDName00004082\|Iron Cannonproof Shield]] | Cannonproof | 6 | 63 | 17 | 0 | 6,700 | 400,000 |
| [[item:IDName00004084\|Alloy Cannonproof Shield]] | Cannonproof | 7 | 98 | 26 | 0 | 10,600 | 585,000 |
| [[item:IDName00004086\|Heavy Cannonproof Shield]] | Cannonproof | 8 | 143 | 38 | 0 | 15,300 | 800,000 |
| [[item:IDName00004088\|Steel Cannonproof Shield]] | Cannonproof | 9 | 206 | 55 | 0 | 21,800 | 1,000,000 |
| [[item:IDName00004090\|Golden Cannonproof Shield]] | Cannonproof | 10 | 289 | 77 | 0 | 30,500 | 1,200,000 |
| [[item:IDName00004112\|Sail Shield]] | Sail Shield | 1 | 3 | 7 | 0 | 1,385 | 1,300 |
| [[item:IDName00004114\|Light Sail Shield]] | Sail Shield | 2 | 5 | 12 | 0 | 1,980 | 12,500 |
| [[item:IDName00004116\|Enhanced Sail Shield]] | Sail Shield | 3 | 7 | 18 | 0 | 2,715 | 51,000 |
| [[item:IDName00004118\|Thickened Sail Shield]] | Sail Shield | 4 | 11 | 27 | 0 | 3,900 | 127,000 |
| [[item:IDName00004120\|Reinforced Sail Shield]] | Sail Shield | 5 | 15 | 35 | 0 | 4,985 | 245,000 |
| [[item:IDName00004122\|Iron Sail Shield]] | Sail Shield | 6 | 21 | 51 | 0 | 6,700 | 400,000 |
| [[item:IDName00004124\|Alloy Sail Shield]] | Sail Shield | 7 | 33 | 78 | 0 | 10,600 | 585,000 |
| [[item:IDName00004126\|Heavy Sail Shield]] | Sail Shield | 8 | 48 | 114 | 0 | 15,300 | 800,000 |
| [[item:IDName00004128\|Steel Sail Shield]] | Sail Shield | 9 | 69 | 165 | 0 | 21,800 | 1,000,000 |
| [[item:IDName00004130\|Golden Sail Shield]] | Sail Shield | 10 | 96 | 231 | 0 | 30,500 | 1,200,000 |
| [[item:IDName00004192\|Ram Proof Shield]] | Ram Proof | 1 | 3 | 0 | 20 | 555 | 1,300 |
| [[item:IDName00004194\|Light Ram Proof Shield]] | Ram Proof | 2 | 5 | 0 | 24 | 870 | 12,500 |
| [[item:IDName00004196\|Enhanced Ram Proof Shield]] | Ram Proof | 3 | 7 | 0 | 28 | 1,300 | 51,000 |
| [[item:IDName00004198\|Thickened Ram Proof Shield]] | Ram Proof | 4 | 11 | 0 | 32 | 2,025 | 127,000 |
| [[item:IDName00004200\|Reinforced Ram Proof Shield]] | Ram Proof | 5 | 15 | 0 | 36 | 2,790 | 245,000 |
| [[item:IDName00004202\|Iron Ram Proof Shield]] | Ram Proof | 6 | 21 | 0 | 40 | 4,200 | 400,000 |
| [[item:IDName00004204\|Alloy Ram Proof Shield]] | Ram Proof | 7 | 33 | 0 | 44 | 6,800 | 585,000 |
| [[item:IDName00004206\|Heavy Ram Proof Shield]] | Ram Proof | 8 | 48 | 0 | 48 | 10,400 | 800,000 |
| [[item:IDName00004208\|Steel Ram Proof Shield]] | Ram Proof | 9 | 69 | 0 | 52 | 16,150 | 1,000,000 |
| [[item:IDName00004210\|Golden Ram Proof Shield]] | Ram Proof | 10 | 96 | 0 | 56 | 24,400 | 1,200,000 |
<!-- /gen -->

- **Rams, grappling hooks and throwers:** a ram needs the Ramming stunt at its own level, a grappling hook or thrower the Grappling stunt. Hook and thrower (Greek Fire, Smoke) share one slot, the one with the hook: a ship carries one or the other. A fishing net, mines and the Sea Mermaid go in the three auxiliary slots (the round shields), one of each, in any order.
- **Fishing nets and mines** are on the shipyard's item tab.

## Repair

The shipyard repairs your ship for **2 silver per missing point** of hull and sails, plus the wear on the ram, the hook
and the armour. Repairs (and sailors) are free while you sail the starter ship. Hull and
sails of a level 1 ship are repaired free as well.

At sea, the Ship-building stunts Battle Repairing and Urgent Repair patch her up in combat (see
[[guide:sea-combat|Sea combat]]).

## Dyes and sails

At the shipyard you can paint the hull or bend on new sails in the dye window. You bring the materials yourself:
- **Hull:** 20 Paint, 20 of the main dye and 4 of each other dye.
- **Sails:** 4 to 24 dyes by pattern, plus 4 cloth of your ship's level (pirates drop it).

The dyes and the cloth count from your bag and your ship's hold. Alchemists and item sellers of some ports sell the dyes
(5,000 silver each) and Paint (20,000), each port its own colours. Shipyards don't sell them. Every ship can be painted,
the starter ship too.

<!-- gen:sea-dyes -->
| Colour | Part | Silver | Paint and dyes | Cloth |
|---|---|---|---|---|
| Hull colour 1 | Hull | 300 | 20 x Paint, 20 x Black Dye, 4 x Blue Dye, 4 x Green Dye, 4 x Red Dye, 4 x White Dye, 4 x Yellow Dye | - |
| Hull colour 2 | Hull | 300 | 20 x Paint, 20 x Red Dye, 4 x Black Dye, 4 x Blue Dye, 4 x Green Dye, 4 x White Dye, 4 x Yellow Dye | - |
| Hull colour 3 | Hull | 300 | 20 x Paint, 20 x Yellow Dye, 4 x Black Dye, 4 x Blue Dye, 4 x Green Dye, 4 x Red Dye, 4 x White Dye | - |
| Blue strip sail | Sails | 200 | 4 x Blue Dye | 4 x cloth of the ship's level |
| Yellow sail with red grid | Sails | 200 | 8 x Yellow Dye, 4 x Red Dye | 4 x cloth of the ship's level |
| Blue strip sail with red cross | Sails | 200 | 4 x Blue Dye, 4 x Red Dye | 4 x cloth of the ship's level |
| Tri-coloured sail | Sails | 200 | 4 x Red Dye, 4 x White Dye, 4 x Blue Dye | 4 x cloth of the ship's level |
| Dual-coloured sail with blue strip | Sails | 200 | 4 x Blue Dye, 4 x White Dye | 4 x cloth of the ship's level |
| Dual-colour on red sail | Sails | 300 | 8 x Red Dye, 4 x White Dye | 4 x cloth of the ship's level |
| Tri-colour on red sail | Sails | 300 | 8 x Red Dye, 4 x White Dye, 4 x Yellow Dye | 4 x cloth of the ship's level |
| Faithful cross | Sails | 500 | 8 x White Dye, 8 x Red Dye, 4 x Yellow Dye, 4 x Blue Dye | 4 x cloth of the ship's level |
| Royal crown | Sails | 500 | 8 x Blue Dye, 4 x Red Dye, 4 x Yellow Dye, 4 x White Dye | 4 x cloth of the ship's level |
| Mighty dragon | Sails | 500 | 8 x Red Dye, 8 x White Dye, 4 x Yellow Dye | 4 x cloth of the ship's level |
| Bleached sail | Sails | 150 | 4 x White Dye | 4 x cloth of the ship's level |
| Black sail | Sails | 150 | 4 x Black Dye | 4 x cloth of the ship's level |
<!-- /gen -->

The shipyard sells these supplies:

<!-- gen:sea-supplies -->
| Article | Price |
|---|---|
| Level 1 Timber | 2,000 |
| Pig Iron | 2,000 |
<!-- /gen -->

Colours are cosmetic only. A rebuild puts plain sails back on.

## Sailing EXP by ship

Every 10 s on the high seas with provisions aboard, your ship earns Voyage EXP for you and, while she is under way,
Maneuverability EXP for herself: half the Voyage EXP on a battle or merchant ship, all of it on an adventure ship. The rate
grows with her level, and adventure ships earn about three times as much Voyage EXP *(est.)*:

<!-- gen:sea-voyage-exp -->
| Ship level | Voyage EXP (battle / merchant) | Voyage EXP (adventure) | Maneuverability EXP (battle / merchant) | Maneuverability EXP (adventure) | Voyage EXP per hour (battle / merchant) |
|---|---|---|---|---|---|
| 0 (starter) | 50 | 50 | 5 | 5 | 18,000 |
| 1 | 103 | 309 | 51 | 309 | 37,080 |
| 2 | 232 | 695 | 116 | 695 | 83,520 |
| 3 | 371 | 1,113 | 185 | 1,113 | 133,560 |
| 4 | 511 | 1,533 | 255 | 1,533 | 183,960 |
| 5 | 651 | 1,952 | 325 | 1,952 | 234,360 |
| 6 | 771 | 2,312 | 385 | 2,312 | 277,560 |
| 7 | 891 | 2,672 | 445 | 2,672 | 320,760 |
| 8 | 1,011 | 3,032 | 505 | 3,032 | 363,960 |
| 9 | 1,130 | 3,391 | 565 | 3,391 | 406,800 |
| 10 | 1,250 | 3,751 | 625 | 3,751 | 450,000 |
| 11 | 1,250 | 3,751 | 625 | 3,751 | 450,000 |
| 12 | 1,250 | 3,751 | 625 | 3,751 | 450,000 |
<!-- /gen -->

Offshore waters and storms change these rates (see [[guide:sailing|Sailing]]).
