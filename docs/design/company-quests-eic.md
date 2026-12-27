# East India Company: all quest texts

Made by `tools/company_quest_texts.py` from `data/game/company-quests.json` and `companies.json`: change the texts there.

How to read it: each numbered line is one page of the conversation window. The lines in italics are the player's answers,
with the page they lead to. A question that has been asked is not offered again. A quest that waits for something is in
the game's data and switched off until that is built.

## 1. A Clean Hand

*Needs:* Eloquence 10. *Pays:* 30 standing, 3,000 silver, rank 1: **Apprentice Clerk** and its outfit.

### The offer: Amira Haddad (Company Agent)

**1. Amira Haddad:** You have walked past my awning twice. Either you are lost or you want work. Lost costs nothing.

- *What kind of work?* -> to 3
- *Who are you?* -> to 2
- *Just lost.* -> leaves

**2. Amira Haddad:** Amira Haddad. I buy for the East India Company, which sits in London and complains about my prices. It always needs people it can send somewhere and see again.

- *What kind of work?* -> to 3
- *Good luck with that.* -> leaves

**3. Amira Haddad:** One letter. To Honor Whitlock, the Governor, into her own hand, at the Company's house in London. The letter is worth nothing. I mention it so you needn't look.

- *Then why seal it?* -> to 4
- *I'll take it.* -> takes the quest
- *Not today.* -> leaves

**4. Amira Haddad:** Because wax is cheap, and what people do about wax is not.

- *I'll take it.* -> takes the quest
- *Not today.* -> leaves

**When the skill is still too low:** You have an honest face and nothing to say with it. Learn to haggle a little, then come back and annoy me.

**Asked again before it is done:** London is that way. The letter has not become more valuable.

### Step 1: deliver Sealed Letter to London, then Honor Whitlock (Governor at East India House)

**Journal:** Amira Haddad of the East India Company gave me a sealed letter for Governor Whitlock in London. She says it is worth nothing, and watched me while she said it.

**1. Honor Whitlock:** From Amira. The seal is whole, but seals can be mended. Did you open it?

- *No.* -> to 2 (the game remembers this)
- *I held it up to the light.* -> to 3 (the game remembers this)
- *Yes.* -> to 4 (the game remembers this)

**2. Honor Whitlock:** Good. You would have been disappointed. It is a blank sheet. Amira sends me one whenever she finds somebody.

- *And what has she found?* -> to 5

**3. Honor Whitlock:** And saw nothing, because there is nothing. It is a blank sheet. Most people don't mention the light.

- *What happens now?* -> to 5

**4. Honor Whitlock:** Then you know it is a blank sheet, and you mended the wax well enough to lie about it. You didn't. I can work with that.

- *What happens now?* -> to 5

**5. Honor Whitlock:** This is the Company's book. Your name goes there, under people who are mostly rich or dead. You begin as an Apprentice Clerk. The work is dull until it isn't.

- *What does the Company want from me?* -> to 6
- *Where do I sign?* -> ends the talk, the step is done
- *Let me think about it.* -> leaves

**6. Honor Whitlock:** Honest weights, and sums that agree. You would think that was easy.

- *Where do I sign?* -> ends the talk, the step is done
- *Let me think about it.* -> leaves

**Last words:** There. Blot it. Your coat is ready.

## 2. Short Weight

*Needs:* rank Apprentice Clerk. *Pays:* 40 standing, 8,000 silver.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** In spring the Company paid for three hundred bags of pepper out of Bombay. The ship was the Constance. We have the bill, the receipt and a very good signature. We do not have the pepper.

- *Did she sink?* -> to 2
- *What shall I do?* -> to 3
- *Not now.* -> leaves

**2. Honor Whitlock:** So I am told. By letter, by three people, in the same words. I should like to hear it in different ones.

- *What shall I do?* -> to 3

**3. Honor Whitlock:** Ask at the market, the harbour and the tavern. Ask like an apprentice who was sent for a stupid reason. People correct apprentices. They do not correct governors.

- *I'll ask.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** The market, the harbour, the tavern. In that order, or people will say you drink.

### Step 1: talk, then Tristram (Trader)

**Journal:** Three hundred bags of pepper were paid for and never reached the Company. The ship was the Constance. I am to ask around like someone who doesn't matter, and begin with Tristram, the Trader in London.

**1. Tristram:** Pepper? Don't say that so loudly, it brings buyers. I have had none since spring.

- *Would you know if some had landed?* -> to 2
- *Did you hear about the Constance?* -> to 3

**2. Tristram:** Three hundred bags? My price would have gone through the floor, and I would be down there with it. Nobody in London has sold a peppercorn of that.

- *Did you hear about the Constance?* -> to 3
- *Who would know more?* -> to 4

**3. Tristram:** Lost, they say. But it's odd. A ship goes down, pepper goes up, and some clever man has always bought the week before. This time nobody had. I looked. It was going to be me.

- *Would you know if some had landed?* -> to 2
- *Who would know more?* -> to 4

**4. Tristram:** Nathaniel, down at the docks. He writes down every ship that comes in. I believe it is his only pleasure.

- *Thank you.* -> ends the talk, the step is done

**Last words:** If you find that pepper, you never met me. Unless it's cheap.

### Step 2: talk, then Nathaniel (Dockmaster)

**Journal:** Tristram saw no pepper, and nobody bought any ahead of the loss. Nathaniel, the Dockmaster in London, writes down every ship that comes in.

**1. Nathaniel:** The Constance. Aye. Lost in March, off the Cape, all hands. That's what the paper says.

- *And what do you say?* -> to 3
- *You don't believe the paper?* -> to 2

**2. Nathaniel:** I believe water. Paper floats, that's all I'll give it.

- *Then what did the water say?* -> to 3

**3. Nathaniel:** She came up on the night tide, ninth of April. No lantern. No pilot. And high, high as a cork. A ship with three hundred bags in her doesn't ride like that.

- *She was empty?* -> to 4

**4. Nathaniel:** Empty, or the rats were very hungry. Gone before the ebb. I put it in my harbour book. Hour, tide and draught.

- *May I see the book?* -> to 5

**5. Nathaniel:** I'd like to see it myself. My clerk lost it at cards that same week, and his place with it. Ask Ellen at the tavern. It was her table.

- *I'll ask her.* -> ends the talk, the step is done

**Last words:** Mind the third step. It's been going since Tuesday.

### Step 3: talk, then Ellen (Tavern Keeper)

**Journal:** A ship lost in March came up the river in April, at night and riding high. Nathaniel wrote it in his harbour book, and his clerk lost the book at cards in the London tavern. Ellen keeps the tavern.

**1. Ellen:** If it's about the harbour book, love, you're the second. If it's about supper, you're late.

- *Who was the first?* -> to 2
- *Do you still have the book?* -> to 4

**2. Ellen:** A gentleman's servant. Clean boots. He offered ten times what a book is worth, so I knew it was worth more.

- *What did you tell him?* -> to 3
- *Do you still have the book?* -> to 4

**3. Ellen:** That he'd brought mud in. He looked at his boots for quite a while.

- *Do you still have the book?* -> to 4

**4. Ellen:** Never did. The man who won it was a Greek, with no use at all for tides. He owed Theodora for a winter's wine. She keeps the tavern in Athens, and she takes anything with a cover.

- *Thank you, Ellen.* -> ends the talk, the step is done

**Last words:** Then shut the door behind you, love. You've let the cold in.

### Step 4: talk, then Honor Whitlock (Governor at East India House)

**Journal:** The harbour book went to Athens to pay for wine, and a servant in clean boots is looking for it too. Governor Whitlock should hear this from me, and nobody else should.

**1. Honor Whitlock:** Well? Different words, I hope.

- *The Constance came back. Empty.* -> to 2
- *Somebody else wants the harbour book.* -> to 3

**2. Honor Whitlock:** Lost in March, home in April. When the scale says one thing and the bag another, we call it short weight. I have not seen it done with a whole ship before.

- *Somebody else wants the harbour book.* -> to 3
- *What now?* -> to 4

**3. Honor Whitlock:** Clean boots in a harbour tavern. That is not a sailor. That is somebody's household.

- *The Constance came back. Empty.* -> to 2
- *What now?* -> to 4

**4. Honor Whitlock:** Now you say nothing of it in this room. Least of all to anyone who smiles while he asks.

- *I understand.* -> ends the talk, the step is done

**Last words:** You did better than three letters. They cost me more, too.

## 3. The Second Ledger

*Needs:* Eloquence 20, Voyage 5, rank Apprentice Clerk. *Pays:* 60 standing, 14,000 silver, rank 2: **Writer** and its outfit.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** Nathaniel's harbour book is in Athens, paying somebody's wine bill. I want it on this desk.

- *What may it cost?* -> to 2
- *And the man with the clean boots?* -> to 3
- *Not now.* -> leaves

**2. Honor Whitlock:** Two thousand silver. Theodora will ask for three and tell you about her roof. You pay, and the Company pays you back when I have the book.

- *And the man with the clean boots?* -> to 3
- *I'll fetch it.* -> takes the quest
- *Not now.* -> leaves

**3. Honor Whitlock:** His master owns maps. So don't stop to admire Athens.

- *What may it cost?* -> to 2
- *I'll fetch it.* -> takes the quest
- *Not now.* -> leaves

**When the skill is still too low:** Not yet. Theodora would sell you the roof.

**Asked again before it is done:** Athens. The tavern. A book. I can write it down for you, but then there would be two.

### Step 1: talk, then Theodora (Tavern Keeper)

**Journal:** I am to buy back the harbour book from Theodora, who keeps the tavern in Athens. It may cost 2,000 silver. I pay now and the Company pays later. Someone with clean boots is after it as well.

**Without the money:** Come back when you have two thousand on you. My roof will wait. It has practice.

**1. Theodora:** A book! I have a cellar full of men who cannot pay, and this one asks for a book. That book holds up my window.

- *Two thousand for it.* -> to 5
- *What is it worth to you?* -> to 2
- *Has anybody else asked for it?* -> to 3

**2. Theodora:** Three thousand. It is the roof, you see. It leaks. And only ever on the good wine.

- *Two thousand.* -> to 5
- *Has anybody else asked for it?* -> to 3

**3. Theodora:** Yesterday, a man with beautiful boots. He told me it was stolen. I said, everything here is stolen, sit, drink. He did not drink. I do not sell to people who do not drink.

- *Two thousand for it.* -> to 5
- *I'll have a cup, then.* -> to 4

**4. Theodora:** Ah! You see? Now we are doing business. Two thousand, and the cup is a present.

- *Two thousand it is.* -> to 5

**5. Theodora:** Two thousand. You have been talking to the English. Take it, but look inside first. Page after page from a man who loves the tide. And then one page from a man who has never got his feet wet.

- *Here is your money.* -> ends the talk, the step is done
- *I'll come back.* -> leaves

**Last words:** Now I need a new book for the window. Do they write long ones in London?

### Step 2: deliver Harbour Book, then Honor Whitlock (Governor at East India House)

