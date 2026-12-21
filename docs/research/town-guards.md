# Town guards (cities and docks)

Owner decision 2026-12-21: guards in the cities, docks and suburbs attack PvP-marked captains. This page records how the
server does it. Code: `Data/CityGuards.cs` (posts), `Sessions/ClientSession.Guards.cs` (talk, cursor, arrest),
`Sessions/World.cs` `TickMonsters` (sight, pursuit, leash), `Sessions/ClientSession.Pvp.cs` `CheckGuards` (entry),
`OpenVCO.Bots` (`WorldAtlas.GuardedTown`, `Navigator`, `LeaveGuardedTownBehaviour`). Rules: `PvpRules.Guard*`,
`TownGuards`, `GuardLeash`, `GuardPursuit` (rules.json "Pvp"). Player guide: docs/guides/pvp.md "City guards".
Tests: `tests/OpenVCO.Integration.Tests/TownGuardsTests.cs`.

## Sources

| What | Source | Label |
|---|---|---|
| Notorious captains are attacked by NPCs and put into prison | 2007 English FAQ ("notorious ... attacked by NPC and put into prison") | [2007] |
| Guard ranks and the guard gun | 0.70 namelist IDName00004994 Guard, 00004996 Soldier, 00004999 "Special Fire Gun for Guards" | [high: names] |
| Where the guards stand, their facing, who walks a beat | BBO 203 live survey (BBO-Atlas), `data/game/research-070/bbo/bbo_atlas_guards_070.csv`, `generated/guards.json` (commit 2e75c3d) | [bbo-live, high] |
| Guard stats | BBO-Atlas: every guard MaxHP 20,000, AT 2,000, DF 2,500; halved as BBO's land figures run at about twice 0.70's | [bbo-live / 2, owner decision] |
| Look | the BBO model of the post where it is in the 0.70 install (3202010, 3201011, 3201047, 3201043, 3205105 ...), else the region look (`GuardModelByGroup`); every guard holds the 0.70 Musket (4000191) with the long-gun stance (ActionSet 6), as the owner asked ("guards should hold a rifle") | [BBO] / [owner] |
| Sight, pursuit, leash, talk lines, the cursor rule | none | [estimate] |

No 0.70 scene places a guard and no period source describes town guards in detail; everything beyond the BBO posts is a
server rule.

## Placement

The 374 town posts of `generated/guards.json` (scenes xx001/xx002/xx011/xx012; the 27 suburb posts and the gate guess
are older, docs/pvp.md "City guards at the suburb gates") are installed by `CityGuards.InstallTownPosts` at load:

* only in guarded scenes (`PvpRules.Guarded`: not the prologue / test groups 1900 and 1999, not Tortue 1521);
* on open ground with room for the body (`SpawnGround.Check`: no wall, rock or trunk across the body, reachable from an
  entry of the scene, not floating or buried), moved at most `TownPostSlack` (3 m); the generator had already dropped
  the posts with no walk grid within 6 m (12 in Quanzhou Port and Zhigu Port, laid out differently in BBO);
