# Quest journal audit (0.70 task.ini against data/game/generated/quests.json)

Date: 2026-12-20. Scope: all 1354 generated quests before this change (HEAD 8425e48), and the 1528 after it.
Source of truth: the 0.70 English `resource/ini/window/task.ini` (one journal line per story step, `<story><step>`;
`<story>9000` and up is the ending summary), read through `ClientText` (task: keys) and the per-step table
`data/game/research-070/story-journal-070.json` built from it. NPC homes come from the generated and hand-made NPC data
and the 0.70 world pins (`map2/<scene>.ini`).

Scripts used for the counts are one-off audit scripts (not kept in the repo); the data test
`tests/OpenVCO.Integration.Tests/StoryJournalTests.cs` now checks the story rules on every build.

## What was wrong (before)

| Finding | Quests | Where |
|---|---|---|
| Story steps made talk-only (`talk-only objective [deviation]`) | 99 steps in 34 chains | stories 503-546 |
| Journal steps missing from a chain | 174 steps | 44 chains (10 chains had no step at all: 508, 511, 514, 524, 525, 537, 539-542) |
| Offer "Go to X and find Y" | 126 | 99 story steps, 27 Ares expeditions (60101-65602) |
| Target in the wrong city | 55 of 99 story steps | the offer named the city of the target it was given, but that target was a duplicate placed in the story's home city instead of the person's 0.70 pin: e.g. Gonzalezi in Athens (his pin is Seville City 1012001), Geremi and Ellery in Athens (Algiers, Alexander) |
| Done text "Good, you found me." | 65 | story steps |
| Done text "So the story ends. You have done well." | 34 | last story steps (no 9000 ending shown) |
| Placeholder offer | 1 | quest 12 |
| Item, buy, pay, kill or visit objectives named by the journal but built as Talk or missing | all 99 old steps were Talk; the rebuilt chains have 87 item/kill/visit steps and 7 fees | e.g. 516 cutlass hand-in (5160150) and herb (5160400); 528 Horus Eye Talisman for 10,000 silver (5280500) |
| Giver or target not the person the journal names | 54 duplicate story NPCs | a story person generated again in Athens instead of the 0.70 pin |
| Article not in the item catalogue | 1 | quest 605 (DJ003193) |

Generic Done texts outside the story chains (templates, not journal-based; 0.70 has no NPC dialogue for them):
"Well done, captain." 574 (Instance Daily 144, 1.15 Quests 58, Main 49, 1.15 Quests 2 28), Adventurer 196, Labour 177,
Merchant 164, Ares 48/32/19, Prologue/Novice 9. They are short and fit the task; they are left as they are.

## What changed (after)

- 44 story chains rebuilt from the journal: 99 -> 273 steps. Every journal step is a step, with its journal line in the
  Voyage Log (JournalKey task:<step>, text word for word, markup cleaned by `JournalMarkup.Plain`) and the
  `<story>9000` ending shown in chat when the last step is turned in.
- Objectives: Talk 186, Deliver 49, Bring 24, Kill 9, Visit 5; 7 steps take silver (Fee).
- Giver/target: the journal's person in the scene of that person's 0.70 pin; 64 story NPCs added where only a pin
  existed, 54 unused duplicates dropped.
- Offer and Done lines: 1-2 sentences written from the step's journal line, naming the next person and city; Source
  says `dialogue [written: from journal]`.
- Rewards: each chain keeps its balanced total (silver, EXP, reputation, skill EXP checked chain by chain); a 0.70-sourced
  step keeps its own pay, the rest is spread over the new steps by weight (Kill 3, Bring/Visit 2, Talk/Deliver 1). The ten
  chains that had no step get a small estimate (100 silver and 300 EXP a step, 1,000 silver, 2,000 EXP and 20 reputation at
  the end), marked `rewards [estimate]`.
- New quest items ([estimate], no 0.70 article exists): OVS5220700 "Remond's Fine", OVS5320200 "Pension of Lobo's
  Brother", OVS5350500 "De Silva's Purse" (used by 5350500 and 5350600).
- After: no story step says "Good, you found me." or "Go to X and find Y"; every story step passes
  `QuestCompletability`.

## Chains (journal steps, steps before, steps after, objectives after)

