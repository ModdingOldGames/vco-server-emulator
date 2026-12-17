# BBO-Wiki cross-reference: Soldier96 rc8 non-sea bugs (2026-12-17)

Domain: the instance portals and quest givers (INST-01), hover profession and level (BOTS-01), hotbar pages (SKILL-06),
movement delay (MOVE-01) and the paperdoll and bag at sea (UI-04). Evidence order: the 0.70 client, then period
English sources, then BBO-Wiki (read-only: data/csv/quest_places.csv, the VCO070 and BBO rows).

## INST-01: instance portals and their quest NPCs

| Thing | Ours before | 0.70 client | BBO-Wiki | Decision | Source |
|---|---|---|---|---|---|
| Mallorca Instance portal | none (only the "Cavern" doors on Mallorca Inland) | map2/1508012 oldcopy0001 "Go to the Mallorca Instance" (-28.0, -9.9) | BBO map mark (-29.3, -10.5) and world pin (-28.0, -9.9) | portal at the 0.70 pin | map2 [high] |
| Cretan Labyrinth portal | none (only "Double-axed Labyrinth Entrance" (-121, 18)) | map2/1505999 oldcopy0002 (-104.65, 29.82) | same pin | portal at the pin | map2 [high] |
| Madagascar portal | none | map2/1503001 oldcopy0004 (57.44, -230.78) | world pin same; map mark (62.0, -232.6) | portal at the world pin | map2 [high] |
| Taj Mahal portal | a "Taj Mahal" door at (-314.6, -172.9) [research, no pin] | oldcopy0005 (-318.49, -174.99); open entrance IDName00003336 (-316.49, -194.99) | same pins | portal at oldcopy0005; the old door moves to its own pin | map2 [high] |
| Imperial Mausoleum portal | none (only "Enter Imperial Mausoleum" (-364, 202.6)) | oldcopy0012 "1st floor of the Imperial Mausoleum" (-332.03, 189.47) | none listed | portal at the pin | map2 [high] |
| Madagascar Cave door | (27.78, -228.22) [research, no pin] | IDName00006055 (113.44, -239.58) | none | moved to the pin | map2 [high] |
| Sandy | two: Mallorca Inland near spawn [low], and Mallorca Beach at the pin | oldcopy0030 Mallorca Beach (-22.0, -8.6); e-book text "Mallorca Inland" | VCO070: NewTask 891 names scene 1508011 without a pin; 1073/1074 Mallorca Beach pin | one Sandy at the Beach pin (6 m from the portal) | map2 + NewTask [high] |
| Samaris | Crete Inland (-35.73, -15.49) near spawn [low] | oldcopy0017 (-104.65, 29.82) | same | 3 m off the pin | map2 [high]; offset [server] |
| Paul | Madagascar (33.1, -228.2) near spawn [low] | oldcopy0019 (57.44, -230.78) | same | 3 m off the pin | map2 [high]; offset [server] |
| Larry | Bombay Suburb (-338.5, 76.02) near spawn [low] | NPC04855 (-318.49, -174.99) | same | 3 m off the pin | map2 [high]; offset [server] |
| Juice | Beijing Suburb (-34.56, -60.51) near spawn [low] | oldcopy0020 (-332.03, 189.47) | none listed | 3 m off the pin | map2 [high]; offset [server] |
| Entry rules | none (shared scenes) | ebooktask EB040701-705: profession 1-81 / 1-81 / 50-111 / 50-111 / 80-120, "team state" | not in BBO-Wiki | as the e-book | ebooktask [high] |
| Party size, lifetime, empty reset | none | not in the client | not in BBO-Wiki | 5, 120 min, 10 min | [server estimate], as Hurricane and the Mayan instance |

**Mallorca and Genoa in 0.70.** Mallorca is a 0.70 instance (EB040701, oldcopy0001, Sandy's daily quest 618). The 0.70
client has the Genoa scenes 1018008 "Genoa Cave" and 1018009 "Genoa Instance 9", but no portal, e-book page or quest
leads into them, so they stay unlinked. The Genoa naval instances are later content: the 0.70 client has no scenes for
the sea instances. Soldier's reference videos: d0Qsv1AjHrw "Seoul 200 instance (CN)" is later content.
5jEPnEvXEc8 "Hurricane Island Run - BBO" is BBO. jCQgH2b1Fxg "Bounty bay online majorque" is BBO Mallorca.
8ORZkNvSkhg "VCO - Crete Instance" is the VCO Crete instance. They were used only to confirm the layout: a portal and
an NPC at the entrance.

## BOTS-01: profession names on hover

| Value | Ours | 0.70 | BBO-Wiki | Decision | Source |
|---|---|---|---|---|---|
| Profession names (WorkType 1-5) | Royal Military Officer, Empery Guardian, Caribbean Pirate, Treasure Hunter, Armed Businessman | the same names (research070 Professions) | not compared (BBO renamed some careers) | the 0.70 names | 0.70 [high] |
| Level shown | the profession level (WorkLevel), else the character level | the 0.70 target window shows the profession badge and level | n/a | "<profession>  Lv N" under the name on hover or selection | layout [inference] |

## SKILL-06, MOVE-01, UI-04

BBO-Wiki has no data for these: hotbar page count, movement timing and paperdoll rendering are client behaviour.
The hotbar has 4 pages (0.70 shortcut bar, as before). Movement timing was measured on our own server (MovementLatencyTests).
