# Writing an overland expedition: the handbook

For whoever writes a city: its encounters, its people, its maps. The rules of the system are in [expeditions.md](expeditions.md); this
page says how to write for it. The finished example is **The Reader of Stones** of Athens:

- text and choices: `data/game/overland/athens.json`, stop `athens-lime-kiln`
- map recipe: `data/trails/a-greece/athens-lime-kiln.trail.txt`

Read both beside this page, and [what a fight and a map can do today](expedition-limits.md) before the titles. Animals: [expedition-animals.md](expedition-animals.md). The owner named Philto (Athens, A1) and the ice carriers (Istanbul, I1) as the standard for every city.

## 1. What a city needs

| What | How many | Where |
|---|---:|---|
| own encounters | 12: 4 `fight`, 4 `people`, 2 `find`, 1 `riddle`, 1 `rest` | `data/game/overland/<city>.json` |
| last stops, each with a mini boss and a chest | 2 | the same file |
| maps, one for each of these | 14 | `data/trails/<region>/<key>.trail.txt` |
| pieces of the city's set | 6: 2 weapons, 1 outfit, 1 hat, 2 recipes | the city's file; the articles in `data/game/overland/articles/<city>.json`, the two recipes in `data/game/overland/recipes/<city>.json` |
| goods of the country | 4 to 8 that exist already, up to 4 new ones | the city's file |
| ledger rows | one for each number of ours in the articles and recipes | `docs/values/overland-<city>.csv` |
| Waymaster and Packmaster | 1 each | the same file |
| page of facts with sources | 1 | `docs/design/expedition-facts/<city>.md` |

Per region, written once: 4 shared encounters (`fight`, `people`, `find`, `rest`) and at least one `camp`, in
`data/game/overland/shared-<region letter>.json` (a list of stops). At most a quarter of a run is shared.

A city whose pack has a gap stays closed. The server says at the start what is missing. So half a city can be committed and nobody sees it.

**Order of work:** facts, then twelve titles with one sentence each, then a look by the coordinator, then texts, then maps. Do not write
texts before the titles are agreed: that is where repetition is found cheaply.

### Against sameness

`OpenVCO.Trails check` counts these in every city, so mark the stops honestly:

- At most **3** stops whose main thing is a fight against robbers or beasts without a twist. A fight with one has `"Twist": "..."`, a sentence for
  the editor that says what is different. It is never shown to the player. "They come from two sides" is no twist. "One of the five at the fire belongs to nobody" is.
- At least **4** stops without any fight on any way through them.
- At least **1** stop that only this city's history or trade could give: `"OnlyHere": "..."`, with its fact marked **sourced** on the page of facts.

### Numbers and names

- Stop key: `<city>-<two or three words>`, small letters, for instance `athens-lime-kiln`. The map's name is the same.
- Map numbers: every city has a hundred, see the table. In the hundred: 01 to 12 own encounters, 21 and 22 last stops, 31 on for rooms below or behind.
- Shared maps: 1996011 to 1996015 for region a, 1996111 to 1996115 for b, and so on, a hundred for each letter. Shared stops begin with the letter: `b-...`.
- Articles: `OVR1`, the city's number, two digits: 01 to 07 the set and its recipes, 10 on goods. City 1 has `OVR1101`, city 10 has `OVR11001`.

