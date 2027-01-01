---
id: pvp
title: Player versus player
category: Combat
order: 60
related: [guide:land-combat, guide:sea-combat, guide:reputation, guide:guilds, guide:instances]
summary: When and where you can fight other captains, what Pink and Red names mean, bounties, guards, prison, duels and the arenas.
---

# Player versus player

Reborn lets captains fight each other outside the cities, but every unprovoked attack leaves a mark. Attack an
innocent captain and your name turns Pink; kill one and it turns Red, city guards hunt you and the next city you enter
puts you in prison. Duels and the arenas give you fights without any of that.

## Where you can fight

- **Safe:** every city, dock or port, tavern, church, shipyard and prison scene, and the sea battlefield copies. Nobody
  can attack a player there (duels excepted).
- **Open:** suburbs, inland areas, the open sea, and most island and instance areas.
- **Newcomers** are protected: a captain whose skill levels add up to less than 20 can neither attack nor be attacked.
- Teammates cannot attack each other.

## Attacking a player

1. Turn your PK switch on by typing `/pk` in chat (type it again to turn it off). Type `/pvp` to see your status.
2. Click the player. Or choose him first, with a click or **Tab**, and then click the **Force Attack on Land** or **Force
   Attack at Sea** icon in the Command window (Ctrl+A): it strikes at once.

Fights use the normal [[guide:land-combat|land combat]] rules; only the reach is a little longer (3.5 m for a blow,
14 m for a shot). Kills of other players train your fighting skill too: the EXP grows with the victim's total skill level.

## Names and notoriety

Your **notoriety** decides the colour of your name.

| Name | Notoriety | How you get it |
|---|---|---|
| Blue | 0 | an honest captain |
| Pink | 1 | you attacked a Blue captain |
| Red | 2 or more | you killed a Blue captain; each further murder adds 1 |
| Wanted pirate | 3 or more | repeated murders |

Attacking or killing a Pink or Red captain adds nothing: they are fair game. Attacking a Blue captain whose reputation is
lower than yours also costs you 5 % of the difference.

<!-- gen:pvp-rules -->
| Rule | Value |
|---|---|
| Newcomer protection: no PvP either way below total skill level | 20 |
| Reach of a blow / a shot at a player | 3.5 m / 14 m |
| Attacking an innocent (blue) captain makes you | Pink (notoriety 1) |
| Killing an innocent captain makes you | Red (notoriety 2), +1 per further murder |
| Wanted as a pirate from notoriety | 3 |
| Notoriety fades by 1 every | 2 h online (not in prison) |
| Attacking a blue captain of lower reputation costs | 5% of the reputation gap |
| A player killed by a player loses | 3% of reputation, then 5% of the rest to the killer |
| Resipiscence turns a Pink name Blue after | 3 min standing still, unattacked |
| A Pink name is forgiven by a priest at once for | 1,000 silver |
| Prison terms count | online time only |
| Smallest reward you can put on a head | 1,000 silver |
| A duel lasts at most | 180 s |
| A duellist who runs further than this loses | 60 m |
<!-- /gen -->

### Clearing your name

- Notoriety fades by one point for every two hours you spend online (time in prison does not count).
- **Resipiscence** turns a **Pink** name Blue for free: click the Resipiscence icon in the Command window and keep still
  for three minutes. Moving, or being attacked (even by a monster), stops it and you have to start again. Only a Pink
  name can be repented; a Red one is paid for in prison or fades with time. Do it well away from any guard, also those
  at a suburb's gate: one who sees a Pink name takes you to prison.
- In a hurry, a priest forgives a Pink name at once for 1,000 silver: stand within a few metres of one (for example the
  [[npc:130|Priest]] in [[scene:1024006|Athens Church]] or the [[npc:20108|Priest]] in [[scene:1012001|Seville City]])
  and type `/confess`.

## When a captain dies to another

- The victim loses 3 % of his reputation; then 5 % of what is left passes to the killer.
- The victim drops one random item or material stack from his bag (never equipped gear or trade goods) to the killer.
- Killing a Blue captain also lowers the killer's standing with the victim's nation by the victim's noble rank.
- The victim cannot be revived on the spot; he must click **Teleport Back**.
- Killing a Blue captain raises the killer's notoriety as above.

## Bounties

Type `/bounty <name> <silver>` to put a price on a captain's head (at least 1,000 silver). The reward stands until he
dies, and whoever kills him collects it. Bounties also pay for sinking his ship at sea.

## City guards

