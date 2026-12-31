# The tutorial: a first expedition and the three companies

Design, no code yet. Two new steps in Verne's chain: a small expedition from Athens, and three speakers who look for captains.
Owner, 2026-12-27: "as part of tutorial quest chain player should be tasked with joining one of the three new organisations (with
an option to refuse) and also sent on an easy expedition from athens".

The run itself (stops, fights, treasure, words on the way) belongs to docs/design/expeditions.md (branch `expeditions-design`). This page
has the steps around it. Both sides are agreed (2026-12-27); names may still change.

## 1. The chain today, and where the new steps go

Level = profession level from quest rewards alone; play adds more.

| Part | Steps | Where | Level after it | Pays |
|---|---|---|---|---|
| Prologue | 24100, 24101: the letter for Langer | ship, Athens Port | 1 | 3,000 silver |
| Novice Task | 1000-1006: Trader, shipyard, 10,000 silver, Voyage 11, 10 pirate ships, a title | Athens, open sea | 1 | 1,500 silver, Eloquence, Sea Battle |
| Newbie Guide | 614-617: a lesson, 5 Bellwethers, 5 Seafood, 8 pirate ships | Athens and its waters | 7 | 14,000 silver |
| Verne, on land | 740-749: profession, lesson, hunting, wool, plants, tools, the Depressed Poet | Athens, port, suburb | 13 | 21,000 silver, a weapon, rings |
| **New A** | **The Honey Road, a first expedition** | **from Athens, on foot** | **13** | **2,000 silver, 7,000 EXP, the loot of the run** |
| Verne, trade | 750-755: Seafood, provisions and 50 sailors, Olive (Istanbul), Wheat and Mutton (Alexandria), Eloquence 2, bank | Athens, two voyages | 16 | 21,000 silver |
| Verne, guns | 756-760: balls and armour, 20 pirate ships, Grappling, a hook, two pirate captains | shipyard, Crete | 18 | 70,000 silver |
| **New B** | **Three at the Market** | **Athens City** | **18** | **20,000 silver, 30,000 EXP** |
| Verne, Genoa and after | 761-764: 30 wolves, their leader, 20 pirate ships, letter paper | Genoa, open sea | 21 | 80,000 silver |
| Verne, repeats | 765, 766 | Athens, Crete | 21 | |

- **A after 749** closes the land half. The captain can fight, has a real weapon and knows potions. No ship is needed, and the first
  trade voyage follows as something quieter.
- **B after 760** closes the sea half. The captain has traded, sailed and fought, so there is something to choose with.
  All three companies ask for skill 10 in their own field. The chain's rewards alone give Eloquence 10 with step 753. Voyage 11 is a
  Novice Task. Sea Battle was measured on 2026-12-27 (`TutorialStepsTests`): the 20 ships of 757 alone, sunk from a rebuilt Light Armed Ship, give
  Sea Battle 8. The Novice Task's ten ships and the crews of 760 add to it, but a captain who does only the chain may be a level or two
  short of the Black Pennant's 10. Verne then says so with the level the captain has, the Voyage Log names the 10, and the step doesn't expire. In a starter ship 757 can't be done
  at all, as before.
- The way there, from Verne in straight lines and at an even speed (a lower bound): Genoa 2.3 minutes, Istanbul 2.6, Lisbon 3.0, London 4.1.
- The next step, 761, leads to Genoa anyway.
- Pay is what the neighbouring steps pay. Together the two add 70,000 EXP; the chain still ends at level 21, as
  `NovicePaceTests` demands.
- **Neither step blocks the chain.** 750 and 761 keep the demands they have today. Who says "another time" to A or B finds Verne's
  next task beside it.

## 2. The three companies

**Meeting them.** Three people of the companies stand in Athens City, each within a short walk of Verne, about as far from him as
the others. All three hold the second rank: colleagues a little ahead, not leaders.

