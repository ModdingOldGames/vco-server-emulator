# NPC presence and town menus

Which NPCs stand in the world and what the town NPCs offer. The server keeps every NPC in its data; it only keeps some
out of the world. A hidden NPC is not spawned, not on the minimap, not in Find NPC, shows no quest marks and cannot be
talked to (`EventDirectory.Visible`). The Unity client takes its NPC list from the server, so the minimap and Find NPC
follow it.

## Who is kept out of the world

`src/VoyageCentury.Core/Data/NpcPresence.cs`, applied in `GameData.Load`:

1. **The hidden list** `data/game/npc-hidden.csv` (`id,name,reason`), hand-made. It is read before the quest check, so a
   quest that names one of these NPCs as giver or turn-in is not offered (`QuestCompletability`).
2. **No completable quest.** After the quest check, an NPC that only gives or takes quests (no shop, no service option, not
   an event or court NPC, not an identifier) is hidden when none of its quests can be completed in this world. Its
   `Hidden` field names the quests.
3. **Event quest givers.** An NPC of that kind whose offered quests all carry an event window (`MM-DD..MM-DD`) gets those
   windows in `QuestWindows`. It stands in town only while one of them is open, by the same rule as the quests
   (`ClientSession.EventWindowOpen`; `rules.json` `EventsAlwaysOn` keeps them all there). `EventDirectory.Refresh`
   shows and removes them as windows open and close.

Catalog event NPCs (`events.json`, `NpcDefinition.Event`) keep their own rule: they are there while their event runs.

### The hidden list

| Id | Name | Why |
|---|---|---|
| 28053 | Jute | A wild plant of the Athens suburb in 0.70 (Planting), not a person: a NewTask.idres go-to link made it an NPC stand-in. |
| 28054 | Linen | The same, Athens suburb. |
| 28069 | Jute | The same, Istanbul suburb. |

### Hidden because none of their quests can be completed (0.70 data, 2026-12)

| Id | Name | Quests |
|---|---|---|
| 20461 | Master of Alliance | 85202 |
| 28087 | Ingenious shipbuilder | 67-71 |
| 28090 | Deuter | 75 |
| 28104 | Ardor tailor | 92 |
| 28135 | Refined Warlock | 162-167, ... |
| 29181 | Skillful dressmaker | 39 |

The server log lists the current set at start-up ("NPC presence: ...").

### Only during their event windows

| Window | NPCs |
|---|---|
| 02-07..02-21 (Valentine and Spring Festival 2008) | Love Envoy, Diamond Seller, Official of Spring Festival's Ceremonies (Athens), Kind Man Hu, Fortune-telling Taoist, Favonian Exchanger |
| 04-01..04-03 | Faesi |
| 05-01..05-07 (May Day) | Friendship ambassador, Diligent peasant, Rich sea magnate, Laborious miner, Industrious timberjack, Happy fisherman, Skillful dressmaker |
| 05-25..06-15 (Dragon Boat Festival) | Dumpling King, Todd, Ronaldo |
| 07-01..07-14 | Fishing contest judge |
| 09-01..10-15 (Mid-Autumn) | Mid-Autumn Festival Envoy, Beggar Event Envoy |
| 10-20..11-05 (Culture Festival) | Culture Festival Envoy, Thomas, Ross Schwimmer, Hardy, Muji, Lieutenant Hurley, General William, Joseph Book, Kratos, Thoreau, Capello, Rick, Muller, Carlos, Fener, Mellace, Russell, Mallika |
| 12-15..01-15 / 12-25..01-15 (Christmas, Spring Festival) | Saint, Power God, Fortune God, Luck God, Official of Spring Festival's Ceremonies (Cairo), Diplomatic official |

The Christmas Priest of Athens (960023) is a catalog event NPC (`christmas`): there in December only, with the church
priest's model.

## Town menus (0.70 `resource/ini/window/npc_menu/gnnpc*.ini`)

The option ids of these files map to `NpcMenuStr.ini` texts. `Data/TownServices070.cs` applies them at load:

| NPC | 0.70 menu | Server |
|---|---|---|
| Docker (gnnpc001) | Dock, Provision, Sailors (recruit full / stated, dismiss, Healing), Sail Off, Carry / Deliver, Cancel | "Sailors" submenu added (options 290-294) |
| Shipyard Boss (gnnpc002) | Trading and Maintenance, Ship Rebuild, Figurehead Upgrade, Name the ship, Collect, Search, Chat, Cancel | no sailor options; the refit submenu ("Rebuild and refit") has no ships-for-sale or dock entry (ships are on the trade window's ship tab, the dock is the Docker's) |
| Skill Tutor (gnnpc003) | Learning Skills, Title Application, Upgrade Stunt, Other Stunts, Learn stunts, Cancel | no "Development routes" option (Ctrl+S opens that window) |
| Bank (gnnpc006) | Deposit (opens DlgBank: deposit / withdraw any amount, transfer) | "Deposit" opens the bank window (`BankMoneyInfo`); no fixed 100-step menu |
| Warehouse (gnnpc007) | Deposit, Hunt, Deliver | no mail or parcel options (the mail window, N, sends parcels) |
| Tavern Keeper (gnnpc009) | Sailors (Healing, Recruit), Work, Employment, Hunting, Cancel; NpcTxt284 "My medicine is cheaper than what you can buy at the docks." | "Sailors" submenu; wounded sailors cost half the Docker's price to treat |
| Priest (gnnpc010) | Donation, Healing (NpcTxt311 "I can heal you of your wounds, but I must request a donation") | "Healing": full HP and SP for 1 silver per 2 points [estimate] |

Every 0.70 main menu ends with -45099 "Cancel": the server's "Goodbye" is that entry.

Account storage (one box for every character of an account, at bankers and warehouse keepers) is a server feature with no
0.70 counterpart.
