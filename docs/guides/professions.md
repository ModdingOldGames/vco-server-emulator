---
id: professions
title: Professions
category: Character
order: 20
related: [guide:getting-started, guide:skills, guide:character-stats, quest:740, npc:28047]
summary: The five professions, what they give, profession levels and EXP, and the Profession Mentor's 27-step beginner chain.
---

# Professions

Your profession (vocation) is the career your character follows. It does not lock you out of any skill - anyone can
learn every skill - but it decides how your profession levels pay off: extra HP and SP, and points for the
profession's own special skills on land, at sea and in production.

## Choosing your profession

- A profession is **optional**. The profession window opens with **Ctrl+S**; on your first login
  [[quest:740|The Birth of New Hero]] invites you to choose there when you are ready. You can ignore or abandon the
  quest and play without a profession: every skill and quest except Verne's chain stays open, but you get no
  profession HP/SP bonus and no special-skill points until you choose.
- You choose **once**: your profession cannot be changed. The special-skill **points** it gives can be: any Skill Tutor takes them back for free on the **Reset** tab, so you can spend them anew (see [[guide:skills|Skills]]).
- Profession EXP collects from your first day, even before you choose. The HP/SP bonus and the special-skill
  points follow your profession level, so nothing is lost if you take your time.

![The profession window (Ctrl+S)](shot:professions-window.png)

## The five professions

<!-- gen:professions-overview -->
| Profession | Good at | Land points at 120 | Sea points at 120 | Production points at 120 | Per level |
|---|---|---|---|---|---|
| Royal Military Officer | [[skill:SKILL_SEABATTLE\|Sea Battle]], [[skill:SKILL_SWORD\|Sword-playing]] | 20 | 35 | 5 | +10 max HP, +5 max SP |
| Imperial Guardian | [[skill:SKILL_FALCHION\|Falchion-playing]], [[skill:SKILL_AXE\|Axe-playing]], [[skill:SKILL_SWORD\|Sword-playing]] | 35 | 20 | 5 | +10 max HP, +5 max SP |
| Caribbean Pirate | [[skill:SKILL_FALCHION\|Falchion-playing]], [[skill:SKILL_AXE\|Axe-playing]] | 28 | 28 | 5 | +10 max HP, +5 max SP |
| Treasure Hunter | [[skill:SKILL_SHOT\|Shooting]], [[skill:SKILL_NAVIGATE\|Voyage]] | 28 | 28 | 5 | +10 max HP, +5 max SP |
| Armed Businessman | [[skill:SKILL_SHOT\|Shooting]], [[skill:SKILL_SPEECHCRAFT\|Eloquence]], [[skill:SKILL_LEECHCRAFT\|Medicine]], [[skill:SKILL_MINING\|Mining]], [[skill:SKILL_LUMBER\|Timber-felling]], [[skill:SKILL_HALIEUTICS\|Fishing]], [[skill:SKILL_PLANTING\|Planting]] | 28 | 28 | 5 | +10 max HP, +5 max SP |
<!-- /gen -->

"Good at" lists the skills each profession is known for *(0.70)*. Using them raises your profession level faster (see
"Earning profession EXP" below). The skills themselves level no faster.

- **Royal Military Officer** - the most sea points: built for ship-to-ship battle.
- **Imperial Guardian** - the most land points: built for fighting on foot.
- **Caribbean Pirate** - equal land and sea points; falchions and axes.
- **Treasure Hunter** - equal land and sea points; guns and voyages.
- **Armed Businessman** - equal land and sea points; guns, trade, medicine and gathering.

## Profession levels

Your profession level is shown as **Level** on the character window. It goes up to 120.

Once you have a profession, every profession level counts (also the ones you reached before choosing):

- **+10 max HP** and **+5 max SP** a level;
- at set levels, a land, sea or production point (see below).

### Earning profession EXP

| Source | Profession EXP |
|---|---|
| EXP gained in any non-fighting skill (Voyage, Sea Battle, Eloquence, Medicine, gathering, crafting) | 74 % of that amount (good-at skills 124 %) |
| A monster you kill | 30 % of its kill EXP (45 % with a weapon your profession is good at) |
| A monster that lives in a dungeon | one and a half times that; strong ones and bosses twice. Not on Hurricane Island and in the Mayan ruins |
| A monster a teammate within about 40 m kills | 30 % of the killer's profession share |
| Quest rewards | as listed in the quest (the Mentor chain pays a lot) |

Fighting skills (Sword, Falchion, Axe, Shooting, Bare-handed) are not counted twice: the kill itself pays the profession
share. The profession EXP curve is the one the BBO server sends: **EXP to the next level = level^3 x 389 / 13**
(about 29.9 x level^3, rounded).

