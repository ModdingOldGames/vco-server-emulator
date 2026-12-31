# Pack animals

Status: being built (branch `packanimal`). The owner answered the open points on 2026-12-27; his answers stand first and win over
anything below that says otherwise.

## The owner's answers (2026-12-27)

1. **Donkey, mule and horse** all come in the first version.
2. "Mule and donkey look good", but the **stripes must go**, with a texture "at least as good as the horse ones". The packs "look very
   basic". The 3D session makes the coats, ears, tail and the real packs. Section 3a is the agreement with it.
3. **Up to 30 slots and load 300. Bought trade goods stay barred.** Yes.
4. **The bag is open everywhere**, also at sea, in instances and on expeditions. (Our proposal was to lock it there.)
5. **It comes along on expeditions**, and captains without one get a **lent donkey**.

What answer 4 means is worked out in section 5.

The order: a pack animal is bought from a vendor and re-uses existing animal models. It is separate from the pet and has its own
window and its own bag tab. Pack items, sewn or found, give it more slots and more load. It walks behind its owner and does not
clip with the pet.

How to read this page: **fact** = checked in the code or in the player's 0.70 files. **ours** = a number we chose. No number of
this system comes from 0.70 or BBO. We found no pack animal in the 0.70 files. BBO's creature files could not be read with our
tool, so nothing is known from there. Numbers marked *calculated* are not
measured in the game.

## 1. In short

- One pack animal walks with you on land. It has no level, no food, no fights, and it cannot die.
- Three animals: **Donkey**, **Mule**, **Horse**. All three can be drawn from models of the installed 0.70 client.
- Three places for pack items: saddle, side packs, top roll. Three sewn grades, one found grade.
- Bare donkey: 6 slots, load 60. Best horse: 30 slots, load 300. Goods on the animal weigh nothing on the captain.
- Goods on the animal are never lost. Its tab is open everywhere: ashore, at sea, in dungeons and on expeditions.
- Trade goods bought from a Trader stay barred, as they are from the bag today. So sea trade keeps its worth.
- The server never moves the animal. It only says who has which animal. The client draws it on its owner's trail.

## 2. What exists already (facts)

`Sessions/`, `Data/`, `Population/` and `Persistence/` lie in `src/VoyageCentury.Core/`. "Client" is the OpenVCO client repository.

### Load and slots

| Fact | Where |
|---|---|
| A captain carries 100, plus 5 for each level of four practice stunts (up to +200), plus worn load bonuses | `data/game/rules.json:98-99`, `Sessions/ClientSession.Rules.cs:299`, `Sessions/ClientSession.Skills.cs:146` |
| Over 90 % of that he can only walk. Bots always run | `rules.json:100`, `Sessions/ClientSession.Scene.cs:536, 571` |
| The sum takes every bag in `Character.Bags` except the ship's pages | `ClientSession.Rules.cs:299`, `ClientSession.ShipHold.cs:19` |
| The bots' records have a second copy of this sum | `Population/RecordProgress.cs`, `Load` and `LoadMax` (about line 320) |
| A crafting material weighs 1. Trade goods found as single pieces weigh at most 0.5 in the bag | `Data/ItemCatalog.cs:35-49` |
| Each bag tab has 18 slots and grows to 36. More slots do not raise the load | `Data/BagSpace.cs`, `src/OpenVCO.Protocol/ProtocolConstants.cs:194` |
| The warehouse has 18 slots and load 500; 10 more load cost 5,000 silver | `rules.json:563-566` |
| The 31 hull loads in the ship data run from 300 to 1,950 | `data/game/ships.json` |
| Trade goods from a Trader go to the ship's cabin, never to the bag | `docs/guides/trading.md:21` |

Materials pile up in one slot. So weight ends a gathering trip first, and slots matter for mixed loot.

### Pets, which stay as they are

| Fact | Where |
|---|---|
| The pet is an object of its own, id = owner + 100,000 | `Sessions/ClientSession.Pets.cs:18` |
| The server moves it once a second and tells everybody in the scene | `ClientSession.PetCombat.cs:114, 171, 224` |
| It stands about 2 m from its owner; after a door it appears at +1.5 / +1.5 m | `ClientSession.PetCombat.cs:114-135` |
| The client smooths its way | client `Assets/OpenVCO/Runtime/World/PetGlide.cs` |
| The pet window sends text commands and gets one text line back | `ClientSession.PetRoster.cs:36`, client `UI/Panels/PetPanels070.cs` |
| Pet Merchants stand in Seville, Athens, Cape Town and Zhigu | npc 160-163, scenes 1012001, 1024001, 1041002, 1057002 |

### Bag window and losses

- The 0.70 bag window has three tabs at x 16, 60 and 104, and a 9 x 4 grid (client `UI/Panels/InventoryPanel.cs`, `TabX070`).
- A monster that defeats you takes no goods. A player who defeats you gets one article from the Material or Item tab
  (`ClientSession.Pvp.cs:356`).
