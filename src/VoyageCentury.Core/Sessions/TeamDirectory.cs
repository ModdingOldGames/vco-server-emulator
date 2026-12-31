using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed class Team
{
    public Team(int id, ClientSession leader)
    {
        Id = id;
        Members.Add(leader);
    }

    public int Id { get; }

    public List<ClientSession> Members { get; } = [];

    public int OceanMode { get; set; }
    public int LootMode { get; internal set; }
    public int NextLoot { get; internal set; }
    public ClientSession? Quartermaster { get; internal set; }
    public Dictionary<ClientSession, string> Roles { get; } = [];

    public string Role(ClientSession member)
    {
        if (Roles.TryGetValue(member, out string? role)) return role;
        if (!member.IsBot) return "Player";
        // the medic is a bot who may use a Medicine Cabinet (an Armed Businessman), else the first one: he still revives and shields
        List<ClientSession> bots = Members.Where(m => m.IsBot).OrderBy(m => m.MayHeal ? 0 : 1).ToList();
        return bots.IndexOf(member) switch { 0 => "Medic", 1 => "Guard", _ => "Attack" };
    }

    public ClientSession Leader => Members[0];
}

public static class TeamDirectory
{
    public const int MaxMembers = 5;
    public const int InviteSeconds = 60;
    public const int OceanModes = 2;
    public const string RequestKind = "Team";
    public const string AcceptCommand = RequestKind + " 1";
    public const string DeclineCommand = RequestKind + " 0";

    private static int _nextId;

    public static bool UseRequestIcon { get; set; }

    public static void Invite(ClientSession inviter, string name)
    {
        ClientSession? target = inviter.Context.World.FindPlayer(name);
        if (target == null && VoyageCentury.Core.Population.BotPopulation.Find(inviter.Context)?.RequestPromotion(name, inviter.Name) == true)
        {
            // An online population character without a session (abstract tier): it logs in and the invitation follows.
            inviter.SystemMessage($"{name} will get your invitation in a moment.");
            return;
        }
        if (target == null || !target.InWorld)
        {
            inviter.SystemMessage($"{name} is not online.");
            return;
        }
        if (target == inviter)
        {
            inviter.SystemMessage("You cannot invite yourself.");
            return;
        }
        Team? team = inviter.Team;
        if (team != null && team.Leader != inviter)
        {
            inviter.SystemMessage("Only the team leader can invite players.");
            return;
        }
        if (team != null && team.Members.Count >= MaxMembers)
        {
            inviter.SystemMessage("The team is full.");
            return;
        }
        if (target.Team != null)
        {
            inviter.SystemMessage($"{target.Name} is already in a team.");
            return;
        }
        if (!target.TeamEnabled)
        {
            inviter.SystemMessage($"{target.Name} refuses team invitations.");
            return;
        }
        ClientSession? pending = PendingInviter(target);
        if (pending != null && pending != inviter)
        {
            inviter.SystemMessage($"{target.Name} is answering another invitation.");
            return;
        }

        target.TeamInviter = inviter;
        target.TeamInvitedAt = GameClock.TickCount64;
        string text = $"{inviter.Name} invites you to join a team.";
        if (UseRequestIcon && target.Scene == inviter.Scene)
            target.Send(UiPackets.ShowRequest(inviter.ObjectId, text, RequestKind), $"(team request from {inviter.Name})");
        else
            target.Send(UiPackets.ShowQuestionBox(text, AcceptCommand, DeclineCommand), $"(team invitation from {inviter.Name})");
        inviter.SystemMessage($"You invited {target.Name} to your team.");
        Log.Info(inviter.Tag, $"{inviter.Name} invites {target.Name} to a team");
    }

    public static void Answer(ClientSession invitee, bool accept)
    {
        ClientSession? inviter = PendingInviter(invitee);
        invitee.TeamInviter = null;
        if (inviter == null)
        {
            if (accept) invitee.SystemMessage("The invitation is no longer valid.");
            return;
        }
        if (!accept)
        {
            inviter.SystemMessage($"{invitee.Name} declined your invitation.");
            return;
        }
        if (invitee.Team != null)
        {
            invitee.SystemMessage("You are already in a team.");
            return;
        }
        Team? team = inviter.Team;
        if (team != null && (team.Leader != inviter || team.Members.Count >= MaxMembers))
        {
            invitee.SystemMessage(team.Leader != inviter ? "The invitation is no longer valid." : "The team is full.");
            return;
        }
        if (team == null)
        {
            team = new Team(Interlocked.Increment(ref _nextId), inviter);
            inviter.Team = team;
            Join(inviter, team);
        }
        team.Members.Add(invitee);
        invitee.Team = team;
        Join(invitee, team);
        Publish(team);
        Tell(team, $"{invitee.Name} joined the team.");
        Log.Info(invitee.Tag, $"{invitee.Name} joins team {team.Id} of {team.Leader.Name}");
    }

