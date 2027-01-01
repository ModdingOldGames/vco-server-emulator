---
id: reputation
title: Reputation, amity and noble titles
category: Society
order: 170
related: [guide:pvp, guide:trading, guide:skills, guide:guilds, guide:sea-combat]
summary: How reputation and per-nation amity rise and fall, what they open, and how to climb the noble title ladders at the rulers' courts.
---

# Reputation, amity and noble titles

Two numbers follow you around the world:

- **Reputation** is one number for your whole career. It shows in your character window and it is what a ruler looks at
  first when you ask for a noble title.
- **Amity** is kept **per nation** (and per pirate faction). You can be welcome in Istanbul and hunted in Lisbon at the
  same time. The character window's Society tab lists your amity with every nation you have dealt with; typing `/amity`
  in chat prints the same list.

Titles of nobility need all three: enough reputation, enough amity with the nation of the court you apply at, and a fee.

![The Society tab: amity with every nation](shot:reputation-society-amity.png)

## Earning reputation

Reputation only comes from deeds. There is no shop that sells it.

- **Quests.** Many quests pay reputation on completion. The quest window shows it among the rewards.
- **Skill titles.** Every skill has five titles, bought from a Skill Tutor at levels 11, 31, 51, 71 and 91. Each one adds
  reputation (see the table below and [[guide:skills|Skills]]).
- **Sea battles.** Sinking pirate ships pays reputation by the ship's rank: 10 per rank for an ordinary pirate,
  three times that for an elite and ten times for a boss *(est.)*. A nation's trade ships, convoys, patrols and frigates
  pay reputation equal to the ship's importance. See [[guide:sea-combat|Sea combat]].
- **Appraisals.** Having discoveries and art treasures appraised pays silver and reputation
  ([[guide:exploration|Exploration]], [[guide:treasure-maps|Treasure maps]]).
- **Events and sieges.** Some event turn-ins pay reputation, and the captain who sinks a port's barbette in a siege gains
  a large sum ([[guide:guilds|Guilds]]).
- **Player kills.** Killing another captain outside a duel, the arena or a guild war moves part of his reputation to you, at a price
  (see below and [[guide:pvp|PvP]]).

<!-- gen:reputation-skill-titles -->
| Skill level | Fee (silver) | Reputation gained | Eloquence title | Sword title |
|---|---|---|---|---|
| 11 | 3,500 | 35 | Merchant | Sword Fighter |
| 31 | 60,000 | 600 | Profiteer | Sword Scholar |
| 51 | 280,000 | 2,800 | Merchant Prince | Swordsman |
| 71 | 840,000 | 8,400 | Tycoon | Sword Master |
| 91 | 1,800,500 | 18,000 | Sea Trading King | Sword Saint |
<!-- /gen -->

Skill titles are applied for in order at the Skill Tutor's Title tab; the fee and reputation are the same for every
skill *(guide)*.

## Gaining and losing reputation

Reputation is never taken by time, only by misfortune and misdeeds; besides quests, it is earned at sea:

<!-- gen:reputation-changes -->
| Event | Reputation |
|---|---|
| Knocked out by a monster on land | -3 % of your reputation |
| Your ship sunk by an NPC ship | -1 % of your reputation |
| Killed by another player (not a duel or guild war) | -3 % destroyed, then 5 % of the rest goes to the killer |
| Attacking a Blue captain with less reputation than you | -5 % of the difference |
| Sinking an NPC ship | the ship's reputation value (10 per ship level when it has none) |
| Sinking a port barbette in a siege | +500 |
<!-- /gen -->

- A death costs a share of what you have, so the more famous you are, the more each knock-out costs *(guide)*.
- In PvP the victim loses twice: part of his reputation is destroyed, then part of the rest goes to the killer. Duels,
  arena matches and guild-war kills move no reputation.
- Attacking an innocent (Blue) captain who is less famous than you costs you 5 % of the difference between your
  reputations, on top of the pink name.

## Amity with each nation

### Where you start

Every new captain starts with the same amity: the values the 2005 guides give for a captain who starts in Alexandria
*(guide)*. Every captain starts as a Greek; the Society tab shows your nation. You can change it at a ruler (see below).

<!-- gen:reputation-starting-amity -->
| Nation or faction | Starting amity |
|---|---|
| Ottoman Empire | +30 |
| Greece | +20 |
| Merchant Alliance | +20 |
| Spain | +20 |
| Tunisia | +20 |
| Crete Pirates | -100 |
<!-- /gen -->

The Crete pirates start at -100. Their leader grants the pirate titles; you climb their ladder by raiding Mediterranean
shipping (see "Sinking enemy ships" below).

### Nations, ports and courts

Each market port belongs to a nation. A port's nation decides the guards' attitude, the trade bonus and which amity a
local quest raises. Ports that are not listed (pirate camps and the like) belong to no nation.

