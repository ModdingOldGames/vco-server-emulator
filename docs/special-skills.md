# Special skills (stunts): audit against the 0.70 client

Audit of 2026-12-11: every UniqueSkill (US_*) the server knows, checked against the 0.70 English client files
(Suspend.ini hover texts, ActGroup.ini, mainman.ani / mainwoman.ani, sound.ini, SpecialEffect.ini, OBJSTATE.INI) and the
research tables. Tags as elsewhere: [client] read from the 0.70 files, [research] research_2007 tables, [server] our own
choice, [estimate] a number nobody has documented.

## How a stunt looks in the original

- **Clip.** ActGroup.ini `[prior]` maps the wire action index to a code. Codes 309-313 (prior 82-86) are
  `skill<set>_1` .. `skill<set>_5` of the weapon's ActionSet (0 hands, 1 axe, 2 falchion, 4 sword, 5 pistol, 6 long gun); the
  clip number is the stunt number: skill4_1 Stab (one blow), skill4_3 Launch Stab (no blow), skill4_4 Sword Dance (four
  blows), skill1_1 / 1_3 / 1_4, skill5_1 Wounding Shot, skill5_3 Sniping (long aim, one shot), skill5_4 Kiss of Holy Gun
  (no shot) [client]. Code 324 (heal0) exists in ActGroup.ini but mainman.ani has no heal0 clip [client].
- **Effect and sound.** The clip's .ani events carry them: `t, n` is sound SE5000+n, `asub*` the hit sounds, and
  `zskill*` / `patNN` / `eftNN` / `z_*` are sound.ini sections with `point`, `effect`, `lifetime`, `random`; an effect
  name is a SpecialEffect.ini section (e.g. zskill4_4 -> sub_yyshine02) or a particle file; pat39 is gunfire,gunfire2 at
  gun1 [client]. So the server only has to play the right clip.
- **State icons.** The stance stunts set a property (IsUSSword3 ...) that OBJSTATE.INI `statelist` draws as a 32x32 icon
  right to left from x = right edge - 104, y 3, 35 px apart, 8 a row, 48 px rows, fading in (alpha_step 5 / alpha_delay 15),
  hover text from the Suspend.ini section of the same name [client, wn_3dwnd FUN_100f81f0 / FUN_100f70d0]. The same bar
  shows HealCondition / FreshCondition (potion recovery), ToxicCondition (poison), ExciteCondition, PK, supplies < 3 days,
  sailors short, overweight, rest, stall and the anti-wallow states. Only the player's own bar exists in the 0.70 files: the
  target frame has buff rows (SelectObjState.ini, table 10) but no property-state bar.
- **Heal number.** 3DA info "+N" with a colour; the client draws every floater in the INTERFACE bitmap font with the same
  rise (17 steps, 1.13 s, 80 px). The colour comes from the server; the 0.70 files do not hold the original value (red when
  none is sent). We send green 0x00ff00 [estimate: the user remembers a blue/green rising number].
- **Lasting effects.** SpecialEffect.ini [heal] / [toxic] / [excite] / [detox] (`f,<particles>,1,Point02`, loop=1) follow
  HealCondition / ToxicCondition / ExciteCondition [client].

## Table

SP costs: 0.70 Suspend.ini texts ("Costs 100 SP", ultimates "Costs 200 SP", Sniping "consumes 30 points of SP") [client].
Cooldowns are not in the client texts [server]. "Before" = server state before this audit.

