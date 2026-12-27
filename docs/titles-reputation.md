# Titles and reputation

How noble titles and amity work in OpenVCO, and where each rule comes from. Sources follow the project order: 0.70 client
files, then period guides (IGG, Snail/17173, Almanac 1.09, 2005-2009), then BBO for structure only.

## Ranks and ladders

| Rank | Reputation | Amity with the court's nation | Fee (silver) | European | Japanese | Chinese | Korean | Pirate |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | 50 | 12 | 200 | Warrior | Samurai | Scholar | Discuss Political Affairs | Peg Leg |
| 2 | 800 | 20 | 3200 | Hero | Ninja | Academician | Du Ti Tiao | Iron Hand |
| 3 | 4050 | 28 | 16200 | Knight | Rojin | Zhanshi | Pan Shu | Metal Tooth |
| 4 | 12800 | 36 | 51200 | Chevalier | Soldier | Doctor | Zhi Shi | Golden Eye |
| 5 | 31250 | 44 | 125000 | Baronet | Ippan Heitai | Xiao Wei | Can Pan | Jackal |
| 6 | 64800 | 52 | 259200 | Baron | Soldier Chief | Assistant Minister | Shang Shan | Falcon |
| 7 | 120050 | 60 | 480200 | Viscount | Hatomoto | Cavalier | Caretaker | Flying Tiger |
| 8 | 204800 | 68 | 819200 | Count | Tozama | Minister | Can Yi | Skeleton |
| 9 | 328050 | 76 | 1312200 | Marquis | Shinpan | Duwei | Bie Jiang | Devil |
| 10 | 500000 | 84 | 2000000 | Duke | Bu Jiang | Tai Fu | Si Jian | Hades |
| 11 | 732050 | 92 | 2928200 | Arch-Duke | Shogun | General | Grand Guards | Great Pirate |
| 12 | 1036800 | 100 | 4147200 | Royal Highness | Tenno | Tai Shi | Bu Jiang | Pirate King |

- Formulas: reputation 50 x R^4, amity 4 + 8R, fee 200 x R^4 (research sec3_nobility_ranks, Sina + Tristan [high]). The
  Almanac 1.09 titles.csv has the same numbers.
- Rank 0 is Commoner; the pirate ladder calls it "Wanderers" (0.70 ebooktask.ini EB030501 [client, high]).
- **No rank 13.** The 0.70 rank table lists levels 0-12 and Royal Highness is level 12. The Almanac's 13 rows count the
  untitled rank. Its top titles (Royal Highness, Tenno, Tai Shi, Bu Jiang, Pirate King) are rank 12 here too.
- Names are the 0.70 client's own spellings (namelist.idres IDName00006768-6803, ebooktask.ini) [client, high].
- The rank is one number per character. Each court grants the next rank in its own ladder. A captain raised to Knight in
  Athens who applies in Edo next gets the Japanese rank 4 title. The 0.70 client ties titles to a nationality; a
  captain may belong to any nation and still be raised at any court (see "Changing nation").
- Shown: the rank number in the character window (0.70 interface_main.ini RoleWorldAttrib2 attrib=Rank); the title name
  in the title box once chosen from the Society tab (TitleList); other players' info shows the current noble title.
