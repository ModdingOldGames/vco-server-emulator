# Astrolabe Society: all quest texts

Made by `tools/company_quest_texts.py` from `data/game/company-quests.json` and `companies.json`: change the texts there.

How to read it: each numbered line is one page of the conversation window. The lines in italics are the player's answers,
with the page they lead to. A question that has been asked is not offered again. A quest that waits for something is in
the game's data and switched off until that is built.

## 1. A Lamp and a Rope

*Needs:* Voyage 10. *Pays:* 30 standing, 3,000 silver, rank 1: **Lamp Carrier** and its outfit.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** You're standing on Iceland. No, stay, it's only the floor. Everyone does it, and Iceland has had worse.

- *Is this the Astrolabe Society?* -> to 2
- *I'm looking for work.* -> to 3

**2. Beatriz Arroyo:** What's left of it. We go to places and write down what is there. You'd be surprised how many people do only one of the two.

- *I'm looking for work.* -> to 3

**3. Beatriz Arroyo:** There's a cave under Genoa, on the sea side. Quiet, a bit damp, bears no grudges. Go in with a lamp and a rope, look at the water, and tell me what the tide does there.

- *That's all?* -> to 4
- *I'll go.* -> takes the quest
- *Another time.* -> leaves

**4. Beatriz Arroyo:** It's a question about you, not about the cave. The cave and I have known each other for years.

- *I'll go.* -> takes the quest
- *Another time.* -> leaves

**When the skill is still too low:** You can hardly find the door again, I watched you. Sail a little more first. The cave won't move.

**Asked again before it is done:** Genoa, the sea cave. There's a way from the suburb and one from the water. Mind your head, she's low at the front.

### Step 1: go to Genoa Cave

**Journal:** Beatriz Arroyo of the Astrolabe Society wants to know what the tide does in the sea cave of Genoa. She already knows. It is me she wants to know about.

### Step 2: talk, then Beatriz Arroyo (President of the Astrolabe Society)

**Journal:** I stood in the cave until my feet were cold. The water hardly moved. But on a post by the wall somebody has cut tide marks, neat and deep, up to the height of my chest. Beatriz Arroyo is waiting in Lisbon.

**1. Beatriz Arroyo:** Well? How is she? What does the tide do?

- *Nothing. It hardly moves.* -> to 2 (the game remembers this)
- *It comes up to the chest.* -> to 3 (the game remembers this)

**2. Beatriz Arroyo:** Nothing. Do you know how many people come back and tell me about the great flood? They think I'd be disappointed. That sea has no tide to speak of. It never had.

- *Then who cut the marks?* -> to 5

**3. Beatriz Arroyo:** Did you see that, or did you read it off the post?

- *I read it off the post.* -> to 4

**4. Beatriz Arroyo:** That's honest, if a little late. People believe what is carved. Remember how easily you did. That sea has no tide to speak of.

- *Then who cut the marks?* -> to 5

**5. Beatriz Arroyo:** Tomé Salgado. Twenty-four years ago he measured a tide that isn't there. He was the best eye we ever had, so he wasn't mistaken. I've been cross with that post ever since.

- *What happened to him?* -> to 6
- *And me?* -> to 7

**6. Beatriz Arroyo:** He sailed, and he didn't come home. That's the short one. You'll get the long one when you've carried a few more lamps.

- *And me?* -> to 7

**7. Beatriz Arroyo:** You went, you looked, you came back. That's all it takes, and most people miss one of the three. Your name goes on the wall by the lamps.

- *Thank you.* -> ends the talk, the step is done

**Last words:** The shirt is second-hand. It has been to more places than you, so be polite to it.

## 2. The First Plate

*Needs:* Voyage 20, a weapon skill of 5, rank Lamp Carrier. *Pays:* 60 standing, 14,000 silver, rank 2: **Chainman** and its outfit.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** Do you see that frame, with nothing in it? That's a great astrolabe. It needs five brass plates, one for each latitude. Without them it's a very expensive hoop.

- *Where are the plates?* -> to 3
- *What do they do?* -> to 2

**2. Beatriz Arroyo:** Every plate is the sky over one place. You lay in the one for where you are, and it tells you the hour, the stars, the way home. He took all five.

- *Where are they now?* -> to 3

**3. Beatriz Arroyo:** The frame came back with a trader, eleven years after Tomé. The plates didn't. I thought they were with him, wherever he is. And then you bring me a tide that isn't there.

- *You think the marks mean something.* -> to 4

**4. Beatriz Arroyo:** Seven marks, going up. I've had it on my mind since you left. What if they aren't for water? What if it's only seven, and then down? Seven paces from the post, and dig.

- *I'll take a shovel.* -> takes the quest
- *Let me think.* -> leaves

**When the skill is still too low:** Not yet. Wet sand is heavier than it looks, and you still sail like someone reading the instructions.

**Asked again before it is done:** Seven paces from the post. Your paces will do. He had short legs and never admitted it.

### Step 1: dig up First Brass Plate

**Journal:** Arroyo thinks the marks on the post in Genoa Cave were never about the tide. Seven marks: seven paces, and then down. On the spot I use Explore.

### Step 2: deliver First Brass Plate, then Beatriz Arroyo (President of the Astrolabe Society)

**Journal:** Under the sand lay a round brass plate, wrapped in sailcloth and tar. Whoever buried it meant it to keep. Beatriz Arroyo has waited twenty-four years for this.

**1. Beatriz Arroyo:** Give me a moment. No, don't turn round, I'm only cleaning my spectacles.

- *It was wrapped in sailcloth.* -> to 3
- *Take your time.* -> to 2

**2. Beatriz Arroyo:** I have been taking it since before you were tall. Show me.

- *It was wrapped in sailcloth.* -> to 3

**3. Beatriz Arroyo:** That's his knot. He tied everything as if it had to last a winter. So he didn't lose it. He put it there.

- *Why bury a plate?* -> to 4
- *Does it fit the frame?* -> to 5

**4. Beatriz Arroyo:** If you want nobody to find a thing, you throw it in the sea. If you bury it and leave a mark, there's somebody you hope for.

- *Does it fit the frame?* -> to 5

**5. Beatriz Arroyo:** Listen. Did you hear that click? It fits. And look at the numbers. I know every coast from here to Bombay by her figures, and I have never met this one.

- *Then who has?* -> to 6

**6. Beatriz Arroyo:** I know a man. He'll be unbearable about it. But first you're a Chainman. It means you hold the other end of the chain and don't let go because it's raining.

- *I won't let go.* -> ends the talk, the step is done

**Last words:** He used to say that too. Go and eat something.

## 3. Numbers in the Wrong Order

*Needs:* rank Chainman. *Pays:* 50 standing, 10,000 silver.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** I've had the plate on my knees for three nights. It is good brass, good work, and it describes no place on this earth. Or I have become stupid. I would like a second opinion on which.

- *Who could tell?* -> to 2

**2. Beatriz Arroyo:** Ibrahim al-Falaki. He is digging outside Alexandria, in the sand, for something that isn't there either. He once corrected the date on my birthday letter.

- *I'll take it to him.* -> takes the quest
- *Later.* -> leaves

**Asked again before it is done:** Alexandria, outside the walls. You'll see a trench as straight as a sermon. He'll be the one telling it to be straighter.

### Step 1: deliver First Brass Plate, then Ibrahim al-Falaki (Astronomer)

**Journal:** The plate fits the great astrolabe, but its numbers fit no place that Arroyo knows. I am taking it to Ibrahim al-Falaki, who digs outside Alexandria.

**1. Ibrahim al-Falaki:** Please stand to the left. You are on the fourteenth century. Thank you. What have you brought me?

- *A plate from the great astrolabe.* -> to 2

**2. Ibrahim al-Falaki:** From Beatriz. Then she has found the first of them. And she sends it, instead of a letter saying so. She must be very excited.

- *She says the numbers are wrong.* -> to 3

**3. Ibrahim al-Falaki:** Numbers are never wrong. They are only sometimes answers to another question. Let us see. This star cannot stand here. This one can, but not on the same night. And yet each line is cut with great care.

- *So he made a mistake?* -> to 4
- *So he did it on purpose?* -> to 5

**4. Ibrahim al-Falaki:** One mistake, yes. I make one every spring, to stay modest. But eleven, all by the same amount? That is not a mistake. That is a habit, or a message.

- *So he did it on purpose?* -> to 5

