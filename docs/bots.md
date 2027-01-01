# Playerbots (OpenVCO.Bots)

Playerbots are headless game clients (`OpenVCO.Client`) driven by a brain. They log in like a player, see only what a
player's client sees, and act only through the protocol, so everything they do exercises the real server code. This page
covers the architecture, the built-in behaviours and personas, how to host bots, how to write a new behaviour, and what is
still missing. For the two bot systems side by side (server-side BotDirector versus these) see
[hosting-and-bots.md](hosting-and-bots.md).

## Architecture

```
BotRunner ── one async loop per bot: Pump() → brain.Tick(context) → context.FlushChat(), every 100 ms
  BotContext ── per bot
    Client      GameClient (actions: MoveTo, Interact, Attack, ChooseOption, Command, Say, Whisper ...)
    See         BotPerception: body, surroundings, inventory, skills, whispers, questions, notices (Perception/)
    Nav         Navigator: A* over the scene's NavGrid, cross-scene travel over the WorldAtlas (Navigation/)
    Atlas       WorldAtlas: exits, NPC services, shops, monsters, sea NPCs, gathering districts (Knowledge/)
    Stats       BotStats: counters for hosts and tests (kills, trade loops, voyages, crafted, whispers ...)
    Orders      standing orders from players (follow, assist, hold)
    Memory      free blackboard
  brain: PersonaBrain → UtilityBrain (Behaviours/)
    reflexes (every tick): SocialReflex
    behaviours (scored, one runs): Follow, Defend, Duel, Evade, Rest, Grind, Quest, Trade, Craft, Gather, SellLoot, Repair, Pirate,
                                   Socialize, VisitInterior, Wander
```

All code is `netstandard2.1` / C# 9 without UnityEngine (Bots references Client, Protocol and Formats), so the same
bots can run in a tool, a test, the server process or a Unity scene.

### Perception (`Perception/BotPerception.cs`)

Built from the client's `WorldState` and its event stream; brains never parse packets.

| Area | What it offers |
|---|---|
| Body | `Hp`, `MaxHp`, `HpRatio` (ship hull ratio at sea), `Money`, `TotalLevel`, `AtSea`, `OnLand`, `Position`, `IsMoving` |
| Place | `SceneId`, `SceneKind` (city, dock, offshore, suburb, ocean ...), atlas names |
| Others | `Monsters`, `Npcs`, `Players`, `SeaNpcs`, `DistanceTo`, `NpcOffering("Sail")`, `NpcSelling(view)`, `Attacker`, `UnderAttack` |
| Inventory | `Bag`, `GearBag`, `Worn`, `Cargo`, `CountOf(item)`, `BagFree`, open shop shelves (`ItemSlot` with `Cost` and `ShowPrice`) |
| Skills | `Skills()` from the Skill table, `SkillLevel(key)`, `ExperienceScore()` (a number that only grows with progress) |
| Events | `Heard` (whispers = private-channel chat, lines said nearby), `Question` (team invitations: `ShowQBox`/`ShowRequest`), `TradeRequestFrom`, kills and looted gold, knock-outs, level-ups, equipment wear, crafting results (`MakingItemOK/Failed`, `MIRes`), shop answers (`BuyInfo`, `GoodsInfo`), tutor lesson prices (`laSkill`), sea-battle notices, damage taken (`3DA` floating text on self) |

Two server facts the perception encodes: a whisper reaches the receiver as `c 5 <sender> <title> <text>` (private
channel) while the sender gets `c 0 <receiver> <text>` as an echo; and a player's chat lines are cut at 64 characters
(a bot's at 240, `BotContext.WholeLineLength`: a line must stay whole to be found in the language tables) with a
minimum interval per channel (whisper 1 s, say 2 s). `BotContext.Whisper`/`Say` therefore queue, wrap and pace lines.

### Navigation (`Navigation/`)

* **NavGrid** (now in `OpenVCO.Formats.Navigation`, shared with the server): walkability of a scene on a 1-unit grid
  (coarser on scenes wider than 1024 units: 3.35 on the open ocean), rasterised from the scene's `walk_patch` GM (faces steeper
  than ~63° dropped), cached once per scene for all bots and the server (`NavGridCache`). In sea scenes the walk patch is
  the water itself; minus the cells under visible land above the waterline it is the sea mask (`SceneNavigation.ForMovement`). A* (8-neighbour, no corner cutting) and
  line-of-sight smoothing turn it into waypoints. Scenes without a walk patch fall back to `resource/PATH/<scene>.path`
  framed by `ini/window/map/<scene>.ini [Path]`. Intersecting both is optional: in Athens Port the PATH grid walls the
  docker off from the rest of the quay along straight bands that cross open walk patch, so it is off by default.