- No item view uses the ids 31, 32 or 34 today; 33 is taken (`ClientSession.FindBooth.cs:18`).
- The article keys OVR331 to OVR342 are free.

### Bots

- At most 20 bots are "full" bots with a body, plus the crowd round a player (`docs/bots.md:436, 561-563`). The rest of about
  1,000 are only simulated and draw nothing.
- A simulated bot goes to town to unload at 75 % of its load, or with 2 free slots left
  (`Population/ActivitySimulator.cs:28, 32, 1408-1412`).

## 3. Which animals exist

All files below were loaded and measured from the player's 0.70 install. **0.70 has no donkey, mule, camel, ox or llama
model.** 180 creature models and 24 larger props were looked at. "Camel" exists only as a name, in discoveries and as a trade good.

Sizes are width x height x length in metres. Pace is the speed at which the planted foot does not slide.

| Model | Animal | Size | Stand / walk / run | Back height / half width | Seen today |
|---|---|---|---|---|---|
| 3205096 | Zebra, the size of a donkey or mule | 0.60 x 1.80 x 2.9 | yes / 0.78 m/s / 3.82 m/s | 1.20 / 0.30 | Congo Jungle 1040999 |
| 3300023, object 1 only | Chestnut horse with halter and red saddle cloth, in front of a carriage | about 2.9 long | stand only | 1.64 / 0.30 | placed nowhere |
| 3320706 | Black and white cow | 0.65 x 1.29 x 2.62 | yes / 0.74 / 1.26 | 1.20 / 0.32 | placed nowhere |
| 3300026 | Reindeer | 1.17 x 2.03 x 2.37 | yes / 0.86 / run not measurable | 1.23 / 0.26 | suburbs 1024999, 1026999, 1030999, 1032999 |
| 3321501 | Elephant | 1.79 x 2.35 x 4.54 | yes / 1.04 / 2.48 | 2.25 / 0.63 | 1602102, as a mammoth |
| 3320801 | Large goat | 0.70 x 1.84 x 2.30 | yes / 1.04 / yes | not measured | suburbs |
| 3205095 | Rhinoceros | 1.03 x 1.50 x 3.36 | yes / 0.79 / yes | not measured | 1040999 |
| 3324288 | Golden bull | 1.53 x 2.23 x 4.10 | yes / 0.79 / 4.49 | not measured | cash-shop pet: do not use |

### Choice

| Animal | Built from | Proof so far |
|---|---|---|
| Donkey | Zebra mesh and clips. Coat turned grey while loading, from the player's own texture | Shape and walk are good. The stripes stay clearly visible and disturb: a plain coat of our own is needed |
| Mule | The same, brown, 8 % larger | Same method |
| Horse | The carriage horse without the carriage, moved by the zebra's clips | Test pictures of stand, walk and run show no visible distortion |

Later, for regions: Reindeer (north) and Cow (farm ports). They need no new coat. The elephant is too big for doors and streets.

The horse needs a bone map from the zebra skeleton (*anim horse*) to the carriage skeleton (*anim gharry*). Target from source:
5-9 from 2-6, 10-14 from 8-12, 19-23 from 38-42, 24 from 13, 25-33 from 14, 34/35/41 from 18, 36-40 from 20-24, 42-46 from
26-30, 47-50 from 31-34, all others from 0. The scale is 1.544 / 1.087.

The zebra only strolls (0.8 m/s) or gallops. **The trot is ours** (`World/PackGait.cs` in the client): two legs at a time,
crosswise, computed while loading and added behind the rig's own frames. In the gallop the hooves leave the ground by 8 cm at most.
The donkey is drawn at 87 % of the mule.

No 0.70 file goes into git. The repository holds the ids, the bone map and the coat recipe only.

**A fault to avoid.** The body file 3205096 already has a head. Its ini names a second head, 320509633, at a mark that does not
exist (`docs/models.md` section 6). Our export tool then draws two heads. The pack animals must leave that part out. Whether the
wild Zebra shows this in the game was not checked.

### 3a. Models from the 3D session: how they attach

Block **4998001-4998999** is used by nobody (parasols end at 4997999). A number says what it is: `4998 F P G`.

| Digit | Meaning |
|---|---|
| F frame | 1 = donkey and mule (zebra body 3205096), 2 = horse (carriage horse 3300023, object 1) |
| P place | 1 saddle with cloth and girth, 2 side packs (both sides in one file), 3 top roll, 9 parts of the body |
| G grade | 1 Simple, 2 Sturdy, 3 Caravan, 4 Old Drover's |

So 4998121 is the Simple side packs of donkey and mule, and 4998233 the horse's Caravan roll. That makes 24 pack files. The same mesh
with another texture is fine for a second grade. Body parts: 4998191 donkey, 4998192 mule, 4998193 pack horse (coat and ears,
on object 1 of 3300023; wild and ridden horses keep theirs).

