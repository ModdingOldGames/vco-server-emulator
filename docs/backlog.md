# Backlog

Planned work that is decided but not yet scheduled into a build.

## The version after bundle-5

1. **City Official investment (0.70 feature, not modelled).** The 0.70 Official menus (npc_menu gnnpc008 / npc01108; NpcTxt00000263/264/266/267/269) offer "Investment" in local businesses or local defense: raises Amity with that country and lowers the player's tax rate in that city. Build the 0.70 version (amounts, Amity per silver, tax floor, decay from period sources, else marked estimates); bots on fixed trade routes invest in their home ports. Exclude BBO's later shares/voting/dividend texts (NpcTxt00000918-925, BBO only). Owner, 2026-12-26: moved up to the top of this version (on 2026-12-17 it was put off until after rc8). Decided the same day: investment raises amity up to 60. In work by a61c014ea0c25589f on a branch of its own, not for bundle-5.
2. **Prison life: rats and a dice game (idea of Soldier96 and the owner, 2026-12-26).** Something to do while a captain sits in prison. Decided by the owner the same day: the dice are played for silver only, never for prison time; teeth: yes. In work by a61c014ea0c25589f on a branch of its own, not for bundle-5.
3. **A livelier sea arena (owner, 2026-12-26).** Buoys, spectator ships, sounds, battle music, and the arena nearer to the temples. In work by a53c15766e2428d4e on `sea-arena-look`, not for bundle-5.
4. **Fish shoals one can see (2026-12-26).** In every offshore water, clickable: the ship sails there and casts by itself. Fishing must not get slower, and bots and the Harvest script keep working. With a5207a9cff634cdae, not for bundle-5.
5. **Wreck loot (owner's yes to SEA-11, 2026-12-26).** A wreck stays where the ship went down, for 3 minutes and only for the sinker and his group; one click or the Pick Up toggle sails there and takes everything, and what does not fit stays in it. Silver, reputation, experience and the quest kill come at once. Bots and auto battle pick it up by themselves, and a short warning comes before a wreck with goods goes under. A player who stays near may lose nothing compared with today. With a5207a9cff634cdae on `wreck-loot`, not for bundle-5.
6. **Saving without stopping the world (2026-12-27, first of all).** The server writes the characters while it holds the game's lock, so a slow disk stops everybody; most likely a Windows restore point did so for 13 seconds. Plan, crash rule for articles on the ground and tests: docs/design/saving.md.
7. **"Vegetables is all the rage" (seen 2026-12-27).** The fashion news puts "is" behind every ware; plural wares need "are".
8. **Quint's Guard Captain drops "Advanced Hide" (seen 2026-12-27).** He is a man; his spoils should fit.
9. **The axe is too weak (measured 2026-12-27, DualWieldBalanceTests).** Damage a second on one monster, one sword = 100, all special skills: 68 at level 40, 73 at 100, 67 at 120 (Storm-Coast Boarding Axe 274, Espada Ropera 404); ordinary blows 68 to 78. Reasons: 1.7 s a swing against 1.4 s (BBO), 16 points less hit than the sword, 20 % less armour. What it gives instead: a third more attack on the article, Block (3 % a level to halve a blow), Defensive Stance (no armour penalty, +2 defence a level, ends with a step), Thunder Hack (target's dodge down), Rage of God (one blow of 300 % that ignores defence). It has no blow at several targets and no stun. The guide's "hit hard enough to make up for it" (land-combat.md, Weapons) is not true. Next: fights against groups of 3 and 5 monsters, with damage taken, then a proposal. It changes weapons players own: the owner decides.
10. **Following monsters that fall back (measured 2026-12-30).** Some end up to 7.5 m farther behind than their speed explains, most likely because a one-second leg that ends early loses the rest of its second. Figures: docs/monster-movement.md. Only if it looks wrong in the game or a measurement goes above 10 m.
11. **The pistol is weak up to level 40, two pistols most of all (measured 2026-12-30, PairTableTests).** One sword = 100: one pistol does 82 to 99 damage with 56 to 68 toughness at levels 10 to 40, two pistols 78 to 95 with 57 to 65. It comes from the pistol itself and its light armour, not from the second hand. Left as it is for now (docs/design/dual-wielding.md).
12. **Bots with two weapons before 40:** decided for the next version, see "The version after the big one".
13. **Closed: two axes striking together are overdriven for a moment (measured and heard 2026-12-31).** At full volume the mix is cut off for 8 to 13 ms in all, 1.1 ms at the longest. The owner listened to it in the film: "all sounds good and well timed". Not audible, nothing changes. Should it ever be heard: `OtherSide.SecondLoudness` 0.7 for a second hit of the same school leaves 2 to 3 ms by calculation.
14. **The camera swings aside at house corners (seen in Istanbul City 2026-12-31).** The automatic path runs 0.3 m along a house and turns round its corner at -27.3 / 84.9. At -27.0 / 86.0, of a wanted 5 m, 1.1 to 1.4 m are free with the camera 5 to 45 degrees towards the house, and all 5 m straight behind the captain or on the other side. Idea: with less than 2.5 m free, on land outside mazes and rooms, the view swings to the nearest free angle, at most 20 degrees, eased, only while he runs with "camera follows behind" and the player has not turned the view in the last 1.2 s. Not in this version: it would act in every narrow street and needs its own testing. A second idea, a captain drawn see-through in towns while a wall presses the camera close to him (as in mazes), was written and taken out again (client 432fc484, reverted in 2e814c5b): only an eye can judge it.

## Exchanges that gave nothing (branch quest-words-1231)

- **Three more withdrawn (2026-12-31, done).** The Purified Warlock in Lisbon took 10,000,000 silver and a Pure Gold Mask for the Purified
  White Dragon Armor (429, 430) and Helmet (432) and gave no armour: the prize is no article of the game. They are offered no longer, as
  151-158 and 431 since the first quest check. Who still has one of them open keeps silver and articles: the task is closed at the next
  login, with one line that says so, and no hand-in takes anything (`QuestBook.Withdrawn`, WithdrawnExchangeTests).
- **Four clothes exchanges withdrawn too (2026-12-31, done).** The Greedy tailor's European-style dresses (93, 94: 3,000,000 silver each),
  Rick's secret of the pirate's suit (131: 3,000,000) and the Imperial's New Clothes (144: 50,000,000): the original gives a costume that is
  no article of our game. The same closing of open ones. The fishing judge's lobster specimen (107: 40 shrimp shells, 10,000,000) is
  wanted by 106 alone, the step before it: withdrawn too, and 108 follows 106.
- **The Rosemary Seeds of 213 are given (2026-12-31, done).** The words promised 100 and none came.
- **The question before a large sum says what you get (2026-12-31, done).** From 100,000 silver, a hand-in names the sum and the reward
  before the yes or no. Bots are not asked and never pay such a sum (QuestPriceTests).
  *For the release notes:* "Before a task takes 100,000 silver or more, the question now also names what you get for it." and "The costume
  tailors and the fishing judge no longer take millions for things they cannot give or nobody needs. Open tasks of this kind close by
  themselves and you keep your silver."
  *For the release notes:* "The Purified Warlock no longer takes 10 million silver for White Dragon gear he cannot give. If you still have
  one of these exchanges open, it closes by itself and you keep your silver and your mask."

## Quest gifts and quest texts (branch quest-gifts-1231, for the build after the eighth)

- **Tasks give what their words promise (2026-12-31, done).** 84 and 85 give their ticket, 252 its articles, 591 one of the two letters, 214 a
  hare in its whistle, which waits in the bag while the pet roster is full (QuestGiftTests).
- **The "mystic gift" is a training effect of one hour of play (2026-12-31, done).** 401 to 406, 415 and 417 to 420, once a captain, at the
  recorded sizes. It does not add up with itself or with a medicine for the same value: the stronger one counts. 401 is offered from level 41
  and 415 from 51. *Still to do:* measure fights with +30 at 41 and 51.
- **Quest texts repaired (2026-12-31, done).** 172 offers, reminders and endings that misled, broke off or promised what the task does not give.
- **Misspelled words (2026-12-31, done).** 24 single words are put right in the English line that is shown (`QuestWords`); look-up and
  translation still go by the original line.
- **Quest 48 promises no ring in this version.** The ring and the jewels of 49 to 57 come back in the version after it, see the next section.
  *For the release notes:* "Quest texts were corrected: they say what a task wants, and promise only what it gives." and "Several tasks now
  hand over the ticket, letter, pet or one-hour training effect they always promised."

## Trade Voucher jewellery comes back (version after the big one, not started)

Owner's decision 2026-12-31: the old exchange jewellery comes back with its original values, in the version after the big one. This replaces
the earlier decision that it stays retired, for quests 48 to 57 only. Nothing of it goes into the big version. The Points Exchanger's
jewellery for Evidence of Hunt (437 to 474, 484) and the later steps 58 to 66 are not part of this decision.

| Quest | Piece | Article key | Trade Vouchers | Needs Sea Battle | Values |
|---|---|---|---:|---:|---|
| 48 | Flying Tiger Ring | IDName_EspRes000103 | 300 | 61 | attack 5, hit 10, HP 50, critical 1 |
| 49 | Skull Necklace | IDName_EspRes000104 | 480 | 71 | defence 20, dodge 10, HP 100, SP 60, load 20 |
| 50 | Skull Amulet | IDName_EspRes000105 | 450 | 71 | defence 20, dodge 10, HP 100, ship evasion 1 |
| 51 | Skull Ring | IDName_EspRes000106 | 500 | 71 | attack 10, hit 10, HP 80, critical 1 |
| 52 | Devil Necklace | IDName_EspRes000107 | 680 | 81 | defence 30, dodge 15, HP 200, SP 70, load 30 |
| 53 | Devil Amulet | IDName_EspRes000108 | 650 | 81 | defence 20, dodge 15, HP 150, SP 30, cannon hit 1, ship evasion 1 |
| 54 | Devil Ring | IDName_EspRes000109 | 700 | 81 | attack 15, hit 10, HP 100, critical 1 |
| 55 | Azrael Necklace | IDName_EspRes000110 | 980 | 91 | defence 40, dodge 20, HP 300, SP 80, load 40 |
| 56 | Azrael Amulet | IDName_EspRes000111 | 950 | 91 | defence 40, dodge 20, HP 200, SP 40, cannon hit 1, ship evasion 2 |
| 57 | Azrael Ring | IDName_EspRes000112 | 1,000 | 91 | attack 20, hit 10, HP 150, critical 1 |

All of them are bound when picked up; both sources of 2007 and 2008 give 10,000 durability.

*Sources:* values from the jewellery page of 52pk (2010-03-31, Chinese server, medium), rows 69 to 78 of
data/game/research-070/items/jewellery_tables.csv, with an older table of 2007-02-20 in their notes. The VCO Almanac 1.09 (2008,
data/game/research-070/almanac-109/jewellery.csv) confirms the vouchers and Sea Battle levels of all ten. Vouchers also stand in the
0.70 task list.

*Where the sources differ, to be settled first:*
- The table of 2007 gives the rings critical 1 / 2 / 3 / 4 (Flying Tiger to Azrael), the page of 2010 gives all four 1.
- For the Devil Amulet, 2007 has defence 30, 2010 has 20.
- The almanac shows one row of values for all three pieces of a set, so it is no help for single pieces (Azrael Necklace HP 200, not 300).

*To check when it is built:*
- **Strength:** no piece may be stronger than the ceiling for its level without asking the owner first. Compare with the jewellery curve
  (docs/gear-progression.md, section 4) and the caps for all worn gear (docs/buffs.md), alone and as a full set.
- **No wear and no expiry:** the pieces do not wear out and have no time limit. The 10,000 durability above stays as the original value.
- **Rewards:** 48 and 52 to 54 pay silver and EXP in our data today; they must give the piece instead. All ten
  keys are names only so far: item data, pictures and six languages are needed, and the texts of the ten quests must match.
- **Old saves:** whoever finished 48 for silver in the meantime must still be able to get the ring, and nobody may be stuck in the chain.
- **Time:** a voucher drops from one land monster in four while the step is open: about 1,200 kills for the ring of 48 and 25,600 for the
  nine jewels. Tell the owner these figures before anything is changed about them.
- **Friendship:** the original lines ask for the Caribbean pirates' friendship (10 for the Devil pieces, 20 for the Azrael pieces); the
  data does not ask for it today.
- **Who can wear them:** the Armed Businessman cannot wear jewellery that needs bare hands (docs/design/quest-gaps.md); these need Sea Battle.
- **Ledger:** each value gets its row in docs/values with its source, in the same commit.

## Board steps say what they want (branch board-steps)

- **Boarded, not sunk (Supremus 2026-12-27, done).** Quest 990104 The Agia Eleni wants one Crete Iron Hand Armed Ship boarded. A player
  sank several and stood at 0/1: that is the rule, but the tracker said only "0/1  Crete Iron Hand Armed Ship". Now the line begins with
  "Board", the journal names what the captain lacks (Grappling, hook, sailors) with links to a Skill Tutor or shipyard, a wanted ship is
  announced when the fight starts and marked in the target window, sinking her says why it doesn't count, and the giver says it too.
  *For the release notes:* "Tasks that ask you to board a ship now say so: in the tracker, when she comes up, and when you sink her
  instead. They also tell you what you still need for a boarding. Thanks to Supremus."

## Founding a guild with bots (branch guild-founding)

- **Bots sign for a new guild (Soldier96 2026-12-27, done).** The four supporters had to belong to no guild, but most bots of total
  level 25 or more (nine in ten from level 50) serve a guild of bots, so a captain with four bots was turned away with a sentence that didn't say why. A bot whose
  guild has only bots in it now signs as a witness and stays there; bots without a guild join the new one at once. The refusal says how
  many supporters are missing and names who is bound to another guild. *For the release notes:* "You can found a guild with four bots in
  your team again: bots of a bots' guild sign as witnesses, bots without a guild join yours at once. Thanks to Soldier96."
- **After the founding (2026-12-27, branch guild-founding-2, done).** The founding window put its caption "Guild Name" in front of the tenet; it now sends the
  tenet alone. Tenets already saved stay as they are; a leader can amend his. The Guild Manager's open page turns into the member's page after the founding. *For the
  release notes:* "A new guild's tenet no longer begins with 'Guild Name', and the Guild Manager shows the member's page right after the founding."

## Next version: bots on benches

- **Loitering bots sit on real seats (owner 2026-12-27, done on `bots-on-seats`).** docs/bots.md "Seats of loitering bots". *For the release
  notes:* "Captains who take a rest in town now sit on benches, stools and quay edges instead of on the ground. They leave seats free for
  you, and get up when you wait in front of one."

## Bundle-5: ships in port

- **The own ship at anchor wears her fittings (Soldier96 2026-12-26, done).** The fleet view (ClientSession.Fleet.cs FleetShipDetails), from
  which the client builds the ship at anchor and the ship window's picture, carried neither the figurehead nor the armour; the ship at sea
  did. The ship at anchor was also built only when the place loaded. *For the release notes:* "Your ship at anchor in port and her picture
  in the ship window show her figurehead and armour, as at sea, and change as soon as you refit, paint or rebuild her. Reported by Soldier96."

## Bundle-5: people who looked like somebody else

- **Women who were men and men who were women (Soldier96 2026-12-26, done on `npc-looks-1226`).** Nina of Seville, Alse's lover, had a
  man's model, portrait and voice. 25 guessed models are replaced (data/game/npc-looks.csv, docs/npc-names.md), 8 of them by what BBO shows;
  the veiled tavern keepers of eight Ottoman and Arab towns have women's names. *For the release notes, thanks to Soldier96:* "Nina of
  Seville is a woman at last, in looks, portrait and voice, and so are Mila, Katty, Grandma Li and others; Cervantes, Priest Spike and
  a few more are men again."

## Next release (after rc8)

- **Date, Linen and Ivory in server messages.** The server writes a sentence in English with the name in it, and the translator looks the name up by the word. "Date" is also the day of a letter, Linen and Ivory are people as well, so a German captain can read "Datum" where "Dattel" is meant ("You buy 3 x Date."). The trader's window looks these names up by goods number (goods.json, "<key>.name"); the messages would need the number inside the text, at about 200 places that call NameOf or ItemLabel, taken out again for each receiver.
- **"Gold" in system lines.** About a dozen server lines speak of gold ("You sent {0} gold to {1}.", trade offers, renaming a ship) while the currency is silver everywhere else; Turkish, French, Spanish and Chinese follow them in part. One sweep over the English lines and all tables.
- **Battlefield shipwreck props on the world map (Soldier96 2026-12-18 BATTLEFIELD-01).** Asked for: a shipwreck at each battlefield marker on the world map. Missing: a 0.70 source. ini/objects has no ship-hull wreck, only the cargo wrecks 4000198 / 4000276 (沉船货物 "Goods in Wreck", already the salvage drifters), and the 0.70 world maps 1000001/1000003 place no wreck at the battlefield name markers. Needs a period screenshot of the 0.70 world map at a battlefield, or a wreck model to make. Until then the markers keep the 0.70 anchor ring 4000256, now labelled with the 0.70 battlefield name.
- **Visible city guards (Soldier96 2026-12-18 GUARD-01; rc8 tester again).** Placed in rc10 with estimates (docs/pvp.md "City guards at the suburb gates"): two Guards beside each walk-in gate from a city or dock into its suburb and two Soldiers further out on the road, idle-walking round their posts; they set on Pink/Red captains and enemies of the nation in sight, arrest instead of killing, and attacking one turns the name pink. Evidence: the 2007 FAQ "notorious ... attacked by NPC and put into prison" and the 0.70 namelist ranks (IDName00004994 Guard, 00004995 Constable, 00004996 Soldier, 00004997 Imperial Guard, 00011055/00011057 Intern/Picked Guarder) and guard weapon (00004999); no 0.70 scene places a guard, so posts, level 80, 40,000 HP, sight 16 m, shot reach 10 m and patrols are [estimate]; the models by region (3201047 / Africa 3205009 / Asia 3205127) with the musket follow the BBO-Wiki portraits and photos [BBO]. Still open: period screenshots or videos of guards at a 0.70 city gate to replace the estimates; guards inside the cities (done 2026-12-21: the BBO town posts stand, docs/research/town-guards.md); "Praying" as a common skill that lowers notoriety has no 0.70 or 2007 source yet (0.70 has Confess / Resipiscence at the priest).
- **Profession Quest chain pace (2026-12-18, Discord "insta level 14").** The Newbie Guide placeholders are fixed (docs/research/bbo-wiki-crossref-quests.md section 10; tutorial now ends at vocation level 8 instead of 19). The Birth of New Hero / Profession Quest chain 740-766 is 0.70 data (NewTask.idres -B lines, [high]) and pays about one vocation level per step, ending at level 21 after 750-764. Slowing it further would deviate from 0.70: a design decision for the owner, not a data fix.
- **Crete Bandit Camp monsters (Soldier96 2026-12-18 WORLD-02).** The 0.70 EB030501 scene lists no monsters (it is the Crete Pirates' own camp, with Babarosa II and Mellace); only the 7 Black Widows of a quest go-to link stand there. Adding pirates needs a period source that the camp was guarded; Crete Inland was raised to 43 pirates instead.
- **Find NPC in colonies (find-npc audit 2026-12-18).** Find NPC lists and walks to NPCs of city groups. A colony's stages (1701-1704 xxx002/xxx004) have no walk route from the colony's first stage in the atlas (the stages are reached by the colony's own stage exits as its quests open them), and the Colony 2 stage 4 Guild Manager 20650 stands at 202.6, 301.0, off that stage's walk grid. Missing: how the 0.70 colony stages connect (which exit opens when) and where 20650 should stand; needs the 0.70 colony flow traced before Find NPC can route there.
- **High Seas contact radius (Soldier96 2026-12-18 SEA-05).** `SeaCombat.OceanContactRadius` = 3 world-map units is an estimate: no 0.70 file or period source gives the distance at which a world-map encounter becomes a battle. Replace it if a source turns up.
- **Shop icons left open (Soldier96 2026-12-18 ICON-01).** Grappling Hook (4 tiers) and Wood Ram: their BBO-Wiki shop crops match no 0.70 icon well (verdict "check" in `research-070/items/shop_icon_audit_070.csv`). Five worn articles have an untinted BBO shop icon that differs from the model audit's (docs/research/item-model-audit.md, "Shop icons"). Needs a clean capture of those shelves, or a decision on the worn rows.
- **Hair under hats, character packs.** Native stock faces take their 0.70 cut-down head under a hat (client ActorFactory.HatCut, 2026-12-19). Character packs have no hat-hair meshes in their manifest, only `hatOffset` (lifts the native hat onto the pack's hair; two packs have [0,0,0]); a per-pack "hair under hat" mesh regex would be needed to do the same there.
- **"Bots running naked" (Cod rc8, owner rc10 Bordeaux screenshot): fixed 2026-12-21.** The creation table (data/game/creation.json) also lists 3401003 / 3402003, the 0.70 dock workers' shorts (torso, arms and feet on the skin texture hand.bmp), and the population drew a man's body at random from it: about a third of the bot men were bare-chested under their garments, and the ones without a bought garment (new crowd and PvP bots at low level) ran around naked. Those two are now flagged `Bare` and never given (CreationData.DressedBodies / BodyFor); bots already on one are put into their starter clothes when the population loads. BotClothesTests measures bare skin on the model (chest and feet on hand*.bmp) for the whole wardrobe, every creation role and every kind of bot including the town crowd; the OpenVCO client draws a body it cannot find in the starter clothes and logs it.
- **Medicines NEW_004 to NEW_008, Abrader, ten Anchors, seven ores:** not seen on the BBO server; their pictures are our choice from the 0.70 set (data/game/item-pictures.json "Articles", class `chosen`). Replace them when the server shows one.
- **Crete pirate models (NPC-01).** No 0.70 table names the Crete pirates' models. They now wear the unused red-shirted 0.70 fighters 3205066/3205069/3205070 and the captain 3205180 [estimate]; replace them if a period screenshot of the Crete pirates turns up.

- **Ultimate and Perfect storm (2026-12-24).** Only the Wild storm is built (docs/audit-discoveries-sea.md 5a). 0.70 names two stronger ones (IDName00000331 / 332), scenes 1900004 and 1900005 share the storm sea, and a 2005 player report gives their damage (52pk 2005-01-13 [low]). For later ship levels.

## Next release (after rc11)

- **Launcher changes: take the whole branch `launcher-wording` along by hand.** The launcher, docs/launcher.md and the public
  README exist only in the publication client repository; the branch is local there, on top of the public rc12 (800515d5).
  Start the next release's client from it; a sync from master does not bring it. So far: 6e209498 the new wording, 5e09592b
  windows that grow with the scaling of Windows, 097069be the second folder field no longer covers its Browse button.
- **Pictures still shared (2026-12-25).** 17 articles still show the medal 140817 (Sarira, Odd Looking Stone, Richard, Talisman, Heart-shaped Chocolate, the lovers' dresses, our own story articles OVR/OVS and a few event articles): nothing in 0.70 fits and the BBO server has not shown them. Wood Ram, Golden Compasses and the Exploration card are settled by the BBO server's numbers.

- **Proposal, not built: sea mines by port, as the cannons now are (SHOP-02 follow-up).** Every shipyard's item tab sells the mines of its two top tiers (ClientSession.Shipyard.cs ShipPartsSoldHere, by ShipyardPort.MaxTier), so the shelf follows our region tiers, not a period list. The cannons now go by the ports the sources name (CannonDefinition.Ports). For mines no 2007 or Almanac list of ports has been found yet; before building, a source per series is needed, or the owner keeps the tier rule. Open: whether the grade-1 mine should then be sold everywhere, as the grade-1 Cannon is.
- **Test order: InstanceEntryTests after RoomTests in one process, fixed.** RoomTests starts a server with a rooms folder of its own; its doors stayed in the one list of scene links of the process, so the portal test met a door to an unknown instance. `SceneLinks` keeps a list for each set of rooms now. A server alone in its process was never affected.
- **Weights of quest goods, for later.** A line "Cargo: may be delivered in several trips" for the 188 cargo orders; weight 0 for trophies and vouchers (128 tasks ask for more than 90 loads of them); light articles of their own for goods that also drop or are gathered (Wool, Hide, Lizard Tail, Coffee, Reishi ...), with a conversion of what players carry.
- **Closed 2026-12-25: hulls of the nine level 7-9 ship types (SHIP-12).** They were estimates until the BBO server's shipyard offers were recorded (page 28, sessions 812-819, BBO-DeepResearch export/shipyard-models): six were right; Destroyer 2011036, Heavy Freighter 2011021 and Armed Fast Raiding Ship 2011003 were swapped in a ring and are corrected in ShipHullMigration step 1, which was never released (no save had been through it).
- **Not in our game: BBO's level 13-16 ships (SHIP-12 follow-up, note only).** The same offers list nine later ships: Apollo Escort Ship (CM0422, 2011072), Ares' Battleship (CM0421, 2011073), Poseidon Interceptor (CM0423, 2011071), Raging Boreas Class-Battleship (CM0431, 2011079), 7-Seas Cruiser (CM0430, 2011078), Grant Battelship (CM0446, 2011084), Robert Lee Freedom Assault Ship (CM0447, 2011085), Weiyuan Armor Ship (CM0448, 2011087), Changyuan Assault Ship (CM0449, 2011086). No Merchant ship above level 12 was offered. 0.70 has neither their hulls nor levels above 12.
- **Proposal, not built: NPC traffic hulls by BBO (SHIP-12 follow-up).** BBO's trade, convoy and patrol ships (Coral, Jade, Agate, Pearl, Diamond, Ruby, Sapphire, Gold, Freedom Patroling, Glory Frigate, Arbitral Cruiser) were seen on models 20111NN (research.sqlite sightings ship_npc), which neither install has as a model folder; what they stand for (hull NN with another texture?) is open. Ours stay as data/game/ship-looks.json chose them.
- **Grappling Hook pictures: settled 2026-12-25.** The BBO server sends 130401 to 130405 for grades 1 to 5 and 190576 to 190578 for 6 to 8; grades 9 and 10 follow with 190579 and 190580. 190581 on belong to the Mechanical Hook.
- **HD texture maker: new upscaler, done for the next version** (merged locally into the publication client's `main`, not published). The 2022 upscaler hangs or fails on an RTX 5090. The generator now tries a tiny picture first (45 s at most), counts a batch as hung after 2 minutes without a report, and then uses Lanczos on the CPU. On Windows it uses our own build with ncnn 20261020 (Installer/Upscaler/build.py in that repository). Measured on 2026-12-24 on the RTX 5090: 142 real textures in 127 s, average difference to the old upscaler's pictures at most 0.31 of 255. Still open:
  - Linux and macOS still have the 2022 program. Linux needs a machine or build service with gcc and CMake, macOS one with Xcode, CMake and MoltenVK; build.py has to be extended first.
  - Not tested on older NVIDIA cards or on any AMD card.
  - The new textures have not been seen in the game yet.
  - A complete installer with the new program has not been tested yet.

- **Starter clothes as an item: built on 2026-12-24 (player ghost35, approved by the owner; not in rc12).** The look every
  character starts in (Login.ini [Role0..3]: 3401001 / 3401002, 3402001 / 3402002) is an article now (OVR321 European,
  OVR322 Arabian; `Data/StarterClothes.cs`, `research-070/reborn-clothes.json`). New characters wear it, older ones get it
  once (`CharacterRecord.HasStarterClothes`), and any tailor sells it for 100 silver; no shop pays for it. Undressed, men
  show 0.70's shorts (3401003 / 3402003) and women its strap top and short skirt (3401004 / 3402004; owner 2026-12-24).
  Bots, NPCs, town crowd and sailors never get the article and stay dressed (BotClothesTests). Known limit: a save opened
  by an older server loses the article (that server does not know it) but the character is drawn dressed there.

- **Auxiliary cells of the ship window: built (three equal cells 2026-12-27; thrower back in the hook's cell and the Sea Mermaid aboard 2027-01-01).**
  Grappling hook or thrower in cell 6; Sea Mermaid, fishing net and mines, one of each, in any of cells 7-9 (ClientSession.AuxiliaryCells;
  0.70 Suspend.ini gives the three cells one hover text). 0.70's text names grappling for these cells too: a second grappling
  hook fitted at once is not built, it would be a gain in boarding [owner's decision].

## Open from the Soldier96 2026-12-18 report (ships & items lane)

- **ITEM-01 ground items: built (branch ground-items, 2026-12-24; docs/ground-items.md).** The models were in the 0.70 files after all; the times and limits are ours.
- **Ship goods overboard (idea, not built).** Goods thrown off the ship could float as a crate for 5 minutes, and anyone could fish them out. Today they are destroyed.
- **Ammunition sell-back price [server estimate].** Ammunition sells back only at a shipyard, at SellBackPercent of its price (the same share as other goods). No 0.70 source for the ammunition price was found; replace it if one turns up.

## rc8 tester (Cod) world lane: what the research says

- **Bellwether "should be about twice a pheasant, goat or fox": no change.** Almanac 1.09 monsters.csv #141 Bellwether L10
  atk 9 def 2 dodge 10 exp 504 against #140 Goat L10 atk 9 def 2 exp 504: the same strength but for accuracy. Ours: Goat L10
  HP 40, Bellwether L10 HP 50 (17173 2005, RU forum), Pheasant and Red Fox L1. The data contradicts the claim.
- **Guns "a bit more range": changed how close the gunner walks, not the reach.** 0.70 gives no base range, only Longer Shot
  Range "+1 to +5 meters" (Suspend.ini WORK_USKILL_SCZY); the server reach stays 12 m (14 against players) [no source]. A
  gunner used to stop at 70 % of it (8.4 m), so shots looked short; now 1.5 m inside the reach (3 m against a moving
  player), bots at 10.5 m (ClientSession.AutoAttack ApproachStop, Fighting.ShotReach).
- **Land guns use ammunition bought at the blacksmith: no change.** The 0.70 namelist has only "Water Gun Bullets" (an event
  item) and "Ammunition" (the shipyard's cannon shot); equipment_rules.csv "personal_gun_ammo: none found";
  REPORT_ITEMS "no personal ammo (cannonballs in 6-slot ship ammo column)". A WikiHouse blacksmith list shows an
  "Ammunition / 1 Silver" row with no description: not enough against the client data.
- **Alt shows every name tab: done (BBO; no 0.70 evidence).** 0.70 hotkey.ini / Suspend.ini bind Alt only with X, T and
  1-5. A view-only aid, harmless: client WorldLabels. The plates follow the owner's BBO shots: player ribbon about 0.9 the
  old size with the name yellow and a thin bar with "now/max"; NPCs and monsters a rimmed white name over the same bar; sea
  NPCs hull / sail / sailor bars with counts (name only with Alt or the mouse). The bar art is 0.70's own target-window
  bars (part003, control.ini [Other_00000249_Other_00000453HP] and the sea set). The profession line stays on the hovered
  or selected player only (a tester request, not 0.70). BBO's nation / guild emblem left of the name is not drawn: the
  server sends no nation, and the 0.70 shields are not tied to a property.
- **Walk to the corpse before the loot: done (no 0.70 evidence; harmless).** A kill further than LootReach (3.5 m)
  [estimate] keeps its spoils back while the killer walks over; a new fight or a click elsewhere shows them at once
  (ClientSession.Spoils TickLootWalk).
- **Trade goods above the player's level in red: done.** The 0.70 market (dlgBourse) colours tax and cabin prices, not
  the goods; the item grid's DrawDisable red square is 0.70's "cannot use" marker and suspend_goods.ini [Other_00001053]
  carries "Purchasing Skill Level insufficient, cannot Purchase the Goods!", so the shelf marks goods above the Trade stunt
  (US_TRADE) level with it (client ItemUsability.GoodsAboveTrade).
- **70803 "Sweatproof Cotton Cloth" (2026-12-25).** 300 Cotton Fabric is ours: 17173 has 300 cotton goods under a title that matches only weakly. Kept until a better source turns up.
- **Merchant Guild games and journeys (2026-12-24).** Tasks not offered because the server lacks what their 0.70 text is about (data/game/quest-hidden.csv): the guessing games 75402 "Number Guessing" (four digits in eight tries, "A" for right place, "B" for right digit) and 75702 "Guess the Number" (one digit, three tries, told higher or lower); the journeys 75701 "Princess sick" (Beijing, tavern, scholar, a choice at the end) and 75703 "Zen Practice" (three masters, the last in Japan); 75603 "Merchant's Test" (one of every trade good within two months, paid by how many come); 75803 "World's Top Merchant" (ten virtue beads, each the reward of another task). Simplified and offered: 74303 (Morioka Murakami's order without the trip to Edo), 74703 (the Love Ordeal on any day instead of the 20th and Valentine's Day), 73304 (the first of its four deliveries), 74403 (all three tests at once), 72203 (no time limit). The time limits the texts name are not kept in any guild task.

## Player reports looked at and closed (2026-12-25)

- **Rings do not wear out: stays so (owner's decision 2026-12-25).** BBO's rings carry 5000 durability and lose it; ours have none.
- **The beginner's gun does not wear: as in 0.70.** Guns lose durability only since the Atlantis expansion (fan wiki [medium]); BBO's do
  (one gun seen 5000 -> 3686).
- **Five Linen for one Cloth: as in 0.70** (makingitem.ini and the original client's window).
- **Ore on the beach of Crete: as in 2008** (IGG thread 27038, April 2008: Crete beach, ore of level 3-5).
- **Purchase list of the own booth and the Eloquence outfits' booth places (2026-12-25, owner's yes):** built. The ten outfits add
  1 to 10 places for selling and as many for buying while worn (Almanac 1.09 says only "Booth Slots"; 0.70 has a tooltip line for
  each side, so both). 18 places in all, as the 0.70 window. Only players sell to a purchase list, bots do not. A booth is not
  saved: articles stay in the bag, a restart loses only the list.
- **Bots buy at a player's booth:** built (StallVisits: up to 1.25 times the fair price, 6 purchases an hour).

## Monster names and trophies still mixed up (land, 2026-12-25)

The wrong and missing trophies and the two mummies are put right (docs/research/bbo-deep/land.md, "Fixes and calculations"). Left:

- **Polearm / Scimitar Golum.** 刀兵 (scimitar) is 303 / 60 / 192 / 98 in the 2005 table, with the weapon class 刀, and on the Snail site;
  ours calls that row Polearm Golum, as the English lists do. Not swapped: the two Chinese pages carry the developer's own table and are no
  two witnesses, and there are no BBO figures and no player's test. One measured Golum would settle it. The three Barbarians have one
  Chinese name; the order cannot be settled.
- Not open: trophy and leather rates, attack speed and poison stay as they are (owner's decision 2026-12-25, land.md). The 2005 table gives
  every monster one discovery article at 5 % (gaps3_land_monster_hp, 发现物/5%/1-1).
- **Missing models: Henry's Golem and WUXU Beast** (2026-12-30). BBO has 20 Henry's Golems in Athens Suburb and one WUXU Beast in Athens Port. We have
  neither the monsters nor their looks; left out without a stand-in until there are models of our own.
- **Fuller wilds, what is left** (content-sources.md "Fuller dungeons and suburbs", 2026-12-26): other open land and Taiwan.
- **Asian Tiger and Guardian Firewolf in Jejudo** (Almanac 1.09) are left out for now (owner, 2026-12-26): the tiger has no values in any
  source, and our Firewolf stands in the Beijing Mausoleum by another one.
- **Fox Spirits that guard treasures** (3, table model3205055) drop hides and no nail. The Rhinoceros drops two articles called Rhinoceros
  Horn: its trophy and the trade good IDName_Tw0129, which has no other source.
- **The Armoured and the Great Sea Serpent** (1020, 1022) drop their name article instead of the trophy, which the authenticator accepts; task
  65501 wants 1020 itself.
- **The proof roll reads only a task's list, not its single article** (`Requires`, not `Item`), so tasks for one kind of trophy
  (63701 Wolf Tooth, 63304 Sicily Island) do not get the 35 %.

## Idea for later: trade and patrol ships at their captains' real strength (2026-12-25)

Today every nation's ship (trade, convoy, patrol, frigate, Tortuga merchants) has the strength of a rank 1 pirate, so that a
beginner can take a trader, and its captain drops level 1 command weapon drawings. The Snail captain pages (2008) give the
captains levels 3 to 12, the pirate captains' hit points of the same rank and the drawings of that level. Doing only the
drawings was tried and held (branch captain-drawings-1225): a simulated captain earns far too much from ships this weak.

| Captain level | Pirate hunting, silver an hour | Drawings now | Coral trader (level 3) | Agate trader (level 5) | Level 10 patrol |
|---|---|---|---|---|---|
| 1 and 8 | 2,157 | about 1,800 | 98,000 | 437,000 | 62,000 (1 fight in 30 won) |
| 38 | 42,811 | about 2,150 | 113,000 | 545,000 | 2.6 million |
| 120 | 135,679 | about 2,170 | 113,000 | 545,000 | 2.7 million |

30 simulated duels a ship and level, 3 minutes to find each ship, shops pay 50 %; lost amity and arrests not counted. If it is
built: the ships take their captain's rank, beginners need other easy targets, and the drawings' shop price is checked first.

## Night smugglers and the shop price of command weapon drawings (2026-12-25)

A smuggler's captain drops a drawing of his rank 15 % of the time, and shops pay half its price (975 silver at level 1, 900,000 at
level 10). Measured on 2026-12-25: the next smuggler comes within 14 to 74 seconds. So shops pay 975 for every level now, and bots
value one at 1,950 at most (docs/market-prices.md, rule 5). The table shows the prices before that.

Silver an hour from the drawings, simulated (200 duels a rank, 3 minutes to find each ship, best water for the level; night is 11 of
24 minutes; hunting figures calculated as in docs/design/bounty-boards.md):

| Captain level | While it is night | Averaged over day and night | Pirate hunting | Land hunting |
|---|---|---|---|---|
| 20 | 3,100 | 1,400 | 14,200 | 24,800 |
| 40 | 44,000 | 20,000 | 42,800 | 82,700 |
| 60 | 322,000 | 148,000 | 57,200 | 169,400 |
| 80 | 502,000 | 230,000 | 71,800 | 322,700 |
| 120 | 698,000 | 320,000 | 135,700 | 1,075,000 |

With 1 minute to find a ship it is about 2.5 times as much, with 10 minutes about a third.
## The version after the big one

- **Weapons that looked like another kind (done on `weapon-kinds-1227`, 2026-12-27; not in 0.3.1).** docs/research/item-model-audit.md,
  "Weapons of another kind". *For the release notes, thanks to Soldier96:* "Some weapons looked like another kind of weapon. The Dragon
  Edge was a gun, the Mutiple-tempered Falchion a sword, the Sword of Damocles and Pharaoh's Mace were falchions, and three of the
  Dragon Sacred Swords wore a bayonet, a katana and a sabre. They now look like what they are, and so do the Gigantic Sword, the
  Bayonet, the Giant Sword, the Espandon Sword and the Damascus Scimitar. Weapons you own change too; their values stay. The Dragon
  Edge needs only one hand now."
  *Models of our own, later:* the five Dragon Sacred Swords (the other dragon weapons have theirs; Flame, Green, Golden and Black borrow a
  named or shop sword until then), and one each for Muramasa or the Mutiple-tempered Falchion, and for Pharaoh's Mace or the Hammer of
  Thunder, which share a look. *Free for a later weapon:* the bone gun (icon 191463, model 4002540; BBO gives it to a level 110 gun)
  and the rifle 191414 / 4002418.
- **Prices of gathered goods (done on `fish-prices-1226`, owner's decision 2026-12-26).** Eleven fish, crops and Cold Iron, and the two
  hawsers of Sisal Hemp, had placeholder prices (`Generator.DecidedPrices.cs`; value ledger). *For the release notes:* "Merchants
  pay less for Anchovy, Cod, Herring, Mackerel, Electric Ray, Sturgeon, Cold Iron, Thymus, Sisal Hemp, Holy light leaves, Chamomile and
  the Level 7 and 8 Hawsers. Their old prices were placeholders, far above similar goods. Rewards of tasks stay the same."
- **Workshop window (built on `crafting-window-1226`, owner's decision 2026-12-26).** *For the release notes:* "New Workshop window for all six
  crafts: every recipe in one list with a search and a mark for what you can make now, the chance, EXP and time of each piece, where to get a
  missing material, and one, ten or as many pieces as your bag allows. The work goes on while the window is closed. The rules of crafting are
  unchanged, and the small Compose window stays under 'Classic talk and shop windows'. Thanks to Lorântes for the suggestion."
- **Pictures of crafted sails and hawsers (done).** Every level has its own numbered 0.70 picture now: Sails the canvas row 190202-190211,
  Hawsers the ropes 190212-190221, as the Anchors have had 190222-190231 already. Ours: BBO has not shown any of these articles so far, and
  its number counts as soon as it does. *For the release notes:* "Crafted sails and hawsers show the number of their level in their picture."
- **Prison term of 8 hours at most (done on `soldier-items-1226`, 2026-12-26).** 120 minutes x murders squared stays, the cap is ours
  (`PvpRules.PrisonMinutesMax`). *For the release notes:* "A prison term is never longer than 8 hours of play. Whoever sits longer
  comes down to 8 hours at the next login."
- **High-Level Female Warrior Armor (done on `warrior-armor-1226`, 2026-12-26).** *For the release notes:* "The High-Level Female Warrior
  Armor can be worn now, like the male one. Pieces you already own come along; a pile becomes single pieces." It was a bare task article
  of the Labour quests, which kept its row of crafting_products_070.csv from being read. `EquipRulesTests` compares all male and female
  cuts, their values too. *For the release notes:* "The High-Level Female Paladin Armor and the High-Level Male Warrior Lord Armor are now
  as strong as the other cut (defence, dodge, durability, price); pieces you own improve by themselves." Defence 110 to 125 and 140 to 160,
  dodge 40 and 45 (none before), durability 1890 to 2520, list price 1.3 to 2.6 and 2.34 to 3.6 million. A found one still brings a tenth of
  the normal piece. *No item data at all, not built:* IDName00000726, IDName_ZB003302, ZZB001482, ZZB001216.
- **Found high-level gear at a tenth (done on `found-gear-1226`, owner's decision 2026-12-26).** *For the release notes:* "Shops now pay about a
  tenth of the normal piece's price for high-level weapons and clothes that you find, as such finds brought far too much silver.
  For beginners' pieces it is more. The tooltip names the price. What you already own, what you buy and what players
  make keeps its price, and the pieces drop as often as before."
- **Secondary Healing Potion (open, 2026-12-26).** Four Thymus make one at 60 %, and merchants pay 1,250 for it. A grower of Thymus who
  brews it still earns about 80,000 silver an hour (calculated, not measured); its price of 2,500 was not looked at yet.
- **Secondary Antidote from Alchemy (done on `buy-by-name-1226`, 2026-12-26).** `IDName00003657` cures poison like its twin. *For the
  release notes:* "The Secondary Antidote that Alchemy makes cures poison now. It did nothing before."
- **Buying and selling by name (done on `buy-by-name-1226`, 2026-12-26).** The window asks about the article that was clicked, and the
  server refuses when another one lies in that place. *For the release notes:* "A late answer from a shop can no longer replace the
  question on your screen, and a shop or stall never sells or takes another article than the one you clicked."
- **Company ships (done on `company-ships`, owner's decision 2026-12-26).** Five grades for each company, at the shipwright of its head hall
  (`docs/design/company-ships-protocol.md`, `data/game/company-ships.json`; guide "Company ships"). Prices are a starting point. *For the
  release notes:* "Company ships: from rank 2 on, the shipwright in your company's house in London, Lisbon or Genoa builds you a ship of the
  company, with its sails and colours. Five grades grow with your rank. She is as strong as a normal ship of her level, takes one of your
  eight places and levels like any other. The Captain's Handbook has the prices."
- **Weapon poisons (decided by the owner, 2026-12-26; branch `weapon-poison`).** Low-level, Secondary and High-Level Poison on the worn
  weapon: a little damage over time on monsters. Our own values.
- **Attack, Dodge, Defense and Accuracy Shortbread, and the celebration fireworks (open, 2026-12-26).** Event articles without a use. No
  source gives a value for the shortbread; the fireworks would be for show only.
- **Home network switch (declined by the owner, 2026-12-26).** A setting that opens a game to other computers at home was offered. The
  game stays single player only.

- **More idle movement with a weapon in hand (idea, 2026-12-26).** Soldier96 finds the armed standing pose stiff (ANIM-04). 0.70 has one standing
  clip for each stance, so more movement would be our own addition. Not in work.
- **Ambience for the other places.** Owner, 2026-12-25: "I like the ideas of city ambience sounds - I think other zones need it too (open sea,
  sea battle scenes, dungeons, suburbs etc.) - I want that in the next version tho". Plan: docs/design/ambience.md; nothing is built. First the
  open sea and the ship's deck, then caves and tombs, then suburbs and islands without sounds. Open for the owner: an own slider "Surroundings", and the list of CC0 recordings.
- **Letters of players in Turkish and Chinese (in work on `system-texts-1225`, 2026-12-25).** Found while checking the searches of 0.2.0;
  the same in rc12.
  - *Limits.* Chat, stall signs, letters and the names of pets, guilds, fleets and ships were limited in bytes: Chinese got a third of
    the length, and a cut inside a letter could spoil the whole line. Now they count letters and cut between them.
  - *A stall's purchase list* knew an article only by its English name; now also by the name the player reads.
  - *The Electronic Book* did not find chapters by their translated names and showed about 100 of its 265 titles in English or half
    translated. Now it searches the names and pages as they are shown, and every title has a translation (not checked by native speakers).

- **Soldier96's pack of 26 December, night (done on `soldier-night-1226`).** *For the release notes, thanks to Soldier96:*
  - "The navy hats with Bombardment Evading protect your ship now: enemy cannons hit it less often. Until now they made your own guns miss."
  - "Articles with a skill say in their tooltip what the skill does, with numbers, and whether it works by itself or is used from the skill bar."
  - "Cave and maze doors look like ordinary gates again. The light with the turning ribbons marks only the entrance to an instance of your own."
  - "A field that withers is told in one line per crop, with the number."
  - "43 creatures look as the Voyage Log shows them: black bears are black, tigers striped, white and spotted, and each bat, lizard, frog, spider and sea serpent has its own colours. The Skeleton Swordsman and three other skeletons carry their weapons. Tamed animals follow."
  - "Bot team mates land with their captain, however far astern they sailed, and one left behind in a fight comes after you."

- **Bots' faces and pet gear (done on `soldier-faces-pets-1226`).** *For the release notes, thanks to Soldier96:*
  - "Every bot has a face and a hair colour of his own and keeps them. Bots of an existing world change once; your own characters stay as they are."
  - "Pet gear says what it gives: the tooltip names the bonus and the pet level, and the pet window shows the gear's part in green. The bonus always counted; nothing said so."
  - *Open:* pet gear for pet level 50 and higher and all Good and Worn grades are neither sold nor dropped anywhere. They need a source (drops of the matching monsters, or crafting).
  - "A bot's name fits: Anna is a woman and Henrik a man, about half and half. White hair is rare, and the hosted bots no longer all wear the same dress. Bots of an existing world change once, with their gear in the right cut."
- **Masts and helms (done on `ship-parts-1226`).** Decided by the owner on 2026-12-26 after Soldier96 asked what they are for. *For the release notes, thanks to Soldier96:*
  - "The masts and helms of Ship-building have a use: a shipwright fits a mast (+3 % sail health) and a helm (+3 % rate of turn) of your ship's level, free of charge, in port. They last until her next rebuild and are never needed for one."
  - Our own rule: no 0.70 source says what the finished parts were for. Price: twice the materials, before that a piece cost less than its timber and metal.
  - "The Level 9 Mast and Helm need Ship-building 81, between level 8 (71) and level 10 (91). The original list says 11, a typo."
- **Numbers in the language's own form (open).** 1.234 in German, Spanish and Turkish, 1 234 in French. Client and server together, or not at all: a purse with
  1.234 beside a server sentence with 1,234 is worse than the comma everywhere, which is what we have. The client's place is UiText.Money.
- **Numbers in the server's sentences (done on `rebuild-list-2`).** They followed the Windows region of the machine the server runs on (100.000 on a German one, 100 000 on a Polish one);
  the server now writes 100,000 everywhere (EmbeddedServer.StartAsync).
- **Rebuild window, second round (done on `rebuild-list-2`).** Nearest yards by sailing time round the land (data/game/sea-distances.json, measured from the
  charts by SeaDistancesTests) with the minutes; hulls whose texture alpha is a gloss mask no longer vanish in the ship pictures; a lighter ground behind ships;
  thousands separators in the needs list. *For the release notes:* "When a yard can't build your ship's next level, it names the
  nearest yards by sailing time, with about how many minutes. Dark hulls can be seen in the ship windows, and large numbers are easier to read."
- **The rebuild list by port (done on `rebuild-list-next`).** Closes the point "per-port rebuild list". *For the release notes, thanks to Soldier96:*
  - "The shipyard's rebuild window shows every ship that yard builds, all levels and all three classes, and you can look at each: values, price, materials and skills. Your ship still grows one level at a time. If the yard can't build her next level, the window names the nearest ones that can. Your ship's cannons are shown there too."
- **Athens and the other starting ports build levels 1 to 4 (checked 2026-12-27, nothing to change).** A player (Cod) remembered 1 to 5. The Almanac 1.09
  (ship_rebuild.csv) begins level 5 in Tripoli, Venice, Barcelona and Genoa, and BBO's own offer list in Athens Port (12 offers, session 814,
  BBO-DeepResearch export/shipyard-models) ends at 4 in all three classes. Algiers and Lisbon have 3 to 6 there, Dakar and Zhigu 7 to 10, as ours.
- **The six ports of the New World are six ports (2026-12-27, done on `fix-newworld-ports`, for 0.3.1).** They share scene group 1603, and
  every lookup by group found Cruz. Ports are now looked up by scene first (`GameplayData.PortOf`, `ShipyardOf`, `SamePort`; `Scenes` in
  economy.json and shipyards.json). A ship left there is still saved with the port "Cruz", so that an older program finds her, and with
  her real port in `Berth`. The bots and scripts that play as clients followed on `trade-routes-newworld` (WorldAtlas.PortOf), for the version after. *For the release notes:*
  "The six ports of the New World are six ports again. The game took them all for Cruz: no shipyard could rebuild a ship to level 11 or
  12, and all six had one dock and one market. Ships already docked there can be fetched in any of the six."
  Known fault for the same release text: "Known fault: the trade route window and its autopilot still treat the six ports of the New World
  as one, so a route can lead to the wrong one of them. Auto Navigate (Ctrl+N) finds the right port."
  *For the release notes of the version after:* "Trade routes tell the six ports of the New World apart. Routes you saved keep the ports
  you chose. Prices the window had noted for the six ports together are forgotten, and are noted again as you trade there."
- **Profession outfits in shops, as an option (done on `outfit-vendors-1226`, owner's decision 2026-12-26).** Off by default; docs/outfit-vendors.md.
  *For the release notes, thanks to Soldier96:* "New option in the launcher: 'Profession outfits in shops'. It is off unless you choose
  it. Switched on, merchants in fourteen cities sell the outfits of the five professions for silver, at a high price, and other
  captains buy them too. Outfits you own stay yours when you switch it off again."
- **More outfits and weapons in shops: hints, Athens and the smiths' weapons (done on `outfit-hints-1227`, client branch of the same
  name, owner's decisions 2026-12-27).** docs/outfit-vendors.md. The option above has a new name for both; its key stays `OutfitVendors`,
  so a player's choice survives. *Merge server and client together:* without the client's `PlainWeapons` the 17 weapons glow.
  *For the release notes, thanks to Soldier96:* "The launcher's option for profession outfits is now called 'More outfits and
  weapons in shops'. Merchants tell you whose outfits they sell and where to find your own, and Verne knows all the shops. The
  tailor in Athens dresses every profession at level 25 and 35. Smiths sell 17 more weapons: levels 11 and 21 in Athens,
  Istanbul and Alexandria, levels 51 and 61 in thirty other cities, one kind in each. They hit a little harder than the usual
  shop weapon and cost more. The Battle-axe and the Breech-loading Gun are now sold in the New World too. All of it only with the
  option on; what you bought stays yours."
- **Profession outfits ask for their profession (done on `outfit-professions-1226`, owner's decision 2026-12-26).** docs/outfit-professions.md.
  *For the release notes, thanks to Lorântes:* "Outfits and hats of the five professions can now only be put on by their own
  profession; the tooltip says which one, in red when it is not yours. Quests offer you your own profession's piece. What you
  wear stays on until you take it off, and Verne in Athens exchanges the pieces of other professions in your bag for your own,
  free, once."
- **Tests that sometimes fail.** All three failed once, in the full run of `d59e17e8` (2026-12-27), and passed in the repeats on `5cfc2e20`
  and on the expeditions branch the same day. The cause of each is not known. Look again when one of them falls in another run.
  - `SeaTrafficTests.Day_traffic_and_night_smugglers_sail_lanes_on_water_near_Athens` (line 192): `Assert.Contains() Failure: Filter not
    matched in collection`. No smuggler of that night had a name beginning with "Crete".
  - `SeaQuestBattleTests.A_weaker_captain_wins_with_his_allies_at_the_second_try_at_the_latest(id: 9631121, variant: "tier")` (line 416):
    `the fleet without friends off Sicily (tier) not won at the second try: try 1: lost after 126 s, waves at 0/30 s, hull 1/6130, allies
    afloat 0/0; try 2: lost after 135 s, waves at 0/30 s, hull 1/6140, allies afloat 0/0`.
  - `OriginalClientAudit2Tests.A_provoked_monster_turns_to_face_the_player_and_follows_him_round` (line 175): `the crab did not follow the
    player round (client heading 900)`.
- **Some bots fight with two weapons earlier, for variety in the streets (owner, 2026-12-31).** Decided: this version keeps the bots as they are (a
  second weapon from 40, `OffHandBotSkillLevel`); in the next one some start earlier, though a pair makes them a little weaker.

  *Why hardly any does today (measured 2026-12-30 and 31, BotPairCountTests and a count of the held branch):*
  - Few get to 40. Of 400 bots up to 48 days old 143 stood at 0 to 9 in their main weapon, 225 at 10 to 19, 32 at 20 to 39, none higher. Of 70 up to 240 days
    old 4 had reached 40, and none of these meant to hold two.
  - 8 to 30 % mean to, by profession (`PairPercents`): 10 of those 70.
  - A second skill takes long. Of 84 bots set to 40 to 100 and to wanting two, 21 held two after 3 and after 10 days, all two of a kind. The other 63 had
    their second skill at 2 to 17 after 10 days, and about half carried that weak weapon at the time. (There it began at almost nothing; a bot that grows begins it at 25.)
  - The price: from 40 up a pair had 82 to 96 % of its twin's staying power (health over what it loses a kill), with the same main weapon and
    armour in all but one case. How fast it kills was not measured, nor any pair a bot holds below 40.

  *Proposal (an idea, not decided):*
  - **From which level:** 10 in the skill, as for players.
  - **Which pair:** two of a kind first, because it needs no second skill. Who wants two kinds holds two of a kind until the second skill is ready, then changes.
  - **Which share:** leave 8 to 30 % by profession at first. With the levels above that would be roughly one bot in eleven (estimate: 257 of 400 at 10 or more, one in
    seven of them). Count again, then decide whether the streets need more.
  - **How much weaker:** a limit instead of a gain, for example no pair that costs more than a fifth of the staying power. Armour before the second weapon.

  *What there is:* branch `pairs-bots-1230` (bfb52f27b, held, not merged) opens pairs from 10, but only where the pair makes the bot at least 5 % stronger. With that no
  bot of 400 held two. Its comparison (`ActivitySimulator.Gains`) can be used with the limit above instead of the gain. Its one red test (a sword bot of level 12 with 77 % of
  its twin's strength, neither with a second weapon) looks like the order of the runs: in a later measurement the first of three runs differed from both others, which came out alike
  with and without the wish (93 to 100 %).

  *To check when it is built:* how many hold two, by level; the bots' levelling against today; that captains near a strong player don't walk about with a weak practice weapon (not looked at yet).
- **A bot beside you answers a hello in the public chat (open, 2026-12-31).** Today a bot answers with his own talkativeness, 20 to 90 %, and at most one within 15 m does. So a hello to somebody standing right beside the captain can stay without an answer. Wish: the bot right beside him answers nearly always. A private hello is always answered already.
- **Party pace in dungeons: look again after players' reports (coordinator, 2027-01-01).** The Crete Maze's third floor stays as it is in 0.4.0: monster numbers stay close to the BBO scans,
  experience is not lowered, and a lone captain gains nothing there (simulated: -1 % against 0.3.2).
  - **Measured** (one pair of runs, 20 minutes each, captain of 53 with a Guard and a Medic grown as the crowd is; today's rules in both, only the monsters differ), today's 70 monsters
    against 0.3.2's 34: 85 against 62 kills (+37 %), the captain's raw sword experience 1,145,524 against 635,695 (+80 %), raw profession experience 393,671 against 264,115 (+49 %).
  - **Why:** he fights 916 s instead of 489 and walks 285 s instead of 712. Experience per second of fighting is about the same (1,250 and 1,300).
  - **Limits:** in the old half he walked two whole minutes without a fight (without them about +62 %). Plain blows only, no potions, nearest monster as the crow flies.
  - **Part of it may be chance:** with the same walking in both halves the corrected formula gives +45 to +67 % experience (calculated, and fitted to these same two runs: no independent check).
  - **Where to look first:** the Skeletal Knights, about 61 % of the gain (8 killed against 1; 14 on the floor today and in the BBO scans, 1 in 0.3.2). They pay about as much per health
    point as the others, but one Knight is a long fight without walking.
  - **Formula for parties:** no long rests and no 8 s pause after a kill (neither run had them); its profession experience for parties is too low and not to be used.
  - **Again:** `Twenty_minutes_on_the_third_floor_with_two_companions` on branch `party-pace-1231` (bd82b4279, not merged).
