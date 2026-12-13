using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// NPC sea combat (docs/sea-combat.md). The beta has no command for these: PirateAnswer 1|0 is the yes/no of the pirates'
/// bribe ShowQBox; SeaInstances lists the sea instances (where, level, boss afloat or sunk).
/// </summary>
public sealed class SeaCommands : ITextCommand
{
    public IEnumerable<string> Names => [SeaWorld.PirateAnswerCommand, "SeaInstances"];

    public bool Execute(ClientSession session, string[] words)
    {
        SeaWorld sea = SeaWorld.Of(session.Context);
        switch (words[0])
        {
            case SeaWorld.PirateAnswerCommand when words.Length >= 2:
                sea.AnswerEncounter(session, words[1] == "1");
                return true;
            case "SeaInstances":
                if (sea.Instances.Count == 0)
                {
                    session.SystemMessage("There are no sea instances.");
                    return true;
                }
                foreach (SeaInstanceState instance in sea.Instances)
                {
                    SeaNpcState? boss = sea.All.FirstOrDefault(ship => ship.Definition.Id == instance.BossId);
                    session.SystemMessage($"{instance.Definition.Name}: scene {instance.Definition.Scene} near ({instance.X:F0}, {instance.Z:F0}), "
                        + $"Sea Battle {instance.Definition.MinSeaBattleLevel}+, {instance.Ships.Count} ships"
                        + (boss != null ? $", boss {boss.Definition.Name} {(boss.Dead || boss.Gone ? "sunk" : "afloat")}" : ""));
                }
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// GM / QA "/encounter [kind ...]": a random encounter for this captain now, through the same path as the dice (pirates
    /// demand a bribe in the ShowQBox, or attack; a wanted captain meets the navy). Used to test that Auto Navigate stops on an
    /// ambush. Kind words force one ship each (seacombat.json Kinds: "/encounter armed raiding" = an Armed ship that rams and
    /// a Raiding ship that boards). False for any other word (the router then tries the other slash commands).
    /// </summary>
    public static bool Slash(ClientSession session, string[] words)
    {
        // "/bribe [pay|refuse]": answer the pirates' demand from the chat line (the bribe box is then resolved by the server)
        if (words.Length > 0 && words[0].Equals("/bribe", StringComparison.OrdinalIgnoreCase))
        {
            bool pay = words.Length < 2 || !(words[1].Equals("refuse", StringComparison.OrdinalIgnoreCase) || words[1] == "0" || words[1].Equals("fight", StringComparison.OrdinalIgnoreCase));
            SeaWorld.Of(session.Context).AnswerEncounter(session, pay, fromBox: false);
            return true;
        }
        if (words.Length == 0 || words[0] != "/encounter") return false;
        SeaWorld sea = SeaWorld.Of(session.Context);
        if (!session.AtSea || session.SeaSunk) session.SystemMessage("/encounter: only afloat at sea.");
        else if (sea.PendingFor(session) != null || sea.EncounterShipsOf(session).Any()) session.SystemMessage("/encounter: an encounter is already under way.");
        else
        {
            var kinds = new List<string>();
            foreach (string word in words.Skip(1))
            {
                string? kind = sea.Combat.Kinds.FirstOrDefault(k => k.Name.Equals(word, StringComparison.OrdinalIgnoreCase))?.Name;
                if (kind == null)
                {
                    session.SystemMessage($"/encounter: no ship kind {word} ({string.Join(", ", sea.Combat.Kinds.Select(k => k.Name.ToLowerInvariant()))}).");
                    return true;
                }
                kinds.Add(kind);
            }
            sea.BeginEncounter(session, 0, kinds.Count > 0 ? kinds : null);
        }
        return true;
    }
}
