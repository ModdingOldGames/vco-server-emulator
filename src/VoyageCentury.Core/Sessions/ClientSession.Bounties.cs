using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The bounty boards as a captain uses them (docs/design/bounty-boards.md). A click on a board (an NPC definition with
/// <see cref="NpcDefinition.Board"/>) sends its sheets as JSON over the script channel ("BountyBoard Sheets ..."); the OpenVCO client
/// draws the notice board and answers with "Bounty accept|abandon|claim|handin &lt;board&gt; &lt;id&gt;". No NPC dialogue opens. The original 0.70
/// client ignores the script and reads the sheets in its message window.
/// </summary>
public sealed partial class ClientSession
{
    private BountyDirectory Bounties => BountyDirectory.Of(Context);

    /// <summary>Whether this session may see, strike or be struck by the monster (private bounty targets).</summary>
    public bool MaySee(MonsterDefinition monster) => (monster.OnlyCopy == 0 || monster.OnlyCopy == Copy) && (monster.Bounty == null || monster.Bounty.Sees(this));

    // ---------------------------------------------------------------- strength

    private static readonly string[] WeaponSkills = ["SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT", BareHands];

    /// <summary>The skill the bounty experience goes to: the captain's best fighting skill, so a poster never raises a new weapon.</summary>
    public string BestFightingSkill => WeaponSkills.MaxBy(SkillLevel)!;

    /// <summary>Fighting strength on the level scale: the weapon skill, drawn down by gear that lags behind it and by the defence the
    /// weapon's stance takes away (coordinator 2026-12-23: the board rates the strength a captain really fights with). Everything he
    /// owns counts, worn or not, and the best weapon he owns and has the skill for, so taking gear off or changing weapon before the
    /// board does not lower it. A gun without Armor Knowledge keeps 0.3 of the defence, so its captain counts for less and draws
    /// easier, lower-paid sheets; the falchion's +20 % makes no sheet harder.</summary>
    public double LandStrength(int gearShare, int stanceShare = 0) => LandRating(gearShare, stanceShare).Strength;

    /// <summary>LandStrength and the weapon it was rated with (bare hands or "" when no weapon is rated on its own).</summary>
    public (double Strength, string Weapon) LandRating(int gearShare, int stanceShare = 0)
    {
        int level = Math.Max(1, CaptainLandLevel);
        var owned = (Character.Bags?.Values.SelectMany(bag => bag.Values) ?? []).Concat(Items.Values).Select(i => i.Name).ToList();
        int Need(string name) => Math.Max(ItemCatalog.Number(name, "NeedSkillLevel"), ItemCatalog.Number(name, "NeedAnySkillLevel"));
        int Best(string wear, string? skill = null) => owned.Where(n => ItemCatalog.Text(n, "WearProp") == wear && (skill == null || ItemCatalog.Text(n, "NeedSkill") == skill))
            .Select(Need).DefaultIfEmpty(0).Max();
        double Strength(int skillLevel, int weapon, double coefficient)
        {
            double gear = (2.0 * Math.Min(skillLevel, weapon) + Math.Min(skillLevel, Best("BodyType")) + Math.Min(skillLevel, Best("Hat"))) / 4;
            double factor = stanceShare <= 0 ? 1 : 1 - stanceShare / 100.0 * (1 - Math.Min(1, coefficient));
            return (skillLevel * (100 - gearShare) / 100.0 + gear * gearShare / 100.0) * factor;
        }
        if (stanceShare <= 0) return (Strength(level, Best("RightHand"), 1), "");
        double best = 0;
        string rated = "";
        foreach (string weapon in WeaponSkills.Where(w => w != BareHands && SkillLevel(w) > 0))
        {
            int held = Best("RightHand", weapon);
            if (held <= 0 && !owned.Any(n => ItemCatalog.Text(n, "WearProp") == "RightHand" && ItemCatalog.Text(n, "NeedSkill") == weapon)) continue;
            double strength = Strength(Math.Min(level, SkillLevel(weapon)), held, StanceDefenceCoefficient(weapon));
            if (strength > best) (best, rated) = (strength, weapon);
        }
        return best > 0 ? (best, rated) : (Strength(level, Best("RightHand"), 1), "");
    }

    /// <summary>The share of his defence a captain keeps in a weapon's stance: rules.json Combat.DefencePercent (gun 0.3, axe 0.8,
    /// falchion 1.2), the gun's raised to 0.5 / 0.75 / 1.0 by Armor Knowledge.</summary>
    public double StanceDefenceCoefficient(string fight)
    {
        int penalty = Rule.Combat.DefencePercent.GetValueOrDefault(fight);
        if (fight == "SKILL_SHOT" && RouteValue("WORK_USKILL_FJZS") is > 0 and double coefficient)
            penalty = Math.Max(penalty, (int)Math.Round(coefficient * 100) - 100);
        return (100 + penalty) / 100.0;
    }

    public void MeasureFleet(BountyLog log)
    {
        log.SeaBattle = Math.Max(log.SeaBattle, SkillLevel("SKILL_SEABATTLE"));
        log.CannonFight = Math.Max(log.CannonFight, UniqueSkillLevel("US_CANNON"));
        int hull = FleetHullMax, sailors = FleetSailorsMax, cannons = FleetCannonsPerSide;
        foreach (OwnedShip ship in Character.Fleet ?? [])
        {
            ShipDefinition type = ShipTypeOf(ship);
            hull = Math.Max(hull, type.Hull);
            sailors = Math.Max(sailors, type.Sailors);
            cannons = Math.Max(cannons, type.CannonsPerSide);
        }
        log.SeaHull = Math.Max(log.SeaHull, hull);
        log.SeaSailors = Math.Max(log.SeaSailors, sailors);
        log.SeaCannons = Math.Max(log.SeaCannons, cannons);
        CannonDefinition gun = ShipCannon;
        if (log.SeaCannon.Length > 0 && gun.Attack <= log.SeaCannonAttack) return;
        log.SeaCannon = gun.Name;
        log.SeaCannonAttack = gun.Attack;
    }

    // ---------------------------------------------------------------- the board

    private NpcDefinition? BoardAt(int id)
        => Context.Data.Npcs.TryGetValue(id, out NpcDefinition? board) && board.Board.Length > 0 && board.Scene == Scene && !AtSea && Mover != null ? board : null;

    private bool AtBoard(NpcDefinition board)
    {
        (float x, float z) = Mover!.Now();
        float range = Bounties.Rules.ClaimRange;
        return (board.X - x) * (board.X - x) + (board.Z - z) * (board.Z - z) <= range * range;
    }

    /// <summary>A click on a board. Bots read no boards.</summary>
    public void OpenBountyBoard(NpcDefinition board)
    {
        if (IsBot || !InWorld || BoardAt(board.Id) == null) return;
        SendBountyBoard(board, open: true);
        if (!DrawsItemModels) ReadBoardAloud(board); // the original client: only OpenVCO says at login that it draws our models
        Save();
    }

    public void BountyCommand(string[] words)
    {
        if (IsBot || !InWorld || words.Length < 3 || !int.TryParse(words[2], out int boardId) || BoardAt(boardId) is not { } board) return;
        if (words[1] == "open") { OpenBountyBoard(board); return; }
        if (words.Length < 4 || !int.TryParse(words[3], out int id)) return;
        if (!AtBoard(board)) { SystemMessage("Step up to the board first.", SystemMessageKind.Prompt); return; }
        Bounty? sheet = Bounties.Sheets(this, board.Scene).FirstOrDefault(b => b.Id == id);
        // the day has turned, or the sheet was dealt with a moment ago: show what hangs there now
        if (sheet == null || (sheet.Kind == "craft") != (board.Board == BountyBoards.Crafting)) { SendBountyBoard(board); return; }
        switch (words[1])
        {
            case "accept": AcceptBounty(board, sheet); break;
            case "abandon": AbandonBounty(sheet); SendBountyBoard(board); break;
            case "claim" when sheet.Kind != "craft": ClaimBounty(board, sheet); break;
            case "handin" when sheet.Kind == "craft": HandInOrder(board, sheet); break;
        }
    }

    /// <summary>Why the sheet cannot be taken ("" = it can): one bounty of a kind and difficulty, one order of a craft at a time.</summary>
    private string RefusalOf(Bounty sheet)
        => BountyDirectory.TakenBy(this).Any(b => b.Slot == sheet.Slot && b.Id != sheet.Id)
            ? sheet.Kind == "craft" ? "You already hold an order of this craft from another city." : "You already hold a bounty of this kind from another city." : "";

    private void AcceptBounty(NpcDefinition board, Bounty sheet)
    {
        if (sheet.State != Bounty.Open) { SendBountyBoard(board); return; }
        if (RefusalOf(sheet) is { Length: > 0 } refusal) { SystemMessage(refusal, SystemMessageKind.Prompt); return; }
        sheet.State = Bounty.Taken;
        sheet.AcceptedAt = GameClock.UnixSeconds;
        Save();
        SystemMessage(sheet.Kind == "craft" ? $"Order taken: {ItemName(sheet.Item)} x {sheet.Amount}." : $"Bounty taken: {sheet.Name}.", SystemMessageKind.Information);
        Log.Info(Tag, $"{Name} takes bounty {sheet.Id} ({sheet.Slot}, {(sheet.Kind == "craft" ? sheet.Item + " x " + sheet.Amount : sheet.Name)})");
        SendBountyBoard(board, happened: "taken", id: sheet.Id);
    }

    /// <summary>A sheet given up hangs on the board again until the day turns, the same one: giving up draws no new sheet.</summary>
    private void AbandonBounty(Bounty sheet)
    {
        if (sheet.State == Bounty.Open) return;
        Bounties.Withdraw(this, sheet.Id);
        sheet.State = Bounty.Open;
        sheet.AcceptedAt = 0;
        Save();
        SystemMessage(sheet.Kind == "craft" ? $"Order given up: {ItemName(sheet.Item)}." : $"Bounty given up: {sheet.Name}.");
    }

    /// <summary>The target is down (BountyDirectory.TargetDown).</summary>
    public void BountyFulfilled(Bounty bounty)
    {
        Save();
        string city = Bounties.PlaceName(bounty.City * 1000 + 1);
        SystemMessage($"{bounty.Name} has fallen. Claim your reward at the bounty board of {city}.", SystemMessageKind.Information);
        Log.Info(Tag, $"{Name} fulfilled bounty {bounty.Id} ({bounty.Slot}, {bounty.Name})");
    }

    private void ClaimBounty(NpcDefinition board, Bounty sheet)
    {
        if (sheet.State != Bounty.Ready) { SystemMessage($"{sheet.Name} is still at large.", SystemMessageKind.Prompt); return; }
        PayBounty(board, sheet, sheet.Silver);
    }

    /// <summary>Takes the articles, whoever made them and however he came by them. The silver is reckoned again: a price that has
    /// fallen since the order was posted lowers it.</summary>
    private void HandInOrder(NpcDefinition board, Bounty sheet)
    {
        if (sheet.State != Bounty.Taken) return;
        int carried = Owned(sheet.Item);
        if (carried < sheet.Amount)
        {
            SystemMessage($"The order asks for {sheet.Amount} x {ItemName(sheet.Item)}; you carry {carried}.", SystemMessageKind.Prompt);
            return;
        }
        int silver = Math.Min(sheet.Silver, Bounties.OrderSilver(sheet.Item, sheet.Amount));
        TakeOwned(sheet.Item, sheet.Amount, "(craft order)");
        PayBounty(board, sheet, silver);
    }

    private void PayBounty(NpcDefinition board, Bounty sheet, int silver)
    {
        BountyLog log = BountyDirectory.LogOf(this);
        if (!log.Boards.TryGetValue(sheet.City, out BountyBoardSheets? sheets) || !sheets.Sheets.Remove(sheet)) return;
        log.Done++;
        SetMoney(Money + silver);
        if (sheet.Experience > 0) GainQuestExperience(sheet.Skill, sheet.Experience);
        SystemMessage(sheet.Kind == "craft"
            ? $"Order filled: {ItemName(sheet.Item)} x {sheet.Amount}. You receive {silver:N0} silver coins and {sheet.Experience} experience."
            : $"Bounty paid: {sheet.Name}. You receive {silver:N0} silver coins and {sheet.Experience} experience.", SystemMessageKind.Gain);
        Bounties.Measure(this);
        Bounties.Fill(this, log, sheets, board.Scene, sheet.Slot);
        Save();
        Log.Info(Tag, $"{Name} is paid for bounty {sheet.Id} ({sheet.Slot}): {silver} silver, {sheet.Experience} {sheet.Skill}");
        SendBountyBoard(board, happened: "torn", id: sheet.Id);
    }

    // ---------------------------------------------------------------- what the client is told

    private object[] BountySpots(Bounty b) => b.Kind == "craft" ? [] : [new JournalSpot(b.Scene, b.X, b.Z)];

    /// <summary>Where the sea chart marks the bounty: the ship itself, or the port of the land target's city.</summary>
    private (int Scene, float X, float Z) ChartSpot(Bounty b)
    {
        if (b.Kind == "craft") return default;
        if (b.Kind == "sea") return (b.Scene, b.X, b.Z);
        List<MarketPort> ports = GameplayData.For(Context.Settings).Ports;
        return (Gameplay.PortOf(b.Scene) ?? ports.FirstOrDefault(p => p.Groups.Contains(b.City))) is { } port
            ? (port.Map, port.X, port.Z) : default;
    }

    /// <summary>What the poster's portrait wears: the kind's weapon, or the plain rig of the ship (CodexViews).</summary>
    private object[] BountyLook(Bounty b)
    {
        if (b.Kind == "land") return MonsterArms.Of(b.Species) is { } arms ? [.. arms.Properties().Select(p => (object)new { p.Key, V = p.Value })] : [];
        if (b.Kind != "sea") return [];
        SeaNpcDefinition ship = Bounties.ShipOf(b);
        ShipDefinition type = Yard.Find(ship.Model) ?? new ShipDefinition { Model = ship.Model, MastFront = 2211101, MastMiddle = 2211401, MastBack = 2211101 };
        return new (string Key, int V)[]
        {
            ("Model", type.Model), ("ShipModel", type.Model), ("S/Level", type.Tier), ("S/Color", ship.Color), ("S/MastFront", type.MastFront),
            ("S/MastMiddle", type.MastMiddle), ("S/MastBack", type.MastBack), ("S/SailTex", b.SailCloth != 0 ? b.SailCloth : Yard.Rules.PlainSailCloth), ("S/Flag", b.Flag), ("RatioSailHP", 100),
        }.Select(p => (object)new { p.Key, p.V }).ToArray();
    }

    private string BountyPlace(Bounty b)
    {
        if (b.Kind == "craft") return "";
        if (b.Kind == "land") return Bounties.PlaceName(b.Scene);
        string port = GameplayData.For(Context.Settings).Ports.Where(p => p.Map == b.Scene)
            .MinBy(p => (p.X - b.X) * (p.X - b.X) + (p.Z - b.Z) * (p.Z - b.Z))?.Place ?? "";
        return $"Open sea off {port}";
    }

    private object SheetView(Bounty b)
    {
        bool craft = b.Kind == "craft";
        int carried = craft ? Owned(b.Item) : 0;
        (int chart, float chartX, float chartZ) = ChartSpot(b);
        return new
        {
            b.Id, b.Slot, b.Kind, b.State, b.Difficulty, Seal = craft ? "" : BountyTexts.Difficulties[b.Difficulty],
            Title = craft ? Context.Data.NameOf(b.Item) : b.Name, b.Species, b.Trait,
            Story = craft ? string.Format(b.Story, b.Amount, Context.Data.NameOf(b.Item)) : b.Story, Place = BountyPlace(b),
            b.Level, b.Model, b.Item, Photo = craft ? Context.Data.PhotoOf(b.Item) : 0, b.Amount, Carried = carried,
            b.Skill, SkillName = Context.Data.NameOf(b.Skill), Yours = SkillLevel(b.Skill), b.Experience,
            Silver = craft ? Math.Min(b.Silver, Bounties.OrderSilver(b.Item, b.Amount)) : b.Silver, Refusal = b.State == Bounty.Open ? RefusalOf(b) : "",
            Spots = BountySpots(b), ChartScene = chart, ChartX = chartX, ChartZ = chartZ, Look = BountyLook(b),
        };
    }

    private object LockedView(string craft) => new
    {
        Id = 0, Slot = "craft-" + craft, Kind = "craft", State = "locked", Skill = craft, SkillName = Context.Data.NameOf(craft), Yours = SkillLevel(craft),
        Refusal = SkillLevel(craft) <= 0 ? $"Learn {Context.Data.NameOf(craft)} from a tutor to be given such orders." : "No order suits your skill today.",
    };

    public void SendBountyBoard(NpcDefinition board, bool open = false, string happened = "", int id = 0)
    {
        List<Bounty> sheets = Bounties.Sheets(this, board.Scene);
        bool craft = board.Board == BountyBoards.Crafting;
        object[] rows = craft
            ? BountyDirectory.Crafts.Select(c => sheets.FirstOrDefault(b => b.Slot == "craft-" + c) is { } b ? SheetView(b) : LockedView(c)).ToArray()
            : BountyDirectory.CombatSlots.Select(s => sheets.FirstOrDefault(b => b.Slot == s)).Where(b => b != null).Select(b => SheetView(b!)).ToArray();
        string json = JsonSerializer.Serialize(new
        {
            Board = board.Id, Kind = board.Board, City = Bounties.PlaceName(board.Scene), Open = open, Reset = BountyDirectory.SecondsToReset(),
            Happened = happened, Which = id, Sheets = rows,
        });
        SendJson("BountyBoard", "Sheets", json);
    }

    private void ReadBoardAloud(NpcDefinition board)
    {
        SystemMessage($"The {board.Name} needs the OpenVCO client: it shows the sheets and lets you take them.", SystemMessageKind.Information);
        foreach (Bounty b in Bounties.Sheets(this, board.Scene).Where(b => (b.Kind == "craft") == (board.Board == BountyBoards.Crafting)))
            SystemMessage(b.Kind == "craft" ? $"Order: {ItemName(b.Item)} x {b.Amount}." : b.Difficulty switch
            {
                0 => $"Easy bounty: {b.Name}, {BountyPlace(b)}.",
                1 => $"Medium bounty: {b.Name}, {BountyPlace(b)}.",
                _ => $"Hard bounty: {b.Name}, {BountyPlace(b)}.",
            });
    }

    // ---------------------------------------------------------------- quest log

    /// <summary>Bounties in the quest log carry ids from here on, clear of every quest's.</summary>
    public const int BountyLogId = 900_000_000;
    public const string BountyCategory = "Bounties";

    private IEnumerable<object> BountyTasks() => BountyDirectory.TakenBy(this).OrderBy(b => b.AcceptedAt).Select(b =>
    {
        bool craft = b.Kind == "craft", ready = craft ? Owned(b.Item) >= b.Amount : b.State == Bounty.Ready;
        int boardId = BountyBoards.IdOf(b.City * 1000 + 1, craft ? BountyBoards.Crafting : BountyBoards.Combat);
        NpcDefinition[] contacts = Context.Data.Npcs.TryGetValue(boardId, out NpcDefinition? board) ? [board] : [];
        string city = Bounties.PlaceName(b.City * 1000 + 1), item = Context.Data.NameOf(b.Item);
        return (object)new
        {
            Id = BountyLogId + b.Id, Title = craft ? $"Order: {item}" : b.Name, Category = BountyCategory, Tab = 2,
            Description = craft ? string.Format(b.Story, b.Amount, item) : b.Story,
            Objective = ready ? $"Claim your reward at the board in {city}." : craft ? $"Bring {b.Amount} x {item} to the board in {city}. Bought ones count too."
                : b.Kind == "sea" ? $"Sink the ship of {b.Name}." : $"Defeat {b.Name}.",
            Reward = $"{b.Silver:N0} silver coins, {b.Experience} experience in {Context.Data.NameOf(b.Skill)}", MinLevel = 0, Date = "",
            Steps = Array.Empty<string>(), Amount = craft ? Math.Min(b.Amount, Owned(b.Item)) : ready ? 1 : 0, Goal = craft ? b.Amount : 1, Ready = ready, Abandon = true,
            Hunts = craft || ready ? [] : new[] { new JournalHunt(b.Name, 0, 1, [new JournalSpot(b.Scene, b.X, b.Z)]) }, ReturnTo = boardId,
            Codex = "bounty-boards", CodexTitle = "Bounty boards",
            Contacts = contacts.Select(n => new { n.Id, n.Name, n.Scene, n.X, n.Z, n.PersonalName, n.Title, n.Label }).ToArray(),
        };
    });

    private bool AbandonFromLog(int id)
    {
        if (id < BountyLogId) return false;
        if (BountyDirectory.Held(this, id - BountyLogId) is { } bounty) AbandonBounty(bounty);
        return true;
    }

    /// <summary>The sea battle's messages speak of "The Crete Peg Leg Raiding Ship"; a captain has a name ("Zoe Laskari the Sea Witch
    /// engages you"). Only in English: the translated templates carry no article.</summary>
    private string WithoutArticle(string text)
        => English && text.StartsWith("The ", StringComparison.Ordinal) && Character.Bounties != null
           && BountyDirectory.TakenBy(this).Any(b => b.Name.Length > 0 && text.AsSpan(4).StartsWith(b.Name, StringComparison.Ordinal)) ? text[4..] : text;
}