* **Navigator**: follows the waypoints, re-issues moves the server dropped (it compares the server's echo of our own
  destination), re-plans when stuck, and falls back to a straight line. At sea it plans on the sea mask, the grid the server
  validates ship moves against, so voyages go around islands and capes; a goal on land (port marks sit on the coast)
  becomes the nearest water, where the server stops the ship and still fires the link (see hosting-and-bots.md "Land
  collision").
  `TravelTo(scene, x, z)` walks the atlas route: walk-in exits (step out first when spawned inside one, then walk into
  its radius), sail links (walk to a docker, open the dialogue, pick its Sail option), sea links (sail into the radius)
  and landing (offshore scenes without a "go ashore" exit land with `/land`, the server's sail-back rule).

### World knowledge (`Knowledge/WorldAtlas.cs`)

What a seasoned player knows from the minimap and the wiki: scene exits and sail links, which service NPC stands where and
what it sells, monsters by scene and level, sea NPCs, gathering districts. It is loaded from the emulator's
`data/game` folder with the server's merge rules (hand-made files win over `data/game/generated`) using a small JSON
reader (`Util/MiniJson.cs`; netstandard2.1 has no System.Text.Json). NPC object ids equal the data ids, so a visible NPC
is matched to its services directly. `Route(from, to, allowSea)` is a breadth-first search over links.

### Decisions (`Behaviours/UtilityBrain.cs`)

Utility AI. Every second each behaviour scores how much it wants to run (0..1); the score is multiplied by the persona
weight; the best one runs until it reports Done/Failed or another beats it by the hysteresis (0.15). Finished behaviours
cool down (3 s after Done, 20 s after Failed, doubling for each failure in a row up to 16x, so a behaviour that cannot work yet
stops retrying every 20 s). `Failures` counts failed endings per behaviour (diagnostics). Reflexes run every tick before the behaviour. `TimeIn` and `History`
record what the bot did; `Stats.Behaviour` is the current one.

## Behaviours

| Behaviour | Wants to run when | Does |
|---|---|---|
| Follow | a player whispered "follow"/"come"/"assist" | Keeps 2 units behind the player, hits monsters attacking it; when the player vanishes next to an exit it takes that exit and looks for him in the next scene; stops when told or the player is out of sight 15 s |
| Defend | a monster hit the bot (not the one it is grinding) | Fights back; below 25% HP runs 18 units away |
| Rest | HP < 50% and safe | Stands still until 95% (server regeneration) |
| Grind | on land, HP ≥ 50%, a monster of level ≤ total level / 6 (from weapon skill 30 at least the weapon - 8, so that a specialist gets full experience: systems-070.md "Hunting far below one's level") is in sight or in a scene of this port | Picks the nearest that still pays half of its experience, else the nearest, walks into reach, attacks every 0.9 s (the server paces swings), 4 kills per session; travels to a hunting ground otherwise. Gold is looted on kill |
| SellLoot | 2+ stacks the bot picked up or made (never its starting kit, reserved materials or tools) | Walks to a shop of this port, opens it, sells what the shop prices (ShowPrice) |
| Repair | the server warned that equipment is worn, or refused to sail because the ship is a wreck | Opens a merchant's shop and repairs each worn slot (`Repair 0 4 <slot>`); for a wreck goes to a shipyard, picks "Repair hull and sail" and sends `RepairShip` (the navigator gives up a sail-off after the wreck notice or 3 refusals instead of asking the docker again) |
| Trade | money ≥ 150 (or cargo aboard) | Plans: this port's trader → nearest other port (world-map distance) whose trader does not stock the goods. Travels to the trader, clicks the goods (`Select` → `BuyInfo` tells how many fit the hold and purse), buys only goods its trading skill allows (`GoodsInfo`), walks to the docker, sails off, sails across the high seas, lands, sells the cargo at the destination trader |
| Craft | money ≥ 40 | Reads the MakingItem table, asks the materials of a few recipes per craft (`QMI` → `MIRes`), picks one whose materials a shop of this port sells, learns the craft at a skill tutor if needed, buys the materials, makes the item (`MakingItem`, retries after a failed attempt), sells the products |
| Gather | bag has room | Works a gathering district of this port: learns the gathering skill at the tutor when it can afford the lesson (prices from `laSkill`), buys the tool, walks into the district and gathers (`Gather`) 8 times; without a usable district it searches the suburb ground (`Search`) |
| Rebuild | on land in a port with a shipyard, silver ≥ 500, at most every 30 min | Picks "Rebuild my ship" at the shipwright, the offer of its class (`BotProfession.ShipClass`, by profession, "Weapons and professions"; the population passes its own choice in Memory `Ship.Class`), `QueryRebuildShip 0 <n>` and reads the `RebuildShipNeed` lines. All met: `RebuildShip 0 <n>`. Only materials missing and the silver covers them and the fee: buys level 1 timber and pig iron from the supply list (one per option click), then asks again (no rebuild asks for a mast or helm: FleetRules.RebuildShipParts 0). Before leaving, a mast or helm of the ship's level from the bag is fitted (Data/ShipParts.cs). Timber and metal it cannot buy (no yard sells them, or the silver does not cover them) are noted as its own work (Memory `Ship.Needs`): Gather learns and works Mining / Lumber, Craft smelts and saws them and keeps the product (BotShipMaterialsTests). Anything else (Voyage, the class's ship attribute, another port's yard) waits for the next look. A look under way keeps its score, so other wants do not cut off the walk to the shipwright |
| Pirate | the atlas knows sea NPCs | Sails to their offshore scene, closes to cannon range, sails across the line of sight so the target is abeam, fires broadsides by clicking it when it is inside the arc (range shrinks on "out of range"); goes home to the shipyard ("Repair hull and sail") below 35% hull |
| Socialize | players nearby not yet greeted, or 25 s since the last line | Walks up to a player, greets by name, small talk about the place/the city's weather (docs/city-weather.md)/its own doings, sometimes invites the player to a team |
| Quest | a quest of the server's quest book (atlas: data/game quests.json + generated) is open at an NPC of this port, or one is in the journal | Talk, Deliver, Visit and land Kill quests: walks to the giver, picks Quests and the quest's line, does the objective (talks to the target / enters the scene / hunts monsters of that name, counted from "You defeated the X"), hands it in; reads progress from the Task_Accepted/Task_Completed tables, so it resumes quests of earlier sessions; gives up (15 min) on quests it cannot finish |
| Duel | a duel it accepted began ("The duel between A and B begins!") | Walks up to the opponent and swings until the server announces the end (nobody dies) |
| Evade | a player attacked it outside a duel ("X attacks you!") in a PK scene | Does not fight back (no PK switch, no notoriety): runs to the nearest city or dock, where PK is forbidden |
| VisitInterior | every few minutes, if the scene has a tavern/church/yard door | Walks in, looks around for 20 s, walks back out |
| WaitForPlayer | a player spoke to it from close by, asked for a trade, a duel or a team, or said "stop" | Leaves its errand and has time for him: 8 s after a word, 20 s after an invitation, a challenge or "stop", 30 s for a trade. For a trade it comes up to 6 m, for a duel to 15 m, and stands; it stays as long as the trade window is open. Then the errand goes on, also when nobody came. A blow, a duel, an arena match, a team or "follow" comes first; one that sits or stands about anyway stays as it is |
| Wander | always a little | Strolls to walkable points nearby |
| Loiter | between activities in a city, dock or suburb, when the persona's idle budget says so (below) | Stands AFK facing a shop, the sea or the street, sits down (AskSit) on a bench, step or ledge, browses the merchants, or gathers with 2-4 bots to trade emotes |

### Player-facing hooks (`SocialReflex`, on every bot)

Whisper a bot:

| Whisper | Bot |
|---|---|
| `help` | lists the commands |
| `follow` / `come` | follows you / walks to you, then follows |
| `stop` / `stay` / `wait` | stops following and stays put for 20 s |
| `party` / `invite` / `join` / `team` | sends you a team invitation (`TeamInvite`) |
| `leave` | leaves its team (`FallOut`) |
| `trade` | opens a trade with you if you are near (`Exchange`), then confirms; it takes what you offer. A trade you open yourself (Exchange on the bot) is accepted too; the bot follows the trade state (ticks Confirm again whenever you change the offer, OK once both have ticked) with no time limit (an untouched trade is cancelled after 5 minutes) |
| `duel` / `fight` / `pvp` | challenges you to a duel (`Duel <you>`: accept the box) if the persona accepts duels and it is on land |
| `assist` | follows you for 2 minutes and fights whatever attacks |
| `status` / `where` | total skill level, money, kills, trade runs, current activity / scene and position |
| anything else | a contextual reply (greetings, how-are-you, where, money, thanks, bye, questions) |

Bots accept duel challenges (persona `AcceptDuels`, on land, HP above 60 %) and decline otherwise. Bots also answer lines said near them that contain their name (and greetings, by the persona's chattiness), accept team
invitations (`Team 1`) and trade requests when the persona allows, and react to monsters attacking them (Defend).

### Farming apart (2027-01-01)

Farming bots all took the nearest monster and walked to the same point of it, so they went about in a knot. `HuntBoard` notes which
monster, tree or plant each bot goes for. `GrindBehaviour` picks at random among the good monsters near by, near ones likelier; one that
somebody fights or walks to counts only when no free one is within 60 m more of way, and after some seconds of waiting. Each bot farms round its own spot and takes a new one
after two and a half to five minutes. `Fighting.Engage` takes an open side of the target, for companions too; `KeepApartReflex` has a
resting bot step out of another. Ore heaps, trees, wild plants and fishing waters are shared out the same way. Quest targets and the
captain's target are chosen as before, and the player's own autopilot (`BotContext.KeepsApart` false) keeps to the nearest.
`BotsApartTests` measures both ways.

## Personas (`Personas/Persona.cs`)

A persona is a character name plus behaviour weights and social traits. Built in (`PersonaCatalog`):

| Key | Main weights |
|---|---|
| grinder | Grind 1, SellLoot 0.9, Repair 1, Wander 0.4 |
| trader | Trade 1, Repair 0.6, SellLoot 0.6 |
| crafter | Craft 1, Gather 0.6, Trade 0.3, Grind 0.3, SellLoot 0.8 |
| gatherer | Gather 1, Craft 0.5, Grind 0.4, Trade 0.3, SellLoot 0.8 |
| socialite | Socialize 1, Wander 0.6, Grind 0.3 (chattiness 0.9) |
| pirate | Pirate 1, Repair 0.5; with `PlayerBots.AttackPlayers` it also attacks player ships (turns PK on; spares a ship for 2 minutes when the server refuses the attack) |
| adventurer | Quest 1.2, Grind 0.7, Trade 0.5, Interior 0.5, Pirate 0.4, Socialize 0.4, Craft 0.3, Gather 0.3 |

Grinder Quest 0.4, socialite Quest 0.3 and Interior 1, trader Interior 0.3. Every persona also has Follow, Defend, Duel, Evade and Rest.
Persona traits: `Idleness` (share of online time idle in town, see "Idle time and manners"), `AcceptDuels` (default on) and `AttacksPlayers` (off; the host turns it on for pirates with
`PlayerBots.AttackPlayers`). `PersonaCatalog.ForIndex(i, keys)` assigns personas in turn with names
from `PersonaCatalog.Names` (Marco, Helena, Diego, Ines, ...). `PersonaBrain.Create(persona)` builds the brain.

**Persistent characters.** Accounts are `<Bots.AccountPrefix><NN>` (`ovbot01`, `ovbot02`, ...). With
`Bots.AutoProvision` the server creates the character on the first login, named from `Bots.CharacterNames[account]`
(the playerbot host fills it with the persona names) or after the account. Characters are saved like any player's, so
skills, money, cargo and learned crafts carry over between runs: bots level over time.

## Hosting

### In the server process (offline play)

`VoyageCentury.Server` hosts a BotRunner in-process (`PlayerBotHost`); its clients connect to the server's own list
port over loopback. The spawned exe that Unity starts therefore brings its own bots.

    VoyageCentury.Server.exe --client-path <install> --playerbots 4 --personas socialite,grinder,trader,pirate
    VoyageCentury.Server.exe --no-playerbots            (none)
    VoyageCentury.Server.exe --bots 3                   (the old BotDirector, independent of playerbots)

Config (`config/emulator.json`):

```json
"Bots":       { "Enabled": false, "Count": 3, "AutoProvision": true, "AccountPrefix": "ovbot", "CharacterNames": {} },
"PlayerBots": { "Count": 4, "Personas": [ "socialite", "grinder", "trader", "pirate", "adventurer", "gatherer", "crafter" ],
                "FirstIndex": 1, "Navigation": true, "StaggerMilliseconds": 400, "Verbose": false, "AttackPlayers": false }
```

`PlayerBots.Count` 0 disables them; `Personas` are used in turn; `Navigation` uses the client install's walk patches
(otherwise straight lines); `Verbose` logs the bots' decisions at Info (otherwise Debug). The console command
`playerbots` prints each bot's persona, status, scene, behaviour and progress counters; `missing` lists what the server did not
handle plus the bots' diagnostics (client-side problems with server messages, failed behaviour endings). `Bots.Enabled` still starts the
BotDirector (default off now that playerbots populate the world). BotDirector bots answer only human players' lines
(`BotDirector.Echoable`: never a bot session - BotDirector or a `Bots.AccountPrefix` account - never an echo, at most once
per speaker every 30 s); they used to answer each other and the playerbots ("Hello there! You said: ..." loops).

### Anywhere else

```csharp
WorldAtlas atlas = WorldAtlas.Load(@"...\vco-server-emulator\data\game");
var runner = new BotRunner(new BotRunnerOptions
{
    ListPort = 3000, AccountPrefix = "ovbot", ClientPath = clientInstall, Atlas = atlas,
}, i => PersonaBrain.Create(PersonaCatalog.ForIndex(i)));
runner.Log += Console.WriteLine;
await runner.RunAsync(count: 4, cancellationToken);
// runner.Bots[i].Stats, .Context.See, .Context.Nav, ((PersonaBrain)runner.Bots[i].Brain).Brain.TimeIn
```

Without `Atlas` the bots only know their current scene (no travel, no trade routes); without `ClientPath` they walk in
straight lines. A plain `IBotBrain` such as `WanderBrain` still works as before.

## Writing a behaviour

```csharp
public sealed class FishBehaviour : Behaviour        // Name = "Fish" (class name minus "Behaviour")
{
    public override double Score(BotContext c) => c.See.OnLand && c.See.BagFree > 0 ? 0.4 : 0;

    public override void Start(BotContext c) { /* pick a spot */ }

    public override BehaviourResult Tick(BotContext c)
    {
        c.Nav.TravelTo(1024999, 120f, -40f);          // cross-scene travel; Update() advances it
        if (c.Nav.Update() == NavStatus.Moving || c.Nav.TravelStatus == NavStatus.Moving) return BehaviourResult.Running;
        if (c.Nav.TravelStatus == NavStatus.Failed) return BehaviourResult.Failed;
        c.Client.Command("Gather");
        return BehaviourResult.Done;
    }

    public override void Stop(BotContext c) => c.Nav.Stop();
}

var brain = PersonaBrain.Create(persona);             // or new UtilityBrain().Add(new FishBehaviour(), 0.8) ...
brain.Brain.Add(new FishBehaviour(), 0.8);
```

Guidelines:

* Read the world only through `c.See` / `c.World` and act only through `c.Client`, `c.Nav`, `c.Say`, `c.Whisper`.
* Ticks are short and non-blocking: keep a small state machine in fields and return Running.
* For NPC errands derive from `ErrandBehaviour`: `BeginErrand(atlasNpc)` then `Errand(c, visit => option, ready)`
  travels, walks up, opens the dialogue, picks the option and waits for `ready` (e.g. the shop shelf is open).
  `Shopping.Buy/Sell/Find` work on the open shop.
* Return Done when a unit of work is finished so the brain can reconsider (rest, sell, repair).
* Count progress in `c.Stats` (or a field) so hosts and tests can see it.
* A score of 0.85+ means "I'm in the middle of something" (a voyage); 0.5-0.7 is normal work; below 0.2 is filler.

## Tests

`tests/OpenVCO.Integration.Tests/PlayerBotTests.cs` (embedded server, needs the client install):

* atlas route Athens City → Istanbul Port uses a sail link and the high seas, and none exists on foot;
* the Athens Port grid comes from the walk patch, has blocked cells and walkable waypoints with line of sight;
* five persona bots run together for up to 190 s and must make progress: the grinder kills, gains experience and loots
  gold; the trader buys goods and sails to another port (or completes a buy-and-sell loop); the crafter (a character that
  learned Foundry) crafts an item; the pirate sails out and fires broadsides; the gatherer learns a gathering skill with its
  savings and works a district (searches when the content has no districts). Typical run: all criteria met in about two
  minutes (grinder ~18 kills, trader one Athens → Istanbul loop, pirate ~50 broadsides with hits);
* a socialite answers whispers, lists commands, challenges the player to a duel (the player declines), invites the player
  into a team (the player accepts), follows the player and stops;
* `BotQuestPvpTests`: an adventurer takes and completes a quest; a bot follows a player through an exit into the city,
  accepts a duel and fights it; a pirate never attacks a player ship without `AttacksPlayers` and does attack with it
  (both captains above the protection level, offshore where PK is open);
* the server exe started with `--playerbots 2 --personas socialite,grinder` hosts Marco and Helena (seen in `/who`)
  and saves their characters.

## Diagnostics run (2026-12-04)

Headless server, 7 playerbots (grinder, trader, crafter, gatherer, socialite, pirate, adventurer), fresh characters,
10 minutes, then the console `missing` command (server-unhandled commands/messages) and the bot log:

| | Before this pass | After |
|---|---|---|
| Unhandled client commands/messages (server) | 0 | 0 |
| Client-side problems with server messages | not reported | 0 |
| Failed behaviour endings | Craft 31, Trade 10, SellLoot 3 (+1 travel give-up) | Gather 10, Craft 9, Quest 4 (backed off) |
| Gather/Search attempts that could never yield (no gathering skill, searching bare ground) | 87, 0 items | 0 |
| Behaviour exceptions | 0 | 4 x "Quest threw: no errand" (resumed quest after an interruption) - fixed after the run |
| Quests completed by bots | 0 | 4 (the adventurer: Docker task 44, novice line 1000-1002) |

Fresh bots cannot gather or craft until they afford a lesson (1,000 silver for every skill since 2026-12-17: BBO live
tutor fee + user decision, docs/research/bbo-wiki-crossref-skills.md); that is server economy, not a protocol error.

## Known gaps

* Bots never fight back against players outside duels (they evade); only pirates with AttackPlayers start PvP, at sea.
* Crafting needs a learned craft, and the tutor teaches a craft only after its gathering skill reached a level, which in
  turn costs a lesson (1,000 silver, as every lesson). A fresh crafter therefore earns money first (trade, grind)
  and gathers before it can craft; the test uses a character that already learned Foundry.
* Gathering uses the server's `Gather` command and generated districts; it depends on the server content for yields.
* The trader's profit depends on the server's market prices; a loop can lose a little money.
* The pirate judges its heading from its own course (the client receives no heading for itself mid-turn), so some
  broadsides are refused as outside the arc; it re-steers.
* Cross-scene follow (whisper "follow") guesses the exit from where the player was last seen; a player who teleports (/go) is
  lost. Party members of the population host follow by the scene the server reports (see "Party bots").
* Quest bots do Talk, Deliver, Visit and land Kill quests; Bring, Earn, Skill, Rank, sea and event quests are skipped (the
  abstract tier does them all: "Activity coverage").
* Instances are reachable through the atlas but no behaviour visits them; full bots use the land Explore only to dig a map
  (`TreasureHuntBehaviour`), the sea Explore is abstract-tier only.

## Stalls and arena matches (2026-12-05)
- `StallBehaviour` (persona weight `Stall`: trader 0.75, gatherer 0.5): about a minute after entering the world and then
  every 15 minutes, in a city or on a dock, the bot puts up to two bag articles on sale ("StallSell 2 slot amount price", 20 %
  over the shop price), opens its stall ("StartStall 0 <name>'s wares") and stays for 6 minutes, then closes it. The 0.70
  booth finder therefore has stalls to find in an offline world.
- `ArenaFightBehaviour`: fights an arena match (see pvp.md "Player auto-attack").
- Navigator: a goal on a bounded walk grid that no path reaches fails at once ("not on open ground of this scene") instead of
  sending moves the server refuses; a dropped final leg within 4 m of the goal counts as arrived (an NPC or a stall on a
  blocked cell); a walk-in exit that did not fire after the bot stood in it is used like a click (Interact on the link id).
  The server answers an unreachable move with "You cannot get there from here" at most once in 3 s.

## Population: a living world in two tiers (2026-12-05)

The playerbots above are expensive (a client, a brain and a loopback connection each). The **population** gives the
world hundreds of persistent characters that progress like players, at a cost that does not depend on how many there are,
by running most of them as statistics and only the ones a player can see as real clients.

```
BotPopulation (VoyageCentury.Core/Population, one per server; EmbeddedServer starts it when Population.Enabled)
  PopulationStore ── population.json (next to guilds.json): per bot persona, chronotype, presence, running activity, counters
  CharacterRecord ── accounts.json, account "<Bots.AccountPrefix>popNNN": levels, skills, money, bag, gear, fleet, quests,
                     guild, mail, location. The same record a player has; the population owns no parallel character model.
  ABSTRACT tier ──── ActivitySimulator: 1 s tick (Population.TickMilliseconds), timeline of activities per online bot
  FULL tier ──────── FullBotHost: BotRunner.StartBot -> GameClient (loopback) + PersonaBrain, one per promoted bot
  LOD controller ─── promotes / demotes every tick (rules below), hooks: ClientSession.EnterWorldSocial (handover),
                     TeamDirectory.Invite (invite an abstract bot), /who (online abstract names)
  TickHealth ─────── abstract tick cost and world-lock wait (100 ms probe), console "population", soak test
```

### Real characters

A population bot is an account with a saved character like any player's. That is what makes it appear everywhere:

* `/who` lists sessions and then the online abstract bots (12 names per line);
* the arena ranking (`ArenaDirectory.Ranking`) reads every character, so bots with arena points rank;
* auction lots carry the bot's name as seller, a real buyer pays into the bot's bank (`Systems070Directory.PaySeller`),
  unsold lots come back to the bot by parcel; the bot banks and collects them on its next errand;
* guilds: bots found guilds (paying the fee) and join bot guilds, apply to open player guilds (a leader accepts them as any
  applicant), and donate to the guild fund (`GuildDirectory.Found`, `AddFund`); in a captain's team they sign for a new guild (`GuildDirectory.MaySign`): those without a guild join it, those of a bots' guild are witnesses;
* mail: letters to a bot land in its record; on its next errand the bot reads them and writes back.

### Abstract simulation (`ActivitySimulator`)

Each online abstract bot runs one activity at a time; outcomes accrue over time (so a promotion mid-activity hands over a
pro-rated result) and discrete results land at checkpoints. Everything is computed from the rules and tables the server
itself plays by:

| Activity | Where | Outcome (per the server's rules) |
|---|---|---|
| Grind | a land scene with monsters the bot dares (level <= total level / 6 or weapon skill - 8, as full grinders) | kill time = monster HP / (hit chance x CombatRules.Raw(BaseAttack + skill + worn AddAT, DF) / weapon swing) + 8 s overhead (Q3 kills an hour, docs/content-sources.md "Gaps 3 import"); per kill 2 x the monster's kill EXP (per hit + kill; HP x (level+1) x CombatExperiencePerDamage without one) to the fighting skill (160 % to bare hands), Gold..GoldMax silver, the monster's loot table; damage taken from its attack, knock-out when a fight goes wrong (3 % reputation, rest) |
| Quest | the giver's spot | the quest's silver, experience (quest.Skill, PROFESSION = highest skill), SkillRewards, reputation, amity, items; prerequisites, MinSkills, level window, cooldowns respected; Kill quests only for land monsters in reach, Bring quests only with the items (or shop-sold ones, paid for); rewards above 20,000 x level skipped (0.70 chains whose conditions the data does not hold) |
| Gather | a gathering node of a learned skill (tool owned) | attempts every max(cooldown, SP cost / SP regeneration) + 4 s; TryGatherAt's chance and WorkExperienceAt |
| Craft | a city | a recipe the bag holds materials for, success SuccessPercent + 5 %/level, failures use half the materials (MakingItem) |
| Trade run | buy at the port's trader, voyage on the world map, sell at the other port | the market model's buy and sell prices (MarketPort, premium by distance, saturation): bots move World.Market like players do; sailing time 150 s + distance / ShipSpeed x 1.6; Voyage experience every VoyageExperienceSeconds, Eloquence = profit x EloquenceExperiencePerProfit; pirates take a quarter of the cargo now and then |
| Sea hunt | the world map off the bot's port | a sunk ship every 4 min: hull x SeaBattleExperiencePerDamage, salvage silver; a small chance of being sunk |
| Auction | a city | up to 3 bag stacks listed for 24 h, asking 110-150 % of its price or 5 % under the cheapest lot when lower, never under 90 % of its price; lots listed during a head start or catch-up are dated on the simulated timeline (expire 24 h after that) |
| Arena | a city | a match against the field by total level: ArenaPoints, wins, losses |
| Event | an NPC of a running world event | event experience (Population.WorldEvents) |
| Errand | a city (Skill Tutor) | bank and parcels in; (0.70) the profession drawn for the bot at total level 30 (below, "Weapons and professions"); the persona's next lesson (tutor prices and prerequisites), phase-two promotion at 31, stunts of the weapon (StuntPrice, stunt points), a better shop weapon (AddAT, NeedSkillLevel), the ship (below), nobility (reputation, amity, fee), guild, mail |
| Ship | the errand's city, else a voyage to a rebuild port | the players' rules (ShipRebuildRules, as ClientSession.RebuildShip): a shipyard sells only FleetRules.SoldTiers (the beginner ship), so the flagship is rebuilt level by level into the next ship of the bot's class (BotProfession.ShipClass; before by persona). The step's silver, timber, metal, Voyage and the class's second skill, and the ship attribute of the class (Structure from a share of Eloquence experience, Maneuverability from sailing, Military Equipment from Sea Battle experience, capped per level) at the step's level. While it qualifies, the fee and the materials to buy are set aside from gear money and the materials are kept (never sold); crafters make, and gatherers gather the raw stuff of, what is missing first. Materials: shop price (supply list, NPC shelves), else other sellers' auction lots; quiet head starts (ephemeral bots) buy the rest at 130 % of the base price. Ready in a port whose yard cannot do the level: a voyage to the nearest that can, and the rebuild there. What is bought at the yard goes straight into the ship, so a full bag does not stop the rebuild |
| Idle | a city | idle spells (below, "Idle time and manners"): HP back at the regeneration rate; nothing else |
| Rest, Settle, Offline | a city / where it stands | HP back at the regeneration rate; nothing else |

The choice follows the persona's behaviour weights (the same `Persona` the full brain plays), the bot's wallet and level
(rest under half HP, errands when something is affordable). Persona plans: grinders learn Medicine, traders
shipbuilding, gatherers and crafters a gathering skill and the craft it feeds (mining -> foundry, planting -> sewing or
alchemy, lumber -> shipbuilding).

**Weapons and professions** (`BotProfession`, `BotPlan`; owner decisions 2026-12-24 and 2026-12-26; Reborn's own, not 0.70).
A new bot draws its profession and its weapon once, from its seed; it holds the weapon from the start and takes the profession
at total level 30 (one in twenty at 60, one in fifty never).

| Persona | Professions |
|---|---|
| Grinder | Imperial Guardian 60 %, Royal Military Officer 40 % |
| Trader | Armed Businessman 70 %, Royal Military Officer 20 %, Treasure Hunter 10 % |
| Gatherer, Crafter | Imperial Guardian 40 %, Caribbean Pirate 35 %, Armed Businessman 25 % |
| Adventurer | Treasure Hunter 45 %, Caribbean Pirate 35 %, Imperial Guardian 20 % |
| Socialite | Imperial Guardian 55 %, Royal Military Officer 35 %, Armed Businessman 10 % |
| Pirate | Caribbean Pirate |

The profession decides what the bot trains, what its profession points go to and which class of ship it rebuilds towards:

| Profession | Weapon | Other lessons | Land points | Sea points | Ship |
|---|---|---|---|---|---|
| Royal Military Officer | sword | Medicine | sword, Focus | cannon | battle ship |
| Imperial Guardian | falchion, axe or sword | Medicine | weapon, Pray, Haleness | hull and crew | adventure ship |
| Caribbean Pirate | falchion or axe | - | weapon, Haleness, Impertinence | ramming, dodging, cannon | battle ship 60 %, adventure ship 40 % |
| Treasure Hunter | gun | Medicine | gun, shot range | shot range, sails, dodging | adventure ship |
| Armed Businessman | gun | Medicine, a gathering trade | gun, healing | hull, repairs, crew | merchant ship |

The class of ship is that of the profession's level-12 flagship; pirates, who live on sinking others, mostly take the battle ship.
Production points go to the trades the bot knows, its best one first. The work itself (hunting, trading, gathering, sea hunting) stays
the persona's and leans only a little towards the profession (`BotPlan.Lean`), so the markets keep their suppliers: most gatherers
are no Businessmen and gather as a second trade.

- **Deviations**, about a fifth of the bots, fixed by the seed: one in ten carries another weapon (mostly a gun), a trader of another
  profession keeps his merchant ship, one in twenty sails another class, and a few differ in several respects.
- **Points** follow the players' rules: as many as the profession level has earned, only special skills of the profession's own tree,
  with their requirements. They are in the character's record, so a bot near a player has the same ones. The abstract tier's fights do
  not count them. A bot asked to be a party's medic or guard takes points back for that part, as a player can at the Skill Tutor.
- **Clothes and badges**: the best it can buy, make or find. Profession outfits only from the bosses that drop them, badges only from
  quests and finds.
- **Bots from before** keep profession, ship and gear. Lessons, points and the next rebuild follow the plan; a ship that is not fit for
  the new class yet goes on in its old one. They take up a fitting weapon only while their weapon skill is below 30.

**Two weapons** (`ActivitySimulator.Pairs.cs`; owner decisions 2026-12-26 and 2026-12-29, docs/design/dual-wielding.md; Reborn's own). Of
the Caribbean Pirates 30 % mean to hold a second weapon, of the Treasure Hunters 25 %, of the Royal Military Officers 10 %, of the others
8 % (`BotProfession.PairPercent`, fixed by the seed); everybody else keeps to one weapon. A bot from before joins in only when it fights
with a sword or falchion already. The choice is saved (`PopulationBot.Second`).

- **Which pair.** Beside a sword or falchion: half of the Officers, Guardians and Businessmen, a third of the pirates and a quarter of the
  hunters hold a second blade (`BladePercents`), half of them of the main weapon's own kind, the others a pistol. Of the gunners who
  mean to pair, half keep the pistol in the main hand (`PistolFirstPercent`), three in ten of these with a second pistol
  (`TwoPistolsPercent`), the others with a blade. Of the axe fighters who mean to pair, half fight with a sword or falchion and take
  the axe into the off hand (`AxeSecondPercent`).
- **Training.** From main weapon level 25 on such a bot goes hunting with the second kind between two errands now and then, until that
  skill is 40, for an axe 61: the first one-handed axe of the shops asks for that. The main weapon waits in its warehouse meanwhile. Two
  of a kind need no second skill.
- **The weapons.** Once both skills are there it takes a one-handed main weapon (at most 15 % weaker than a two-handed one it had) and the
  best second one its skills, a quarter of its silver and at least 40 % of the main weapon's attack allow: carried, from a shop, or from
  the auction house, where bots leave the last 3 lots to the players.
- **Fighting.** The abstract tier counts the shares, both weapons' stats, the heavy weapons' 15 % and the shared experience by the players'
  rules (rules.json Combat). A bot near a player uses the special skills of both weapons: Sniping, and against players Wounding Shot,
  right after an off-hand pistol has fired, because they start its loading again. After gathering it takes the main weapon up again,
  then the second.

**Percent effects of gear** (`ActivitySimulator.GearEffects.cs`; docs/buffs.md "Effects of worn gear"). The abstract tier fights with
the averages of what a player's gear gives. When a bot compares weapons, clothes or hats, an effect counts as the attack or defence
that would change a fight with a monster of its level as much, less what its other pieces already give under the ceilings, and at
most 10 % of the piece's own attack or defence, so that a clearly better piece always wins. Recovery only breaks a tie.

A fitting weapon pays 45 % instead of 30 % of a kill's EXP to the profession. Bots are not to level faster for it, so a new
bot's record keeps the profession and weapon it would have had before (`CharacterRecord.PaceRoute`, `PaceWeapon`), and its
profession experience is paid by those, in the abstract tier and in the full one. Players are paid by what they wear. Bots
from before keep their weapon and profession. `Population.ProfessionWeapons` false gives new bots the old draw.
Measured 2026-12-24 (`BotProfessionTests`, the same names, personas and seeds with the old draw and the new one, 6 simulated
days): 280 fresh bots in two worlds, average profession level 18.8 -> 18.7, total skill level 56.1 -> 55.7; 33 % of all new bots
with a gun. What each brings to the markets, old -> new: a gatherer 700 -> 747 pieces gathered and 13.0 -> 12.8 lots listed, a
crafter 131 -> 157 articles made and 11.8 -> 12.6 lots, a trader 111,500 -> 129,500 silver trade profit and 6.5 -> 6.0 lots.
Measured again 2026-12-27 with the lessons, special skills and two weapons (140 fresh bots, 6 simulated days): profession level
18.3 -> 18.9, total skill level 53.6 -> 57.0, the same as without the two weapons; most of the rise is the gathering trade a
Businessman now learns. Markets (`BotSupplyTests`, 100 bots, 10 days, the same six seeds): gathered 36,400 pieces before,
37,600 after, auction lots 460 and 467. One seed run twice differs by up to 17 %, so compare several.

**Growers.** A bot whose own trade is planting stays at its fields until Planting 21 (`ActivitySimulator.PlanGather`), so that
crops of level 2 reach the markets too: 1.3 lots a run before the professions, 0.1 to 0.9 with them, 1.2 with this rule [estimate].

**Pacing.** `Population.Pacing` multiplies every rate: 1.0 is a focused player doing only that activity, the default 0.6 a
player's mix of focus, chat, menus and idling. Measured (test, 24 fresh bots, 3 simulated days of a presence curve that keeps
a quarter to half of them online): average total level +58 on the 1.21 data (range +17 to +112) and +65 on the 0.70 data (+28 to
+115), silver from 1,000 to between 1,400 and 1.2 million (traders' runs pay best), dozens of quests, hundreds to thousands of kills, voyages, crafted articles, ships bought.

**Presence.** `Population.PresenceCurve` (24 values, share online per local hour; night 4-10 %, evening peak 58 %); each bot
has a chronotype (shifted -3..+3 h) and plays sessions of 45 to 240 minutes. New characters get a head start of up to
`InitialAgeDaysMax` simulated days (more young than old), so a fresh world already has a level spread.
At most `MaxOnline` (500) persistent characters are logged in at once: a bot due to log in while the cap is reached stays
offline and tries again 15 minutes later, so with 1000 characters and an evening peak above the cap, who is online
rotates as sessions end (the cap applies to the live clock only; head starts and offline catch-up are not capped).

### LOD rules

* **Promote** an online abstract bot when a real player (a session that is not a bot) is in the scene where its activity is
  (on a voyage: the world-map leg), nearest first, up to `MaxFullBots` full bots; or when a real player invites it by
  name (`TeamInvite`: the server answers "<name> will get your invitation in a moment", promotes it at once and repeats the
  invitation when it is in the world).
* **Keep full** while a real player is in its scene, while it is in a team with a real player, or for 3 minutes after an
  invitation.
* **Town crowd**: every real player in a city, dock or suburb has at least `MinBotsAroundPlayer` (5) bots of their own
  level band in the scene (total level within `CrowdLevelRange`, 20 %, at least 3 levels). With `EphemeralCrowd` (on)
  the missing ones are EPHEMERAL characters made for that player: a new character runs a quiet, always-online head start
  (at most `EphemeralHeadStartDaysMax` simulated days; no auction lots, guilds, letters or event counters, so it leaves
  nothing behind) until it reaches a level in the band, overshoot trimmed from its highest skills, so its gear, money
  and quests fit that level. Ephemeral bots are never saved (population.json skips them; leftover accounts are removed at
  start) and are discarded when they leave the world (demoted). Adding one to the friend list (`ChangeFriend`, the
  selection menu's Make Friends, `AddFriend`) makes it a persistent population character from then on. This keeps
  players and the persistent population from out-levelling each other into empty towns. With `EphemeralCrowd` off the
  crowd is taken from anywhere in the persistent population (offline ones come online). Either way they appear out of the players' sight
  (`CrowdSpawnMin`..`CrowdSpawnMax`, 55-110 m, behind cover where the walk grid finds some) and walk in to idle around a
  spot near the player (errand "HangAround": HangAroundBehaviour strolls and pauses, chats, browses stalls, rests).
* **Demote** a full bot nobody has watched for `DemoteGraceSeconds` (45). Its client logs out; the abstract tier resumes.
* A full party bot that has not reached its leader's scene by itself within `FollowSummonSeconds` is moved there by the
  server (a fallback for instances and teleports; walking is the norm, the test checks it walks). A fight she was left
  behind in does not start the wait anew. When the captain lands, every bot sailing with him in the same waters lands with
  him, at any distance; with each ship on her own (ocean mode 1) she comes ashore after the wait.

### Handover

The handover goes through the character record, so both tiers always agree on what the character is:

* abstract -> full: the activity's spot (interpolated along a voyage leg) is written as the record's scene and position;
  HP is the abstract body's share and is applied when the session enters (`OnSessionEntered`); at sea the session enters
  in its last port (the server never resumes at sea) and is moved onto the leg's point with a ship (`Travel` + `TeleportTo`);
  money, items, skills, gear, fleet and quests are the record's. The brain favours the activity the bot was doing (weight x1.3,
  e.g. a bot that was at the auction opens a stall within seconds).
* full -> abstract: the session's HP share and position are read before the logout; the session's own save writes the
  record; the bot continues with a short Settle activity at exactly that spot (at sea: on the water) and then its timeline.

The handover test checks scene, position (< 4 m), HP (0.6 in, 0.61 out), silver and total level across both directions and a
promotion at sea on the world map.

### Party bots (full tier)

`PartyReflex` + `PartyBehaviour` (OpenVCO.Bots/Behaviours/PartyBehaviours.cs):

* invitations: `SocialReflex.AcceptsParty` - personas that refuse parties never join; socialites and adventurers always do;
  the others join a captain whose total level is at least min(half of theirs, theirs - 40); a bot keeping a stall stays;
* on joining, the leader becomes `Orders.PartyLeader` and the bot says the party commands on the team channel;
* party chat (team channel, leader only): `follow`, `stay`, `attack` (the leader's target or the monster nearest to the
  speaker), `assist`, `leave`, `status`, `help`; "all"/"bots"/the bot's name may come first; the loot words the bots
  name are the server's team-chat shortcuts (below), not bot orders;
* `stay` on foot (owner, 2026-12-30; ours, no source has party bots): the bot holds its spot and strikes back at a monster that strikes it, as
  far as its weapon reaches from there (server `ClientSession.Retort`, the 0.70 counter-attack switch, and `HoldsPlace` in `TickAutoAttack`); it
  goes after nobody, joins no fight of the captain's and stays below 30 % health too, with food and potions as usual. Pushed off by more than
  a metre it goes back. City guards and players it leaves alone, as before. `follow` and `attack` end it (until then `attack` did not);
* holds a fixed place in a V behind the captain on foot. Team order assigns each place and the captain's heading
  sets the direction. At sea the ships spread out 14 m astern, on the world map 3.5 (ships are small there and sail about 1.6 a second). Summons
  use the same positions as following.
* at sea an escort steers for where her place will be in 6 s and gets the captain's cruise from the server while both sail
  (`ClientSession.EscortSpeed`, up to a quarter more or less to close up or drop back [server; Soldier96 SEA-11: a team sails
  at its leader's speed]). Never in a fight: once anyone fires, or was hit in the last 10 s, it is her own speed. Before,
  a slower ship fell behind for good, and all of them aimed at a place the captain had already left. A pirate that is
  after a bot is fought only within 60 m of the captain, so nobody stays behind with it;
* a hull under 45 % leaves the fight and falls back astern until it is above 60 % (BOTS-04), using Combat Repairing, Iron
  Wall and Maneuverability when learned; her guns still fire when they bear. A Medic gives hull (Reinforcement takes it from
  his own ship) only above 60 % and while his share is 10 points above the patient's: he used to give his ship away.
* follows across scenes through the
  exit the leader took or to the scene the host reports (`BotContext.LocatePlayer`, set by the in-process population host),
  so teleports and instances do not lose it;
* fights the captain's current opponent on land or at sea. Ship targets use the team object ID and normal
  broadside steering, ammunition, range and reload rules. Free sailing switches off escort movement and automatic
  entry into sea fights. A named `stay` order also disables the delayed summon for that member.
* falls back when hurt. An Armed Businessman (else the first bot) defaults to Medic, the next to
  Guard and later bots to Attack.
  The leader can select a bot in Ctrl+X and click the role to cycle it. A guard draws nearby regular monsters off
  allies, respecting bosses that choose the lowest HP. A medic buys small cabinets with its own silver in port,
  if it is an Armed Businessman of their level: nobody else can use them (0.70 article text).
  When the character has chosen a profession, support training spends its existing route points through the same
  prerequisite checks as manual training. A low-level companion can run out of supplies or SP.
* Click a teammate's portrait to select them before casting. You can also use a targeted support skill and then
  click a portrait within eight seconds, or use the skill again for yourself. Ctrl+X also offers basic cabinet aid.
  HP/SP change to hull/sail at sea. An away member cannot be targeted across scenes or copies.
* The leader chooses killer (default), leader, round robin or a selected member for each kill's silver and ordinary
  drops. The team chat shortcuts are `loot normal` (or `loot you`), `loot me`, `loot share` and `loot <member>` for the four options (TeamDirectory.Chat).
  The loot recipient must be alive and nearby in the same scene and copy, otherwise the killer receives it.
  The selected human receives ordinary corpse loot in the spoils window. Nearby teammates also get quest credit.
  The personal ship kill record and reputation stay with the ship that sank the enemy.
* The skill keys and base descriptions come from the supplied 0.70 profession trees and Suspend.ini. Bot role
  decisions, loot rotation, proximity (40 land / 120 sea), cast distances (15 / 60), the 20-second revival window,
  one cabinet per cast and half strength basic aid every 10 seconds are server rules. A cabinet
  heals the 250 / 500 / 1,000 HP of its article text.
  Tests in PartyExpeditionTests use real invited bot sessions. The six-floor test stages the party at each boss
  with isolated one-HP bosses for admission, kill and loot checks. A separate live test checks a guard
  taking threat on a full-strength boss. InstanceBalanceTests and BossBalanceTests simulate geared parties.
* progresses from the shared fights (the server's +10 % party experience) like any member.

### Stalls

`StallBehaviour` (full bots): up to two bag articles at a market-aware price - the article's base price from the atlas
(items.json Goods) times a markup it learns (start 1.25; +10 % after selling out, -10 % after not selling, kept within 0.9-1.6);
when everything listed is sold it restocks from the bag (close, list, reopen) and closes when there is nothing left; it does
not open a stall while in a party. Abstract bots sell through the auction house (see the table) so players can buy their goods
at any time; a bot whose abstract activity was the auction opens a real stall within seconds of being promoted.

### Buying at players' stalls

Bots are customers too, in both tiers:

* **Full bots** (`BrowseStallsBehaviour`, persona weight "Browse", default 1.0): in a city or on a dock a stall within 25 m is
  hard to walk past (score 0.8), one across town gets a look now and then (0.3); each stall once per 10 minutes. The bot opens
  the booth, looks for a moment and buys, one article a second, up to five: what it wants at a fair price (at most 1.25 x the
  article's base price from items.json) - potions if it fights, gathering materials if it crafts or gathers, trade goods if it
  trades - and anything under 0.8 x the base price as a bargain; never more than a quarter of its silver on one article.
* **Abstract bots** (`StallVisits`, every population tick): each open stall of a real player is visited by the online abstract
  bots in that port (same scene group). Per article a purchase roll per minute of
  `StallDemand x min(1, demand / 8) x (FairPriceFactor - price/value) / FairPriceFactor`, where value is the base price or the
  cheapest auction lot when lower, and demand counts the bots that want it (potions for fighters, materials of a craft they
  practise, a better weapon of their fighting skill, provisions for captains, trade goods for traders) plus a tenth of the
  others (browsers). Over `FairPriceFactor` (1.25) x value nothing sells. The sale runs through the stall code
  (`ClientSession.SellFromStallTo`, the same checks as a player's purchase): the player gets the silver and the usual "<name>
  bought N of your articles" notice, the bot the articles in its saved bag. At most `MaxStallPurchasesPerHour` (6) per stall.
* Stalls close when their owner logs out (server rule), so there are no sales to offline players.

Measured (test): a stall in Athens Port with 4 potions at their base price and 4 at three times theirs, 20 bots in Athens:
within 30 simulated minutes one bot bought all 4 fair ones (800 silver, notice to the player), nobody touched the dear ones;
a promoted grinder walking past a player's stall bought a potion within 4 s.

### Configuration (`Population` in config/emulator.json; exe: `--population <n>`, `--full-bots <n>`, `--no-population`)

| Setting | Default | |
|---|---|---|
| Enabled / Size | false / 200 | the population and its number of characters |
| AccountPrefix | "" (= Bots.AccountPrefix + "pop") | accounts are prefix + 3 digits; with the bot prefix the sessions count as bots |
| PersonaMix | grinder .22, trader .18, gatherer .14, adventurer .14, socialite .12, crafter .10, pirate .10 | share per persona |
| Pacing | 0.6 | abstract progress multiplier |
| IdleSpells | true | idle spells in town in the abstract tier ("Idle time and manners") |
| ProfessionWeapons | true | new bots draw a profession and a weapon that mostly fits it, and all bots learn, spend points and sail by it ("Weapons and professions") |
| HuntPeopleShapedMonsters | false | whether bots that hunt on their own choose monsters with people's models too (1,256 of 3,079 spots: skeletons, cavemen, Vikings, tigers). In a captain's party they fight them in any case, and every bot defends itself |
| MaxFullBots / FullBots | 20 / true | full-tier budget, or abstract only |
| DemoteGraceSeconds / FollowSummonSeconds | 45 / 40 | LOD timings |
| MinBotsAroundPlayer / CrowdSpawnMin / CrowdSpawnMax | 5 / 55 / 110 | town crowd around real players (0 = off) |
| EphemeralCrowd / CrowdLevelRange / EphemeralHeadStartDaysMax | on / 0.2 / 240 | crowd made of throwaway characters of the player's level band |
| MaxOnline | 500 | most persistent characters logged in at once (0 = no cap) |
| TickMilliseconds / SaveSeconds | 1000 / 60 | abstract tick, state save |
| PresenceCurve / InitialAgeDaysMax | evening-peaked / 21 | presence and head start |
| WorldEvents / Auctions / Guilds / AnswerMail | true | what the bots take part in |
| StallDemand / MaxStallPurchasesPerHour / FairPriceFactor | 1.0 / 6 / 1.25 | abstract customers at players' stalls |
| Seed / File | 0 (random) / population.json | |

With the population running the account store coalesces writes (`AccountRepository.MinSaveInterval` 2 s, written under the
world lock; how the files are written: docs/hosting-and-bots.md "Save files"): 200 characters make accounts.json ~1.8 MB, and rewriting it on every kill of every full bot cost the world lock
30-300 ms spikes.

### Performance (soak test)

`PopulationTests.Soak_200_abstract_and_10_full_bots` (set `VCO_SOAK_MINUTES`): 200 characters (14 days head start), three
headless players in Athens and ten bots kept around them, `MaxFullBots` 10. Run 2026-12-05 (30 min, beside a full
integration-test run on the same machine): 10 full bots throughout, 90-117 of 200 online, 18 promotions and 8 demotions,
**0 errors** logged; abstract tick avg 1.36 ms, p99 2.83 ms (max 190 ms once); world-lock wait (100 ms probe, 17,963
samples) avg 0.10 ms, p99 1.35 ms, max 298 ms (twice over 200 ms in 30 min: the 190 ms tick and one other pause). For
comparison the 1 s world tick and the 250 ms combat tick need the same lock, so a p99 under 2 ms leaves them on time.
3 simulated days for 24 bots take ~0.5 s (`Advance`), i.e. the abstract model costs ~0.06 ms per bot per tick.

### Writing behaviours for the population

* A full-tier behaviour is an ordinary `IBehaviour`; add it in `PersonaBrain.Create` with a persona weight. It sees only the
  protocol, plus `BotContext.LocatePlayer` when hosted in-process.
* An abstract activity is a kind in `ActivitySimulator`: a `Plan...` method (where, how long, its rate), accrual in
  `Accrue` (continuous results) and/or `Finish` (discrete results), and a weight in `Decide`. Change the character only
  through `RecordProgress` (it mirrors the session's skill, bag, gear and fleet rules) and keep its spot in the activity so a
  promotion places the client correctly. Map the activity to the behaviour the full brain should favour in
  `FullBotHost.Start`.

### Ideas from mod-playerbots, and what is different here

[mod-playerbots](https://github.com/mod-playerbots/mod-playerbots) (the AzerothCore playerbots module, AGPL-3.0; its design was
studied, none of its code or text is used) shaped several parts:

* **Random bots with a lifecycle** (a pool of accounts, level brackets, periodic randomise/teleport, online/offline counts):
  here the pool is persistent and never randomised; characters age through simulated play instead of being set to a level,
  and presence follows a time-of-day curve with chronotypes rather than a min/max online count.
* **Activity rotation for bots far from players** (mod-playerbots' "BotActiveAlone": only a share of bots run their AI when no
  player is near, rotating, with force-active rules for bots near players, in groups, in a real player's guild...): here the
  bots far from players do not run their AI at all - they run a statistical timeline whose results match what the AI would
  have achieved, and the force-active rules became the promotion rules (same scene, invited, in a real player's team).
* **Strategies -> triggers -> actions with relevance** and separate combat / non-combat strategy sets: our utility brain
  already scores behaviours with persona weights; party play became one behaviour with its own target, retreat and stunt
  rules on top of reflexes, rather than a strategy engine per class (VCO classes are skill sets, not fixed classes).
* **Chat commands to party bots** (follow, stay, attack, loot rules) and formations: adopted as team-channel commands and
  formation slots; loot rules map to who lands the killing blow, because VCO gives land loot to the killer.
* **Auction and trade behaviour, gear upgrades, guild bots**: adopted as abstract auction listings, errands (shop weapons,
  ships, nobility) and bot guilds that also apply to players' guilds.
* **Performance techniques** (update intervals, sleeping far bots, caching AI values): the abstract tier is the extreme form
  (no per-bot AI, a 1 s tick for everyone), the account store writes are coalesced, and the tick health is measured.

### Known gaps (population)

* The abstract tier does not model PvP, boss instances, colonies, sieges or titles (pets: ownership and growth only, docs/pets.md); nobility needs amity, which only
  trade runs and quests give.
* Abstract crafting uses only materials the bot gathered or looted (no buying of ingredients); crafted gear is sold, not worn.
* Promotion is per scene, not per distance: a player in a big scene promotes the bots nearest to him first and leaves the rest
  abstract once `MaxFullBots` is reached.
* Summon checks the destination's normal entry rules. A bot cannot bypass level checks or enter a managed arena this way.
* Bot guild names come from a fixed list of 15.
* Startup: the console server reports Ready at once (~2.5 s for the exe incl. data load) and warms the population up behind it
  (`EmbeddedServerOptions.PopulationInBackground`; `--population-sync` restores the old order): saved bots are caught up on
  the time the server was down (30-minute steps, at most `Population.OfflineCatchUpDaysMax` = 7 days), the ticks start, then
  missing characters are created one at a time, each head start one simulated day per world-lock hold, logged as
  `Population warming up n/N` ... `Population ready N/N in .. ms`. Fresh data dir, 200 bots, 0.70: Ready 2.5 s, warm 28 s,
  world-lock waits during warm-up <= ~110 ms (whole-character holds gave 100-450 ms). Tests may keep the synchronous start
  (every bot exists when StartAsync returns). PopulationStartupTests: Ready < 5 s with 200 on a fresh dir, bots appear over
  time, restart on the same data loads them (Ready < 5 s) and catches them up after a simulated 2-day downtime.


## Greeting manners and GM errands (2026-12-06)
- **Greetings** (OpenVCO.Bots GreetingEtiquette, shared by the bots of one process): about one bot in four greets the
  players it meets at all (Persona.GreetChance: socialite 0.7, adventurer 0.3, trader 0.25, crafter / gatherer 0.15,
  grinder 0.1, pirate 0.05; a fixed draw per bot name, so a bot keeps its manners across logins); a bot greets a player at
  most once per 6 hours (one play session), never greets another bot of the process, and a scene hears at most one bot
  greeting per 20 s. A player's "hi" to nobody in particular is answered by one bot (30 s window); bots do not answer each
  other's greetings; named lines are still answered (once per speaker in 10 min). Idle small talk: one bot line per scene per
  15 s. Live 0.70 check before: ~6 first-meeting greetings a minute on a busy quay (AUDIT 97); after: one or two greetings
  per arrival (AUDIT 102, 104). Tests: GmErrandTests.About_one_bot_in_four_greets_and_each_greets_a_player_once.
- **GM errands** (GmErrandCommands, for live checks): `/botstall [n] [minutes]` brings n population bots (default 3, 20 min)
  to an arc 5-7 m around the GM in a land scene; the server stocks them with consumables when their Item tab holds fewer
  than two kinds and opens their stalls itself (three articles, five each, 1.25 x price); their brains only stand by
  (FullBotHost errand "StallNow"). `/colonysiege defend <colony> [n]` brings n bots of the owning guild into the colony
  copy with the errand "Guard" (GuardBehaviour: attack the besieging guild's members within 15 m, defend, rest). Errand
  bots stay full for the given minutes (KeepFullUntil) and drop the errand when demoted. Tests: GmErrandTests.



## Idle time and manners (2026-12-12)

Real players are not efficient all the time: they stand about in town, sit on a step, look at the shops, chat in a little
group, and wave at someone who walks up. Bots do the same, within a budget, so progression still works.

### The 0.70 emotes and the sit

| What | 0.70 data | Wire |
|---|---|---|
| Emotes | `window/Action.ini`: 18 names - wave_1 (wave), salute (bow), kiss_1 (blown kiss), nod, shakehead, shrug, wipe (wipe the brow), think, pray, pray_1 (make a wish), defy_1 (taunt), wait (hands on hips), overlook_1 (gaze into the distance), lookaround, gape_1 (yawn), stretch_1, clean_1 (dust the sleeves), tease (tidy the hair); captions decoded from GBK. Ours: `smoke` (a pipe, until he moves; 1 in 12 of the bots that stand or sit about lights one) | the Command window sends `DoAction <name>`; the server maps the name through `ActGroup.ini` set 0 (wave_1 -> wave0_1, code 216) and plays 0x11 PlayAction to the player and everyone around (`ClientSession.PlayAction`, the same path as a player's emote) |
| Sit | `window/fun.ini` fun12 "Rest" | `AskSit` (toggle): 0x11 with ActGroup 401 sitdown, then the 105 seated loop held through the action field of 0x2a PlaceObject; a move stands the player up (402 standup). Since 2026-12-12 a player who arrives later is placed seated too (`ShowTo` sends 105 for a resting player) |

There is no dance, cheer, laugh or lie-down emote in 0.70 (ActGroup has doze0_1 and hehe0, but the Command window cannot
send them, so bots do not either). `Emotes070` lists the names with the groups bots use: Greeting (wave, bow, nod),
Conversation (nod, shakehead, shrug, think, wait, wave, tease) and Alone (lookaround, yawn, stretch, wipe, dust sleeves,
think, wait, tease).

Client (OpenVCO2007Client `EntityView`): other characters' 0x11 actions play the clip of their action set (sitdown4,
wave4_1 ... with a sword); the 105 placement holds the seated loop. 0.70 `mainman.ani` has no salute1..11 or tease1..11
(and almost nothing of set 7), so an armed character's bow did not animate at all: a non-attack action whose clip the model
lacks now falls back to the set 0 clip, as a local emote already did.

### Full tier: `LoiterBehaviour` and `AcknowledgeReflex` (`Behaviours/IdleBehaviours.cs`)

* **When**: only on land in a city, dock or suburb, not hurt, attacked, following, in a party, holding a stall or ordered
  to stay, and only **between** activities (the current behaviour is none, Wander, HangAround, Socialize, VisitInterior or
  BrowseStalls): it never interrupts a trade run or a fight. It scores 0.8-1.2 (more the longer it is overdue) once the
  bot's idle spell is due.
* **Budget** (`IdleBudget`): share = `Persona.Idleness` x an hour-of-day factor (local time: evening 18-24 h 1.3,
  afternoon 0.9, night 0.8, morning 0.7) [estimate]. After a spell of d seconds the next is due after an exponential gap of
  mean d (1 - share) / share, so idle spells take about that share of online time. On logging in a bot stands about first
  with a chance of min(0.6, 1.5 x share). Idleness: grinder and pirate 0.10, trader 0.15, crafter and gatherer 0.17,
  adventurer 0.18, socialite 0.35 [estimate]. A host can make a spell due at once (Memory `Loiter.Due` = 0).
* **Modes** (persona-weighted; chatty bots gather, traders, crafters and gatherers browse, grinders and pirates stand AFK,
  evenings, 17-21 h of the town's clock, sit 1.5x more):
  * **AFK**: 2-25 min (log-uniform; 0.5-4 min just after logging in) at a spot of the standing ground, facing a shop within
    20 m, the water on a dock (`IdleSpots.SeaFacing`: the direction where the walk grid ends soonest with nothing drawn
    above the quay beyond it [heuristic]) or down the street (`StandingGround.OpenFacing`); every 2-6 min a 50 % chance of
    one Alone emote (overlook_1 on docks).
  * **Sit** (OpenVCO addition, all numbers ours): 1.5-12 min, on a real seat when there is one, see "Seats of loitering
    bots" below. One time in six (`LoiterBehaviour.GroundShare`), or when no seat is to be had, on the ground: the best of 120
    random points within 15 m (a crowd bot: its anchor radius + 6 m) that pass `StandingGround.Check` (on the walk grid, nothing
    crossing the body, room around the feet), no roof or awning overhead, at least 3 m from other players and other bots'
    claimed spots; points next to a ledge 0.3-1.1 m high within 1.6 m are preferred (from the highest drawn geometry per metre,
    `OpenGroundMap`), then a wall at the back. The bot faces the open side, sends `AskSit`, and stands up with a step. In the
    rain nobody sits down; the bot stands about instead.
  * **Browse**: walks to 2-3 merchants (atlas shops or Trade NPCs within 70 m), stands 15-50 s facing each (40 %: think,
    lookaround, nod or shakehead), walks on.
  * **Chat**: 1-5 min in a gathering of 2-4 bots (`SocialBoard`): the first bot picks a middle with room for the ring, the
    others (within 35 m, Chattiness >= 0.3; a near gathering with room draws them up to 2 min before their own spell is due)
    take slots 1.4 m out and face the middle. Every 6-18 s each member: 55 % a Conversation emote, else (by chattiness) one
    of the idle lines the bots already say (`Chatter.Idle`, paced per scene by `GreetingEtiquette.MayChatter`). Leaving:
    wave or bow. Alone after 90 s, the bot gives up.
* **Spread**: every spell claims its spot (`SocialBoard.ClaimSpot`); spots keep 2.5 m (seats 3 m) from other claims and
  from players.
* **Greeting players** (`AcknowledgeReflex`, every bot): when the bot stands idle (calm behaviour, not walking, not
  seated) and a real player (not a bot of this process, `GreetingEtiquette.IsBot`) walks up (from over 9 m to within 6 m)
  or stops within 7 m for 3 s, it rolls once per meeting (chance 0.2 + 0.6 x chattiness), steps to face the player and
  0.7 s later waves, bows or nods.
* **Rate limits** (`SocialBoard`): a bot emotes at most every 12 s; a scene gets at most 8 bot emotes a minute; a bot
  greets the same player at most every 15 min; a player gets at most one greeting from all bots per 45 s.
* **Crowd bots** (the ephemeral town crowd, errand HangAround) idle more: Idleness at least 0.45 and a first spell 20-90 s
  after they walked in. GM errands (StallNow, Guard) and arena bots never loiter (weight "Loiter" 0).
* Tests and hosts can switch it off: `IdleBudget.Enabled` (default true) is the default of `LoiterBehaviour.Enabled` /
  `AcknowledgeReflex.Enabled`; the integration test assembly turns it off for every other test (their timings assume busy
  bots) and `BotSocialTests` opts its own brains in.

### Seats of loitering bots (`OutdoorSeats`, 2026-12-27)

OpenVCO addition. The bot asks the server once per spell for `TownLife Seats` and `TownLife Outdoor` (docs/city-life.md): the
benches, stools, stumps, crates, quay edges and low walls that data/game/seats.json lists for the place. The guesses
`SeatFinder` makes out of doors are left out: 88 of them were looked at, and nearly all are railings, carts, goods and tree tops.
Suburbs, wilds and dungeons have no list, and the client draws no seats there, so bots sit on the ground.

* **Which seat**: within 40 m (`Range`), the nearer the better with some chance in it, and gladly beside another bot, the more so
  the chattier it is. Quay edges and low walls only from 5 to 21 h, in dry weather and not within 30 s of rain, like the
  townsfolk.
* **One each**: the bot claims the seat before it walks there (one lock for all bots of the process). A seat that a player, bot
  or NPC has, stands before or walks to is left alone. The server refuses a second sitter in any case; the bot then tries
  another seat, after three the ground.
* **Room for players**: of the seats within 25 m of a player bots have at most half; seats within 12 m of one another are a
  group, and its last free one stays free. A bench for two alone in its street takes one bot.
* **Giving way**: when a player stands still before the seat for 5-9 s and has not just spoken there, the bot gets up and nods
  or bows. In rain it gets up within a quarter of a minute.
* **Company**: two bots within 1.6 m tell each other stories (`GroupTalk`) or nod every 25-60 s, within the limits of the
  gatherings. One in twelve lights a pipe.
* **Getting up** is a move to the point before the seat. A character that leaves the game seated (or whose server stops) is
  saved at that point, not on the seat (`ClientSession.SnapshotPosition`), so nobody comes back over the water.
* **Load**: two short commands per spell, and one look around per second while seated.

### Abstract tier (`ActivitySimulator.IdleSpell`)

The same budget, in simulated time: on logging in (chance min(0.4, 1.2 x share), 2-10 min), in the last 2-20 minutes
before logging off (same chance, until the session ends), and otherwise a 2-25 min spell whenever the bot's `NextIdle`
is due (share from the bot's own hour, chronotype included). The Idle activity's `Target` says why (budget, logged in,
logging off, roll, nothing to do). The old roll weight for Idle (0.05 + 0.5 Socialize + 0.2 Wander + 0.2 Interior) became
0.05, and an activity that cannot be planned now gives way to the next choice (up to 3) instead of 5-20 minutes of Idle:
that fallback alone was a third of all online time (traders 56 %). A promoted bot that was idle favours Loiter and starts
its spell at once. `Population.IdleSpells` (default true) switches the abstract spells off.

Measured (`PopulationTests.Long_run_progression_report`, 96 bots, 30 simulated days, 0.70 data; set `VCO_POP_NO_IDLE=1`
for the comparison run):

| | idle share of online time | average total level day 10 / 19 / 28 / 30 |
|---|---|---|
| before (2026-12-12, fallback idling) | 33 % (trader 56 %, pirate 3 %) | 91 / 112 / 128 / 131.6 |
| idle budget | 25 % (budget 20 %, roll 3 %, log-in 1 %, log-off 1 %); grinder 20 %, pirate 16 %, trader 23 %, adventurer 23 %, crafter 28 %, gatherer 30 %, socialite 36 % | 91 / 116 / 132 / 134.8 |
| no idle spells | 5 % (roll) | 93 / 122 / 141 / 144.7 |

So idle spells cost about 7 % of the levels at day 30 against a world without them, and nobody stalls (0 of 96 flat for
the last 7 days). The report test asserts an idle share of 12-35 %.

### Tests (`tests/OpenVCO.Integration.Tests/BotSocialTests.cs`)

* emote limits per bot, scene and player (fake clock); spot spacing;
* the budget keeps the share (20,000 spells, within 2 %) and the evening factor;
* every bot emote resolves to a 0.70 action (wave_1 = code 216, salute = 220; 401 and 105 exist);
* in the start town (Athens Port): two bots sit (server `Resting`) on spots with no standing-ground fault, at least
  2.4 m from everyone; a watcher sees the 401 sitdown and both held seated (105), one who logs in later too; two bots
  gather (1.7 m apart) and trade emotes, never two from one bot within 12 s; the watcher walks up and gets a wave, bow or
  nod; after the spell the sitters stand, every bot has gone on to something else and has its next spell ahead.

Seats: `BotSeatTests.cs` (choice, one bot per seat, half free, last of a group free, rain, giving way to a player, saved while
seated).

### Known gaps

* On the ground, benches and steps are found from geometry heights, not from tagged furniture: a bot may sit beside a crate or
  a low wall.
* The seats of suburbs are not listed, and the client shows no seat height there.
* Gatherings and spot claims are per process: bots of two hosts do not group.
* There is no full-tier session end (a full bot is demoted, not logged off), so the log-off linger is abstract only.
* Facing is done with a 0.25-0.4 m step (the protocol has no turn command), so a bot shuffles a little before an emote.

## Interactivity (2026-12-13)

Full bots answer players who talk near them, react to what happens around them, remember the players they talked to,
and tell each other about things they really did. Abstract bots can't talk; their history becomes stories when they are
promoted. All lines are ordinary 0.70 chat (`say`, whisper, team) and emotes, so the client shows them like players.

**Credit.** Ideas inspired by uo-offline (Klein187, https://github.com/Klein187/uo-offline, MIT licence). Its speech
responder, event journal and social graph were read, and no code was copied. Ideas taken:
- one reply per line: the closest bot answers, and a bot named in the line answers first;
- a typing delay before a reply, and the bot faces the speaker;
- a cooldown per bot, a guard against a player repeating a bot's name, and no answers to other bots (no echo loops);
- an event is retold less each time it was told;
- bystanders react to events and greet people they know by name;
- casual 2000s chat style.

uo-offline uses no LLM or network service; its lines come from template files. Neither does the default here. An optional
local model (on this machine only, off by default) can rephrase replies; see "Local model option" below.

### Hearing and answering (`Behaviours/Conversation.cs`)
- `BotPerception` hears whispers, and `say` lines from players within 15 m. `SocialReflex` handles whisper commands
  (help, follow, party ...) as before. Every other line goes to `Conversation`.
- `ChatParser` reads a line:
  - It lowercases it and expands shorthand (u, r, lvl, pt, thx, ne1, wanna ...).
  - It matches the longest whole-word name (plurals too) from an index of the world atlas: articles some shop sells,
    trade goods, monsters, and ports and places.
  - The intent is one of: greeting, farewell, thanks, how are you, what are you doing, level, party, trade, compliment,
    insult, "are you a bot", where to buy X, where to hunt X or where to level, how to get to X, price of X, quests,
    other question, chat.
- `BotKnowledge` answers from the server's own data:
  - **Where to buy:** the shop NPC role and scene in this port, else in the nearest port that has one, with the base
    price. For trade goods: the cheapest producing port, and the price here if this port sells it too.
  - **Hunting:** where a monster lives, with its level and whether it attacks on sight. Where to level: monsters up to
    total level / 6 near this port.
  - **How to get there:** the compass direction from the economy map positions, and whether the trip is short or long.
    "Way out east" across the two maps.
  - **Price:** the producer prices, plus the market ledger's recent price (`BotContext.MarketPrice`, given by the host).
  - **Quests:** a quest giver of this port with an open, ungated quest.
  - **Level:** the bot's total level and its best skill.
  - **Party:** answers and sends `TeamInvite` when the persona accepts parties. **Trade:** answers and opens the trade
    window when the player is close.
- **Who answers.**
  - A line that names the bot is always answered, except that a reply to the bot's name comes at most once in 8 s.
  - Game questions are answered with a chance of 0.55 + 0.45 x chattiness.
  - Greetings: by chattiness, or 0.9 when the bot knows the player.
  - Small talk only within 6 m.
  - The bots that want to answer bid on the line in `ChatBoard` (0.8 s). The bot named in the line wins, else the
    nearest (plus a little chance); known players' acquaintances bid better.
  - A greeting to nobody in particular also obeys `GreetingEtiquette.AnswersPerGreeting`.
  - Players with a grudge (friendliness -4 or lower) are ignored unless they name the bot.
- **Typing.** About 0.8 s + 0.06 s per character + up to 1.2 s. The bot turns to the speaker if it is idle (not
  walking or fighting). A whisper is answered by whisper.
- **Repeated questions.** The same question again within 2 minutes gets "i just told you" once, then silence.
- **Voice** (`Voice`):
  - Persona tone: grinders terse ("u", no "!"), socialites friendly (sometimes ":)"), traders talk numbers, pirates
    gruff.
  - About one bot in four types properly (capitals, full words, full stops). This is a fixed draw per name.
  - A bot avoids its last 8 lines.

### Limits (`ChatBoard`, shared by the bots of one process)
- **Per bot:** 4 s between lines, at most 4 lines a minute.
- **Per area:** at most 6 lines a minute from all bots within 25 m of a spot in a scene.
- **One reaction per event:** `ChatBoard.Claim` makes sure one bot reacts to an event (one "gz" per level-up, one
  "rip").
- **Audience:** say-lines from event reactions are only spent when a real player is within 30 m.

The integration test floods the bots with 10 lines in 25 s and checks the limits. 6 replies came, 6 were refused.

### Event reactions (`Behaviours/EventReactions.cs`, `EventReflex` on every persona brain)
`BotPerception` turns what a client sees into `Sighting`s:
- **Player actions:** `PlayAction`, read through `ActionCodes` (`ActGroup.ini [prior]`).
- **Level-ups:** the `weff uplevel*` effect.
- **Knock-outs:** a player that was low on health and wounded despawns within 5 s.
- **Ships sinking:** Dead=1 on a ship.
- **Stalls opening:** SelectState 21.
- **Monsters dying:** Dead=1 on a monster.
- **Arriving in port** from a sea scene.
- **System messages:** treasure found, items received, the bot's own skill level-ups.

Reactions (each with a cooldown and a chance, scaled by chattiness):

| Event | Reaction |
| --- | --- |
| a player emotes within 6 m | the same emote back (wave to wave, bow to bow, defy to taunt or shake head, nod to nod), facing them |
| a player levels up | "gz" (team chat for team mates); one bot per level-up |
| a player is knocked out | "rip X" (pirates gloat) |
| a ship sinks | comment; a pirate ship sinking gets "nice shot" |
| a stall opens | traders and socialites ask what is on sale |
| a player fishes or gathers within 10 m | "any luck?" / "good spot this" |
| a storm at sea | "storm!! hold on" |
| arriving in port after 90 s or more at sea | "finally ashore" |
| treasure, or a drop with a base price of 1500 or more | brag |
| the bot's own level-up | "ding N" |
| a player attacks the bot (not a duel or arena) | a reply in the persona's tone, or a call for help in team chat; the attacker is remembered with -3 friendliness |
| a monster attacking the bot dies without the bot's kill | "ty X" to the nearest player (help) |
| a gift trade (they gave, the bot gave nothing) | thanks |
| a known player comes within 12 m | "hey X!" and a wave (friends 90%, others by chattiness; once per 2 h) |
| a strong aggressive monster (10+ levels above the bot) near a player | a warning; one per monster and scene per 10 min |

0.70 has no player-to-player heal, so "being healed" is the help-in-a-fight case above.

### Memory (`Acquaintances`)
- Per bot and player: first met, last talk, last topic and subject, friendliness (-5 to +5), number of talks, friend.
- Kept 3 days. Players who have the bot on their friend list (`BotContext.FriendOf`, from the host) are kept 30 days.
- A known player is greeted by name with a follow-up on the last topic ("did you get the sabre?", "made it to Venice?").
- Compliments, thanks, help and gifts raise friendliness; insults and attacks lower it.
- The memory is saved with the population store (`population.json`, `Acquaintances`), so a restart remembers. Expired
  memories and those of bots no longer in the population are pruned at save.
- Bots never add players to their own friend lists (owner's decision).

### Bots talking to each other (`BotDiary`, `GroupTalk`)
- `EventReflex` keeps a diary from the bot's own perception and stats: kills by monster, trade-run profit (money between
  trade loops), crafts, treasure, level-ups, voyages and storms, pirate ships sunk.
- When promoted, a bot also brings stories from its abstract history (`Population/BotStories.cs` turns PopulationBot
  history notes into lines such as "sold 20 silk in Venice, 840 profit").
- In a `LoiterBehaviour` chat circle a bot tells a diary entry, least-told first. Another member answers 2.5-20 s later
  with a fitting line ("what does silk go for there?", "anything good drop?").
- Bots never answer other bots' public speech outside these circles.

### Switches
- `Conversation.Enabled` and `EventReflex.Enabled` turn the features off. Whisper commands keep working.
- `ChatBoard.*` sets the limits.
- `Acquaintances.MemoryDays` and `FriendDays` set how long players are remembered.
- `EventReflex.RareValue` sets the price from which a drop is worth a brag.
- `Bots.LocalModel` (config/emulator.json) turns on the local model voice; it is off by default.

### Local model option (built, OFF by default)
Full bots can have their reply rephrased by a language model **on this machine**. The facts never come from the model:
`Conversation` builds its answer from the game data as before, then asks the model to say that answer in the bot's voice.
It says the template line instead when the model is late, fails, is busy, or writes something the filter rejects.

- **Settings** (`Bots.LocalModel` in config/emulator.json; the block is there, `Enabled: false`): `Enabled`,
  `Endpoint` (an OpenAI-compatible `/v1/chat/completions` URL), `Model`, `TimeoutMs` (2500), `MaxTokens` (40),
  `Temperature` (0.8), `MaxConcurrent` (2).
- **Local only** (`Population/LocalChatModel.cs`):
  - The endpoint must be `http(s)` to `localhost`, `127.0.0.1` or `::1`, with no credentials in the URL. Anything else
    is refused when the population host starts, and the log says why (`LocalModel local model disabled: ...`).
  - The HTTP client uses no system proxy and follows no redirects.
  - **A loopback proxy that forwards to the cloud defeats this.** Point the endpoint at the model server itself (Ollama
    `:11434`, LM Studio `:1234`, llama.cpp `llama-server`), never at a LiteLLM or similar proxy:
    such a proxy can send the players' chat to a cloud service or a tracing service.
- **Never blocks.**
  - The request runs on the thread pool and the bot loop only polls the task.
  - The bot waits at most `TimeoutMs` beyond its normal typing time, and the request is cancelled at `TimeoutMs`.
  - With all `MaxConcurrent` slots busy, the bot says its template line at once.
- **Cache.** The same answer, persona and place within 10 minutes reuses the model's line (at most 500 entries).
- **Rate limits.** Unchanged: the model only rewrites lines that `ChatBoard` already allowed.
- **Scope.** Lines said near the bot. Whispers, event reactions and group talk stay template lines.

**Exactly what is sent** (one POST per reply, `ChatPrompt` in `Behaviours/ChatComposer.cs`). The JSON body is
`{model, messages:[system, user], max_tokens, temperature, stream:false}`.
- The **system** message: the bot's character name and persona key and tone, plus fixed instructions. These are: one line
  of at most 80 characters in casual 2007 MMO chat; only what the FACTS line says, keeping every name and number; no emoji,
  links or modern things; never claim to be an AI. If the player asked "are you a bot", it is told to deny it jokingly,
  which is the existing persona rule.
- The **user** message:
  - the bot's total level and best skill;
  - what it is doing (`Conversation.Doing`) and the scene name;
  - the player's character name and the line they said (cut at 120 characters);
  - what the bot remembers of that player (number of earlier talks, last topic and subject, friendly or rude);
  - `FACTS:` the template answer.

Nothing else goes out: no account names, IPs, other players, chat history or files.

**Filter** (`ChatFilter.Accept`; anything rejected falls back to the template line):
- Only the first line is kept, with a "Name:" prefix and quotes removed. It must be at most 80 characters.
- No characters past Latin Extended (emoji, symbols).
- No links or modern words (http, www, .com, phone, discord, google, ...). No "AI / assistant / language model / I'm a
  bot". No strong profanity.
- The numbers must be exactly the numbers of the facts: no changed prices, no invented ones.
- Every capitalised name of 4 or more letters in the facts (shop, scene, port, monster) must still be in the line.

**Status.** Tested only against a stub HTTP server on 127.0.0.1 (no model, no GPU); a test with a real model is still to
do. Nothing is installed here that would serve a model on its own: no Ollama, no llama.cpp; LM Studio is installed but has
no models and is not running.

To use it, install Ollama (or LM Studio) and pull a small instruct model (for example a 1-3B one). Then set
`Bots.LocalModel.Enabled: true`, `Endpoint` and `Model`.

### Tests (`tests/OpenVCO.Integration.Tests/BotChatTests.cs`)
- Parser intents and names.
- Answers checked against the data: the Inferior Pickaxe is at "the Blacksmith in Athens City" (now "Inferior Pickaxe: Blacksmith in Athens City, 80 silver"); Venice is "northwest
  of Athens".
- `ChatBoard` limits and bids, with a fake clock.
- Acquaintance expiry.
- Abstract stories.
- Emote mapping.
- One live test with three full bots in the start town:
  - "hi" gets one answer, in about 3 s;
  - "where can i buy inferior pickaxe?" names the Blacksmith;
  - a wave is answered with a wave;
  - 10 lines in 25 s stay within the area limit.

Local model and memory: `LocalModelTests.cs`, using a stub endpoint on 127.0.0.1. It covers loopback-only endpoints, the
filter, the exact request fields, the cache, timeout, busy and failure fallbacks, a full bot saying the model's line or its
template line, and memory surviving a restart.

### Known gaps
- Bots do not add players to their own friend lists (by decision).
- Bots can't see what a stall sells, so they don't comment on its prices.
- The help-in-a-fight check can't tell which player killed the monster; it thanks the nearest one.
- English only.

## Party summon and friend-list bots (2026-12-13)

### Party summon (`PartyReflex`, `BotPopulation.SummonToLeader`)
- **The command.** "summon" (or "tp") in team chat: "summon", "all summon" / "bots summon", or "<botname> summon" for
  one bot.
- **What the bot does.** Each party bot addressed asks its host to place it next to the leader
  (`BotContext.SummonToLeader`).
- **Placement** (`PlaceNear`, which the FollowSummonSeconds fallback now uses too):
  - Followers enter via normal admission. The opening map is consumed once and bots can follow a captain who
    unlocked the grave. Battlefield followers register their own entry and return route.
  - On land: a slot of its own 2.5 m from the leader, moved to the nearest walkable cell of the leader's walk grid.
  - At sea: 14 m from the leader's ship, on water. Each member gets its own angle.
- **Already close** (same scene, within 12 m): the bot only answers ("I'm right here.").
- **In a fight:** it has been hit recently, a monster is in melee reach, or the party's attack target or the
  monster it is shooting at is alive within 25 m during a fight behaviour (Defend, Grind, Party, Pirate, Guard).
  - It says so in team chat, with wording by persona ("finishing a fight, be right there", "1 sec, killing this", "busy
    sinking someone, hold on").
  - It finishes the fight, then is placed ("Done, here now.").
  - A fight delays the summon by at most 45 s (`PartyReflex.SummonFightLimitSeconds`).
- **The server's fixed playerbots** (`PlayerBots.Count`: Marco, Helena, Diego, Ines): since 2026-12-30 the same summon and the same fetching
  after FollowSummonSeconds, with the same limits (`PartyFetch`, `PlayerBotParties`), while a player is in their party. Ten seconds after it has
  ended (a fight may delay it by 45 s), or when the server stops, they are put back where they were before it and go on with their own work.
  Test: `PartySummonTests.A_fixed_playerbot_is_summoned_fetched_and_goes_back_to_its_place`.
- **Bots of any other BotRunner:** they answer "Coming to you." and follow on foot.
- **Abstract party bots:** none exist in practice. A bot in a team with a real player is kept in the full tier (the LOD
  treats `partyWithReal` as watched), and an invite promotes an abstract bot before it joins. So a summon always finds a
  full bot.
- **Test:** `PartySummonTests.Party_summon_brings_the_bot_to_the_leader_and_waits_for_the_end_of_a_fight`.

### Friend-list bots stay online (`BotPopulation.UpdateFriendKept` / `PromoteFriends`)
Decision (confirmed by the owner): friend-list bots are online **as long as a real player who has them on the 0.70
friend list is online**. They are not online 24/7.

- **Coming online.** Every population tick collects the persistent bots on the friend lists of the real players online
  (at most `MaxFriendBots`, 40). Each such bot that is not in the world:
  - logs in;
  - is promoted to the full tier where its timeline has it (any scene, on top of `MaxFullBots`).

  So the 0.70 friend list shows it online, and the player can whisper it, invite it or meet it. The friend list's online
  flag is "has a session in the world", which is why the bot must be a full bot.
- **While its player is online.**
  - It is "pinned": it is exempt from the presence curve and the `MaxOnline` cap.
  - Its session end is kept 2 h ahead, so it never starts a "logging off" spell and never goes to bed at its
    chronotype's bedtime.
  - The LOD counts it as watched, so it is not demoted even when nobody is near.
- **After the player logs out.** The bot is kept `FriendGraceSeconds` (600) longer. Then it goes back to the normal
  rotation: its session ends within 5-30 min, the LOD may demote it, and the presence curve decides from then on.
- **Ephemeral bots.** A crowd bot a player befriends becomes persistent first (`Befriend`, as before).
- **Settings** (`Population`): `FriendsStayOnline` (on), `FriendGraceSeconds` (600), `MaxFriendBots` (40).
- **Test:** `PartySummonTests.Friend_list_bots_come_online_with_their_player_and_stay_until_after_the_player_leaves`.
  The bot comes online in another scene, the friend list shows it online, it outlives its session end, and it goes back
  to the abstract tier after the grace.

## Arena and battleground bots (2026-12-11)

Instanced PvP waits for opponents. With few real players that wait never ends. When a real player queues or enters such an
activity and no other real player turns up within a short wait, the server now makes **ephemeral bots** to fill the match.
These bots are never saved and are removed when it ends.

### What the 0.70 game has (what is filled)

| Activity | Server | Filled with |
|---|---|---|
| Glory Arena land / sea 1v1 ("Arena land", "Arena sea") | ArenaDirectory solo queue | one rival bot |
| Glory Arena team 2v2 / 5v5 ("Arena team land\|sea [2\|5]") | ArenaDirectory team queue | bot team mates for a player without a full party (new size argument), then a rival bot party of the same size |
| Honor cups (land Thursday 19:00, sea Sunday 14:00; level 100, 5,000,000 fee in the 0.70 rules) | ArenaDirectory.Cups | bot entrants up to `CupFillTo`, entered without fee in the last `CupFillLeadSeconds` before the start |
| Team cups ("Arena cup team land\|sea") | ArenaDirectory.Cups | a bot mate for a solo player, then bot teams of two |
| Roman Arena (everybody against everybody, "European War God" title) | ArenaDirectory Roman | `RomanArenaBots` bots in the arena while a real player is inside |
| Colony sieges (guild against guild in the colony copy, during the declared window) | ColonyDirectory | **mercenaries** on both sides, up to `max(SiegeSideSize, real fighters on that side)` |

Not filled: **port sieges** (SiegeDirectory: an NPC barbette fight in the open sea, not instanced or queued, and any
player can join) and **fleet contention** (open-world guild events). Duels are always between two named players.

### How a bot is made (ArenaDirectory.Bots.cs, BotPopulation.SpawnEphemeral)

* **Level:** the crowd's band rule `BotPopulation.LevelBand` gives the real player's total level plus or minus a range,
  and each bot gets a random level within it. A rival party uses one level per member, taken from that member's band, or
  from the real player's band for a bot mate.
* **Fair fighters on land** (`ActivitySimulator.ShapeFighter`; players' report 2026-12-24, ARENA-01: 140 against 388 health at
  the same total level): after growing, the bot's health and the skill of its weapon are set within `FighterBand` (20 %) of the
  player's, its Medicine and other weapon skills no higher than his, its profession level his (none if he has none), and its weapon follows its skill. Its other skills give or
  take the difference, so the total level stays in the band, except against a player who has little but
  fighting skills (a fist fighter: the bot needs a weapon skill beside its health). This holds for solo, team, cup, Roman Arena and siege bots; at sea
  the bot stays as it grew. Gear is not compared: a bot wears what its silver bought.
* **Growth:** the bot is grown like the crowd's ephemeral bots. A quiet, pinned head-start simulation runs until it reaches
  the target level (`GrowTo`); any overshoot from a quest reward is trimmed. So its skills, its weapon class and its gear are
  what the activity simulator buys and loots on the way: shop weapons, uniforms and hats of its level, and the flagship it
  rebuilt on the way (the same rebuild path as the persistent bots; materials no shop sells come from "other players").
  Nothing later-era is added.
* **Kit:** the bot buys up to 8 of the best shop HP potions with its own money, and leaves home what it has beyond 8 (the weakest first; fighters used to bring up to 23). No repair items are known in the 0.70 data,
  so a ship bot carries none.
* **Login:** the bot logs in next to the player (in the open world) or at the start town. FullBotHost starts it with the
  errand `Arena`: only the PvP behaviours, Defend and Rest remain, so it waits where it was put. Its `KeepFullUntil` keeps it
  from being demoted.
* **Joining:** once all the bots of a fill are in the world, the server queues them or joins them
  (Join / JoinTeam / cup entrants / EnterRoman / colony Visit).
* **Leaving:** when the bot's duty is over (match ended, cup done or knocked out, Roman closed or emptied of real players,
  siege over; after 3 s of grace), it is taken out of queues and `BotPopulation.Dismiss` logs it out. In the abstract tier an
  ephemeral bot is never promoted again (it was before: a dismissed bot came straight back). It is discarded together with
  its account, so it is in neither population.json nor accounts.json.
* **Records:** match history and cup records keep the bot names as opponents, as they would for a player who has deleted a
  character.

### The PvP brain (OpenVCO.Bots/Behaviours/PvpIntel.cs, ArenaBehaviours.cs)

The server gives each PvP bot a `PvpPicture` (an `IPvpIntel` in the bot's memory, under "pvp.intel"). It holds:

* the mode (Solo, Team, Roman, SeaSolo, SeaTeam, SiegeAttack, SiegeDefend) and the phase (preparing or fighting, seconds left);
* allies and foes, each side's leader (the captain, side[0]) and healers (holders of the heal stunt);
* the **focus**: the foe a real ally is attacking, else the weakest foe by HP %;
* the **threats**: foes attacking our leader or healer;
* the **attackers**: foes attacking this bot;
* the siege objective (the colony's spawn point, 25 m).

A bot without intel builds a smaller picture from what its client sees.

* `ArenaPrepBehaviour` (the preparation): stands still and drinks potions to 90 % HP. A siege bot walks to the objective.
* `ArenaFightBehaviour` (land), in this order:
  1. drink a potion below 55 % HP (every 4 s at most);
  2. fall back towards allies, away from foes, below 25 % HP, or in Roman when two or more foes are on it and it is below
     60 % (not in 1v1, where there is nowhere to go);
  3. pick a target by value: low HP %, near, plus bonuses for the side's focus (focus fire), for threats to our
     leader or healer (protect the healer and captain), for foe healers and the foe leader, and for whoever attacks this bot.
     In Roman, a foe with others crowding it costs more (avoid being ganged), and keeping the current target is cheaper (no
     flip-flopping). A gunner steps back when a foe is within 3.5 m (kite).
  4. attack, then use the strike stunts in reach (every 4 s).
  Without a target, a siege attacker marches on the objective and a defender holds it; a defender does not chase more than
  12 m beyond the objective. A Roman bot prowls towards the other fighters.
* `ArenaSeaBehaviour` (sea): learns the range of its guns from the server's notices, circles to bring the target abeam and
  fires broadsides. It rams (US_BUMP) when its hull share beats the foe's by 0.15 within 30 m, and boards (US_HOOK) a foe
  below 40 % hull within 15 m. It opens the range below 30 % hull.
* Scores: PvP behaviours score 1.3 and preparation 1.12, above party following (1.05) plus the brain's hysteresis. Without
  this, a bot mate in the player's party trailed its leader instead of fighting. EvadeBehaviour stays quiet while a bot has a
  PvP picture.
* Strike stunts now also hit the player being fought (`ClientSession.StrikePlayerStunt`): the stunt's damage against the
  target's DF and damage reduction, within SkillReach. Their monster-only debuffs and marks do not apply to players.

### Ideas from mod-playerbots' battleground AI (design only, AGPL code not used)

* **Waiting and active triggers per battleground:** here a preparation behaviour and a fight behaviour, both keyed on the
  picture's phase.
* **Objective nodes and attacker/defender role counts per strategy:** sieges have a side-based role (attack or defend the
  objective, with a leash for defenders). Arenas have no nodes, only knock-outs.
* **Target priority by low health, healer, flag carrier, with attack multipliers:** the value function above. The "carrier"
  becomes the team leader (captain) and the healer, both protected and both preferred as targets.
* **Group behaviours (regroup, follow the leader's target):** the focus is the real player's target, so bot mates fight
  with the player. Retreating falls back towards allies.
* **Different from mod-playerbots:** there is no per-class strategy (VCO skills are not classes), and no pathing graph per
  battleground; arenas are small open floors.

### Configuration (`Population` in config/emulator.json)

| Setting | Default | Meaning |
|---|---|---|
| `ArenaBots` | true | master switch (needs `Population.Enabled`) |
| `ArenaFillSeconds` | 15 | how long a real player waits for real opponents first |
| `RomanArenaBots` | 5 | bots kept in the Roman Arena while a real player is in it |
| `CupFillTo` | 4 | entrants a cup with a real entrant is filled up to |
| `CupFillLeadSeconds` | 90 | how long before a cup's start the bots are entered (a cup waits for bots still being made, at most 180 s) |
| `SiegeSideSize` | 3 | fighters per colony-siege side |

### Tests (tests/OpenVCO.Integration.Tests/ArenaBotTests.cs, need the 0.70 install in VCO_CLIENT_PATH)

Each test runs a headless real client against its own server with a small population. It checks five things:

* the match starts with bots, about 3-4 s after the 2 s wait;
* each bot's level is in the player's band;
* the bots deal damage, score knock-outs or kill;
* there is a result: history, points, a champion, the title or the siege outcome;
* every bot is gone, from the sessions, the population and the accounts, and from the saved files.

The tests: land 1v1 (with a preparation phase, nobody hits before it ends), sea 1v1 (broadsides), 2v2 and 5v5 alone (bot
mates and a bot party), Honor cup, team cup, Roman Arena (bot knock-outs and the War God title), and a colony siege
(mercenaries on both sides, kills, the siege result).

### Known gaps

* Port sieges and fleet contention are not filled (see above). Sea team matches use the same sea behaviour, but no test
  covers them.
* The arena's own heal/repair items: only HP potions are used; no repair item is known in the 0.70 data.
* Mercenaries do not belong to the guild; they count for the guild's side only while the siege runs (`ColonyDirectory.Mercenaries`).
* Bots do not answer chat about the match.
* Equal low-level fighters rarely knock each other out quickly. Each one drinks potions, and a fight gives skill
  experience, so a level-up refills its HP in the middle of the fight. The Roman test weakens one bot and gives them one
  potion each; even then, a knock-out can take several minutes.

## Special skills (2026-12-11)

Every bot kind that fights goes through one component,
`OpenVCO.Bots/Behaviours/BotCombatSkills.cs`. Stunts are sent with `UseUniqueSkill <row>`, the packet a player's
skill bar sends, so the server applies its own rules to them: SP, cooldowns, range, the weapon check, animations,
effects and floaters. A bot only tries a stunt that is in its own UniqueSkill table, at the level it has learned and for
the weapon class it has worn (the `ActionSet` property: 1 axe, 2 falchion, 4 sword, 5/6 gun, 0 bare hands). Stunts that
still don't work, or are passive, are not in its catalog (docs/special-skills.md): US_HEAL/TOXIC/EXCITE (Medicine only
makes potions last longer).

### State and feedback
Each bot keeps a `State` in `Memory["combat.skills"]`:
- the server's `UniqueSkillReload <key> <ms>` script sets the stunt's cooldown;
- a refusal message ("ready again in N seconds", "needs N SP", "not holding the weapon", "no ram fitted", "too far
  away"...) backs that stunt off;
- it counts stunts, potions, refusals (`SpRefusals` should stay 0), spared targets, area uses and ammunition switches.
  Tests and diagnostics read these counters.

### Land: `Fight(c, FightPicture)`
The caller builds the picture: `Pve(c, monster)`, or `PvpFight(c, player, heals, kiting)`. Priorities, in order:
1. **Survive** below 40 % HP: Defensive Stance (axe, standing still), or Hammer when the fight is tough.
2. **Interrupt**: Hammer (US_FOUNDRY4) on a healer. The server now stuns players too: buff BF0553 for 3 s, 20 % + 5 %
   a level, reach 12, the same PvP checks as an attack.
3. **Area** (PvE, 2 or more enemies within 6 m): Tornado Slash (route active, 200 SP), Soul of Sabre (3 or more
   attackers), Defensive Stance.
4. **Spare trivial targets**: a target at 25 % HP or less, 8 or more levels below the bot's range, or one that takes 2.5
   blows or fewer, gets plain swings.
5. **PvP burst** on a target at 35 % HP or less: the ultimate, Sniping or a strike.
6. **Guns**: Wounding Shot when kiting or as the opener, Holy Gun in a long fight, Sniping (30 SP) as the filler.
7. **Tough fights only** (a boss, 2 or more enemies, many blows left, or the top of the bot's range):
   - the opener strike (its debuff), with the target marked for 18 s;
   - stances: Fury Slash, the axe stance when hurt, Launch Stab only before Sword Dance with 300 SP;
   - the ultimate on a target still at 35 % HP or more.

**SP budget (`Reserve`)**:
- in PvP, 100 SP stay back for Hammer;
- in a tough fight, 200 SP stay back when the ultimate will be ready within 25 s.

### Potions (`Sustain`)
- **HP potion** below 55 % HP in PvP, 45 % in PvE and 35 % out of a fight.
- **Choice**: the smallest potion that covers 60 % of the missing HP. Instant potions are kept for emergencies (below
  30 %).
- **Healing on**: no potion while `HealCondition` is on, unless in an emergency.
- **SP potion** in a tough fight when the SP is below the cheapest stunt and `FreshCondition` is off.
- **Gap**: 3 s between potions.
- **Arena bots**: they call Sustain with `hpPotions: false`, because their own `PvpTactics.DrinkPotion` handles HP.

### Sea: `Sea(c, SeaPicture)`
In order:
1. **Cannonballs**, every 8 s at most: chain shot on a target that flees, canister when boarding, armour piercing
   otherwise. The factors come from seanpcs.json `Ammunition`. The bot selects with a left click on bag view 9, as a
   player does. The player's autopilot leaves the ammunition alone.
2. **Combat repairing** (US_SHIPBUILDING3) below 50 % hull in a battle.
3. **Full Speed** while retreating.
4. Only once the bot has fired on the target (so the server has a sea target):
   - **ram** within 16 m when its hull is above 40 %, and either 10 points above the target's or at least 60 % against
     an NPC ship (ramming hurts the rammer too);
   - **grapple** within 22 m when boarding, or when the target is at 40 % hull or less, with the bot's own hull at 50 %
     or more and at least half its crew;
   - **Pursuit** when the target flees;
   - **Alert** below 70 % hull.

### Callers
| Caller | Uses |
|---|---|
| `Fighting.Engage` (grind, quests, party bots, population full bots, FullBotHost) | Pve + Sustain + Fight |
| `PartyBehaviours` Retreat | Sustain |
| `CombatStunts` | a thin facade over the component |
| `DuelBehaviour` | PvpFight |
| `ArenaFightBehaviour` / `ArenaSeaBehaviour` (the arena agent's code) | Strike, Sustain(hpPotions: false), Sea |
| `PirateBehaviour`, `SeaEvadeBehaviour` | Sea |
| the player's autopilot `SeaBattleBehaviour` | Sea (repair, Full Speed and ram only, below 50 % hull) |

The old test bots (`BotDirector`) send raw packets with temporary level-1 characters and use no stunts.

### Learning and simulated kill speed (`ActivitySimulator`)
- **`LearnStunts`** follows the server's rules (`ClientSession.StuntSkillNeeded/StuntLevelCap`):
  - stunt level L needs skill 6L-5, at most one level a key per visit;
  - the price is 300 times the next level, paid only when the bot has twice the price.
  - Weapon stunts are learned in the order X1, X3, X4, X2, then the sea and ship stunts, Hammer and Medicine.
- **`StockPotions`**: 5 lasting HP potions, plus 2 SP potions once the bot knows a stunt for its fighting skill. Only
  items sold in shops, and only from fighting skill 10.
- **Kill time**: `StuntDamagePerKill` turns the SP regained during a fight into stunt blows (Sniping: 30 SP and
  6 s each). It is capped at 25 % of the monster's HP, a modest speed-up in this slow 2007 game.

### Tests
`tests/OpenVCO.Integration.Tests/BotCombatSkillsTests.cs` (needs VCO_CLIENT_PATH):
- **Crab group**: a sword bot among the crabs opens with Tornado Slash and drinks a potion. On a single tough target
  it plays its rotation (opener, then Sword Dance). No stunt is refused for SP.
- **Duel**: two bots duel. A hammers B (the healer), opens and bursts with the ultimate, and both drink potions.
- **Ship**: a bot ship loads armour-piercing shot, repairs under way and rams the pirate.

### Known gaps
- **Tornado Slash** is a route active: only bots on that route have it.
- **Wounding Shot's hold** and the strike debuffs land on monsters only (server).
- **Thresholds** (blow estimate, 45 %/55 % HP lines) are estimates [estimate], not 0.70 data.
- **Arena brain**: PvP kiting and the choice of healer target come from the arena agent's `PvpIntel`.

## Pets (2026-12-13)

Bots keep pets under the players' rules (docs/pets.md), through the same words a player's client sends.

| Part | Full tier (`OpenVCO.Bots/Behaviours/PetBehaviours.cs`) | Abstract tier (`Population/ActivitySimulator.Pets.cs`) |
|---|---|---|
| Who | persona interest (`BotPets`): adventurer .7 (keeps 2), grinder .6 (2), socialite .5, gatherer .4, trader .35, crafter .3, pirate .2 (1 each); a persona's own "Pet" weight wins | same interest; on average one taming per 6 online hours at interest 1 [estimate] |
| Taming | `PetTameBehaviour`: needs 2,000 silver; picks the nearest tame place of a tier up to 1 + total level / 20 (atlas `TameSpots` from pets.json); buys 40 capture foods (+ kits, skill books when rich) at the nearest Pet Merchant, travels there, walks within 6 m of a "Tamable ..." animal, right-clicks the food and sends `UseTo 3 <slot>` with the animal as target, stands still; on "breaks free" tries again (5 tries) | a species of the same tier, the foods paid, whistle with a new pet (`PetCatalog.Create`) into the bag |
| Care | `PetCareReflex` every 3 s on land: calls the first whistle's pet outside the towns and recalls it (`PetCmd Pet_Dismiss`) in a settled town (`BotPets.KeepsInWhistle`: a city, dock or building, not a beach or bandit camp; rc10: a bot's Killer Bee by the Athens Port arrival point read as a wild monster), sets `PetRecover 40 64 0`, feeds below 50 satiation, a kit below 64 health, loyalty paste below 40 | the pet out while the bot is online: fed (one food a minute, paid) when it can afford 4x that, else hungry (-1 loyalty per 5 min) |
| Growth | the server's (1 EXP a minute, fight EXP) | 1 EXP a minute, L x 12 + 6, +10 loyalty a level; HP follows the level |
| Skills and modes | learns the books it carries (Alert, Frenzy, Yelling for stall keepers, Treasure Hunting for adventurers) and puts them on the pet bar (`csAddAutoSkill`); `PetCmd Pet_Defend` while grinding/defending/questing/digging, `Pet_Follow` otherwise | - |
| Seen by players | pets follow their bots outside the towns and fight beside them; a promoted abstract bot brings its whistles and calls its pet once it leaves town | - |

Pets are NPC-category entities for the bots (`Entity.Category`: a creature model with `PetLevel` is not a monster), so
grinding bots never hunt other players' pets.

## Activity coverage (2026-12-12)

Which bots do each thing a 0.70 player does, whether they do it through the player's rules, and the evidence. Bot kinds:
**Abstract** = the population's simulated characters (\`ActivitySimulator\`, real \`CharacterRecord\`s changed through
\`RecordProgress\`, no session); **Full** = network bots that log in through the protocol (\`PersonaBrain\`, promoted
population bots and \`BotRunner\` bots); **Crowd** = ephemeral characters made for a town, an arena, a cup or a siege
(\`BotPopulation.SpawnEphemeral\`, full-tier brains). "Rules" says whether the bot pays and earns what a player would.

Interests are spread by persona (\`PursuitInterest\` in \`OpenVCO.Bots/Behaviours/PursuitBehaviours.cs\`, used by both tiers):
treasure hunting adventurer .8, pirate .5, grinder and gatherer .3, socialite .2, trader .15, crafter .1; exploring
adventurer .8, pirate, socialite and trader .3, grinders, gatherers and crafters not at all; fishing (full tier) gatherer .7,
others .05-.2. Records are taken to an identifier five at a time (an art treasure at once). A persona's own
weight of the same name wins.

| Activity | Abstract | Full | Crowd | Rules | Evidence |
|---|---|---|---|---|---|
| Talk / Visit / Deliver quests | yes | yes | - | player's (quest book, rewards via \`QuestRewards\`) | \`ActivitySimulator.FinishQuest\`; \`QuestBehaviour\`; BotQuestPvpTests |
| Kill quests (land) | yes, kills fought one by one (\`KillOne\`: damage, death risk, loot) | yes | - | player's | \`DoQuestObjective\`; BotPursuitTests.Abstract_quests_fight_their_kills... |
| Kill quests (sea) | yes, ships sunk one by one if the ship can (\`SinkOne\`) | no | - | player's (estimate of reach) | \`KillTargets\`, \`SeaReach\` |
| Bring quests | yes: carried, hunted from the quest's drop table, or bought in a shop (never conjured) | no | - | player's | \`BringItems\`, \`DropPrey\` |
| Earn / Skill / Level / Rank quests | yes (checked on the record; US_ skills count as players') | no | - | player's | \`QuestDoable\`; BotPursuitTests (level step) |
| Guild-route tasks (Adventurer, Merchant, Labour, Ares) | yes, the same quest kinds by category; tallied \`quest:<Category>\` | Talk/Visit/Deliver/Kill ones | - | player's | 30-day report |
| Event quests and event turn-ins | yes, only inside the event's window; turn-ins once per day/month/event as the data says, event monsters fought | no | - | player's (\`EventTurnIn\`) | \`FinishEvent\`; BotPursuitTests.An_abstract_fisher_turns_in... |
| Choice-reward quests | yes (\`QuestRewards.Chooser\` by sex, route, skills) | yes | - | player's | \`FinishQuest\` |
| Colony quests, instance quests | no | no | - | - | gap |
| Treasure pieces | land kills of level 5+ (1 %), sunk ships (3 %), flashing places at sea (1-3, rest 24 h) | from the server's own drops | - | server's rates (\`treasures.json\`) | \`OnLandKill\`, \`OnShipSunk\`, \`FinishExplore\` |
| Treasure map put together | yes, at the Barcelona Treasure Hunter, 1,500 x pieces^2, level rolled by the server's rule (\`TreasureRules.RollMapLevel\`) | no (a full bot's pieces wait) | - | player's (same code) | BotPursuitTests.An_abstract_treasure_hunter... |
| Map read by an authenticator | yes, 200,000 | no (unread maps wait) | - | player's | \`ReadMapAt\` |
| Dig (Explore hints, guardians) | yes, guardians fought with \`KillOne\` | yes: uses the map, walks to the mark, \`/explore\`, follows the compass hints, fights the guardians | - | player's | \`TreasureHuntBehaviour\`; BotPursuitTests.A_playing_bot_reads_its_map... |
| Art treasure / discovery authentication | yes, at the nearest identifier | yes (\`AppraiseBehaviour\`, option 690) | - | player's (\`DiscoveryBook.AuthenticationWorth\`, art values) | both treasure tests |
| Discoveries at sea (Explore) | yes, cruise to a world-map glitter of its grade, \`DiscoveryBook.ExploreChancePercent\`, logbook item, Navigation XP | no | - | player's formula | BotPursuitTests.An_abstract_explorer... |
| Land creature discoveries | yes, first kill of a creature with a record | from the server | - | player's | \`OnLandKill\` |
| Celebrity list (discoveries) | the records count | same | - | - | \`AskTreasureList\` ranks \`Discoveries.Count\` |
| Felling, mining, planting, collecting | yes | yes (tool bought in a shop) | - | player's | \`AccrueGather\`; \`GatherBehaviour\`; BotEconomyTests |
| Fishing | yes (net from the shipyard) | yes (\`FishBehaviour\` → Harvest script; buys a net on the shipyard item tab, view 17, option 120, \`ToolShops\`) | - | player's | BotPursuitTests.A_fishing_bot_without_a_net... |
| Crafting (sewing, foundry, alchemy, smelting, timber) | yes, own materials | yes | - | player's | \`AccrueCraft\`; \`CraftBehaviour\` |
| Shipbuilding / ship rebuilds | yes | yes | - | player's | BotShipRebuildTests |
| Trade routes | yes (market model) | yes | - | player's prices | \`TradeBuy/TradeSell\`; \`TradeBehaviour\` |
| Stalls / auction | yes (listed goods), players' stalls bought from | yes (\`StallBehaviour\`, \`BrowseStallsBehaviour\`) | - | player's | PopulationTests stalls |
| Sea fighting (pirates, patrols, smugglers) | yes (\`SeaHunt\`) | yes (\`PirateBehaviour\`) | - | player's | \`AccrueSea\` |
| Sea bosses | when the band allows (\`SeaNpcs\`) | no | - | estimate | gap for full tier |
| Sailing exploration | Voyage and Explore | sailing in trade/pirate runs | - | - | - |
| Nobility titles | yes (errand) | no | - | player's | \`RunErrand\` |
| Guilds | yes (\`Population.Guilds\`) | members chat | - | - | PopulationTests |
| Guild wars, sieges | no | no | sieges filled | siege rules | \`ArenaDirectory.Bots\` FillSieges; gap for guild wars |
| Colonies | no | no | - | - | gap |
| Arena 1v1 / team | yes: a match against another abstract character of the band, \`ArenaDirectory\` points and silver, history entry | yes (\`ArenaFightBehaviour\`, \`ArenaPrepBehaviour\`, \`ArenaSeaBehaviour\`) | rivals, team mates | arena rules | BotPursuitTests.An_abstract_arena_match...; ArenaBotTests |
| Honor / team cups, Roman Arena | no | yes | cup entrants, Roman Arena | arena rules | ArenaBotTests |
| Open PK | no | pirates with AttackPlayers at sea; others evade | - | PK rules | BotQuestPvpTests |
| Duels | no | yes (\`DuelBehaviour\`) | - | - | BotQuestPvpTests |
| Instances (Hurricane Island, Maya) | no | party bots follow a leader in | - | entry checks skipped for summoned party bots | gap |
| Teaming with players | - | yes (\`PartyBehaviour\`, \`FollowBehaviour\`) | - | - | PopulationTests party bots |
| Taming a pet | yes: persona interest x online time, a species of its level's tier, the capture food paid at the Pet Merchant price, whistle with the pet in the bag (`ActivitySimulator.KeepPets`) | yes (`PetTameBehaviour`: buys the food at a Pet Merchant, walks to the tame place, uses the food on a "Tamable" animal, stands still, retries) | - | player's (docs/pets.md) | BotPetTests |
| Keeping a pet (feeding, health, loyalty, growth) | yes: out while online, 1 EXP a minute, fed for silver or hungry and less loyal | yes (`PetCareReflex`: whistle, `PetRecover`, `PetCmd Pet_Feed`, kits, loyalty paste) | - | player's | BotPetTests |
| Pet skills, modes in fights | no | yes: skill books bought and learned, put on the pet bar; Defend while fighting, Follow otherwise; Yelling for stall keepers, Treasure Hunting for adventurers | - | player's | `PetCareReflex` |
| Healing others | no | no | - | - | not in the 0.70 server yet |

### What players see

* Treasure hunters standing at the Treasure Hunter in Barcelona and the identifiers (tavern keepers, adventurer alliance
  masters) when the activity is placed there; diggers in the suburbs at the treasure spot (the abstract Dig activity is placed
  on the spot; promoted, it becomes \`TreasureHuntBehaviour\`).
* Fishers on their ships off the docks (\`FishBehaviour\`), with a net bought at the shipyard.
* Explorers at sea on the world map near their port.
* Arena matches of abstract bots in the arena history (\`Systems070Directory.RecordMatch\`, live matches only) and their
  points on the arena ranking; discoveries on the celebrity list.

### 30-day report

\`BotPursuitTests.Thirty_day_population_takes_part_in_every_activity\` (96 abstract bots, 0.70 data) writes
\`%TEMP%/openvco-activity-coverage.txt\`: per activity and outcome the number of bots, the times and the personas, and the
progression (level gain, silver, deaths). Run of 2026-12-12 (seed 7373, 431 s):

| Activity / outcome | Bots (of 96) | Times | Personas |
|---|---|---|---|
| Quest (all kinds) | 96 | 9,334 | all; Kill 88 bots, Bring 86, Event quests 59, Adventurer 96, Merchant 90, Ares 96, Labour 25 |
| Grind / SeaHunt | 82 / 27 | 10,360 / 2,279 | sea: adventurers and pirates |
| Gather / Craft | 51 / 38 | 5,103 / 5,507 | gatherers, crafters, adventurers, some socialites and traders |
| TradeBuy / TradeSell / Voyage | 54 | ~7,500 each | traders, gatherers, crafters, adventurers |
| Auction | 83 | 4,826 | all but pirates |
| Arena (matches between two bots) | 95 | 1,364 (1,359 wins = 1,359 losses) | all |
| Event (turn-in when the catch/articles are carried) | 96 | 5,978 | all |
| Explore at sea / discoveries | 55 / 96 | 1,033 / 1,483 (+ creatures) | explorers: adventurers, pirates, socialites, traders |
| Flashing places / map pieces | 50 / 96 | 337 / 2,389 | |
| Maps put together / read / treasures dug | 68 / 2 / 67 | 210 / 2 / 201 | grinders and pirates most (they kill most) |
| Appraise (identifier errands) | 94 | 487 errands, 3,731 records | all |

Progression: total level gain min 100, median 157, max 208; silver median 3.3 M; 183,506 kills, 8,757 quests, 1,117 deaths
(0.6 %), 79 sinkings; 1,638 discoveries; every bot reached a noble title.

### Known gaps

* Full bots do not put map pieces together or have maps read (abstract only); a full bot with an unread map waits.
* Telescopes are not in the 0.70 data: only grade 1 sea discoveries are reachable, by both players and bots.
* No bot kind does colonies, guild wars, instances on its own, taming or healing others; the abstract tier has no PvP
  beyond arena matches.
* Sea kill quests in the abstract tier use an estimate of what the ship can sink (2 + Sea Battle / 2 levels).
