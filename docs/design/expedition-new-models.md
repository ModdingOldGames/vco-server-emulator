# Overland expeditions: the pieces that need a new model

For the concept art, before anything is modelled. 18 weapons, 9 outfits, 9 hats: two weapons, one outfit and one hat a region, as planned in
[expeditions.md](expeditions.md) 6.4. All other pieces of the cities use models we have, in colours of their own. Levels are the cities' from chapter 7.
Region A is worked out in full. The others say enough for a first drawing and are worked out when their city is written.

**For all of them**

- Our own designs, about 1650. No crest, letter, figure or shape from another game, film or museum piece copied one to one.
- Made for work first. These people cut stone, reeds, cork and cane. A piece is special because it was used, mended and marked by somebody, not because it shines.
  No glow, no gems, no skulls, no spikes. Nothing larger than a body could carry all day.
- One sign to know it by at a glance, from ten metres and in a 32-pixel icon: named below as **First sight**.
- Strength is that of the shops at that level. So the look must not promise more: plain up to level 40, richer in material after it, never regal.
- Cloth and leather have grain, shadow in the folds and roughness, as in the 0.70 textures. That does not mean dirt.
- **Hands in the game:** swords and falchions in one hand, the right. Axes and long guns take both hands; the right hand holds the grip. A pistol takes
  one hand. For whoever fights with two weapons a one-handed piece must look right in the left hand too, so no hand guard on one side only.
- **Outfits** are one piece from neck to foot, a man's cut and a woman's. The same material, colours and sign in both. No cut of the woman's is tighter or barer
  than her work allows. No skirt or coat so wide or stiff that it breaks when running; long hems are slit.
- **Hats:** one shape for both sexes, a little smaller for the woman, hair visible below. The face stays free, except with the Straw Mask.
- **Sources** are books and pictures of the time to look at while drawing. I name them from general knowledge and have not opened them for this list. What is
  marked *ours* has no model in history.

| | Sword | Falchion | Axe | Gun |
|---|---|---|---|---|
| Pieces | 5 | 4 | 5 | 4 |

---

## Animals (approved by the owner on 2026-12-27)

Our own models with their own skeleton and clips, as the pack horse (docs/design/packanimal.md 3b on the branch pack-expeditions). The number says all; client and server take a new one without new code.

| Number | Animal | Height at the shoulder | Fights | Notes |
|---|---|---:|---|---|
| 4998194 | camel, one hump | 1.85 m, hump 2.15 | no | stands and lies down; carries: its packs are the set `"packs": 4998400`, one simple load is enough to begin with |
| 4998195 | ox | 1.35 m | no | working ox, wide horns; same mesh as the bull if that saves work |
| 4998196 | bull | 1.40 m | yes | heavy neck, dark coat, horns forward; in a fight it halts 1.8 m from the captain (others 1.5 m), so the horns do not stand in him |
| 4998197 | buffalo | 1.40 m | yes, once delivered | halts at 1.8 m like the bull, at most one of the two in a fight; water buffalo of Egypt and Iraq: flat horns swept back, grey-black, thin hair. A mesh of its own only if the horns need it |
| 4998901 | spotted hyena | 0.80 m | yes | West and East Africa. High shoulders, low hindquarters |
| 4998902 | striped hyena | 0.70 m | yes | Barbary, Arabia, India. Mane along the back; the same mesh with another coat is enough |
| 4998903 | long-tailed macaque | 0.57 m | **no, only looked at** | India, East Asia. He stands, sits and walks; no blow, no wound, no death. A person of a stop, never an enemy: nobody can select or strike him, and the check says so (`OwnAnimals.OnlySeen`) |
| 4998904 | Barbary ape | 0.55 m | yes | no tail; heavier fur |
| 4998905 | baboon | 0.70 m | yes | long muzzle, tail bent like a hook |

