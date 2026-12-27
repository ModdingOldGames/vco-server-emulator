# Black Pennant Company: all quest texts

Made by `tools/company_quest_texts.py` from `data/game/company-quests.json` and `companies.json`: change the texts there.

How to read it: each numbered line is one page of the conversation window. The lines in italics are the player's answers,
with the page they lead to. A question that has been asked is not offered again. A quest that waits for something is in
the game's data and switched off until that is built.

## 1. Sign Here

*Needs:* Sea Battle 10. *Pays:* 30 standing, 3,000 silver, rank 1: **Powder Hand** and its outfit.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** If it's about the noise, that was the mortar, and it's paid for. If it's about work, shut the door.

- *I want to join the Black Pennant.* -> to 3
- *What do you do here?* -> to 2

**2. Ottavio Morosco:** We fight for money, and we write down for whom, against whom and until when. Then we do exactly that. You'd think it was common.

- *I want to join.* -> to 3

**3. Ottavio Morosco:** Everybody wants to join. They sit where you stand and tell me how brave they were. I have heard the sea battle of Corsica from forty people, and there were thirty in it.

- *I haven't told you anything.* -> to 4
- *What do I have to do?* -> to 5

**4. Ottavio Morosco:** No. That's why I'm still listening.

- *What do I have to do?* -> to 5

**5. Ottavio Morosco:** There's a raider off Corsica, a peg leg flag, robs salt boats. Sink her. Bring me her pennant. Not a story. I have stories.

- *You'll have it.* -> takes the quest
- *Not today.* -> leaves

**When the skill is still too low:** Your guns would hit the sea, and the sea has done nothing. Learn to fight a ship first.

**Asked again before it is done:** Corsica. One raider. One pennant. If you bring me two I won't pay more.

### Step 1: defeat Corsica Peg Leg Raiding Ship

**Journal:** Ottavio Morosco of the Black Pennant Company hears too many stories. I am to sink a Peg Leg raider off Corsica and bring him her pennant. Nothing else.

### Step 2: deliver Peg Leg Pennant, then Ottavio Morosco (Captain-General)

**Journal:** The raider is gone and I have her pennant. It is still wet. Morosco, in Genoa, does not want to hear how it was.

**1. Ottavio Morosco:** On the table. Hm. Salt, powder, one hole. That's hers.

- *Don't you want to know how it went?* -> to 2
- *Where do I sign?* -> to 3

**2. Ottavio Morosco:** You're here and she isn't. What did I miss?

- *Nothing. Where do I sign?* -> to 3

**3. Ottavio Morosco:** Here. Read it first. I mean it. The last one signed without reading, and it said he'd wash the pots for a year.

- *What does it say?* -> to 4
- *I've read it.* -> to 5

**4. Ottavio Morosco:** That we pay on the day, and that you don't leave before the day. That we don't rob whoever hired us. That if you're hurt you eat, and if you're dead your people eat. Two pages. The second one is about pots.

- *That's fair.* -> to 5

**5. Ottavio Morosco:** Then sign. You're a Powder Hand. You carry the powder to the gun, and you never, ever run.

- *Why not run?* -> to 6
- *Understood.* -> ends the talk, the step is done

**6. Ottavio Morosco:** Because if a man with powder runs, everybody runs. We lost a good breakfast that way once.

- *Understood.* -> ends the talk, the step is done

**Last words:** Nilde has a jerkin for you. It's a little burnt. That's not a fault, that's a warning.

## 2. Over the Rail

*Needs:* Sea Battle 20, Voyage 5, rank Powder Hand. *Pays:* 60 standing, 14,000 silver, rank 2: **Boarder** and its outfit.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** Can you count?

- *Yes.* -> to 2
- *How far?* -> to 2

**2. Ottavio Morosco:** A merchant of Venice lost sixty bales of wool to an Iron Hand raider. He pays us for the wool. You sink her, the wool is wet, and I have sixty bales of soup. So?

- *So I don't sink her.* -> to 3

**3. Ottavio Morosco:** So you go over the rail. Guns at the sails, hooks, then feet. It's the worst minute there is. After that it's just work.

- *What makes it the worst?* -> to 4
- *I'll bring her in dry.* -> takes the quest
- *Not yet.* -> leaves

**4. Ottavio Morosco:** You're in the air. You can't fight, you can't hide and you can't go back. I've done it a hundred times, and every time I've thought of soup.

- *I'll bring her in dry.* -> takes the quest
- *Not yet.* -> leaves

**When the skill is still too low:** No. You'd miss the ship and land in the water. Get better at fighting and at sailing, a bit of both.

**Asked again before it is done:** Iron Hand flag, off Corsica. Dry. I can't say it more simply.

### Step 1: board Corsica Iron Hand Raiding Ship

**Journal:** An Iron Hand raider off Corsica has sixty bales of wool aboard that belong to somebody else. If I sink her they are lost, so I have to board her and take her on deck. For that my ship needs a grappling hook from a shipyard, and I need the stunt Grappling (Sea Battle 2).

**1. Ottavio Morosco:** Dry?

- *Dry.* -> to 2

**2. Ottavio Morosco:** All sixty. He counted them twice, and then he cried on the scales and we had to weigh him out again. Did you lose anybody?

- *Nobody.* -> to 4
- *Some of them were hurt.* -> to 3

**3. Ottavio Morosco:** Then they're upstairs, and they eat. You go up and sit with them. Not for long. They don't want to talk, they want to see that you came.

- *I'll go.* -> to 5

**4. Ottavio Morosco:** Then thank them. Not me, them. They jumped because you did. That lasts exactly as long as you keep jumping first.

- *I will.* -> to 5

**5. Ottavio Morosco:** You're a Boarder now. More pay, and worse knees. Nilde will show you how to wear the hook so that it doesn't come home before you do.

- *Thank you, Captain-General.* -> ends the talk, the step is done

**Last words:** Ottavio, up here. "Captain-General" is for people who owe us money.

## 3. Powder Money

*Needs:* rank Boarder. *Pays:* 50 standing, 16,000 silver.

### The offer: Nilde (Quartermaster of the Pennant)

**1. Nilde:** Hold out your hand. There. What is that?

- *Powder.* -> to 2
- *Sand.* -> to 3

**2. Nilde:** That's what I paid for. Look again.

- *It's sand.* -> to 3

**3. Nilde:** Half of it. It's from the keg by gun four. Gun four coughed on Tuesday and a boy lost his eyebrows. He's vain, so that's bad enough. Next time it'll be a hand.

- *Who sold it?* -> to 4

**4. Nilde:** I bought it from the harbour store, same as always, with the harbour's stamp on it. I want to know who else had his fingers in it. I'd go myself, but I'd break something, and then Ottavio has to write a letter.

- *Where do I start?* -> to 5

**5. Nilde:** Valerio, the Dockmaster. He stamps every keg that comes ashore. Be nice to him. I wasn't.

- *I'll be nice.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** Valerio, down at the port. If he starts with "your quartermaster", let him finish.

### Step 1: talk, then Valerio (Dockmaster)

**Journal:** The powder in the Black Pennant's own store is half sand, and a boy has lost his eyebrows. Nilde wants to know who sold it. Valerio, the Dockmaster in Genoa, stamps every keg.

**1. Valerio:** Your quartermaster threw a keg at me.

- *She's upset.* -> to 3
- *A full one?* -> to 2

**2. Valerio:** A half one. She said the other half was sand, so it didn't count.

- *Is that your stamp?* -> to 4

**3. Valerio:** I noticed. I notice things. It's the job.

- *Is that your stamp on the kegs?* -> to 4

**4. Valerio:** It's my stamp. It isn't my keg. See here? We burn a G in the lid. On this one somebody's burned a small ring with a bar through it, and stamped my G on top of it.

- *Where would that come from?* -> to 5

**5. Valerio:** Spanish oak, the staves are. Barcelona. The Trader there, Onofre, sells empty barrels to anybody. He's an honest man, but he doesn't ask questions, and he's proud of it.

- *I'll ask him some.* -> ends the talk, the step is done

**Last words:** And tell her the next keg she throws, she carries back.

### Step 2: talk, then Onofre (Trader)

**Journal:** The kegs were stamped in Genoa, but they came from Barcelona, and there is another mark under the stamp: a small ring with a bar through it. Onofre, the Trader at the port of Barcelona, sells barrels.

**1. Onofre:** Barrels? Large, small, tight or cheap. You can have two of those at a time.

- *A ring with a bar through it. Whose mark is that?* -> to 2

**2. Onofre:** I don't ask. A customer who is asked goes to somebody who doesn't ask. That's me. It's worked for twenty years.

- *A boy nearly lost his hands.* -> to 4
- *Did he pay you well?* -> to 3

**3. Onofre:** He paid the price. No haggling. That did bother me, now you mention it. Only people who pay with other people's money don't haggle.

- *What did he pay with?* -> to 5
- *A boy nearly lost his hands.* -> to 4

**4. Onofre:** How old?

- *Fourteen.* -> to 5

**5. Onofre:** Listen. I still don't know his name. But two hundred barrels, new coins, and he wanted them delivered to a wreck. In Genoa, out in the bay. Two old hulls, roped together. The Two Sisters. Who puts new barrels on a wreck?

- *I'll find out.* -> ends the talk, the step is done

**Last words:** Two hundred. He's got more than your sand in there. And I didn't say anything, which I'm told is a shame, because I say it well.

### Step 3: bring Marked Keg Lid, then Nilde (Quartermaster of the Pennant)

