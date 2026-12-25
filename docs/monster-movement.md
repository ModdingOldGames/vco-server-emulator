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