| Speaker | Company | Stands |
|---|---|---|
| Edith Larkin, Writer | East India Company | by the Bank Clerk |
| Simão Pinho, Chainman | Astrolabe Society | on the open square, one end of his chain tied to the bench there (the square has no lamp post) |
| Zita Corradi, Boarder | Black Pennant Company | by the way to the port, sitting on a keg, her meal on a crate beside her, the other keg free for a guest |

The same three questions can be asked of each: what the company does, what one would do there, what it costs. None of them speaks
badly of the others, and none asks twice. Verne lists them in a new order for each captain, so no company is always first.

**Two parts, so that nobody is held up:**

1. **Three at the Market** (chain step) ends in Athens. The captain hears the speakers and tells Verne: London, Lisbon, Genoa, or none.
   The pay is the same for all four answers, and 761 starts.
2. **A Name in a Book** follows for those who named a company. It stays in the Voyage Log beside the chain, without a time limit,
   and **Take me there** leads to the first person of that company. It ends by itself where the captain gets the first rank. Verne
   pays nothing for it; the company's own first task gives a coat and a hat, as today.

| Answer | First person | Then |
|---|---|---|
| London | Amira Haddad, camp outside Istanbul | a letter to the hall in London (9610101) |
| Lisbon | Beatriz Arroyo, hall in Lisbon | the Genoa Cave and back (9620101, 9620102) |
| Genoa | Ottavio Morosco, hall in Genoa | one raider off Corsica and back (9630101, 9630102) |

The companies' own first tasks stay as they are. The ways are not equally long: Genoa is the shortest, Lisbon and London lie beyond
Gibraltar. The hold needs provisions; Verne says so.

**The speakers stay, and talk to everybody.** Their talk does not hang on Verne's step. Any captain can have it at any time: before the
step, after refusing Verne at the first word, as a member of a company, as an old character, with or without a profession. Hearing one
to the end is remembered in every case (`heard-eic`, `heard-astrolabe`, `heard-blackpennant`), once and for good, and pays nothing by itself. Whoever has heard
some of them before Verne's step can name those companies to him at once. The speakers carry no quest mark after a refusal.

**Joining is not a last word.** One can be in all three books until the oath at rank 7. Verne says so before the choice and after it,
and each speaker says so when asked what it costs. Joining another company than the one named ends "A Name in a Book" just as well.

**Refusing** is an answer, not a pause. It can be given at Verne's first word, after hearing all three, or later while "A Name in a
Book" is open. It has its own ending and the same pay, and the chain goes on. No mark and no message asks again. The doors stay open:
Amira, Beatriz and Ottavio take anybody at any time, as today.

**Who is in a company already** hears one short talk and is paid.

## 3. The first expedition

One quest around the run: Verne gives it, Verne takes the report. The run is **The Honey Road**, up to the beekeepers of Hymettus outside
Athens. **Kyriakos**, the expedition master of Athens, starts it some 13 m from Verne and explains the rules; Verne only points to him.
**Photini** leads the caravan and stands at every stop: go on, rest, go home.

| Stop | Teaches |
|---|---|
| 1: two paths | a choice of two ways |
| 2: a beekeeper | a skill check in a talk: Eloquence, Planting or Bare-handed Fighting, or no check at all by carrying his hives. Failing costs a little health, never the run |
| 3: two weak enemies | a small fight |
| 4: the camp | the plain question: home now with what you have, or on? |
| 5: the honey thief | the last fight and his chest |

- Always the same run, about 10 to 15 minutes (estimate). The enemies are level 6, the thief level 8, so a captain of level 13 wins alone
  without pet or company. The expedition agent checks this by simulation when it is built.
- It costs nothing and asks for nothing. Being beaten costs nothing either. It can be repeated at Kyriakos at any time.
- The step counts with every ending: treasure, home early, beaten. The pay is the same; only the loot differs. If going home early
  paid less, the tutorial would teach never to do it. Verne has other words for each ending; the first one is remembered as `exp-first-treasure`, `exp-first-early` or
  `exp-first-beaten`, and a later run does not change it.
- A closed game does not end the run; it goes on at the same stop.
- No company runs this expedition, or it would be an advertisement for one of the three.