- **Space:** the bind pose of the 0.70 body, in metres, y up, as our `OpenVCO.Dump` writes it. No offset, no scaling. The mule is
  drawn 8 % larger as a whole, packs included.
- **Packs are rigid.** Each file has one node named `bone_14` (frame 1, trunk) or `bone_25` (frame 2, trunk). A loose strap may sit in
  a second node of another bone. The game moves the node with that bone.
- **Clear of the body:** 1 to 2 cm over the back in the bind pose. The saddle works alone, the side packs and the roll work without it.
- **Ears and tail:** nodes `bone_33` (head, both ears) and `bone_38` to `bone_42` (tail, one node a bone, overlapping at the joints).
- **What is hidden:** in the .json, `"hide_bones": [38, 39, 40, 41, 42]` leaves out the 0.70 triangles that hang mostly on those bones.
  Old ears are hidden by `"hide_triangles"`, their numbers in the 0.70 mesh.
- **Coat:** `textures/4998191.png` and `4998192.png`, 1024 x 1024, on the UVs of 3205096b00. Painted by us, with no pixel of the 0.70
  picture in it. The horse keeps its own 0.70 texture.
- **Budget:** at most 1,500 triangles for one full set of packs, 600 for ears and tail, one 512 x 512 texture a set.
- Until they come the game draws plain stand-ins, so neither side waits for the other.

The 3D session agreed to all of this on 2026-12-27. If ears or tail tear visibly in the run, it makes a skinned version. Its order: donkey
coat with ears and tail, Simple set on the donkey, mule, horse, higher grades. Its files are work files: they go into test builds only,
and nothing of them into git before the owner's yes.

Donkey and mule came the same day (4998191, 4998192; 574 triangles for ears and tail, one 1024 texture each). For the client:
- Hide triangles 0-27 and 303-330 of 3205096 (the old ears, counted as OpenVCO.Dump writes them) and bones 38-42 (the old tail).
- The new ears hang on bone_33, the new tail on bone_38 to bone_41.
- Never draw the head part 320509633 on them: it would show the old ears.
- Seen in the game on 2026-12-27: all four sets on all three animals, day and evening, standing, walking, trotting and galloping.
- The game never plays a wound or death clip on a pack animal: nobody can hurt it, and it is never lost. The client asks only for
  standing, walking, trotting and galloping. So those clips are no longer part of the checks. Only the test command
  `packanimal clip` can show them; then the bags bunch up over the belly, which is accepted.
- The pack horse is wholly our own model now (4998193, delivered with the owner's yes on 2026-12-27): see 3b.

### 3b. The new pack horse: wholly our own model (decided on 2026-12-27)

The zebra's turnings laid on the carriage horse gave a wrong gait: one fetlock of 3300023 is bent in its bind pose, so that hoof
stays about 33 degrees too bent, and the legs have other proportions. So the 3D session makes a horse of its own.

- **One file.** `4998193.glb` holds the mesh, one skin, one skeleton and the clips. `"rig": "own"` in the .json says so.
- **Clips:** `stand`, `walk`, `trot`, `gallop`. If wanted: `stand_1` to `stand_3`, `wound`, `death`.
- **Speed:** `"clips": {"walk": {"speed": 1.6}}` gives the speed over ground a clip is drawn for. The client plays it at the real
  speed divided by this one, so the hooves do not slide. Real speeds: walk 1.6, trot 4, gallop 8 m/s.
- **Joints:** `back` and `chest` carry the packs, `head` turns a little while it stands. The packs' nodes have the same names.
- **Only turns.** A clip turns joints and moves the root. Scale and stretched bones are refused by ItemModelCheck.
- **Its place.** The origin lies on the ground under the middle of the body. `"walk"` in the .json of any coat may give `scale`, `ahead`,
  `behind`, `in_line`, `left` and `let_pass`; without it the numbers of the value ledger hold.
- Its twelve packs (4998211 to 4998234) are fitted again to this body and hang on `back` and `chest`.

**Delivered on 2026-12-27** with the owner's yes, and packaged in the client: 2,106 triangles, 34 joints, nine clips (`stand`, `walk`,
`trot`, `gallop`, `stand_1` to `stand_3`, `wound`, `death`). Measured without the editor: planted hooves run at 1.58, 4.04 and
7.99 m/s; in the gallop they dip up to 1 cm into the ground. The coat comes through the blanket by 0.3 cm at most. Test versions of
this horse, without packs, were seen in the game; the film of the delivered one with packs is still to come.
The body of 3300023 is now only used where the model 4998193 is missing.

**Donkey and mule** (4998191, 4998192) may come in either form too: a coat for the zebra's body, as now, or an animal of our own with
`"rig": "own"`. The client takes both, each for itself. The owner wants their mouths and eyes better, so the 3D session reworks them.

