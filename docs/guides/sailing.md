---
id: sailing
title: Sailing
category: Sea
order: 100
related: [guide:ship-stats, guide:sea-combat, guide:exploration, guide:trading, skill:SKILL_NAVIGATE]
summary: Leaving port, the world map, offshore waters, provisions, storms, sea traffic and Voyage EXP.
---

# Sailing

Sailing is how you trade, explore and fight, and it is how you train [[skill:SKILL_NAVIGATE|Voyage]], the skill
every ship asks for. Voyages are meant to take time: plan your provisions, watch the weather and keep an eye out for
pirates.

## Before you leave

To put to sea you need three things:

- **A seaworthy ship.** A ship that sank comes back with 1 hull point and must be repaired at the Shipyard Boss
  before she can sail.
- **Sailors.** Hire them at the Docker's or the Tavern Keeper's **Sailors** menu for 150 silver each (free while you
  sail the starter ship). Treating a wounded sailor costs 75 at the Docker and 37 at a tavern.
- **Provisions** for at least two days. Buy [[item:IDName00004590|Provision]] from the Docker ("Buy provisions"). They
  go straight to the Article page of your ship. Ship chests give that page more slots (see [[guide:banking|Space aboard]]).

Then talk to the Docker, for example [[npc:120|the Docker of Athens]] in [[scene:1024002|Athens Port]], and choose
**Set sail**:

- **High Sea** takes you straight out to the world map.
- **Offshore** takes you into the port's own coastal waters, for example [[scene:1024003|Athens Offshore]].

You can't leave within 30 s of being attacked. Without enough provisions the Docker refuses with "Not enough
provisions to set sail".

![The Docker's Set sail menu in Athens Port](shot:sailing-docker.png)

## Provisions

Your crew eats on the high seas (the world map). In offshore waters, sea battles and battlefields it does not eat.

- The crew has a meal every 30 s. A game day lasts 24 real minutes, so that is 48 meals a game day.
- At full sail a meal costs 1 provision per sailor, wounded ones included (as in BBO).
- With the sails lowered the crew eats less, down to about a tenth at the lowest sail or at anchor.
- You need six full-sail meals aboard to set sail.

Example: a crew of 15 sailors eats 15 provisions a meal at full sail. That is 30 a minute. You need 90 aboard to leave
port, and 300 last ten minutes on the high seas. A provision weighs 0.1, so 300 weigh 30. A new captain starts with 300.

The ship sheet shows the provisions aboard and how many "days" they last; as in BBO a day there is two meals (one minute
at full sail). You are warned when less than two of them are left, and again when it runs out. A crew without provisions starves:

- the ship crawls at the minimum speed;
- you earn no Voyage EXP, except while sailing through a storm;
- the sailors fall sick, and two of them are wounded every 30 s.

## The world map

The high seas are two world charts: [[scene:1000001|High Seas (West)]] and [[scene:1000003|High Seas (East)]]. You
sail between them around the Cape of Good Hope or through the Magellan Strait.

- **Click the sea** to sail there. Your ship steers around land by herself and stops at the coast if you click on land.
- **Ports** are marked with an anchor ring at the harbour, and with a beacon over the town if the port has an offshore
  dock.
  - Click the **beacon**: you sail up and put in directly at the port's dock.
  - Click the **ring**: you sail up and enter the port's offshore waters.
- **Auto Navigate** (Ctrl+N on the high seas) sails you to a port you choose and stops beside its Docker. It stops at
  once if pirates appear, you are hit or you give an order of your own.

![The sea chart with its ports](shot:sailing-world-map.png)

![Leaving Athens Port for the high seas](shot:sailing-high-seas.png)

## Offshore waters and docking

Most ports have offshore waters in front of them. This is where you find most sea battles, the mining waters and the
fishing grounds.

The two ways out are marked by gates on the water: **Go ashore** at the harbour mouth, and **To the high seas**. Sail
into one and a window asks you to choose:
- **Go to the Dock** puts in at the port.
- **Go to the Open Sea** takes you out to the world map.

You can also click the pier in front of the port wall to sail there and dock.

The **Leave** button takes you to the open sea from anywhere in the scene. It is greyed out:
- within 30 s of being attacked;
- during a boarding fight.

The port you last left is remembered. If your ship is lost, you come back there.

## Speed at sea

Your speed depends on your sails, crew and cargo:
- set the sail bar higher to go faster;
- keep the sails mended;
- keep enough healthy sailors;
- don't fill the hold past 70% of your load.

The full formula is in [[guide:ship-stats|Ships and their stats]].

### Wind

The wind changes your speed, as in BBO. The HUD shows its strength ("Wind Power Level") and the minimap arrow shows
where it blows.
- On the world map the wind level is 5 to 9 and changes by one every minute or two. Level 6 is your normal speed; each
  level adds or takes a sixth (level 5: five sixths, level 8 and 9: a third more).
- Sailing with the wind is up to 23% faster, across it normal, against it up to 23% slower.
- The direction holds for many hours.
- In offshore waters and sea battles the wind is a steady level 7 from one direction; only your course against it counts.

On average over all courses a voyage takes about as long as before (0.8% longer). Against a level-5 wind a leg can take
half as long again; before a strong wind it is two thirds faster.

## Weather and storms

The weather is fair across the world, and day and night follow the game clock. The weather that matters is the
**storm**, which happens only on the world map.

- **When:** after 10 minutes on the world map without a storm, there is a 4% chance each minute you sail that one
  gathers *(est.)*.
- **Warning:** dark clouds and lightning gather ahead of you, on your course. Steer clear and the storm breaks up after
  90 s.
- **Caught:** sail into it and every 5 s your hull loses 2% and your sails 3% of their maximum, and each time there is
  a 35% chance that a sailor is wounded *(est.)*. At anchor you suffer only 30% of that. A storm can sink you.
- **Escape:** hold one course (within 30°) for 2 minutes, or lie still for 3 minutes.
- **Reward:** Voyage EXP is doubled while you sail through a storm, even without provisions *(guide)*. At anchor you
  earn the normal rate.

Figureheads with storm resistance soften the damage.

![A storm warning in the chat: keep away from the storm](shot:sailing-storm.png)

## Sea traffic

You are not alone at sea. The nations' trade ships, armed merchant convoys, patrols and frigates sail the world maps.
There are more of them by day. At night (18:00-05:00 game time) fewer sail, and smugglers come out *(guide)*. They leave
you alone unless you attack them, carry notoriety, or are on bad terms (negative amity) with their nation. Attacking them
has a cost in amity and notoriety (see [[guide:sea-combat|Sea combat]]).

Pirates may turn up while you sail, more often when you carry trade goods. You may fight, flee or pay them off (see
[[guide:sea-combat|Sea combat]]). Drifting wrecks can be salvaged for whatever they still hold.

## Voyage EXP

Every 10 s at sea you earn Voyage EXP, and your ship earns Maneuverability EXP.

- **On the high seas** you earn Voyage EXP even at anchor, as long as your crew has provisions. Your ship earns
  Maneuverability EXP only while she is under way: half of the Voyage EXP on a battle or merchant ship, all of it on an
  adventure ship. The amount depends on your ship's level and class, as the table below shows. Adventure ships earn the
  most.
- **In offshore waters** you earn it only while moving (with provisions aboard), and always at the starter rate: 50
  Voyage and 5 Maneuverability EXP.
- **Sailing through a storm** doubles the rate.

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

Sea discoveries also train Voyage and your ship. See [[guide:exploration|Exploration]].
