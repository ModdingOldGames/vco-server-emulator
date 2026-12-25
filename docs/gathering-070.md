# Collection and fieldwork in OpenVCO 0.70

## Sources and confidence

* The April 16, 2008 [IGG player guide](https://web.archive.org/web/20090607234248/http://forum.vc.igg.com/viewthread.php?tid=27038) supplies suburb and island bands. The [archived transcription](../data/game/research-070/igg-forum/gathering_found.csv) includes thread and post identifiers. [StrategyWiki Materials](https://strategywiki.org/wiki/Voyage_Century/Materials) and the [French guide](https://fr.wikibooks.org/wiki/Voyage_Century_Online/Guide_des_ressources) corroborate the Athens district, Study progression and trees at Beirut Dock. For Hamburg the IGG table takes precedence over the later StrategyWiki inversion. Map marks in 0.70 supply only a handful of explicit districts.
* [Fishing catches](https://strategywiki.org/wiki/Voyage_Century/Fishing) and the per-node source notes in [resources.json](../data/game/generated/resources.json) distinguish the offshore catch lists from the generic fallback (*). The offshore area covers the scene. The grades include material bycatch. Conch finds have a separate roll.
* The player's BBO test supplies the 12-second interval and the two failure outcomes. The 2026-12-14 06:35 capture places a logger at 262.4, −117.8 in Athens Suburb. The old map has no baked trunk there, so a standing client tree is placed within axe reach. Elsewhere the server checks the material and shape of each mesh component. The 0.70 tree models also contain awnings, lamps, stonework and fences. Only visible components with recognized tree materials qualify. For tall trees with wide branches, the bottom metre of the trunk determines the picking point. Venice City's old district came entirely from props. Timber remains available in Venice Suburb. City trees use their local band by inference. Decorative port trees do not create districts. Beirut Dock retains its documented timber and Crete retains its separate island table. Older generated catalogues are filtered by the server and the harvest picker. Where there is no district marker, generated positions on the walk surface are estimates. Santa Maria combines the block and stack bands in the table. Hurricane Island's guide goes to 12, while the available catalogue ends at log 10 and ore 11. The table shows possible rolls before skill limits.
* No located guide supplies the original server RNG. The [Timber Part 2 player guide](https://voyage-centurybr.page.tl/Timber-_-Part2.htm) estimates 60%, 30% and 10% from lowest to highest. It also names Crete Beach and supports the Hamburg wood band. We use its estimate on three-grade tables including ore and the three-grade fisheries. For other fishing tables the assumed weight halves for each successive available grade. Items within each grade share its weight equally. Special materials such as Cold Iron and Eaglewood retain estimated grades. A player needs the worn tool (nets use fishing equipment rules), a sufficient tool cap, effective skill 1 + 10 × (grade − 1), and for ore or wood the corresponding Study rank. The [BBO wood guide](https://bbo-buffy1996.de.tl/Holz.htm) gives the skill thresholds for processing. Applying these to collection is an inference. [17173's skill table](https://hhsj.17173.com/skill/skill.htm) confirms that Study unlocks higher grades. The tutor's Study thresholds are 1, 7, 13 and so on through 55. The 0.70 rules cap Study at 10, so ore 11 is an advanced roll that cannot currently be collected. An inaccessible grade gives the advanced-resource prompt without a reroll. Otherwise the estimated chance starts at 60%, rises four percentage points per extra skill level and caps at 95%. Ordinary failure awards a quarter of work experience. Each attempt costs 2 SP and normally 1 tool wear. Net Maintenance can save wear.
* The first stroke or cast rolls on arrival. The next eligible roll is 12 seconds later, even after failure or reselecting a target. Moving stops repeated work. Sowing and picking seeds retain their 2.5-second interval. Population simulation accounts for time, skill, tools and Study. Its separate simulation speed and SP budget still apply.
* Mining and felling fill those 12 seconds with strokes: the working action plays at 0, 4 and 8 seconds (ClientSession.StrokesPerFind = 3; a 0.70 player remembers three swings and the find on the third, report 2026-12-24 GATHER-01). The first roll keeps its moment, the first stroke, so nothing takes longer; every later ore or log comes after three strokes.

## Voyage Log

Ctrl+F opens the shared task list and tracker controls. Click a linked name to travel and speak to that NPC. Movement cancels the trip. The tracker remembers its visibility, collapsed state and individual selections per character. The Archive preserves the original finding cards and memories.

[Exploration](https://voyagecentury.fandom.com/wiki/Exploration) came with Atlantis. The later level-120 region list and reward schedule do not exist in this world. This adaptation is available from the start. It uses seven coasts plus World Ocean, assigns high-seas findings by nearest market port, and credits existing discoveries immediately. Hunts, logs, ore and fishing counts accumulate from installation. Each goal pays its points once. Each region has its own persistent reward milestones. The 1,000-point Rare Gold (20) reward follows the reference. Earlier milestones, points per grade and local goals are server choices. The server calculates the score from the character record and rejects duplicate claims.

## District table

Generated from the 0.70 resource nodes. Blank activities use a dash. The ID disambiguates scenes with shared display names.

| Scene | Wood | Ore | Fishing |
| --- | --- | --- | --- |
| Accra Offshore (1039003) | — | — | 1, 2, 5, 10 |
| Aden Offshore (1044003) | — | — | 1, 2, 5, 8 |
| Alexander City (1032001) | 1–3 | — | — |
| Alexander Offshore (1032003) | — | — | 1, 2, 5 |
| Alexander Suburb (1032999) | 1–3 | 1–3 | — |
| Algiers Offshore (1034003) | — | — | 1, 2, 3, 5 |
| Algiers Suburb (1034999) | 2–4 | 1–3 | — |
| Amsterdam Offshore (1008003) | — | — | 1, 4, 5, 8 |
| Athens City (1024001) | 1–3 | — | — |
| Athens Offshore (1024003) | — | — | 1, 2, 5 |
| Athens Suburb (1024999) | 1–3 | 1–3 | — |
| Barcelona City (1016001) | 2–4 | — | — |
| Barcelona Offshore (1016003) | — | — | 1, 2, 3, 5 |
| Barcelona Suburb (1016999) | 2–4 | 1–3 | — |
| Basra Offshore (1047003) | — | — | 1, 2, 5, 7 |
| Basra Suburb (1047999) | 7–9 | 6–8 | — |
| Beijing City (1058001) | 6–8 | — | — |
| Beijing Suburb (1058999) | 6–8 | 7–9 | — |
| Beirut City (1030001) | 1–3 | — | — |
| Beirut Offshore (1030003) | — | — | 1, 2, 5 |
| Beirut Port (1030002) | 1–3 | — | — |
| Beirut Suburb (1030999) | 1–3 | 1–3 | — |
| Bombay Offshore (1048003) | — | — | 1, 2, 6, 7 |
| Bombay Suburb (1048999) | 7–9 | 6–8 | — |
| Bordeaux Offshore (1010003) | — | — | 1, 4, 5, 8 |
| Cape Town Offshore (1041003) | — | — | 1, 2, 5, 7 |
| Cape Town Suburb (1041999) | 5–7 | 6–8 | — |
| Cliff valley (1601022) | 10 | — | — |
| Colony 1 stage 3 (1701003) | — | — | 1–5 * |
| Colony 2 stage 3 (1702003) | — | — | 1–5 * |
| Colony 3 stage 3 (1703003) | — | — | 1–5 * |
| Colony 4 stage 3 (1704003) | — | — | 1–5 * |
| Congo Jungle (1040999) | 8–10 | — | — |
| Corsica Inland (1504999) | 1–3 | 2–4 | — |
| Corsica Offshore (1504003) | — | — | 1–5 * |
| Crete Dock (1505002) | 3–5 | 3–5 | — |
| Crete Offshore (1505003) | — | — | 1–5 * |
| Cyprus Island (1506001) | 1–3 | 1–3 | — |
| Dakar Offshore (1038003) | — | — | 1, 2, 5, 10 |
| Edo Offshore (1056003) | — | — | 1, 2, 4, 6, 7, 8, 9 |
| Faial Beach (1509002) | 5–7 | — | — |
| Faial Inland (1509001) | 5–7 | 4–6 | — |
| Genoa City (1018001) | 1–3 | — | — |
| Genoa Offshore (1018003) | — | — | 1, 2, 3, 5 |
| Genoa Suburb (1018999) | 1–3 | 2–4 | — |
| Hamburg City (1003001) | 3–5 | — | — |
| Hamburg Offshore (1003003) | — | — | 1, 2, 3, 7, 8 |
| Hamburg Suburb (1003999) | 3–5 | 2–4 | — |
| Hurricane Island Beach (1601020) | — | 10 | — |
| Istanbul City (1026001) | 1–3 | — | — |
| Istanbul Offshore (1026003) | — | — | 1, 2, 5 |
| Istanbul Suburb (1026999) | 1–3 | 1–3 | — |
| Jejudo Suburb (1059999) | 6–8 | 7–9 | — |
| Jejudo Village (1059001) | 6–8 | — | — |
| Las Palmas City (1037001) | 3–5 | — | — |
| Las Palmas Offshore (1037003) | — | — | 1, 2, 3, 4, 6 |
| Las Palmas Suburb (1037999) | 3–5 | 4–6 | — |
| Lemnos Isle (1507001) | 1–3 | 2–4 | — |
| Lisbon City (1011001) | 3–5 | — | — |
| Lisbon Offshore (1011003) | — | — | 1, 3, 4, 6 |
| Lisbon Suburb (1011999) | 3–5 | 4–6 | — |
| London City (1007001) | 3–5 | — | — |
| London Offshore (1007003) | — | — | 1, 2, 3, 7, 8 |
| London Suburb (1007999) | 3–5 | 2–4 | — |
| Luanda Offshore (1040003) | — | — | 1, 2, 5, 10 |
| Madagascar (1503001) | 7–9 | 8–10 | — |
| Madeira City (1036001) | 4–6 | — | — |
| Madeira Offshore (1036003) | — | — | 1, 2, 5 |
| Madeira Suburb (1036999) | 4–6 | 3–5 | — |
| Malacca Offshore (1050003) | — | — | 1, 2, 3, 6, 7 |
| Mallorca Caves (1508018) | — | 3–5 | — |
| Mallorca Inland (1508011) | 1–3 | 2–4 | — |
| Mogadishu Offshore (1043003) | — | — | 1, 2, 3, 5, 7 |
| Mogadishu Suburb (1043999) | 6–8 | 7–9 | — |
| Mozambique Offshore (1042003) | — | — | 1, 2, 3, 5, 7 |
| Muscat Offshore (1046003) | — | — | 1, 2, 5, 8 |
| Nagasaki Offshore (1055003) | — | — | 1, 6, 7 |
| Oslo City (1001001) | 3–5 | — | — |
| Oslo Offshore (1001003) | — | — | 1, 4, 7, 8 |
| Oslo Suburb (1001999) | 3–5 | 2–4 | — |
| Quanzhou Offshore (1053003) | — | — | 1, 2, 4, 6, 8, 9 |
| Reykjavik Offshore (1004003) | — | — | 1, 2, 3, 4, 7, 8 |
| Reykjavik Suburb (1004999) | 3–5 | 4–6 | — |
| Santa Maria Island (1509011) | 5–7 | 4–7 | — |
| Sardinia (1501001) | 2–4 | 3–5 | — |
| Semarang Offshore (1051003) | — | — | 1, 3, 6, 7 |
| Semarang Suburb (1051999) | 7–9 | 6–8 | — |
| Seoul Port (1054003) | — | — | 1, 2, 4, 6, 8, 9 |
| Seville City (1012001) | 4–6 | — | — |
| Seville Offshore (1012003) | — | — | 1, 2, 3, 4, 6 |
| Seville Suburb (1012999) | 4–6 | 3–5 | — |
| Sicily Caves (1508008) | — | 3–5 | — |
| Sicily Island Inland (1508001) | 1–3 | 2–4 | — |
| Sri Lanka Offshore (1049003) | — | — | 1, 2, 6, 7 |
| Stockholm City (1035001) | 4–6 | — | — |
| Stockholm Offshore (1035003) | — | — | 1, 2, 3, 4, 5, 8 |
| Stockholm Suburb (1035999) | 4–6 | 3–5 | — |
| Suez Offshore (1045003) | — | — | 1, 2, 5, 8 |
| Taiwan Island (1510001) | 6–8 | 5–7 | — |
| Thassos Island (1502001) | 2–4 | 1–3 | — |
| Tourane Offshore (1052003) | — | — | 1, 2, 3, 6, 7 |
| Tripoli City (1033001) | 1–3 | — | — |
| Tripoli Offshore (1033003) | — | — | 1, 2, 5 |
| Tripoli Suburb (1033999) | 1–3 | 1–3 | — |
| Ulleung Suburb (1060999) | 7–9 | 6–8 | — |
| Ulleung Village (1060001) | 7–9 | — | — |
| Venice Offshore (1022003) | — | — | 1, 2, 5 |
| Venice Suburb (1022999) | 1–3 | 1–3 | — |
| Zhigu Offshore (1057003) | — | — | 1, 2, 4, 6, 8, 9 |