| No. | City | File name | Region | Level | Maps | Articles |
|---:|---|---|---|---:|---|---|
| 0 | Athens | `athens` | a | 10 | 1991000 | `OVR10..` |
| 1 | Istanbul | `istanbul` | a | 12 | 1991100 | `OVR11..` |
| 2 | Beirut | `beirut` | a | 14 | 1991200 | `OVR12..` |
| 3 | Alexandria | `alexandria` | a | 16 | 1991300 | `OVR13..` |
| 4 | Venice | `venice` | b | 22 | 1991400 | `OVR14..` |
| 5 | Genoa | `genoa` | b | 24 | 1991500 | `OVR15..` |
| 6 | Barcelona | `barcelona` | b | 26 | 1991600 | `OVR16..` |
| 7 | Seville | `seville` | b | 28 | 1991700 | `OVR17..` |
| 8 | Lisbon | `lisbon` | b | 30 | 1991800 | `OVR18..` |
| 9 | Las Palmas | `las-palmas` | b | 32 | 1991900 | `OVR19..` |
| 10 | Madeira | `madeira` | b | 34 | 1992000 | `OVR110..` |
| 11 | Bordeaux | `bordeaux` | c | 36 | 1992100 | `OVR111..` |
| 12 | Amsterdam | `amsterdam` | c | 40 | 1992200 | `OVR112..` |
| 13 | London | `london` | c | 46 | 1992300 | `OVR113..` |
| 14 | Hamburg | `hamburg` | c | 50 | 1992400 | `OVR114..` |
| 15 | Oslo | `oslo` | d | 54 | 1992500 | `OVR115..` |
| 16 | Stockholm | `stockholm` | d | 58 | 1992600 | `OVR116..` |
| 17 | Reykjavik | `reykjavik` | d | 62 | 1992700 | `OVR117..` |
| 18 | Tripoli | `tripoli` | e | 18 | 1992800 | `OVR118..` |
| 19 | Algiers | `algiers` | e | 20 | 1992900 | `OVR119..` |
| 20 | Suez | `suez` | e | 38 | 1993000 | `OVR120..` |
| 21 | Aden | `aden` | e | 60 | 1993100 | `OVR121..` |
| 22 | Muscat | `muscat` | e | 64 | 1993200 | `OVR122..` |
| 23 | Basra | `basra` | e | 68 | 1993300 | `OVR123..` |
| 24 | Dakar | `dakar` | f | 44 | 1993400 | `OVR124..` |
| 25 | Accra | `accra` | f | 48 | 1993500 | `OVR125..` |
| 26 | Cape Town | `cape-town` | f | 52 | 1993600 | `OVR126..` |
| 27 | Mogadishu | `mogadishu` | f | 56 | 1993700 | `OVR127..` |
| 28 | Luanda | `luanda` | f | 66 | 1993800 | `OVR128..` |
| 29 | Mozambique | `mozambique` | f | 70 | 1993900 | `OVR129..` |
| 30 | Bombay | `bombay` | g | 72 | 1994000 | `OVR130..` |
| 31 | Sri Lanka | `sri-lanka` | g | 74 | 1994100 | `OVR131..` |
| 32 | Malacca | `malacca` | g | 76 | 1994200 | `OVR132..` |
| 33 | Semarang | `semarang` | g | 78 | 1994300 | `OVR133..` |
| 34 | Tourane | `tourane` | g | 80 | 1994400 | `OVR134..` |
| 35 | Quanzhou | `quanzhou` | h | 84 | 1994500 | `OVR135..` |
| 36 | Nagasaki | `nagasaki` | h | 86 | 1994600 | `OVR136..` |
| 37 | Seoul | `seoul` | h | 88 | 1994700 | `OVR137..` |
| 38 | Ulleung | `ulleung` | h | 89 | 1994800 | `OVR138..` |
| 39 | Jejudo | `jejudo` | h | 90 | 1994900 | `OVR139..` |
| 40 | Edo | `edo` | h | 92 | 1995000 | `OVR140..` |
| 41 | Zhigu | `zhigu` | h | 94 | 1995100 | `OVR141..` |
| 42 | Beijing | `beijing` | h | 98 | 1995200 | `OVR142..` |
| 43 | Tortue | `tortue` | i | 100 | 1995300 | `OVR143..` |
| 44 | Cruz | `cruz` | i | 102 | 1995400 | `OVR144..` |
| 45 | Salinas | `salinas` | i | 104 | 1995500 | `OVR145..` |
| 46 | Magellan Supply Station | `magellan` | i | 108 | 1995600 | `OVR146..` |
| 47 | San Diego | `san-diego` | i | 112 | 1995700 | `OVR147..` |
| 48 | San Francisco | `san-francisco` | i | 114 | 1995800 | `OVR148..` |
| 49 | Seward | `seward` | i | 118 | 1995900 | `OVR149..` |

| Region | Folder of its maps | Shared packs |
|---|---|---|
| a Aegean and Levant | `a-greece` | written: `shared-a.json` |
| b Western Mediterranean and the islands | `b-west-med` | writer 2 |
| c Atlantic Europe | `c-atlantic` | writer 3 |
| d The north | `d-north` | writer 3 |
| e Desert coasts | `e-desert` | writer 1 |
| f Africa | `f-africa` | writer 4 |
| g India and the islands | `g-indies` | writer 5 |
| h East Asia | `h-east-asia` | writer 6 |
| i The New World | `i-new-world` | writer 7 |

Things you cut out of 0.70 scenes for your region go into `data/trails/<folder>/pieces.txt`; a recipe then has two lines, `use ../pieces.txt` and
`use pieces.txt`. The common `data/trails/pieces.txt` is changed by the editor only.

A **shared** stop is played from every city of its region. So it names no city, never the Packmaster and not her sex either, and stands on nothing that is true
for one place only. It has no `Piece`.
- Keys and learned words are never changed after release. Saves hold them.

## 2. What makes a good encounter

One question decides: **could it happen in the next city as well?** Then it goes out, or into the shared pack.

An encounter is a small situation that was there before the captain came and goes on after him. Four parts:

1. **Somebody wants something that belongs here.** Lime, water, ice, a permit, a dowry goat. Not "help" in general.
2. **Somebody else wants the opposite, and is not a fool.** Stamatis is right as well: a kiln must be fed.
3. **A thing one can look at.** It tells what nobody says, and it helps a check.
4. **An end that costs something or leaves something open.** The best endings are a sentence, not a reward.

Size: 350 to 450 words with all branches, a riddle up to 550. Two people, seldom three. The first screen says what is going on in two lines.
A captain is through in three to five minutes.

### By kind

