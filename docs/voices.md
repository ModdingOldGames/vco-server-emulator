# Voices of the townsfolk and the NPCs

An OpenVCO addition: 0.70 has no human voices. Recorded sounds and AI-generated phrases (see below), played by our own client only; the original client is told nothing it
does not ask for. Rules: `src/OpenVCO.Formats/Audio/Voices.cs` (engine-free, `VoicesTests`). Client: `Audio/PeopleVoices.cs` (playing),
`World/Town/TownVoices.cs` (who and when). Server: `Population/TownVoices.cs` (who speaks which language).

## Who is heard

- **NPCs** as a talk begins, 0.3 s after the window's own sound, always with words (`VoiceDirector.Talk`): the greeting of the hour, "hello" or, from
  a seller, "welcome"; "yes?" only if a language had nothing else.
  An NPC keeps one speaker and one pitch at every hour (`VoiceDirector.TalkVoice`): a speaker who can greet at every hour ("hello" or "welcome") and
  say goodbye, else one who can greet. The old borrow a younger voice when none of theirs can: no language has words of old women, and most have a
  greeting of old men for one part of the day only. **Neighbours differ:** the server gives NPCs of one language and sex within 30 m different places
  (`VoiceNeighbours`, script "TownVoicePlaces"); the place chooses the speaker and, when there are more neighbours than speakers, a pitch
  3.5 % higher or lower. Six places; in a denser crowd the farthest share one.
  Not on the talk's other pages, nor on a short way back from a shop, bank or yard.
  Goodbye, walking 5 m away or 45 s without a page end the meeting; the same NPC greets again after 12 s at the earliest. Every
  goodbye is answered, the shipyard's too, only ever with a goodbye clip (all 83 checked by their text): English women have none and part in silence. The language is the NPC's own, else the town's, else English. Officers, officials, men of faith, the watch and the people of 0.70 who exist
  once greet too (`VoicePeople.InTalk`), though none of them is heard in the street. Only children and things that carry a person's model stay silent.
- **Townsfolk** who are clicked, and now and then somebody within 8 m (5.6 m in the rain; in a downpour only who stands under a roof).
- **Never in the street:** children, soldiers, the watch, monks, worshippers, the tavern singer, player bots, and models in no list
  (`VoicePeople`, sorted by looking at each portrait). A beggar sighs or coughs at most every 15 minutes and is not made to by a click.
- One voice at a time; at least 22 s between two sounds nobody asked for (22-55 s, longer at night), 5 minutes before the same passer-by is
  heard again, 45 s for somebody who is clicked again, 100 s between two coughs, sighs or yawns; never the same clip twice in a row, and the
  same clip again only after 4 minutes (2 for somebody who is clicked): rather silence than repetition.
- There are few recordings of men without words: twice the pause for each man, and 75 s between two men passing by. Not for a man who has
  words in his language.
- A sigh with words in it comes from the person's own voice only; a wordless one may be another's.
- A person keeps to one speaker and one pitch (up to 4 % up or down).

**Words in the street** only from people who speak the language by birth: the script "TownVoices" (docs/city-life.md) names the townsfolk's language and
the NPCs who have words, from the name pools of `npc-names.csv` ("pool: English"). Eighteen languages (`TownVoices.Tongues`). Catalans,
Icelanders, Javanese, Wolof, Akan, Mbundu, Somali, Gujarati, Sinhalese, Maya and Nahua have none: they keep to sounds without words and are not
given another people's language. "Good morning" is said from 5 to 12, "good afternoon" to 18; "welcome" only by who sells (NPCs with a shop, merchants and
barmaids of the crowd); "a fine day" and "this heat" only by day under a clear sky; "careful" only from passers-by, news from those who talk with
each other; Passers-by and talkers have words six times out of ten. A clip that may hold a word (`man_hello_1`, `oldman_sleepy_1`) has the tongue `en` too, until somebody has listened for it. No fitting clip: silence.

## Loudness

Control Panel, SET SOUND, "Voices": 0 = off. Until a player touches the slider it follows the effects volume (`VoiceVolume` -1), so that
who plays without sound is not surprised after an update. The weather: 0.75 of the slider in dry weather up to 1 in heavy rain (a raised
voice), 0.55 in a room. Of that, somebody who talks with the player gets 0.76 and a passer-by 0.55 (`PeopleVoices.Beside`, `Passing`): the owner
found the first version too loud. Measured in the same street in Istanbul (voices at 100): who talks with the player stood 16 to 17 dB above the
typical street, now 7 to 9; a passer-by up to 15, now 3 to 4. Both fall softly with the distance (0.9 at 1.8 m, 0.5 at 6 m, 0.3 at 10 m), silent from 18 m.

