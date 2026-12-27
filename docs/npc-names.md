# NPC names and titles

Owner request (December 2026, after Discord feedback): a person whose head says "Novice Player Trainer" or "Holiday Points
Exchanger" breaks immersion. Every NPC now has a **personal name** and, under it, a **title**: "Andreas" / "Skill Tutor" in
Athens, "Shi Yongxiang" / "Dockmaster" in Quanzhou.

## The 0.70 name stays the key

`NpcDefinition.Name` (and the wire property `Name`, the Npc_Places column `Name`, the atlas `AtlasNpc.Name`) is still the 0.70
name. Every lookup matches on it: quests, bots, Find NPC, town services, the Unity client's role detection (TownLife,
NpcDirectory.Classify, AutoPanels070), scripts and chat commands. Only what players read changes:

| Helper | Example | Used for |
|---|---|---|
| `Shown` | Andreas | target frame, Find NPC banner, bot messages |
| `Label` | Andreas, Skill Tutor | dialogue window title, Find NPC list, Codex, handbook, map tooltip |
| `Called` | Andreas the Skill Tutor | quest texts, Voyage Log objectives and contacts |

An NPC without a personal name (monsters, ambient walkers, chests) shows his 0.70 name as before. A title is omitted when it is
empty or the same as the name.

## Data

- `data/game/npc-names.csv`: one row per NPC (`id,city,scene,original,name,title,source`). This is the review file, and the
  owner can edit it. `id` is the NPC id, or `event:<key>` for the event NPCs of events.json (their ids are handed out at load).
  `source` says where a new row came from: `pool: <culture>`, `0.70 name`, `curated from the 0.70 name`, `not a person`.
- Generator (`tools/OpenVCO.ContentGen/Generator.NpcNames.cs`, last pass before writing): it keeps every row already in the
  table (by id when the 0.70 name agrees, else by scene and 0.70 name), so names never change across regenerations or wipes.
  Only a new NPC gets a new row:
  - A 0.70 service role (`NpcRoleTitles`: "Docker" becomes "Dockmaster") gets a name from the culture pool of its city
    (`NpcNamePools.cs`). The name is picked by an FNV hash of city, role and ordinal, never twice in one city, and is a woman's
    name for a woman's portrait. Priests and missionaries outside Christian Europe get a European missionary's name. A
    colony's stages share one person per role.
  - A story, event or special NPC (`NpcNamesCurated.cs`, by 0.70 name): a person keeps the 0.70 name (a role in brackets
    moves to the title: "Verne (Profession Mentor)" becomes Verne / Profession Mentor). A role gets a pooled name. Gods,
    guardians and spirits keep their 0.70 name with no title. An empty title means the sources give no role.
  - The rulers the server places (`NpcCourts`, rules.json Nobility.Courts) get their almanac name and title.
  - Greetings that introduce the NPC by his role ("I am Points Exchanger") and greetings that send the player to another
    NPC by role and city ("visit the Arena Manager in Seville") use the names.
- The generated npcs.json carries `PersonalName` and `Title`. The server applies the table again at load to every NPC,
  including those only the server makes (Apothecary, pet merchants, rulers, jewel exchange, fleet envoy, event NPCs), so an
  edit to the CSV takes effect on the next server start without a regeneration.

Looks: the 0.70 client has no table of NPC models. Most come from BBO's dialogue portraits; the rest were a rotation over eight people, so
some women were men. `data/game/npc-looks.csv` (person, scene, name, model, sex, source, reason) replaces such guesses
(`Generator.NpcLooks.cs`, before the names): `bbo` where BBO shows the person, else our choice by name and quest texts. It refuses to
replace a sourced model. The portrait and the voice (`VoicePeople`) follow the model, and a pooled name is a woman's when the model is.

To rename an NPC, edit his row in the CSV. To rename a whole culture, edit `NpcNamePools.cs`, then delete the rows you want
regenerated.

## Wire

- Spawn properties `PersonalName` and `NpcTitle` (appended to properties.json; the 0.70 client ignores them).
- Npc_Places (table 41) gains the columns `PersonalName` and `Title` after `Options`.
- Voyage Log contacts carry `PersonalName`, `Title` and `Label`.
- Quest texts (offer, journal, done, ending, Voyage Log description and objective) name the quest's own NPCs as players
  see them (`NpcNames.Personalize`: "the Docker" becomes "Pedro the Dockmaster").

## Display (Unity client)

- Alt / hover plate: the personal name on its half-black box. The title is one size smaller, in the profession line's cream,
  on its own box between the name and the HP bar.
- Dialogue window: "Name, Title". Target frame: the name. Find NPC: "Name, Title" (search also matches the name and title).
- Map tooltip, Voyage Log contacts and tracker lines, trade-route quest lines, Codex and handbook use the same labels.

## Known data duplicates

A ruler who is also a 0.70 story NPC of his city is that NPC: the court (rules.json `Nobility.Courts` `Npc`) puts the
title option on the story NPC, who keeps his tasks. Toulson 29206 (Istanbul), Mandin 29193 (Tripoli), Elizabeth 29239
(London), Gustav 29246 (Stockholm) and Takahisa Tokugawa 29251 (Edo) once had a server-placed twin (958001, 958003, 958007,
958012, 958013) at the same spot; `NpcNamesTests.No_two_identical_NPCs_stand_at_the_same_spot` keeps it that way.

The 0.70 data has some people in two scenes of one port, which is not a duplicate: Ramesses (Alexander Tavern 28248 and the
Alliance agent 29501 in Alexander City), Dagama (the authenticator 28205 in Lisbon Port and the story NPC 29137 in Lisbon
City) and Icarus (the story NPC 29231 in Lisbon Port and the Alliance agent 29502 in Lisbon City).

## People the 0.70 map spells differently

The generator looks up a person's map2 pin by name, so a second spelling means "no world pin". `PinSpellings`
(`Generator.StoryJournal070.cs`) lists the pairs in use: Najibu = "Najipu", Ohitte = "Osite" (both in the Alexandria suburb)
and Albert = "Albertus" (Athens City, story 516). The whole world was checked on 2026-12-25: every NPC of ours without a sure
place against every pin of his city without an NPC. Caroline 29127 (Athens City, story 516) is Jarolim: the
title, the ending and the whole Chinese file (加洛林) name one man, so he has that name now, and with it the look BBO shows (`TextFixes`).
His pin is (96.3, -36.8) in Athens Suburb; he stays in the city, where the story sends the player.

Coceres and Coseres in Amsterdam City were one man, "Coceres(Evaluation Master)", standing twice at one pin. He is 29248 now,
the id of story 545, and authenticates discoveries as well; 28202 still leads to him (`FormerIds`, `GameData.FindNpc`).

Some people were put into the first scene of their city although their only pin is in another one (`PinQuarters`,
`Generator.QuestGivers070.cs`): Ross Schwimmer 28111, the Seville instructors 28153-28156 and Tomeu 29503 are in Seville Port;
Joseph Book 28116 and the London instructors 28157-28160 at London Dock; Russell 28125 in Lisbon Port; Mellace 28124 at Crete
Dock. Their quests name them by id. No beginner step leads to them, and city and port are free of monsters.
