---
id: bots
title: Bots and the living world
category: Extras
order: 210
related: [guide:guilds, guide:trading, guide:pvp, guide:pets, guide:events]
summary: Who the simulated captains in Reborn are, what they do, how to tell them apart and how to party, trade and talk with them.
---

# Bots and the living world

Voyage Century was built for a crowded world. So that Reborn never feels empty, the server can run a **population of
simulated captains**: bot characters that log in and out over the day, level up, earn and spend silver, sail trade
routes, join guilds and keep pets under the same rules as you. Nothing about them is scripted for show; what a bot
owns it earned in play.

Whether a world has bots is up to its host. A local game started from the client runs a population of 1,000
characters; a public server may run more, fewer or none.

## How the population works

- **Real characters.** Every population bot is a saved character like yours: skills, gear, ships, bag, bank, quests,
  guild and mail. They show up in the online list, on the arena ranking and in the celebrity lists, they sell
  at the auction house under their own names and they answer letters.
- **Mostly out of sight.** A bot nobody is near plays "in the background": the server works out what its hunting,
  gathering, crafting or voyage would have earned. When you come into its area it logs in for real and carries on where
  it was (up to 20 such bots at once, plus the walk-ins below and bots on friend lists). When nobody has been near it for 45 seconds it
  goes back to the background.
- **A day like a player's.** Bots play sessions of 45 minutes to 4 hours, each on its own rhythm: few are online at night
  (about 4-10 % of them) and most in the evening (up to about 58 %).
- **Your level.** In any city, dock or suburb you are in, at least 5 bots of about your level (your total level plus or
  minus 20 %, at least 3 levels) are around. If too few are there, newcomers walk in from out of sight and hang around
  nearby. These walk-ins are made for you and vanish when nobody watches them, unless you add one to your friend list:
  then it becomes a permanent member of the population.
- **Steady growth.** The population grows at about the pace of a casual player; it does not out-level a world of humans.

![Bots going about their business in Athens Port](shot:bots-town-crowd.png)

## What bots do

Each bot has a **persona** that sets what it likes to do:

<!-- gen:bots-personas -->
| Persona | Share | Mostly |
|---|---|---|
| Grinder | 22 % | hunts monsters, sells the loot, learns Medicine |
| Trader | 18 % | buys and sells trade goods between ports, builds ships |
| Gatherer | 14 % | fells, mines, fishes and plants, then crafts with it |
| Adventurer | 14 % | does quests, explores, hunts treasure, keeps pets |
| Socialite | 12 % | chats, strolls about town, joins parties readily |
| Crafter | 10 % | crafts from its own materials and sells the results |
| Pirate | 10 % | hunts ships at sea |
<!-- /gen -->

Across the population you will see bots:

- **Quest, hunt and level** with the same quests, monsters, skill trainers and shop gear as you.
- **Fight for a profession**: each takes one of the five professions, and most carry a weapon it is good at. They level no
  faster for it.
- **Gather and craft**: fell, mine, plant, fish with nets from the shipyard, and craft from what they gathered.
- **Trade**: buy goods at one port and sell them at another. Their trades move the market prices just like yours.
- **Sell**: list loot and crafts at the auction house, and open stalls in town that restock and reprice.
- **Buy from your stall**: bots in your port browse player stalls and buy what they need (potions for fighters, materials
  for crafters, goods for traders) at a fair price, or anything well below its value. They never pay more than 1.25 x
  the article's market value, and buy at most 6 times an hour from one stall. You get the usual sale notice.
- **Build ships**: rebuild their flagship step by step at the shipyards, paying the same silver and materials.
- **Explore and hunt treasure**: find and authenticate discoveries, put map pieces together in Barcelona and dig.
- **Keep pets**: tame, feed and level pets, which follow them around town and fight beside them.
- **Join guilds**: found their own guilds, join each other's, apply to yours (you accept them like any applicant) and
  donate to the guild fund.
- **Take part in events**: festival exchanges and event hunts while an event runs (see [[guide:events|Events]]).
- **Idle**: stand at the quay looking out to sea, sit on a step or bench, browse the shops, wave, or gather in a little
  circle to chat. In the evening a few of them sit at the tavern tables and tell each other what they did that day.

Outside duels, arenas and sieges, bots do not attack you or your ship; pirate bots hunt NPC ships.

## Talking to bots

Bots hear what is said near them (about 15 m) and whispers. They answer in the casual chat of an MMO of the time, and
know the game's own data, so they are worth asking:

