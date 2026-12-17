# Sea stunts audit (2026-12-17)

Every stunt that acts on ships or sea combat, checked against the 0.70 texts, and what was fixed. The research inventory behind
this table (59 records, with Suspend.ini line numbers) was made from the 0.70 client
`resource/ini/window/suspend/data/Suspend.ini` (route trees `WORK_USKILL_*1..5`, hover texts `WORK_USKILL_*`, `US_*`),
`resource/ini/window/Buffs.ini` (`data/game/generated/buffs.json`), the 2005-07 research tables
(`data/game/research/sec3_stunts.csv`) and the server code at 538c47f.

Era priority: 0.70 client > 2007-09 sources > BBO. [estimate] marks numbers no source gives.

## How to read the table

- **Implemented?**: what the server did before this audit. "yes" means it matched the 0.70 text.
- **Fixed what**: the change in this audit. Tests are in `tests/OpenVCO.Integration.Tests/SeaStuntsAuditTests.cs`, unless
  another test file is named.
- **Visual / icon / bots**: the sea stances draw the 0.70 stance models (client `ShipStrategyFx`: jiebei.drm, zhuiji.drm,
  quansu.drm with sounds SE5277-SE5279). A ram draws zhuangji1/2.drm (`ShipBumpFx`). Every active route stunt with a buff shows
  that buff's 0.70 icon (BF2001-BF2017) in the buff bar. Emergency Solution and Reserving Cannon Hit have no 0.70 buff, so they
  have no icon. "Bots" means `src/OpenVCO.Bots/Behaviours/BotCombatSkills.cs` (sea bots) or `PartyBots.cs` (party medics).

## Core special skills (US_*)

| Stunt | 0.70 text (Suspend.ini) | Implemented? | Fixed what | Source |
|---|---|---|---|---|
| Alert (US_ATTACK) | 100 SP, 30 s +5 s a level; cannon damage up, hull damage taken down, lowest speed; offshore only; replaces Pursuit / Full speed | yes: 120 s CD, cannon x120 %, hull taken 80 %, lowest sail; jiebei.drm + SE5279; bots ("slugging it out") | - (the +20 % / 80 % numbers stay [estimate]) | 0.70 [US_ATTACK]; sec3_stunts (CD 120 s) |
| Pursuit (US_CHASE) | 100 SP, 10 s +2 s a level; faster, more hull damage taken, lower hit rate; "Select the target you want to chase, and then your ship will chase it automatically"; ends on a course change | partly: speed x1.25, hit -15, hull taken 120 %, ends on a course change; **no automatic chase** | The ship now sails after its sea target every 1.5 s until about 20 units off, until the stance ends, the target is gone or the captain steers himself. The chase's own course changes do not end the stance. Test: `Commander_combat_repairing_and_pursuit_follow_the_0_70_texts` | 0.70 [US_CHASE]; sec3_stunts "auto-follow" [high]; steer interval and distance [estimate] |
| Full Speed (US_SPEEDUP) | 100 SP, 10 s +2 s a level; much faster, no cannon fire; only below 60 % sail (Speed Acceleration raises the limit); offshore and high seas | yes: x1.5, firing cancels it, sail limit 60/70/80/90/any; quansu.drm + SE5277; bots (retreat) | - | 0.70 [US_SPEEDUP], route tree QHQS |
| Cannon Fight (US_CANNON) | passive: which cannons may be fitted, and their hit rate | yes (grade <= stunt level, +3 hit a level [estimate]) | - | 0.70 [US_CANNON] |
| Grappling (US_HOOK) | 100 SP; hooks a selected ship; "determines which grapplings may be equipped and their success rate" | partly: a hook in reach always took | **Success roll**: 100 % [estimate: 0.70 gives no number, and NPC boarding relies on it], minus the enemy's Protective Netting, plus Powerful Cast. A failed throw costs the SP and the cooldown ("Your grappling hooks slip off the X's netting"). NPC raiders roll against the player's netting too | 0.70 [US_HOOK], BF2008 / BF2009 |
| Ramming (US_BUMP) | 100 SP; rams a selected target; which rams may be fitted; the rammer takes some damage back | yes: charge, hull = BumpPower x speed x level, recoil 1/10; zhuangji1/2.drm; bots | Iron Wall now also cuts ram damage taken (see TB) | 0.70 [US_BUMP], ship text l.2912 |
| Combat repairing (US_SHIPBUILDING3) | 100 SP; repair the ship while moving, better with the level; offshore only | partly: hull only, 0.5 % a level every 2 s for 20 s | Sails are now mended at the same rate as the hull. Test: `Commander_combat_repairing_and_pursuit_follow_the_0_70_texts` | 0.70 [US_SHIPBUILDING3]; sec3_stunts "hull/sail repair" [high]; rate [estimate] |
| Urgent Repair / Rush to repair (US_SHIPBUILDING4) | 100 SP; durability recovers for a while, more with the level; only "in the scene of grappling"; needs Shipbuilding 60 | yes, with one gap: 5 % (+0.5 % a level) of the hull a second for 10 s inside a 30 s boarding window. The window opened when the player's hooks flew, but **an NPC raider's hooks opened it only after the 2.5 s haul** | **Earlier bug (refused against NPC pirates because the fight ended when the hooks pulled the ships together): fixed before this audit.** The window is a 30 s timer and no longer depends on the haul. Now an NPC raider's hooks open it as well (`SeaWorld.StartGrapple`). Tests: `An_npc_raiders_hooks_open_the_boarding_fight_for_urgent_repair` (live NPC raider, the stunt is not refused) and `ProfessionStuntTests.Urgent_Repair_mends_the_hull_only_in_a_boarding_fight` | 0.70 [US_SHIPBUILDING4]; sec3_stunts "5 % hull/sec for 10 s (boarding scene only)" [high]. The window stays open for up to 30 s after the fight ends [server, lenient]. Max level 10 vs research "ultimate, Lv1 in 2007" left as is |
| Fishing Promotion (US_HALIEUTICS2) | passive: ship load +20 a level | yes | - | 0.70 l.3767 |

