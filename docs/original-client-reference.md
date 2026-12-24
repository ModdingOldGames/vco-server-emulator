# Original client reference (text spec)

Text-only reference of the original Voyage Century Online beta 1.21 client (Core.exe, "The Expedition of Lord 0.21") UI/UX and graphics, recorded by driving it against this emulator on 2026-12-04. Screenshots and videos are kept outside the repositories (local audit folder). Values marked as coordinates are pixels in the fixed 1024x768 layout. INI values are facts read from the user's install.

## 0. Test setup and method

- Original client: beta 1.21 install, `voyage/Core.exe` ("Client-side Version The Expedition of Lord 0.21"), launched from the voyage folder with `cmd /c start "" Core.exe $` (parent exits immediately, so the parent-kill check is harmless).
- Renders natively on Windows 11 (DX8 through the OS compatibility layer): **no d3d8to9/dgVoodoo wrapper was needed**. Core.INI already ships `full_screen = 0`, `screen_x = 1024`, `screen_y = 768`: the game opens a **borderless 1024x768 window** (no title bar).
- On start a Win32 message box asks "Current resolution is different from default setting, do you want to change resolution to default setting?" (Yes/No; answer No keeps the desktop mode).
- Server: own C# emulator instance (publish build copied to a scratch dir) on 127.0.0.1:3000/3001 with 4 playerbots (Marco socialite, Helena grinder, Diego trader, Ines pirate). GM slash commands have no permission check in C#, so the audit account used /tp, /go, /ship, /talk, /money directly.
- Input: the client reads input with **GetCursorPos/GetAsyncKeyState** (GameProj.dll, Login.dll, UILogic_Main.dll, wn_3dwnd.dll import them), so PostMessage input is ignored; real SendInput with the window in the foreground is required.
- Capture: Windows.Graphics.Capture (ffmpeg gfxcapture) of the game window; short MP4 bursts for animation.

## 1. Front end

### 1.1 Splash / server ENTER screen
- Fully 3D animated backdrop: a three-masted ship sailing towards camera on a low sun sea, sun flare, slow camera move (the ship sails away into the distance during the next screens).
- Logo "VOYAGE CENTURY" (sword through the C) top-left (x 20..215, y 60..120 at 1024x768).
- Bottom-right: big compass rose (centre ~ (720,640), radius ~130) with N/E/S/W gold letters, left/right blue triangle arrow buttons (~(485,590) and (965,590)) to cycle servers, ENTER (850,714) and EXIT (960,714) in gold serif caps.
- Bottom centre: blue ribbon banner with the current server/region name from login.ini `desc` ("Exploiter") (x 330..700, y 720..750).
### 1.2 Server select "CHOOSE A SEVER"
- Parchment chart of Europe/Mediterranean (x 85..665, y 228..715) with burnt gold frame, title "CHOOSE A SEVER" (sic, original typo) in gold caps, server entries as scroll banners with a green ship-wheel icon ("Localhost"), PREVIOUS / EXIT buttons, a treasure chest with spilled gold bottom-right.
### 1.3 Account login
- Right-side hanging board (x 805..1022, y 237..540) on a brass rod: "ID", "Password" (masked with dots), "Identification code" fields (navy inset boxes, white text), "LOG IN" and "CANCEL" in gold caps, a checker image (captcha placeholder) and a small virtual-keyboard icon below.
- The client requires a non-empty Identification code before it sends Login (typing anything works with the emulator). Typed text uses a caret "_".
### 1.4 Character select
- Ship deck at sea, camera looking up at the selected character standing at the rail; sunset sky with sun flare.
- Two slots: left and right each with name banner (blue ribbon), ENTER, CREATE, DELETE (gold caps); PREVIOUS top-right; centre bottom bar shows game points "Free".
- With an empty account the first view is a wide shot of the ship; after creation the camera frames the character on the chosen slot.
### 1.5 Character creation
- Step 1: deck scene with two archetype characters standing at crates (one leaning over a map). Click a character to select it (camera dollies towards it), NEXT.
- Step 2: right panel (x 650..1020, y 140..635): archetype description text (merchant: "Trading rather than plundering..."; Mongolian: "Mongolians are the most tenacious..."), "Character naming" field, "Hair Color" and "Face" arrow pairs (blue triangle buttons in gold rings), skill list with icons and level (Voyage, Eloquence, Sea Battle, Bare-handed Fighting, Falchion-playing, ...) with a small scrollbar. Original bug: the list draws rows outside its clip rect, overlapping PREVIOUS.
- Face cycling alternates male and female heads on the same body (female heads with long hair appear on the male merchant) - see note in the gap list. Hair colour steps are subtle dark shades.
- Step 3: city chart (parchment map, x 585..1005, y 135..605) with yellow pin + orange label per city (Istanbul, Athens, Beirut, Alexandria, Tripoli, Lisbon, Seville, Barcelona, Genoa, Venice, ...). Labels overlap and truncate ("GENO", "CE VE", "ONA BARC"). Clicking a city shows a vertical scrollbar in the description box below the map (box stays empty with the emulator). PREVIOUS / NEXT.
- After NEXT the character is created and the select screen returns.
### 1.6 Loading screens
- Login -> world: 4:3 artwork letterboxed in black (e.g. a sunny Mediterranean market street), logo bottom-left, "LOADING......" bottom-right in white caps, and one "Game Instruction" tip line centred in the bottom black band in small white text.
- Port -> sea: same layout with a sea/island artwork.
- GM /go: plain black screen then the scene pops in (no artwork) - emulator path.

## 2. HUD (land)
All positions are for the fixed 1024x768 layout.
- **Minimap** top-left: round parchment-coloured map disc (centre (88,88), radius ~55) in a brass ring, N/E/S/W letters around it (N top centre, W x=10, E x=162, S y=176), green arrow = player heading, small orange icons = NPCs. Player coordinates "45.4   -16.2" above (large white digits with dark outline, x 13 and x 120, y 14). A blue ribbon below with the scene name ("Athens Port"). A rolled-scroll icon at (28,45) opens the overall map (tooltip "Click to switch to the Overall Map, Shortcut Key Ctrl+M"). Hovering the disc shows the player name.
- **Top-right**: empty square portrait/target frame (972..1022, 2..62) with a brass curl; HP bar red "110/110" (920..995, y 76) with heart icon, SP bar blue "100/100" (y 101) with figure icon, money "1000" (y 133) with coin-bag icon; a small provisions icon at (935,18) ("Provision Insufficient, please replenish as soon as possible...").
- **Chat** bottom-left (x 0..310): transparent lines (no background until hovered), each line prefixed by a small green talk icon and "[Normal]Name:" then text, 23 px line pitch, wraps at ~300 px. On hover the panel grows upward to ~13 lines with a dark translucent background and up/down/scroll buttons on the left edge. Left column buttons: Stop screen scroll, Clear screen, Chat setup. Channel tabs at y=700: Public, Public Ch.., Chat amon.., Guild, Private Ch.., Team Chat (truncated labels). Mode buttons at y=724 (x 14/38/64/90): Private (Ctrl+2, "/M"), Team (Ctrl+5, "/T"), City (Ctrl+3, "/C"), Guild (Ctrl+4, "/H"). Input line at y=752 with the current mode prefix "[Normal]" and a send-mode button at (12,752); a bell icon at (303,757) opens chat expressions.
- **Shortcut bar**: carved ship-prow ornament (x 305..890) with 12 slots F1..F12 (x 390..822, y 742, ~38.7 px pitch) and page up/down arrows (860,735)/(860,757) with page number "0" (PageUp/PageDown).
- **Ship-wheel menu** bottom-right (centre ~(960,705)): handshake = Interaction (Ctrl+X), ship = Ship (Ctrl+Z), captain portrait = Character (Ctrl+C), book = Logbook (Ctrl+F), red "?" = Online Help (Ctrl+G), telescope = Command window (Ctrl+A), and three brass drums showing the clock; hovering the drums shows "Voyage Calendar 3/25 3:00, Year of 1556".
- HUD tooltips: dark translucent olive box with thin gold border, title "Interaction (Shortcut Key Ctrl+X)" where the key is green, body text white with highlighted phrases in yellow.
### 2.1 Sea HUD
- Under the minimap: sail control - ship icon (18,195), left arrow (45,203), 4 sail-stage segments, right arrow (183,203), "Wind Power Level 1" label (120,182), speed "0.0" (38,187); a green dashed line under the segments. Tooltip "Speed-up Button: Click to speed up (There are eight speed levels)".
- Minimap switches to a blue sea chart with the port anchor icon.
- Top-right block: ship picture in the portrait frame, Hull "400/400" red, Sail "300/300" white, Sailors "10+0/30" teal, SP "100/100" blue, cargo "1/0/0", money.
- Above the hotbar: two ammo slots (cannon-ball icons with count "100" at (655,700) and (733,700)) flanked by long red broadside reload bars (530..632 and 748..850, y 708). Tooltips "Current Use Cannon Balls - Left-click the button to select other types of Cannon Ball on board" and "Cannon Loading Completed".

## 3. Windows
Common style: navy, slightly translucent body; top bar is a brass rod with rope and rivets; title centred in a gold serif bitmap font; red square X close button at top-right; thin gold inner rules; tabs are dark trapezoids with small white labels truncated with ".." ("Equipm..", "Ammun..") that pop out to the full label on hover with a yellow box. Windows open at fixed anchors (no drag observed), most on the right (x 686..1022, top 125..140) and NPC windows on the left (x 2..348, top 185).
- **Character Property** (Ctrl+C): tabs Basic / Skill / Society. Basic: paper-doll with 3D character (rotating idle), 8 equipment slots around it (hat, (neck), coat, weapon, 2 rings left, gloves/accessory, 2 rings right), stats column with icons: HP, SP, Attack, Defense, Accuracy, Dodging R., Load "15.00/100.00". Skill: 3-column list of truncated skill names with levels ("Voya.. 1", "Falch.. 1", "Axe-.. 1", "Shoo.. 1", "Bare.. 1"), "Special Skill Point: 0" and 4 special slots. Society: Nation (Greece), Reputation, rank medal value, Notoriety (masked bandit icon), Title dropdown, "Amity with other countries" list. Lower half: bag with tabs Equip.. / Article / Item, a bag silhouette on the left and a 6x3 grid, footer with a red button and money "1000". Starter items: Old Cutlass, European Male Casual Dress; Item tab: red HP potion x5, blue SP potion x5.
- **Command Window** (Ctrl+A): tabs Interact.. / On Land / At Sea; a 9x2 action icon grid (sit, trade/table, red X = attack, magnifier = inspect...), "Enable special Skills" 9x6 grid, "Body Language" 9x2 emote icons (a man in white shirt doing each pose). Right-click an icon to use it; drag to the shortcut bar.
- **Control Panel** (Ctrl+Q): gold caps menu RELOG, SET DISPLAY, SET SOUND, SET CHAT, GAME FUNCTIONS, STAFF, VERSION INFO, OPERATION, EXIT; each page replaces the list and has a "Yes" button and a back arrow at top-right.
  - SET DISPLAY: Brightness slider (Dark..Bright, Default button); special effects: Special effects for player, Dynamic light effects, Scene Projection (checkboxes), Effects of textures / particles / other players (sliders); seascape: Inverted image on the water (reflection), Water bubbles, Ripple on water surface, Quantity of inverted image, Show the number of detail (ships); landscape: Character's shadow amount, Environment model display distance; mode radio: High speed / Normal / High Quality / Customize (matches system_set.ini [display_*]).
  - SET SOUND: Sound effects and Music sliders Low..High.
  - SET CHAT: receive ordinary / private / common / party requests / battle info (Yes dropdowns), info column background slider, chat info colour picker ("Use custom color"), shield player's name field + Screen button, hide list, Cancel/Clear.
  - GAME FUNCTIONS ("Set Game"): allow others to join team, allow trade, automatic counter-attack, permanently display player names (default No), small-map background, Auto Route-seek (No), NPC names on the big map, goods names (Yes/No dropdowns).
  - OPERATION: radio matrix Character choice control / Camera control / Move control x Left mouse / Middle mouse / Right mouse. Defaults: choose = Left, camera = Left, move = Right (system_set.ini [con] select=0 camera=0 move=2).
  - STAFF: scrolling credits ("Producer Shi Hai", ...). VERSION INFO: "Massive Multiplayer 3D Online Game <Voyage Century> v1.0 ... Client-side Version The Expedition of Lord 0.21 ... Copyright 2004 SnailGame".
  - EXIT: centred modal "Do you really want to exit the game?" YES / NO; YES closes the client cleanly.
- **Logbook** (Ctrl+F): parchment page with tabs Discoveries / Memorabilia / Current Mission, round brass bullets for entries.
- **Online Help** (Ctrl+G): small window right "Voyage Century Online Help" with radio options GM instant help / Check Material Region / Players' community, Next / Cancel.
- **Interact** (Ctrl+X): tabs Make T.. / Guild / Friend-.. / Special; Make Team page: 10 member slots, portrait box, "Team Property" dropdown (Pilotage), Leave / Dismiss.
- **Ship** (Ctrl+Z): did not open on land without a ship view from the server.
- **Overall map** (Ctrl+M or scroll icon): full-screen orthographic top-down render of the current scene (768 px wide, black bars left/right), compass widget top-left with a red X (close) and red +/- buttons (two zoom levels: fit and 2x), exits as green round icons with "To Athens City" labels, NPCs as orange icons with names (Shipyard Boss, Docker), players as white/yellow squares, player as green arrow, coordinates "45.4 , -16.2" bottom centre. Esc does not close it; works at night (map shows night lighting).
- **Storage** (warehouse): 6x3 grid, "Load 100/500".
- **System Broadcast**: parchment popup top centre (x 365..658, y 2..153) with red X and "1/1" pager, e.g. client-side chat flood control "[System] In the Normal, messages can be sent at intervals of 2 minutes. You should wait for 1 seconds to speak."
- **[Information] popup**: navy box with orange border bottom-centre (x 365..658, y 570..622) with an item icon and orange text; the same line is echoed in the chat in orange.

## 4. NPC dialogue and shops
- Dialogue window at x 2..348, y 185..440: portrait square top-left (54x54), NPC name centred in the title bar (white sans), body text white, options yellow, one per line (18 px pitch), scroll arrows on the right edge. The window overlays the chat.
- Shop window "Shipyard"/"Sell/Buy" replaces the dialogue in the same rectangle: tabs (Equipm.. / Ammun.. / Item / Sail for the shipyard, Equipm.. / Material / Item for the blacksmith), 6x3 grid, Buy / Sell / Repair / Back buttons. **Buy and Sell are modes**: click Buy (tooltip "Press this button and move the cursor to the articles to be purchased... when click again, you can see the purchasing enquiry interface") then click an item -> quantity dialog "Please enter the amount of the item Cutlass you want to buy" with Yes/Cancel. Weapon shops open the Character Property window on the right automatically as the player side.
- Item tooltips in shops add "Unit Price 50" and for ship items "Cannon Attack Power 10, Cannon Fight Radius 150.00, Fire Angle 90.00, Loading Time 5000", "Equipment Install Requirement Ship Level 1" (green), "This article is unrepairable".
- Trade goods (Trader "Buy trade goods"): different layout - "AthensTrader" header, row of 6 goods icons with Name / Buy Price / Price rows and a Tax "1%" column, an empty slot, "No.Auditor's ship Cabin" cargo row of 6 slots with Name / Buy Price / Cost, Back button.
- Skill Tutor: Skill / Stunt / Title tabs, skill icons grouped as Fighting Skill, Collecting Skill (Mining, Timber-felling, Fishing, Planting), Producing Skill, footer "Click skill icon to select and operate!", Learn / Promote / Demote.
- Bank (emulator text dialogue), Guild Manager (founding needs skill level 11, 100000 silver), Official (noble title), Merchant Guild / Alliance masters (work), Tavern (provisions) all appear as plain dialogues.

## 5. Chat, bubbles, floating text
- Enter opens the input (caret in the input line), Enter sends, the line appears in the chat and as a **speech bubble** above the speaker: white rounded rectangle with black 12 px text, small tail at the bottom centre, wraps at ~100 px width, shown ~5 s (interface_main.ini [time] chat_delay = 5000).
- Chat colours (interface_main.ini [chat], ARGB): 0 normal 252,241,218; 1 private 168,255,0; 2 public 127,250,251; 3 team 0,207,195; 4 city 0,212,40; 5 guild 109,185,255; 6 guild notice 184,255,59; 7 department 162,123,252; 8 department notice 252,247,123; 9 GM 223,185,67; 11 255,255,0. Chat background 75,25,25,25 (A,R,G,B); line colour 255,97,78,43. [Information] lines orange-red, [Prompt] white, [System] yellow.
- [time] flash_delay 300, fadeout_delay 10, chatlist_delay 30000, attacklist_delay 5000. system_set.ini [chat] chathistory = 42 lines.
- Ctrl+2/3/4/5 switch the input prefix ([Private Ch..], [Chat amon..], [Make Team]); the input keeps the last sent text.
- Floating combat text over targets: "Miss" in large grey serif, damage numbers "-7"/"-6"/"-2" in green/yellow/red (by source), rising and fading.

