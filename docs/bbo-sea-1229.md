# Ships on BBO: what was measured, and what it says about ours (2026-12-29)

Source: BBO-DeepResearch, checkpoint 20261229T0550Z (the import before was 20261225T0655Z). BBO-Gatherer's checkpoint of the same
stamp holds no sea battles. Tables: `data/game/research-070/bbo-live/sea_*.csv`, made by `tools/bbo-measured/sea_1229.py`; every row
has its number of samples and, where the source keeps them, of sessions. BBO is a later version of the game: 0.70's own files come first, BBO speaks
where they are silent.

## New

| Fact | Samples |
|---|---|
| A ship turns 10 tenths of a degree a second per turning point of her own data: 6 points 5.7, 11 points 10.6, 12 points 11.7 degrees a second when held | 165 whole-hull turns of the player's six known ship types |
| Damage makes her turn less: x (0.7 + 0.3 x hull share), rounded down | 7,606 of 7,627 reports, 22 kinds of NPC ship |
| NPC ships: armed 6 (ranks 1-3), 7 (4-6), 8 (8) degrees a second; raiders 6 to 10 by rank; great captains 9 to 14 | `sea_turn_figures.csv`, 49 kinds |
| Turning circle: radius about 100 units with 11-12 points, 115-145 with 6-7 | `sea_turns.csv` |
| No loss of speed in a turn; full speed at once after a stop | 1,004; 1,276 (player) and 1,582 (NPC) starts |
| Wind 7: speed = 12.7 to 13.3 (by ship) - 0.0265 for every degree off the wind; NPC ships feel the wind the same way | 1,817 (player), 7,267 (NPC) |
| Sails shot away: speed x 1.5 x the share left, no loss above two thirds | 5,606, 8 bands |
| Ramming: 128 tries, 103 hits in 63 sessions; 100 SP, again after 20 s; started 109-595 units off; contact after 5-47.5 s, median 20.6 | `sea_ram_trials.csv` |
| Ram damage = own speed at contact x own largest hull / 75, ram power 20, Military Equipment 33-40; no damage to sails or crew, no wear | 102 of 103 within 1 point (speed worked out from the wind; 85 with the last speed reported) |
| Ship loot by rank: round shot in 197 of 202 wrecks, a second kind of shot in 126 cases, guns, figureheads, armour, hooks | `sea_loot.csv`, 202 wrecks |
| Broadsides that hit, both ways, with hull, sails and crew lost | `sea_hits.csv`, 3,453 |

## Confirmed

- The wind factor of our own rules (0.23 with and against the wind) fits the new wind-7 readings.
- Chords of a constant rate of turn with the bow along the track: BBO's ships sail circles, not slides.
- Ramming costs 100 SP and comes back after 20 s; a click on the sea breaks it off.
- Raiders carry silver and hooks, smugglers goods.

## Contradicts what we had (changed in this round unless it says "open")

- Ships turned three times too fast (30 tenths a point, NPC 180): now 10 a point, NPC by kind and rank.
- A ram ran at 160 % speed with twice the turn rate from 18 units, and hurt the rammer and crews: now sailing speed and the ship's own rate, from up to
  500 units, damage by the formula, no recoil for a captain. Our limits on the formula (speed counts to 13.3, pirates limited by
  level, half a captain's hull at most) are in docs/sea-combat.md section 2.
- Ships went at half speed in hard turns: no longer.
- Ordinary pirates left no shot, guns or figureheads: now they do, rarer than on BBO (docs/sea-combat.md section 6).
- Open: our NPC ships do not feel the wind; below two thirds of the sails ours lose speed by another curve (`NoSailSpeedFactor` 0.3).
- No map piece was in any of the 202 wrecks. Ours keep 3 %, because a guide of 2008 says that pirates drop them.

## Not known

Turn rates of armed ships of ranks 7, 9 and 10 (we carry the row on), loot above rank 6 (the same), speed at winds 1 to 4,
how far off a ram may be started.
