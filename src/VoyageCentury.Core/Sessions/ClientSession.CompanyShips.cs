using System.Text.Json;
using VoyageCentury.Core.Commands.Commands;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Company ships at the shipwright of a head hall [ours] (docs/design/organisations.md section 8; the messages:
/// docs/design/company-ships-protocol.md). The first grade is a new ship, every other one replaces the captain's ship of that
/// company. The window gets every number and a state for each grade; a purchase is judged again by the same function, and
/// silver, materials and ship change in one step.
/// </summary>
public sealed partial class ClientSession
{
    public const string CompanyShipCommand = "CompanyShip";
    /// <summary>The shipwright's answer "Show me the company ships".</summary>
    public const int CompanyShipsOption = 698;

    /// <summary>Where the shipwright takes materials from, in this order.</summary>
    private enum Store { Bag, Hold, Warehouse, Account }

    private int _companyShipNpc, _companyShipSerial;

    private CompanyShipBook CompanyShips => CompanyShipBook.For(Context.Settings);

    // what the window shows; names of companies and cities are translated here, everything else is a code or a number
    public sealed record CompanyShipValues(int Grade, int Hull, int Sail, int Load, int Cannons, int Sailors, int Fight, int Structure, int Move);
    public sealed record CompanyShipNeed(string Kind, string Skill, int Have, int Want, bool Met);
    public sealed record CompanyShipMaterial(string Kind, string Item, int Level, int Want, int Have, int Bag, int Hold, int Warehouse, int Account);
    public sealed record CompanyShipTake(int Bag, int Hold, int Warehouse, int Account);
    public sealed record CompanyShipYard(int Npc, int Scene, float X, float Z);
    public sealed record CompanyShipVerdict(string State, string Missing = "", int Have = 0, int Want = 0);
    public sealed record CompanyShipOffer(int Grade, int Rank, int Tier, int Model, string Type, int Look, int SailTex, int Color, int MastFront, int MastMiddle, int MastBack,
        string NewName, CompanyShipValues Values, string State, string Missing, int Have, int Want, List<CompanyShipNeed> Needs, List<CompanyShipMaterial> Materials, CompanyShipTake Take, int ExpLost);
    public sealed record CompanyShipWindow(int Serial, int Npc, int Company, string Key, string Name, string City, int Rank, int Owned, string ShipName, string ShipPort,
        bool Sailing, bool Fitted, int Next, int Fleet, int FleetMax, string Join, CompanyShipYard Yard, CompanyShipValues Now, List<CompanyShipOffer> Grades);
    public sealed record CompanyShipDone(int Grade, bool Bought, string ShipName, string Port);

    // ---- the window ---------------------------------------------------------------------------------------------------------

    private bool HandleCompanyShipOption(int target, int option)
    {
        if (option != CompanyShipsOption || CompanyShips.LineOf(target) == null) return false;
        if (!CanSpeakWithShipwright(target)) { CloseMenu(); return true; }
        TalkingTo = target;
        _companyShipNpc = target;
        SendCompanyShips();
        return true;
    }

    public void LookAtCompanyShips()
    {
        if (_companyShipNpc != 0 && CanSpeakWithShipwright(_companyShipNpc)) SendCompanyShips();
    }

    public void CloseCompanyShips() => _companyShipNpc = 0;

    private bool CanSpeakWithShipwright(int npc)
        => InWorld && Context.Data.Npcs.TryGetValue(npc, out NpcDefinition? person) && person.Scene == Scene && InTalkReach(person.X, person.Z)
           && (person.Story.Count == 0 || RememberedAny(person.Story));

    /// <summary>The place in the fleet of this company's ship, -1 when he has none. There is never more than one.</summary>
    private int CompanyShipPlace(string company)
    {
        EnsureFleet();
        return Character.Fleet!.FindIndex(ship => ship.Company == company);
    }

    private CompanyShipValues ValuesOf(ShipDefinition type, int grade, int fight, int structure, int move) => new(grade,
        type.Hull + Yard.Rules.WeaponHull * (fight - 1) + Yard.Rules.StructureHull * (structure - 1),
        type.Sail + Yard.Rules.ManeuverSail * (move - 1) + Yard.Rules.WeaponSail * (fight - 1),
        type.Load + Yard.Rules.StructureLoad * (structure - 1), type.Cannons, type.Sailors, fight, structure, move);

    private CompanyShipValues ValuesOf(OwnedShip ship)
    {
        CompanyShipValues values = ValuesOf(ShipTypeOf(ship), ship.Grade, ship.LevelFight, ship.LevelLoad, ship.LevelMove);
        return values with { Sail = ShipParts.SailMax(Yard.Rules, ship, values.Sail) };
    }

    /// <summary>The ship as a grade makes her: the attribute of her class rises to the grade's level, nothing falls.</summary>
    private CompanyShipValues ValuesAfter(CompanyShipLine line, CompanyShipGrade grade, OwnedShip? ship)
    {
        int Level(int kind, int have) => kind == line.Kind ? Math.Max(have, grade.Attribute) : have;
        return ValuesOf(CompanyShips.TypeOf(Yard, line, grade.Grade), grade.Grade, Level(ShipRebuildRules.Battle, ship?.LevelFight ?? 1),
            Level(ShipRebuildRules.Merchant, ship?.LevelLoad ?? 1), Level(ShipRebuildRules.Adventure, ship?.LevelMove ?? 1));
    }

    /// <summary>The experience towards the next level that ends when the shipwright raises the attribute of her class.</summary>
    private static int ExperienceLost(CompanyShipLine line, CompanyShipGrade grade, OwnedShip ship)
    {
        (int level, int experience) = line.Kind switch
        {
            ShipRebuildRules.Battle => (ship.LevelFight, ship.ExpFight),
            ShipRebuildRules.Merchant => (ship.LevelLoad, ship.ExpLoad),
            _ => (ship.LevelMove, ship.ExpMove),
        };
        return grade.Grade > ship.Grade && level < grade.Attribute ? experience : 0;
    }

    /// <summary>Masts or a helm are fitted that an upgrade would lose, as a normal rebuild does (Data/ShipParts.cs).</summary>
    private static bool LosesFittings(OwnedShip ship) => ship.Mast > 0 || ship.Helm > 0;

    private IEnumerable<(Store Store, int View, Dictionary<int, ItemStack> Slots)> MaterialStores()
    {
        foreach (int view in PersonalTabs) yield return (Store.Bag, view, OwnSlots(view)!);
        // the hold is the flagship's, and she is always in the port her captain is in
        foreach (int view in new[] { ViewId.ShipArticle, ViewId.Cargo }) yield return (Store.Hold, view, OwnSlots(view)!);
        yield return (Store.Warehouse, 0, Character.Warehouse);
        yield return (Store.Account, 0, SharedStorage);
    }

    private List<CompanyShipMaterial> MaterialsOf(CompanyShipGrade grade)
        => CompanyShipBook.Materials(Yard.Rules, grade).Select(need =>
        {
            var held = MaterialStores().GroupBy(store => store.Store).ToDictionary(group => group.Key,
                group => group.SelectMany(store => store.Slots.Values).Where(stack => stack.Name == need.Item).Sum(stack => stack.Amount));
            return new CompanyShipMaterial(need.Kind, need.Item, need.Level, need.Count, held.Values.Sum(), held[Store.Bag], held[Store.Hold], held[Store.Warehouse], held[Store.Account]);
        }).ToList();

    private List<CompanyShipNeed> NeedsOf(CompanyShipLine line, CompanyShipGrade grade)
    {
        var needs = new List<CompanyShipNeed>();
        void Need(string kind, string skill, int have, int want) => needs.Add(new(kind, skill, have, want, have >= want));
        string main = Companies.Find(line.Company)?.MainSkill ?? "";
        Need("rank", "", CompanyRankOf(line.Company), grade.Rank);
        // the Society's main skill is Voyage itself: one line, the higher number
        bool voyage = main == "SKILL_NAVIGATE";
        Need("skill", main, SkillLevel(main), voyage ? Math.Max(grade.MainSkill, grade.Voyage) : grade.MainSkill);
        if (!voyage) Need("voyage", "SKILL_NAVIGATE", SkillLevel("SKILL_NAVIGATE"), grade.Voyage);
        // the class's own rule for every hull of this size (ShipRebuildRules.Refusal): nobody pays for a ship he may not command
        ShipDefinition type = CompanyShips.TypeOf(Yard, line, grade.Grade);
        if (type.SecondSkillKey != main && type.SecondSkill > 0) Need("skill", type.SecondSkillKey, SkillLevel(type.SecondSkillKey), type.SecondSkill);
        Need("silver", "", Money, grade.Silver);
        return needs;
    }

    /// <summary>What stands in the way of a grade, the first thing first; "buy" or "upgrade" when nothing does.</summary>
    private CompanyShipVerdict Judge(CompanyShipLine line, CompanyShipGrade grade)
    {
        int place = CompanyShipPlace(line.Company);
        OwnedShip? ship = place < 0 ? null : Character.Fleet![place];
        int owned = ship?.Grade ?? 0, rank = CompanyRankOf(line.Company);
        if (grade.Grade == owned) return new(grade.Grade == CompanyShips.Grades.Count ? "top" : "own");
        if (grade.Grade < owned) return new("had");
        if (rank == 0) return new(ship == null ? "member" : "away");
        if (SwornElsewhere(line.Company)) return new("away");
        if (grade.Grade > CompanyShips.OpenGrades) return new("closed");
        if (rank < grade.Rank) return new("rank", "", rank, grade.Rank);
        if (grade.Grade > owned + 1) return new("order", "", owned, owned + 1);
        if (NeedsOf(line, grade).Find(need => !need.Met) is { } need) return new("missing", need.Kind, need.Have, need.Want);
        if (MaterialsOf(grade).Find(material => material.Have < material.Want) is { } material) return new("missing", material.Kind, material.Have, material.Want);
        if (AtSea) return new("sea");
        if (ship == null)
            return Character.Fleet!.Count >= Yard.Rules.FleetMax ? new("place", "", Character.Fleet.Count, Yard.Rules.FleetMax) : new("buy");
        if (place != Character.ActiveShip && UnderWay(ship)) return new("way");
        return place != Character.ActiveShip && !DockedHere(ship) ? new("port") : new("upgrade");
    }

    private CompanyShipOffer OfferOf(CompanyShipLine line, CompanyShipGrade grade, OwnedShip? ship)
    {
        ShipDefinition type = CompanyShips.TypeOf(Yard, line, grade.Grade);
        CompanyShipVerdict verdict = Judge(line, grade);
        var take = new int[4];
        if (verdict.State is "buy" or "upgrade")
            foreach (Taking taking in PlanMaterials(grade)!) take[(int)taking.Store] += taking.Amount;
        return new CompanyShipOffer(grade.Grade, grade.Rank, type.Tier, type.Model, type.Name, CompanyShipBook.Look(line, grade.Grade), line.Sail, ship?.Color ?? 0,
            type.MastFront, type.MastMiddle, type.MastBack, ship == null ? line.ShipName : "",
            ship?.Grade == grade.Grade ? ValuesOf(ship) : ValuesAfter(line, grade, ship), verdict.State, verdict.Missing, verdict.Have, verdict.Want,
            NeedsOf(line, grade), MaterialsOf(grade), new CompanyShipTake(take[0], take[1], take[2], take[3]), ship == null ? 0 : ExperienceLost(line, grade, ship));
    }

    private void SendCompanyShips()
    {
        if (CompanyShips.LineOf(_companyShipNpc) is not { } line || Companies.Find(line.Company) is not { } company) return;
        EnsureFleet();
        EnsureShipState();
        int place = CompanyShipPlace(line.Company);
        OwnedShip? ship = place < 0 ? null : Character.Fleet![place];
        bool sailing = place >= 0 && place == Character.ActiveShip;
        int owned = ship?.Grade ?? 0;
        SendCompanyShip("Window", new CompanyShipWindow(++_companyShipSerial, _companyShipNpc, line.Number, line.Company, Tr(company.Name), Tr(PortShown(HerePort)),
            CompanyRankOf(line.Company), owned, ship == null ? "" : sailing ? ShipName : OwnedName(ship), ship == null ? "" : Tr(PortShown(sailing ? HerePort : DockOf(ship))),
            sailing, ship != null && LosesFittings(ship), owned < CompanyShips.Grades.Count ? owned + 1 : 0, Character.Fleet!.Count, Yard.Rules.FleetMax, Tr(company.JoinHint), ShipyardMaster(),
            ship != null ? ValuesOf(ship) : ValuesOf(ActiveShip) with { Grade = 0 }, CompanyShips.Grades.Select(grade => OfferOf(line, grade, ship)).ToList()));
    }

    /// <summary>The Shipyard Master of this hall's port, for "marks the way".</summary>
    private CompanyShipYard ShipyardMaster()
        => Context.Data.Npcs.Values.Where(npc => npc.Hidden.Length == 0 && npc.Shop?.ContainsKey(ViewId.Shipyard) == true && Gameplay.ShipyardOf(npc.Scene)?.Place == HerePort)
            .OrderBy(npc => npc.Id).FirstOrDefault() is { } master ? new(master.Id, master.Scene, master.X, master.Z) : new(0, 0, 0, 0);

    private void SendCompanyShip<T>(string kind, T answer)
    {
        string payload = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(answer, CodexBook.Wire));
        for (int i = 0; i < payload.Length; i += CodexCommands.Piece)
            Send(UiPackets.Custom($"{CompanyShipCommand} {kind} {i} {payload.Length} {payload.Substring(i, Math.Min(CodexCommands.Piece, payload.Length - i))}"), "(company ships)");
    }

    // ---- buying and upgrading -------------------------------------------------------------------------------------------------

    private sealed record Taking(Store Store, int View, Dictionary<int, ItemStack> Slots, int Slot, ItemStack Stack, int Amount);

    /// <summary>Which stacks pay for a grade, null when they do not suffice. Nothing is taken yet.</summary>
    private List<Taking>? PlanMaterials(CompanyShipGrade grade)
    {
        var plan = new List<Taking>();
        foreach ((_, string item, _, int count) in CompanyShipBook.Materials(Yard.Rules, grade))
        {
            int left = count;
            foreach ((Store store, int view, Dictionary<int, ItemStack> slots) in MaterialStores())
                foreach ((int slot, ItemStack stack) in slots.Where(pair => pair.Value.Name == item && pair.Value.Amount > 0).OrderBy(pair => pair.Key))
                {
                    if (left == 0) break;
                    int amount = Math.Min(left, stack.Amount);
                    plan.Add(new Taking(store, view, slots, slot, stack, amount));
                    left -= amount;
                }
            if (left > 0) return null;
        }
        return plan;
    }

    /// <summary>A trade, a stall, work or a fight: goods and silver may be promised elsewhere.</summary>
    private bool TooBusyForShipwright => Trading || StallOpen || Hand != null || _craftJob != null || InCombat || DuelPartner != null || Fallen;

    /// <summary>Buys grade I or makes the captain's ship of this company the next grade. <paramref name="serial"/> is that of the window
    /// he answered: a second click, or an old window, pays nothing.</summary>
    public void TakeCompanyShip(int serial, int wanted)
    {
        if (_companyShipNpc == 0 || !CanSpeakWithShipwright(_companyShipNpc) || CompanyShips.LineOf(_companyShipNpc) is not { } line) return;
        if (serial != _companyShipSerial || CompanyShips.Grade(wanted) is not { } grade)
        {
            SendCompanyShips();
            return;
        }
        EnsureFleet();
        EnsureShipState();
        CompanyShipVerdict verdict = TooBusyForShipwright ? new("busy") : Judge(line, grade);
        if (verdict.State is not ("buy" or "upgrade") || PlanMaterials(grade) is not { } plan)
        {
            SystemMessage(RefusalWords(line, grade, verdict), SystemMessageKind.Prompt);
            SendCompanyShip("Refused", verdict);
            SendCompanyShips();
            return;
        }
        if (WarehouseOpen) CloseWarehouse();
        bool bought = verdict.State == "buy";
        OwnedShip ship = ChangeCompanyShip(line, grade, plan, out bool sailing);
        Save();

        // the record is whole; from here on the client only hears of it
        foreach (Taking taking in plan.Where(taking => taking.View != 0))
            Send(taking.Stack.Amount > 0 ? ViewPackets.UpdateItem(taking.View, taking.Slot, new PropertyBag { ["Amount"] = taking.Stack.Amount })
                : ViewPackets.RemoveItem(taking.View, taking.Slot), "(company ship material)");
        SetMoney(Money);
        ShowCompanyShip(sailing);
        PurchaseSound();
        string name = sailing ? ShipName : OwnedName(ship), port = PortShown(bought ? DockOf(ship) : HerePort);
        SystemMessage(bought ? $"The {name} is yours. She is waiting in the dock of {port}." : $"The {name} is now a company ship of grade {Roman(grade.Grade)}.");
        Log.Info(Tag, $"{Name} {(bought ? "buys" : "upgrades to")} grade {grade.Grade} of {line.Company}: {name} ({ship.Model}) for {grade.Silver} and {plan.Sum(taking => taking.Amount)} pieces; {ship.SilverPaid} paid for her so far");
        SendCompanyShip("Done", new CompanyShipDone(grade.Grade, bought, name, Tr(port)));
        if (_dockOpen) OpenDock();
        SendCompanyShips();
    }

    private void ShowCompanyShip(bool sailing)
    {
        if (sailing)
        {
            Properties["S/SailTex"] = Character.SailCloth;
            SetShipHull(ShipHullMax);
            SetShipSail(FleetSailMax);
            SendFleetShip();
        }
        RefreshLoad();
    }

    /// <summary>GM "/company eic 6": the rank without its tasks, with the standing it asks for; 0 = no member. False: no such company or rank.</summary>
    public bool GiveCompanyRank(string key, int rank)
    {
        if (Companies.Find(key.ToLowerInvariant()) is not { } company || rank < 0 || rank > company.Ranks.Count) return false;
        if (rank == 0) Character.Companies.Remove(company.Key);
        else
        {
            if (Sworn(rank)) foreach (CompanyDefinition other in Companies.Companies) if (other.Key != company.Key) LetGo(other);
            Character.Companies[company.Key] = new() { Rank = rank, Standing = Math.Max(CompanyStandingOf(company.Key), company.Ranks[rank - 1].Standing) };
        }
        Save();
        SystemMessage(rank == 0 ? $"{company.Name}: no member" : $"{company.Name}: you are now {company.Ranks[rank - 1].Title}.", SystemMessageKind.Information);
        Log.Info(Tag, $"{Name} is given rank {rank} of {company.Key} by /company");
        if (_companyShipNpc != 0) SendCompanyShips();
        return true;
    }

    /// <summary>GM "/companyship eic 3": the ship of a grade for nothing, whatever the captain's rank and skills. She counts as
    /// unpaid, so a sale brings nothing for her. False: no such company or grade.</summary>
    public bool GiveCompanyShip(string key, int wanted)
    {
        if (CompanyShips.Line(key.ToLowerInvariant()) is not { } line || CompanyShips.Grade(wanted) is not { } grade) return false;
        EnsureFleet();
        EnsureShipState();
        string refusal = AtSea ? "You can only be given a ship ashore. Go to a port first."
            : TooBusyForShipwright ? RefusalWords(line, grade, new("busy"))
            : CompanyShipPlace(line.Company) < 0 && Character.Fleet!.Count >= Yard.Rules.FleetMax ? $"The dock has no room: you already own {Character.Fleet.Count} ships." : "";
        if (refusal.Length > 0)
        {
            SystemMessage(refusal);
            return true;
        }
        OwnedShip ship = ChangeCompanyShip(line, grade, [], out bool sailing, gift: true);
        Save();
        ShowCompanyShip(sailing);
        SystemMessage($"The {(sailing ? ShipName : OwnedName(ship))} is now a company ship of grade {Roman(grade.Grade)}.");
        Log.Info(Tag, $"{Name} is given grade {grade.Grade} of {line.Company} ({ship.Model}) by /companyship");
        if (_dockOpen) OpenDock();
        if (_companyShipNpc != 0) SendCompanyShips();
        return true;
    }

    /// <summary>Silver, materials and ship in the record, all of it or nothing: what is new is made ready first, then only plain
    /// assignments follow. The store is written under the world's lock, so no save shows half of it either.</summary>
    private OwnedShip ChangeCompanyShip(CompanyShipLine line, CompanyShipGrade grade, List<Taking> plan, out bool sailing, bool gift = false)
    {
        int place = CompanyShipPlace(line.Company);
        OwnedShip? old = place < 0 ? null : Character.Fleet![place];
        CompanyShipValues after = ValuesAfter(line, grade, old);
        OwnedShip ship = old ?? new OwnedShip { Name = line.ShipName, Port = DockHere, Berth = BerthHere, CannonName = Character.CannonName, Company = line.Company };
        sailing = place >= 0 && place == Character.ActiveShip;

        foreach (Taking taking in plan)
        {
            taking.Stack.Amount -= taking.Amount;
            if (taking.Stack.Amount <= 0) taking.Slots.Remove(taking.Slot);
        }
        int silver = gift ? 0 : grade.Silver;
        Character.Money -= silver;
        ShipParts.Clear(ship);
        ship.Model = line.Hulls[grade.Grade - 1];
        ship.Grade = grade.Grade;
        ship.SilverPaid += silver;
        ship.SailCloth = line.Sail;
        // a level that is given starts without experience; one she has earned keeps hers
        if (after.Fight != ship.LevelFight) (ship.LevelFight, ship.ExpFight) = (after.Fight, 0);
        if (after.Structure != ship.LevelLoad) (ship.LevelLoad, ship.ExpLoad) = (after.Structure, 0);
        if (after.Move != ship.LevelMove) (ship.LevelMove, ship.ExpMove) = (after.Move, 0);
        // whole again: -1 is "as good as new" for a ship in the dock
        (ship.Hull, ship.Sail) = (-1, -1);
        if (old == null) Character.Fleet!.Add(ship);
        if (sailing) (Character.SailCloth, Character.ShipHull, Character.ShipSail) = (line.Sail, ShipHullMax, FleetSailMax);
        return ship;
    }

    /// <summary>A normal yard would let her skip the ladder of the normal ships.</summary>
    private const string CompanyShipNoRebuild = "A company ship is only rebuilt by the shipwright of her company.";

    private static string Roman(int grade) => grade switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", _ => "V" };

    private string RefusalWords(CompanyShipLine line, CompanyShipGrade grade, CompanyShipVerdict verdict)
    {
        string company = Companies.Find(line.Company)?.Name ?? line.Company;
        string Material(string kind)
            => MaterialsOf(grade).Find(material => material.Kind == kind && material.Have < material.Want) is { } short_
                ? $"You need {short_.Want} x {Context.Data.NameOf(short_.Item)} for this ship. You have {short_.Have}." : "You do not have the materials for this ship.";
        return verdict.State switch
        {
            "member" => $"Only members of the {company} get their ships here.",
            "away" => $"The shipwright only works for captains who serve the {company}.",
            "rank" => $"You need rank {verdict.Want} for this ship. You have rank {verdict.Have}.",
            "order" => $"The ship of grade {Roman(verdict.Want)} comes first.",
            "missing" => verdict.Missing switch
            {
                "silver" => $"You need {verdict.Want:N0} silver coins for this ship. You have {verdict.Have:N0}.",
                "timber" or "metal" => Material(verdict.Missing),
                _ => $"You need {QuestSkillName(NeedsOf(line, grade).Find(need => !need.Met)?.Skill ?? "")} level {verdict.Want} for this ship. You have {verdict.Have}.",
            },
            "place" => "You have no free place in your fleet. The Shipyard Master in the port buys ships.",
            "port" => "Your company ship is in another port. Bring her here first.",
            "way" => "Your company ship is still under way. Wait until she is in.",
            "sea" => "Your company ship is at sea. Bring her here first.",
            "closed" => "This ship cannot be ordered yet.",
            "own" or "top" or "had" => "You already have this ship.",
            _ => "Finish your trade, your work or your fight first.",
        };
    }
}