**Journal:** I have the harbour book, and two hands wrote in it. Governor Whitlock wants it on her desk.

**1. Honor Whitlock:** Put it down. Open it at April.

- *There are two hands in it.* -> to 2

**2. Honor Whitlock:** So there are. Nathaniel writes as if he were hauling a rope. This is somebody who was taught.

- *What does the second hand say?* -> to 3

**3. Honor Whitlock:** "Constance, of London, lost with all hands." Squeezed in over the ninth of April. In good blue-black ink. Nathaniel makes his own, from soot.

- *Who uses ink like that?* -> to 4

**4. Honor Whitlock:** We do. There is a pot of it on every desk in this room.

- *Then it was one of us.* -> to 5
- *Shall I ask who?* -> to 6

**5. Honor Whitlock:** It was somebody who can reach a desk. I am fond of this room, so I shall say no more than that. Neither will you.

- *What happens now?* -> to 7

**6. Honor Whitlock:** No. Whoever asks first gets told a story, and it will be a good one. We wait until we can check it.

- *What happens now?* -> to 7

**7. Honor Whitlock:** Now you are a Writer. In this Company that means somebody who knows what not to write down.

- *Thank you, Governor.* -> ends the talk, the step is done

**Last words:** Your two thousand is in the purse, with the rest. Count it. I would.

## 4. Your First Venture

*Needs:* Eloquence 30, Voyage 10, rank Writer. *Pays:* 70 standing, 20,000 silver, rank 3: **Supercargo** and its outfit.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** You have carried my letters and my suspicions. Now carry something that can break.

- *What is it?* -> to 2
- *Not now.* -> leaves

**2. Honor Whitlock:** Tableware. Twenty cases. Buy them, sail them to Istanbul and sell them to Ahmed, the Trader there, for more than you gave.

- *With whose money?* -> to 3
- *And if I make a loss?* -> to 4
- *Consider it done.* -> takes the quest
- *Not now.* -> leaves

**3. Honor Whitlock:** Yours. People are careful with their own. The Company lends you its name, which is worth more, and I want it back clean.

- *And if I make a loss?* -> to 4
- *Consider it done.* -> takes the quest
- *Not now.* -> leaves

**4. Honor Whitlock:** Then buy again and do better. This Company was founded by people who had made a loss once and disliked it.

- *With whose money?* -> to 3
- *Consider it done.* -> takes the quest
- *Not now.* -> leaves

**When the skill is still too low:** Not yet. Ahmed would have the plates, and your coat.

**Asked again before it is done:** Twenty cases of plates, Istanbul, a profit. The order matters.

### Step 1: sell 20 x Tableware at a profit, then Ahmed (Trader)

**Journal:** My first venture with my own money: buy twenty cases of Tableware and sell them to Ahmed, the Trader in Istanbul, for more than I paid. Tristram in London has them on his shelf. With a small hold I need two trips.

### Step 2: talk, then Amira Haddad (Company Agent)

**Journal:** The plates are sold, and at a profit. Amira Haddad will want the figures. Her camp is outside Istanbul, by the river.

**1. Amira Haddad:** Twenty cases, and not a chip. Ahmed says you robbed him. He says it of everybody, but today he meant it.

- *Is that good?* -> to 2
- *Did the Constance ever call here?* -> to 3

**2. Amira Haddad:** It is the kindest thing he has ever said about the Company.

- *Did the Constance ever call here?* -> to 3
- *Is there anything else?* -> to 4

**3. Amira Haddad:** No. But there is a man who buys from captains who would rather not be seen in London. A Dutchman. He keeps the best table in Amsterdam. I did not say so, and you are not hungry yet.

- *Is there anything else?* -> to 4

**4. Amira Haddad:** This. From Whitlock, sealed. And this one is not blank.

- *What does it say?* -> to 5

**5. Amira Haddad:** That you are a Supercargo. You answer for everything aboard a ship that isn't the ship. They will blame you for the weather. Congratulations.

- *I'll take the blame.* -> ends the talk, the step is done

**Last words:** Your coat. Mind the sleeves near the fire. The last one did not.

## 5. The Amsterdam Table

*Needs:* Eloquence 35, Voyage 15, rank Supercargo. *Pays:* 70 standing, 40,000 silver.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** You are invited to dinner. In Amsterdam, with Dirk van Almonde of the Dutch company. He writes that he has heard of you. I should like to know from whom.

- *Is he dangerous?* -> to 2
- *What do you want to know from him?* -> to 3

**2. Honor Whitlock:** He is polite. In thirty years I have never caught him in a lie, and I have looked. It makes one uneasy.

- *What do you want to know from him?* -> to 3

**3. Honor Whitlock:** He sells pepper. If three hundred bags had come up anywhere, he would have smelled them. Eat what you are given, praise the second course, and look at the room. He puts things out for guests to notice.

- *I'll go.* -> takes the quest
- *I'm not hungry yet.* -> leaves

**When the skill is still too low:** Not yet. He would have the whole story out of you before the soup, and thank you for it.

**Asked again before it is done:** Amsterdam. Dinner. One does not keep a Dutchman waiting, he writes it down.

### Step 1: talk, then Dirk van Almonde (Merchant of the Dutch Company)

**Journal:** Dirk van Almonde of the Dutch company has invited me to his table in Amsterdam. Governor Whitlock wants to know what he knows about the missing pepper. I am to eat, listen and look at the room.

**1. Dirk van Almonde:** You are punctual. Forgive me, I had a small bet with my cook. Please sit. I shall be blunt, if you allow it. In my house one asks first and is blunt afterwards.

- *Then I'll be blunt too. That tea chest has our number on it.* -> to 2
- *That ship model has two names on the stern.* -> to 3
- *Why is there a pin in Cape Town on your map?* -> to 4

**2. Dirk van Almonde:** It has. I bought it in May, with the tea in it, at a fair price. The captain was in a hurry. Honest men are seldom in a hurry with tea.

- *That ship model has two names on the stern.* -> to 3
- *Why is there a pin in Cape Town on your map?* -> to 4
- *Who was the captain?* -> to 5

**3. Dirk van Almonde:** My nephew carves what he sees in the harbour. He saw a ship with one name in fresh paint, and another underneath, where the sun fell from the side. He is seven. He thought it was funny.

- *That tea chest has our number on it.* -> to 2
- *Why is there a pin in Cape Town on your map?* -> to 4
- *What were the names?* -> to 5

**4. Dirk van Almonde:** Because the captain paid his harbour dues here with money from the Cape. New money. I put in a pin when something puzzles me. When I understand it I take the pin out. You see that it is still there.

- *That tea chest has our number on it.* -> to 2
- *That ship model has two names on the stern.* -> to 3
- *Who was the captain?* -> to 5

**5. Dirk van Almonde:** He called himself Crowe, and the ship the Halcyon. The name below it was the Constance. I do not know where your pepper is. I tell you so because you will ask, and because it vexes me.

- *Why tell me at all?* -> to 6

**6. Dirk van Almonde:** We are rivals, your company and I. I wish to beat you. I cannot beat somebody who is being robbed, it would mean nothing. Now try the fish. My cook has a bet as well.

- *The fish is excellent.* -> ends the talk, the step is done

**Last words:** Give the Governor my respects. And tell her that whoever does this knows her desk. She will not like hearing it from me, so let it come from you.

### Step 2: talk, then Honor Whitlock (Governor at East India House)

**Journal:** The Constance sails as the Halcyon now, under a captain named Crowe. Van Almonde does not know where the pepper is, and believes that somebody close to Governor Whitlock's desk is behind it.

**1. Honor Whitlock:** You have eaten well. It shows in people, for about a week. What did it cost us?

- *Nothing. He told me the truth.* -> to 2

**2. Honor Whitlock:** How expensive.

- *The Constance sails as the Halcyon.* -> to 3
- *He says it's somebody who knows your desk.* -> to 4

**3. Honor Whitlock:** So she was given a new name before the old one was cold. Somebody had to supply the papers for that. One cannot buy them in a harbour. One has to sit down and write them.

- *He says it's somebody who knows your desk.* -> to 4

**4. Honor Whitlock:** Does he. Well. I have thought so since the ink. It is a different thing to hear it from outside, that is all. It has a draught in it.

- *What shall we do?* -> to 5

**5. Honor Whitlock:** Find the ship. A man can deny a letter. It is much harder to deny a ship.

- *I'll find her.* -> ends the talk, the step is done

**Last words:** Did he offer you the fish? He offered me the fish, thirty years ago. I still think of it.

## 6. The Ship That Sank Twice

*Needs:* Eloquence 40, Voyage 20, rank Supercargo. *Pays:* 70 standing, 60,000 silver, rank 4: **Factor** and its outfit.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** The Halcyon was seen in the Channel, sailing for the coast of Portugal with nothing much aboard. I want her. I do not want her at the bottom.

- *By boarding, then.* -> to 2

**2. Honor Whitlock:** The Constance has already sunk once, on paper. If you sink her again, somebody in this city will sleep very well. I want him to lie awake.

- *What should I look for?* -> to 3
- *I'll bring her up.* -> takes the quest
- *I need time.* -> leaves

**3. Honor Whitlock:** A ship does not know that she has been renamed. Somewhere aboard, something will have forgotten to lie.

- *I'll bring her up.* -> takes the quest
- *I need time.* -> leaves

**When the skill is still too low:** You are not ready to go aboard her, and she only sinks well once more. Come back a little harder to surprise.

**Asked again before it is done:** The Halcyon. In one piece. I realise it is the more difficult way, that is why I am asking you.

### Step 1: board Halcyon

**Journal:** The Halcyon has been seen at sea. Governor Whitlock wants her taken by boarding, not by gunfire. A man can deny a letter, but not a ship. For that my ship needs a grappling hook from a shipyard, and I need the stunt Grappling (Sea Battle 2).

### Step 2: talk, then Silas Crowe (Captain of the Halcyon)

**Journal:** The deck is ours. Her captain, Crowe, has locked himself into the cabin. The bell in there has a rough place where a name was. Something aboard will have forgotten to lie.

**1. Silas Crowe:** Easy, now. Easy. I'm a merchant captain. The Halcyon, of Hamburg, four years old. I've got papers for every plank of her.

- *Your bell has been filed.* -> to 2
- *Four years old? Look up at that beam.* -> to 3

**2. Silas Crowe:** Bells crack. You file them. Anybody knows that who's been to sea longer than you.

- *Then look up at that beam.* -> to 3

**3. Silas Crowe:** What about the beam?

- *The carpenter's mark. A ship, a star, and a C.* -> to 4

**4. Silas Crowe:** He would. Old Harker, he signs everything. He'd sign a coffin. All right. All right! She was the Constance. I was the mate. I'm not the one you want.

- *Who gave the orders?* -> to 6
- *What happened to the captain?* -> to 5

**5. Silas Crowe:** Thorne? Fever. At the Cape. It was fever, ask anybody. I mean, don't ask anybody. He'd opened something he shouldn't have, and he wouldn't sail on. And then he had a fever.

