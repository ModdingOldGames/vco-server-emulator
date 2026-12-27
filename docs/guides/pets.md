---
id: pets
title: Pets
category: Extras
order: 190
related: [guide:land-combat, guide:treasure-maps, guide:trading, guide:sailing]
summary: Taming a pet with its favourite food, the whistle and roster, feeding and loyalty, levels and growth, pet skills, gear, combat and sea pets.
---

# Pets

A pet is a wild animal you tamed yourself. It follows you, fights beside you, grows with you over many hours, and can
learn a few useful tricks: guarding you, crying your stall's wares, sniffing out buried treasure. No NPC gives or sells
a land pet: you tame it (only the two sea pets are bought).

In short:

1. Buy the right **capture food** from a Pet Merchant.
2. Find a **Tamable** animal of that kind at its tame place and use the food on it. Stand still for a minute.
3. The animal's **whistle** lands in your bag. Right-click it to add the pet to your roster, then press **Call** in the
   pet window (**Recall** sends it back).
4. Keep it **fed** while it is out. A hungry pet grows disloyal; a pet with no loyalty left runs away for good.

## The Pet Merchants

Four Pet Merchants sell capture foods, first-aid kits and medicines, skill books, gear, extra roster places and the two
sea pet whistles.

<!-- gen:pets-merchants -->
| City | Merchant | Scene |
|---|---|---|
| Seville | [[npc:160\|Pet Merchant]] | [[scene:1012001\|Seville City]] |
| Athens | [[npc:161\|Pet Merchant]] | [[scene:1024001\|Athens City]] |
| Cape Town | [[npc:162\|Pet Merchant]] | [[scene:1041002\|Cape Town Dock]] |
| Zhigu | [[npc:163\|Pet Merchant]] | [[scene:1057002\|Zhigu Port]] |
<!-- /gen -->

