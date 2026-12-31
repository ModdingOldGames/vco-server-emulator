---
id: exploration
title: Exploration and discoveries
category: Sea
order: 110
related: [guide:sailing, guide:treasure-maps, guide:ship-stats, guide:reputation, skill:SKILL_NAVIGATE]
summary: Find landmarks, creatures and plants at sea and ashore, have them authenticated for silver and reputation, and fill your exploration log.
---

# Exploration and discoveries

The world is full of things to discover: temples and waterfalls seen from the sea, rare plants and animals along the
coasts, shells on the beaches and creatures in the wilds. Each one you find goes into your logbook, gives
[[skill:SKILL_NAVIGATE|Navigation]] experience and leaves you a proof (usually a *Discovery Logbook*) that an
identifier pays silver and reputation for. Exploring is slow and steady by design: better telescopes and a more nimble
ship open the higher grades over a long career.

## What there is to discover

<!-- gen:exploration-kinds -->
| Kind | How many | Grades | Authentication pays |
|---|---|---|---|
| Sightings at sea (sparkles) | 1,108 | 1-10 | 1,155-25,470 silver |
| Land creatures | 90 | 1-11 | 597-2,996 silver |
| Land plants and landmarks | 20 | 1-9 | 400-2,526 silver |
| Ports (recorded on your first visit) | 41 | 1 | nothing (counts for tasks) |
| Beach shells | 42 | 1-10 | 500-2,437 silver |
| Art treasures (dug up, see Treasure maps) | 87 | 1-10 | see Treasure maps |
<!-- /gen -->

Every discovery has a **grade** from 1 to 10 (a few land finds are higher). The grade decides what you need to reach it,
how long the search takes and how much it pays.

## Sparkles at sea

Out on the world map, the nearest discovery you are able to find shows itself as a **sparkle** on the water when you
sail within about 24 units of it. A sparkle repeats about once a minute while you stay near and stops once you have
recorded that discovery. Sparkles only appear for discoveries your telescope and ship can reach (see below), so a quiet
sea can simply mean your equipment is not good enough yet.

A sparkle that flashes **twice in quick succession** is not a discovery but a flashing place with treasure map pieces;
see [[guide:treasure-maps|Treasure maps]].

## Sending out a search party

1. Sail to the sparkle and **stop the ship**. A moving ship cannot send anyone out.
2. Use **Discovery** on the At Sea tab of the Instruction window (Ctrl+A; drag it to the shortcut bar for quick use) and
   enter how many sailors to send. Typing `/explore` without a number sends half of your healthy crew.
3. Keep the ship still. The party searches the waters, or goes ashore if the find is on the coast. Any movement or a
   change of area calls the party back at once ("Exploration interrupted").
4. The party sends **nine reports** while it searches, then returns with the discovery or empty-handed.

The party goes for the sparkle you stopped at (within about 8 units of it), otherwise for the nearest discovery you can
reach within 45 units of the ship; the farther the ship is from it, the lower the chance (below). If a discovery in
reach is beyond your gear, you are told what telescope, ship level or Maneuverability it needs. If there is nothing at
all in reach, the party still goes out (and can meet the usual events) but comes back empty-handed, and the lookout
tells you the compass direction and distance of the nearest sparkle you can find. After each attempt you must wait 6
seconds before the next.

### How long it takes

More sailors search faster; higher grades take longer.

Search time = 120 s x (0.53 + 0.08 x grade + 0.015 x grade^2) / (sailors / 5)^0.26, at least 5 s *(est.)*

<!-- gen:exploration-search-time -->
| Grade | 5 sailors (s) | 10 sailors (s) | 20 sailors (s) | 50 sailors (s) | 100 sailors (s) |
|---|---|---|---|---|---|
| 1 | 75 | 63 | 52 | 41 | 34 |
| 2 | 90 | 75 | 63 | 49 | 41 |
| 3 | 109 | 91 | 76 | 60 | 50 |
| 4 | 131 | 109 | 91 | 72 | 60 |
| 5 | 157 | 131 | 109 | 86 | 72 |
| 6 | 186 | 155 | 130 | 102 | 85 |
| 7 | 219 | 183 | 153 | 120 | 101 |
| 8 | 256 | 213 | 178 | 140 | 117 |
| 9 | 296 | 247 | 206 | 163 | 136 |
| 10 | 340 | 284 | 237 | 187 | 156 |
<!-- /gen -->

