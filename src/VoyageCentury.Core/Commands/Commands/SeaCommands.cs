using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// NPC sea combat (docs/sea-combat.md). The beta has no command for these: PirateAnswer 1|0 is the yes/no of the pirates'
/// bribe ShowQBox; SeaInstances lists the sea instances (where, level, boss afloat or sunk). SetupTorpedo (the ship window's
/// mine command, 0.70 wn_3dwnd / UILogic_Main) asks to lay a mine: the server answers "scShowBombArea reach" and the client
/// aims; "csPutDownBomb x z" lays it there (BBO 203 names, ClientSession.BeginMineAim / PutDownMine).
/// </summary>
public sealed class SeaCommands : ITextCommand
{
    public IEnumerable<string> Names => [SeaWorld.PirateAnswerCommand, SeaWorld.QuestBattleAnswerCommand, "SeaInstances", "Amity", "SetupTorpedo", "csPutDownBomb", "SailorAi", ClientSession.ThrowerFunction];

    public bool Execute(ClientSession session, string[] words)
    {
        SeaWorld sea = SeaWorld.Of(session.Context);
        switch (words[0])
        {
            case SeaWorld.PirateAnswerCommand when words.Length >= 2:
                sea.AnswerEncounter(session, words[1] == "1");
                return true;
            case SeaWorld.QuestBattleAnswerCommand when words.Length >= 2:
                sea.AnswerQuestBattle(session, words[1] == "1");
                return true;
            // SailorAi 0|1|2 (the boarding deck's panel): the captain's sailors attack the enemy sailors, mast or the hooks
            case "SailorAi" when words.Length >= 2 && int.TryParse(words[1], out int order):
                session.SailorOrder(order);
                return true;
            case "SailorAi":
                return true;
            case "Amity":
                session.ReportNationAmity();
                return true;
            case "SetupTorpedo":
                session.BeginMineAim();
                return true;
            case ClientSession.ThrowerFunction:
                session.UseShipThrower();
                return true;
            case "csPutDownBomb" when words.Length >= 3
                && float.TryParse(words[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                && float.TryParse(words[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z):
                session.PutDownMine(x, z);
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
        if (words.Length > 0 && words[0].Equals("/amity", StringComparison.OrdinalIgnoreCase))
        {
            session.ReportNationAmity();
            return true;
        }
        if (words.Length > 0 && words[0].Equals("/traffic", StringComparison.OrdinalIgnoreCase)) return Traffic(session, words);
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

    /// <summary>
    /// GM / QA "/traffic": the ambient traffic of this world map (SeaWorld.Traffic); "/traffic launch &lt;class&gt; [port]" sends
    /// one ship of a class now (from that port when given); "/traffic hour &lt;0-23|off&gt;" pins the hour the traffic reads.
    /// </summary>
    private static bool Traffic(ClientSession session, string[] words)
    {
        SeaWorld sea = SeaWorld.Of(session.Context);
        if (words.Length >= 3 && words[1].Equals("hour", StringComparison.OrdinalIgnoreCase))
        {
            sea.TrafficHourOverride = int.TryParse(words[2], out int hour) ? Math.Clamp(hour, 0, 23) : null;
            session.SystemMessage($"/traffic: the traffic reads game hour {sea.TrafficHour} ({(sea.TrafficNight ? "night" : "day")}).");
            return true;
        }
        if (!SeaWorld.IsOceanScene(session.Scene) || session.Mover == null)
        {
            session.SystemMessage("/traffic: only on the world map.");
            return true;
        }
        if (words.Length >= 3 && words[1].Equals("launch", StringComparison.OrdinalIgnoreCase))
        {
            SeaTrafficClass? type = sea.TrafficRules.Classes.FirstOrDefault(c => c.Key.Equals(words[2], StringComparison.OrdinalIgnoreCase));
            if (type == null)
            {
                session.SystemMessage($"/traffic: no class {words[2]} ({string.Join(", ", sea.TrafficRules.Classes.Select(c => c.Key))}).");
                return true;
            }
            string? port = words.Length >= 4 ? string.Join(' ', words.Skip(3)) : null;
            SeaNpcState? ship = sea.LaunchTraffic(type, session.Scene, [session.Mover.Now()], port);
            session.SystemMessage(ship == null ? $"/traffic: no lane for {type.Key} here."
                : $"/traffic: {ship.Definition.Name} of {ship.Definition.Nation} sails for {ship.Definition.Destination} (id {ship.Definition.Id}).");
            return true;
        }
        session.SystemMessage(sea.TrafficReport(session.Scene));
        return true;
    }
}
