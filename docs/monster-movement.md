# How monsters walk in the suburbs

Peaceful and aggressive monsters in the suburbs of the cities (scenes 1001999 to 1060999) walk after recorded BBO movements.
Dungeons, adventure islands (also Crete and Corsica Inland), guards, escorts and bosses keep the older, simpler wandering
(`MonsterWanderRadius`, `MonsterWalkSpeed`, one leg every 6 to 16 seconds at most).

## Sources

* Recorded BBO positions, about one a second, 6 to 18 observed minutes per kind. BBO is a later version of the same game: nothing
  here proves how 0.70 moved its monsters.
* A 75 second video of a BBO client (rams, goats and reindeer by a city wall). Only a cross-check: the ram walks straight at
  roughly 1.5 to 2 m/s, turns quickly without stopping and then stands.

| | BBO recordings | Here | Confidence |
|---|---|---|---|
| Walking speed | 2.2 m/s, 44 % of the player's run (5.0) | 1.8 m/s (run 4.0) | good |
| Hare, hedgehog | 0.5 m/s | 0.4 m/s | good |
| Share of time walking | 25 to 38 %, slow kinds 51 to 58 % | 30 to 36 %, slow kinds 43 to 53 % (simulated) | medium |
| Length of a leg | planned 6 to 7 m in the median, one in ten over 15 m | 1 m + exponential, mean 7 m, at most 8 s | medium |
| Pauses | about half 0 to 1 s, the rest mostly 3 to 16 s | 58 % 0 to 3 s, 42 % 5 to 20 s | medium |
| Direction | any, straight legs | the same | good |
| Distance from the spot | levels off at about 30 m | peaceful 12 m, aggressive 7 m | medium to low |
| Neighbours | only a slight tendency to go together | independent | low |
| Chase | 4.3 m/s, scaled 3.4 | 3.5 m/s, unchanged | good |

The way home after a chase was hardly ever recorded, so it is unchanged. The radius stays below BBO's on purpose: a simulation
of all suburbs gives about 1 % fewer kills in 15 minutes for peaceful animals with these rules and no change for aggressive monsters; an earlier run with 20 m gave 4 to 5 % fewer, and aggressive monsters at more than 7 m would reach
arrival points that are safe now. The bellwethers of Alexandria would lose about 6 % at 12 m, so they roam 9 m (3 % fewer;
`SuburbRoamGrounds`). These are figures of a simple simulation, not of the running server.

## Server

`World.Wander` -> `Roam` (Sessions/World.Wander.cs): a leg starts where the monster stands, ends inside its radius
(`CombatRuleSet.RoamOf`, also used by the monster zones that keep townsfolk and patrols away) and needs open ground all the way:
no water, wall or cliff. One packet per leg, only in scenes with a player.

## Client

The walk clip runs at the rate that keeps the feet on the ground (World/StrideSpeed.cs): the pace a clip was drawn for is measured
once from the lowest foot of the player's own 0.70 files, and the rate stays between 0.3 and 2.2. Measured paces: wolf 2.0, coyote
1.6, pheasant 1.3, bellwether 1.0, reindeer 0.9, red fox 0.8, goat 0.6, hare 0.4 m/s. The kinds with a short stride therefore walk
slower than BBO's 2.2 x 0.8 (`SuburbSlowWalkers`). Bees, frogs and toads have no steady step and keep the clip's own rate.
A strolling monster turns at 360 degrees a second.

Seen in the game on 2026-12-25: bellwethers walk 29 to 39 % of the time at up to 2 m/s, hares at 0.4 m/s, bull frogs at 0.75 m/s.

Feet, measured from the bones frame by frame: a planted foot moves less than about 0.3 m/s at 1.8 m/s (bellwether, reindeer,
pheasant, robber). Only feet that go back count for a clip's pace: a bear's front paws brush the ground on their way forward.
Frogs and toads hop: they are drawn still while they sit on the ground and cover their way in the air (StrideSpeed.HopLead);
the server keeps an even pace. Bees, bats and the scorpion's four-frame scuttle keep the clip's own rate.

# How monsters notice and follow in the dungeons

