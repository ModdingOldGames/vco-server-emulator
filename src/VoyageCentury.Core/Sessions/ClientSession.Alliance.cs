using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private const int AbandonAlliance = 693;

    private QuestDefinition? AllianceAssignment(int npc) =>
        Character.Quests.Select(p => QuestBook.Find(p.Id)).FirstOrDefault(q => q is { MoveRequired: > 0 } && q.Giver == npc);

    private bool CancelAlliance(int npc)
    {
        if (TalkingTo != npc || AllianceAssignment(npc) is not { } q) return true;
        if (q.Kind == QuestKind.Deliver)
            foreach (var item in q.GiveItems)
                if (Owned(item.Name) > 0) TakeOwned(item.Name, 1, "(return log)");
        Character.Quests.RemoveAll(p => p.Id == q.Id);
        Save();
        ShowQuests(npc);
        return true;
    }

    private bool RoomForAllianceItems(IEnumerable<QuestItem> items)
    {
        int gear = items.Where(i => Unstackable(i.Name)).Sum(i => Math.Max(1, i.Amount));
        int plain = items.Where(i => !Unstackable(i.Name)).Select(i => i.Name).Distinct()
            .Count(key => !Items.Values.Any(stack => stack.Name == key));
        if (plain <= FreeSlots(Items) && plain + gear <= GearRoom()) return true;
        SystemMessage("Free bag space for all the Alliance items and try again.");
        return false;
    }

    private void RecordCityVisit(int scene)
    {
        if (AtSea || scene % 1000 is not (1 or 2)) return;
        string? city = GameplayData.For(Context.Settings).Ports.FirstOrDefault(p => p.Groups.Contains(scene / 1000))?.Place;
        city = city switch { "Alexander" => "Alexandria", "Zhigu" => "Zhigu(Tianjin)", "Tortue" => "Tortue City", _ => city };
        if (city == null || !Discoveries.Cities.TryGetValue(city, out var port) || Character.Discoveries.Contains(port.Id)) return;
        _ = AuthenticatedDiscoveries;
        Character.Discoveries.Add(port.Id);
        AuthenticatedDiscoveries.Add(port.Id);
        SendTable(ProgressTables.TaskFinding, [FindingRow(port)], clear: false);
        SystemMessage($"Port recorded: {city}.");
        Save();
    }

    private string AllianceObjective(QuestDefinition q)
    {
        var p = Character.Quests.FirstOrDefault(p => p.Id == q.Id);
        if (q.Id >= 950000 && p != null) return StoryInstruction(p, q);
        string text = q.Offer;
        if (q.Requires.Count > 0) text += " Bring " + Join(q.Requires.Select(i => $"{i.Amount} {ItemName(i.Name)}")) + ".";
        return text;
    }

    private int AllianceProgress(QuestDefinition q, QuestProgress p)
    {
        if (q.RaiderTier > 0) return ActiveShipType.Kind == 2 && ShipTier >= q.RaiderTier ? 1 : 0;
        int carried = q.Requires.Count == 0 ? 0 : Carried(q);
        if (q.Id >= 950000)
        {
            if (q.Id == 950301 && p.AllianceStep == 3 && AuthenticatedDiscoveries.Contains(4000905)) return 3 + carried;
            if (q.Id == 950601 && p.AllianceStep == 6) return 6 + carried;
            return p.AllianceStep;
        }
        return q.Findings.Count(AuthenticatedDiscoveries.Contains) + q.Ports.Count(Character.Discoveries.Contains)
            + carried + (q.Id == 95103 ? p.AllianceStep : 0);
    }

    // One persistent step per 0.70 task.ini line. A new stage always needs a new interaction.
    private string StoryInstruction(QuestProgress p, QuestDefinition q) => (p.Id, p.AllianceStep) switch
    {
        (950201, 1) => "Authenticate Poison Stinger and return to the Lemnos master.",
        (950201, 2) => "Talk to the Adventurer Alliance Master in Sicily.",
        (950201, 3) => $"Defeat Killer Bees in Sicily Island Inland ({p.Delivered}/50).",
        (950201, 4) => "Report to the Thassos master.",
        (950301, 1) => "Give Ramesses a box of whiskey.",
        (950301, 2) => "Authenticate Anubis from the Pyramid and report to Ramesses.",
        (950301, 3) => "Authenticate Recovery Leaf and bring ten leaves to the Madagascar master.",
        (950601, 1) => "Speak to the Cyprus master.",
        (950601, 2) => "Return to Ohitte in Alexandria.",
        (950601, 3) => "Investigate the poison with the Sicily master.",
        (950601, 4) => "Authenticate Poisonous Frog and report to the Sicily master.",
        (950601, 5) => $"Return to the Sicily master in {Math.Max(0, p.At - DateTimeOffset.UtcNow.ToUnixTimeSeconds())} seconds.",
        (950601, 6) => "Bring ten Poisonous frog legs to the Cyprus master.",
        (950901, 1) => "Visit the Santa Maria Adventurer Alliance Master.",
        (950901, 2) => "Defeat a Minotaur on the third floor of Crete Maze.",
        (950901, 3) => "Defeat a sea serpent on Santa Maria Island and report at the dock.",
        (950901, 4) => "Report to the Santa Maria master.",
        _ => q.Offer
    };

    private void AllianceKill(string name)
    {
        foreach (var p in Character.Quests)
        {
            if (p.Id == 950201 && p.AllianceStep == 3 && Scene == 1508001 && NameMatches("Killer Bee", name))
            {
                if (++p.Delivered >= 50) p.AllianceStep++;
            }
            else if (p.Id == 950901 && ((p.AllianceStep == 2 && Scene == 1505007 && NameMatches("Minotaur", name))
                || (p.AllianceStep == 3 && Scene == 1509011 && name.Contains("Sea Serpent", StringComparison.OrdinalIgnoreCase))))
                p.AllianceStep++;
            else continue;
            SystemMessage(StoryInstruction(p, QuestBook.Find(p.Id)!));
            SendQuestState();
            Save();
        }
    }

    private void AdvanceAlliance(int npc)
    {
        foreach (var p in Character.Quests)
        {
            if (QuestBook.Find(p.Id) is not { MoveRequired: > 0 } q) continue;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            bool advance = (p.Id, p.AllianceStep, npc) switch
            {
                (95103, 0, 20553) => true,
                (950201, 0, 20551) => true,
                (950201, 1, 20551) => AuthenticatedDiscoveries.Contains(1000009),
                (950201, 2, 20552) => true,
                (950301, 0, 29501) => true,
                (950301, 1, 29501) => Owned("IDName00003446") > 0,
                (950301, 2, 29501) => AuthenticatedDiscoveries.Contains(1000020),
                (950601, 0, 29500) => Character.Discoveries.Contains(3000007),
                (950601, 1, 20550) or (950601, 2, 29500) or (950601, 3, 20552) => true,
                (950601, 4, 20552) => AuthenticatedDiscoveries.Contains(1000013),
                (950601, 5, 20552) => now >= p.At,
                (950901, 0, 29503) or (950901, 1, 29504) => true,
                _ => false
            };
            if (advance)
            {
                if (p.Id == 950301 && p.AllianceStep == 1) TakeOwned("IDName00003446", 1, "(whiskey for Ramesses)");
                // Three game days, using the same clock as crew provisions [time base estimated].
                if (p.Id == 950601 && p.AllianceStep == 4) p.At = now + 3L * Math.Max(1, Sea.Data.Rules.SupplyDaySeconds);
                p.AllianceStep++;
                Save();
            }
            if (p.Id == 95103 && advance) SystemMessage("Authenticate the four stone creatures of Santa Maria, then return to Semarang.");
            else if (p.Id >= 950000 && (advance || npc == q.Giver || npc == q.ReturnTo || npc is >= 29500 and <= 29504 or 20552 or 20551))
                SystemMessage(StoryInstruction(p, q));
        }
    }
}
