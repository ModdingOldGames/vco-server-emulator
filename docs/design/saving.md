# Saving without stopping the world

Status: a plan for the version after bundle-5; nothing of it is built. Written 2026-12-27.

## What happened

On 2026-12-27 a test server answered nobody for 12.7 seconds (00:52:45.6 to 00:52:58.3 UTC) and then went on as if nothing had
been. Two captains were playing; no order was lost.

- The Windows event log shows a volume snapshot of C: (as for a restore point), begun at 00:52:36 by a scheduled task. The last
  entries about C: were written at 00:52:58, the second in which the server went on. Windows holds writes back while it takes one.
- The server writes the characters while it holds the game's lock (`World.Sync`), so nobody's order is handled until the disk
  has answered.
- Likely, not proven: that this very write hung. The measuring below was built only afterwards.

Any PC that makes restore points can show the same.

## Measured afterwards

Server state aede14aa, up to five captains, a 140 to 180 KB save file, SSD:

| What | Value |
|---|---|
| one save, normal | 2 ms |
| slowest of the first 822 saves, a Unity build among them | 46 ms |
| slowest of 3420 saves, with a game client running | 738 ms, nearly all of it writing accounts.json |
| saves that held the lock 260 to 600 ms with no slow write | 5, cause not found |
| garbage collection | no pause above 50 ms |

The population's saves with hundreds of bots were not measured.

## Who writes under the lock

| Writer | When |
|---|---|
| `AccountRepository.FlushPending` (characters, auction house, guilds, colonies, crops) | after nearly every change |
| `BotPopulation.Save` (bots, then all characters) | now and then, and when the server stops |
| `GroundDirectory.Save` | an article laid down or taken, else once a minute while something lies about |
| `MarketLedger` | its own times |
| `LogFile.WriteLine` | every line |

## Plan

1. Under the lock only make the texts: the characters and the files joined to them, all of the same moment.
2. Write them outside the lock, one write at a time. Changes that come during a write are marked as due and make one more write
   afterwards, never a queue of them.
3. Every set of texts gets a rising number. A write that finds a newer number on the disk does nothing, so an older text can never
   replace a newer one. That matters for `Flush`, which the stop of the server and the refund of old drawings call directly.
4. `Flush` and `FlushLast` keep their promise: when they return true, the present state is on the disk.
   `DrawingRefund.Apply` should then use the answer of `Flush` instead of comparing `Writes`.
5. A failed write marks its files as due again, as now, and is tried again every second.
6. After that the other writers of the table, the log last: a queue with a thread of its own.

## The rule for articles on the ground

An article taken from the ground stays in the ground's file until the taker's bag is on the disk. Today
`GroundDirectory.SettleTaken` checks that with `Accounts.Writes > TakenAtWrite`. This is right only because no write can be
running while somebody takes an article.

With writes beside the game it would be wrong:

1. A write begins; its text does not have the article in the bag.
2. The player takes the article; `TakenAtWrite` is the count so far.
3. The write ends and the count rises. The ground forgets the article.
4. A crash now loses it: it is neither in the saved bag nor on the ground.

So the article must be bound to the number of the texts: when it is taken, it remembers the number of the next set to be made, and
the ground forgets it only when a set with that number or a higher one is on the disk.

## Tests it needs

- a store that takes ten seconds: orders are answered meanwhile, and the next state is written once afterwards;
- a crash during a write, before and after an article is taken: the article exists exactly once;
- a `Flush` during a slow write: the newest state is on the disk when it returns;
- a failed write between two good ones;
- all of `SaveRetryTests` unchanged, and a run with the population.

## The measuring

Branch `stalls-1227`: class `Stalls`, off unless the environment variable OPENVCO_STALLS is set. It logs every save and whatever
holds the lock longer than 250 ms, and can start a program that writes the stacks after 2 seconds (OPENVCO_STACKDUMP). It writes
only to the server's own log. Not part of a release.