<!-- gen:professions-levels 10 -->
| Profession level | EXP to the next level | Total EXP to reach it |
|---|---|---|
| 1 | 30 | 0 |
| 2 | 239 | 30 |
| 3 | 808 | 269 |
| 4 | 1,915 | 1,077 |
| 5 | 3,740 | 2,992 |
| 6 | 6,463 | 6,732 |
| 7 | 10,264 | 13,195 |
| 8 | 15,321 | 23,459 |
| 9 | 21,814 | 38,780 |
| 10 | 29,923 | 60,594 |
| 20 | 239,385 | 1,080,222 |
| 30 | 807,923 | 5,662,194 |
| 40 | 1,915,077 | 18,205,200 |
| 50 | 3,740,385 | 44,903,317 |
| 60 | 6,463,385 | 93,746,007 |
| 70 | 10,263,615 | 174,518,117 |
| 80 | 15,320,615 | 298,799,877 |
| 90 | 21,813,923 | 479,966,902 |
| 100 | 29,923,077 | 733,190,192 |
| 110 | 39,827,615 | 1,075,436,132 |
| 120 | top level | 1,525,466,492 |
<!-- /gen -->

## Land, sea and production points

As your profession level rises you earn points in three pools: **land** (fighting on foot), **sea** (ship battle) and
**production** (gathering and crafting). You spend them in the profession window (Ctrl+S) on your profession's special
skills - one point raises one skill by one level. Every profession gets its first land points early (levels 3-15),
sea points from level 18 and production points from level 21; after that each profession grows towards its own
strength *(0.70)*.

Some special skills ask for more: another skill at a certain level, or a number of points already spent on the same
page. What a skill asks for differs from profession to profession; its tip in the window tells you. A locked skill is
faded and its tip says in red what is missing. What you have learned stays yours.

Points earned by profession level (land / sea / production):

<!-- gen:professions-points 3 15 18 30 45 60 90 120 -->
| Profession level | Royal Military Officer | Imperial Guardian | Caribbean Pirate | Treasure Hunter | Armed Businessman |
|---|---|---|---|---|---|
| 3 | 1 / 0 / 0 | 1 / 0 / 0 | 1 / 0 / 0 | 1 / 0 / 0 | 1 / 0 / 0 |
| 15 | 5 / 0 / 0 | 5 / 0 / 0 | 5 / 0 / 0 | 5 / 0 / 0 | 5 / 0 / 0 |
| 18 | 5 / 1 / 0 | 5 / 1 / 0 | 5 / 1 / 0 | 5 / 1 / 0 | 5 / 1 / 0 |
| 30 | 5 / 5 / 1 | 5 / 5 / 1 | 5 / 5 / 1 | 5 / 5 / 1 | 5 / 5 / 1 |
| 45 | 7 / 10 / 2 | 10 / 7 / 2 | 9 / 9 / 2 | 9 / 9 / 2 | 9 / 9 / 2 |
| 60 | 10 / 15 / 2 | 15 / 10 / 2 | 13 / 13 / 2 | 13 / 13 / 2 | 13 / 13 / 2 |
| 90 | 15 / 25 / 4 | 25 / 15 / 4 | 20 / 20 / 4 | 20 / 20 / 4 | 20 / 20 / 4 |
| 120 | 20 / 35 / 5 | 35 / 20 / 5 | 28 / 28 / 5 | 28 / 28 / 5 | 28 / 28 / 5 |
<!-- /gen -->

## The Profession Mentor chain

[[npc:28047|Verne (Profession Mentor)]] stands in [[scene:1024001|Athens City]], near the Skill Tutor and the way down to
the port. His 27 quests are the beginner's road: each one teaches a part of the game and starts the next. He only hands
them out while your profession level is **20 or lower**, so do them early - if you level fast, the last few steps may
no longer be offered.

