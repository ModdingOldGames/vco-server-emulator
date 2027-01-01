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
        if (IsBot) KeepSpForHealing();
        long now = GameClock.TickCount64;
        if (Team is not { } team || Hp <= 0 || SeaSunk)
        {
            _sacrificeTicks = 0;
            if (Team == null) _noHealing = "";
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
        DrinkForCasting(role);
        StockCabinets(team, role);
        SayWhetherHeHeals(team, role);
        if (role != "Medic") return;
        foreach ((string cast, ClientSession whom) in Healings(nearbyMembers))
            if (BotSupport(cast, whom)) return;
        var hurt = Hurt(nearbyMembers);
        if (hurt.Count > 0 && CabinetStrength() > 0)
        {
            var patient = hurt[0];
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
            return Sea.SeenBy(this).FirstOrDefault(s => !s.Dead && !s.Gone && s.Target?.Team == team && !HoldsFire(s) && Near(team.Leader, s))?.Definition.Id ?? 0;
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

    private static List<ClientSession> Hurt(IEnumerable<ClientSession> members)
        => members.Where(m => m.Hp > 0 && m.Hp < m.MaxHp * .8).OrderBy(m => (double)m.Hp / m.MaxHp).ToList();

    /// <summary>What a Medic on land would cast now and on whom, the first choice first; none while nobody needs it.</summary>
    private IEnumerable<(string Cast, ClientSession Whom)> Healings(List<ClientSession> nearby)
    {
        long now = GameClock.TickCount64;
        if (nearby.FirstOrDefault(m => m.Hp == 0 && m._reviveDeadline > now) is { } fallen) yield return ("FH", fallen);
        List<ClientSession> hurt = Hurt(nearby);
        if (hurt.Count == 0 || CabinetStrength() == 0) yield break;
        if (hurt.Count(m => InPartyRange(m, 5)) >= 2) yield return ("QTZL", this);
        if (hurt[0].Hp < hurt[0].MaxHp / 2) yield return ("KSZL", hurt[0]);
        if (!hurt[0].HasBuff("BF2037")) yield return ("JIJIU", hurt[0]);
    }

    private int _healReserve;

    /// <summary>
    /// A companion who is his captain's Medic and can heal (profession and cabinet) keeps the SP of his next healing: his special attacks
    /// took it, so he healed at the start of a fight and never again (round 8; coordinator 2026-12-31). The bot chooses its attacks itself
    /// (BotCombatSkills.Ready), so it is told the number, as it is told the captain's target. 0 for every other part and every other bot.
    /// </summary>
    private void KeepSpForHealing()
    {
        int keep = !AtSea && Hp > 0 && Team is { } team && team.Leader != this && !team.Leader.IsBot && SamePartyArea(team.Leader)
            && team.Role(this) == "Medic" && CabinetStrength() > 0 ? NextHealingSp(team) : 0;
        if (keep == _healReserve) return;
        _healReserve = keep;
        Send(UiPackets.Custom($"HealReserve {keep}"), "(SP kept for healing)");
    }

    /// <summary>The SP of the healing he would really cast next. Short of SP that is the cheapest of those that are called for and ready, as he
    /// casts the first he can pay; while nobody needs one, First Aid, else what he has learned of the others.</summary>
    private int NextHealingSp(Team team)
    {
        int Cost(string cast) => WorkStuntLevel("WORK_USKILL_" + cast) > 0 && WorkStuntCatalog.Find("WORK_USKILL_" + cast) is { Active: true, Sea: false } skill && skill.SpCost <= MaxSp ? skill.SpCost : 0;
        bool Rested(string cast) => GameClock.UtcNow >= _skillReady.GetValueOrDefault("WORK_USKILL_" + cast);
        int called = Healings(team.Members.Where(m => !m.SeaSunk && InPartyRange(m, AidRange)).ToList()).Where(h => Rested(h.Cast)).Select(h => Cost(h.Cast)).Where(c => c > 0).DefaultIfEmpty(0).Min();
        return called > 0 ? called : new[] { "JIJIU", "KSZL", "QTZL" }.Select(Cost).FirstOrDefault(c => c > 0);
    }

    /// <summary>What a companion casts for the party on land and pays with SP.</summary>
    private static readonly string[] MedicCasts = ["JIJIU", "KSZL", "QTZL", "FH"], GuardCasts = ["SH"];

    /// <summary>
    /// In a fight a companion who heals or shields drinks a recovery potion of his own once his SP no longer pays for the dearest of his
    /// castings, one at a time; a Medic without a cabinet left cannot heal and keeps his potions. The bots' own rule (BotCombatSkills.Sustain)
    /// counts only the special skills of the weapon in hand: a Medic without one never drank (coordinator 2026-12-31).
    /// </summary>
    private void DrinkForCasting(string role)
    {
        if (AtSea || !InCombat && _partyFocus == 0 || _spPool > 0) return;
        if (role == "Medic" ? CabinetStrength() == 0 : role != "Guard") return;
        int dearest = (role == "Medic" ? MedicCasts : GuardCasts).Select(s => "WORK_USKILL_" + s).Where(key => WorkStuntLevel(key) > 0)
            .Select(key => WorkStuntCatalog.Find(key) is { Active: true, Sea: false } cast ? cast.SpCost : 0).Where(cost => cost <= MaxSp).DefaultIfEmpty(0).Max();
        if (Sp >= dearest) return;
        int missing = MaxSp - Sp;
        foreach (var potion in Items.Where(i => i.Value.Amount > 0 && Context.Data.SpOf(i.Value.Name) > 0).OrderBy(i => Math.Abs(Context.Data.SpOf(i.Value.Name) - missing)).Take(1).ToList())
            UseItem(potion.Key);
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

    internal void UpdatePartyRole()
    {
        _partyTrainingAt = 0;
        _noHealing = "";
    }

    private string _noHealing = "";

    /// <summary>
    /// A Medic who cannot heal says so once instead of silently doing nothing (round 8: a Royal Military Officer set to Medic; coordinator
    /// 2026-12-31): the healing skills and the cabinets are the Armed Businessman's alone, and without a cabinet he cannot heal either. Said when the
    /// part is given, also the one a bot gets by itself on joining, and again when the last cabinet is used.
    /// </summary>
    private void SayWhetherHeHeals(Team team, string role)
    {
        string why = role != "Medic" || CabinetStrength() > 0 ? "" : MayHeal ? "cabinet" : "profession";
        if (why == _noHealing) return;
        _noHealing = why;
        if (why.Length == 0) return;
        string line = why == "cabinet" ? $"{Name} has no Medicine Cabinet and cannot heal."
            : $"{Name} is no Armed Businessman and cannot heal. Choose another Medic or take enough healing potions along.";
        foreach (ClientSession member in team.Members.Where(m => !m.IsBot)) member.SystemMessage(line);
    }

    /// <summary>A Medic's Medicine Cabinets: how many he fills up to, below how many he buys again, at how many or fewer he says so, how much of his
    /// silver one shopping may cost, and from how far he goes to the merchant [Reborn; coordinator 2026-12-31]. He uses one every 10 to 16
    /// seconds while somebody is hurt, so the ten small ones he bought before were gone after two or three minutes.</summary>
    public const int CabinetsFull = 50;
    public const int CabinetsAgain = 25;
    public const int CabinetsFew = 10;
    public const int CabinetsPursePercent = 50;
    public const float CabinetMerchantReach = 60f;

    private bool _medicBegun, _fewSaid;
    private int _shoppedIn;
    private long _stockAt;

    /// <summary>
    /// A companion who is his captain's Medic and can heal keeps his cabinets filled in towns and ports: near a merchant who sells them he buys the
    /// best kind he may use, once a visit. Is there no merchant near when he gets the part in a town, he says how many he has. Outside a
    /// fight he says once when few are left. Bots without that part are never asked.
    /// </summary>
    private void StockCabinets(Team team, string role)
    {
        if (role != "Medic" || !MayHeal) { _medicBegun = _fewSaid = false; _shoppedIn = 0; return; }
        long now = GameClock.TickCount64;
        if (_medicBegun && now < _stockAt) return;
        _stockAt = now + 5000;
        bool begins = !_medicBegun;
        _medicBegun = true;
        if (_shoppedIn != Scene) _shoppedIn = 0;
        if (Scene % 1000 is 1 or 2)
        {
            NpcDefinition? merchant = CabinetMerchant();
            if (merchant != null && _shoppedIn == 0) BuyCabinets(merchant);
            if (merchant == null && begins && UsableCabinets() is > 0 and int carried)
            {
                TellCaptain(team, $"Medicine Cabinets of {Name}: {carried}. An Alchemist or Items Store sells more.");
                _fewSaid = carried <= CabinetsFew;
            }
        }
        int left = UsableCabinets();
        if (left > CabinetsFew) _fewSaid = false;
        // without any he says that he cannot heal (SayWhetherHeHeals)
        else if (left > 0 && !_fewSaid && !InCombat && !team.Leader.InCombat)
        {
            _fewSaid = true;
            TellCaptain(team, $"{Name} is running out of Medicine Cabinets: {left} left.");
        }
    }

    private int UsableCabinets() => Cabinets.Where(c => MeetsProfession(c)).Sum(c => Owned(c));

    private NpcDefinition? CabinetMerchant()
    {
        if (Mover == null) return null;
        (float x, float z) = Mover.Now();
        return Context.Data.Npcs.Values.Where(n => n.Scene == Scene && n.Event.Length == 0 && n.Hidden.Length == 0 && n.Shop != null
                && MathF.Sqrt((n.X - x) * (n.X - x) + (n.Z - z) * (n.Z - z)) <= CabinetMerchantReach && Cabinets.Any(c => OnShelf(n, c)))
            .MinBy(n => (n.X - x) * (n.X - x) + (n.Z - z) * (n.Z - z));
    }

    private static bool OnShelf(NpcDefinition merchant, string name) => merchant.Shop!.Values.Any(shelf => shelf.Contains(name));

    /// <summary>The best kind he may use of which half his silver pays all he wants, else the cheapest and as many as it pays; at the shop's price,
    /// never so many that he could no longer run, and nothing is thrown away for them.</summary>
    private void BuyCabinets(NpcDefinition merchant)
    {
        int wanted = UsableCabinets() is var carried && carried < CabinetsAgain ? CabinetsFull - carried : 0;
        List<string> kinds = Cabinets.Where(c => MeetsProfession(c) && OnShelf(merchant, c)).Reverse().ToList();
        if (wanted <= 0 || kinds.Count == 0) return;
        long purse = Character.Money * (long)CabinetsPursePercent / 100;
        RefreshLoad();
        float room = Convert.ToSingle(Properties.GetValueOrDefault("LoadMax", 0f)) * Rule.Character.RunLoadPercent / 100f - Convert.ToSingle(Properties.GetValueOrDefault("Load", 0f));
        foreach (string kind in kinds)
        {
            float weight = ItemCatalog.CarriedWeight(kind);
            int count = weight > 0 ? Math.Min(wanted, (int)MathF.Floor(room / weight)) : wanted;
            int price = Math.Max(1, ShopPrice(kind));
            if (kind == kinds[^1]) count = (int)Math.Min(count, purse / price);
            if (count <= 0 || (long)price * count > purse) continue;
            if (!HasRoomFor(kind, count) || !ReceiveIntoBag(kind, Context.Data.PhotoOf(kind), count, "(medic supplies)")) return;
            SetMoney(Character.Money - (long)price * count);
            RefreshLoad();
            _shoppedIn = Scene;
            return;
        }
    }

    private static void TellCaptain(Team team, FormattableString line)
    {
        foreach (ClientSession member in team.Members.Where(m => !m.IsBot)) member.SystemMessage(line.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private void PrepareCompanion(string role)
    {
        if (role is not ("Medic" or "Guard")) return;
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