- An animal of our own is drawn as large as it was made. The 0.94 and 1.08 hold only for coats on the zebra's body.
- Size and place come from `"walk"` in the animal's own .json, else from the value ledger. They are the same for all three kinds.
- Packs: donkey and mule share 4998111 to 4998134. If only one of them is remade, or their bodies differ, one names a set of its
  own: `"packs": 4998300` means 4998311 to 4998334. A pack is hung on an animal of our own only if its `"body"` is that animal,
  or if the animal names the set.

### How the packs are shown

- Simple shapes of our own, hung on the body bone (mark `s_body`): a saddle cloth, two side packs, a roll across the top.
- Test boxes placed by back height and half width looked right on all test animals.
- Each grade has its own cloth colour. What is worn is what is seen. Goods inside change nothing.

## 4. The rules

### Owning

- You can own all three animals, one of each. **One** is chosen; it is the one that walks with you.
- Pack items and goods belong to your *pack train*, not to one animal. Change the animal, and packs and goods move over.
- A change is refused if the goods would not fit the new animal.
- No feeding, no levels, no loyalty, no upkeep, no expiry. It is never attacked and is not ridden.
- You buy, change and sell at a **Stable Keeper**. Calling and sending away works anywhere the animal may walk.

### Animals (all ours)

| Animal | Price | Needs any one skill at | Slots | Load | Pack grades |
|---|---:|---:|---:|---:|---|
| Donkey | 20,000 | 15 | 6 | 60 | 1 and 2, found |
| Mule | 90,000 | 35 | 9 | 100 | all |
| Horse | 300,000 | 60 | 12 | 160 | all |

"Any one skill" means that fighters, crafters and gatherers all qualify, and no profession is forced.

Price check against `docs/design/bounty-boards.md:138-150`: plain hunting pays 24,236 silver an hour at level 16, 43,200 at 26,
62,820 at 38, 98,640 at 50 and 265,980 at 70. So the donkey costs under an hour of it, the mule about one and a half to two hours,
the horse one to three hours. A weapon costs 12,500 at level 11, 127,000 at 31 and 585,000 at 61.

The Stable Keeper buys an animal back for half its price. The last animal can be sold only when nothing is packed and no pack is worn.

### Pack items (all ours)

| Key | Article | Sewing | Materials | Price | Gives |
|---|---|---:|---|---:|---|
| OVR331 | Simple Pack Saddle | 15 | 15 Level 2 Cloth, 4 Level 2 Leather | 1,300 | load +20 |
| OVR332 | Simple Side Packs | 20 | 20 Level 2 Cloth, 2 Level 2 Leather | 1,600 | 4 slots, load +30 |
| OVR333 | Simple Top Roll | 25 | 15 Level 3 Cloth, 1 Level 3 Leather | 1,600 | 2 slots |
| OVR334 | Sturdy Pack Saddle | 45 | 40 Level 5 Cloth, 8 Level 5 Leather | 7,000 | load +35 |
| OVR335 | Sturdy Side Packs | 50 | 50 Level 5 Cloth, 4 Level 5 Leather | 8,500 | 8 slots, load +60 |
| OVR336 | Sturdy Top Roll | 55 | 35 Level 6 Cloth, 2 Level 6 Leather | 7,000 | 4 slots |
| OVR337 | Caravan Pack Saddle | 80 | 70 Level 8 Cloth, 12 Level 8 Leather | 18,500 | load +50 |
| OVR338 | Caravan Side Packs | 85 | 90 Level 9 Cloth, 6 Level 9 Leather | 26,000 | 12 slots, load +90 |
| OVR339 | Caravan Top Roll | 90 | 60 Level 9 Cloth, 3 Level 9 Leather | 17,500 | 6 slots |
| OVR340 | Old Drover's Saddle | found | - | 4,000 | load +28 |
| OVR341 | Old Drover's Side Packs | found | - | 5,000 | 6 slots, load +45 |
| OVR342 | Old Drover's Top Roll | found | - | 4,000 | 3 slots |

- All materials exist: cloth IDName00003835-3844 (12 to 310 silver), leather IDName_CJ002171-2180 (50 silver).
- Prices lie just above the shop cost of the materials, like the bags OVR301-303. So a shop never pays for making them.
- The usual sewing chance applies: 60 % at the recipe level, 10 % more a level, at most 95 %.
- The Stable Keeper sells the Simple grade only. Better ones are sewn, found, or bought from players' and bots' stalls.
- Pack items do not wear out. They need no repair.
- Found pieces lie between Simple and Sturdy. They let a captain skip Sewing, and they never beat a good tailor.
- Loot, first proposal: 2 % from the Giant Lizard and 3 % from the Dragon Lizard (Mallorca Cave, 1508018), 1 % from the Zebra
  (Congo Jungle, 1040999). One roll a kill, one of the three pieces. The first two already have such a roll in
  `data/game/outfit-drops.json`.

