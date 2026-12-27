# Pets (0.70)

Pets as Voyage Century Online 0.70 had them, rebuilt from the pet research
(`data/game/research-070/RESEARCH_SUMMARY_PETS.md`, `RESEARCH_REPORT_PETS.md`, the `pet_*.csv` files) and the 0.70 client.
Data: `data/game/pets.json` (every number carries its source there too). Code: `Data/PetCatalog.cs`,
`Sessions/ClientSession.Pets.cs` (whistle, care, window), `ClientSession.PetTaming.cs`, `ClientSession.PetSkills.cs`,
`ClientSession.PetCombat.cs`, `Commands/Commands/PetCommands.cs`; bots `OpenVCO.Bots/Behaviours/PetBehaviours.cs` and
`Population/ActivitySimulator.Pets.cs`; Unity client `Assets/OpenVCO/Runtime/UI/Panels/PetPanels070.cs` and the pet bar in
`Feeds070Panels.cs`. Tests: `PetTests`, `BotPetTests`.

## Choosing one ruleset

The editions disagree (rates, death penalties, EXP curve, trading). The research warns not to merge them into a
"verified 0.70" set, so OpenVCO takes **one** edition per question, in this order, and never mixes two numbers that
contradict each other:

1. **[client]** the 0.70 install: names, items, slots, skill tooltips (`Suspend.ini`, `suspend_goods.ini`,
   `namelist.idres`, `dlgPet.xml`, `dlgPetShortCut.xml`, `AutoRecover.ini`, the Pet Merchant minimap markers, the client
   guide's 18 tame places). It wins whenever it says something.
2. **[IGG 2008]** the IGG English pet guide (archived 2008-04-04) and IGG Pet Basics (2008-11-05): the closest English
   source to the 0.70 era (the task's "IGG English 2008-2009 first"; the 2009 guide only covers the second-generation pets).
3. **[IGG 2007]** the IGG introduction to the pet system (2007-01-23) and the VKen85 FAQ (2007-02-08), only where 2008 is silent.
4. **[Snail 2006]** the hhsj.17173.com guide, only for the capture time (no English source gives one).
5. **[estimate]** everything else, kept slow (AGENTS.md: a slow 2007 journey).

The 2007 and 2008 EXP rules agree (1 EXP a minute, next level = level x 12 + 6, cap 100); 2008's "about 43 days to 100" is
the same rule with breaks, so no conflict is left there. Where 2007 and 2008 differ on care rates, 2008 is used throughout.

## Obtaining a pet: taming

| Rule | Value | Source |
|---|---|---|
| Where | the client guide's 18 target/location pairs; 3 marked animals per place, named "Tamable <species>" (passive, do not fight back) | [client] places; count [estimate] |
| Respawn of a tamed animal | 30-60 min | [estimate] (the "hourly" in the brief has no source) |
| Capture item | the species family's favourite food, "The food in <family>'s favor" (8 foods) | [client] names; use as capture item [IGG 2007] |
| Where it is sold | the four Pet Merchants of the minimaps (Seville, Athens, Cape Town port, Zhigu port), 10 silver | [client] markers `petnpc01`; price [estimate] |
| How | right-click the food: the cursor becomes the food; click a tamable animal within 10 m | [client] `UseTo` with a target; range [estimate] |
| Stand still | 60 s cast bar; moving more than 0.5 m or being hit breaks it ("Don't move when you arrest the monster, otherwise your pet catching would fail.") | time [Snail 2006]; text [IGG 2007] |
| Chance | tier 1 80 %, 2 70 %, 3 60 %, 4 50 %, 5 40 % | [estimate] |
| Failure | the food is used up, "<species> breaks free." / "You moved: the capture failed." / wrong food "does not care for that food" | [estimate] wording after pet_texts |
| Success | the animal leaves the place, a whistle of the species (`IDName_call0010-0190`) with the pet inside goes into the bag | [IGG 2007] |

The old placeholder (an NPC that handed everyone pet 3201003) is gone; the NPC's "About pets" line now explains taming.

### Species

The 18 tame places of the client guide: Hare, Pheasant, Red Fox (tier 1; the Red Fox in the Athens suburb), Jackal, Gray
Wolf, Wild Wolf, Wild Boar, Killer Bee, Brown Bear (tier 2), Grizzly, Black Bear, Darkwing Bat, Fox Bat (tier 3),
Hard-shelled and Giant Tarantula (tier 4), Grained, White and Skewbald Tiger (tier 5). Names, places and whistles
[client]; models: the monster model of the same creature [client]; tiers and base stats (HP 120-400, attack 8-40 by tier)
[estimate] — no source gives per-species base stats for these pets.

**Left out**, with the reason (`pets.json` LeftOut):

* The four premium pets of the August 2009 guide (Shadow Reaper, Hell Wolf, Ice Fairy, Flaming Urus) and their
  `Newwhistle`, `newpetskill` and `NewFood` items: IGG sold them in the 2009 item mall, after 0.70; nothing shows them
  obtainable in 0.70.
* Taming sticks (`petactive003-010`, 2x-20x pet EXP): item-mall boosters, against the slow journey.
* Bloodlines (`PetArm8001/8002`, client text: a chance to learn extra skills): they open the common/exclusive extra
  slots that only the second-generation pets use, so with those pets out they would do nothing.
* Christmas elk and the later dogs/cats (`IDName_Pet0410-0690`): event/later pets with no tame place in 0.70.

## Growth

| Rule | Value | Source |
|---|---|---|
| EXP while out | 1 a minute | [IGG 2008] = [IGG 2007] |
| EXP from fights | per second of fighting: clamp((monster kill EXP + 1000) / 250 - pet level, 0, 5) | [IGG 2008] |
| Next level | level x 12 + 6, cap 100 | [IGG 2008] = [IGG 2007] |
| Level up | +10 loyalty | [IGG 2008] |
| Growth per level | HP +40..52, attack / defence / hit / dodge +0..4 (rolled once per pet when tamed) | ranges [IGG 2008] approximated; roll [estimate] |

## Care

| Rule | Value | Source |
|---|---|---|
| Satiation | -1 a minute while out; one food +1 (feed within 10 m); 70-100 full, 50-69 normal, 0-49 hungry | [IGG 2008] |
| Satiation effects | full: attack 120 %, defence 90 %; hungry: attack 80 %, defence 80 % | [IGG 2008] |
| Loyalty | +1 per 30 min full, -1 per 5 min hungry; +10 a level; 0 = the pet runs away and its whistle is useless | [IGG 2007] rates; run-away [client] tooltip |
| Health (not HP) | -1 per 15 min out; 60-100 healthy, 30-59 sick (60 % speed), 1-29 weak (30 % speed) | [IGG 2008]; labels [client] |
| Death | HP or health 0: -12 loyalty, cannot be called for 5 minutes; HP comes back 1 per 3 s | [IGG 2008] (= [IGG 2007] for the 12) |
| Foods | the family's capture food for every species; meat (`IDName00004621`) also for canines, cats, bears and pigs | [estimate] |
| First-aid kits | `IDName_Vet0010/20/30`: health +10/20/30 | [client] items; +10 [IGG 2008], others [estimate] |
| Medicines | `petmedicine001` health +10, `002-004` HP +250/750/1250, `005` loyalty +5 | [client] tooltips |
| Auto recover | dlgPetRecover: feed below 12 satiation, a kit below 64 health (defaults) | [client] `AutoRecover.ini` |

## Skills

| Skill | Effect | Source |
|---|---|---|
| Frenzy (`1*Pet_A`, book `Pet_SB0010`) | attacks enemies within 10 m for 20 min; 20 min cooldown | [client] Suspend.ini |
| Alert (`1*Pet_D`, `Pet_SB0020`) | attacks what attacks the owner within 10 m for 20 min; 20 min cooldown; Frenzy and Alert replace each other | [client]; exclusion [estimate] |
| Yelling L1-3 (`2*Hanhua&1-3`, `Pet_SB0030-0032`) | while the owner keeps a stall: the first 1/3/5 item names and the stall place in the city channel every 20 min | [client] |
| Treasure Hunting L1-5 (`3*tanbao&1-5`, `Pet_SB0040-0044`) | within 10 yards of a treasure spot, 30-70 % to find it; 5 min cooldown | [client] |
| Sense (`4*ganying`, `Pet_SB0050`) | name a player, go to him; 12 h cooldown | [client] |

A skill book is learned by right-clicking it with the pet out; a level needs the level below. Skills can be forgotten
(`csForgetPetSkill`). The four auto slots of the pet bar (`csAddAutoSkill key slot` / `csRemoveAutoSkill slot`) use a
ready skill on their own. Book prices [estimate].

## Equipment and the pet bag

The five client categories in the dlgPet cells: collar (PetEquip0, `PetArm0xxx`), leash (1, `PetArm23xx/26xx`),
nameplate (2, `PetArm4xxx`), blood certificate (3, bloodlines: left out), foot ring (4, `PetArm6xxx`) [client names and
cells]. Stats, level needs and prices [estimate]; the normal grades are sold by the Pet Merchants up to pet level 40, the
better grades and the higher pieces are neither sold nor dropped (backlog). The article carries what it gives (property
`PetGear`: cell, pet level, HP, attack, defence, hit, dodge) for its tooltip, and `scPetInfo` tells the pet window the
gear's part of each value, shown in green below the total (Soldier96, 2026-12-26: "pet equipment gives no stats"). Right-click a piece with the pet out to put it on; "The pet selected by the whistle is not fit
for the pet equipment." when the level is too low [client numtostring]. Pet Equipment Bag (`petpackage001`): +1 pet bag
slot up to 10 [client], the pet must be recalled first. The load in the pet window counts trade goods at their bag weight
(at most 0.5 each); no limit goes by it.

## Whistles and roster

Open **Interaction** from Instructions (Ctrl+A) and click the fox, or click the summoned pet or its photo.
Right-click a whistle in the backpack to register it. The server moves the complete item into the character's
roster, retaining the pet ID, rolled growth, name, skills, recovery settings, equipment and bag. Drag a portrait
to the hotbar to call or recall that pet by ID. Recall a pet and return the whistle to the backpack to trade it.
The bag must be empty before a whistle can be discarded or sold to a shop. The legacy `UseItem` path can
still summon a bag pet directly for 0.70 clients and bots.
An arrest recalls the pet, and none can be called in prison (docs/pvp.md, "Guards and prison").

The later BBO layout and interactions come from the supplied `UI/main/dlg/dlgPet.xml` and
`ini/window/numtostring.ini` section PetHelp. Ten places are shared across Land and Sea. Pet Merchants sell
additional places for 2,000 silver each, up to 36 [server estimate]. Quality uses the existing species tier.
Call a pet once to reveal its quality and growth. White marks the selection and gold marks the active pet.
Only one pet can be out. Land pets stay ashore and can fight under the existing 0.70 rules.
The additional combat modifiers have no source in the 0.70 rules and show zero for land pets.

BBO `ini/PetPhoto.ini` and `UI/lang/china/mapped/namelist.idres` identify Seawhistle001 and Seawhistle002.
Their model files refer to the 0.70 shark and dolphin models 3300011 and 3300014.
Pet Merchants sell the whistles for 50,000 silver each [server estimate]. Sea pets follow the ship and
gain experience with the same minute-based care as land pets. They eat meat or canine food [estimate].
They cannot fight, be attacked or use land equipment or land skill manuals.

## On the way behind its owner

The server moves a pet once a second (`ClientSession.PetCombat.StepPetTowards`): 6 m/s beyond 5 m, 3 m/s within, times its share by health (100, 60 or 30 %).
Behind an owner who runs faster than usual it runs 1.15 times his `LandRunSpeed`. It goes for the place its owner reaches within the next second. A wall or a fence
in between is gone round on the players' walk grid, leg by leg. A 0.70 client draws the legs as they come. The Unity client
(`World/PetGlide`) spreads each leg over 1.25 s, so the pet walks on evenly instead of running and standing by turns, picks walk
or run by the pace it is drawn at, and stays about 1 to 2 m behind its real place. When the pet goes for an enemy it is drawn at the server's own
speed from the first moment. Blows, reach and targets always count from the server's position.

## Window and bar (Unity client)

* **dlgPet** shows a rotating preview, attributes, growth, condition, survival time, EXP, equipment, skills,
  orders, name and recovery settings. Drop gear, food or books on the portrait. Right-click gear to take
  it off. Click a skill to use it or right-click to add it to the pet bar. The cross forgets a skill after
  confirmation. Open Pet bag for the 6×6 grid. Drop items there and right-click to take them out.
* **Pet bar** (dlgPetShortCut): HP, photo, the three order buttons and the four auto slots.
* **Portraits**: a pet is shown by its species' `Photo` (pet bar, roster, shortcut bar, target window, Codex), the whistle
  as an article by its own `Photo` in `Items`. 0.70's bar shows whatever number the server sends in the pet's Photo
  property; the original server's numbers are not known, so these are ours: the icon of the pet's model. A pet has the model of the wild creature of its name since the night of 2026-12-26 (the Gray Wolf
  灰狼 is the Coyote's kind, the Hard-shelled Tarantula has BBO's 3205162, 3 sightings), so no pet borrows a picture any more. Other players get
  the Photo too: without it a Jackal or a tiger of somebody else had an empty target frame (Soldier96). Until 2026-12-26 these four showed the whistle. Shortcuts saved as
  `<pet id>:<portrait>` are sent with today's portrait (`ShortcutName`).
* **Fit of the pet bar**: 0.70's own dlgPetShortCut.xml puts the 54 × 54 photo at x 22, but the opening of the frame
  (PetShotcut.tga) is x 20 to 73, so the picture lay 2 px over the gold rim on the right. The Unity client corrects this,
  draws the 50 × 50 portrait at its own size in the middle and uses 0.70's 50 × 4 health strip inside the rim.
* **Taming cursor**: `scUseTarget` turns the cursor into the item's icon (the Command Window click-switch) until a
  creature is clicked. The 0.70 client has no capture dialog, so the 60 s bar is drawn in code.

## Bots

See docs/bots.md "Pets". Playing bots tame, feed, dose, teach and order their pets with the same words a player sends;
the abstract tier tames and grows pets by the same rules so that a promoted bot has a sensible one.

## Open questions

The exact 0.70 capture chance, respawn, per-species base stats, equipment numbers and the original window/cursor art are
not documented anywhere found; they are the [estimate] lines above.