**5. Ibrahim al-Falaki:** My students cheat. When a boy copies his neighbour, he changes the order so that I shall not see it. So I read it backwards. Please hold this end. There. Backwards, it is Beirut.

- *Why would he hide Beirut?* -> to 6

**6. Ibrahim al-Falaki:** I do not know. I like that sentence very much, I use it far too seldom. Tell Beatriz there is a sea cave below the town, and a boat in it that nobody has ever claimed.

- *I'll tell her.* -> ends the talk, the step is done

**Last words:** Leave the plate with me tonight. It will travel to Lisbon with my own man, and he does not know what it is worth. That is why it will arrive.

## 4. The Beirut Boat

*Needs:* Voyage 30, a weapon skill of 10, rank Chainman. *Pays:* 70 standing, 20,000 silver, rank 3: **Sounder** and its outfit.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** Backwards! I looked at it for three nights and he reads it backwards before lunch. Did he say anything about my birthday?

- *He said Beirut.* -> to 2

**2. Beatriz Arroyo:** The cave below the town. I know the boat he means. Everybody in Beirut has an uncle who knows whose it is. But I never went in, because of who lives there.

- *Who lives there?* -> to 3

**3. Beatriz Arroyo:** Smugglers. Not a wicked lot, but they don't like lamps. Tomé had a tender with him, a small boat for landing in bad places. If that's her, there'll be something of his aboard.

- *And the smugglers?* -> to 4
- *I'll look.* -> takes the quest
- *Not now.* -> leaves

**4. Beatriz Arroyo:** I'd ask them first, and I'd ask with one hand on my sword. They've turned the place into a store, and they won't thank you for remembering it was a ship.

- *I'll look.* -> takes the quest
- *Not now.* -> leaves

**When the skill is still too low:** Not with those arms. There are six of them, and they'll be at home. Learn to handle a weapon a little better, and come back to me whole.

**Asked again before it is done:** The sea cave below Beirut. She's a handsome cave, too good for the company she keeps.

### Step 1: defeat 6 x Beirut Smuggler

**Journal:** The boat in the sea cave of Beirut may be Salgado's tender. Six smugglers use it as a store now. If anything of his is left aboard, one of them will have it.

### Step 2: deliver Ship's Slate, then Beatriz Arroyo (President of the Astrolabe Society)

**Journal:** It is Salgado's tender. The smugglers kept their accounts on an old ship's slate, and under their chalk there is older writing, scratched in. Arroyo knows his hand.

**1. Beatriz Arroyo:** That's his. Look at those sevens. Nobody else puts a hat on a seven. What did they write on top?

- *Brandy, mostly.* -> to 2
- *What did he write?* -> to 3

**2. Beatriz Arroyo:** That would have pleased him. He was never too good for other people's chalk. Wipe it, gently.

- *What did he write?* -> to 3

**3. Beatriz Arroyo:** A list of stores. Water, flour, blankets. Dried fish. He always bought too much, but this. Flour for sixty.

- *How many were aboard?* -> to 4

**4. Beatriz Arroyo:** Nine. I would have been the tenth. So who eats for fifty more? And here, further down. Blankets, small. He's underlined small.

- *Children?* -> to 5

**5. Beatriz Arroyo:** I don't know, and I'm not going to guess, because I'd guess what I want. You write down what is there. There is flour for sixty, and small blankets.

- *What comes next?* -> to 6

**6. Beatriz Arroyo:** The next plate, when we know where. Until then you are a Sounder: the one who drops the line and says how deep it is, even when the captain would like another number.

- *As deep as it is.* -> ends the talk, the step is done

**Last words:** Small blankets. Twenty-four years I've been angry with that man for the wrong thing, perhaps. Off with you.

## 5. Someone Dug Here

*Needs:* Voyage 40, a weapon skill of 20, rank Sounder. *Pays:* 70 standing, 40,000 silver, rank 4: **Surveyor** and its outfit.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** I've been laying the slate against the plate. Flour, water, blankets, and in the corner a small drawing. I took it for a stain. It's a jackal, lying down, and it's looking at a well.

- *A place?* -> to 2

**2. Beatriz Arroyo:** Outside Alexandria, half a day from Ibrahim's trench. I was there with Tomé when we were both too young to know anything. We ate dates and quarrelled about the moon. He'd remember that.

- *And the second plate is there?* -> to 3
- *I'll go and dig.* -> takes the quest
- *Not now.* -> leaves

**3. Beatriz Arroyo:** If he wanted me to find it, yes. He never could ask for a thing straight out. He'd leave it lying where you'd fall over it.

- *I'll go and dig.* -> takes the quest
- *Not now.* -> leaves

**When the skill is still too low:** That desert is patient, and you aren't yet. Walk a few more coasts, and come and ask me again.

**Asked again before it is done:** The well with the jackal, outside Alexandria. If there's a date palm, that one's mine. I spat out the stone.

### Step 1: dig up Dealer's Tag

**Journal:** On Salgado's slate there is a jackal lying down beside a well. Arroyo knows the place, outside Alexandria, from the days when they travelled together. The second plate should be there.

### Step 2: talk, then Ibrahim al-Falaki (Astronomer)

**Journal:** Somebody was there before me. In the ground there is a round, empty hole, a few years old, and in it lay a paper tag on a string: a number, a price, and the letters C. V. Al-Falaki is not far away.

**1. Ibrahim al-Falaki:** You are carrying it by the string. That is correct. One should not touch it more than necessary, it is a very disagreeable object.

- *You know what it is?* -> to 2

**2. Ibrahim al-Falaki:** A dealer's tag. Cornelius Voss ties one to everything he takes out of the ground. He says it is for order. I have dug behind him in four places. It is like reading a book from which the pictures have been cut.

- *He has the plate, then.* -> to 3

**3. Ibrahim al-Falaki:** He has it, and he does not know what it is, or the price would be longer. He will not speak to you, however. He speaks only to people who have found something themselves. He is vain on that point. It is his best quality.

- *What should I find?* -> to 4

**4. Ibrahim al-Falaki:** Something that is alive. He cannot buy that, so it annoys him, and he respects it. There is a hartebeest on this coast that was here before the pyramids got their points, and it looks at one exactly as if it knew. Find it, have it properly authenticated, and show him the paper.

- *I'll find one.* -> ends the talk, the step is done

**Last words:** Observe it from the side. From the front they have only one opinion.

### Step 3: discover North Africa Hartebeest, then Cornelius Voss (Dealer in Antiquities)

**Journal:** The dealer Cornelius Voss dug up the second plate before me. He only speaks to people who have made a find of their own. If I discover a North Africa Hartebeest off Alexandria and have it authenticated, he will receive me. I can send my sailors ashore from the ship.

**1. Cornelius Voss:** Do come in, and pardon the crates. A hartebeest, with a certificate! And you did not shoot it. I am impressed, and I don't say so for nothing. I never do anything for nothing.

- *You have something from the well with the jackal.* -> to 2

**2. Cornelius Voss:** Number two hundred and eleven. A brass disc, engraved, purpose unknown. I liked it because it was so clearly of use to somebody. One sees that in a thing. It's lonely.

- *It belongs to the Society.* -> to 3

**3. Cornelius Voss:** It belonged to a hole in the sand, my friend, for twenty years, and nobody visited it. I visited it. But let's not quarrel, I am a man of trade. I'll part with it, for something that I want more.

- *What do you want?* -> to 4

**4. Cornelius Voss:** That I shall tell you when you're wearing a better coat. No, I mean it kindly. Beatriz Arroyo will make a Surveyor of you for this, and then you may go into the caves I am thinking of. As you are, you'd only get wet.

- *I'll be back.* -> ends the talk, the step is done

**Last words:** Mind the third crate. It's a bishop. Only the upper half, but he's sensitive.

## 6. A Fair Price

*Needs:* Voyage 50, a weapon skill of 25, rank Surveyor. *Pays:* 80 standing, 60,000 silver, rank 5: **Pathfinder** and its outfit.

### The offer: Cornelius Voss (Dealer in Antiquities)

**1. Cornelius Voss:** There you are, and in the good coat. Now I can be frank. In the Sicily Caves, right at the back, somebody once buried a cup. Clay. Two handles, one of them mended. It's worth about as much as my hat.

- *Then why do you want it?* -> to 2

**2. Cornelius Voss:** Because I left it there. I was nineteen. I found it, I held it, and I put it back, because it was somebody's. I have never done that again. I'd like to see what sort of a boy he was.

