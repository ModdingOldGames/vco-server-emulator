# Boarding: the deck fight

Status: implemented on the server (`BoardingDirectory`, `BoardingRules`: the defaults in `src/VoyageCentury.Core/Data/BoardingRules.cs`; `data/game/rules.json` has no `Boarding` section, though one would override them) and the
client (`BoardingPanel`). Research input: `VCO/BBO-REA-Stats/boarding/` (HANDOVER.md, EVIDENCE.md, deck.json,
captains.csv), read-only.

## What happens

1. **Throw.** US_HOOK (Grappling) at a selected ship within 25 units. The entry checks are the same as before. A refused
   throw (no hook, a hook above the Grappling level, too little SP, out of range, no healthy sailors, a ship already in a
   boarding) costs nothing and says why. A resisted throw spends the SP and cooldown and sends `SeaEvent GrappleMiss`
   with "the hooks miss". A throw that holds wears the hook (`HookWearPerBoarding`), sends `SeaEvent Grapple`, and
   hauls the ships alongside (unchanged). The base success is still 100 %; only buffs (`GrappleSuccessPercent`) change it.
2. **Deck.** Both sides go into a managed copy of deck scene **1016014** (map type 6, `sea = true`, SEA + CITY), the one
   deck BBO uses for every boarding (instance 1016014, SceneSerial CJ000014 "template 1000014", 9/9 visits; not one deck
   half per ship type, docs/research/bbo-deep/sea.md). The boarder stands where BBO puts him, (24.51, 2.77, -25.09) by
   his wheel; his sailors on man01–05. The enemy captain stands at BBO's (0.35, 2.78, -14.6), his sailors on man06–10
   (deck.json, the same ten places as BBO's snapshots). Doors from the scene data (a Barcelona suburb way) are not sent and
   cannot be used. The sea position and copy are saved first (`SeaSpot`).
3. **Fight.** The player fights as his land character. Deck actors are transient monsters (ids 880000–889999,
   `SummonedBy deck-captain:/deck-sailor:`) that never respawn and live only in that copy. The player's sailors follow
   `SailorAi 0/1/2` (attack the sailors / the steering wheel, the 0.70 panel's "mast", BBO's wheel since 2026-12-21 / the grappling hooks) from the 0.70 command panel. Panel art:
   `part13.tga`; the panel is 1,90,299,137 and the buttons are at 48,26 / 131,26 / 213,26 (EVIDENCE.md). NPC sailors
   fight the sailors and cut the hooks when losing (`NpcCutHooksPercent`). `SeaEvent BoardingState` streams the state:
   order, both wheels, hooks, sailors standing.
4. **Endings** (`BoardingOutcome`), settled once:
   - **CaptainDefeated.** The NPC captain falls: the ship pays as if sunk (`SinkSeaNpcBy`, once), and captain credit
     goes to the party (`OnShipCaptainDefeated`). The player falls (kept at 1 HP on deck): the boarding is lost, and
     a lost boarding counts exactly as the ship sunk in a sea battle (owner decision 2026-12-21; before, the ship was
     "taken"). `LoseShipOnDeck` runs the sinking's own code: `LoseShip` (wreck durability `SunkDurability`, the
     `LoseCannonsOnSinking` rule, `SinkReputationLossPercent`, `SeaEvent Lost <ship> 1 <name>`) and then
     `RespawnAfterSinking` (the last port beside its Docker, else the port of the sea he fought in, crew made up to
     `SurvivorPercent`). He goes from the deck straight to port after `ExitSeconds`, never back to the sea spot, and no
     land death is added. A captain who logs out after the loss gets the settlement only; his next login is in the last
     port anyway.
   - **WheelDestroyed** (was MastDestroyed). The wheel's points are the hull's (BBO deck-169: 2,088/2,090 and 400/400 on the
     wheels, model 4000274). Smashed: hull 1, sails 0; the NPC drifts crippled (no prize, no captain credit) and cannot flee,
     as the mast hacked down did before (BBO never showed a wheel destroyed).
   - **HooksCut.** Both ships are free and the sea battle goes on. No reward.
   - **Aborted** (the move onto the deck failed, the target is gone before the haul) and **Interrupted** (the NPC ship
     or the deck copy is gone, or the time cap `MaxFightSeconds` 900 s is reached).
