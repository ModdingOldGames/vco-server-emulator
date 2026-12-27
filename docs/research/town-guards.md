# Town guards (cities and docks)

Owner decision 2026-12-21: guards in the cities, docks and suburbs attack PvP-marked captains. This page records how the
server does it. Code: `Data/CityGuards.cs` (posts), `Sessions/ClientSession.Guards.cs` (talk, cursor, arrest),
`Sessions/World.cs` `TickMonsters` (sight, pursuit, leash), `Sessions/ClientSession.Pvp.cs` `CheckGuards` (entry),
`OpenVCO.Bots` (`WorldAtlas.GuardedTown`, `Navigator`, `LeaveGuardedTownBehaviour`). Rules: `PvpRules.Guard*`,
`TownGuards`, `GuardLeash`, `GuardPursuit` (the defaults in `src/VoyageCentury.Core/Data/PvpRules.cs`; rules.json has no "Pvp" section, though one would override them). Player guide: docs/guides/pvp.md "City guards".
Tests: `tests/OpenVCO.Integration.Tests/TownGuardsTests.cs`.

## Sources

| What | Source | Label |
|---|---|---|
| Notorious captains are attacked by NPCs and put into prison | 2007 English FAQ ("notorious ... attacked by NPC and put into prison") | [2007] |
| Guard ranks and the guard gun | 0.70 namelist IDName00004994 Guard, 00004996 Soldier, 00004999 "Special Fire Gun for Guards" | [high: names] |
| Where the guards stand, their facing, who walks a beat | BBO 203 live survey (BBO-Atlas), `data/game/research-070/bbo/bbo_atlas_guards_070.csv`, `generated/guards.json` (commit 2e75c3d) | [bbo-live, high] |
| Guard stats | BBO-Atlas: every guard MaxHP 20,000, AT 2,000, DF 2,500; halved as BBO's land figures run at about twice 0.70's | [bbo-live / 2, owner decision] |
| Look | one soldier per city ("Looks" below); every guard holds the 0.70 Musket (4000191) with the long-gun stance (ActionSet 6), as the owner asked ("guards should hold a rifle") | [BBO] / [owner] |
| Sight, pursuit, leash, talk lines, the cursor rule | none | [estimate] |

No 0.70 scene places a guard and no period source describes town guards in detail; everything beyond the BBO posts is a
server rule.

## Placement

The 370 town posts of `generated/guards.json` (scenes xx001/xx002/xx011/xx012; the 27 suburb posts and the gate guess
are older, docs/pvp.md "City guards at the suburb gates") are installed by `CityGuards.InstallTownPosts` at load:

* only in guarded scenes (`PvpRules.Guarded`: not the prologue / test groups 1900 and 1999, not Tortue 1521);
* on open ground with room for the body (`SpawnGround.Check`: no wall, rock or trunk across the body, reachable from an
  entry of the scene, not floating or buried), moved at most `TownPostSlack` (3 m); the generator had already dropped
  the posts with no walk grid within 6 m (12 in Quanzhou Port and Zhigu Port, laid out differently in BBO) and four rows
  that list a guard a second time (the same spot within 0.5 m with another facing; the first row stays);
