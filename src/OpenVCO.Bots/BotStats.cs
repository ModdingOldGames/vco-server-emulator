using System.Collections.Generic;

namespace OpenVCO.Bots
{
    /// <summary>Progress counters of one bot, written by its behaviours (bot loop) and read by hosts and tests.</summary>
    public sealed class BotStats
    {
        private int _kills, _monstersEngaged, _itemsBought, _itemsSold, _tradeLoops, _voyages, _portsVisited, _crafted,
            _whispersAnswered, _commandsObeyed, _partiesJoined, _invitesSent, _linesSaid, _broadsides, _seaTargetsHit,
            _searches, _repairs, _rests, _scenesVisited, _tradesAccepted;

        public int Kills { get => _kills; set => _kills = value; }
        public int MonstersEngaged { get => _monstersEngaged; set => _monstersEngaged = value; }
        public int ItemsBought { get => _itemsBought; set => _itemsBought = value; }
        public int ItemsSold { get => _itemsSold; set => _itemsSold = value; }
        /// <summary>Completed buy-here, sell-elsewhere runs.</summary>
        public int TradeLoops { get => _tradeLoops; set => _tradeLoops = value; }
        /// <summary>Times the bot sailed off from a port.</summary>
        public int Voyages { get => _voyages; set => _voyages = value; }
        /// <summary>Ports other than the start port the bot came ashore in.</summary>
        public int PortsVisited { get => _portsVisited; set => _portsVisited = value; }
        public int Crafted { get => _crafted; set => _crafted = value; }
        public int WhispersAnswered { get => _whispersAnswered; set => _whispersAnswered = value; }
        public int CommandsObeyed { get => _commandsObeyed; set => _commandsObeyed = value; }
        public int PartiesJoined { get => _partiesJoined; set => _partiesJoined = value; }
        public int InvitesSent { get => _invitesSent; set => _invitesSent = value; }
        public int LinesSaid { get => _linesSaid; set => _linesSaid = value; }
        public int Broadsides { get => _broadsides; set => _broadsides = value; }
        /// <summary>Sea NPCs whose hull went down after the bot fired at them.</summary>
        public int SeaTargetsHit { get => _seaTargetsHit; set => _seaTargetsHit = value; }
        /// <summary>Gather/Search attempts.</summary>
        public int Searches { get => _searches; set => _searches = value; }
        /// <summary>Items that arrived in the bag while gathering.</summary>
        public int Gathered { get; set; }
        public int Repairs { get => _repairs; set => _repairs = value; }
        public int Rests { get => _rests; set => _rests = value; }
        public int ScenesVisited { get => _scenesVisited; set => _scenesVisited = value; }
        public int TradesAccepted { get => _tradesAccepted; set => _tradesAccepted = value; }
        public int QuestsTaken { get; set; }
        public int QuestsCompleted { get; set; }
        public int DuelsFought { get; set; }
        public int PlayerAttacks { get; set; }
        public int InteriorsVisited { get; set; }
        public int ScenesFollowed { get; set; }
        /// <summary>Party: fights joined on the leader's side, falls back when hurt, special skills used.</summary>
        public int PartyAssists { get; set; }
        public int Retreats { get; set; }
        public int StuntsUsed { get; set; }
        /// <summary>PvP (arenas, Roman Arena, sieges): potions and hull kits used, gunner steps back, attack clicks on players.</summary>
        public int PotionsUsed { get; set; }
        public int Kites { get; set; }
        public int PvpSwings { get; set; }
        /// <summary>Stalls opened and articles sold from them.</summary>
        public int StallsOpened { get; set; }
        public int StallSales { get; set; }
        /// <summary>Articles bought at other players' stalls.</summary>
        public int StallBuys { get; set; }
        /// <summary>Flagship rebuilds (one level each) and rebuild materials bought at the shipyard.</summary>
        public int ShipsRebuilt { get; set; }
        public int ShipMaterialsBought { get; set; }
        /// <summary>Emotes played (idle spells, gatherings, greetings) and players greeted with one.</summary>
        public int Emotes { get; set; }
        public int Acknowledged { get; set; }
        /// <summary>Times the party "summon" order placed the bot next to its leader.</summary>
        public int Summoned { get; set; }

        /// <summary>Money and experience score when the bot entered the world.</summary>
        public int StartMoney { get; set; } = -1;
        public long StartExperience { get; set; } = -1;
        public long Experience { get; set; }
        public int Money { get; set; }
        public int GoldLooted { get; set; }
        public string Behaviour { get; set; } = "";

        public long ExperienceGained => StartExperience < 0 ? 0 : Experience - StartExperience;

        /// <summary>Free-form notes (last few, newest last).</summary>
        public List<string> Notes { get; } = new List<string>();

        public void Note(string text)
        {
            lock (Notes)
            {
                Notes.Add(text);
                if (Notes.Count > 40) Notes.RemoveAt(0);
            }
        }

        public override string ToString()
            => $"xp +{ExperienceGained}, money {StartMoney}->{Money}, kills {Kills} (gold {GoldLooted}), bought {ItemsBought}, sold {ItemsSold}, " +
               $"trade loops {TradeLoops}, voyages {Voyages}, ports {PortsVisited}, crafted {Crafted}, gather attempts {Searches} (got {Gathered}), broadsides {Broadsides}, " +
               $"sea hits {SeaTargetsHit}, whispers {WhispersAnswered}, commands {CommandsObeyed}, parties {PartiesJoined}, invites {InvitesSent}, " +
               $"lines {LinesSaid}, repairs {Repairs}, rests {Rests}, scenes {ScenesVisited}, quests {QuestsCompleted}/{QuestsTaken}, duels {DuelsFought}, " +
               $"pvp attacks {PlayerAttacks}, interiors {InteriorsVisited}, followed across {ScenesFollowed}";
    }
}