**Journal:** Two hundred new barrels went to the Two Sisters, two old hulls that lie in the bay of Genoa as a powder store. A boatman at the port rows people out. I need the lid of a keg with the ring on it, and no flame anywhere near.

**1. Nilde:** Is that it? Put it here. Yes. The same ring. How many are there?

- *Rows of them. Good powder in front, sand behind.* -> to 2

**2. Nilde:** So whoever checks opens the first row, and whoever fights gets the second. That's not greedy. A greedy man would sell us sand and be gone. This one wants to keep the store.

- *What for?* -> to 3

**3. Nilde:** So that our guns cough on a day he chooses. I've never seen that ring before. Ottavio has. He went grey when I drew it for him, and he's grey already.

- *What did he say?* -> to 4

**4. Nilde:** He said the soup was good. We hadn't had any. Go and talk to him. He'll tell you more than me, because I shout.

- *I'll talk to him.* -> ends the talk, the step is done

**Last words:** The boy's name is Pippo, by the way. He's drawn himself new eyebrows with coal. Don't laugh.

### Step 4: talk, then Ottavio Morosco (Captain-General)

**Journal:** The powder store on the Two Sisters was filled so that it fails when somebody wants it to. Morosco knows the mark, a ring with a bar through it. He would rather talk about soup.

**1. Ottavio Morosco:** Nilde sent you, so you've seen it. A coin with a line through it. That's what it is. A coin that's been spent.

- *Whose is it?* -> to 2

**2. Ottavio Morosco:** Lazaro Quint. He sat at that desk for eleven years. He was our paymaster, and there never was a better one. Every man paid on the day. Even the dead.

- *What happened?* -> to 3

**3. Ottavio Morosco:** One winter there was no war. He came to me with the books and said, we can't pay them in April. And then he said, unless somebody starts one. He'd worked out whom to talk to. He'd worked out what it would cost.

- *What did you do?* -> to 4

**4. Ottavio Morosco:** I laughed. I thought it was a joke. In spring there was a war.

- *And he left?* -> to 5

**5. Ottavio Morosco:** Before I could throw him out. I owe him that, he saved me the stairs. I tell you this so you know what we're dealing with. He isn't cruel. He just can't see why it should be free.

- *What do we do now?* -> to 6

**6. Ottavio Morosco:** We buy our own powder, and we open every keg. And we work. He'll send somebody sooner or later. He hates to see a debt lie open.

- *We'll be here.* -> ends the talk, the step is done

**Last words:** The soup really was good that day. That's what annoys me. I can still remember the soup.

## 4. The Corsican Contract

*Needs:* Sea Battle 30, Voyage 10, rank Boarder. *Pays:* 70 standing, 20,000 silver, rank 3: **Gun Captain** and its outfit.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** Genoa has signed. Quiet water off Corsica until the autumn. It's a proper contract, I've read it twice, and nobody is lying in it. That happens about once a year.

- *What's the job?* -> to 2

**2. Ottavio Morosco:** Three captains. A Peg Leg, an Iron Hand and a Steel Tooth. They don't sail together, they can't stand each other. In any order you like.

- *And if they surrender?* -> to 3
- *When do I leave?* -> to 4

**3. Ottavio Morosco:** Then you've saved powder. The contract says "quiet". It doesn't say "dead". Read what's there, and don't add to it because you're warm.

- *When do I leave?* -> to 4

**4. Ottavio Morosco:** First go and see Berto at the coast watch, on Corsica, inland from the beach. He sits by a fire basket and knows every sail. He'll complain. Let him.

- *I'll see Berto.* -> takes the quest
- *Not yet.* -> leaves

**When the skill is still too low:** This one's for somebody who has done a bit more of both, fighting and sailing. You're close. Close is how people drown.

**Asked again before it is done:** Berto. Corsica. The one with the fire and the opinions.

### Step 1: talk, then Berto (Coast Watch)

**Journal:** Genoa pays for quiet waters off Corsica: three captains, in any order. Berto at the coast watch on Corsica knows where they sail. Morosco says he will complain.

**1. Berto:** They send one. We ask for three ships and blankets, and they send one, without blankets.

- *What can you tell me about the captains?* -> to 3
- *How long have you been up here?* -> to 2

**2. Berto:** Since the basket was new. I've let it go out once. We don't talk about it. A salt boat found the rock in the dark, that's all, and we don't talk about it.

- *Tell me about the captains.* -> to 3

**3. Berto:** The Peg Leg comes in the morning, when the sun's behind him. The Iron Hand follows the wool. And the Steel Tooth waits until the other two have done the work. He's the one I'd hurry for.

- *Anything else?* -> to 4

**4. Berto:** They've all got new sails since spring. All three, the same cloth. Pirates don't agree on anything, and those three agree on a sailmaker?

- *Somebody's paying them.* -> to 5

**5. Berto:** I only watch. But I watch well. Off you go. If the basket burns low at night, I'm not asleep, I'm saving wood.

- *Keep it burning.* -> ends the talk, the step is done

**Last words:** And ask Genoa about the blankets!

### Step 2: defeat Corsica Peg Leg Raiding Ship, Corsica Iron Hand Raiding Ship, Corsica Steel Tooth Raiding Ship, then Ottavio Morosco (Captain-General)

**Journal:** Three captains off Corsica: a Peg Leg, an Iron Hand and a Steel Tooth. All three have new sails of the same cloth since spring, says Berto. Somebody is paying them. When the water is quiet I report to Morosco.

**1. Ottavio Morosco:** Genoa writes that the salt boats sing again. I'd rather they didn't, but it isn't in the contract.

- *All three had new sails.* -> to 3
- *Berto wants blankets.* -> to 2

**2. Ottavio Morosco:** Berto has wanted blankets since I was thin. They went out yesterday. He'll complain that they're wool.

- *The three captains had new sails. The same cloth.* -> to 3

**3. Ottavio Morosco:** I know. We fished a sail out. In the corner, where the maker signs, there's a small ring with a bar through it.

- *Quint again.* -> to 4

**4. Ottavio Morosco:** He pays the pirates to make noise, so that Genoa pays us to make quiet. And I signed it. I read it twice, and nobody lied in it, and it was still his war.

- *Then we shouldn't have taken it?* -> to 5
- *What do we do?* -> to 6

**5. Ottavio Morosco:** The salt boats were real. The widows were real. No. It was right to do it. It just wasn't ours. That's a bad taste, and you'll know it from now on.

- *What do we do?* -> to 6

**6. Ottavio Morosco:** We do the next one, and we ask who's paying the other side. Come here. This plate goes on the left shoulder. Gun Captain. You say "fire", so it's you who has to know why.

- *I'll ask first.* -> ends the talk, the step is done

**Last words:** Ask twice. I only asked once.

## 5. Your Own Pennant

*Needs:* Sea Battle 40, Voyage 20, rank Gun Captain. *Pays:* 80 standing, 40,000 silver, rank 4: **Ensign** and its outfit.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** Here. Take it. It won't bite.

- *It's a pennant.* -> to 2

**2. Ottavio Morosco:** It's four ells of black cloth, and Nilde sewed it. It costs less than your boots. But when it's up, everybody out there knows that you'll stay until the job is done. So don't put it up if you've got a dinner to go to.

- *What's the job?* -> to 3

**3. Ottavio Morosco:** The salt fleet. Four raiders are waiting for it, and there are two of ours besides you. The two will hold the line. They won't win it for you. They've been told to look at your mast and do what it does.

- *And if I do it wrong?* -> to 4
- *I'll hoist it.* -> takes the quest
- *Not yet.* -> leaves

**4. Ottavio Morosco:** Then they'll do it wrong too, and together. That's still better than three different things.

- *I'll hoist it.* -> takes the quest
- *Not yet.* -> leaves

**When the skill is still too low:** Not yet. The cloth's patient. The ships that look at it aren't.

**Asked again before it is done:** It goes to the top of the mast. Not halfway. Halfway means something else.

### Step 1: win the battle, the salt fleet off Corsica

**Journal:** For the first time I am to sail under the black pennant. Two company ships will follow mine and hold the salt fleet's line against four raiders. They will do what my mast does.

**1. Ottavio Morosco:** I had a man on the hill. He said it went up crooked.

- *It did.* -> to 2
- *It stayed up.* -> to 3

**2. Ottavio Morosco:** Mine did too. First time, upside down. My captain said nothing for a week. That was worse.

- *It stayed up.* -> to 3

**3. Ottavio Morosco:** That's what the salt people said. They don't know any of our names. They only said: the black one stayed. They sent a barrel. It's salt. It's always salt.

- *And the two others?* -> to 4

**4. Ottavio Morosco:** They're in the kitchen, telling everybody what your mast did. By Sunday it'll have been a storm as well. You're an Ensign. You carry the thing now, so you can't slouch any more.

- *I'll stand up straight.* -> ends the talk, the step is done

**Last words:** Nilde wants to know if the seam held. Tell her yes. Even if it didn't.

## 6. Hasan's Terms

*Needs:* Sea Battle 42, Voyage 21, rank Ensign. *Pays:* 80 standing, 60,000 silver.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** Can you carry a letter and not have an opinion about it?

- *What's in it?* -> to 2

**2. Ottavio Morosco:** Genoa has eleven sailors from Algiers in the cellar. Algiers has twelve from Genoa. Everybody wants theirs back, and nobody can write that down. It would be asking.

- *So what does the letter say?* -> to 3

**3. Ottavio Morosco:** That Genoa is in excellent health. Two pages. Take it to Hasan Reis, he leads our house in Algiers. He'll read what isn't in it. He's better at that than anyone I know, and I've played chess with him for nineteen years. By post.

