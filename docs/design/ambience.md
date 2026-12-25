# Ambience for every kind of place (plan, nothing built)

Owner, 2026-12-25: "I like the ideas of city ambience sounds - I think other zones need it too (open sea, sea battle scenes, dungeons,
suburbs etc.) - I want that in the next version tho". So: the version after the big one. Ready to use by then: `SoundBed` (docs/voices.md,
"Beds"), which makes an endless bed without a seam out of a short file, the weather sounds of the cities (docs/city-weather.md) and the voices.

## What there is today

The 0.70 scenes carry their sounds as labels in `sound*.gm` (SE numbers of soundlist.ini), by day and night, clear and cloudy. Counted with
our own reader: of 248 numbered scenes 124 have none, among them the offshore waters of the northern, African and Asian cities, the caves, tombs and mazes but for
Mallorca and the Maya ones, the taverns, churches, colonies and the scenes of the prologue. Those have music only. The SE numbers below are in the player's own
install; what they are is read from the comments of soundlist.ini or from their spectrum (marked *), so a person has to listen before they are used.

| kind of place | sounds today | what 0.70 has in its files | missing |
|---|---|---|---|
| city | crowd 4011* 4007* 4004*, anvil 4012*, birds 4049 4050, night 4018* 4030*, fountain or brook 4052* 4055*; rain, wind, thunder; voices | the same | bells, carts, market cries by culture |
| port | surf 4001* 4002* 4054*, sea 4003*, crowd, gulls 4053*; rain and wind | rigging 5097, sails 5101, oars 5124 5125 | ropes, blocks, dock work |
| suburb, meadow and wood | birds, insects 4058 4059, stream 4056, dry wood 4065, creaking wood 4066, damp wood 4067, land wind 4064, far beasts 4063, owl 4046 | the same; Hamburg, Semarang, Jejudo and Ulleung are silent | leaves in the wind |
| farmland | as the suburb | sheep 5042, cow 5104, dog 5014, horse 5005 | hens, a far bell |
| desert | land wind 4064, far beasts (Alexandria, Basra) | camel 5004, wind 2006 2007 | sand hiss |
| jungle | damp wood 4067, land wind (Congo, Deep Forest) | flies 5012, mosquitoes 5013, frog 5177 | monkeys, parrots, heavy drops |
| snow (Oslo, Reykjavik suburbs) | land wind, dry wood, wolf 4016* | wind 2006 2007, steps in snow 5033 | none needed |
| island and beach | surf on Sicily, Corsica, Mallorca, Santa Maria; Thassos, Cyprus, Madagascar and Hurricane Island silent | surf 4001* 4002* 4054* | palm leaves |
| cave | Mallorca: dripping water 4061; all others silent | cave air 4057, drops 4061, bats 5075 | stones that fall |
| tomb, maze | Grave City: fire 4017*; pyramid, mausoleum, Crete maze, Ancient grave silent | cave air 4057, drops 4061, fire 5178 | a low draught |
| temple, church, mosque, tavern | silent, but for camps and rooms of our own; the rain is dulled | room steps 5031 | room tone, hearth, candle; tavern murmur (4007* 4011*, dulled) |
| company hall and own rooms | what the room file names | hearth 5178, crowd | room tone |
| ship deck in a battle or boarding (1900001 and the like) | silent but for the fight | sea 5102, hull 5100, mast 5097, sails 5101 | far shouting crew |
| open sea, calm | water 5102, gulls 5028, own ship's sail, hull, mast | the same | long swell |
| open sea, wind and storm | the same with rain 2003-2005 and wind 2006 2007, thunder | the same | wind in the rigging, seas over the bow |
| sea battle | the guns, hits and fires of the ships near by | guns 5029 5034 5234 5236, "firing in a loop" 5351-5358 | nothing; the far ones are not played |
| arena on land, arena at sea | land: waterfall 4040* 4041*, fire 4062, no crowd; sea: silent | crowd 4007* 4011* | a crowd that answers |
| colony | silent | all of the above by its landscape | none |

## The layers

