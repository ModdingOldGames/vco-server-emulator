# Swift Stride

Ours, not 0.70: the owner decided on 2026-12-26 to add it (0.70 had nothing like it). Proposed by Lorântes.

## What it does

- Every character has it, old saves too. No cost, no cooldown, no item.
- On land the run goes from 4 to 8 m/s (twice WorldSettings.RunSpeed). A speed potion does not add to it: the faster of the two counts.
- Walking and an overloaded character stay as they are. Gathering is unchanged.
- It ends the moment a fight begins, with the line "You are in a fight.". It cannot be switched on during a fight, and can be switched on again as soon as the fight is over (no timer).
- It is switched off on a boarding deck and in an arena match. At sea it does nothing and shows nothing; it is on again at the next landfall.
- Doors, scene changes, talking and trading keep it. It is saved with the character (CharacterRecord.SwiftStride), so it is on again after a login.

## In a fight

Unlike InCombat (8 s after the last blow), "in a fight" has no timer:

- the player's auto-attack has a target;
- a living monster has him or his pet as its target;
- another player's auto-attack is on him;
- his pet fights.

A monster lets go beyond MonsterReach (14 m) or out of sight, so the fight ends then. A blow dealt or taken (MarkInCombat), the start of an auto-attack, or a monster or guard choosing him ends Swift Stride at once. Pet fights and PvP are also caught by the once-a-second check (TickSecond).

## Aggro along the run

Monsters look for players once a second, with an aggro radius of 10 m. At 8 m/s a runner covers 8 m between two looks, so he could pass a monster 6 to 10 m away unseen. The look therefore takes the point of the stretch run since the last look that is nearest to the monster (World.SwiftStride.cs). This applies to every runner. Measured analytically over passes 0 to 10 m from a monster:

- at 4 m/s it changes 0.7 % of passes, only those that graze the 10 m edge;
- at 8 m/s it catches the 2.7 % that would have slipped through.

## Speed change mid-run

Movement belongs to the server, so there is no speed check that could pull the player back. On a switch, a run under way is planned again from where he is to its end, at the new speed. Others see the new speed in the same move packet.

## Pets

Pets are handled on branch animal-motion: a following pet runs at least 1.15 times its owner's land speed, slowed by poor health as before. That branch is merged first.

## Client

- The switch:
  - the Command window's On Land row (draggable to the shortcut bar);
  - F3 of the land bar on a new character (an older save gets F3 once, only if it is free);
  - Ctrl+D;
  - a right-click on its status icon, which switches it off.
- The client switches at once on the press and sends "SwiftStride 1|0". The server's script feed "SwiftStride 1|0" confirms or takes it back.
- Status icon first in the own buff row, with the tooltip line "Right-click: switch off". The icon is our own, modelled and painted by Art/AlchemyIcons (model.py, paint.py) at 32 pixels like the original's; the first one, of 64 pixels, looked too smooth beside them (owner, 2027-01-01).
- View effect, under the interface:
  - switching on gives a short kick: in 0.1 s the screen corners are 45 % darker and the view 7 degrees wider, held to 0.35 s;
  - it settles in 0.6 s to what stays while it is on: corners 22 % darker, 3 degrees wider;
  - switching off takes it all back in 0.3 s; no blur, no streaks;
  - the darkening starts halfway to the middle of the screen, so the visible edge darkens too, not only the corners under the HUD
    (measured in the player build at the middle of the right edge: 35 % in the kick, 14 % while on, back to 0 when off).
  It costs one full-screen image of a small texture, so it works at every graphics setting. It can be switched off in Control Panel OPERATION ("Swift Stride (Ctrl+D) view effect").

## Merging with animal-motion (for a2a92d8513c536ef8)

Merged with bundle-5 (with animal-motion) on 2026-12-26 after the owner's "looks good"; the solutions below are the ones used. A trial merge with animal-motion (client cc290493), used for the test build on the throwaway branch stride-test-build-1226 (client 10060948), gives two conflicts:

- `World/ActorAnimator.cs`, end of `LateUpdate`: keep his `TurnHead();`, then `if (Reach != 1f) ApplyReach();` as the very last line (after the head turn and after his `_shown` copy), so the longer stride is never blended into the next crossfade.
- `World/EntityView.cs`, in `Animate` after the `IsCityGuard` branch: my `else if (Entity.Category == EntityCategory.Self || Entity.Category == EntityCategory.Player) { ... SwiftGait ... }` comes first, then his `else if (moving && state == State && _idle != null)` creature stride branch. The old line `else if (moving && State == "walk" && state == "walk" && StrollsInSuburb)` from my side goes; his branch replaces it.

The merged result compiles outside Unity with 0 errors. His ClipState.Pace replaces the old stride rate; `Speed` still multiplies on top of it.

## Release note

- **Swift Stride**: press Ctrl+D (or F3 on a new character's bar, or use its boot in the Command window under On Land) and you run twice as fast on land, with a longer stride and a short darkening of the screen edge as it starts (Control Panel, Operation, to turn the effect off). A fight ends it, and you can switch it on again as soon as the fight is over. It costs nothing and does nothing at sea. A right-click on its boot among your state icons switches it off. The idea came from Lorântes.

## Checked in the game

Test build of the merge with animal-motion (2026-12-26), owner: "looks good". Clips in PICTURES-TO-REVIEW (swift-stride-2026-12-26-2.mp4, the side views of the old and new gait, and the view effect on and off); not in the repo.
