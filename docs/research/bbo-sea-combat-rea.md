# BBO 203 sea-combat static RE: what OpenVCO adopted (2026-12-19)

Source: the read-only research folder `BBO-REA-Stats/sea-combat/` (README, MINES, MECHANICS, UI, ammo.csv, mines.csv,
effects.csv, native.tsv), a static reading of the English BBO client, build 203. No live session; server formulas
there are unverified. Evidence order for OpenVCO (AGENTS.md): 0.70 client data and 2007-2009 sources first; BBO only
where 0.70 says nothing and it does not speed the game up. BBO-only numbers are marked [BBO] or [server] and stay
configurable. Its HANDOVER (a BBO field-client reader) is not ours and was ignored.

## Mines: audit result

Before this change mines **worked on the server but only half as designed**. Existing tests covered a mine laid from the
bag. Missing or wrong:

| Finding | Before | Now |
|---|---|---|
| Placement | always 6 units astern, no choice | aimed: `SetupTorpedo` / mine-cell right-click / bag mine -> `scShowBombArea <reach>` -> client disc -> `csPutDownBomb x z` |
| Reach | none | `Rules.MineReach` 100 [server], strict: dx² + dz² < reach² (the boundary is refused, as BBO GameProj 0xED8E6) |
| Trigger vs blast | one radius for both | contact series trigger at 50 % of the blast radius [server], blast hits the whole radius |
| Client aiming UI | none (0.70 has the S/Torpedo cell, no aiming) | Unity `World/Sea/MineAim.cs`: mine cursor, green 72-triangle disc, radius 8 x ShipSize, hidden out of reach |
| Half-submerge | visible to all | hidden from other players until within its blast radius (owner and team see it) |
| Tooltip fields | none | BlastRadius, BlastHarm, DetonateTime, TriggerRange, AdhereRange, ShowRange |
| TorpedoAT / TorpedoDF | none | buff hooks (+1 % damage a point, -1 % taken a point); 0 in 0.70 |
| Bots | never laid mines | `BotCombatSkills.LayMine` (see below) |
| Land | the astern point could be on land | refused when land lies between ship and point |

Verified in game (Unity editor, own server on ports 3420/3421, screenshots in
`audit-shots/sea-combat-rea/`): mine fitted into cell 10:9 in Athens; right-click at sea opened aiming (reach 100,
disc 8 x 1.0); disc follows the aimed point and hides out of reach; a click out of reach keeps aiming and prompts
"Too far"; a click in reach sent `csPutDownBomb`, the server answered `MineLaid` (ring 11.5, blast 23), the cell went
10 -> 8 after two mines; a raw `csPutDownBomb` 100.5 units away was refused by the server; a refused pirate
ran onto a Mechanical Mine: `MineBlast`, the pirate lost hull.

## Adopted

| Item | BBO evidence | Why |
|---|---|---|
| Aimed placement words `scShowBombArea`, `csPutDownBomb` | MINES.md, wn_3dwnd 0x217B00, DPutSeaBomb | 0.70 has `SetupTorpedo` and the mine cell, but no placement rule; aiming adds choice without speeding anything up |
| Strict reach check, marker radius 8 x ShipSize, 72-segment green disc | GameProj 0xED8E6, DSelectBombArea | client geometry; harmless |
| Separate trigger radius | mines.csv TriggerRange | 0.70 has one radius; the 50 % trigger is [server] and configurable via `SeaWeapons.TriggerPercent` |
| Half-submerge hidden until near | mines.csv ShowRange | the 0.70 name ("half-submerged") implies it; range = blast radius [server] |
| Tooltip fields | mines.csv | display only |
| TorpedoAT / TorpedoDF hooks | MECHANICS "mine attack and defense" ratings | no 0.70 source of points, so they stay 0 |
| Strict cannon range on the client (`d < range`) | UI.md automatic fire | the server already fired only at `< range`; the client auto-fire and the arc "hot" flag now agree |
| Volley visuals n - floor(n² / (n + 10)), shots capped at the side's mounts; impact hits / misses with k = 10 / 5 | GameProj 0xB1210, 0xA2875 | visual only: fewer, clearer shells on big broadsides; damage unchanged |
| Canister shells end at 2 x ShipSize, chain at 4 x ShipSize above the water | same branch | visual: they fly at the rigging |
| Flight time from horizontal distance | DBallContainer 0xD1120 | visual |