* not inside a walk-in exit's trigger: BBO's gate guards flank the gate between city and port, so a guard standing in our
  (wider) exit steps out beside it (`ExitClearance` past the trigger's edge) or is skipped when there is no ground there;
* not on an NPC (1.5 m) and not on another guard (0.8 m);
* then the usual `SnapToOpenGround` pass as for every spawn.

Result (2026-12-21 data): **347 town guards in 41 towns, 27 posts skipped** (`CityGuards.LastTownReport`, printed by
`TownGuardsTests.Town_guards_stand_at_the_bbo_posts_of_the_cities_and_docks`):

| Reason | Posts |
|---|---|
| on an NPC (bank clerks, skill tutors, Ellery, Jone) | 10 |
| on another guard (two gate guards stepped out of an exit to one spot, or BBO posts side by side) | 9 |
| in an exit with no open ground beside it (Lisbon City/Port, Athens City, Istanbul Port, Beirut City, Alexander City, Madeira City/Port) | 8 |

(Counts by reason from the test output; the list is in the test log.) Each guard keeps BBO's facing and, where BBO saw it
walk 3 m or more, a beat of that size (at most 20 m); the rest hold their posts. Ids: 890000 up after the suburb guards.

## Behaviour

* **Honest captains**: a guard is not a monster to them. It is sent with SelectState 23 (the NPC talk cursor; the Unity
  client approaches and talks as with any NPC), a plain click opens the NPC dialogue with a short guard line and Goodbye,
  and nothing is attacked. The OpenVCO client library keeps guards in its NPC category (`Entity.IsCityGuard` tells them
  apart; bots never take one as prey).
* **Marked captains** (notoriety > 0: Pink after attacking an innocent captain, a city fleet or a guard; Red after a
  murder; pirates, except at Tortue), and captains with negative amity with the town's nation: the guard's SelectState
  for them is 1 (hostile), re-sent every second when a name changes colour (`RefreshGuardLook`). A guard that sees one
  within `GuardSight` (16 m, over the walk grid) sets on him ("Halt, in the name of the law!"), shoots from
  `GuardShotReach` (10 m) and follows him while he stays within `GuardPursuit` (24 m) of the guard.
* **Leash**: a guard more than `GuardLeash` (30 m) from its post lets go, walks back and sets on nobody until it is home.
  It also lets go of a captain who is no longer marked (Resipiscence, confession, arrest).
* **Heavy damage, no kill**: 10,000 HP, attack 1,000, defence 1,250 (level 80). With the Classic formula a shot takes
  about 900 HP from a middle-game captain (defence ~50-100), so a marked low-level captain is down in a few shots, and his
  own blows (attack 200: about 27 a hit) cannot fight through 10,000 HP. The shot that would knock him out arrests him
  instead (a quarter of his HP left, prison 1.5 s later, the usual term by notoriety).
* **Fightable**: a marked captain's click on a guard attacks it (no PK switch needed). An honest captain can attack a
  guard only with the force attack (Ctrl+click: the Interact's option byte); the first blow turns his name pink, and from
  then on the guard fights him. Guards give no EXP, silver or spoils.
* **Entering a town**: where town guards stand, a marked captain is no longer arrested at the gate; he is told "Guards
  keep this town ..." and the guards take him when they see him. In a guarded town where every BBO post was skipped (or
  with `TownGuards` off) the old arrest on entry stays. The arrest of a nation's enemy on entry (`CheckNationGuards`) is
  unchanged.

## Bots

* Bots are sessions like players: a marked bot in sight of a guard is shot and arrested the same way.
* A marked bot keeps out of guarded towns: the navigator fails a journey whose goal is one ("marked name: the guards of X
  would arrest") and routes round them (`WorldAtlas.Route` with `GuardedTown` avoided; no route = no journey).
* A marked bot that stands in a guarded town leaves it first (`LeaveGuardedTownBehaviour`, score 0.97, ahead of
  Resipiscence): to the nearest scene the guards do not keep, a suburb by land if there is one, else the sea.

## Tests

`TownGuardsTests`: posts placed (>= 80 % of the 374, all in guarded scenes, on the walk grid, never on an NPC, BBO stats
halved); an honest captain gets the talk cursor and a guard line and is never struck; a Pink captain walks into Athens
City without the gate arrest, is warned, gets the hostile cursor, is shot and arrested (not knocked out); a guard taken past
its leash lets go, walks back to its post and does not take the captain up again; a force attack turns an honest name
pink and the guard fights back; marked bots' routes avoid every guarded town. Adapted: `WorldGameplayRc10Tests`
(attacking a suburb guard is now a force attack: a plain click talks), `BboSpawnsTests` (guards stand in the suburbs and,
as town guards, in guarded towns).

## In-game check (Unity pass)

* A town guard in Athens City and Istanbul City: talk cursor and the guard line for a blue name; the musket in hand (the
  BBO models 3202010 / 3201011 may carry their own gun in the mesh: check that there are not two); facing.
* A pink name walking into Athens City: the warning, the attack cursor over the guards, the shots and the arrest.
* The gate guards beside the city/port exits: the door stays clickable.
* Frame rate in the busiest towns (Seoul Port 35 guards, London City 29, Hamburg City 23).

## Still open

* The Unity client's Force Attack sends a plain Interact (no option byte), so an honest captain cannot start a fight with a
  guard from the Command window; the server treats that click as talk. Client change if wanted: send option 1.
* A marked captain who keeps out of every guard's sight can still use a town's NPCs; BBO behaves the same as far as the
  survey shows. A stricter rule (service NPCs refuse a marked name) would be a new decision.
* Guard respawn (300 s), the guard lines and the leash/pursuit distances are estimates.
