# Value ledger: what is original and what is ours

The 0.70 server's own numbers were never available. Every number the server uses comes from one of these places: the 0.70
client files, players' records from 2005-2009 (IGG English, Snail/Sina/17173 Chinese), BBO (a later version, read in its
wiki and measured live), our estimate, or our own decision. This ledger writes down which, beside the original values, so
nobody has to dig through commit messages to learn whether a number is the game's or ours.

The ledger covers the values we changed or invented and the ones taken from a source. A value missing from it is not
documented yet. It does not mean the value is original.

## The tables

| File | What it covers |
|---|---|
| `rules.csv` | `data/game/rules.json`: regeneration, combat, skills, vocation curve and shares, nobility, economy, guild, clock |
| `quests.csv` | quest reward caps, daily gear once, Reborn pacing trims, Reborn chain gear, bags and ship chests, the cash-shop list |
| `sea.csv` | sea combat, encounters and bribes, battlefields and world spawns, boarding, provisions, wind, ships, guards, bounties |
| `company-ships.csv` | the ships the companies build for their members: rank, skills, size, silver and materials of each grade |
| `pack-animals.csv` | pack animals and their packs: prices, levels, slots, load, finds |
| `overland.csv` | overland expeditions: lengths, pay, chances of finds, checks, strength of enemies and what a party adds |
| `item-pictures.csv` | picture numbers of the buff articles, the throwers and the cannons of the higher grades |
| `world.csv` | prices, buffs, bag and warehouse slots, weather, city life, pets, colonies, events |
| `achievements.csv` | the goal and the pay level of every step in `data/game/achievements.json` |
| `code-constants.csv` | constants in the C# code that hold a gameplay value |
| `code-constants-unsourced.csv` | constants with no known source: still to be researched. These are not checked and have no class |

## Columns

`area,location,key,value,client070,period,bbo,class,source,reason,decided`

- **location**: the repository file that holds the value.
- **key**: how to find it in that file:
  - JSON: a dotted path. `[n]` is an index, and `{Prop=value}` picks the one list element whose `Prop` is `value` (or, for
    a list, contains it). For example `Vocation.ExperienceToNext[19]` or `WorldSpawns{Key=cape-corsairs}.RespawnSeconds`.
  - CSV: `column=value.column`, the row whose first column is `value`. For example `id=401.experience`. With
    `column=value` alone, the row only has to exist (value `present`).
  - C#: the name of a constant, a static readonly field, a property initializer or a named argument. The test finds
    `Name = literal` in the file. When a name is used more than once, write `Type.Name`.
- **value**: our value now. The Unity client lies in another repository, so the few client values that belong here stand in
  `docs/client-values.csv` (name, value, client file): change the client's constant and that table together.
- **client070**, **period**, **bbo**: the original value in the 0.70 client files, in 2005-2009 sources and in BBO.
  Write `unknown` when nobody knows and `-` when that game has no such value. Never guess an original.
- **class**:
  - `original-0.70`: taken unchanged from the 0.70 client files.
  - `period-source`: taken from a 2005-2009 source.
  - `bbo`: taken from BBO (wiki or live measurement), because 0.70 and the period sources say nothing.
  - `estimate`: nobody knows; this is our guess.
  - `reborn-change`: we knowingly differ from a known original, for balance or the slow-journey rule.
  - `reborn-addition`: our own invention, with no original.
- **source**: where the original numbers come from: a client file and key, a URL, a research table or a checkpoint id.
  Never quote game text.
- **reason**: why our value is what it is.
- **decided**: the date of the owner's decision, or `-`.

## The rule

Whoever changes or adds a value writes the original beside it in the same commit (see AGENTS.md):

1. Add or update the ledger row. For a constant in code, also add a short comment with its source.
2. Record the BBO value even when we choose another one.
3. Run `ValueLedgerTests`. It fails when a row's key no longer exists or its file holds a different value, so the
   ledger cannot go stale.

## BBO as measured

The BBO live measurements, with their sample sizes, are in [`docs/research/bbo-measured/`](../research/bbo-measured/README.md).
The tables there are produced from the research database by a repeatable import. This ledger points to them where a value
follows them.

## Publishing

These tables live in `docs/`, not `data/`. A release does not carry them (docs/releasing-data.md covers only
`data/game` and `data/i18n`), and the game does not read them. They hold only our numbers and our own words. Game
texts, names of real players and positions of real players are not allowed here.