- Choosing: the title box of the Society tab is a drop-down list, as in 0.70 (wn_3dwnd CDlgRole: entry 0 sends an empty
  `SetTitle`, entry n the n-th row of TitleList) [client, high]. The server only accepts titles the captain holds. The
  title is kept with the character and shown before the name over the head. A captain whose rank is older than his title
  list gets the missing titles of his ranks at login, free of charge (`Nations.EnsureTitles`, his nation's names).
- **Rewards:** no 0.70 or period source names a salary, item or access reward for a rank, so none is given. The title is
  cosmetic, apart from what the reputation and amity themselves open.

## Who grants titles: the rulers

In the 0.70 client the title option (-45081, flow gnnpc003: 301 "Which title would you like to apply for?", NpcTxt137 /
138 / 139) appears on ten NPC menus. All of them are rulers or judges, and none is a city Official:

- npc01631: Franco, Spanish Governor General, Barcelona.
- npc01831: Festa, President of the Free Merchant Alliance, Genoa.
- NPC02217: Matteuzzo, judge, Venice.
- npc02431: Aiolia, King of Athens.
- NPC02617: Prince Toulson, Istanbul.
- npc03031: Rustam, Beirut.
- npc03231: Hussein, Alexandria.
- npc03331: Mandin, Archon of Tripoli.
- NPC03417: Sanuya, judge, Algiers.
- NPC50503: the pirate leader at the Crete Bandit Camp ("Apply for a title").

NpcTxt1642/1643 in Alexandria send the player "to the Governor General Hussein" for a noble title. The Almanac 1.09
rulers.csv lists the other nations' rulers, and every one has a 0.70 world-map pin. These rulers grant titles too.

The generated "Official" NPCs keep their option, but only name the rulers of their nation [server text]. Almanac tip #18
says the Official sells amity ("You can buy Amity there"). That investment feature stays deferred (docs/backlog.md,
2026-12-17).

| Ruler | City (scene) | X, Z | Nation | Ladder | NPC | Evidence |
| --- | --- | --- | --- | --- | --- | --- |
| Aiolia, King of Athens | Athens (1024001) | 66.4, -60.1 | Greece | European | existing NPC 29133 | 0.70 menu [client, high] |
| Prince Toulson | Istanbul (1026001) | 33.33, 46.08 | Ottoman Empire | European | existing NPC 29206 | 0.70 menu [client, high] |
| Rustam | Beirut (1030001) | 22.88, 7.91 | Ottoman Empire | European | existing NPC 29126 | 0.70 menu [client, high] |
| Hussein | Alexandria (1032001) | 57.09, 70.85 | Ottoman Empire | European | existing NPC 28064 | 0.70 menu [client, high] |
| Sanuya | Algiers (1034001) | 78.13, 20 | Ottoman Empire | European | added, id 958002 | 0.70 menu [client, high] |
| Mandin | Tripoli (1033001) | 17.24, 45.06 | Tunisia | European | existing NPC 29193 | 0.70 menu [client, high] |
| Festa | Genoa (1018001) | 27.41, 8.52 | Merchant Alliance | European | existing NPC 29102 | 0.70 menu [client, high] |
| Matteuzzo | Venice (1022001) | 49.14, -30.97 | Merchant Alliance | European | existing NPC 29160 | 0.70 menu [client, high] |
| Franco | Barcelona (1016001) | 138.6, -10.5 | Spain | European | added, id 958004 | 0.70 menu [client, high] |
| Paulino | Seville (1012001) | 68.95, 48.84 | Spain | European | added, id 958005 | Almanac 1.09 + 0.70 pin [medium] |
| Antonio | Lisbon (1011001) | -7.94, -16.79 | Portugal | European | existing NPC 29116 | Almanac 1.09 + 0.70 pin [medium] |
| Cuesmes | Madeira (1036001) | 25.17, -26.26 | Portugal | European | added, id 958006 | Almanac 1.09 + 0.70 pin [medium] |
| Queen Elizabeth | London (1007001) | 21.27, -136.32 | England | European | existing NPC 29239 | Almanac 1.09 + 0.70 pin [medium] |
| Governor General | Bordeaux (1010001) | 43.84, 35.28 | France | European | added, id 958008 | Almanac 1.09 + 0.70 pin [medium] |
| Fergus | Amsterdam (1008001) | 69.73, -49.18 | Dutch Republic | European | added, id 958009 | Almanac 1.09 + 0.70 pin [medium] |
| Drich | Hamburg (1003001) | 48.79, -195.36 | Holy Roman Empire | European | added, id 958010 | Almanac 1.09 + 0.70 pin [medium] |
| Bull | Oslo (1001001) | -218.45, 126.19 | Norway | European | added, id 958011 | Almanac 1.09 + 0.70 pin [medium] |
| Gustav | Stockholm (1035001) | 75.77, -64.66 | Sweden | European | existing NPC 29246 | Almanac 1.09 + 0.70 pin [medium] |
| Takahisa Tokugawa | Edo (1056002) | 17.02, 70.25 | Japan | Japanese | existing NPC 29251 | Almanac 1.09 + 0.70 pin [medium] |
| Li He | Seoul (1054001) | -7.29, -32.35 | Korea | Korean | added, id 958014 | Almanac 1.09 + 0.70 pin [medium] |
| Emperor | Beijing (1058001) | 9.33, -272 | Ming Empire | Chinese | task 65202, id 29260 | Almanac 1.09 + 0.70 pin [medium] |
| Babarosa II | Crete Bandit Camp (1505001) | 78.24, -131.95 | Crete Pirates | Pirate | added, id 958016 | 0.70 menu [client, high]; who the leader is [low] |

The court NPCs are listed in rules.json `Nobility.Courts` and installed by `GameData.AddNobleCourts`:

- An NPC that is already in the data gets the "Apply for a title" option.
- A missing ruler is placed at its 0.70 pin, with its height read from the open ground.
- A placed ruler uses the Athens king's model 3201022 [low].

The Almanac's coordinates are minimap read-outs, and its Athens sign is flipped. The pins decide.

## Changing nation

Every ruler who grants titles also takes a captain in as a citizen of his nation (`ClientSession.Nationality`,
`Nations.ChangeNation`). The nation is kept with the character (`CharacterRecord.Nation`; empty = Greece, as in every older
save) and shown as `CountryName` in the Society tab, in other captains' info and in the guild list.

| Rule | Value | Source |
|---|---|---|
| Where | any ruler with a court | Almanac 1.09 tip #17: in every main town, at the city's ruler [medium] |
| Lost: rank and noble titles | all, whichever court gave them | Almanac tip #17; IGG forum, topic 20153, 1 October 2007 [medium] |
| Lost: amity with the nation one leaves | back to 0 | IGG forum, topic 20153 ("goes from lets say 50 to 0") [medium] |
| Amity below 0 with that nation | stays | ours: leaving is no pardon |
| Amity asked for by the new nation | 0 or more | IGG forum, topic 20153: a player went to Holland with an amity of 0 [medium] |
| Amity asked for by the pirates | more than 0 | 0.70 handbook, ebooktask.ini EB030802 [client, high] |
| Reputation | stays | IGG forum, topic 20153 [medium] |
| Fee | `Nobility.CitizenFee`, 5,000 silver each time | ours: no source names one |
| Waiting time | none | ours: no source names one |
| Worn articles that ask for a noble title (`NeedRank`) | must be taken off first | ours, as before a skill reset |

The ruler shows the captain what he would lose, with his own numbers; "no" is the first answer, and a second question
follows whose yes stands in another place. Nobody has to change: any court still raises any captain. Player kills cost
amity with the victim's own nation.

Bots get a nation for show (`Nations.SettleBot`): that of the home port, else one by name, a quarter of them Greek.

Not modelled: the pirates' own jewellery and the articles for "non-pirate nationality" (0.70 tooltips
IDName_EspRes000116-118), a better figurehead upgrade in a city of one's own nation (Almanac tip #1), and the leaders of the
Corsica and Caribbean pirates (EB030802), who hold no court here.