## 6. Cursors
- Default: white quill feather (hotspot at the nib, top-left). Camera drag: small red ring. Over unwalkable ground/obstacles: red circle around the quill. Shop Buy mode: yellow pointing hand.
- MOUSE.INI defines 32 cursor states with 1-3 frame animations (normal / ldown / rdown variants): default, sword (j1-2), falchion (D1-3), pistol (pa1), NPC talk (npc1-3), door (men1-3; "player" was wrong, see the cursor audit), fist (qt1-2), axe (fu1-2), pick (ct1-2), identify (id1-2), pick-up (one/two), use (shiyong1-2), buy/sell (mai1), repair (xl1-2), drag (lt1); MouseShape.ini maps the hovered object's SelectType and the player's weapon ActionSet to a cursor id (hostile: fist/axe/pick/sword/falchion/pistol; ore + pick, tree + axe; loot; stall = NPC cursor; fort = pistol).

## 7. Hotkeys (tested)
| Key | Result |
|---|---|
| Ctrl+C | Character Property |
| Ctrl+A | Command Window |
| Ctrl+Q | Control Panel (toggle; first press sometimes ignored) |
| Ctrl+M | Overall map |
| Ctrl+X / Ctrl+F / Ctrl+G / Ctrl+Z | Interaction / Logbook / Help / Ship - opened via the wheel buttons; the keyboard shortcuts were unreliable (focus-switch timing) |
| M (alone) | nothing (hotkey.ini lists M without modifier, but the tooltip says Ctrl+M) |
| Enter | open / send chat |
| Esc | closes the topmost window (not the overall map, not shops) |
| Ctrl+2/3/4/5 | chat mode Private / City / Guild / Team |
| PageUp / PageDown | shortcut-bar page |
| F1..F12 | shortcut slots |
| W / Up arrow | camera moves in/down (can clip into buildings) |
| Left / Right arrow | camera yaw |
| F12, PrintScreen | save ScreenShot_NNNN.jpg (1024x768 JPEG) to ..\ScreenShot\ |
| Alt+X | exit (hotkey.ini HOTKEY_EXIT shiftkey 12) - not tested destructively; menu EXIT used instead |
| Tab, Space, I, B, K, Insert, Home | no visible effect |

## 8. Camera
- Land: follow camera, pitched ~40-50 deg down by default (vidicon.ini [main] DefaultAngle 681, DefaultDistance 11.0141, MinDistance 1, CameraH 2; angles look like milliradians: 0.681 rad = 39 deg). [little] MaxDistance 6, [big] 12, [huge] 200 with MinAngle 500 / MaxAngle 1200 (1500 for huge) = 29..69 deg. Core.INI camtransinit=3 camtransstep=1 camrotateinit=0.5 camrotatestep=0.2.
- Wheel zoom on land: character screen height ~170 px at the closest and ~85 px at the farthest (range ~2x); each notch moves smoothly (interpolated), ~6 effective notches.
- Left-drag horizontal = yaw (free 360). Left-drag vertical = pitch from near top-down to almost horizontal (horizon and sky visible); at low pitch the camera comes much closer to the character. The cursor turns into a red ring while dragging.
- No camera collision and no occluder fade (trees and walls can fully hide the character; W/Up can push the camera into buildings).
- Sea: per-ship sections (2011001: MinDistance 30, DefaultDistance 50, DefaultAngle 700, CameraH 5) - zoom range is far larger than on land (ship fills ~1/3 of the screen at min, a speck at max); low pitch shows the sky dome, clouds, stars, islands on the horizon.
- After a teleport or NPC talk the camera keeps its yaw; it does not auto-align behind the character.

## 9. Lighting, sky, weather
- Game time from the server: 1 game hour = 60 real seconds (emulator HourSeconds), calendar fixed at 3/25, Year of 1556.
- Phases seen in ~35 minutes: warm amber (login entry), deep blue night with dark-blue ground, neutral grey daylight (cobbles grey), red-brown sunset tint on everything, night at sea (dark blue sea, moonlit glitter, stars and grey clouds in the sky dome). Transitions are gradual (consecutive frames 3 s apart darken progressively), not a snap.
- Baked scene lighting (COL per hour) changes the cobblestone colour from warm brown to blue; characters keep a dynamic directional shadow (long and stretched at low sun) - RoleShadow/SceneShadow options.
- Night: building windows glow, lanterns on houses lit.
- Weather observed: clear (server Weather 3); no rain/snow seen during the session.

## 10. Ocean, ships, sea effects
- Ocean: deep blue animated normal-mapped surface with sun/moon specular glitter, horizon fog; shallow water at beaches is transparent over sand with a hard polygon shoreline (no shore foam).
- Own starter ship (2011001, small two-mast boat) rides the waves with pitch/roll; white V-shaped wake trail behind it while moving; masts and yards visible.
- NPC pirate ships (2011001 with reddish-brown sail cloth) show a strong cyan elliptical **halo** glow on the water around the hull at night (ship-model "halo" label, the night lantern light).
- Seagulls fly over the sea. Islands: green-topped limestone cliffs.
- Cannon fire, hits, sinking: not observable (pirate ships not selectable with the emulator - see server issues).

## 11. Characters and animation
- Idle: subtle breathing idle; walk/run on right-click move with a cyan target ring on the ground at the destination.
- Bots: walking, attacking crabs/turtles on the beach (attack swings with floating damage numbers and "Miss").
- 18 Body Language emotes exist in the Command Window (wave first); none played with the emulator.
- Name plates: not shown by default (Game Functions "permanently display player names" = No); hover over the minimap shows the player's name.

## 12. Scenes visited
Athens Port 1024002 (day, sunset, night), Athens City 1024001 (night, lit windows), Athens wild 1024999 (forest, dense canopy), Athens offshore sea (via Docker "Set sail"), sea 1000001 (via /ship).

## 13. Unity remake gap list (prioritized)
Compared with OpenVCO2007Client at commit 014bff5 by reading the code (not run). Paths are under Assets/OpenVCO/Runtime/.

**P1 - core feel / controls**
1. Mouse mapping is inverted: original = left click select/talk/attack, left-drag orbit, right click move/sail (remappable on the OPERATION page). Unity: left click walks/selects, right-drag orbits (Camera/OrbitCamera.cs, Game/WorldController.cs). Add the 3x3 remap.
2. Hotkeys: original uses Ctrl+C/A/Q/X/Z/F/G/M, F1-F12 bar, PageUp/PageDown pages, Ctrl+2..5 chat modes, W/Up and arrow camera keys, F12 screenshot. Unity uses invented single letters (UI/GameUi.cs, UI/Screens/HudScreen.cs).
3. Camera: land range is hardcoded 3..60 with multiplicative jumps; original uses vidicon.ini [main]/[little]/[big] (~2x size range, smooth notch interpolation, pitch 29..69 deg via milliradian angles, closer when pitched low) and per-ship sections with no clamping. Use Core.INI camtrans*/camrotate*.
4. Cursor: no cursor system. Original: animated quill and 32 MOUSE.INI states chosen by MouseShape.ini (SelectType x weapon), red ring while orbiting, buy/sell/repair hands.
5. HUD layout: status block must be top-right (portrait frame, HP/SP bars, money, provisions icon), target frame is the top-right portrait, shortcut bar F1..F12 with PageUp/PageDown, chat with 6 tabs + 4 mode buttons + stop-scroll/clear/setup and hover-expand, wheel buttons mapped Interaction/Ship/Character/Logbook/Help/Command + calendar drums.
6. Sea HUD: replace the code-drawn box with the original sail-level bar (arrows, 4 segments, "Wind Power Level N", speed), hull/sail/sailors/SP/cargo block, ammo slots + red broadside reload bars above the hotbar.

**P2 - windows and interaction flow**
7. Character Property needs Basic/Skill/Society tabs, 8-slot paper doll with 3D model, truncated labels that expand on hover; bag Equip/Article/Item 6x3 with money footer.
8. Command Window: Interact/On Land/At Sea tabs, special-skill grid, 18 Body Language emotes (right-click to use, drag to bar).
9. Control Panel: the 9 original pages (display options matching system_set.ini display_* presets, sound, chat filters/colours, game functions, operation remap, staff, version, exit confirm modal).
10. Shops: Buy must be a mode (click Buy, then item -> quantity dialog), shop replaces the dialogue in the same left rectangle; weapon shops open Character Property as the player side; trade-goods window has its own layout (goods row with Buy Price/Price/Tax, ship cabin row).
11. Overall map: orthographic top-down render of the scene with exit/NPC icons and labels, 2 zoom levels, compass close widget; Esc does not close it (Unity uses a 2D chart and closes on Esc; keep the chart as a separate sea map if wanted).
12. Tooltips: olive/brown translucent box, thin gold border, centred lines, coloured item lines, "(Shortcut Key Ctrl+X)" in green on HUD tooltips; anchored next to the control, not following the mouse.
13. Chat bubbles over heads (white rounded box, tail, ~5 s), System Broadcast parchment popup, [Information] popup bottom-centre + orange chat echo, client-side chat flood control message.
14. Floating combat text style: grey serif "Miss", coloured damage numbers rising.

**P3 - front end and visuals**
15. Login: 3D animated ship/sea backdrop with compass-rose server ENTER screen, parchment "CHOOSE A SEVER" server chart, hanging ID/Password/Identification board. Character select/create on the ship deck scene with the two archetypes, not a void; "Free" points bar.
16. Loading: letterboxed 4:3 art with "LOADING......" and a Game Instruction tip line.
17. Night effects: stars and clouds in the sky dome, NPC ship lantern halo on the water, lit windows; seagulls at sea.
18. Ships with no sail item should show bare masts (Unity always builds sails).
19. Name plates hidden by default (option "permanently display player names").
20. Remake extras not in the original (keep behind options or document): fog-of-war sea chart, minimap entity dots, target-frame action buttons, Tab targeting, Stop/Half/Full/Land buttons, free-fly camera, coloured name labels, walking away closes shop, /w and @ whisper.

**Do not replicate**: global input polling (camera rotates from input in other apps while unfocused), skill-list rows drawn outside their clip rect, overlapping city labels, skill window under the dialogue window.

## 14. Emulator issues found during the audit (server bugs to fix)
1. Emotes: client sends 0x10 HashedCommand with the emote id (e.g. wave_1); the emulator logs "emote" but never broadcasts the action back, so no emote animation plays (all 18 tested).
2. /ship <sceneId> spawns the player at sea as the walking land avatar standing on the water with the land HP/SP HUD, instead of the own ship. Docker "Set sail" works correctly.
3. Sea NPC ships (seanpcs 901 "Light Pirate Ship") are not pickable by the original client: no attack cursor on hover, left-click sends no 0x08, so sea combat cannot be started from the UI. Probably missing SelectType/selectable properties in the sea NPC 0x0d set.
4. Provisions cannot be bought: Docker and Tavern Keeper "Buy provisions" send shelf/item/prices + "Click an item to buy it..." but the client opens no shop window (view id not bound to a shop window / no open script). New characters start with 0 provisions, so the ship stops seconds after leaving port ("Your ship has run out of provisions").
5. Starter ship 2011001 renders with bare masts even at full sail level (no sail cloth/appearance sent); NPC copies of the same model do get sails.
6. Shipyard "Buy cannons": only Equipment and Ammunition views are sent; Item and Sail tabs show stale contents.
7. Trade goods (Athens Trader): only the first 2 of 6 goods get Buy Price/Price values.
8. Dialogue options show a leading literal "|" ("|Set sail", "|Goodbye").
9. NPC dialogue portrait box is empty.
10. Character creation: city description box empty (CreateInfo city description key 0); face list cycles female heads on male bodies (face sex flags / role filtering likely wrong).
11. GM /go: minimap scene caption keeps the previous name ("Athens Port" in Athens wild) and the transition is a black screen without loading art.
12. Dialogue window stays open across the port -> sea scene change.
13. Shop windows are not closed by Esc nor replaced by a new /talk (next dialogue hidden until the shop X is clicked) - check against the original server's close/open packets.
14. Bots send some chat lines as 0x0b TextCommand which the server rejects: "MISSING command 'Buy low in one port, sell high in the next.'" (19x) - the only WARN in the protocol diagnostics during the session.
15. /give exists in source but not in the published build used (falls through to the help text); /talk works at any distance (no range check - fine for GM, not for normal play).
16. config World.Hour is effectively ignored (hour derives from UTC / HourSeconds); calendar date never advances (3/25).