## BBO-derived addition: the "Lay mine" bar action (owner-approved 2026-12-19)

0.70 has no bar action for mines (only the SetupTorpedo word and the ship window's mine cell); BBO has a Torpedo
shortcut. Added, marked as BBO-derived:

- Server `ClientSession.LayMineFunction` = "LayMine", a Command-kind shortcut (101) for the **sea bar only**: a new
  character's sea bar has it on F10 (cell 9); an existing character (hotbar layout 1 -> 2) gets it once, when a mine is
  loaded at login or as soon as mines are fitted - F10 if free, else the first free cell, never over his own entries; a
  player who takes it off does not get it back (`ShortcutsOffered` "S:LayMine"). `AddShortcut` refuses it on the land bar.
- Unity: the slot shows the loaded mine's 0.70 picture (Mechanical Mine's when empty) and the count, is grey when the
  cell is empty or ashore / in port, tooltip "Lay mine" + mine x count; its key or a click sends SetupTorpedo (aiming),
  again while aiming cancels. The Command window's At Sea tab lists it as a draggable function (red when unusable).
- Checked in game (`audit-shots/sea-combat-rea/hotbar/`): migrated character F10 with 8 mines; real F10 key starts and
  cancels aiming; a real right-button press cancels; a real left click lays the mine (count 8 -> 7); the empty cell
  greys the slot and F10 prompts "mine cell is empty"; a new character's sea bar has it on F10; the land bar has none.
- Bots, in game: the pirate playerbot Marco with 6 Mechanical Mines laid three contact mines (8 s apart) while fighting
  a Light Pirate Ship in Athens Offshore.

## Already matching (no change)

- Per-side clocks, ammunition and targets (`TickAutoBatteries`); a side fires only with ammunition, its timer done, the
  target inside half its arc and strictly inside its range. Test `Broadsides_reload_and_spend_ammunition_independently`.
- Reload = ShotTime x (1 + AddShotTimeRate) through the buff percent; the 1.2 s client scan.
- AddCannonFlight / AddFireAngle: the server arc includes them once; the Unity fallback adds them once. No double bonus.
- Ballistic arc y = y0 + vy t - g t² / 2 with g = 9.81 (CombatFx.Fly; BBO uses 4.9 t², the same within 0.1 %).
- Impact effects by shell type through 0.70 shelleffect.ini.
- ammo.csv values for the 0.70 balls (IDName00000333-339) equal our seanpcs.json (e.g. Quality AP 2.8 / 0.01 / 0.4).
- MECHANICS: hull / sails / crew (NumSailorBad), ramming (US_BUMP, attacker damage), boarding (US_HOOK, Powerful Cast,
  Protective Netting), Battle Repairing / Urgent Repair, Emergency Solution, Long Shot, Potshot (stationary), the six
  accidents BF2051-2056 with their numbers, Pursuit / Full Speed speed factors.

## Rejected

| Item | Reason |
|---|---|
| SLFH (more mine capacity), GDYJ (planting radius), GDQH (several mines a placement), DSSL (time mines go off together) | BBO-only skills, absent from the 0.70 skill tables |
| 50,000-damage burst torpedo, aide (1,35,4) placement mode | BBO-only, far above 0.70 mine damage (41..1286) |
| Unilateral Misfiring, Smoke-shroud, Fog / Freeze / Flame Dragon bombs, graded DY13-61 ammunition | not in the 0.70 files (searched resource/) |
| Fixed 200 / 100 % Adhere / Show ranges as BBO numbers | kept only as [server] percentages of the 0.70 radius |
| BBO reach as a hard number | reach is configurable (`Rules.MineReach`) and marked [server] |

## Bots

`OpenVCO.Bots BotCombatSkills.LayMine` (sea bots with a mine in cell 10:9): a contact mine across a pursuer's path
(pursuer within 120, at min(45, d / 2) toward it), a sticky mine thrown at a foe within 55, a timed mine only under a foe
that has kept still for 5 s within 45, never while fleeing; at most one every 8 s; a merchant-ship or offshore refusal
stops tries for 10 min. The player's autopilot lays none. Test `A_bot_ship_drops_a_contact_mine_across_a_pursuers_path`.

## Still unverified

- The BBO server's trigger/blast/damage formulas (the research is client-side only), so the 50 % trigger and the 100
  reach are estimates.
- The mine cursor icon (the click-switch sprite) is not in the screenshots: the frame capture omits the cursor.
