# Bounty Bay Online 1.9 as a reference client

Bounty Bay Online (BBO) is Snail Games' commercial continuation of Voyage Century Online. Its 1.9 English client uses
the same engine and nearly the same protocol as 0.70. It also renders its 3D view on machines where the 0.70 client
shows black. So it can serve as a renderer for screenshots of the original UI: windows, fonts, floaters, HP bars and
name plates.

Nothing from the BBO client belongs in this repository. That covers its files, data, binaries and screenshots.

## Server switch

`AcceptBbo19` in `config/emulator.json` is off by default. When it is on:

- The list port answers BBO's extra `0x17` hello (`17 00 09 00 01 00`, sent right after `0x32`) silently.
- `0x16` (BBO login) is handled like `0x00`. It has the same 86-byte layout, followed by 303 more bytes (zero
  offline; the byte at 0x183 is 1). The session is marked `ProtocolVersion.Bbo19`. As with 0.70, the login arrives
  before `0x07`, so there is no verification picture.
- `0x01` (character list) uses the BBO layout. It keeps the same header, then has a 300-byte "role valid string" at
  0x0f, then 4 slots of 0x60 bytes from 0x13b. Each slot is the 0.70 slot (name[32], 16 bytes, u32, look u32[10])
  followed by a state u32 at +0x5c. The client diverts on state 0x65 and 0x67; 0 is normal.

Everything after the character list is unchanged from 0.70 as far as tested. Tested so far: create character, enter
world, HUD, character and bag window, NPC dialogue, shop, melee combat, loot, level-up floater, `/tp`, and sailing out
to sea. BBO also sends `csMACAddress <mac>` (one per adapter) and `csNetPing <n>` every 10 s as hashed commands.
Both are unhandled and harmless.

## Running the client offline

The stock client talks to Snail's servers in several ways:

- The game server list: `login.ini` in the install's top folder. It is DES-encrypted with ClientTools' own DES (key
  "SnailDes", bits LSB-first, ECB, zero padding with the last byte = 8 - n).
- HTTP telemetry: HttpInfoRequest.dll, configured in `webconfig.ini` (sends to sq.woniu.com).
- The patcher and launcher.
- BugReport.exe, which uploads over FTP after a crash.
- Web-service and cross-server logic in Login.dll and InvokeWebService.

Run it only from a copy, with all of the following in place:

1. Re-encrypt `login.ini` with a single `ip=127.0.0.1` entry.
2. Point every URL and IP in the ini files at 127.0.0.1.
3. Disable the updater, launcher and bug-reporter executables.
4. Start `voyage\Core.exe` with the argument `$`, never the launcher.
5. Block anything that is not loopback inside the process, for example with a hook DLL loaded before the game modules.
   A Windows Firewall outbound rule also works, if you have admin rights.

Some of these channels ignore the ini files: the telemetry host is hard-coded per request. So step 5 is required, not
optional.