- *Who's winning?* -> to 4
- *I'll take it.* -> takes the quest
- *Not now.* -> leaves

**4. Ottavio Morosco:** We're on the third game.

- *I'll take it.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** Algiers. Hasan Reis. He'll give you tea first. Drink it. It's part of the letter.

### Step 1: deliver Letter from Genoa, then Hasan Reis (Master of the Algiers House)

**Journal:** Genoa and Algiers each hold sailors of the other in the cellar, and neither will be the first to ask. Morosco has given me a letter to Hasan Reis, who leads the Black Pennant's house in Algiers. It says that Genoa is in excellent health.

**1. Hasan Reis:** You will have tea. After that you will have a letter. In that order, if I may ask for it.

- *(Drink the tea.)* -> to 2

**2. Hasan Reis:** Good. You did not look at the door. Now I shall see. "In excellent health." Ah. So the bread in their cellar is running out as well.

- *They'd like their sailors back.* -> to 3

**3. Hasan Reis:** That is not written here. I am glad of it. If it were written I should have to show it to the Dey, and he would have to be angry, and he has a bad stomach. What does it say about the weather?

- *That it's mild.* -> to 4

**4. Hasan Reis:** Mild. That is Ottavio's own sentence. He means that the guards will look at the sea. I have known him for thirty years, and he has never once written to me about the weather. How are his knees?

- *He says nothing about them.* -> to 5

**5. Hasan Reis:** Then they are bad. I shall write an answer. Algiers, too, is in excellent health. And please tell him: bishop to the fourth square. He will be furious.

- *Bishop to the fourth square.* -> ends the talk, the step is done

**Last words:** You carry a letter as if it were full to the brim. That is right. It is.

### Step 2: deliver Letter from Algiers, then Ottavio Morosco (Captain-General)

**Journal:** Hasan has written an answer. Algiers is in excellent health as well, and the nights are clear until Thursday. For Morosco there is also a bishop on the fourth square.

**1. Ottavio Morosco:** Well? How's Algiers?

- *In excellent health.* -> to 3
- *Bishop to the fourth square.* -> to 2

**2. Ottavio Morosco:** He what? To the fourth? That... no. Give me the board. No. Later. I'll be up all night. The letter.

- *Algiers is in excellent health. And the nights are clear until Thursday.* -> to 3

**3. Ottavio Morosco:** Until Thursday. Two nights, then. Good. Somebody has to row out from here with eleven men and meet somebody with twelve, and nobody has met anybody. The Republic is paying us for a fishing trip.

- *Eleven for twelve. That doesn't come out even.* -> to 4

**4. Ottavio Morosco:** No. Somebody in Genoa has noticed as well. They think that Algiers is making fun of them. In fact Hasan has got one lad down there who's fourteen, and he counts him because he's worried about him. He just can't write that.

- *Then I'll say it.* -> to 5

**5. Ottavio Morosco:** Will you? To whom?

- *To Genoa: that the twelfth is a boy, and it's a present.* -> to 6

**6. Ottavio Morosco:** A present. Nobody has to answer a present. Hm. You'll go far, or you'll be hanged. Row out on Wednesday.

- *I'll row out on Wednesday.* -> ends the talk, the step is done

**Last words:** To the fourth square. That old fox.

### Step 3: talk, then Hasan Reis (Master of the Algiers House)

**Journal:** Twenty-three sailors have been exchanged at night, on a fishing trip that nobody took. Hasan Reis will want to hear that the boy arrived.

**1. Hasan Reis:** The tea is hot. I put it on when I saw your sail.

- *The boy is home.* -> to 2

**2. Hasan Reis:** Did he say anything?

- *That you taught him chess.* -> to 3

**3. Hasan Reis:** I taught him to lose. Chess he will have to learn himself. He cried the first week, and on the last day he let me win, out of politeness. I have thought about that a great deal.

- *Genoa took it as a present.* -> to 4

**4. Hasan Reis:** Then they will send one back, and we shall have to think of something. In twenty years it will be a custom, and somebody will write that it was always so. That is how it is done. It is slow. War is quicker, I admit it.

- *Something's wrong, isn't it?* -> to 5

**5. Hasan Reis:** You see well. Both our cellars were filled in the same week. By ships which nobody here had sent out. I asked. Somebody caught twenty-three fishermen, and gave each side the wrong ones.

- *So that you'd be angry with each other.* -> to 6

**6. Hasan Reis:** So that we should need soldiers. I have my own thought about who does such a thing. I shall write to Ottavio about it. In the next move.

- *I'll tell him to look at the board.* -> ends the talk, the step is done

**Last words:** When you come again, come without a letter. I should like to know how you take your tea when it is only tea.

## 7. The Strait

*Needs:* Sea Battle 50, Voyage 25, rank Ensign. *Pays:* 80 standing, 60,000 silver, rank 5: **Lieutenant** and its outfit.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** Six ships and a big one, lying across the Strait. Nothing's got through for eleven days. No grain, no post, no wine. Now everybody's shouting, because of the wine.

- *Who's blocking it?* -> to 2

**2. Ottavio Morosco:** That's the thing. No flag. If you ask them, they shoot. A blockade without a demand. I've been doing this for forty years, and I've never seen anybody close a door and not say what he wants for opening it.

- *So somebody's paying for the waiting.* -> to 3

**3. Ottavio Morosco:** I've thought so, too. And three contracts to break it came in on the same day. I've taken the one from Lisbon, that has got a real signature on it. You've three ships with you. Take the small ones apart first, then the big one comes and looks.

- *I'll open it.* -> takes the quest
- *I need time.* -> leaves

**When the skill is still too low:** Not yet. The current's strong there, and so are they. I don't want to have to fish you out at Algiers.

**Asked again before it is done:** The Strait. Six small ones, then the big one. Don't start with the big one. Everybody wants to start with the big one.

### Step 1: win the battle, the blockade of Gibraltar

**Journal:** Seven ships without a flag have closed the Strait of Gibraltar and make no demand. Morosco has taken a contract to break the blockade. Three company ships come with me: first the small ones, then the big one.

**1. Ottavio Morosco:** The post came this morning. All of it, eleven days in one sack. I've got nine bills and a birthday.

- *The Strait is open.* -> to 2

**2. Ottavio Morosco:** I see that. And the captain of the big one?

- *He said he'd been paid until the fifteenth.* -> to 3

**3. Ottavio Morosco:** Until the fifteenth. Not until he'd won. Do you see? He'd have packed up and gone home on the sixteenth, whatever happened. That isn't a war. That's rent.

- *Was there a mark?* -> to 4

**4. Ottavio Morosco:** On the pay slip, in the corner. A ring with a bar. I've stopped being surprised. That makes me angrier than being surprised did.

- *What do we do about Quint?* -> to 5

**5. Ottavio Morosco:** We get people who can prove it. I'm no good at that, I hit things. You're a Lieutenant now. You'll get to know some people that I can't invite to dinner. The first one's on Tortue.

- *I'll look forward to her cooking.* -> ends the talk, the step is done

**Last words:** Don't. And happy birthday. It was yours. It's from the salt people. Guess what it is.

## 8. Tortue Rules

*Needs:* Sea Battle 60, Voyage 30, rank Lieutenant. *Pays:* 100 standing, 80,000 silver, rank 6: **Shipmaster** and its outfit.

### The offer: Marguerite Dufresne (Mistress of Tortue)

**1. Marguerite Dufresne:** You're what Ottavio sends me? Stand in the light. Hm. All your fingers. Either you're very good, or you've never done anything.

- *I opened the Strait.* -> to 2

**2. Marguerite Dufresne:** That was you? My rum was behind that. Then sit. Not there, that's the bar. We've got three rules here. One: nobody fights indoors. Two: whoever takes a ship nails her name on my wall. Three: nobody touches family.

- *And who's the family?* -> to 3

**3. Marguerite Dufresne:** Clever. My husband. Armand. He's out there with a ship that has got my name on it, and somebody has been paying him to tell when mine go out. I've lost four crews. I know it, he knows it, and the whole island is looking at me to see what I do.

- *Rule three.* -> to 4

**4. Marguerite Dufresne:** Rule three. I made it myself. If I touch him there aren't any rules, and by Friday there isn't any Tortue. So I need somebody who isn't from here. You go over his rail, you take him alive, and you've never seen me.

- *I've never seen you.* -> takes the quest
- *That's your quarrel.* -> leaves

**When the skill is still too low:** You? Against Armand? He's a swine, but he can fence. Go and grow a bit.

**Asked again before it is done:** Never seen you before. Who are you? Good. Just like that.

### Step 1: board Belle Marguerite, then Marguerite Dufresne (Mistress of Tortue)

**Journal:** Marguerite Dufresne runs Tortue by three rules, and one of them says that nobody touches family. Her husband Armand has been selling her crews. She can't lift a finger against him. I am to board his ship, the Belle Marguerite, and take him alive.

**1. Marguerite Dufresne:** Do we know each other?

- *I've never seen you before.* -> to 2

**2. Marguerite Dufresne:** Good. You learn quickly. And what does a stranger bring me?

- *A name board. "Belle Marguerite".* -> to 3

**3. Marguerite Dufresne:** Give it here. He had it painted new for our tenth anniversary. With gold. I thought then: that's not his money. I did think it. One should listen to oneself more.

- *He's alive. He asked after you.* -> to 4

**4. Marguerite Dufresne:** What did he ask?

- *Whether you'd nail it up yourself.* -> to 5