| Story | Title | Journal | Before | After | Objectives |
|---|---|---|---|---|---|
| 503 | Get medicine to treat wounded soldiers | 2 | 2 | 2 | Bring 1, Talk 1 |
| 504 | Great Footprints | 18 | 9 | 18 | Bring 3, Deliver 3, Kill 2, Talk 10 |
| 505 | Galileo's Scientific Research | 4 | 1 | 4 | Deliver 2, Talk 1, Visit 1 |
| 506 | Venice's spices | 5 | 4 | 5 | Bring 2, Deliver 1, Talk 2 |
| 507 | Rampant pirates: Innocent Montreuil | 5 | 1 | 5 | Kill 1, Talk 4 |
| 508 | Rampant pirates: The mayor's trouble | 2 | 0 | 2 | Kill 1, Talk 1 |
| 509 | Counterattack Spain. | 3 | 1 | 3 | Bring 1, Kill 1, Talk 1 |
| 510 | The alliance with Britain | 10 | 3 | 10 | Bring 1, Talk 9 |
| 511 | Increase the taxation on affiliated countries: Tyranny | 7 | 0 | 7 | Talk 7 |
| 512 | Increase the taxes for affiliated nations: Combat violence against violence | 5 | 3 | 5 | Talk 5; pays 500 silver |
| 513 | Helpless Love | 15 | 2 | 15 | Bring 1, Deliver 4, Talk 10 |
| 514 | Investigate the family feud | 4 | 0 | 4 | Deliver 2, Talk 2 |
| 515 | Fall in Love with a Stranger | 15 | 7 | 15 | Deliver 3, Talk 12 |
| 516 | The story of Jarolim | 7 | 5 | 7 | Bring 1, Deliver 1, Talk 5 |
| 517 | Enroll sailors by force | 3 | 2 | 3 | Talk 3; pays 500 silver |
| 518 | Valuable Artwork | 4 | 2 | 4 | Bring 1, Deliver 1, Talk 2 |
| 519 | Visiting merchant | 5 | 1 | 5 | Deliver 1, Talk 3, Visit 1 |
| 520 | Opening new sea route: Dagama's wish | 5 | 3 | 5 | Deliver 3, Talk 2 |
| 521 | The reason behind inferior wine | 12 | 5 | 12 | Bring 1, Talk 11; pays 1,000 silver |
| 522 | Expansion of hunting witch action | 6 | 3 | 6 | Deliver 1, Talk 5 |
| 523 | Bordeaux grapes | 7 | 2 | 7 | Bring 1, Deliver 2, Talk 4 |
| 524 | Scimitar Pirate | 2 | 0 | 2 | Kill 1, Talk 1 |
| 525 | Collect information about British monastery | 3 | 0 | 3 | Talk 3 |
| 526 | Change of fate | 4 | 3 | 4 | Deliver 1, Talk 3 |
| 527 | Seek for rare treasure | 4 | 2 | 4 | Bring 1, Talk 3 |
| 528 | The secret of the pyramid: Search for Book of Death | 8 | 5 | 8 | Bring 1, Talk 7; pays 10,000 silver |
| 529 | The legend of Crete Island: The proof of hero | 7 | 3 | 7 | Deliver 3, Talk 3, Visit 1; pays 500 silver |
| 530 | Ambition to Venice | 10 | 5 | 10 | Bring 1, Deliver 1, Talk 8 |
| 531 | The war between politics and religion | 4 | 1 | 4 | Deliver 1, Talk 3 |
| 532 | The Worries of Martini Family | 5 | 2 | 5 | Deliver 2, Talk 3 |
| 533 | Evil transaction | 9 | 3 | 9 | Deliver 2, Talk 6, Visit 1 |
| 534 | The Black Demon of Congo jungle | 4 | 1 | 4 | Kill 1, Talk 3 |
| 535 | Tears of the bullfighter | 6 | 3 | 6 | Deliver 2, Talk 4 |
| 536 | The Koran in the Blue Mosque | 6 | 1 | 6 | Deliver 2, Talk 4 |
| 537 | The struggle under Kiz Kulesi | 6 | 0 | 6 | Bring 1, Talk 5; pays 5,000 silver |
| 538 | London Stonehenge | 4 | 2 | 4 | Deliver 1, Talk 3 |
| 539 | The uproar under the Big Ben | 8 | 0 | 8 | Bring 1, Deliver 2, Talk 5 |
| 540 | The phantom of the old grave | 2 | 0 | 2 | Bring 1, Talk 1 |
| 541 | Alchemy experiments in the Hanging Gardens | 2 | 0 | 2 | Kill 1, Talk 1 |
| 542 | Borobudur Temple Compounds | 1 | 0 | 1 | Bring 1 |
| 543 | The carnival in Venice | 6 | 1 | 6 | Bring 2, Deliver 1, Talk 3 |
| 544 | Comprehensive war of Europe | 9 | 5 | 9 | Bring 1, Deliver 2, Talk 6 |
| 545 | The Treasure of Genghis Khan | 8 | 4 | 8 | Bring 1, Deliver 1, Talk 6 |
| 546 | Revival of Mongolia | 11 | 2 | 11 | Deliver 4, Kill 2, Talk 5 |

