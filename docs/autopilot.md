# Autopilot: auto farm, sea auto battle, trade routes (OpenVCO feature)

The player's own autopilot. Not in the original game. The logic lives in `src/OpenVCO.Bots/Autopilot`, so it runs headless
in tests. The Unity client hosts it on the live connection (`Game/Captain.cs`) with two windows:

- **Autopilot** (`UI/Panels/AutopilotPanel.cs`, Ctrl+P): tabs Killing Monsters, Recovery, Pick Up (the pages of the
  0.70 auto play, see [autoplay-070.md](autoplay-070.md)) and Sea battle.
- **Trade routes** (`UI/Panels/TradeRoutesPanel.cs`, Ctrl+R): the route editor.

Settings, routes and the prices seen at markets are saved per character in `persistentDataPath/autopilot/<name>.json`
(`SettingsJson`). One mode runs at a time. Starting one stops the 0.70 auto play / auto path, Auto Navigate and the
automatic fire. A world click of the player's own **pauses** the farm, the harvest and the sea battle (a route keeps
going). Paused, a script keeps its mode, settings, spot, counts and progress and does not tick (`PlayerAutopilot.Pause`);
Play (`Resume`) re-plans from where the player stands (`IResumable`): the farm travels back to its spot (also from
another scene), the harvest walks back to its resource (storing a full bag or fetching a tool first), the planting plans
again, the route goes on at the same stop, the sea battle picks a new target. Time limits do not count the pause.

In the client the running script shows in a banner at the top centre with Pause / Play and a stop cross (green while it
runs, amber while paused: "Paused: Farm - <last status>"); the Scripts dropdown row of the script reads "(running)" or
"(paused)" and its click toggles. Auto Navigate and Find NPC use the same banner: their "stopped, can resume" state
(a hit, the player's own order, or Pause) is their paused state, and Play sails / walks on. All of these run on the
client; the server has no script state of its own (its auto-gather repeat at a resource is the 0.70 behaviour and ends
when the player moves, as in 0.70; the resumed harvest starts it again).

## Find NPC (`NpcFinder`, `NpcDirectory`)

- **Where the NPCs are.** The server sends the NPCs of the player's city group (city, port, suburbs, taverns, churches and
  other interiors) on each scene entry as the `Npc_Places` table (id 41: id, scene, x, z, name, options;
  `ClientSession.NpcPlaces`). The list and the walk use these, not the client's own data folder, which can be older
  than the server's (a regenerated content set moves NPCs and shifts their ids) and lacks the NPCs only the server makes
  (the Apothecary, event envoys). Without the table (an older server) the client's atlas is used.
