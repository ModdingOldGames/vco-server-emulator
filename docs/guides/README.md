# Player guides

One markdown file per topic (`<id>.md`). The server sends them to the in-game Codex; the Captain's Handbook
(client checkout `Wiki/Export`) renders them in its Guides section with screenshots. Write for players: concise, how
Reborn actually works, no invented lore. This README is not a guide (no front matter).

## Front matter

```
---
id: land-combat            # = file name
title: Land combat
category: Combat           # Basics, Character, Combat, Sea, Economy, World, Society, Extras
order: 30                  # sort order in the index
related: [guide:pvp, skill:SKILL_SWORD]
summary: One line for the index.
---
```

## Body

GitHub-flavoured markdown: headings, paragraphs, lists, **bold**, *italic*, `code`, pipe tables, > notes.

- Cross links: `[[kind:id|label]]` or `[[kind:id]]`. Kinds: `item` (item key), `monster` (monsters.json Id), `npc`
  (npcs.json Id), `scene` (scene number), `quest` (quest id), `ship` (ship type name in the ship catalogue), `skill`
  (skill or stunt key), `guide` (guide id), `pet`.
- Screenshots: `![caption](shot:<name>.png)` on its own line. The PNGs are in-game screenshots kept outside git and
  copied by the handbook build; the Codex shows the caption only.
- Sources: say where a number comes from when it matters: *(0.70)* read from the 0.70 client, *(BBO)* from Bounty Bay
  Online, *(guide)* from a 2007-2009 guide or fan source, *(est.)* an estimate or a rule chosen for this server.

## Generated tables

A block between `<!-- gen:<name> [args] -->` and `<!-- /gen -->` is rebuilt from the server's data and rules by the
builder of that name (`src/VoyageCentury.Core/Data/GuideTables*.cs`, methods with `[GuideTable("name")]`). Never edit
inside a block. After changing data or a builder run

```
UPDATE_GUIDES=1 dotnet test tests/OpenVCO.Integration.Tests --filter GuideTests
```

`GuideTests` fails when a block is stale, a link points at nothing or the front matter is wrong.
