# Music for our own places and the colonies

Nine tracks of 0.70 are named by none of its scenes: 1004, 1015, 1032 and 1047 to 1052. They get a place here. The files stay in the player's
installation and are never in git; without a file the others of the place play on, without any there is silence. Code: `MusicPlan` (table, turns) in OpenVCO.Formats,
played by the client's `VcoAudio`.

**Rules.** The owner wants no short loops (2026-12-26). No track follows itself without a pause; after each round of a place's tracks, and after every track that plays
alone, there are 1 to 3 quiet minutes. A visit begins with any of the tracks. Battle music goes first, afterwards the track begins again.

**Loudness** (`MusicLevel`, owner 2026-12-26: "the music should just be more quiet all the time"). Every track is brought down to one loudness per kind of place, by a
constant gain behind the slider; the files are untouched, and a track that is quieter already stays as recorded. Towns, land, sea and colonies -28 LUFS, fights -23,
the front end -25, rooms of our own -30. As recorded the tracks lie between -8 and -37: Quanzhou and London played 15 dB louder than Athens (-28.2), which the
owner found good and whose music lies about 3 dB under the sounds of its street.

| Track | Length | LUFS | Likely mood [from measurements, nobody has judged it by ear] |
|---|---|---|---|
| 1004 | 3:00 | -21.7 | swells from very quiet to loud |
| 1015 | 1:20 | -14.2 | minor key, brisk |
| 1032 | 1:30 | -36.8 | dark, very quiet |
| 1047 | 2:33 | -16.3 | bright, calm |
| 1048 | 1:58 | -15.9 | minor key, strong beat |
| 1049 | 2:22 | -14.4 | slow, solemn |
| 1050 | 2:22 | -14.5 | heavy, builds up |
| 1051 | 1:57 | -15.0 | gentle, few beats |
| 1052 | 0:56 | -12.8 | lively, bright |

1049 and 1050 have the same length to the sample but are different pieces: no match of the waveforms at any shift (0.01), another tempo, another course of loudness.

## Built

| Place | Tracks |
|---|---|
| Colonies 1701001-4, 1702001-4, 1703001-4 | 1046, 1047, 1052 in turn (**owner's decision, 2026-12-26**; the original loops 1046 alone). 1704001-4 keep 1011 |
| East India House, London 1990001 | 1049, 1004 |
| Astrolabe Society House, Lisbon 1990002 | 1051, 1047 |
| House of the Black Pennant, Genoa 1990003 | 1050, 1048 |

## To be entered when the place comes

One line each in `MusicPlan.Known`, `At(loudness, pause after every track, tracks)`. The room numbers are those proposed in the places' order.

| Place | Tracks | Note |
|---|---|---|
| Halls Istanbul 1990004, Bombay 1990005 | 1049, 1004 | |
| Halls Alexandria 1990006, Malacca 1990007 | 1051, 1047 | |
| Hall Algiers 1990008 | 1050, 1048 | |
| Hall Tortue 1990009 | 1052, 1015 | both short: 2:16, then the pause |
| Weigh-house 1990010 | 1049, 1004 | upstairs only; the cellar has no music (its order says so), which needs a zone |
| The Two Sisters 1990011, Pay House 1990014 | 1050, 1048 | |
| Captain's Cabin 1990012 | 1049 | |
| The Dutch Table 1990013 | 1004, 1047 | |
| Star Well 1990015, Penhale's Hold 1990016 | 1032 | |
| Salgado's Haven 1990017 | 1051, 1047 | |
| The six camps | the pair of their company, pause after every track, 4 dB softer | they stand on 0.70 maps with music of their own: needs a radius in which the camp's music replaces it |