**In a talk** the NPC has the whole slider outdoors and 0.78 of it in a room (`PeopleVoices.Talk`, `TalkIndoors`). Against 0.2.0 that is 4.9 dB
more in dry weather, 2.4 dB in full rain (which raised the voice already) and 5.4 dB in a room. A clip of -21 LUFS then reaches the player at about -23. The music
of a town is levelled to -28 LUFS (`MusicLevel`, docs/design/music-places.md), the loudness of the Athens track. While an NPC speaks to the player, never for a
passer-by, it steps back as far as the voice needs to stand 6 dB above it, with 2 dB in reserve, and by 10 dB at most (`TalkDip`: loudness of the track,
sliders, place and distance). The voice itself was not made louder. A track has loud and soft passages, so the game listens to the music as it plays, also
during the talk, and adds what the passage is louder than the track so far (0 to 8 dB). Down in 0.5 s, held until 2 s after the last word, back in 3 s. The
street goes along at every talk: its beds (crowd, water) by 6 dB, single sounds (gulls, hammers, carts) by 12 dB, because one of them covers a whole word; and
no new single sound of the place or gull begins meanwhile. Windows and buttons keep their loudness.
Measured in recordings of the game at 1.9 m, 2026-12-26, all sliders at 100, voice above everything else that sounds while it speaks: 17 lines, all at least
3.9 dB. Athens 4.8 to 11.9, London 5.2 to 11.5, Quanzhou 3.9 to 5.8 and one line of 28 in a silent moment. The music stepped back by 2 to 8 dB. The aim is 3 dB
for every line and 6 as a rule. Before the music was levelled, Quanzhou had -0.1 to 6.2 and London 1.9 to 7.2, with the music down by up to 16 dB.
Why all this: in 0.2.0 the owner heard no voice when talking to NPCs. Counted over the rules and tables of 0.2.0 (400 walks of eight talks,
20 s apart, at 10 o'clock): in Athens 26 % of the talks were silent because the model had no voice, 9 % because the phrases had been used in the last two
minutes, 25 % were a hum or a laugh, 17 % a short "yes?" and only 22 % a greeting (London 37 %, Quanzhou 17 %, Nagasaki 21 %); a second talk
with the same NPC after 30 s was silent everywhere. Passers-by are as soft as before.

**One loudness for all.** The clips were first levelled by their plain strength (RMS), which the ear does not follow: short words and clear, sharp
voices seemed louder. Now the loudness of the sounding part is measured as the ear hears it (K-weighting of ITU-R BS.1770, 50 ms steps,
pauses left out) and the column `gain` of voices.csv turns each clip down by a constant number of dB; the files are untouched, no compressor, no
limiter, no filter. Speech stands at -21 LUFS, a sharp voice (much between 2 and 5 kHz) up to 1 dB lower; a laugh -22.5, a sigh with a word in it -23,
grumble -24, sigh -24.5, cough and hmm -25, yawn -28. A clip that is softer already stays so. Phrases before: -21.1 to -14.1, after: -22.0
to -20.9. New clips need a gain measured in the same way; without one a clip plays as it is.

## The list and the clips

`data/voices/voices.csv` (copied to the client by `tools/sync-unity.sh`): file, kind, sex (woman, man, both), age (adult, old, any), tongue
(empty = no words), voice (the speaker), author, page, licence, confirmed, gain (dB, 0 or
less). The clips lie in the client,
`Assets/StreamingAssets/OpenVCO/voices`, mono Ogg; a row without its file is left out. A player can add rows and files (.ogg or .wav) there.
Kinds: `laugh sigh grumble hmm yawn cough` without words, `hello welcome morning afternoon evening yes news careful fair heat bye` with a tongue.

A clip is only cut to its sound and brought to one loudness per kind (speech -20 dBFS, laugh -21, cough and grumble -23, hmm -24, sigh -26,
yawn -33: one sounded too close). No filter and no room in the file: an earlier version had both, and its echoes rang like metal. Distance and room are the
client's business.

**A clip goes into git only when a person has read "CC0" on its original page** (the day stands in "confirmed"). The site does not want
automatic visitors, so no tool can do this.

## The spoken phrases are made by AI

The rows with the author `VoxCPM2` are speech generated on our own computer with VoxCPM2 (https://huggingface.co/openbmb/VoxCPM2,
Apache-2.0, free for commercial use; its card asks that such content is labelled: here, on the About page and in the guide). For each language
five voices were invented from a description in words ("an old man with a deep, gravelly voice"); no recording of a person was a source,
and nobody is imitated. Each phrase was made several times in a mood, read back by a speech recogniser and measured (length, cut ends, clicks,
loudness, height of the voice); the liveliest right one was taken. Phrases nobody has checked with a speaker of the language are marked in the
review list. "confirmed" is the day the owner listened to the clip.

He heard 433 and kept 366 of them; the others were too excited, dull like a telephone, or not quite in the language. They were made again, two
choices each, five voices with a new speaker (`en m1`, `tr m3`, `vi m3`, `tr w1`, `it w1`), and he took 63. Four phrases are left out for good:
`en_w2_bye`, `de_w1_careful`, `it_m1_welcome`, `sv_m1_bye`. So the list has 429 phrases of 90 voices. Who lacks a phrase says another of his own, but
nobody parts with anything but a goodbye (until 2026-12-26 a greeting stood in: Elizabeth answered "goodbye" with "good afternoon"); a passer-by
with neither "careful" nor "hello" asks "looking for somebody?".

## Credits

All CC0, pages read by the owner on 2026-12-24. Not required by the licence, given with thanks; the About page names the authors too.

| Author | Page | Clips |
|---|---|---|
| cicifyre | https://opengameart.org/content/voice-clip-packs-for-visual-novels-and-rpgs | `woman_morning_1`, `woman_morning_2`, `woman_morning_3`, `woman_afternoon_1`, `woman_evening_1`, `woman_hello_1`, `woman_hello_2`, `woman_laugh_1`, `woman_laugh_3`, `woman_laugh_4`, `woman_laugh_5`, `woman_sigh_1`, `woman_grumble_1` |
| HappiiGamer | https://opengameart.org/content/shop-owner-voice | `shopkeeper_welcome_1`, `man_hmm_1`, `oldman_welcome_1` |
| OwlishMedia | https://opengameart.org/content/sound-effects-pack | `woman_laugh_2`, `woman_cough_1`, `yawn_1`, `man_yawn_1` |
| EmoPreben | https://opengameart.org/content/greeting-sounds-by-emopreben | `man_hello_1` |
| pauliuw | https://opengameart.org/content/action-sounds | `man_cough_1` |
| Supergeek | https://opengameart.org/content/do-you-remember-laughter | `oldman_laugh_1` |
| xathien | https://opengameart.org/content/steampunk-fantasy-voices | `oldman_sleepy_1` |
| AntumDeluge | https://opengameart.org/content/old-man-cough | `oldman_cough_1` |

Sex and age are as the owner heard them, whatever the file was called on its page.

## Checks

`town voices` in the client's town.txt: clips, volume, last voice and speaker, who near by has one; `town voices now`: the next may come at once.

## Beds: the town's own sounds without a seam

The looped sounds of the 0.70 install (`soundlist.ini`, "loop") are 0.8 to 9 seconds long and repeat with a hard cut. `SoundBed` (OpenVCO.Formats)
makes an endless bed of them while the game runs, out of the player's own file: stretches of the file of changing place and length run into each
other with an equal-power cross-fade of 1.5 to 3 seconds (at most 0.4 of a stretch, so less in files under four seconds); silence at the ends of a
file is left out; the level drifts by 1 dB up and down and the pitch by 1 %. If one spot stands out by 3.5 dB between 1 and 4 kHz, such as
a single voice in a crowd, it is never in two stretches in a row. Crowds have a second layer from elsewhere in the file, 7 dB softer.

- The murmur of a crowd (`SE4011`, 9.4 s, by day in 33 scenes) and the running water (`SE4048`) are not loops in 0.70: they are played once every
  10 to 50 seconds and break in and off at full strength. Here they run on without a pause, at 0.75 of their loudness.
- At sea (AUDIO-08): the rush of a sailing ship (`SE5255` "sailing at sea", three files of 2.5 s, in 0.70's list but played by no script we know) runs as a
  bed, from nothing at anchor to 0.55 under way; the water along the hull (`SE5102`, 3.7 s, the loudest of the sea sounds) lies under it at 0.08 to 0.2,
  on the high seas at 0.04, where the open wind (`SE4064`) is heard instead. Before, `SE5102` ran alone at 0.7 on every sea, at anchor too. The own ship's
  sails are heard going up (`SE5168`) and coming down (`SE5169`). All volumes are our choice.
- The smith's anvil (`SE4012`) and the creaking wood (`SE4066`) keep their plain loop: a rhythm and single noises, no bed.
- One stream per place in earshot (`SoundBank.Bed`: an AudioClip that asks SoundBed for its samples), so distance, volume sliders and filters work
  as for any other sound. The samples are read once and shared. Loops come in over 1.5 s and go out over 0.8 s instead of being cut.
