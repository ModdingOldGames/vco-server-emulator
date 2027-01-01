# Voyage Century Online beta 1.21 wire protocol (and 0.70 differences, section 12)

What the beta client (`voyage/Core.exe`, network code in `DLL/VoyClient.dll`, game logic in `GameProj.dll` / `Login.dll`)
and the servers exchange. Implemented once in `src/OpenVCO.Protocol` (shared by the emulator, the headless client and
the Unity client).

Sources, in order of authority:

1. The emulator code (`src/VoyageCentury.Core`, packet builders now in `OpenVCO.Protocol/ServerPackets.cs`). Its
   bytes were checked unchanged by a captured session before and after the protocol extraction.
2. The C++ reference server `vco-game-server` (`src/protocol/*.cpp`, `src/game/commands.cpp`,
   `data/contracts/packet-fixtures.json` with 184 golden packets, `tests/beta_wire.py`). The protocol unit tests
   (`tests/OpenVCO.Protocol.Tests`) parse and rebuild those fixtures byte for byte.
3. Clean-room analysis of the client binaries with Ghidra/rea (findings only; no decompiled code in this repository).
   Marked **[RE]** below.

Notation: all integers little-endian. `u8/u16/u32`, `f32` IEEE float, `fixed[n]` = NUL-padded Latin-1 field of n
bytes, `cstring` = Latin-1 text + NUL, `str8` = u8 length + bytes, `str16` = u16 length + bytes. Offsets are from
the start of the message body, **including** the 2-byte message id. **Unknown** marks anything not established.

## 1. Connection flow

```
client                                   list server (TCP 3000)
  |<---- 0x32 Handshake (66 bytes) --------|
  |----- 0x06 Hello ---------------------->|
  |----- 0x07 HandshakeReply ------------->|
  |<---- 0x28 ServerList ------------------|   name, address, game port
  (client disconnects)

client                                   game server (TCP 3001)
  |<---- 0x32 Handshake -------------------|
  |----- 0x06 Hello, 0x07 HandshakeReply ->|
  |<---- 0x31 VerifyPicture (64x20) -------|   placeholder picture; no code is checked
  |----- 0x00 Login (86 bytes) ----------->|
  |<---- 0x01 CharacterList | 0x00 Result -|
  |----- 0x05 RequestCreateInfo ---------->|   (character creation screen)
  |<---- 0x1a CreateInfo ------------------|
  |----- 0x03 CreateCharacter ------------>|
  |<---- 0x01 CharacterList | 0x00 Result -|
  |----- 0x02 EnterWorld (slot) ---------->|
  |<---- 0x09 PropertyTable, 0x0b OwnProperties, 0x22 TableCreate x N
  |<---- 0x03 EnterScene, 0x07/0x0d/0x2a/0x27 self, 0x0c SceneState
  |<---- 0x07/0x0d/0x2a/0x27 per NPC, monster, door/link, other player
  |<---- 0x23 skill/shortcut/... rows, 0x1c/0x1f item views
  |----- 0x0f SceneLoaded ---------------->|
  |----- 0x12 Move, 0x0b text, 0x10 command, 0x08 interact, 0x09 dialogue option ...
```

Scene changes (travel, sailing, door links) send 0x04 LeaveScene, then 0x03 EnterScene and the scene's objects again.
Disconnecting ends the session. The emulator records the scene and position at every save (every 60 s, and on most
actions), not only on a clean disconnect; a character saved at sea is saved at its last port beside the Docker.

Ports: list 3000 / game 3001 by default (`config/emulator.json`, `--list-port`/`--game-port`; 0 = ephemeral). The list
server announces `PublicAddress` and the game port. `voyage/login.ini` points the original client at the list server.

## 2. Framing

Both directions: the body is sent as-is except that every 0xEE byte is followed by an extra 0x00; a message ends with EE EE.
There is no length prefix. The receiver drops a 0x00 that follows 0xEE and ends a message at EE EE. **[RE]** VoyClient's
receive buffer holds at most 0xffff bytes per message. (`MessageFramer` / `MessageDeframer`.)

Every message starts with a u16 message id. Ids are separate per direction.

## 3. Handshake and "scrambler" selection

`0x32 Handshake` (server -> client, 66 bytes):

| Offset | Type | Value sent | Meaning |
|---|---|---|---|
| 0x02 | u32 | 0x11111111 | Session key. **[RE]** mixed into the MD5 signatures of some outgoing client messages. |
| 0x06 | u32 | 0x400 | Signing routine selector. **[RE]** values 0..1023 select one of 1024 routines in a region of VoyClient.dll whose code the server must supply (see below); 1024 or more selects none. Both emulators send 0x400 = "no signing". |
| 0x0a | u32 | 0x22222222 | Echo word, copied back in 0x07. |
| 0x0e | 32 bytes | 00 01 .. 1f | Key bytes, echoed back in 0x07. |
| 0x2e | 16 bytes | zero | **[RE]** unpacked bit by bit into ~250 client flags (presumed parameters of the selected routine); zero is harmless. |
| 0x3e | 4 bytes | zero | **[RE]** not read. |
| 0x42.. | records | none | **[RE]** optional code-patch list: per record u32 module offset, u32 size, u32 relocation count, the bytes, then one u32 offset per relocation. The client patches itself with them (this is how a server would deliver the selected routine). |

**There is no stream encryption or scrambling in any mode** **[RE]**: framing is the only transform. The "modes" only choose
the routine that turns an MD5 digest into a 16-byte signature field on a few client messages (0x02, 0x07, 0x08, 0x10).
With 0x400 the client computes the MD5 and discards it, so those signature bytes are meaningless and both servers ignore them.
The routine bodies are not present on disk (placeholder bytes), so the signed modes cannot be reproduced and are not needed.

**[RE]** On receiving 0x32 (and when sending 0x02), the client terminates its parent process if that is not explorer.exe.
Launch Core.exe directly (or via a launcher that tolerates this).

`0x07 HandshakeReply` (client -> server): **[RE]** 54 bytes as the beta builds it: id, the 32 key bytes, the echo word,
16-byte signature (garbage with selector 0x400). The C++ test client and the emulator's internal bots send id + 52 zero
bytes; servers ignore the content and answer 0x31 on the game port / 0x28 on the list port.