## Sea route stunts (WORK_USKILL_*, the five development routes)

| Stunt | 0.70 text (route tree) | Implemented? | Fixed what | Source |
|---|---|---|---|---|
| Long Shot (PS) | active, 100 SP, CD 180 s, 30 s: cannon range +25 | **no**: the buff BF2002 had no number, so the stunt cost SP and did nothing | Buff BF2002 gives +25 range (`CannonRange`, so broadsides, auto fire and the client's Arc event). Bots use it on a target just out of range | 0.70 tree l.6663, BF2002 |
| Fusillade (SS) | active, 100 SP, CD 180 s, 30 s: loading time -10 % | **wrong**: the title match cast the article buff BF0030 (+15 cannon hit) | Casts BF2003 with reload -10 %. The PvP reload now applies CannonReloadPercent too (Loading Training and Fusillade were ignored against players) | 0.70 tree l.6676, BF2003 |
| Skills for using cannon / Cannon Attack Technique (SJJQ) | active, 100 SP, CD 180 s, 30 s: chance to cause accidents +20/40/60/80/100 % | **no** (BF2004 had no number) | +20 % a level added to the special ammunition's accident chance (`AccidentChance`) | 0.70 tree l.6701 |
| Maneuverability (JD) | active, 100 SP, CD 180 s, 30 s: ship dodge +10 | **no** (BF2010 had no number) | +10 ShipDodgePercent (NPC and PvP hit rolls). Bots use it below 70 % hull | 0.70 tree l.7710, BF2010 |
| Powerful Cast (QLTZ) | active, 100 SP, CD 180 s, 30 s: grappling success and distance +10/20/30 % | **no** (BF2008 had no number; grappling had no success roll) | +10 % a level to the grapple reach and the success roll | 0.70 tree l.7117, BF2008 |
| Protective Netting (FHW) | active, 100 SP, CD 180 s, 30 s: the enemy's grappling success -20/40/60 % | **wrong**: BF2009 parsed as attack -20 % on the caster's own land attack | The enemy's (player or NPC) grapple success is -20 % a level; the attack penalty is gone | 0.70 tree l.6554, BF2009 |
| Iron Wall (TB) | active, 300 SP, CD 600 s; dodge +15/30/45/60/75, mine and ram damage -15 % a level; tree "Duration: 15 sec" (hover text "in 15 minutes") | **wrong**: flat +15 dodge, land damage -30 %, no ram reduction, 900 s | Dodge +15 a level, ram and mine damage taken -15 % a level, no land damage change, **15 s**. The 0.70 texts contradict each other; 15 minutes with a 10-minute cooldown would be permanent. Bots use it below 50 % hull | 0.70 tree l.7132 / hover l.6247; duration choice [estimate] |
| Emergency Solution (YJCL) | active, 100 SP, CD 10 s: clears the sea-fight debuffs after 5/4/3 s | **no** (no buff, no handler) | After 5/4/3 s it removes the ammunition accidents (BF2051-BF2056) and the billow / cyclone debuffs (JuLang / JuFeng) from the own ship | 0.70 tree l.6568 |
| Reserving Cannon Hit (XLPJ) | active, 300 SP, CD 600 s: the next volley does 200 % / 300 % | **no** | The next broadside (NPC or player target) does 200 / 300 %, then the reservation is spent. Bots use it before a broadside | 0.70 tree l.6760 |
| Salvo (QS) | active, 100 SP, CD 180 s, 30 s: hit +10 | yes (BF2001 +10) | - | 0.70 tree l.6650 |
| Potshot (LS) | active, 200 SP, CD 120 s, 20 s: up to 8 targets, 30-70 % | yes for NPC ships; player ships are never extra targets | - (PvP spread left open) | 0.70 tree l.6815; RouteMechanicsTests |
| Mine Delay (SLYS) | active, 100 SP, CD 60 s: timed mines wait 60 s more | yes | - | 0.70 tree l.8236 |
| Commander (ZHG) | team, 100 SP, 900 s: a 20/40/60 % chance to resist sea debuffs | **wrong**: 2/4/6 % | 20 % a level | 0.70 tree l.6594 |
| Strengthen Sail / Ship's Hull / Sailor (FQH / CTQH / SSQH) | team, 100 SP, 900 s: sail / hull / sailor damage -3 % a level | yes; party medic bots cast them | - | 0.70 trees l.8634 / 8651 / 8668 |
| Strengthen All (QMQH) | team, 100 SP, 900 s: hull, sail and sailors -5 %; needs "Level 5 Sailor Enhancement" | effect yes; **no prerequisite** (the name is not a title) | Needs Strengthen Sailor 5 (requirement aliases in `WorkStuntCatalog`). Aim's "Strengthen Defense" and Reserving Cannon Hit's double-spaced / "Armor" names now resolve too | 0.70 tree l.8685 |
| Repair / Reinforcement / Sacrifice (QX / ZY / XS) | team transfers of hull and sail / sailors | yes (PartyExpeditionTests) | - | 0.70 trees |
| Trajectory Research, Cannon Frame Improvement, Powder Knowledge, Loading Training, Rapid Firing, Aim, Splash Attack (DDYJ, PJGL, HYZS, ZTXL, PHJX, MZJ, JS) | passives: range, arc, hit, reload, Potshot cooldown, Potshot under way, splash radius | yes | - | 0.70 trees |
| Canister / Armour Piercing / Chain Canister Ball Knowledge (DMSJ, SXSJ, WGSJ) | passives: accident chance +10..50 % | yes; but **Chain Canister level 2 was 10 %** (the 0.70 tree repeats the level 1 line) | Level 2 = 20 % (the pattern of the two sibling stunts) | 0.70 tree l.6732 [estimate for level 2] |
| Additional Armor, Compound Sail, Medical Room, Underwater Armor, Waterproof Cabin, Dodge (EWZJ, FHF, YLS, SXZJ, SMC, HB) | passives: hull / sail / sailor / ram / mine damage taken down, dodge | yes | - | 0.70 trees |
| Lengthens Pothook, Greek Fire, Raid, Tough Defense (GGZY, XLH, TJ, JIANSHOU) | passives: grapple reach, fire thrower, boarding | yes | - | 0.70 trees |
| Rapidly Lay Mines, Enhanced Water Mines, Shock Wave (KSBL, QHSL, CJB) | passives: mines | yes | - | 0.70 trees |
| Speed Acceleration, Strengthens Chase (QHQS, QHZJ) | passives: Full speed / Pursuit | yes | - | 0.70 trees |
| Damage Control (SGZS) | passive: sea debuff resistance 20..100 % | yes (5 levels on every route) | - (0.70 caps it at 3 on routes 3 and 4 and at 2 on route 5; the catalogue keeps one tree per stunt, left open) | 0.70 trees |
| First-aid Master, Repair Master (JJDS, XLDS) | passives: medic and repair kits | yes | - | 0.70 trees |
| Strengthens Defense (QHJB) | passive in the sea tree, raises the land Guard shield | yes (as written) | - | 0.70 tree l.6801 |

## Play-mode check (2026-12-17, editor on a local server)

Iron Wall, Long Shot, Maneuverability, Protective Netting and Powerful Cast were cast at sea in Athens Offshore. Their 0.70
icons BF2007, BF2002, BF2010, BF2009 and BF2008 showed in the buff bar. Iron Wall wore off after 15 s ("Iron Wall has worn off"),
and the others counted down from 30 s. Combat repairing printed "Your carpenters repair the hull under way and mend the
sails." and the hull rose. Screenshot: `audit-shots/sea-stunts/play-mode-buffbar-ironwall-longshot-maneuverability-netting-cast.png`
(outside the repository).

## Left open

- Damage Control, Emergency Solution and Cannon Attack Technique have different highest levels and requirements on each route
  in 0.70. The catalogue keeps one definition per stunt: route 1's tree, or the lowest-numbered one.
- Potshot's extra targets are NPC ships only. The 0.70 text says "8 targets", but does not say whether players count.
- Pursuit's "+1 notoriety on a blue player" is from 2005-07 research [medium]. It is not done.
- Urgent Repair has 10 levels here. The 2007 research has it as a one-level ultimate.
- Bots: the sea bots use Alert, Pursuit, Full speed, Ramming, Grappling, both repairs, Iron Wall, Maneuverability, Long Shot and
  Reserving Cannon Hit. Party medics cast the team stunts. Emergency Solution needs the bot to see its own accident icons, so it
  is not used yet.