Server: `World.Follow.cs`, values in `rules.json` under `Combat.Follow` (`FollowRules`), tests `MonsterFollowTests`. Source: BBO
recordings up to 2026-12-29 (6,787 sightings, 2,747 chases). A chase is counted from the first run towards the player; BBO names the
player as the monster's target only when it has almost reached him, so that is not the moment it noticed him.

| | BBO recordings | Here | Confidence |
|---|---|---|---|
| Attack on their own | Crete Maze, Mallorca Caves, Sicily Caves, Goree, Madagascar Cave, the tigers of Madagascar | the same | high |
| Peaceful | the bears of Mallorca (58 of them 2 s or more within 10 m of her, 2 of 390 ran at her) | the same | high |
| Notice from | about 15 m in Crete and Mallorca, 10 m in Goree and Sicily, with a chance of 25 to 35 % a second (Madagascar Cave 8 %) | 10 m, always and at once (ours: at our pace it catches about as many of those who run past, and the spacing of the monsters counts on it) | good for Crete and Mallorca, fair elsewhere |
| Speed of a chase | 4.3 m/s, the player 5.0 | 3.5 m/s, the player 4.0 | high |
| What ends it | time: about 30 s without catching up (middle value 27 to 32 s in six places); no distance to the player or to their spot | 30 s without reaching him; a blow from him starts it anew | high for those places |
| How far from their spot | more than 200 m, up to about 330 m | no limit | good |
| Neighbours | come only when they notice for themselves (0 of 20 joined when one near them was hurt) | the same | low, few cases |
| Afterwards | walk (2.2 m/s), about half of them straight home | walk home at 1.8 m/s | good |
| Recover on the way | never seen, but hardly any hurt one was watched | not before they are home (ours) | low |
| Round the player | they stand inside one another (middle distance 0.5 m) | side by side, 0.8 m apart, in rows up to 5.4 m from him, all within the area skills (ours) | - |
| Round the player in the open country | not measured | side by side too, 0.8 m apart (0.6 m when room is short), all within their reach, round captains and bots alike (ours, since 2026-12-30) | - |
| Large animals round the player | not measured | 1.0 to 2.0 m apart by the size of the model (`CreatureSpace`: a tiger 1.4 m, a bear 1.9 m), first with a third more, so that four stand on all sides of him; closer, down to 0.76 of it, only when the whole circle has no such place, and then as people do. One that lacks its room walks round to a wider place before its next blow is due. No limit to how many attack (ours, since 2026-12-31) | - |
| On the player's own spot | not measured | one nearer than 0.8 m to a player who stands still takes one step back to its usual distance, before its next blow is due; everywhere, not only in the dungeons (ours) | - |
| The door | not measured; BBO lets nobody out until 10 s after a fight | leaving the floor ends it; a floor everybody has left stands as at the start (ours) | - |

Where it holds: the dungeons in `Combat.Follow.Scenes`. Crete Maze, Mallorca Caves, Sicily Caves, Goree and Madagascar Cave are measured;
Taj Mahal, the Mausoleum, Shogun's Residence, the Pyramid, the Cave of Flames, Hurricane Island and Maya take the same values (ours).
In the open, monsters still let go at 14 m (ours; BBO's tigers on Madagascar keep on for 30 s there as well).

Strong ones: the Minotaur follows as in BBO (two clear chases, up to 55 m from its spot). Bosses with a fight of their own, and the kinds in
`Combat.Follow.Stay`, keep the old 14 m, because nobody recorded them in a clear chase.

Round corners a follower goes for the newest point of the player's own trail it can see; only when it sees none does it search a way.

Falling back: some followers end up to 7.5 m farther behind than their speed explains. Known and left as it is (coordinator, 2026-12-30).
Three runs of the test, 457 chases of 30 s:

| Legs of the chase that ended early | Chases | Fell back |
|---|---|---|
| 0 to 2 | 284 | 0 |
| 3 | 65 | 1 |
| 4 or more | 108 | 28 |

Likely cause, from the logs: a monster moves in legs of one second. When a leg ends early, at a corner or behind another monster, the
rest of that second is lost and made up only slowly. The logs do not tell the two cases apart. To be looked at again when it looks wrong
in the game, or when a measurement goes above 10 m.