- *And for that I get the plate?* -> to 3

**3. Cornelius Voss:** A plate for a cup. Write it down, if you like, I would. I've had scholars here who offered me gold and a speech. You may keep the speech.

- *I'll fetch your cup.* -> takes the quest
- *I'll think about it.* -> leaves

**When the skill is still too low:** Not yet, I'm afraid. The frogs in there are as big as a dog, and they've no manners. I'd lose a customer and get no cup.

**Asked again before it is done:** The Sicily Caves, at the back. Two handles, one mended. If it's broken, it was broken before. I'd believe you.

### Step 1: dig up Mended Clay Cup

**Journal:** Voss will give me the second plate for a mended clay cup that he found as a young man in the Sicily Caves, and put back. He says it is worthless.

### Step 2: deliver Mended Clay Cup, then Cornelius Voss (Dealer in Antiquities)

**Journal:** The cup was where Voss left it, under a flat stone, wrapped in a handkerchief with his initials. I am bringing it to him in Alexandria.

**1. Cornelius Voss:** In the handkerchief. I'd forgotten the handkerchief. My mother embroidered that. She thought I was going to be a lawyer.

- *Here is your cup.* -> to 2

**2. Cornelius Voss:** It's smaller. It's mended with pine resin, do you see? Somebody dropped it, three thousand years ago, and was sorry. I've sold four hundred pieces since, and I can't tell you of one of them whether anybody was sorry.

- *You could stop.* -> to 3
- *And the plate?* -> to 4

**3. Cornelius Voss:** Oh, no. I have eleven people to feed, and a bishop. But it's friendly of you to think that I could.

- *And the plate?* -> to 4

**4. Cornelius Voss:** Here. Number two hundred and eleven. I've cut the tag off, that's a courtesy, I don't usually. And something you didn't pay for: since you asked for it, two other gentlemen have asked as well. Where there are three buyers there are more discs. So I shall be looking for them, too.

- *Then we'll meet again.* -> to 5

**5. Cornelius Voss:** I'd be sorry if we didn't. You haggle badly, you know. You simply told me what you wanted. I kept waiting for the trick.

- *There wasn't one.* -> ends the talk, the step is done

**Last words:** Read it backwards, I assume? I tried that. It says the Congo. But I can't stand the heat.

## 7. The Congo Camp

*Needs:* Voyage 52, rank Pathfinder. *Pays:* 80 standing, 60,000 silver.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** Two plates! Sit, sit. This one's the Congo, backwards, and I needn't even look it up. She has a way of running her numbers together. Everything's always in a hurry to grow there.

- *Is there somebody of ours there?* -> to 2

**2. Beatriz Arroyo:** Inês Cardoso. My best expedition captain. She writes every month, four lines, all of them about boots. This month it was three lines, and nothing about boots. I don't like it.

- *What did she write?* -> to 3
- *I'll go to her.* -> takes the quest
- *Not now.* -> leaves

**3. Beatriz Arroyo:** "Guides gone. Reason unknown. Staying." When Inês writes that she doesn't know a reason, then she knows that it's her.

- *I'll go to her.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** The Congo Jungle, close to the edge. Don't go far in. She's all teeth, that country, but she's never been rude to anybody who knocked.

### Step 1: talk, then Inês Cardoso (Expedition Captain)

**Journal:** The second plate points to the Congo. Inês Cardoso of the Society has a camp there, and has written that all her guides have left. Arroyo wants to know why.

**1. Inês Cardoso:** From Lisbon? Boots dry? Good. Don't sit there, ants.

- *Your guides have left.* -> to 2

**2. Inês Cardoso:** Nine days ago. Overnight. Pay was right, food was right. I counted everything. No theft, no quarrel. I've been over it and over it. I don't make mistakes with people. I make lists.

- *What happened on the day before?* -> to 3

**3. Inês Cardoso:** Nothing. Found the third plate. Brass, on a post in an old hut, half a day in, with a roof of its own. Took it down, cleaned it, entered it. Good day. I gave out a double ration.

- *They left the night you took the plate.* -> to 4

**4. Inês Cardoso:** I'd noticed. I'd put it on the list, at the bottom. There's one of them who still comes to the river in the mornings, in Luanda. Nsimba. He used to walk in front of me. He won't talk to me.

- *Did you ask him?* -> to 5

**5. Inês Cardoso:** I asked him if he'd been paid too little. Go and find out if there's a better question.

- *I'll speak to him.* -> ends the talk, the step is done

**Last words:** Take the boots off the pole before you go. No. Leave them. He'll need them if he comes back.

### Step 2: talk, then Nsimba (Guide)

**Journal:** The guides went away on the night after Cardoso had taken the third plate from its post. One of them, Nsimba, can be found at Luanda, by the water. She asked him about money. I should find a better question.

**1. Nsimba:** You are from the woman with the lists.

- *I'm from her house. I've come with a question.* -> to 2

**2. Nsimba:** She asked me whether it was too little.

- *Whose plate was it?* -> to 3

**3. Nsimba:** Sit down. That is a longer question.

- *(Sit down.)* -> to 4

**4. Nsimba:** My grandmother lived by that hut. One night people came out of the forest, many, with children, and a man with a beard who counted them all the time. They were thin. They had marks here, on the wrists. My grandmother did not ask. She cooked.

- *Where did they come from?* -> to 5

**5. Nsimba:** From the coast. From the house at Goree, where people are sold. They stayed one moon. When they went on, the man with the beard hung the brass on the post. He said: if one of us is lost and comes this way, he will see it, and know that he is not lost.

- *And you've looked after it ever since.* -> to 6

**6. Nsimba:** We put a roof over it when the rains came. We oiled it. My brother's girl learned to count on it. And the woman took it down, and said that it was a good day.

- *I'll tell her. She'll listen.* -> to 7

**7. Nsimba:** She will put it on a list.

- *Then I'll see that it's at the top.* -> ends the talk, the step is done

**Last words:** She walks well, that one. She never once asked me to carry what she could carry. That is why I was surprised.

### Step 3: talk, then Inês Cardoso (Expedition Captain)

**Journal:** The third plate hung there as a sign for people who had fled from the slave house at Goree. Nsimba's village has cared for it for twenty-four years. Inês Cardoso took it down without asking. I have to tell her.

**1. Inês Cardoso:** Was it the pay?

- *No. It was the plate.* -> to 2

**2. Inês Cardoso:** Say it.

- *It was a sign, for people who'd fled from Goree and lost their way. The village looked after it.* -> to 3

**3. Inês Cardoso:** There was a roof over it. A new one. I wrote it down. "Roof, palm, recent." I had it in my own hand and didn't read it.

- *You couldn't know.* -> to 4
- *What will you do?* -> to 5

**4. Inês Cardoso:** I could have asked who mended the roof. One question. I'd have asked it about a boot.

- *What will you do?* -> to 5

**5. Inês Cardoso:** I've made a rubbing of it, paper and charcoal. That's all we need for the numbers. The plate goes back on the post. I'll carry it myself, and I'll say it to them standing up.

- *And if they don't come back?* -> to 6

**6. Inês Cardoso:** Then they don't. Go on without them, there's the valley. It's on the rubbing: the numbers go up the river and then stop at a place that isn't on any chart. I'd wait here. I'd like to be here if somebody comes.

- *I'll go up to the valley.* -> ends the talk, the step is done

**Last words:** How do you say it, in his language? "I didn't ask." No. Don't tell me. I'll ask him.

## 8. The Green Valley

*Needs:* Voyage 60, a weapon skill of 30, rank Pathfinder. *Pays:* 100 standing, 80,000 silver, rank 6: **Chartmaker** and its outfit.

### The offer: Inês Cardoso (Expedition Captain)

**1. Inês Cardoso:** They came back. Four of them. Not Nsimba. He sent word that he'd think about it until the moon's full.

- *And the plate?* -> to 2
- *I'm ready for the valley.* -> to 3

**2. Inês Cardoso:** On its post. The girl counted it, to see if I'd left all the numbers on.

- *I'm ready for the valley.* -> to 3

**3. Inês Cardoso:** Then listen. Up the river, two days. There's no chart. So you are the chart. Walk it to the far end. Pace it. Lizards as long as a boat, they like the shade. Rope, water, chalk. What's missing?