![A Pet Merchant's wares](shot:pets-pet-merchant.png)

## Taming a pet

Each kind of tamable animal lives at one tame place, where three specially marked animals called **Tamable <species>**
wander. They never attack first, but they strike back when attacked. Each kind eats one family's food: the "food in canine' favor" for foxes, jackals and
wolves, and so on.

1. Buy that family's capture food from a Pet Merchant.
2. Free one slot in your bag for the whistle.
3. Right-click the food: the cursor turns into the food. Click the tamable animal from within 10 m. A click that lands
   on a wild animal next to it (or on the ground) goes to the nearest tamable animal that wants that food within 3 m.
4. The capture bar runs for 60 seconds *(guide)*. **Do not move**: stepping away, being attacked, dying, or the animal
   being killed by someone else breaks the capture. Nobody else can capture the same animal meanwhile, though anyone
   may attack it.
5. At the end the species' chance decides. Either way the food is used up.

On success the animal leaves its tame place (it comes back after a while) and its whistle, with your new pet inside,
goes into your bag. The wrong food is refused and not used up.

<!-- gen:pets-species -->
| Species | Tame place | Wild level | Tier | Capture chance | Capture food | Also eats meat | Base HP / Attack / Defence / Hit / Dodge |
|---|---|---|---|---|---|---|---|
| [[monster:109000\|Hare]] | [[scene:1030999\|Beirut Suburb]] | 0 | 1 | 80 % | [[item:IDName_feed0050\|The food in rabbits' favor]] | no | 120 / 8 / 4 / 80 / 10 |
| [[monster:109010\|Pheasant]] | [[scene:1032999\|Alexander Suburb]] | 1 | 1 | 80 % | [[item:IDName_feed0030\|The food in birds' favor]] | no | 120 / 8 / 4 / 80 / 10 |
| [[monster:109020\|Red Fox]] | [[scene:1024999\|Athens Suburb]] | 1 | 1 | 80 % | [[item:IDName_feed0040\|The food in canine' favor]] | yes | 120 / 8 / 4 / 80 / 10 |
| [[monster:109030\|Jackal]] | [[scene:1501001\|Sardinia]] | 15 | 2 | 70 % | [[item:IDName_feed0040\|The food in canine' favor]] | yes | 160 / 12 / 6 / 90 / 14 |
| [[monster:109040\|Gray Wolf]] | [[scene:1506001\|Cyprus Island]] | 15 | 2 | 70 % | [[item:IDName_feed0040\|The food in canine' favor]] | yes | 160 / 12 / 6 / 90 / 14 |
| [[monster:109050\|Wild Wolf]] | [[scene:1507001\|Lemnos Isle]] | 15 | 2 | 70 % | [[item:IDName_feed0040\|The food in canine' favor]] | yes | 160 / 12 / 6 / 90 / 14 |
| [[monster:109060\|Wild Boar]] | [[scene:1508001\|Sicily Island Inland]] | 20 | 2 | 70 % | [[item:IDName_feed0070\|The food in pigs' favor]] | yes | 160 / 12 / 6 / 90 / 14 |
| [[monster:109070\|Killer Bee]] | [[scene:1508008\|Sicily Caves]] | 20 | 2 | 70 % | [[item:IDName_feed0010\|The food in worms' favor]] | no | 160 / 12 / 6 / 90 / 14 |
| [[monster:109080\|Grizzly]] | [[scene:1508011\|Mallorca Inland]] | 32 | 3 | 60 % | [[item:IDName_feed0060\|The food in bears' favor]] | yes | 200 / 16 / 8 / 100 / 18 |
| [[monster:109090\|Brown Bear]] | [[scene:1004999\|Reykjavik Suburb]] | 20 | 2 | 70 % | [[item:IDName_feed0060\|The food in bears' favor]] | yes | 160 / 12 / 6 / 90 / 14 |
| [[monster:109100\|Black Bear]] | [[scene:1038020\|Goree Island Dungeon]] | 40 | 3 | 60 % | [[item:IDName_feed0060\|The food in bears' favor]] | yes | 200 / 16 / 8 / 100 / 18 |
| [[monster:109110\|Darkwing Bat]] | [[scene:1508018\|Mallorca Caves]] | 38 | 3 | 60 % | [[item:IDName_feed0080\|The food in bats' favor]] | no | 200 / 16 / 8 / 100 / 18 |
| [[monster:109120\|Fox Bat]] | [[scene:1051999\|Semarang Suburb]] | 41 | 3 | 60 % | [[item:IDName_feed0080\|The food in bats' favor]] | no | 200 / 16 / 8 / 100 / 18 |
| [[monster:109130\|Hard-shelled Tarantula]] | [[scene:1505006\|Second Floor of Crete Maze]] | 50 | 4 | 50 % | [[item:IDName_feed0010\|The food in worms' favor]] | no | 240 / 20 / 10 / 110 / 22 |
| [[monster:109140\|Giant Tarantula]] | [[scene:1505006\|Second Floor of Crete Maze]] | 50 | 4 | 50 % | [[item:IDName_feed0010\|The food in worms' favor]] | no | 240 / 20 / 10 / 110 / 22 |
| [[monster:109150\|Grained Tiger]] | [[scene:1503001\|Madagascar]] | 74 | 5 | 40 % | [[item:IDName_feed0020\|The food in felidi'favor]] | yes | 280 / 24 / 12 / 120 / 26 |
| [[monster:109160\|White Tiger]] | [[scene:1059999\|Jejudo Suburb]] | 74 | 5 | 40 % | [[item:IDName_feed0020\|The food in felidi'favor]] | yes | 280 / 24 / 12 / 120 / 26 |
| [[monster:109170\|Skewbald Tiger]] | [[scene:1058999\|Beijing Suburb]] | 74 | 5 | 40 % | [[item:IDName_feed0020\|The food in felidi'favor]] | yes | 280 / 24 / 12 / 120 / 26 |
<!-- /gen -->

Tame places and whistles are those of the 0.70 client's guide *(0.70)*. Capture chances, tiers and base attributes are
Reborn's own *(est.)*: no source gives them per species.

![Taming a Hare in the Beirut Suburb: stand still until the bar fills](shot:pets-taming.png)

## The whistle and the roster

A pet lives in its whistle. Right-click a whistle in your bag (or drag it onto the roster) to register the pet in the
pet window. Call it from there: the **Call** button or a right-click on its portrait; the same again recalls it. Drag
the portrait to your shortcut bar to call and recall it with one key. Only one pet can be out at a time, and calling
another sends the first one back.

- **Land pets stay ashore.** A land pet goes back into its whistle when you set sail, and cannot be called at sea.
- **The roster.** The pet window keeps a roster of your pets with room for 10, shared by land and sea pets. Each extra
  **Pet roster place** from a Pet Merchant adds one, up to 36 *(est.)*. A registered whistle no longer takes a bag
  slot; **Return whistle** in the pet window puts it back in your bag (recall the pet first), for example to trade it.
- **Trading a pet.** A whistle that leaves your bag takes its pet with it, name, level, skills and gear included.

## The pet window and the pet bar

Open the **pet window** with **Pet management** in the Instruction window (Ctrl+A), by clicking your pet, or by
clicking the portrait on the pet bar. It shows the pet's attributes and growth, satiation, health, loyalty, time out,
EXP, gear, skills and the roster. There you can rename it (**Change name**, up to 16 letters), give orders, set the automatic care, put
gear on and take it off (right-click a gear cell), and make it forget a skill.

While a pet is out, the **pet bar** shows its HP, its portrait, the Attack, Defend and Follow buttons and four automatic
skill slots. The pet window has all five orders.

| Order | What the pet does |
|---|---|
| Attack | Attacks your selected target: a monster, or a player you may attack yourself. With nothing selected, the nearest enemy within reach. |
| Defend | Follows you and strikes whatever attacks you or what you attack. |
| Follow | Follows you and fights only what attacks it. |
| Stop | Stays where it is and attacks any enemy that comes near. |
| Feed | Eats from your bag until full. |

The pet runs when it is more than 5 m from you and walks when closer *(guide)*. A pet sent too far (30 m) gives up the
chase and comes back *(est.)*.

![The pet window, with the pet bar below it](shot:pets-pet-window.png)

## Care: satiation, health and loyalty

A pet has three care values besides its HP. They only change while the pet is **out**: a pet resting in its whistle
does not get hungry.

<!-- gen:pets-care -->
| Rule | Value |
|---|---|
| A new pet | satiation 80, health 100, loyalty 60, level 1 |
| Satiation | -1 a minute out, -1 when recalled; one food +1; full 70-100, hungry below 50 |
| Full pet | attack 120 %, defence 90 %, +1 loyalty every 30 min out |
| Hungry pet | attack 80 %, defence 80 %, -1 loyalty every 5 min out |
| Health | -1 every 15 min out; 60-100 healthy, 30-59 sick (60 % speed), 1-29 weak (30 % speed); 0 = the pet dies |
| Loyalty | +10 each level; below 30 the pet ignores attack orders and skills; 0 = it runs away for good |
| HP | +1 every 3 s while out; full again on each level |
| EXP | 1 a minute out; next level = level x 12 + 6; highest level 100 |
| Battle EXP (each strike, every 2 s) | 2 x clamp((monster kill EXP + 1000) / 250 - pet level, 0, 5) |
| Growth per level (rolled once when tamed) | HP +40-52; attack, defence, hit, dodge +0-4 |
| Death (HP 0 or health 0) | -12 loyalty, cannot be called for 5 min |
| Taming | stand still 60 s within 10 m; a tamed animal returns after 30-60 min; 3 animals per tame place |
<!-- /gen -->

Care rules come from IGG's 2007-2008 pet guides *(guide)*; a new pet's starting values are Reborn's own *(est.)*.

- **Feeding.** Use the food on your pet (right-click the food, then click the pet), drop it on the pet's portrait in the
  pet window, or give the Feed order. Every
  pet eats its family's capture food; foxes, wolves, jackals, boars, bears and tigers also eat
  [[item:IDName00004621|Meat]], which monsters drop *(est.)*. One portion is one point of satiation, so a pet out for an
  hour eats about 60 portions.
- **Loyalty.** A well-fed pet slowly gains loyalty, a hungry one loses it fast, and each level brings 10. Below 30 the
  pet ignores your attack orders and will not use its skills. At 0 it **runs away for good** and its whistle disappears.
- **Health** is not HP. It wears down by one point every 15 minutes out. A sick pet moves slower; at 0 it dies.
- **Death.** When its HP or health reaches 0 the pet dies: it loses 12 loyalty and cannot be called for 5 minutes, then
  comes back with full HP. If the loss takes its loyalty to 0 it runs away.

### Pet goods, first aid and automatic care

<!-- gen:pets-goods -->
| Article | Effect | Price (silver) |
|---|---|---|
| [[item:Seawhistle001\|7-Sea Shark whistle]] | a sea pet: 7-Sea Shark | 50,000 |
| [[item:Seawhistle002\|Lively Dolphin whistle]] | a sea pet: Lively Dolphin | 50,000 |
| [[item:PetRosterSlot\|Pet roster place]] | +1 place in the pet roster | 2,000 |
| [[item:IDName_feed0010\|The food in worms' favor]] | capture food and feed of the insect family: satiation +1 | 10 |
| [[item:IDName_feed0020\|The food in felidi'favor]] | capture food and feed of the cat family: satiation +1 | 10 |
| [[item:IDName_feed0030\|The food in birds' favor]] | capture food and feed of the bird family: satiation +1 | 10 |
| [[item:IDName_feed0040\|The food in canine' favor]] | capture food and feed of the canine family: satiation +1 | 10 |
| [[item:IDName_feed0050\|The food in rabbits' favor]] | capture food and feed of the rabbit family: satiation +1 | 10 |
| [[item:IDName_feed0060\|The food in bears' favor]] | capture food and feed of the bear family: satiation +1 | 10 |
| [[item:IDName_feed0070\|The food in pigs' favor]] | capture food and feed of the pig family: satiation +1 | 10 |
| [[item:IDName_feed0080\|The food in bats' favor]] | capture food and feed of the bat family: satiation +1 | 10 |
| [[item:IDName_Vet0010\|Low-level pet first aid kit]] | health +10 | 300 |
| [[item:IDName_Vet0020\|Secondary pet first aid kit]] | health +20 | 600 |
| [[item:IDName_Vet0030\|High-level pet first aid kit]] | health +30 | 900 |
| [[item:petmedicine001\|Junior Life Cream]] | health +10 | 400 |
| [[item:petmedicine002\|Minor Recovery Pill]] | HP +250 | 200 |
| [[item:petmedicine003\|Medium Recovery Pill]] | HP +750 | 500 |
| [[item:petmedicine004\|Large Recovery Pill]] | HP +1,250 | 800 |
| [[item:petmedicine005\|Low-level Beast Training Paste]] | loyalty +5 | 1,000 |
| [[item:petpackage001\|Pet enlargement Bag]] | +1 pet bag slot | not sold |
<!-- /gen -->

Prices are Reborn's own *(est.)*; the effects are the 0.70 tooltips *(0.70)*.

- First-aid kits and medicines raising health or loyalty work on a pet at your side or on a resting one: drop the kit on
  the pet's portrait in the pet window. Right-clicked with no pet out, a kit treats the pet that needs it most. Recovery
  pills (HP) only work on the pet at your side.
- **Automatic care.** The **Auto recovery** button of the pet window sets three thresholds: feed below a satiation, use
  a kit below a health, use a recovery pill below a share of HP. Once a minute the pet then helps itself from your bag.
  A new pet starts with feeding below 12 % satiation and a kit below 64 % health; the pill threshold starts off (0).

## Levels and growth

A pet earns **1 EXP for every minute it is out**, and battle EXP while it fights. Each level needs
**level x 12 + 6** EXP, up to level 100 *(guide)*. Reaching a level heals the pet fully and adds 10 loyalty.

Battle EXP is paid for every strike (one every 2 seconds):
**battle EXP = 2 x B**, where **B = (monster kill EXP + 1000) / 250 - pet level**, rounded down and kept between 0 and 5
*(guide)*. Weak monsters stop teaching a pet anything after its first few levels; only monsters with a large kill EXP keep
paying.

<!-- gen:pets-levels 10 -->
| Level | EXP to the next level | Total EXP to reach the next level | Hours out at 1 EXP a minute |
|---|---|---|---|
| 1 | 18 | 18 | 0.3 |
| 10 | 126 | 720 | 12 |
| 20 | 246 | 2,640 | 44 |
| 30 | 366 | 5,760 | 96 |
| 40 | 486 | 10,080 | 168 |
| 50 | 606 | 15,600 | 260 |
| 60 | 726 | 22,320 | 372 |
| 70 | 846 | 30,240 | 504 |
| 80 | 966 | 39,360 | 656 |
| 90 | 1,086 | 49,680 | 828 |
| 99 | 1,194 | 59,994 | 999.9 |
<!-- /gen -->

A pet's attributes grow with its level:

- Max HP = base HP + (level - 1) x HP growth + gear
- Attack, defence, hit, dodge = base + (level - 1) x growth + gear
- A full pet fights at 120 % attack and 90 % defence; a hungry one at 80 % of both.

Each pet's growth is rolled once, when it is tamed: HP +40 to +52 a level, the other attributes +0 to +4 a level
*(guide; the roll is est.)*. Two pets of the same kind can therefore grow quite differently. The window shows a pet's
growth once it has been called the first time.

## Pet combat

A pet fights on land only. It strikes every 2 seconds with its own hit, attack and the target's defence. A monster the
pet strikes turns on the pet if nobody else holds its attention, and the pet strikes back at whatever hits it.

- Your pet's kills are yours: the silver, the kill EXP and the spoils go to you (or your team, as for your own kills).
- Your pet can attack a player only where you could attack him yourself ([[guide:pvp|PvP]]).
- Tamable animals are never attacked on the pet's own initiative.

![A tamed hare fighting a hedgehog](shot:pets-fighting.png)

## Pet skills

A pet learns skills from **skill books** sold by the Pet Merchants. Call the pet, then right-click the book (or drop it
on the pet's portrait). A higher
level of a skill needs the level below it and replaces it. A pet with less than 30 loyalty will not use its skills.

<!-- gen:pets-skills -->
| Skill | Skill book | Book price (silver) | Effect | Lasts | Usable again (after use) |
|---|---|---|---|---|---|
| Frenzy | [[item:Pet_SB0010\|Skill Manual of Pet in Frenzy]] | 8,000 | attacks enemies within 10 m on its own | 20 min | 40 min |
| Alert | [[item:Pet_SB0020\|Skill Manual of Pet on Alert]] | 8,000 | attacks enemies within 10 m that attack you | 20 min | 40 min |
| Yelling L1 | [[item:Pet_SB0030\|Level 1 Yelling Skill Manual]] | 3,000 | while your stall is open: names the first 1 article(s) and the stall's place in city chat, every 20 min | 20 min | 40 min |
| Yelling L2 | [[item:Pet_SB0031\|Level 2 Yelling Skill Manual]] | 9,000 | while your stall is open: names the first 3 article(s) and the stall's place in city chat, every 20 min | 20 min | 40 min |
| Yelling L3 | [[item:Pet_SB0032\|Level 3 Yelling Skill Manual]] | 20,000 | while your stall is open: names the first 5 article(s) and the stall's place in city chat, every 20 min | 20 min | 40 min |
| Treasure Hunting L1 | [[item:Pet_SB0040\|Level 1 Treasure Hunting Skill Manual]] | 3,000 | within 10 m of a treasure spot on one of your maps: 30 % to dig it up | - | 5 min |
| Treasure Hunting L2 | [[item:Pet_SB0041\|Level 2 Treasure Hunting Skill Manual]] | 6,000 | within 10 m of a treasure spot on one of your maps: 40 % to dig it up | - | 5 min |
| Treasure Hunting L3 | [[item:Pet_SB0042\|Level 3 Treasure Hunting Skill Manual]] | 12,000 | within 10 m of a treasure spot on one of your maps: 50 % to dig it up | - | 5 min |
| Treasure Hunting L4 | [[item:Pet_SB0043\|Level 4 Treasure Hunting Skill Manual]] | 20,000 | within 10 m of a treasure spot on one of your maps: 60 % to dig it up | - | 5 min |
| Treasure Hunting L5 | [[item:Pet_SB0044\|Level 5 Treasure Hunting Skill Manual]] | 30,000 | within 10 m of a treasure spot on one of your maps: 70 % to dig it up | - | 5 min |
| Sense | [[item:Pet_SB0050\|Sense Skill Manual]] | 50,000 | name a player: you are taken to him (both ashore, not in an instance) | - | 12 h |
<!-- /gen -->

Skills and their numbers are the 0.70 client's *(0.70)*; book prices are Reborn's own *(est.)*.

- **Frenzy** and **Alert** are moods: starting one ends the other.
- **Yelling** only works while your stall is open ([[guide:trading|Trading]]).
- **Treasure Hunting** looks for the treasure of a map you carry, near where the pet stands
  ([[guide:treasure-maps|Treasure maps]]). Failing still starts the 5 minute wait.
- **Sense** asks for a player's name and takes you straight to him. He must be ashore and not in an instance, and so must you.
- **Automatic skills.** Right-click a learned skill in the pet window to put it on one of the pet bar's four slots: the
  pet then uses it on its own whenever it is ready (Sense excepted). Right-click a slot to clear it.

## Pet gear

A pet wears up to four pieces. Call the pet and right-click the piece; the pet's level must reach the piece's. The piece
it wore before goes back to your bag. The article's tooltip says what it gives and from which pet level; the pet window
shows the gear's part in green below each value, which already contains it. A full pet makes more of its attack gear and
a little less of its defence gear.

<!-- gen:pets-equipment -->
| Cell | Pet level | Piece | Normal | Price (silver) | Good grade | Worn grade |
|---|---|---|---|---|---|---|
| Collar | 1 | [[item:PetArm0301\|Flax Collar]] | Defence +3 | 500 | Defence +4 | - |
| Collar | 10 | [[item:PetArm0302\|Cotton Collar]] | Defence +6 | 1,000 | Defence +7 | - |
| Collar | 20 | [[item:PetArm0303\|Shell Collar]] | Defence +9 | 1,500 | Defence +11 | - |
| Collar | 30 | [[item:PetArm0304\|Maple Collar]] | Defence +12 | 2,000 | Defence +14 | - |
| Collar | 40 | [[item:PetArm0305\|Flower Collar]] | Defence +15 | 2,500 | Defence +18 | - |
| Collar | 50 | [[item:PetArm0306\|Bead Collar]] | Defence +18 | not sold | Defence +22 | Defence +14 |
| Collar | 60 | [[item:PetArm0307\|Leopard Fur Collar]] | Defence +21 | not sold | Defence +25 | Defence +17 |
| Collar | 70 | [[item:PetArm0308\|Wooden Collar]] | Defence +24 | not sold | Defence +29 | Defence +19 |
| Collar | 80 | [[item:PetArm0309\|Thorn Collar]] | Defence +27 | not sold | Defence +32 | Defence +22 |
| Collar | 90 | [[item:PetArm0310\|Diamond Collar]] | Defence +30 | not sold | Defence +36 | Defence +24 |
| Leash | 1 | [[item:PetArm2301\|Green Chain]] | Attack +3 | 500 | Attack +4 | - |
| Leash | 10 | [[item:PetArm2302\|Bamboo Chain]] | Attack +6 | 1,000 | Attack +7 | - |
| Leash | 20 | [[item:PetArm2303\|Silver Chain]] | Attack +9 | 1,500 | Attack +11 | - |
| Leash | 30 | [[item:PetArm2304\|Bone Chain]] | Attack +12 | 2,000 | Attack +14 | - |
| Leash | 40 | [[item:PetArm2305\|Tiger Chain]] | Attack +15 | 2,500 | Attack +18 | - |
| Leash | 50 | [[item:PetArm2306\|Dragon Chain]] | Attack +18 | not sold | Attack +22 | - |
| Leash | 60 | [[item:PetArm2307\|Sky Chain]] | Attack +21 | not sold | Attack +25 | - |
| Leash | 70 | [[item:PetArm2308\|Eagle Chain]] | Attack +24 | not sold | Attack +29 | - |
| Leash | 80 | [[item:PetArm2309\|Howling Chain]] | Attack +27 | not sold | Attack +32 | - |
| Leash | 90 | [[item:PetArm2310\|Roaring Chain]] | Attack +30 | not sold | Attack +36 | - |
| Nameplate | 1 | [[item:PetArm4301\|Steel Nameplate]] | Max HP +40 | 500 | Max HP +48 | Max HP +32 |
| Nameplate | 10 | [[item:PetArm4302\|Shell Accessory]] | Max HP +80 | 1,000 | Max HP +96 | Max HP +64 |
| Nameplate | 20 | [[item:PetArm4303\|Iron Nameplate]] | Max HP +120 | 1,500 | Max HP +144 | Max HP +96 |
| Nameplate | 30 | [[item:PetArm4304\|Bronze Nameplate]] | Max HP +160 | 2,000 | Max HP +192 | Max HP +128 |
| Nameplate | 40 | [[item:PetArm4305\|Silver Accessory]] | Max HP +200 | 2,500 | Max HP +240 | Max HP +160 |
| Nameplate | 50 | [[item:PetArm4306\|Silver Nameplate]] | Max HP +240 | not sold | Max HP +288 | Max HP +192 |
| Nameplate | 60 | [[item:PetArm4307\|Symbol Nameplate]] | Max HP +280 | not sold | Max HP +336 | Max HP +224 |
| Nameplate | 70 | [[item:PetArm4308\|Golden Accessory]] | Max HP +320 | not sold | Max HP +384 | Max HP +256 |
| Nameplate | 80 | [[item:PetArm4309\|Delicate Accessory]] | Max HP +360 | not sold | Max HP +432 | Max HP +288 |
| Foot ring | 1 | [[item:PetArm6301\|Steel Foot Ring]] | Dodge +2, Hit +2 | 500 | Dodge +2, Hit +2 | - |
| Foot ring | 10 | [[item:PetArm6302\|Iron Foot Ring]] | Dodge +4, Hit +4 | 1,000 | Dodge +5, Hit +5 | - |
| Foot ring | 20 | [[item:PetArm6303\|Blue Foot Ring]] | Dodge +6, Hit +6 | 1,500 | Dodge +7, Hit +7 | - |
| Foot ring | 30 | [[item:PetArm6304\|Moon Foot Ring]] | Dodge +8, Hit +8 | 2,000 | Dodge +10, Hit +10 | - |
| Foot ring | 40 | [[item:PetArm6305\|Fringe Foot Ring]] | Dodge +10, Hit +10 | 2,500 | Dodge +12, Hit +12 | - |
| Foot ring | 50 | [[item:PetArm6306\|Wind Foot Ring]] | Dodge +12, Hit +12 | not sold | Dodge +14, Hit +14 | Dodge +10, Hit +10 |
| Foot ring | 60 | [[item:PetArm6307\|Rosy Foot Ring]] | Dodge +14, Hit +14 | not sold | Dodge +17, Hit +17 | Dodge +11, Hit +11 |
| Foot ring | 70 | [[item:PetArm6308\|Feather Foot Ring]] | Dodge +16, Hit +16 | not sold | Dodge +19, Hit +19 | Dodge +13, Hit +13 |
| Foot ring | 80 | [[item:PetArm6309\|Crescent Foot Ring]] | Dodge +18, Hit +18 | not sold | Dodge +22, Hit +22 | Dodge +14, Hit +14 |
| Foot ring | 90 | [[item:PetArm6310\|Snow Foot Ring]] | Dodge +20, Hit +20 | not sold | Dodge +24, Hit +24 | Dodge +16, Hit +16 |
<!-- /gen -->

Piece names and cells are the 0.70 client's *(0.70)*; bonuses, levels and prices are Reborn's own *(est.)*. The Pet
Merchants sell the Normal pieces up to pet level 40. The higher pieces and the Good and Worn grades are not sold and do
not drop anywhere yet.

## Sea pets

Two pets keep you company at sea: the **7-Sea Shark** and the **Lively Dolphin**. They are not tamed: the Pet Merchants
sell their whistles. Right-click a sea whistle to register a new sea pet in your roster (it needs a free place), then
call it at sea.

- A sea pet follows your ship, eats canine food or meat, and gains EXP by the minute like a land pet.
- It cannot fight, learn skills or wear gear, and it goes back into its whistle when you go ashore.

## Not in Reborn

- **The pet bag.** Pets had a small bag of their own, opened by Pet Enlargement Bags. Those bags were item-mall goods,
  so they are not sold and the pet bag stays locked.
- **Bloodlines.** The certificate cell of the pet window stays empty: bloodline certificates only served the
  second-generation pets, which are not in the game.
- **Second-generation pets** (Shadow Reaper, Hell Wolf, Ice Fairy, Flaming Urus) and their foods and skills: item-mall
  pets of 2009.
- **Taming sticks** (pet EXP boosters): item-mall goods.
- **Event and later pets** (the Christmas elk, dogs and cats) and the Ghost Bat: they have no tame place.
