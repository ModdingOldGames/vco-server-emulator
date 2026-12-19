# In-game Codex (OpenVCO addition)

The Codex is the captain's reference inside the game: every guide, item, monster, NPC, place, quest, ship, skill and pet this server knows, searchable, with a page for each and links between them. Location links have a **Go there** button that starts autonavigation (walking, the Docker, sailing).

Open it with the **?** button in the lower-right button group or **Ctrl+G**.

## Where the data comes from

The server builds the Codex from the game data it already loads (`data/game`, `data/game/generated`, the client text tables it reads anyway) and sends pages to the client on request, so:

- a client connected to a remote server sees that server's world (its hidden NPCs, its quests, its prices);
- the client needs no files beyond the ones it already loads (it only draws icons from its own item and portrait atlases);
- no 0.70 file is shipped.

The index is built once per server in the background on the first request (a few seconds; `CodexBusy` until then) and pages are built on first view and cached. Protocol: docs/protocol.md "Codex".

Code: `src/VoyageCentury.Core/Data/Codex/` (`CodexBook` index and search, `CodexIndex` sources, `CodexPages` page builders, `CodexMarkdown` guide renderer, `GuideBook` guide loader, `CodexQuestLinks` quest to guide map) and `Commands/Commands/CodexCommands.cs`. Client: `Assets/OpenVCO/Runtime/UI/Panels/CodexPanel.cs`.

## Guides

The guides are the Markdown files in `docs/guides/` (format: docs/guides/README.md). A published server carries them in `data/guides/` (the server project's publish step copies them there); the server reads `data/guides` first, then `docs/guides`. A server owner can edit or add guides there; they are read at start.

Links `[[kind:id|label]]` become Codex links; links to things this world hides become plain text. Screenshots (`![caption](shot:name.png)`) show as their caption in game; the Captain's Handbook shows the pictures.

## What the Codex leaves out

- NPCs kept out of the world (`npc-hidden.csv`, NpcPresence) and quests nobody can complete (`quest-hidden.csv`, QuestCompletability): no entry, no link, not listed as sellers or givers.
- Item-mall and timed articles (`no-cash-shop.json`): no entry and never shown as a drop, reward or shop article.
- Logbook articles (the discovery catalogue has its own log).

Event NPCs are listed with a note on when they stand there.

## Pages

| Kind | Shows |
|---|---|
| Item | type, level, requirements, stats, price; sold by (NPC, place, price), produced at (trade goods), dropped by (chance, amount), recipe drops, gathered (skill, place), crafted (skill, ingredients, recipe), quest rewards and quest drops, pet merchants; what a recipe teaches and what the item is used to make |
| Monster | level, HP, attack, defence, hit, dodge, behaviour, kill EXP, silver, respawn; drops with chances; spawn places with Go there; kill quests |
| NPC | place, position, Go there, event note, services, stock with prices, quests given and taken back |
| Place | kind, city, Go there; instance rules; shipyard tier; local market goods; characters, creatures, gathering, tamable pets. Sea battlefields: pirates, entrances by rank, Go there to the easiest entrance |
| Quest | level, giver (Go there), turn-in, objective, offer text, rewards, requirements, chain, repeat, guide |
| Ship | class, tier, price, stats, skills needed, shipyards, rebuild steps |
| Skill | kind, description, Skill Tutors (special skills), recipes, gathering places, items that need it |
| Pet | taming ground (Go there), capture food, whistle, catch chance, wild and tamed stats, growth, pet items, pet skills, pet merchants |

## Quest links

The newbie and profession chain (740-766), the Newbie Guide quests (614-617), the Athens novice tasks and the prologue point to a guide (`CodexQuestLinks`). The Voyage Log shows a clickable "Codex: <guide>" line under the quest text; the 0.70 text is unchanged. A link shows only when the guide file exists.