- **Order of need:** camel; spotted hyena; bull with ox and buffalo; baboon with Barbary ape and monkey; striped hyena.
- **Clips for all:** `stand`, `stand_1` to `stand_3` (short: looking about, scratching, chewing), `walk`. Camel, ox and buffalo besides: `lie`, a resting loop on the ground.
- **Clips for those that fight:** `run`, `attack` and `attack_2`, `wound`, `death`. The enemy runs at **3.5 m/s** and strikes every 2 seconds. So `run` is drawn for about 3.5 m/s, an attack takes
  0.9 to 1.4 s with the bite, blow or horns landing 0.2 to 0.35 s after its start (the client shows the hit when the clip begins; 0.70's wolf snarls at 0.2 s and its attacks last 1.1 s), `wound` at most 0.6 s, `death` 1.2 to 2 s. The last picture of `death` lies flat on the ground and is held.
- **Speeds** stand in the .json (`"clips": {"walk": {"speed": 1.2}}`), so that no foot slides. Clips turn joints and move the root, nothing is scaled.
- **Reach:** an enemy strikes from up to 2.5 m, middle to middle. The bull's head should be 1.3 to 1.6 m before its middle, or it stands inside the player.
- **Place:** origin on the ground under the middle of the body, looking along +Z, metres, y up. Nothing below the ground in any clip except 1 cm of hoof.
- **Joints with fixed names:** `head`, `chest` (where a hit is shown), for the camel `back` too.
- **Collision:** creatures block nobody; one walks through them, ours too. One clicks on the box round the standing model. Where a camel or an ox stands on a map, the map maker sets a `block` under it.
- **Size of the work:** 1,500 to 2,500 triangles, one 1024 texture; monkeys 1,000 to 1,500 and 512. Coats painted by us, no pixel of a 0.70 file.
- **In the .json:** `"label"`, the height of the name in metres, and `"shadow"`, one radius in metres; both optional, else measured from the mesh. `"fallback_070_model"`, the 0.70 animal that stands in when
  files are missing; without it a zebra (4998191 to 4998199) or a wolf (4998901 to 4998999). Sound: `"clips": {"attack": {"sound": 46, "at": 0.2}}`, a number of the installed Soundeffect.ini.
- **Names of clips** as the client knows them: enemies `run`; `trot` and `gallop` only for donkey, mule and horse. `lie` is played for a person with `Pose` "sit" (not tested yet).
- **Not wanted:** cute faces, red eyes, blood, giant beasts. An animal is as large as it was; a last enemy gets at most 15 % more through the data.

No stop with one of these goes into a release before its model is there. Sheep and leopard have no yes.

---

## Region A: Aegean and Levant (first, in full)

### A-1. Philto's Hammer

| | |
|---|---|
| Kind | axe, both hands |
| City, level | Athens, 10 |
| Encounter | *The Reader of Stones*: the lime kiln in the old quarry; article `OVR1001` |
| Size | 85 cm long, head 24 cm across |

A quarryman's axe with two different ends. One side is a broad blade, 9 cm at the edge, for splitting; the other a blunt square hammer face with a coarse grid
of points for dressing marble. The iron is dark, forged by a village smith, bright only at the edge and on the points, with white stone dust in every hollow. The handle is olive wood, yellow-brown
with dark streaks, slightly bent as it grew, polished by hands in two places. A strip of goat leather is wound under the head, where the wood once
split. On the handle, just above the lower grip, somebody has scratched a hare with four strokes and rubbed lime into it, so it shows white.

**First sight:** the unequal head, blade one side and toothed hammer the other, with white dust; close by, the little white hare.

**Sources:** stonemason's tools hardly changed between antiquity and 1900: toothed hammers in the marble yards of Pentelikon; a mason's shop in Jost Amman's *Book of
Trades*, 1568. The hare is ours.

**Not like this:** a war hammer, a double-bitted battle axe, a pickaxe.

### A-2. The Mulberry Knife

| | |
|---|---|
| Kind | falchion, one hand |
| City, level | Beirut, 14 |
| Encounter | working title *What the Worms Eat*: silk growers strip mulberry trees that do not belong to them |
| Size | 68 cm, blade 52 cm |

A pruning knife that has grown up. The blade is straight for two thirds and then turns forward into a short hook, like a beak, for catching a branch; it is
sharp on the inside of the hook and along the straight part. The steel is grey with a brown bloom, and green sap has stained the hollow near the grip. The grip is mulberry wood
in two halves with three copper rivets, wrapped in the middle with raw silk thread, cream-yellow and a little shiny. A loop of the same silk hangs from the end, for
the wrist. No guard, only a swelling of the wood.

**First sight:** the forward beak of the blade, and the pale silk on the grip.

**Sources:** pruning hooks of the eastern Mediterranean; vine and tree knives in farming books of the 16th century; Ottoman tradesmen in the
*Ralamb costume book*, 1657 (Stockholm).

**Not like this:** a kukri, a sickle, a jewelled dagger.

### A-3. The Kapa of Parnes

| | |
|---|---|
| Kind | outfit, man and woman |
| City, level | Athens, 10 |
| Encounter | *The Goat of Parnes* (last stop) and the shepherds' encounter on the mountain |

A shepherd's coat of goat hair, thick, felted and nearly waterproof, dark brown with grey hairs in it, reaching to the knee. It hangs from the shoulders and is
open in front; the sleeves are slit at the elbow, so the forearms come out and the lower sleeve swings behind. The edges are bound with flat madder-red cord,
faded to brick on the shoulders. Below it: an undyed shirt of rough cotton, a broad woven belt in cream, brick and black, wrapped three times, with a knife sheath and a small
wooden flute stuck into it. The hood lies on the back and is part of the coat; it is not worn up.

- **Man:** shirt to mid-thigh over tight white wool leggings, tied under the knee with black cord; shoes of raw hide, turned up slightly at the toe.
- **Woman:** a longer shirt to the shin with a hand's breadth of brick and black embroidery at hem and cuffs; the coat is sleeveless, straight and a little shorter,
  so that the embroidered sleeves show; the same belt, worn lower; the same shoes over knitted socks.

**First sight:** the heavy dark hairy coat with the thin red edge, swinging sleeves on him, embroidered ones on her.

**Sources:** sleeveless wool coats of Attica and Boeotia, known from pictures and pieces of the 18th and 19th century (Stackelberg, *Costumes*, 1825); for about 1650 only
Nicolas de Nicolay, *Navigations*, 1568, and the Ralamb book. So: older and simpler than the later pictures.

**Not like this:** the white pleated skirt of the later guard, a barbarian in fur, a monk.

### A-4. The Straw Mask

| | |
|---|---|
| Kind | hat (covers the face) |
| City, level | Athens, first expedition *The Honey Road*; defence 1, a keepsake; article `OVR1003` |
| Encounter | *The Hollow*, last stop |

A beekeeper's mask, plaited from rye straw in a flat spiral, like the bottom of a basket. It is round, slightly domed, and covers the face from the brow to the chin. In the middle is a window
the size of a hand, closed with a loose net of horsehair, through which one sees the eyes only as a glint. A cloth of unbleached linen is sewn round the edge
and falls over neck and shoulders. The straw is golden, darker where breath and smoke have touched it. Two leather straps go round the back of the head; one of them
is knotted, because the buckle is broken. A dead bee may sit in the plait, for whoever looks closely.

**First sight:** a face made of a straw spiral. It should make one laugh, and then feel a little watched.

**Sources:** Pieter Bruegel, *The Beekeepers*, about 1568, for masks of wicker; George Wheler, 1682, on the hives of Hymettus. For an Attic mask of 1650 there is no
picture: ours.

**Not like this:** a scarecrow of a horror story, a fencing mask, a gas mask.

---

## Region B: Western Mediterranean and Iberia

**B-1. The Gatherer's Blade** (sword, one hand; Venice, 22; at the glass furnaces of the lagoon). A straight narrow blade forged out of a glassblower's iron, so its back is still round
like the pipe it was. The guard is a plain iron ring. The pommel is a drop of bottle-green glass with bubbles in it, held by three iron claws, and a thread
of the same glass has run down the iron and stayed. Dark iron, green glass, a grip of scorched pearwood. *First sight:* the green glass drop. *Sources:* Biringuccio,
*Pirotechnia*, 1540, and Agricola, 1556, for furnace and tools.

**B-2. The Wrecker's Gun** (gun, both hands; Lisbon, 30; the false lamp on the cliff). A short wide flintlock with a flared brass muzzle, green from sea air. The stock is ship's oak from three
different wrecks, three browns, joined with copper nails. Where others have a carved plate there is a small sliding shutter from a lantern, rusted open. Tarred string round the
wrist of the stock. *First sight:* the flared green muzzle and the three-coloured stock. *Sources:* Iberian flintlocks with outside mainspring (miquelet), 17th century; the shutter is ours.

**B-3. The Coat of the Marsh Herdsmen** (outfit; Seville, 28; the herd by the river). Work clothes of people who ride through reeds. Short jacket and split leather aprons over the legs, tan deerskin
gone pale at the knees, laced with green cord; shirt of white linen; a folded striped blanket, ochre and dark green, over one shoulder and tied at the hip. *Man:* knee breeches, bare calves,
leather gaiters. *Woman:* a skirt to the calf, slit and laced to ride astride, the same aprons over it, the jacket longer at the back. *First sight:* the striped blanket across the body and the
pale leather aprons. *Sources:* herdsmen in paintings by Murillo and Velazquez's circle; no bullfighter's dress, which is a century younger.

**B-4. The Cork-Cutter's Cap** (hat; Barcelona, 26; the cork woods). A close cap of thin cork plates, sewn like scales on dark blue wool, with a short brim of one curved piece of bark,
rough outside, smooth and pink-brown inside. A red wool band shows at the edge. *First sight:* a cap with bark as its brim. *Sources:* ours; cork work of Catalonia, the red wool from the fishermen's caps.

## Region C: The North Sea and Biscay

**C-1. The Dyke Spade** (axe, both hands; Amsterdam, 40; the night of the breach). A peat spade whose iron-shod blade has been drawn out and sharpened on one side, long and narrow, slightly hollow. Ash
handle with a crosspiece at the end, worn round. The wood of the blade shows in the middle, with iron only as an edge all round; two brass tacks mark the depth of a cut. Wet black peat in the corners.
*First sight:* a spade with a killing edge and a T-shaped handle. *Sources:* peat cutters' tools in Dutch prints; Jan Luyken, *Book of Trades*, 1694.

**C-2. The Heath Pistol** (gun, one hand; London, 46; the gentleman of the heath). A long slender flintlock pistol from a good shop, which has seen worse days: walnut stock, plain steel, a silver
plate where a coat of arms has been filed off, clean and bright. The butt ends in a small steel ball. One screw is replaced by a silver sixpence with a hole in it. *First sight:* the blank silver plate.
*Sources:* English holster pistols of the 1650s; Hollar's prints for the taste of the time.

**C-3. The Stilt Shepherd's Fleece** (outfit; Bordeaux, 36; the moving dunes). A sleeveless coat of sheepskin, wool outside, cream turning grey, over dark blue linen; the belt holds knitting needles and a ball
of brown wool. Straps with buckles sit below the knee, where the stilts are tied on; the stilts are not worn. *Man:* breeches and footless wool stockings. *Woman:* a blue skirt tucked up at one side into
the belt, over the same stockings. *First sight:* the shaggy fleece with bare knees and straps below. *Sources:* shepherds of the Landes, known from later pictures only; for 1650 ours in detail.

**C-4. The Tide Walker's Hat** (hat; Hamburg, 50; the tide flats). Broad-brimmed felt soaked in linseed oil and soot, black with a brown shine, the brim turned up in front and long behind, so rain runs off the back.
A cord with lead weights holds it in the wind. Amber-coloured drops of old oil stand on the edge. *First sight:* the long black tail of the brim. *Sources:* fishermen in Dutch and North German paintings about 1650.

## Region D: The Norse coast

**D-1. The Widow's Sword** (sword, one hand; Stockholm, 58; the iron works). Broad, straight and short in the point, the first blade of a new forge: near the hilt the hammer marks are left, towards the point it is
perfectly smooth. Copper-red leather on the grip; a flat iron guard with a bar mark stamped in it, a bell and a key. *First sight:* a blade that changes from rough to smooth. *Sources:* Walloon forges in
Sweden and their bar marks, 17th century; the mark is ours.

**D-2. The Log-Driver's Axe** (axe, both hands; Oslo, 54; the timber slide). A long handle of birch, a narrow head with a spike behind it for hooking a floating log. Iron rings on the handle rattle when logs are
near one another; tar covers the lower half, with the print of a hand in it. *First sight:* the spike bent back like a finger, the black lower half. *Sources:* timber floating in Norway; Olaus Magnus, 1555, for tools.

**D-3. The Lava Coat** (outfit; Reykjavik, 62; the outlaw). What a clever person makes of what there is: a coat of undyed wool in natural black, grey and white stripes, long and close, with elbows, shoulders and knees
of yellowish oiled skin, sewn with sinew. A cloak pin of whalebone. *Man:* coat to the knee over narrow trousers and skin shoes. *Woman:* coat to mid-calf, slit on both sides, over the same trousers.
*First sight:* wool stripes with shining skin patches. *Sources:* fishermen's skin clothes and striped wool of Iceland; written accounts of the 17th century, few pictures.

**D-4. The Silver Miner's Hood** (hat; Oslo, 54; the silver mines). A stiff hood of black felt, tall and rounded at the top against falling stones, with a short collar over the shoulders and a clay lamp holder of
tinned iron on the brow; grey dust, one bright scratch of silver. *First sight:* the small lamp holder above the eyes. *Sources:* miners in Agricola, 1556; Kongsberg mine, from 1623.

## Region E: Barbary and Arabia

**E-1. The Tower Gun** (gun, both hands; Muscat, 64; the watch towers). A very long thin matchlock for shooting from a wall. The barrel is bound to a slim dark stock with eleven bands of brass, no two of the same age. Near the
muzzle sits a small folding fork of iron. The short butt is wrapped in date-palm fibre. *First sight:* length and the row of bands. *Sources:* Omani and Indian matchlocks of the 17th century.

**E-2. The Reed-Cutter's Sword** (sword, one hand; Basra, 68; the marsh houses). A straight blade, wider towards the end and cut off at a slant, thin enough to sing. The grip is buffalo horn, black with a
pale stripe; behind it hangs a tassel of split reed. The flat is scratched all over in one direction by reeds. *First sight:* the slanted end. *Sources:* ours; reed work of the marshes is very old and well described.

**E-3. The Road Clothes of Mocha** (outfit; Aden, 60; the coffee road). Indigo cotton, beaten until it shines like copper at the folds, over a wrapped cloth of cream with a narrow woven border. A
leather cross-belt carries small sample bags with coffee husks. *Man:* wrapped cloth to the shin, short open jacket. *Woman:* a wide straight indigo dress to the shin over narrow trousers with an
embroidered cuff, sleeves tied back for work. *First sight:* the coppery shine on dark blue. *Sources:* travellers to Mocha in the 17th century; indigo cloth of Zabid.

**E-4. The Salt Road Cloth** (hat; Tripoli, 18; the salt caravans). Four metres of thin cotton, white and washed-out blue, wound twice round the head, one end under the chin and loose on the chest; the face stays
free. A braided leather cord holds it, with a flat piece of salt sewn into cloth as a weight. *First sight:* the two colours turning round each other. *Sources:* Nicolay, 1568, on North Africa.

## Region F: Africa

**F-1. The Weigher's Falchion** (falchion, one hand; Accra, 48; the false weights). A broad leaf-shaped blade with a round hole cut near the end. The grip is dark wood covered with brass wire; five small cast brass
weights hang at the pommel: a bird, a knot, a fish, a stool, a plain cube. *First sight:* the small brass figures. *Sources:* gold weights of the Akan; Pieter de Marees, 1602, on the Gold Coast.

**F-2. The Copper Road Sword** (sword, one hand; Luanda, 66; the copper road). A long iron blade with a gentle waist, the middle third inlaid with a band of red copper, hatched in fine lozenges. The guard bends down at
both ends in curls; the grip is wound with copper wire and raffia. *First sight:* the red band in the grey blade. *Sources:* swords and textile patterns of Kongo; Olfert Dapper, *Africa*, 1668.

**F-3. The Story Singer's Robe** (outfit; Dakar, 44; the singer nobody pays). Strips of cotton a hand wide, sewn together, indigo from nearly white to nearly black, so that the body is a scale of blues. A long
shoulder strap of red leather for an instrument (which is not worn). *Man:* wide robe to the knee, open at the sides, over full trousers gathered at the calf. *Woman:* a wrapped skirt to the shin and a
short loose top of the same strips, a second cloth round the hips. *First sight:* the scale of blues. *Sources:* narrow-strip weaving of the Senegal valley; Dapper, 1668.

**F-4. The Rope-Maker's Cap** (hat; Mozambique, 70; the dhow builders). A round flat-topped cap of white cotton, stitched all over with small eyelets in cream, and a thin coil of coconut rope laid round it where a pencil
would sit. *First sight:* white cap, brown rope. *Sources:* caps of the Swahili coast; the rope is ours.

## Region G: India and the islands

**G-1. The Peeler's Falchion** (falchion, one hand; Sri Lanka, 74; the cinnamon peelers). A short curved blade with a second small edge on its back, brass set into the steel where peelers rub the bark loose. Grip of horn shaped
like a curled strip of bark, red-brown. *First sight:* the grip that rolls up like cinnamon. *Sources:* Robert Knox, *Ceylon*, 1681; knives of the peelers.

**G-2. The Teak Axe** (axe, both hands; Semarang, 78; the volcano road). A small deep head set through a thick swelling of the handle, bound with rattan in a crossed pattern. The teak is
oiled and dark gold. On the iron the smith has left wavy lines, light and dark. *First sight:* the small head in the big knot of wood. *Sources:* Javanese axes; layered iron as in krises, but a tool.

**G-3. The Lacquerer's Coat** (outfit; Tourane, 80; the lacquer trees). A long crossed coat of raw brown silk, high at the neck, whose sleeves are bound to the arm with black cloth against the sap. Hem and cuffs are splashed with
black and red lacquer, hard and shining. *Man:* coat to the knee, wide trousers. *Woman:* coat to the shin in four panels, slit, a dark red under-coat showing at the neck, the same trousers.
*First sight:* drops of shining red on dull brown silk. *Sources:* Christoforo Borri, 1631, on Cochinchina; coats of the 17th century, before the later narrow cut.

**G-4. The Toll Boatman's Hat** (hat; Malacca, 76; the river toll). A wide low cone of palm leaf in folds, sewn with rattan, varnished on one half only, because the varnish ran out: half gold, half grey. *First sight:* the two
halves. *Sources:* Linschoten, 1596; Peter Mundy's drawings, 1630s.

## Region H: East Asia

**H-1. The Tiger Hunter's Gun** (gun, both hands; Seoul, 88; the ginseng hills). A matchlock with a slim barrel and a short curved butt held at the cheek. Plain persimmon wood, almost black; seven small notches on the underside,
the eighth begun and not finished. A cover of oiled paper is tied over the pan with a blue cord. *First sight:* the short curved butt and the blue cord. *Sources:* Korean matchlocks (jochong), 17th century.

**H-2. The Canal Hook** (axe, both hands; Zhigu, 94; the grand canal). A boatman's hook turned into a weapon: a crescent blade below, a hook above, on a pole of ash as long as a leg, red lacquer rubbed off where the hands slide.
A ferry tally of brass is nailed to the shaft. *First sight:* hook and crescent on red. *Sources:* *Tiangong Kaiwu*, 1637, for boats and iron work.

**H-3. The Clothes of the Diving Shore** (outfit; Jejudo, 90; the diving women). Work clothes dyed with green persimmon, which the sun turns from beige to rust, stiff and a little shiny. A net bag and a gourd float are tied on
the back, small. *Man:* short crossed jacket, trousers tied at the knee, straw shoes. *Woman:* the same jacket, closer trousers with a side fastening, a white cloth round the forehead, a short iron tool in the belt. She is the
one the outfit is known for: he wears hers, not the other way round. *First sight:* rust-red cloth and the gourd. *Sources:* persimmon dyeing and divers of Jeju; Yi Geon's account of the island, 17th century.

**H-4. The Post Runner's Hat** (hat; Edo, 92; the post towns). Flat, wide, of lacquered paper over bamboo, black outside, red inside; a white mark shows a bell with two strokes under it. A quilted ring keeps it above the
head, the cords cross under the chin. *First sight:* the flat black disc with red below. *Sources:* hats of foot soldiers and couriers (jingasa); the mark is ours.

## Region I: The New World

**I-1. The Boucan Knife** (falchion, one hand; Tortue, 100; the smokers' camp). A broad cleaver-like blade with a straight back, blackened by smoke, bright only along the edge. A thick grip of guaiac wood, green-brown and heavy,
pinned with musket balls beaten flat. *First sight:* black blade, bright line. *Sources:* Du Tertre, 1667; Exquemelin, 1678, on the boucaniers.

**I-2. The Glacier Sword** (sword, one hand; Seward, 118; the fur traders). A traded steel blade in a new home: slightly curved, ground very thin, with a grip of walrus ivory carved in long smooth waves, and a guard of beaten copper.
A lining of sea-otter fur shows at the mouth of its hanger. *First sight:* white grip, copper guard, blue-grey steel. *Sources:* copper and ivory work of the Alaskan coast, known mostly from later pieces. **No carved crests: they belong to families.**

**I-3. The Wind Cloak** (outfit; Magellan Supply Station, 108; the wind steppe). A large cloak of guanaco skins, fur inside, tawny; the outside is painted with rows of small lines and crosses in ochre, black and white. A belt holds
it at the waist, so the upper half can fall back and free the arms; a wool shirt from a ship below. *Man:* cloak to the knee, leather boots stuffed with grass. *Woman:* cloak to the calf, closed on the breast with a long pin, the
same boots. *First sight:* painted lines outside, fur at the edge. *Sources:* Pigafetta, 1520, and Narbrough's voyage, 1670; the pattern is ours, not a people's own.

**I-4. The Straw-Weaver's Hat** (hat; Salinas, 104; the hat weavers). Fine pale straw, soft enough to fold, with a round crown and a brim that dips in front. The last hand's breadth of the brim is not trimmed: loose straws
stand out all round like rays. *First sight:* the unfinished edge. *Sources:* palm-straw weaving of the coast of Quito and Guayaquil, 17th century.

---

## What I would draw first

Philto's Hammer and the Kapa of Parnes: Athens is the first city to open. Then the Straw Mask, since every beginner will see it. The other 33 pieces follow the order in which the cities are written.

Until a model exists, a piece wears one of the 0.70 or of ours, and the article does not change when the new one comes: only its line in `data/game/item-looks.json`.

## Fixed model numbers

Fixed on 27 December 2026. A number belongs to its piece even if the piece comes late. In `data/game/item-looks.json` it stands as `Planned` (`PlannedF` for the woman's cut) until the model is delivered; then the word becomes `Model` (`ModelF`). Until then the piece keeps its stand-in.

Delivered and approved by the owner on 27 December 2026: B-1 to B-4 (in `OpenVCO-ItemModels`). They are bound to their items when the Iberian cities and Venice are written, and are looked at in the game on a man and a woman in the first build with expeditions.

| Piece | Name | Number |
|---|---|---|
| A-1 | Philto's Hammer | 4900047 |
| A-2 | The Mulberry Knife | 4900048 |
| A-3 | The Kapa of Parnes | 3490105 man, 3490106 woman |
| A-4 | The Straw Mask | 4950030 man, 4950530 woman |
| B-1 | The Gatherer's Blade | 4900049 |
| B-2 | The Wrecker's Gun | 4900050 |
| B-3 | The Coat of the Marsh Herdsmen | 3490107 man, 3490108 woman |
| B-4 | The Cork-Cutter's Cap | 4950031 man, 4950531 woman |
| C-1 | The Dyke Spade | 4900051 |
| C-2 | The Heath Pistol | 4900052 |
| C-3 | The Stilt Shepherd's Fleece | 3490109 man, 3490110 woman |
| C-4 | The Tide Walker's Hat | 4950032 man, 4950532 woman |
| D-1 | The Widow's Sword | 4900053 |
| D-2 | The Log-Driver's Axe | 4900054 |
| D-3 | The Lava Coat | 3490111 man, 3490112 woman |
| D-4 | The Silver Miner's Hood | 4950033 man, 4950533 woman |
| E-1 | The Tower Gun | 4900055 |
| E-2 | The Reed-Cutter's Sword | 4900056 |
| E-3 | The Road Clothes of Mocha | 3490113 man, 3490114 woman |
| E-4 | The Salt Road Cloth | 4950034 man, 4950534 woman |
| F-1 | The Weigher's Falchion | 4900057 |
| F-2 | The Copper Road Sword | 4900058 |
| F-3 | The Story Singer's Robe | 3490115 man, 3490116 woman |
| F-4 | The Rope-Maker's Cap | 4950035 man, 4950535 woman |
| G-1 | The Peeler's Falchion | 4900059 |
| G-2 | The Teak Axe | 4900060 |
| G-3 | The Lacquerer's Coat | 3490117 man, 3490118 woman |
| G-4 | The Toll Boatman's Hat | 4950036 man, 4950536 woman |
| H-1 | The Tiger Hunter's Gun | 4900061 |
| H-2 | The Canal Hook | 4900062 |
| H-3 | The Clothes of the Diving Shore | 3490119 man, 3490120 woman |
| H-4 | The Post Runner's Hat | 4950037 man, 4950537 woman |
| I-1 | The Boucan Knife | 4900063 |
| I-2 | The Glacier Sword | 4900064 |
| I-3 | The Wind Cloak | 3490121 man, 3490122 woman |
| I-4 | The Straw-Weaver's Hat | 4950038 man, 4950538 woman |