| Key | Name | Kind | SP before -> after | Clip before -> after | Effect / sound | Mechanics | Status after |
|---|---|---|---|---|---|---|---|
| US_SWORD1 | Stab | land strike | 30 -> 100 | attack 307 -> skill4_1 | .ani events of skill4_1 | damage + Hit debuff | OK, seen in play mode |
| US_SWORD3 | Launch Stab | land stance | 30 -> 100 | none -> skill4_3 | clip events; state icon IsUSSword3 | state for StuntSeconds | OK, icon seen in play mode |
| US_SWORD4 | Sword Dance | land ultimate | 100 -> 200 | attack -> skill4_4 | zskill4_4 -> sub_yyshine02 + 4 blows | SwordDanceHits strikes | OK in code |
| US_FALCHION1 | Power Slash | land strike | 30 -> 100 | attack -> skill2_1 | clip events | damage + DF debuff | OK in code |
| US_FALCHION3 | Fury Slash | land stance | 30 -> 100 | none -> skill2_3 | clip events; state icon | state | OK in code |
| US_FALCHION4 | Soul of Sabre | land ultimate | 100 -> 200 | none -> skill2_4 | clip events; state icon | state | OK in code |
| US_AXE1 | Thunder Hack | land strike | 30 -> 100 | attack -> skill1_1 | clip events | damage + Dodge debuff | OK in code |
| US_AXE3 | Defensive Stance | land stance | 30 -> 100 | none -> skill1_3 | clip events; state icon | state | OK in code |
| US_AXE4 | Rage of God | land ultimate | 100 -> 200 | attack -> skill1_4 | clip events | ignores defence | OK in code (test) |
| US_SHOT1 | Wounding Shot | land strike | 30 -> 100 | attack -> skill5_1 | clip events (gunfire) | damage + hold | OK in code |
| US_SHOT3 | Sniping | land strike | 10 -> 30 | attack -> skill5_3 | pat gunfire events | bonus % per level | OK, seen in play mode (2 particle events fired) |
| US_SHOT4 | Kiss of Holy Gun | land ultimate | 100 -> 200 | none -> skill5_4 | clip events; state icon | state HolyGunSeconds | OK in code |
| US_HAND1-3, US_*2 | weapon passives | passive | - | - | - | passive bonuses | unchanged |
| US_ATTACK / US_CHASE / US_SPEEDUP | Alert / Pursuit / Full speed | sea stance | 100 (kept) | ship, no clip | MarineStrategy 1 / 2 / 3: effect model on the hull + sound (see "Sea stances" below) | stances; 30 + 5 s / 10 + 2 s / 10 + 2 s a level [client text] | client drew nothing before; now the 0.70 hull effects, plus a state icon (OpenVCO addition) |
| US_BUMP | Ramming | sea | 30 -> 100 | ship | ram hit | needs ram | OK in code |
| US_HOOK | Grappling | sea | 30 -> 100 | ship | hook | needs hook | OK in code |
| US_SHIPBUILDING3 | Combat repairing | sea | 100 | ship | green "+N" floaters | was "no effect yet"; now 0.5 % hull and sail/level every 2 s for 20 s [estimate] (1 % until 2026-12-17, halved: docs/research/bbo-wiki-crossref-skills.md; sails added by docs/research/sea-stunts-audit.md) | fixed, seen in play mode |
| US_FOUNDRY4 | Hammer | land | 100 | attack | "Stunned" / "Miss" floater | was "no effect yet"; now 20 % + 5 %/level, 3 s stun [estimate] | fixed, code only |
| US_SEWING3 / US_FOUNDRY3 | Rapid Repair: Clothes / Rapid Repair: Weapons (0.70: Rapid Repairing / Rapid Repair, one hover title and one picture; renamed 2026-12-26, a needle in the corner of the clothes one) | craft | 200 (kept) | - | - | repairs worn gear, all of it at every level; ready again after 300 s at level 1, 20 s less with each level, 120 s at level 10 [server: 0.70 promises "The higher the level is, the better the effect is" without a number]; skips articles the 0.70 client marks "This article is unrepairable" (suspend_goods.ini: the 40 base shop weapons, levels 1-10, and the 18 gathering/craft tools), so low-level shop gear cannot be repaired, as in 0.70 | checked 2026-12-12, unchanged. Two notes: the crafted variants of those weapons (e.g. High-level Cutlass) no longer copy Unrepairable since 2026-12-25, as the client does not mark them; Rapid Repairing and Armor Maintenance cover clothes and, since 2026-12-26, hats (kinds 3 and 4), as the period skill list says | OK |
| US_PLANTING3 | Harvesting | craft | 10 | harvest clip (301) | Pick Up window | was "no effect yet"; now harvests up to 1 + level ripe plants within 15 [estimate] at once (Suspend.ini "every upgrade can collect one more crop") | fixed, code + test (docs/audit-crafting.md) |
| US_SEWING4 | Split | craft | 100 | stunt clip | [Gain] lines | was "no effect yet"; now takes an outfit or hat apart: half of each recipe material, else its level's cloth [estimate] | fixed, code + test |
| US_SHIPBUILDING4 | Urgent Repair | sea, boarding fight | 100 [client text], cooldown 900 s [server] | - (no ActGroup, sound or SpecialEffect entry in 0.70) | green "+N" floaters | only while the ship is in a boarding fight: 30 s after grappling hooks fly, either way, player or NPC boarding party [server] (the NPC side opened only after the haul until 2026-12-17: docs/research/sea-stunts-audit.md); mends 5 % hull a second for 10 s (research_2007 sec3_stunts [high]), +0.5 % a level [estimate]; bots use it in that window below 60 % hull | fixed, code + test |
| US_STALL | Vendition | passive | - | - | booth window | StallSellMax / StallBuyMax = 4 + level (+1 to 10 while an Eloquence outfit is worn, Almanac 1.09), 18 places in all for both (Suspend.ini "you can sell or buy more kinds of items"; research sec3 "increases booth sell & buy slots" [high]; the step of 1 a level [estimate]); sent at world entry and when stunts change | fixed, code + test |
| US_MINING2 / US_LUMBER2 | Ore Study / Lumber Study | passive | - | - | "too low" message | a level-L ore or log needs the study at level L (Suspend.ini "increase collectable Ore Level, upgrade the Special Skill before mining Ores of higher Levels"; one level per level as Botany Study [estimate]); level 1 always open; population bots learn them and obey the gate | fixed, code + test |
| US_HALIEUTICS3 | Fishing Net Maintenance | passive | - | - | DFG of the net | fishing needs a net (0.70 suspend_goods.ini: Inferior Fishing Net, Fishing Net, High-level Fishing Net, "Necessity for fishing, unrepairable."); it works from the bag, wears 1 DFG a cast, DFG 200/500/1000 [estimate, as the other tools], catches up to level 3/7/any (vc.woniu 2008 [medium]); learning Fishing gives an Inferior net (17173 FAQ [high]); the shipyard item tab sells them (Inferior everywhere, the others from yard tier 4/8 [estimate]); the stunt spares 5 % of casts a level (Suspend.ini; IGG GM 2007-12 [high]) | fixed, code + test |
| US_ALCHEMY4 | Poison | land | 100 | stunt clip | green damage floaters | was "no effect yet"; now uses one alchemy poison, 5 blows of (5 + Alchemy/2) x level to every enemy within 8 of the target [estimate] | fixed, code + test |
| US_ALCHEMY2 / US_SHIPBUILDING2 | Optimize refine / Optimized Manufacture | passive | - | - | - | were not applied; now +1 % compose success a level [client text / estimate] | fixed, code + test |
| US_HEAL | Healing | passive | - | - | heal floater | potion pulses +1 HP/SP a second a level (IGG v4 [high]); Suspend.ini says "effective time longer" instead: kept the sourced pulse; healing others through the Command window's medicine grid (`UseUniqueSkill <stunt> <view> <index>`) is not in our client or server | partly open |
| US_TOXIC | Poisoning | passive | - | - | - | Suspend.ini "the effective time of antidotes and poisons will last longer": the Poison stunt deals 10 % more blows a level (5 -> 10 at 10) [estimate]; an antidote that cured keeps new poison off for 10 s a level [estimate] | fixed, code + test |
| US_EXCITE | Blood Rage | passive | - | - | buff icon time | Incitantia last +10 s a level (research sec3 "10s/lv" [medium]) | fixed, code + test (0.70 data only: the 1.21 buff table has no Incitantia) |
| US_TRADE / US_NEGOTIATE | Purchasing / Negotiation | passive | - | - | - | Purchasing: goods level up to the stunt level (MayTrade); Negotiation: smaller pirate bribe a level (SeaWorld.Encounters) — both as described | checked 2026-12-12, OK |
| WORK_USKILL_* | route actives | route | server values | see docs/sea-combat.md, docs/buffs.md | - | - | not re-checked in play mode |