- **Arrival.** In the NPC's scene the walk aims at the NPC as the server shows him once he is in sight and ends within
  `NpcFinder.TalkReach` (2.1 m), inside the 2.5 m within which the client opens an NPC menu (`NpcDialogPanel.InRange`).
  A route that ends short (an exit's clearance, a blocked cell) walks up to him again, to an open spot beside him when his
  own cell is blocked; after 4 tries it stops with "could not get within talking distance" instead of a silent "Talking".
- **Doors.** A door the server refuses ("The tavern is closed.", "You need the ...", "The guard asks ...") stops the walk
  at once with the server's line; a door that neither opens nor answers is given up after 4 tries (it waited 240 s).
  A door with a price (Goree, 100,000 silver) asks first: the walk stops at the question and never answers it.
  So does a task that takes 100,000 silver or more, when the walk ends at the person who waits for it.

## Land auto farm (`FarmBehaviour`, `FarmSettings`)

- **Targets.** One monster at a time, within the radius of the spot where farming started.
  - Level window: from the fighting level minus LevelsBelow (-1 = any) up to the fighting level plus LevelsAbove. The
    fighting level is the highest of SKILL_HAND / SWORD / FALCHION / AXE / SHOT.
  - Priority: nearest, lowest level, highest level or weakest (HP ratio).
  - Skipped: monsters another player stands next to (SkipTaken), and monsters with GroupSize-1 others within GroupRadius
    (AvoidGroups).
  - An attacker is always fought back (FightBack).
- **Fighting.** One click starts the server's auto-attack, the same as a player's click; it is repeated every 4 s. The
  weapon's strike stunts and Heal are used when SP allows (UseStunts).
- **Survival.**
  - Potions by the HP / SP supply rules.
  - Rest below RestBelow % until RestUntil %.
  - Run away below FleeBelow % HP, by default only when no HP potion is left (FleeWithPotions). The character runs 20 m
    away from the attacker. Once safe it rests; if it is cornered for 25 s it fights on.
- **Loot.** Goods lying within the radius are picked up. Treasure map pieces are taken even with "Leave heavy items" on or the load over the
  "Weight Warning Line".
- **Ends when:** knocked out (StopOnKnockOut), the scene changes, or the kill or minute limit is reached. A click of the
  player's own in the world pauses it (see above).

## Sea auto battle (`SeaBattleBehaviour`, `SeaBattleSettings`)

- **Strategies.**

  | Strategy | Stand-off distance | Behaviour |
  |---|---|---|
  | Broadside | 55 % of gun range | Circles across the line of sight. |
  | Kite | 85 % of gun range | Opens the distance when the enemy closes inside 55 %. |
  | Aggressive | 30 % of gun range | Rams with the US_BUMP stunt within 25 m (Ram). |
  | Defensive | — | Only answers ships that hit this ship. |

- **Steering** (2026-12-29). A ship turns only 5 to 10 degrees a second, so she takes the side the target is on already and leans
  her course towards or away from it to hold the distance. With the target on the quarter or astern she lets the way off and
  swings almost on the spot: circling at speed, a pirate who follows stays where no gun bears.
- **Range and arc.** Gun range and arc come from SeaEvent Arc. "out of range" notices shrink the range used; "firing arc"
  notices steer again at once.
- **Targets.** Within HuntRadius (0 = only attackers), up to LevelsAbove the own Sea Battle level. Priority: nearest,
  lowest, highest or most damaged. A ship that attacks is fought whatever its level, unless the avoid rule applies.
- **Survival.**
  - Repair / sailor items by the Hull / Sailors supply rules.
  - Break off below RetreatHull % hull or RetreatSailors % crew.
  - Sail away from ships more than AvoidAbove levels above the own Sea Battle level when they come within 160 m.
- **Pirates' demand.** Answered by policy with the chat command `/bribe pay|fight`, which also resolves the question box on
  the player's screen. The policies are Ask, Fight, Pay, and PayUpTo MaxBribe (fight above it).

## Trade routes (`TradeRouteBehaviour`, `TradeRoute`)

A route is a loop of stops (ports, id = scene / 1000). At each stop the captain does these in order:

1. Hands in quest goods (DeliverQuest).
2. Sells (Sell; 0 = all aboard; optional lowest price).
3. Takes quests (AcceptQuest).
4. Buys quest goods (BuyForQuest: the quest's count minus what was delivered and what is aboard, optionally at most N
   per visit).
5. Buys trade goods (Buy: until N are aboard, 0 = fill the hold; optional highest price; never below the silver
   reserve).
6. Restocks provisions below `ProvisionDays` game days at full sail (default 1: 48 meals a day, each one provision per
   10 sailors; a provision weighs 1, so more days leave less room for goods) at a Docker or another vendor selling them.
   The route counts supplies in **Ship → Article** (Ctrl+Z). Provisions have a dedicated ship inventory
   view (7), separate from the six trade goods slots. The crew eats them automatically at sea.
   Older stacks move aboard at login. Update the server and client together so both recognize this view.
7. Repairs the hull at the shipyard below RepairBelow %.

Then it travels to the next stop over the atlas route: it walks to the NPC, asks the docker to sail, sails and lands.

**Rounds.** A route runs for Rounds rounds (0 = until stopped), optionally until its quests are completed.

- **Goods only.** A round is over when the last stop is left. Goods bought there for the first stop stay aboard after the last round;
  let a route begin where it buys.
- **With quests.** While goods bought for one of its quests are aboard, the round goes on: it ends where they are handed in. After the
  last round the captain sails there and does nothing else on the way that the quest does not need (no new quest, no trade goods
  bought; supplies only for a voyage that follows). If the goods cannot be handed in on two more ways round, the route stops and says so.
- **Quests done.** When all quests of a route are completed, cannot be taken again now, and it has no goods to trade, it stops where it is.
  The same when their givers refuse them (level, too many quests): he asks once and says so.
- **Quests that can be repeated.** They are taken again while rounds are left, when the server offers them again (nearly all after 24
  hours); not after the last round.
- **Stop and Resume.** Resume keeps the rounds done. After a restart of the game a route is started at its first stop with its rounds
  at 0; goods still aboard are handed in there.

**At sea:**

- **Pirates' demand.** Answered by the route's bribe policy. With Ask, or with a refusal while auto battle is off, the route
  waits for the player.
- **Fights.** With AutoBattle, fights are left to the sea battle settings in escort mode: the captain fights what
  threatens the ship and travels on when the sea is clear. Against a much stronger ship, or with the hull or crew too low,
  the escort does not run on its own: the voyage is the escape, and the route ignores those ships for 60 s. Without
  AutoBattle the route waits for the player.

**Prices.** Buy prices are taken from the trade-goods shelf and sale prices from the cargo, whenever a market shelf is
open: on the route's visits and on the player's own. The `PriceBook` stores them, and the editor shows them with the
margin to the next stop.

### Carrying quests (server, `EconomyRules.PartialQuestDelivery`, default on)

Merchant quests ask for up to 500 crates of trade goods, more than a hold carries.

- **Which quests.** A Bring quest for trade goods: no Requires list, Count > 1, and an item whose ItemType is goods.
- **Handing in.** Each talk to the quest's NPC hands in what is aboard and adds it to `QuestProgress.Delivered`. The
  journal shows the delivered count, and the quest completes when the total is reached; only what is still owed is
  taken.
- **Other quests.** Bring quests for items in the bag work as before.
- **Planning.** The route editor's "+ Quest" adds three orders: take the quest at the giver's stop, hand it in at the
  NPC's stop, and buy its goods at a stop that sells them. The rest of the hold can carry other goods for profit on the
  same voyage.

## Tests

`tests/OpenVCO.Integration.Tests/AutopilotTests.cs`:

- JSON round trip.
- Carrying-quest delivery over two trips.
- Farm: kills and potions.
- Sea battle: refuses the bribe and fires broadsides.
- A two-port quest route over two rounds.
- An Athens to Istanbul trade route.

`tests/OpenVCO.Integration.Tests/AutoPlay070Tests.cs`: the 0.70 auto play options (see
[autoplay-070.md](autoplay-070.md)).
