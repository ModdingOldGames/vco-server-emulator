# PvP, sea battle, exploration and events (server rules)

What the emulator enforces for player-versus-player fights, ship battles, exploration, story and event quests, and where
each rule comes from. **[2007]** = documented by a 2007 source, **[client]** = read from the 1.21 client install,
**[server]** = a number or detail chosen here because no source documents it. All numbers live in
`data/game/rules.json` → `Pvp` (class `Data/PvpRules.cs`; defaults apply when the section is absent).

Sources:
- Official 2007 site, archived: `voyagecenturyonline.com/faq.php` (PK, prison, pirates), `battle.php` (sea battle kinds),
  `basic_operation.php` (Ctrl+click force attack).
- GameFAQs, VKen85, *Voyage Century FAQ v0.20* (2007): exploration with sailors, telescopes, authentication.
- Voyage Century Wiki (fandom), *List of rams*, *Grapple*, *Ram* (later versions; names match the 1.21 namelist).
- Client: `namelist.idres` (PK Switch, Ramming, Grappling, Jailer, prisons, discovery logbooks, May Day NPCs),
  `ini/window/objstate.ini` (state icons PK, LandProtect, SeaProtect, Bumping, telescope), `wn_3dwnd.dll` strings
  (`PKEnable`), `finding_*.ini` (discovery catalogue), `task.ini` (story steps), `Tasks.ini` (May 1st / Christmas).

## Land PvP