- *Who gave you your orders?* -> to 6

**6. Silas Crowe:** They came by letter. Always the seal, never a name. New papers, a new name, go up to London by night, load, and be gone by the ebb. I never asked what I loaded. It was heavy and it rang.

- *It rang?* -> to 7

**7. Silas Crowe:** Like a church a long way off. Listen, I've been helpful, haven't I? You'll say I was helpful?

- *I'll say what you said.* -> ends the talk, the step is done

**Last words:** At the Cape they put his things in the ground. The crew did, not me. Out in the suburb, they wouldn't tell me where. They stopped talking to me after that.

### Step 3: talk, then Honor Whitlock (Governor at East India House)

**Journal:** The Halcyon is the Constance. Her captain, John Thorne, died at the Cape after he had opened something. The mate took over by letter, and every letter had the Company's seal. Governor Whitlock must hear it.

**1. Honor Whitlock:** They tell me there is a ship on the river with a beam that has a better memory than her captain.

- *The orders came with the Company's seal.* -> to 3
- *Captain Thorne is dead.* -> to 2

**2. Honor Whitlock:** I know that he is dead. I signed the letter to his wife. I wrote that he was lost with his ship. I even thought it was well put.

- *The orders came with the Company's seal.* -> to 3

**3. Honor Whitlock:** There are three seals. One is on my finger, one is in the vault, and one is used for the daily letters. Everybody in this room has held that one.

- *What did Thorne open?* -> to 4

**4. Honor Whitlock:** That is the question. He was a careful man. He wrote everything down, he drove my clerks mad with it. If his things are in the ground at the Cape, then so is his log.

- *I'll go to the Cape.* -> to 5

**5. Honor Whitlock:** You will need a better coat for it, and a better title. They do not dig for Supercargoes. You are a Factor now. You act for the Company where I am not there to stop you.

- *I'll try not to need stopping.* -> ends the talk, the step is done

**Last words:** John Thorne. He used to bring me shells. Dreadful things. I have eleven of them.

## 7. Cape Waters

*Needs:* Eloquence 50, Voyage 25, rank Factor. *Pays:* 80 standing, 80,000 silver, rank 5: **Senior Factor** and its outfit.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** The Dockmaster at Cape Town is called Daniel. His harbour buried one of our captains, and nobody wrote to tell me. I should like to know whether that was manners or fear.

- *What if he won't talk?* -> to 2
- *I'll ask him.* -> takes the quest
- *Later.* -> leaves

**2. Honor Whitlock:** Then be quiet as well, and stay. Most people cannot bear a silent person for longer than it takes to drink a cup of tea.

- *I'll ask him.* -> takes the quest
- *Later.* -> leaves

**When the skill is still too low:** It is a long way to the Cape, and one should arrive there as somebody they cannot send home again. A little more practice.

**Asked again before it is done:** Daniel, the Dockmaster, at Cape Town. Take the time you need. I have waited since spring.

### Step 1: talk, then Daniel (Dockmaster)

**Journal:** Captain Thorne died at the Cape. Daniel, the Dockmaster in Cape Town, must have known, and wrote to nobody. I am to find out why.

**1. Daniel:** I don't discuss dead men on the quay. Bad for trade, and the wind carries.

- *(Say nothing.)* -> to 3
- *Captain Thorne of the Constance.* -> to 2

**2. Daniel:** I heard you. So did half the harbour.

- *(Say nothing.)* -> to 3

**3. Daniel:** You can stand there as long as you like. I've got ships to see to. I have. In a minute.

- *(Still say nothing.)* -> to 4

**4. Daniel:** Fourteenth of January. There, are you happy? They carried him off her at noon and said it was fever. I've seen fever. Fever doesn't have boot marks.

- *Why didn't you write to London?* -> to 5

**5. Daniel:** I did! I wrote the same night. And I got an answer, with a fine seal on it, that said the Company knew all about it, and that my post here was a good one, and how long did I hope to keep it.

- *Who signed it?* -> to 6
- *Where is he buried?* -> to 7

**6. Daniel:** Nobody signed it. I noticed that. I've got five children, so I noticed it quietly.

- *Where is he buried?* -> to 7

**7. Daniel:** In the churchyard, with no stone. But his things, no. His crew took them out to the suburb by night, by the big rock with the split in it. They'd sworn him something. I followed them with no lantern. I'm not proud of it.

- *Thank you, Daniel.* -> ends the talk, the step is done

**Last words:** If you write that down, write that I wrote. Only that. I did write.

### Step 2: dig up Thorne's Sea Chest

**Journal:** Daniel saw Thorne's crew bury the captain's things in the Cape Town suburb, by a rock with a split in it. They had sworn him something. On the spot I use Explore.

### Step 3: deliver Thorne's Sea Chest, then Honor Whitlock (Governor at East India House)

**Journal:** Thorne's sea chest was in the ground: his log, a child's drawing of a ship, and a brass weight, polished like silver. The weight is hollow. Governor Whitlock should see all of it.

**1. Honor Whitlock:** His log. Read me the last page. I have mislaid my glasses.

- *"Opened chest nine. It isn't silver."* -> to 2

**2. Honor Whitlock:** Go on.

- *"Sixty chests for Bombay. I've opened four. Brass, and hollow."* -> to 4
- *Your glasses are on your desk.* -> to 3

**3. Honor Whitlock:** I know where they are. Go on.

- *"Sixty chests for Bombay. I've opened four. Brass, and hollow."* -> to 4

**4. Honor Whitlock:** I saw those chests go aboard. I stood there in the rain with my hat on and watched the Company's silver leave. I counted sixty. I was so pleased that it was sixty.

- *There's more. The hold wasn't empty on the way back.* -> to 5

**5. Honor Whitlock:** Read it.

- *"In Bombay they loaded guns. Not for us. I won't carry them."* -> to 6

**6. Honor Whitlock:** And then he had a fever. Yes. So the silver never went out, the pepper never came home, and in between somebody used my ship to sell guns. That is not theft. That is a business.

- *And the drawing?* -> to 7

**7. Honor Whitlock:** That is not evidence. That belongs to his wife. Her name is Ruth. Will you see to that? You are a Senior Factor. I should do it, and I find that I would rather send somebody better.

- *I'll see to it.* -> ends the talk, the step is done

**Last words:** Leave the weight with me. I want something on this desk that I can throw.

## 8. Ramchand's Price

*Needs:* Eloquence 52, Voyage 26, rank Senior Factor. *Pays:* 80 standing, 80,000 silver.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** Guns were loaded in Bombay, so somebody in Bombay saw it. Ramchand Seth sees everything there. He was our broker for nineteen years, and then he stopped answering my letters.

- *Why did he stop?* -> to 2
- *I'll ask him.* -> takes the quest
- *Not now.* -> leaves

**2. Honor Whitlock:** I have asked him that, in four letters. You see the difficulty.

- *I'll ask him in person.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** Bombay. Ramchand Seth. I have written ahead, which means he does not know.

### Step 1: talk, then Ramchand Seth (Broker)

**Journal:** Ramchand Seth in Bombay was the Company's broker for nineteen years and then fell silent. If anybody saw who bought the guns, it was he.

**1. Ramchand Seth:** Welcome. You have come from London. It is the ninth time that somebody has come from London. I keep a book of it. In what matter do they send you?

- *Who bought the guns from the Constance?* -> to 2
- *Why don't you answer the Governor's letters?* -> to 3

**2. Ramchand Seth:** I know his name. I know the day, and what he paid. But I do not do business with a house that has a debt open with me.

- *What debt?* -> to 4

**3. Ramchand Seth:** I answered all of them. Here are the copies. If they did not reach her table, then you should ask who empties her basket.

- *Then tell me who bought the guns.* -> to 2
- *What do we owe you?* -> to 4

**4. Ramchand Seth:** It is not silver. In the year of the drought your factor came to me at night. His people had nothing to eat. We lent him rice, twelve sacks, one from each lane of this quarter. He gave his word that it would come back as rice.

- *And it didn't?* -> to 5

**5. Ramchand Seth:** Your company sent silver. It was more than the rice was worth, and a letter with it that said so. The next year was dry again, and we had silver. Do you see? One cannot cook it.

- *Twelve sacks of rice.* -> to 6

**6. Ramchand Seth:** One for each lane. It has been twelve years. It would be late, but it would be rice.

- *You'll have it.* -> ends the talk, the step is done

**Last words:** I shall write in my book that you came, and what you said. Next to it I leave a space.

### Step 2: bring 12 x Rice, then Ramchand Seth (Broker)

**Journal:** In a year of drought twelve lanes of Bombay each lent the Company a sack of rice. The Company paid back in silver, and the next year they went hungry with it. Seth wants twelve sacks of Rice. Rice is sold in Muscat and Basra.

**1. Ramchand Seth:** You carried them yourself. My neighbours have been watching you from the roof. They have already begun to argue about whose sack is whose.

- *Twelve sacks. One for each lane.* -> to 2

**2. Ramchand Seth:** There is a woman in the fourth lane who gave the last she had. She is very old now. She told me every year, they will bring it, and every year I told her, no, grandmother, they are a company.

- *She was right.* -> to 3

**3. Ramchand Seth:** She was right, and I shall have to hear it until one of us dies. I am filling the space in my book. So. Now you may ask me your question again.

- *Who bought the guns?* -> to 4

**4. Ramchand Seth:** A pirate who hunts at the Cape of Good Hope, under the Tiger. He paid in silver, and he did not pay your captain. He paid by a letter of credit, to an account in the East, with your company's seal under it.

- *To whose account?* -> to 5

**5. Ramchand Seth:** There was no name. But the seal was always pressed a little to the left. My father taught me to look at such things. A man who presses to the left is hiding his thumb from himself.

- *Thank you, Ramchand Seth.* -> ends the talk, the step is done

**Last words:** Go to your Governor. Tell her that the account between us is closed. She will know what a thing like that is worth.

### Step 3: talk, then Honor Whitlock (Governor at East India House)

**Journal:** The guns went to a Tiger pirate at the Cape of Good Hope, against letters of credit with the Company's seal, always pressed a little to the left. And somebody has kept Seth's letters from Governor Whitlock's table.

**1. Honor Whitlock:** Seth has written. This one nobody has opened before me. I took it out of the messenger's hand myself. "The rice was good." That is all.

- *He answered every one of your letters.* -> to 2

**2. Honor Whitlock:** Every one. I have been angry with an old friend for three years, because somebody here is tidy.

- *The seal is always pressed to the left.* -> to 3

**3. Honor Whitlock:** To the left. Say nothing for a moment, please.

- *(Wait.)* -> to 4

**4. Honor Whitlock:** I taught two boys in this house to seal a letter. One was my own nephew, and he is in the churchyard. It is a small thing, a seal. I shall want a great deal more than that before I say a name.

- *What do you need?* -> to 5

**5. Honor Whitlock:** Bombay. The factory there has been shut for three years. Since then strangers have loaded our ships on the open quay, and I was told that it saves rent. Somebody wanted it shut. Open it. When people can see us trading honestly again, whoever is not will begin to stand out.