## Amity per nation

0.70 keeps one amity per country: the Society tab's "Amity with other countries", textgridRoleCity, numtostring.ini
"与各国的友好度". The server keeps `CharacterRecord.NationAmity` and sends it as the CountryAmity table (id 33) to that
list.

| Use or source | Nation | Evidence |
| --- | --- | --- |
| Title check | The court's nation | 0.70 menus per ruler; refusal "Your amity with {nation} is too low" [server text] |
| Trade discount and bonus (1 % per 10, max 10 %) | The port's nation | IGG/17173 trade rules [high]; the nation is the port's [server] |
| Quest reward | The nation the reward names (data/game/quest-amity.json, 25 quests from the IGG 2009 quest guide "Amity in X +N" [high]); otherwise the quest's Amity goes to the giver's port nation | quests_found.csv lines cited per quest |
| Attacking or sinking a nation's ship | That nation (and the Caribbean Pirates on a sinking) | docs/sea-combat.md 4d, 17173 zt2-1 [high] |
| Murdering a player | Amity with the victim's nation falls by the victim's rank | 17173 zt2-1, research sec6 [high] |
| Prison term served | That nation's negative amity is reset to 0 | woniu hhcs_10 [high] |
| Bot trade sale (abstract tier) | +1 with the port's nation | [server], as before, now per nation |