Heal floater: lasting potions (PulsePotions) now show "+N" on every pulse, instant potions as before; both through
ShowHeal (self as object 1, others by object id) in HealColour.

## Sea stances: Alert, Pursuit, Full speed (2026-12-12)

User report: in the sailing video (Pursuit and Alert in Athens Offshore, Full speed on the world map) no effect played and no
status icon showed. Checked against the 0.70 client:

- **The wire.** The server sets the ship property `MarineStrategy` (1 Alert, 2 Pursuit, 3 Full speed, 0 none) for the own
  ship and for everyone who sees it, and in the ship's appearance for newcomers (ClientSession.Rules SendSeaStance,
  ClientSession.Scene ShipProperties). Unchanged; now covered by `SailingStuntTests`.
- **The effect [client, GameProj.dll RE].** FUN_1007d730 is called with MarineStrategy from the property handlers of the
  three sea ship classes DSeaRole (own ship), DSeaPlayer (other players) and DSeaNPC (factory names at 0x100ff8f4..): it
  frees the old model and loads 1 `resource\models\jiebei.drm` (31 frames: the dunPai shield planes, metal03), 2
  `zhuiji.drm` (40 frames: zt-glow streaks), 3 `quansu.drm` (49 frames: zt-pt planes), all at 30 fps with
  "motiveblend", and plays sound 0x117 / 0x116 / 0x115 = SE5279 / SE5278 / SE5277 (soundlist.ini: 5271_1 / 5270_1 /
  5269_1.wav, "act"). Every frame the model is placed at the hull's "halo" label (matrix kept at +0x5088 when the hull
  labels are read) times the ship's matrix, scaled by shipinfo.ini ShipSize (+0x504c), and its clip time wraps (loops)
  for as long as the stance lasts. 0 removes it.