### Will they find it?

The final roll depends on the grade and on how close to the sparkle you stopped, not on how many sailors went:

Chance = accuracy x (92 - 7 x (grade - 1) + 6 if a trail was found) x gear bonus, at most 98 % *(est.)*

- Accuracy is 100 % within 3 units of the sparkle, then drops by about 4.5 % per unit (10 units off: 68 %).
- Gear bonus: [[item:IDName00004404|Golden Compasses]] +50 % (needs Maneuverability 91),
  [[item:EspRes000419|Exploring Finger Ring]] +5 %, [[item:EspRes000420|Far-watching Necklace]] +5 %.

<!-- gen:exploration-chance -->
| Grade | At the sparkle | With a fresh trail | 10 units off | Golden Compasses |
|---|---|---|---|---|
| 1 | 92 % | 98 % | 63 % | 98 % |
| 2 | 85 % | 91 % | 58 % | 98 % |
| 3 | 78 % | 84 % | 53 % | 98 % |
| 4 | 71 % | 77 % | 48 % | 98 % |
| 5 | 64 % | 70 % | 44 % | 96 % |
| 6 | 57 % | 63 % | 39 % | 86 % |
| 7 | 50 % | 56 % | 34 % | 75 % |
| 8 | 43 % | 49 % | 29 % | 64 % |
| 9 | 36 % | 42 % | 25 % | 54 % |
| 10 | 29 % | 35 % | 20 % | 44 % |
<!-- /gen -->

An empty-handed party is normal; try again from the centre of the sparkle.

### What can happen during the search

Each report can bring news. Hazards get much more frequent with the grade: about 2.7 % of reports at grade 1, 10 % at
grade 5 and 32 % at grade 10 *(est.)*.

| Report | Effect |
|---|---|
| Sailors lost their way | sailors go missing for good |
| A fight broke out | some sailors die, some are wounded, some are treated on the spot |
| Wild animals / an accident | sailors are wounded |
| Provisions | the party brings back Provisions (more for higher grades) |
| A basket of fish | 1 Fish per basket |
| New recruits | 1 to grade + 1 sailors join your crew (if you have room) and point out a trail |
| A squall | from grade 3: hull and sails lose durability equal to the grade |
| A fresh trail | +6 to the final chance |
| A rescued chief | grade 10 only, very rare: the search succeeds for sure, and the chief gives 35,000 silver, 6 [[item:IDName00004701\|High-level Medic Kit]] and a [[item:IDName00000471\|High-Level Fighter Axe]] |

Casualties per hazard grow with the party size and the grade; worn gear that reduces sailor damage cuts them (up to
80 %). If the whole party is lost, send replacements before the next report or the search ends: type `/explore`
followed by a number (the Discovery button refuses while a party is out).
Wounded sailors recover with a medic kit used at sea: [[item:IDName00004697|Low-level Medic Kit]] treats 5,
[[item:IDName00004699|Secondary Medic Kit]] 15, [[item:IDName00004701|High-level Medic Kit]] 40. Every Shipyard Boss
sells all three.

## Telescopes, ship level and Maneuverability

Without a telescope you can only find grade 1 discoveries. Each grade above that needs three things at once: a
telescope of high enough level worn, a ship of high enough level, and enough ship Maneuverability (see
[[guide:ship-stats|Ship stats]]). A telescope is worn in one of the two badge slots, also beside a badge.

Each telescope also asks for a ship: it can only be put on while your flagship has the level and the Maneuverability in the
table below; its tooltip shows both, in red what is missing. If you change to a smaller ship, a telescope you wear stays in
its slot but does nothing until your ship can carry it again.

Blacksmiths and weapon stores in most cities sell all nine telescopes, from 300 silver for the plain Telescope to 73,100
for Starry Night. A telescope alone is not enough: on a level 1 ship even Starry Night shows you only grade 1, so buy
the next one when your ship is ready for it.