## 4. Old characters, bots, achievements

**Old characters.** Both steps are offered at Verne with his usual yellow mark, to everybody who has done 749 (A) or 760 (B), or is past
level 13 (A) or 18 (B). The second rule is for those who play without a profession: they never had Verne's chain. Nothing starts by itself,
no window opens and no message is sent; the release notes tell it. The pay is the same. Members of a company get the short talk.

**Bots.** The two steps are left out for player bots and the population simulator at first. They go on with 750 and 761, which don't
depend on the new steps. Later a bot may take A once bots can play expeditions.

**Achievements** (proposal for docs/design/achievements.md; none can be missed by an answer):

| For | Counts for old characters |
|---|---|
| coming home from the Honey Road, with any ending | from the first run on |
| its chest, on any run | from the first run on |
| hearing all three speakers | when done; open to everybody at any time, also after refusing Verne or joining a company |
| the first rank in any company | at once, from the rank they have |

Refusing gets no achievement of its own. It would be lost to everybody who joined, and it would make a friendly answer into a thing to collect.

## 5. The talks

"→" is the page an answer leads to. **accept** takes the step, **done** hands it in, *leave* ends the talk and keeps everything open.

### A. The Honey Road: Verne, the offer

**start:** You beat the poet. He'll be writing about it by now, so I'd leave town for a day. How do you feel about a walk?

**start, for a captain who never had Verne's tasks:** You look as if you've been at sea too long, and I say that to everybody. How do you feel about a walk?
- What sort of walk? → sort
- I've only just sat down. → *leave*

**sort:** Up Hymettus, to the beekeepers. Kyriakos sends people up there, he's just over by the Skill Tutor. You're back before supper, unless you like it.
- And if it goes wrong? → home
- I'll go. → **accept**
- Another time. → *leave*

**home:** Then you turn round. Half a sack is a good day. I once went on for the other half, and that's how I got this knee. Go as far as you like, I pay the same.
- I'll go. → **accept**
- Another time. → *leave*

**While it is open:** Not gone yet? Kyriakos is over there, the one who looks as if he's leaving. Take a few potions.

**Voyage Log:** Verne thinks I should leave Athens for a day. Kyriakos, near the Skill Tutor, sends people up Hymettus to the beekeepers. It is a small expedition of five stops. Verne pays the same however far I get, and he told me about his knee.

### A. The Honey Road: Verne, the report

**start, with the treasure:** All the way to the end, and on your own feet. Is that honey on your sleeve? Don't wipe it off, that's a waste. What was the worst of it?
- The last fight. → fight
- Deciding to go on. → on

**fight:** It would be. They keep the big one at the back, I've never understood why. → end

**on:** Yes. The fights get easier. That doesn't. → end

**start, home early:** Back already, and nothing missing. What made you turn round?
- I was out of potions. → potions
- I had a bad feeling. → feeling

**potions:** So you counted them. I've known captains with six ships who don't. → end

**feeling:** Good. Have those. I didn't, and now I can tell you when it's going to rain. → end

**start, beaten:** Sit down. No, properly, with your back to something. What was it?
- It hit harder than I thought. → harder
- I should have gone home. → sooner

**harder:** They do, the first time. Keep one potion for the end, and don't start the end without it. → end

**sooner:** One stop sooner than you want to. That's the whole trick, and nobody believes it until they've sat where you're sitting. → end

**end:** Well, that's an expedition. There are longer ones, with worse forks. This is for today. The beekeepers would have you again, Kyriakos keeps the list.
- Thank you, Verne. → **done**

### B. Three at the Market: Verne, the offer

**start:** Two pirate captains, and you came home in the same ship you left in. People talk about that. Three of them have asked me for your name.

**start, for a captain who never had Verne's tasks:** People talk about you, Captain. I only listen. Three of them have asked me for your name.
- Who? → who
- I'd rather not be talked about. → modest

**modest:** Too late, I'm afraid. But they only want to ask you something, and you're allowed to say no.
- Who are they? → who
- Then it's no. I'm my own captain. → own