**5. Marguerite Dufresne:** Yes. I would. There. It's crooked, it can stay crooked. He's going to Genoa, down in Ottavio's cellar, not mine. And here's what you came for: he was paid in new coins, all of them with a small nick in the rim. I've put one aside for you.

- *A nick in the rim.* -> to 6

**6. Marguerite Dufresne:** Whoever does that wants to know his own money again when it comes back. Find me another one with the same nick, on somebody who should never have met Armand. Then you've got him. And now get out, stranger, before I start to like you.

- *I was never here.* -> ends the talk, the step is done

**Last words:** Shipmaster, I hear. Then get yourself a proper hat, for heaven's sake.

## 9. Paid Twice

*Needs:* Sea Battle 62, Voyage 31, rank Shipmaster. *Pays:* 80 standing, 120,000 silver.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** You remember the Two Sisters.

- *The powder store.* -> to 2

**2. Ottavio Morosco:** It's a prison now. The war off Sardinia filled it. Both sides are in there, all together, because nobody had two hulks. Genoa pays us to keep them alive. It's in the contract, "alive". I had it put in.

- *And what do you want me to do there?* -> to 3

**3. Ottavio Morosco:** You've got Dufresne's coin. With the nick. Go and play cards with them, or whatever you people do. If somebody's got the same one, and somebody from the other side has it as well, then I want to know.

- *I'll look at their money.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** The boatman at the port. Take tobacco. In there you'd get a kingdom for tobacco.

### Step 1: talk, then Gennaro (Warder)

**Journal:** The Two Sisters, once a powder store, are a prison now, with prisoners of both sides from the war off Sardinia. I have a coin from Tortue with a nick in the rim. If both sides carry the same coins, they have been paid from the same chest. Gennaro is the warder there.

**1. Gennaro:** Letter. Good. Mind your head. Left is one side and right's the other. At night they all snore the same.

- *I'd like to see what money they've got on them.* -> to 2

**2. Gennaro:** It's all in my box, with names on it. I don't steal. I say it at once, because everybody asks at once. Here. Left side, right side.

- *(Compare the coins.)* -> to 3

**3. Gennaro:** What are you doing? You're putting them all in one heap. Now I can't tell them apart any more.

- *Neither can I. That's the point. Look at the rims.* -> to 4

**4. Gennaro:** A nick. A nick. And here. Every one of them. But they were shooting at each other! That one on the left, he shot that one's thumb off. They were paid by... no. That can't be. Who'd do that?

- *Somebody who earns by it.* -> to 5

**5. Gennaro:** My brother was in that. On the left side. He's not in here. He's not anywhere. What do I do now? Do I tell them?

- *Tell them. They've a right to know whose war it was.* -> to 6 (the game remembers this)
- *Not yet. Let me find him first, or he'll be warned.* -> to 7 (the game remembers this)

**6. Gennaro:** Tonight, then. When the lamps are out. It's easier to hear it if nobody can see your face. I don't know what they'll do. I don't know what I'd do.

- *Neither do I. I'll take one from each side.* -> ends the talk, the step is done

**7. Gennaro:** That's right, I suppose. Only I've got to give them their soup now, and look at them. All right. But you hurry up.

- *I will. I'll take one from each side.* -> ends the talk, the step is done

**Last words:** Take them. I'll write "taken" in the book. I'd like to write down what for, but there isn't enough room.

### Step 2: deliver Nicked Coin, then Hasan Reis (Master of the Algiers House)

**Journal:** Both sides were paid with the same nicked coins. Hasan Reis in Algiers knows every mint between here and Basra. He might be able to say where they were struck.

**1. Hasan Reis:** You did not bring a letter. You brought something heavier. Please lay them on the board. We are not playing just now.

- *One from each side of the same war.* -> to 2

**2. Hasan Reis:** Hm. Good silver, better than it needs to be. He was always so. A cheat would have saved on the silver. This is a man who wants his soldiers to be satisfied.

- *You knew him.* -> to 3

**3. Hasan Reis:** He sat where you are sitting. He showed me on this board that a war between Genoa and us would be over in seven weeks, and that both would be better off. It was beautifully worked out. I asked him where the dead were. He said: they are in the third column.

- *And the nick?* -> to 4

**4. Hasan Reis:** It is a file mark. He lets them pass through many hands, and counts how many come home. So he knows where his money goes to sleep. And these have slept close to the sea, look, they are green inside the nick. Copper and salt. There is a cliff on Corsica with such water.

- *Corsica.* -> to 5

**5. Hasan Reis:** Where, I do not know. But he will not be found by people who run. Bring Ottavio the coins, and tell him from me that I am giving him back his bishop. He will know that it is serious.

- *I'll tell him.* -> ends the talk, the step is done

**Last words:** The third column. I have never been able to look at a table of figures since without looking for it.

### Step 3: talk, then Ottavio Morosco (Captain-General)

**Journal:** The coins come from Quint, and they have lain by the sea, somewhere under a cliff on Corsica. Hasan is giving Morosco his bishop back.

**1. Ottavio Morosco:** He's giving me what back?

- *The bishop.* -> to 2

**2. Ottavio Morosco:** Then it's bad. Go on.

- *Both sides were paid from Quint's chest. Nicked coins, all of them.* -> to 3

**3. Ottavio Morosco:** All of them. How many are in that hulk? A hundred and ten? And I counted them in, and I was proud that they were getting soup.

- *The warder's brother died in it.* -> to 4

**4. Ottavio Morosco:** Gennaro's? I didn't know that. He never said.

*If the game remembers coins-told, instead:* He's told them, you know. Last night, in the dark. I thought there'd be a riot. They've moved the bars. Not to get out. There's no left and right in there any more, that's all. They want to know when they can go home, and I'm going to have to break a contract.

*If the game remembers coins-quiet, instead:* He hasn't told them. He came here this morning, and asked whether he could tell them yet, and I didn't know what he meant. That man has carried it round with the soup for a week. Go past there and say that he may.

- *Then let them all go home.* -> to 5

**5. Ottavio Morosco:** Yes. "Alive", it says. It doesn't say "here". I'll pay the fine. Tell Nilde that we're selling the second-best gun. She'll cry. She's never cried over a person, not in front of me.

- *And Quint?* -> to 6

**6. Ottavio Morosco:** Him we have to catch with the book in his hand. If I'd only hit him he'd just be a man who was hit. I need the names of everybody who paid him.

- *I'll find them.* -> ends the talk, the step is done

**Last words:** The third column. That's what he called it with me, too. I thought it was a joke, that time as well.

## 10. The Northern Line

*Needs:* Sea Battle 72, Voyage 36, rank Shipmaster. *Pays:* 80 standing, 150,000 silver, rank 7: **Flag Captain** and its outfit.

### The offer: Nilde (Quartermaster of the Pennant)

**1. Nilde:** I'm coming along on this one. Not on your ship. I just want you to know that I'll be on the left.

- *What's up there?* -> to 2

**2. Nilde:** Herring. Three hundred boats, two countries' worth. And eight big ships who say that the sea belongs to them from now on. Hired. All of them hired. We stand between them and the boats until their flagship strikes. That's the whole plan.

- *That isn't much of a plan.* -> to 3

**3. Nilde:** It's a line. You stand in it. If one goes out of it then the next one's alone. My brother stood in a line once. I've thought about lines a lot.

- *Nobody's going out of this one.* -> takes the quest
- *I need time.* -> leaves

**When the skill is still too low:** Eight against six. I need you so that you don't have to think about it any more. Practise. I'll wait.

**Asked again before it is done:** North Sea. I'm on the left. If you can't see me, I'm in the smoke, and I'm still there.

### Step 1: win the battle, the line in the North Sea, then Ottavio Morosco (Captain-General)

**Journal:** Eight hired ships want to drive the herring boats of two countries out of the North Sea. Six ships of the Black Pennant are to stand in line in front of the boats, until the enemy's flagship strikes. Nilde will be on my left.

**1. Ottavio Morosco:** You're both back. Good. I'd counted on it, but I'd counted quietly.

- *Nobody left the line.* -> to 2

**2. Ottavio Morosco:** Nilde told me. She came in, sat down over there, and ate two plates. Then she said: "Nobody went." And then she went to sleep, with her head next to the plate.

- *The flagship struck at noon.* -> to 3

**3. Ottavio Morosco:** And three hundred boats went out fishing. They'll never know what your name is. They'll complain about the price of herring. That's what it's supposed to look like, when we've done it properly.

- *I don't mind.* -> to 4

**4. Ottavio Morosco:** No. That's why you're getting this. Flag Captain. There's an oath, and it isn't a pretty one: "I take the pay of this house and no other's, and I'm the last one to leave." After that you can't belong to the other two houses. Think first.

- *I've thought. I'm the last to leave.* -> ends the talk, the step is done

**Last words:** Good. Then blow out the lamp, last one.

## 11. An Unsigned War

*Needs:* Sea Battle 74, Voyage 37, rank Flag Captain. *Pays:* 160 standing, 400,000 silver, rank 8: **Commodore** and its outfit.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** There's a gentleman at the inn, and he wants to talk to you. Not to me. He's been told that you're the one to watch in this house.

- *Who told him that?* -> to 2

**2. Ottavio Morosco:** That's what I'd ask him. He's got a grey coat. Off Mallorca somebody once saw a man in a grey coat paying both sides out of one boat. Go and listen. A contract that comes to the young one, and not to the old one, has got a reason.

*If "The Coward's Ship (4/4)" is done, instead:* That's what I'd ask him. He's got a grey coat. Renzi once told you about a grey coat, didn't he? Go and listen. A contract that comes to the young one, and not to the old one, has got a reason.

