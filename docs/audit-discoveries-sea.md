# Audit: discoveries, sea battles, loot, storms, mining, sailing (2026-12-12)

In-game audit of OpenVCO (Unity client, branch master) against this server (branch openvco), compared with the 0.70
install (data, ini, UI layout files), the server research CSVs (data/game/research-070) and the BBO-local captures.
Play mode ran in the Unity editor against a private test server (ports 3400/3401, its own copy of config and data).
Screenshots: `<workspace>/audit-shots/discoveries-sea/` (not in git).

Legend: **[game]** checked in play mode, **[code]** checked in code/data only, **[fixed]** changed in this audit,
**[open]** left for later.

## 1. Discoveries

- Discovery in **At Sea** opens the sailor-count prompt. Drag that action to any hotbar slot to use the slot's key.
  The search continues after confirmation. The player's ship displays the 0.70 `5000008` `effect/wangYuanJing.gm` telescope with its
  `wangYuanJing.tsx` animation while the party is away. Start with the ship stopped. The first valid move
  or a change of scene recalls the party and removes the telescope. A stop in place leaves the party searching.
  Exploration events appear as stacked green `[Prompt]` lines above the ship and stay in chat history.
  The four-second display and fade timing are estimates from [the first search](https://www.youtube.com/watch?v=6pdUY3WLc24&t=9s).
  An expedition can bring back provisions or clues, lose sailors, send wounded sailors back, or return empty-handed.
  Grade and crew size affect the wait. Position affects the chance to find something. The duration, chances,
  and casualties are estimates. Only the telescope appears on the ship. [Reference video](https://www.youtube.com/watch?v=6pdUY3WLc24&t=5s)
  [Discoveries guide](https://tristansguide.weebly.com/discoveries.html)
- Open-sea hints use the burst timing and sound 223 from the 0.70 `[finding]` effect (`[part16]`, `finding1-2`).
  They render the 0.70 `star.tga` atlas as a flat patch of twinkling stars over the water [visual approximation].
  The nearest eligible, unrecorded discovery can glint about once a minute when nearby. The interval, sight range
  and city-sized display are estimates. Sail to the glint and use Explore to send crew. An equipped telescope
  increases the eligible grade. [2007 GameFAQs guide](https://gamefaqs.gamespot.com/pc/936963-voyage-century/faqs/46352)
- **[game]** Sea discovery with Explore near Athens (world map 1000001): "Discovery! Apollo Temple (grade 1, relic)", the
  [Upgrade] line, the info box, the blinking notice above the hotbar and "+200 EXP" (02-sea-discovery-found.png). Two of
  three tries came back empty-handed, as the chance rules intend.
- **[game]** The notice opens the dlgFinding card: picture, "Apollo Temple Level1 Relic", intro (03-discovery-card.png).
  **[open]** the intro text wraps by character, mid-word.
- Sea finds add a physical logbook to the shared Article tab of Ship and Inventory. A full tab leaves the find
  available to retry. The 2007 walkthrough puts the record in character items and
  [Tristan's guide](https://tristansguide.weebly.com/discoveries.html) puts it aboard ship. Older character-bag
  records move to Article on login if there is space. An identifier can accept either location.
- The 32 named identifiers use the research directory in `sec5_authenticators.json`. Some tavern positions
  and NPC models are estimates. Use **Findings Authentication** with Pascal in Athens City or Artes in Alexander City.
  The discovery card shows authentication status. The [2007 walkthrough](https://www.4gamer.net/games/022/G002296/20070305164604/)
  shows [the option](https://www.4gamer.net/news/image/2007.03/20070305164604_24big.jpg) and
  [1,348 silver and 89 reputation for the grade 1 Africa elephant](https://www.4gamer.net/news/image/2007.03/20070305164604_23big.jpg).
  Applying the same payout to other grade 1 discoveries, including Apollo Temple, and multiplying by grade are estimates.
  The Adventurer Alliance quest reward is separate.
- **[code]** The nine 0.70 telescopes (IDName00004798–4806) are equippable. `ebooktask.ini` EB030210 names drifter salvage
  and Adventurer Alliance tasks. The period IGG task table pays Telescope for Keyhole Limpet, Colossus of Rhodes,
  Ancient City of Aleppo and Snail after authentication, and Pilot for delivering Genoa's exploration log to London.
  Tortue's Prop Merchant sells Nightingale, Dawn and Dark Pupil. [2008 IGG task table](https://web.archive.org/web/20081217231457/http://vc.igg.com/getting/index.php?ac=39)
  [2007 Tortue shop list](https://gamefaqs.gamespot.com/pc/936963-voyage-century/faqs/46352)
- Salvage odds and tier pools, prices, weight, the shared original spyglass icon (210705) and the Keyhole Limpet's
  precise position off Alexandria are estimates. Old saves had no authentication flag. Finds recorded before this update
  count as authenticated for the Alliance tasks. The whole-grade ship requirements follow the 0.70 handbook and
  the [2008 discovery guide](https://web.archive.org/web/20100531052318/http://sfvc.forumbrasil.net/guias-tutoriais-f1/localizacao-das-adventure-quest-discovery-t12.htm).
- **[code][open]** The Golden Compass +50 % is not modelled. One grade-11 entry exists. Creature discoveries: only 17 monster names match a discovery, "Giant Lizard" /
  "Giant lizard" collapse into one; the sources describe a 5 % discovery-item drop, not a first kill. Pascal's daytime-only rule is not enforced.
  `[finding_info2]` "Unknown Level" is unused.
- **[game]** Land creature (second pass): killing a Reindeer in the Athens Suburb (1024999) gives "Discovery! Reindeer
  (grade 1, animal). Take the Reindeer to an identifier...", the HUD notice icon, and the record in the bag
  (80-land-creature-found.png).
- **[game][fixed] Authentication had no way in play**: no NPC menu offered it (only the `Authenticate` text command and GM
  /authenticate). Identifiers now show "Findings Authentication" (option 690, ClientSession.Dialogue.cs). The earlier test at the
  Athens Adventurer Alliance Master used the old estimated rewards for Bellwether and Reindeer
  (81-identifier-menu.png, 82-authenticated.png). **[fixed]** the message said "0 discovery record(s)": it counted the
  stacks after taking them from the bag.

## 2. Discovery log

- **[game]** The logbook ("Voyage Log", tabs Finding / Chronology / Current Quest) has the Finding page per DlgLog.xml:
  3 x 3 tile grid, category tabs Nature / Fauna / Flora / Geography / Others, Level 1-10 and Total, paging; Apollo Temple
  shows under Geography (04-logbook-discoveries.png, 05-logbook-finding-tab.png, 05-logbook-finding-geography.png).
  Already implemented; the level label was widened from 42 to 82 px earlier.

## 3. Sea battles

- **[game]** World-map engagement: "The Crete Peg Leg Armed Ship engages you: the battle moves to the waters off Crete",
  ramming ("rams your ship!"), broadsides with auto fire, sea-battle EXP float, target frame with name and the three bars,
  HUD hull / sail / sailor bars dropping (20-sea-battle-broadside.png).
- **[game]** Own ship sunk: "Every one of your sailors is wounded: the guns fall silent", "Your ship was sunk by ...",
  then the Athens pier with "Your ship was saved but her durability dropped to 1" (21-own-ship-sunk.png,
  22-after-sinking-port.png). Matches original-client-reference.md section 38 / part B.
- **[game]** /encounter smuggling: bribe box, "You refuse to pay: the pirates attack!", auto fire took the smuggler from
  100 to 12 %, then it ran out of range (smugglers flee).
- **[code][fixed] NPC ship sinking looked like "the ship just disappears"**: the server keeps a dead NPC ship 30 s
  (SinkSeconds) and the client already started the sinking on Dead = 1 (foam, flotsam, `sink` particles; 0.70 capture
  93-v070-partB/63-sinking), but after the 3 s upright phase the hull dropped ~7 m in 3.5 s. The descent now lists over
  ~5 s and settles by the stern until the whole ship (masts included) is under after ~15 s (ShipView.cs) [OpenVCO timing:
  no capture of an NPC ship going under exists; the 0.70 data name `sink` and `largesmoke1` for it].
- **[fixed rc10] Cursor over an enemy ship** (Soldier96 rc10: "the attacking for sea battle is still the land one, should
  switch to the sea"): NPC ships were sent with the land hostile SelectState 1, and MouseShape.ini [1] picks the cursor by
  the land weapon (bare hands 18 qt1-2 fist, axe 26, pickaxe 27, sword 19, pistol 2), so the cursor over a pirate was the
  captain's fist or sword. The earlier "the fist is what 0.70 shows" was the 0.70 client against our own server's value;
  the original server's value is not recorded. MOUSE.INI has no ship-only cursor, but MouseShape.ini [3] (";炮台", gun /
  battery) maps every ActionSet to state 2, the red pa1 cannon crosshair, which the 0.70 client itself shows for a sea
  attack (the left-Ctrl force-attack shape at sea, AUDIT 107). The server now sends SelectState 3 for NPC ships, pirates
  and traffic at sea (`ClientSession.SeaHostileSelectState`) and 12 (the pick-up hand) for drifters and salvage crates;
  the Unity client maps an older server's 1 at sea to 3 as well. Player ships keep SelectState 0 (cursor unchanged, as
  0.70); left Ctrl with Force Attack shows the crosshair. Land keeps its weapon cursors. **[open]** the original also
  shows the crosshair while the Force Attack click-switch is armed; `VcoCursor.ForceAttackShape` checks only Ctrl.
- **[code] The dark rectangle at the right** (above the quest-guide button) is the Bulletin / system history list
  (dlgSysHistory, control.ini colour 60,0,0,0): it opens with the HUD and shows [Bulletin] lines; it is empty when no
  bulletin came. The original has it at the same place (BBO capture). Closable with btnSysHistory. The enemy's name shows
  in the top-centre target frame (20-sea-battle-broadside.png).
- **[code][fixed] Cannonball splash** (user report: stretched rectangular column): BallSplash.cs played Storm's 64-frame
  strip on `splash.tga`, which in VCO is a single 128 x 128 blob, so every plane showed a 2-pixel column of it stretched
  to 4 x 10 m. The VCO strip is `ball_splash.tga` (2048 x 128, 64 frames of 32 x 128 with alpha; particles.ini
  [ball_splash] particles_frame_num 64, lifetime 2000 ms, key_alpha 1; BallSplash.dll strings). Now: that texture,
  31 ms a frame, planes in the frame's 1:4 shape, clamped UVs, fade over the last frames.
- **[code][open]** (sub-agent audit) a lured boss chases any cargo level (source: cargo of the boss's level or higher);
  boss loot tables are generic (Barbarossa: Lv31 weapons, Lion figurehead drawings in the research); defeat at sea should
  respawn offshore with -50..100 reputation and robbed cargo; encounters roll 20 % with an empty hold (source: empty holds
  are not attacked; an existing test depends on it); night-only smugglers missing; the killing blow takes all the loot (no
  damage share / party split); battlefield ships have no loot tables; boarding is crew rounds, not the captain + 5 duel;
  hook cooldown and range unchecked; Repair stunt WORK_USKILL_QX missing; name plates have no sailor bar; SeaBattleFx
  ignores the Sank / Lost / Respawn SeaEvents.

- **[game][fixed] Cannon ammunition / reload bar on the world map**: the 0.70 client shows it offshore
  (95-v070-final/20-sea-start.png) but not on the high-seas world map (93-v070-partB/20-worldmap-1000003.png,
  80-audit3/183-ocean-sailing-62.png); HudScreen now hides it for the world-map ship (kind OceanSelf). Checked: hidden on
  the world map (11-storm-worldmap.png), shown offshore (41-offshore-arcs-ammo.png); on land it was already hidden.
- **[game][fixed] Firing arcs option (OpenVCO addition)**: 0.70 has no such setting (UILogic_Main.dll dlgSystem reads only
  the system_set.ini [game] keys team, buy, consortia, retort, look, lookname, showmap, lbutton, findpath, ShowMapName,
  ShowBaleName, SelModel, PromptMessage, TopCon, TopFleet, TopWorkLevel, TabPlayer, OldAction); it draws the broadside
  fans on the minimap only (FireAngle + AddFireAngle wide, Flight + AddCannonFlight long), which OpenVCO already copies
  (the minimap now also adds AddFireAngle). New Control Panel > GAME FUNCTIONS row "Show firing arcs (OpenVCO)" (off by
  default, openvco.json ShowFiringArcs): faint sectors on the water per armed side, from the server's SeaEvent Arc (fire
  angle, range), red while the fire target is inside (World/Sea/FiringArcs.cs). Cannon data: standard / rapid 150 range,
  90 degrees; howitzer 195 / 60; buckshot 150 / 160; the server allows FireAngle / 2 + 3 degrees of slack.
  **[game]** 41-offshore-arcs-ammo.png, 45-splash-seq-2.png (port sector red with the pirate inside).
- **[game] "You refused to pay" box (traced)**: it is the server's outcome MBox, sent only when the demand is answered from
  the chat line (`/bribe refuse`); answering with the box's own Cancel sends none. Reproduced offshore and on the world map
  (50-bribe-question.png, 51-bribe-refused-box.png, 52-bribe-refused-after-move.png): its Yes button closes it both
  times. It is shown before the battle moves offshore, so it appears in the new scene; that is the 0.70 one-box behaviour
  (every new server box replaces the previous one). No change; the earlier "won't close" was the QA bridge clicking
  another window's btnOk.
- **[game] New cannonball splash** (second pass, a test ship with 10 x 10 grade-9 cannons and 4000 balls): spray columns of
  the ball_splash strip with rings on the water where the balls fall short (61-fight-*.png, e.g. 61-fight-06).
- **[game] NPC sinking**: a Light Pirate Ship lists with foam round the hull, settles until only the masts show and is gone
  about 12 s after the kill (62-npc-sinking-00, -02, -04, -06.png). (The section above said ~15 s; measured ~12 s for
  this small ship.)
- **[game]** The test ship sank twice against rank-4 Armed pirates (1638 -> 0 hull in ~35 s off Lisbon) when the
  character's sea level made the encounters strong; balance not audited further.

## 4. Looting after sea battles

- **[code]** Sinking gives salvage silver, cargo and reputation by seacombat.json drop tables; [Gain] lines for items.
  **[game]** (second pass) Sinking a Crete Iron Hand Smuggling Ship: "You sank ... and salvaged 585 silver coins", +20
  reputation, "[Gain] You receive 3 [Corn]" in chat and the gain popup (63-sea-loot-gain-corn.png); another gave
  1 [Lobster]; the hold went from 1/30 to 1/235 load (71-worldmap-storm.png HUD). Light Pirate Ships: 150 silver, no
  goods. No spoils window: the loot goes straight to the hold, as the server's design says.

## 5. Storms

### 5a. The storm scene (2026-12-24, after a player's report)

"the storm doesnt seem to work, it doesnt enter in sea battle scene". The storm of 5b was only weather round one captain on
the world map. It is replaced: storms are clouds on the chart that everybody sees, and sailing into one opens the storm scene.

| Rule | Value | Source |
|---|---|---|
| Scene | 1900003, copy per ship or party | 0.70 ini/scenes and ini/weather/1900003.ini (rain, waves, fog, music 1029_1), BBO opens the same number [certain] |
| Name, cloud | IDName00000330 "Wild storm"; object 4000259 with blackcloud, blackcloud_flash, blackcloud_light | 0.70 client, BBO chart [certain] |
| Drift | 0.2 chart units a second, straight | BBO, 151 measurements [high] |
| Taken in | within 4.5 units, under way only | BBO ships passed at 4.6 [estimate]; the anchor rule is ours |
| How many | 28 a map along the sea lanes, 10-20 minutes each: 1.0 met an hour in the first world map and 0.6 in 1000003 by a ship that never steers away (14: 0.5 and 0.3; 40: 1.4 and 0.9) | [estimate], measured over 1,500 draws |
| Closed waters | 25 round ports, 12.5 round battlefield marks and drifters, the regions of rank 1 pirates (Crete, Corsica) | [server] |
| Period | 10 s | BBO 10.3 s, 11 hits [high] |
| Damage | 4 % hull, 6 % sail, wounded 60 %; the same per minute as before | [estimate] |
| At anchor | 30 %, nobody wounded, never below 1 hull | lower: IGG guide, BBO (about a tenth), 52pk 2005 (about a seventh); the amount and the floor are ours |
| Way out | 120 s on one course, 300 s at anchor, Leave after 30 s | IGG guide; BBO "waiting for 5 minutes", Leave after about 31 s; 52pk 40-50 s under full sail |
| Voyage EXP | x2 under way, for 120 s in 2400 s; then the usual rate; none at anchor | factor as before (hearsay); none at anchor BBO; the limit is ours |
| Party | members within 30 units go in together | 0.70 item "Sea Mermaid" needs the whole team [strong hint] |

Voyage EXP per hour of sailing, in minutes of the ordinary rate: before, a storm every 35 minutes on average (10 calm, then
4 % a minute) with 2 minutes at double rate gave about +3.4 (and without end to a captain who kept turning inside it); now at
most +3.0, however many storms he looks for.

Three strengths are known (Wild, Desperate/Ultimate, Perfect storm: 52pk 2005-01-13 [low]; names IDName00000330-332; scenes
1900004 and 1900005 share the sea file). Only the Wild storm is built; the others are for later ship levels [open].

Server SeaWorld.Storms.cs and ClientSession.Storm.cs; whoever logs out inside wakes in his last port with the ship at the
dock, as after a logout anywhere at sea (ClientSession.Position), and nothing happens before the scene has loaded. Bots and Auto Navigate steer
round storms (Navigator.AimRoundStorms); a bot that is caught leaves as soon as it can. Client: World/Sky/StormCloud.cs.
Tests: StormSceneTests, StormAndSailingAuditTests. **[game]** 2026-12-25: cloud by day, dusk and night, entry by sailing in, scene, damage, Leave, both ways out by themselves
(2 minutes on one course, 5 minutes at anchor), a party (each member leaves for himself), sinking, lightning, flashes off,
German and Turkish texts. Auto Navigate and bots sail round a storm: on the chart the server steers to a port mark, so the
client sends the ship to a point beside the storm and to the mark again from there (Navigator.SailToMark).
The client holds the scene's fog to a haze and gives it shorter, higher seas (SceneEnvironment), as the sea camera stands some
290 units off.

### 5b. Before (2026-12-12, replaced by 5a)

- Before this audit storms did not exist: the client drew rain and lightning only with the ExtendedWeather option (off; since replaced by the city weather, docs/city-weather.md),
  and the server never sent a storm.
- Sources: IGG "Sea Storm" page (igg-site rules_found row 89 / v4 row 23): dark clouds and lightning on the high seas,
  hull and sail damage, wounded sailors, danger of sinking, large voyage EXP, anchoring reduces the damage, escape by
  sailing one direction for a few minutes or staying in place. NpcMenuStr mentions storms; Suspend.ini: navigation EXP
  from "sailing in High Sea or storm Scene"; forums-en row 34 (hearsay): double / four times Voyage EXP.
- **[fixed] Server** (ClientSession.Storm.cs, ShipRules.Storm in seanpcs.json rules, all numbers marked estimates): after
  CalmSeconds (600) a moving ship on the world map rolls 4 % a minute; the storm gathers 70 units ahead on her course
  ("Dark clouds and lightning gather to the north! Keep away from the storm..."), 35 units radius, for 90 s. Caught: every
  5 s -2 % hull and -3 % sail of the maximum (30 % of that at anchor), 35 % chance of a wounded sailor; hull 0 = ship lost
  ("storm"). Escape after 120 s on a steady course (turns under 30 degrees) or 180 s at anchor. Voyage EXP x2 in a storm.
  Scene state sends WeatherType 5 and WindLevel 4 while caught. GM: `/storm`, `/storm now`, `/storm off`.
- **[fixed] Client**: SceneEnvironment treats WeatherType 5 with wind >= 4 as a storm cell; WeatherProfile then uses the
  storm sea and rain/lightning profile without ExtendedWeather; WeatherFx plays the wind loops (SE2006/2007) in a storm.
- **[game]** /storm and /storm now on the world map: warning, "Your ship is caught in a storm!", "Wind Power Level 4" on the
  HUD, hull 430 -> 358 and sail to 0 within ~30 s, "A sailor is hurt by the storm" (11-storm-worldmap.png,
  12-storm-worldmap-0..3.png).
- **[game][fixed] World-map storm visuals** (second pass): nothing showed because the world map's scene ini is flagged
  CITY, so WeatherProfile never made it a storm; the camera-box rain cannot be seen from that height, and bolts struck on
  the horizon outside the view. Now (client 0a05a56): WorldMapStorm draws a dark tint, drifting cloud shadows, a ragged
  cloud edge round the view and two wind-slanted rain layers between the 3D view and the UI, fading in and out over 3 s;
  no sun glint on the sea; WeatherFx puts the bolt on the sea inside the view, with the flash and thunder
  (70-worldmap-before-storm.png, 71-worldmap-storm.png, 72-worldmap-storm-lightning.png, 75-worldmap-storm-fading.png).
  0.70 has no world-map storm to copy (its Weather.dll rain and lightning are street-level effects; ini/weather/ocean
  has only sunny / cloudy / hcloudy skies): OpenVCO design. **[open]** the cloud area is not drawn at the storm's
  position while it gathers (the client is not told where it is; the warning names the direction).
- **[game][fixed] Sicily Beach washed out white**: the scene state sent the storm's WeatherType 5 (heavy cloud) whenever
  the captain was in a storm, also in a coastal scene entered from the storm; land scenes fog thickly with it. It is now
  sent only on the world map (ClientSession.Rules.cs). Replayed: /storm now, then Sicily Beach shows its normal weather
  (74-sicily-beach-after-storm.png; the client log shows the stale weather 5 replaced by 3 at once). Test:
  Leaving_the_world_map_in_a_storm_brings_the_coast_its_own_weather (it also passes without the change, so the original
  whiteout needed a timing the test does not hit).

## 6. Mining

- **[code]** pickaxe requirement, cursor 27 (chtou), animation 302 gather3 and the two-hand grip (commit 42e02cc) are
  right. **[open]** only 3 mining districts; ore nodes are the generic marker 4000065 in a 6 m ring at the centre's
  height, not on rocks, and have no enlarged click volume (EntityView.cs:253); Istanbul node 1026999-2 yields levels 1-11
  plus Cold Iron where the sources say 1-3 (kept on purpose by ContentGen Generator.ResearchWorld070.cs ~577: orphan
  levels have no other suburb), Cold Iron L3 in Athens / Alexander likewise; SP 2 a strike, 2500 ms cooldown and XP are
  unsourced; the Harvest script never clicks ore objects, has a hard-coded SP < 2 check, and HarvestPanel says "tool: in
  your bag" when the tool is worn.
- **[game]** (second pass) Istanbul Suburb Mining District (1026999-2) with a Pickaxe and Mining 10, run by the Harvest
  script (Scripts: Harvest): "Script running: Harvest - Harvesting at the Mining District (Istanbul Suburb): 2 gathered",
  the swing with the pick in both hands, "+792 EXP", "[Gain] You receive 1 [Impure Mineral]" every ~3 s and now and then
  "You found nothing this time" (90-mining-script.png, 91-mining-script-2.png). The script works through the Gather
  command, not by clicking an ore object; that is fine for the loop.

## 7. Sailing on the open sea

- **[game]** world map at about 8 units/s (Athens to Istanbul ~100 units), clock 720 real minutes a game month.
- **[fixed 2026-12-14]** [VKen85’s 2007 FAQ](https://gamefaqs.gamespot.com/pc/936963-voyage-century/faqs/46352)
  covers training at anchor on the high seas and the moving-in-a-storm exception in its Maneuverability and
  Experience sections. Check actual provisions each tick. The daily starvation flag can lag an empty hold.
  Provisioned high-sea time earns Voyage for the character and Maneuverability for the active ship, including
  at anchor. Other sea scenes retain the movement requirement. Sailing inside a storm can earn XP without supplies.
- **[revised 2026-12-14]** [XP rates and sources](ship-experience.md) list the hull-specific Voyage values, the
  estimated Maneuverability curve, and the unchanged trade and combat estimates. High-sea training ticks every
  ten seconds for the character and the active ship, with the existing estimated storm multiplier while moving.
  The short gold and cyan floaters show only the credited amount and `xp`. The fleet window retains the track names.
  The starter hull is tier 0 even as attributes rise.
- **[fixed]** Provisions out: `Starving` gives the minimum speed, with a warning when supplies
  last under 2 days (ClientSession.Rules.cs / Scene.cs). HUD provisions icon read "Provision"/"Victual", which the server
  never sends; it now shows while SupplyDay < 3 at sea, as the 0.70 role class does (HudScreen.cs).
- **[fixed]** Speed model: sail durability slows only below 66 % (woniu rules row 4; v4 row 29); full speed with 42 % of
  the crew limit + 1 (52pk guide, v6 rows 70/90); hull damage turning factor 0.7 (-30 %); load over 70 % matches.
- **[fixed] Click close to the ship made her circle the point for ever**: ShipManeuver capped the speed at steerage way
  (25 % of cruise) and the arrival glide at 20 %, so a goal inside that turning circle (beside or behind her) was orbited
  until the planner's 900 s limit. She now slows below steerage (to 5 % of cruise) until the circle through the goal
  fits, backing her sails at twice the coasting rate; and a plan that swings the bow more than 540 degrees gives up into
  one straight leg (stop condition). [estimate: no 0.70 figure; the engine's sea AI stops near a point and re-routes]
  **[game]** Athens offshore: a click 11 units off the port quarter is reached in ~20 s with one turn
  (33-offshore-near-click-2/5.png); world map: a click 2.6 units behind the stern reached in ~2 s (32-near-click-turning.png).
- **[fixed] Anchor marker vanished a split second after a sail order**: DestinationAnchor hid itself when the ship moved
  less than 2 cm in one frame for 0.8 s; a ship gathering way (and the 1/22-scale world-map ship) moves less than that a
  frame at high frame rates. It now measures movement over a distance (10 cm, 2 cm on the world map) within 2 s, and the
  world map's arrival radius is 0.4 instead of 6 units. **[game]** marker stays up while she sails and goes on arrival.
- **[fixed rc10]** provisions: a meal every 30 s (17173 2007), one provision per 10 sailors at full sail, down to 9 % with
  the sails lowered or at anchor (docs/sea-and-sky.md "Provisions"; Soldier96 rc10). **[code][open]** scurvy once a day only; wind is not modelled (always level 1); sail curve, turning loss and crew factor are fixed
  values; no oars, no square / triangular wind angle; Voyage skill has no speed effect; AddShipSpeed items unused;
  months are a fixed 30 days.
- Note: world-map clicks next to some coasts are snapped to the nearest open water of the navigation mask (e.g. a click at
  (-232, -265) near Athens goes to (-235, -256)); the ship stops there and the marker goes, as intended.

## 8. The yellow "0" on the ship portrait

- It is `S/Level`, the ship level (0.70 interface_main.ini ShipAttrib0 "ShipLevel: S/Level"; Suspend.ini
  [Other_000010520] "CurrentShipLevel ${S/Level}": the highest of Maneuverability, Weapon and Structure, one ship level per
  10). TEXTURES/object/ship/0 exists, the server sends type.Tier (0 for the starter), and the 0.70 capture
  95-v070-final/20-sea-start.png shows 0 too. **0 is correct.** [fixed] the badge now has the original tooltip.

## Tests

`tests/OpenVCO.Integration.Tests/StormAndSailingAuditTests.cs` (10 tests: storm catch / damage / end, coast weather after
a storm, identifier authentication option and payment, sail knee, telescope levels, five near-goal manoeuvres) and the
existing ShipManoeuvreTests and Discovery tests: all pass (only these were run).

## Commits

- Server: 6bdf41f (storms, near-goal manoeuvres, speed / provisions, discoveries, tests); 017d8ff (identifier
  authentication option, record count, storm weather only on the world map, tests).
- Client: b2e4cf4 (storm weather, sail marker, splash, sinking, HUD fixes, firing arcs option, QA bridge); 0a05a56
  (world-map storm visuals).