| Kind | Needs | Watch out for |
|---|---|---|
| people | two views, two to four endings | no lecture; each speaks from his own trade |
| fight | a warning one can see, 2 or 3 enemies, a reason | at least one of a city's four fights can be talked or walked out of |
| find | a place that tells a story without anybody there | no "you find a chest"; what lies there was left by someone |
| riddle | answered by looking round the map | never by general knowledge, never by trying all answers |
| rest | a fire, a talk, no danger; it heals | one small choice all the same |
| camp | shared; the halfway place | short; the player wants to decide and go on |
| last | mini boss, one trick that belongs to the place, a chest | a word before the fight; one answer more for who has listened on the way |

### Tone

- Dry, warm, brief. People say less than they mean. A joke comes out of the trade, and nobody laughs at it.
- One to three sentences a page. Spoken words, no narrator's comment. What is done stands between dashes: "- He scratches his neck, and turns the cart."
- Pages without a speaker describe what one sees, never what one feels.
- The captain's answers are things a person would say. Not "Persuade him". No answer is the stupid one.
- No voices, so no "says with a deep voice". No dialect spelling. No foreign words set in for colour; one local word is fine if it is understood at once.
- The captain has no sex, no name and no past in the texts. Never "he" or "she" about the player; endings speak to "you".
- British spelling. Straight quotation marks only inside a text, not around the whole speech; the window adds them.

### What to avoid

- **Repeated jokes.** These are used up, once each, for the whole game: the animal wiser than its master; the official who wants a stamp;
  the old man who has been waiting for eleven years; "that's not the X that broke, that's you"; the price nobody pays. Add yours to the list in
  section 9 when a city is done.
- **Peoples as characters.** No proud, hot-blooded, inscrutable, lazy or wise nation. A person is stubborn because of his well. Nobody is
  a bandit because of where he was born; say what made him one, or leave it out.
- **Strangers admiring the captain.** Nobody has heard of him.
- **The noble stranger who saves the villagers.** They had a plan. He is a pair of hands.
- **Slavery as scenery.** Slavers are enemies always; no profit from it, no joke about it. Faiths are neither right nor laughable.
- **Modern talk**: okay, deadline, business, stress. And no speech about how life is.
- **Escorting somebody**, timers, "come back tomorrow", items that expire. The owner does not want them.
- **Text from others.** No lines from Voyage Century, BBO, films, songs or translations still in copyright. Inscriptions and proverbs: our own.
- **Endings that punish.** Being decent may cost silver, never more than 40 % of the stop's pay. Being greedy is not forbidden either, only remembered.

## 3. Checks, honestly

The chance stands on the answer, and the server rolls exactly that. `60 + 5 x (skill - needed)` for trades and talk, `2 x` for fighting
skills, never under 10 or over 95. The best of the party counts.

- Two checks an encounter are plenty. Use at least three different skills over a city's twelve, and not Eloquence more than four times.
- At least one ending can be reached with **no check, no silver and nothing found out**. The checker refuses the encounter otherwise.
- A failure changes the story, it does not end it: 4 to 10 % hit points, some silver, a fight, a poorer ending.
- Help is worth +10 for something found out on the spot or earlier in the run, +15 for an article that is used up. `Say` tells the
  player why: "You have seen her face".

Skills: `SKILL_SPEECHCRAFT` (Eloquence), `SKILL_HAND`, `SKILL_SWORD`, `SKILL_FALCHION`, `SKILL_AXE`, `SKILL_SHOT`, `SKILL_MINING`,
`SKILL_LUMBER`, `SKILL_PLANTING`, `SKILL_LEECHCRAFT` (Medicine), `SKILL_ALCHEMY`, `SKILL_HALIEUTICS` (Fishing), `SKILL_NAVIGATE` (Voyage),
`SKILL_FOUNDRY`, `SKILL_SEWING`, `SKILL_SHIPBUILDING`.

## 4. The data of an encounter

```
{ "Key": "athens-lime-kiln", "Name": "The Reader of Stones", "Kind": "people",
  "Map": 1991003, "Landform": "quarry",
  "Hearsay": "Smoke from the old temple. White smoke.",
  "Arrive": "That's lime they're burning. ...",
  "People": [ { "Id": "stamatis", "Name": "Stamatis", "Title": "Lime Burner", "Model": 3201005, "Page": "stamatis" } ],
  "Things": { "slab": "slab" },
  "Talk": [ ... ],
  "Fights": { },
  "Ends": { "saved": { "Pay": 100, "Say": "..." } } }
```

| Field | Meaning |
|---|---|
| `Hearsay` | what the Packmaster has heard. All one knows when choosing the way, so it must be true and not tell all |
| `Unknown` | true: the way is marked "unknown" and not by its kind. At most two in a city |
| `Need` | `Silver`, `Item` or `Skill` with `Level`: what this way asks for. The other way must then be free |
| `After` | a condition on words remembered: offered only to who has been elsewhere. Seldom |
| `Piece` | which of the city's six pieces can turn up here. `none`: no piece at all, for a stop where a find would be out of place (a grave). At most two in a city, and only after the editor agreed |
| `Arrive` | the Packmaster's sentence on arriving |