<!-- gen:exploration-grades -->
| Grade | Telescope | Ship level | Maneuverability | Sea discoveries | Authentication pays | Navigation EXP |
|---|---|---|---|---|---|---|
| 1 | none | 1 | 0 | 44 | 1,155-5,180 silver, 87-114 rep | 200 |
| 2 | level 1 | 2 | 11 | 56 | 1,733-8,820 silver, 97-140 rep | 800 |
| 3 | level 2 | 3 | 24 | 82 | 6,615-8,820 silver, 122-140 rep | 1,800 |
| 4 | level 3 | 4 | 31 | 151 | 7,718-14,018 silver, 130-187 rep | 3,200 |
| 5 | level 4 | 5 | 41 | 120 | 11,970 silver, 201 rep | 5,000 |
| 6 | level 5 | 6 | 51 | 128 | 14,670 silver, 241 rep | 7,200 |
| 7 | level 6 | 7 | 61 | 155 | 17,370 silver, 281 rep | 9,800 |
| 8 | level 7 | 8 | 71 | 118 | 20,070 silver, 321 rep | 12,800 |
| 9 | level 8 | 9 | 81 | 114 | 22,770 silver, 361 rep | 16,200 |
| 10 | level 9 | 9 | 91 | 112 | 25,470 silver, 401 rep | 20,000 |
| Pilot | level 2 | 3 | 21 | 28 | 5,180-7,718 silver, 114-130 rep | 800-1,800 |
<!-- /gen -->

- **Pilot finds** are a special group of grade 2-3 sightings: they need the Pilot telescope (level 2) or better, a
  level 3 ship and Maneuverability 21.
- **Grades 6 and 7** can also be reached with a ship one level smaller if your telescope is good enough (level 5 / 6) and your
  Maneuverability meets the grade's figure; such a ship then earns no Maneuverability experience from the find.
- **Grade 10:** Starry Night asks for a level 10 ship. A level 9 ship reaches grade 10 only with the Golden Compasses.

<!-- gen:exploration-telescopes -->
| Telescope | Level | Sees up to grade | Needs | Where to get it |
|---|---|---|---|---|
| [[item:IDName00004798\|Telescope]] | 1 | 2 | ship level 2, Maneuverability 11 | blacksmiths and weapon stores in 36 cities; reward of [[quest:92408\|Collecting Sea Shells]], [[quest:92602\|Historical Miniature]], [[quest:93002\|unveil the mystic old-aged veil]] ...; salvage from Drifters / Wreckage Drifters |
| [[item:IDName00004799\|Pilot]] | 2 | 3 | ship level 3, Maneuverability 21 | blacksmiths and weapon stores in 36 cities; reward of [[quest:91802\|Sending Information]], [[quest:92202\|Information Transfer]], [[quest:93302\|Information Transfer]]; salvage from Drifters / Wreckage Drifters |
| [[item:IDName00004800\|Guerrilla]] | 3 | 4 | ship level 4, Maneuverability 31 | blacksmiths and weapon stores in 36 cities; salvage from Wreckage Drifters |
| [[item:IDName00004801\|Look Over]] | 4 | 5 | ship level 5, Maneuverability 41 | blacksmiths and weapon stores in 36 cities; salvage from Wreckage Drifters |
| [[item:IDName00004802\|High Wind]] | 5 | 6 | ship level 6, Maneuverability 51 | blacksmiths and weapon stores in 36 cities; salvage from Wreckage Drifters |
| [[item:IDName00004803\|Nightingale]] | 6 | 7 | ship level 7, Maneuverability 61 | blacksmiths and weapon stores in 36 cities; Hilaire the General Merchant, Tortue City; salvage from Wreckage Drifters |
| [[item:IDName00004804\|Dawn]] | 7 | 8 | ship level 8, Maneuverability 71 | blacksmiths and weapon stores in 36 cities; Hilaire the General Merchant, Tortue City; salvage from Wreckage Drifters |
| [[item:IDName00004805\|Dark Pupil]] | 8 | 9 | ship level 9, Maneuverability 81 | blacksmiths and weapon stores in 36 cities; Hilaire the General Merchant, Tortue City; salvage from Wreckage Drifters |
| [[item:IDName00004806\|Starry Night]] | 9 | 10 | ship level 10, Maneuverability 91 | blacksmiths and weapon stores in 36 cities; salvage from Wreckage Drifters |
| [[item:IDName00004404\|Golden Compasses]] | 9 | 10 | Maneuverability 91; +50 % search chance | level 1 treasure (see Treasure maps) |
<!-- /gen -->