**who:** Three companies. London trades, Lisbon looks for things, Genoa fights for pay. Each has somebody here in Athens. They have lunch together, but don't tell their offices.
- What do they want with me? → want

*(The order of the three changes from captain to captain.)*

**want:** Somebody who comes back. Go and hear them, they're all in the city. Then tell me what you think. You can sign with one, or with none. I've known happy captains of both kinds.
- If I sign, is that for good? → good
- I'll hear them. → **accept**
- No need. I'm my own captain. → own
- Another time. → *leave*

**good:** No. It's a name in a book, and a coat. You can be in all three books at once, and work for all three. At the seventh rank each of them asks for an oath, and only then do you have to choose one. That's a long way off, and they ask you first.
- I'll hear them. → **accept**
- No need. I'm my own captain. → own
- Another time. → *leave*

**own:** All right. I'll tell them. They'll be sorry for about a minute each, and then it's lunch. Here, this is yours either way, it was never for signing. And if you feel like it one day, the doors are in London, Lisbon and Genoa. Nobody will ask what kept you. Those three stay in town, by the way. They're good company, even for a no.
- Thank you, Verne. → **done** *(remembers company-refused)*

**start, for a member of a company:** Three people have asked me for your name, and now one of them tells me it's in a book already. The other two took it well. Here, this is yours all the same.
- Thank you, Verne. → **done**

**While it is open** *(first line of the report talk, nobody heard yet)*: You haven't talked to any of them yet. The writer is by the bank, the one from Lisbon is on the square, and the one from Genoa is wherever the food is.

**Voyage Log:** Three companies would like my name in their books: the East India Company, the Astrolabe Society and the Black Pennant. Each has somebody in Athens. I am to hear them and tell Verne what I think. I may say no to all of them, and signing is not for good.

### B. Edith Larkin, Writer of the East India Company

**start:** Good day, Captain. I may take two minutes of your time. The Company is strict about minutes.
- What does the Company do? → what
- What would I do there? → do
- What does it cost me? → cost
- I've heard enough, thank you. → heard *(remembers heard-eic)*

**what:** We buy things where they are cheap and sell them where they are not. In between there is a great deal of sea, and even more paper. I like the paper.

**do:** Carry something, and arrive with all of it. You would be surprised. After that they let you trade. After that they ask for your opinion, and I am told there are biscuits.

**cost:** Nothing. You sign a book and you get a coat. You may work for the other two as well, the Governor calls it a broad education. At the seventh rank she asks for an oath to us alone. She reads it to you first, and one may say "not yet".

**heard:** Then we have forty seconds left, and I shall go and buy a peach. If it is to be London, begin with Amira Haddad. She has a camp outside Istanbul. You should be able to haggle a little before you go.
- Good day. → *leave*

### B. Simão Pinho, Chainman of the Astrolabe Society

**start:** Could you step to the left? A bit more. Thank you, you were standing on forty-one. I'm measuring the square. Nobody asked me to.
- Then why measure it? → why
- What does the Society do? → what
- What would I do there? → do
- What does it cost me? → cost
- I'll leave you to it. → heard *(remembers heard-astrolabe)*

**why:** The map says forty paces across. It's forty-one and a half! People have walked over it every day for a hundred years, and nobody told the map.

**what:** We go to places and write down what's there. Also when it's nothing. I once handed in three pages about an empty hole, and Beatriz read them twice.

**do:** Hold the other end of this, to begin with. The bench is good at it, but it doesn't travel. Later they send you to places, and then to places that aren't on anything yet.

**cost:** A pair of boots now and then. No, nothing, honestly. You sign, you get a coat, and the other two can have you on the days between. There's an oath at the seventh rank, just to us. They ask first, and you can say "not yet" for as long as you like.

**heard:** Mind the chain. If it's us, it's Lisbon, the house by the tower. Ask for Beatriz Arroyo. She'll want to know that you can find your way at sea. And if it isn't us, and you find something deep, would you tell me how deep?
- I will. → *leave*