- *Then I'll open it.* -> ends the talk, the step is done

**Last words:** You need not tell anyone that I sat down.

## 9. The Bombay Factory

*Needs:* Eloquence 60, Voyage 30, rank Senior Factor. *Pays:* 100 standing, 100,000 silver, rank 6: **Agent** and its outfit.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** Here is the key to the factory in Bombay. It is large and it does not turn well. Behind it are three years of dust, and people who have every reason to spit when they walk past.

- *Where do I begin?* -> to 2
- *I'll open it.* -> takes the quest
- *Not yet.* -> leaves

**2. Honor Whitlock:** With whoever is angriest. Kalyan kept the warehouse for us, and we left him with it. After him, everybody else is easy.

- *I'll open it.* -> takes the quest
- *Not yet.* -> leaves

**When the skill is still too low:** You would open the door, and nobody would come through it. Give yourself a little longer.

**Asked again before it is done:** Bombay. The key turns to the right. It turns to the left as well, but then it is no longer a key.

### Step 1: talk, then Kalyan (Warehouse Keeper)

**Journal:** The Company's factory in Bombay has been shut for three years. I have the key and am to open it again. First I have to win back the people. Kalyan, the Warehouse Keeper, was left with a full store and no wages.

**1. Kalyan:** That key. Do you know what I did the last day? I locked up, I swept the step, and I went to your window and asked who pays me. It was shut. I went for forty days. I'm stubborn.

- *What was in the store?* -> to 2
- *You're owed three years' wages.* -> to 3

**2. Kalyan:** Cloth. Good cotton, from the lanes. It rotted. I carried it out myself, in the end. You could smell it as far as the fish market, and at the fish market they complained.

- *You're owed three years' wages.* -> to 3

**3. Kalyan:** I am. I wrote it on the inside of the door, one line for each week. I thought, someday somebody opens it from the inside, and then they have to read it.

- *Then I'll read it, and I'll pay it.* -> to 4

**4. Kalyan:** All of it? You haven't seen the door.

- *All of it.* -> to 5

**5. Kalyan:** Give me the broom, then. No, the good one. If I'm to be paid for three years I'd better have done something.

- *Good morning, Kalyan.* -> ends the talk, the step is done

**Last words:** The weavers sell to Mavji now. He'll make you wait, he makes everybody wait. Look tired, he likes that.

### Step 2: talk, then Mavji (Trader)

**Journal:** Kalyan is sweeping. The weavers sell their cloth to Mavji, the Trader in Bombay, and he likes to let people wait.

**1. Mavji:** One moment. One moment. I'm with you directly.

- *I can wait.* -> to 2
- *Kalyan sent me.* -> to 3

**2. Mavji:** Good, good. Most of you people sigh. You haven't sighed.

- *Kalyan is back at the factory.* -> to 3

**3. Mavji:** Kalyan's back? With the broom? Then you've paid him. Nobody told me that you people had started paying.

- *We'd like to buy your cotton again.* -> to 4

**4. Mavji:** You'd like. The last time your house liked something, the weavers dyed for a month, in your colour, and then came a letter. No, thank you. Do you know what one does with four hundred ells of English blue?

- *What did you do?* -> to 5
- *What would you need?* -> to 6

**5. Mavji:** Trousers. The whole harbour, for two years. We looked like a regiment.

- *What would you need to sell to us again?* -> to 6

**6. Mavji:** Half when we start, half when you load. And if you change your mind, you keep the blue. In writing. You read it aloud, in the lane, so that they hear it.

- *I'll read it aloud.* -> ends the talk, the step is done

**Last words:** Then buy a load, and sell it at home for what it's worth. If it comes back as a second order, I'll stop making you wait. A little.

### Step 3: sell 15 x Cotton Fabric at a profit, then Tristram (Trader)

**Journal:** The weavers will work for us again, half the price in advance. An honest order has to follow: fifteen bales of Cotton Fabric from Bombay, sold to Tristram in London for more than they cost. With a small hold I need two trips.

### Step 4: talk, then Honor Whitlock (Governor at East India House)

**Journal:** The first cotton from Bombay has been sold in London, bought fairly and sold fairly. Governor Whitlock can write it into the book.

**1. Honor Whitlock:** Fifteen bales. Paid for, landed, sold. I have written it on a clean page. You have no idea how rarely I get to do that.

- *Kalyan wrote his wages on the door.* -> to 2
- *Tristram wants more.* -> to 3

**2. Honor Whitlock:** So I hear. You paid it out of your own purse and thought I would not find out. It is in this one, with the rest. Have the door brought to London when it needs replacing. I should like to have it in this room.

- *Tristram wants more.* -> to 3

**3. Honor Whitlock:** Then Mavji shall have his second order. Have you seen what has happened? For three years nobody asked about Bombay. This week two people did. Mr. Penhale was delighted. He asked me twice how you had managed it.

- *And what did you say?* -> to 4

**4. Honor Whitlock:** That you had a key. You are an Agent of the Company. It means that you are the Company, wherever the ship happens to be. I know how that sounds. It is meant to sound like that.

- *I'll be careful with it.* -> ends the talk, the step is done

**Last words:** Mrs. Thorne's boy has asked whether you are the one with the drawing. I said that you were.

## 10. Pepper and Powder

*Needs:* Eloquence 72, Voyage 36, rank Agent. *Pays:* 80 standing, 150,000 silver, rank 7: **Chief of Factory** and its outfit.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** We know who bought the guns. He flies the Tiger, at the Cape of Good Hope, and he has our powder, our shot, and forty of our guns. Last month he used them on a pilgrim ship.

- *Do you want him alive?* -> to 2
- *I'll find him.* -> takes the quest
- *Not yet.* -> leaves

**2. Honor Whitlock:** I want him to stop. I have thought about how to say that more nicely, and there is no way.

- *And his papers?* -> to 3

**3. Honor Whitlock:** If he keeps any. A man who buys on credit usually keeps the letter. He is afraid of being cheated, you see. They always are.

- *I'll find him.* -> takes the quest
- *Not yet.* -> leaves

**When the skill is still too low:** He has forty of our guns and knows how to use them. I am not in the habit of sending people to be brave. Wait until you are good.

**Asked again before it is done:** The Tiger, at the Cape of Good Hope. Be careful. I mean it as an instruction.

### Step 1: defeat Cape of Good Hope Tiger Raiding Ship

**Journal:** A pirate under the Tiger, at the Cape of Good Hope, bought the guns that the Constance carried, and has turned them on pilgrims. Governor Whitlock wants him stopped. He may have kept a letter.

### Step 2: deliver Letter of Credit, then Honor Whitlock (Governor at East India House)

**Journal:** The Tiger is at the bottom, and our guns with him. In a tarred bag he had a letter of credit: so many guns, so much silver, payable in Semarang. The seal sits a little to the left.

**1. Honor Whitlock:** Is it done?

- *It's done.* -> to 2

**2. Honor Whitlock:** Did you lose anyone?

- *We came home. All of us.* -> to 4
- *It was a near thing.* -> to 3

**3. Honor Whitlock:** Then I shall sleep badly tonight, and you will sleep well. That is how it should be divided.

- *He had kept a letter.* -> to 5

**4. Honor Whitlock:** Good. That goes at the top of the page. The rest can go underneath.

- *He had kept a letter.* -> to 5

**5. Honor Whitlock:** "Payable in Semarang." The seal to the left. It is written so charmingly. Do you see that? "At your very earliest convenience." To a pirate.

- *You know who writes like that.* -> to 6

**6. Honor Whitlock:** I know a dozen people who write like that. I have to know a dozen. The day I know only one, I shall have to do something about it, and it cannot be undone.

- *Then I'll find you the rest.* -> to 7

**7. Honor Whitlock:** Chief of Factory. It is a title one only gives to people who might one day sit in this chair and hate it. There is an oath with it. You may serve three houses until today. From now on it is one.

- *Then it's this one.* -> ends the talk, the step is done

**Last words:** Go home for a week. That is also an instruction.

## 11. The Honest Rival

*Needs:* Eloquence 74, Voyage 37, rank Chief of Factory. *Pays:* 160 standing, 300,000 silver.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** Van Almonde asks for you. Not for me, for you. It rains in Amsterdam, he writes, and he has cleared his table.

- *What does that mean?* -> to 2
- *I'll go.* -> takes the quest
- *Later.* -> leaves

**2. Honor Whitlock:** That there will be no fish. When a Dutchman clears his table he is going to put his books on it.

- *I'll go.* -> takes the quest
- *Later.* -> leaves

**Asked again before it is done:** Amsterdam. Take a coat. And listen to what it costs before you say thank you.

### Step 1: talk, then Dirk van Almonde (Merchant of the Dutch Company)

**Journal:** Van Almonde has asked for me. He has cleared his table, and Governor Whitlock thinks that he means to show me his books. I should ask what it costs before I say thank you.

**1. Dirk van Almonde:** You are wet. Sit by the fire. I offer you nothing to eat tonight, because I am going to offer you something else, and I do not want you to feel obliged.

- *What is it?* -> to 2

**2. Dirk van Almonde:** My own books. Seven years. Every payment that went east through this city. If your thief has moved silver by way of Semarang, he moved it past me. I could find him for you in an evening.

- *Why would you do that?* -> to 3
- *What does it cost?* -> to 4

**3. Dirk van Almonde:** Because I took the pin out of my map. I understand it now. He is not robbing you to be rich. He is making you small, slowly, so that one day he can sell what is left. To me. He has already asked what I would pay.

- *What does it cost me?* -> to 4

**4. Dirk van Almonde:** A favour. I do not know which. I would tell you if I knew. One day I shall ask for something, and you will do it, as long as it is not dishonest. I write such things down. So would you be written down.

- *And if I refuse?* -> to 5

**5. Dirk van Almonde:** Then you go the longer road, from bank to bank, and find it yourself. I would think more of you, and be sorry about the time. Both would be right. That is why I ask you, and not your Governor.

- *Let me think about it.* -> ends the talk, the step is done

**Last words:** The books stay on the table until you have decided. I have told my cook not to put anything on them.

### Step 2: talk, then Dirk van Almonde (Merchant of the Dutch Company)

**Journal:** I have accepted van Almonde's offer. His books lie open, and I owe him a favour. He does not know yet what it will be.

**1. Dirk van Almonde:** You read quickly. Your finger has stopped. What do you see?

- *The same sum, every quarter. Always to Semarang.* -> to 2

**2. Dirk van Almonde:** For seven years. And under every one of them the same two letters, very small, as a man writes who is sure that nobody will look. Read them to me. I should like to be certain that it is not only my eyes.

- *J. P.* -> to 3

**3. Dirk van Almonde:** J. P. I have dined with him. He was the best company I ever had at this table. Isn't that sad? He made my cook laugh.

- *I'll remember the favour.* -> to 4 (the game remembers this)

**4. Dirk van Almonde:** You will forget it, and then I shall remind you. That is what the book is for. Take the page. I have torn it out, and I have never torn a page out of anything.