**People:** `Id`; `Name`; `Title`; `Model`; `Page`, where a talk with them begins; `Pose` "sit" for who sits on the ground; `PackLoad`, only for our own animals (`Model` 4998191 donkey, 4998192 mule, 4998193 horse; they stand, nobody fights them): 0 bare, 1 simple, 2 sturdy, 3 caravan, 4 the old drover's packs; `Place`, only if it is not
named like the person; `When`, a state of the map in which they are there (`gate=open`).

**Pages** (`Talk`): `Id`; `Who` (a person, `pack` for the Packmaster, nothing for a description); `Says`; `Instead`, other words when something is
known (`[ { "When": "lime-over", "Says": "..." } ]`); `Do`; `Answers`.

**Answers:** `Text`; `To`, a page or `leave`; `When`; `Silver` or `Item`, the price; `Check` with `Skills`, `Hard` ("easy", "" or "hard"),
`Needed` (a level of its own, seldom) and `Help`; with a check always `Else`, the page when it fails.

**What a page does** (`Do`), once in a run each: `Learn` a word for this run; `Remember` a word for good; `Set` a state of the map; `Hurt` and
`Heal` in percent of all hit points; `Silver`, plus or minus; `Give` goods; `Fight` begins one; `End` settles the stop.

**What an ending pays** (`Pay`): 100 for whoever settled it, by fight or by word alike; 80 for the free, modest way or half a success; 60 after a failed check that was settled all the same;
0 for walking past. A step that pays 0 also makes the sum at the end smaller.

**What it leaves in people** (`Feel` in `Do`): `[ { "Effect": "ROAD_FED", "Why": "from Maro's bread by the cypress" } ]`. Everybody on the road gets it. It counts only inside `Do`: a test refuses every field that the server does not read. The list is
`data/game/overland/effects.json`. A good one lasts to the end of the road and an hour beyond, a bad one to its end. `"Ease": true` takes the bad ones away.

- About one encounter in four can give one, so three or four of a city's twelve, up to six if they are rare endings. A bad one only after a failed check or a choice whose price could be seen.
- `Why` names the thing and the place in few words, and begins with "from". It stands in the tooltip an hour later, when the scene is forgotten.
- The effect fits what happened, and the country. Good: *Smarting hands, from the bees of Penteli*. *Well rested, from an hour in the cave of Archedemos*. *Light feet, from four spoonfuls of plum jam*.
- Bad: *In good heart, because you won* (why this fight?). *Shaken, from bad luck* (no reason the player could have seen). *Well fed, from good food* (whose?). Three encounters of one city that all make hungry.

**A last enemy's trick** (`Trick` in a fight): `At` (percent of his hit points at which it comes, for instance `[70, 40]`), `Spots` (names of `danger` lines of the map), `Warn` and `Lasts` in
seconds, `Hurt` in percent of hit points, `Cry`, what somebody shouts. It must be seen before it hurts, and stepping aside must be enough.

**Conditions** (`When` of answers, `Instead` and `Help`) use the words of `Learn` and `Remember`: `lime-girl`, `!lime-over`, `lime-girl&!lime-over`. The states of the
map are something else and do not work here: set a state **and** learn a word if both are needed. Words of a run begin with the encounter
(`lime-`), so that two do not meet by chance.

**The Packmaster's own words at a stop:** a page with the `Id` `pack` and `"Who": "pack"` comes before her usual choices, until the stop is settled; at a camp
always. Good for a fork, a warning before a fight, a question at a fire. Everything else she says by herself.

**After the end** people are still there. Every page that begins a talk needs an `Instead` for it, and answers that make no sense any
more need `"When": "!...-over"`. Leave one answer without a condition that leads to `leave`.