### B. Zita Corradi, Boarder of the Black Pennant

**start:** I'm eating. Talk, I can do both.
- What does the Black Pennant do? → what
- What would I do there? → do
- What does it cost me? → cost
- Enjoy your meal. → heard *(remembers heard-blackpennant)*

**what:** We fight for money. There's a paper that says who, and it says when it stops. When it stops, we stop. You'd be amazed how many people leave that bit out.

**do:** Carry powder, and walk. Then boarding, that's me. You go over the rail, you shout, mostly they give up. Then guns. After guns I don't know, those people have chairs.

**cost:** You bring him one pennant, so he knows you're not a talker. You get a coat. Work for the other two if you like, he says somebody here ought to be able to count. At the seventh rank there's an oath, us and nobody else. He asks you first. You can say "not yet". He's got soup, he can wait.

**heard:** Genoa. Ottavio Morosco. He'll want somebody who can handle a ship in a fight. If you don't come, that's all right too. Olive?
- Thank you. → *leave*
- No, thank you. → *leave*

*(On all three: the pages what, do, why and cost lead back to the questions. The word is kept with the answer that leads to "heard", so closing the window there loses nothing.)*

### B. Three at the Market: Verne, the report

**start:** Well? They've all been past to ask how it went. I said I didn't know, and it was true.
- London, the East India Company. *(when heard-eic)* → london
- Lisbon, the Astrolabe Society. *(when heard-astrolabe)* → lisbon
- Genoa, the Black Pennant. *(when heard-blackpennant)* → genoa
- None of them. I'm my own captain. → none
- If I sign, is that for good? → again
- I'm still thinking. → *leave*

**again:** No. You can be in all three books and work for all three. Only the oath at the seventh rank asks you to choose one, and they ask you first. → start

**london:** Then go to Istanbul. Yes, I know. Amira Haddad has a camp outside the city, and she'll give you something to carry to the hall in London. Fill the hold with provisions, it's a long way round. *(below Eloquence 10:* She asks for Eloquence 10, and yours is {level}. That comes by itself, with every good sale.*)* And you're not married to them. The other two would still have you, right up to the oath.
- Thank you, Verne. → **done** *(remembers company-eic)*

**lisbon:** Beatriz Arroyo, in the Society's house in Lisbon. Take provisions, it's the far side of Gibraltar. She'll send you somewhere damp first, she does that with everybody. *(below Voyage 10:* She asks for Voyage 10, and yours is {level}. That comes by itself, with the miles.*)* And you're not married to them. The other two would still have you, right up to the oath.
- Thank you, Verne. → **done** *(remembers company-astrolabe)*

**genoa:** Ottavio Morosco, in the house of the Black Pennant in Genoa. Don't tell him how brave you were. Everybody tells him that. *(below Sea Battle 10:* He asks for Sea Battle 10, and yours is {level}. That comes by itself, with every fight at sea.*)* And you're not married to them. The other two would still have you, right up to the oath.
- Thank you, Verne. → **done** *(remembers company-blackpennant)*

**none:** Good. I'll tell them. They'll be sorry for about a minute each, and then it's lunch. Here, this is for listening, and you did listen. The doors stay where they are, in London, Lisbon and Genoa. If you walk through one in ten years, nobody will ask what kept you.
- Thank you, Verne. → **done** *(remembers company-refused)*

### B. A Name in a Book

**Voyage Log, London:** I told Verne London. Amira Haddad of the East India Company has a camp outside Istanbul and gives new people their first errand. They ask for Eloquence 10. There is no hurry, and it is not for good before the oath at rank 7.

**Voyage Log, Lisbon:** I told Verne Lisbon. Beatriz Arroyo takes people on in the Astrolabe Society's house, by the tower on the square. They ask for Voyage 10. There is no hurry, and it is not for good before the oath at rank 7.

**Voyage Log, Genoa:** I told Verne Genoa. Ottavio Morosco signs people on in the house of the Black Pennant. They ask for Sea Battle 10. There is no hurry, and it is not for good before the oath at rank 7.