Guards keep the cities and docks (at the posts the live server shows: by the gates, the bank, the harbour), and two
**Guards** stand beside every suburb gate of a walk-in city, with two **Soldiers** posted farther out. In every guarded
town two to four patrols, some of them in pairs, walk the streets, squares and quays, stopping now and then to look
about. To an honest
captain a guard is a townsman like any other: the talk cursor shows over him, and a click gets a word from him. They set
on any captain with notoriety (Pink or worse) and any captain whose standing with their nation is below zero: once one
sees you, his cursor turns to the attack one, he shoots, and he follows you until you leave his beat; then he walks back
to his post (a patrol to its round, which it walks on). Tortue's guards leave pirates alone.

<!-- gen:pvp-guards -->
| Guard | Value |
|---|---|
| Level | 80 |
| HP | 10,000 |
| Attack / defence | 1,000 / 1,250 |
| Hit / dodge rating | 400 / 60 |
| Spots wanted captains within | 16 m |
| Shoots from | 10 m |
| A pikeman (Korea) thrusts from | 2.5 m |
| Gives up a chase this far from his post | 30 m |
| Back after being killed | 300 s |
<!-- /gen -->

The guard numbers are server values *(est.)*. A guard's blow never kills you: the blow that would knock you out arrests
you instead. You lie there and a window tells you why and for how long; press "To the prison", or the guards take you after
60 seconds. Attacking a guard (Ctrl+click, the force attack, on an honest name) makes you Pink even if the blow misses, and
then he fights you. Guards give no EXP and no spoils.

![A guard at the Athens suburb gate](shot:pvp-suburb-guards.png)

## Prison

With any notoriety, the guards of a city or dock arrest you as soon as they see you; in a guarded town where no guard
stands, walking in gets you arrested at once (pirates are not arrested at [[scene:1521001|Tortue City]]). So does entering a city of a nation whose standing with you is below zero. You are taken
to [[scene:1024005|Athens Prison]] and the iron door stays locked until your term is served.

Nobody is arrested on the high seas, whatever your notoriety.
It waits for you ashore: the next guarded city or dock takes you in.
Sinking a nation's ship that attacked you first brings neither notoriety nor prison (see [[guide:sea-combat|Sea combat]]).

<!-- gen:pvp-prison -->
| Notoriety when arrested | Counted murders | Prison term |
|---|---|---|
| 1 | none (attack only) | 2 h |
| 2 | 1 | 2 h |
| 3 | 2 | 8 h |
| 4 | 3 | 8 h |
| 5 | 4 | 8 h |
| 6 | 5 | 8 h |
<!-- /gen -->

Term = 120 minutes x murders x murders, where murders = notoriety - 1 (at least 1), but never more than 8 hours.
**Only time you spend online counts:** log out and the term waits for you. On arrest your notoriety goes back to 0 and your PK switch is turned off; an arrest
for a nation's hostility resets that standing to 0 too. When you are released you are set down in
[[scene:1024001|Athens City]]. There is no way to break out: the first Chinese version of
2005 had rats whose teeth opened a way out, but the *(0.70)* game keeps only their names.

![Inside Athens Prison](shot:pvp-athens-prison.png)

## Duels

A duel is a fair fight with no notoriety, no loss and no prison.

- Type `/duel <name>` with the other captain within 30 m. He has 30 seconds to accept.
- Duels work anywhere on land except the prison and the sea battlefields, even inside cities.
- A duel lasts at most 180 seconds; time-out is a draw. Moving more than 60 m away loses the duel.
- The loser is left with 1 HP; nobody drops anything.

## Fights at sea

Ships fight players with the same PK switch and notoriety rules: broadsides, ramming and boarding are covered in
[[guide:sea-combat|Sea combat]]. Sinking a player's ship counts as a kill (notoriety, reputation, bounty). The sunk
ship keeps its cannons and its owner returns to his homeland port. The sea battlefields are safe from player attacks.

## Guild wars

A guild can declare war on another guild. While the war lasts its members may attack each other in open areas without
the PK switch and without gaining notoriety. Costs and rules are in [[guide:guilds|Guilds]].

## Arenas

Arena matches, cups and the Roman Arena are fought for points, silver and titles, with no notoriety and no losses. They
are described in [[guide:instances|Instances and arenas]].

## Tips

- Keep your PK switch off in the suburbs unless you mean to fight, so a stray click does not make you Pink.
- Repent a Pink name (Resipiscence, three minutes standing still somewhere quiet) before you sail home, or you will spend
  your first hours in port behind bars.
- Leave valuable materials in the bank before you cross open areas: a killer takes one stack from your bag.