**Fights:** `Foes` with `Name`, `Model`, `Place`, `Level` (above or below the city's, usually -2 to 0), `Hp`, `Attack`, `Hit` in percent; `Kin`, whose
weapon he carries; `Boss`; `Unless`, a word with which he is not there. `More`: who comes as well with a bigger party, two of them. `Won`: the page after it.
A last enemy (`Boss`) stands where one talks to him, or at most 5 m from the person or thing the fight begins at.
How hard they strike is fitted by simulation for each city level. Do not balance by hand, say only "slower" or "tougher" through the percentages.

**An enemy with a gun** (`"Shoots": true`): he fights beside you like the others, but shoots after whoever steps away, up to 12 m. A shot takes 40 to 72 percent
of a blow, by the city's level (`Shot` in rules.json). At most one in a fight, in at most two of a city's six fights, and in one of the two last stops at most; none in Athens. His
`Kin` must carry a gun: `Pirate Sharp Shooter` or `Viking Gunner` (pistol), `Tomb Raider Musketeer` (musket). Choose somebody who would have one there: a
customs guard, a hunter, a deserter. Let the player see the gun before the fight. Never an animal.

During a fight the map has the state `fight` `on`, before it `off`, afterwards `won`. With `"When": "fight=won"` somebody sits on the ground who stood there
before. Two entries of the same enemy, one with `"Unless": "x"` and one with `"Unless": "!x"`, make him different when `x` is known.

**Endings:** `Pay` 60 to 100 percent of a stop's pay, `Goods`, `Say`. Two to four.

**Articles** a city brings stand in `data/game/overland/articles/<city>.json`:

```
{ "Articles": { "OVR1101": { "Name": "...", "Like": "IDName00000437", "Note": "...", "Set": { "Level": 1, "NeedSkillLevel": 12, "Binding": 1 } } } }
```

`Like` names the 0.70 article whose values it takes, `Set` is what differs. A named piece is as strong as the shops' at the city's level and has `"Binding": 1`: it cannot be sold,
traded or dropped. Recipes have their formula in `data/game/overland/recipes/<city>.json` (a list). Athens, the first, still has both in
`data/game/overland-articles.json` and `overland-recipes.json`: copy the form from there. You do not run the content generator; the editor does.

**Which pieces have a model of their own** stands in [expedition-new-models.md](expedition-new-models.md): two weapons, one outfit and one hat a region. The others wear a model we have in
colours of their own; write one line for each, which model and which colours. No stand-ins: a city does not open before its pieces are real.

**Ledger rows** in `docs/values/overland-<city>.csv`, first line as in `docs/values/overland.csv`; class `reborn-addition`, and a reason somebody can follow.

## 5. The map

A recipe is a text of 60 to 130 lines. The maker turns it into the ground, the light, the walk mesh and the files for server and client.
Pictures and props are named and are taken from the player's own 0.70 folder. **Never copy a file from there into the repository.**

```
dotnet run --project tools/OpenVCO.Trails -c Release -- make <recipe> --client <0.70 folder>
     --views <folder> --cameras <file> --rooms data/game/rooms/trails --trails <client>/Assets/StreamingAssets/Trails
```

`--views` draws pictures without the game, `--cameras` names a file with lines `x z bearing pitch distance`. Ground, walls and light are close to the
game in them; grass, fire, smoke and people are missing. About 15 seconds a map. **What you build on one map stays under 60,000 triangles** (`bodies` in the report; land, props and grass do not count);
`make` calls a map with more bad. A field of hundreds of plants needs light ones: 600 of prop 4000553 took over five minutes, the piece `tuft` of f-africa (8 triangles) does the same work at once.

Axes: x to the east, z to the north, metres, 0 0 in the middle. Bearings and `turn` in degrees: 0 looks to +z, 90 to +x. `#` begins a remark.
`name=value` may stand anywhere in a line; points stand behind `" : "` and are divided by `|`.

### The place

| Line | Meaning |
|---|---|
| `use ../pieces.txt` | reads another file first |
| `trail 1991003 athens-lime-kiln` | number and name |
| `title The Lime Kiln` | shown on arriving; is translated |
| `size 56 56` | walkable part at most. 48 for talk and finds, 64 for fights, 80 for a last stop, multiples of 4 |
| `seed 4107` | another number, other hills |
| `climate mediterranean` | weather and sky |
| `hour 16`, `haze 0.18` | fixed time of day; 0 to 1 is haze, 1 to 2 thick fog, at 2 one sees 34 m |
| `shadow 0.6`, `tint r,g,b` | how deep the shade is, 0 to 1 (0.55 without the line); colour of all the light painted on the map, above 1 is brighter. The sky and the figures keep the light of the hour, so stay between 0.5 and 1.6 and look at the picture. `tint tint=r,g,b` means the same |
| `music 1006_1.ogg`, `sound SE4052 x z radius` | from the 0.70 folder |
| `state slab there\|gone` | something that can change; the first value is how it begins |

### The land

| Line | Meaning |
|---|---|
| `hills <high> <wide>` | small waves everywhere. 0.3 to 0.8 high |
| `slope <bearing> <metres in 100>` | the whole land rises to that side |
| `quarry <radius> <depth> <benches> open= wide= ledge= fall=` | a floor cut into a hill, open to one side |
| `rim <high> <wide>` | rises all round, except where paths leave |
| `hump <x> <z> <radius> <high>` | a mound; with a minus a hollow |
| `terraces <bearing> <rise> <deep> <how many> start=` | steps across the whole land, rising to that side |
| `gorge <wide> <deep> soft= : x z \| x z` | the land rises on both sides of a line |
| `far <high>` | hills on the horizon. Always use it, or one sees where the world ends |
| `level <x> <z> <radius> soft= up=` | an even place, under buildings and for fights |
| `path <wide> layer= : x z \| x z` | smooths the ground along the way. At least 2.5 wide |
| `bounds : x z \| x z \| x z` | nobody walks outside this line |

Steeper than 38 degrees cannot be walked. Lines are applied in order, then paths, then levels.

### What covers it

| Line | Meaning |
|---|---|
| `layer <name> <picture> metres=` | the first covers all, the others lie on it. `tint=` has no effect here; for darker rock choose another picture |
| ... `slope=0.75,1.15` | only where it is steep: rock on cliffs. With `side=yes`, or it is stretched |
| ... `patch=9,0.42` | in patches: size in metres, share |
| `spot <layer> <x> <z> <radius> share=` | one patch by hand |
| `grass <type> <tufts per square metre> frames= bare= patch= keep= tint=` | 0.70 grass. Look which pictures (`frames`) the type has; `bare` names layers without grass |

### What stands on it

| Line | Meaning |
|---|---|
| `prop <id or piece> <x> <z> turn= scale= up= block=no id= when=` | one thing of the game. Its blocking box is measured by the maker. `tint=r,g,b` darkens or colours it |
| `danger <name> <x> <z> <radius> <bees, fire, dust, ice, stones, snow, buckets, logs, flood, glare, steam, fumes, sand, shot or none>` | a spot of the last enemy's trick: a ring that warns, then what it warns of. `ice`, `stones`, `snow` and full `buckets` fall from above when the time is up and lie there while the ring is red; `logs` roll in from the left or the right, whichever side of the map's middle the spot lies on, so put the pile there; `flood` is water that breaks through the ground or a dyke, `glare` hot light out of a mirror, `steam` shoots up white, `fumes` creep yellow over the ground, `sand` trickles onto a heap, `shot` flashes and smokes at the nearest enemy's gun and throws up earth at the spot |
| `scatter <a,b,c> <how many> <x> <z> <radius> size=0.6,1.05 keep= apart= beyond= steep=` | many. `keep` metres off the paths, `beyond` only outside that radius |
| `rocks <picture> <how many> <smallest> <biggest> <x> <z> <radius> ...` | our own rocks |
| `soil r,g,b` | the colour of the ground alone, all its pictures together (a night beach that would look like snow). `tint=` on a `layer` does nothing |
| `rock <picture> <x> <z> <size> flat= turn=` | one |
| `wall <picture> <thick> <high> : x z \| x z` | follows the ground |
| `weather rain 0.7 when=water=runs` | the game's own rain (or `mist`) over the whole map, 0 to 1: 0.2 drizzle, 0.5 rain, from 0.6 heavy rain with a dark sky and its own sound. With `when=` it comes and goes with the state, in about eight seconds. No lightning. It falls through tents and roofs, so not on a map with a roof one stands under. A player can turn weather effects off, so the text must carry the rain too |
| `lamp <fire, flames or smoke> <x> <up> <z> <range> <strength>` | `fire` is light, `flames` give light too, `smoke` gives none. The other looks of `danger` belong to it and are not set by hand. `smoke` with a strength below 0 is black (a burning house, pitch). A lamp of a state that is not there at first leaves no light on the ground |
| `piece <name> <model> <middle> <size> folders= trunk= sink=` | a thing cut out of a 0.70 scene, in `pieces.txt`; `OpenVCO.Trails pieces` helps to find them |

`set <name> <x> <z> turn=` ... `end` holds our own shapes; what is inside counts from the set's middle (x right, y up, z ahead):

| Line in a set | Meaning |
|---|---|
| `box <picture> <x y z> <width height depth> turn= lean= rough= block=no` | Even with `block=no` nobody walks into what is built between knee and chest: the maker closes those squares. Corn, vines, hedges and reeds stay open |
| `through <state> <value>` | things of that state can be passed all the same: a door that gives way |
| `wade <state> <value>` | the water that comes with that state is shallow all over (at most 0.6 m): a ford, a wet meadow, a ditch. One walks through it; without the word it closes from 0.3 m |
| `lathe <picture> <x y z> sides= lie=yes : radius height \| ...` | round things: columns, kilns, jars, hives |
| `arch <stone> <inside> <x y z> <width height depth> glow= fade= stones=` | an opening with a round head |
| `relief <picture> <x y z> <width height> thick= lean= words= at= high= : x y half x y half high \| ...` | a figure in stone, drawn in strokes; Greek or Latin capitals in `words`, `broken=0.26,0.17` for a missing upper right corner (minus: left), `fine=1` how many centimetres lie between two points (2 needs a quarter of the triangles and is enough for a figure of a metre; words want 1 to 1.3), a stroke below 0 for a crack, `_` for a space, `/` for a new line |
| `disc <picture> <x y z> <radius>`, `block <x z> <width depth high>` | a round face; a blocker that is not seen |
| `prop`, `lamp` | as above, inside the set |

All shapes take `metres=` (how big the picture is), `tint=r,g,b` (above 1 is brighter), `glow=` and `when=state=value`.

### Who is where

`place <name> <x> <z> <facing>` for `entrance`, `packmaster` and every person; `foe` the same for enemies; `thing <name> <x> <z> <radius> kind=look|chest|dig` for
what is clicked; `place camel 4 6 90 body=2.4,1` for a big animal that stands or lies there: nobody walks through it (length, width; horse and mule 2.2,0.7, ox and cow 2.3,0.8, lying camel 2.4,1.2; add `when=state=value` as in the city's file if it goes away; never on a way so narrow that one must get past it). No `block` of your own under it; `fight <x> <z> <radius>` asks the maker for 100 free square metres there.

People walk on what one sees: planks, rafts, decks, steps and heaps up to about a metre over the ground carry them, where the step up is at most
35 cm; a higher edge closes itself. Water deeper than 60 cm is closed, and what comes or goes with a state (a tide, a stack) closes its spot only
while it is there; whoever stands there then is put on the nearest free spot. The maker does all this by itself and refuses a map where it does not work out.
Somebody who lies in his bed or sits in a pool or on a roof on purpose gets `in=yes`: he is spoken to from beside it, at most 1.6 m away.

No bush grows within two metres of anybody's place, counted from its outermost leaves: `scatter` keeps that by itself, and the maker refuses a bush
set by hand that breaks it. A bush is a `piece` without `trunk=`.

People who talk to each other stand within four metres. The Packmaster stands beside the way in, not in the middle.

### What a map needs to look like a place

- One thing of its own, seen from the entrance, with the way leading to it.
- Three distances: something near at the way in, the thing itself, hills or trees behind.
- Light from a side. Noon only when the story is about heat. Different hours within one city.
- Ground pictures of that country, looked at first: `OpenVCO.Trails ground` shows them, `tiles` finds which can be laid side by side. The names in the
  design's chapter 7 are proposals; some are painted maps and no tiles.
- Not everything placed by hand: scattered rocks and shrubs, fewer near the way. And no straight row of anything a mason did not build.
- A second map of one city with the same landform needs another size, another hour and other plants.

## 6. Checks before handing in

```
dotnet run --project tools/OpenVCO.Trails -c Release -- check <city>
```

needs no server, no test slot and no game. `WRONG` keeps the city closed, `RULE` breaks a rule of this page, `look` is a hint for your eye. The maps are checked by `make`.

The machine looks for: missing pages, pages nobody reaches, endings without a way, no free ending, people and foes without a place, states and
things the map does not have; and on the map: way in and way out from everywhere, 1,000 walks, people standing in things, 100 square metres to fight
in, missing pictures, a camera that sees. The tests (`OverlandRulesTests`, `TrailTests`) are run by the editor.

By eye, and this is the larger part:

1. Read all ways aloud, also the failures, also the second talk after the end.
2. Cover the names. Can one tell who speaks?
3. Could it happen in the next city?
4. Is there a sentence one remembers? If not, which one could go so that another is heard?
5. Look at the map from the entrance, from the thing and from the way back, in the real game before it is called finished.
6. Every fact that carries the story stands on the page of facts with its source.

## 7. The page of facts

One page a city, before any text. 12 to 20 facts about work, food, law, weather, quarrels, roads, about 1550 to 1750. Each with a source and one
of three marks: **sourced** (somebody serious says it), **general** (widely told, no source at hand), **ours** (made up, and allowed to be).
A fact marked general may colour a scene, never carry it. Read sources, do not copy sentences out of them. The second-hand articles named here are
starting points; whoever finds the book itself replaces them.

### The example: Athens

| Fact | Mark | Source | Used in |
|---|---|---|---|
| Ancient marble was burnt for lime. Stuart and Revett, in the 1750s, saw sculpture of a tomb go into a kiln | sourced | J. Grant, *A Pillage of Art*, 1966 | A1 |
| The same in the 17th century, by the priest's order | ours | likely, but no witness of that time found | A1 |
| Dead speak in the first person on Attic gravestones; children hold pets | sourced | Attic Inscriptions in UK Collections; Metropolitan Museum, stele of a girl with doves (252890) | A1. Philto and her hare are ours |
| Martin Crusius (died 1607), professor in Tuebingen, wrote *Turcograecia* (Basel 1584) from letters of Greeks | sourced | Cambridge, *Renaissance Quarterly*, on his household | A1 borrows only the name; our scholar is invented |
| Jacob Spon and George Wheler came to Athens in 1675 and 1676 and copied inscriptions | sourced | Spon, *Voyage*, 1678; Wheler, *A Journey into Greece*, 1682 | scholars on the road |
| From the early 17th century Athens belonged to the chief black eunuch of the palace; a voivode governed for him | sourced | histories of Ottoman Athens | tax, permits |
| Exports: leather, soap, grain, oil, honey, wax, resin, some silk, cheese | sourced | the same, for the 1760s | goods |
| The Kephisos waters the olives in turns. In the olives' season, late September to early April, its water belongs to the voivode; else the gardens divide it by old custom | sourced | a traveller's account in *History of Gardening*, ch. 3; Dodwell 1819 | A2: **the brothers quarrel in summer, over gardens** |
| Wheler describes wicker hives open at the top, with bars across, at a monastery on Hymettus; half the combs are moved in spring | sourced | Wheler 1682; E. Crane | Honey Road |
| Wicker hives are plastered with mud and dung | sourced | E. Crane, in general, not for Hymettus | Honey Road |
| The monastery of Penteli owed 6,000 pounds of honey to a mosque of the Sultan's mother | sourced | G. Pallis, citing Spon and Wheler; other pages give it to Kaisariani | a tax in honey |
| Kaisariani: a spring under a dome; its old bath house became an oil press; monks lived on olives, vines and hives | sourced | Wikipedia, Kaisariani Monastery | camp, spring |
| Manuscripts of its library were sold off or used in the kitchen | sourced | the same | a find |
| Villages guarded passes and were freed from some taxes for it | sourced | Wikipedia, Derbendcis; for Macedonia | A3. For Daphni itself: ours |
| The Cistercians left Daphni in 1458 | sourced | Wikipedia, Daphni Monastery | A3, the place |
| A cave of the Nymphs near Vari, cut by Archedemos of Thera, who carved himself with his tools. No traveller tells of it before 1765 | sourced | Wikipedia, Vari Cave | a find: shepherds know it |
| Shepherds from the north winter with their flocks as far as Attica | sourced | A. Koukoudis, on the Vlachs; no date for the 17th century | fights and rest |
| Many villages of Attica speak Arvanitika | sourced | Wikipedia, Arvanites | names of people |

## 8. Languages

English first, in the data files. The other five follow when a city's English is final. Write so that it can be translated: no puns that hang on
one English word, no sentence put together from parts, names of people stay as they are. Every text once: two people who say exactly the same words
share one translation.

## 9. Used up

By turn of story, because with fifty cities nobody finds a joke by its city. Look here **before** the titles. The same turn may come again in another
region only if it ends differently, and never in the same words. The editor adds yours from the list you hand in.

This table holds the turns of the first cities. **Every stop of every joined road with its turn and its endings is in `docs/design/expedition-used-up.csv`** (made by `tools/overland/usedup.py`): search it
for your animal, your thing and your last sentence before you write.

| Turn of story | Used in |
|---|---|
| **Animals** | |
| the animal that is wiser than its master | general, used up |
| animals that take a dead or absent owner's part | goats and a widow buried on the wrong side of the hill (Athens) |
| animals that do their work without anybody | dogs that keep a fold without a shepherd (Athens) |
| the animal that eats the evidence or the honours | a wreath eaten with its ribbon (Athens) |
| insects that take it personally | eleven bees (Honey Road) |
| **Offices, papers, money** | |
| the official who wants a stamp | general, used up |
| a paper that is no longer good | a letter that has expired, at a toll (Athens) |
| a tax nobody has ever acknowledged; counting aloud and beginning again | monks and honey (Athens) |
| the price nobody pays | general, used up |
| a jar or box from which one takes and puts back | the tree that keeps things (shared a) |
| boasting made smaller by scratching out a figure | the tree that keeps things (shared a) |
| **Lost, hidden, stolen** | |
| the thief who does not like what he steals | honey (Honey Road) |
| the owner who hid it himself and has forgotten | a purse in the well bucket (shared a) |
| nobody may leave until everything is found | the inn gate (shared a) |
| valuable writing used for something humble | jars covered with pages of a letter (Athens) |
| notches or marks that tell who did it | a sluice (Athens) |
| **Ambush and deceit** | |
| one more at the fire than there should be; each thinks he came with the other | merchants (shared a) |
| a signal that is taken from the one who should give it | a log for the fire (shared a) |
| a smell or a whistle that warns | the pines (Athens) |
| the trap laid out with nobody beside it | nets on the beach (Athens) |
| the robber who is only hungry or cold, and is fed | the log (shared a) |
| **Stones, pictures, the dead** | |
| the stone that is read before it is destroyed | the lime kiln (Athens) |
| the man who made his own likeness and did not flatter himself | the cave (Athens) |
| the picture that looks at its painter | eyes painted first (Athens) |
| a sunk or silent bell that rings once for one person | the well (Athens) |
| **Waiting and time** | |
| the old man who has been waiting for eleven years; any use of "eleven years" | general, used up |
| the load that gets lighter while people talk | ice (Istanbul, planned) |
| a thing kept ready for somebody who will hardly come | a key for Thekla (shared a) |
| the one who can only talk or work, not both | a barber (shared a) |
| **Turns of speech and endings** | |
| "that's not the X that broke, that's you" | general, used up |
| a person lifted aside like a piece of furniture; furniture that seems to walk | the lime kiln (Athens), the barber (shared a) |
| a warm thing in the pocket at the end | the lime kiln (Athens) |
| a look back from the bend of the road | the tree that keeps things (shared a): at most one more in the whole game |
| somebody counts, and counts again | Athens, and shared a twice: enough |
| clean boots that give somebody away | the Honey Road; muddy slippers in shared a |
| **From the cities of the other writers** (each writer keeps the full list in the hand-in) | |
| nobody moves, because whoever moves loses; the pieces of the game are somebody's supper | the board game (shared f) |
| robbers fell a tree, blame the wind and offer to clear it | shared f |
| footprints that tell a quarrel and how it was made up | shared f |
| the hurry is asked whether it slept; half of the farewell is kept back for next time | shared f |
| wood left ready for people one never meets | the camp (shared f), the shut dairy (Oslo): enough |
| thieves betray themselves by moving against the river | gourds (Alexandria) |
| the price goes up in the middle of the way, and patience brings it down | the ferry (Alexandria) |
| a paid worker who turns out to be an animal | the ox on the pay list (Oslo) |
| a man in an animal's skin meets the real one | two bears (Oslo) |
| enemies share one roof, and their weapons hang on one nail | the hut on the fell (Oslo) |
| names of the dead read out, a silence kept for the signs | the tunnel (Madeira) |
| a guard asked only for what he heard | the cliff (Madeira) |