**Status (2026-12-04, emulator):** fixed and covered by tests/OpenVCO.Integration.Tests/OriginalClientAuditTests.cs unless noted.
- 1: DoAction names resolve through ActGroup.ini ([0] animation -> code -> [prior] index) and 0x11 goes to the player and the scene.
- 2: the open ocean (group 1000) is sailed as sea since 5ccec33 (the audit used an older build); ships there now use the ocean object kinds 0x68-0x6a, as the C++ reference does.
- 3, 9: SelectState 1 on NPC ships and monsters, 23 and Photo (= model, interface/icon/<model>.tga) on NPCs. Not re-checked in the original client.
- 4: provisions (view 24, no window in the beta) are sold on the shop window's item tab (views 15/23/17); new characters start with 30 provisions.
- 5: the own ship's rigging set (cannons, S/SailTex, S/Flag, sail HP) is re-sent as one 0x0d after the ship is shown and after 0x0f (the client only rigs a ship from such a complete update). Not re-checked in the original client.
- 6: the shipyard's item and sail tabs get empty views (19, 22).
- 7: GoodsInfo carries a price for every goods slot; buying above the trading skill is still refused.
- 8: options go out as type 3 (type 2 gets the client's "|" prefix from numtostring.ini [DlgNpcMenu]).
- 10: creation keys carry (group << 24 | sex) per Login.dll, cities carry their city.ini description key and are listed per role group.
- 11: SceneState always carries CityName. The loading picture is client data (switchscene.ini [selectpic], else the scene's SCENEPIC, which the beta install lacks for most city scenes), so /go to such scenes stays black.
- 12, 13: CloseMenu (with the shop/warehouse/shipyard views) on talking to another NPC, on Goodbye and before every LeaveScene. Esc not closing shops is the original client's behaviour.
- 14: a 0x0b line whose first word is a command but does not parse as one is chat.
- 15: /give is in the republished build (publish/win-x64). /talk range unchanged (GM command).
- 16: not addressed.

**Audit 3 (original client, 2026-12-04 evening):** 1, 2, 3, 4, 5, 6, 8, 9, 11, 12, 14, 15 confirmed fixed in the original client; 7, 10, 13 not re-checked; 16 unchanged. Details in section 35.

## 15. Not covered (time, or blocked by emulator gaps)
- Sea combat effects (broadside fire, projectiles, splashes, hits, sinking): blocked by issue 3; land combat only seen on bots at a distance.
- Weather other than clear (rain, storm, snow) - no way to change weather from the client; the weather INIs exist under resource/ini/weather.
- Mail, guild, friends, party, player trade, stalls, crafting/gathering windows: only entry points captured (Interact window, warehouse mail "There is no mail for you", Guild Manager dialogue).
- Sound: no audio capture; viewsound.ini maps item kinds to UI sounds (e.g. medicine SE3023, coat SE3007, sword SE3013, gun SE3015, money SE3006, ammo SE3022) and Soundeffect.ini lists SE5000+ effects.
- Window dragging / z-order: windows open at fixed anchors; dragging was not exercised.
- Name-plate styles per entity type: the "display names" dropdown did not open under automation.

# Second audit (2026-12-04, afternoon)

Covers what section 15 left open. Same client install, same method; screens, videos and logs live in the audit folder outside the repos (screenshots/60-audit2 .. 73-recheck), server consoles in server-console-audit2-a.log (audit folder) / server-console-audit2-b.log (audit folder), client file-open trace in client-file-trace-audit2.log (audit folder), static sound reference in sound-map.md (audit folder).

## 17. Second audit setup
- Emulator: vco-server-emulator openvco at aa9a6ce plus a new GM command `/weather <type|off> [wind] [hour]` (per-session override of WeatherType/WindLevel/Hour in 0x0c SceneState), published to a scratch copy; 4 playerbots (Marco socialite, Helena grinder, Diego trader, Ines pirate). Account auditor2, character Auditwo (merchant, Athens). For the guild test the scratch copy's rules.json Guild section was relaxed (founder level 1, fee 1000, no supporters).
- Client launched with `cmd /c start "" Core.exe $` (without the `$` argument the launcher shows "Please update the client" and exits). The resolution prompt is a Win32 #32770 box and was answered by BM_CLICK on its "No" button.
- Sound evidence, two independent ways: (a) WASAPI loopback recording of the default output (PyAudioWPatch in a scratch venv) cross-correlated (FFT, 4 kHz mono) against every file in resource/sound; (b) a Frida hook on CreateFileA/W inside Core.exe that logs every resource path the client opens (in-memory only, nothing written to the install). Sound files are opened once and cached, so the trace shows the first use of each sound.
- Windows not draggable, so all coordinates below are for the fixed 1024x768 layout.

## 18. Sea combat
- Selecting: left-click on a pirate ship selects it; a dark name box with the ship name and a red hull bar + white sail bar appears above it (no ribbon). Selecting alone does not attack.
- Command Window, At Sea tab, row 1 (tooltips): **Set sail** (click a target to sail there), **Cast anchor** (only offshore), **Force Attack** ("after clicking, if possible, the target will be attacked forcefully; only after an object is selected"), **Discovery** (high seas exploration with sailors), **Turn on fire automatically** ("attack the target ship automatically and continuously; attack near pirate ships while attacking"), **Escort** (follow a chosen object, high seas only), **Dispose of stolen goods**. Right-click an icon to use it; Force Attack + auto-fire produce "[Prompt] Open automatically fire" in chat.
- The own ship then turns to bring a broadside to bear and fires on its own (server: "fires 2 x ammo at Light Pirate Ship: 1 hit(s)"). Effects: small white smoke puffs along the firing side, tall white water columns (splashes) where balls miss, floating damage text over the target ("-14" in red, "Miss" in red serif), a cyan glow ring on the water around a ship during exchanges, and the HUD reload bars refill. Skill-ups during the fight show as yellow "[Upgrade] Your ship's Weapon reached level N" lines and the bottom-centre information box.
- Sinking (own ship, hull 0): the hull settles with white debris/flotsam floating around it for ~3 s, a System Broadcast parchment "Your ship was sunk by the Light Pirate Ship" (1/1), black screen, then the player stands on the quay of the last port (Athens Port 45.4,-16.2) on foot. The ship is now a wreck: Docker/"Set sail" answers "[Prompt] Your ship is a wreck. You have to have it repaired at the shipyard before you can sail off"; Shipyard "Repair hull and sail" pops a small modal "RepairFee:0" Yes/Cancel.
- Boarding / ram / hook: not offered in the At Sea grid for a fresh character (they are learned special skills); not tested.
- Ship Property window (opens on the right next to the Shipyard shop): Ship Type/Name header, 3D ship model, sailor/sail/hull icons with counts (7, 320, 420), cannon slots, Maneuverability/Military Equipment/Structure levels with progress bars, Ship Level, Maximum.., Ramming, Square Sail, Fore-and-aft, Oar Propulsion, Loading, Turning, Total Sail; bag tabs Equip/Article/Goods/Ammunition/Sail.

## 19. Weather, wind and hour
- WeatherType 3 = sunny (blue sky, white cumulus, bright water), 4 = cloudy (grey overcast, dull grey-blue sea), 5 = heavy cloud (darker storm clouds, darker water). Any other value (0, 1, 2, 6..10) keeps whatever weather was loaded before: after 5 the sky stayed overcast for 0..10 and only switching back to 3 cleared it. Changes apply live without a scene reload.
- No rain, snow, lightning or fog particles at any WeatherType or WindLevel 0..12 (port and offshore). The rain parameters exist only in the Storm-engine weather.ini sections, which the beta does not select from WeatherType. No weather sound (se2003..se2012) was ever opened.
- WindLevel only changes the sea HUD label "Wind Power Level N" (and ship speed); no visible wave change at 0..12.
- Hour selects the sky/light set: 06 dawn, 12 day, 18 dusk, 22 night (dark sea, dark sky), combined with the weather type.

## 20. Mail
- Writing needs "Ordinary letter paper" (Item tab; tooltip "Ordinary letter paper, Amount 3"). Right-click it: a parchment scroll "Message" opens centre screen: Send to (combo + red X), Text box, footer "Your message should be within 140 ..", wax-seal "Send" button and a quill. One paper is used per letter; [Information] "Your letter to X has been sent".
- New mail: a closed envelope icon appears above the ship wheel (~866,645). Click -> modal "You have 1 message(s). Start to receive? (Messages will be lost if you go off line or switch scenes while receiving.)" Yes/Cancel -> the envelope turns to an open yellow envelope; click it -> the same scroll in read mode: Addresser, Delivery Time (2026-12-04 12:39), text in yellow, Reply / Save / Delete, page arrows "1/1".

## 21. Guild
- Guild Manager dialogue -> "Guild affairs" -> text "Founding a guild needs a skill of Level N, X silver coins. You can also apply to an existing guild." with "Found a guild (X silver)", "Join a guild", "Goodbye".
- "Create a Guild" window (centre, 365..705 x 187..452): Guild Name field, Guild Symbol with blue arrow buttons around a flag icon (white cross on red), "G Tenet" text box, Yes. Success: "[Information] You founded the guild Auditors for 1000 silver coins."
- Interact (Ctrl+X) > Guild gets four sub-tabs: **Guild** (Guild Symbol, Membership, Upper Limit, Guild Level, Guild fund, HQ site, Business Degree, Industrialization, Allied Guild / Hostile Guild lists, tenet box), **Members** (Member grid: name in green, title, "Leader"; detail rows Name, Nationality, Rank of nobility, Total Skill Level, Contribution), **Affairs** (buttons Offer up.., Tenet Edit, Guild Dip.., Departm.. x3, Initiate P.., Repeal.., Accept.., Close joi.., Guild Dis.., Exit Guild), **Military** ("Guild Battle": Guild State, Military Barbette, Barbette Durability, Cannon Skill, Attack Fleet, Warship Skill, DF Member, DF Soldier Training, Lansquenet Member, Lansquenet Training as 0/0 bars; Keep Ne.., Enter Bat..).
- With the emulator the Guild page stays blank (no symbol, level, fund) and no guild name shows on the name plate.

## 22. Friends and the Special tab
- Interact > Friend-making: "NameList 1/1", sub-tabs Hail-fellow / Blacklist, list rows (online friend in green), right side portrait box and rows Name / Nationality / Rank of nobility / Total Skill Level ("Helena, Greece, -, 11"), buttons Join / Delete. Friends are added with the Command Window Interact icon "Make Friends" (select a player first); the test used `/cmd AddFriend Helena`.
- Interact > Special: table Title (honor points) / Position / Relations.., portrait, Name / Master and.. / Affiliated Guild, a score grid "Total Scores", buttons Private C.., Make Te.., Cancel.

## 23. Party
- Invitation: centred modal "Helena invites you to join a team." Yes / Cancel (same modal frame as other questions).
- After joining: Interact > Make Team lists the members (leader first), Team Property "Pilotage" combo, Leave / Dismiss; the HUD gets a team-member frame under the status block on the right (square portrait 950..1000 x 262..312, red HP bar, name under it).

## 24. Player trade
- Command Window > Interact tab icons (tooltips): Make Team, Leave Team, Make Friends, Exchange ("Click the Player you want to exchange (the icon will be highlighted). The exchange is possible only when both sides selected and then clicked each other. After that, Exchange window will prop up. Only selected Players can use this Function"), Repair, Pick-Up, plus guild/dye/inspect icons.
- An incoming request shows "[Information] Helena wants to trade with you. Select Helena and click Exchange to accept." bottom centre.
- "Trade" window top-left (2..345 x 2..420, over the minimap): upper row of 6 slots = the other side with an OK checkbox, lower row of 6 = mine with an OK checkbox, Yes / Cancel. Click an item in the bag then a slot -> modal "Would you like to trade Low-level Healing Potion? Please enter the quantity you want to trade in the inp.." with a number field. Ticking OK: "Both sides have to tick Confirm before the trade can be completed"; when the other side confirms: "Helena is ready to complete the trade. Click OK to finish."; then "[Information] The trade with Helena is complete." and the bag/load update (Load 15.00 -> 13.00).

## 25. Stalls (booth)
- Command Window > On Land > "Set a Booth" (tooltip: "Vending makes the trading between players more convenient... select in the Article Column items to sell or to buy. After that, click 'Start Vending' ... This Function cannot be used in sea").
- "Set up the Booth" window (right): "Sell/Buy List" with Selling Column / Purchase Column headers, 2 x 6 slots and an up/down scroller, "Goods to be sold earn at l..", "Goods to be purchased c..", "Set fees for repair" input, "Store message" box, "Start a B.." button, tabs Charac.. / Sail (sell from the bag or the ship cabin), the bag (Equipm/Article/Item) below and money footer. Hint: "Left-click the empty column to activate the trading interface... Right-click Trading Column to cancel the Articles Setup".
- With the emulator every item put into a selling slot is refused client-side: modal "You have reached the upper limit of the selling amount, cannot add new articles to be sold!" (see server bugs), so starting a stall could not be tested.

## 26. Skills, gathering and crafting
- Skill Tutor "Learn skills" window (left, 2..345 x 185..605, drawn over the dialogue window which stays open underneath): sections Initial / Fighting / Collecting / Producing with round skill icons and level badges; selecting an icon prints a status line "Learning [Sewing] costs [18000]. Do you want to learn?" (or "Promoting [Mining] to 2nd phase skills costs [0]..."), buttons Learn / Promote / Demote, then a Yes/Cancel modal. Hovering a skill shows its description tooltip. Prerequisite failure: "[Information] You have not reached Level 5 in the skill this one builds on. Come and learn it when you meet the requirement."
- Learning Mining puts a pickaxe in the Item tab; learning Sewing adds two icons to Command Window > On Land: "Click to open the Compose interface (Sewing)" and a second compose icon.
- On Land row (tooltips): Rest ("the recovery of HP and SP are accelerated ... cannot be used in sea"), Set a Booth, Force Attack, and a magnifier "Left-click to search for treasures" (can be dragged to the F-bar).
- Gathering: in the Athens wild Mining District, with the pickaxe equipped, clicking ore rocks did nothing and the treasure-search icon sends `scan`, which the emulator does not know (see bugs). No gathering animation or result could be produced from the UI.
- Compose window (left, 2..345 x 185..605; only after a relog, see bugs): header icon + product name, left box (Level 1 Cloth / Weight 1 / Level 1 / Material / Amount 1), right box ("Composition requires Sewing Skills Level 1 Material Consumption: Five shares of Linen or other Textile of higher Level"), skill combo (Sewing) and article combo (Level 1 Cloth, Level 1 Sail, Male Battling Hat, Male Sailor Hat, Male Peddler Hat, Female Battle Hat, ...), requirements box ("Need 1 ... (lack1)"), buttons "compou.." and Close.

## 27. Name plates per entity type
- Default (Game Functions "permanently display the player names" = No): no plates; hovering an NPC/monster shows its plate only while hovered.
- Option Yes: every player (own and others) gets a **blue ribbon banner** (scroll with curled ends, ~230 px wide) with the white name centred, floating above the head.
- NPCs (hover): plain white name with a dark outline and a **red HP bar** under it, no ribbon. Monsters (hover): same style ("Crab" + red HP bar).
- Own ship at sea: plain white text "Auditwo's ship". Selected NPC ship: dark box with the name and a red hull + white sail bar.
- Newbie-protected players (total skill level < 20) show the blue-white vertical arc "shield" effect around the body (Helena, and Auditwo until skills were raised).

## 28. Windows: dragging and stacking
- Windows cannot be dragged: a left-drag on the title bar or the body orbits the camera instead (mouse drags pass through windows to the 3D view).
- The right-hand slot holds one window: opening the Command Window replaces Character Property and vice versa. Pairs that coexist: shop (left) + Character Property or Ship Property (right); Trade (top-left) + Character Property (right); Skill Tutor on top of the NPC dialogue in the same left rectangle.

## 29. Sound

| Where / action | Played (evidence) |
|---|---|
| Splash, server select, login, character select/create | music **1025_1.ogg** (audio correlation 1.000 on two recordings; Login.dll literal) |
| Athens Port 1024002, Athens City 1024001 | **1005_1.ogg** (trace on entering; audio 0.95; 1017_1.ogg is a byte-identical copy) - matches SOUNDPEACE |
| Athens Offshore 1024003 | **1011_1.ogg** (trace) - SOUNDPEACE |
| Athens wild 1024999 | **1006_1.ogg** (trace; audio 0.31) - SOUNDPEACE; ambient emitters 4058_1, 4060_1 (outskirts loops) and 4043_1 (distant) opened on entering |
| Combat (sea battle, land attack) | SOUNDATTACK tracks (1012 / 1024) were **never** opened: the client did not switch to battle music |
| Leaving port by sea | 5102_1 (ship water noise, loop) |
| Broadsides | 5034_1/2/3 (cannon fire), 5035_1 (ball hits ship), 5036_1 (splash), 5251_3 (hits ship) - trace, and audio correlation 0.58..0.74 in the 150 s battle recording |
| Skill level-up | 3009_1 |
| Closing a window | 3024_1 |
| Clicking a crab | 4053_3 |
| UI clicks (tabs, buttons) | no audible click in the loopback recording (median -52 dB); most UI SE files listed in soundlist are not installed (sound-map 1.4) |
| Weather | none (no se2003..se2012 opened at any WeatherType/WindLevel) |
- SET SOUND page: "Sound Ef.." and "Music" sliders Low..High; the music slider affects only the ogg tracks.
- Scene music restarts from the top when a scene with the same track is re-entered (1005 reopened on every /go between port and city).

## 30. Re-verification of the section 14 fixes (original client, emulator aa9a6ce + /weather)
| # | Status | Evidence |
|---|---|---|
| 1 Emotes | **fixed** - Wave plays on self (arm raised), server "emote wave_1 (action 32)" |
| 2 /ship | **fixed** - /ship 1000001 spawns the own ship with the sea HUD |
| 3 Pirate ships pickable | **fixed** - select, Force Attack, auto fire, full battle |
| 4 Provisions | **fixed** - Docker "Buy provisions" opens the shop; Item tab sells provisions; bought 20 |
| 5 Starter ship sails | **fixed** - lateen sails and flag after raising sail level |
| 6 Shipyard Item/Sail tabs | **partly** - no stale contents any more, but the Item and Sail tabs cannot be selected at all (empty views); Ammunition works |
| 7 Goods prices | **fixed** - all 6 goods show Buy Price and Price |
| 8 "\|" prefix | **fixed** |
| 9 NPC portrait | **fixed** - Docker, Shipyard Boss, Trader, Tutor, Tailor, Guild Manager portraits |
| 10 Creation | **fixed** - city description shown (Athens text), only male faces on the male archetype |
| 11 /go caption | **not fixed** - the minimap ribbon says "Athens Port" in Athens City and Athens wild, also right after login into the city; CityName is the city key (Athens), so the ribbon is fed from something else (map ini name?) |
| 12 Dialogue across sea change | **fixed** - Docker dialogue closed on Set sail |
| 13 Shop replaced by talk | not re-tested |  |
| 14 Bot chat lines | **fixed** - no "MISSING command" for bot chat in either session | server-console-audit2-*.log |
| 15 /give | **fixed** - /give IDName00004391 3 |
| 16 World.Hour | unchanged; /weather <type> <wind> <hour> now overrides per session |
No regressions seen in the fixed items.

## 31. New emulator bugs found in the second audit
1. **Stall selling limit**: every item put into a booth selling slot is refused client-side ("You have reached the upper limit of the selling amount"), also after `/prop StallSellMax 4`. The client checks StallSellMax/StallBuyMax somewhere the player 0x0d property does not reach (UILogic_Main reads them next to the dlgBooth controls); stalls cannot be set up.
2. **Treasure search**: the On Land magnifier ("search for treasures") sends `scan`; the server logs "MISSING command 'scan'". Gathering by clicking ore rocks with a pickaxe equipped also does nothing, so gathering is unreachable from the original UI.
3. **Compose after learning**: learning a production skill adds the Compose icons, but the Compose window does not open until relog (recipes/MakingItem table only sent at login).
4. **Compose material names**: the requirements box shows the internal key ("Need 1 Level 1NEW_010 (lack1)") instead of the material name.
5. **Exchange icon**: with a player selected, right-clicking the Exchange icon answers "Select the player you want to trade with first" and sends nothing; trading works only via the bot whisper or `/cmd Exchange <name>`. Player selection is probably not acknowledged the way the client expects.
6. **Bots and player-opened trades**: a bot does not confirm a trade that the player opened; it only confirms after it is whispered "trade" again.
7. **Guild page blank**: after founding, Interact > Guild > Guild shows no symbol, level, fund, membership; the guild name is not on the name plate.
8. **Minimap caption** (issue 11 still open), see 30.
9. **Land attack**: one click = one swing at any distance; the player neither walks to the target nor keeps attacking (server Attack has no range check and no repeat), and battle music never starts.
10. **Battle music**: neither sea nor land combat switches the client to the SOUNDATTACK track; the trigger (probably a fight state property) is not sent.
11. **Shipyard Item/Sail tabs** cannot be selected (empty views 19/22) - content gap for ship items and sail cloths.
12. **Bot loop**: pirate bot Ines talks to the Shipyard Boss and picks option 126 every ~6 s (260 times in 20 min) without progressing.
13. Weather types other than 3..5 keep the previous weather (client behaviour, not a bug); rain/storm cannot be produced from the protocol fields known so far.

### 31a. Emulator fixes for section 31 (client analysis, headless tests in tests/OpenVCO.Integration.Tests/OriginalClientAudit2Tests.cs)
1. Stall: dlgBooth counts the entries of view 14 against StallSellMax/StallBuyMax and gives up (both limits 0) while view 14 does not exist; the emulator created it only on the first StallSell. View 14 is now created at world entry.
2. Gathering: `scan` (fun.ini fun20, no client handler) runs the Search action. MouseShape.ini gives a gathering cursor only over objects with SelectState 8 (ore, ActionSet 3 pick/hoe), 9 (tree pile, ActionSet 1 axe) or 12 (pick up); each district now has such objects (marker object 4000065, crops 40005xx), the player's ActionSet follows the weapon or the carried tool, and a click walks over and gathers until the player moves.
3. Compose: dlgCompose caches the MakingItem table from the table manager's announcement and cannot open without it; learning a production skill re-sends 0x29/0x22/0x23 MakingItem.
4. Compose needs: MIRes tokens are shown verbatim (formatstring.ini compose_condition1), so the material goes as its display name (0x03 for spaces); the hand-made recipes that overrode makingitem.ini with invented NEW_ materials were dropped.
5. Exchange icon: the Command window sends `Exchange` with the selected object at 0x16; the selection comes from the client's selection event, which the server triggers with `3DCO` (second object = the clicked player). A player click is now answered with 3DCO; `Exchange` without a target falls back to the last clicked player.
6. Bots follow the trade view state (IsReady/IsOk) and confirm whenever the player changes the offer, with no 60 s limit.
7. Guild page: dlgConsortia_Guild_Guild registers its ConsDetail listener only once bound; ConsDetail is re-sent 1.5 s after founding and 3 s after entering the world.
8. Minimap caption: lblSenceName is bound to the scene state's `Name`; 0x0c now carries the scene's map name key (window/map/<scene>.ini name).
9. Land attack: one click starts a server-side auto-attack (3DCO names the target, the player walks into reach: 2.5 melee, 12 guns, and swings at the weapon pace until the target dies, the player moves or talks, or the client reports 3DCS); 3DCT on stop.
10. Battle music: DSceneMan plays SOUNDATTACK only for message 0x11182c with value 2, and nothing in Core.exe or any DLL posts it with 2 (all four senders in GameProj post 1 = peace; server message 0x18 is only logged as obsolete). Not reachable from the server in beta 1.21.
11. Shipyard: DlgBuyShipGoods binds its tabs to views 18, 17 (gridItems_Tools), 20 and 22 (gridItems_Ship), not 19. View 17 carries the mines and fishing nets (rc10: the masts and helms came off it, as no 0.70 shipyard list sells them and no rebuild consumes them) and 22 the ships for sale.
12. Bots: a refused sail-off (wreck) is detected; the bot has the ship repaired (Repair hull and sail, then RepairShip, which the pirate errand never sent) and gives up after 3 refusals instead of asking every 6 s.
- Unity notes: HaveConsTask is the guild task state (ship ini [Other_00000022] INCLUDEADJ HaveConsTask -> effect\<n>\5000010.ini halo; OBJSTATE.INI ConsTask icon; Suspend.ini "A guild task is being carried on"); set only while a guild task runs (none on this server), never on NPC ships (sent as 0). Broadsides: a target on a side without guns turns the ship to bring the armed battery to bear; starter ships left gunless by the former "cannons sink with the ship" rule get their 2+2 back once.

**Audit 3 status of section 31/31a:** 1 stall, 2 gathering (cursor, ActionSet swing, yields), 4 MIRes names, 5 Exchange via 3DCO, 7 guild page, 8 minimap ribbon, 9 land auto-attack, 11 shipyard tabs, 12 bot loop - confirmed fixed in the original client. 3 Compose - fixed in the session but broken after relog/scene change (fixed in audit 3, 36.3). Broadside side-turning - empty-battery turn OK, target ahead/astern did nothing (fixed in audit 3, 36.5). 6 bots and player trades - not re-tested (a headless second player was used). 10 battle music - unchanged. Details in sections 35-37.

## 32. Not covered in the second audit
- Boarding, ramming and grappling (need learned special skills), sinking an NPC ship (the starter ship lost), stall selling/buying (bug 1), gathering yields (bug 2), finishing a craft (no materials), mail parcels, guild join/war.
- Rain/snow/storm visuals: no WeatherType reaches them.
- Exact UI click sounds: inaudible in the recording; only first-use file opens are traced.

## 33. Install changes and restore (second audit)
- Before: snapshot of "Voyage Century Online" (35,743 entries incl. directories) in _backup2/install-snapshot-before.tsv; copies of voyage/login.ini, system_set.ini, system.log, Core.INI in _backup2/.
- During: voyage/login.ini ip set to 127.0.0.1 (CRLF kept); the client rewrote system_set.ini/system.log; the voyage directory mtime changed. No F12 screenshots were taken.
- Restore: cp -p of the four files from _backup2 and the voyage directory mtime reset; _backup2/install-snapshot-restored.tsv is identical to the before snapshot (diff empty).
- Client (Core.exe) and the scratch emulator were stopped by PID / task; the Frida tracer and recorders were stopped.

# Third audit (2026-12-04, evening) - verification of the server fixes

Same install and method as audits 1-2 (sections 0 and 17). Screenshots, consoles and the client file-open trace are in the audit folder (AUDIT.md sections 34-40), outside the repositories.

## 34. Third audit setup
- Emulator: vco-server-emulator openvco at 1bbd363 (audit 2 fixes), publish/win-x64 copied to a scratch folder; after the fixes of section 37 the republished exe (four republishes, the last with all fixes) was copied in and the client restarted. 4 playerbots plus a headless second player (OpenVCO.Client in a scratch console program that reads commands from a file: account ovbot77) as trade partner, stall buyer, parcel sender and guild applicant. For the guild test the scratch rules.json Guild section was relaxed as in audit 2 (founder level 1, fee 1000, no supporters).
- Account auditor3, character Audthree (male, Athens). GM slash commands for money, skills (/exp), items (/give), travel (/go, /ship, /tp), special skills (`/cmd Skill 3 US_BUMP`), `/cmd UseUniqueSkill <row>`.
- Input: real SendInput (WinDrive). The client polls the button state, so a click is mdown, 120 ms, mup; the plain `click` of the tool is too short for buttons on the login board. Chat lines must be typed slowly (25 ms per key) or keys get lost.
- The Win32 resolution prompt is localised by Windows ("Tak"/"Nie" on this machine), so the BM_CLICK helper matches No/Nie.
- Client quirk: after "You're off line. Please click to login again" (server restart) the client returns to the server chart, but clicking the server does nothing any more; only a client restart logs in again.

## 35. Re-verification of sections 14 and 31/31a
| Item | Status (audit 3) | Evidence |
|---|---|---|
| 14.1 Emotes | **fixed** - Wave plays (arm raised, "Wave" tip) | |
| 14.2 /ship | **fixed** - own ship and sea HUD (port, offshore, open ocean) | |
| 14.3 / 31a.3 NPC ships pickable | **fixed** - left-click selects (name box, hull/sail bars), broadsides, "-14"/"Miss" | |
| 14.4 Provisions | **fixed** - Docker "Buy provisions" opens Sell/Buy, Item tab has the provisions | |
| 14.5 Starter ship sails | **fixed** - lateen sails and flag | |
| 14.6 / 31.11 Shipyard Item/Sail tabs | **fixed** - Item: Level 1 Mast (Ship Part, 150); Sail: Light Double Mast Lateen Sail Ship (800) | |
| 14.8 "\|" prefix, 14.9 portraits | **fixed** - Docker, Shipyard Boss, Skill Tutor, Guild Manager | |
| 14.11 / 31.8 Minimap ribbon | **fixed** - "Athens City", "Athens Suburb" (wild), "Athens Port", "Athens Offshore" | |
| 14.12 Dialogue across the sea change | **fixed** - Docker dialogue closed on Set sail | |
| 14.14 Bot chat lines | **fixed** - no MISSING for bot chat (the only MISSING was AskSit, see 36.1) | server-console-audit3.log |
| 14.15 /give | **fixed** | |
| 31.1 Stall | **fixed** - sell entry (cyan "To b..", SelectState 0) and buy entry (green "To b..", SelectState 255) both accepted, Start a Booth opens the stall ("Audit stall", End Booth), the second player bought 2 (sell entry turns "2 sold") and sold 2 Iron Ore (buy entry "2 bo..") | |
| 31.2 Gathering | **fixed** - over the four ore objects of the Mining District the cursor changes to the pick (a cursor scan of the screen finds that cursor only over them), a click walks over and swings the pickaxe repeatedly (ActionSet animation), "You obtain 1 x Impure Mineral" / "You found nothing this time", Mining skill-ups; a move order stops it | |
| 31.3 Compose after learning | **fixed in the session** - but broken after relog and after every scene change (empty skill combo or no window): new bug 36.3, fixed | |
| 31.4 MIRes names | **fixed** - "Need 2 Level 1 Sewing Kit", "Need 5 Linen"; repeated "Level 1 Level 1 Cloth" fixed (36.4) | |
| 31.5 Exchange icon | **fixed** - a click on the player gives 3DCO (target frame with the name), right-click Exchange sends Exchange with the target; when the other side answers, the Trade window opens; 100 gold traded | |
| 31.7 Guild page | **fixed** - after founding: symbol, Membership 1, Guild Level 1, Guild fund 1000, Upper Limit 20, tenet; Members tab lists the leader and an accepted applicant | |
| 31.9 Land auto-attack | **fixed** - one click on a turtle: the player walks over and swings until it dies ("Miss", "-2", "You defeated the Turtle and found 12 silver coins") | |
| 31a broadside side-turning | **partly** - the empty-battery turn works (tests), but a target ahead/astern gave "The target is outside the firing arc" once and nothing else: new bug 36.5, fixed | |
| 31.10 Battle music | unchanged (not reachable from the server in beta 1.21) | |
| 31.12 Bot loop | **fixed** - Ines repaired once and sailed; 13 talks to the Shipyard Boss in ~1 h instead of every 6 s | server-console-audit3.log |

## 36. Server bugs found in the third audit
1. **Rest icon**: the On Land "Rest" icon (fun.ini fun12) sends `AskSit`, logged as MISSING.
2. **Skill Tutor tabs hidden**: the NPC dialogue stays above the Learn skills window and covers its Skill/Stunt/Title tabs and the top icon rows, so special skills (Stunt tab) cannot be learnt from the UI.
3. **Compose window after relog / scene change**: MakingItem was only announced at login (before the skill tables) and when a skill was learnt; after a relog the Compose icons did nothing, after a scene change the window opened with an empty skill combo. Also the On Land row came out wrong after a scene change (compose icons missing, Force Attack and Search twice) until the Skill table arrived again.
4. **Compose texts**: the success box printed the internal key ("IDName00003858 Assembly succeed!") and the needs repeated the level ("Need 1 Level 1 Level 1 Cloth").
5. **Sea auto fire**: one click on an NPC ship that is ahead or astern only answered "The target is outside the firing arc" (Force Attack + "Turn on fire automatically" do the same); the ship neither turned nor fired again.
6. **Booth purchase check**: "Linen" was refused ("There is no article called 'Linen'") because two namelist keys share the name and the first is not an article.
7. **Shipyard rams/hooks**: no "Unit Price" line in their tooltip (no ShowPrice).
8. Not fixed (see 38): special skills never appear in the Command window "Enable special Skills" grid, so learnt stunts (ram, hook, ...) can only be used with `/cmd UseUniqueSkill <row>`; every shipyard (also tier-7 Amsterdam) sells only the Light Double Mast Lateen Sail Ship.

## 37. Fixes (server, headless tests in tests/OpenVCO.Integration.Tests/OriginalClientAudit3Tests.cs) and their re-check in the original client
| # | Fix | Original client after the fix |
|---|---|---|
| 36.1 | `AskSit` toggles sitting: sit-down action (ActGroup code 401), then the seated loop (code 105) held through the action field of 0x2a PlaceObject (a 0x11 action alone reverts to idle after ~1 s), HP/SP regeneration x3 while seated, any move stands up | sits and stays seated, stands on a move |
| 36.2 | CloseMenu before ShowSkillTeacher (TalkingTo kept for the stunt cap) | tabs Skill/Stunt/Title visible, Stunt tab shows the Sea Battle stunts with Stunt Point 2 |
| 36.3 | Skill tables and the MakingItem table follow every 0x0f SceneLoaded (MakingItem after the skill rows) | Compose opens with "Sewing" after login and after scene changes; On Land row correct in port, city, wild |
| 36.4 | MakingItemOK/Failed carry the product's display name (0x03 for spaces); MIRes drops a leading "Level N" the format already prints | "Level 1 Sail Assembly succeed!", "Need 1 Level 1 Cloth" |
| 36.5 | Sea auto fire: a clicked NPC ship stays the target; the combat clock fires whenever a loaded battery bears and, until the player steers himself, turns the ship to bring the nearer battery to bear (every 3 s at most) | one click: the ship turns, 19 broadsides, "You sank the Light Pirate Ship and salvaged 150 silver coins", reputation +10 |
| 36.6 | Booth article names resolve over all namelist keys of that name | Linen accepted (Trade Goods, Unit Price 161) |
| 36.7 | ShowPrice on rams and hooks | "Ram / Unit Price 50" |
`dotnet test VoyageCentury.sln`: 13 + 33 + 62 passed (with the AskSit test); the audit 2 + audit 3 classes (16 tests) passed again after the sitting-loop change.

## 38. Newly covered features and remaining gaps
- **Ramming / grappling**: ram (50) and grappling hook bought and fitted at the Athens shipyard ("The shipyard fits the Ram to your ship"); US_BUMP/US_HOOK learnt; used on the Light Pirate Ship: "You ram the Light Pirate Ship for 62 hull damage", "Grappling hooks fly; you board the Light Pirate Ship!", "Boarding: 6 of their sailors down, 9 of yours wounded; the grapple breaks." Then the own ship was sunk ("Your ship was sunk by the Light Pirate Ship", System Broadcast, back on the Athens quay, ship a wreck until "Repair hull and sail"). Gap: the Command window's "Enable special Skills" grid stays empty for learnt stunts (passive ones answer "That special skill is passive"), so active stunts have no UI icon - server bug, not fixed (the grid's data source is not known yet; UniqueSkill table 18 is sent).
- **Sinking an NPC ship**: hull goes to 0 under auto fire, the wreck settles with debris, salvage and reputation messages.
- **Stall with a second buyer**, **gathering yields**, **finishing a craft**: see 35/37.
- **Mail parcel**: the second player sent a potion; a package icon appears above the ship wheel; click -> "You have a package now, click to accept (the goods will lost if you get off the line or switch scenes)" Yes/Cancel -> "Receive Articles" window (3 slots with Mailer, Post Time, message "A gift potion"; buttons Article Column / Warehouse / Cabin / Destroy); Article Column moved it into the bag.
- **Guild join**: application ("ovbot77 applies to join the guild"), acceptance, Members list. Guild war not tested (needs a second guild leader in the UI).
- **Boarding/ram from the UI** blocked by the empty special-skill grid (above); **battle music** unreachable; **shipyard ship list**: one ship type everywhere (content gap).

## 39. Open-ocean ship model (user report: smaller ship on the world map)
- In scene 1000001 the original shows the own ship as a **small "toy" model** seen from far above (~35 px long at the default camera, lateen sails, flag, a dark reflection under it).
- The emulator sends the player's ship type id (2011001) with the ocean object kind (0x07 CreateObject kind 0x68 self / 0x69 other player, sea NPCs 0x6a); the C++ reference does the same. The **client** picks the model: the Frida trace shows it opening `resource\ini\objects\6011001.ini` (not 2011001.ini) and, from it, `objects\qship\6011001.ini`, `models\object\6011000.gm` + `animation\6011000.bon/.an/.ani` (animated base, "Other_00000037", RING 4000292), `models\object\6011001.gm` (hull, textures 6011001.bmp, 5.TGA, ship.bmp; S/Flag -> object\flags\%d\, S/SailTex -> object\sails\%d\) and `6011001a.gm` (reflection, object\sails\reflection\%d\), effects 5000013/5000015.
- Rule: ocean kinds use `objects\6011NNN.ini` for ship type `2011NNN` (observed for 2011001; the 99 qship files and the 98 objects\601xxxx.ini pair with the 2011NNN ship inis by number). Scene 1000001.ini preloads object\6011000 .. 6011099 (premodel1..99). Camera: vidicon.ini [6011001] MinDistance 10, DefaultDistance 20, DefaultAngle 500 (vs [2011001] 30/50/700, CameraH 5).
- Size: 6011001.gm bounds 0.38 x 0.66 x 0.69 (length 0.69) vs 2011001.gm 5.6 x 5.3 x 15.6, about 1/22; 6011005.gm 0.68 x 1.30 x 1.65.
- Server: nothing to fix (it sends the ship type, the client maps it). The Unity client must apply the mapping itself.

## 40. Install changes and restore (third audit)
- Before: snapshot (35,743 entries) in _backup3/install-snapshot-before.tsv (identical to audit 2's restored snapshot); copies of voyage/login.ini, system_set.ini, system.log, Core.INI in _backup3/.
- During: login.ini ip set to 127.0.0.1 (byte-exact CRLF edit); the client rewrote system_set.ini/system.log. No F12 screenshots.
- Restore (twice, after the main session and after the final AskSit check): cp -p of the four files and the voyage directory mtime reset; _backup3/install-snapshot-restored.tsv is identical to the before snapshot.
- Core.exe, the scratch emulator, the headless player and the Frida tracer were stopped by PID.

# Land collision check (2026-12-04, late)

User report: ships sail straight through land on the open ocean and in the coastal sea scenes. Short original-client session against a scratch copy of the emulator at dd306f4 (debug console log of every `0x12`/`#` move), account ovbot91, Athens Port and Athens Offshore (1024003). Screens are in the session scratchpad only (not in the repos).

## 41. What the original client does
- **On land**, hovering water or ground off the walk patch shows a red crossed-circle ("no entry") cursor; right-clicking there sends nothing and the character stays (Athens Port quay, sea to the north-west). Ground on the patch gets a normal right-click move; the client then follows whatever `0x2a` legs the server sends (a server route of 2 legs around a planter was walked leg by leg without complaint).
- **At sea** there is no such cursor: right-clicking a cliff or a beach sends a plain `0x12` Move to the picked point, which can lie on the visible land (e.g. (492.3, 318.2) and (464.2, 338.7) in 1024003). The client does not clamp or route the target itself and moves its ship along the server's `0x2a` echo; with the old emulator the ship sailed through a rock island (the camera ended up inside the cliff). So at sea collision is the server's job.
- **findpath** (system_set.ini `[game] findpath = 1`, "auto route-seek"): GameProj `DSceneObjBase::MotionTo` runs `RealAstar::findPath` over the scene's PATH grid and sends a `#` native path (up to 31 points) instead of `0x12` only when its straight-line check fails; at sea (and for clear lines on land) it still sent plain `0x12`. The PATH grids do not line up with sea scenes (formats.md), so the client cannot route around islands itself.
- **Masks in the data**: the sea scenes' `walk_patch` is a flat water mesh at y = 0 (54 of 55 sea scenes) with the large landmasses cut out only coarsely (34 triangles for the whole Greek coast in 1024003) and small islands and rocks not cut at all; the visible terrain (`MODEL1` 1024003, technique island_obj, y up to 221) rises above the water up to ~100 units outside the cut.

## 42. Server behaviour since (vco-server-emulator, hosting-and-bots.md "Land collision")
- Sea mask = water mesh minus every cell under visible scene geometry above y = 0.2; land mask = walk patch. Every move (clicks, native paths, auto-attack/gather approaches, broadside steering, link clicks, playerbots) is checked: straight when clear, else an A* route sent as successive `0x2a` legs; a click on land goes to the nearest water (ships stop at the coast), deep inland the ship stops where its course meets the coast.
- Port marks on the coast still work (link reach widened by the distance to water); sea arrivals and NPC ship stations on land are moved onto water. Playerbots plan their voyages on the same mask.
- Matches the observed client: it accepts server-routed legs on land and at sea, and nothing in the client stops a ship at sea.

## 43. Install changes and restore
- Before: snapshot (35,743 entries) and copies of voyage/login.ini, system_set.ini, system.log, Core.INI. During: login.ini ip set to 127.0.0.1 (byte-exact CRLF edit; a first LF-only edit made the client report "No active servers" and was redone), system_set.ini findpath set to 1 for the second client run. Core.exe killed, scratch emulator stopped by PID.
- Restore: cp -p of the four files and the voyage directory mtime reset; the after-snapshot is identical to the before-snapshot.

# Server completion round (2026-12-04, night) - fixes for the open items of sections 36.8 and 38

## 44. What changed on the server (headless tests: tests/OpenVCO.Integration.Tests/ServerCompletionTests.cs; not re-checked in the original client yet)
- **Special-skill grid** (36.8, 38): the Command window (UILogic_Main dlgCommand) rebuilds both "Enable special Skills" grids from the UniqueSkill table (18) [RE]: a row gets an icon only when its Value column is non-zero (1 = On Land grid, other = At Sea grid), picture skilllphoto.ini[Name], command `UseUniqueSkill <row>`. The emulator sent Value 0 for every row, hence the empty grid. It now sends 1 for active land/workshop stunts (US_SWORD1 ...), 2 for active sea stunts (US_BUMP, US_HOOK, US_ATTACK, US_CHASE, US_SPEEDUP, ...), 0 for passive ones (docs/protocol.md 0x23).
- **Shipyards** (36.8, 38): per-port ship catalogues (the three classes of levels 1-10 from the wiki's rebuild ports; Athens 13 ships, Amsterdam 13 different ones). Note: the 2007 GameFAQs FAQ saw only the starter ship for sale everywhere; see content-sources.md.
- **Guild war / port sieges**: implemented with server words (docs/pvp.md "Guild wars and port sieges").
- **Sea exits**: the once-a-second check uses the widened link reach of moves, also for marks in cut-off water (Hamburg).

# 0.70 client (2026-12-04, night) - the new reference client

The 0.70 install ("Voyage Century Online 0.70/voyage", ModDB Game Client 0.70, Sept 2009) is now the project's reference.
This part lists what the 0.70 client changes against the beta 1.21 spec of sections 1-40, and which emulator features
the 0.70 client can use. Screens, logs and backups are in the audit folder outside the repositories (VCO/audit/screenshots/90-v070, server-console-v070.log, headless-v070-probe.log).

## 50. Setup and environment
- Emulator: vco-server-emulator openvco. The published publish/win-x64 (21:56) predates the 0.70 gameplay commits
  58786fb..8cf457e (22:13-22:14): its server answered `Instance`, `Arena`, `Colony` as MISSING. A scratch publish of
  HEAD 8cf457e (git archive into the scratch folder, not the working tree another agent is editing) was used instead,
  with `ClientPath` = the 0.70 install and 4 playerbots.- Client launch as documented (protocol.md 12.1): top-level `..\login.ini` set to 127.0.0.1 (byte-exact CRLF edit; a
  first `sed -i` turned the file into LF and was redone from the backup), `cmd /c start "" Core.exe $` from voyage/. The
  client starts, loads 29 DLLs, compiles 199 techniques, reaches `Inteface_login Init` and asks the list server for the
  server list (0x28 sent each launch; console log).
- **Rendering: black.** GPU check first: `nvidia-smi` 1-19 % load, 27.4 of 32.6 GB in use (ComfyUI 21.6 GB dedicated, dwm
  11.3 GB). Every launch showed only the hardware cursor (quill) on a black 1024x768 client area; Windows.Graphics.Capture
  received no frames at all (ffmpeg gfxcapture timed out) while Core.exe kept the 3D engine at 36-44 %. Tried, each with a
  fresh client: (1) ComfyUI `/free` (its queue was empty) -> VRAM 6.6 GB, still black; (2) DXVK 3.2 d3d8/d3d9 (Vulkan
  swapchain created, `DXVK_HUD` not visible either) -> black; (3) Frida time shift (GetTickCount/timeGetTime/QPC as 1 h
  uptime, hooked within ~100 ms of start) -> black. Same symptom as the previous session's from 20:24 on (1.21 and 0.70,
  native and DXVK); the 0.70 rendered normally at 20:14-20:22 (its captures are in 01-front/). The common factor is the
  desktop compositor (blt-model D3D9 and the Vulkan/WSI path both black, DX12 flip-model Unity windows fine, dwm holding
  11 GB): a DWM/driver state, not the game or its files (install byte-identical, no shims in AppCompatFlags/DirectX keys).
- So the live part of this audit is: the four 0.70 front-end captures from 20:14-20:22, the client's list-server traffic,
  and a headless 0.70 client (OpenVCO.Client, `ClientVersion = V070`, same wire order and 0x03 chat as Core.exe 0.70)
  against the emulator. Everything else below comes from the 0.70 files compared with 1.21 (both installs read-only).

## 51. Front end (differences from section 1)
- Server list from the install's top-level `..\login.ini`; `voyage/Login_set.INI` remembers the last server; the server
  screen is "Select a Server" with Recommended / New Servers (protocol.md 12.2). No verification picture: a 0x31 after
  the character list leaves 0.70 on black.
- Character select: on a **ship deck** for an empty account ("Please select a character", Previous/Next bottom right);
  with a character, on the **Athens Port quay** with the character standing centre, name ribbon under it, Create / Enter /
  Delete / Previous along the bottom (1.21: section 1.4).
- Character creation: same ship deck; right-hand panel with the nation text (e.g. Mongolian), "Character Name", Hair colour
  and Face arrows, the 7 starting skills with levels (Voyage, Eloquence, Sea Battle, Bare-handed Fighting, Falchion,
  ... ) and Next. **No birthplace chart** (1.21 had a second page with the birthplace map): Next creates; 0x03 carries six
  zero choice bytes and skills 0..6 at level 1.
- Login dialogs: `dlgAccount.xml` removed; `control.ini [Login]` layout moved (Input_account (80,62), 1.21 (63,103)).
  New login-side dialogs: dlgCreatePassword / dlgLoginPassword / dlgModifyPassword (these are NPC storage passwords,
  `NpcPassWord_Get/_Change`), dlgFirstEnterGame, dlgPrelude (novice cinematic with PreludeCity.ini, cam_prelude*.ini).
- Login screen weather: new `ini/weather/login/weather.ini` (sea transparency/fresnel/bump/colours for the login sea).
- Core.INI adds `window = 1` and a `pixels=` list (800x600 .. 1440x900); URLs moved to vc.igg.com; `[SERVICE] 0 = dx8render`.
  system_set.ini ships at the lowest preset (`display_highspeed`, no shadows/particles/dynamic light/bump, light 3799;
  1.21: `display_custom`, all on, light 475) and adds `[game] OldAction = 1`.

## 52. HUD and hotkeys (differences from sections 2 and 7)
- wn_3dwnd creates two extra HUD buttons at (978,584): `btn_navigation` (sailor bar, online time) and
  `btnSysHistory` (DlgSysHistory, system-message history) [RE, from the Unity 0.70 work].
- Wheel menu: Option7 e-book, Option8 item mall, Option9 skills. Hotkeys: Ctrl+E e-book, Ctrl+T quest guide
  (DlgTaskNavigation), Ctrl+S skills [RE]; the 1.21 hotkeys of section 7 were not re-tested on 0.70.
- New menu tables MAINMENU.INI / SUBMENU.INI (four command groups with sub-commands, Other_00000961..964 / 1029) and
  SuspendView.ini; hover texts come from suspend/data/Suspend.ini (912 entries) and Buffs_suspend.ini (856 buffs; the
  status block shows buff icons only when the server sends buffs - it sends none).
- The main interface watches four new properties (FleetOpen, PsSearchPage, FleetName, TotalOnlineTime); a missing one
  asserts in DGameMan.cpp line 699 (protocol.md 12.3).

## 53. The 61 new XML dialogs
resource/UI/main: 106 -> 167 files; dlgload.xml builds 109 dialogs at start (1.21: 69). "Named in DLL" = the dialog or
window name occurs in that 0.70 binary (UILogic_Main, wn_3dwnd, GameProj, Login, UIEdit checked); dialogs with neither a
dlgload entry nor a DLL name (dlgAutoCollect, dlgAutoRecover, dlgChanelManager, dlgShip_LXJ, dlgSystemMessage2) are
probably unreachable in this build. Reachability in play could not be confirmed on screen (section 50).

| dialog | purpose (dlgload.xml comment / name / command words) | built at start (dlgload.xml) | named in DLL |
|---|---|---|---|
| DlgActEditor | emote/act editor (ActEditor/storedacts.ini) | yes | UILogic_Main |
| DlgChangeArm | one-click outfit switch (Suit/SuitOne) | yes | UILogic_Main, wn_3dwnd |
| DlgCheckUser | account check prompt | yes | UILogic_Main |
| DlgChooseCityName | colony: name the new port | yes | UILogic_Main |
| DlgChooseColonieHafenStyle | colony: choose port style (4 styles) | yes | UILogic_Main |
| DlgConfirm | generic confirm box | yes | UILogic_Main |
| DlgEbook | e-book (ebooktask.ini) | yes | UILogic_Main, wn_3dwnd |
| DlgGatheringDevRoute | skill route: gathering | yes | UILogic_Main |
| DlgHunterSkillRoute | skill route: hunter | yes | UILogic_Main, wn_3dwnd |
| DlgIndustryDevRoute | skill route: industry | yes | UILogic_Main |
| DlgMilitaryDevRoute | skill route: military | yes | UILogic_Main |
| DlgPortBrowser | port browser | yes | UILogic_Main |
| DlgSellCardPoint | sell game-card points | yes | UILogic_Main, wn_3dwnd |
| DlgSpecialChat | special chat channel | no | wn_3dwnd |
| DlgSysHistory | system message history (HUD btnSysHistory) | no | wn_3dwnd |
| DlgTaskNavigation | novice quest navigation / quest guide | yes | UILogic_Main, wn_3dwnd |
| DlgTradeDevRoute | skill route: trade | yes | UILogic_Main |
| DlgTryOnRoom | try-on room (fashion preview) | no | wn_3dwnd |
| dlgAppointCaptain | appoint team/fleet captain | yes | - (built from dlgload.xml) |
| dlgAttributeShift | attribute shift | yes | UILogic_Main |
| dlgAutoCollect | auto-collect (gathering bot) | no | **none** (likely unreachable) |
| dlgAutoPath | auto pathfinding | yes | UILogic_Main, GameProj, wn_3dwnd |
| dlgAutoPlay | auto-play (AFK hunting) | yes | UILogic_Main, wn_3dwnd |
| dlgAutoRecover | auto-recover (AutoRecover.ini potions) | no | **none** (likely unreachable) |
| dlgBattleQuery | arena: battle record query | yes | UILogic_Main |
| dlgBrowserArms | browse arms (weapon catalogue) | no | UILogic_Main, wn_3dwnd |
| dlgCelebrities | ranking: one list | yes | UILogic_Main |
| dlgCelebrityList | ranking: list of rankings | yes | UILogic_Main, wn_3dwnd |
| dlgChanelManager | chat channel manager | no | **none** (likely unreachable) |
| dlgChatMenu | right-click menu + skill learning | yes | UILogic_Main, wn_3dwnd |
| dlgConfrontQuery | arena: match-up (bracket) query | yes | UILogic_Main |
| dlgCreatePassword | create NPC (storage) password | yes | UILogic_Main |
| dlgCrossArmySkillRoute | skill route: cross army | yes | UILogic_Main, wn_3dwnd |
| dlgEbookStruct | e-book chapter tree | no | UILogic_Main |
| dlgExchange | auction house (AskPostSell*) | yes | UILogic_Main, wn_3dwnd |
| dlgExitOffing | offshore: choose high seas / dock exit | yes | UILogic_Main |
| dlgFindBooth | find a player booth | yes | UILogic_Main |
| dlgFirstEnterGame | first-login welcome | no | UILogic_Main |
| dlgHeroQuery | arena: hero ranking | yes | UILogic_Main |
| dlgLeaveExchange | auction: consign an item | yes | UILogic_Main, wn_3dwnd |
| dlgLoginPassword | NPC password entry | yes | UILogic_Main |
| dlgMarineList | fleet application list | yes | UILogic_Main |
| dlgMatchActorQuery | arena: participant query | yes | UILogic_Main |
| dlgModifyPassword | NPC password change | yes | UILogic_Main |
| dlgObjList | object list (picker) | no | UILogic_Main, GameProj |
| dlgPetShortCut | pet shortcut menu (csPetSkillAutoOn, csForgetPetSkill) | yes | UILogic_Main, wn_3dwnd |
| dlgPrelude | novice prelude cinematic (PreludeCity.ini, cam_prelude*.ini) | yes | UILogic_Main, wn_3dwnd |
| dlgPrompt | prompt | no | UILogic_Main, wn_3dwnd |
| dlgPromptMessage | text prompt | yes | UILogic_Main, wn_3dwnd |
| dlgReferring | referral | no | UILogic_Main, wn_3dwnd |
| dlgRegiusArmySkillRoute | skill route: regius (royal) army | yes | UILogic_Main, wn_3dwnd |
| dlgRequestTeam | team request | no | UILogic_Main, wn_3dwnd |
| dlgSailorBar | sailor bar (TotalOnlineTime, csShow/HideSailorBarWnd) | yes | UILogic_Main, wn_3dwnd |
| dlgSeaRoverSkillRoute | skill route: sea rover | yes | UILogic_Main, wn_3dwnd |
| dlgSelectWork | choose profession (SelectWork, 63 WORK_USKILL_*) | yes | UILogic_Main |
| dlgShip_LXJ | ship panel variant | no | **none** (likely unreachable) |
| dlgSkillDevRoute | skill development route hub | yes | UILogic_Main, wn_3dwnd |
| dlgSkillInterfaceMan | skill interface manager | yes | UILogic_Main, wn_3dwnd |
| dlgSystemMessage2 | second system message window | no | **none** (likely unreachable) |
| dlgWar | siege / war info | yes | UILogic_Main, wn_3dwnd |
| dlgWeaponDealerSkillRoute | skill route: weapon dealer | yes | UILogic_Main, wn_3dwnd |

Server side of these dialogs (headless probe, HEAD 8cf457e): AskUnionInfo and CalcArmSex are accepted silently; the fleet
(`AskFleet*`), auction (`AskPostSell*`), arena query (`csQueryMatchLay` ...), sailor bar (`csShowSailorBarWnd`), work
(`SelectWork`), quest guide (`NewTaskOk`), storage password (`NpcPassWord_Get`), `QuerySendCost`, `csAddAutoSkill`, `Suit`
and `csQueryWearInfo` words are logged as MISSING, so those windows open empty or do nothing.

## 54. Character animation set
- `resource/animation_new`: smaller main-character set (man.an 3.1 MB vs 8.0 MB; mainman.ani 293 clips vs 768) on the
  same skeletons/BON files. `system_set.ini [game] OldAction` chooses it (read by Animation.dll and UILogic_Main, so it is
  a settings toggle); the shipped value 1 = the **old** set, i.e. a default 0.70 client looks like 1.21 on land.
- woman.ani logs 12 duplicate clips at start (wave7_1/2, clean7_1/2, wipe7, lookaround7, talking7_1..6), skipped by the
  client. 198 new BON/AN/ANI files for new creatures.

## 55. New world content (scenes, music, weather, server state)
| scenes | what | music peace / battle | weather file | emulator (headless /go, HEAD 8cf457e) |
|---|---|---|---|---|
| 1601002 | Hurricane Island beach port (world map 1000001, east of the Azores) | 1019 / 1012 | 1601002.ini | 4 NPCs, crocodile packs, a T-Rex, 6 instance doors near (0,-150) |
| 1601020-1601025 | Hurricane instances: beach, lizard cave, Cliff Valley, Ancient Grave, Giant Ship, Secret Cave | 1019 (1601022: 1037) / 1012 | 1601023.ini | per-party copy opened on entry; 1601020: 38 monsters + Taskmaster Rowan; `Instance reset` refused while inside |
| 1603001-1603004, 1603011-1603012 | New World: Seward, Cruz, Salinas, Magellan Supply Station, San Francisco, San Diego | 1002 (SF/SD: 1016) / 1012 | 1603001.ini | Seward: Docker, Items Store, Shipyard Boss, Bank, Weapon Store, Warehouse, Trader |
| 1602101-1602104 | rain-forest chain Salinas -> Cruz: Rain Forest Relic, Deep Forest, Lost World, Grave City | 1019 / 1012 | - | 1602101 opens a "Mayan Instance" copy: Mayan Priest + 26 snakes/spiders/pumas/bosses |
| 1602201, 1602303 | unnamed instance; The Cave of Flames | 1019; 1023 / 1012 | - | enterable by /go, no content |
| 1602400 / 1602401 | Sea Battle Arena / Land Battle Arena | none / 1002, 1012 | - | queue works (`Arena land` -> "You wait for an opponent"); /go 1602401 arrives at (0,0) |
| 1701xxx-1704xxx | colonies, 4 styles x 4 stages (island, dock, offshore, interior) | 1046 (1704: 1011/1024) / 1012 | - | Construction Minister, Trader, Docker, Shipyard Boss, crabs/turtles even without a colony; `Colony found` needs a guild leader |
| 1099006 | ceremony church (CamPos BigChurch/SmallChurch fly-throughs) | 1020 / 1012 | 1099006.ini | enterable |
| 1000003 | world map east of the Atlantic: New World marks (x -3100..-4450) | sea | - | /go lands at (-553, 715) |
| 1001000, 1058022, 1900201 | Oslo instance 0, Stockholm Offshore copy, Crete Offshore prologue copy | -, -, 1011/1024 | - | - |
- World maps: `ini/window/map2/` (256 files) second map set; `mapcity.ini` (32), `mapsea.ini` (15); 35 named-NPC marks
  (`interface\part34.tga`) on city maps.
- Weather and lighting: weather.ini, lights.ini and all 88 shared weather/*.ini are byte-identical to 1.21; the only new
  weather files are the four scenes above, `dockweatherQing.ini` (sunny dock) and the login sea. Lighting changes are
  limited to the shipped low preset (section 51) and the new scenes' COLs (5 damaged COLs, formats.md).

## 56. New ships, creatures, weapons
- Ships: object ids 20xxxxx 52 -> 62 (new hulls 2011061-2011070, world-map toys 6011061-6011070); shipinfo.ini 40 -> 43
  sections (2011061-063: size 4.5, speed 20). ContentGen's catalogue names all three "Other_00000021" (the 2011001
  name key) - the real names are not resolved yet.
- Creatures: 33xxxxx 149 -> 217 objects (68 new models, mostly 3324045-3324297: wolf cubs, Gladiator, Wolf Lord, Mayan
  priests/king/high priest, forest viper/cobra/python, poisonous spider, puma, raptor, dragon, vulture, lion/ape);
  ebooktask.ini [EB030501] names who lives where (203 pairs).
- Weapons: `MODELS/object/xinwuqi` +122 new weapon models; sound.ini adds 15 weapon particle attachments (pat43-pat57:
  fire, snake, blood, lightning glows on s_weapon/s_body).
- Pets: elk pets (`IDName_Pet04xx`), dlgPetShortCut.

## 57. Sound and music (sound-map style, differences from sound-map.md)
- Music: 7 new tracks 1046_1-1052_1.ogg; only **1046** is used by a scene INI (colony styles 1-3). 1047-1052 are not
  named by any scene, ini or UI file (1052 occurs once as a number in UILogic_Main, probably unrelated). New scenes
  otherwise reuse 1002, 1011, 1016, 1019, 1020, 1023, 1037 and battle 1012/1024.
- soundlist.ini: SE5359-SE5406 added (48 entries, all class `act`): vulture attack 4042_1, lion/ape attack 4063_1, raptor
  attack 5051_1, dragon attack 5047_1, mechanism opens 5074_1, Mayan male priest 5371-5373, Mayan female priest
  5374-5376, Mayan king 5377-5380, Mayan high priest 5381-5384, jungle viper 5385-5391, python 5392-5398, poisonous
  spider 5399-5404, puma 5405-5413. SE for 3010 shrank from 4 variants (3010_1-4) to 1.
- Soundeffect.ini 360 -> 407 lines; soundconfig.ini classes unchanged.

## 58. Cursors
- Same 54 textures in TEXTURES/mouse; MouseShape.ini identical. MOUSE.INI: two fixes only (state 19 "normal" frame 0 ->
  frame 1 for j2.tga; state 14 "use" gains an rdown frame shiyong1.tga). Section 6 stands for 0.70.

## 59. Server features vs the 0.70 client
| feature | 0.70 client | evidence |
|---|---|---|
| server list, login, char create (no birthplace), enter world, walk, chat, NPC talk, sail out/in, monster damage, respawn | works | live 0.70 session (protocol.md 12, before 20:24); headless V070 probe |
| 0.70 property watchers, AskUnionInfo, CalcArmSex | works (no assert) | protocol.md 12.3; probe |
| /go to every new scene (New World, Hurricane, rain forest, arenas, colonies, church, 1000003) | server side works | probe (SCENE + /where for each) |
| Hurricane / Mayan instance copies, `Instance`, `Instance reset` | server side works | probe: copy 1 opened, reset refused while inside |
| arenas: queue, leave, ranking | server side works (1-v-1); the client's arena query dialogs get nothing | probe; csQueryMatchLay MISSING |
| colonies: info, found (guild leader only) | server side works by text command; DlgChooseColonieHafenStyle / DlgChooseCityName not wired | probe |
| fleets, unions (beyond AskUnionInfo), auction house, sailor bar, work stunts, quest guide confirm, storage password, outfits, auto skills | **not implemented** (MISSING) | probe + console |
| buffs (Buffs.ini 856) | no server buffs, the HUD buff row stays empty | - |
| original-client rendering of all of the above | **not verified** (black screen, section 50) | - |

## 60. Server bugs (0.70)
1. publish/win-x64 is stale against HEAD (0.70 commands MISSING) - republish before any original-client run.
2. /go 1602401 (Land Battle Arena) arrives at (0,0): no arrival point / link for the land arena.
3. Colony scenes 1701-1704 can be walked into by /go without a colony and show their Construction Minister, Trader,
   shipyard and crabs/turtles: the colony copy is not enforced for direct entry.
4. Instance packs: several monsters share exactly one position (1601020: 100927/100930 at (-100.3,31.4), 100945/100947,
   100950/100952, 100955/100957) - pack placement does not de-duplicate.
5. ContentGen ship catalogue: 2011061-2011063 named by the 2011001 key Other_00000021.
6. `/exp 60` answered with the command help (no exp granted, no message); `/money` gives no confirmation.
7. Still open from the plan: Hurricane arrivals 1601020 (-77.7,38.8) / 1601021 (-8.9,-9.8) unchanged (reported inside
   rock from Unity; not re-checked on screen); 1602201 / 1602303 empty; colony scene names invented.
8. Unimplemented 0.70 words (protocol.md 12.5): fleets, auction, arena queries, sailor bar, SelectWork/WORK_USKILL_*,
   NewTaskOk, NpcPassWord_*, QuerySendCost, csAddAutoSkill, Suit/SuitOne, csQueryWearInfo, pet skill words.

## 61. Unity gap list vs 0.70 (prioritized; from the Unity README/code, not run)
1. Character sheet [Role] in the 0.70 layout (16 attributes, 11 equipment slots incl. ChangeSuite/belief/instrument).
2. Character select/create backdrops: 0.70 uses the ship deck (empty account / creation) and the Athens quay (with a
   character); check the Unity front end uses these, not the 1.21 scenes.
3. Dialogs that need server words: fleet (dlgMarineList, dlgAppointCaptain), auction (dlgExchange, dlgLeaveExchange),
   arena queries (dlgBattleQuery, dlgConfrontQuery, dlgHeroQuery, dlgMatchActorQuery), colony founding
   (DlgChooseColonieHafenStyle, DlgChooseCityName), work (dlgSelectWork), skill routes (8 *SkillRoute/*DevRoute),
   NPC passwords; today they open as empty original windows.
4. Buff row and buff tooltips (Buffs.ini / Buffs_suspend.ini) once the server sends buffs; auto-recover (Drug.ini,
   AutoRecover.ini), auto-path / auto-play.
5. OldAction toggle in settings (default 1 = old set) and the animation_new clips for OldAction 0.
6. New sounds SE5359-5406 for the new creatures and music 1046 in colonies; login-screen sea from weather/login.
7. New World / Hurricane / colony scenes: cave camera collision, instance doors (server now places them), arena scenes.
8. Ranking (dlgCelebrities/List), find booth, port browser, try-on room, prelude cinematic, first-login dialog.
9. Unreachable-in-0.70 dialogs (section 53, no references) can be skipped.

## 62. Not covered
- Every on-screen item of the task (HUD buttons, the 61 dialogs, animations, New World/Hurricane/colony/arena visuals,
  weather/lighting, sound) could not be captured: the original client rendered black for the whole session and the
  monitor dropped out (section 50). Re-run this audit after a reboot with the scratch folder and steps above.
- No F12 screenshots, no videos.

## 63. Install changes and restore
- Before: snapshot (44,515 entries: path, size, mtime) in _backup070/install-snapshot-before.tsv; copies of the top-level
  login.ini and system.log, and voyage/login.ini, Login_set.INI, system_set.ini, system.log, Core.INI, log.txt, CrashDump.dmp.
- During: top-level login.ini ip -> 127.0.0.1; the client rewrote voyage/system.log; DXVK d3d8.dll/d3d9.dll and
  Core_d3d9.log were in voyage/ for two runs and removed; the DXVK cache files this run created under
  %LOCALAPPDATA%\dxvk were deleted.
- Restore: cp -p of all backed-up files, DXVK files removed, directory mtimes of the install root and voyage/ reset;
  _backup070/install-snapshot-restored.tsv is identical to the before snapshot (diff empty).
- Stopped: every Core.exe (by PID), the scratch emulators (by PID), the Frida helper. ComfyUI was told to unload its models
  (`/free`, queue empty); it keeps running.


# 0.70 visual audit (2026-12-05, morning) - the original window, the server feeds, Unity side by side

Screens and videos (outside the repo) in audit/screenshots/91-v070-visual/ (topic folders 00-diag ... 14-sea, Unity
player shots in 20-unity/, original | Unity pairs in 30-side-by-side/). Server console:
scratch-audit070v/server-console.log, -2.log. This part supersedes the "not verified on screen" notes of sections 53, 59, 62.

## 70. Setup and the capture method that works
- Server: git archive of vco-server-emulator HEAD df6d4e5 into <workspace>/scratch-audit070v/src, own
  publish to scratch-audit070v/srv (the repo's publish/win-x64 of 05:25 was older than the 06:20 commits), ClientPath =
  0.70 install, 6 playerbots, ports 3000/3001. Second run (after the fixes of section 73) republished from the same tree.
- Client: top-level ..\login.ini ip -> 127.0.0.1 (byte-exact CRLF, perl), cmd /c start "" Core.exe $ from voyage/. No
  resolution message box appeared; Core.INI untouched (full_screen = 0, window = 1, 1024x768 borderless window).
- **The 0.70 client renders; only the presented window is black.** GDI CopyFromScreen, PrintWindow(PW_RENDERFULLCONTENT)
  and a full-desktop capture all show the Core window black (the rest of the 3440x1440 desktop draws normally), ffmpeg
  ddagrab produced no frame. But the game's own screenshot key (PrintScreen / F12 -> ..\ScreenShot\ScreenShot_NNNN.jpg,
  1024x768 JPEG of the back buffer) returns full frames. All original-client screens of this part are those JPEGs; a held
  PrintScreen gives ~23 frames/s, turned into short MP4s (09-arena/06-arena-fight.mp4, 14-sea/02-sailing.mp4). The JPEGs
  were moved out of the install after every shot. So section 50's "black" is a presentation/composition problem, not
  the renderer. Input: SendInput with the window in front (own helper scratch-audit070v/drv: focus, click, type, key,
  hold); chat lines need 2 s between them (the client's own Normal-channel limit, "messages can be sent at intervals of 2 s").
- At 07:58 the client logged "[Present] The device is lost" (13,939 lines in voyage/system.log) and its screenshots turned
  black: the monitor had gone to Windows power-saving (coordinator: false alarm). Core.exe was stopped by PID, nothing
  display-related was changed (no resolution, fullscreen, Core.INI, driver or GPU action at any time); after the user
  disabled the power-saving the client was relaunched once and rendered again. Evidence: 00-diag/device-lost-evidence.txt
  (nvidia-smi), 00-diag/desktop-device-lost.png.
- Unity: Builds/Win64/OpenVCO2007.exe -autologin -agentbridge -bots 6 -account gm070u (windowed 1024x768), own embedded
  server, shots via AgentBridge "shot". Run after the original client was closed (no two windows needing focus).

## 71. Front end and HUD (01-front, 02-hud)
- Server select "Select a Server" (Recommended / New Servers, Localhost row, Enter / Exit, "Record the servers" check)
  over the Athens login stage at sunset; login box at the right (Account / Password / Save Account / Login / Cancel,
  soft-keyboard icon) with a ship of the line in front. Matches section 51.
- Character select: **Athens Port quay** for the empty account as well (section 51 said ship deck: the deck is the
  creation step); Create / Delete / Previous, the character's name ribbon + Enter once created.
- Creation: ship deck (Athens towers behind), "Please select a character", two models, Previous / Next; after Next the
  right panel: nation text (Mongolian), Character Name, Hair colour / Face arrows, skill list Voyage, Eloquence, Sea
  Battle, Bare-handed Fighting, then Falchion and Axe rows **drawn below the list box** over the Next button (the list box
  shows 4 rows; client draw clipping, also on the original data). No birthplace page; 0x03 created role 3001001, city 3.
- HUD: compass minimap top-left (coords above, scene name ribbon), status block top-right (level, HP, SP, money with
  thousands separators), shortcut bar F1-F12 with page arrows, chat with channel tabs Public / Inter-city / Guild /
  Private / Team / Popular / Fleet, wheel bottom-right. New 0.70 HUD buttons: **beer mug left of the shortcut bar** =
  "Enter the Sailors' Bar" (btn_navigation), **red "!" and scroll above the wheel**: the scroll opens the Quest Guide
  (Main / Branch / Daily / Events tabs, empty for a new character, "quit the t.." button), the "!" toggles two small
  buttons at the right edge (system history). A bottom-centre [Information] popup (bales icon + last info line) appears on
  each information message and stays as an empty frame. Bots' team invites show team frames on the right with **empty
  portraits**.
- Lighting: the server's hour cycles quickly; in 25 minutes Athens went sunset -> night -> day: night is a dark blue
  ambient over the whole scene, the sea goes navy; captured in 02-hud and 03-buffs.

## 72. Server feeds in the original window (does the data appear?)
| feature (folder) | how reached | result in the original 0.70 window |
|---|---|---|
| buffs (03-buffs) | /buff key seconds | **yes**: row right of the minimap, icon + countdown under it (10m / 15m / 57s), Buffs_suspend hover text ("Rejuvenation skill / HP increases by 20 points every 3 seconds"), worn-off icons grey out, poison ticks HP. 140 of 843 Buffs.ini keys point at missing interface\state textures (HuiChunShu1, YeXing1, ZhongDu1 ...): the original shows only the timer for them |
| sailor bar quiz (04-sailorbar) | mug button, "VCO-Q&A", Start Game | **yes**: card page, then the question page (countdown, question, A-D checkboxes, Confirm), result marks the right answer (circle) and asks the next; "The number of questions you can answer is **0**" on the welcome scroll (no server value) |
| boat race | dropdown "VCO-Dragon boat race" | Match page: 8 boats rowing on 8 sea routes, countdown, WINNER bar on the arrived lane. **Support page grid empty** after the race start/result (bug, fixed in section 73) |
| skill routes / work stunts (06-routes) | /cmd WorkSkill (PopSelectWorkWnd) | **yes**: Profession Selection (5 portraits, texts, Confirm) -> SelectWork 3 -> "Caribbean Pirate's Profession Skills" tree with 0/5 levels, Remaining 0; character sheet shows the Caribbean Pirate emblem. Chat also gets the raw text-twin dump (WORK_USKILL_CS Enhanced Stab 0/5 ...) |
| fleets (07-fleets) | /cmd AskFleetOpen Seawolves, JoinFleet | **yes**: Fleet List row Seawolves 1/10 No; selecting it fills Glory 0, Fund 0, Captain Auditor |
| auction (08-auction) | /cmd AskPostSellOpen | **yes**: "Item Consignment" Sell page; consigning a bag item + price 250 lists "Provision 250 24h" with icon x30. **Buy tab does not stay**: the client sends AskPostSellPageSearch and 37 ms later AskPostSellPageSell, the window stays on Sell |
| arena (09-arena) | /cmd Arena heroes / history / cup, /as bots | windows Dragon Rank (heroes) and history (Single Honor) open; cup of 4 (Auditor, Marco, Helena, Diego) runs: semi-finals, final in the Land Battle Arena (dragon-wall arena renders, fight video), prizes and system lines. **Bracket (csQueryMatchLay) answered "No such arena match"** after the cup once a new sign-up existed (fixed in section 73) |
| rankings (10-rankings) | /cmd AskRichList | dlgCelebrities opens ("Wealthiest under the Sun", description) but **no rows**: the Top10List rows are not shown by the original (Unity shows them) |
| outfits (11-outfits) | Ctrl+C -> 1 Key Wardrobe | window with three suit tabs and 11 slots opens (client-side until Suit) |
| e-book (05-ebook) | Ctrl+E | Electronic Book with chapter tree (client data); Ctrl+E **also opens an "Event Editor"** (GM event tool: Skill Experience Rate Events, saved 09081803/04) |
| colony founding (12-colony) | Colonial Minister 28017 (/talk), /script ShowCSCBox, InputCityName | minister dialogue lists 610-625 options; ShowCSCBox = "Choose a style for your Colony" (Pastoral Village / Industrial Town / Pirate Hideout); a click sends ChooseCityStyle and the server's refusal shows; InputCityName = "Type city's name" + Yes. Founding itself not reached (guild needs a team of 4 unguilded supporters) |
| instances / New World / colonies (13-scenes) | /go | Seward pier among icebergs, San Francisco pier, Rain Forest Relic, Lost World, Hurricane Island (arrival 4.9,-146.1 among tree trunks with the blue anchor instance doors and light columns; camera inside a trunk), 1601020 (dark rock gully, the player visible, not inside rock), 1601021 lizard cave, 1701001 colony (tepees, camp fire) - all render |
| sea (14-sea) | /ship 1024003, /tp | ship arrives offshore, the 0.70 sails with **left** click (right click did nothing), wind-power bar, NPC Light Pirate Ship / Pirate Ship patrol and render with their sails; every ship shows a blue light-ray aura |
| pet bar, sea encounter/bribe, sinking, world map 1000003, church, sound | - | **not covered** (device loss at 07:58 cut the sea part; see section 76) |

## 73. Server bugs found, fixed (commit 58f0fc4) and still open
Fixed, with assertions in Tournament070Tests (14/14 of Tournament070Tests + Feeds070Tests green with VCO_CLIENT_PATH = 0.70):
1. Boat race: the 0.70 window empties its boat grid on every scShipMatchInfo; StartRace/FinishRace sent only the phase,
   so the Support grid stayed empty. Every phase change now resends table 19 and the funds.
2. Arena bracket: csQueryMatchLay / "Arena cup <type>" used LatestCup(type), which is a new empty sign-up once anyone
   signs up again -> "No such arena match". Now the newest drawn cup (Size > 0).
Open (not trivial):
3. Celebrity lists: Top10List rows (server-chosen 0x22 table id 32, columns Rank/Name/Low/High) are not displayed by the
   original dlgCelebrities; needs RE of the window's row source.
4. Auction Buy tab: client sends AskPostSellPageSell right after AskPostSellPageSearch; suspect the view re-create (0x1d)
   sent with each results page resets the dialog to Sell.
5. Quiz welcome scroll "number of questions you can answer is 0": the count comes from a feed the server does not send.
6. 0.70 window words also answer with [Information] text-twin lines (WorkSkill dumps raw WORK_USKILL_* keys, auction pages,
   fleet lists): noise in the original chat; the text twins should be skipped for V070 sessions that got the window feed.
7. Bots' team frames have empty portraits (no face picture for bot members).
8. Quest Guide (DlgTaskNavigation) is empty for a new character; NewTaskOk not handled.

### 73a. Fixes for the open items 3-8 (server; headless tests tests/OpenVCO.Integration.Tests/Audit070FixesTests.cs, 8/8 with VCO_CLIENT_PATH = 0.70; not re-checked in the original window yet)
3. Celebrity lists: dlgCelebrities empties gridCelebrities when `_<word>` opens it and refills the grid only from its
   Top10List table listener [RE: UILogic_Main 0x10114d30, 0x10115c60]. The server sent the rows first: wiped. Now the verb
   first, then the table (docs/systems-070.md "Celebrity lists").
4. Auction Buy tab: confirmed - re-creating view 39 re-showed dlgLeaveExchange, whose show handler (0x1012b100) selects the
   Sell page and sends AskPostSellPageSell. Views 39/41 are now created once and emptied item by item.
5. Quiz: the welcome scroll's count needs `scQuizExp` (flag + question number 0; shows 20 - last qno). Sent while the new
   daily quota (20 questions a day, counted in window runs; qno runs through the day) is not spent; a spent quota sends
   nothing (0 is right) and csQuizSubject answers `scQuizOver 0`.
6. Chat echo: 0.70 sessions no longer get the text twins of WorkSkill (stunt dump), auction pages / own lots, fleet lists /
   applicants / info and the celebrity lists; action results and refusals are still told.
7. Portraits: players and bots now carry Photo = their face id (interface/icon/<face>.tga exists for the face ids); the Team
   table, the HUD self frame and other clients (Photo is a public property) get it.
8. Quest Guide: DlgTaskNavigation reads Task_Accepted column 2 as a code `D KK 00 G` and lists only tasks of
   NewTask.idres; the constant 1 was skipped. 0.70 sessions now get the code, a new character is offered 740 ("ShowNewTask 1
   740 1" + "NewTaskFlash 1"), and `NewTaskOk 1 <group>` accepts it, `NewTaskOk 0 <group>` tracks the group's task
   (docs/systems-070.md "Quest Guide").
Also checked: Shrapnel (IDName00013259), the 8th ammunition entry, is no ball of the original shell table
(resource/ini/shelleffect.ini: 1-4 balls, 5-7 thrower effects, 8 hook) - no longer sold; NPC ships firing armour piercing
balls (seacombat.json ranks) now cause the ball's accidents on the player's ship (docs/sea-combat.md 6d).

## 74. Unity side by side (30-side-by-side; left original, right Unity), prioritized gap list
1. Sea and water lighting: Athens Port's sea renders as sand-coloured flat ground in Unity (original: dusk sea with
   reflections); Athens Offshore is a flat navy plane (original: pink/orange dusk sea, fog); Seward's water too dark, no fog.
2. Quiz: Unity puts an IMGUI question overlay on top of the original window and leaves the window on "You have finished
   the quiz for today!"; the original asks in the window (scroll, A-D checkboxes, Confirm, circle on the right answer).
3. Window placement: auction opens top-left with the title cut off (original centred at 316,153); route window opens over
   a still-open Profession Selection (the original closes dlgSelectWork); fleet list / sailor bar right of centre
   (original centred).
4. Celebrity list: Unity fills rows but headers say "Guild Name" for the rich list (original "Players' Names") and the
   title banner "Wealthiest under the Sun" and the description text are missing.
5. Buff row: Unity draws a 2x2 block at the top-right; original a single row right of the minimap with timers under the
   icons; Unity shows a generated "RS" icon for keys whose texture is missing (original: timer only).
6. Hurricane Island: instance doors (blue anchor + light column) not drawn in Unity; colony 1701001 ground brown and the
   scene name "Scene 1701001" (original: green grass, client scene name).
7. HUD: money without thousands separators (5000000 vs 5,000,000); extra Unity buttons Routes / Fleet / Outfits / Auction
   above the wheel (not in the original: the original reaches them through NPCs / words); the 0.70 "!" / scroll buttons and
   the bottom [Information] popup frame are missing; ships at sea lack the blue light-ray aura.
8. Sea NPC ships overlap each other at the same spot in Unity (three hulls interpenetrating), original keeps them apart. Fixed: they keep clear (docs/sea-combat.md, Hull sizes).

## 75. What matches
Boat race Support grid (Unity shows names/odds), fleet list layout, route tree layout, Seward pier and icebergs, colony
camp layout, sailor bar art, HUD frame art all match the original closely.

## 76. Not covered
Pet bar, sea encounter / bribe box / sinking with the original client, world map 1000003 and the church, weather types
(/weather), animation set comparison (OldAction), sound list (the screenshot method has no audio). Arena team leader
window (scOpenMatchLeaderWnd) and colony talents/tax windows (ShowDLMap) were not opened.

## 77. Install changes and restore
- Before: snapshot scratch-audit070v/_backup/snap-before.tsv (44,515 entries, path size mtime) + copies of login.ini,
  system.log, voyage/{login.ini, Login_set.INI, system_set.ini, system.log, Core.INI, log.txt, CrashDump.dmp}.
- During: top-level login.ini ip (twice, two runs); the client rewrote voyage/system.log / system_set.ini etc.; ScreenShot
  JPEGs (moved out after each shot); directory mtimes of the root, voyage/ and ScreenShot/.
- Restore after each run: cp -p of the backups, ScreenShot emptied (nofile.txt kept), the three directory mtimes reset;
  snap-after-restore.tsv and snap-after-restore2.tsv are identical to snap-before.tsv (diff empty).
- Stopped by own PIDs: Core.exe 45360 and 74552, emulators 51108 and 33348, Unity player 22196 (its embedded server exited
  with it).


## 0.70 part B: church, doors, pet bar, weather, encounter, sinking, OldAction (AUDIT 80-85)

- **Start**: Core.exe needs the argument `$`. Direct GDI capture of the window worked in this session; on Windows 11 the
  PrintScreen key opens the Snipping Tool, so use drv `shot` (or F12) instead.
- **Camera**: the land view looks ~30 deg down (sea horizon near the top edge at Athens Port 45.4,-16.2); the data's
  DefaultAngle 681 mrad / 11 m reads as the camera's elevation seen from the feet while it looks at CameraH 2 m
  (atan((11 sin 39 - 2) / (11 cos 39)) = 29.9 deg). Ports keep sea level 0 (crabs at y 0.1 sit on the waterline).
- **Sea colour**: water reflects the sky picture (dusk mauve offshore (60,52,56) near, (80,62,60) far); noon port water deep
  blue (29,55,83) near to (178,206,221) at the horizon; the city's linear fog does not grey it. Overcast (WeatherType 4) dark
  slate (21,40,66); 5 = 4 plus faint rain; 1, 2, 6 keep the last of 3-5.
- **Scene weather files** (weather/<scene>.ini): Seward 1603001 grey storm sky 30619, FogColor 0x515151, FogDensity 0.005 /
  FogSeaDensity 0.0078; Hurricane 1601002 0.025; the Athens Church 1024006 (LOCATION) shows no fog despite 0.008.
- **Door object 4000190**: main model hidden; section [1] effect\wy0114b (TECHNIC 8, transparent, motive wy0114b). The
  motive ("00.1w") gives per GM object a 4x4 base matrix (column scale 0.34/0.60/0.34 at y -0.46, lightning ring 0.34/0.058/0.34
  at y -0.17) plus a 120-frame turn of -2 pi at 30 fps, and for the anchor a uniform 0.31 scale with a y track 3.07 -> 3.56 ->
  3.07 and a 0.8 -> 1.0 pulse. Textures: wy0114 (teal haze), wy0115 (lightning band), tag (anchor).
- **Pet bar** dlgPetShortcut (movetype 3 without left/top): docked right over the shortcut bar (612..856 x 645..715 of
  1024x768); hidden at sea.
- **Pirate demand**: navy question box, text left-aligned, buttons Yes / Cancel; every [System] line also shows at the top
  centre under the title "Announcement" (numtostring.ini [SystemInfoTitle] 0), title (190,190,30), text (20,190,30).
- **Sinking**: hull to ~6/400 with flotsam, a "Teleport Back" icon at the top of the screen, Announcement "Your ship was
  sunk by ...", then the Athens pier with the bottom [Information] popup ("You were brought back to the last port ...").
  The icon [RE: wn_3dwnd 0x10155f61 / 0x1015b535] is the button made from control.ini template Other_00000550 (draw
  Other_00000551, hover Other_00000552: ini/window/draw.ini, part12.tga 116,105..163,150) at x = minimap right edge + 10,
  y 0 (190,0 at 1024x768), hidden at start; on every own-property update it is shown while the property "Dead" is non-zero
  (unless the arena "Give Up" button btn_BattleGiveUp, also at 190,0, is up) and hidden otherwise. Its click word was not
  located; "GoHome" is the string stored beside "Dead" and the server treats GoHome while sunk as "respawn in the last port
  now" (else the 4 s wait).
- **Sailor bar**: the combo shows the end of "Please choose the game you want to play!"; choosing VCO-Q & A then Start Game
  shows the six cards; Confirm needs a card; the welcome scroll counts 20 for a fresh character.
- **OldAction** (system_set.ini [game], install default 1): 0 switches the main character to animation_new (running with bent,
  swinging arms, standing legs apart).
- Windows with movetype 3 and a left/top open centred (sailor bar 125.., routes, rankings); the auction (dlgLeaveExchange,
  left/top 0) opened at 315,153 in both sessions.


## Ship movement (0.70: GameProj.dll RE + live capture, 2026-12-05)

User report: on the world map the ship glides and strafes instead of turning like a ship. Method: rea/Ghidra decompile of
the 0.70 GameProj.dll (~/vco/out70, constants read from the DLL's .rdata), and a short original-client session against a
scratch publish of the emulator (account ovbot91, world map 1000001 and Athens Offshore 1024003; GM `/helm straight|arcs`
switches the server between the old straight legs and the new manoeuvres). Frames: GDI window shots ~5-8 fps, outside
the repos (VCO/audit/ship-motion).

### What the original client does with a placement (all moving objects; the ship classes use the same step)
- **The setter** (called from the 0x2a/0x2b handlers of DLandPlayer / DLandRole / DOceanNPC and the sea classes) stores
  destination x/z, speed, the heading field (the leg's end heading) and TURN. A speed below 0.01 marks the object as
  stopping (the action goes to the "stopped" slot). TURN is stored twice: as given (signed, every placement) and as the
  rate of turn only when non-zero, so a leg with TURN 0 keeps the previous rate.
- **Per frame** (step function shared by players, NPCs and ships; dt in ms):
  - The position moves in a **straight line towards the destination at speed x dt** (speed in units/s). There is no
    acceleration, no arc and no curvature: an arc can only come from the server as a chain of short legs.
  - The bow swings towards the **direction of travel** at **|TURN| tenths of a degree per second**; within 0.3 units of
    the destination it swings to the leg's end heading instead. The drawn heading follows the logical one at half that
    rate when they differ by 5-30 degrees and snaps when they differ by more than 30 degrees.
  - A drawn position more than 5 x speed from the logical one snaps; one more than 1 x speed away is pulled 0.2 x speed
    per step; smaller offsets vanish at the leg's end (both clamp to the destination).
  - So a single leg at an angle to the bow is **sailed sideways while the bow catches up** (90 degrees at TURN 150 =
    6 s of sliding): exactly the strafing of the report, in the original client too, when the server sends one leg.
- **Heel** (ship classes, kind 4): a roll angle added to the wave roll, driven by the **sign of TURN**: TURN < -0.02
  heels one way, > 0.02 the other, up to **0.15 rad (8.6 deg)**, building at 0.1 rad/s and righting at 0.2 rad/s; once
  the bow is within 1 degree of its target for 2 s the heel decays to 0. Live (Athens Offshore, starboard arc, TURN +150):
  the masts lean to port, i.e. the hull **heels outward** of the turn.
- **shipinfo.ini** (43 hulls): ShipSize, speed1/speed2/speed3/speedmax and offset0..3 min/max are the speed bands of the
  **seafoam band** (Seafoam.dll model placement interpolated by the current speed), not handling. Nothing in the client
  data gives a rate of turn, acceleration or rudder: handling is entirely the server's (TURN, speed per leg).
- 0x2b (destination only) feeds the same setter; the leading byte is still unknown.

### Live (world map 1000001, toy ship 6011001, speed 8.8)
- Old server (one straight leg per order, TURN +150 whatever the side): a 90-degree order to port: the toy ship runs west
  with its bow still north for ~1 s while the coast scrolls past, then swings at 15 deg/s; a reversal (~160 degrees)
  slides backwards first. No wake curve.
- New server (arc chords, TURN -900/+900 on the world map): the bow swings continuously, the client's white wake trail
  draws a **curve** behind the toy ship, no sideways motion in any frame; the same at sea with the full-size hull.

### Consequences (server and Unity)
- Offshore the server sails the arcs and sends them as short legs (chords) with the rate of turn and its sign
  (vco-server-emulator ShipManeuver: chords of at most 0.4 s / 10 degrees of swing, way gathered over 4 s and lost over
  3 s, TURN sign = side the bow swings to; player rate = ship Turning x 30 tenths/s).
- Unity draws the offshore hull along its bow at the TURN rate and heels outward up to 8.6 degrees (ShipMotion).
  The current world-map movement uses straight legs and immediate headings for all ships.

## Cursor audit (0.70, 2026-12-05 late; AUDIT 93-95, shots audit/screenshots/101-cursors)
How the original picks the cursor (wn_3dwnd RE + live capture of the hardware cursor, pixel-exact against
TEXTURES/mouse): the game's role (land / sea in GameProj) reports the pick under the pointer on every mouse move; ground it
cannot reach shows MOUSE.INI 31 (quill with a red no-sign, never at sea), other ground / water / windows the quill; an
object with SelectState 1..32 gives MouseShape.ini [SelectState] -> key = own ActionSet, else SelectDefault, else the
SelectState itself as the MOUSE.INI state; any other SelectState (players send 0) leaves the cursor as it was. Lines in
MouseShape.ini end in ";comments" that must be dropped. Every state uses the hotspot 0,0 and 400 ms per frame. State 5
(men1-3) is a door, 6 an anchor, 22-24 the window-drag arrows, 32 a custom icon (an item being moved, a Command Window
click-switch such as Force Attack, a use-on-target item); a right button press ends such a mode.

| Context | Original 0.70 (live, cursor captured) | Ours before (client f666688) | Ours after (client db9095d, player rebuilt, live) |
|---|---|---|---|
| Walkable ground (land) | quill default1 (state 0/28-30) | quill | quill |
| Ground the character cannot reach: water from the quay, rocks, walls | 01 (quill + red no-sign, state 31) | 01 | 01 |
| Walk-in exits / scene-link areas (Athens Port gate, Athens City gate) | no special cursor: quill (scan of the exit area) | quill | quill |
| Door objects (glowing anchor portal, e.g. Athens City "Church", instance entrances) | not pickable against our server (no SelectState sent); with SelectState 5 (probe): men1-3 door swinging open, animated | men1-3 (kind fallback) | men1-3; server now sends SelectState 5 (emulator 9e43611) so the original shows it too |
| NPCs incl. service NPCs and guards (SelectState 23) | npc1-3 tablet, animated (MouseShape [23] SelectDefault 4) | npc1-3 | npc1-3 |
| Monster / hostile (SelectState 1), bare hands (ActionSet 0) | qt1-2 fist | **d1-3 falchion** (MouseShape comments not stripped: every weapon fell back to state 1) | qt1-2 |
| Hostile, falchion equipped (ActionSet 2) | d1-3 | d1-3 | d1-3 (table lookup; Unity test char had no Falchion skill) |
| Hostile, axe equipped (ActionSet 1) | fz001-002 battle axe | **d1-3** | fz001-002 (table) |
| Hostile, sword 4/10/11, pistol 5/6, pick/hoe 3 | MouseShape [1]: j1-2 sword (19), pa1 crosshair (2), chtou pickaxe (27) [table + RE; no skill to equip] | **d1-3** | per table |
| NPC ships / player ships at sea with SelectState 1 | weapon cursor of the land ActionSet (axe: fz001-002) over hull and sails; no cannon cursor | d1-3 | per table |
| Players (SelectState 0), team members, Ctrl held | cursor unchanged (wn_3dwnd returns without setting it for SelectState outside 1..32) | quill (forced state 0) | unchanged (last world cursor) |
| Player stall (SelectState 21) | npc1-3 (MouseShape [21] all weapons -> 4) | **one/two hand** (comment bug) | npc1-3 |
| Fort / barbette (SelectState 3) | pa1 crosshair ([3] -> 2) | **m1-2 anchor** | pa1 |
| Ore heap (8), tree pile (9), crops / pick-up (12, 19) | ct1-2 / fu1-2 / one-two hand, same with or without the tool (8 and 10 share ct1-2) | same | same (identical cursor hashes in the Suburb scan) |
| Own character, own ship | quill | quill | quill |
| Sea water, land seen from a ship (not defeated) | quill (sea role sends pick type 3 -> state 30) | quill | quill |
| Defeated at sea ("Teleport Back" shown) | quill, land 01; ships give no target cursor | not checked | not checked |
| Windows, buttons, dialogue options, bag cells | quill (state 28) | quill | quill |
| Chat window resize corner | lt1 (state 22) | quill | quill (no resizable chat) |
| Bag item being dragged / picked up | the item's own 32x32 icon as the hardware cursor, top-left at the pointer (sticky: click picks up, click drops) | quill + centred 85 % ghost | the item icon as the cursor (same pixel hash as the original); drag-and-drop kept |
| Command Window click-switch (On Land: Force Attack, explore, collect...) | the function's icon becomes the cursor until a target click or a right click | none (Force Attack acted at once on the selection) | Force Attack and search are click-switches with their icon; right click cancels |
| Shop Buy mode | mai1 over the shelf cells (empty ones too), quill elsewhere | **mai1 everywhere** | mai1 over the shelf only |
| Shop Sell mode | mai1 over your bag / worn items, quill elsewhere (shelf too) | **mai1 everywhere** | same as original |
| Shop Repair mode | xl1-2 anvil over your bag / worn items | **no mode** (message box) | xl1-2 over your items (message kept) |
| Camera rotate (0.70 [con] camera=2 = right drag) | cursor hidden and pinned where the button went down, reappears there | **left drag**, ring 02 shown | right drag (roles from system_set.ini), cursor hidden, back at the press point |
| Left drag on ground (0.70) | walks, quill (move=0 is the left button) | orbit | walks |
| Scene loading / fade | quill | quill | quill |
| Hotspot | 0,0 for every state (GetIconInfo; lt1 captured unshifted) | offset_x/y used as hotspot for 21-24 | 0,0 |
| Animation | 400 ms per frame ([mouse] speed), ldown / rdown lists while a button is held | same | same |
| Size at other resolutions | 32x32 hardware cursor (D3D8 SetCursorProperties), never scaled | 32x32 hardware cursor | same |

Server consequences: objects must carry SelectState to be pickable at all: monsters / NPC ships 1, NPCs 23, stall
owners 21, ore 8, trees 9, crops 12, and (since emulator 9e43611) door objects 5. A click on any of them is one 0x08
Interact.


## Live 0.70 checks of the server systems (2026-12-06; AUDIT 96-100, shots audit/screenshots/102-v070-live)
What the original 0.70 client shows for our server's features (scratch publish of 848473c / 8c63228, 200 population bots):
- **Ambush and bribe**: Announcement title + green [System] line, navy question box with Yes / Cancel; paying takes the
  silver at once, refusing spawns the pirate ~90 m off; it closes, fires broadsides (water columns, red damage floats on the
  own hull, Miss), and a click on it engages it. A smuggler breaks off ("loses interest and sails off") when the deck is out
  of action. Sinking -> respawn on the Athens pier with the durability-1 message.
- **Boarding**: with every sailor wounded a raider never boarded and shelled the ship until it sank (fixed in 86babc4:
  boarders take an undefended ship). Ramming not seen live.
- **Guild / colony**: the original Create a Guild window (name, symbol, tenet); the Colonial Minister's option 625 opens
  the original style window (Pastoral Village / Industrial Town / Pirate Hideout) with its own Confirm box, then the
  "Type city's name" window; development opens the four-route window with item hover texts (limits, talent required);
  the colony scene shows the colony name on the minimap. Tax and own-colony siege answered as text.
- **Arenas**: matches are announced and scored by system lines; the original bracket window (16 slots, four cups) shows
  the cup entrants (own name red).
- **Bots**: population bots walk, fight and chat in bubbles; invited bots follow across scenes and get team frames;
  bot-to-bot greeting chains flooded the chat (fixed in 5ad69ea).
- **Weapon cursors**: sword j1, gun pa1, pickaxe chtou (also over NPC ships at sea), ore ct1 - all from MouseShape [1] by
  ActionSet as decoded in the cursor audit; the Ctrl force-attack crosshair at sea could not be produced live.
- **Front-end order**: server select first, Enter -> account box, Login -> character select; Previous and the offline box
  lead back to the server select.


## Final live checks: ram + boarding, colony siege, Ctrl crosshair, stalls (2026-12-06; AUDIT 101-106, shots audit/screenshots/103-final-checks)
- **Armed ship ram + raider boarding**: a ram is one [System] line "The <ship> rams your ship!" with a hull and crew drop
  (some sailors wounded) and a splash; with every sailor wounded a raider boards: "Pirates of the <ship> board your ship!
  None of your sailors is fit to fight them off." then "Your crew is beaten: the <ship> takes your ship and casts you
  adrift." and the Teleport Back button; respawn on the pier at durability 1.
- **Colony siege** (all text, no siege window): declaration broadcast "<guild> lays siege to <colony>, colony of
  <owner>! The siege starts on <day> at <hh:mm> and lasts <n> minutes.", start broadcast, "You defeated <name> of the enemy
  guild <owner>." per kill (with the victim's drop picked up), result "<guild> wins the siege of <colony> (a:d) and
  plunders <n> silver coins." Colony scenes are the colony's own copy; the camera has no collision there.
- **Stalls of other players**: a placard beside the owner; hover shows the name ribbon, the guild flag and name, an HP
  bar and the stall title in cyan on a dark band above; the cursor is the NPC tablet (SelectState 21). A click opens
  **DlgBoothOther** ("Stall", left column at 0,185): 6 x 3 cells with "n sold" in green over each ("Sold" in red when none
  is left), the amount bottom right, the tooltip with "Unit Price", "No repair function available" (or the fee), radio
  buttons Buy / Sell / Repair. In Buy mode one click buys one article (Select 16 0 slot, no amount box); "Sold out." /
  "Not enough money." answer as [Information] lines.
- **Ctrl force-attack crosshair**: only **left** Ctrl (VK_LCONTROL) or the armed Force Attack click-switch, only over the
  selected object, only with the Force Attack function enabled for that selection and only in the sea role mode; otherwise
  the cursor is the normal SelectState one. **Carrier (2026-12-06):** the function list is the rest of the server's
  `3DCO` script line after the verb (GameProj's land/sea roles hand `strtok(NULL, "")` to the selection event 0x453;
  UILogic_Main sets the states: 6 force attack, 7 exchange, 8 friends, 9 team). With `3DCO 6 7 8 9` for an attackable
  player ship the original showed the red crosshair over it and an enabled At Sea Force Attack icon (AUDIT 107).
- **Command Window crash at sea (root cause, 2026-12-06):** the At Sea row builder (UILogic_Main, PortBrowser icon) reads
  the own `ConsName` string; a captain without a guild had no such property, the lookup left a stale pointer and strlen
  faulted (UILogic_Main+0x83d54, InterFace_Main::ProcessMessage). The server now sends empty guild properties to every
  captain (AUDIT 107).
- **Character select (0.70)**: the login model has four select slots (rolepos0/pos00..pos03); a single character stood at
  x ~430 on one account and x ~595 on another, ~210 px tall in a 1024x768 window.
- **Account key**: the 0.70 identity field carries stack bytes (which change with the account box's server label) after
  the name inside the first encrypted block, so keying by the encrypted bytes split accounts. Since 2026-12-06 accounts are
  keyed by the decoded name; split records are merged on start (docs/protocol.md section 4, AUDIT 107).
