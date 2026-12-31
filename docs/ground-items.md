# Articles on the ground

A captain can put an article down; it lies there for everybody in the place, and who may take it is up to the server (backlog
ITEM-01). The rules are ours [design]: 0.70 has the object kind (Goods, 8), the cursor for it (12) and the function "Pick Up", but no
source says how long things lay or whose they were. The models are 0.70's own.

## For the player

Dragged (or clicked) out of the bag onto the world, an article asks once: **Drop**, **Destroy** or **Cancel**, with the amount for
a stack. The ship's pages, and everything at sea, can only be destroyed. The bag's tip says so.

## Rules

`data/game/ground-items.json` holds them and the models; `GroundItemRules` reads it.

| Rule | Value |
|---|---|
| Only the dropper may take it | 2 minutes, then anyone |
| It is gone | after 10 minutes; the dropper is told a minute before, if online |
| Lying about at once | 10 per captain, 60 per place; the next one is refused and stays in the bag |
| Where | a step before the captain, to his right, or further round him where nothing lies yet |
| Reach | 3 m; the captain walks up to it first |
| Not here | at sea, on ships, in battlefields, in instances |
| Not these | quest articles, discovery logbooks, bound ones, trade goods, provisions (ship's load), a whistle whose pet is out or carries something, anything offered in a trade, stall or auction |

- The time runs only while the server runs. Logging off changes nothing.
- A whistle with a pet in it is put down only after a second question from the server (`PetGoesToo`): it names the pet and its
  level, and says when others may take it and when it is gone with the pet. No is the default: Enter and Escape keep it.
- An article keeps its wear, crafted bonus, the pet in a whistle and what a treasure map shows.
- Bots neither drop nor take, and a player's autopilot leaves these articles alone: they may be meant for somebody. Loot of monsters works as before.

## Never lost, never doubled

Everything happens under the world lock, so of two clicks the first wins. The ground (`ground-items.json` beside the account file) is
joined to the account file (`AccountRepository.Join`, since 2026-12-30): its text is made under the world lock together with the
bags', the disk is written after the lock is free, and both files go in one save list, so a crash finds both of the same moment. A
newer moment that is on the disk is never overwritten by an older one (`SaveOutsideLockTests`, `DiskOutsideLockTests`). The rules
below still hold, for saves of older versions, which wrote the ground first and the bags up to some seconds later:

1. An article goes into the ground file before it leaves the bag. Its number goes into the dropper's record
   (`GroundDropped`), saved together with the shorter bag.
2. A taken article stays in the ground file, marked with the taker, until the account file has been written again
   (`AccountRepository.Writes`). Its number goes into the taker's record (`GroundTaken`).
3. At the start `GroundDirectory.Settle` compares: no number in the dropper's record means the bag still has it; the number in the
   taker's record means it is his; otherwise it lies there again.

## Wire

The object is `CreateObject` kind 8 with `Name`, `Model`, `Amount`, `SelectState` 12 and `StallPlayerName` (whose it still is, empty once
anyone may take it); ids 860000-869999. A click is the ordinary Interact. Commands: `DropItem view slot amount article`;
`RemoveItem view slot amount article` destroys. Both name the article, so an answer that comes late never hits another one. The
`SlotUnlocks` line has the word `drops` when the server can do this.

## Models

Weapons, hats and tools lie there as they are worn. A garment is drawn as 0.70's folded one: a folded garment's model names the
texture of the body it belongs to, and `tools/analysis/ground_folded.py` reads the pairs from the install (numbers only). Garments
without a folded one show 0.70's plain folded clothes for men (4000705) or women (4000706). Flasks, scrolls, books, jewellery and
telescopes have a rule by goods type and name; the rest is a sack (4000222).

A grappling hook lies in a crate like the other ship's gear: 0.70's own model (2700001) stands on end and has no texture.

The client (`GroundItemLook`) sets the model on the ground by its lowest point, tilted with a slope up to 40 degrees, lays long weapons flat and draws crates, chests and
ship's gear at most 0.8 m long [design]. An article never takes the click from a person, but does from a door marker.
