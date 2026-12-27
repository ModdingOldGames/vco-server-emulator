---
id: guilds
title: Guilds, fleets and teams
category: Society
order: 180
related: [guide:pvp, guide:reputation, guide:instances, guide:sea-combat, guide:land-combat]
summary: Founding and running a guild, guild diplomacy, wars and port sieges, captains' fleets, and teams with their shared experience.
---

# Guilds, fleets and teams

Reborn has three ways to sail together:

- a **team** (party) of up to five captains for an evening's hunting or a voyage;
- a **guild**, the lasting company with its fund, ranks, diplomacy, wars and port sieges;
- a **captain's fleet**, a smaller squadron founded inside a guild, with its own fund and the Oslo Fleet Contention.

## Teams

The team leader invites other captains; an invitation must be accepted within a minute, and a captain who has team
invitations switched off cannot be invited. The leader can hand the lead to someone else, remove members and choose
who gets the spoils.

<!-- gen:guilds-teams -->
| Rule | Value |
|---|---|
| Most members | 5 |
| Invitation expires after | 60 s |
| Kill EXP for each nearby teammate | 30 % of the kill's EXP (the killer keeps 100 %) |
| Profession EXP for each nearby teammate | 30 % of the killer's |
| Sea Battle EXP for each nearby teammate (sinking) | 30 % of the sinker's |
<!-- /gen -->

- **Shared experience.** When a teammate kills a monster, every other member who is alive and close by (40 m on land,
  120 m at sea, same area) gets a share of the kill's EXP and profession EXP. The killer keeps his full amount, so a team
  earns more in total than the same captains hunting alone *(guide)*. The same share applies to the Sea Battle EXP of a
  sunk ship.
- **Spoils.** The leader chooses who receives the silver and loot of a kill: the killer, the leader, each nearby member
  in turn, or one named quartermaster. Only members nearby can receive anything. The leader can also type `loot me`,
  `loot share`, `loot normal` or `loot <name>` in team chat to switch to leader, round robin, killer or that
  quartermaster.
- **Claimed monsters.** The first captain to hit a monster claims it (yellow name) for 20 seconds after his last hit;
  his teammates share the kill, outsiders get nothing from it ([[guide:land-combat|Land combat]]).
- Support stunts (healing, revival, shields) only work on yourself and your teammates ([[guide:land-combat|Land combat]]).

## Founding a guild

Most cities have a **Guild Manager**, for example the [[npc:103|Guild Manager]] in [[scene:1024001|Athens]]. Talk to him
and choose **Found a guild**. You need:

<!-- gen:guilds-founding -->
| Rule | Value |
|---|---|
| Skill level needed by the founder (any one skill) | 11 |
| Founding fee (silver, becomes the first guild fund) | 100,000 |
| Supporters in the founder's team | 4 |
| Members per guild level | 20 |
| Open applications at once | 30 |
| Departments | 5 |
| Longest guild name (characters, no spaces) | 16 |
<!-- /gen -->

1. Raise any one skill to the founder's level.
2. Form a team with the required supporters and come to the Guild Manager as its leader. A supporter belongs to no guild. A bot also counts when its guild has only bots in it: it signs as a witness and stays there.
3. Pay the fee. It goes into the new guild's fund *(guide)*.
4. Choose the name (no spaces), a flag and the tenet in the founding window.
5. Bots in your team who have no guild join the new one at once. They may leave or be dismissed like any member.

To join an existing guild, choose **Join a guild** at any Guild Manager and apply to one from the list. The guild's
officers accept or turn you away; an application to a new guild withdraws your older ones.