### What it adds up to

| Set | Slots | Load |
|---|---:|---:|
| Donkey, no packs | 6 | 60 |
| Donkey, Simple | 12 | 110 |
| Donkey, Sturdy (its best) | 18 | 155 |
| Mule, Sturdy | 21 | 195 |
| Mule, Caravan | 27 | 240 |
| Horse, Caravan (the most) | 30 | 300 |

What this means:

- A new captain runs with up to 90 materials. With a donkey in Simple packs that is 200.
- One gathering try takes 12 seconds, so at most 300 finds an hour (*calculated*, if every try succeeds). The trip to town comes
  after 40 minutes instead of 18. Gathering itself is not faster.
- The largest animal carries what the smallest ship carries (300). The largest ship carries 1,950.
- Experience does not change at all.

## 5. The goods

What may go on: what the bag takes, gear included.

What may never go on, anywhere:

- trade goods that were **bought**, and those of old saves whose origin nobody knows;
- everything that is the **ship's load**: provisions, ammunition, ship weapons, ship armour, rams, figureheads and ship parts;
- pets' whistles, treasure maps and quest articles.

**Found** trade goods (spoils, harvest) go on ashore only. At sea they are refused.

Is this allowed under "No cash shop"? That list names extra bag slots and mounts as item-mall wares. Here everything is paid in
silver, made or found, never expires, and nothing is ridden. `NoCashShopTests` and `data/game/no-cash-shop.json` stay unchanged and green.

### Open everywhere: what it means

| Case | What happens |
|---|---|
| Sent away | It only stops walking behind you. The tab stays open |
| At sea | The animal stands below deck and is not drawn. The tab is open. Its goods weigh nothing on the ship, just as your own bag does not |
| House, shop, tavern, arena, prison, boarding | Not drawn. The tab is open |
| Dungeon, expedition | It walks along. The tab is open |
| You are defeated | Nothing on the animal is lost. While you lie there nothing can be moved |
| Defeated by a player | He gets one article from your **bag**, as today, never one from the animal |
| You sell it | Refused while goods or packs would be left over. The message says what must go first |
| You take a pack off | Refused if the goods need its slots or its load |
| Tab full or too heavy | The move is refused. Finds go to your bag, or stay in the loot window as today |
| Old goods over the limit after a later change of our numbers | They stay and can be taken out. Nothing new goes in |

**Not an extra ship's hold.** A trading captain fills his hold with bought goods, provisions and ammunition. None of these go on the
animal, so it frees no single unit of the hold. The spoils of sea fights cannot be put on it at sea, so a pirate hunter does not get
300 more load for loot either. What is left are things the captain carries himself today: materials, medicine, gear.

**In dungeons** the way back to town comes later, because more fits. Medicine on the animal must be moved to the bag before it can be
used. The hotbar and the automatic potions never take from the animal. So a fight is not easier.

**A safe against robbers?** Whoever puts everything on the animal loses nothing to another player. Reborn is single player, and the bots
are few who attack. We accept this.

**Finds that do not fit you.** A switch "Load finds on the animal when I am full", on by default. A find goes to the animal when
your bag has no slot for it, or when it would take you over the running limit. It never moves things you packed yourself.

**Selling and crafting.** From the first version you can sell from the tab in a shop. Crafting, quests, stalls, trade and mail take
from your bag only; you move things over first. Crafting straight from the tab can follow.


## 6. Walking behind you

### The place

- The animal walks on its owner's **trail**: the line he really took. Its middle is 3.2 m back, 1.2 m to the left.
- The pet keeps the right side while a pack animal is out: 1.5 m back, 1.2 m to the right.
- The space between them is at least half of both widths plus 0.3 m. A broad pet pushes the animal further out, at most to 2 m.
- If the place beside the trail is blocked (door, narrow street, stairs), the animal goes single file: on the trail, 4.5 m back.
- "Not beside the pet" is the default and needs no setting.

### Its movement

- Within 1 m of its place it stands. Slower than 2.4 m/s it walks, above 3 m/s it trots, above 6.5 m/s it gallops (behind a rider). These are the limits `PetGlide` uses.
- You run at 4.0 m/s; the horse clip fits 3.8 m/s. `World/StrideSpeed.cs` already matches the clip to the pace.
- You stop: it stops behind you and does not turn round on the spot.
- More than 24 m behind, or you are set down more than 6 m away at once (door, teleport): it appears at its place.
- You turn back: within 3 m of you it stands and lets you pass, and follows you then. It never blocks anybody.

### Stairs, doors, crowds

- The trail holds the height of every point, so stairs and bridges need no path search. The body leans with the slope.
- On a door the animal vanishes with you and stands behind you in the next open-air scene.
- Townsfolk and other animals do not avoid it. It steps out of the way of its owner and his pet only.

### Cost with 1,000 bots