- "where can i buy a sabre?" - the shop and port, with the price
- "where to level?" / "where are the crocodiles?" - monsters near this port and where they live
- "how do i get to venice?" - the direction and whether it is a long trip
- "price of silk?" - producer prices and the recent market price
- "any quests?" - a quest giver in this port

They also greet players they know by name and ask how their last plan went, congratulate on level-ups, comment on sunk
ships and treasure finds, and wave back when you wave. Only one bot answers a given line, and they keep a few seconds
between lines, so a busy square does not flood the chat. A bot remembers the players it talked to for about 3 days (30
days if you have it on your friend list), and remembers who insulted or attacked it.

### Whisper commands

| Whisper | The bot |
|---|---|
| help | lists the commands |
| follow / come | follows you, or walks to you and then follows |
| stop / stay / wait | stops following and waits |
| party / invite / join / team / group | invites you to its team |
| leave | leaves its team |
| trade | opens a trade with you if you are close and accepts what you offer |
| duel / fight / pvp | challenges you to a duel (on land, if it is willing) |
| assist | follows you for 2 minutes and fights whatever attacks you |
| status | its total level, silver, kills, trade runs and what it is doing |
| where | where it is |

## Partying with bots

Invite a bot like a player (by name, even one you cannot see: it gets the invitation a moment later). Sociable bots
always accept; others join captains of a reasonable level; a bot keeping a stall stays at its stall.

If you want no invitations or trade requests, set **Whether to allow others to join team** or **Whether to allow others to trade** to No in the Control Panel (Ctrl+Q). You can still invite others yourself.

In the party:

- Bots follow you in a V behind you on foot, and spread out astern of your ship at sea. They follow you between areas.
- At sea they keep your speed while they follow, whatever ship they sail. In a fight each sails as her own ship can, and one
  that is badly hit falls back behind you. A Medic mends your ship with the hull of his own, but only while his is the sounder.
- Team chat orders (from the leader): **follow**, **stay**, **attack** (your target), **assist**, **leave**, **status**,
  **help** and **summon** (or "tp"). Start with "all", "bots" or a bot's name to address them.
- A bot told to **stay** holds its place and strikes back at whatever attacks it within reach, but it runs after nothing.
- **summon** brings a bot to your side; a bot in a fight finishes it first (at most 45 seconds) and says so.
- Each bot has a role: the first is a Medic, the second a Guard, the rest attack. Select a bot in the party window
  (Ctrl+X) and click its role to change it. A Guard draws monsters off the others; a Medic tends the party's health and buys its own medicine in port.
- A bot that cannot keep up on its own is brought to you after 40 seconds.
- Bots share the party experience bonus and the loot rule you choose. Treasure map pieces that would go to a bot go to the
  team's captain instead, whatever the loot rule, as long as he is in the same area.

## Friends

Add a bot to your friend list and it comes online whenever you do, wherever it was, and stays online while you are,
then for 10 more minutes after you log off. You can whisper, invite or meet it at any time you play.

## Arenas and sieges

When you queue for an arena match and no other player turns up within about 15 seconds, the server brings bots of your
level band to fight with and against you: a rival for a 1v1, mates and rivals for team matches. The same kind of bots
keep at least 5 fighters in the Roman Arena while you are inside, fill an arena cup you entered up to 4 entrants shortly
before it starts, and top each side of a colony siege you fight in up to at least 3 fighters. These bots fight with potions, focus fire and protect their healers. They
exist only for that match. See [[guide:pvp|PvP]] and [[guide:instances|Instances]].

## Telling bots from players

Bots carry no mark: their names, gear and chat look like anyone's, and asking one whether it is a bot only gets a joke.
Some signs:

- Whispering **help** to a bot gets its command list; a player will just be puzzled.
- Bots never add you to their own friend lists.
- The people walking about town who answer only with a short line when clicked, and cannot be whispered or invited, are
  **townsfolk**: local scenery drawn by your own client, not bots. They gossip about real bots' and players' deeds, recent
  trades in the port and town life.
- Stray dogs and cats in the towns are scenery too. Click one and it answers; nobody can attack or tame it.
- Towns keep a day: full streets by day, people going home or to the tavern in the evening, the watch with lanterns at night. One hour of the town's clock is one real minute.
- When it rains the townsfolk hurry under a roof. Merchants, quest givers, services and notice boards stay where they are at every hour and in any weather.
- Children at play, pigeons on the squares, gulls at the docks and hens in the small ports are scenery as well. Run through the pigeons and they fly up, then settle again.

## Good manners

- Bots answer one line at a time; if one says "i just told you", it did.
- A bot you insult or attack ignores you for a while unless you name it.
- Gifts (a trade where you give and take nothing) and thanks make a bot friendlier.