- *And if it's good?* -> to 3
- *I'll hear him out.* -> takes the quest
- *Later.* -> leaves

**3. Ottavio Morosco:** Then you'll sign it, or you won't. I'm not going to stand behind you. I'll be here, asleep, with one eye.

- *I'll hear him out.* -> takes the quest
- *Later.* -> leaves

**Asked again before it is done:** The inn. Grey coat. Let him buy the wine, but pour it yourself.

### Step 1: talk, then A Gentleman in Grey (Agent)

**Journal:** A gentleman in a grey coat is waiting for me at an inn in Genoa, with a contract. He expressly did not want to speak to Morosco. A man in a grey coat was once seen off Mallorca, paying both sides of one war.

**1. A Gentleman in Grey:** How kind of you to come. I have ordered the good one. I represent a client who admires you, and who does not like to see talent under a leaking roof.

- *What does he want?* -> to 2

**2. A Gentleman in Grey:** Four weeks at sea off Sicily, against a fleet that has no friends. Two million in silver. Half of it is upstairs. I believe that is what your house earns in three years.

- *Whose fleet is it?* -> to 3
- *Who's the client?* -> to 4

**3. A Gentleman in Grey:** That is on the last page, and the last page is empty. It will be filled in when you have signed. It is a matter of discretion.

- *Who's the client?* -> to 4
- *An empty page.* -> to 5

**4. A Gentleman in Grey:** He prefers not to be named. He says that names only make people sentimental. He did say that you would ask, and that he would think more of you for it.

- *And the page with the enemy on it is empty?* -> to 5

**5. A Gentleman in Grey:** Quite empty. It saves so much quarrelling. You may take it with you, unsigned, and sleep on it. My client is in no hurry. He says that your house has a roof to mend, and that winters are getting longer.

- *I'll think about it.* -> ends the talk, the step is done

**Last words:** Do take the bottle. It has been paid for. Everything has been paid for.

### Step 2: talk, then Ottavio Morosco (Captain-General)

**Journal:** I have refused two million in silver, because the page with the enemy's name on it was empty. Morosco should hear it from me. The roof is still leaking.

**1. Ottavio Morosco:** Two million.

- *You know already?* -> to 2

**2. Ottavio Morosco:** The innkeeper told the baker. Half the street was here. Nilde has worked out how many guns that is. She stopped at the point where it hurt.

- *The page was empty.* -> to 3

**3. Ottavio Morosco:** I'd have signed that, at your age. I did sign one, once. It turned out to be a village.

- *What happened?* -> to 4

**4. Ottavio Morosco:** I've never told anybody, and I'm not going to start with it at the end of the week. That's why "against whom" is in the first line with us. That's all it's from.

- *I'm sorry. The roof's still leaking.* -> to 5 (the game remembers this)

**5. Ottavio Morosco:** Let it leak. Put a bucket there. Do you know what a Commodore is? Somebody who's allowed to say no for the whole house. I couldn't give it to you before you'd done it. Now I can.

- *I'll get the bucket.* -> ends the talk, the step is done

**Last words:** The other bucket. That one's soup.

### Step 3: win the battle, the fleet without friends off Sicily

**Journal:** I have signed an empty page to find out who is on it. The fleet without friends lies off Sicily. The last page will be brought to me once the guns are loaded.

### Step 4: talk, then Ottavio Morosco (Captain-General)

**Journal:** The last page came when the first shots had already been fired. On it were forty boats of fishermen from Algiers, and beside them the ships that had been hired to protect them. Hired by the same client. I turned my guns round. Now I have to tell Morosco.

**1. Ottavio Morosco:** I've heard one story from the harbour, and another one from Hasan. Now yours.

- *I signed. The page was empty, and I signed it.* -> to 2

**2. Ottavio Morosco:** Go on.

- *They were fishermen. When I saw it, I turned round and fought the escort off them.* -> to 3

**3. Ottavio Morosco:** And before you saw it?

- *One broadside.* -> to 4

**4. Ottavio Morosco:** One. How many boats?

- *Two. We got the people out. Nearly all of them.* -> to 5

**5. Ottavio Morosco:** Nearly all. Sit down. I'm not going to shout. I signed one too, once. It was a village. That's why "against whom" is in the first line with us. I should have told you that before you went to the inn, and not after. That part of it is mine.

- *What do I do now?* -> to 6 (the game remembers this)

**6. Ottavio Morosco:** You take the two million to Hasan, for the boats and for the people. All of it. And then you wear this. A Commodore can say no for the whole house. You know what it costs when you don't. I'd rather have one who knows it than one who's only been told.

- *I don't want it.* -> to 7

**7. Ottavio Morosco:** I know. Put it on.

- *(Put it on.)* -> ends the talk, the step is done

**Last words:** Hasan writes that the tea's on. He isn't going to make it easy for you. But the tea's on.

## 12. Quint's Harbour

*Needs:* rank Commodore. *Pays:* 80 standing, 200,000 silver.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** Berto has written. Not about blankets. He's seen lights in the cliff, on the first of every month. Boats go in full and come out empty.

- *Pay day.* -> to 2

**2. Ottavio Morosco:** Pay day. That's where he sits. Green water, just as Hasan said. You go in alone, at night, and you don't start anything. I don't want him. Not yet. I want what he writes in.

- *His book?* -> to 3

**3. Ottavio Morosco:** He'd never keep it on the desk. He taught me that. "The real one lies under something dull." When he was with us it was the sandbox for the ink. So if you see sand anywhere, dig.

- *I'll be quiet.* -> takes the quest
- *Not yet.* -> leaves

**Asked again before it is done:** The cliff, inland from the beach. Don't start anything. I mean it. If he offers you soup, don't eat it.

### Step 1: dig up Quint's Book

**Journal:** Berto has seen lights in a cliff on Corsica on the first of each month. That is where Quint pays out his wars. I am to go in at night and find his real book. Morosco says that Quint always hid it under something dull, in his day under sand.

### Step 2: deliver Quint's Book, then Ottavio Morosco (Captain-General)

**Journal:** In Quint's sand store lay a pay chest with his book in it: eleven years of wars, who ordered them, and what they cost. On the wall of his hall hang the pennants of all the companies that he ever hired, each with a price. One nail is empty. Our name is beside it.

**1. Ottavio Morosco:** On the table. Shut the door. Is that his hand?

- *Every war for eleven years. Who paid, and how much.* -> to 2

**2. Ottavio Morosco:** Genoa. Lisbon. London, look at that, half of London. The Dey. The Dey's cousin, against the Dey. Everybody. Everybody bought one, and each of them thought he was the only one.

- *There are three columns.* -> to 3

**3. Ottavio Morosco:** Pay. Powder. And... yes. There it is. He's added it up at the foot of every page. He's drawn a neat little line under it.

- *There's an empty nail on his wall, with our name by it.* -> to 4

**4. Ottavio Morosco:** An empty one. Eleven years, and he's kept a nail free for us. What did it say? Was there a price?

- *No. Only: "Ottavio. In the end."* -> to 5

**5. Ottavio Morosco:** Hm. He used to put a cushion on my chair, you know. When my back was bad. He never said a word about it. I've never got that and the third column into the same head.

- *What do we do with the book?* -> to 6

**6. Ottavio Morosco:** If I send it to a court it'll disappear, they're all in it. Everybody has to see it at the same time, and in the same room. So I need three people who can't stand each other, at one table. Wash your neck. You're going to be inviting them.

- *I'll start with the one who shoots first.* -> ends the talk, the step is done

**Last words:** Leave the book. I'm going to read the third column. Somebody ought to have done it once.

## 13. Three Houses, One Table

*Needs:* Sea Battle 92, Voyage 46, rank Commodore. *Pays:* 80 standing, 200,000 silver, rank 9: **Marshal of the Fleet** and its outfit.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** Three houses, all under one pennant, and they haven't sat in one room for fourteen years. The last time Marguerite threw a ham.

- *At whom?* -> to 2

**2. Ottavio Morosco:** That's what they've been arguing about since. Get me Hasan, and get me Dufresne. Don't promise them anything. If they come, they'll come because they want to.

- *I'll ask them.* -> takes the quest
- *Not yet.* -> leaves

**When the skill is still too low:** They'd listen to you politely, and then ask who sent you. Wait until they don't ask any more.

**Asked again before it is done:** Algiers first, then Tortue. If you do it the other way round he'll be offended, and if you do it this way round she'll be. She gets over it faster.

### Step 1: talk, then Hasan Reis (Master of the Algiers House)

**Journal:** Quint's book has to be opened in front of all three houses of the Black Pennant at the same time: Genoa, Algiers and Tortue. They have not sat at one table for fourteen years. I shall ask Hasan Reis first.

**1. Hasan Reis:** You have come without a letter. Then it is large.

- *We want to open Quint's book. All three houses, at one table.* -> to 2

**2. Hasan Reis:** I should have to sit in one room with Madame Dufresne.

- *She's afraid of the same thing.* -> to 3

**3. Hasan Reis:** Is she? That pleases me. I ought not to say so.

*If the game remembers war-signed, instead:* Before I answer. You brought me the silver for the boats. You came yourself, and you stood there, and you did not say that you had been deceived. I have told the families that. One of them asked for your name, in order to pray for you. I was not sure how he meant it.

*If the game remembers war-refused, instead:* Before I answer. A man offered you two million, and you asked who would be standing on the empty page. They would have been fishermen of ours. I have told the families that. They have named a boat after you. It is a very small boat.

- *Will you come?* -> to 4

**4. Hasan Reis:** I shall come. I shall bring my own tea, and my own chair. Tell Ottavio that I am bringing the board as well. If all of us are going to die of it, I should like to finish the game first.