- The server sends one line when an owner is shown, and one when something changes. **No line per second, no path search, no object.**
- Simulated bots cost nothing, since nobody sees them.
- The client draws your own animal always, and the 8 nearest others within 40 m. Clips pause outside the picture.
- Target on the owner's machine: less than 0.3 ms a frame for 9 animals. Measured 2026-12-27 in Athens: 0.005 to 0.009 ms for
  the way of one, 0.015 ms for two. This is the walking only, without drawing. Nine at once are not measured yet.

Why not like the pet: the pet fights, so the server must know where it is. The pack animal needs no exact place. The pet's way
would mean one message a second for each owner and viewer, and a path search on corners.

## 7. Windows

### Fourth tab in the bag

    +-----------------------------------------------------+
    | [Gear] [Material] [Item] [Pack]        (wardrobe)   |
    |  +--+--+--+--+--+--+--+--+--+                       |
    |  |  |  |  |  |  |  |  |  |  |   9 x 4 cells,        |
    |  +--+--+--+--+--+--+--+--+--+   cells above the     |
    |  |  |  |  |  |  |  |  |  |  |   animal's slots      |
    |  +--+--+--+--+--+--+--+--+--+   are drawn locked    |
    |  |  |  |  |  |  |  |  |  |  |                       |
    |  +--+--+--+--+--+--+--+--+--+                       |
    |  |xx|xx|xx|xx|xx|xx|xx|xx|xx|                       |
    |  +--+--+--+--+--+--+--+--+--+                       |
    |  Donkey   load 84 / 110                [Animal...]  |
    +-----------------------------------------------------+

- The tab is hidden until you own an animal. Nothing changes for a captain without one.
- The load bar shows the animal's load on this tab, and yours on the others.
- Drag, or right-click with the tab open, moves a stack. Shift asks for the amount.
- The fourth tab goes at x 148 (44 further, like the others). The wardrobe button may have to move; to be checked in the window.

### Pack animal window (own window, own key, button in the tab)

    +--------------------------------------------------+
    | Pack animal                                  [x] |
    |  +----------------+   Donkey                     |
    |  |                |   Name: [ Rosina     ]       |
    |  |   turning      |   Slots   7 / 12             |
    |  |   picture      |   Load   84 / 110            |
    |  |   with packs   |                              |
    |  +----------------+   Saddle      [ ] Simple     |
    |                       Side packs  [ ] Simple     |
    |                       Top roll    [ ] empty      |
    |                                                  |
    |  [x] Load finds on the animal when I am full     |
    |  [x] Show other captains' animals                |
    |                                                  |
    |  [ Call / Send away ]            [ Open packs ]  |
    +--------------------------------------------------+

Empty places say what fits and where it comes from. The second box is a setting of the client.

### Stable Keeper

    +--------------------------------------------------+
    | Stable                                       [x] |
    |  Donkey   6 slots  load  60    20,000   [Yours]  |
    |  Mule     9 slots  load 100    90,000   [ Buy ]  |
    |  Horse   12 slots  load 160   300,000   skill 60 |
    |                                                  |
    |  [ Take this one along ]  [ Sell for 10,000 ]    |
    |  [ Pack items... ]                               |
    +--------------------------------------------------+

Stable Keepers are new NPCs with an existing look. First places: near the Pet Merchants in Seville, Athens, Cape Town and Zhigu.
More ports can follow. Exact spots are chosen and tested when building.

## 8. Data and save format

New file `data/game/pack-animals.json`:

    {
      "Animals": [ { "Key": "donkey", "Model": 3205096, "Coat": "grey", "Scale": 1.0, "Price": 20000,
                     "SkillLevel": 15, "Slots": 6, "Load": 60, "MaxGrade": 2, "SkipParts": [320509633] } ],
      "Packs":   [ { "Item": "OVR331", "Place": "saddle", "Grade": 1, "Slots": 0, "Load": 20 } ],
      "Keepers": [ { "Npc": 0, "Scene": 1012001 } ],
      "Drops":   [ { "Scene": 1508018, "Monster": "Giant Lizard", "ChancePercent": 2 } ]
    }

The articles and recipes go into `data/game/research-070/` in a file built like `reborn-slots.json`.

New part of the character record, `Persistence/CharacterRecord.PackTrain.cs`:

    PackTrain? { Owned: ["donkey"], Active: "donkey", Name: "Rosina", Out: true, LoadFinds: true,
                 Worn: { saddle: ItemStack, side: ItemStack, top: ItemStack }, Goods: { slot: ItemStack } }

- An old save has no such part. It loads as "no animal" and keeps everything.
- The goods are **not** in `Character.Bags`. Then no old sum, sort or loss rule can touch them by accident.
- A save with an animal, opened by 0.3.0, would probably lose the animal and its goods at the next save. To be checked; the
  release notes must say so if true.

## 9. Protocol

Text commands both ways, like the pet roster. Item cells use the existing view packets with two new view ids.