![Verne's quest dialogue](shot:professions-mentor.png)

<!-- gen:professions-mentor-quests 740 -->
| Step | Quest | What to do | Profession EXP | Silver | Also |
|---|---|---|---|---|---|
| 1 | [[quest:740\|The Birth of New Hero]] | Optional: choose a profession (Ctrl+S) when you are ready, then talk to Verne (Profession Mentor) | 50 | 8,000 | one of Novice Cutlass (Old) or Novice Cutely (Old) or Newbie's Gun(Old) |
| 2 | [[quest:741\|Skill Master]] | Take any lesson at a Skill Tutor | 400 | 1,000 |  |
| 3 | [[quest:742\|Delicious Seafood]] | Defeat 1 Turtle and bring 5 Crab Pincers | 1,350 | 1,000 | Iron Ring(Ordinary) |
| 4 | [[quest:743\|Potion Purchase]] | Bring 1 Low-level Healing Potion, 1 Low-Level Recovery Potion | 2,903 | 1,000 |  |
| 5 | [[quest:744\|Go Hunting]] | Defeat 10 Pheasant, 10 Red Fox | 5,393 | 1,000 | Iron Ring(Ordinary) |
| 6 | [[quest:745\|Warm Cloth]] | Defeat 1 Goat, 1 Bellwether and bring 5 Fine Wool, 10 Wool | 9,203 | 1,000 |  |
| 7 | [[quest:746\|Collect Special Plants]] | Bring 4 Jute, 4 Linen | 24,945 | 2,000 | Pig Iron Pendant(Ordinary) |
| 8 | [[quest:747\|Collect Production Tools]] | Bring 1 Inferior Pickaxe, 1 Level 1 Mould, 1 Inferior Sewing Kit | 24,302 | 2,000 | one of Pig Iron Sword (Ordinary) or Pig Iron Falchion (Ordinary) or Basic Gun(Ordinary) |
| 9 | [[quest:748\|Dangerous Freak]] | Raise Bare-handed Fighting to level 1 | 62,875 | 2,000 |  |
| 10 | [[quest:749\|Defeat Depressed Poet]] | Defeat 1 Depressed Poet | 76,462 | 2,000 |  |
| 11 | [[quest:9640001\|The Honey Road]] | Go on the expedition The Honey Road | 7,000 | 2,000 |  |
| 12 | [[quest:750\|Businessman's First Try]] | Bring 5 Seafood | 33,764 | 2,000 | 20,000 Eloquence EXP; Pig Iron Badge(Ordinary) |
| 13 | [[quest:751\|Prepare for Sailing]] | Bring 1000 Provision, with 50 sailors aboard (a full crew, if your ship holds fewer) | 37,373 | 2,000 | Sea Mermaid |
| 14 | [[quest:752\|The First Order]] | Bring 10 Olive | 63,896 | 2,000 | 50,000 Eloquence EXP; one of Female Carol Robe (Ordinary) or Male Carol Robe (Ordinary) |
| 15 | [[quest:753\|Hunger Threat]] | Bring 5 Wheat, 5 Mutton | 52,421 | 5,000 | 100,000 Eloquence EXP |
| 16 | [[quest:754\|Business Knowledge]] | Raise Eloquence to level 2 | 35,892 | 5,000 | Bronze Ring(Ordinary) |
| 17 | [[quest:755\|Finance Management]] | Keep at least 1 silver in the bank | 35,892 | 5,000 |  |
| 18 | [[quest:756\|The King's Reward 1]] | Bring 400 Cannon Balls, 1 Ship Armour | 35,891 | 5,000 |  |
| 19 | [[quest:757\|King's Reward 2]] | Defeat 10 Crete Peg Leg Armed Ship, 10 Crete Iron Fist Armed Ship | 71,445 | 5,000 |  |
| 20 | [[quest:758\|Enhance Morale 1]] | Learn the special skill Grappling | 35,520 | 20,000 |  |
| 21 | [[quest:759\|Enhance Morale 2]] | Bring 1 Grappling Hook | 35,520 | 20,000 | Bronze Pendant(Ordinary) |
| 22 | [[quest:760\|Enhance Morale 3]] | Defeat 1 Crete Peg Leg Ship Captain, 1 Creten Iron Hand Ship Captain | 106,233 | 20,000 |  |
| 23 | [[quest:9640002\|Three at the Market]] | Hear the people of the three companies, then choose one of them or none | 30,000 | 20,000 |  |
| 24 | [[quest:761\|Genoa is seeking help 1]] | Defeat 10 Coyote, 10 Jackal, 10 Wild wolf | 140,770 | 20,000 |  |
| 25 | [[quest:762\|Genoa is seeking help 2]] | Bring 1 Wolf Lord Fang | 174,747 | 20,000 | Bronze Badge(Ordinary) |
| 26 | [[quest:763\|Take the First Action]] | Defeat 10 Steel Tooth Armed Ship, 10 Golden Eye Armed Ship | 173,901 | 20,000 |  |
| 27 | [[quest:764\|Star Ocean]] | Bring 1 Ordinary letter paper | 55,424 | 20,000 |  |
| 28 | [[quest:765\|Hunt Goat(Repeatable)]] | Defeat 20 Goat, 20 Bellwether | 34,640 | 0 |  |
| 29 | [[quest:766\|Slay Pirates(Repeatable)]] | Defeat 10 Crete Peg Leg Armed Ship, 10 Crete Iron Fist Armed Ship | 69,279 | 0 |  |
<!-- /gen -->

### Tips for the chain

- **Steps 1-2** ([[quest:740|The Birth of New Hero]], [[quest:741|Skill Master]]): choose your profession (the chain waits until you do), then take
  any lesson at the [[npc:100|Skill Tutor]] next to Verne. The weapon reward is picked to suit your profession.
- **Steps 3-6** (seafood, potions, hunting, wool): crabs and turtles on the [[scene:1024002|Athens Port]] beach,
  pheasants, foxes, Goats and Bellwethers in [[scene:1024999|Athens Suburb]]. Goats and Bellwethers carry both kinds of wool, Fine Wool less often. Buy the potions in a city shop.
- **Steps 7-8** (plants and tools): the Jute and Linen of step 7 grow wild in [[scene:1024999|Athens Suburb]]. Click a plant to pick it: on this task you need no skill and no hoe. The Linen a Trader sells is cloth and does not count. Then buy or make the tools.
- **Steps 9-10**: step 9 asks for Bare-handed Fighting, which you already have, so it completes at once; then beat the [[monster:260|Depressed Poet]] in the suburb - he hits
  back hard, so bring potions.
- **Step 11**: a small expedition up the hill behind Athens, five stops long and free of charge. Kyriakos the Waymaster takes you. Verne pays the same however far you get. The main tasks go on without it.
- **Steps 12-15** (first business and first voyage): buy goods, load 1,000 provisions and 50 sailors; [[quest:752|The First Order]] and [[quest:753|Hunger Threat]]
  send you to Istanbul and Alexandria by sea. Provisions and trade goods can be handed in over several trips.
- **Steps 16-17**: reach Eloquence 2 and keep a little silver in the bank.
- **Steps 18-22** (sea battle): buy cannon balls, armour and cannons from the Shipyard Boss, learn the Grappling
  special skill of Sea Battle, buy a grappling hook, then sink Crete pirate ships and their captains.
- **Step 23**: three companies have sent somebody to Athens to look for captains. Hear all three in the city, then tell Verne which company you like, or that you stay your own captain.
- **Steps 24-27**: the wolves near Genoa and their leader, more pirates, and a letter paper from the Alchemist.
- **Steps 28-29**: extra goat and pirate hunts for profession EXP.

## Profession outfits from merchants

Every profession has its own outfits: clothes for skill level 25, 35, 45, 55, 65, 75 and 95, and hats for level
55 and 95. You earn them in quests, Verne's above all, or find one in two dungeons, very rarely.

An outfit can only be put on by its own profession. Its tooltip names the profession, in red when it is not yours,
and quests offer you your own profession's pieces. If you wear a piece of another profession from earlier, it stays
on until you take it off. [[npc:28047|Verne]] in Athens exchanges such pieces in your bag for your own
profession's, of the same level and free of charge, but only once.

If you would rather pay for them, switch on **More outfits and weapons in shops** in the launcher's Options and start the
game again. Merchants then sell them for silver, and other captains buy them too. The switch is off unless you choose
it. What you bought stays yours if you switch it off again.

London, Seville and Lisbon sell to the Royal Military Officer; Genoa, Venice and Beirut to the Imperial Guardian;
Tortue, Algiers and Madeira to the Caribbean Pirate; Alexandria, Las Palmas and Athens to the Treasure Hunter;
Amsterdam, Venice and Quanzhou to the Armed Businessman. Lisbon, Beirut, Madeira and Athens only have level 25 to 55.
Athens also has level 25 and 35 for the four other professions. The merchants say whose outfits they have, and Verne
knows all the shops.

The same switch gives the smiths more weapons. Athens, Istanbul and Alexandria sell long blades, giant swords, long
guns and axes of level 11 and 21. In thirty other cities the smith has one of these kinds, at level 51 and 61. All of
them need both hands, except a few axes. They hit a little harder than the usual shop weapon and cost up to three
times as much; quest weapons from level 21 on are better. The Codex names the shops of each.

Clothes cost 154,200 silver at level 25, 393,000 at 35, 900,000 at 45, 2,700,000 at 55, 4,567,500 at 65, 6,750,000 at
75 and 12,150,000 at 95; hats cost 903,000 at level 55 and 6,075,000 at 95. A merchant pays far less when you sell one
back, and you need the skill level to wear it.

## Related

- [[guide:skills|Skills]] - the skills your profession leans on.
- [[guide:character-stats|Character stats]] - what your profession level adds to HP and SP.