- *He'll be glad.* -> ends the talk, the step is done

**Last words:** The boy from the cellar has a ship now. He will sail me over. He is afraid that I might be seasick.

### Step 2: talk, then Marguerite Dufresne (Mistress of Tortue)

**Journal:** Hasan will come, with his own tea and his own chair. Now for Marguerite Dufresne on Tortue. She threw a ham the last time.

**1. Marguerite Dufresne:** No.

- *I haven't said anything yet.* -> to 2

**2. Marguerite Dufresne:** You've got a face like an invitation. I'm not sitting at a table with that tea-drinker. He's never raised his voice at me, not once in thirty years. Do you know how insulting that is?

- *Quint's book is lying on it. Armand's in there.* -> to 3

**3. Marguerite Dufresne:** Show me. No. Say it. How much?

- *Forty silver a crew.* -> to 4

**4. Marguerite Dufresne:** Forty. For Luc's lot, too? There were nineteen of them. That's two each. I've paid more for a parrot.

- *Everybody's in it. If one house opens it, it'll be called a lie. If all three do it, it won't.* -> to 5

**5. Marguerite Dufresne:** You've got that from Ottavio. No, he doesn't talk in such long sentences. You've got that from yourself. Fine. I'll make a new rule. Rule four: when it's about Quint, we sit down.

- *And the ham?* -> to 6

**6. Marguerite Dufresne:** It was meant for Quint. He was sitting between them, taking the minutes. I saw it even then, I just couldn't throw. Tell them that. No. I'll tell them myself.

- *Rule four.* -> ends the talk, the step is done

**Last words:** I'm bringing rum. If the tea-drinker says one word about it, then I'm bringing a ham.

### Step 3: talk, then Ottavio Morosco (Captain-General)

**Journal:** All of them are coming. The three houses of the Black Pennant are meeting in the hall at Genoa, and Quint's book lies in the middle of the table.

**1. Ottavio Morosco:** They've gone. Look at that. Three glasses, one teacup, and nobody's bled.

- *What did you decide?* -> to 2

**2. Ottavio Morosco:** We read it aloud. Taking turns. Marguerite read out Armand, she wanted to do it herself. Hasan read out the Dey. I read out us. We're in there four times. I'd have sworn that it was twice.

- *And then?* -> to 3

**3. Ottavio Morosco:** Then nobody said anything. And then we each took a copy, and tonight there are three ships going to nine courts. By the end of the month everybody will know what everybody else paid. He'll never sell another war.

- *He won't just accept that.* -> to 4

**4. Ottavio Morosco:** No. He'll do the only thing he hasn't done yet. He'll fight one himself. He's got enough saved up. Marguerite says twenty ships. Hasan says that twenty is an estimate, and then he looked at me.

- *What do you need me for?* -> to 5

**5. Ottavio Morosco:** I can't get up the ladder of a ship any more. You didn't know that. Nobody knows, except for Hasan, because of the knees. You're Marshal of the Fleet. I'll be on board. But they'll be looking at your mast.

- *Then I'll put it up straight.* -> ends the talk, the step is done

**Last words:** Hasan won, by the way. The third game. Nineteen years. He said "thank you". I could have thrown a ham at him.

## 14. The Price of a Pennant

*Needs:* Sea Battle 100, Voyage 50, rank Marshal of the Fleet. *Pays:* 60 standing, 400,000 silver, rank 10: **Captain-General** and its outfit.

### The offer: Ottavio Morosco (Captain-General)

**1. Ottavio Morosco:** Twelve sail off Corsica. And do you know what they're flying? Ours. Black pennants, the lot of them. New cloth. He wants people to say that we did it.

- *How do we tell them apart?* -> to 2

**2. Ottavio Morosco:** Nilde had an idea. Ours are all patched. We've never had the money for new ones. If it looks good, shoot at it.

- *And you?* -> to 3

**3. Ottavio Morosco:** I'm behind you, on the old Santa Marta. Battista Renzi's got the wheel. He turned her round once, in the middle of a battle, and mended nets for it ever since. He's asked for the wheel, and Nilde said yes. If anything happens to me then you don't turn round. Is that understood?

*If "The Coward's Ship (4/4)" is done, instead:* I'm behind you, on the old Santa Marta. Renzi's got the wheel. He's asked for it, and Nilde said yes. If anything happens to me then you don't turn round. Is that understood?

- *Understood.* -> takes the quest
- *I'm not ready.* -> leaves

**When the skill is still too low:** This is the one that counts. I'll hold it off as long as I can. Get as good as you're going to get.

**Asked again before it is done:** Off Corsica. The patched ones are ours. Don't turn round.

### Step 1: win the battle, Quint's fleet

**Journal:** Quint has put to sea with a hired fleet, and it sails under false black pennants, so that the blame falls on us. Theirs are new, and ours are patched. Morosco is behind me on the Santa Marta, with Battista Renzi, her old captain, at the wheel. I am not to turn round.

### Step 2: defeat Quint's Guard Captain, then Lazaro Quint (Paymaster)

**Journal:** Before the last wave the Santa Marta was hit, and Morosco with her. He is alive. He had one word passed from ship to ship until it reached me: "Yours." Quint's fleet is broken, and he has withdrawn to his Pay House in the cliff. This time I go in by the front door.

**1. Lazaro Quint:** Do come in. Mind the threshold. I should have offered you a chair, but your people have used them for the barricade. How is Ottavio?

- *He's alive.* -> to 2

**2. Lazaro Quint:** Good. I mean that. I put his name on that nail without a figure, you know. It is the only entry in eleven years that I could not work out.

- *It's over, Quint.* -> to 3

**3. Lazaro Quint:** Oh, yes. I have closed the books already, you may check them. They are correct. I should like to say one thing. I never started a war that somebody did not want. I only told them what it would cost. Nobody else ever did. Is that so much worse?

- *You left out the third column. You never told them that.* -> to 4

**4. Lazaro Quint:** I... No. I always read them the first two. You are quite right. It would have put them off. How odd. I have never thought of that as leaving something out.

- *Who's the third column on the last page?* -> to 5

**5. Lazaro Quint:** I had not got that far. Is it long? No. Don't. And now you will want to know what you cost. Everyone has asked me that in the end. I had written down a figure for you.

- *I don't want to hear it.* -> to 7
- *What was it?* -> to 6

**6. Lazaro Quint:** Two million. I offered it.

*If the game remembers war-refused, instead:* Two million. And you left it lying on the table of an inn, and went home to a leaking roof. I crossed it out, and I have not put anything in its place. I do not like open entries.

*If the game remembers war-signed, instead:* Two million. And you signed, and then you carried it to Algiers, every coin of it. They came back to me with the tide, one after the other. I counted them home. It was the only time that I did not understand my own figures.

- *Read the names. You'll read them out, all of them. In front of the people they belonged to.* -> to 8 (the game remembers this)
- *Genoa will hang you. I'm not going to stop them.* -> to 9 (the game remembers this)

**7. Lazaro Quint:** No. That's a good answer. It's worth more than the figure was.

- *Read the names. You'll read them out, all of them. In front of the people they belonged to.* -> to 8 (the game remembers this)
- *Genoa will hang you. I'm not going to stop them.* -> to 9 (the game remembers this)

**8. Lazaro Quint:** All? There are four thousand one hundred and six. That would take... with a pause after each of them... I had rather you hanged me. I see. Yes. That is why. May I take my glasses?

- *Take them.* -> ends the talk, the step is done

**9. Lazaro Quint:** That is in order. It is even cheap. Would you let me sharpen the pen first? I have not entered today yet.

- *You've got until the tide.* -> ends the talk, the step is done

**Last words:** The key to the hall is on the hook. The cushion on the chair is his. He will want it for his back.

### Step 3: talk, then Ottavio Morosco (Captain-General)

**Journal:** It is over. Quint is in the cellar at Genoa. I have taken the hired pennants down from his wall, to bring them back to those whose they were. Morosco is sitting in the hall, in his own chair, and he isn't supposed to be.

**1. Ottavio Morosco:** Don't tell me that I should be in bed. I've had Nilde here, and Hasan by post.

- *I've brought you your cushion.* -> to 2

**2. Ottavio Morosco:** My... Where did you... Hm. He kept it. Eleven years. Give it here. No, put it there. There. That's it. I'd forgotten what that was like.

- *He's downstairs.* -> to 3

**3. Ottavio Morosco:** I know.

*If the game remembers quint-reads, instead:* I can hear him. He started this morning. He's on the second hundred. People are standing outside, right down to the harbour, and nobody says a word. A woman asked him to say one of them again, and he said it again. Leave him. Let him get to the end.

*If the game remembers quint-judged, instead:* I had myself carried down. We didn't talk much. He asked about my back. Tomorrow at the tide, the judge says. I'm going to go. I don't want to. But eleven years at one desk, somebody ought to be there who knew him.

- *How bad is it?* -> to 4

**4. Ottavio Morosco:** The leg stays on. The ladder I can forget. I lay there on the deck, and Renzi tied it up for me, and I looked up, and there was your pennant. Crooked. And I thought: right. I can shut my eyes for a moment, then.

- *You said "Yours".* -> to 5

**5. Ottavio Morosco:** I did. I meant it, too. There's no speech. Here's the key to the powder, here's the key to the pots, and there's a hole in the roof that I've been meaning to do since the spring before last. Against whom, for whom, until when. Read it aloud, every time. Then let them sign.

- *And you, Ottavio?* -> to 6