| Direction | Message | Meaning |
|---|---|---|
| client to server | `PackTrain call`, `stable` | call, send away |
| | `PackTrain buy <key>`, `choose <key>`, `sell <key>` | only near a Stable Keeper |
| | `PackTrain wear <view> <slot>`, `unwear <place>` | pack items |
| | `PackTrain put <view> <slot> <amount> <name>`, `take <slot> <amount> <name>` | goods; the name guards against late requests |
| | `PackTrain name <text>`, `finds <0/1>` | settings |
| server to client | `scPackTrain` | state for the windows: owned, active, name, slots, load, limits |
| | `scPackShow <owner id> <key> <saddle> <side> <top>` | to everybody who sees the owner |
| | `scPackHide <owner id>` | sent away, or gone inside |
| views | 31 goods, 32 worn pack items | existing create, add, update and remove packets |

The server checks every move again: place, slots, load, barred articles. The original 0.70 client is not supported.

## 10. Bots

| Persona | Keeps a pack animal (ours) | Why |
|---|---:|---|
| Gatherer | 60 % | long trips with ore, wood and plants |
| Trader | 40 % | mixed goods for stalls |
| Adventurer | 35 % | loot |
| Crafter | 30 % | materials |
| Grinder | 25 % | loot |
| Socialite, Pirate | 5 % | rarely ashore for goods |

- They buy under the players' rules: skill level, price, and three times the price in silver, so nobody is ruined by it.
- They wear what they can sew, find or buy. Tailor bots make pack items for the market, as they do with bags.
- **Simulated bots:** their record gets the same part. Finds go to the animal when the bag passes 75 % of its load. They go to town
  when both are full. In town they sell and store from both.
- **Full bots:** the same rules through the client library. They have it with them on the road and in the suburbs. In cities at most
  4 bots near a player show one, so streets stay clear.
- Old bot worlds: animals are bought little by little. From the day a bot can pay for one, it takes 24 hours online on average.

**Market.** Fewer trips to town mean a little more gathering time for bots. The market tests must show the change in supply before
release. If a price moves by more than 5 %, the bots' share goes down, not the players' numbers.
Measured 2026-12-27 (3 seeds, 60 bots, 30 days, without and with animals): 16 to 21 of 60 bots owned one; the median price did not
move, the mean price without animals was 1.7 to 3.4 % higher. Two runs without animals differ by 0.7 to 4.1 % by chance.

## 11. Land expeditions

Another agent designs them. Its design is `docs/design/expeditions.md` (branch of vco-wt-expeditions, 487877b1);
its last section accepts the service below and an open bag at every stop.

- The expedition code asks one small service: `HasAnimal`, `FreeSlots`, `FreeLoad`, `Put`, `Take`, `Lend`, `Return`. There is no `Lock` any more.
- The captain's animal comes along to every stop, with an open tab, below ground as well.
- A captain without an animal gets a **lent donkey** for the run: 6 slots, load 60. `Lend` at the start, `Return` at the end.
  It is seen with the three simple packs (grade 1). They are looks only and give nothing; the old drover's grade stays a find.
  Packs of his own that the captain puts on it count as usual and come back to him with the goods.
- When it is returned with goods on it, these go to the bag, and what does not fit goes to the warehouse. Nothing is lost.
- A captain who buys an animal during a run keeps the goods; they move over.
- An expedition never takes, kills or empties the captain's own animal.
- Expedition supplies are articles with weight, so load has a meaning there. Finds follow the same switch as other finds.
- At a stop the animal does not follow. It stands beside the Packmaster, 1.9 m from him, on free ground, away from the places
  where people arrive, talk, fight or look at things, and never in front of him. It blocks nobody: it is only drawn.
  The server gives the place in `scPackShow`; nobody else's animal is drawn there.
- The first road, which is a lesson, lends nothing.
- Built on 2026-12-27 (`ClientSession.PackOverland.cs`, `OverlandPackTests`).
- Later expeditions could give the Old Drover's pieces as a reward. That is a better source than cave lizards.

## 11a. Achievements (agreed on 2026-12-27)

For docs/design/achievements.md (branch achievements-design): 4 subjects with 7 steps in the new category `pack`, 1 in `odd`. Goals and
levels are ours. `Since` 1, `CurrentVersion` 1. The page then has 205 steps in 15 categories (`AchievementTests`: 197 and 14 before).
Built on 2026-12-27 in the joined branch (AchievementMeasures.MeetPack and Sewn).

| Id | Name | What to do | Measure | Steps: goal @ level |
|---|---|---|---|---|
| pack.animals | On Four Legs | Own {0} different pack animals (one: Own a pack animal) | set:packanimals | 1 @15, 3 @60 big |
| pack.sewn | Stitched and Strapped | Sew a pack for a pack animal | deed:packsewn | 1 @20 |
| pack.load | Not One Turnip More | Have a load of {0} on your own pack animal | deed:packload (highest value) | 60 @20, 150 @40, 290 @60 |
| pack.drover | The Old Drover Rides Again | Put {0} different packs of the Old Drover on your animal | set:packdrover | 3 @50 |
| odd.namesake | A Family Likeness | Give your pack animal your own name | deed:packnamesake | 1 @10 |