- *A question.* -> to 4
- *I'll go.* -> takes the quest
- *Not yet.* -> leaves

**4. Inês Cardoso:** Yes. Good. If you meet anybody, that first.

- *I'll go.* -> takes the quest
- *Not yet.* -> leaves

**When the skill is still too low:** No. You'd get in and I'd have to come and get you out, and I've only got four guides. Get stronger, then come.

**Asked again before it is done:** Up the river to the end of the valley. I've got a clean sheet lying here. I don't like clean sheets.

### Step 1: go to the valley above the Congo

**Journal:** The third plate points up the river to a valley that is on no chart. I am to walk it to the far end for the Society, and measure it. There are giant lizards there.

### Step 2: talk, then Beatriz Arroyo (President of the Astrolabe Society)

**Journal:** At the far end of the valley there were sixty-seven sleeping places, laid out in rows, long overgrown, and the small ones lay on the inside. On the rock somebody had made a mark for every person. Beatriz Arroyo should hear this from me, not in a letter.

**1. Beatriz Arroyo:** You've got her on your boots still, that red earth. What's she like?

- *Green, and very quiet. Somebody had lived there.* -> to 2

**2. Beatriz Arroyo:** Tell me slowly. I want to walk behind you.

- *Sixty-seven sleeping places, in rows. The small ones on the inside.* -> to 3

**3. Beatriz Arroyo:** On the inside. So that whatever came in the night would come to the big ones first.

- *And marks on the rock. Fifty-eight, and nine apart from them.* -> to 4

**4. Beatriz Arroyo:** Nine. That's his crew. All of them, then. They were all still with him. I've thought for years that they must have left him.

- *He was taking them somewhere. People who'd fled from Goree.* -> to 5

**5. Beatriz Arroyo:** Flour for sixty. Small blankets. Dear God. And I sat here and was offended. I thought he'd gone off to be famous without me.

- *Why didn't he write to you?* -> to 6

**6. Beatriz Arroyo:** I don't know. There's a line missing, and I shan't draw it in just because it would look nice. The jailer at Goree collects things, they say. He has a round piece of brass on his wall. I'd have liked it to be somewhere else.

- *I'll go there.* -> to 7

**7. Beatriz Arroyo:** Not today. Today I'm going to make you a Chartmaker. You put that valley on the paper, exactly, and then we lock the paper away. That's part of the trade, too: knowing which of your maps to show.

- *I understand.* -> ends the talk, the step is done

**Last words:** Fifty-eight. I'd like to know what they were called.

## 9. Below Goree

*Needs:* Voyage 72, a weapon skill of 36, rank Chartmaker. *Pays:* 80 standing, 120,000 silver, rank 7: **Antiquary** and its outfit.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** I've made friends with a good many hard places. There are glaciers that I'd invite to dinner. But I was in Goree once, for an hour, and I've never put my own name on that chart.

- *The jailer has the fourth plate.* -> to 2

**2. Beatriz Arroyo:** Above his table. He shows it to visitors. He says that a madman gave it to him. You'll go down, past people who earn their bread with it. I won't tell you how to feel about that.

- *I'll bring you the plate.* -> takes the quest
- *I need more time.* -> leaves

**When the skill is still too low:** Not yet. I've lost one good person to that island, or thought so. I'm not in a hurry to try it again.

**Asked again before it is done:** Goree, below. You needn't be polite there.

### Step 1: defeat Jailer

**Journal:** The fourth plate hangs above the jailer's table in the dungeon of Goree, where people were held to be sold. Beatriz Arroyo has asked me to fetch it. She was there once, for an hour.

### Step 2: deliver Fourth Brass Plate, then Beatriz Arroyo (President of the Astrolabe Society)

**Journal:** I have the fourth plate. On the wall around the nail where it hung, the jailer had kept count: people in, silver out. One line has no silver beside it, only a hole where he had thrown his knife.

**1. Beatriz Arroyo:** Put it down there. Not by the others. I want to wash it first.

- *He kept count on the wall.* -> to 2

**2. Beatriz Arroyo:** Of course he did. That kind always keeps very good books.

- *One line had no silver beside it. Fifty-eight.* -> to 3

**3. Beatriz Arroyo:** Say that again.

- *Fifty-eight people, and no silver.* -> to 4

**4. Beatriz Arroyo:** Then they didn't escape in the night. Somebody took fifty-eight people out through his front door. And left him a plate for it. How did you do it, Tomé? What did you tell him?

- *Perhaps it's written down somewhere.* -> to 5

**5. Beatriz Arroyo:** He wrote everything down. He'd have written his own shipwreck, with the depth. If he was ever a guest in that house, then there's something of his in it. But first the oath, since we're both standing.

- *What oath?* -> to 6

**6. Beatriz Arroyo:** It's short. "I will write what is there, and I will know when not to." With that you're ours, and no other house's. Antiquary. It means that old things may trust you.

- *I'll write what is there. And I'll know when not to.* -> ends the talk, the step is done

**Last words:** He's the one who added the second half. I used to say it was sentimental.

## 10. What Salgado Wrote

*Needs:* Voyage 74, rank Antiquary. *Pays:* 80 standing, 120,000 silver.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** I've had the harbour rolls from Goree copied. It cost me a case of port, and I'd do it again. "T. Salgado, Portuguese, debts. Four months." He was a prisoner there.

- *For debts?* -> to 2

**2. Beatriz Arroyo:** He'd never owed a penny in his life. He let himself be locked up. You see a thing better from the inside. Oh, that's him. That is so very much him.

- *And his logbook?* -> to 3

**3. Beatriz Arroyo:** They'll have taken it from him at the door. The wardens keep such things, they sell them to sailors as pipe paper. Bring me what's left. No, bring it to Ibrahim first. I'd read it with my heart, and it needs somebody who can add up.

- *I'll find it.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** The wardens at Goree, and then Alexandria. I am being very sensible about this, as you can see.

### Step 1: bring Salgado's Logbook, then Ibrahim al-Falaki (Astronomer)

**Journal:** Salgado let himself be locked up in Goree for four months. The wardens will have taken his logbook from him. I am to find it and take it to al-Falaki, because Arroyo does not trust herself with it.

**1. Ibrahim al-Falaki:** Please put it on the clean cloth. Yes. Half the pages have gone for pipes. That is a pity, and it is also a mercy: people always smoke the blank ones first.

- *Can you read it?* -> to 2

**2. Ibrahim al-Falaki:** He writes in a hurry, and he adds up slowly. Here he counts the steps of the watch. Here he counts the doors. Here he has drawn a small bird, for somebody called Awa, aged six. Beside it is the price that was asked for her.

- *And the plates?* -> to 3

**3. Ibrahim al-Falaki:** Here. I shall read it as it stands. "Cut the plates false, eleven degrees each. Told the jailer they show where silver lies. He gives me the people for one plate, and keeps it on his wall, waiting for the rest. He'll look for the rest of his life."

- *He bought them free with a lie.* -> to 4

**4. Ibrahim al-Falaki:** With five. He never had any silver. He had a very good hand, and a man who wanted to believe. I have taught all my life that a false number is a sin. I shall have to say it differently in future.

- *He wasn't mapping a place. He was hiding one.* -> to 5

**5. Ibrahim al-Falaki:** From the jailer, and from anybody who might follow the plates afterwards. From you and me, too. But look, on the last page: "B. will see that it's wrong. She always sees it. She'll be so cross that she'll come."

- *She'll want to see that page.* -> to 6

**6. Ibrahim al-Falaki:** Then you should go to her now, and quickly. I have waited all my life to be the person who brings good news, and I find that I should only correct the grammar.

- *Thank you, Ibrahim.* -> ends the talk, the step is done

**Last words:** Awa. She will be thirty now. I have worked it out twice.

### Step 2: deliver Salgado's Logbook, then Beatriz Arroyo (President of the Astrolabe Society)

**Journal:** Salgado cut the plates wrong on purpose. He bought fifty-eight people free from the jailer with them, and hid the place they went to. On the last page he wrote about Beatriz Arroyo.

**1. Beatriz Arroyo:** Has Ibrahim added it up?

- *He has. Salgado cut them false on purpose. The jailer sold him the people for them.* -> to 2

**2. Beatriz Arroyo:** For a lie in brass. And I sat here and called it bad workmanship.

- *There's a last page. It's about you.* -> to 3

**3. Beatriz Arroyo:** Read it. I've got something in my eye.