**6. Ottavio Morosco:** Me? I'm going to sit in the kitchen and tell people how brave I was. There were thirty of us at Corsica, did you know that? I've waited forty years to be one of the ones who tells it.

- *I haven't heard it yet.* -> to 7

**7. Ottavio Morosco:** No? Get yourself a bowl. It starts with soup.

- *(Sit down.)* -> ends the talk, the step is done

**Last words:** Captain-General. No, I'm only trying it out. It sounds better on you.

## 15. The Coward's Ship (side story)

*Needs:* rank Gun Captain. *Pays:* 160 standing, 32,000 silver.

### The offer: Nilde (Quartermaster of the Pennant)

**1. Nilde:** See the name on the wall that's been painted over? Read it anyway. The light's good from here.

- *Battista Renzi.* -> to 2

**2. Nilde:** He had the Santa Marta. Two years ago, off Mallorca, eight of ours against nine, and in the first quarter of an hour he turned her round and went. We lost two ships that day. My brother was on one of them.

- *I'm sorry.* -> to 3
- *Where is he now?* -> to 4

**3. Nilde:** So am I. It doesn't get me anywhere. Last week a fisherman told me there's a man living under a boat on the beach at Mallorca. He mends nets, and he doesn't sing.

- *You want me to bring him in?* -> to 5

**4. Nilde:** Last week a fisherman told me there's a man living under a boat on the beach at Mallorca. He mends nets, and he doesn't sing.

- *You want me to bring him in?* -> to 5

**5. Nilde:** No. I want to know why. I sailed with Battista. He once went back into a burning ship for a cat. I've hated him for two years, and I've never once believed it.

- *I'll ask him.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** Mallorca, the beach. Don't tell him I sent you. No. Do.

### Step 1: talk, then Battista Renzi (Net-mender)

**Journal:** Two years ago Battista Renzi of the Black Pennant turned his ship round in the middle of a battle and fled. Nilde lost her brother that day. She has heard of a man who lives under a boat on the beach at Mallorca, and wants to know why.

**1. Battista Renzi:** You're wearing the red cloth. I wondered who they'd send. I thought it would be somebody bigger.

- *Nilde sent me.* -> to 3
- *Are you Battista Renzi?* -> to 2

**2. Battista Renzi:** I was. It isn't a name you can do much with at the moment.

- *Nilde sent me.* -> to 3

**3. Battista Renzi:** Then I'll tell it properly. Matteo was a good lad. Is she well? No. Don't tell me.

- *Why did you run?* -> to 4

**4. Battista Renzi:** We had the enemy flagship close. Close enough to read her stores. There was a boat lying behind her, and they were handing down chests. And I knew the boat. I'd seen it that same morning, at our own flagship. Handing down chests.

- *The same boat?* -> to 5

**5. Battista Renzi:** The same boat, the same man standing in it, the same grey coat. Both sides had been paid, that morning, out of one boat. I had sixty people aboard. I thought: what are they going to die for? And I turned her round.

- *And you didn't tell the others?* -> to 6

**6. Battista Renzi:** I signalled. There isn't a flag for it. There isn't a flag for any of that. They thought I'd gone mad, and then there was smoke, and then there was no Santa Caterina.

- *Can you prove any of it?* -> to 7

**7. Battista Renzi:** The boat went down in the end. She lies off this beach, that's why I live here. The one who dives for her now flies a Steel Tooth. I've watched him bring up iron boxes. I've no guns. I've got nets.

- *I have guns.* -> ends the talk, the step is done

**Last words:** Don't do it for me. I still turned round. That stays true, whatever's in the box.

### Step 2: defeat Corsica Steel Tooth Raiding Ship

**Journal:** Battista Renzi fled because he saw both fleets being paid from the same boat. It sank off Mallorca, and a Steel Tooth raider from the Corsican waters has been diving for its chests. If I sink the raider I will have a box.

### Step 3: deliver Iron Pay Box, then Battista Renzi (Net-mender)

**Journal:** The raider had an iron pay box aboard, with a small ring and a bar scratched into the lid. Battista should be there when it is opened.

**1. Battista Renzi:** That's one of them. Would you open it? My hands are cold.

- *There are two lists in it.* -> to 2

**2. Battista Renzi:** Read me the ships. Not the sums, only the ships.

- *The first list is yours.* -> to 3

**3. Battista Renzi:** Santa Marta, Santa Caterina, San Zorzi. Yes. That's us, in the order we lay. And the other?

- *The other is the enemy's.* -> to 4

**4. Battista Renzi:** In the same hand. I haven't been able to sleep for two years, because I thought perhaps I had only been afraid, and had made up the rest. A man does that.

- *You weren't wrong.* -> to 5

**5. Battista Renzi:** I was afraid as well. I want you to tell her both. If you tell her only the one, it's another painted wall.

- *Come to Genoa and tell her yourself.* -> to 6 (the game remembers this)
- *I'll tell her both.* -> to 7

**6. Battista Renzi:** Not yet. If she wants to throw something, she should have the time to choose it. Give her the box first.

- *I'll give her the box.* -> ends the talk, the step is done

**7. Battista Renzi:** Thank you. That's more than there's a flag for.

- *I'll give her the box.* -> ends the talk, the step is done

**Last words:** Her brother laughed at everything, you know. It was tiring. I'd give a great deal to be tired like that.

### Step 4: deliver Iron Pay Box, then Nilde (Quartermaster of the Pennant)

**Journal:** The pay box has two lists in it: both fleets of that day, paid by one hand. Nilde has to hear that Battista was right, and that he was afraid.

**1. Nilde:** You've been gone a while. I cleaned every gun twice. Well?

- *He saw both sides being paid from one boat.* -> to 2
- *He was afraid.* -> to 3

**2. Nilde:** Say that again, slowly. I'm not being stupid, I just want to hear it slowly.

- *It's all in the box. Two lists, one hand.* -> to 4

**3. Nilde:** Everybody's afraid. That's not an answer, that's the weather.

- *He saw both sides being paid from one boat.* -> to 2

**4. Nilde:** Here he is. "Santa Caterina, Matteo Carrega, gunner, two silver." Two silver. He'd have found that funny. He really would have.

- *Battista says he was afraid as well. He wanted you to know both.* -> to 5

**5. Nilde:** Of course he did. Stupid man. Honest, stupid man. He's been sitting under that boat all this time because there wasn't a flag for it.

- *What will you do?* -> to 7
- *He'd come, if you asked him.* -> to 6 (only if the game remembers renzi-asked)

**6. Nilde:** He'd come and stand there like a wet dog, and I'd have to feed him. Yes. All right. But not this week.

- *What will you do now?* -> to 7

**7. Nilde:** First I'm going to scrape that paint off. Then I'm going to sit down for a bit. You can hold the ladder, if you want to do something.

- *I'll hold the ladder.* -> ends the talk, the step is done

**Last words:** A bit to the left. There. Battista Renzi. The B always was crooked.

## 16. The Baltic Winter (side story)

*Needs:* rank Lieutenant. *Pays:* 160 standing, 160,000 silver.

### The offer: Nilde (Quartermaster of the Pennant)

**1. Nilde:** We've got forty people in the snow outside Stockholm. The contract ran out in October, and then the ice came. They can't leave, and nobody has to feed them. Ottavio's sold his silver. Don't tell him you know.

- *What do they need?* -> to 2

**2. Nilde:** Everything. I've got a chest of medicine here, that goes first. Signe leads them. If you ask her how it is, she says "it's all right". She said that when she had an arrow in her.

- *I'll take it to her.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** Stockholm, out past the houses. And look into the pots yourself. Don't ask, look.

### Step 1: deliver Medicine Chest, then Signe (Leader of the Winter Camp)

**Journal:** Forty people of the Black Pennant are stuck in a winter camp outside Stockholm, since their contract ran out and the ice came. Nilde sends medicine. Signe leads the camp, and will say that it's all right.

**1. Signe:** It's all right.

- *I haven't asked anything yet.* -> to 2

**2. Signe:** People do.

- *What's in the pots?* -> to 3

**3. Signe:** Water. And a boot, in the big one. It was a good boot.

- *How long have you had nothing?* -> to 4

**4. Signe:** Nine days. We've told the young ones it's six. They can count, but they're polite.

- *Here's medicine, from Nilde.* -> to 5

**5. Signe:** Good. Three of them have fever. One hasn't any more. We've put him behind the sledge, the ground's too hard. Have you brought anything to eat?

- *I'll get something. How much do you need?* -> to 6

**6. Signe:** Thirty loads of rice would last until the ice breaks. In the town they say that they've got none. They've got eleven ships in the harbour, and they lie low in the water.

- *I'll be back.* -> ends the talk, the step is done

**Last words:** It's all right. Well. It's a bit better than it was.

### Step 2: bring 30 x Rice, then Signe (Leader of the Winter Camp)

**Journal:** Forty people, nine days without food, and a harbour full of merchants who say that they have nothing. Signe needs thirty loads of Rice to last until the ice breaks. Rice is sold in Muscat and Basra. I can bring it in several trips.

**1. Signe:** That's rice.

- *Thirty loads.* -> to 2

**2. Signe:** We've never cooked rice. Jens says that you peel it.

- *You boil it. A long time.* -> to 3

**3. Signe:** Boiling we can do. Boiling's all that we've done. Sit down. You eat first, then I'll know that you aren't being polite as well.

- *(Eat a spoonful.)* -> to 4

**4. Signe:** Good. Now them. Look at that. Nobody's saying anything. That's how you know.

- *Why won't the merchants sell?* -> to 5