- *Thank you, Dirk.* -> ends the talk, the step is done

**Last words:** Go home by daylight. A person who carries a page like that should be able to see who walks behind.

### Step 3: talk, then Pieter (Bank Clerk)

**Journal:** I have refused van Almonde's books, and I owe him nothing. Now I have to follow the silver from bank to bank. Pieter, the Bank Clerk at Cape Town, is the first.

**1. Pieter:** Letters of credit? I'll have to look. It'll take a while. Nobody ever comes to look, so I've put them in order. Several orders. By date, by sum, and by how nice the handwriting is.

- *Show me the last one.* -> to 2

**2. Pieter:** Then it's this pile. These are the nicest. It's always the same hand, once a quarter. I've been copying the capitals, in the evenings. Look, the P. Isn't that a beautiful P?

- *P for what?* -> to 3

**3. Pieter:** It's only two letters. "J. P." He puts it in the fold, where you don't see it. I wouldn't have seen it either, only I iron them.

- *You iron them.* -> to 4

**4. Pieter:** They come in creased! And they all go on to the same place. Semarang, to be paid out there. If you need one, take this one. It's got a stain. I couldn't do anything about the stain.

- *You've been a great help.* -> ends the talk, the step is done

**Last words:** Will you come again? No, I suppose not. It was nice, though.

### Step 4: talk, then Dirk van Almonde (Merchant of the Dutch Company)

**Journal:** Pieter had the letters in his beautiful pile: J. P., once a quarter, payable in Semarang. I found it without van Almonde's books. He should hear that from me.

**1. Dirk van Almonde:** You are back, and you are brown. You have found it. I can tell, because you did not look at my table when you came in.

- *J. P. It was in the fold.* -> to 2

**2. Dirk van Almonde:** In the fold. I had it from the last page of a ledger, and you had it from a man with an iron. I shall tell that story, with your permission. Without the names.

- *I owe you nothing, then.* -> to 3 (the game remembers this)

**3. Dirk van Almonde:** Nothing. It is a pity, and I am glad. When we fight again, you and I, it will be a proper fight. Will you eat something now? There is fish.

- *Gladly.* -> ends the talk, the step is done

**Last words:** You should know that I would have asked for something small. I am almost sure of it.

## 12. The Deputy's Seal

*Needs:* Eloquence 82, Voyage 41, rank Chief of Factory. *Pays:* 80 standing, 200,000 silver, rank 8: **Committee Member** and its outfit.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** Close the door. Is it the two letters?

- *J. P.* -> to 2

**2. Honor Whitlock:** I have known since the seal. I believe I have known since the ink. It is remarkable what one can know, and still pour a man his tea.

- *What do you want me to do?* -> to 4
- *I'm sorry, Governor.* -> to 3

**3. Honor Whitlock:** Not yet, please. If you are kind to me now I shall have to go home.

- *What do you want me to do?* -> to 4

**4. Honor Whitlock:** Two letters in a fold are not enough. He will laugh, and everybody will laugh with him, and so should I, very likely. We keep a spice station at Semarang. It has a shed that nobody ever writes to me about. I should like to know what is under it.

- *I'll go to Semarang.* -> takes the quest
- *Give me some time.* -> leaves

**When the skill is still too low:** He is the cleverest person in this house, and you would be alone with what you find. Not yet. Grow a little first, I shall hold my face still until then.

**Asked again before it is done:** Semarang. The shed. I am being perfectly cheerful, as you see.

### Step 1: dig up Penhale's Strongbox

**Journal:** The two letters are Josiah Penhale's. They are not enough. At the Company's spice station near Semarang there is a locked shed that nobody mentions in any report. I am to see what is under it.

### Step 2: deliver Penhale's Strongbox, then Honor Whitlock (Governor at East India House)

**Journal:** Under the shed was a strongbox: a fourth seal of the Company, letters of seven years, and a list of names with a price beside each. The Governor's name has no price. There is only a line, and the word "tired".

**1. Honor Whitlock:** Put it here. Is it locked?

- *Not any more.* -> to 2

**2. Honor Whitlock:** A fourth seal. He had one made. It is better cut than mine.

- *There are letters. Seven years of them.* -> to 3
- *There's a list. You should see it.* -> to 5

**3. Honor Whitlock:** I shall read them all. Not aloud. Is there anything among them that says why?

- *Only one. "They'd never notice. It's almost an insult."* -> to 4

**4. Honor Whitlock:** Almost an insult. He came to us at eleven years old, you know. He could add up a column faster than I could say it. I told everybody. I was so proud. I never once told him to stop and show me how he had done it.

- *There's a list, too.* -> to 5

**5. Honor Whitlock:** Names, and what each of them would cost. Fenn, eight silver. That will hurt him, he will think it should have been more. And I?

- *There's no price. Only a word.* -> to 6

**6. Honor Whitlock:** "Tired." Yes. That is quite right. He was always a good judge.

- *What will you do now?* -> to 7

**7. Honor Whitlock:** What the articles say. The Committee must vote, and three of them will not like it. I cannot ask them, I have known him too long. It has to be you. You sit on the Committee from today. I am sorry that it is such a poor first day.

- *I'll speak to them.* -> ends the talk, the step is done

**Last words:** He is in the next room, telling Fenn a story. Listen. It is even a good one.

## 13. A Vote in London

*Needs:* Eloquence 92, Voyage 46, rank Committee Member. *Pays:* 80 standing, 200,000 silver, rank 9: **Deputy Governor** and its outfit.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** Three votes are missing. Sir Edmund Vane, who cares for the dead. Mistress Alder, who cares for the money. And Captain Roake, who cares for the harbours and for nothing with a roof on.

- *What do I tell them?* -> to 3
- *What will they ask?* -> to 2

**2. Honor Whitlock:** Not about Josiah. They like Josiah. They will ask about you. They want to know who it is that comes to them with such a thing.

- *What do I tell them?* -> to 3

**3. Honor Whitlock:** What you did. They have heard all of it already, from somebody else, and worse. You can only be the one who does not leave anything out.

- *I'll begin with Vane.* -> takes the quest
- *I need a day.* -> leaves

**When the skill is still too low:** Not yet. They will weigh every word of yours, and I want them to find it heavy.

**Asked again before it is done:** Vane, Alder, Roake. They are all here today. They have come to look at you.

### Step 1: talk, then Sir Edmund Vane (Committee Member)

**Journal:** The Committee has to vote on whether Penhale's books are opened. Three members are undecided: Sir Edmund Vane, Mistress Alder and Captain Roake. They will not ask about him, but about me.

**1. Sir Edmund Vane:** You are the young person with the box. Come round to this side, I don't hear with the other one. I signed the captains' articles, forty years ago. I should like to talk about John Thorne.

- *What do you want to know, Sir Edmund?* -> to 2

**2. Sir Edmund Vane:** What was said to his widow. I make a point of asking that. A house shows itself in how it speaks to a widow.

*If the game remembers widow-truth, instead:* I have been to see her. She told me that you had told her everything, and that it was hard, and that she had slept for the first time. She gave me soup.

*If the game remembers widow-kind, instead:* I have been to see her. She told me that you were kind, and that you had left something out, and she knows what it is by now. She said it was well meant. She gave me soup.

- *She has his share now.* -> to 4 (only if "The Widow's Share (4/4)" is done)
- *I haven't been to see her yet.* -> to 3 (only if not: "The Widow's Share (4/4)" is done)
- *It should never have been refused.* -> to 5

**3. Sir Edmund Vane:** Then go. Not for my vote, I am not so grand. Go because it is Tuesday, and she is sewing.

- *I'll go.* -> to 5

**4. Sir Edmund Vane:** I know. I had it out of the bank clerk. He used the word "troubled", I nearly fell off my chair.

- *It should never have been refused.* -> to 5

**5. Sir Edmund Vane:** "Lost by his own fault." I sat at this table when that was read out. I heard it, with the good ear. I thought, that is not like Thorne, and then somebody passed the wine. I believe it was Josiah.

- *Will you vote to open his books?* -> to 6

**6. Sir Edmund Vane:** I shall vote to open mine as well. An old man ought to have to read what he has signed. Yes. You may put me down.

- *Thank you, Sir Edmund.* -> ends the talk, the step is done

**Last words:** She has a boy who draws. The sun is much too big. I have asked him for one.

### Step 2: talk, then Mistress Alder (Member of the Committee)

**Journal:** Sir Edmund votes with us, and wants his own books opened as well. Mistress Alder looks after the Company's money. She has heard about me and the Dutch.

**1. Mistress Alder:** You've got as long as this candle. I'll save you the first half: he's stolen it, I've checked your page, the sums are right. That isn't my question.

- *What is your question?* -> to 2

**2. Mistress Alder:** Whether you're any better. He was charming, and he owed nobody anything. That should have worried me.

*If the game remembers dutch-debt, instead:* Whether you're any better. You owe the Dutch a favour. I've got it from van Almonde himself, he wrote to me, he thinks one ought to know. So. Who do you belong to?

*If the game remembers dutch-refused, instead:* Whether you're any better. Van Almonde offered you his books and you went to the Cape instead. It cost us eleven weeks. I'd like to hear why that was worth eleven weeks.

- *To nobody. He asked for a favour, and I said an honest one.* -> to 3 (only if the game remembers dutch-debt)
- *Because I didn't want to bring you something I'd have to pay for later.* -> to 4 (only if the game remembers dutch-refused)
- *Ask me what you like. My books are open.* -> to 5

**3. Mistress Alder:** And you told him so to his face, and he wrote it down like that. I've read it. "Not dishonest." It's a small word to hang a company on. But you did hang it there.

- *Then you know what I'll refuse him.* -> to 5

**4. Mistress Alder:** Eleven weeks. At the present rate that's about what Josiah took every spring. Cheap, then. I'll enter it under repairs.

- *Will you vote with us?* -> to 5

**5. Mistress Alder:** Here's how I see it. For seven years the sum was right at the bottom, so I never looked at the lines. That's my fault, I'll carry it. I'm not voting against Josiah. I'm voting against sums that are always right.

- *That's one more vote.* -> ends the talk, the step is done

**Last words:** The candle's out. You were quicker than I thought. Most people use it up.

### Step 3: talk, then Captain Roake (Committee Member)

**Journal:** Mistress Alder votes with us too. That leaves Captain Roake, who sailed for the Company for thirty years and trusts nobody who stays dry.

**1. Captain Roake:** Outside would be better. But they won't move the table. Say it short. I've got to be in by dark or my daughter comes and fetches me.

- *Penhale has robbed the Company for seven years.* -> to 2

**2. Captain Roake:** Aye. I don't care for silver. I care whether the harbours are open when a ship needs one.

*If the game remembers malacca-shared, instead:* Aye. I don't care for silver. I was in Malacca this spring. Two flags on one pier, and a Dutch boy threw me my line. Your doing, they say.