- *"B. will see that it's wrong. She always sees it. She'll be so cross that she'll come."* -> to 4

**4. Beatriz Arroyo:** I was cross. He was quite right about that. I was cross for twenty-four years, and I never came. I had the frame here. I had it on the wall. I dusted it.

- *You didn't have the plates.* -> to 5

**5. Beatriz Arroyo:** I didn't look for them. I said that he had lost them. That's a different thing, and you know it, and it's good of you not to say so.

- *There's a fifth plate.* -> to 6

**6. Beatriz Arroyo:** Yes. "The fifth I've left where they measured the year, below the walled shore." I know that shore. She's proud, and she doesn't care for visitors. And I should think that Cornelius Voss knows her as well by now.

- *Then I'd better hurry.* -> ends the talk, the step is done

**Last words:** Leave me the page tonight. Only the page. I'd like to be cross with somebody properly.

## 11. The Walled Shore

*Needs:* Voyage 82, a weapon skill of 41, rank Antiquary. *Pays:* 80 standing, 160,000 silver, rank 8: **Expedition Leader** and its outfit.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** South of Luanda there's a fortress that nobody remembers building. The sea comes to the wall and turns round again. People measured the year there, long before there was a wall.

- *And Voss?* -> to 2

**2. Beatriz Arroyo:** He has forty men there with shovels. Not his usual ones. They've been hired in a hurry, and paid in advance, so they'll defend the place against anybody who asks a question.

- *And him? Would he fight?* -> to 3
- *I'll get past them.* -> takes the quest
- *Not yet.* -> leaves

**3. Beatriz Arroyo:** Cornelius? He'd sell you the sword and tell you where to get it sharpened. No. But he's not the one holding the shovels. Be careful of the ones who've been paid for a week and know that it's Friday.

- *I'll get past them.* -> takes the quest
- *Not yet.* -> leaves

**When the skill is still too low:** She'd shut the gate in your face, that shore. She did it to me. Get a few more sea miles into your bones.

**Asked again before it is done:** South of Luanda. A boatman there knows her. Let him talk, he doesn't often get the chance.

### Step 1: defeat 8 x Treasure Digger

**Journal:** The fifth plate lies under an abandoned fortress on the Walled Shore, south of Luanda, "where they measured the year". Voss is digging there already, with hired men who don't want to be asked questions.

### Step 2: dig, then Paiva (Keeper of the Lamps)

**Journal:** The diggers have made holes all over the court, but always beside the wall. In the arcade there is a paving stone that is cleaner than the rest. If I dig there I should find the door. Paiva in Lisbon keeps the expedition book, and has to enter it.

**1. Paiva:** You've found a door! I mean, good day. I've sharpened three pens. Which way does it open?

- *Inwards. There's a passage behind it, and stars.* -> to 2

**2. Paiva:** Stars? Underground? No, wait, I'll write it first and be astonished after. "Passage. Stars."

- *It's a shaft, open to the sky, with water at the bottom. They stand in the water.* -> to 3

**3. Paiva:** Oh. So they'd come down and look at the sky by looking down. I'd have liked that. I get dizzy, you see, when I look up.

- *Somebody was knocking behind the wall.* -> to 4

**4. Paiva:** Knocking? In there? Politely, or more urgently?

- *Three times, then a pause. Then three times again.* -> to 5

**5. Paiva:** That's somebody who's counting his air. I'll put down the door and the date, and the President has already signed: you lead your own expeditions from today. So nobody needs to be asked, do they? You could simply go back.

- *I'm going back.* -> ends the talk, the step is done

**Last words:** Take my flask. It's only cold tea. If it's who I think it is, he'll ask what it costs. Tell him nothing.

## 12. Voss Below

*Needs:* rank Expedition Leader. *Pays:* 160 standing, 320,000 silver.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** Paiva has told me. He came up the stairs two at a time, and he never does that. It's Cornelius, isn't it?

- *He broke in through the wall, and it came down behind him.* -> to 2

**2. Beatriz Arroyo:** He was always one for the side door. What will you do?

- *What would you do?* -> to 3
- *I'll hear what he has to say.* -> takes the quest
- *Give me a moment.* -> leaves

**3. Beatriz Arroyo:** I'm the wrong one to ask. I let somebody sit in the dark for twenty-four years, because I was in the right.

- *I'll hear what he has to say.* -> takes the quest
- *Give me a moment.* -> leaves

**Asked again before it is done:** The Star Well, behind the fall of stones. He's vain, he's sly, and he'll be thirsty.

### Step 1: talk, then Cornelius Voss (Dealer in Antiquities)

**Journal:** Cornelius Voss dug his way into the Star Well from the side, and the wall has come down behind him. He is sitting in the dark behind the stones, knocking. He should be able to hear me through the gap.

**1. Cornelius Voss:** Is somebody there? Splendid. I had just begun to talk to the bishop, and he isn't even here.

- *It's me, Voss.* -> to 2

**2. Cornelius Voss:** The one who haggles badly! I couldn't have wished for better. I've got a candle's length of air, a broken foot, and a very fine map case. Shall we come to terms?

- *What do you offer?* -> to 3

**3. Cornelius Voss:** My maps. Every place I've ever dug, thirty years, with depths. I can push them through the gap, it's just wide enough. With those your Society would never need to guess again. And then you'd go and fetch somebody. Eventually.

- *And if I clear the stones first?* -> to 4

**4. Cornelius Voss:** Then your hands will be ruined, and I'll have no reason left to give you anything. I'm telling you that honestly. It's bad business. I'd advise you against it, if I were your friend.

- *Aren't you?* -> to 5

**5. Cornelius Voss:** I don't know. I've never had the piece in my hands. What's it to be? The candle has started to have opinions.

- *I'll decide now.* -> ends the talk, the step is done

**Last words:** Take your time. No. Do please not take your time.

### Step 2: talk, then Cornelius Voss (Dealer in Antiquities)

**Journal:** I am clearing the stones away from Voss. He has told me himself that it is bad business.

**1. Cornelius Voss:** Ah. Air. It's got a taste, did you know that? Give me your arm. No, the other one, this one's got the map case.

- *Keep your maps.* -> to 2

**2. Cornelius Voss:** Don't. Don't do that, I've got no column for it. I lay in there and worked out what I'd be worth to you. I came out at a loss every time.

- *You were knocking. That was enough.* -> to 3 (the game remembers this)

**3. Cornelius Voss:** Then I'll tell you something for nothing. It hurts, wait. The plate's below, behind the door with the star. Under the water, where one star doesn't tremble. I saw it by candle, through a crack, and I couldn't get to it. I should have liked to see your face.

- *You can see it. Come along.* -> to 4

**4. Cornelius Voss:** With this foot? No. Set me down there, by the water. I'll look at the stars. I've sold nine ceilings with stars on them. I never noticed that they move.

- *I'll send people for you.* -> ends the talk, the step is done

**Last words:** You've left your flask. What do I owe you? No, don't say it. I'll have to get used to that.

### Step 3: talk, then Paiva (Keeper of the Lamps)

**Journal:** Voss has pushed his maps through the gap: thirty years of digging. I promised to send help. Paiva in Lisbon can raise a crew fastest.

**1. Paiva:** Are those his? All those? Oh my. He's drawn little faces on the wells. Where is he?

- *Still behind the stones. Send people, today.* -> to 2

**2. Paiva:** Still there? I mean, yes. Of course. I'll send the tide crew, they're the fastest. How much air did he have?

- *A candle's length.* -> to 3 (the game remembers this)

**3. Paiva:** Then I shan't sharpen anything. They're going now. I'll run down and tell them they can leave their lunch.

- *Thank you, Paiva.* -> ends the talk, the step is done

**Last words:** They got to him. I've just heard, by pigeon. He was sitting quite still, and he'd put the candle out, to save it. He asked them who had paid.

## 13. The Fifth Plate

*Needs:* Voyage 92, a weapon skill of 46, rank Expedition Leader. *Pays:* 80 standing, 160,000 silver, rank 9: **Fellow of the Astrolabe** and its outfit.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** Voss is in the hospital at Luanda and is annoying the nurses. That's the news. And now it's just the plate, and you, and me being very calm.

*If the game remembers voss-freed, instead:* Voss has sent me a letter from the hospital at Luanda. It says "They dug me out for nothing. I'm looking into it." I think he's quite shaken. And now it's just the plate, and you, and me being very calm.