5. **Return.** After `ExitSeconds` (10 s), the captain goes back to the saved scene, copy, x/z and heading (a beaten
   player captain goes to port instead, see CaptainDefeated). If the parent
   copy is gone, he goes to the open-sea exit of that scene, else to his last port. Casualties: each fallen
   representative's share of the crew comes back wounded, `KilledPercent` (25 %) of it dead. A standing representative
   brings the share of his missing HP back wounded (none dead; rounded down), so a sailor healed to full costs nothing
   (`Casualties`; the NPC ship loses its crew by the same count). The wound clock restarts
   and the ship counts as attacked, so the crew recovers only once out of the fight. The wheel that is left becomes the hull (before: the mast that was left became the
   ship's sail durability).

### Strand-safety

- **Logout or disconnect on deck:** `Disconnecting` ends the fight as Interrupted and saves the port landing. The next
  login is in the last port. A login on scene 1016014 always goes to the last port.
- **Server restart:** deck copies are not persisted, and a saved position on the deck scene is replaced by the last
  port.
- **Parent sea encounter:** an open-sea battle copy is closed only after it has been empty for 10 s, and never while a
  boarding holds it (`HoldsParent`). This fixes the empty-parent cleanup race of HANDOVER 2.2. Escort bots wait while
  their leader is on the deck. `InstanceDirectory` keeps a held copy.
- **Bystanders:** the two ships are held (`Holds`). NPC AI skips them, gun damage on them is ignored, and other raiders
  cannot board them.

## Adopted from evidence

| What | Value | Source |
|---|---|---|
| Deck scene | 1016014, map type 6 | map/1016014.ini, scene INI |
| Spawn / crew points | start, start1, man01–10 | deck.json |
| Orders | `SailorAi 0/1/2` = sailors / mast (Reborn: the steering wheel, BBO) / hooks | wn_3dwnd RE, control.ini 6714/6735/6756 |
| Panel art | part13.tga rects above | draw.ini 6562 |
| Sailors per side | 5 | 17173 skills page "each captain with five sailors", the two sets of five man labels; BBO 7/7 boardings |
| Sailor stats (BBO) | HP 3 × healthy crew each; attack ½ captain's; defence, hit, dodge = captain's | the field research log, 7 boardings both sides (bbo-deep/sea.md) |
| Models (BBO) | pirates 3201053, own 3201053/79/80/81/82/84, captains 3201018 (Peg Leg) / 3201056 (Iron Hand) | BBO deck snapshots; 0.70 people models |
| Hooks (BBO) | 4 on the boarder's rail, x 14.8–16.6 | BBO deck snapshots |
| Captain names | prefix + rank NameKey + "Ship Captain", e.g. Crete Peg Leg Ship Captain | IDName00005019–5031 (captains.csv) |
| Quest 760 targets | Crete Peg Leg Ship Captain, Crete Iron Hand Ship Captain | Tasks.ini / NewTask.idres |
| Grapple base success | 100 % | no evidence of a lower base |
| Raid / Tough Defense | + attack and accuracy / + defence and dodge of the own sailors, once | Suspend.ini tree texts 7065 / 7105 |
| Urgent Repair (US_SHIPBUILDING4) | usable on deck, repairs the held hull | Suspend.ini "during a boarding fight" |

## Reborn estimates (configurable: `BoardingRules.cs` defaults, overridable by a `Boarding` section in rules.json, which does not exist today)

Since 2026-12-21 the sailors follow BBO's crew rule (`CrewFromCaptain`, `SoldierHpPerSailor` 3, `SoldierAttackPercent`
50, see "Adopted from evidence"); the NPC **captain** keeps the estimate below (0.70 land monsters of the ship's level,
no BBO inflation). The share settings now only scale the blows on the wheel and the hooks. Hooks: 4 lines of 300 + 75 a
grade (the same total as the old 3 × (400 + 100)). The old sailor numbers below hold with `CrewFromCaptain` off.