## Discoveries on land

- **Creatures.** Coming within a few steps of a catalogued creature, or killing one, records the sighting. The proof is a
  trophy from the animal itself: each kill has an 8 % chance to give it (35 % while a task needs it) until you hold one
  or have authenticated the creature *(est.)*.
- **Plants and landmarks** in the suburbs and on islands (Stonehenge, the Pyramid, the Taj Mahal and others): walk
  close to the site to record it, then type `/explore` there (1 SP) to collect the specimen.
- **City landmarks** (the Parthenon in Athens, the Blue Mosque in Istanbul and the Bullring in Seville) are sighted
  from the sea: sail towards the city on the world map. Starting a voyage or logging in next to a city does not count
  as approaching it. Go ashore and `/explore` at the landmark for the proof.
- **Beach shells.** Type `/explore` anywhere in a port or dock area (1 SP; 25 % per try *(est.)*), or try your luck
  with a fishing net at sea (6 % per catch *(est.)*). Each port has its own shell.
- **Ports** are recorded the first time you enter the city or harbour. They pay nothing but count for Adventurer
  Alliance assignments.

Treasures dug up with a treasure map are discoveries too; see [[guide:treasure-maps|Treasure maps]].

### Regional charts

Nine charts (for example the [[item:IDName00004379|Mediterranean East Coast Chart]]) are rewards of Adventurer Alliance
assignments. Right-click one to list the five unrecorded sea discoveries nearest its home port, with coordinates and
grade. The chart is not used up.

## Authentication

A discovery's proof goes into your bag (at sea: the bag's Article tab; keep a slot free, or the find waits until you
make room and explore again). Take it to an **identifier** and stand next to them:

- **Findings Authentication** hands in every proof you carry at once, except items a running task still needs.
- **Choose individual proof** lists your proofs with what each pays (a star marks task items) so you can hand in one.

Each discovery pays once. Sea discoveries also give your ship Maneuverability experience (5,000 x grade^2 on the find,
a quarter of that on authentication) if the ship's level meets the grade. If you lose a sea discovery's proof before authenticating it,
exploring at the same spot again (it no longer sparkles) recovers the record without paying the experience twice.