*If the game remembers voss-maps, instead:* Voss is in the hospital at Luanda. He hasn't written. He asked the doctor how long our people had needed. We have his maps, and they're magnificent, and I can't look at them for long. And now it's just the plate.

- *Behind the door with the star.* -> to 2

**2. Beatriz Arroyo:** I dreamt of it. There was water, and I couldn't see the bottom because the sky was in the way.

- *I look for the star that doesn't tremble.* -> takes the quest
- *I need to prepare.* -> leaves

**When the skill is still too low:** Wait a little. She's kept it for twenty-four years, she can keep it a while longer. I can't, but nobody's asking me.

**Asked again before it is done:** The one that doesn't tremble. Go on. I'm quite calm.

### Step 1: dig up Fifth Brass Plate

**Journal:** The fifth plate lies at the bottom of the Star Well, behind the star door, under a hand's depth of clear water. All the stars in it tremble, except for one.

### Step 2: deliver Fifth Brass Plate, then Beatriz Arroyo (President of the Astrolabe Society)

**Journal:** I have the fifth plate. In Lisbon the empty frame is waiting for it, and Arroyo is waiting beside the frame. The third plate stays on its post in the Congo: we have the rubbing.

**1. Beatriz Arroyo:** I've taken it down from the wall. Lay them in with me. You do the last one, my hands aren't good for anything today.

- *The first, from Genoa.* -> to 2

**2. Beatriz Arroyo:** The tide that wasn't there.

*If the game remembers tide-plain, instead:* The tide that wasn't there. You said so straight away, on your first day. "Nothing." I thought: he would have liked that one.

*If the game remembers tide-polite, instead:* The tide that wasn't there. You told me on your first day that it came up to your chest, and then you took it back. I liked the taking back. Most people can't do it.

- *Voss's, the jailer's, and the rubbing from the Congo.* -> to 3

**3. Beatriz Arroyo:** Two hundred and eleven. And the ugly one, I've washed it four times. And charcoal on paper, because the brass is where it belongs. It'll do. It'll do very well.

- *And the fifth.* -> to 4

**4. Beatriz Arroyo:** Listen to that. Five clicks. Now, each of them is wrong by eleven degrees, and each of them in another direction. If you let them all be wrong at the same time, they agree.

- *Where do they point?* -> to 5

**5. Beatriz Arroyo:** There. An old mountain with fire in it. The sailors call it the Cave of Flames, and nobody goes in, because there's something living in there. Who'd look behind that? Nobody. Not a jailer. Not Voss. Not I.

- *Come with me.* -> to 6

**6. Beatriz Arroyo:** I'm seventy-one. I've got a knee that knows the weather before Ibrahim does. He asked me once, and I said no, and I had such good reasons. You're a Fellow of this house. Go and look. And write down what is there, for me.

- *Every word.* -> ends the talk, the step is done

**Last words:** Even if it's nothing. Particularly if it's nothing.

## 14. The Last Latitude

*Needs:* Voyage 100, a weapon skill of 50, rank Fellow of the Astrolabe. *Pays:* 60 standing, 400,000 silver, rank 10: **President of the Society** and its outfit.

### The offer: Beatriz Arroyo (President of the Astrolabe Society)

**1. Beatriz Arroyo:** I've packed for you. A lamp and a rope. I know that you've got better ones. Take them anyway.

- *The ones from my first day?* -> to 2

**2. Beatriz Arroyo:** The same rope. I had it washed. Down through the fire, past the thing that lives there, and out on the other side. If there is another side. He'd not have taken children in there if there weren't.

- *I'll be back.* -> takes the quest
- *Not yet.* -> leaves

**When the skill is still too low:** It's the last one. I want you to come back from it, so I'm going to be strict. A little more, and then I'll say nothing further.

**Asked again before it is done:** Down, through, and out. I'm sitting by the window. I've got a book. I'm holding it, anyway.

### Step 1: defeat Guardian of the Flames

**Journal:** The five plates point to the Cave of Flames. Something lives there that nobody has got past, except for a man with fifty-eight people and eight sailors, twenty-four years ago.

### Step 2: go to the place behind the fire

**Journal:** The guardian is beaten. Behind it a passage leads upwards, and there is air in it that smells of grass.

### Step 3: deliver Letter to Beatriz, then Beatriz Arroyo (President of the Astrolabe Society)

**Journal:** Behind the fire there is a green valley under the open sky, with houses made of ship's timber, a school bench and a swing. Nobody has lived there for years, and nobody died there: the last page on Salgado's desk is a passenger list. Beside it lay a letter to Beatriz Arroyo.

**1. Beatriz Arroyo:** Don't say anything yet. Is it a grave?

- *No. It's a village.* -> to 2

**2. Beatriz Arroyo:** A village.

- *Houses made out of his ship. Gardens. A swing.* -> to 3

**3. Beatriz Arroyo:** He built a swing. He couldn't put up a shelf.

- *They lived there for eleven years, and then they sailed on. All of them. Here's the list.* -> to 4

**4. Beatriz Arroyo:** Awa. Here she is. "Awa, seventeen, teacher." Seventeen. And Tomé, he's put himself last, "T. Salgado, passenger". So the frame that came home, eleven years after, that wasn't wreckage. He'd sent it. That was him, saying that they'd left.

- *And there's a letter for you.* -> to 5

**5. Beatriz Arroyo:** Give it here. No. I'll read it aloud. I've been quiet about him for long enough. "Bia. You were right, it was madness, and you'd have hated the food. I didn't write, because a letter can be opened, and there were sixty people in it."

- *(Let her read on.)* -> to 6

**6. Beatriz Arroyo:** "I've cut you five bad plates. I'm sorry about the workmanship. Don't come after us. But if you should ever send somebody, send one who looks at what is there. And tell them that the tenth place was always kept free. We used it for the coats."

- *The tenth place.* -> to 7

**7. Beatriz Arroyo:** For the coats. Oh, that dreadful man. Give me a moment. No, stay. It's not that kind of moment.

- *What do we do with the place? Do we put it on the chart?* -> to 8

**8. Beatriz Arroyo:** That's not for me to say any more. It's your chart. There's the chair, it's hard on the left side, and there's Iceland on the floor. I'm giving it to you with both hands. You say what we draw.

- *We draw it. They got away, and people should know that it can be done.* -> to 9 (the game remembers this)
- *We leave the paper white. The next ones may need it.* -> to 10 (the game remembers this)

**9. Beatriz Arroyo:** Then draw it nicely. With the swing. And write beside it: "Lived here, eleven years, sixty-seven people. All well." Let the jailers read that.

- *All well.* -> to 11

**10. Beatriz Arroyo:** White. Yes. Do you know, I've never drawn a white patch on purpose. I've always been ashamed of them. From now on I shall look at every one, and wonder who's in it.

- *And say nothing.* -> to 11

**11. Beatriz Arroyo:** Now off with me. There's a ship on Thursday, she's going west, and the list says where. I'm seventy-one, and I've got a knee, and I'm going to go and tell a man that his plates are dreadful.

- *Good wind, Beatriz.* -> ends the talk, the step is done

**Last words:** Watch where you stand, President. That's Iceland.

## 15. The Mapmaker's Lie (side story)

*Needs:* rank Sounder. *Pays:* 160 standing, 32,000 silver.

### The offer: Paiva (Keeper of the Lamps)

**1. Paiva:** Can you keep a secret from the President? It's only a small one. It's twelve miles long.

- *What is it?* -> to 2
- *No.* -> leaves

**2. Paiva:** This is our best chart. We sell copies, it pays for the lamps. See the island there, off the Moroccan side? Santa Quitéria. Good water, it says. Two captains have written to ask where it is.

- *Where is it?* -> to 3

**3. Paiva:** Well, that's just it. They were standing on top of it at the time. In forty fathoms.

- *It isn't there.* -> to 4

**4. Paiva:** I'd like somebody to go and not find it. Properly, I mean. With their own eyes. Then we'll know it's the chart, and not the captains.

- *I'll go and not find it.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** West, out on the open sea. If you do see an island, don't land. I'd feel so foolish.

### Step 1: go to the High Seas

**Journal:** Paiva, who keeps the lamps and the charts in Lisbon, thinks that one island on the Society's best chart does not exist. Somebody has to sail out to the High Seas and not find it.

### Step 2: talk, then Duarte Lobato (Retired Mapmaker)