- **World map.** The world-map ships are the DOcean* classes (0x1fc bytes; the sea classes are 0x642c-0x6840): no
  MarineStrategy code, no effect. Full speed on the world map shows nothing in 0.70 either; the speed itself is the only
  sign there.
- **Status icon.** None in 0.70: objstate.ini `statelist` has no stance entry, Buffs.ini has no row, and neither
  wn_3dwnd.dll nor UILogic_Main.dll reads MarineStrategy. Suspend.ini has only the stunts' skill hover texts.
- **Not ported:** FUN_1007d4.. also turns two parts of one ship type (object type 4: +0x4e5c up to 1.57 rad under
  Pursuit / Full speed, +0x4e74 0.5 rad otherwise) [client, meaning of the parts unknown].

| Stunt | 0.70 effect | 0.70 icon | OpenVCO now |
|---|---|---|---|
| Alert (US_ATTACK) | jiebei.drm on the hull + SE5279, offshore / high seas, own and others' ships | none | effect and sound as 0.70; state icon (addition) |
| Pursuit (US_CHASE) | zhuiji.drm + SE5278, same | none | same |
| Full speed (US_SPEEDUP) | quansu.drm + SE5277 in the sea scenes; nothing on the world map | none | same; on the world map icon only |
| Ramming / Grappling (US_BUMP / US_HOOK) | Bumping 1 / 2 -> zhuangji1 / 2.drm, the grapple state -> buhuo.drm (same code family) | Bumping is in statelist | not touched here (other work in progress) |
| Combat repairing / Urgent Repair | no model, no icon (no ActGroup, sound or effect entry) | none | unchanged: green "+N" floaters |

