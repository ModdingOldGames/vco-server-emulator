# Research tables in a release

A player's setup makes the game content (`data/game/generated`) on his own computer, from his own 0.70 files and our research
tables. The tables of this repository hold names and sentences of the original games, which a release must not carry.

`OpenVCO.ContentGen publish-research --client <0.70 folder> --files <git ls-files data> --out <release tree>` writes the
tables as they may be published (`tools/OpenVCO.ContentGen/PublishedTables.cs`):

- Our measurements and derived numbers stay: positions, counts, radii, levels, HP, ids, icon numbers.
- A name or tooltip of 0.70 that the generator needs is replaced by its hash (`_h:` and 32 hex digits). Setup finds the text
  with that hash in the player's own files (`HiddenCells`). A name that only a later game has stays a hash and matches nothing.
- Columns nobody reads are dropped (scene names, reward texts, reasons).
- Files a release does not carry at all are listed with the reason in `PublishedTables.LeftOut`. Every other `.csv` and
  `.json` under `data/` goes in.

It also writes two files that keep a release honest:

- `data/game/inputs.json`: the tables that have to be there. `generate` stops when one is missing.
- `data/game/expected.json`: counts and a digest per generated file, taken from this repository. `generate --check` (the
  release build uses it) stops when the result is another game. Source notes are not compared, and the reports
  `summary.json`, `catalog-*.json` and the report part of `research070.json` are left out; the server's rules in
  `research070.json` are compared.

**The value ledger and the measured BBO tables** (`docs/values/`, `docs/research/bbo-measured/`) are not release data.
The server publish copies only `data/game` and the player guides in `docs/guides` (`VoyageCentury.Server.csproj`), so a
release does not carry them. The repository itself is public, though, so they hold only numbers, key ids and our own words:
no game texts, no names of real players, no session data or positions. `ValueLedgerTests` checks the measured tables'
columns. If one of them ever moves into `data/`, it needs no rule in `PublishedTables` as long as it keeps to keys and
numbers.

**A new research table:** nothing to do if it holds only our own numbers and words. Does it quote the original game? Give it a
rule in `PublishedTables.Publish`. `PublishedTablesTests` publishes, generates and compares.