*If the game remembers malacca-london, instead:* Aye. I don't care for silver. I was in Malacca this spring. It's our pier now, only ours. There was a Dutch ship lying out in the swell, with sick people aboard. She was waiting for a berth. Your doing, they say.

- *They all bring their sick ashore now.* -> to 3 (only if the game remembers malacca-shared)
- *I decided for the Company.* -> to 4 (only if the game remembers malacca-london)
- *He sold guns to pirates. In our ships.* -> to 5

**3. Captain Roake:** So they do. I asked the boy what he gets for it. He said, a line's a line. That's the best thing I've heard said about this company in thirty years, and it was a Dutchman.

- *He sold guns to pirates. In our ships.* -> to 5

**4. Captain Roake:** You did. I'd have done it too, at your age. I took them in tow, that Dutchman. I'm telling you, so you know it can still be put right. A pier's only wood.

- *I'll think about it. He sold guns to pirates, Captain. In our ships.* -> to 5

**5. Captain Roake:** I heard. The pilgrim ship. Forty guns. I knew the master of her, we were boys together. He couldn't swim, and it never bothered him.

- *Will you vote with us?* -> to 6

**6. Captain Roake:** I'd have voted with you before you sat down. I only wanted to see if you'd tell me to hurry.

- *Shall I walk you home?* -> ends the talk, the step is done

**Last words:** No. But you can stand at the window till I'm past the corner. She worries, my daughter.

### Step 4: talk, then Honor Whitlock (Governor at East India House)

**Journal:** All three vote with us. Penhale's books will be opened. Governor Whitlock has to be told that it is certain now.

**1. Honor Whitlock:** They have sent me a slip of paper. "All in favour." I looked at it for some time, to see whether it said anything else.

- *It's over, then.* -> to 2

**2. Honor Whitlock:** It is decided. That is not the same. I went to tell him myself. I thought that I owed him that.

- *What did he say?* -> to 3

**3. Honor Whitlock:** Nothing. He was not there. His tea was still warm. He has taken the Company's own ship from her moorings, and the reserve with her, sixty chests. Fenn helped him carry the last one. He tipped him.

- *Sixty chests. Again.* -> to 4

**4. Honor Whitlock:** Sixty. I did not think of it until you said it.

*If the game remembers letter-opened, instead:* Sixty. You know, on your first day I asked you whether you had opened a letter, and you said yes. I have thought of that all evening. In seven years I never put the question to him.

*If the game remembers letter-light, instead:* Sixty. You know, on your first day I asked you whether you had opened a letter, and you told me about the light. It was a silly answer, and it was true. I have thought of that all evening. In seven years I never put the question to him.

*If the game remembers letter-unopened, instead:* Sixty. You know, on your first day I asked you whether you had opened a letter. I ask that of everybody who comes in with one. I have thought of it all evening. In seven years I never put the question to him.

- *I'll bring him back.* -> to 5

**5. Honor Whitlock:** You are the Deputy Governor now. It is his room, with the good window. I have had the cup taken away.

- *I'll leave at once.* -> ends the talk, the step is done

**Last words:** He will have a head start and a fast ship. But he will want to be admired for it. That always slowed him down.

## 14. The Empty Hold

*Needs:* Eloquence 100, Voyage 50, rank Deputy Governor. *Pays:* 60 standing, 400,000 silver, rank 10: **Governor of the Company** and its outfit.

### The offer: Honor Whitlock (Governor at East India House)

**1. Honor Whitlock:** The Good Intent. That is the ship he took. I named her. She was seen going south, with all her sails up, like somebody who hopes to be painted.

- *Do you want him alive?* -> to 2

**2. Honor Whitlock:** Yes. Please. I have not said please to anybody in this room for thirty years, so you may take it as it is meant.

- *I'll board her.* -> takes the quest
- *I need to prepare.* -> leaves

**When the skill is still too low:** Not yet. He will talk to you, and you must be able to listen to him without liking it. Take the time.

**Asked again before it is done:** The Good Intent, going south. I shall be here. I have cancelled everything.

### Step 1: board Good Intent

**Journal:** Penhale has fled with the Company's reserve, sixty chests, aboard the Good Intent. Governor Whitlock has asked me to bring him back alive. She said please. For that my ship needs a grappling hook from a shipyard, and I need the stunt Grappling (Sea Battle 2).

### Step 2: talk, then Penhale (Fugitive)

**Journal:** The Good Intent is taken. Sixty chests stand in her hold in perfect rows. The first is full of hollow brass, and so is the second. At the far end somebody is laughing.

**1. Penhale:** My dear friend! Do sit, there is a chest free. They are all free, you will have noticed. I do hope you opened more than one. It took me such trouble to have them all alike.

- *Where is the silver?* -> to 4
- *It's brass. All of it.* -> to 2

**2. Penhale:** All of it. Seven years, and nobody ever lifted a lid. Do you know how lonely that is? One makes a perfect thing, and there is nobody one can show it to.

- *Thorne lifted a lid.* -> to 3
- *Where is the silver?* -> to 4

**3. Penhale:** Yes. I never meant that. I wrote, "see that he does not talk". I have a very good style, you know. One can read it in several ways. I have thought since that I knew it when I wrote it.

- *Where is the silver?* -> to 4

**4. Penhale:** Guess. You were there on your first errand. You asked at the market, the harbour and the tavern, and nobody had seen it leave. Nobody had. It is the one thing they all told you truly.

- *It never left London.* -> to 5

**5. Penhale:** It never left. It's under the weigh-house, below the tide cellar. Every chest that Honor watched go aboard in the rain. She walks over it on Thursdays. I could never spend it, of course. I only liked to know that I could.

- *Why, Josiah?* -> to 6

**6. Penhale:** Because they were all so sure of it. And because she stopped checking my sums, when I was fifteen. I was so proud, that day. I think now that it was the worst thing anybody ever did to me. How is she?

- *She said please.* -> to 7

**7. Penhale:** Did she? Oh. That isn't fair of her. That isn't fair at all.

- *You'll stand in front of the Committee and say it yourself.* -> to 8 (the game remembers this)
- *Write it down, all of it. I'll carry it. You needn't face her.* -> to 9 (the game remembers this)

**8. Penhale:** In front of Vane, and Alder with her candle. And Honor in her chair. I had rather you had shot me, you know. Yes. Very well. I shall try not to be charming.

- *We sail for London.* -> ends the talk, the step is done

**9. Penhale:** You are kinder than I thought, or harder. I can't tell. Have you a pen? How silly. I have eleven. Give me until morning. I should like to write one plain letter in my life.

- *You have until morning.* -> ends the talk, the step is done

**Last words:** Would you leave the lamp? I have never minded the dark. It's only the rows.

### Step 3: talk, then Honor Whitlock (Governor at East India House)

**Journal:** The silver never left London. It lies under the Company's own weigh-house, behind a low door that only the lowest tide uncovers. Governor Whitlock is waiting there. She wants to be present when it is opened.

**1. Honor Whitlock:** Mind your head. I have weighed tea above this ceiling for thirty years. Would you hold the lamp? I find that I want both hands.

- *(Hold up the lamp.)* -> to 2

**2. Honor Whitlock:** There they are. Sixty, and sixty, and sixty more. That one has my mark on it, in chalk. I remember that it rained into my collar.

- *Not a coin is missing.* -> to 3

**3. Honor Whitlock:** No. He only moved it. Seven years, and John Thorne, and a ship full of pilgrims, so that it should lie here in the wet and nobody would be warm from it.

- *You couldn't have known.* -> to 4

**4. Honor Whitlock:** I could. That's just what I could have done. I had the scale, I had the weights, I had the boy in the next room. I did not look, because I should have been so sorry to be right.

- *What happens to it now?* -> to 5

**5. Honor Whitlock:** It goes back where it was owed. Ruth Thorne, Bombay, the pilgrims' families. Mistress Alder has made a list. It is a long list, and I am glad of it. Shut the door for me, would you? I can't seem to manage the bolt.

- *(Shut the door.)* -> ends the talk, the step is done

**Last words:** Listen. The tide is turning. We should go up.

### Step 4: talk, then Honor Whitlock (Governor at East India House)

**Journal:** The silver is on its way to those it was owed to. Governor Whitlock has asked me to come to the hall, early, before the clerks are there.

**1. Honor Whitlock:** Good. You are early. Sit down, please. No. The other chair.

- *That's your chair.* -> to 2

**2. Honor Whitlock:** It was. I have written it to the Committee, one page, without adjectives. He took it, and I did not see it. The second is the one I have to answer for.

- *Nobody asked you to go.* -> to 3
- *What about Josiah?* -> to 4

**3. Honor Whitlock:** No. That is why it has to be me who says it. If I waited to be asked I should be teaching all of them to wait.

- *What about Josiah?* -> to 4

**4. Honor Whitlock:** He is safe, and he is not free.

*If the game remembers penhale-speaks, instead:* He stood before them for an hour, and he wasn't charming. Not once. When he came to Thorne he stopped, and nobody helped him, and he went on. He is to work it off in the Bombay store, under Kalyan. I shall write to him on Sundays.

*If the game remembers penhale-letter, instead:* Nine pages. I have read it so often that I hear it. He says that he could not look at me. I believe that is the only thing in it I should have liked to have otherwise. He is in the Bombay store, under Kalyan. I shall write to him on Sundays.

- *And you?* -> to 5

**5. Honor Whitlock:** I am going to look at the sea, I believe. I've sent so many people there. Ruth Thorne has a room to let, with a window. The boy has promised to teach me to draw a sun.

- *I don't know if I can do this.* -> to 6

**6. Honor Whitlock:** That's the right thing to say. I said I was ready. Look into the baskets. Lift a lid now and then. And when somebody is quick, and clever, and you are proud of them, ask them to show you how they did it.

- *I will, Governor.* -> to 7

**7. Honor Whitlock:** No. That's you. I had forgotten how light it is, not to be.

- *Goodbye, Honor.* -> ends the talk, the step is done

**Last words:** There's a letter on the desk, sealed. Somebody will bring you one like it, one day, and you will ask them whether they opened it. It is a blank sheet. I should like you to find out for yourself why it matters.

## 15. The Tea Nobody Ordered (side story)

*Needs:* rank Supercargo. *Pays:* 160 standing, 32,000 silver.

### The offer: Penhale (Deputy Governor)

**1. Penhale:** My dear friend, save me. I dined with a gentleman from Hamburg. He said his city would drink anything. I sent him forty chests of tea.

- *And?* -> to 2
- *That sounds like your problem.* -> leaves

**2. Penhale:** And it turns out he meant beer. The chests have been in his cellar for a year. Honor finds one line of it in the books every quarter, and reads it to me aloud.

- *What do you want me to do?* -> to 4
- *Why don't you go yourself?* -> to 3

**3. Penhale:** Because they know me there, and they were so very polite about it. I could not bear that twice.

- *What do you want me to do?* -> to 4

**4. Penhale:** Make somebody want it. You have the right face. People tell you why they are unhappy. Start at the tavern, that is where a city keeps its opinions.

- *I'll try.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** Hamburg! Tavern! Tea! I would come along, but then nobody would be sorry for me here.