| Rule | Value | Source |
|---|---|---|
| PK switch: a captain must turn it on to attack players (`PKSwitch [0|1]`, `/pk`); property `PKEnable` drives the client's PK state icon | on/off | [client] property name and icon; requirement [server] |
| An attack is a click on a player with the switch on, a Ctrl+click (non-zero option byte of 0x08 [assumption]) or any click in a duel | | [2007] "hold CTRL and left click" |
| Forbidden scenes: cities, docks, taverns/prison/church/yard (suffix 1/2/4-7/11/12), prologue, test Athens | | [2007] "city, port and etc." |
| Open scenes: suburbs, islands, instances, offshore waters, the high seas | | [2007] |
| Newbie protection: total skill level below `ProtectedBelowLevel` cannot attack or be attacked (no state icon: `LandProtect`/`SeaProtect` are the client's timed item buffs - Protective Card, land monsters do not attack first; Protective Flag, NPC pirates do not rob - not the newbie shield [RESEARCH_GAPS_ANSWERS Q4, client OBJSTATE.INI/Suspend.ini]) | 20 | [2007] "below certain level"; value [server] |
| Team members cannot attack each other | | [server] |
| Reach melee / shooting | 3.5 / 14 units | [server] |
| Attacking an ordinary (Blue, notoriety 0) player turns a Blue attacker **Pink** (notoriety 1); an attack on a Blue player of lower reputation costs 5 % of the reputation difference; attacks on Pink/Red players cost nothing. `Confess` / `/confess` next to a priest (1,000 silver [server]) clears a Pink name at once | 1 | [research 6.1: 17173 zt2-1, 2005 CN, high] |
| **Resipiscence** (Command window fun31, command `Resipiscence`): a Pink captain who keeps still and is not attacked for `ResipiscenceSeconds` is Blue again; a move (0x12/path, OnMoveRequested, or drifting more than 0.5 m) or an attack (MarkAttacked, monster misses included) interrupts it; a Red name is refused. Property `ResipiscenceT` (U32, appended to properties.json) carries the seconds left for the 0.70 state icon | 180 s | [client] 0.70 Suspend.ini [Resipiscence1] "turn the pink name player back into blue name state in 3 minutes ... stopped if the player moves or be attacked"; OBJSTATE.INI ResipiscenceT |
| Killing an ordinary player makes the killer **Red** (notoriety 2); a Red killer gains +1 per further Blue victim; killing Pink/Red players adds nothing | 2 / +1 | [research 6.1, high]; the 2007 English FAQ only says "notoriety increases" |
| Reputation on a kill: 3 % of the victim's reputation is destroyed, then 5 % of the rest goes to the killer (replaces the knock-out loss and the old pirate-hunter reward) | 3 % / 5 % | [research 6.1, high] |
| Land PvP victim can lose one eligible bag stack to the killer unless protected by Guardian Spell. Teleport Back returns the victim to the last port | | [2007] "the item on the character will drop"; one article, into the killer's bag [server] |
| Killing a notorious player grants the ordinary reputation transfer without increasing notoriety | See transfer above | [server] |
| Reward on a player's head (`OfferReward <name> <silver>`, `/bounty`), paid to whoever kills him, lasts until he dies | min 1000 | [2007] |
| Notoriety fades one point per `NotorietyDecayMinutes` online | 120 min | [server] |
| Pirate (wanted) at notoriety ≥ `PirateAtNotoriety` | 3 | [2007] "wanted by a country"; value [server] |

### Guards and prison

* Where town guards stand (CityGuards town posts, docs/research/town-guards.md) a marked captain who walks in is warned
  and taken by the guards when they see him (sight, pursuit, the arrest on the lethal shot) **[owner decision 2026-12-21]**.
  Elsewhere entering a guarded scene (city or dock) with notoriety > 0 gets the captain arrested: notoriety is cleared, PK is
  switched off and he is taken to the prison (`PrisonScene` 1024005 *Athens Prison*, the only prison scene in the client;
  the namelist names country prisons that have no scene) **[2007]** "notorious … attacked by NPC and put into prison".
* Term = `PrisonMinutesPerMurder` × murders² minutes, murders = notoriety − 1 (Red 2 = one murder; a Pink name gets the
  base 120) **[2007]** "at least two hours … squared", research 6.1 "2h × murders²"; at most `PrisonMinutesMax` = 480
  minutes (8 hours online, reached at two murders; 0 = no cap) **[Reborn, 2026-12-26: meant to be played alone]**. A longer
  term from before the cap is brought down to it on the prisoner's next tick. Bots serve by the same rule.
* The term is served in **online time** (`CharacterRecord.PrisonSecondsLeft`, counted down by `TickPrison` from the game
  time between ticks, at most a minute at once): logged out, nothing is served **[BBO 203 help EBookInfo.ini line 78
  "online hours"; adopted 2026-12-19, see docs/research/bbo-combat-instances-rea.md]**. A legacy absolute deadline
  (`PrisonUntil`) is converted into what was left of it on the first tick.
* No jailbreak: the first Chinese version had rats in the prison whose teeth pried open a drain grate, a way out through the
  sewers **[period 2005: Sina "Prison system", 2005-04-26, and Snail's own FAQ]**; the BBO help repeats it. 0.70 has only the
  names left (Underground Rat, Big mouse, Mouse Tooth; a prop model 4001550 placed in no scene): no creature, no numbers. Not
  implemented.
  The amity factor the FAQ mentions is not modelled in the term.
* **Nation amity** (`CharacterRecord.NationAmity`, docs/sea-combat.md 4d): attacking a nation's ships at sea lowers amity
  with that nation; with negative amity and no notoriety, entering a guarded scene of that nation's port gets the captain
  arrested the same way (base term), and the nation is friendly again (amity 0) **[2007]** woniu xszd_7 / hhcs_10.
  Attacking a patrol or frigate (a city fleet) earns notoriety like PK (0.70 Suspend.ini Other_000010503). A ship that struck
  first may be fought off at no cost (docs/sea-combat.md 4d) **[owner, 2027-01-01]**.
* Nobody is arrested at sea. The high seas map 1000001 ends like a city scene, so a marked captain was arrested about a second
  after every return to it; no source knows that, and it is gone since 2027-01-01.
* While imprisoned links, sailing and GoHome are refused ("The iron door is locked"); when the term ends the guard lets
  the prisoner out into Athens City. `/release` is the GM pardon. Nobody walks into the prison: no scene link leads
  there (only the guards do), its Iron Door only leads out.
* A party bot does not follow its captain into prison (Soldier96 2026-12-26: it was placed beside him at the scene change):
  it waits outside, stays in the team, says so once, and is brought to him when he is let out. A bot found in the prison
  without a term is let out. Summon answers that nobody gets in **[server]**.
* A pet does not go to prison either: hunger ran on beside a prisoner, and a freshly tamed pet left out ran away for good after
  about 5.5 hours. The arrest calls it back to its whistle and says so, a login in prison does the same for a pet still out, and
  no pet can be called there. After the release the whistle calls it as usual **[server, 2026-12-26]**.
* On arrival in prison (also at a login) the minutes left are said again, as the arrest's own line goes by behind the
  loading picture.
* The Arrest Warrant (DJ003196: red name and notoriety > 9, one hour) and the Merchant Alliance's most Wanted (DJ007406)
  are port-holder order items the server does not have: not implemented.
* Pirates are not arrested in their haven (`PirateHavenGroups`: Tortue) **[2007]** "pirates have their own cities".

### City guards at the suburb gates

(`Data/CityGuards.cs`, `Sessions/ClientSession.Guards.cs`; backlog GUARD-01, rc8 tester "no Guard NPCs with high health
at the Gates and patrolling".)

* Where: each walk-in gate from a city (or, as at Athens, its dock) into its suburb gets two **Guards** beside the arrival
  and two **Soldiers** `GuardPatrolDistance` (18 m) further along the road, moved to the nearest open walk-grid cell;
  none in the safe groups or the pirates' haven (gates whose link is named "... Suburb": 100 guards in all). The Guards
  hold their posts; the Soldiers walk about theirs (World.Wander). Monster ids 890000 up.
* Who they set on: a captain with notoriety > 0 (Pink or Red; a pirate is left alone at Tortue) or with negative amity
  with the city's nation, within `GuardSight` (16 m) and in line of sight. "Halt, in the name of the law!"
* They fight with the musket: the Musket (4000191) in the right hand, long-gun action set 6 (the NPC rigs' wait6 stance and
  attack6 shots), shooting from `GuardShotReach` (10 m, the players' gun reach less a little) instead of walking up.
* A guard's shot that would knock the captain out arrests him (`ArrestedByGuard`; the prison term above; for an enemy of the
  nation the amity goes back to 0 as on entry). Since 2026-12-26 he falls as in any defeat and lies there; a window gives the
  reason and the term, and its button "To the prison" (or the one beside the minimap, `GoHome Dead`) takes him there, after
  `ArrestWaitSeconds` (60) the guards do **[OpenVCO]**. The term is set and saved at the fall, so a teammate's revival, a
  logout or another scene is no way round; the time he lies there is not served; no reputation is lost. The 2007 FAQ only
  says "attacked by NPC and put into prison", the 0.70 client has no text or window for it, and neither BBO character was
  ever arrested. The guards at a gate without town guards still take him at once, with the same words.
  Honest captains are never attacked.
* Attacking a guard turns the attacker's name pink, also with a blow that misses: against a player the attack counts from the
  click, not from the first hit (`OnAttackInitiated`) (as attacking a city fleet at sea does, Suspend.ini Other_000010503),
  and a guard pays no experience, silver or spoils. Playerbots never pick a guard as prey (Fighting.IsCityGuard).
  Only the force attack does it: a special skill picks its enemy itself (the nearest, or all around) and passes over the
  guards unless they are after the captain already or he is force-attacking that one. Before 2026-12-26 a skill used beside
  a guard struck him (Soldier96: arrested at once). A party bot in the Guard role no longer draws the guards' aim off its
  captain, which got the bot itself arrested.
* Evidence: 2007 FAQ "notorious … attacked by NPC and put into prison" **[2007]**; the 0.70 namelist ranks Guard, Soldier,
  Imperial Guard, Intern/Picked Guarder and "Special Fire Gun for Guards" **[high: names]**. No 0.70 scene places a
  guard, so the gate posts, level 80, sight and respawn are **[estimate]** (`PvpRules.Guard*`, `CityGuards` switch); HP
  10,000, attack 1,000, defence 1,250 are BBO's live guards halved **[bbo-live / 2, owner decision 2026-12-21]**. Each city has one soldier
  for gates, posts and patrols: the one BBO shows there, else the one of its culture (`GuardLooks`,
  docs/research/town-guards.md "Looks"); all carry the musket, as the owner asked ("guards should hold a rifle"), except the Korean soldier, whose model has a pike.

### Town guards

(`CityGuards.InstallTownPosts`, owner decision 2026-12-21; full notes in docs/research/town-guards.md.)

* The BBO live posts of the cities and docks (generated/guards.json): 347 guards in 41 towns, 23 posts skipped where our
  map does not fit (no open ground, in an exit with no room beside it, on an NPC or another guard).
* Every guard (town and suburb) is talked to by an honest captain: SelectState 23 (talk cursor) and a short guard line
  on click; a marked captain, or one the guard fights, gets SelectState 1 and his click attacks. An honest captain's force
  attack (Ctrl+click) attacks a guard and turns his name pink.
* Sight `GuardSight` 16 m, pursuit `GuardPursuit` 24 m, leash `GuardLeash` 30 m from the post (then it walks back and
  sets on nobody until it is home) **[estimate]**.
* Marked bots keep out of guarded towns (routes round them, and leave one they stand in).

### Duels

`Duel <name>` (or whispering "duel" to a bot) sends a `ShowQBox` whose yes/no commands are `DuelAnswer 1` / `DuelAnswer 0`.
Duels work on land in any scene except the prison and the prologue (also in cities), ignore protection and notoriety,
last `DuelSeconds` (180), are forfeited beyond `DuelLeash` (60 units) and end when a fighter would drop to 0 HP — he keeps
1 HP and the winner is announced. **[server]** (the client has *Duel*/*Knights' Duel* strings but no documented flow).

## Sea battle

* Broadsides at player ships use the same arc, range and reload rules as at sea NPCs; damage lands as hull, sail and
  sailor losses; sinking a player is a kill (notoriety, bounty) and the victim's ship is recovered in his last port.
* **Ramming** (special skill `US_BUMP`, offshore): needs a ram fitted; damage = ram force (`S/BumpPower`, wiki *List of
  rams*: 20-40) × (1 + speed/4) × (1 + 10 % per skill level); 10 % recoil on the own hull; reach 18 units; the client's
  `Bumping` state is set for 2 s. **[2007]** "damage depends on the speed of your ship"; formula [server].
  The ram is a charge, not an instant hit (`ClientSession.SeaRam.cs`): "Ramming speed!", the helm is held and the ship
  sails at the target at `RamChargeSpeedPercent` (160 %) of cruise (bow round first under 40 % sail while the target is more
  than 40 degrees off the bow), turning at `RamTurnPercent` (200 %), gathering way in
  `RamAccelerationSeconds` (0.8 s), re-aimed every 0.15 s, through the manoeuvre planner (sea mask and land as any route);
  the blow lands when the hulls meet (docs/sea-combat.md, Hull sizes; at least `RamContactDistance`, 7 units), with the SpecialEffect `bump` on the rammed ship and
  `Bumping` 1 on the rammer, then she sheers off `RamRecoilDistance` (3) and the helm is free after `RamRecoilSeconds`
  (1.5 s). No contact in `RamChargeSeconds` (10 s), land in the way or the target gone: the ram misses. An order given
  during the charge is sailed after it. Numbers [estimate]; damage still from cruise speed.
* **Grappling** (`US_HOOK`, offshore): needs a grappling hook; reach 25 units (or the hook's `GrappleRange`); a boarding
  of up to 5 rounds in which both crews lose sailors in proportion to their healthy crew and Sea Battle level; a crew
  that drops to 0 is beaten (NPC sunk with salvage, player ship lost). **[2007]** "both sides will lose sailors"; numbers [server].
  The hooks fly first (SpecialEffect `hook`, SeaEvent `Grapple`: the client strings rope lines between the rails), then
  both ships are hauled together over `GrapplePullSeconds` (2.5 s), each covering half the gap to `BoardAlongsideDistance`
  (6 units) on a straight pull that keeps her heading; the boarding fight resolves when they lie alongside [estimate].
* Rams and hooks: 10 rams (wiki levels, forces, prices, ports) and 10 grappling hooks (namelist names, stats of the ram
  of the same level [low]) are generated items (`GoodsType` Ram/Hook); shipyards sell the level-1 pair everywhere and the
  rest in the wiki's ports; buying one at the shipyard fits it, right-clicking one in the bag fits it in port.
* Sinking is recoverable **[2007]** "the ship will not disappear, but the ship durability will drop to 1": the ship keeps
  her cannons (`LoseCannonsOnSinking` false), survivors man her (`SurvivorPercent` of the crew limit when no sailor is
  left), and a captain who cannot pay the repair of a wreck gets it patched up to `EmergencyRepairPercent` (25 %) for
  whatever silver he has.
* The open ocean (scene group 1000) is sailed as sea even though its scene INIs carry no SEA flag, and PK is open there.

## Defeat and return

* Land monsters retain targets within 14 m. A normal hit requires arrival within 2.5 m and a clear
  line on mapped walkable terrain. Chase speed (3.5 m/s) is a server estimate. Scripted area attacks
  have separate rules.
* The 0.70 handbook (resource/ini/window/ebooktask.ini, lines 974 and 1031–1037) sends a defeated
  captain or wrecked ship to the last port visited. Reborn waits for the player to click Teleport Back
  beside the minimap. Bots return automatically. Logging out while defeated saves the return destination.
* [17173's rules](https://hhsj.17173.com/zt/zt2-1.htm) give a 3% reputation loss for death and a further
  transfer of 5% of the remainder for PvP. Reborn applies this once on defeat, excluding guild wars. A non-PvP sinking retains
  the separate 1% setting [server estimate]. There is no automatic XP, silver or cargo deduction.
  [Snail's FAQ](https://vc.woniu.com/2j/faq.htm) describes goods recovered from NPC wrecks. It does
  not establish how much cargo a player lost. Land PvP item drops are described above.
* At port Reborn restores full HP after land death and leaves captain HP unchanged after sinking
  [server estimates]. Ship durability returns to 1 [2007 FAQ quoted above]. In-place party resurrection
  is separate. A qualified teammate nearby at PvE defeat has 20 seconds to revive the captain [server].
  Reborn uses 20% of maximum HP from the 0.70 Suspend.ini skill tooltip. Handbook entry EB040456
  instead lists 100 HP; the client's handbook window shows that page with "20% of the maximum HP" (rc10,
  Client070Panels PageFixes), so code and handbook agree. Neither specifies the captain's HP on returning to port.

## Exploration (telescope discoveries)

* 1395 spots (`data/game/generated/discoveries.json`): every entry of `finding_animal/conch/nature/plant/relic.ini`
  (id, name, grade) placed at sea near a port of the matching region band (conches in the port's offshore waters, the
  rest on the high seas around the port's world-map mark) **[client]** catalogue, placement [server].
* `Explore [sailors]` (`explore`, `/explore`) at sea: finds an undiscovered spot within 45 units whose grade ≤ 1 + the
  level of the worn telescope; chance 40 % + 3 % per sailor + 2 % per Voyage level − 5 % per grade above 1; success gives
  the "… Discovery Logbook" item (558 have one; the others give the discovery's own record) and Voyage experience; with no
  spot near, the lookout points to the nearest one. Discoveries are recorded per character. **[2007]** FAQ; numbers [server].
* `Authenticate` next to an identifier (tavern keepers, adventurer alliance masters, Pascal in Athens City) turns every
  logbook in the bag into reputation (5 × grade²) and silver (50 × grade²). **[2007]** "For Athens, it is Pascal …
  other ports mostly in the taverns".
* Every discovery sends the 0.70 script line `Found finding_<category> <section>` (wn_3dwnd message handler: plays
  SE3010 and queues the category's blinking notice icon, control.ini `Other_00000402_...`, in the HUD row
  `[Other_00000454]`; a click opens the card `dlgFinding`) and a `task_finding` row (the finding's name key) for the
  logbook's Discoveries tab; all rows are re-sent at login **[client]** RE, behaviour only.
* Land creatures of `finding_animal.ini` (the Bellwether and others whose name matches a land monster) are recorded by the
  first kill, with the same logbook item and Voyage experience **[server]** rule: the 0.70 trigger for land animals is not
  known.

## Story quests and events

* 33 story quests (99 steps) from `task.ini` 401-546: each journal step that highlights a person becomes a Talk step to
  that person in the highlighted place (else the story's home place); 77 story NPCs are generated in those cities; the
  first step is given by a person of the home place. Fights and items the texts describe are not modelled (talk-only).
* 6 May 1st tasks (`Tasks.ini`): multi-article Bring quests (`Requires`) for the namelist's May Day NPCs
  (hdnpc5101-5111) in Venice, Hamburg, Lisbon, Stockholm, Edo...; offered May 1-7 (`EventsEnabled`, `EventsAlwaysOn`).
  Skipped: the twelve "Stone of X" tasks, Symbol of Friendship (team task) and the Christmas elk hunt (no stones, no elks
  in the 1.21 data).

## Pets

Rebuilt after the 0.70 client and the pet research: see docs/pets.md (taming, care, skills, equipment, sources). In PvP a
pet attacks a player only where its owner may (`MayAttackPlayer`, [estimate]); monsters can target and kill pets; pets
stay ashore.

## Guild wars and port sieges

Rules in `rules.json` → `Siege` (class `Data/SiegeRules.cs`), code in `Sessions/GuildDirectory.cs` (wars) and
`Sessions/SiegeDirectory.cs` (sieges), tests in `tests/OpenVCO.Integration.Tests/ServerCompletionTests.cs`. The 2007 FAQ
describes the system without numbers; every number below is **[server]**.

* **Client facts**: the siegeable ports are the 11 city keys of `ini/window/AttackCity.ini` **[client]** (Athens, Madeira,
  Nagasaki, Cape Town, Malacca, Barcelona, London, Oslo, Aden, Zhigu, Seoul); the namelist has a `<Port> Barbette` for
  every port (IDName00005594-5622, 6320-6355), "Barbette Cannon", "Barbette Ball", "Castle Defend Battle", "Siege Depot
  ship", property names `BarbetteDFG` (durability of barbette) and `BarbetteNum`; the guild relation states (war,
  alliance, hostility) are the client's. UILogic_Main has a `DlgAttackCity` dialog with texts AttackCity0/1; its data
  source was not traced.
* **War**: the leader or a vice leader declares war (`ConsRelationCmd 3 <guild>` from the guild window, or `GuildWar
  <guild>`, `/guildwar`): `WarDeclareFee` 50,000 silver from the guild fund, lasts `WarHours` 72, then the guilds stay
  hostile. Allies must end the alliance first. While at war, members of the two guilds may attack each other **without the
  PK switch** wherever PvP is open (not in cities, docks, taverns: the safe-scene rules still hold; newbie protection still
  holds). A war kill is no murder: no notoriety, no guards; a bounty on the victim still pays.
* **Siege**: `SiegeDeclare <port> [bid]` (`/siege`) by the **leader** of a guild of level ≥ `SiegeMinGuildLevel` 5, a bid
  (war reserve) of 10,000-2,000,000,000 silver from the guild fund (default `SiegeFee` 200,000) [RESEARCH_GAPS_ANSWERS Q5,
  IGG archive, medium]; against a held port the guilds must be hostile or at war; one siege per guild at a time, not
  twice on a port at once, not within `SiegeCooldownMinutes` 1440 of the last siege of the port [server]. The 2007 game
  elected the attacker among several bids (Election, Preparing, Reconnoitering, Battling phases): here the first bid
  wins. The whole server is told. If a guild holds the port, the two guilds are at war until the
  siege ends. Sieges are fought on **Saturday** (`SiegeDay`, hour `SiegeHour` 20 [server], at least `SiegeDelayMinutes` 30
  after the declaration) for **2 hours** (`SiegeMinutes` 120) [research 6.2: Sina 215950 / 17173 zt8, high]; GM
  `SiegeStart <port>` / `/siegestart` starts a declared one at once. Then the port's
  barbette (hull `BarbetteHull` 30,000, 300 crew, 12 cannons, 70 % hits; shown with a warship hull, model 2011013: the
  client's barbette models objects/4000001-4000012 are scene objects) and `DefenderShips` 3 defenders (hull 4,500, 6
  cannons) appear in the port's offshore scene between the sail-off arrival point and the go-ashore mark. They open fire on
  besiegers within `DefenceRange` 120 units; only members of the besieging guild can damage them. Sinking the barbette
  within the siege hands the port to the besieging guild (server-wide message, `CaptureReputation` 500 for the captain),
  which plunders 50 % of the defending guild's fund while the defenders lose 30 % commerce and industry; otherwise the
  holder (or the crown) keeps it and a defending guild claims the attackers' war reserve (the siege fee) [research 6.2,
  high]. Defenders and the barbette are removed when the siege ends. Research 6.2 also describes a second, land stage
  (if all defenders at sea fall, both sides fight on in the port with NPC city guards) and a one-week silver bidding for
  the first owner of free ports: neither is implemented (the barbette decides; ports start with the crown).
* **Holding a port**: `TaxPercent` 1 % of every shop and shipyard purchase in the port goes into the holder's guild fund,
  credited hourly (carved out of the price; the buyer pays the same) [RESEARCH_GAPS_ANSWERS Q5: IGG archive and the
  1.21 trade window's "Tax 1%", medium]. Holder privileges of the 2007 game (statue, title, expelling players, city PK
  rules, curfew/martial law) are not implemented. Holdings are saved with the guilds (`Guild.Ports`); declared
  sieges are not (a restart cancels them). `SiegeInfo` (`/sieges`) lists holders, tax and running sieges.

## Gaps

* The client's own PK/duel UI commands are not known (no RE of the send path): the server-defined words above are used.
  A Ctrl+click sends a non-zero option byte in 0x08: the BBO 203 client (same engine) reads GetAsyncKeyState(Ctrl) at
  0x866e3/0x867d7 and passes 1 to the target's slot +0x68 that builds 0x08 (BBO-REA-Stats/combat-instances COMBAT.md)
  [BBO RE, high for the engine].
* Sieges: the beta's own guild-battle words (`ChangeConsWarState`, `BeforeConsBid` - a bidding step?) and the
  `DlgAttackCity` dialog are not wired; sieges use server words. No land battle in the city, no siege weapons, no
  holder-set tax or holder privileges beyond the tax.
* Prison time ignores amity; there is one prison for every country.

## Player auto-attack (2026-12-05)
A click on a player the rules let you fight (arena opponent, duel partner, guild war / siege enemy, PK with the switch on)
starts the same auto-attack as on a monster (`ClientSession.StartPlayerAutoAttack`, `ClientSession.AutoAttack.cs`): 3DCO
names the target, the server walks the attacker into reach (shooting / melee reach of the PvP rules) and swings at the
weapon's pace until the target is down, leaves, the rules stop allowing it, or the attacker moves / talks / changes scene
(3DCT). Before, every click gave at most one swing and a click out of reach only walked [server; the 2007 client sends one
Interact per click as for monsters]. Bots fight arena matches (`ArenaFightBehaviour`: the opponent named by "Arena match: A
against B!", or the last attacker / nearest player in team matches) and no longer flee from arena attacks.
Test: Content070Tests.An_arena_match_is_penalty_free_pvp_in_its_own_copy (a click lands a strike).
