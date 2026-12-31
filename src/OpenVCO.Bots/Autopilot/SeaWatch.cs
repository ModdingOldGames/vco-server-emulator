using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>
    /// Reads the server's sea notices for the autopilot: the guns' arc and range (SeaEvent Arc), the pirates' demand
    /// (SeaEvent Ambush with the bribe, the ShowQBox with its PirateAnswer commands) and how it ended (Bribed, BribeClosed,
    /// a battle starting), and the last time the ship was hit or engaged.
    /// </summary>
    public sealed class SeaWatch : IDisposable
    {
        private static readonly string[] BattleEvents = { "Fight", "Aggro", "Engaged", "Rammed", "Boarded", "BattleMoved" };
        private readonly GameClient _client;
        private readonly Func<double> _clock;

        public SeaWatch(GameClient client, Func<double> clock)
        {
            _client = client;
            _clock = clock;
            _client.ScriptReceived += OnScript;
            _client.SystemMessageReceived += OnSystem;
        }

        /// <summary>Whole firing arc of the fitted guns (degrees, centred on the beam) and their range.</summary>
        public float FireArc { get; private set; } = 90f;
        public float FireRange { get; private set; } = 120f;

        /// <summary>An open bribe demand: silver asked (0 = none open).</summary>
        public int BribeDemand { get; private set; }
        public double BribeAt { get; private set; } = double.NegativeInfinity;
        /// <summary>The demand's question box is on the player's screen (ShowQBox with PirateAnswer).</summary>
        public bool BribeBoxOpen { get; private set; }
        /// <summary>A navy patrol (no bribe possible) found the ship.</summary>
        public bool Navy { get; private set; }
        public double BattleAt { get; private set; } = double.NegativeInfinity;
        public string LastEvent { get; private set; } = "";
        public double LastEventAt { get; private set; } = double.NegativeInfinity;
        public int Sunk { get; private set; }
        /// <summary>When boarders last came over (SeaEvent Boarded / "board your ship").</summary>
        public double BoardedAt { get; private set; } = double.NegativeInfinity;
        /// <summary>Own grappling throws that held (SeaEvent Grapple 1): a throw that missed is GrappleMiss, a refusal costs no
        /// event at all; only these are boardings.</summary>
        public int Grapples { get; private set; }
        /// <summary>Own (or enemy) throws that slipped off the netting (SeaEvent GrappleMiss).</summary>
        public int GrappleMisses { get; private set; }
        /// <summary>On the boarding deck (SeaEvent Boarding .. BoardingEnd; server BoardingDirectory): the sea is out of reach.</summary>
        public bool OnDeck { get; private set; }
        /// <summary>How the last deck fight ended (BoardingEnd: CaptainDefeated, WheelDestroyed, HooksCut, Aborted, Interrupted).</summary>
        public string LastBoardingOutcome { get; private set; } = "";

        /// <summary>The ship is in or about to be in a fight (encounter, aggro, ram, boarders) within the last seconds.</summary>
        public bool RecentBattle(double seconds) => _clock() - BattleAt < seconds;

        private double _answeredAt = double.NegativeInfinity;

        /// <summary>
        /// Answers an open demand by the policy ("/bribe pay" or "/bribe fight": the server resolves the box on the player's
        /// screen too). Returns false while the player must answer (Ask, or a fight that is not allowed).
        /// </summary>
        public bool AnswerBribe(BotContext c, BribePolicy policy, int maxBribe, bool mayFight, out bool paid)
        {
            paid = false;
            if (BribeDemand <= 0 && !BribeBoxOpen) return true;
            int demand = BribeDemand;
            bool pay = policy == BribePolicy.Pay || (policy == BribePolicy.PayUpTo && demand > 0 && demand <= maxBribe);
            if (pay && demand > c.See.Money) pay = false;
            if (policy == BribePolicy.Ask || (!pay && !mayFight)) return false;
            paid = pay;
            if (_clock() - _answeredAt > 4)
            {
                _answeredAt = _clock();
                c.Client.Say(pay ? "/bribe pay" : "/bribe fight");
                c.Log(pay ? $"paying the pirates {demand} silver" : "refusing the pirates");
            }
            return true;
        }

        /// <summary>Forgets the demand once the autopilot or the player answered it.</summary>
        public void ClearBribe()
        {
            BribeDemand = 0;
            BribeBoxOpen = false;
        }

        private void OnScript(ScriptMessage message)
        {
            string command = message.Command;
            double now = _clock();
            if (command == "ShowQBox" || command == "QBox")
            {
                // "PirateAnswer 0" as the yes: a ship of an open task is in sight. No demand; the player answers, or she sails on.
                string box = message.Text ?? "";
                int answer = box.IndexOf("PirateAnswer", StringComparison.Ordinal);
                if (answer >= 0 && string.CompareOrdinal(box, answer, "PirateAnswer 0", 0, 14) != 0)
                {
                    BribeBoxOpen = true;
                    BribeAt = now;
                }
                return;
            }
            if (command != "SeaEvent") return;
            string[] words = (message.Text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2) return;
            string kind = ScriptText.Untoken(words[1]);
            LastEvent = kind;
            LastEventAt = now;
            switch (kind)
            {
                case "Arc":
                    // SeaEvent 0 Arc <fireAngle> <range> <slack>
                    if (words.Length > 2 && float.TryParse(words[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float arc) && arc > 0 && arc <= 180) FireArc = arc;
                    if (words.Length > 3 && float.TryParse(words[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float range) && range > 0) FireRange = range;
                    break;
                case "Ambush":
                    // SeaEvent 0 Ambush <rank> <count> <bribe> <navy> <group>
                    BattleAt = now;
                    Navy = words.Length > 5 && (words[5] == "1" || words[5].Equals("true", StringComparison.OrdinalIgnoreCase) || words[5].Equals("True", StringComparison.Ordinal));
                    BribeDemand = !Navy && words.Length > 4 && int.TryParse(words[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bribe) ? bribe : 0;
                    BribeAt = now;
                    break;
                case "Bribed":
                case "BribeClosed":
                    ClearBribe();
                    break;
                case "Sunk":
                case "Sank":
                    Sunk++;
                    break;
                case "Grapple":
                    // SeaEvent Grapple <1 thrower | 0 target> <seconds> (object: the other ship)
                    BattleAt = now;
                    if (words.Length > 2 && words[2] == "1") Grapples++;
                    break;
                case "GrappleMiss":
                    GrappleMisses++;
                    break;
                case "Boarding":
                    BattleAt = now;
                    OnDeck = true;
                    break;
                case "BoardingEnd":
                    OnDeck = false;
                    LastBoardingOutcome = words.Length > 2 ? words[2] : "";
                    break;
                default:
                    if (kind == "Boarded") BoardedAt = now;
                    if (Array.IndexOf(BattleEvents, kind) >= 0)
                    {
                        BattleAt = now;
                        if (kind != "BattleMoved") ClearBribe();
                    }
                    break;
            }
        }

        private void OnSystem(SystemTextMessage message)
        {
            string text = _client.Notice(message.Text);
            if (text.IndexOf("board your ship", StringComparison.Ordinal) >= 0) BoardedAt = _clock();
            if (text.IndexOf("rams your ship", StringComparison.Ordinal) >= 0 || text.IndexOf("board your ship", StringComparison.Ordinal) >= 0
                || text.IndexOf("engages you", StringComparison.Ordinal) >= 0 || text.IndexOf("runs out her guns", StringComparison.Ordinal) >= 0)
                BattleAt = _clock();
            if (text.StartsWith("You pay ", StringComparison.Ordinal) && text.IndexOf("pirates", StringComparison.Ordinal) >= 0) ClearBribe();
        }

        public void Dispose()
        {
            _client.ScriptReceived -= OnScript;
            _client.SystemMessageReceived -= OnSystem;
        }
    }
}