**Verne, while it is open:** No hurry. The book has been lying there for years, it can lie a bit longer.
- I've thought about it. I'll stay my own captain. → stay
- I'm on my way. → *leave*

**stay:** Then stay it. You've been paid, and I don't take things back. If you think about it once more, the door is where it was.
- Thank you, Verne. → **done** *(remembers company-refused; the step closes)*

**Verne, after the step was struck from the Voyage Log:** Your note about London *(Lisbon, Genoa)* was on my table again this morning. Do you want it back? The house is still there, and so is the book.
- Yes, please. → **accept**
- No. I'll stay my own captain. → away
- Another time. → *leave*

**away:** Then I'll light the lamp with it. If you think about it once more, the door is where it was.
- Thank you, Verne. → **done** *(remembers company-refused; the step closes and Verne has no mark any more)*

**When the name is in the book** (message): Your name is in the book. Verne in Athens would like to see the coat.

### Afterwards

A speaker who has not been heard yet always opens with the full talk above, whatever the captain told Verne. The lines below come once
that speaker has been heard, with the answer "Tell me again about your company." → what, do, cost.

| Who | To whom | Line |
|---|---|---|
| Verne | a member | So that's the coat. Turn round. Hm. It's a good coat. |
| Verne | who refused | Still your own captain? Good. Somebody has to be. |
| Edith | a member of hers | Good day, colleague. Your handwriting has been mentioned. |
| Edith | a member elsewhere | I hear it was another book. Congratulations. I mean that, I have it in writing. |
| Edith | who refused | Good day, Captain. I had a very good peach. |
| Simão | a member of his | You've been in the cave! Is it still damp? Write that down. |
| Simão | a member elsewhere | Oh, good, you found something. Have you been anywhere deep? |
| Simão | who refused | Forty-one and a half, still. I check on Thursdays. |
| Zita | a member of hers | You're one of us. Then you can sit on the other keg. |
| Zita | a member elsewhere | Not us, then. Fine. Olive? |
| Zita | who refused | Captain. Olive? |

## 6. What has to be built

- Conversations with choices outside the companies' quests, and for a person without a quest (the speakers). The page and answer
  format is there.
- The speakers' talks and the three `heard-*` words work without Verne's step, for every character, also in old saves.
- An answer in an offer that takes and hands in the step at once ("own").
- Two conditions for a line: "is a member of a company", and the ending of the expedition (a remembered word).
- A person of the companies can sit (`Sits` in companies.json) on the seat at that spot, which the server keeps for that person; `crate-meal` in seats.json is a crate with a meal on it and no place to sit.
- A quest kind that is done with the first rank in any company; another, `Expedition`, for "a run of athens-honey-road that began
  after the step was taken has ended".
- An offer rule "this quest done, or this level" for old characters.
- 750 and 761 keep 749 and 760 as their demand. The level window (1-20) follows `Next` today, so it has to accept the old
  predecessor too, or captains above level 20 would lose 750 and 761.
- Three people with places in Athens City that keep clear of doors, guards and bounty boards, and three looks with fitting voices.
- Tests: the pace of the chain, all four answers and the refusal at each of its three places, old characters with every state of the
  chain, all three speakers heard after a refusal at Verne's first word, as a member and on an old save, the texts in six languages, guide pages `professions`, `getting-started` and `companies`.

## 7. Decisions of 2026-12-27

The three questions of this page went to the owner with the coordinator's recommendation. He saw them on 2026-12-27 and did not object, so they
are built this way:

1. **The tutorial goes on while the captain travels to the hall.** "A Name in a Book" runs beside the chain.
2. **The pay is the same for every ending of the first expedition,** also when beaten.
3. **Old characters get both steps with full pay,** at Verne, without any message.

A rule of the expeditions, from the coordinator on the same day: **who loses a fight has ended the expedition**, on every length. For the Honey Road that is
the ending `exp-first-beaten`; the step counts and pays all the same.