**5. Signe:** There's one ship, the Kornblume, full of rye. Paid for. By us, in September. She's been lying out in the sound since then, and her master says that he's waiting for a better word. Somebody has paid him to wait.

- *Somebody wants you to starve?* -> to 6

**6. Signe:** Somebody wants to hire us in the spring. Cheaply. Hungry people sign anything. He sent a man here with a contract. I've still got it. It burned quite well, so I've only got half.

- *I'll fetch your rye.* -> ends the talk, the step is done

**Last words:** Jens is trying to peel one.

### Step 3: board Kornblume

**Journal:** The Kornblume is lying in the sound with rye that the camp paid for in September. Her master has been bribed to wait until they are hungry enough. The rye must stay dry, so I shall go aboard.

### Step 4: talk, then Signe (Leader of the Winter Camp)

**Journal:** The rye is on its way to the camp. Signe should hear it from me, and she has still got half a contract to show.

**1. Signe:** It's all right.

- *Is it?* -> to 2

**2. Signe:** Yes. This time it is. Do you smell that? Bread. We've built an oven out of the sledge. Jens is asleep. He fell asleep with his mouth full, we had to take it out.

- *And the man behind the sledge?* -> to 3

**3. Signe:** Peder. We buried him this morning. The ground's still hard, but on a full stomach you get further down. I said a few words. I said that he was all right.

- *What about the contract?* -> to 4

**4. Signe:** Here. "...at half pay, for the coming war in the spring." There wasn't any war. There still isn't. But the man had already printed the date.

- *May I keep it?* -> to 5

**5. Signe:** Take it. I don't want to own it. And tell Ottavio that we'll all come home. And that he should buy back his silver.

- *How do you know about that?* -> to 6

**6. Signe:** He wrote that he's doing splendidly. He never writes that.

- *I'll tell him.* -> ends the talk, the step is done

**Last words:** Take a loaf with you. It's a bit sledge.

## 17. Old Enemies (side story)

*Needs:* rank Flag Captain. *Pays:* 160 standing, 320,000 silver.

### The offer: Marguerite Dufresne (Mistress of Tortue)

**1. Marguerite Dufresne:** There's an old man sitting in Antoinette's tavern, and he's scaring my customers off. He isn't doing anything. He just looks out of the window as if it owed him something.

- *Who is he?* -> to 2

**2. Marguerite Dufresne:** Tobias Crane. If you're under forty then you've never heard of him, and if you're over forty then you've just put your drink down. He's got a wish. I've told him that I don't do wishes. But you've got a kind face, somebody has to say it.

- *I'll talk to him.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** Antoinette's. By the window. Don't call him "grandfather". The last one did that.

### Step 1: talk, then Tobias Crane (Retired Pirate)

**Journal:** Tobias Crane, once the terror of the Caribbean, is sitting in Antoinette's tavern on Tortue, and he has a wish that Dufresne will not fulfil for him.

**1. Tobias Crane:** You're in my view. It isn't much of one, but I've grown used to it.

- *Dufresne says you want something.* -> to 2

**2. Tobias Crane:** How old do you take me for? Don't be polite. I'm seventy-eight. Forty years at sea, thirty-one ships, and I never sank one that couldn't shoot back. And now I'm to die of a cough. In a bed. With a priest who's got cold hands.

- *What do you want instead?* -> to 3

**3. Tobias Crane:** One fight. An honest one. With somebody who doesn't let me win. I've asked four captains. Two of them laughed, one of them cried, and the fourth said yes, and I could see that he was going to aim past me.

- *You want me to kill you?* -> to 4

**4. Tobias Crane:** I want you to try! That's a difference. I might still surprise you. She's called the Merry Widow, she's as old as I am, and she still steers like a girl. But some whelps have settled in our old bay, and I can't get her out past them.

- *I'll clear the bay.* -> ends the talk, the step is done

**Last words:** You didn't say "you shouldn't do that at your age". Everybody says that. As if one could do it at any other.

### Step 2: defeat 4 x Bay Raider

**Journal:** Tobias Crane wants one last honest fight, against somebody who won't let him win. First I have to drive four raiders out of the bay where his ship, the Merry Widow, is lying.

### Step 3: board Merry Widow

**Journal:** The bay is clear. The Merry Widow has put to sea with an old man at the wheel and six others who are hardly younger. He wants an honest fight. I am going to give it to him, and I shall go across to his deck.

### Step 4: talk, then Tobias Crane (Retired Pirate)

**Journal:** I took the Merry Widow. It was close. When his sword was lying on the planks, Tobias Crane laughed until he coughed. He is back in Antoinette's tavern, by the window.

**1. Tobias Crane:** You aimed at me.

- *You asked me to.* -> to 2

**2. Tobias Crane:** You took my mizzen off! Did you see that? I built that mizzen. And I had you, by the ladder, for a moment there I had you. Admit it.

- *You had me. By the ladder.* -> to 3

**3. Tobias Crane:** I had you by the ladder. Antoinette! By the ladder, I had this one! She doesn't believe me. She will, though, you've got to tell her. You've got the bandage.

- *Why did you put the sword down?* -> to 4

**4. Tobias Crane:** It fell. No. You won't be fobbed off, will you? I put it down. I saw that you'd got your guard up, and I thought: that's a good one. That's how it's done. And I didn't want to break that for the sake of a cough.

- *And now?* -> to 5

**5. Tobias Crane:** Now I'm tired. It's a good kind. The Widow's yours, but nobody can sail her, so leave her in the bay. I'll go down in the evenings and complain about the mizzen. And if it's the bed after all, well. I'll have something to tell the priest. That'll warm his hands.

- *I'll come by.* -> ends the talk, the step is done

**Last words:** By the ladder. Say it once more, on your way out. Loudly.

## What the people say when there is nothing to do

### Ottavio Morosco, Captain-General

- *Not a member:* We fight for money, and we write down for whom, against whom and until when. If you're after glory, that's further along, by the church.
- *Powder Hand:* Powder Hand. Walk. Don't run.
- *Boarder:* Boarder. How are your knees? Enjoy them.
- *Gun Captain:* Gun Captain. If you find out whose war it is, tell me first. And then the others, but me first.
- *Ensign:* Ensign. You're standing straight. It's making me nervous, sit down.
- *Lieutenant:* Lieutenant. The soup's on. It's an order, more or less.
- *Shipmaster:* Shipmaster. Is that the hat? Hm. It's a hat.
- *Flag Captain:* Flag Captain. I've had the lamp by the door filled. You're the last one now.
- *after Quint's Harbour (2/2):* I've reached the end of the third column. It took me nine nights. I'd like to talk about something else, please. Anything.
- *Captain-General:* Captain-General. No, don't look round. That's you. Is there soup?

### Nilde, Quartermaster of the Pennant

- *Not a member:* Don't touch the guns. If you want to join, ask Ottavio. If you want to leave, the door's behind you. If you want to help, hold this.
- *Powder Hand:* Is it itching? It's supposed to. The one before you scorched it, that's the bit under the arm.
- *after Powder Money (4/4):* You look for sand in the powder now, before you load? Good. So does everybody. Pippo's eyebrows have grown back. One of them.
- *after The Coward's Ship (4/4):* The B is still crooked. I look at it every day. Leave it like that.
- *if the game remembers renzi-asked:* He came. He stood there like a wet dog, exactly as I said. I gave him soup. We haven't talked. We've cleaned eleven guns.
- *after The Northern Line:* Nobody went. I've carved it into gun four. Small. You have to know where.
- *Captain-General:* Captain-General? You're standing on my rag.

### Berto, Coast Watch

- *Not a member:* Blankets? No? Then you're only passing through.
- *Gun Captain:* They've come! The blankets! They're wool. Do you know how wool scratches?
- *after Quint's Harbour (2/2):* I saw the lights, and I wrote about them. Me. Without one word about blankets. I hope that was noticed.

### Hasan Reis, Master of the Algiers House

- *Not a member:* Tea first. After that we may find out who we are.
- *after Hasan's Terms (3/3):* Mint today. You take it without sugar. I have noticed.
- *if the game remembers war-signed:* One of the families has asked whether you would eat with them. You should go. It will be hard, and there will be fish.
- *if the game remembers war-refused:* The small boat with your name has caught her first fish. It was also small. They have framed the tail.

### Marguerite Dufresne, Mistress of Tortue

- *Not a member:* Three rules. If you don't know them, you've broken one already.
- *after Tortue Rules (1/2):* Never seen you before. What are you drinking?
- *after Three Houses, One Table (3/3):* Four rules. The fourth's from you, so you pay for the first round.

### Battista Renzi, Net-mender

- *Not a member:* The boat leaks a bit, on the left. Sit on the right.
- *after The Coward's Ship (4/4):* Nilde's written. It's two words. "Not yet." I've read it quite often. There's a "yet" in it.
- *if the game remembers renzi-asked:* Nilde's written. It's two words. "Come. Eat." I've mended the same net three times today.

### Gennaro, Warder

- *Not a member:* Letter? No letter, no visit. I don't make the rules, I only sleep badly over them.

### Signe, Leader of the Winter Camp

- *Not a member:* It's all right.
- *after The Baltic Winter (4/4):* It really is. Have some bread.

### Tobias Crane, Retired Pirate

- *Not a member:* You're standing in my view.
- *after Old Enemies (4/4):* By the ladder! Did I tell you about the ladder? Sit down.

### A Gentleman in Grey, Agent

- *Not a member:* Not today, thank you. I am waiting for somebody who is worth it.

### Lazaro Quint, Paymaster

- *Not a member:* Take a number, please. Oh. It is you. Then not.