**Journal:** There is no Santa Quitéria. There is a great deal of water where it should be. The chart is signed by Duarte Lobato, who has retired to Las Palmas.

**1. Duarte Lobato:** You have the chart under your arm. And you have that look. Sit down. Which one was it?

- *Santa Quitéria.* -> to 3
- *Is there more than one?* -> to 2

**2. Duarte Lobato:** No, no. One in forty years. But when a young person comes up my hill with a chart, I like to give them the chance to surprise me.

- *It's Santa Quitéria.* -> to 3

**3. Duarte Lobato:** My wife's name was Quitéria. She was the saint, I assure you.

- *You invented an island.* -> to 4

**4. Duarte Lobato:** I saw it. I saw something. Long and grey, with birds on it, at first light, on the way home. I wrote it down, and I gave it her name before I had even told the captain.

- *And then?* -> to 5

**5. Duarte Lobato:** Then it wasn't there the next day. But I had already sent her the drawing. You can tell the Society that a coast is wrong. Have you ever had to take back an island?

- *What did you see that morning?* -> to 6

**6. Duarte Lobato:** I have thought about that for thirty years. It was grey, it had birds, and it was gone. You are young, you sail. You tell me.

- *I'll find out.* -> ends the talk, the step is done

**Last words:** Don't bring me good news if it isn't true. I've had that. I made it myself.

### Step 3: discover Blue whale, then Duarte Lobato (Retired Mapmaker)

**Journal:** Something long and grey, with birds on it, that was gone the next day. I think I know what Duarte saw. If I can find a Blue whale at sea and have it authenticated, I can show him his island. The whales pass just north of Madeira. For one of them I need a level 2 ship with Maneuverability 11 and a telescope.

**1. Duarte Lobato:** You have found something. Is it large?

- *It's a whale, Duarte.* -> to 2

**2. Duarte Lobato:** A whale.

- *Birds rest on them when they sleep.* -> to 3

**3. Duarte Lobato:** With birds on her. In the first light. Oh, that is much better than an island. An island just lies there. She was alive, and we passed so close that I could have touched her.

- *You didn't lie, then.* -> to 4

**4. Duarte Lobato:** I did. Not that morning. The next one, when I knew and let it stand. Be exact about it, young friend. It's the only thing we are for.

- *What shall I do with the chart?* -> to 5

**5. Duarte Lobato:** Take this one. I have drawn it again, tonight, with these hands. There is water where there is water. And there is something else, but it's small, and it swims.

- *I'll take it to Lisbon.* -> ends the talk, the step is done

**Last words:** Tell Beatriz it was me. She has known for years, I think. She used to ask after Quitéria in a certain way.

### Step 4: deliver Duarte's New Chart, then Beatriz Arroyo (President of the Astrolabe Society)

**Journal:** Duarte Lobato has drawn the chart again, without his island. I am taking it to Beatriz Arroyo, and I am to tell her it was him.

**1. Beatriz Arroyo:** Paiva has been walking on tiptoe for a week, so I know it's about the chart. Is it the island?

- *It was a whale.* -> to 4
- *You knew?* -> to 2

**2. Beatriz Arroyo:** Of course I knew. I sailed over her in my second year. I had a very good look at nothing.

- *Why did you say nothing?* -> to 3

**3. Beatriz Arroyo:** Because he was dying of shame already, and nobody can live on Santa Quitéria, so nobody could be hurt. I was wrong. Two captains steered for that water. I put it off, and that is also a way of lying.

- *Duarte has drawn it again.* -> to 5

**4. Beatriz Arroyo:** A whale! Oh, that's lovely. That's Duarte all over. He'd see a miracle and write down the harbour dues.

- *You knew it wasn't there?* -> to 2
- *He has drawn it again.* -> to 5

**5. Beatriz Arroyo:** Let me see. Water. Good, plain water. And what's this, down here, with the smile? He's put her in. He has put her in where she was.

- *Shall I have it taken out?* -> to 6

**6. Beatriz Arroyo:** Don't you dare. It says "seen here, once". Every word of that is true.

- *Then it's the best chart we have.* -> ends the talk, the step is done

**Last words:** Hang it by the door. And tell Paiva he may put his heels down.

## 16. Bones of Tripoli (side story)

*Needs:* rank Pathfinder. *Pays:* 160 standing, 160,000 silver.

### The offer: Paiva (Keeper of the Lamps)

**1. Paiva:** It's a small thing, and it isn't really ours. A letter from Tripoli, from the man who keeps the tavern. He says there's a cave down by the water, with a boat in it, and the crew is still there.

- *Still there?* -> to 2

**2. Paiva:** That's what he writes. "They never left." I've read it by daylight and by lamplight, and I didn't care for it either time. The President says that somebody should go who doesn't mind.

- *I don't mind.* -> takes the quest
- *I do mind.* -> leaves

**Asked again before it is done:** Tahir's tavern in Tripoli. If it turns out to be something nice, would you write to me? I'd sleep better.

### Step 1: talk, then Tahir (Tavern Keeper)

**Journal:** The tavern keeper of Tripoli has written to the Society about a cave with a boat in it, whose crew "never left". Paiva would like it to turn out to be something nice.

**1. Tahir:** Lower your voice a little, please. He sits over there by the door, every evening. No, don't look.

- *Who is he?* -> to 2

**2. Tahir:** Idris. He mends nets. Forty years ago he was the captain of a coral boat, with seven men. A storm put them into the cave, and the sea closed the way out behind them. He was the strongest swimmer. He swam for help.

- *And did he find it?* -> to 3

**3. Tahir:** He was four days in the water and on the rocks, and then he had a fever. When he could speak again it was three weeks. Nobody went in. Who would go in, after three weeks? He goes down there every morning, as far as the mouth. He has never gone in, and he has never gone away.

- *And why do you write now?* -> to 4

**4. Tahir:** Because there are lights in there at night. Somebody is digging. In my opinion the dead can wait, but nobody should be selling their boots.

- *I'll look into it.* -> ends the talk, the step is done

**Last words:** He drinks one glass, and pays for eight. I've never said anything about it.

### Step 2: defeat 5 x Grave Robber

**Journal:** Idris swam for help forty years ago and came too late for his seven men. Now somebody is digging in the cave of Tripoli at night. I am going to put an end to that.

### Step 3: dig up Tin from the Coral Boat

**Journal:** Beside the boat there are six graves, neatly laid with white stones, and one man who had nobody left to do it for him. One spot by the bow is marked with an oar. The crew must have buried something there on purpose.

### Step 4: deliver Tin from the Coral Boat, then Idris (Net-mender)

**Journal:** Under the oar lay a tin with a page from the boat's book. The seven men wrote it together, for their captain. Idris should have it.

**1. Idris:** If you want a net, that one's done.

- *I've been in the cave.* -> to 2

**2. Idris:** Then you've been further than me.

- *They left something for you. A page.* -> to 3

**3. Idris:** I can't read. Karim could read. He did it for all of us. Is it Karim's hand? Straight up and down?

- *Straight up and down. Shall I read it to you?* -> to 4

**4. Idris:** Wait. Let me put the needle away. Now.

- *"To Idris. We saw you get past the rocks. We cheered. You can't have heard it."* -> to 5

**5. Idris:** They saw me?

- *"So we know that you got through, and that's the best thing about these days. We've given you the place by the bow. Take your time."* -> to 6

**6. Idris:** Take your time. That's Sami. That's Sami, that is. He said it every single morning, when I was the last one to the boat. Forty years.

- *They weren't waiting for help. They were glad for you.* -> to 7

**7. Idris:** Read me the first bit again. About the cheering.

- *"We saw you get past the rocks. We cheered."* -> to 8

**8. Idris:** Good. I'm going to go in tomorrow, I think. Early, when the sun gets in as far as the boat. Somebody has to straighten the stones for Karim. You needn't come.

- *Good night, captain.* -> ends the talk, the step is done

**Last words:** Captain. Well. Yes. Good night.

## 17. The Rival Museum (side story)

*Needs:* rank Antiquary. *Pays:* 160 standing, 320,000 silver.

### The offer: Inês Cardoso (Expedition Captain)

**1. Inês Cardoso:** Three things are missing. I've got the list. A drum, a door and a boat's figurehead. From Nsimba's village. Stolen nine years ago, sold by Voss.

- *To whom?* -> to 2

