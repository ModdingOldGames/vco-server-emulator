# BBO combat, PvP/jail and instances REA: what OpenVCO adopted (2026-12-19)

Input: the read-only research package `BBO-REA-Stats/combat-instances/` (static RE of the local English BBO build 203
client, its packed text, and a loopback test against this emulator at revision 5a79bca): README.md, COMBAT.md,
PVP-JAIL.md, pvp.csv, UI.md, EMULATOR.md, LOCAL-RULES.md, HANDOVER.md, crete.json, CreteIsolationTests.cs. Every
finding was checked against the 0.70 client install first (AGENTS.md evidence order: 0.70 client and period sources beat
BBO). Owner decisions that override BBO stay: instances are enterable solo, have no daily entry limit, and the Leave
button returns to the entrance out of combat.

## Decisions

| # | Finding (source) | Our state before | Decision | Why |
|---|---|---|---|---|
| 1 | Resipiscence turns a pink name blue after 3 minutes; moving or being attacked stops it (BBO Functions/Skills) | The Command window's Resipiscence icon ran the priest's `Confess` (1,000 silver, near a priest, instant) | **Adopted** (`ClientSession.StartResipiscence`, `PvpRules.ResipiscenceSeconds` 180, property `ResipiscenceT`) | The 0.70 client says the same: `Suspend.ini [Resipiscence1]` "Click to turn the pink name player back into blue name state in 3 minutes. Resipiscence will be stopped if the player moves or be attacked during the process"; `OBJSTATE.INI` state `ResipiscenceT` with "Left time". Pink only (red refused). The priest's paid `Confess` (17173 2005) stays as the instant alternative, now also `/confess` |
| 2 | Ordinary prison release needs **online** hours (BBO help line 78) | Absolute Unix deadline: offline time counted | **Adopted** (`CharacterRecord.PrisonSecondsLeft`, `TickPrison`) | The 0.70 client has no jail text; the 2007 FAQ gives only "at least two hours, squared". Online time is the slower, journey-paced reading and matches the owner's brief. Legacy deadlines convert to what was left of them |
| 3 | First aggressor 1 point + pink; first kill 2 + red; +1 per later kill (BBO help 78, Tips 36) | Same (17173 zt2-1) | **Kept** | Already matched; BBO's ambiguity on the first kill resolves the same way |
| 4 | Country amity separate from notoriety; guards attack on amity (BBO help 78, NPC 827-848) | Same (`NationAmity`, `CheckNationGuards`, gate guards) | **Kept** | Matches |
| 5 | Notoriety > 0: guards/maritime fleets hostile; attacking guards or city fleets adds notoriety (BBO Skills 2764-2773) | Same | **Kept** | The 0.70 `Suspend.ini` lines 2770-2779 carry the same text |
| 6 | Guards arrest pink and red (BBO Tips 26/38) | Arrest at notoriety > 0 on entry and by gate guards | **Kept** | Matches |
| 7 | Arrest Warrant DJ003196: red and notoriety > 9, one hour (BBO Goods 3622) | None | **Rejected** | A port-holder order item (0.70 `suspend_goods.ini` has the same tooltip) that is not in our item set; holder privileges are not implemented (docs/pvp.md); a one-hour item sentence is also a timed effect (AGENTS.md) |
| 8 | Jailbreak with mouse teeth (BBO help; corrected 2026-12-26: not a BBO idea, already in the first Chinese version, Sina "Prison system" 2005-04-26 and Snail's FAQ [period 2005]) | None | **Rejected for now, recorded as a gap** | 0.70 has no mouse creature (no object names "Underground Rat"/"Big mouse"/"Baby mice" as models), Mouse Tooth only as a name (IDName00004546) and a scene prop model (objects/4001550, placed in no scene), and no jail help text. BBO itself leaves quantity, drop rate, hand-in NPC and destination unknown: everything would be invented |
| 9 | Pardon DJ003155 / Amnesty DJ005149, Pirates Nameplate, Dictator Badge, Guardian Spell (BBO Goods) | None (Guardian Spell already a cash-shop exclusion) | **Rejected** | Not in our item data; Guardian Spell is a cash-shop death protection (no-cash-shop.json) |
| 10 | Force Attack / Ctrl-click: the client reads GetAsyncKeyState(Ctrl) and passes 1 into the 0x08 it builds (BBO RE 0x866e3/0x867d7) | Server already treated a non-zero option byte as an attack intent, marked [assumption] | **Kept, evidence upgraded** | Same engine; the comment and docs/pvp.md now cite the RE |
| 11 | Parry ("Ward") gives a chance to take half damage (BBO Tips 2445-2460) | The sheet showed Parry; only the axe's Block rolled; parry buffs did nothing; PvP blows ignored Block | **Adopted** (`ClientSession.DefendBlow`, `CombatRuleSet.ParryDamagePercent` 50, `ParryCapPercent` 50) | 0.70 `Suspend.ini Other_000010481`: "Improvement to Parry increases the chance to take only half of the damage" [client]. Rating = chance in % and the 50 % cap are [estimate]. Applies to monster and player blows; a parried hit plays the 0.70 SpecialEffect `[ward]` (the Unity client already plays `ward` like `wound`) |
| 12 | Technique lowers the defender's parry and adds damage through it; Reaction raises critical damage, Willpower lowers it (BBO tooltips) | Technique = skill hit rate; Reaction = dodge; Willpower = stun resistance | **Rejected** | 0.70 tooltips differ: Technique "increases skill hit rate", Reaction "chance to avoid physical attack", Willpower "resisting skills like coma, dizziness" (Other_000010482/84/85). The 0.70 text wins |
| 13 | Defence modifier by weapon: BBO tooltip gives both -20 % and +30 % for an axe | Falchion +20 %, axe -20 %, gun -70 % | **Kept** | 0.70 `Suspend.ini Other_000010474` says exactly falchion +20 %, axe -20 %, gun -70 % |
| 14 | Dodge cue `3DA ... dodge` | Misses show the floating "Miss" | **Kept** | 0.70 `SpecialEffect.ini [dodge]` is commented "not used yet"; the 0.70 client draws no dodge effect |
| 15 | Damage formula, hit order, cooldowns | Calibrated Classic formula | **Kept unchanged** | BBO gives no formula. Owner-calibrated numbers (bare hands 1 vs crab, short gun 4-5, broad axe 4-5, cutlass 2, falchion 2-3) untouched: parry only acts with a parry rating, which no starting character has |
| 16 | Crete Maze copy marker (-104.65, 29.82), guide (-106.5, 26.2), ordinary labyrinth entrance (-122.65, 17.82) in 1505999 | Portal 50571 at (-104.65, 29.82); Samaris 3 m off it; ordinary entrance 50221 at the map icon (-121, 18) | **Kept** | Portal and Samaris come from the same 0.70 `map2/1505999.ini` world pins as BBO's. The ordinary entrance's 0.70 world pin is (-122.65, 17.82): 1.7 m from our door, inside its 3 m radius, so no regeneration was needed (left for a general map2 pass over land doors) |
| 17 | Floors 1505005-1505007; Minotaur on the third floor (BBO NewTask-2-841-T; another BBO line names instance level two) | Three floors; Minotaur and Skeletal Knight on 1505007 | **Kept** | 0.70 `ebooktask.ini` monster distribution lists the Minotaur on the Third Floor of Crete Maze |
| 18 | Team-only entry, 3 chances a day, 80,000 battle points recommended (BBO tooltip/window) | Solo allowed, no daily limit | **Kept (owner decision)** | Owner decision 2026-12-19 overrides BBO |
| 19 | Team-instance isolation (EMULATOR.md, CreteIsolationTests.cs) | Worked, no Crete-specific test | **Adopted as a test** | `tests/OpenVCO.Integration.Tests/CreteIsolationTests.cs` (adapted: no result file written) guards two team copies plus the shared floor, identical EnterScene bodies, visibility per copy and the boss gate per copy |

## Bots

Playerbots follow the new rule: `RepentBehaviour` (src/OpenVCO.Bots/Behaviours/PvpBehaviours.cs) stops a bot with a pink
name where it is (when not fighting, duelling or in an arena) and uses Resipiscence; an interruption retries a minute
later. A red name is not repented: the next port's guards take the bot to prison like anyone.

## Tests

`tests/OpenVCO.Integration.Tests/PvpJailRulesTests.cs`: Resipiscence (blue refused, red refused, pink blue after the
time, a move and an attack interrupt it), online prison time (a relog longer than the term left still finds the prisoner
inside; the online term then frees him), legacy deadline conversion, parry odds and the half damage, and a bot repenting.
`CreteIsolationTests.cs`: see 19. Both need the 0.70 install (`VCO_CLIENT_PATH`).

## Still unverified

- The parry rating-to-chance mapping and cap (estimates); how 0.70 combined Block and parry.
- `ResipiscenceT` units: sent as seconds left; the client's `$3{}` format was not traced.
- Whether 0.70 had any jail escape at all; amity's share in the term (FAQ mention) is still not modelled.
- Exact official Crete copy-to-floor mapping and admission (the REA itself leaves them open).