    public static void Leave(ClientSession member)
    {
        Team? team = member.Team;
        if (team == null)
        {
            member.SystemMessage("You are not in a team.");
            return;
        }
        Remove(team, member, connected: true);
        member.SystemMessage("You left the team.");
        Tell(team, $"{member.Name} left the team.");
    }

    public static void Kick(ClientSession leader, string name)
    {
        Team? team = leader.Team;
        if (team == null)
        {
            leader.SystemMessage("You are not in a team.");
            return;
        }
        if (leader.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            Leave(leader);
            return;
        }
        if (team.Leader != leader)
        {
            leader.SystemMessage("Only the team leader can remove members.");
            return;
        }
        ClientSession? member = team.Members.FirstOrDefault(other => other.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (member == null)
        {
            leader.SystemMessage($"{name} is not in your team.");
            return;
        }
        Remove(team, member, connected: true);
        member.SystemMessage("You were removed from the team.");
        Tell(team, $"{member.Name} was removed from the team.");
    }

    /// <summary>"ChangeCaptain &lt;name&gt;": the 0.70 team page's promote button [RE]; the leader hands the team over.</summary>
    public static void ChangeLeader(ClientSession leader, string name)
    {
        Team? team = leader.Team;
        if (team == null)
        {
            leader.SystemMessage("You are not in a team.");
            return;
        }
        if (team.Leader != leader)
        {
            leader.SystemMessage("Only the team leader can hand over the lead.");
            return;
        }
        ClientSession? member = team.Members.FirstOrDefault(other => other.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (member == null || member == leader)
        {
            leader.SystemMessage($"{name} is not in your team.");
            return;
        }
        team.Members.Remove(member);
        team.Members.Insert(0, member);
        Publish(team);
        Tell(team, $"{member.Name} is now the team leader.");
    }

    public static void SetOceanMode(ClientSession leader, int mode)
    {
        Team? team = leader.Team;
        if (team == null || mode < 0 || mode >= OceanModes) return;
        if (team.Leader != leader)
        {
            leader.SystemMessage("Only the team leader can change the sailing mode.");
            leader.SetProperty("TeamOceanMode", team.OceanMode);
            return;
        }
        team.OceanMode = mode;
        foreach (ClientSession member in team.Members)
        {
            member.SetProperty("TeamOceanMode", mode);
            member.PublishPartyStatus();
        }
    }

    public static void SetRole(ClientSession leader, string name, string role)
    {
        if (leader.Team is not { } team || team.Leader != leader || role is not ("Medic" or "Guard" or "Attack")) return;
        var bot = team.Members.FirstOrDefault(m => m.IsBot && m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (bot == null) return;
        team.Roles[bot] = role;
        bot.UpdatePartyRole();
        Tell(team, $"{bot.Name} will serve as {role}.");
        foreach (var m in team.Members) m.PublishPartyStatus();
    }

    public static void SetLoot(ClientSession leader, int mode, string name = "")
    {
        if (leader.Team is not { } team || team.Leader != leader || mode is < 0 or > 3)
        {
            leader.SystemMessage("Only the team leader can choose loot distribution.");
            return;
        }
        var recipient = team.Members.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (mode == 3 && recipient == null) return;
        team.Quartermaster = mode == 3 ? recipient : null;
        team.NextLoot = 0;
        team.LootMode = mode;
        string rule = mode switch { 0 => "killer", 1 => "leader", 2 => "round robin", _ => recipient!.Name };
        Tell(team, $"Team loot goes to {rule}. Only nearby members can receive it.");
        foreach (var m in team.Members) m.PublishPartyStatus();
    }

    public static void Chat(ClientSession from, string text)
    {
        Team? team = from.Team;
        if (team == null)
        {
            from.SystemMessage("You are not in a team.");
            return;
        }
        var order = text.ToLowerInvariant().Trim();
        var words = order.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 1 && words[0] is "all" or "bots" or "party" or "everyone") order = string.Join(' ', words.Skip(1));
        if (from == team.Leader)
        {
            foreach (var m in team.Members.Where(m => m.IsBot))
            {
                string command = words.Length > 1 && words[0].Equals(m.Name, StringComparison.OrdinalIgnoreCase) ? words[1] : order;
                if (command is "stay" or "hold" or "wait")
                {
                    m.PartyHold = true;
                    if (!m.AtSea) m.StopAutoAttack(); // it strikes back when something strikes it (ClientSession.Retort)
                }
                if (command is "follow" or "come" or "assist" or "attack" or "kill" or "summon" or "tp") m.PartyHold = false;
            }
        }
        if (order is "loot me" or "loot share" or "loot you" or "loot normal")
        {
            SetLoot(from, order switch { "loot me" => 1, "loot share" => 2, _ => 0 });
            return;
        }
        // "loot <member>": that teammate is the quartermaster (the party window's fourth choice)
        if (words.Length == 2 && words[0] == "loot" && team.Members.Any(m => m.Name.Equals(words[1], StringComparison.OrdinalIgnoreCase)))
        {
            SetLoot(from, 3, words[1]);
            return;
        }
        foreach (ClientSession member in team.Members) member.SendChannelChat(ChatChannel.Team, from, text);
        Log.Info(from.Tag, $"{from.Name} to team {team.Id}: {text}");
    }

    public static void Refresh(ClientSession member)
    {
        if (member.Team != null) Publish(member.Team);
    }

    public static void Disconnect(ClientSession session)
    {
        foreach (ClientSession other in session.Context.World.Sessions)
        {
            if (other.TeamInviter == session) other.TeamInviter = null;
        }
        session.TeamInviter = null;
        Team? team = session.Team;
        if (team == null) return;
        Remove(team, session, connected: false);
        Tell(team, $"{session.Name} left the team.");
    }

    private static ClientSession? PendingInviter(ClientSession invitee)
    {
        ClientSession? inviter = invitee.TeamInviter;
        if (inviter == null || !inviter.InWorld) return null;
        return GameClock.TickCount64 - invitee.TeamInvitedAt > InviteSeconds * 1000L ? null : inviter;
    }

    private static void Join(ClientSession member, Team team)
    {
        member.SetProperty("TeamNum", team.Id, visibleToOthers: true);
        member.SetProperty("TeamOceanMode", team.OceanMode);
    }

    private static void Part(ClientSession member)
    {
        member.Team = null;
        member.PartyHold = false;
        member.Send(UiPackets.Custom("PartyStatus 0 0 0"), "(clear team vitals)");
        member.SetProperty("TeamNum", 0, visibleToOthers: true);
        member.SetProperty("TeamOceanMode", 0);
        member.Send(TablePackets.Clear(GameTables.Team), "(clear Team)");
    }

    private static void Remove(Team team, ClientSession member, bool connected)
    {
        ClientSession leader = team.Leader;
        team.Members.Remove(member);
        member.PartyHold = false;
        team.Roles.Remove(member);
        if (team.Quartermaster == member)
        {
            team.Quartermaster = null;
            team.LootMode = 0;
        }
        if (connected) Part(member);
        else member.Team = null;
        if (connected) InstanceDirectory.Of(member.Context).LeftTeam(member);

        // bots the last player leaves behind go their own ways: as a team among themselves they could not be invited again (player report 2026-12-28)
        if (team.Members.Count <= 1 || !member.IsBot && team.Members.All(other => other.IsBot))
        {
            foreach (ClientSession last in team.Members.ToList())
            {
                Part(last);
                last.SystemMessage("The team has been disbanded.");
                InstanceDirectory.Of(last.Context).LeftTeam(last);
            }
            team.Members.Clear();
            return;
        }
        Publish(team);
        if (team.Leader != leader) Tell(team, $"{team.Leader.Name} is now the team leader.");
    }

    private static void Publish(Team team)
    {
        if (GameTables.Team.Columns.Length < 3) return;
        List<object[]> rows = team.Members
            .Select(member => new object[] { member.Name, member.Portrait, $"{member.ObjectId}.0" })
            .ToList();
        foreach (ClientSession member in team.Members)
        {
            member.Send(TablePackets.Clear(GameTables.Team), "(clear Team)");
            member.Send(TablePackets.Rows(GameTables.Team, rows), "(Team)");
            member.PublishPartyStatus(force: true);
        }
    }

    private static void Tell(Team team, string text)
    {
        foreach (ClientSession member in team.Members) member.SystemMessage(text);
    }
}
