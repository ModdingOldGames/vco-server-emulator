using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private long _reducedThreatUntil, _partyTrainingAt;
    private int _partyFocus;
    private string _trainedAs = "";
    internal bool PartyHold { get; set; }
    internal float ThreatDistance => GameClock.TickCount64 < _reducedThreatUntil ? 1.15f : 1f;

    private void TickPartySupport()
    {
        long now = GameClock.TickCount64;
        if (Team is not { } team || Hp <= 0 || SeaSunk)
        {
            _sacrificeTicks = 0;
            return;
        }
        if (_sacrificeTicks > 0)
        {
            var nearby = team.Members.Where(m => m != this && InPartyRange(m, ShipAidRange) && !m.SeaSunk).ToList();
            if (!AtSea || nearby.Count == 0) _sacrificeTicks = 0;
            else
            {
                foreach (var mate in nearby) TransferTo(mate, 50 / nearby.Count, true, true);
                _sacrificeTicks--;
            }
        }
        if (!IsBot || team.Leader == this || team.Leader.IsBot || !SamePartyArea(team.Leader)) return;
        int target = PartyFocus(team);
        if (target != _partyFocus)
        {
            _partyFocus = target;
            Send(UiPackets.Custom($"PartyFocus {target}"), "(captain target)");
        }
        if (Stunned || Silenced) return;
        string role = team.Role(this);
        if (now >= _partyTrainingAt)
        {
            _partyTrainingAt = now + 30000;
            PrepareCompanion(role);
        }
        var nearbyMembers = team.Members.Where(m => !m.SeaSunk && InPartyRange(m, AtSea ? ShipAidRange : AidRange)).ToList();
        if (AtSea)
        {
            if (role != "Medic") return;
            foreach (var m in nearbyMembers.Where(m => m != this).OrderBy(m => (double)m.ShipHull / m.ShipHullMax))
            {
                if (m.ShipHull < m.ShipHullMax * .75 && ShipHull > ShipHullMax * .6 &&
                    // the hull he gives is his own: never down to less than the patient has (BOTS-04)
                    (double)ShipHull / ShipHullMax > (double)m.ShipHull / m.ShipHullMax + .1 && BotSupport("QX", m)) return;
                if (m.Character.Sailors < m.FleetSailorsMax / 2 && Character.Sailors > FleetSailorsMax / 2 &&
                    m.Character.Sailors + m.Character.SailorsWounded < m.FleetSailorsMax && BotSupport("ZY", m)) return;
                if (!m.HasBuff("BF2014") && BotSupport("CTQH", m)) return;
                if (!m.HasBuff("BF2012") && BotSupport("SSQH", m)) return;
                if (!m.HasBuff("BF2013") && BotSupport("FQH", m)) return;
            }
            return;
        }
        if (role == "Guard" && Hp > MaxHp / 3)
        {
            foreach (var enemy in MonstersAround(4))
            {
                // the law is no enemy: a bot that drew the guards' aim off its captain was led off to prison in his stead
                if (enemy.Guard) continue;
                var state = Context.World.Monster(enemy, Copy);
                if (state.Target is { } victim && victim != this && victim.Team == team && !enemy.TargetLowestHp && !state.TargetsPet)
                    state.Target = this;
            }
            if (target != 0 && !HasBuff("BF2034")) BotSupport("SH", this);
        }
        if (role != "Medic") return;
        var fallen = nearbyMembers.FirstOrDefault(m => m.Hp == 0 && m._reviveDeadline > now);
        if (fallen != null && BotSupport("FH", fallen)) return;
        var hurt = nearbyMembers.Where(m => m.Hp > 0 && m.Hp < m.MaxHp * .8).OrderBy(m => (double)m.Hp / m.MaxHp).ToList();
        if (hurt.Count > 0 && CabinetStrength() > 0)
        {
            if (hurt.Count(m => InPartyRange(m, 5)) >= 2 && BotSupport("QTZL", this)) return;
            var patient = hurt[0];
            if (patient.Hp < patient.MaxHp / 2 && BotSupport("KSZL", patient)) return;
            if (!patient.HasBuff("BF2037") && BotSupport("JIJIU", patient)) return;
            if (now >= _aidReady && (!patient.HasBuff("BF2037") || patient.Hp < patient.MaxHp / 3)) PartyAid(patient.ObjectId);
            return;
        }
        foreach (var mate in nearbyMembers.Where(m => m.Hp > 0))
        {
            if (mate._buffs.Values.Any(b => b.Definition.Debuff) && BotSupport("SP", mate)) return;
            if (!mate.HasBuff("BF2038") && BotSupport("HL", mate)) return;
        }
    }

    private int PartyFocus(Team team)
    {
        if (AtSea)
        {
            if (OnOcean) return 0; // the human chooses encounters and zone transitions
            if (Sea.FindFor(this, team.Leader.SeaAutoFireTarget) is { Dead: false, Gone: false } focus)
                return focus.Definition.Id;
            // a ship that is after one of us, but only near the captain: a bot stayed behind with it while he sailed on (SEA-11)
            return Sea.SeenBy(this).FirstOrDefault(s => !s.Dead && !s.Gone && s.Target?.Team == team && Near(team.Leader, s))?.Definition.Id ?? 0;
        }
        // told to stay it joins no fight: its only target is the one it is striking back at
        if (HoldsPlace) return AutoAttackTarget;
        // a bounty target the captain is only walking up to is not a bot's business yet (BountyTarget.Sees)
        int target = team.Leader.AutoAttackTarget;
        // nor is a city guard: a captain who attacks the law does it alone
        return Context.Data.Monsters.TryGetValue(target, out var monster) && (monster.Guard || !MaySee(monster)) ? 0 : target;
    }

    private static bool Near(ClientSession captain, SeaNpcState ship)
    {
        if (captain.Mover == null) return false;
        (float x, float z) = captain.Mover.Now();
        return SeaDistance(x, z, ship.X, ship.Z) <= ShipAidRange;
    }

    private bool BotSupport(string suffix, ClientSession patient)
    {
        string key = "WORK_USKILL_" + suffix;
        var entry = Character.UniqueSkills.FirstOrDefault(e => e.Key == key);
        if (entry == null || WorkStuntCatalog.Find(key) is not { Active: true } skill || skill.Sea != AtSea ||
            Sp < skill.SpCost || GameClock.UtcNow < _skillReady.GetValueOrDefault(key)) return false;
        UseWorkStunt(entry, patient);
        return _skillReady.GetValueOrDefault(key) > GameClock.UtcNow;
    }

    /// <summary>An escort catching up sails at most this much faster than her captain, and drops back as much slower.</summary>
    private const float EscortCatchUp = 0.25f;

    /// <summary>
    /// The cruise of a bot's ship that follows a player: his ship's (his sails, crew and hull), so a slow ship keeps up and a
    /// fast one does not run ahead; a little more while she is behind her place, a little less while she is ahead of it (Soldier96
    /// SEA-11: a team sails at its leader's speed [his memory of 0.70]). Her own speed at once when anyone is fighting.
    /// </summary>
    private float EscortSpeed(float own)
    {
        if (!IsBot || !AtSea || PartyHold || Mover == null || _partyFocus != 0 || SeaFighting || Team is not { OceanMode: 0 } team ||
            team.Leader is not { IsBot: false, SeaSunk: false, Mover: { SpeedNow: > 0f } course } leader || leader.SeaFighting ||
            !InPartyRange(leader, 120)) return own;
        (float x, float z) = Mover.Now();
        (float lx, float lz) = course.Now();
        int heading = course.HeadingNow();
        var (sx, sz) = OpenVCO.Bots.Behaviours.PartyFormation.Slot(lx, lz, heading, Math.Max(1, team.Members.IndexOf(this)), true, ocean: OnOcean);
        double angle = heading * Math.PI / 1800.0;
        float behind = (sx - x) * (float)Math.Sin(angle) + (sz - z) * (float)Math.Cos(angle);
        float cruise = leader.OnOcean ? leader.ShipSpeed / WorldSettings.WorldMapCoordinateSpeed(1f) : leader.ShipSpeed;
        return cruise * Math.Clamp(1f + EscortCatchUp * behind / OpenVCO.Bots.Behaviours.PartyFormation.Astern(OnOcean), 1f - EscortCatchUp, 1f + EscortCatchUp);
    }

    /// <summary>Shot at in the last seconds, or firing.</summary>
    private bool SeaFighting => InCombat || _seaAutoFire != 0 || _seaAutoFirePlayer != null || AttackedAt != 0 && GameClock.TickCount64 - AttackedAt < 10000;

    internal void UpdatePartyRole() => _partyTrainingAt = 0;

    private void PrepareCompanion(string role)
    {
        if (role is not ("Medic" or "Guard")) return;
        // A medic stocks small cabinets from the local shop at its listed price.
        if (role == "Medic" && !AtSea && Scene % 1000 is 1 or 2 && Owned(Cabinets[0]) < 3 && MeetsProfession(Cabinets[0]))
        {
            int price = Math.Max(1, Context.Data.PriceOf(Cabinets[0]));
            int count = (int)Math.Min(10, Money / price);
            if (count > 0 && ReceiveIntoBag(Cabinets[0], Context.Data.PhotoOf(Cabinets[0]), count, "(medic supplies)"))
                SetMoney(Money - price * count);
        }
        if (Character.WorkRoute == 0) return;
        // Use the ordinary training path, respecting points, route and prerequisites.
        (string Key, int Rank)[] plan = role == "Guard"
            ? [("XZ", 3), ("SP", 1), ("SH", 1)]
            :
            [
                ("JIJIU", 5), ("KSZL", 5), ("RQ", 5), ("QTZL", 5), ("HL", 1), ("FH", 1), ("XZ", 3), ("SP", 1),
                ("EWZJ", 5), ("XLDS", 5), ("QX", 1), ("YLS", 5), ("JJDS", 5), ("ZY", 1), ("FQH", 5), ("CTQH", 1),
            ];
        var wanted = plan.Where(p => WorkStuntCatalog.Node(Character.WorkRoute, "WORK_USKILL_" + p.Key) != null)
            .Select(p => (Key: "WORK_USKILL_" + p.Key, Level: p.Rank)).ToList();
        // a bot that spent its points on its own profession's plan (BotPlan) takes them back once for the part its captain gave it,
        // as a player does at the Skill Tutor for nothing: only on the pages the part is short of
        if (_trainedAs != role)
        {
            _trainedAs = role;
            foreach (var pool in wanted.GroupBy(p => WorkStuntCatalog.Find(p.Key)!.Pool))
            {
                if (pool.Sum(p => Math.Max(0, p.Level - WorkStuntLevel(p.Key))) <= WorkPoints(pool.Key)) continue;
                var other = Character.UniqueSkills.Where(e => WorkStuntCatalog.Find(e.Key) is { } s && s.Pool == pool.Key && wanted.All(p => p.Key != s.Key)).ToList();
                if (other.Count > 0) TakeBack(other, 0);
            }
        }
        Dictionary<string, int> raises = WorkStuntTree.Plan(Character.WorkRoute, WorkStuntLevels(), wanted, WorkPoints);
        if (raises.Count > 0) RaiseWorkStunts(raises.Select(r => (r.Key, r.Value)).ToList());
    }
}
