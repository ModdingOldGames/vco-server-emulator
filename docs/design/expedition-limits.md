# What a fight and a map can do today

Checked in the code of e359736f. If your twist needs more, change the twist; or write to the editor before you build on it.

**A fight.** All enemies start at once and run at the captain, all at the same speed. They cannot be slowed, stopped, driven off, set against one another, or hurt by anything but our side. The game does not know
where the captain stands, what he treads on, whether he runs or keeps quiet. Nobody else fights for either side.

**Animals as enemies.** At most one bull (4998196) or one buffalo (4998197) in a fight, never both: they are so big that two stand inside each other. The buffalo only once his model is delivered. Ox, camel, donkey, mule and horse are never enemies. They have no attack; they would stand there and lie down in the middle of the fight. The checker refuses all of this.

**So the twist lies before the fight,** in answers and things to look at. These work:
- a word learned takes one enemy out (`Unless`): he is up a tree, runs home, changes his mind;
- a word makes one weaker: two entries of the same man, one `"Unless": "x"`, one `"Unless": "!x"` with less `Hp`, `Attack` or `Hit`;
- a word or a check ends the stop without a fight;
- a state of the map changes what is seen: a person gone, a log rolled down, ash on the ice, a lamp out;
- two different fights in one stop, for two different sides;
- the page after a victory: pulling out who sinks, giving back, letting go.
Not used so far: a second fight that begins on the page after the first. The code allows it, no test covers it. Tell the editor first, and use one or two weaker men in each.

**The last enemy's trick** marks places near the captain, warns, then hurts whoever stays there. What is seen there today: bees, fire, dust or nothing. Name what you need (stones, water, snow, smoke, steam);
the editor collects it and asks for it to be built. Until then write `none`. No charging, no pushing, nobody falls off an edge, no ground that sinks.

**Who falls, falls dead.** If he must live, the page after the fight says so, and he stands or sits there again as a person `"When": "fight=won"`, as the Goat of Parnes does.

**Our own donkey, mule and horse** (`Model` 4998191 to 4998193, `PackLoad` 0 to 4) can stand at a stop as a person with a page, with or without packs. They do not fight.
Approved and in work: camel 4998194, ox 4998195, long-tailed macaque 4998903 to be seen; bull 4998196, buffalo 4998197, spotted hyena 4998901, striped hyena 4998902, Barbary ape 4998904, baboon 4998905 to be seen and fought.
Sheep and leopard are not: take another animal, or let one only hear it. The client's half is being built;
until the editor says it is seen in the game, use them in the data but take no picture for granted.

**People and animals stand or sit.** They do not walk, carry, ride, limp, climb, dance or stand on stilts. They can be there or gone, by a state. Boats, carts, wheels and sails do not move.
Nobody walks on roofs or bridges we build: the ground is one surface. A roof or a deck can be the whole map, as raised ground with walls round it.
Wind, tide, cold, darkness and noise are told, never played.