| Setting | Value | Meaning |
|---|---|---|
| StatLevelBand | 2 | sailor stats = median HP/AT/DF/hit/dodge/EXP of normal 0.70 land mobs within ±2 levels |
| NPC sailor level | ship level (Peg Leg 8) | |
| Player sailor level | max(Sea Battle, 50 % of the captain's best fighting skill), 1–120 | PlayerSailorCaptainLevelPercent |
| CaptainHpPercent / AttackPercent / DefencePercent / KillExpPercent | 400 / 160 / 200 / 500 | 0.70 elite-to-normal ratios (Wolf Lord / Jackal L15: 360/90 HP, 30/12 AT); attack softened from 220 after the in-game check |
| ReferenceSailorsPerRep | 6 | a rep of 6 healthy sailors is a 100 % land mob |
| ShareFloor / ShareCap | 50 % / 250 % | HP and attack scale with the share between these |
| CrewAttackPercentPerCaptainLevel | 1 | +1 % crew attack and hit per captain level |
| KilledPercent | 25 | of fallen reps' crew dead, the rest wounded |
| Wheel HP | the ship's current hull (was the mast: sail durability) | wheel blow = WheelMax × 6 ‰ × share (`WheelHitPermille`) |
| Hook HP | (300 + 75 × grade) × durability (≥ 25 %) per line, 4 lines (`HookBasePoints`, `HookPointsPerGrade`; was 3 × (400 + 100 × grade)) | hook blow = 12 × share |
| NpcCutHooksPercent | 34 | the NPC switches to hooks when losing the sailor fight |
| SimDeckSeconds | 60 | the duel simulator's guns stay silent this long per boarding |
| ExitSeconds / MaxFightSeconds | 10 / 900 | |

Measured at Peg Leg (L8): the captain has 160 HP, 14 AT and 4 DF. NPC sailor reps have 40 HP and 9 AT (33 HP / 7 AT
with a smaller crew). A level-20 swordsman with a crew of 30 gets L10 reps with 40 HP and 10 AT. With a crew of 7 they
fall to the 50 % floor: 20 HP and 4 AT. The wheel has the hull's points (400 on a starter ship). The hooks are 4 × 293: grade 1 at 78 %
durability. (Before 2026-12-21: a mast of about 286–300 points and 3 hooks of 390.)

Pacing (slow, 30–90 s target):
- Integration test: five sound reps smash the wheel (6 ‰ of the hull a blow, as the mast took of the sails) or cut the hooks in about 50–75 s.
- In game, captain win: 51 s.
- In game, hooks cut: 146 s at the old 8-point blow with four reps; 12 points brings this to about 85 s.

## Models

**Now (2026-12-21):** the 0.70 people models BBO's server gives its deck actors (BoardingRules.NpcCaptainModel /
NpcCaptainModelByRank / NpcSailorModels / PlayerSailorModels), each with a weapon of BBO's deck kit (falchion 4000048,
sword 4000039, pistol 4000160, axe 4001230), portraits from their own icons. **Captain's weapon (corrected 2026-12-26):**
BBO's captains hold the Long-barrel Gun 4000161 (1.21 m, a long gun) in the left hand with the long-gun set 6 (11 of 11
sightings). We called it a pistol and gave it the pistol set 5, so he held it upright by the middle and the shot came out above
his head. By the owner's wish our captains now have a real pistol, the 0.70 Short Gun 4000160 (0.45 m), set 5. The text below is
the earlier choice, kept for the record.

0.70 has no deck-sailor creature (the 32010xx people models were missed). The searches found:
- the label `lfnpc_player_sailor` 甲板水手;
- the names IDName00011044–47 and IDName00013282;
- BF0871 "Summon Sailors" and DJ003168 "Sailor summoning flag", which only restore crew counts.

So, following the preferred order:
- **Player side.** The stock 0.70 male and female roles (3001001 / 3001002, BodyType 3401017 / 3401018) wear the 0.70
  Sailor Uniform (IDName00000659 / 660). Hats: IDName00000501 (male, model 4000877) and IDName00000531 (female, model
  4000885). Weapon: Sailor Scimitar IDName00000402 (RightHand 4000045). Faces come from Creation.
- **Pirate side.** Captain: Pirate Saberer 3205069. Sailors: Pirate Swordsman 3205066 and Pirate Sharp Shooter 3205070.
  These are 0.70 monster models with their own weapons.
- No custom character packs are used.

## Quests

- **760 "Enhance Morale 3"** counts **deck captains** only: "Crete Peg Leg Ship Captain" and the client's "Creten Iron
  Hand Ship Captain" (mapped to Crete Iron Hand Ship Captain). It does not count sunk ships.
  `QuestCompletability.DeckCaptainNames` lists the captains as sea targets, so 760 stays offered.
- **759 "Enhance Morale 2"** (bring a Grappling Hook) counts a fitted hook and does not take it, so the hook is still
  there for 760.

### Support on deck (owner request 2026-12-19)