**2. Inês Cardoso:** Donna Olimpia Ruspi, Venice. She has a museum in her house. Forty rooms. Nsimba asked me whether we could write her a letter. I said that we could do better.

- *Such as?* -> to 3

**3. Inês Cardoso:** I don't know. That's what I need you for. I'd walk in with a crowbar. I've been told it's not a plan.

- *I'll talk to her.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** Venice. The house with the forty rooms. Nsimba's lent me a chair, by the way. I sit in front of his house now. We don't say much.

### Step 1: talk, then Donna Olimpia Ruspi (Collector of Venice)

**Journal:** Nsimba's village was robbed nine years ago of a drum, a door and a figurehead. Voss sold them to Donna Olimpia Ruspi in Venice, who has a museum in her house. Cardoso would go in with a crowbar. I am to try talking first.

**1. Donna Olimpia Ruspi:** You've come for room thirty-one! Everybody does. It's the drum. Isn't he magnificent? I come down at night sometimes and say good evening to him.

- *Do you know what he's for?* -> to 2

**2. Donna Olimpia Ruspi:** For? He's from the Congo, second half of the last century, private collection. It's on the card.

- *He's beaten when a child is born, so that the village knows. They haven't been able to for nine years.* -> to 3

**3. Donna Olimpia Ruspi:** Nobody told me that. Nine years? How do they do it now?

- *Somebody runs from house to house.* -> to 4

**4. Donna Olimpia Ruspi:** From house to house. And I've been saying good evening to him. Good heavens. He must have thought that I was simple. I'd like, no, wait. Mr. Voss told me that they'd been given. "Gladly given", he said.

- *They were stolen. All three.* -> to 5

**5. Donna Olimpia Ruspi:** Take the drum. Take him today, I couldn't look at him. The door I don't have any more: I lent it to a gentleman, for his garden, and he's buried it there under the new terrace because he thought it was unlucky. And the figurehead is just now at sea. I'd sold it. Oh dear.

- *Where's the garden?* -> to 6

**6. Donna Olimpia Ruspi:** In the hills behind Lisbon. I'll draw it for you. Forty rooms, you know. I'd better go through all of them with a pencil. Would you tell me, for each one, whom I should ask?

- *With pleasure.* -> ends the talk, the step is done

**Last words:** Take him by the sides, not by the skin. And say it to him in whatever it is that they speak. That he's going home.

### Step 2: dig up Carved Door

**Journal:** Donna Olimpia did not know that the things were stolen, and has given me the drum at once. The carved door lies buried under a gentleman's terrace in the hills behind Lisbon, because he thought it brought him bad luck.

### Step 3: board Bella Fortuna

**Journal:** The figurehead has been sold on, and is sailing with the Bella Fortuna. Her captain has been paid to hand it over to nobody. So I shall have to go aboard and take it. For that my ship needs a grappling hook from a shipyard, and I need the stunt Grappling (Sea Battle 2).

### Step 4: deliver Village Drum, Carved Door, Village Figurehead, then Nsimba (Guide)

**Journal:** The drum, the door and the figurehead are together again. Nsimba is waiting by the water at Luanda.

**1. Nsimba:** You have brought the drum on your own back. There are carts.

- *I was told to hold him by the sides.* -> to 2

**2. Nsimba:** That is right. Who told you?

- *The woman who had him. She said good evening to him every night.* -> to 3

**3. Nsimba:** Did she? Then he was not alone. I shall tell my aunt that, she was worried about it.

- *Is he still in tune?* -> to 4

**4. Nsimba:** Wait. Listen. No. He is out of tune, he has been kept too dry. It will take a year. That does not matter. He knows where he is.

- *And the door?* -> to 5

**5. Nsimba:** It was the door of my grandmother's house. The one where she let them in, with the children. It has been open for nine years, now, because there was none. We got used to it. I do not think that we shall shut it.

- *Inês is asking how you are.* -> to 6

**6. Nsimba:** She asks me that herself. Every morning. She has it on a list, I have seen it. It is at the top.

- *Then I needn't say anything.* -> ends the talk, the step is done

**Last words:** My brother's girl has a son, since Tuesday. You are early enough. Stay until tonight, then you will hear what he is for.

## What the people say when there is nothing to do

### Beatriz Arroyo, President of the Astrolabe Society

- *Not a member:* Mind Iceland. And don't whisper, nobody's asleep here, they're only reading. If you want work, say so. If you want to look, look. That's work, too.
- *Lamp Carrier:* Ah, the one who found nothing, and said so. Come in, come in.
- *Chainman:* Hold this end, would you? No, there's nothing to measure. I just like to see somebody hold the end.
- *Sounder:* Do you know what I do in the evenings now? I put little hats on my sevens. It's harder than it looks.
- *Surveyor:* Sit down where the chart isn't. There's a corner of Norway free.
- *after The Green Valley (2/2):* Fifty-eight and nine. I say it to myself when I go up the stairs. It comes out exactly, there are sixty-seven steps.
- *after What Salgado Wrote (2/2):* He wrote that I'd be cross. I've been trying to be something else, but it doesn't come easily after so long.
- *President of the Society:* She sails on Thursday. I've packed three times. President, would you have a look at this knee, and say something encouraging?

### Paiva, Keeper of the Lamps

- *Not a member:* Good day! Lamps on the left, charts on the right. Please don't mix them up, it only happened once. You'd have to speak to the President, if you want to join. She doesn't bite. She sighs a bit.
- *Lamp Carrier:* You've got hook number nine. It's a good one, it's near the window. I've oiled it.
- *Sounder:* Oh, it's you. I've trimmed your lamp. And another one, in case the first gets lonely.
- *after The Mapmaker's Lie (4/4):* The whale's hanging by the door now. People ask about her. I let them ask twice, it's so nice to tell.
- *President of the Society:* President! I mean, good day. I mean, both.
- *if the game remembers haven-open:* They've been coming with their charts since we drew the valley. With all kinds of places where people got away. I've had to order another cupboard.
- *if the game remembers haven-hidden:* Somebody asked me why there's a white patch by the old mountain. I said that we hadn't got round to it. I was quite good, I think.

### Ibrahim al-Falaki, Astronomer

- *Not a member:* Please stand to the left. You are on the fourteenth century.
- *Chainman:* Ah. The person with the plate. You may stand on the thirteenth, it is already finished.
- *after What Salgado Wrote (1/2):* I have written to Beatriz that I have been wrong for forty years about false numbers. She has answered: "At last." I do not know which of the two she means.

### Inês Cardoso, Expedition Captain

- *Not a member:* Boots off the sacks. What do you need?
- *after The Green Valley (2/2):* He nodded this morning. I've written it down. Then I crossed it out. Some things aren't for the list.

### Cornelius Voss, Dealer in Antiquities

- *Not a member:* Come in, come in! Everything you see has a price. I have one as well, but nobody has ever asked for it.
- *after A Fair Price (2/2):* There on the shelf, that's the cup. It's not for sale. I had a buyer here yesterday, and I heard myself say it. We were both startled.
- *if the game remembers voss-freed:* Ah, the bad businessman. Sit down. I've thought it over. I don't owe you anything, you said. It's keeping me awake.
- *if the game remembers voss-maps:* You've got my maps. It was a fair deal, I made it myself. Forgive me if I don't get up, I've got to keep the lamp in sight.

### Duarte Lobato, Retired Mapmaker

- *Not a member:* There's a bench, if you're out of breath. Everybody who comes up here is out of breath. I count on it, it gives me the first word.
- *after The Mapmaker's Lie (4/4):* I went down to the water this morning. There were birds, far out. I didn't write it down. I just waved.

### Nsimba, Guide

- *Not a member:* The river is low. Who wants to cross, waits.
- *after The Green Valley (2/2):* She sits in front of my house now. She doesn't say anything. It is much better.

### Idris, Net-mender

- *Not a member:* If you want a net, that one's done.
- *after Bones of Tripoli (4/4):* I straightened the stones. It took me all morning. Then I sat in the boat for a bit. She'd still float, you know.

### Donna Olimpia Ruspi, Collector of Venice

- *Not a member:* Room one is on your left, room forty is at the end, and there is lemonade in room twelve!
- *after The Rival Museum (4/4):* I've got nineteen rooms left. I've never slept so well. It echoes so beautifully.

### Cornelius Voss, Dealer in Antiquities

- *Not a member:* Hello? Is there somebody? I can hear breathing. It could be mine, of course.