One table (data, not code) says for each kind of place: a bed for day and one for night, up to four single sounds with pause, distance and hours, and
what the weather does. A scene may differ from its kind. Where a 0.70 scene has labels of its own, these stay and only the bed is added.

| kind | bed | single sounds, at random times and places | what changes |
|---|---|---|---|
| suburb, farmland | light wind 4064 with 4058 by day, 4059 by night | birds, owl, sheep, cow, dog, 15 to 60 s | rain silences birds and insects; dawn has the most birds |
| desert, snow | wind 2006, softer 4064 | camel or wolf, minutes apart | wind with the weather; night quieter |
| jungle | 4067 | frogs, flies near water, far beasts at night | rain: heavy drops go on for a while after it |
| island, coast | surf by the distance to the water | gulls by day only | surf rises with the wind; out of earshot 120 m inland |
| cave, tomb | 4057 very softly | drops 4061, bats, a stone, 10 to 40 s, each with the echo of the room | no weather, no hour |
| church, temple, mosque | room tone | a candle, a step, the door | rain on the roof (dulled, as today) |
| tavern | murmur dulled, hearth | a mug, a chair; voices as in the street | louder in the evening, nobody at noon |
| ship deck | 5102 with hull 5100 | mast 5097, sail 5101, ropes | with the speed of the ship and the wind |
| open sea | 5102, a second one slower | gulls only within reach of a coast, whale 5106, dolphins 5111 where they are seen | calm, wind, storm: three mixes that glide |
| sea battle | sea softer | **far guns**: 5034 and 5029 at 1 to 4 km, dulled and late by the speed of sound, only while other ships do fight there | stops with the last fight |
| boarding | ship deck | far guns, timber | fight sounds go first |
| arena | crowd 4011 at half level | a swell of the crowd when somebody falls | silent when nobody is there to see it |

No voice with words, prayer or call to prayer comes in through the ambience: words are the affair of docs/voices.md.

## Where the sounds come from

1. The player's own 0.70 files, read at run time. That is enough for all beds of the first step.
2. Sounds of our own, made in code: room tone, draught, wind in the rigging, sand hiss (filtered noise that moves slowly). They cost no download.
3. CC0 recordings for what is left, some 12 of them: church bell, cart on stone, ropes and blocks, leaves, palm leaves, hens, parrots, monkeys, falling
   stones, seas over the bow, long swell, crew at work.

**The list with links and sizes is still open**: the usual sites do not want automatic visitors, so no single file was looked up and none may be
downloaded. A person opens https://freesound.org/search/ (licence filter "Creative Commons 0"), notes page, author and size, and the owner says yes to the
list. To plan with: 20 to 40 s, mono, Ogg, 0.2 to 0.4 MB each, about 5 MB in all [estimate].

## Loudness

- Order: battle and own actions, then the voice of whoever talks with the player, then music, then passers-by, then single sounds, then the bed.
- Beds at least 6 dB below the music at the default sliders, single sounds at most 6 dB above the bed; measured on a recording of each kind, as for the voices.
- A fight in earshot lowers the bed by 6 dB within 2 s, a talk by 3 dB.
- Slider: an own one, "Surroundings", is proposed, following the effects slider until it is touched, as "Voices" does. Without it nobody could
  have battle sounds loud and birds soft. The owner decides.

## Cost

A 0.70 bed is 0.1 to 1.6 MB as samples in memory and well under 1 % of one processor core (measured offline: 0.04 to 0.5 s of work for 90 s of sound on a
busy machine). At most two beds and six single sounds at a time. New 40 s recordings at 24 kHz would be 3.8 MB each in memory; only those of the present scene are kept.

## Order

1. **Open sea and ship deck**, calm to storm: most of the playing time, all sounds are in the install.
2. **Caves and tombs**: silent today, two files and the echo change them most.
3. **Suburbs and islands without sounds** (Hamburg, Semarang, Jejudo, Ulleung, Thassos, Cyprus, Madagascar, Hurricane Island, colonies): the table by landscape, no new sound.

Then sea battle with far guns, taverns and churches, and the new recordings last.