- **Friendly targets.** The captain's own sailor representatives (and those of a teammate's side) get `SelectState 28`
  (`BoardingDirectory.FriendlySelectState`). MouseShape.ini has no [28], so the 0.70 lookup falls to MOUSE.INI state 28,
  `default1.tga`: pickable (1..32) with the plain arrow, no attack cursor. A click selects (`SelectSailor`, 3DCO with no
  functions); the client does not mark him as its attack target. Attack, auto-attack and land stunts refuse friendly
  actors (`Friendly` = same captain or same team). Plate, target frame and HP bar are the monster ones.
- **Stunts on a sailor** (`ClientSession.DeckSupport`, same costs, cooldowns, cabinets and formulas as on a teammate):
  First Aid (BF2037 heal over time, 16 s), Quick Heal, Purify (first weakening off) on the selected sailor within 15 m;
  Group Healing and Shield (BF2034) also on the own sailors within 5 m of the caster; Basic dressing (TeamAid) with a
  cabinet. Revival, Energy (MaxSP), Confusion, the sea and transfer stunts have nothing to work on and are refused. The
  enemy's actors are never patients (refused, no SP or cabinet spent).
- **Buffs on sailors** live in `BoardingDirectory.Support` (per actor): rows go to everybody on the deck and to a
  `csBuffTable` request; heal over time ticks once a second for 15 s; Shield absorbs blows in `HitActor`; generic
  `AttackPercent`/`DefencePercent`/`Attack`/`Defence` effects apply to sailor blows. Every buff ends with the fight.
- **Potions** stay the drinker's: 0.70 has no item use on another character.
- **Bots:** a bot captain on deck heals his worst sailor below half HP first (Quick Heal, First Aid, else Basic dressing
  with a cabinet; `DeckBotHeal`), then fights.
- **Group stunts.** The stunts that reach every teammate around the caster are Group Healing (QTZL) and Shield (SH)
  (`ClientSession.IsGroupSupport`; Sacrifice XS is a sea stunt and has no use on deck). On the deck they reach "team members
  within 5 m + the caster's own living deck sailors within 5 m" (`DeckCrewAround` → `AllySailorsNear` → `AllySailor`:
  same captain or same team, not a captain, alive, in the caster's deck copy). Enemy actors never pass `AllySailor`.
  Off the deck `DeckCrewAround` is empty (`OnBoardingDeck`), so land, sea and the calculated player-vs-player boarding
  are unchanged. 0.70 team potions (BF1023/1024) and pet "teammates" buffs (Wolf Protection) are not implemented for
  teams either, so there is nothing more to extend.

### Crew panel (owner request 2026-12-20)

