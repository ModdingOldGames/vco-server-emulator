using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private string _lastPartyStatus = "";
    private bool _failedPartySelection;

    // One world-map encounter per convoy. Independent ships, including those ordered
    // to stay behind, remain responsible for their own encounters.
    internal ClientSession? EscortCaptain => IsBot && OnOcean && !PartyHold && Team is { OceanMode: 0 } team
        && !team.Leader.IsBot && !team.Leader.SeaSunk && InPartyRange(team.Leader, 100) ? team.Leader : null;

    // The original Team table remains three columns. Health, role and availability travel
    // separately so a transient change never clears the portraits, buffs or selection.
    public void PublishPartyStatus(bool force = false)
    {
        if (Team is not { } team) return;
        var rows = team.Members.Select(m =>
            $"{m.ObjectId},{(m.AtSea ? m.ShipHull : m.Hp)},{(m.AtSea ? m.ShipHullMax : m.MaxHp)},{(m.AtSea ? m.ShipSail : m.Sp)},{(m.AtSea ? m.FleetSailMax : m.MaxSp)},{team.Role(m)},{(SamePartyArea(m) ? 1 : 0)}");
        string status = $"PartyStatus {team.LootMode} {team.Quartermaster?.ObjectId ?? 0} {team.OceanMode} {string.Join(" ", rows)}";
        if (!force && _lastPartyStatus == status) return;
        _lastPartyStatus = status;
        Send(UiPackets.Custom(status), "(team vitals)");
    }

    private bool SamePartyArea(ClientSession m) =>
        m.InWorld && m.Scene == Scene && m.Copy == Copy && m.AtSea == AtSea && m.Team == Team;

    private bool InPartyRange(ClientSession m, float reach)
    {
        if (!SamePartyArea(m) || Mover == null || m.Mover == null) return false;
        var (x, z) = Mover.Now();
        var (a, b) = m.Mover.Now();
        return (a - x) * (a - x) + (b - z) * (b - z) <= reach * reach;
    }

    private List<ClientSession> PartyRecipients() => Team?.Members.Where(m =>
        m == this || InPartyRange(m, AtSea ? 120 : 40) && m.Hp > 0 && !m.SeaSunk).ToList() ?? [this];

    private ClientSession RewardRecipient(List<ClientSession> nearby)
    {
        if (Team is not { } team || nearby.Count < 2) return this;
        return team.LootMode switch
        {
            1 when nearby.Contains(team.Leader) => team.Leader,
            2 => nearby[team.NextLoot++ % nearby.Count],
            3 when team.Quartermaster != null && nearby.Contains(team.Quartermaster) => team.Quartermaster,
            _ => this
        };
    }

    public void SelectTeammate(int id)
    {
        // the boarding deck's crew panel: a portrait of an own sailor selects him (for a heal or buff), the captain's own
        // portrait selects himself; enemies are never selected this way (their portrait attacks, as a click on the deck)
        if (OnBoardingDeck && SelectDeckCrew(id)) return;
        var target = Team?.Members.FirstOrDefault(m => m.ObjectId == id && SamePartyArea(m));
        _failedPartySelection = target == null;
        if (target == null)
        {
            SystemMessage("That teammate is in another area.");
            return;
        }
        SelectPlayer(target);
        AnswerBuffTable();
    }
}