A quest gives amity once, on the last step of its chain. Amity that the guide lists in only one of a quest's reward
choices is not given, because the reward choice does not carry amity. The guide's "Carnival in Venice +200" is left out as
a probable typo.

The nation of a scene comes from seacombat.json `Traffic.Nations` by market port. Beijing, Jejudo and Ulleung are not
market ports, so `Nobility.GroupNations` maps them to the Ming Empire, Korea and Korea. Pirate camps get no nation, so
their guards do not arrest anyone for the -100 Crete start.

### Starting amity and old characters

A new character starts with:

- 30 with the Ottoman Empire;
- 20 each with Greece, Spain, Tunisia and the Merchant Alliance;
- -100 with the Crete pirates.

Source: research sec7, Tristan + Sina 2005 [high]. The research notes the values for an Alexandria start. The server
gives them to every character, because birthplaces are not modelled.

Characters from before this change are brought up to date once, at login, when `AmityVersion` is 0. They get the
starting amity on top of what they already have. The part of the old single `Amity` that no nation holds yet goes to the
home nation, Greece, which is every character's CountryName. Before this change, quest amity also went to the giver's
nation. The old value stays in `Amity`, so no data is lost. Abstract bots get the same treatment when they are created
and when the simulator next touches their amity.

## Bots

Abstract bots (ActivitySimulator) follow the same rules:

- they earn amity per nation from quests and sales;
- they apply for a title at the court whose nation they have the most amity with, if it meets the rank's need;
- they receive that court's ladder title.

The bot's diary names the ruler and the city. Live bots do not apply for titles.

## Prison demotion: not modelled

- Woniu FAQ [medium]: "reforming" drops the noble rank by 1 ("name becomes 平民"). The rule is ambiguous and tied to a
  change of nationality.
- IGG 2010 rules_found [low]: "prison rank loss".

Neither source is good enough, so the rank stays after prison.

## Open questions
- **Pirate ladder (resolved, rc10).** It needs Crete pirate amity of at least 12 and characters start at -100. The 0.70
  handbook (ebooktask EB030802) names three pirate forces, the Crete Pirates, the Corsica Pirates and the Caribbean
  pirates, each joined with friendship above 0. Sinking a nation's ship now credits the force of its waters
  (seacombat.json `Traffic.PirateForces`: Greece, the Ottoman Empire, Tunisia and the Merchant Alliance -> Crete Pirates
  [estimate: by region]; the rest -> `PirateNation`), so the Crete ladder is reached by raiding Mediterranean shipping.
  The Caribbean pirates' Tortuga quests 61, 62, 65 and 66 raise their amity (quest-amity.json, EB030803 and the BBO quest
  rewards). The IGG 2009 "Pirates' Buddies" quest (Crete pirates x15) is still not in the quest data.
- **Quest gates on amity.** Some quests require a nation's amity, such as "Tears of the bullfighter" (Spain 40) and
  Galileo (Merchant Alliance 30, Greece 20). These gates are not checked.
- **Buying amity from the Official.** Deferred.
- **Prince Toulson.** A generated quest NPC of the same name stands in Beirut (29124). The court NPC stands in Istanbul,
  following the 0.70 menu NPC02617 and the pin.