![The Guild Manager's founding window](shot:guilds-found-window.png)

## Ranks and what they may do

| Rank | Accept applicants | Dismiss members, appoint ranks, edit tenet, open or close applications, diplomacy, approve departments | Assign members to departments | Bid for a siege, disband |
|---|---|---|---|---|
| Leader | yes | yes | yes | yes |
| Vice leader | yes | yes | yes | no |
| Director | yes | no | own department only | no |
| Executive officer | yes | no | no | no |
| Member | no | no | no | no |

- You can only dismiss or appoint captains below your own rank, and only to ranks below your own.
- **Departments.** A member can propose a new department; when the leader or a vice leader approves it, the department
  is founded and its proposer becomes its director.
- **Contribution.** The founder starts with 100 contribution points and members may pass their points to each other in
  the guild window. Members also earn contribution by giving silver to the guild fund and by handing in
  commercialization tasks (see below).
- Only the leader and vice leaders post guild bulletins; a director posts his department's bulletin.
- The leader cannot leave a guild that still has members; he can only disband it.

## Guild fund and level

The guild fund starts with the founding fee. It pays for war declarations and siege bids. It fills with the tax of a
held port, with plunder from a won port or colony siege, and with the attackers' bid when your port holds out against a
siege. Any member can also give silver to the fund at the Guild Manager (10,000, 100,000 or 1,000,000 silver) or
by typing `/guilddonate <silver>`; each 500 silver earns the giver 1 contribution.

A new guild is **level 1** and holds 20 members for each level. A guild rises a level when its **commercialization**
reaches the amount in the table below; level 5 is the top, and it is the level port sieges and colonies need. To raise
commercialization, members hand in **commercialization tasks** at the Guild Manager ("Hand in a commercialization
task", or `/guildtask`): a level n task takes 16 - n metal or timber of level n and adds n commercialization and 50 x n
contribution. `/guild` shows your guild's level, fund and commercialization.

<!-- gen:guilds-levels -->
| Guild level | Commercialization needed | Members |
|---|---|---|
| 1 | 0 (new guild) | 20 |
| 2 | 500 | 40 |
| 3 | 2,000 | 60 |
| 4 | 4,500 | 80 |
| 5 | 9,000 | 100 |

| Task level | Hand in | Commercialization | Contribution |
|---|---|---|---|
| 1 | 15 Pig Iron or 15 Level 1 Timber | 1 | 50 |
| 2 | 14 Pure Iron or 14 Level 2 Timber | 2 | 100 |
| 3 | 13 Bronze or 13 Level 3 Timber | 3 | 150 |
| 4 | 12 Brass or 12 Level 4 Timber | 4 | 200 |
| 5 | 11 Copper or 11 Level 5 Timber | 5 | 250 |
| 6 | 10 Green Silver or 10 Level 6 Timber | 6 | 300 |
| 7 | 9 Pure Silver or 9 Level 7 Timber | 7 | 350 |
| 8 | 8 Gold or 8 Level 8 Timber | 8 | 400 |
| 9 | 7 Purple Gold or 7 Level 9 Timber | 9 | 450 |
| 10 | 6 Black Gold or 6 Level 10 Timber | 10 | 500 |

Silver given to the guild fund: 1 contribution per 500 silver.
<!-- /gen -->

## Diplomacy

The leader and vice leaders manage relations with other guilds in the guild window:

- **Alliance:** one guild proposes, the other accepts. Either can end it again.
- **Hostility:** declared by one side alone. Hostile guilds can besiege each other's ports.
- **War:** costs the declaring guild a fee from its fund and lasts a set time; then the guilds stay hostile. While at
  war, members of the two guilds may attack each other outside cities and ports without turning pink or red, and such
  kills cost no reputation. An ally must be dropped before you can declare war on it. You can also declare war by
  typing `/guildwar <guild>` in chat.

See [[guide:pvp|PvP]] for what guild-war kills do and do not cost.

## Port sieges

A guild can take one of the siegeable ports and collect its tax. The leader bids for a siege by typing
`/siege <port> [bid]`; `/sieges` lists every siegeable port, who holds it and any siege planned.

<!-- gen:guilds-sieges -->
| Rule | Value |
|---|---|
| War declaration fee (from the guild fund) | 50,000 |
| A declared war lasts | 72 h |
| Ports that can be besieged | Athens, Madeira, Nagasaki, Cape Town, Malacca, Barcelona, London, Oslo, Aden, Zhigu, Seoul |
| Guild level needed to bid | 5 |
| Bid (war reserve) from the guild fund | 10,000 to 2,000,000,000 (default 200,000) |
| Siege time | Saturday 20:00 server time, at least 30 min after the bid |
| Siege length | 120 min |
| Barbette | hull 30,000, 12 cannons, 3 defender ships |
| Attackers win | the port, 50 % of the defenders' fund; defenders lose 30 % commerce and industry |
| Defenders hold | the attackers' whole bid |
| Port tax to the holding guild | 1 % of every shop purchase in the port, paid hourly |
| Next siege of the same port | after 24 h |
<!-- /gen -->

1. The bid comes out of the guild fund. A guild can besiege one port at a time. A port held by another guild can only
   be besieged if your guilds are hostile; the bid also puts the two guilds at war until the siege ends.
2. The siege is fought at the next siege time in the port's offshore waters. The port's **Barbette** and its defender
   ships appear there and fire on the besiegers. Only the besieging guild can attack them.
3. Sink the Barbette before the time runs out and your guild holds the port. The captain who sinks it gains a large sum
   of reputation ([[guide:reputation|Reputation]]).
4. The holding guild's fund receives a share of every shop purchase made in the port, paid hourly.

> Sieges need a level 5 guild (see "Guild fund and level" above).

## Colonies

Guilds can found a colony on one of the colony sites, develop it and defend it in colony sieges. Founding needs the leader
of a level 5 guild and the Cornerstone from the colony quest line. The colony
rules are in [[guide:instances|Instances, colonies and arenas]].

## Captains' fleets

A fleet is a named squadron inside a guild: a captain, a vice captain and members, with its own fund, glory and bulletin.
It is managed in the Fleet window.

<!-- gen:guilds-fleets -->
| Rule | Value |
|---|---|
| Founding fee (silver, becomes the fleet fund) | 100,000 |
| Members | 20 |
| Fleets per guild | 10 |
| Daily upkeep from the fleet fund | 10,000 at 20:00 |
| Unpaid days before the fleet disbands | 3 |
| Oslo Fleet Contention: winner's prize to the fleet fund | 1,000,000 |
<!-- /gen -->

- **Founding.** Any guild member can open a fleet by paying the fee, which becomes the fleet fund. A guild can have a
  limited number of fleets.
- **Members.** Captains apply while the fleet is recruiting. The captain or vice captain admits them, dismisses members
  and writes the bulletin; only the captain opens or closes recruiting, appoints the vice captain, hands the fleet over
  or disbands it. If the captain leaves, the vice captain (or the first member) takes over.
- **Upkeep.** Every evening the fleet fund pays its upkeep. A fleet that cannot pay for several days in a row disbands.
  The only income of a fleet fund is the founding fee and the prize of the Oslo Fleet Contention.
- **Oslo Fleet Contention.** The fleet's captain or vice captain registers it with the Fleet Contention Envoy in Oslo;
  the fleets then fight over 20 bases on the water off Oslo ([[scene:1001003|Oslo Offshore]]). A base counts as held
  when only one fleet has a ship near it, and each held base scores at every scoring tick: Devil bases 1 point, Hades
  bases 5. The points become Fleet Glory, and the winning fleet's fund receives the prize. The contention is fought on
  Sundays at 21:00 server time for 60 minutes and only starts when at least two fleets have registered; the time, the
  four Hades bases and the base layout are Reborn's own *(est.)*. See [[guide:events|Events]].