<!-- gen:reputation-nations -->
| Nation or faction | Ports | Title courts | Title ladder | Starting amity |
|---|---|---|---|---|
| Caribbean Pirates | - | - | - | 0 |
| Crete Pirates | - | Crete Bandit Camp | Pirate | -100 |
| Dutch Republic | Amsterdam | Amsterdam | European | 0 |
| England | London | London | European | 0 |
| France | Bordeaux | Bordeaux | European | 0 |
| Greece | Athens | Athens | European | +20 |
| Holy Roman Empire | Hamburg | Hamburg | European | 0 |
| Japan | Nagasaki, Edo | Edo | Japanese | 0 |
| Korea | Seoul, Jejudo Village, Ulleung Village | Seoul | Korean | 0 |
| Merchant Alliance | Venice, Genoa | Genoa, Venice | European | +20 |
| Ming Empire | Quanzhou, Zhigu, Beijing City | Beijing | Chinese | 0 |
| Norway | Oslo | Oslo | European | 0 |
| Ottoman Empire | Istanbul, Alexander, Beirut, Algiers | Istanbul, Beirut, Alexandria, Algiers | European | +30 |
| Portugal | Lisbon, Madeira | Lisbon, Madeira | European | 0 |
| Spain | Barcelona, Seville, Las Palmas | Barcelona, Seville | European | +20 |
| Sweden | Stockholm | Stockholm | European | 0 |
| Tunisia | Tripoli | Tripoli | European | +20 |
<!-- /gen -->

### What raises amity

- **Quests.** A quest's amity goes to the nation of the port where you got it. Some quests name other nations in their
  reward, and a few lower one nation while raising another:

