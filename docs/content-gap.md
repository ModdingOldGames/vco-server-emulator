# Content gap: C++ reference server vs. C# emulator

Survey date: 2026-12-04. Compared:

- **C#**: this repo, `data/game/*.json` loaded by `src/VoyageCentury.Core/Data/*.cs` (plus tables hardcoded in `Sessions/*.cs`).
- **C++**: `oscarafdev/vco-game-server` (local checkout `../vco-game-server`, HEAD `Merge pull request #1`, 2026-12-02), read-only.

Counts were produced by throwaway Python scripts (scratchpad, not committed). Nothing was imported.

## 1. Which C++ files are actually runtime data

The C++ layout is the reverse of what the folder names suggest. `src/game/data.cpp:103-127` loads almost all content from **`data/contracts/`**. C++ `docs/port-research.md` states that the `data/game` copies of npcs/scenelinks "are not loaded".

| C++ file | Status | Loaded by |
| --- | --- | --- |
| `data/game/creation.json, items.json, itemprops.json` | **runtime** | `data.cpp`, `services/auth.cpp` |
| `data/game/properties.json` | **runtime** | `protocol/packets.cpp:34` |
| `data/game/{npcs,monsters,quests,recipes,rules,scenelinks,seanpcs,ships,resources,prologue,bots}.json` | **stale, not loaded** (older copies in the C# schema; the C# emulator predates the C++ repo) | none |
| `data/contracts/{rules,npcs,monsters,quests,resources,recipes,prologue,prologue-pages,scene-links,sea,ships,ship-defaults,character-defaults,tutorial,trade,pet,stall,mail,social,guild,commands,actions,gestures,skill-profiles,Lessons,skill-titles,UniqueSkillCatalog}.json` | **runtime** | `data.cpp`, `social_service.cpp` |
| `data/contracts/tables.json` | **runtime** (client table schemas) | `protocol/packets.cpp:35` |
| `data/contracts/MaxSpStunts.json` | not referenced in `src/` (the same list is in `skill-profiles.json`) | none |
| `data/contracts/{packet,tutorial,guild}-fixtures.json` | **test-only** fixtures (184 packets, 1473 tutorial steps, 36 guild cases) | `tests/` |
| `data/localization/es.json` | **runtime**, 288 keys, selected by `Language` in server config | `data.cpp:132` |

**Import source = C++ `data/contracts/` + `data/game/{items,itemprops,properties,creation}.json`.** Ignore the other C++ `data/game` files and all `*-fixtures.json`.

## 2. Per-domain comparison

"Loader accepts C++ file directly?" means: deserialize the C++ JSON into the existing C# class with `EmulatorSettings.Json` (System.Text.Json, `JsonStringEnumConverter`, unknown members ignored).

| Domain | C# | C++ (runtime) | Gap | Schema delta (C++ extra fields) | C# loader accepts C++ file? |
| --- | --- | --- | --- | --- | --- |
| Quests | 7 | 8 | +1: 24001 "Letter from the Mystic Captain" (prologue letter). 3 changed: 62401, 62405 and 15 are `Kill` in C# but `Bring` in C++, collecting a looted item (Crab Pincers, Pilose Antler, Worn Hide), and 15 targets Mahmoud (2000560, Alexandria). Quest 13 gains `Profession: Miner`. | `Prerequisite, PrerequisiteAny, Profession, Requires, RewardItems`, and serialized `ReturnTo, RecordType` | Yes, but the extra fields are dropped. `ReturnTo`/`RecordType` are get-only in C#, so they are skipped. The new Bring quests cannot be completed without monster loot. |
| Recipes | 8 | 10 | +2: IDName00003823 Pig Iron (MINING), IDName00003846 log (LUMBER). 2 changed: 00003637 and 00000346 now use gathered ingredients (IDName00000255 sage, Pig Iron and log) instead of shop goods NEW_004/7/9. | none | Yes. The new ingredients require the 7 new goods (see Items). |
| NPCs | 16 | 34 | +18: Alexandria city 1032001 (140 Skill Tutor, 143 Guild Manager, 144 Blacksmith, 145 Alchemist, 146 Tailor, 147 Official, 148 Master of Alliance, 149 Merchant Guild Master, 150 Cleric, 2000560 Mahmoud). Alexandria dock 1032002 (160 Shipyard Boss, 161 Ares, 162 Adventurer alliance masters, 2000574). Prologue actors 91001-91003 (scene 1900002) and 91004 Langer (1024002). All 16 shared NPCs differ only in `Options[].ResourceKey` (empty); 110/111/121 moved; 111 gains a `Profession` option. | `ChatSet, GreetingResourceKey, Options[].ResourceKey` | **No.** `Action: "Profession"` is not in `DialogueAction` (`Protocol/ProtocolConstants.cs:111`), so `JsonStringEnumConverter` throws and `GameData.Load` fails. |
| Monsters | 25 | 25 | Same ids and stats. 11 monsters gain a `LootTable`. | `LootTable` | Yes. Loot is ignored. |
| Resources (mining/gathering) | **none** | 3 nodes + 3 loot tables | Wild sage (PLANTING, 1024002), impure mineral (MINING, 1024999), timber stand (LUMBER, 1024999). Loot tables: reindeer, crab, red-fox. | new file: `Nodes[]{Id(string),Name,Scene,X,Y,Z,Model,Orient,Reach,Item,Amount,Skill,SkillLevel,Tool,Milliseconds,Charges,RespawnSeconds,Experience}`, `LootTables{name:[{Item,Amount,ChancePercent}]}` | No loader exists. C# has only tool and stunt grants (`GameRules.cs` `GrantedTools/GrantedStunts`). |
| Scene links | 9 | 21 | +12: Alexandria city/dock/offshore/outskirts (740-745), Athens/Alexandria offshore to ocean 1000001 (91801/2, 91901/2), and the prologue battle scene to the high seas to Athens (91701/2). 5 shared links (700-703, 708) get IDName names and model 4000190/4000284. | `CoastExitMargin` (top level), `OceanDock, OceanExit, HasObject` | Yes. Ocean fields are ignored, and `HasObject` is get-only in C#. Ocean exits need C# code. |
| Ships (`ships.json`) | 31 classes / 8 ships / 15 dyes / 9 supplies / 10 rebuilds | same | No content gap. Classes are identical. The C++ `Ships[]` entries are pre-joined with their class stats, and `Dyes[]` gain a `Key`. | `Ships[].{Cannons,CannonsPerSide,Hull,Load,Sail,Sailors,SecondSkill,SecondSkillKey,Square,Triangular,Turning,Voyage}`, `Dyes[].Key` | Yes (extras ignored; `ShipCatalogData.Resolve()` recomputes). |
| Sea (`seanpcs.json` vs `sea.json`) | 2 ships / 7 ammo / 36 cannons / 11 cloths / 37 rules | identical | None (all values are equal). | `DefaultCannon`, `DefaultAmmunition` | Yes, if the file is renamed or the path changed. `ship-defaults.json` (owned-ship defaults) has no C# counterpart (they are hardcoded). |
| Items: goods / itemprops / properties | 382 / 425 / 211 | 389 / 432 / 212 | +7 goods and props: IDName00000255, 00000346, 00003480, 00004591, 00004602, 00004658, 00004662 (sage, hide, the gathered materials used by the recipes and quests). +1 property `ChatSet`. 0 changed entries. | none | Yes. |
| Creation | `Cities: int[]` | `Cities: [{Id,DescriptionKey}]` plus `InitialShortcuts` | Description keys and starter shortcuts | as listed | **No.** `Cities` type mismatch, so `CreationData` throws. |
| Rules | 8 sections | 9 sections | +`Professions[5]` (Sailor, Hunter, Logger, Miner, Farmer: Key/Name/Offer/Welcome). `Combat` adds `MeleeReach, RangedReach, NpcReach`, and `MonsterReach` is 14.0 in C# but 2.5 in C++. `InitialSkills` adds SKILL_SWORD. | as listed | Yes. Extras are ignored. Check the `MonsterReach` semantics before copying the value. |
| Prologue | **none** | `prologue.json` (scenes 1900002/1900007/1000002, 4 actors, 1 practice ship, silver and cargo grants, letter quest 24001) + `prologue-pages.json` (41 dialogue pages, `Choices[]{Key,Effect,Next}`) | Whole feature (~270 lines in `src/game/prologue.cpp`) | new | No loader or feature. |
| Tutorial | **none** (`NoviceToNext` prints "not available", `QuestCommands.cs:30`) | `tutorial.json`: 13 parameters (docker 120, shipwright 121, report quest 44, 2 kills, 6 land and 5 naval steps, dialogue options 92/93) | Whole feature (`tutorial.cpp` + `tutorial_text.cpp`, ~360 lines). `tutorial-fixtures.json` is test-only. | new | No. |
| Skills: Lessons / UniqueSkillCatalog / MaxSpStunts / skill-profiles / skill-titles | hardcoded in `Sessions/ClientSession.Skills.cs` (13 lessons, 59 US, 7 MaxSp, profile arrays, titles dict) | JSON, same sets | **No content gap.** Same 13 lessons with the same prices, same 59 unique-skill keys, same 7 MaxSp stunts. | C++ adds a derived `Active` flag | Not applicable. C# has no loader; this is data-driven vs hardcoded only. |
| Commands | 108 handler names | 116-name beta registry (`commands.json`, used for diagnostics) | Registry names with no C# handler (regex scan): `AskSit, Chuck, HandTo, SetVisitedSea, Team, UseTo, UseToBoxItem` | n/a | n/a (code, not data) |
| Actions / gestures | `ActionTable` reads the client's `resource/ini/actgroup.ini [prior]` at runtime | `actions.json` (110 codes, a static copy of the same table) + `gestures.json` (106 gesture name to action code) | Gesture name map (used by C++ `commands_actions.cpp`). C# needs no actions.json. | new | n/a |
| Guild / mail / stall / trade / social / pet | constants hardcoded in session code; `rules.json Guild` section is shared | small parameter files (`guild.json` limits and defaults; `mail.json` 30 letters, 12 parcels, 3 slots; `trade.json` 6 slots, range 20; `stall.json` 18 slots + 382 `ArticleNames` (lowercase name to item id); `social.json` chat intervals; `pet.json`) | Content gap only in `stall.ArticleNames` (375/382 map to existing goods). The rest are parameters to cross-check against C# constants. | new | n/a |
| Character defaults | `Persistence/CharacterRecord*.cs` defaults | `character-defaults.json` (59 keys incl. `Tutorial`, `Prologue`, `PendingLoot`) | New record fields: Tutorial, Prologue, PendingLoot | new | n/a |
| Client tables | 14+ `TableDefinition`s spread over `Protocol/*.cs` and `Sessions/*.cs` | `tables.json` (21 schemas) | `VisitedOcean` and `ints` look absent in C#. The others exist inline. | n/a | n/a |
| Localization | none (English strings inline) | `es.json` 288 keys (`resource.name.*`, `item.name.*`, system messages) | Whole mechanism | new | n/a |
| Bots | identical | identical (stale copy) | none | none | n/a |

## 3. Main gaps (priority order)

1. **Alexandria (scenes 1032001/1032002/1032003/1032999)**: 14 NPCs, 6 scene links, and quest 15's new target. This is the largest pure-data gap.
2. **Gathering**: resource nodes, monster loot tables, 7 gathered-material items, 2 recipes, and the changed recipes and quests that depend on them.
3. **Prologue**: 4 actors, 41 pages, practice ship, quest 24001, and 6 ocean/prologue links. This needs new C# code and is not data-only.
4. **Tutorial**: rules file plus step machine. This also needs new code.
5. **Professions**: 5 professions, the NPC `Profession` option and quest `Profession` gating.
6. **Quest prerequisites and reward items** (`Prerequisite(Any)`, `Requires`, `RewardItems`).
7. **Ocean exits** (`OceanDock/OceanExit/CoastExitMargin`) and `ChatSet`/`GreetingResourceKey` NPC metadata.
8. **Localization catalog** (optional).

Ships, sea, monsters (apart from loot), skills, lessons and bots have **no content gap**. Those files differ only in shape.

## 4. Import plan

Do not perform these steps without a decision on attribution (section 5).

| # | Step | C# files to touch | Effort |
| --- | --- | --- | --- |
| 0 | Write `tools/import_cpp_content.py` (stdlib only). Arguments: `--cpp <path> --out data/game [--only quests,npcs,...] [--dry-run]`. It reads only the C++ runtime files listed in section 1, **merges by id** into the C# files (C# entries win unless `--prefer-cpp`), drops fields the C# side does not model or moves them into new fields once step 1+ adds them, renames `scene-links.json` to `scenelinks.json` and `sea.json` to `seanpcs.json`, and prints a per-domain added/changed/skipped report. Keep it idempotent and diff-friendly (stable ordering, `indent=2`). | `tools/import_cpp_content.py` (new) | 0.5 d |
| 1 | **Items/itemprops/properties**: add the 7 goods and the `ChatSet` property. Pure data. | `data/game/items.json, itemprops.json, properties.json` | 0.1 d |
| 2 | **Scene links (Athens rename + Alexandria)**: add `OceanDock`, `OceanExit` to `SceneLink` and `CoastExitMargin` to `SceneLinkData`, then wire ocean-exit handling in travel. Links 740-745 work with no code change. | `Data/SceneLinks.cs`, `Sessions/ClientSession.Travel.cs` | 0.5 d (data) + 1 d (ocean exits) |
| 3 | **NPCs (Alexandria)**: add `DialogueAction.Profession` (the converter otherwise throws), add optional `ChatSet`, `GreetingResourceKey`, `DialogueOption.ResourceKey`. Skip prologue actors 91001-91004 until step 7. Check that the C# `World`/scene loading covers scenes 1032xxx (client geometry). | `Data/GameData.cs` (NpcDefinition, DialogueOption), `Protocol/ProtocolConstants.cs`, `Sessions/ClientSession.Dialogue.cs` | 1 d |
| 4 | **Professions**: load `rules.json Professions`, then add the dialogue flow and a `Profession` field on the character record and quests. | `Data/GameRules.cs`, `Data/Quests.cs`, `Persistence/CharacterRecord.Progress.cs`, `Sessions/ClientSession.Dialogue.cs`/`.Quests.cs` | 1-2 d |
| 5 | **Gathering + loot**: new `Data/Resources.cs` (`ResourceNode`, `LootDrop`, `resources.json`), `MonsterDefinition.LootTable`, drop on kill in combat, node spawn/charges/respawn + work action (action code "216") + skill XP. Then import the 2 new recipes and the 2 changed recipes. | new `Data/Resources.cs`; `Data/GameData.cs`, `Sessions/ClientSession.Combat.cs`, `.Crafting.cs`, `Sessions/World.cs`, `data/game/monsters.json, recipes.json` | 3-4 d |
| 6 | **Quests**: add `Prerequisite`, `PrerequisiteAny`, `Requires`, `Profession`, `RewardItems`. Switch 62401, 62405 and 15 to Bring **only after step 5** (otherwise they become uncompletable). | `Data/Quests.cs`, `Sessions/ClientSession.Quests.cs`, `data/game/quests.json` | 1 d |
| 7 | **Prologue**: new `Data/Prologue.cs` (prologue + pages), character flag, deck/battle/high-seas sequence, practice ship, actors, quest 24001, links 917xx/918xx/919xx. Port the logic from C++ `src/game/prologue.cpp` (behaviour only, see section 5). | new `Data/Prologue.cs`; `Sessions/ClientSession.Scene.cs`, `.SeaCombat.cs`, `Handlers/LoginHandlers.cs`, `Persistence/CharacterRecord*.cs` | 4-6 d |
| 8 | **Tutorial**: `tutorial.json` + step machine (movement, kills, report to 120/quest 44, naval steps via 121), replacing the `NoviceCommands` stub. | new `Data/Tutorial.cs`; `Commands/Commands/QuestCommands.cs`, `Sessions/ClientSession.Quests.cs`, `Persistence/CharacterRecord.Progress.cs` | 3-4 d |
| 9 | **Optional refactors (no content gain)**: move Lessons/UniqueSkillCatalog/stunt lists/SkillTitles from `ClientSession.Skills.cs` to JSON. Add `gestures.json`, `stall.ArticleNames`, and the mail/trade/stall constants. Add a localization catalog. | `Sessions/ClientSession.Skills.cs` and others | 1-3 d |
| 10 | Creation `Cities{Id,DescriptionKey}` and `InitialShortcuts`: change `CreationData.Cities` type (or convert in the script) only if the description keys are wanted. | `Data/GameData.cs`, `Handlers/LoginHandlers.cs` | 0.5 d |

Data-only wins (steps 0-3 minus ocean exits): about 2 days. Full parity of listed content: about 3-4 weeks.

Conversion rules for the script:
- `npcs`: skip ids 91001-91004 unless `--with-prologue`. Map an unknown `Action` to `Bye`, or fail loudly if the C# enum lacks it.
- `quests`: drop the serialized `ReturnTo`/`RecordType` (computed in C#). Hold back Kill-to-Bring changes unless `--with-loot`.
- `creation`: flatten `Cities[].Id` to `int[]` unless the C# type is changed.
- Never read `*-fixtures.json` or the stale C++ `data/game/{npcs,monsters,quests,recipes,rules,scenelinks,seanpcs,ships}.json`.

## 5. Licensing and attribution

- The C++ repo has **no LICENSE file**. The README and README.ES mention no license, and the GitHub API reports `license: null` (public repo `github.com/oscarafdev/vco-game-server`, owner `oscarafdev`, contributor Carlos Gaviria).
- Without a license, default copyright applies: **no permission to copy, modify or redistribute** is granted. That covers the hand-authored JSON (dialogue text, quest offers, prologue pages, Spanish localization) and the C++ code.
- The facts underneath (client ids, coordinates read from client INI files, item ids) come from the original game client. Neither repo owns those, and both depend on them. Hand-written prose and structure in the C++ JSON are the C++ authors' work.
- This C# repo also has no LICENSE file.
- Recommendation: before running the import or committing imported data, ask `oscarafdev` for permission or a license (an issue on the repo is enough). Until then, re-derive positions, ids and links from the client resources (the method is in C++ `docs/port-research.md`) instead of copying text. Whatever is imported, credit the source in the commit message and the README ("Content partly derived from oscarafdev/vco-game-server, used with permission"). Treat C++ code as a behavioural reference only.