- **Pictures:** category `pack`, name "Pack animals", photo 140650 (an icon of 0.70 that no old article uses; ours is on the Caravan Side Packs).
- **On Four Legs** counts where an animal is bought. A set, so selling one takes nothing away. The lent donkey does not count.
- **Stitched and Strapped** counts in the crafting code, for the nine sewn packs OVR331 to OVR339. The first needs Sewing 15. One step only: Sewing stays optional.
- **Not One Turnip More** keeps the highest load ever, on an animal of one's own, not on the lent donkey. Its row needs `"Best": "load"`, and the client the text "Best load {0} of {1}" in six languages (client-ui.json). 60 is a donkey without packs filled to the brim; 290 of 300 is the horse with the best packs.
- **The Old Drover Rides Again** counts each of OVR340 to OVR342 when it is put on. Found, or bought from other captains.
- **A Family Likeness** is the odd one: it counts when the name given equals the captain's, large and small letters alike. It stands under "Odd moments", where the condition stays hidden until it is done.
- **Nothing can be missed,** nothing needs a clock or a second player. Simulated bots book the same numbers in `ActivitySimulator.PackAnimals.cs`.
- **Old saves:** a captain who already has animals, packs or a load is credited from `PackTrain` in `Seed`; what he sewed before is not known.

## 12. Risks

| Risk | Answer |
|---|---|
| The carriage horse looks wrong in motion in the game | Tested on the processor only. Pictures from the game before that part counts as finished |
| Stripes show through the computed coat (they do, larger pictures of 2026-12-27) | A coat texture of our own on the same model. A quick test with a plain coat removes them |
| Articles doubled or lost when moved | One function for all moves, the stack leaves one place before it enters the other, save after it, tests for each refusal |
| Code that lists all bags forgets the animal | Wanted: it is kept apart. Selling and the search "where is my article" get it added on purpose |
| It becomes a must-have | No experience, no fighting value, no quest needs it |
| Streets full of animals | Limits in sections 6 and 10, and a setting to hide others |
| The pet and the animal still touch in narrow places | Single file; the drawn bodies are pushed apart |
| Used as an extra hold | Bought goods and all ship's load barred everywhere, found goods barred at sea; a test for each |

## 13. Building steps

**The first version has everything here except step 7:** three animals, all grades, the found pieces, four Stable Keepers, tab, windows,
bots, six languages. Order of the coordinator: server rules, save and bots first; then the animal walking behind you; then tab and
windows, with stand-in packs until the real ones come.

1. Server: data file, articles and recipes, save part, rules, moves, view ids, commands, Stable Keepers, loot. Tests without a client.
2. Bots: simulated ones, then full ones. Market comparison.
3. Client: the three animals on the trail, stand-in packs, pet on the right side. Pictures from the game.
4. Client: the tab, the animal window, the stable window. Item pictures from unused 0.70 pictures.
5. Real coats, ears, tail and packs from the 3D session.
6. Texts in en, then de, fr, es, tr, zh. Captain's Handbook, Codex page, guides, value ledger.
7. Later: crafting from the tab, reindeer and cow.

### Tests

- **Rules:** buy, choose, sell, wear, unwear, with every refusal. The sums of section 4 for each set.
- **Goods:** put, take, split, pile, full, too heavy, barred articles. The number of articles before and after is equal.
- **Places:** city, suburb, house, tavern, dock, sea, instance, arena, prison, boarding, defeat by monster and by player.
- **Load:** goods on the animal never change the captain's `Load`.
- **Saves:** the 0.2.0 and 0.3.0 test worlds load and lose nothing. Three starts in a row with a loaded animal.
- **Money:** no pack item sells to a shop above its material cost. `NoCashShopTests` stay green.
- **Trail (without Unity):** corner, stairs, narrow door, stop, turn back, teleport. Pet and animal never closer than their widths.
- **Bots:** a week of simulated time with and without animals: trips, silver, market prices, share of owners.
- **Text:** all keys in six languages.
- **In the game:** a walk through a city, stairs, a door and a suburb with pet and animal; frame time with 9 animals.

### Value ledger

New file `docs/values/pack-animals.csv`, written with the code. Every row has the class `reborn-addition`: 3 animals (price, skill,
slots, load, highest grade), 12 pack items (price, slots, load, sewing level, materials), 3 loot chances, 7 bot shares, the bots'
silver reserve and daily limit, buy-back share, distances, drawing limits. Reused 0.70 materials keep their own rows.

## 14. Open points

None. The owner's answers stand at the top.