- **What.** On the deck the client shows both crews as portraits on the right, like the team frames: "Your crew" (the
  captain, then his sailors) over "Enemy" (the NPC captain, then his sailors), with HP bars (and the captain's SP).
- **Data.** `SeaEvent BoardingCrew <encounter> <ended> <row>...`, a row `id,side,kind,hp,maxHp,sp,maxSp,photo` per unit
  (side 0 = the viewer's side, 1 = the enemy; kind 0 player captain, 1 sailor, 2 NPC captain; `BoardingDirectory.Crew`).
  Sent at the start, whenever an HP (or the captain's SP) changes (checked every combat tick, 250 ms), and with ended =
  1 when the fight is decided; the client also hides it on `BoardingEnd` and off map type 6.
- **Fallen units** stay in the list with 0 HP and are greyed out in place ("Fallen"), so the portraits never jump and
  the player sees how many men each side lost.
- **Clicks.** An own portrait sends `TeamTarget id` (as a team frame): an own living sailor is selected
  (`SelectDeckCrew` → `SelectSailor`), the captain's own portrait clears the selection so the support stunts aim at
  himself. Enemy or fallen ids are refused with a message and select nothing. An enemy portrait is a click on him on the
  deck (`Interact`: select and attack, so the auto attack and the attack stunts use him).
- **Portraits.** The own sailors' Photo is their 0.70 face portrait (`interface/icon/31010xx`, the Creation face the
  sailor wears, like a player's Photo); the role model 3001001/2 has no icon, which left the target frame empty. Pirates
  keep their monster portraits (Pirate Saberer 3205069, Swordsman 3205066, Sharp Shooter 3205070). No new art.
- **Layout (client `HudScreen.TickCrew`).** 120 px wide at the right edge, y 184..576 on the 1024 × 768 reference: under the
  status box, above the buttons over the ship wheel, away from the order panel (top middle) and the minimap (top left).
  Rows are 30 px: the part003 team-frame portrait frame scaled to 28 px, name, HP and SP bars, HP numbers. The team
  frames move left of the panel meanwhile; teammates are never on the deck, so their frames stay as they are ("Away").
  The quest tracker (same corner) steps aside while the panel shows.

## On screen (visual audit 2026-12-20)

- **Readable melee.** Under order 0 each sailor first walks to his place in his side's line (`FrontSlot`): across the
  deck, `FrontLineMetres` (1.5) to his own ship's side of the `Front` point of the player captain's ship,
  `MusterSpacingMetres` (1.4) apart. Front points: side 0 (12.5, -5.5), side 1 (5, -2.5), both on the player's deck and
  in his arrival view. A sailor in line goes for the nearest foe. The lines hold until the enemy has formed up too, at most
  `MusterSeconds` (12). Before, the crews met wherever they first ran into each other, often on the raised gangway
  (x 9.5–13, y about 5.3), out of the player's sight. `EngageMetres` 0: a foe within melee reach is fought at once.
- **Orders 1 / 2.** The sailors stand round the enemy wheel (BBO's places: boarder (24.42, -24.24), boarded (-0.01, -13.79); was the mast foot) or the nearest hook (`Slot`: ring `TargetRingMetres` 1.5, wider
  rings when a place is off the walk grid). They face it (`FaceDeckActor`, a PlaceObject turn) and swing at it.
  Mast points are the foot of each mast in the deck model, ray-picked in game: side 0 (23.5, -4.8), side 1 (-0.7, -3.2).
  The old (21, 5) and (0, 5) were open deck.
- **Scene name.** 0.70 has no name for 1016014: `map/1016014.ini` has none, and `switchscene.ini` has only the loading
  picture `scenepic\finght.bmp`. The client fell back to the city name, "Barcelona". The deck's SceneState now carries the
  name "Boarding" (`BoardingDirectory.DeckSceneName`). The minimap texture `interface/map/1016014.bmp.tx` is the
  deck's own 0.70 art and was already shown.
- **Lighting.** `scenes/1016014.ini` uses `weatherini=resource\ini\weather\dockweather.ini`, and the SceneState sends
  the world weather of the moment. The dark, stormy deck of the audit was that weather; the same deck is in daylight
  under clear weather. Unchanged.
- **Client.** The actor the player attacks or has selected is never dithered for standing in the line of sight; only
  the near-lens cut applies to him (`ModelOccluder`). Before, the captain in melee between the camera and the player
  was drawn at 75 % dither. The occluder also writes `_VcoModelFade` once at bind, so no actor part falls back to the
  scenery tube fade. On arrival the camera turns to the middle of the deck map (`WorldController.FaceDeckMiddle`, map
  type 6).

## Consistency

- **NPC raiders** board through the same `BoardingDirectory.Start(player, npc, playerAttacks: false)`, so a deck lost to
  raiders and a deck lost when boarding them end the same way (sunk, to port). The zero-defender case (no healthy sailor
  aboard, no deck) and the calculated rounds when the deck is off are a lost boarding too: `TakeSeaNpcBlow` calls
  `LoseShip(boarded: true)`, the normal sinking, and the captain goes to port by himself after 4 s on the wreck (the
  Return to Homeland button works before that). The old capture ("takes your ship and casts you adrift") is gone.
- **Bots / autopilot:** the same server path, so a bot that loses a boarding is sunk and sent to port too. `SeaWatch` reads Grapple / GrappleMiss / Boarding / BoardingEnd. `SeaBattleBehaviour` counts
  only throws that held as boardings, and waits on deck.
- **Duel simulator:** `SeaBattleSim(deckSeconds)`.

## Not done

- **Player-vs-player boarding** stays on the old calculated rounds (`PlayerVersusPlayer = false`, not wired). It needs
  two players on one deck, both return paths, and PvP rules on deck. Its loss was already a sinking: a crew beaten in
  the rounds sinks the ship through the PvP sinking (`TakeShipDamage` → `LoseShip(pvp: true)`, PvP reputation rules,
  the Return to Homeland button); it has no "taken" outcome and was left as it is. When PvP decks are wired, a beaten
  captain should go through `LoseShipOnDeck` like PvE.
- Deck animations beyond the stock attack action, and a dedicated deck camera (the camera only turns to the deck's
  middle on arrival; in the cramped gangway area its collision can still pull it close to the player).
