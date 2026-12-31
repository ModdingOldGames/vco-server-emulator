using VoyageCentury.Core.Commands;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Network;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions.Handlers;

public sealed class MoveHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.Move;

    public void Handle(ClientSession session, PacketReader reader)
    {
        if (!session.InWorld || session.StallOpen) return;
        float x = reader.ReadSingle();
        float z = reader.ReadSingle();
        if (float.IsFinite(x) && float.IsFinite(z))
        {
            if (!session.AtSea) session.BreakOffCraft();
            session.StopAutoAttack();
            session.StopAutoGather();
            session.StopLootWalk();
            session.StopGroundPick();
            session.OnSeaSteered();
            if (session.Resting) session.StopResting();
            session.MoveTo(x, z);
            session.OnMoveRequested(x, z);
        }
    }
}

/// <summary>0x0f: the client finished loading the scene. At sea the own ship's rigging is sent again (see
/// <see cref="ClientSession.SendShipRigging"/>).</summary>
public sealed class SceneLoadedHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.SceneLoaded;

    public void Handle(ClientSession session, PacketReader reader)
    {
        if (!session.InWorld) return;
        session.SendShipRigging();
        // The Command window rebuilds its On Land row (fun.ini, compose icons by "IF = table,...") when a scene loads and
        // came out wrong after every scene change in audit 3 (compose icons gone, Force Attack and Search twice) until the
        // Skill table arrived again; so the skill tables follow every scene load. The Compose window then needs the MakingItem
        // table announced after them (sent only at login, it opened with an empty skill combo after a scene change, or not at
        // all), as learning a production skill already does.
        session.SendSkillState();
        session.ResendRecipes();
        // the Leave button again once the scene is up: a CanLeaveGroup sent while the client was still loading was lost
        session.ResendLeaveGroup();
        session.ResendInstanceLeave();
        // the auto fire / auto pick-up icons follow the server's state into the new scene
        session.ResendSeaToggles();
        SeaWorld.Of(session.Context).OnSceneLoaded(session);
    }
}

public sealed class InteractHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.Interact;

    public void Handle(ClientSession session, PacketReader reader)
    {
        if (!session.InWorld) return;
        int target = (int)reader.Seek(0x16).ReadUInt32();
        GameData data = session.Context.Data;
        if (session.OnSeaObjectClicked(target)) return;
        if (session.OnDockClicked(target)) return;
        if (session.OnLinkClicked(target)) return;

        if (session.OnGatherSpotClicked(target)) return;
        if (session.OnGroundItemClicked(target)) return;
        session.StopGroundPick();

        if (data.Monsters.TryGetValue(target, out MonsterDefinition? monster) && monster.Scene == session.Scene && session.MaySee(monster))
        {
            // the own deck sailors are allies: a click selects them for a heal or buff, it never attacks
            if (BoardingDirectory.Of(session.Context).AllySailor(session, monster.Id) != null) session.SelectSailor(monster);
            // a guard: an honest captain's click talks to it; a marked one's (or Ctrl+click, the force attack) attacks
            else if (monster.Guard && session.TalkToGuard(monster, reader.Length > 0x1e ? reader.Seek(0x1e).ReadByte() : 0))
                Log.Info(session.Tag, $"{session.Name} talks to the {monster.Name} {monster.Id}");
            else
            {
                Log.Debug(session.Tag, $"{session.Name} attacks {monster.Name}");
                session.StartAutoAttack(monster);
            }
        }
        else if (data.Npcs.TryGetValue(target, out NpcDefinition? npc) && npc.Scene == session.Scene)
        {
            Log.Info(session.Tag, $"{session.Name} talks to {npc.Name}");
            session.StopAutoAttack();
            // an NPC has no Command window functions: the selection event clears what the last selection enabled
            session.SendPlainSelection(npc.Id, $"(select {npc.Name})");
            if (npc.Board.Length > 0)
            {
                session.OpenBountyBoard(npc);
                return;
            }
            session.OnNpcTalked(npc.Id);
            session.Talk(npc);
        }
        else if (session.ClickPet(target))
        {
        }
        else if (session.Context.World.Sessions.FirstOrDefault(other => other.ObjectId == target) is { } player)
        {
            session.SelectPlayer(player);
            int modifier = reader.Length > 0x1e ? reader.Seek(0x1e).ReadByte() : 0;
            if (!session.OnPlayerClicked(player, modifier) && !session.OnPlayerAttackClick(player, modifier))
                Log.Debug(session.Tag, $"{session.Name} clicked player object {target}");
        }
        else
        {
            Log.Missing(session.Tag, $"interact with unknown object {target}", reader.Data);
        }
    }
}

public sealed class DialogueOptionHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.DialogueOption;

    public void Handle(ClientSession session, PacketReader reader)
    {
        if (!session.InWorld) return;
        int target = (int)reader.ReadUInt32();
        reader.ReadUInt32();
        int option = reader.ReadUInt16();
        Log.Debug(session.Tag, $"{session.Name} picks dialogue option {option} of object {target}");
        session.ChooseOption(target, (DialogueAction)option);
    }
}