<!-- gen:reputation-quest-amity -->
| Quest | Amity |
|---|---|
| [[quest:61\|Attack the armed merchant ships of Spain]] | Caribbean Pirates +5 |
| [[quest:62\|Hunted and killed the chief mate of a Spanish armed merchant ship]] | Caribbean Pirates +5 |
| [[quest:65\|Improve relationship]] | Caribbean Pirates +1 |
| [[quest:66\|Ameliorate relationship]] | Caribbean Pirates +5 |
| [[quest:507\|Rampant pirates: Innocent Montreuil]] | Greece +5 |
| [[quest:509\|Counterattack Spain.]] | Portugal +10 |
| [[quest:519\|Visiting merchant]] | Portugal +5 |
| [[quest:531\|The war between politics and religion]] | Ottoman Empire +5 |
| [[quest:536\|The Koran in the Blue Mosque]] | Ottoman Empire +10 |
| [[quest:60301\|Going to Africa]] | Holy Roman Empire +8 |
| [[quest:60801\|Task of the Port]] | Dutch Republic +8 |
| [[quest:62606\|Fetching Medicine]] | Ottoman Empire +4 |
| [[quest:65301\|Help the Old Woman]] | Ming Empire +15 |
| [[quest:65401\|Unite against Japanese Pirates]] | Korea +20 |
| [[quest:70704\|War Preparations]] | England +14 |
| [[quest:75303\|Navy Base Expansion]] | Ming Empire +18 |
| [[quest:75703\|Zen Practice]] | Ming Empire +10, Japan +5 |
| [[quest:75801\|Tea Ceremony]] | Ming Empire +10 |
| [[quest:5060400\|Venice's spices (4/4)]] | Merchant Alliance +5 |
| [[quest:5100500\|The alliance with Britain (3/3)]] | Portugal +10 |
| [[quest:5110650\|Increase the taxation on affiliated countries: Tyranny (7/7)]] | Ottoman Empire +5 |
| [[quest:5120450\|Increase the taxes for affiliated nations: Combat violence against violence (5/5)]] | Ottoman Empire +5 |
| [[quest:5131500\|Helpless Love (2/2)]] | Merchant Alliance +5 |
| [[quest:5151500\|Fall in Love with a Stranger (7/7)]] | Ottoman Empire +5 |
| [[quest:5160350\|The story of Jarolim (5/5)]] | Greece +5 |
| [[quest:5170250\|Enroll sailors by force (2/2)]] | Ottoman Empire +5 |
| [[quest:5180250\|Valuable Artwork (2/2)]] | Greece +5 |
| [[quest:5200250\|Opening new sea route: Dagama's wish (3/3)]] | Portugal +10 |
| [[quest:5210800\|The reason behind inferior wine (5/5)]] | Ottoman Empire +10, England +5 |
| [[quest:5260250\|Change of fate (4/4)]] | Portugal -5 |
| [[quest:5270250\|Seek for rare treasure (2/2)]] | Ottoman Empire +10 |
| [[quest:5300600\|Ambition to Venice (5/5)]] | Merchant Alliance +5, Ottoman Empire -2 |
| [[quest:5370600\|The struggle under Kiz Kulesi (6/6)]] | Ottoman Empire +15 |
| [[quest:5380300\|Stonehenge (2/2)]] | England +5 |
| [[quest:5430700\|The carnival in Venice (7/7)]] | Merchant Alliance +10, England +5 |
| [[quest:5440900\|Comprehensive war of Europe (9/9)]] | England +3 |
<!-- /gen -->

  In a quest chain each step pays only the amity shown in its own reward.
- **Sinking enemy ships.** Sinking a nation's trade ship, convoy or patrol raises your amity with that ship's enemy by
  the ship's importance, up to ten times the importance. For the ships of Greece, the Ottoman Empire, Tunisia and the
  Merchant Alliance the enemy is the Crete Pirates, for every other nation's ships the Caribbean Pirates; sinking
  a smuggler pleases the nation of the port it was sailing to.

### What lowers amity

- **Attacking a nation's ships.** Every broadside, ram or boarding that lands on a nation's trade ship, convoy, patrol
  or frigate lowers your amity with that nation by the ship's importance, down to -100. Sinking it drops your amity with
  that nation to -1 at once if it was higher. Firing on a city fleet (patrol or frigate) also turns your name pink.
- **Self-defence costs nothing.** If a nation's ship attacks you first, fighting her off or sinking her does not lower
  your amity.
- **Murder.** Killing a Blue captain who holds a noble title lowers your amity with his nation (for now always Greece)
  by his noble rank.

### What amity does

- **Trade.** At a market port, every 10 points of amity with the port's nation lower the price you pay for trade goods
  by 1 % and raise the price you get by 1 %, up to 10 % at 100 amity ([[guide:trading|Trading]]).
- **Titles.** Each noble rank needs a set amity with the nation of the court you apply at (table below).
- **Negative amity makes you an enemy.** That nation's ships at sea turn on you, and the guards of
  its cities set on you and arrest you when you come ashore. When you are arrested, your amity with that nation is reset
  to 0 and you serve a prison term ([[guide:pvp|PvP]]).

## Noble titles

![Applying for a title at the court of Athens](shot:reputation-court-athens.png)

### The rulers

Only the rulers below grant titles; the city Officials do not, but they will tell you which ruler of their nation to
visit. Talk to a ruler and choose **Apply for a title**. The ruler tells you your reputation,
your amity with his nation and what the next rank asks for.

<!-- gen:reputation-courts -->
| Ruler | Where | Nation | Titles granted |
|---|---|---|---|
| [[npc:29133\|Aiolia, King of Athens]] | [[scene:1024001\|Athens City]] | Greece | European |
| [[npc:29206\|Prince Toulson]] | [[scene:1026001\|Istanbul City]] | Ottoman Empire | European |
| [[npc:29126\|Rustam]] | [[scene:1030001\|Beirut City]] | Ottoman Empire | European |
| [[npc:28064\|Hussein]] | [[scene:1032001\|Alexander City]] | Ottoman Empire | European |
| [[npc:958002\|Sanuya]] | [[scene:1034001\|Algiers City]] | Ottoman Empire | European |
| [[npc:29193\|Mandin]] | [[scene:1033001\|Tripoli City]] | Tunisia | European |
| [[npc:29102\|Festa]] | [[scene:1018001\|Genoa City]] | Merchant Alliance | European |
| [[npc:29160\|Matteuzzo]] | [[scene:1022001\|Venice City]] | Merchant Alliance | European |
| [[npc:958004\|Franco]] | [[scene:1016001\|Barcelona City]] | Spain | European |
| [[npc:958005\|Paulino]] | [[scene:1012001\|Seville City]] | Spain | European |
| [[npc:29116\|Antonio]] | [[scene:1011001\|Lisbon City]] | Portugal | European |
| [[npc:958006\|Cuesmes]] | [[scene:1036001\|Madeira City]] | Portugal | European |
| [[npc:29239\|Queen Elizabeth]] | [[scene:1007001\|London City]] | England | European |
| [[npc:958008\|Governor General]] | [[scene:1010001\|Bordeaux City]] | France | European |
| [[npc:958009\|Fergus]] | [[scene:1008001\|Amsterdam City]] | Dutch Republic | European |
| [[npc:958010\|Drich]] | [[scene:1003001\|Hamburg City]] | Holy Roman Empire | European |
| [[npc:958011\|Bull]] | [[scene:1001001\|Oslo City]] | Norway | European |
| [[npc:29246\|Gustav]] | [[scene:1035001\|Stockholm City]] | Sweden | European |
| [[npc:29251\|Takahisa Tokugawa]] | [[scene:1056002\|Edo Dock]] | Japan | Japanese |
| [[npc:958014\|Li He]] | [[scene:1054001\|Seoul Port]] | Korea | Korean |
| [[npc:29260\|Emperor]] | [[scene:1058001\|Beijing City]] | Ming Empire | Chinese |
| [[npc:958016\|Babarosa II]] | [[scene:1505001\|Crete Bandit Camp]] | Crete Pirates | Pirate |
<!-- /gen -->

Each court grants its own ladder: Japan, Korea, the Ming Empire and the Crete pirates have their own titles, every other
nation grants the European ones. Your rank is a single number: if you were made a Knight (rank 3) in Athens and apply
next in Edo, you receive the Japanese rank 4 title.

### Requirements and ladders

Every rank must be taken in turn, from Commoner (rank 0) up to rank 12. The requirements grow fast:

- Reputation = 50 x rank^4
- Amity with the court's nation = 4 + 8 x rank
- Fee = 200 x rank^4 silver

These are the 2005-2009 rules *(guide)*. The titles are the 0.70 client's own names *(0.70)*.

<!-- gen:reputation-titles -->
| Rank | Reputation | Amity with the court's nation | Fee (silver) | European | Japanese | Chinese | Korean | Pirate |
|---|---|---|---|---|---|---|---|---|
| 0 | - | - | - | Commoner | Commoner | Commoner | Commoner | Wanderers |
| 1 | 50 | 12 | 200 | Warrior | Samurai | Scholar | Discuss Political Affairs | Peg Leg |
| 2 | 800 | 20 | 3,200 | Hero | Ninja | Academician | Du Ti Tiao | Iron Hand |
| 3 | 4,050 | 28 | 16,200 | Knight | Rojin | Zhanshi | Pan Shu | Metal Tooth |
| 4 | 12,800 | 36 | 51,200 | Chevalier | Soldier | Doctor | Zhi Shi | Golden Eye |
| 5 | 31,250 | 44 | 125,000 | Baronet | Ippan Heitai | Xiao Wei | Can Pan | Jackal |
| 6 | 64,800 | 52 | 259,200 | Baron | Soldier Chief | Assistant Minister | Shang Shan | Falcon |
| 7 | 120,050 | 60 | 480,200 | Viscount | Hatomoto | Cavalier | Caretaker | Flying Tiger |
| 8 | 204,800 | 68 | 819,200 | Count | Tozama | Minister | Can Yi | Skeleton |
| 9 | 328,050 | 76 | 1,312,200 | Marquis | Shinpan | Duwei | Bie Jiang | Devil |
| 10 | 500,000 | 84 | 2,000,000 | Duke | Bu Jiang | Tai Fu | Si Jian | Hades |
| 11 | 732,050 | 92 | 2,928,200 | Arch-Duke | Shogun | General | Grand Guards | Great Pirate |
| 12 | 1,036,800 | 100 | 4,147,200 | Royal Highness | Tenno | Tai Shi | Bu Jiang | Pirate King |
<!-- /gen -->

### What a title gives

A title is an honour: it brings no salary, item or other reward. Your rank shows in the character window's Society tab,
and every title you earn (noble titles and skill titles alike) goes into your title list there, where you choose the one
shown above your head.

> Prison does not take a rank away. Any ruler may grant you his nation's title if you meet his amity requirement; you need not
> belong to his country.

### Changing your nation

Every ruler in the table above also takes captains in as citizens of his country: choose "Become a citizen of ..." in
his conversation. The Society tab, your captain's info and the guild list then show the new nation.

- **Condition:** your amity with the new country must not be below 0 *(guide)*. The Crete pirates only take friends:
  more than 0 *(0.70)*.
- **Fee:** 5,000 silver each time *(est.)*. There is no waiting time.
- **Lost for good:** your noble rank and all noble titles, and your amity with the country you leave falls to 0
  *(guide)*. If it is below 0, it stays there. Returning later does not bring anything back.
- **Kept:** reputation, skill titles, skills, quests, ships, guild, colony, and your amity with all other nations.

You start again as a Commoner and climb the ladder with the new country's titles, each with its fee. Swords, axes and
guns that ask for a noble title must be taken off first and can only be used again once you hold that title anew.

The ruler shows you what you would lose, with your own numbers, and asks twice. Nobody has to change: rulers still grant
their titles to captains of any country.

## Tips

- Pick the court whose nation you already like you. Greece, Spain, Tunisia, the Merchant Alliance and above all the
  Ottoman Empire start you well on the way; the higher ranks need amity you can only earn with quests and by sinking
  that nation's enemies.
- Keep your amity positive with the nations whose ports you trade in: the 10 % bonus on both ends of a trade run adds up.
- Sinking navy and merchant ships wins you friends among the pirates - the Crete pirates of the
  [[scene:1505001|Crete Bandit Camp]] for Mediterranean nations' ships, the Caribbean Pirates for the rest - and it
  costs you amity with the nation whose ships you sink.