## Curation notes (per chain)

- 503 Item given by Arrigo on 5030100 and brought to Suhrabu (Bring rather than Deliver because the Gives sits on the previous step).
- 504 Journal 'Harley' = pin 'Hayley' (Genoa City); journal 'Bishop Tyrano' = pin 'Tyrano Bishop'; journal 'Hassan'/'Hasan' = pin 'Hasan' (Alexander Tavern).
- 504 5040200 and 5040250 are alternatives (go to Robert alone / with Festa's letter); kept as Talk then Bring of the letter Festa gives on 5040100.
- 504 Bishop Tyrano's tip (no step key of its own) folded into the 5040550 offer; the Mallorca Cannibal chest and Crete Prophet visit (ending 5049002/5049003, keys 5041000-5041200 absent) folded into 5041300, which stays Talk (no article obtainable before Hayley).
- 504 Hasan's paid tip (5041450) has no step at Hasan, so no Fee could be placed; 5041450 stays Talk to Hussein.
- 504 Sea targets are ship classes (seacombat.json ranks); none of them are in monsters.json, which holds land monsters only.
- 504 Titles 5040001-5040005 are sub-chapter titles, not steps.
- 505 Tyrano Bishop pinned in Genoa City; the Genoa trip is a Visit since the journal has no step ending at him.
- 505 Titles 5050001-5050003 are sub-chapter titles.
- 506 'Alexandria' in 5060150 is the city (Alexander City), not the person pinned in Athens Suburb.
- 506 Abba Bakery pinned at Istanbul Port (generated NPCs place copies in Istanbul City and Venice City).
- 507 The old mother is Ursula (Athens City pin, named in the ending); Montreuil is dead and gets no step.
- 507 Jarolim ("Caroline" in the English file) has no pin in the city; generated NPC in Athens City 1024001 used (named in ending 5079000).
- 507 Crete Iron Hand Armed Ship is a sea ship class (seacombat.json), not in monsters.json.
- 508 'The mayor' = Alk (Athens City pin, ending 5089000); first giver Ursula per the ending.
- 508 Crete Jackal Armed Ship is a sea ship class (seacombat.json), not in monsters.json.
- 509 Hamburg Cannon Contract given by Wiltnam on 5090200 and brought to Antonio.
- 509 Golden Eye Raiding Ship is a sea ship class (seacombat.json), not in monsters.json.
- 510 The London 'passerby' is White (London City pin, named in ending 5109000).
- 510 5100800 should be a Bring of Romeo and Juliet but the book has no source; a Shakespeare step or shop would fix it.
- 510 Titles 5100001/5100002 are sub-chapter titles.
- 511 Journal 'King Aeoliah' = pin 'Aiolia' (Athens City); 'Hassan' = pin 'Hasan'.
- 511 The dump's 'King' pin (Dakar Tavern) is the Ottoman Sultan in the text, not an NPC to visit.
- 511 5110650 is an alternative of 5110150; order kept per journal.
- 512 Journal 'Hassan' = pin 'Hasan' (Alexander Tavern).
- 512 Hussein's 500-silver bribe in 5120100 is not modelled (no silver reward field).
- 513 Alesya (5130050/0100) is Aliser/Alisa elsewhere; same girl.
- 513 5130050 (refused) and 5130100 (accepted) are alternative lines; kept both, refusal first.
- 513 5130700 stays Talk: Luscious clothes / Candle Chaplet have no source in our data.
- 513 Shakespeare and Titus have no pins; Shakespeare uses generated London City NPC. Timed waits (one/two days) are plain return visits.
- 514 5140151 (Marshall first) and 5140152 (Gisippus first) are alternative orders; linearised as Marshall -> Gisippus -> back to Marshall -> Matteuzzo.
- 514 Both letters really come from Matteuzzo at the start; the second (IDName00004460, to the Nicolas) is modelled as handed over when 5140151 is accepted.
- 515 Pin name 'Toulson' (Istanbul City) used for journal 'Prince Toulson'; our generated 'Prince Toulson' in Beirut City is wrong.
- 515 Story has three chains (titles 0001-0003); chain starts at Ali (5150550) and Rustam (5150900) don't match the previous step's target, so the Offer carries an extra 'OfferBy' field naming the real speaker.
- 515 Imin has no pin (generated NPC in Beirut City). All Talk except the ornament and the two letters: no objects, purchases or kills in the journal.
- 516 Caroline (also 'Carolino' in 5160400) has no pin; generated NPC 29127 in Athens City. The ending text calls him Jarolim (pin Athens Suburb), and so does the whole Chinese file: one man, named Jarolim in Reborn since 2026-12-26.
- 516 Albert has no pin (generated NPC in Athens City).
- 517 Najibu's pin is spelled 'Najipu' (IDName00005430, Alexander Suburb). 'Malouda' is Maroondah (IDName00005432, Alexander Port): 0.70 knows no Malouda, and the IGG guide (2007) and the VCO Almanac (2008) both name Maroondah for this step. The journal line keeps the 0.70 wording.
- 517 Dump pin 'Alexandria' -> Athens Suburb is the NPC Alexandria, not the city; ignored.
- 518 Giver 'King of Athens' = pin Aiolia (Athens City; generated name 'Aiolia, King of Athens'). Dump pin 'King' -> Dakar Tavern is a different NPC.
- 518 Abdullah is not a named monster; mapped to Pirate King (Crete Inland, Aegean).
- 519 Giver Festa is inferred (first line only says the Free Merchant Alliance). OURS giver 'Tavern Keeper' dropped.
- 519 5190250 is Visit (Genoa Port) since the next line only says enough time was spent gathering information.
- 520 Dagama has no pin; generated NPCs at Lisbon City (29137) and Lisbon Port (28205, ending says 'Lisbon Port Navigator'); Lisbon City used.
- 520 Blueprint = Drawing of Sailing Ship (IDName00004473); potion = Voller's Herbs (IDName00004472).
- 521 Two rival branches after 5210500: Abel's bribe to Edward (5210650 -> 5210750) and Legoff's grape purchase from Cyrus (5210700 -> 5210800). Kept in journal order (interleaved); 5210650 and 5210700 carry an 'OfferBy' field because their real giver is not the previous step's target.
- 521 Fees taken from the 500-silver lines; Remond's anesthetic price is not given.
- 522 Two sub-chains (5220002 'The cost of a false accusation' starts at 5220600) kept in journal order; 5220600's Offer is spoken by Cyrus (previous target) on Kastel's behalf.
- 522 5220400 target Cyrus taken from ending 5229000 (village head grateful); the journal line itself names no next person.
- 522 Guertin-era Mary here is Cyrus's wife (pin Mary, Bordeaux City).
- 523 Guertin has no pin; his brother Lescaut stands in for him.
- 523 Three titled sub-chains run as one line; 5230500's Offer is spoken by Griux relaying Lescaut's news.
- 523 5230600: only Henry is used; Leon (also Bordeaux Tavern) and the Remond confrontation are folded into the Done/Offer text.
- 523 5230900: the stone goes to Geremi (ending 5239200: 'I finally sold it to Geremi'); Geremi has pins in London and Algiers, Algiers chosen.
- 524 Kill must end at Tross; the reward from Goodall (her daughter's dress) is only in the ending text.
- 525 No objects in the journal; all Talk. 5250250 is a wait-and-return step at Ahepdo.
- 526 Pin name is 'Dagama(evaluation master)' at Lisbon Port; 'Dagama' used. The ending calls the chieftain Sailu; pin and steps say Bukao.
- 526 Investing in Genoa Port has no amount in the journal, so no Fee.
- 527 Ending says Matteuzzo's friend lives in 'Sao Tome'; journal and pin say Seville.
- 528 Fee/Gives for the talisman put on 5280500 (the step that ends at Gonzalezi), not 5280600 as in the brief's example: line 5280600 is written after the purchase and sends the player to Geremi.
- 528 Geremi has pins in London and Algiers; Algiers used (journal says Algiers).
- 528 Grant's pin is Athens Suburb.
- 529 Mayeroff's mother is 'Samuel' in the journal; the pin and article (Boots made by Sabrina) say Sabrina, Alexander City.
- 529 The Hussein visit is merged into 5290300 (Visit Istanbul, return to Sabrina) so the boots can be handed over by Sabrina.
- 529 Prophet pin is 'Crete Prophet' at Crete Bandit Camp.
- 530 Two branches (help Ottomans: 0150,0350,0450,0550,0650 / help Venice: 0200,0400,0500,0600) kept in journal order; Offers are spoken by each branch's own previous NPC, not by the prior row.
- 530 'Ail' in 5300550 is Ali; 'Hamburger' is Hamburg.
- 531 5310200 uses Suhrabu (Beirut City) as the commoner, from the ending's 'organization led by Suhrabu'.
- 532 5320400 Offer is spoken by Lobo relaying Iberlain's request (second sub-chain).
- 532 Drake (London City) is in the journal but not tracked; only Aiolia is visited.
- 533 Journal 'Vasco da Gama' = pin 'Dagama(evaluation master)' at Lisbon Port; 'Dagama' used.
- 533 5330200 stays Talk: Priest Spike is an NPC pin in Goree Island Dungeon, not a monster; the fight in the ending is not tracked (Portuguese/Spanish Slave-monger spawn there if a Kill is wanted).
- 533 5330700 names no Venetian NPC, so it is a Visit to Venice City (1022001) returning to Antonio.
- 533 Icarus guards Torre de Belem; his pin is Lisbon Port. The final return to Bukao is only in the ending.
- 534 Giver West: the first line says the player met West at Luanda Port.
- 534 Mutassar has a pin (Congo Jungle) but no generated NPC yet.
- 535 Journal says 'De Silver'; pin spells 'De Silva' (Barcelona Suburb), used that.
- 535 No giver named in 5350100 ('heard of'); used the Barcelona Tavern Keeper.
- 535 Cervantes has no plain pin; pin 'Cervantes(Evaluation Master)' in Seville City, used name 'Cervantes'.
- 535 Two endings: 5359000 (glory) and 5359100 (tragedy).
- 536 Blue Mosque placed at Maulvi pin Istanbul City.
- 536 5360500 Gives the sample; 5360600 Deliver carries it (Massetto hands it at accept).
- 537 Two chains (titles 0001 medicine, 0002 tax), endings 5379000 and 5379100; merged into one line.
- 537 5370350 (pay 5000) and 5370400..0600 (mediate) look like alternatives for the tax; kept both in order.
- 537 Nathan pin: Istanbul Suburb.
- 538 Shakespeare has no pin; London City from generated NPC.
- 538 Encyclopedia of Britannia IDName00002134 (outside the 4447-4599 block). 5380300 Gives, 5380400 Deliver.
- 539 Queen is the pin 'Elizabeth' (London City).
- 539 No 5390500 line: the report back to the Queen is missing, so 5390600 starts from Edward.
- 539 5390900 says only that the Queen agreed; made it a Deliver of Performance License 4525 to close the loop.
- 539 Shakespeare has no pin; London City from generated NPC.
- 540 Ramayana IDName00002137 is outside the story block.
- 541 Hasan has pins in Alexander Tavern and Basra Port; Basra Port used.
- 541 Goblin Dart Thrower / Poison Dart Thrower have no spawns; Dart Goblin, Poison Dart Goblin and Jungle Goblin do.
- 542 Journal 'Mr. Wang'; pin "Wang Er' ge" at Semarang Port.
- 542 Sarira IDName00002139; drop monster chosen by scene.
- 543 Two chains (Invitation, Import), endings 5439000 and 5439100; merged.
- 543 5430300 says the porcelain was already given; made it the Bring step.
- 544 Three branches (Vatican/Spain 0350,0550; England 0400,0500,0600,0800,0900) merged in journal order, so some givers do not match; offers are worded so they still read right.
- 544 Iclowes and Mtheva have no pins; placed Iclowes in London City (Drake). Mtheva is not a step.
- 544 Endings 5449000-5449400 are branch summaries.
- 545 No 5450300 line: the Artes step (Alexander City pin) is missing; 5450400 goes from Abba Bakery to the Crete Prophet.
- 545 Journal 'prophet from Cret' = pin 'Crete Prophet' (Crete Bandit Camp).
- 545 Coceres has no pin; Amsterdam City from the text.
- 545 'Saint Paladin Sword' = Paladin Sword IDName00000389.
- 546 Chen Wenting = pin 'Chen Wen Ting' (Malacca Port).
- 546 Ming emperor = pin 'Imperial' (Beijing City).
- 546 Admiral Yi / General Lee are the same man; no pin, placed at Seoul Port 1054001.
- 546 No 5460500/5460800 lines; gaps were bridged.
- 546 Endings 5469000 (help Korea) and 5469001 (help Shogun) are branches; 5469100 Seoul saved.

## Checked

- Data test `StoryJournalTests`: every journal step is a step with its journal line; every story step can be completed;
  no story offer says "Go to X and find Y" or Done "Good, you found me."; Gonzalezi stands in Seville; 516 and 528 play
  to their ending in a session (journal line, fee, talisman, ending key).
- Bot test `BotStoryChainTests`: a player bot plays 516 and 528 to the end on its own (buys the cutlass, sails to Tripoli,
  Seville and Algiers, pays the 10,000 silver).
- In game (OpenVCO client against an own server on 3480): 516 and 528 played through with GM shortcuts for travel and
  the level gates. The Voyage Log shows the journal line as the task description and links the people with their city;
  the ending appears when the last step is turned in. Screenshots: `<workspace>/audit-shots/quest-journal/`.

## Open points

- The 0.70 client shows the journal by task id: `dlgLog.cpp` strings in `UILogic_Main.dll` read task.ini by key, so
  OfferKey/JournalKey `task:<id>` match what 0.70 showed (string evidence only; the logbook UI itself was not run).
- The ending is a chat line when the chain's last step is turned in, and the Voyage Log's "Finished stories" tab shows it
  again (second pass below). The client's message box cannot fit a long ending (tested with 528, it overflows).
- 29 story Talk steps return to the same person (a "come back later" step in the journal). They complete on the next talk.
- Some objectives stay Talk because the world has no source for the article: 5100800 (Romeo and Juliet), 5130700,
  5460900, story 539's Pure Iron; 5041450 (Hasan's paid tip) has no step at Hasan to carry the fee.
- 5460100: the journal names "Nanyang Skeleton Armed Ship", which the world does not spawn; the Nanyang Tiger Armed Ship
  stands in [deviation].
- Mid-chain profession-level gates from the old steps remain (e.g. 516 step 6 at level 14, 528 step 8 at level 20); the
  server now says who will have the next task and at which level.
- Stories 401-415: built or skipped in the second pass (below).
- The Christmas quests 529-536, 538, 543-546 (event, ids taken by stories) keep their journal key on the first step.
- The 27 Ares expedition quests: rebuilt from their journal steps in the second pass (below).

## Second pass (Ares expeditions, stories 401-415, endings, turn-in lines, scan)

### Ares expeditions (60101-65602)

`data/game/research-070/ares-journal-070.json`, applied by `Generator.AresJournal070.cs` after the story chains. Each of
the 27 expeditions takes its objective from its own task.ini journal step (`<id>01`, multi-step `<id>02`, `<id>03`):
kills of the named monsters at the named place (the Pyramid in the Alexandria suburb, the Seville suburb, ...), the
articles the journal asks to bring back, and the talks/deliveries of 64502 (Nalin at Suez -> Xuan Zhi at Sri Lanka ->
Nalin) and 65101 (Taoist Ma, the fox hunt, back to the Alliance master). No offer says "Go to the Oslo Instance 0 ..."
any more. Offers and turn-in lines are written from the journal and marked `dialogue [written: from journal]`.
Split expeditions pay their full reward (silver, EXP, reputation, the drawing of drawing_sources_070.csv) on their last
step, and quests that waited for the first step now wait for the last.

Deviations: 64902 and 413 name the "Nanyang Tiger Armed Ship"; the world spawns the same ship as South Sea Tiger Armed
Ship. 65102 leaves out Chinese Medical Liquor (no source in the world). Monster names not in the generator's own lists
are checked by `QuestCompletability` (all spawn).

### Stories 401-415

Built in `story-journal-070.json` like the 5xx stories (the 4xx stories have no `<story>9000` ending line):
401 Clark (Hamburg), 402 Dan Wall / Hiratsuka Taro (Seoul, Nagasaki), 403 Orwell / Pamafes (Hamburg suburb, Athens),
404 Adatol (Seville tavern), 405 Philhouse (Oslo), 406 Cathelin (Cape Town), 407 Butcher Li (Beijing), 408 Helen
(Athens), 413 Ambo (Istanbul). The journal glues names to places ("Adatolin Seville", "Amboin Istanbul",
"Philhouse in Oslohopes"); the people are the 0.70 pins of those names. Most of them are treasure hunts: the article is
dug up with the treasure map system (now counted as a source by `QuestCompletability`).
Rewards follow the estimate path: 100 x weight silver and 300 x weight EXP a step, last step 1,000 silver, 2,000 EXP
and 20 reputation. A treasure hand-in gives up an artefact worth more than that; that is the 0.70 trade, not inflated.
Deviations: 404 kills Corsica Steel Tooth smugglers (the journal's Golden Eye rank does not spawn there); 405 leaves out
Akvavit (no source).

Skipped (written down in the table notes): 409, 411, 412, 414 and 415 ask for articles that are not items in 0.70 data
or have no source in the world; 410 has no journal steps. Skipping them keeps every shown quest completable.

### Endings

Server: `VoyageLog stories` (`ClientSession.FinishedStories`) returns each finished story chain, newest first, with its
title, the journal line of every step and the ending. Client: the Voyage Log has a "Finished stories" tab (list on the
left, paper page with JOURNAL and ENDING on the right, in the panel's own style). The chat line on the last turn-in stays.

### Turn-in lines

1,246 quests ended on a generic line ("Well done, captain.", "The Adventurer Alliance has verified your work.", ...).
27 are the Ares expeditions above. Of the other 1,219: 860 now have a short line written from their own 0.70 journal or
Tasks.ini description (`quest-lines-070.json`, marked `dialogue [written: from journal/description]`); 68 of them also
replace the template offer ("... you will not go unrewarded"). 359 keep the generic line: 112 plain repeatable
kill/collect tasks, 45 whose only text is the bare objective, 202 with no own text (196 Adventurer "Authenticate X",
6 novice tasks). The written lines name no NPC role ("Tavern Boss", "Shipyard Boss", ...): NPCs are getting personal
names, so lines say "the tavern", "the shipyard".

### Descriptive NPC names in quest prose

NPCs with a descriptive 0.70 name get a personal name and title in `data/game/npc-names.csv` (NPC-names pass); the
server puts it in wherever a quest text uses the exact 0.70 name. Prose that describes them in other words is rewritten by
`Generator.QuestNpcNames070.cs` from `quest-npc-names-070.json`, with the name read from the table: 1051 ("a young man,
Sotiris, from drowning"; "robbed Sotiris"), 33/34/35 ("the diligent miner/farmer/timberjack" -> "Klaus the Miner" ...).
No other quest describes a descriptive NPC in other words (checked against all 46 such rows).

### Scan of every quest

- Givers and targets: every id exists. 79 quests have no giver; they are 0.70 event and test tasks and stay hidden.
- Wrong city in the offer: the hits are hidden giverless quests that fall back to Verne for the turn-in; 529 and 805
  are false positives (the city named is the right one).
- Placeholder text: quest 12 showed "Task 12" (its Tasks.ini context is a stub); a stub context now falls back to the
  summary. Quest 12 itself is a giverless 0.70 test task and stays hidden.
- Steps that cannot be completed: `QuestCompletability` now also counts treasure digs and discovery logbooks as sources;
  160 (Magical Flute) and 127 (Costume Day) were completable after all and left the hidden list.
- The Tortue City chain 49-66 stays hidden: its reward keys `IDName_EspRes000104..115` are names only, with no item data.