### Step 1: talk, then Gesche (Tavern Keeper)

**Journal:** Mr. Penhale once sent forty chests of tea to Hamburg, where nobody had ordered it. I am to find out what the city has against it. Gesche keeps the tavern there.

**1. Gesche:** Tea. I tried it once. I boiled it with bacon, like any leaf. My husband has not mentioned it since, and he mentions everything.

- *You ate the leaves?* -> to 2
- *You're meant to drink the water.* -> to 3

**2. Gesche:** Well, we threw the water away. It was brown.

- *That was the tea.* -> to 3

**3. Gesche:** The water. Hm. Out of what? I have mugs. They hold a litre. You could wash a child in one.

- *You'd need something smaller.* -> to 4

**4. Gesche:** Nobody here owns anything smaller. Small cups are for medicine and for the French. Ask Balthasar at the market, he sells what people didn't know they were missing.

- *I'll ask him.* -> ends the talk, the step is done

**Last words:** If it works, I want the first pot. If it doesn't, I never had bacon.

### Step 2: sell 10 x Tableware at a profit, then Balthasar (Trader)

**Journal:** Hamburg cooked the tea and threw the water away. It also has no cups. If I sell ten cases of Tableware to Balthasar, the Trader in Hamburg, for more than I paid, there will be something to drink from. Tristram in London has some.

### Step 3: bring 5 x Honey, then Gesche (Tavern Keeper)

**Journal:** Hamburg has cups now. Gesche says the tea is bitter, and that she has customers enough who are. Honey would help: five jars. Ahmed in Istanbul sells it, among others.

**1. Gesche:** So these are cups. I have broken four just by looking at them. And it still tastes like a wet fence.

- *Try it with honey.* -> to 2

**2. Gesche:** Honey, in hot water, in a cup for dolls. Hold on. Hm. Hm! That's what my grandmother gave us when we were ill.

- *Is that good?* -> to 3

**3. Gesche:** We were never so happy as when we were ill. Leave the honey. All of it.

- *It's yours.* -> ends the talk, the step is done

**Last words:** Three have asked what I'm drinking. I said medicine. Now they all have a cough.

### Step 4: talk, then Penhale (Deputy Governor)

**Journal:** The tavern in Hamburg serves tea with honey, against a cough that the whole city has caught. Mr. Penhale should hear that his forty chests are nearly gone.

**1. Penhale:** Gone? All forty? My dear friend, I could kiss you, but you have been to Hamburg.

- *They think it's medicine.* -> to 2
- *They'll need more by autumn.* -> to 3

**2. Penhale:** Then let us never, never correct them. Do you know what I like about you? You asked them. I would have made a speech.

- *They'll need more by autumn.* -> to 3
- *Will you tell the Governor?* -> to 4

**3. Penhale:** More! And I shall order it, and it will be the first thing I ever ordered twice. Honor will have to find another line to read aloud.

- *Will you tell the Governor?* -> to 4

**4. Penhale:** I shall tell her it was you. No, truly. One must be careful what one takes the credit for. It is always counted, in the end.

- *Good day, Mr. Penhale.* -> ends the talk, the step is done

**Last words:** You are wasted on honest work, you know. I mean it kindly.

## 16. The Widow's Share (side story)

*Needs:* rank Senior Factor. *Pays:* 160 standing, 160,000 silver.

### The offer: Fenn (Counting Clerk)

**1. Fenn:** It's about the drawing, if you've a moment. The Governor said you'd be taking it to Mrs. Thorne. I only wanted to say, before you go. She came here, in the spring. To this counter.

- *What did she want?* -> to 2

**2. Fenn:** To ask about his share. A captain has a share in the cargo, and if he's lost it goes to the family. It's in the articles. I looked it up for her. And then I had to tell her there was a note on it.

- *What sort of note?* -> to 3

**3. Fenn:** "Lost by his own fault. Nothing due." I read it out to her. I've read out a good many things at this counter, but that one I'd like to have back.

- *Who wrote the note?* -> to 4
- *I'll go and see her.* -> takes the quest
- *Not now.* -> leaves

**4. Fenn:** It's in the clerk's hand. It's in my hand. I copied it from a slip, and the slip's gone. I didn't ask. One doesn't.

- *I'll go and see her.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** She lives near the church. If she asks who sent you, you might say it was the counter.

### Step 1: talk, then Ruth Thorne (Seamstress)

**Journal:** Captain Thorne's widow came to the Company for his share and was told: lost by his own fault, nothing due. Fenn wrote that down himself, from a slip that has disappeared, and is ashamed of it. Ruth Thorne lives in London, near the church.

**1. Ruth Thorne:** If it's the Company, you can say it from there. I've just done the step.

- *I've brought something that belongs to you.* -> to 2

**2. Ruth Thorne:** Kit drew that. That's the sun, he always does it too big. John said a sun like that would set fire to the sails. He took it all the same.

- *It was with his things, at the Cape.* -> to 3

**3. Ruth Thorne:** At the Cape. They told me he went down with her. I've been hating the sea for half a year. I can't even hang out washing without looking at the sky.

- *He didn't lose the ship.* -> to 4

**4. Ruth Thorne:** Say that to Kit. No, not now, he's at the baker's. The others at school told him his father ran her on a rock. He came home and asked me what "fault" is.

- *There's a share owed to you.* -> to 5

**5. Ruth Thorne:** I don't want kindness from them. I take in sewing. If there's a share, then I want it because it's owed. Find me who said that it wasn't.

- *I will.* -> ends the talk, the step is done

**Last words:** Mind the step, it's still wet. And thank you for not folding it.

### Step 2: talk, then Clement (Bank Clerk)

**Journal:** Ruth Thorne wants no kindness, she wants what is owed. The captains' shares lie at the bank in London. Clement, the Bank Clerk, should know what became of John Thorne's.

**1. Clement:** Captains' shares. Yes. We hold them, we do not discuss them. May I ask on what ground you enquire?

- *For the captain's widow.* -> to 3
- *For the Company.* -> to 2

**2. Clement:** Then the Company is asking me what the Company did. I should have to write that down very carefully.

- *I'm asking for the captain's widow.* -> to 3

**3. Clement:** Ah. Yes. That one troubled me, if a bank may be troubled. The share of John Thorne was not refused. It was paid.

- *Paid? To whom?* -> to 4

**4. Clement:** To the ship's mate, one Silas Crowe, "for his faithfulness". On a letter with your seal. I raised my eyebrows. I regret that there is no column for that.

- *Where is Crowe's money now?* -> to 5

**5. Clement:** He never drew it here. He had it put in a box, with other things of the captain's, and sent aboard a brig of his. The Prudence. She is still out, I believe, working for someone. Without him, now.

- *Thank you. You've been very exact.* -> ends the talk, the step is done

**Last words:** If the lady should wish to open an account, we have a chair for that. A comfortable one. I would fetch it myself.

### Step 3: board Prudence

**Journal:** Thorne's share was paid to Crowe, "for his faithfulness". It lies in a box aboard the brig Prudence. If she goes down the box goes with her, so I have to board her. For that my ship needs a grappling hook from a shipyard, and I need the stunt Grappling (Sea Battle 2).

### Step 4: deliver Thorne's Box, then Ruth Thorne (Seamstress)

**Journal:** I have Thorne's box: his share, his razor, and a letter to his wife that nobody ever sent. She will ask how he died. I know it. I have to decide what I tell her.

**1. Ruth Thorne:** You have it. Put it on the table. Not there, that's Kit's place.

- *His share is in it. All of it.* -> to 2

**2. Ruth Thorne:** I shall count it later. I'd only get it wrong now. There's a letter.

- *He wrote it before he died.* -> to 3

**3. Ruth Thorne:** I'll read that when I've got the door shut. Tell me one thing first. You were there, where he was. How did he die?

- *He found out they were carrying guns. He refused, and the mate had him beaten. He died of it.* -> to 4 (the game remembers this)
- *He fell ill at the Cape. His crew were with him, and they kept his things safe.* -> to 6 (the game remembers this)

**4. Ruth Thorne:** He refused. Yes. He would. He'd have stood there with that chin. I used to say to him, John, one day that chin will cost us something.

- *He could have sailed on.* -> to 5

**5. Ruth Thorne:** No, he couldn't. I'm glad you said it to me straight. I shall tell Kit when he's twelve. Until then I'll tell him that his father was asked to do something wrong, and said no. That's all of it, really.

- *That's all of it.* -> to 8

**6. Ruth Thorne:** His crew were with him. That's good. I've thought of him alone, you see, with the water coming in. At night, mostly. If they were with him, that's something I can put next to it.

- *They swore him an oath, to keep his log.* -> to 7

**7. Ruth Thorne:** They'd have done anything for him. You're leaving something out. I can hear it, I've had a child for nine years. Thank you. Don't tell me today.

- *Whenever you want to know, ask me.* -> to 8

**8. Ruth Thorne:** Kit's drawing goes back in the frame. And you'd better sit down and eat, you look like a person who hasn't. It's only soup.

- *Thank you, Mrs. Thorne.* -> ends the talk, the step is done

**Last words:** Ruth. And tell the one at the counter that he read it out very decently. He'd gone quite white. I meant to say so at the time.

## 17. Two Companies, One Harbour (side story)

*Needs:* rank Chief of Factory. *Pays:* 160 standing, 320,000 silver.

### The offer: Dirk van Almonde (Merchant of the Dutch Company)

**1. Dirk van Almonde:** May I trouble you with something that is not a secret? There is a pier in Malacca. My company has a paper which says that it is ours. Your company has a paper which says that it is yours.

- *Which one is right?* -> to 2

**2. Dirk van Almonde:** Both. They were signed on the same day, by the same governor, who then sailed home and bought a vineyard. Since then our people have thrown a cook into the harbour, and yours have thrown him back.

- *And you'd like me to settle it.* -> to 3

**3. Dirk van Almonde:** I would like it to be settled by somebody who has to look at both of them. If I do it, I am Dutch. If your Governor does it, she is not. You they might listen to, out of surprise.

- *I'll go to Malacca.* -> takes the quest
- *Not now.* -> leaves

**Asked again before it is done:** Busu, the Dockmaster in Malacca. He has written to both of us. It was the same letter, he only changed the name.

### Step 1: talk, then Busu (Dockmaster)

**Journal:** Two companies have a paper for the same pier in Malacca, and both papers are right. Van Almonde wants somebody to settle it who has to look at both sides. Busu is the Dockmaster there.

**1. Busu:** You're the one they send? Good. Come here. Look down. What do you see?

- *A pier.* -> to 3
- *Two flags.* -> to 2

**2. Busu:** I see that too, all day. Look lower. What do you see?

- *A pier.* -> to 3

**3. Busu:** Wood. My grandfather put it in. It takes one ship, two if they're friendly. They haven't been friendly since the rains. I had eleven ships lying out there last month, and in one of them a woman had her child, in a swell like that.

- *Which of the two is worse?* -> to 4