* not inside a walk-in exit's trigger: BBO's gate guards flank the gate between city and port, so a guard standing in our
  (wider) exit steps out beside it (`ExitClearance` past the trigger's edge) or is skipped when there is no ground there;
* not on an NPC (1.5 m) and not on another guard (0.8 m);
* then the usual `SnapToOpenGround` pass as for every spawn.

Result (2026-12-21 data): **347 town guards in 41 towns, 23 posts skipped** (`CityGuards.LastTownReport`, printed by
`TownGuardsTests.Town_guards_stand_at_the_bbo_posts_of_the_cities_and_docks`):

| Reason | Posts |
|---|---|
| on an NPC (bank clerks, skill tutors, Ellery, Jone) | 10 |
| on another guard (two gate guards stepped out of an exit to one spot, or BBO posts side by side) | 5 |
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
  instead (since 2026-12-26 he falls and lies there under arrest until he presses "To the prison", at the latest after 60 s;
  the usual term by notoriety, docs/pvp.md).
* **Fightable**: a marked captain's click on a guard attacks it (no PK switch needed). An honest captain can attack a
  guard only with the force attack (Ctrl+click: the Interact's option byte); the first blow, also one that misses, turns his name pink, and from
  then on the guard fights him. Guards give no EXP, silver or spoils.
* **Entering a town**: where town guards stand, a marked captain is no longer arrested at the gate; he is told "Guards
  keep this town ..." and the guards take him when they see him. In a guarded town where every BBO post was skipped (or
  with `TownGuards` off) the old arrest on entry stays. The arrest of a nation's enemy on entry (`CheckNationGuards`) is
  unchanged.

## Patrols

Owner decision 2026-12-21: besides the standing posts, guards walk the streets and docks. Code: `Data/CityGuards.Patrols.cs`
(layout at load), `Sessions/World.Patrol.cs` (walking), rules `PvpRules.GuardPatrols` and `Patrol*` (`PvpRules.cs` defaults; no "Pvp" section in rules.json). No data
file: the loops are laid out from the walk grid at load (about 0.2-0.3 s for all towns, in parallel). Tests:
`tests/OpenVCO.Integration.Tests/GuardPatrolTests.cs`.

* **Where**: every settled town with town guards (39 of the 41 scenes, 2026-12-21 data): 84 loops, 123 guards. One loop per `PatrolArea`
  (9,000 m²) of the town's reachable walk grid, at least 2, at most 4.
* **Stops**: the walk-in gates (just inside the exit, out of its trigger), the quays (beside the sail point), the market
  squares (two or more NPCs within 12 m of one another), open squares (5 m to the nearest wall, where NPCs or exits are within
  30 m: an empty field at the map's edge is no square) and, in quarters with no square, a wide street among NPCs. A stop has
  room for the body and is reachable from the scene's entries. The stops are shared out among the loops by seeds as far apart as
  possible, so the loops cover different quarters; 2-5 stops a loop, 40-420 m long; no two loops with the same stops.
* **Legs**: A* over the walk grid, dearer within 3 m of a wall (the patrol keeps to the middle of the street), round NPCs and
  standing guards (1.5 m) and the exit triggers; smoothed into straight legs that stay on open ground and no nearer a wall than
  the cells they replace.
* **Walking**: 1.2 m/s, a calm stroll like the townsfolk (TownLife walkers 1.0-1.45 m/s; below the monsters' 1.4 m/s walk),
  legs of up to 3 s that last whole seconds so the next leg follows on the next monster tick without a stop; rounding a leg to
  whole seconds makes it at most 8 % faster (rc10 fix: it was up to a quarter, and with the pair's catch-up up to ~2 m/s). The
  Unity client plays the walk clip at the guard's real speed (EntityView, as TownLife does), so the stride matches the ground.
  The chase is unchanged; at each stop a pause of 3-7 s with a look to one side and then the other.
* **Pairs**: every second loop is walked by two, the second (a "Soldier") 1.6 m behind along the loop; he stands and looks with
  the first and catches up at 1.15x pace after a fight.
* **Start**: two loops may share a stop, so a loop starts at its first stop that is at least 5 m (`PatrolStartGap`) from
  every patrol guard already placed in the town (else at the stop farthest from them): no two guards begin on one spot.
* **Each other**: a patrol waits while a guard of another loop stands on its next leg (the lower id goes first; after 2 or 6
  seconds either goes on, so two cannot block a narrow pier for good). Townsfolk (client TownLife) already step round guards,
  which the client counts as NPCs.
* **Fighting**: the same rules as the posts (sight, shots, pursuit, arrest, force attack, no EXP). The leash is measured from
  the point of the loop where the patrol left it; it walks back there and goes on along the loop. After a death it comes back
  at its start on the loop. Same model, musket and long-gun stance as the posts (client 5a2fcef grip).
* Like every monster, a patrol moves only while a player is in its scene; one packet per leg (about one every 3 s a guard).
* **Settled ground** (docs/city-life.md "Settled ground"): patrols only in settled towns (not the Corsica and Crete Bandit
  Camps, whose BBO posts stand), and no loop enters a monster zone (spawn point + beat + aggro reach + 5 m).



* Bots are sessions like players: a marked bot in sight of a guard is shot and arrested the same way.
* A marked bot keeps out of guarded towns: the navigator fails a journey whose goal is one ("marked name: the guards of X
  would arrest") and routes round them (`WorldAtlas.Route` with `GuardedTown` avoided; no route = no journey).
* A marked bot that stands in a guarded town leaves it first (`LeaveGuardedTownBehaviour`, score 0.97, ahead of
  Resipiscence): to the nearest scene the guards do not keep, a suburb by land if no guards stand at its gate
  (`WorldAtlas.GuardedGate`), else the sea, from a city through its own dock. Before 2026-12-26 every pink bot of Athens
  went to the suburb and was arrested at its gate within two seconds.
* It repents (`RepentBehaviour`) only 40 m or more from every guard it sees or knows a post of (`WorldAtlas.GuardPosts`), else
  it walks to such a spot first, not past a guard, a beast or an exit; a guard within 26 m makes it break off and move on.
  Without a way out (no ship) it does so in a quiet corner of the town. A patrol round a corner may still catch it.
  Test: `BotRepentTests`.

## Tests

`GuardPatrolTests`: every town with guards has 1-4 loops (most at least two, some walked by pairs); every corner reachable and
every leg on open ground; no point of a loop within 0.9 m of an NPC or standing guard or inside an exit trigger; a loop closes
and passes its stops in turn; in Athens City a pair walks its loop (on it, on the grid, together, at walking pace); a patrol
taken past its leash lets go, walks back to its loop and goes on from there.

`TownGuardsTests`: posts placed (>= 80 % of the 370, all in guarded scenes, on the walk grid, never on an NPC, BBO stats
halved); an honest captain gets the talk cursor and a guard line and is never struck; a Pink captain walks into Athens
City without the gate arrest, is warned, gets the hostile cursor, is shot and arrested (not knocked out); a guard taken past
its leash lets go, walks back to its post and does not take the captain up again; a force attack turns an honest name
pink and the guard fights back; marked bots' routes avoid every guarded town. Adapted: `WorldGameplayRc10Tests`
(attacking a suburb guard is now a force attack: a plain click talks), `BboSpawnsTests` (guards stand in the suburbs and,
as town guards, in guarded towns).

## Looks

One city, one soldier: posts, patrols, gates and suburb (`GuardLooks`). A city where BBO shows guards keeps the model most of
its posts have [bbo-live]; the others take the soldier of their culture (`PvpRules.GuardModelByCulture`, the culture from
`data/game/town-chatter.json` "Cities"). Until 2026-12-23 patrols and gates went by region: red coats walked Istanbul.
The night watch among the townsfolk took one of five European coats at random until 2026-12-24 (a red coat in Oslo); it now wears
the city's look as well (`TownLife.WatchOf`, script "TownWatch").

| Culture | Model | Cities | Basis |
|---|---|---|---|
| north, atlantic, mediterranean | 3201011 blue coat | Oslo, Lisbon, Seville, Barcelona, Genoa, Madeira, Las Palmas; Reykjavik by culture | [bbo-live] |
| | 3201047 red coat | London, Venice, Athens, Stockholm | [bbo-live] |
| | 3201043 / 3201044 / 3201046 | Hamburg / Bordeaux / Amsterdam | [bbo-live] |
| ottoman, maghreb, arabia | 3202010 | Istanbul, Beirut, Alexandria, Tripoli, Algiers; Basra by culture | [bbo-live] |
| africa | 3205009 | Cape Town, Mogadishu | [BBO] Dakar Dungeon Guards |
| india | 3205130 | Bombay | [estimate], picked by eye |
| southeast | 3206129 | Semarang | [estimate], picked by eye |
| china | 3205024 | Quanzhou | [bbo-live] |
| korea | 3205105 | Seoul; Jejudo and Ulleung by culture | [bbo-live] |
| japan | 3205042 | Nagasaki, Edo | [bbo-live] |

The camps of Corsica and Crete have no culture and keep the model of each post. 3205105 has a pike in its own mesh, so it shows
no musket: he runs up to melee reach (2.5 m) and thrusts there, with the strength and leash of the others (`PvpRules.GuardPikeModels`). Test: `GuardLooksTests`.

## In-game check (Unity pass)

* A town guard in Athens City and Istanbul City: talk cursor and the guard line for a blue name; the musket in hand (the
  BBO models 3202010 / 3201011 may carry their own gun in the mesh: check that there are not two); facing.
* A pink name walking into Athens City: the warning, the attack cursor over the guards, the shots and the arrest.
* The gate guards beside the city/port exits: the door stays clickable.
* Frame rate in the busiest towns (Seoul Port 35 guards, London City 29, Hamburg City 23).
* Patrols: walking pace and clip, no sliding or stutter between legs, the look to each side at a stop, pairs together, no
  walking through stalls, NPCs, other guards or townsfolk; one taken on a chase walks back to its loop and walks on.

## Still open

* The Unity client's Force Attack sends a plain Interact (no option byte), so an honest captain cannot start a fight with a
  guard from the Command window; the server treats that click as talk. Client change if wanted: send option 1.
* A marked captain who keeps out of every guard's sight can still use a town's NPCs; BBO behaves the same as far as the
  survey shows. A stricter rule (service NPCs refuse a marked name) would be a new decision.
* Guard respawn (300 s), the guard lines and the leash/pursuit distances are estimates.