`0x06 Hello`: id only; ignored by both servers. **Unknown** where the beta builds it (not in VoyClient's send switch).

## 4. Login and credentials

`0x00 Login` (client -> server, 86 bytes):

| Offset | Type | Meaning |
|---|---|---|
| 0x02 | 32 bytes | Account name field, encrypted (below). |
| 0x22 | 32 bytes | Password field: lower-case hex MD5 of the password (32 chars); the first 16 chars encrypted. **[RE]** In "auto-login from command line" mode GameProj passes a stored value instead of hashing. |
| 0x42 | u32 | **[RE]** client version; VoyClient writes 0x74 (116). |
| 0x46 | 16 bytes | **[RE]** NUL-terminated string from the login-info structure; meaning **unknown** (empty in normal logins). OpenVCO clients write `OVL:<language>` here (`OVL:de`, `OVL:zh`; nothing for English); the server then sends that session its text in that language. Anything else reads as English (docs/i18n.md). The last byte (0x55) is 1 when the client draws our own item models (docs/models.md section 10), the byte before it (0x54) is 1 when it can also open our own rooms (section 11 there). |

Field cipher (as in the C++ reference `identity.cpp`/`password.cpp`, confirmed by **[RE]** of VoyClient): the field is
XORed with a fixed per-position mask, then each 16-byte block goes through DES-ECB(K1) encrypt, swap bytes 4..7 with 8..11,
DES(K2) decrypt, swap again, DES(K1) encrypt. Keys and masks are fixed constants (identity and password use different
ones); see `OpenVCO.Protocol/BetaCredentials.cs`. Decryption runs the steps backwards. It is obfuscation, not security.

The real client leaves uninitialised bytes after the account name's NUL, so two logins of the same account can produce
different identity fields; only the decrypted name up to the NUL is stable. **[LIVE]** The 0.70 client's bytes after the
NUL change with the server entry picked in its account box (e.g. "Telecommunication > NA_HH" vs "Localhost"), and they
lie inside the first 16-byte block, so they change every encrypted byte of it.

**Account identity (server, since 2026-12-06):** accounts are keyed by the decoded account name, lower-cased
(`OpenVCO.Protocol.AccountIdentity.KeyFromIdentityField`); the bytes after the NUL are ignored, so 1.21, 0.70 under any
server label and the headless client (either `ClientVersion`) reach the same account. Before that the emulator keyed
accounts by the hex of the first 16 *encrypted* bytes, which split one 0.70 account into one per server label (a relog
under another label showed an empty character list). Migration on server start (`AccountRepository.MigrateLegacyKeys`):
the cipher works per 16-byte block, so an old key decodes to the name when the name ends inside the first block; keys of
the same name are merged (empty records dropped, characters joined when their names differ and fit the character slots;
otherwise the record with most characters takes the name and the others stay under their old keys, logged), and the
account file is copied to `accounts.json.pre-namekeys-<time>.bak` first. Old keys of names of 16+ characters (no NUL in
the block) move to the name key at that account's next login. Passwords are still not checked; every login creates or
opens an account. `GameClientOptions.IdentityTail` lets the headless client imitate the stack bytes (tests).

Replies: `0x01 CharacterList` on success, or `0x00 Result` with a refusal code:

| Code | LoginResult | Use |
|---|---|---|
| 1 | WrongAccount | bad identity / password (C++) |
| 3 | NameInUse | create: name taken |
| 8 | AccountInUse | account already online (C++) |
| 9 | IllegalName | create: invalid name (emulator: 1-16 of A-Z a-z 0-9 _) |
| 10 | WrongVersion | (defined) |
| 13 | DeleteProtected | delete: character online |
| 14 | Kicked | (defined) |
| 18 | CharacterDataError | create: both slots used / delete: no such character |
| 25 | ServerOverload | C++: login still being verified |

## 5. Client -> server messages

| Id | Name | Layout | Notes |
|---|---|---|---|
| 0x00 | Login | see section 4 | |
| 0x01 | LeaveCharacterScreen | id | Ignored (logged). |
| 0x02 | EnterWorld | 0x02 signature[16] **[RE]** (zero in emulator/tools), 0x12 account fixed[32], 0x32 slot u8 | Emulator: an account name starting with `bot` enters a temporary character (BotDirector bots). |
| 0x03 | CreateCharacter | 0x02 name fixed[32], 0x22 choices[6], 0x28 skill count u8, then (skill u8, level u8) pairs | choices: [0] unknown (0), [1] role index, [2] face index, [3] hair, [4] hair colour, [5] city index - indices into the 0x1a tables. |
| 0x04 | DeleteCharacter | 0x02 name fixed[32] | |
| 0x05 | RequestCreateInfo | id | Answered with 0x1a. |
| 0x06 | Hello | id | Ignored. |
| 0x07 | HandshakeReply | see section 3 | |
| 0x08 | Interact | 0x02 signature[16] **[RE]**, 0x12 u32 **unknown** (sequence?), 0x16 target object u32, 0x1a u32 **unknown**, 0x1e option u8 | Click an object: talk to NPC, attack monster, use door/link, click pet/player (option used for player clicks). |
| 0x09 | DialogueOption | 0x02 object u32, 0x06 u32 (0), 0x0a option u16 | Option numbers come from the 0x16 dialogue entries. |
| 0x0a | Unknown0A | id ... | **Unknown**; both servers ignore it. |
| 0x0b | TextCommand | 0x02 cstring | Chat, or a command when the first word is a known command (section 9); `/...` slash command; `#` + count u8 + (x f32, z f32)*count = native path movement, sent by GameProj `DSceneObjBase::MotionTo` instead of `0x12` when system_set.ini `[game] findpath = 1` and its `RealAstar` over the scene PATH grid found a route (at most 31 points); the emulator follows it leg by leg, validated against the land mask like a `0x12` move (hosting-and-bots.md "Land collision"). |
| 0x0f | SceneLoaded | id | Sent after a scene finished loading. C++: triggers tutorial step/loot claim. |
| 0x10 | HashedCommand | 0x02 signature[16] **[RE]**, 0x12 u32 sequence counter **[RE]**, 0x16 target object u32, 0x1a u32 **unknown**, 0x1e cstring | Always a command. Target = exchange partner / clicked object. **[RE]** the signature covers 0x1a, 0x16, the session key, 0x12 and the text. |
| 0x12 | Move | 0x02 x f32, 0x06 z f32 | Destination on the ground plane. Server answers with 0x2a for self and others. |
| 0x13 | ServiceChat | 0x02 cstring | Message to the GM; the emulator echoes it and replies with 0x2f. |

Other ids are handled by neither server; the full list of ids the beta can send is **unknown** beyond the ones above.

## 6. Server -> client messages (0x00 - 0x32)

Object ids: the receiving player is always object **1**; other players are 1000+ (per-session ids); NPCs, monsters, doors,
pets use their data ids. Positions: x/z ground plane, y height. Speeds travel as u16 = units/s x 100. Headings are u16
client angle units. Action ids: 14 run, 12 walk, 0 idle/sail (indices into the client's action table; the emulator loads it in `Data/ActionTable.cs`).

| Id | Name | Layout (after the u16 id) | Notes |
|---|---|---|---|
| 0x00 | Result | code u8 | Login/character screen refusal (section 4). |
| 0x01 | CharacterList | fixed 199-byte body: 0x02 game points i32 (-1 = free), 0x06 play deadline u32 (unix time), per slot i (0..1, base 92*i): 0x0f name (31 used), 0x43 look u32[10] = role, face, body, tex colour, hat, cap colour, **unknown**, **unknown**, hair colour, hair | Empty name = empty slot. 0x0a-0x0e **unknown**. |
| 0x02 | - | - | Not sent by either server. **Unknown**. |
| 0x03 | EnterScene | player id u32 (1), u32 0, u32 0, scene id u32 | Scene ids are 7 digits, group = id / 1000. The emulator sails from a port to group*1000+3 and lands at group*1000+1; group 1000 is the open ocean. The two zero words are **unknown**. |
| 0x04 | LeaveScene | (empty) | **[RE]** changes the client's game state. |
| 0x05, 0x06 | - | - | Not sent. **[RE]** the client forwards them to its scene module; meaning **unknown**. |
| 0x07 | CreateObject | object u32, serial u32 (0), kind u8, model u32 | kind: 1 self, 2 player, 3 NPC/monster, 4 own ship, 5 other ship, 6 NPC ship, 7 door, 8 goods, 0x0d castle, 0x68-0x6a ocean self/player/NPC (both servers use 0x68-0x6a in scene group 1000, the open ocean). Followed by 0x0d, 0x2a, 0x27. **[RE]** The ship classes (4, 5) build cannons and sails only from a 0x0d that carries S/ModelCannonL/R, S/NumCannonL/R, S/SailTex and S/Flag together; the emulator re-sends that set after 0x27 and after 0x0f. |
| 0x08 | RemoveObject | object u32, serial u32 | |
| 0x09 | PropertyTable | count u16, then (name fixed[16], type u8)* | Property dictionary (data/game/properties.json, 211 entries). Types: 0 u8, 1 u16, 2 u32, 3 f32, 4 str8, 5 str16. Later property lists refer to entries by index. |
| 0x0a | - | - | Not sent. **Unknown**. |
| 0x0b | OwnProperties | count u16, (index u16, value)* | The player's private properties (Money, HP, SP, Level, AT, DF, Load...). |
| 0x0c | SceneState | count u16, (index u16, value)* | Hour, WeatherType, WindLevel, WindOrient, StreamOrient, Year, Month, Day, CityName, Name. **[RE]** the scene state is the property set (proptype 1) the minimap window dlgMap binds: `Name` -> the ribbon caption lblSenceName (scene map name key from window/map/<scene>.ini, e.g. IDName00003353 Athens City; without it the XML default IDName00005872 "Athens Port" stays), `Flag` -> nationality icon (draw.ini FLAG<n>), `WindOrient`, `VisualRange`. CityName feeds only the bale trade and the sea chart. No combat/music field: the SOUNDATTACK track is unreachable in beta 1.21 (DSceneMan message 0x11182c is only ever posted with 1 = peace). **[RE]** the client keeps the last CityName it got, so the emulator always sends it (the port group's city key, empty on the open ocean). OpenVCO appends `SceneSnow` (U8) and `CityWeather` (String, docs/city-weather.md); the original client ignores both. |
| 0x0d | ObjectProperties | object u32, count u16, (index u16, value)* | Public properties (Name, Model, Face, BodyType, Hair, HP/MaxHP, Level, Title, ...; ship properties at sea). **[RE]** `SelectState` drives the hover cursor and the click (wn_3dwnd; window/MouseShape.ini sections): outside 1..32 an object cannot be picked; 1 hostile (attack cursor by weapon ActionSet), 21 stall, 23 NPC talk. Both servers send 1 on monsters and 23 on NPCs; the emulator also sends 1 on NPC ships. |
| 0x0e - 0x10 | - | - | Not sent. **Unknown**. |
| 0x11 | PlayAction | object u32, action u16, 8 zero bytes | Emote/animation. The 8 bytes are **unknown**. |
| 0x12 | AttackAction | same as 0x11 | Attack animation. |
| 0x13 | Chat | speaker object u32, cstring | Local "say". Speaker 1 = yourself (echo). **[RE]** client looks the speaker up by object id. |
| 0x14 | - | - | Not sent. **Unknown**. |
| 0x15 | SystemMessage | kind u8, cstring | kind 0 system, 1 prompt, 2 information, 3 upgrade. C++ replaces CR/LF/0x08 with spaces. |
| 0x16 | NpcDialogue | object u32, u32 0, count u8, (type u8, number i16, length i16, text[length])*, then u8 0, i16 0, i16 0, u8 0 | type 0 text, 1 text (other colour), 2 option, 3 option without prefix, 5/6 text/option given as a key of the NPC's ChatSet profile (ini/window/npc_menu); number = option id to send back in 0x09. **[RE]** UILogic_Main prefixes type 2 (and 6) options with numtostring.ini [DlgNpcMenu] 0 ("\|" in the English client); types 2, 3 and 6 are clickable. The emulator sends options as type 3. The portrait is interface/icon/<Photo>.tga, Photo being a property of the dialogue's object (NPCs: their model id). Trailer meaning **unknown**. |
| 0x17 | MailAcknowledge | (empty) | Parcel accepted. **[RE]** raises a client event. |
| 0x18 | - | - | Not sent. **[RE]** forwarded to the scene module; **unknown**. |
| 0x19 | SailState | object u32, state u8 (= emulator state + 2) | Sail raised/lowered display. |
| 0x1a | CreateInfo | u32 skill count, u32 roles, u32 faces, u32 bodies, u32 skill count, u32 cities, then (id u32, key u32) for roles, faces, bodies, (index u32, 0) per skill, (city id u32, key u32) per city | **[RE]** (Login.dll) key = group << 24 \| low byte: a face or body is offered when its group and low byte (sex) equal the selected role's; a city is listed when its group equals the role's, and its low byte is the window/city.ini key of its description (city id + 1). The emulator: groups 0 (role 3001001, 3101xxx/3401xxx) and 1 (3001002, 3102xxx/3402xxx), sex 0 for odd (male) face ids, every city once per group; CreateCharacter's city index refers to that list. |
| 0x1b | Script | object u32, second object u32, cstring | UI/effect script; verb catalogue in section 10. **[RE]** text starting with "3D" is queued with an optional "delay" key. |
| 0x1c | ViewCreate | view u8, u8 0, capacity u16 | Item container (view ids: 1-3 bags, 4 equipped, 5 hand, 8 cargo, 11 ship, 12/13 trade, 15/17/23 shops, 16 booth, 18 shipyard, 21 trade goods, 24 provisions, 26 warehouse, 30 keeping box, ...). |
| 0x1d | ViewDelete | view u8 | |
| 0x1e | ViewProperties | view u8, count u16, (index u16, value)* | Container-level values. |
| 0x1f | ViewAddItem | view u8, u32 0, index u32, count u16, (index u16, value)* | Item in slot. The zero word is **unknown**. |
| 0x20 | ViewRemoveItem | view u8, index u32 | |
| 0x21 | ViewUpdateItem | view u8, index u32, count u16, (index u16, value)* | |
| 0x22 | TableCreate | name fixed[16], table id u8, column count u8, (name fixed[16], type u8)* | Client tables: Skill 27, Shortcut 28, Friends 29, Blacklist 30, TitleList 25, Team 26, quest/mail/crafting/fleet tables (see C++ data/contracts/tables.json). |
| 0x23 | TableRows | table u8, row count u16, rows (column values in order) | Appends rows. UniqueSkill (18: Name, Level, Value, Skill): the Command window (UILogic_Main dlgCommand) rebuilds its two "Enable special Skills" grids from this table on every change [RE]: a row gets an icon only when **Value ≠ 0**, Value 1 = On Land grid, any other value = At Sea grid; the icon is skilllphoto.ini[Name], its command `UseUniqueSkill <row index>`. US_HEAL/US_TOXIC/US_EXCITE are matched to medicine items of the bag instead. The emulator sends 0 for passive stunts, 1 for land/workshop ones, 2 for sea ones (`ClientSession.CommandGrid`); the active/passive split agrees with RESEARCH_REPORT_2007.md sec3_stunts (high) for every stunt the 1.21 client names (Alert, Pursuit, Full Speed, Ramming, Grappling, the weapon actives and ultimates, Harvesting, Battle Repairing, Rapid Repair, Hammer Attack, Rapid Repairing, Split); the research lists no active alchemy stunt (US_ALCHEMY4 is kept active here) and pirate Extortion/Fence have no key in the client. |
| 0x24 | TableDeleteRow | table u8, row u16 | |
| 0x25 | TableUpdateRow | table u8, count u16 (1), then (row u16, column u8, value)* | Cell update. |
| 0x26 | TimedAttackAction | assumed as 0x30 | Not sent by either server; layout **unknown** (parsed like 0x30). |
| 0x27 | ShowObject | object u32, visible u8 | Makes a created object visible. |
| 0x28 | ServerList | count u32, then per server: name fixed[32], u32 (1; meaning **unknown**, maybe status/line), address fixed[16], game port u32 | List port only. Only count = 1 has been observed. |
| 0x29 | TableClear | table u8 | |
| 0x2a | PlaceObject | object u32, x f32, y f32, z f32, heading u16, dest x f32, dest z f32, speed u16 (x100), dest heading u16, turn i16, action u16 | Full position + movement. Move/stop/teleport of any object, including yourself. Headings in tenths of a degree (0 = +Z, clockwise). **turn** [RE 0.70]: signed, \|turn\| = rate of turn in tenths of a degree per second (kept from the last non-zero value), sign = side the bow swings to (+ = heading increasing); ships heel by its sign. Speed < 0.01 = stop. See "Ship movement" below. |
| 0x2b | MoveObject | u8 1, object u32, dest x f32, dest z f32, speed u16, heading u16, turn i16, action u16 | Destination only; same setter as 0x2a. Leading byte **unknown** (always 1). |
| 0x2c | SetObjectPosition | u8 1, object u32, x f32, y f32, z f32, heading u16 | Teleport. |
| 0x2d, 0x2e | - | - | Not sent. **Unknown**. |
| 0x2f | ServiceChat | u32 0, sender fixed[32], cstring | GM / service chat. |
| 0x30 | TimedAction | object u32, action u16, u32 0, duration ms u32 | Timed animation (gathering, crafting...). |
| 0x31 | VerifyPicture | width u32, height u32, width*height u32 pixels (0x00RRGGBB) | Login verification picture; the emulators send a 64x20 checkerboard and never check a code. |
| 0x32 | Handshake | see section 3 | |

Property and table values are written by type: u8/u16/u32/f32 raw, String = str8, LongString = str16. Integer
properties are unsigned on the wire; the server writes negative values as their two's complement.

## 7. Movement model

- Client sends 0x12 with a destination. The server computes the start from its own interpolation and broadcasts 0x2a
  (start x/y/z, destination, speed, action 14/12) to everyone in the scene; the moving player gets it as object 1.
- Stopping: the client sends `3DST <x> <z>` (0x10); the server places the player there for others.
- Walk/run: `3DWALK` / `3DRUN` (property IsRun). Land run speed 4.0, walk 1.6 units/s (emulator settings). At sea the
  ship speed depends on sails, sailors, load and stance, and 0x2a carries a turn rate.
- Clients extrapolate in a straight line at constant speed until the next 0x2a/0x2b/0x2c.

### Ship movement [RE 0.70 GameProj.dll + live, docs/original-client-reference.md "Ship movement"]
- The original client moves an object in a straight line from the 0x2a start to the destination at the leg's speed and
  only swings the bow towards the direction of travel at |turn| tenths of a degree per second (to the end heading in the
  last 0.3 units). It has no acceleration and no arcs, and a leg at an angle to the bow is sailed sideways. Ships heel by
  the sign of turn: up to 0.15 rad, outward of the turn, 0.1 rad/s to build and 0.2 rad/s to right.
- Offshore the server sails ship manoeuvres itself (`ShipManeuver`, config `World.ShipManoeuvres`, GM `/helm arcs|straight`)
  and sends them as chains of short 0x2a chords: the bow swings at the ship's rate (ships.json Turning x
  Rules.TurnRatePerPoint, worse with hull damage; NPCs SeaCombat.Ai.TurnRate), the ship always moves along the bow
  (radius = speed / rate), corners of an A* route are taken as arcs that start before the corner, a goal inside the
  turning circle is taken at steerage way
  (25 % of the speed). Handling follows the engine's ship rules (docs/sea-and-sky.md "Ship inertia"): speed and rate of
  turn are two axes with inertia, each approaching its order exponentially (95 % of the way in
  `World.ShipAccelerationSeconds` (4) / `World.ShipTurnAccelerationSeconds` (1.2), dying away in
  `World.ShipDecelerationSeconds` (3) / `World.ShipTurnDecelerationSeconds` (0.9) when nothing is ordered); the helm is
  hard over until the last degrees, eased there and centred once the predicted remaining swing covers the angle to go; the
  ship keeps her speed in a turn (BBO: 1,004 samples); the wind is part of the plan of every chord; the sails are let fly when the braking distance meets the distance to go and she glides
  in at 20 %. Chords last at most 0.4 s / 10 degrees of swing while turning or changing speed; straight legs at a steady
  speed are one chord. Each chord carries start heading, end heading (tangents), turn = the bow's mean swing rate over the
  chord with the sign of its side (0 on a straight chord; never above the ship's rate, or twice it at walking pace beside land in peace, `World.ShipHarbourTurn`) and its average speed, so the
  client's swing ends with the chord.
- The next chord goes out 0.1 s before the current one ends and starts when it ends, so neither client stops between
  chords; the server's dead reckoning (`Mover`) is the same chain, so arrival, sea exits, link reach, collision and
  combat use the drawn track. Every chord is checked against the sea mask (line of sight); a plan that leaves it is
  retried with less way on (1/2, 1/4, 1/10, 1/25 of the speed: smaller circles at the same rate of turn) and else sailed as
  the old straight legs. Up to 2026-12-28 it was retried with 2x and 4x the rate: ships spun near every coast.
- On the world map, all ships sail straight legs with immediate heading changes. The shared conversion from normal
  cruise to map units per second uses `World.WorldMapPlayerSpeedPercent` and `WorldMapSpeed`.

### Fishing net on the ship (`S/FishNet`, OpenVCO addition)

Not 0.70 behaviour. 0.70 sends `S/FishNet` = 0 for every ship: the ship inis' net sections are commented out (or, in
2011000.ini, include a file that does not exist) and GameProj.dll never reads the value, so neither the 0.70 nor the BBO 1.9 client draws a net (research in
audit-shots/fishing-net/). The emulator gives the property an OpenVCO meaning:

- `S/FishNet` = 1 (`ClientSession.FishingNetShown`) while the captain fishes at sea: set by a fishing attempt
  (`Search` / `Gather` on a `SKILL_HALIEUTICS` node, `ClientSession.TryGatherAt` → `ShowFishingNet`), sent in a 0x0d (ObjectProperties) to
  the own ship (object 1) and to every player in sight, and carried in the ship bag a newcomer receives.
- Back to 0 when the ship is ordered to move (a click or a native path), leaves the scene, sinks, or no attempt follows
  within `FishingNetIdleMilliseconds` (150 s, longer than the harvest autopilot's SP rest) - `ClientSession.FishingNet.cs`.
- NPC ships always send 0.
- The OpenVCO client (`ShipFishingNet`) hangs the round net `MODELS/fishnet.gm` over both sides into the water while the
  value is non-zero and fades it in and out; it does not use the 0.70 INCLUDEADJ net sections.

## 8. Object kinds the headless client distinguishes

Monsters and NPCs are both kind 3. Model ids tell them apart: creatures are 33xxxxx (3300/3320/3322/3323 families in
data/game/monsters.json), people are 3201xxx; player roles 3001xxx (`Entity.IsMonsterModel`). This is a heuristic.

## 9. Client -> server text commands

Most game actions are words sent as text, either in 0x0b (chat unless the first word is a command the server knows) or
in 0x10 (always a command; the beta sends its UI commands this way). `OpenVCO.Protocol.TextCommands` builds the common
ones; `GameClient.Command(text)` sends any via 0x10.

Sources: `vco-server-emulator/src/VoyageCentury.Core/Commands/CommandRouter.cs` (ClientCommands set and registration order), `Commands/Commands/*.cs`, `Sessions/Handlers/WorldHandlers.cs` (TextCommandHandler), `VoyageCentury.Server/Program.cs`; C++ `vco-game-server/data/contracts/commands.json` and `src/game/*.cpp`, `src/social/*.cpp`.

### Transport

- **0x0b TextCommand**: cstring at offset 2. **0x10 HashedCommand**: cstring at 0x1e, target object u32 at 0x16 (stored as `ExchangeTargetId` / `exchange_target`; used by `Exchange`, `UseTo`, `/as`).
- Text is split on spaces into `words[]`. `words[0]` is the command.
- Text starting with `/`: slash command (both messages, both servers). Text starting with `#`: native movement path (C# logs and ignores it; C++ decodes it and moves).
- **C# routing**: 0x10 always dispatches as a command (`alwaysCommand: true`). 0x0b dispatches only if `words[0]` is in `CommandRouter.ClientCommands`; otherwise the whole text is local "say" chat. A command whose handler returns false is logged as missing.
- **C++ routing**: 0x0b dispatches only if `words[0]` is in `commands.json`; otherwise it is chat plus a gap report. 0x10 always dispatches.

Legend. C#: **impl** = registered handler; **stub** = handler only sends a "not available" system message; **listed-not-impl** = in ClientCommands but no handler (0x0b text is swallowed and logged as missing); **absent** = neither. **[0x10-only]** = handled in C# but not in ClientCommands, so the same text over 0x0b becomes chat. C++: **handled**; **listed, unhandled** = in commands.json, but `command()` falls through to a gap report; **absent**.

### Movement / motion

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `3DWALK` | — | Switch to walk pace | impl (`SetWalking(true)`) **[0x10-only]** | handled (sets `IsRun 0`, re-paths) |
| `3DRUN` | — | Switch to run pace | impl (`SetWalking(false)`) **[0x10-only]** | handled (sets `IsRun 1`, re-paths) |
| `3DST` | `<x> <z>` (floats) | Stop moving at position | impl (`StopAt(x,z)`) **[0x10-only]** | handled (needs 2 args, values ignored; `tick_travel`+`stop`) |
| `3DCS` | (any) | **[RE]** Sent by DSceneMan when the object named by the last `3DCO` leaves the scene ("combat target gone") | impl (`StopAutoAttack`) **[0x10-only]** | handled (no-op) |
| `Stop` / `StopMove` | — | Cancel interaction and stop | absent | handled (not in commands.json, so 0x10-only) |
| `AdjShipSpeed` | `<fraction>` (float) | Set sail/ship speed fraction | impl | handled |
| `Helm` | `-1`, `0` or `1` | Ours, not in 0.70: the held helm (arrow keys at sea), port / amidships / starboard; repeated while the key is down | impl | handled |
| `AutoDrive` | `[1\|0]` | 1 sets sail: the ship goes on along her bow until 0 casts anchor or land lies ahead (`AutoDrive` property) | impl **[0x10-only]** | handled |
| `GoHome` | — | Return to start scene (unless scene locked) | impl **[0x10-only]** | handled |
| `DoAction` | `<actionName>` | Play emote/action by name (window/Action.ini names: `wave_1`, `salute`, ...) | impl: name -> ActGroup.ini [0] animation (`wave_1` -> `wave0_1`) -> code -> [prior] index, broadcast as 0x11 | handled |
| `DoAction smoke` | - | OpenVCO's own emote: takes out a pipe, or puts it away. No 0x11: the state is the property `Smoking` (U8, last in the table; 0 no, 1 bent, 2 straight pipe, 3 chibouk, 4 kiseru, 5 carved), sent to the player and all around and part of what a late arrival gets. Ends with any move, action, blow, NPC dialogue, stall or scene change, not with chat; refused at sea, in a fight or dead | sent only by our client; older clients and the 0.70 client ignore the property |
| `AskSit` | — | Toggle sit/stand (land only) | absent | handled |
| `SetVisitedSea` | — | Mark ocean as visited | absent | handled |
| `LeaveGroup` | — | Leave battle/coast via the "leave" button; 0.70: dlgExitOffing "Go to the Open Sea" (btnHighSea) [RE] | impl: in an offshore scene (from anywhere: the HUD Leave button, or the dlgExitOffing window) takes the exit to the high seas (`ClientSession.TakeShortWay`; refused with the reason while attacked within 30 s, in a boarding fight or in prison); elsewhere stub (`CanLeaveGroup 0`, "nothing to leave") | handled (leave prologue battle / coast) |
| `GoPort` | — | 0.70 dlgExitOffing "Go to the Dock" (btnDock) [RE] | impl: in an offshore scene, with the ship inside one of its exits, takes the exit to the port's dock | absent |
| `Search` | — | Search/gather resources at spot | impl (stub: emote + "find nothing") **[0x10-only]** | handled (`search_resources`); also `/gather`, `/recolectar` |
| `#<path>` | binary waypoint list after `#` | Native path movement (not a word command) | followed, validated against the land mask | handled (`read_native_movement` → `move_to`) |

### Chat channels (c1..c9)

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `c1` | `<text...>` | Team chat | impl (`TeamDirectory.Chat`) **[0x10-only]** | handled (social service) |
| `c2` | `<text...>` | City chat | impl **[0x10-only]** | handled (social service) |
| `c4` | `<text...>` | World/public chat | impl **[0x10-only]** | handled (social service) |
| `c5` | `<name> <text...>` | Whisper (private) | impl **[0x10-only]** | handled (social service) |
| `c6` | `<text...>` | Guild chat | impl (`GuildDirectory.Chat`) **[0x10-only]** | handled (guild service) |
| `c7` | `<text...>` | Guild notice | impl **[0x10-only]** | handled (guild service) |
| `c8` | `<text...>` | Department chat | impl **[0x10-only]** | handled (guild service) |
| `c9` | `<text...>` | Department notice | impl **[0x10-only]** | handled (guild service) |
| `<free text>` | — | Local "say" (0x0b whose first word is not a known command) | impl (0x13 Chat echo to self and others) | handled (`chat(text,0)`, gap-reported) |

### Items / inventory / shop

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `Select` | `<view> <how> <index>` (how 0 = left click, 2 = right click) | Click a slot: trade/stall/warehouse ops, equip/use (right; gear is worn from the equipment, article and item tabs, rams/hooks are fitted to the ship), ammo pick, shop buy prompt (`BuyInfo`), pick to hand | impl | handled |
| `Sell` | `<shopView> <view> <index> <count>` | Sell to shop (shopView = Booth → sell to stall) | impl | handled |
| `Buy` | `<view> <index> <count>` | Buy from shop / shipyard / booth | impl | handled |
| `RemoveItem` | `<view> <index>` | Discard bag item | impl | handled |
| `MoveBagItem` | `<view> <from> <to> <article key>` | OpenVCO only: an article to another slot of its page (bag tabs 1..3, ship pages 6 / 7): empty slot = move, same plain article = one stack, another = the two change places. Refused while the slot is on the cursor, in a trade, on the stall or in the auction's sale slot; ignored when the slot holds another article by then | impl | - |
| `FitShipCell` | `<view> <index> <cell> <article key>` | OpenVCO only: an article dropped on a cell of the ship window (view 10). From a bag or ship page it is fitted as by a right-click; a thrower, net or mines go into the auxiliary cell (7-9) they were dropped on, also from another of the three (view 10): two full cells change places. In port only; ignored when the slot holds another article by then | impl | - |
| `TakeUp` | `<view> <index> <count>` | Pick item onto cursor; warehouse view = withdraw | impl | handled |
| `Unlay` | `<slot>` | Unequip slot | impl | handled |
| `Chuck` | — | Drop/clear cursor item | impl | handled |
| `HandTo` | `a\|i\|A\|I` | Place held item (a = equip; i/A/I unsupported) | impl (a: wear the held article) | handled |
| `UseTo` | `<view> <index>` (+target u32 from 0x10) | Use item on target object | listed-not-impl | handled (self bag items only) |
| `UseToBoxItem` | 4 args | Use item on another item | listed-not-impl | handled (stub msg) |
| `HandToShortcut` | `<slot>` | Put held item on shortcut bar | impl | handled |
| `AddShortcut` | `<slot> <kind> <name...>` | Set shortcut; another one on that cell goes to the first free cell | impl | handled |
| `MoveShortcut` | `<from> <to>` (cells) | Move a shortcut; one on the target cell changes places with it (OpenVCO addition: 0.70 sends Remove + Add, which overwrites) | impl | absent |
| `RemoveShortcut` | `<row>` | Remove n-th shortcut | impl | handled |
| `ShortcutPage` | `<page>` | Switch shortcut page | impl | handled |
| `Repair` | none, or `<toolView> <view> <index>` | No args: ship repair quote; 3 args: repair an article: first number 16 (Booth) = at the stall, the article's own view = the Repair function (a craftsman mends what he can make), else at the merchant | impl (`FleetCommands`) | handled (views 10/11 → ship repair, else equipment) |
| `Contraband` | ? | (inferred) contraband goods handling | listed-not-impl | absent |
| `SaveItem` | ? | (inferred) store item (warehouse) | listed-not-impl | absent |
| `SellCard` | ? | (inferred) sell point card | listed-not-impl | absent |
| `ItemPwdLogin` | ? | (inferred) unlock item/bag password | listed-not-impl | absent |
| `ItemPwdSet` | ? | (inferred) set item/bag password | listed-not-impl | absent |

#### Shortcut bar: land and sea layouts (`ClientSession.Hotbar`)

The 0.70 client has one Shortcut table (`Index` 0-47 = page * 12 + F-key, `Kind`, `Name`) and one `ShortcutPage`
property; it knows no land or sea bar [RE: UILogic_Main / wn_3dwnd C3DToolsBar strings]. The server keeps two layouts per
character (`Shortcuts`, `SeaShortcuts`) and two pages (`ShortcutPage`, `SeaShortcutPage`) and sends the one for where
the player is: on every scene change between land and any sea scene (offshore, High Seas, battle and salvage copies) it
clears and refills the Shortcut table and sets `ShortcutPage` to that bar's page. `AddShortcut`, `RemoveShortcut`,
`HandToShortcut` and `ShortcutPage` act on the bar shown. BBO does the same (local client screenshots: page 0 ashore with the
land attack on F1, page 2 at sea with the sea attack on F1).

- Defaults, once per character on an empty bar: land F1 attack (`IDName00006817`), F2 rest (`IDName00006824`); sea F1
  attack (`IDName00006825`), F10 Lay mine (`LayMine`, OpenVCO / BBO-derived: the client sends `SetupTorpedo`; sea bar
  only, dropped on the land bar it goes to the sea bar; offered once to older characters when mines are loaded), F11 Auto fire, F12 Pick
  Up. Kind 101 = a Command window function.
- A newly learned active stunt goes to the first free cell of its bar (by its 0.70 scenes: land, sea or both; work stunts by
  their side), the next page when one is full, never over another shortcut; passives never. Each goes once
  (`ShortcutsOffered`), so one the player removed stays off.
- Older saves (`HotbarVersion` 0) are split once at login: one-side entries (stunts by scenes, functions by fun.ini
  `.Sea` / `.All` / neither, emotes ashore) move to their bar, items and both-side functions are on both.

### Bank / money

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `DepositMoney` | `<amount>` | Deposit silver | impl | handled (needs bank NPC; sends `BankMoneyInfo`) |
| `EncashMoney` | `<amount>` | Withdraw silver | impl | handled (needs bank NPC) |
| `SendMoney` | `<name> <amount>` (or `<amount> <name>`) | Give silver to online player | impl | handled |

### Skills

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `Skill` | `<kind> <key>`; kind 1 learn, 2 promote, 3 learn special, 4 title, 5 demote, 6 erase special skills (a special skill, a skill or `ALL`), 7 take profession points back (`Sea`, `Land`, `Make` or `ALL`; OpenVCO addition) | Skill-tutor action | impl (`TutorCommand`) | handled (`tutor`) |
| `UseUniqueSkill` | `<row>` or `<stunt> <view> <index>` | Use special skill (optionally on item). The Command window's "Enable special Skills" grids send `<row>` (the UniqueSkill table row) [RE] | impl | handled |
| `NextAmmo` | `L\|R <ammoIndex>` | Pick ammunition per broadside | impl | handled |
| `FleetList` | - | Ask for the list of the own ships (`scFleetList`, mode `own`; OpenVCO addition) | impl | - |
| `SellShip` | `<serial> <index>` | Sell a docked ship at the Shipyard Boss, from the `scFleetList` of that serial (OpenVCO addition) | impl | - |
| `TakeShipGear` | `<serial> <index> <cell> <name>` | Bring a piece from a ship docked in this port to the ship in use, from the `scFleetList` of that serial; the cell as in view 10, thrower 7, net 8, mines 9 (OpenVCO addition) | impl | - |

### Social

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `AddFriend` | `<name> [1]` (1 = blacklist) | Add friend | impl | handled |
| `RemoveFriend` | `<name> [1]` | Remove friend | impl | handled |
| `AddBlacklist` | `<name>` | Add to blacklist | impl | handled |
| `RemoveBlacklist` | `<name>` | Remove from blacklist | impl | handled |
| `GetPlayerInfo` | `[<name>]` | Request profile → `UpdatePlayerInfo` | impl | handled (social service) |
| `SetTitle` | `<title...>` (one of the TitleList; nothing = no title) | Set displayed title | impl | handled |
| `Answer` | `Y\|N` | Answer a pending `Request` prompt | impl (nothing issues `Request`) **[0x10-only]** | listed, unhandled |

### Team

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `TeamInvite` | `<name>` | Invite to team | impl | handled |
| `TeamObj` | `<name>` | Invite (from object menu) | impl (same as TeamInvite) | handled |
| `KickOut` | `<name>` | Kick team member | impl | handled |
| `FallOut` | — | Leave team | impl **[0x10-only]** | handled |
| `ChangeTeamOceanMode` | `<mode>` | Leader sets team sailing mode | impl | handled |
| `Team` | `0\|1` | Accept/decline invite (QBox yes/no command `Team 1`/`Team 0`) | impl **[0x10-only]** | handled |

### Trade / exchange

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `Exchange` | `[<name>]` (none: 0x10 target object) | Request trade | impl **[0x10-only]** | handled |
| `Switch` | `Exchange` | Toggle accepting trade requests | impl **[0x10-only]** | handled |
| `SetExchange` | `<view> <index> [<amount>]` | Offer item | impl | handled |
| `ExchangeMoney` | `<amount>` | Offer silver | impl **[0x10-only]** | handled |
| `SureExchange` | — | Lock/ready | impl **[0x10-only]** | handled |
| `CancelSureExchange` | — | Unready | impl **[0x10-only]** | handled |
| `DoExchange` | — | Confirm trade | impl **[0x10-only]** | handled |
| `CancelExchange` | — | Cancel trade | impl **[0x10-only]** | handled |

### Stall

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `StartStall` | `[<repairPrice>] <title...>` | Open stall | impl | handled |
| `StopStall` | — | Close stall | impl **[0x10-only]** | handled |
| `StallSell` | `<view> <index> <amount> <price>` | List item for sale | impl | handled |
| `BoothPrice` | `<view> <index>` | OpenVCO client: the highest price a bot pays for this article at a booth; answered by the script `BoothPrice <view> <index> <price>` (0 = none known), shown in the price box | impl | handled |
| `StallBuy` | `<index> <amount> <price>` | Amount (at most 9999) and price of a buy order; money and bag space are checked when somebody sells | impl | handled |
| `CheckStallBuy` | `<index> <text...>` | Put an article (key or English name) on the purchase list, at its fair price; only articles of the bag that can change hands | impl | handled |
| `BoothFind` | `<text...>` | OpenVCO client: articles of that name in the player's language, for the purchase window; answered by the script `BoothArticles <count> (<key> <tok name> <photo>)...` (at most 12; -1 = the names are still being made, ask again) | impl | — |
| `CancelStallItem` | `<index>` | Remove stall row | impl | handled |

### Mail

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `RecvSM` | — | Fetch letters | impl | handled |
| `SaveSM` | `<id>` | Keep letter | impl | handled |
| `RemoveSM` | `<id>` | Delete letter | impl | handled |
| `SendSM` | `<view> <index> <recipient> <text...>` | Send letter | impl | handled |
| `SendItem` | `<view> <index> <amount> <recipient> <message...>` | Send parcel | impl | handled |
| `GetRecvItem` | `<slot> <destination>` | Take parcel to destination | impl | handled |

### Crafting

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `QMI` | `[<recipe>]` | Query recipe materials → `MIRes` | impl | handled |
| `MakingItem` | `<recipe>` | Craft item | impl | handled |
| `Workshop` | `[<recipe>]` | OpenVCO: the Workshop window. Without a recipe the list of all, with one what it needs from this character → script `Workshop` | `ClientSession.Workshop.cs` | - |

### Ship / fleet

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `BuySailor` | `<count>` | Hire sailors | impl | handled |
| `FireSailor` | `<count>` | Dismiss sailors | impl | handled |
| `RepairShip` | — | Repair hull | impl | handled |
| `RenameShip` | `<name...>` | Rename ship | impl | handled |
| `BuyShip` | `<index> <flagship 0\|1> [<name...>]` | Buy hull | impl | handled |
| `ChangeShip` | `<index>` | Switch active ship | impl | handled |
| `QueryRebuildShip` | `<x> <index>` (first arg ignored) | Preview rebuild → `RebuildShipEffect` | impl | handled |
| `RebuildShip` | `<x> <index>` | Rebuild ship | impl | handled |
| `RebuildStatuary` | `<n>` | Fit figurehead | impl (stub msg) | handled (stub msg) |
| `ShipDye` | `<key...>` | Dye hull | impl | handled |
| `SailDye` | `<key...>` | Dye sails | impl | handled |
| `SetupTorpedo` | — | Aim the mine cell's mine (0.70 word): answers `scShowBombArea <reach>` or a refusal | impl | — |
| `csPutDownBomb` | `<x> <z>` (invariant floats) | Lay the aimed mine at that point (BBO 203 word; reach strict, offshore, no land between) | impl | — |

### Guild (Cons*)

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `CreateCons` | `<name> <flag> <tenet...>` | Found guild | impl | handled (needs Guild NPC) |
| `JoinCons` | `<guild>` | Apply to guild | impl | handled |
| `ProcessConsApply` | `<name> 0\|1` | Reject/accept applicant | impl | handled |
| `ConsFireOut` | `<name>` | Expel member | impl | handled |
| `ConsQuit` | — | Leave guild | impl | handled |
| `ConsDismiss` | — | Disband guild | impl | handled |
| `CloseConsApply` | `0\|1` | Close/open applications | impl | handled |
| `SetConsTenet` | `<text...>` | Set tenet | impl | handled |
| `SetConsDuty` | `<name> <duty>` | Set member rank | impl | handled |
| `TransferConsProffer` | `<name> <amount>` | Transfer contribution | impl | handled |
| `ApplyConsDept` | `<dept> <explanation...>` | Apply to create department | impl | handled |
| `CreateConsDept` | `<dept> <applicant> 0\|1` | Decide department request | impl | handled |
| `SetConsDept` | `<name> [<dept>]` | Assign/clear member department | impl | handled |
| `CloseConsDept` | `<dept>` | Close department | impl | handled |
| `ConsRelationCmd` | `<cmd> <guild>` | Diplomacy (ally/enemy...) | impl | handled |
| `ChangeConsWarState` | (any) | Guild war state | impl (stub msg) | handled (stub msg) |
| `BeforeConsBid` | (any) | Guild bid | impl (stub msg) | handled (stub msg) |
| `ReferConsTaskItem` | (any) | Guild task item | impl (stub msg) | handled (stub msg) |
| `WarCitySetting` | ? | (inferred) city-war settings | listed-not-impl | absent |
| `StatueSetMessage` | ? | (inferred) statue inscription | listed-not-impl | absent |
| `QuerySTObj` | ? | (inferred) query statue object | listed-not-impl | absent |

### Pets

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `ChangePetName` | `<name>` | Rename pet | impl | handled |
| `PetCmd` | `<order>` (`Pet_Attack`, `Pet_Follow`, ...) | Command pet | impl | handled |
| `PetSkill` | `<key> [player]` | Use a learned pet skill (Sense takes a player name) | impl (docs/pets.md) | handled (stub msg) |
| `PetCmd Pet_Feed` / `Pet_Defend` / `Pet_Stop` / `Pet_Info` / `Pet_Dismiss` | — | server words: feed from the bag, defend mode, stay, window data, recall | impl **[0x10-only]** | absent |
| `UseTo` | `<view> <index>` + 0x10 target | use an item on an object: capture food on a tamable animal, food/medicine on the own pet | impl | absent |
| `UseToBoxItem` | `<view> <index> <view> <index>` | use an item on an item (a kit on a whistle) | impl | absent |
| `csForgetPetSkill` | `<key>` | forget a pet skill | impl | absent |
| `PetUnequip` / `PetBagPut` / `PetBagTake` | `<cell>` / `<bag slot>` / `<pet slot>` | pet gear and pet bag (server words) | impl | absent |
| `PetRecover` | `<feed> <health> <hp>` | dlgPetRecover thresholds (server word) | impl | absent |
| `PetWindow` | — | open dlgPet and send the roster even when empty | impl | absent |
| `PetRoster` | `list [id/land/sea]`, `add <bag slot> [key]` or `<action> <id> [arguments]` | OpenVCO roster. Actions include call, take, rename, recover, use, order, skill, forget, off, put and get. | impl | absent |

### Pack animals (OpenVCO only)

Rules and design: [design/packanimal.md](design/packanimal.md). Code: `ClientSession.PackTrain.cs`. The article's key goes with every
request, so one that comes too late moves nothing.

| Command | Meaning |
|---|---|
| `PackTrain stable` | asks for the Stable Keeper's list again (near one only, as the next line) |
| `PackTrain buy/choose/sell <animal>` | `donkey`, `mule` or `horse` |
| `PackTrain call` | it walks with you, or waits out of sight |
| `PackTrain name <text>`, `PackTrain finds <0/1>` | its name; whether finds go on it when the bag is full |
| `PackTrain wear <view> <slot>`, `PackTrain unwear <place>` | packs: place 1 saddle, 2 side packs, 3 top roll |
| `PackTrain put <view> <slot> <amount> <key>` | from the bag onto the animal |
| `PackTrain take <slot> <amount> <key>`, `throw <slot> <amount> <key>`, `move <from> <to> <key>` | its goods |

The goods are item view 31, the packs it wears are view 32. The server's lines have fields split on 0x08:

| Line | Fields |
|---|---|
| `scPackTrain` | animal (empty: none), name, out, finds, lent, slots, load, most load, owned animals with commas |
| `scPackStable` | best skill level, then for each animal `key,price,skill,slots,load,best grade,owned,active,sale price` |
| `scPackShow`; object = its owner | animal, name, saddle, side packs, top roll (article keys), and at a stop of an expedition where it stands ("x,y,z,degrees", height is y; empty = it walks behind its owner). To everybody who sees the owner |
| `scPackHide`; object = its owner | sent away, or its owner went to sea or indoors |

The client draws the animal on its owner's trail. There is no message for its movement.

### PvP and exploration (server-defined words; the beta's own UI words for these are not established)

See [pvp.md](pvp.md) for the rules.

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `PKSwitch` | `[0\|1]` (none: toggle) | PK switch (property `PKEnable`, the client's PK state icon) | impl **[0x10-only]** | absent |
| `Duel` | `<name>` | Challenge a player: he gets `ShowQBox <text>\bDuelAnswer 1\bDuelAnswer 0` | impl **[0x10-only]** | absent |
| `DuelAnswer` | `0\|1` | Accept/decline the open challenge | impl **[0x10-only]** | absent |
| `PayAnswer` | `0\|1 <number>` | No/yes to a price (`ShowQBox <text>\bPayAnswer 1 <number>\bPayAnswer 0 <number>`): Goree's door, Honor Arena, colony siege, founding a fleet, a task that takes 100,000 silver or more at the hand-in, an auction purchase of 100,000 or more in all. Only the newest number counts, and only once [server] | impl | absent |
| `OfferReward` | `<name> <silver>` | Put a reward on a player's head (paid to his killer) | impl **[0x10-only]** | absent |
| `PvpStatus` | — | PK switch, notoriety, kills, deaths, reward, prison term, PK allowed here | impl **[0x10-only]** | absent |
| `Explore` / `explore` | `[sailors]` | Send sailors to explore around the ship (discovery spots) | impl **[0x10-only]** | absent |
| `Authenticate` | — | Authenticate the discovery logbooks in the bag at a nearby identifier | impl **[0x10-only]** | absent |
| click on a player (0x08) | option byte at 0x1e | Attack when the PK switch is on, the option byte is non-zero (Ctrl+click, assumed) or in a duel; stall owners open their booth first | impl | absent |
| `UseUniqueSkill` US_BUMP / US_HOOK | row | Ram / grapple the current sea target (needs a fitted ram / grappling hook) | impl | absent |

### Quests / tutorial

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `SeeRw_ListNum` | `[<id>]` | Watch quest (sets property) | impl | handled |
| `SeeMemoryNum` | `[<id>]` | Watch memo entry | impl | handled |
| `SeeRw_List` | `<a> <b>` | Quest list view | impl (accepted, no-op) | listed, unhandled |
| `SeeMemory` | `<a> <b>` | Memo view | impl (accepted, no-op) | listed, unhandled |
| `NoviceToNext` | `[All]` | Advance tutorial | impl (stub msg) | handled |
| `ShowRewardInfo` | — | Tutorial reward info | impl (stub msg) | handled |

### Session / misc

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `AskLogout` | — | Start logout countdown (`LogoutTimer`, then `LogoutOK`) | impl **[0x10-only]** | handled (5 s) |
| `CancelLogout` | — | Cancel logout (`LogoutCancel`) | impl **[0x10-only]** | handled |
| `ERROR` | ? | (inferred) client error report | listed-not-impl | absent |
| `display` | ? | (inferred) display setting | listed-not-impl | absent |
| `nt` | ? | unknown | listed-not-impl | absent |
| `rm` | ? | unknown | listed-not-impl | absent |
| `State` | ? | unknown | listed-not-impl | absent |

### GM / slash commands (start with `/`, bypass the known-word check)

| Command | Arguments | Meaning | C# emulator | C++ ref |
|---|---|---|---|---|
| `/go` | `<sceneId>` | Travel to scene, land | impl | handled (admin) |
| `/pk`, `/duel`, `/bounty`, `/pvp`, `/explore`, `/authenticate` | as the words above | PvP and exploration aliases | impl | absent |
| `/notoriety <n>`, `/release`, `/give <item> [n]` | | GM: set notoriety, pardon a prisoner, put an article in the bag | impl | absent |
| `/ship` | `<sceneId>` | Travel to scene at sea | impl | handled (admin) |
| `/sail`, `/land` | — | Sail off / leave port | impl | handled |
| `/tp` | `<x> <z>` | Teleport in scene | impl | handled (admin) |
| `/where` | — | Print scene + position | impl | handled |
| `/who` | — | List online players | impl | absent |
| `/talk` | `<npcId>` | Open NPC dialogue | impl | handled (`interact`) |
| `/opt` | `<option> [<target>]` | Choose dialogue option | impl | handled |
| `/cmd` | `<command...>` | Run a word command, bypassing the 0x0b known-word check | impl | handled (strips repeated `/cmd`) |
| `/as` | `<player> <command...>` | Run command as another player (falls back to chat) | impl | absent |
| `/bring` | `<player>` | Teleport player to you (same scene) | impl | absent |
| `/script` | `<text...>` (`\n` → newline) | Send raw 0x1b script to self | impl | handled (admin) |
| `/prop` | `<name> <value...>` | Set a property | impl | absent |
| `/heal` | — | Full HP | impl | handled (admin) |
| `/weather` | `<type\|off> [<wind>] [<hour>]` | Override this session's WeatherType / WindLevel / Hour in 0x0c SceneState (kept until `off`). With a word instead (`rain`, `auto`, ...) the city's weather, docs/city-weather.md | impl | absent |
| `/exp` | `<skill> <amount>` | Grant skill XP | impl | handled (admin) |
| `/rep` | `<amount>` | Grant reputation | impl | handled (admin) |
| `/money` | `<amount>` | Set silver | impl | handled (admin) |
| `/points` | `<amount>` | Set game points | impl | handled (admin) |
| `/tutorial` | — | Show tutorial | absent | handled |
| `/gather`, `/recolectar` | — | Search resources | absent | handled |
| `/loot` | — | Claim loot | absent | handled |
| (other `/x`) | — | — | prints help line | gap report |

C#: every slash command except the player ones (`/where /who /pk /duel /bounty /pvp /guildwar /siege /sieges /explore /authenticate /sail /land /bribe /amity /charmodel /cmd`) needs GM rights (`Admin` in config/emulator.json, CommandRouter, docs/gm-commands.md). C++ restricts `/go /ship /tp /money /points /rep /exp /heal /script` to administrators or DevelopmentMode (`src/game/command_permissions.cpp`).

### Reachability and consistency findings

1. **C# commands reachable only via 0x10 or `/cmd`** (handled, but missing from `ClientCommands`, so 0x0b treats them as chat): `3DCS`, `3DRUN`, `3DST`, `3DWALK`, `Answer`, `AskLogout`, `AutoDrive`, `CancelExchange`, `CancelLogout`, `CancelSureExchange`, `DoExchange`, `Exchange`, `ExchangeMoney`, `FallOut`, `GoHome`, `LeaveGroup`, `Search`, `StopStall`, `SureExchange`, `Switch`, `Team`, `c1`, `c2`, `c4`, `c5`, `c6`, `c7`, `c8`, `c9`. All of these are in C++ `commands.json`. If the beta client sends any of them over 0x0b (e.g. channel chat `c1..c9`, `3DWALK`/`3DRUN`/`3DST`, `AskLogout`, the `Team 1`/`Team 0` QBox reply, trade buttons), the emulator echoes them as local say.
2. **In `ClientCommands` but with no C# handler**: `Contraband`, `display`, `ERROR`, `ItemPwdLogin`, `ItemPwdSet`, `nt`, `QuerySTObj`, `rm`, `SaveItem`, `SellCard`, `State`, `StatueSetMessage`, `UseTo`, `UseToBoxItem`, `WarCitySetting`. None of these except `UseTo`/`UseToBoxItem` is in C++ `commands.json`.
3. **In C++ `commands.json` but absent from C#**: `AskSit`, `Chuck`, `HandTo`, `SetVisitedSea` (plus `UseTo`/`UseToBoxItem`, which C# lists but does not handle). C++ also handles `Stop`/`StopMove`, which are not in commands.json (0x10-only there).
4. **C++ lists but does not handle**: `Answer`, `SeeRw_List`, `SeeMemory`. No `c3` channel exists anywhere.
5. **Shadowed/dead C# code**: `Add()` lets the last registration win. `FleetCommands` (registered last) overrides `ShipServiceCommands` for `BuyShip`, `ChangeShip`, `QueryRebuildShip`, `RebuildShip`, `ShipDye`, `SailDye`, `Repair` (the stub branches in `ShipyardCommands.cs` for these never run). `GroupCommands` ("Teams and guilds are not available") is fully overridden by `TeamCommands`/`GuildCommands`. `ChannelChatCommand` is overridden by `TeamChatCommand` (c1), `ChatChannelCommand` (c2, c4, c5) and `GuildChatCommand` (c6–c9). `SocialCommands`, `GetPlayerInfoCommand` and `ShipCommands` in `PlayerCommands.cs` are never registered.
6. C# `Answer Y|N` pairs with `ClientSession.Ask()` → `Request` script, but nothing calls `Ask()`, so `Answer` always returns false (logged as missing).


## 10. Server -> client script verbs (message 0x1b)

Layout: `u16 0x1b, u32 object, u32 secondObject, cstring text`. Builders: C# `ChatPackets.Script(objectId, text, secondObjectId)` (`VoyageCentury.Core/Protocol/Packets/ChatPackets.cs`, mirrored in `OpenVCO.Protocol/ServerPackets.cs`), which `UiPackets.Custom(text, objectId)` wraps; C++ `protocol::script(text, object, second)` (`src/protocol/packets.cpp`). Unless noted, object = 0 and second = 0.

Text encoding (`UiPackets` / `OpenVCO.Protocol/ScriptText.cs`; C++ `src/protocol/ui_text.cpp`):
- `<tok>` = a token. Spaces and tabs become 0x03, and an empty value becomes `-`.
- `<line>` = free text with CR removed and LF/0x08 turned into spaces.
- `<cmd>` = a client command line, with `%` removed.
- `\b` = the 0x08 field separator.
- `3DA` is a multi-line block of `key value` lines.

Paths: C# files are under `vco-server-emulator/src/VoyageCentury.Core/` (`Sessions/`, `Protocol/Packets/`, `Commands/`). C++ files are under `vco-game-server/src/`. "defined only" means the builder exists but no code path emits it; it can still be sent with `/script`.

### UI prompts / dialogs

| Verb | Argument layout | Meaning | Emitted by |
|---|---|---|---|
| `MBox` | `MBox <line>` | OK message box | C#: `UiPackets.MessageBox`/`ChatPackets.MessageBox` defined only. C++: none |
| `Arrested` | `Arrested <line>` | the arrest window with one button, To the prison (sends `GoHome Dead`) | OpenVCO only: `ClientSession.LieArrested` |
| `QBox` | `QBox <tok text> <cmd yes...>` | Yes/No box; Yes sends `<cmd>` | C#: `UiPackets.QuestionBox` defined only. C++: none |
| `ShowQBox` | `ShowQBox <line>\b<cmd yes>\b<cmd no>` | Yes/No box with both reply commands (team invite: `Team 1` / `Team 0`) | C#: `Sessions/TeamDirectory.cs` (default path). C++: `protocol/social_packets.cpp` ← `social/team_invitations.cpp` |
| `IBox` | `IBox <tok cmd> <tok title> <tok info>` | Text input box; client replies `<cmd> <typed>` | C#: `UiPackets.InputBox` defined only. C++: none |
| `NIBox` | `NIBox <n1> <n2> <tok A> <tok B> <tok C> <cmd...>` | Number input box | C#: `UiPackets.NumberInputBox` defined only. C++: none |
| `Request` | `Request <tok text>` | Request prompt, answered by `Answer Y\|N` | C#: `UiPackets.Request` ← `ClientSession.Team.cs` `Ask()` (never called). C++: none |
| `ShowRequest` | `ShowRequest <tok text> <tok kind>`; object = requester | Request icon (kind `Team`; reply `<kind> 1\|0`) | C#: `Sessions/TeamDirectory.cs` (only if `UseRequestIcon` and same scene). C++: `social/team_invitations.cpp` (`UseRequestIcon`, default false) |
| `ShowRequestEx` | `ShowRequestEx <flags> <tok motive> <tok text> <tok name> <tok extra>` | Extended request prompt | C#: `UiPackets.ShowRequestEx` defined only. C++: none |
| `TopText` | `TopText <number> <tok first> <tok second>`; object = target | Overhead text on an object | C#: `UiPackets.TopText` defined only. C++: none |
| `PlaySound` | `PlaySound <tok name>` | Play sound | C#: `UiPackets.PlaySound`/`ChatPackets.PlaySound` defined only. C++: none |
| `Found` | `Found <finding_category> <section>` | Discovery: SE3010, HUD notice icon, card dlgFinding (`Found MapCityID ...` only plays the sound) | C#: `UiPackets.Found` (ClientSession.Discovery). Client: FindingNoticePanel |
| `CloseMenu` | `CloseMenu` | Close NPC menu/window | C#: `ClientSession.CloseMenu` (another NPC talked to, Goodbye, and before every 0x04 LeaveScene, with the shop/warehouse/shipyard views deleted). C++: `game/bank.cpp`, `game/dialogue.cpp`, `game/skill_tutor.cpp` |
| `freeze` | `freeze <a> <b> <time>` | Freeze (meaning of a/b not established) | C#: `UiPackets.Freeze` defined only. C++: none |
| `_freeze` | `_freeze <a> <b>` | Unfreeze | C#: `UiPackets.Unfreeze` defined only. C++: none |
| `CanLeaveGroup` | `CanLeaveGroup <state>` (-1 disabled, 0 hidden, 1 scene, 2 collecting field) | Show/hide the "leave" button (0.70 control Other_00000546, draws 547/548, greyed 549) | C#: `ClientSession.OffshoreDock` (offshore scenes: 1, -1 while leaving is refused, 0 elsewhere; once per change and again in each scene), `Commands/Commands/SessionCommands.cs` (LeaveGroup → 0). Client: HudScreen btnLeaveGroup. C++: `game/travel.cpp` `refresh_exit` (0/1) |
| `ShowShortWay` / `HideShortWay` | no arguments | 0.70: open / close dlgExitOffing ("Please choose": Go to the Dock → `GoPort`, Go to the Open Sea → `LeaveGroup`) [RE UILogic_Main dlgExitOffing.cpp] | C#: `ClientSession.SeaExits` (sent while a player's ship is inside an exit of an offshore scene; when the 0.70 server sent it is not recorded [estimate]). Client: ExitOffingPanel |

### Session / social

| Verb | Argument layout | Meaning | Emitted by |
|---|---|---|---|
| `LogoutTimer` | `LogoutTimer <seconds>` | Start logout countdown | C#: `Sessions/ClientSession.Team.cs`. C++: `game/commands.cpp` (`LogoutTimer 5`) |
| `LogoutOK` | `LogoutOK` | Logout complete | C#: `ClientSession.Team.cs`. C++: `game/inventory.cpp` |
| `LogoutCancel` | `LogoutCancel` | Logout cancelled | C#: `ClientSession.Team.cs`. C++: `game/commands.cpp` |
| `UpdatePlayerInfo` | `UpdatePlayerInfo <tok name> <photo> <tok rank> <tok totalSkill> <tok nationality> [<tok profession> <workLevel> <achievements>]` | Profile reply to `GetPlayerInfo` (unknown player: `0 - - -`) | C#: `ClientSession.Team.cs`. C++: `protocol/social_packets.cpp` ← `social/chat.cpp` |
| `c` | `c <channel> <tok sender> <tok title> <line text>` | Channel chat line. Channels: 1 team, 2 city, 4 public, 5 private, 6 guild, 7 guild notice, 8 dept, 9 dept notice, 10 blessing | C#: `UiPackets.ChannelChat` ← `ClientSession.Team.cs` (`SendChannelChat`, used by `TeamDirectory.cs`, `GuildDirectory.cs`). C++: `protocol/social_packets.cpp` ← `social/chat.cpp`, `social/guild_options.cpp` |
| `c 0` | `c 0 <tok receiver> <line text>` | Whisper echo to the sender | C#: `UiPackets.WhisperEcho` ← `ClientSession.Team.cs`. C++: `social/chat.cpp` |

### Combat / effects

| Verb | Argument layout | Meaning | Emitted by |
|---|---|---|---|
| `3DA` | `3DA\n` then lines: `info <text>`, `colo <rrggbb>`, optional `weff <effect>` (`wound`, `cannon`), `x/y/z <f2>`; cannon adds `type <1-7>`, `ammonum <balls>`, `chance <0-1 f3>`; object = target | Floating text (damage, Miss, +heal) and hit effect / cannon volley impact | C#: `ChatPackets.FloatingText` ← `ClientSession.Combat.cs`, `ClientSession.Inventory.cs`; `SeaPackets.Volley` ← `ClientSession.SeaCombat.cs`. C++: `protocol/packets.cpp` ← `game/land_combat.cpp`; `protocol/sea_packets.cpp` ← `game/naval_combat.cpp`, `game/sea_damage.cpp` |
| `3Dfd` | `3Dfd <side> <shellType> <balls> <x f2> 0.00 <z f2> <scatter> <ballSpeed> <seed>`; object = firing ship, second = target | Broadside fire animation | C#: `SeaPackets.Broadside` ← `ClientSession.SeaCombat.cs`. C++: `protocol/sea_packets.cpp` ← `game/naval_combat.cpp` |
| `scShowBombArea` | `scShowBombArea <reach f>` | Mine aiming mode (BBO 203 verb): mine cursor + green placement disc within reach; the click sends `csPutDownBomb x z` | C#: `ClientSession.BeginMineAim` ← `SetupTorpedo`, mine cell right-click, bag mine. Unity: World/Sea/MineAim.cs |
| `CannonReload` | `CannonReload L\|R <ms>` | Broadside reload timer | C#: `SeaPackets.CannonReload` ← `ClientSession.SeaCombat.cs`. C++: `game/naval_combat.cpp` |
| `UniqueSkillReload` | `UniqueSkillReload <key> <ms>` | Special-skill cooldown | C#: `ClientSession.Skills.cs`. C++: `game/unique_skills.cpp` |
| `ToolCooling` | `ToolCooling <coolingKind> <ms>` | Item cooldown | C#: `ClientSession.Rules.cs`. C++: `game/inventory.cpp` |

### Sea events (`SeaEvent`, OpenVCO addition)

`SeaEvent <kind> <arg>...`, every argument a `<tok>` (numbers invariant, floats with one decimal, booleans 0/1); object = the
NPC ship concerned (0 = none). Sent with `SeaPackets.SeaEvent` ← `ClientSession.SeaEvent` next to the English line it
mirrors (docs/sea-combat.md), so a client need not parse text; switched off with `SeaCombat.Events: false`. Not a beta verb:
the beta is assumed to drop script verbs it does not know (not verified by RE). C++: none.

| Kind | Arguments | Object | Line it mirrors / when |
|---|---|---|---|
| `Ambush` | `<rank> <ships> <bribe> <navy 0\|1> <tok group>` | 0 | "Pirates! ... bears down on you" (bribe box follows; bribe 0 = no box, the fight starts) |
| `Quarry` | `<rank> <tok ship>` | 0 | "A sail for your task: ..."; rank = her strength, which may be below the rank in her name (a box follows: `PirateAnswer 0` gives chase, `PirateAnswer 1` lets her go) |
| `Threatened` | `<rank> <ships> <tok group>` | 0 | "... sights your colours and turns away" |
| `Bribed` | `<silver>` | 0 | bribe paid |
| `Fight` | `<rank> <ships>` | 0 | bribe refused or unaffordable, no answer in time, battle joined before the answer |
| `BribeClosed` | `<reason>` (Paid, Fight, Fled, SceneChange, Quarry) | 0 | the demand ended without the bribe box's own buttons; an `MBox` with the outcome follows (it replaces the question in the 0.70 dlgMessageBox, live) |
| `BattleMoved` | `<scene> <tok port>` | 0 | "The battle moves to the waters off X" |
| `Engaged` | `<scene> <tok port> <level> <tok name>` | battle copy | a world-map ship engages |
| `Aggro` | `<level> <rank> <tok name>` | ship | "turns toward you and runs out her guns" |
| `Rammed` | `<hull> <sailors>` | ship | an NPC ram |
| `Boarded` | `<sailorsLost> <boardersLost>` | ship | an NPC boarding round set |
| `Flees` | `<hullPercent>` | ship | "turns tail and runs" |
| `Escaped` | – | ship | "The X escapes" (it ran) |
| `Outran` | – | ship | "You have outrun the X" (the captain ran) |
| `Left` | – | ship | an untouched encounter ship sails off |
| `Sank` | `<silver> <rank> <level>` | ship | "You sank the X ..." |
| `Lost` | `<boarded 0\|1> <tok by>` | ship or 0 | own ship sunk (1: a lost boarding, which is a sinking too) |
| `Respawn` | `<scene>` | 0 | back in the last port |
| `InstanceEnter` | `<tok key> <minLevel> <team> <tok name>` | 0 | "You enter X: pirate waters ..." |
| `InstanceRefused` | `<tok key> <minLevel> <level> <tok name>` | 0 | turned back at an instance edge |
| `Crew` | `<healthy> <wounded> <max>` | 0 | wounded sailors recovered |
| `Protect` | `<secondsLeft>` | 0 | Protecting Flag hoisted (or 0: lowered) |
| `Arc` | `<fireAngle> <range> <slack>` | 0 | entering a sea scene, guns re-cast: whole arc (degrees, centred on the beam), range, server slack |
| `MineLaid` | `<mineId> <x> <z> <ring radius: trigger (contact) or blast> <fuseSeconds 0=contact> <tok series> <byNpc 0\|1> <blastRadius>` | 0 | a mine is laid or (half-submerge) comes into view (docs/sea-combat.md 6d) |
| `MineBlast` | `<mineId> <x> <z> <radius>` | 0 | a mine goes off |
| `MineGone` | `<mineId>` | 0 | a contact mine sank unused |
| `Accident` | `<tok buff> <stacks> <seconds>` | ship (self = own ship) | special ammunition accident: BF2051 Chaos, BF2052 Ignite, BF2053 Leak, BF2054 Damage Square Sail, BF2055 Damage Rudder, BF2056 Smoke; also `Fire` / `SmokeCloud` from throwers |
| `Splash` | `<x> <z> <radius>` | target ship | Splash Attack: a volley's blast hits the ships around |
| `Thrower` | `<tok Fire\|Smoke> <fromX> <fromZ> <seconds> <throwerId>` | target ship | a fire / smoke thrower is used (thrower = the ship that throws) |

### Market prices (`MarketPrices`, `MarketItems`, `MarketQuote`, OpenVCO addition)

The OpenVCO Market Prices window and the market price line of item tips (docs/market-prices.md). The client asks with 0x10
text words, the server answers with 0x1b scripts (object 0); `<tok>` = spaces as 0x03, empty as `-`. Not 0.70 words: a 0.70
client never sends them. C#: `MarketCommands` (words), `MarketLedger.Script` (chart text). C++: none.

| Client word (0x10) | Reply script | Content |
|---|---|---|
| `MarketPrices Item <key> <1\|7\|30>` | `MarketPrices <key> <tok name> <days> <pointSeconds> <now>` then lines (LF) | `m <price> <bestAsk> <bestBid> <npcSell> <npcBuyBack> <cap> <supply> <demand> <provision 0\|1> <trades24>` (0 = none; cap 0 = no cap); one `p <start> <trades> <amount> <avg> <low> <high> <ask> <bid>` per chart point (24 hourly / 28 six-hour / 30 daily points, oldest first; ask / bid = mean of the samples taken in the point, 0 = none); `o <S\|B> <unit> <amount> <tok who> <tok place> <bot 0\|1>` per open offer (S = sells, B = buys); `t <at> <unit> <amount> <tok kind> <tok place> <botSeller> <botBuyer> <paid> <tok quality>` per recent trade (latest last; a crafted-bonus or worn copy has `unit` normalised to a plain copy, `paid` what it sold for and its quality words, else paid 0 and `-`); `Q <ratio> <samples>` the article's learned bonus-premium ratio; one `q <tok quality> <markup> <total>` per row of the quality premium table (+1 / +2 / +3 / +5 on the bonus stat, worn to half; none for articles without). Times are the server's market clock (unix seconds; population runs may run it ahead), so the client shows them relative to `<now>` |
| `MarketPrices Search <text>` | `MarketItems <n> (<key> <tok name>)...` | up to 12 articles whose name contains the text: name prefix first, then traded / offered ones, then shorter names; logbooks and task articles left out |
| `MarketPrices Quote <key>...` (at most 24) | `MarketQuote (<key> <price> <trades24> <seen 0\|1> <markup> <tok quality>)...` | the tooltip line: market price, sales in 24 h, whether the market has seen the article (chart history or lots on offer); neither and no sale in 24 h = "(no recent trades)". A key is an article, or one copy as its tip shows it, `<item>~<AddAT>.<AddDF>.<DFG>.<DFGMax>` (-1 = not shown): the server reads the crafted bonus (shown stat over the catalogue's) and the wear from it and answers the copy's markup (negative when worn) and quality words; a plain copy has markup 0 and `-` |

### Conversation pages (`NpcPage`, OpenVCO addition)

OpenVCO's conversation window. The client says once per session, with a 0x0b text command, which window it shows:
`Talk window new` or `Talk window classic`. For the new one every talk page goes out twice: first the script
`NpcPage Page <offset> <length> <base64>` (JSON in pieces, as the other JSON scripts), then the ordinary 0x16 message with
the same answers. A client that never says `Talk window new` gets only the 0x16 message. C#: `ClientSession.TalkPage.cs`.

JSON fields: `Serial`, `Npc`, `Kind` (`talk`, `tasks`, `offer`, `running`, `accepted`, `reward`, `done`, `services`, `overland`), `Back` (the option Esc sends),
`Heading`, `Speech`, `Quest`, `FactsTitle` + `Facts` (table rows), `Needs` (requirements with have / want), `Rewards` (texts),
`Articles` (item, amount, one of a choice or not, why it suits, tooltip properties), `Notes`, `Warning`, `Answers` (option, mark,
text, note, why it is closed). Options 694 and 695 lead back to the first page and to the next one.

Pages of an overland expedition (Waymaster, Packmaster, the people of a stop; `ClientSession.Overland.cs`) use the options 19000-19023:
two sets of twelve that take turns, so a late click on the last page chooses nothing on this one. `Note` holds the chance of a check
exactly as it is rolled. `Mark` of a way is its kind: `fight`, `people`, `find`, `riddle`, `rest`, `camp`, `last` or `unknown`. A thing of the
map is used like a thing of a room (`/room use <thing>`); its page comes under the Packmaster's number with the stop's name as `Heading`.
`Here` says that a page belongs to the spot where the captain stands and not to its speaker (a thing, or somebody farther off than one talks):
the client keeps it open while he stays there, and the server takes the answer within four metres of that spot.

`Talk reward <serial> <quest> <article>` hands a finished task in with the article the player chose. The server accepts it only
for the page it sent last, for a task that is ready with this NPC and for an article of that task's choice, and once. The classic
window hands in as before: `QuestRewards.Choose` picks the article.

### Codex (`Codex`, OpenVCO addition, docs/codex.md)

The in-game Codex asks the server for its pages, so it works against any server, local or remote. Replies are UTF-8 JSON (the classes in `VoyageCentury.Core/Data/Codex/CodexModel.cs`), base64-encoded and sent in pieces of at most 3000 characters, like the Voyage Log.

| Client command | Reply | Notes |
|---|---|---|
| `Codex Home` | `Codex Page <offset> <length> <piece>` | the start page (`CodexPage`, kind `home`) |
| `Codex Search <text>` | `Codex Found <offset> <length> <piece>` | `CodexFound`: per kind up to 8 hits (`Kind Id Name Sub Icon`) and the total; the kind with the best match first. Every word must appear in the name or the entry's words (place, category, guide text) |
| `Codex Page <kind> <id>` | `Codex Page ...` | `CodexPage`: title, subtitle, icon, blocks and `Views` (the models of the page's 3D picture: `Kind` actor/ship, `Model`, `Slot`, `Props` as `N`/`V` pairs, `Label`). Kinds `guide item monster npc scene quest ship skill pet`; `Missing` = not in this world |
| `Codex List <kind> [group]` | `Codex List ...` | `CodexList`: the kind's groups with counts, and the entries of one group (the first when none is named), at most 400 |
| (any, while the index is built) | `CodexBusy` | the index is built in the background on first use (a few seconds); the client asks again |

A block is `{T, Text, Value, Mark, Rows, Go}`: `T` is `h1 h2 h3 p li kv quote shot code table go rule`. `Text` carries inline markup: `**bold**`, `*italic*`, `\`code\`` and links `[[kind:id|label]]` (only to entries this world shows; others are plain text). `kv` is a label (`Text`) and value (`Value`), `li` has its marker in `Mark` (`""` bullet, `"1."` numbered), `shot` a caption (`Text`) and picture file (`Value`), `table` its `Rows[].Cells[]` (first row = header). A `go` block's `Go` names a destination for autonavigation: `{Name, Id, Scene, X, Z, Spots[]}` - an NPC (`Id` > 0), a point (`Scene`, `X`, `Z`) or creature spawns (`Spots[]` of `{Id, Scene, Name, X, Z, Encounter}`).

The Voyage Log's Achievements page (OpenVCO; docs/design/achievements.md) uses the same pieces (`VoyageLog <kind> <offset> <length> <piece>`, base64 JSON):

| Request | Reply kind | Content |
|---|---|---|
| `VoyageLog achievements` | `Achievements` | `Done Total Exp Silver`, `Categories[]` of `{Key Title Photo Done Total}`, `Rows[]`: the five open steps closest to done |
| `VoyageLog deeds <category>` | `Deeds` | `Key Title Done Total Rows[]`: of each line the steps done and the next one |
| (sent by the server) | `Achieved` | the notice: `Old Count Exp Silver Rows[]`; `Old` = the one credit of an old save, without rows |

A row is `{Id Name Step Photo Text Have Goal Best Exp Silver Done Old Day Big Holders Captains}`; `Step` 0 = a line of one step, `Text` "?" and `Goal` 0 = a hidden condition; `Best` = `grade`, `rank`, `level` or `maneuverability` when `Have` is the best so far and no count, else empty. Bots alone get the script `BigDeed <tok who> <tok achievement>`.

The Voyage Log mission JSON (`VoyageLog Missions`) carries `Codex` (guide id, empty when none) and `CodexTitle` for the low-level quests that point to a guide (`CodexQuestLinks`).

### Shop / bank / items / crafting

| Verb | Argument layout | Meaning | Emitted by |
|---|---|---|---|
| `BuyInfo` | `BuyInfo <view> <index> <price> <maxCount>` | Buy-quantity prompt after `Select` on a shop slot | C#: `ClientSession.Inventory.cs`, `ClientSession.Shipyard.cs`. C++: `game/inventory.cpp` |
| `GoodsInfo` | `GoodsInfo <taxPercent> <price>...` (one per goods row, 0 = not allowed) | Trade-goods price marks (view 21): the goods' list price, the "Price" row (mark0-5); the "Buy Price" row is the shelf item's ShowPrice. Sent again after every purchase / sale at the market | C#: `ClientSession.Inventory.cs`. C++: `game/shops.cpp` |
| `GoodsDiscount` | `GoodsDiscount <discount%>... / <saleBonus%>...` (one per goods slot, then one per cabin slot 1-6; 0 = none) | [OpenVCO] the green cell marks of the trade-goods window: "<n>% Discount" on a goods cell, numtostring.ini [DlgBuyBale] 8 on a cabin cell. The 0.70 client works them out itself (dlgBourse.c: 10 x Level < Eloquence + 5) | C#: `ClientSession.Inventory.cs` |
| `BankMoneyInfo` | `BankMoneyInfo` | Refresh bank window (after the `BankMoney` property) | C#: none. C++: `game/bank.cpp` |
| `MIRes` | `MIRes (<level> <amount> <name> <missing>)...` | Recipe materials (reply to `QMI`). **[RE]** UILogic_Main splits at plain spaces and puts the tokens verbatim into formatstring.ini `[compose_condition1]` `Need${0}Level${1}${2}(lack${3})` (`${0}` = amount, `${1}` = level, `${2}` = name, `${3}` = missing); no name lookup, so `<name>` is the material's display text with 0x03 for spaces (the C# server sends `\x03Linen`). | C#: `ClientSession.Crafting.cs`. C++: `game/crafting.cpp` |
| `3DCO [f ...]` | object 1, second = target | **[RE]** DLandRole / DSeaRole (GameProj): names the combat/selected object (second object, looked up in the scene's object list); the **rest of the line** (`strtok(NULL, "")`) is a space-separated **function list** handed on with the selection event (InterFace_Main 0x453): 6 Force Attack, 7 Exchange, 8 Make Friends, 9 Make Team (UILogic_Main sets the Command window's function states from it; anything else is ignored). Without 6 the At Sea / On Land Force Attack icon stays disabled and left Ctrl shows no crosshair; with it the 0.70 client shows the red crosshair over the selected ship **[LIVE 2026-12-06]**. The client also remembers the object for `3DCS` and uses it as the target of Exchange / Make Team / Make Friends at 0x16 of 0x10 | C#: `ClientSession.SendSelection` (`ClientSession.Selection.cs`): monsters and NPC ships `6` (none when a siege rule forbids the attack); players `6` while `MayAttackPlayer` allows an attack, `7` unless either side keeps a stall or trades with somebody else, `8` unless already a friend, `9` unless he is in a team or ours is full / not ours to lead; NPCs and pets an empty `3DCO` (clears the states the last selection left; the NPC dialogue still opens, live 0.70); sent on the click (Interact), when an auto-attack starts and again every second while the selected player's list changes. See "Command window functions (0.70)" below |
| `3DCT` | object 1 | **[RE]** DLandRole: hides the player's ground/target marker (DIndicator) | C#: `StopAutoAttack` |
| `3DSE` | `3DSE <effect> <x> <y> <z>` | **[RE]** scene effect at a position (GameProj FUN_100343d0) | defined only (`/script`) |
| `3DSK` | `3DSK <n>` on a sea object | **[RE]** creates an effect/object by number on a ship (FUN_1003c300) | defined only (`/script`) |
| `SlotUnlocks` | `SlotUnlocks <bag slots> <most> <ship article slots> <most> <key>,<bag or chest>,<size>,<slots>,<state> ... moves` (`moves`: this server knows `MoveBagItem`) | OpenVCO: what each crafted bag and ship chest does for this character. State: `ok`, `used`, `max` (page full), `away` (ship out of reach). Sent at login, on a scene change and after an unlock when something changed; never to an original client | C#: `ClientSession.BagSpace.cs` |
| `MakingItemTimer` | `MakingItemTimer <ms>` (0 = stop) | Crafting progress bar | C#: `ClientSession.Crafting.cs`. C++: `game/crafting.cpp` |
| `MakingItemOK` | `MakingItemOK <recipe>` | Crafting succeeded | same as above |
| `MakingItemFailed` | `MakingItemFailed <recipe>` | Crafting failed | same as above |
| `Workshop` | `Workshop <List\|Recipe> <offset> <length> <piece>`: JSON in base64 pieces, as `Codex`. `Soon` in a recipe: the places are still being looked up, ask again. `Fine` and `FineMost`: chance in percent of more than +1 and the most possible, 0 for articles without such points | OpenVCO: answer to `Workshop` | C#: `ClientSession.Workshop.cs` |
| `scCraftExp` | `scCraftExp <amount>` | OpenVCO: skill EXP of the piece whose result follows. Only to a client that asked for `Workshop` | same as above |
| `scCraftEnd` | `scCraftEnd <skill\|drawing\|tool\|weak\|sp\|material\|bag\|fight\|busy\|dead>` | OpenVCO: why the piece was refused, or (`fight`, `busy`) broken off without loss. Only to such a client | same as above |

### Mail

| Verb | Argument layout | Meaning | Emitted by |
|---|---|---|---|
| `HaveRecvItem` | `HaveRecvItem` | Parcel waiting | C#: `ClientSession.Mail.cs`. C++: `game/mail_projection.cpp`, `game/mail_delivery.cpp`, `services/zone/accounts.cpp` |
| `HaveSM` | `HaveSM <count>` | Letters waiting | C#: `ClientSession.Mail.cs`. C++: `game/mail_projection.cpp` |
| `GotSM` | `GotSM` | Letters delivered (after `RecvSM`) | C#: `ClientSession.Mail.cs`. C++: `game/mail_projection.cpp` |
| `mail` | `mail` | Open parcel/mail window | C#: `ClientSession.Mail.cs`. C++: `game/mail_projection.cpp` |
| `OpenSendItem` | `OpenSendItem` | Open parcel-sending desk (NPC) | C#: `ClientSession.Mail.cs` (`OpenParcelDesk`). C++: `game/dialogue.cpp` |

### Skills / quests / pets

| Verb | Argument layout | Meaning | Emitted by |
|---|---|---|---|
| `ShowSkillTeacher` | `ShowSkillTeacher` | Open skill-tutor window | C#: `ClientSession.Skills.cs`. C++: `game/skill_tutor.cpp` (preceded by `CloseMenu`) |
| `laSkill` | `laSkill( <key> <price>)*` (no space after the verb when the list is empty) | Learnable skills | C#: `ClientSession.Skills.cs`. C++: `game/skill_tutor.cpp` |
| `usEffect` | `usEffect <key> <skill> <SP> <cooldown s> <top level> <skill level per stunt level, csv> <silver per stunt level, csv> <effect of level 1> ... <effect of the top level>` (effects as tokens) | What every level of a special skill does (StuntEffects), once a session per stunt of a learned skill; the client's stunt tooltips show it | C#: `ClientSession.Skills.cs` SendStuntEffects (OpenVCO addition) |
| `laAdvSkill` | `laAdvSkill( <key> <cost>)*` | Promotable skills | same |
| `laUSkill` | `laUSkill( <skill> <key> <level> <cost> <top level> <skill level for the next level>)*` (≤ ~1000 chars a packet; further packets `laUSkill+` append) | Special skills (Stunt tab) | same |
| `laReset` | `laReset( <type> <key> <skill> <level> <level after> <silver back> <credit>)*` (further packets `laReset+` append). `S`: a special skill, credit = lesson credit back. `P`: a pool, level = points spent. `D`: a promoted skill, credit 1 = the next promotion is free. `C`: credit = lesson credit held | What a reset at the tutor takes and returns (Reset tab) | C#: `ClientSession.SkillReset.cs` SendResetList (OpenVCO addition) |
| `laTitle` | `laTitle( <skill> <next title> <fee> <skill level>)*` (title a token: blanks as 0x03; `- 0 0` when the ladder is done) | Next title of each learned skill (Title tab; `Data/SkillTitles.cs`) | same |
| `UpdateTaskState` | `UpdateTaskState <row> <amount>` | Quest progress notice | C#: `ClientSession.Quests.cs`. C++: `game/quests.cpp` |
| `OpenPetWnd` | `OpenPetWnd`; object = pet object | Open pet window | C#: `ClientSession.Pets.cs`. C++: `game/pet_projection.cpp` |
| `scPetRoster` | 0x08-separated capacity, selected ID, summoned ID and rows of `id,sea,photo,level,quality,name` | Roster snapshot, followed by selected pet details if present | C# `ClientSession.SendPetRoster` |
| `scFleetList` | 0x08-separated: `serial,mode,places,port`, then a row a ship `index,model,photo,tier,active,here,hull,max,sail,max,load,max,cannons,move,fight,structure,sale price,refusal,port,type,colour,sail cloth,name`; mode `own`, `dock` or `sell`; refusal `active`, `last`, `port`, `guns`, `gear`, `purse`, `yard` or empty | The captain's whole fleet (server verb, OpenVCO addition) | C#: `ClientSession.ShipSale.cs` |
| `ShipGear` | `Ships <offset> <length> <base64 piece>` of the JSON `{Serial, Ships: [{Index, Figurehead, Armour, Pieces: [{Cell, Name, Props}]}]}`; sent before `scFleetList` with the same serial; models of figurehead and armour, every piece in her cells with its item properties, cannons in 4 and 5 | What each ship of the fleet carries (server verb, OpenVCO addition) | C#: `ClientSession.ShipGear.cs` |
| `scPetInfo` | fields split on 0x08: name, species, level, exp, next, hp, maxhp, satiation, health, loyalty, load, minutes, at, df, hit, dodge, 5 growths, state, bag slots, 3 recover thresholds, skills `key:name\|...`, gear `cell:item:photo\|...`, bag `slot:item:photo:amount\|...`, states, cooldowns, photo, pet ID, model, tier, sea flag, revealed flag | dlgPet data (server verb) | C#: `ClientSession.SendPetInfo` |
| `scUseTarget` | `scUseTarget <view> <index> <photo>` | the item wants a target: cursor = item icon, the click sends `UseTo` (server verb) | C#: `ClientSession.PetTaming.cs` |
| `scPetCatch` / `scPetCatchEnd` | `scPetCatch <seconds> <species>`; object = the animal | taming cast bar (server verbs) | same |
| `scPetSense` | object = pet | ask the player name for Sense (server verb) | `ClientSession.PetSkills.cs` |

### Shipyard / fleet

| Verb | Argument layout | Meaning | Emitted by |
|---|---|---|---|
| `RepairShipInfo` | `RepairShipInfo <tok>` (e.g. `RepairFee:<n>`) | Hull repair quote | C#: `SeaPackets.RepairShipInfo` ← `ClientSession.Shipyard.cs`. C++: `game/ship_services.cpp` |
| `SailorPrice` | `SailorPrice <price>` | Open hire-sailors dialog | C#: `ClientSession.Shipyard.cs`. C++: `game/ship_services.cpp` |
| `ShowFireSailor` | `ShowFireSailor <currentSailors>` | Open dismiss-sailors dialog | C#: `ClientSession.Shipyard.cs`. C++: `game/ship_services.cpp` |
| `ShowRenameShip` | `ShowRenameShip <cmd> <tok prompt>` (`RenameShip Pleasenametheship:`) | Rename input box | C#: `ClientSession.Shipyard.cs`. C++: `game/shipyard_menu.cpp` |
| `ShowShipDye` | `ShowShipDye` | Open dye window | C#: `ClientSession.Fleet.cs`. C++: `game/fleet_dye.cpp` |
| `ShowRebuildShip` | `ShowRebuildShip <level> <next, 0 = none> <here 0\|1> <tok ports,comma> <more ports> <minutes,comma>` | Open rebuild window: view 28 holds every ship the yard rebuilds; the ports are the nearest yards for the next level by sailing time when this one does not do it ("-" else), with the minutes to each (0 = not known) | C#: `ClientSession.Fleet.cs`. C++: `game/fleet_rebuild.cpp` |
| `RebuildShipEffect` | `RebuildShipEffect Hull <d> Sail <d> Cannon <d> Load <d>` | Rebuild preview deltas (reply to `QueryRebuildShip`) | same |
| `RebuildShipResult` | `RebuildShipResult <close 0\|1> <tok message>` | Rebuild outcome | same |

### Guild (Cons)

List ids: 0 guilds, 1 members, 2 applicants, 4 relations (`GuildList` in C#, `protocol::guild` in C++). Rows are sent 8 per message.

| Verb | Argument layout | Meaning | Emitted by |
|---|---|---|---|
| `ShowCreateCons` | `ShowCreateCons` | Open found-guild dialog | C#: `GuildPackets.ShowCreate` ← `Sessions/GuildDirectory.cs`. C++: `protocol/guild_packets.cpp` ← `social/guild_options.cpp` |
| `ShowAllCons` | `ShowAllCons` | Open guild list | C#: `GuildDirectory.cs`. C++: ← `social/guild_projection.cpp` |
| `ct` | `ct <list>` | Clear guild list | C#: `GuildDirectory.cs`. C++: ← `social/guild_projection.cpp` |
| `dt` | `dt <list>\b<key>` | Delete row by key | C#: `GuildDirectory.cs`. C++: `guild::remove` defined, no caller found |
| `ut` | `ut <list>(\b<cell>)*` (cell `-` when empty) | Add/update rows | C#: `GuildDirectory.cs`. C++: ← `social/guild_projection.cpp` |
| `ConsDetail` | `ConsDetail applyClosed\bflag\btenet\bname\bmembers\blimit\bfund\bheadquarters\bcommerce\bindustry\blevel` | Guild detail panel | C#: `GuildDirectory.cs`. C++: ← `social/guild_projection.cpp` |
| `ConsAllApplicant` | `ConsAllApplicant count\bname\b...` | Applicant list | C#: `GuildDirectory.cs`. C++: ← `social/guild_projection.cpp` |
| `ShowCreateDept` | `ShowCreateDept applicant\bdepartment\bexplanation` | Department-creation request for the leader | C#: `GuildDirectory.cs`. C++: ← `social/guild_projection.cpp` |

### Debug

| Verb | Argument layout | Meaning | Emitted by |
|---|---|---|---|
| (any) | free text, `\n` → newline | `/script <text>` sends raw script to self | C#: `Commands/Commands/PlayerCommands.cs` (`SlashCommands`, object = SelfObjectId). C++: `game/debug_commands.cpp` (object 1, admin only) |

### Notes
- C#-only builders that nothing calls: `MBox`, `QBox`, `IBox`, `NIBox`, `Request` (via the uncalled `Ask()`), `ShowRequestEx`, `TopText`, `PlaySound`, `freeze`, `_freeze`.
- C++ emits a verb that C# never sends: `BankMoneyInfo`.
- Meanings of `freeze`/`_freeze` arguments and `ShowRequestEx` flags are not established by either codebase.


## 11. Open questions

- The 20/16 trailing login bytes at 0x46, and whether any server validates the version word at 0x42.
- The unknown words in 0x02/0x08/0x10 (0x12 sequence, 0x1a), and ids 0x0a / 0x01 semantics on the client side.
- Server ids never sent by any known server: 0x02, 0x05, 0x06, 0x0a, 0x0e-0x10, 0x14, 0x18, 0x26 (layout), 0x2d, 0x2e.
- 0x28 with more than one server; the u32 after the name.
- The code-patch records of 0x32 and the 1024 signing routines (not needed while servers send selector 0x400).
- Native path movement (`#` payload) is followed by both servers; the emulator validates every leg against the land mask.

## 12. 0.70 differences (Voyage Century Online 0.70, September 2009)

The 0.70 install (ModDB "Game Client 0.70", `voyage/` built from "22_Global_v1.17", gameinfo `voyage_EN_US_117`)
speaks the beta wire protocol with a handful of differences. Findings come from **[RE]** of the 0.70 binaries (rea +
Ghidra, compared with the beta's) and from **[LIVE]** sessions of the original 0.70 client against this emulator. The
server tells the two apart per connection (`ClientSession.ClientVersion`, `OpenVCO.Protocol.ProtocolVersion`); the
headless client imitates either one (`GameClientOptions.ClientVersion`).

### 12.1 Binaries
- `DLL/VoyCli.dll` (2008-04-24) is the 0.70 network layer; `DLL/VoyClient.dll` in the same folder is byte-identical to
  the beta's. **[RE]** VoyCli decompiles to the same 247 functions as VoyClient; apart from addresses the only differences
  are the order in which the 16 handshake flag bytes are unpacked into globals and two swapped allocator thunks.
  Framing (EE EE / EE 00), the 0x32 handshake layout, the signing selector (0x400 = none), the DES field cipher and the
  login builder are unchanged: **the 0.70 login still carries version word 0x74 (116)**, so the version word cannot
  tell the clients apart.
- `Core.exe` (2008-10, Unicode window class "Core Windows"), `GameProj.dll`, `Login.dll`, `UILogic_Main.dll`
  (2009-07) are rebuilt and larger; the GameProj server-message router handles the same 33 message ids as the beta.
- Launch: like the beta, `voyage/Core.exe` needs the `$` argument (`cmd /c start "" Core.exe $` from the voyage
  folder); without it it sits in a 1x1 "Core Windows" window. The server list comes from **`..\login.ini`** (the
  install's top folder, next to `voyagecentury.exe`), not `voyage/login.ini`; the format is the beta's
  (`[0] ip= port= desc=`). `voyage/Login_set.INI` remembers the last server. Crash reports go to `voyage/system.log`
  (assert text, file and line, call chain), which is the main diagnostic for protocol mismatches.

### 12.2 Login and character screens
- **[LIVE]** List server: 0x32 -> 0x07 -> 0x28 exactly as the beta; the 0.70 server screen ("Select a Server",
  Recommended / New Servers) shows the 0x28 entry's name.
- **[LIVE]** Game server order: on 0x32 the 0.70 client sends **0x00 Login at once and 0x07 HandshakeReply after it**
  (the beta answers 0x07 first and logs in after the 0x31 picture). It has no verification step: a 0x31 that arrives
  after the 0x01 character list leaves it on a black screen. The server classifies a game connection whose login
  arrives before its handshake reply as 0.70 and does not send 0x31 to it.
- 0x00 Login (86 bytes): beta layout. The 16-byte field at 0x46 holds an empty string followed by stack bytes
  (0.70) instead of zeros; the identity field has stack bytes after the name's NUL (as the beta).
- 0x01 CharacterList, 0x05/0x1a creation tables, 0x03 CreateCharacter, 0x02 EnterWorld: beta layouts **[LIVE]**. The
  0.70 creation screen shows the 0x1a roles and skills but no birthplace chart; its 0x03 carries six zero choice bytes
  and the seven starting skills (ids 0..6, level 1).

### 12.3 World entry
- **[LIVE][RE]** `InterFace_Main::Init` (UILogic_Main) registers property watchers by name and asserts
  (`GameProj\DGameMan.cpp` line 699, `index>=0 && index<m_PropertyTbl.size()`) when a name is missing from the 0x09
  property table. The 0.70 UI watches, besides the beta's names: **FleetOpen** (U8), **PsSearchPage** (U8),
  **FleetName** (String), **TotalOnlineTime** (U32, sailor bar). They are appended to `data/game/properties.json`
  (existing indices unchanged; the beta ignores names it never looks up). The watcher helpers are four functions by
  type (U8 / U32 / Float / String) at UILogic_Main 0x10169580 / 0x101697a0 / 0x101698b0 / 0x101699c0.
- **[LIVE][RE]** The own object must carry **ConsName** (String) even without a guild: the 0.70 Command window reads it
  when it draws the At Sea row (UILogic_Main FUN_100839b0, the PortBrowser icon) and runs strlen on whatever the property
  lookup left in its output slot; with the property missing that was a stale pointer and the client crashed
  (InterFace_Main::ProcessMessage, access violation at UILogic_Main+0x83d54) opening the window at sea. The server now sends
  ConsName "" / ConsFlag 0 / ConsDuty 0 / ConsDept "" in the own properties of every captain.
- **[RE][LIVE] Command window functions (0.70).** UILogic_Main builds the three rows from resource/ini/window/fun.ini: every
  funN in index order until funN.photo is missing; `funN.Sea` -> At Sea row, `funN.All` -> Interact row, neither -> On Land
  row; fun24 getrich, fun25 getcons, fun33 fish, fun36 AutoRecover, fun37 AutoCollect are never added, fun38 Blog only when
  WebLink.ini [AgentMode] mode is not "aborad" (it is in the 0.70 install); `funN.commandtype = 1` (the six compose icons)
  only while the Skill table has that skill above level 0. A FunctionState object (vtable 0x101c71e8) keeps the inputs and
  answers "enabled?" by funN.name (FUN_10021ef0): IDName00006520 Make Team = function 9; IDName00006819 Leave Team = the
  Team table has rows; IDName00006820 Friend-making = 8; IDName00006821 Exchange = 7; IDName00006826 Set sail = map state 1/2
  and own AutoDrive <= 0; IDName00006827 Cast anchor = state 1/2 and AutoDrive > 0; SKILL_FOUNDRY/SHIPBUILDING/ALCHEMY/
  SEWING/MINING/LUMBER and IDName00006823 Set a Booth = state 0; IDName00006824 Rest = state 0/4; IDName00006825 Force
  Attack at Sea = 6 and state not 0/4; IDName00006817 Force Attack on Land = 6 and state 0/4/6; IDName00006828 Discovery =
  state 3; AutoCannon = state not 0/4; OceanRob (Extort) = state 3, 6, a Skill row above level 30 and a selected object of
  kind 0x69; disposal = (own Type 1 or SceneKind 18) and own S/SailColor 1; any other name enabled. The state is the map
  ini's `maptype` of the scene (wn_3dwnd reads it when a scene loads: 0 land and instances, 1 offshore / colony seas
  1704xxx, 2 the 19000xx sea arenas, 3 the high seas 1000001/1000003, 6 1016014). Own properties watched: AutoDrive,
  S/SailColor, ContrabandLv, RobLevel (FUN_10022450), Type, SceneKind (FUN_10022580). Live (2026-12-06, AUDIT 110): the rows
  and every tooltip match (On Land: Rest, Set a Booth, Force Attack, search, "Inquire about Colonial Port", "Siege
  information"; Interact: 15 icons; At Sea: 8); with no selection Make Team / Leave Team / Friend-making / Exchange /
  AskAssistWar are disabled, a selected player enables 9 8 7 and AskAssistWar, PortBrowser stays disabled (its enabler is
  outside the RE'd function), a disabled icon gets a red cover. The icons send funN.command with the selection at 0x16:
  `Team` (invites the selection), `Friend` (adds it), `Exchange`, `FallOut`, `AutoDrive 1|0`, `AskSit`, `PickUp`,
  `recvleaveword`, `AutoCannon`, `Resipiscence` (= Confess), the rest answered "not available" by the server
  (`CommandWindowCommands`).
- **[LIVE]** After 0x02 the 0.70 client sends `AskUnionInfo` twice (0x10), then 0x0f SceneLoaded, then
  `CalcArmSex 1|2|3|4|14` (0x10, one per item view, after every scene load). The server accepts them without an
  answer (no unions; the CalcArmSex reply format, if any, is not established).
- **[LIVE]** 0x12 Move: beta layout and answer (0x2a).

### 12.4 Chat
- **[RE][LIVE]** For a line that does not start with `/` and is not a client-side command, UILogic_Main 0.70 replaces
  every space with **0x03** before sending it as 0x0b (`hello\x03from\x030.70`), so the server never reads chat as
  command words. The server restores the spaces and treats a 0x0b line that has 0x03 but no space as speech (a `cN`
  channel prefix stays a channel command). Commands keep real spaces between their words; 0x03 can still join the
  words of a free-text argument (e.g. a guild description in `CreateCons`), which is left as it is. Echo and
  broadcast use ordinary spaces.

### 12.5 New client command words (0x0b/0x10) in 0.70
**[RE]** Format strings in the 0.70 GameProj / UILogic_Main / Login that the beta does not have (first word only;
most belong to 0.70 features the server does not implement yet and are logged as MISSING when sent):
fleets (`AskFleetInfo/Join/Kick/Quit/Open/Dismiss/MemberList/MemberInfo/ApplyerList/Instate/ModifyBulletin/
QueryBulletin`, `JoinFleet`, `ChangeCaptain`), guild members/applications (`AskConsApplyList, AskConsMemberAll,
AskConsMemberList, AskConsOldMemberList, AskConsOldMemberKick, AskConsFleetJoin/Kick/PreJoin`), unions
(`AskUnionInfo, AskUnionModifyBulletin, AskUnionQueryBulletin`), auction house (`AskPostSellBuy/Sell/UnSell/
Modify/Search/Next/Prev`), arena/ship matches (`csQueryMatchLay, csSetMatchLeader, csMatchHistry*/csMatchPlayers*
NextPage/PrevPage, csGuessWinShip, scQueryMatchPlayerHonor`), quiz (`csQuizAnswer`), pets (`csForgetPetSkill,
csPetSkillAutoOn`), auto skills (`csAddAutoSkill, csRemoveAutoSkill`), sailor bar (`csShowSailorBarWnd,
csHideSailorBarWnd`), wear info (`csQueryWearInfo`), outfits (`Suit, SuitOne`), colony work skills
(`SelectWork, WORK_USKILL_*` - 63 work stunts), `NewTaskOk, NpcPassWord_Get/_Change, QuerySendCost, Repair, ChatInvite,
CalcArmSex`. Beta words no longer present: `ApplyConsDept, CloseConsDept, ConsFireOut, JoinCons, SetConsDept`.

## 13. 0.70 content: text commands and dialogue options (server-defined)

The 0.70 client's own colony, arena and instance dialogs (DlgChooseColonieHafenStyle, DlgChooseCityName, the arena
query windows) are not wired to server messages yet; the server offers these flows through NPC dialogue options and
plain text commands (sent as a 0x1b command line, or "/cmd <line>" in chat). Rules: docs/instances-colonies-arenas.md.

| Command | Effect |
| --- | --- |
| `Instance` | the player's instance copy (id, owner, players inside) or the list of instances and their entry levels |
| `Instance reset` | closes the party's instance copies when nobody is inside |
| `Arena land` / `Arena sea` | joins the 1-v-1 queue; a match moves both into a copy of 1602401 / 1602400 |
| `Arena leave` / `Arena` | leaves the queue or a running match (the opponent wins) / ranking |
| `Colony found <style 1-4> [site] [name]` | founds the guild colony (Village, Industrial Town, Military Port, Pirate City) |
| `Colony visit [name]` | goes to the own (or a named, unlocked) colony |
| `Colony` | development: fund, indices, materials, cooling time for the next level |
| `Colony donate <silver>`, `Colony deliver <item key> <n>`, `Colony develop <Industry/Commerce/Collection/Military> <silver>` | pay the fund, deliver materials, buy index points |
| `Colony level`, `Colony lock`, `Colony unlock` | level up (leader/vice leader), close or open to outsiders |
| `Colony talent <direction>`, `Colony tax <0-10>`, `Colony siege <colony>` | development talents, members' purchase tax into the fund, 30-minute siege (docs/systems-070.md) |
| `Arena team land` / `Arena team sea` | party leader or named team leader queues a 2-5 party for a team match (named teams first) |
| `Arena cup [team] land\|sea`, `Arena cup leave [type]`, `Arena cup [type]`, `Arena cup start <type>` | arena cups: sign up, withdraw, status + bracket window, start the sign-up now (docs/systems-070.md "Arena cups") |
| `SelectWork [1-5]`, `WorkSkill [key]`, `WorkUSKill <KEY> <n> ...` | development route (WorkType), route window (PopSelectWorkWnd), raise work stunts with route points |
| `csAddAutoSkill <key> <slot 0-3>`, `csRemoveAutoSkill <slot>` | pet bar auto slots (scSkillSet / scSkillUpdate) |
| `AskFleet*`, `JoinFleet [fleet]` | captain fleets (FleetName / FleetOpen = recruiting; tables 11/12/16) |
| `ChangeCaptain <name>` | team page: hand the party lead over |
| `AskPostSell*` (+ twins `AskPostSellPut <view> <index>`, `AskPostSellPrice <price>`) | auction house (views 39-41, tables 40/41) |
| `csShowSailorBarWnd [<new> <old>]`, `csQuizSubject`, `csQuizAnswer <qno> <n> [s]`, `csHideSailorBarWnd`, `csGuessWinShip [<lane> <points>]` | sailor bar quiz (20-question runs) and boat race (bets; no arguments = race status) |
| `FindSellItem <name>`, `FindBuyItem <name>`, `FindSellItemPrev/Next`, `FindBuyItemPrev/Next` | booth finder: open stalls selling / buying an article (item view 33) |
| `ChooseCityStyle <0-2>`, `SetCityName <name>` | colony founding windows (answers to ShowCSCBox / InputCityName) |
| `Colony route <0-3>`, `SetDLMap <i>` | colony development route window (ShowDLMap / UpdataDLMap) |
| `Suit <n>`, `SuitOne <n> <slot> <item>`, `_SuitOne <n> <slot>` | one-key outfits (client table OneKeySuit) |
| `Arena history/players [type]`, `Arena heroes`, `Arena leaders`; client `ASkTable39`, `scQueryMatchPlayerHonor`, `csQueryMatchLay`, `csMatchHistry*/csMatchPlayers*Page`, `csSetMatchLeader` | arena windows |
| `AskConsList`, `AskLandList`, `AskSeaList`, `AskRichList`, `AskTreasureList`, `AskFishingList`, `AskLuck{Day,Week,Month}List` | celebrity lists (Top10List + `_<word>`) |
| `csBuffTable` | the client selected an object: the server sends that player's buff rows (section 14) |

NPC dialogue options (raw numbers in `NpcDefinition.Extra`, handled by `ClientSession.HandleContent070Option`; range
600-649, clear of the shipyard 120-179, guild 200-239 and fleet 240-279 options): 600 instance info, 605 reset party
instance, 601/602 land/sea arena queue, 603 leave, 604 arena heroes, 610 go to our colony, 611 colony development, 612
level up the port, 621-624 found a colony of style 1-4 (0.70 client: the name window), 625 colony founding windows (0.70),
650 development route window (skill tutors, Apothecary), 651 captain fleet list (Colonial Ministers). Replies come as NPC dialogue text; queue and arena results also as
system messages ("You wait for an opponent ...", "X defeats Y in the arena!").


## 14. Buffs (0.70 and beta: wn_3dwnd text table 10)

**[RE]** wn_3dwnd.dll keeps 44 text tables of its own, filled by three 0x1b script verbs whose 0x1b object id is the row's
owner. Table 10 is the buff table (3 columns, key = column 0, one set of rows per object):

| verb | text | meaning |
|---|---|---|
| `ut` | `ut 10\b<Buffs.ini key>\b<n>\b<seconds>` | add/update the row; the owner's state view draws the Buffs.ini icon, the Buffs_suspend.ini hover text and counts the seconds down; a repeated `ut` raises the icon's stack counter |
| `dt` | `dt 10\b<key>` | remove the row |
| `ct` | `ct 10` | clear the owner's rows |

The verb is split off at the first space, the table id and the cells at 0x08. The own player's rows use object id 1; team
members' and selected players' rows their object ids. Selecting an object makes the 0.70 client send `csBuffTable`.
Server rules and sources: docs/buffs.md.

### 14.1 Other text tables and window verbs the server feeds (0.70)

Same verbs, object id 0, key = column 0 (table 12: key column 7). Layouts and triggers: docs/systems-070.md
"Window feeds (decoded)".

| table / verb | window | cells / args |
|---|---|---|
| 11 | DlgConsortia fleet members | name, position text, job 0/1/2, online 0/1 |
| 12 | fleet applicants | 8 cells, key = column 7 (name) |
| 16 + `ShowFleetList` | dlgMarineList | fleet, open, members, max, glory, fund, captain, vice, bulletin |
| 25-28 + `scOpenMatchPlayers <t>` | dlgMatchActorQuery | name, fighting ability, win, loss, team |
| 31-34 + `scOpenMatchHistry <t>` | dlgBattleQuery | name, win, loss, KO, points |
| 35-38, 43 | dlgBattleQuery side list / team | match token, text / member |
| 39 + `scOpenMatchTop <t>` | dlgHeroQuery | match token, winner |
| 40, 41 | dlgLeaveExchange search / own lots | Index, name, -, price, amount or time left, password(, seller) |
| 19 | dlgSailorBar boats | lane 0-7, picture 1-3, ship, maneuverability, oar power, return rate, speed |
| 20 / 21 | boat race total / own funds | lane, funds |
| 22 / 23 | boat race rank of the round / total rank | name, silver |
| 24 | boat positions | lane, place, position 0-300 (-1 arrived), speed |
| 42 | dlgSailorBar quiz ranking | name, value |
| `PopSelectWorkWnd` | route windows | - |
| `scPetShow` / `scPetHide` (object = pet), `scSkillSet 0/1`, `scSkillUpdate a,b,c,d` | dlgPetShortCut | - |
| `ShowCSCBox`, `InputCityName` | colony founding | - |
| `ShowDLMap` / `UpdataDLMap <route> <points> <enabled,level,max>...` | dlg*DevRoute | - |
| `POSTSELL_PAYTYPE 3`, `IBox AskPostSellPrice ...` | dlgLeaveExchange | - |
| `FleetInfo a,b,c,d,e,f`, `Bulletin <text>`, `FleetMemberInfo ...` | DlgConsortia fleet pages | commas |
| `scOpenMatchLay`, `scMatchLayUnit N\b..`, `scOpenMatchLeaderWnd`, `scMatchLeader`, `scSetMatchLeader` | arena bracket (unit 1-15 = heap of pairings, 0 = champion/runner-up, 16 = third/fourth) / team leaders | - |
| `scOpenQuizMatch`, `scQuizText`, `scQuizResult`, `scQuizOver` | dlgSailorBar quiz | space-split, 0x03 inside tokens |
| `scShipMatchInfo <state 0-2> <seconds>`, `scShipMatchStart`, `scShipMatchArrive <lane>` | dlgSailorBar boat race | closed / support page / race page; race start; winner |
| item view 33 (`FindSellItem`/`FindBuyItem`) | dlgFindBooth gridGoods | items with StallPlayerName, StallPlayerPosX/Z, Amount, AmountStall, ShowPrice |
| `_Ask*List` | dlgCelebrityList | after the client table Top10List |

Quest_Offers (0x22, id 40; OpenVCO, older clients and 0.70 ignore it): Npc, Quest, State (U32), Name (String), Option (U32: the number
of the task's answer in that NPC's dialogue, 0 none; last, added 2026-12-30: clients read columns by position and an older one stops
before it, a newer one takes a missing column as 0 and goes by the title). It names the NPCs that have a task to give or to hand in.

Client tables (0x22) added by the server: OneKeySuit (id 31, 11 String cells, rows = suits 0-2), Top10List (id 32:
Rank, Name, Low, High) and, only for clients that open our own rooms, Room_States (id 44: Name, Value; the states of the room
one is in, sent whole on entry and at every change). Properties appended to properties.json: WorkType, SeaPoints, LandPoints, MakePoints, dictate,
AutoSkillLock (U32), ADD_US_YLZS/YHCS/QD/JJ/XFZ/SSLK (U8), AutoSkillList (String), StallPlayerName (String),
StallPlayerPosX/StallPlayerPosZ (U32, booth finder rows).