![Pascal's menu in Athens City with Findings Authentication](shot:exploration-authentication.png)

<!-- gen:exploration-identifiers -->
| Identifier | Where |
|---|---|
| [[npc:28212\|Charlotte, Authenticator]] | [[scene:1044002\|Aden Port]] |
| [[npc:28195\|Artes, Authenticator]] | [[scene:1032001\|Alexander City]] |
| [[npc:28196\|Geremi, Authenticator]] | [[scene:1034001\|Algiers City]] |
| [[npc:29248\|Coceres, Authenticator]] | [[scene:1008001\|Amsterdam City]] |
| [[npc:29108\|Pascal, Authenticator]] | [[scene:1024001\|Athens City]] |
| [[npc:28203\|Tyrja, Authenticator]] | [[scene:1016001\|Barcelona City]] |
| [[npc:28213\|Tony, Authenticator]] | [[scene:1047002\|Basra Port]] |
| [[npc:28215\|Zhang Ji Wen, Authenticator]] | [[scene:1058001\|Beijing City]] |
| [[npc:28197\|Bostany, Authenticator]] | [[scene:1030004\|Beirut Tavern]] |
| [[npc:28214\|Bass, Authenticator]] | [[scene:1048002\|Bombay Port]] |
| [[npc:28192\|Cathelin, Treasure Map Appraiser]] | [[scene:1041004\|Cape Town Tavern]] |
| [[npc:28209\|Grace, Authenticator]] | [[scene:1038002\|Dakar Dock]] |
| [[npc:28216\|Hideaki Yamamoto, Authenticator]] | [[scene:1056002\|Edo Dock]] |
| [[npc:28198\|Yacchini, Authenticator]] | [[scene:1018004\|Genoa Tavern]] |
| [[npc:28204\|Hagar, Authenticator]] | [[scene:1003001\|Hamburg City]] |
| [[npc:28199\|Axiom, Authenticator]] | [[scene:1026004\|Istanbul Tavern]] |
| [[npc:28210\|Hersk, Authenticator]] | [[scene:1037001\|Las Palmas City]] |
| [[npc:28205\|Dagama, Navigator]] | [[scene:1011002\|Lisbon Port]] |
| [[npc:29170\|Shakespeare, Playwright]] | [[scene:1007001\|London City]] |
| [[npc:28211\|Desio, Authenticator]] | [[scene:1036001\|Madeira City]] |
| [[npc:28217\|Chlosa, Authenticator]] | [[scene:1050002\|Malacca Port]] |
| [[npc:28218\|Father Louis Floresce, Authenticator]] | [[scene:1055002\|Nagasaki Dock]] |
| [[npc:28219\|Leeyee, Authenticator]] | [[scene:1053002\|Quanzhou Port]] |
| [[npc:28206\|Maxime, Authenticator]] | [[scene:1004001\|Reykjavik City]] |
| [[npc:28207\|Cervantes, Authenticator]] | [[scene:1012001\|Seville City]] |
| [[npc:28220\|Rokss, Authenticator]] | [[scene:1049002\|Sri Lanka Port]] |
| [[npc:28208\|Karen Kose, Authenticator]] | [[scene:1035001\|Stockholm City]] |
| [[npc:28221\|Valorca, Authenticator]] | [[scene:1045002\|Suez Port]] |
| [[npc:28223\|Mna, Reward Hunter]] | [[scene:1521004\|Tortue Tavern]] |
| [[npc:28222\|Aoniss, Authenticator]] | [[scene:1052002\|Tourane Port]] |
| [[npc:28200\|Marcela, Authenticator]] | [[scene:1033004\|Tripoli Tavern]] |
| [[npc:28201\|Galileo, Astronomer]] | [[scene:1022001\|Venice City]] |
<!-- /gen -->

## Rewards at a glance

- **Navigation experience** on discovery: 200 x grade^2 *(est.)*.
- **Ship Maneuverability experience**: 5,000 x grade^2 on discovery, and a quarter of it on authentication, when the
  ship's level is at least the grade (at most 9).
- **Silver and reputation** from the identifier (tables above; prices from regional 2007-2009 appraisal lists *(guide)*,
  the rest *(est.)*).
- **The Raider refit**: rebuilding into the level 11 Raider needs 100 grade 10 sea discoveries *(guide)*.

## The exploration log

The Voyage Log has an exploration page per region: Mediterranean, Northern Europe, Atlantic Coast, Africa, Indian Ocean,
Far East, New World and World Ocean. Each region scores points for:

| Entry | Goal | Points |
|---|---|---|
| Local hunts / Seasoned hunter / Master hunter | 25 / 250 / 2,500 kills in the region | 50 / 150 / 500 |
| Logs collected, Ore mined, Fishing catches | 50 each in the region | 100 each |
| Each discovery of the region | found | 25 x grade |
| Authenticated discoveries | 5 in the region | 100 |

Collect the region's rewards from any identifier ("Exploration rewards"); one milestone at a time, each once
*(est.)*:

| Points | Reward |
|---|---|
| 25 | 500 silver |
| 100 | 2,000 silver |
| 250 | 3 [[item:DJ007069\|Rare Gold]] |
| 500 | 8 Rare Gold |
| 1,000 | 20 Rare Gold |

Rare Gold buys superior jewels at the Gold Exchange Staff in Seville (see [[guide:instances|Instances and arenas]]).

The log can also set a course to a sea discovery you have not yet found.

## Adventurer Alliance assignments

The Adventurer Alliance Masters give discovery assignments: find and authenticate certain discoveries, visit ports or
bring specimens. Each needs a minimum ship Maneuverability, you can hold only one at a time and you can abandon it at the
master who gave it. Discoveries you authenticated before taking the assignment count.

<!-- gen:exploration-alliance -->
| Master | Where | Assignments | Maneuverability | Silver |
|---|---|---|---|---|
| [[npc:20205\|Khalid, Adventurer Alliance Envoy]] | [[scene:1032002\|Alexander Port]] | 9 | 1-40 | 6,000-80,000 |
| [[npc:109\|Vasilios, Adventurer Alliance Envoy]] | [[scene:1024001\|Athens City]] | 8 | 1-8 | 6,000-50,000 |
| [[npc:20189\|Nabil, Adventurer Alliance Envoy]] | [[scene:1030002\|Beirut Port]] | 8 | 1-8 | 6,000-50,000 |
| [[npc:20174\|Sevindik, Adventurer Alliance Envoy]] | [[scene:1026002\|Istanbul Port]] | 8 | 1-8 | 6,000-50,000 |
| [[npc:20546\|Rakotonirina, Adventurer Alliance Envoy]] | [[scene:1503001\|Madagascar]] | 1 | 1 | 2,400,000 |
| [[npc:20145\|Fabrizio, Adventurer Alliance Envoy]] | [[scene:1018002\|Genoa Port]] | 7 | 11-18 | 8,000-15,000 |
| [[npc:20219\|Uthman, Adventurer Alliance Envoy]] | [[scene:1033002\|Tripoli Port]] | 7 | 11-18 | 8,000-15,000 |
| [[npc:20159\|Zuane, Adventurer Alliance Envoy]] | [[scene:1022002\|Venice Port]] | 7 | 11-18 | 8,000-15,000 |
| [[npc:20235\|Yahya, Adventurer Alliance Envoy]] | [[scene:1034002\|Algiers Dock]] | 6 | 21-27 | 10,000-150,000 |
| [[npc:20130\|Narcis, Adventurer Alliance Envoy]] | [[scene:1016002\|Barcelona Port]] | 6 | 21-27 | 10,000-150,000 |
| [[npc:20099\|Duarte, Adventurer Alliance Envoy]] | [[scene:1011002\|Lisbon Port]] | 6 | 21-27 | 15,000-150,000 |
| [[npc:20115\|Diego, Adventurer Alliance Envoy]] | [[scene:1012002\|Seville Port]] | 6 | 21-27 | 15,000-150,000 |
| [[npc:20545\|Dimitrios, Adventurer Alliance Envoy]] | [[scene:1502001\|Thassos Island]] | 1 | 21 | 1,200,000 |
| [[npc:20069\|Evert, Adventurer Alliance Envoy]] | [[scene:1008001\|Amsterdam City]] | 5 | 31-37 | 18,000 |
| [[npc:20081\|Bernard, Adventurer Alliance Envoy]] | [[scene:1010001\|Bordeaux City]] | 5 | 31-38 | 18,000 |
| [[npc:20029\|Jasper, Adventurer Alliance Envoy]] | [[scene:1003002\|Hamburg Dock]] | 5 | 31-39 | 18,000 |
| [[npc:20058\|Toby, Adventurer Alliance Envoy]] | [[scene:1007002\|London Dock]] | 5 | 31-35 | 18,000 |
| [[npc:20263\|Alvaro, Adventurer Alliance Envoy]] | [[scene:1036002\|Madeira Suburb]] | 5 | 31-40 | 48,000-80,000 |
| [[npc:20014\|Ivar, Adventurer Alliance Envoy]] | [[scene:1001002\|Oslo Dock]] | 5 | 31-37 | 18,000 |
| [[npc:20044\|Pall, Adventurer Alliance Envoy]] | [[scene:1004002\|Reykjavik Dock]] | 5 | 31-36 | 24,000 |
| [[npc:20250\|Hakan, Adventurer Alliance Envoy]] | [[scene:1035002\|Stockholm Dock]] | 5 | 31-40 | 24,000 |
| [[npc:29500\|Ohitte]] | [[scene:1032999\|Alexander Suburb]] | 1 | 35 | 1,000,000 |
| [[npc:20302\|Ashitey, Adventurer Alliance Envoy]] | [[scene:1039002\|Accra Port]] | 5 | 41-48 | 60,000 |
| [[npc:20323\|Olivier, Adventurer Alliance Envoy]] | [[scene:1041002\|Cape Town Dock]] | 4 | 41-47 | 72,000 |
| [[npc:20290\|Bara, Adventurer Alliance Envoy]] | [[scene:1038002\|Dakar Dock]] | 5 | 41-47 | 60,000 |
| [[npc:20278\|Leandro, Adventurer Alliance Envoy]] | [[scene:1037002\|Las Palmas Port]] | 4 | 41-45 | 48,000 |
| [[npc:20315\|Nkembo, Adventurer Alliance Envoy]] | [[scene:1040002\|Luanda Port]] | 5 | 41-46 | 72,000 |
| [[npc:20362\|Umar, Adventurer Alliance Envoy]] | [[scene:1044002\|Aden Port]] | 3 | 51-55 | 240,000 |
| [[npc:20398\|Ahmad, Adventurer Alliance Envoy]] | [[scene:1047002\|Basra Port]] | 3 | 51-55 | 300,000 |
| [[npc:20350\|Awale, Adventurer Alliance Envoy]] | [[scene:1043002\|Mogadishu Port]] | 3 | 51-55 | 180,000 |
| [[npc:20339\|Shabani, Adventurer Alliance Envoy]] | [[scene:1042002\|Mozambique Port]] | 3 | 51-55 | 180,000 |
| [[npc:20387\|Bakr, Adventurer Alliance Envoy]] | [[scene:1046002\|Muscat Port]] | 3 | 51-55 | 60,000 |
| [[npc:20376\|Sharif, Adventurer Alliance Envoy]] | [[scene:1045002\|Suez Port]] | 3 | 51-55 | 240,000 |
| [[npc:20410\|Malhar, Adventurer Alliance Envoy]] | [[scene:1048002\|Bombay Port]] | 3 | 61-69 | 540,000 |
| [[npc:20435\|Ujang, Adventurer Alliance Envoy]] | [[scene:1050002\|Malacca Port]] | 3 | 61-68 | 540,000 |
| [[npc:20446\|Sura, Adventurer Alliance Envoy]] | [[scene:1051002\|Semarang Port]] | 3 | 61-68 | 630,000-1,080,000 |
| [[npc:20423\|Punchi Rala, Adventurer Alliance Envoy]] | [[scene:1049002\|Sri Lanka Port]] | 3 | 61-67 | 540,000 |
| [[npc:20459\|Phan Van Hoa, Adventurer Alliance Envoy]] | [[scene:1052002\|Tourane Port]] | 3 | 62-69 | 540,000 |
| [[npc:29502\|Icarus, Tower Guard]] | [[scene:1011001\|Lisbon City]] | 1 | 69 | 2,000,000 |
| [[npc:20470\|Zeng Wanfu, Adventurer Alliance Envoy]] | [[scene:1053002\|Quanzhou Port]] | 3 | 71-75 | 540,000-720,000 |
| [[npc:20536\|Li Guocai, Adventurer Alliance Envoy]] | [[scene:1058001\|Beijing City]] | 3 | 72-77 | 1,080,000-2,160,000 |
| [[npc:20510\|Jirobei, Adventurer Alliance Envoy]] | [[scene:1056002\|Edo Dock]] | 3 | 73-79 | 1,080,000-2,160,000 |
| [[npc:20527\|Feng Shixiong, Adventurer Alliance Envoy]] | [[scene:1057002\|Zhigu Port]] | 3 | 73-79 | 1,080,000 |
| [[npc:20496\|Yohei, Adventurer Alliance Envoy]] | [[scene:1055002\|Nagasaki Dock]] | 3 | 81-88 | 1,080,000-2,160,000 |
| [[npc:20483\|Gang Bokdong, Adventurer Alliance Envoy]] | [[scene:1054001\|Seoul Port]] | 3 | 81-87 | 2,160,000 |
<!-- /gen -->

## Tips

- Raise Maneuverability early: it gates every grade above 1, and discoveries themselves train it.
- Send a full party for high grades to shorten the search, but carry medic kits: hazards hit large parties hardest.
- Stop right on the sparkle. Ten units off costs about a third of your chance.
- Hand proofs in one at a time when a task also asks for them.
