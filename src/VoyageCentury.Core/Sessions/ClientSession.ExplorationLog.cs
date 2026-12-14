using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    // BBO's Exploration Log postdates this world. Group the playable catalogue by
    // coast, including records from before the journal was introduced.
    private static readonly string[] Regions =
    [
        "Mediterranean", "Northern Europe", "Atlantic Coast", "Africa", "Indian Ocean",
        "Far East", "New World", "World Ocean"
    ];

    private static int Coast(int group) => group switch
    {
        >= 1016 and <= 1034 or >= 1501 and <= 1508 and not 1503 => 0,
        >= 1001 and <= 1008 or 1035 => 1,
        >= 1010 and <= 1012 or 1036 or 1037 or 1509 => 2,
        >= 1038 and <= 1043 or 1503 => 3,
        >= 1044 and <= 1049 => 4,
        >= 1050 and <= 1060 or 1510 => 5,
        1601 or 1602 or 1603 or 1521 => 6,
        _ => 7
    };

    private int FindingCoast(DiscoveryDefinition d)
    {
        if (d.Scene / 1000 != 1000) return Coast(d.Scene / 1000);
        var closest = Gameplay.Ports.Where(p => p.Map == d.Scene && p.Groups.Count > 0)
            .MinBy(p => (p.X - d.X) * (p.X - d.X) + (p.Z - d.Z) * (p.Z - d.Z));
        return closest == null ? 7 : Coast(closest.Groups[0]);
    }

    private void RecordFieldwork(int scene, string activity)
    {
        string key = $"{Coast(scene / 1000)}:{activity}";
        var counts = Character.ExplorationCounts;
        counts[key] = Math.Min(2500, counts.GetValueOrDefault(key) + 1);
    }

    public sealed record FieldEntry(int Group, string Label, int Amount, int Goal, int Points, int Site = 0);
    public List<FieldEntry> FieldJournal(int region)
    {
        var entries = new List<FieldEntry>();
        void Field(int group, string key, string label, int goal, int points)
        {
            int amount = Character.ExplorationCounts.GetValueOrDefault($"{region}:{key}");
            entries.Add(new(group, label, Math.Min(amount, goal), goal, points));
        }

        if (Context.Data.Monsters.Values.Any(m => Coast(m.Scene / 1000) == region))
        {
            Field(0, "wildlife", "Local hunts", 25, 50);
            Field(0, "wildlife", "Seasoned hunter", 250, 150);
            Field(0, "wildlife", "Master hunter", 2500, 500);
        }
        foreach (var (skill, label) in new[] { ("SKILL_LUMBER", "Logs collected"), ("SKILL_MINING", "Ore mined"), ("SKILL_HALIEUTICS", "Fishing catches") })
            if (Gameplay.Nodes.Any(n => n.Skill == skill && Coast(n.Scene / 1000) == region))
                Field(1, skill, label, 50, 100);

        // A discovery counts when found, including after authentication or sale of its proof.
        var findings = Discoveries.Spots.Where(d => FindingCoast(d) == region).OrderBy(d => d.Grade).ThenBy(d => d.Id).ToArray();
        foreach (var d in findings)
        {
            int group = d.Category switch { "plant" or "animal" => 0, "conch" => 1, _ => 2 };
            entries.Add(new(group, d.Name, Character.Discoveries.Contains(d.Id) ? 1 : 0, 1, 25 * Math.Clamp(d.Grade, 1, 10),
                d.AtSea && d.Scene > 0 ? d.Id : 0));
        }
        if (findings.Length >= 5)
            entries.Insert(0, new(2, "Authenticated discoveries", Math.Min(5, findings.Count(d => AuthenticatedDiscoveries.Contains(d.Id))), 5, 100));
        return entries;
    }

    // Server balance for 0.70. Rare Gold is the original DJ007069 item.
    private static readonly (int Goal, string Label, int Silver, int Gold)[] Milestones =
    [
        (25, "500 silver", 500, 0), (100, "2,000 silver", 2000, 0), (250, "Rare Gold (3)", 0, 3),
        (500, "Rare Gold (8)", 0, 8), (1000, "Rare Gold (20)", 0, 20)
    ];

    // Use dedicated findings authenticators (including Pascal). Tavern keepers
    // who accept proof as a convenience are not exploration reward agents.
    private static bool ExplorationAgent(NpcDefinition npc) =>
        npc.Name is "Identifier" or "Pascal" || npc.Extra.Any(o => o.Option == AuthenticateDiscoveriesOption);

    private const int ExplorationRewards = 692, ExplorationPayout = 18000;

    private int ExplorationScore(int region) => FieldJournal(region).Where(e => e.Amount >= e.Goal).Sum(e => e.Points);

    private bool HandleExplorationRewards(int target, int option)
    {
        int index = option - ExplorationPayout;
        if (option != ExplorationRewards && (index < 0 || index >= Regions.Length * Milestones.Length)) return false;
        if (TalkingTo != target || !Context.Data.Npcs.TryGetValue(target, out var npc) ||
            !ExplorationAgent(npc) || !NearbyIdentifier(target))
        {
            SystemMessage("Speak to a nearby findings authenticator to collect exploration rewards.");
            return true;
        }

        // Include the milestone in each choice. A repeated click cannot spend
        // the next available reward, even if several were earned at once.
        if (option != ExplorationRewards)
            ClaimExploration(index / Milestones.Length, index % Milestones.Length);
        var choices = new List<(DialogueEntry, int, string)>();
        for (int region = 0; region < Regions.Length; region++)
        {
            int points = ExplorationScore(region);
            for (int i = 0; i < Milestones.Length; i++)
            {
                var m = Milestones[i];
                if (points < m.Goal || Character.ExplorationClaims.Contains($"{region}:{m.Goal}")) continue;
                choices.Add((DialogueEntry.Option, ExplorationPayout + region * Milestones.Length + i,
                    $"{Regions[region]} ({m.Goal} pts) - {m.Label}"));
                break;
            }
        }
        choices.Insert(0, (DialogueEntry.Text, 0, choices.Count == 0 ? "You have no exploration rewards to collect."
            : "Select an exploration reward to collect."));
        choices.Add((DialogueEntry.Option, ByeOption, "Goodbye"));
        Send(ChatPackets.NpcDialogue(target, choices), "(exploration rewards)");
        return true;
    }

    private void ClaimExploration(int region, int selected)
    {
        int points = ExplorationScore(region);
        for (int i = 0; i < Milestones.Length; i++)
        {
            var m = Milestones[i];
            string key = $"{region}:{m.Goal}";
            if (m.Goal > points || Character.ExplorationClaims.Contains(key)) continue;
            if (i != selected) break;
            if (m.Gold > 0 && !ReceiveIntoBag("DJ007069", Context.Data.PhotoOf("DJ007069"), m.Gold, "(exploration reward)"))
            {
                SystemMessage("Make room in your bag to claim this reward.");
                return;
            }
            if (m.Silver > 0)
            {
                if (Money > int.MaxValue - m.Silver) { SystemMessage("Make room in your purse first."); return; }
                SetMoney(Money + m.Silver);
            }
            Character.ExplorationClaims.Add(key);
            RefreshLoad();
            Save();
            SystemMessage($"{Regions[region]} exploration reward: {m.Label}.");
            return;
        }
        SystemMessage("No unclaimed reward at your current exploration score.");
    }
}