Client (OpenVCO2007Client): `World/Sea/ShipStrategyFx.cs` (the hull effect and sound; any ShipView, so own, other
players' and NPC ships), `World/DrmEffect.cs` (loop option), `Rendering/ShipFactory.cs` (ShipModel.Halo anchor at the
"halo" label, ShipSize from shipinfo.ini).

DrmEffect alpha: the eight jiebei.drm shields have no diffuse or transparency track; their one diffuse value has alpha 0
(transparency 1.0), so taken as the texture factor they never showed. Meshes of that kind (only jiebei and the ship effects
2700003 / 2700004 in resource\models) are now drawn at full strength [approx: the GameProj call that sets the factor is
not decoded]. Every animated track and the other static values (buhuo, zhuangji 0x7f / 0.5, tx07 0xff / 0.0) keep
alpha = 1 - transparency, which their values match (0.35 -> 165, 0.4 -> 153, 0.3 -> 178).

**OpenVCO addition (not in 0.70): stance icon.** `UI/StateIcons.cs` shows the own ship's stance in the state icon row
left of the portrait: the stunt's own 0.70 picture (skilllphoto.ini USKILL_ATTACK / CHASE / SPEEDUP), its Suspend.ini
hover text plus the seconds left, and a countdown under the icon. The time is the 0.70 duration of the stunt (Suspend.ini:
Alert 30 s + 5 s a level, Pursuit and Full speed 10 s + 2 s a level) at the level in the UniqueSkill table, counted from
when MarineStrategy turned on; it disappears when the server clears the stance. Own ship only (the 0.70 target frame has
no property-state bar).

### Play-mode check (2026-12-12, editor, local server 3540/3541, Athens Offshore)

Screenshots in `<workspace>/audit-shots/sailing-stunts/`:

- `00-before-fix-alert-shield-invisible.png`: Alert on, the shield meshes in place but at alpha 0 (the bug above).
- `06-alert-shield-own-ship.png`, `07-own-alert-wide.png`: Alert on the own ship, the eight shields circling the hull
  and the stance icon with its countdown.
- `04-alert-icon-tooltip.png`: the icon's hover text (Suspend.ini Alert text plus "32 s left").
- `08-buddy-fullspeed.png`: another player's ship (second client) under Full speed: the blue quansu.drm rings.
- `09-buddy-pursuit-prop.png`: the same ship with MarineStrategy 2 (set with /prop, because Pursuit needs a target): the
  orange zhuiji.drm rings.
- `10-own-fullspeed-icon-tooltip.png`: Full speed on the own ship with the icon and its hover text.

Not checked in game: the stance sounds (no audio capture), Full speed on the world map (code only: the world-map ship has
no ShipView, so no effect, as in 0.70), NPC ships. The BBO sandbox comparison was not run (it needs foreground input and
the shared desktop was in use for recordings); the 0.70 behaviour above comes from the GameProj.dll code.

## Play-mode check (2026-12-11, editor, local server with these changes)

- Stab next to a Bellwether: SP 100 -> 5 after the stunt, the sword clip with its streak effect (first .ani particle event).
- Launch Stab: the stance icon appeared left of the portrait.
- Lasting healing potion while poisoned: green "+8" / "+4" floaters every pulse, heal sparkles, HealCondition icon left of the
  portrait.
- Sniping with a pistol: the skill5_3 clip, two particle events, damage "-38" and "Miss" numbers.
- Combat repairing offshore with the hull at 150/400: "Your carpenters repair the hull under way.", green "+12" every 2 s.
- Not checked visually: Sword Dance, the falchion and axe stunts, Holy Gun, Hammer, Ramming / Grappling. The character
  did not turn to face the target during Sniping; that is the facing code, not the stunt.