public sealed class ServiceChatHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.ServiceChat;

    public void Handle(ClientSession session, PacketReader reader)
    {
        string text = WireText.Decode(reader.ReadCString());
        Log.Info(session.Tag, $"{session.Name} to GM: {text}");
        session.Send(ChatPackets.ServiceChat("ECHO", text), "(service chat echo)");
        session.Send(ChatPackets.ServiceChat("GM", "Your message has been written to the server log."), "(service chat reply)");
    }
}

public sealed class TextCommandHandler : IMessageHandler
{
    private readonly CommandRouter _commands;
    private readonly int _textOffset;
    private readonly bool _alwaysCommand;

    public TextCommandHandler(ClientMsg id, int textOffset, CommandRouter commands, bool alwaysCommand = false)
    {
        Id = id;
        _textOffset = textOffset;
        _commands = commands;
        _alwaysCommand = alwaysCommand;
    }

    public ClientMsg Id { get; }

    public void Handle(ClientSession session, PacketReader reader)
    {
        if (!session.InWorld) return;
        session.ExchangeTargetId = Id == ClientMsg.HashedCommand ? (int)reader.Seek(0x16).ReadUInt32() : 0;
        // letters beyond Latin-1 come as UTF-8: from here on one character is one letter, for every length limit and name
        string text = WireText.Decode(reader.Seek(_textOffset).ReadCString());
        if (text.Length == 0) return;
        // 0.70 sends a plain chat line (0x0b) with every space replaced by 0x03 (UILogic_Main), so it is never read as
        // command words; commands keep real spaces between their words (0x03 may still join the words of a free-text
        // argument, e.g. a guild description), so only a 0x0b line with 0x03 and no space at all is such a chat line.
        bool chatOnly = !_alwaysCommand && text[0] != '#' && text.IndexOf(' ') < 0 && text.IndexOf('\u0003') >= 0;
        if (chatOnly) text = text.Replace('\u0003', ' ');

        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return;
        // A channel prefix ("c4 ...", "c5 name ...") stays a command even when the 0.70 client joined it with 0x03.
        if (chatOnly && words[0].Length == 2 && words[0][0] == 'c' && char.IsAsciiDigit(words[0][1])) chatOnly = false;

        // A fallen captain acts again only after Return to Homeland (4aad9fc); a GM's slash commands are not play and stay
        // usable (QA: end a siege, revive, teleport while the GM's own character lies fallen). The Codex only reads the book
        // (Search / Page / Home / List): dropping its words left the window waiting for an answer while the ship was sunk.
        if (session.AwaitingReturn && !chatOnly && words[0] is not ("GoHome" or "AskLogout" or "CancelLogout" or "Codex")
            && (text.StartsWith('#') || text.StartsWith('/') || _alwaysCommand || _commands.Knows(words[0]))
            && words[0] is not ("c4" or "c5" or "TeamChat" or "GuildChat")
            && !words[0].Equals("/help", StringComparison.OrdinalIgnoreCase)
            && !(text.StartsWith('/') && CommandRouter.IsGmSlashCommand(words[0]) && CommandRouter.IsAdmin(session))) return;

        if (text.StartsWith('/'))
        {
            Log.Info(session.Tag, $"{session.Name} slash command: {text}");
            _commands.Slash(session, words);
        }
        else if (text.StartsWith('#'))
        {
            // Native path: the client's own route ("findpath (auto route-seek)" option, GameProj RealAstar over the PATH
            // grid), up to 31 waypoints. Followed leg by leg and validated like a click (see ClientSession.FollowPath).
            IReadOnlyList<(float X, float Z)>? path = OpenVCO.Protocol.ClientMessages.Text(reader.Data).Path;
            List<(float X, float Z)> points = path?.Where(p => float.IsFinite(p.X) && float.IsFinite(p.Z)).ToList() ?? [];
            Log.Debug(session.Tag, $"{session.Name} sent a native path of {points.Count} point(s)");
            if (points.Count == 0 || session.StallOpen) return;
            if (!session.AtSea) session.BreakOffCraft();
            session.StopAutoAttack();
            session.StopAutoGather();
            session.StopLootWalk();
            session.StopGroundPick();
            session.OnSeaSteered();
            if (session.Resting) session.StopResting();
            session.FollowPath(points);
            session.OnMoveRequested(points[^1].X, points[^1].Z);
        }
        else if (_alwaysCommand && !chatOnly)
        {
            if (!_commands.Execute(session, words))
                Log.Missing(session.Tag, $"command '{(text.Length > 60 ? text[..60] : text)}'", reader.Data);
        }
        else if (!chatOnly && _commands.Knows(words[0]) && _commands.Execute(session, words))
        {
        }
        else if (session.ChatAllowed("say", ref text))
        {
            // 0x0b is chat unless it is a command the server can run: a line that merely starts with a command word
            // ("Buy low in one port, ...") is said, not reported as a broken command.
            Log.Info(session.Tag, $"{session.Name} says: {text}");
            session.Send(ChatPackets.Chat(ProtocolConstants.SelfObjectId, text), "(chat echo)");
            session.ToOthers(ChatPackets.Chat(session.ObjectId, text), $"(chat from {session.Name})");
        }
    }
}
