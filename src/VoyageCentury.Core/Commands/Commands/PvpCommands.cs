using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// Player-versus-player commands. The beta client has no text command of its own for these (its PK switch, Ctrl+click
/// force attack and request boxes drive the server through properties, clicks and ShowQBox replies), so the words are
/// server-defined: PKSwitch [0|1], Duel &lt;name&gt;, DuelAnswer 0|1 (the duel ShowQBox's yes/no commands), OfferReward
/// &lt;name&gt; &lt;silver&gt;, PvpStatus. Slash aliases: /pk, /duel, /bounty, /pvp, /confess.
/// </summary>
public sealed class PvpCommands : ITextCommand
{
    public IEnumerable<string> Names => ["PKSwitch", ClientSession.DuelCommand, ClientSession.DuelAnswerCommand, "OfferReward", "PvpStatus", "Confess", ClientSession.PayAnswerCommand];

    public bool Execute(ClientSession session, string[] words)
    {
        switch (words[0])
        {
            case "PKSwitch":
                session.SetPk(words.Length > 1 ? words[1] == "1" : !session.PkEnabled);
                return true;
            case ClientSession.DuelCommand when words.Length >= 2:
                session.RequestDuel(words[1]);
                return true;
            case ClientSession.DuelAnswerCommand when words.Length >= 2:
                session.AnswerDuel(words[1] == "1");
                return true;
            case ClientSession.PayAnswerCommand when words.Length >= 3 && int.TryParse(words[2], out int number):
                session.AnswerPayment(words[1] == "1", number);
                return true;
            case "OfferReward" when words.Length >= 3 && int.TryParse(words[2], out int amount):
                session.OfferBounty(words[1], amount);
                return true;
            case "PvpStatus":
                session.ReportPvpStatus();
                return true;
            case "Confess":
                session.Confess();
                return true;
            default:
                return false;
        }
    }
}
