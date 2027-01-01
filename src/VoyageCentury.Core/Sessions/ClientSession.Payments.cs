using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// A price is asked before it is taken: the guard of Goree (100,000 silver), the Honor Arena (5,000,000), a colony siege
/// (1,000,000), a captain's fleet (100,000), and from AskSilverFrom on what a task takes at the hand-in and what a purchase
/// in the auction house costs. The question is ours; no source says whether the game of 2007 asked.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>"PayAnswer 1|0 &lt;number&gt;": yes or no to the question with that number.</summary>
    public const string PayAnswerCommand = "PayAnswer";

    /// <summary>The least silver a task or a purchase in the auction house asks about before it takes it.</summary>
    public const int AskSilverFrom = 100_000;

    private (int Number, Action Pay, Action? Decline)? _payment;
    private int _paymentNumber;

    /// <summary>Asks whether he pays. <paramref name="pay"/> runs once, after his yes, and must look at everything again: he may
    /// have walked on or spent the silver since. Only the newest question can be answered. <paramref name="decline"/> runs after
    /// his no.</summary>
    internal void AskToPay(string text, Action pay, Action? decline = null)
    {
        _payment = (++_paymentNumber, pay, decline);
        Send(UiPackets.ShowQuestionBox(text, $"{PayAnswerCommand} 1 {_paymentNumber}", $"{PayAnswerCommand} 0 {_paymentNumber}"), "(a price is asked)");
    }

    /// <summary>The answer. A second yes to the same question, or one to an older question, does nothing.</summary>
    public void AnswerPayment(bool yes, int number)
    {
        if (_payment is not { } open || open.Number != number) return;
        _payment = null;
        if (yes) open.Pay();
        else open.Decline?.Invoke();
    }

    /// <summary>For what answers with a line: asks, and says after his yes what came of it.</summary>
    internal string AskToPay(string text, Func<string> pay)
    {
        AskToPay(text, () =>
        {
            string reply = pay();
            if (reply.Length > 0) SystemMessage(reply);
        });
        return "";
    }

    // ---- what a task takes at the hand-in ---------------------------------------------------------------------------------

    /// <summary>Tasks whose sum he refused in this talk: the next one is asked about, these again when he talks again.</summary>
    private readonly HashSet<int> _feesDeclined = [];

    /// <summary>The task whose sum he was asked about last, 0 for none.</summary>
    private int _feeAsked;

    private static bool AsksForFee(QuestDefinition quest) => quest.Fee >= AskSilverFrom;

    private string FeeShort(QuestDefinition quest) => $"{QuestTitle(quest)}: this task takes {quest.Fee:N0} silver coins and you carry {Money:N0}.";

    /// <summary>Asks about the next finished task of this person that takes a large sum; one question at a time.</summary>
    private void AskNextFee(int npc)
    {
        _feeAsked = 0;
        foreach (QuestProgress progress in Character.Quests.ToList())
        {
            if (QuestBook.TaskOf(progress) is not { } quest || quest.ReturnTo != npc || !AsksForFee(quest) || _feesDeclined.Contains(quest.Id)
                || quest.DoneTalk.Count > 0 || ChoosesReward(quest) || !QuestSatisfied(quest, progress)) continue;
            CompleteQuest(quest, progress);
            if (_feeAsked != 0) return;
        }
    }

    /// <summary>The question names the sum and what he gets for it. A step without a reward of its own that leads to the Cornerstone
    /// (148) says so.</summary>
    public string FeeQuestion(QuestDefinition quest)
    {
        string reward = QuestReward(quest, own: true);
        if (reward.Length > 0) return $"{QuestTitle(quest)}: pay {quest.Fee:N0} silver? You get: {reward}.";
        return LeadsToCornerstone(quest)
            ? $"{QuestTitle(quest)}: pay {quest.Fee:N0} silver? A step towards your own colony."
            : $"{QuestTitle(quest)}: this task takes {quest.Fee:N0} silver coins and gives nothing back. Do you pay?";
    }

    private bool LeadsToCornerstone(QuestDefinition quest)
    {
        string stone = ColonyBook.Rules.Cornerstone;
        if (stone.Length == 0) return false;
        var seen = new HashSet<int> { quest.Id };
        var steps = new Queue<QuestDefinition>([quest]);
        while (steps.TryDequeue(out QuestDefinition? step))
        {
            if (step.RewardItems.Any(item => item.Name == stone)) return true;
            foreach (QuestDefinition next in QuestBook.Quests.Where(q => q.Id == step.Next || q.Prerequisites.Contains(step.Id) || q.PrerequisiteAny.Contains(step.Id)))
                if (seen.Add(next.Id)) steps.Enqueue(next);
        }
        return false;
    }

    private void AskForFee(QuestDefinition quest, QuestItem? chosen)
    {
        (int id, int npc, int fee) = (quest.Id, quest.ReturnTo, quest.Fee);
        // a bot never hands over such a sum
        if (IsBot) { _feesDeclined.Add(id); return; }
        _feeAsked = id;
        AskToPay(FeeQuestion(quest), () => PayFee(id, npc, fee, chosen), () =>
        {
            _feesDeclined.Add(id);
            if (BesidePerson(npc)) AskNextFee(npc);
        });
    }

    private bool BesidePerson(int npc)
        => InWorld && Hp > 0 && Context.Data.Npcs.TryGetValue(npc, out NpcDefinition? person) && person.Scene == Scene && InTalkReach(person.X, person.Z);

    /// <summary>His yes: everything is looked at again, and the task handed in once.</summary>
    private void PayFee(int id, int npc, int fee, QuestItem? chosen)
    {
        if (Character.Quests.FirstOrDefault(p => p.Id == id) is not { } progress || QuestBook.TaskOf(progress) is not { } quest
            || quest.ReturnTo != npc || quest.Fee != fee) return;
        if (!BesidePerson(npc))
        {
            SystemMessage("You have walked away: go back and talk again to hand over the silver.", SystemMessageKind.Prompt);
            return;
        }
        if (!QuestSatisfied(quest, progress))
        {
            SystemMessage(Money < fee ? FeeShort(quest) : "This task is not finished yet.", SystemMessageKind.Prompt);
            return;
        }
        if (!HandInQuest(quest, progress, chosen, agreed: true)) return;
        AskNextFee(npc);
        // his page still shows the task as open; a shop opened meanwhile stays
        if (TalkingTo == npc && !ShopOpen && !WarehouseOpen && !ShipyardOpen && !NextTalkPage(npc)) TalkMenu(npc);
    }
}