**4. Busu:** The one that got up earlier. On Monday it's the English, on Tuesday the Dutch. They paint the posts. Your people paint them blue, and hers come at night and paint them orange. I've got the thickest posts in the East.

- *Who speaks for the Dutch?* -> to 5

**5. Busu:** Cornelia Bos. She's got a tongue like a caulking iron. I like her very much. Go and see her, and bring something. She grew up on a farm. She misses butter, and nobody can help with that, but she'd take brandy.

- *How much brandy?* -> to 6

**6. Busu:** She has four captains who sit with her every evening and are angry. One bottle for each, and one for her, because she has to listen to it.

- *Five, then.* -> ends the talk, the step is done

**Last words:** Don't step on the blue. It's fresh.

### Step 2: bring 5 x Brandy, then Cornelia Bos (Dutch Agent)

**Journal:** Cornelia Bos speaks for the Dutch in Malacca. She has four angry captains at her table every evening. Busu advises me to bring Brandy: one for each of them, and one for her. Lisbon, Madeira and Bordeaux sell it.

**1. Cornelia Bos:** English. And with five bottles. Either somebody has died, or somebody has thought. Which is it?

- *Busu says you have to listen to them.* -> to 2

**2. Cornelia Bos:** Every night! "The English have moved the rope. The English have looked at my anchor." I came out here to sell nutmeg. I've got a daughter in Amsterdam who believes that I'm having adventures.

- *What would you need, to be rid of it?* -> to 3

**3. Cornelia Bos:** That my ships can lie down when they come in tired. That's all. If it says "Dutch" on it, my captains will be happy. If it doesn't, but they can lie down, then I'll be happy, and they'll have to manage.

- *And if it's ours alone?* -> to 4

**4. Cornelia Bos:** Then we go to the outer roads, and lie in the swell, and hate you. It can be done. People have done it for less. I'd tell you that you were in the right. The paper's good.

- *Is yours any worse?* -> to 5

**5. Cornelia Bos:** Not by a comma. I'd have liked it so much if yours had had a mistake in it. I've read it aloud, twice, with a candle.

- *I'll have to decide it, then.* -> ends the talk, the step is done

**Last words:** Leave the fifth one on this side of the table. The other four will hear that it was only four.

### Step 3: talk, then Busu (Dockmaster)

**Journal:** Both papers are good. If the pier belongs to London alone the Dutch will lie in the outer roads. If it belongs to both, the captains will grumble on both sides. Busu needs to know which flag he should take down.

**1. Busu:** So. I've got a ladder and I've got a brush. What colour is it going to be?

- *London's. The paper is good, and I act for the Company.* -> to 2 (the game remembers this)
- *Both. Whoever comes in first lies inside, and the sick go before everybody.* -> to 4 (the game remembers this)

**2. Busu:** Blue, then. It's allowed. I'll take hers down after dark, she shouldn't have to watch. The outer roads are deep enough, mostly. In the west wind I'll think of you.

- *See that the sick are brought in, at least.* -> to 3

**3. Busu:** On your pier? That's for you to say, now. It always will be. That's what it means when it's yours.

- *Then I say so.* -> ends the talk, the step is done

**4. Busu:** Both? No colour? Do you know how long it'll take to get all that paint off? I'll do it myself. I've wanted to see my grandfather's wood again for three years.

- *And the captains?* -> to 5

**5. Busu:** They'll be angry together. That's a beginning. They'll come here in the evening, all eight of them, to complain about you, and somebody will bring a bottle.

- *They're welcome to.* -> ends the talk, the step is done

**Last words:** Write it on one sheet. One! With both names under it, and I'll nail it up where the salt gets at it. In ten years nobody will be able to read it, and by then they won't need to.

### Step 4: talk, then Dirk van Almonde (Merchant of the Dutch Company)

**Journal:** The pier in Malacca is settled. Van Almonde asked me to do it, and he should hear from me how it was done.

**1. Dirk van Almonde:** Cornelia has written. Four lines. I have never had so few from her.

*If the game remembers malacca-shared, instead:* Cornelia has written. "It is wood again. They complain about the English food now." She has never sent me so short a letter. I believe that she is happy.

*If the game remembers malacca-london, instead:* Cornelia has written. "We lie outside. They were in the right." She has never sent me so short a letter. I would rather she had cursed.

- *I shared it. It was the pier of Busu's grandfather.* -> to 2 (only if the game remembers malacca-shared)
- *I decided for London.* -> to 3 (only if the game remembers malacca-london)
- *Are you satisfied with it?* -> to 4

**2. Dirk van Almonde:** Then it has three owners, and works. My directors will want to know what we won. I shall write to them: sleep. They will not understand it, they sleep very well.

- *Are you satisfied with it?* -> to 4

**3. Dirk van Almonde:** Of course you did. You wear the coat. I asked you to look at both of them, and you did look. I cannot complain that you saw your own more clearly.

- *Are you satisfied with it?* -> to 4

**4. Dirk van Almonde:** I asked for a decision, and I have one. It is a rare thing. Usually I ask, and I get a committee. This was no favour, by the way. I would have written it down.

- *I know you would.* -> ends the talk, the step is done

**Last words:** Come when there is no matter to discuss. I do not know what one does then. We could find out.

## What the people say when there is nothing to do

### Fenn, Counting Clerk

- *Not a member:* This is the East India Company. The Merchant Guild is the loud one in the street: they pay you for errands, we pay you for being trusted. Ours takes longer. Amira Haddad signs people on, in the camp outside Istanbul. We don't hire at the door. The door is for leaving.
- *Apprentice Clerk:* Good day, Clerk. Your stool is the one that wobbles. It goes by rank.
- *Writer:* Good day, Writer. You may use the good ink now. Please don't tell the clerks there is one.
- *Supercargo:* Good day, Supercargo. The chair by the fire is yours, when Mr. Penhale isn't in it.
- *Factor:* Good day, Factor. Your coat peg is the third from the left. The second is Mr. Penhale's. He has never said so.
- *Senior Factor:* Senior Factor. I've ruled you a page of your own. I hope you don't mind, I did the lines twice.
- *after The Widow's Share (4/4):* I heard about Mrs. Thorne's share. I've written it in myself, in the good ink. I pressed rather hard.
- *after The Deputy's Seal (2/2):* Eight silver, it said. Beside my name. I wasn't asked, you know. I'd like to think that I'd have said no.
- *Governor of the Company:* Good morning, Governor. I've moved the wobbling stool. I sit on it now. It keeps one awake.

### Penhale, Deputy Governor

- *Not a member:* Come in, come in, my dear friend! Don't let Honor frighten you. She only looks like a closed ledger.
- *Apprentice Clerk:* Our new clerk! I never forget a face, and I am told yours is honest. How refreshing that must be for you.
- *after Short Weight (4/4):* I hear you have been asking after the poor Constance. A dreadful business. I wrote to the widows myself.
- *Writer:* A Writer already! It took me two years, and I had an uncle. And an old harbour book, all the way from Athens? How thorough. Do tell me if it turns out to be interesting.
- *Supercargo:* A profit, on plates, in Istanbul! Sit, sit. You must tell me whom you met there. I collect names.
- *Factor:* A Factor! We must dine. I know a man in Amsterdam, but you will know him already, I expect. One always arrives second with you.
- *after Cape Waters (3/3):* The Cape! And back so soon. You look tired, my dear friend. Do be careful what you dig up. One gets so dusty.
- *Agent:* Bombay, open again. Three years I tried, you know. In my way. Do sit down. You make me feel quite industrious.

### Honor Whitlock, Governor at East India House

- *Not a member:* If you are here to sell me something, Fenn says no. If you are here to work, Amira Haddad says yes or no. I only read the result.
- *Apprentice Clerk:* Yes, Clerk?
- *Writer:* Yes, Writer? Sit, if it is long. Stand, if it is bad.
- *Supercargo:* You have been useful, Supercargo. I say that to few people. The post above yours is not open. When it is, I shall not have to shout.
- *Factor:* Yes, Factor?
- *after Cape Waters (3/3):* I have put eleven shells on the mantelpiece. If anybody asks, they are ugly and they stay.
- *Agent:* Yes, Agent? You need not stand any more, whatever it is.
- *after The Deputy's Seal (2/2):* Sit with me for a moment. No, there is nothing. I only want to have looked at somebody whom I need not check.
- *Governor of the Company:* Don't get up. I am a visitor. I only came to see whether you lift the lids.

### Amira Haddad, Company Agent

- *Not a member:* Look, touch, smell. Asking the price is also free. After that it gets expensive.
- *Apprentice Clerk:* Ah, Whitlock kept you! She sends most of them back with a note. The notes are not blank.
- *Supercargo:* Supercargo. It suits you. Stand a little further from my scales, please, it is only a habit.
- *Factor:* Factor! You weigh more now. I mean it as praise.
- *Governor of the Company:* Governor. I signed you on for a stool and a pot of ink. I should have asked for a percentage.

### Dirk van Almonde, Merchant of the Dutch Company

- *Not a member:* Good day. You have not made an appointment. I tell you so only because my clerk will tell you as well.
- *after The Amsterdam Table (2/2):* Sit down. You are the only guest who asks what something means before asking what it costs.
- *if the game remembers dutch-debt:* It says here that you owe me a favour. I looked it up only because I was pleased to see you.
- *if the game remembers dutch-refused:* You owe me nothing. I looked it up. It is a very clean page.
- *if the game remembers dutch-debt:* I have decided about the favour. Once a year you come to dinner, and you tell me one thing that I do not want to hear. It is written in the book. You cannot get out of it.

### Ramchand Seth, Broker

- *Not a member:* You are from the Company. I write down your visit. That is all I do for the Company.
- *after Ramchand's Price (2/3):* Please come in. The grandmother of the fourth lane has asked whether you have eaten.

### Ruth Thorne, Seamstress

- *Not a member:* If it's a hem, I can do it by Friday. If it's from the Company, you know where the door is.
- *after The Widow's Share (4/4):* Kit's drawn you. You've got a very big sun behind you. He says that it was sunny.

### Sir Edmund Vane, Committee Member

- *Not a member:* Come round to this side. That ear has retired.

### Mistress Alder, Member of the Committee

- *Not a member:* I've lit the candle. You're talking on it.

### Captain Roake, Committee Member

- *Not a member:* If it's long, we can walk up and down. I can't think in a chair.

### Penhale, Fugitive

- *Not a member:* Is that you? Do mind the step, it's the only honest plank in here.

### Silas Crowe, Captain of the Halcyon

- *Not a member:* I've got papers. I've got papers for everything.

### Cornelia Bos, Dutch Agent

- *Not a member:* English? If it's about the anchor, I've already looked at it apologetically.
- *if the game remembers malacca-shared:* It's wood again. I sat on it this morning, with my feet over the edge. Don't tell my captains.
- *if the game remembers malacca-london:* You were in the right. I tell my captains so every evening. It doesn't make the roads any smoother.

### Honor Whitlock, Governor at East India House

- *Not a member:* It smells of tea, even down here. I never noticed it from above.
