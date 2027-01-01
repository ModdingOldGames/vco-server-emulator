using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public static class FleetOption
{
    public const int First = 240;
    public const int Menu = 240;
    public const int Market = 241;
    public const int Dock = 242;
    public const int Rebuild = 243;
    public const int Dye = 244;
    public const int Supplies = 245;
    /// <summary>The Docker's "Dock" option (0.70 gnnpc001.ini -40001 = NpcTxt00000028 "Dock").</summary>
    public const int DockerDock = 246;
    /// <summary>The Shipyard Boss's "Sell a ship" (ClientSession.ShipSale.cs) [ours].</summary>
    public const int Sell = 247;
    /// <summary>A mast and a helm for the flagship (ClientSession.ShipParts.cs) [ours].</summary>
    public const int FitMast = 248;
    public const int FitHelm = 249;
    public const int FirstSupply = 250;
    public const int LastSupply = 261;
    public const int FirstDye = 262;
    public const int Last = 279;
}

public static class FleetTables
{
    public const byte ShipDyeId = 5;
    public const byte SailDyeId = 6;

    public static readonly TableDefinition ShipDye = new(ShipDyeId, "ShipDye", Columns());

    public static readonly TableDefinition SailDye = new(SailDyeId, "SailDye", Columns());

    public static bool Usable
        => GameTables.All.Concat(ProgressTables.All).Concat(MailTables.All).Concat(CraftingTables.All)
            .All(table => table.Id != ShipDyeId && table.Id != SailDyeId);

    public static TableDefinition[] All => Usable ? new[] { ShipDye, SailDye } : Array.Empty<TableDefinition>();

    private static TableColumn[] Columns() =>
    [
        new("Name", PropertyType.String),
        new("Value", PropertyType.String),
        new("Res", PropertyType.String),
    ];
}

public enum ShipAttribute
{
    Move,
    Fight,
    Load,
}

public sealed partial class ClientSession
{
    private const int DockSlots = 8;
    /// <summary>Least places of the rebuild list; a yard of many levels gets as many as it has ships.</summary>
    private const int RebuildSlots = 12;

    private readonly List<ShipDefinition> _market = [];
    private readonly List<int> _dock = [];
    private readonly List<ShipDefinition> _rebuildOffers = [];
    private bool _dockOpen;
    private bool _rebuildOpen;
    private int _dyeScene;

    private ShipCatalogData Yard => ShipCatalog.Load(Context.Settings);

    public OwnedShip ActiveShip
    {
        get
        {
            EnsureFleet();
            return Character.Fleet![Character.ActiveShip];
        }
    }

    public ShipDefinition ActiveShipType => ShipTypeOf(ActiveShip);

    public int ActiveShipModel => ActiveShipType.Model;

    public int ShipTier => ActiveShipType.Tier;

    public int FleetHullMax => ActiveShipType.Hull + Yard.Rules.WeaponHull * (ActiveShip.LevelFight - 1) + Yard.Rules.StructureHull * (ActiveShip.LevelLoad - 1)
        + (FittedFigurehead?.Hull ?? 0);

    public int FleetSailMax => ShipParts.SailMax(Yard.Rules, ActiveShip, ActiveShipType.Sail + Yard.Rules.ManeuverSail * (ActiveShip.LevelMove - 1)
        + Yard.Rules.WeaponSail * (ActiveShip.LevelFight - 1) + (FittedFigurehead?.Sail ?? 0));

    /// <summary>
    /// Why the hold cannot move onto <paramref name="ship"/> (null: it can): the articles, provisions and cargo aboard move
    /// with the captain, so a smaller ship must still carry them (Soldier96 2026-12-18 SHIP-10: the load read 357/300).
    /// </summary>
    private string? HoldTooHeavyFor(OwnedShip ship)
    {
        int most = ShipTypeOf(ship).Load + Yard.Rules.StructureLoad * (ship.LevelLoad - 1) + (FigureheadOf(ship)?.Load ?? 0)
            + 20 * UniqueSkillLevel("US_HALIEUTICS2");
        int load = ShipLoad;
        return load <= most ? null : $"{OwnedName(ship)} can carry {most}, your hold is {load}. Sell or unload some of it first.";
    }

    public int FleetLoadMax => ActiveShipType.Load + Yard.Rules.StructureLoad * (ActiveShip.LevelLoad - 1) + (FittedFigurehead?.Load ?? 0);

    public int FleetSailorsMax => Math.Max(1, ActiveShipType.Sailors) + (FittedFigurehead?.Sailors ?? 0);

    /// <summary>Gun ports a side: the ship type's, plus half of the figurehead's "Cannons +N" (ClientSession.ShipFittings.cs).</summary>
    public int FleetCannonsPerSide => ActiveShipType.CannonsPerSide + FigureheadCannonsPerSide;

    public int ShipAttributeCap => ShipRebuildRules.AttributeCap(Yard.Rules, ShipTier);

    private static string ShipAttributeName(ShipAttribute attribute) => attribute switch
    {
        ShipAttribute.Move => "Maneuverability",
        ShipAttribute.Fight => "Military Equipment",
        _ => "Structure",
    };

    public void GainShipExperience(ShipAttribute attribute, long amount)
    {
        if (amount <= 0 || Character.Fleet == null) return;
        OwnedShip owned = ActiveShip;
        int Level() => attribute switch
        {
            ShipAttribute.Move => owned.LevelMove,
            ShipAttribute.Fight => owned.LevelFight,
            _ => owned.LevelLoad,
        };
        int cap = ShipAttributeCap;
        if (Level() >= cap) return;
        bool raised = ShipRebuildRules.GainExperience(owned, attribute, amount, cap, Rule.Skills, out long credited);
        if (!IsBot && credited > 0) _floatShip[attribute] = _floatShip.GetValueOrDefault(attribute) + credited;
        int level = Level();
        if (!raised)
        {
            (string name, int kept) = attribute switch
            {
                ShipAttribute.Move => ("ExpMove", owned.ExpMove),
                ShipAttribute.Fight => ("ExpFight", owned.ExpFight),
                _ => ("ExpLoad", owned.ExpLoad),
            };
            if (PropertyTable.Has(name)) Send(ViewPackets.UpdateItem(ViewId.Ship, 1, new PropertyBag { [name] = kept }), "(ship experience)");
            return;
        }
        string label = ShipAttributeName(attribute);
        FlushExperienceFloater();
        ShowLevelUp(ship: true);
        SystemMessage($"Your ship's {label} reached level {level}.", SystemMessageKind.Upgrade);
        if (attribute == ShipAttribute.Fight) MendShipOnLevel();
        SendFleetShip();
        Save();
        Log.Info(Tag, $"{Name}: ship {label} level {level}");
    }

    /// <summary>A new level of Military Equipment mends hull and sails to the full [bbo-live: 11 of 11 damaged hulls, 15 of 15
    /// sails; owner 2026-12-25]. Structure mends nothing, Maneuverability is not clear in the data and mends nothing here. The
    /// ship's armour keeps its wear (owner), and a sunk ship stays a wreck for the shipyard. A level comes once, so no fight can
    /// be stretched with it.</summary>
    private void MendShipOnLevel()
    {
        if (!Rule.Skills.MilitaryLevelMendsShip || SeaSunk || ShipHull <= Sea.Data.Rules.SunkDurability) return;
        if (ShipHull >= ShipHullMax && ShipSail >= FleetSailMax) return;
        SetShipHull(ShipHullMax);
        SetShipSail(FleetSailMax);
        SystemMessage("Your crew has mended the ship: hull and sails are whole again.", SystemMessageKind.Upgrade);
    }

    public void EnsureFleet()
    {
        if (Character.Fleet is { Count: > 0 })
        {
            if (Character.ActiveShip < 0 || Character.ActiveShip >= Character.Fleet.Count) Character.ActiveShip = 0;
            return;
        }
        Character.Fleet = [new OwnedShip { Model = WorldSettings.ShipModel, Port = Yard.Rules.Port, GiftTier = ShipTypeOf(WorldSettings.ShipModel).Tier }];
        Character.ActiveShip = 0;
    }

    public void ApplyFleetShip(PropertyBag ship)
    {
        OwnedShip owned = ActiveShip;
        ShipDefinition type = ActiveShipType;
        var values = new PropertyBag
        {
            ["Model"] = type.Model,
            ["ShipModel"] = type.Model,
            ["S/Level"] = type.Tier,
            ["S/Color"] = owned.Color,
            ["S/Company"] = CompanyShips.Look(owned),
            ["S/MastFront"] = type.MastFront,
            ["S/MastMiddle"] = type.MastMiddle,
            ["S/MastBack"] = type.MastBack,
        };
        foreach ((string name, object value) in SeaPackets.Known(values)) ship[name] = value;
        ApplyShipFittingLooks(ship);
    }

    public PropertyBag FleetShipDetails()
    {
        EnsureShipState();
        OwnedShip owned = ActiveShip;
        ShipDefinition type = ActiveShipType;
        int sailMax = FleetSailMax;
        int cap = ShipAttributeCap;
        int Next(int level) => level >= cap ? 0 : Rule.Skills.ExperienceToNext(level);
        PropertyBag details = SeaPackets.Known(new PropertyBag
        {
            ["Name"] = ShipName,
            ["S/Name"] = ShipName,
            ["Index"] = 1,
            ["Amount"] = 1,
            ["Model"] = type.Model,
            ["ShipModel"] = type.Model,
            ["Photo"] = type.Photo,
            ["S/Photo"] = type.Photo,
            ["ShipType"] = type.Name,
            ["ShipKind"] = type.Kind,
            ["Level"] = type.Tier,
            ["S/Level"] = type.Tier,
            ["S/Color"] = owned.Color,
            ["S/Company"] = CompanyShips.Look(owned),
            ["S/SailTex"] = Character.SailCloth,
            ["S/Flag"] = 0,
            ["S/MastFront"] = type.MastFront,
            ["S/MastMiddle"] = type.MastMiddle,
            ["S/MastBack"] = type.MastBack,
            ["RatioSailHP"] = 100 * ShipSail / Math.Max(1, sailMax),
            ["S/HP"] = ShipHull,
            ["S/MaxHP"] = ShipHullMax,
            ["S/SailHP"] = ShipSail,
            ["S/MaxSailHP"] = sailMax,
            ["S/NumCannonL"] = Character.CannonsLeft,
            ["S/NumCannonR"] = Character.CannonsRight,
            ["CabinCannonMax"] = 2 * FleetCannonsPerSide,
            ["NumSailor"] = Character.Sailors,
            ["NumSailorMax"] = FleetSailorsMax,
            ["NumSailorBad"] = Character.SailorsWounded,
            ["S/BumpPower"] = 0,
            // 0.70 interface_main.ini: S/SailDrive is "SquareSailPropulsion", S/Sail1Drive "Fore-and-AftSailPropulsion",
            // S/OarDrive "OarPower"; ships.json keeps the square-sail value in Triangular and the lateen one in Square.
            ["S/SailDrive"] = type.Triangular,
            ["S/Sail1Drive"] = type.Square,
            ["S/OarDrive"] = type.Oar,
            ["S/Load"] = ShipLoad,
            ["S/LoadMax"] = ShipLoadMax,
            ["S/RotSpeed"] = type.Turning,
            ["ShipParts"] = ShipPartsText(owned),
            ["LevelMove"] = owned.LevelMove,
            ["LevelFight"] = owned.LevelFight,
            ["LevelLoad"] = owned.LevelLoad,
            ["ExpMove"] = owned.ExpMove,
            ["ExpFight"] = owned.ExpFight,
            ["ExpLoad"] = owned.ExpLoad,
            ["ExpMaxMove"] = Next(owned.LevelMove),
            ["ExpMaxFight"] = Next(owned.LevelFight),
            ["ExpMaxLoad"] = Next(owned.LevelLoad),
        });
        ApplyShipFittingLooks(details);
        return details;
    }

    public void SendFleetShip()
    {
        PropertyBag details = FleetShipDetails();
        details.Remove("Index");
        details.Remove("Amount");
        Send(ViewPackets.UpdateItem(ViewId.Ship, 1, details), "(ship details)");
    }

    public bool OpenFleetMenu(int npcId)
    {
        EnsureFleet();
        TalkingTo = npcId;
        OwnedShip owned = ActiveShip;
        ShipDefinition type = ActiveShipType;
        var entries = new List<(DialogueEntry, int, string)>
        {
            (DialogueEntry.Text, 0, $"Your flagship is the {ShipName}, a {type.Label} of level {type.LevelText}. "
                + $"Hull {ShipHull}/{FleetHullMax}, {FleetCannonsPerSide} gun ports a side, room for {FleetSailorsMax} sailors. "
                + $"You own {Character.Fleet!.Count} of {Yard.Rules.FleetMax} ships."),
            // the ships for sale are on the trade window's ship tab, the dock is the Docker's (0.70 gnnpc001 -40001)
            (DialogueEntry.Option, FleetOption.Rebuild, "Rebuild my ship"),
            (DialogueEntry.Option, FleetOption.Dye, "Paint the hull or dye the sails"),
            (DialogueEntry.Option, FleetOption.Supplies, "Buy shipbuilding materials"),
        };
        var answers = new List<TalkAnswer>();
        OfferParts(entries, answers);
        entries.Add((DialogueEntry.Option, ShipyardOption.Menu, "Back"));
        SendTalk(new TalkPage
        {
            Npc = npcId, Kind = "services", Back = ShipyardOption.Menu, Speech = "What shall we do with her?", FactsTitle = "Your ship",
            Facts =
            [
                new("Name", ShipName), new("Level", type.LevelText), new("Hull", $"{ShipHull} / {FleetHullMax}"), new("Sail", $"{ShipSail} / {FleetSailMax}"),
                new("Mast", owned.Mast > 0 ? $"Level {owned.Mast}, {PartGain(Yard.Rules, ShipParts.Mast)}" : "none fitted"),
                new("Helm", owned.Helm > 0 ? $"Level {owned.Helm}, {PartGain(Yard.Rules, ShipParts.Helm)}" : "none fitted"),
            ],
            Answers = answers,
        }, entries, "(fleet menu)");
        return true;
    }

    public bool HandleFleetOption(int target, int option)
    {
        if (option is < FleetOption.First or > FleetOption.Last) return false;
        EnsureFleet();
        switch (option)
        {
            case FleetOption.Menu:
                OpenFleetMenu(target);
                break;
            case FleetOption.Market:
                if (!ShipyardOpen) OpenShipyard();
                ShowShipMarket();
                FleetSay(target, "The hulls on the slip are listed under Ship. Click one to buy it.");
                break;
            case FleetOption.Dock:
                OpenDock();
                FleetSay(target, "Pick a ship and take it out to make it your flagship.");
                break;
            case FleetOption.DockerDock:
                OpenDock();
                // NpcMenuStr NpcTxt00000009 (0.70 Docker)
                Send(NpcMenuPacket(target,
                [
                    (DialogueEntry.Text, 0, "You sail with one ship at a time. The others stay here, safe with us. Come back when you want another one, and she will be ready."),
                    (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
                ]), "(docker dock)");
                break;
            case FleetOption.Sell:
                OpenShipSale(target);
                break;
            case FleetOption.Rebuild:
                OpenRebuild(target);
                break;
            case FleetOption.Dye:
                OpenDye(target);
                break;
            case FleetOption.FitMast:
            case FleetOption.FitHelm:
                FitShipPart(target, option == FleetOption.FitMast ? ShipParts.Mast : ShipParts.Helm);
                OpenFleetMenu(target);
                break;
            case FleetOption.Supplies:
                ShowSupplies(target);
                break;
            case >= FleetOption.FirstSupply and <= FleetOption.LastSupply:
                BuySupply(option - FleetOption.FirstSupply);
                ShowSupplies(target);
                break;
            case >= FleetOption.FirstDye:
                List<DyeDefinition> dyes = OfferedDyes();
                int choice = option - FleetOption.FirstDye;
                if (choice >= dyes.Count) return false;
                _dyeScene = Scene;
                FleetDye(dyes[choice].Sail, dyes[choice].Key);
                ShowDyeChoices(target);
                break;
            default:
                return false;
        }
        return true;
    }

    public void CloseFleetViews()
    {
        CloseDock();
        CloseRebuild();
        CloseShipSale();
        _dyeScene = 0;
    }

    public void ShowShipMarket()
    {
        if (_yard.TryGetValue(SeaPackets.YardShipView, out List<string>? spare))
        {
            if (spare.Count > 0) return;
            _yard.Remove(SeaPackets.YardShipView);
            Send(ViewPackets.Delete(SeaPackets.YardShipView), "(drop empty shipyard shelf)");
        }
        EnsureFleet();
        _market.Clear();
        var shelf = new List<string>();
        _yard[SeaPackets.YardShipView] = shelf;
        Send(ViewPackets.Create(SeaPackets.YardShipView, ViewId.ShopSlots), "(shipyard ships)");
        foreach (ShipDefinition type in ShipsSoldHere().Take(ViewId.ShopSlots))
        {
            _market.Add(type);
            shelf.Add(type.Name);
            Send(ViewPackets.AddItem(SeaPackets.YardShipView, shelf.Count, SeaPackets.Known(new PropertyBag
            {
                ["Name"] = type.Name,
                ["Index"] = shelf.Count,
                ["Amount"] = 1,
                ["Photo"] = type.Photo,
                ["Kind"] = 0,
                ["ItemType"] = SeaPackets.ItemTypeShip,
                ["Cost"] = type.Price,
                ["ShowPrice"] = type.Price,
                ["Level"] = type.Tier,
                ["ShipType"] = type.Name,
                ["ShipKind"] = type.Kind,
                ["S/MaxHP"] = type.Hull,
                ["S/MaxSailHP"] = type.Sail,
                ["NumSailorMax"] = type.Sailors,
                ["CabinCannonMax"] = 2 * type.CannonsPerSide,
                ["S/LoadMax"] = type.Load,
            })), "(shipyard ship)");
        }
    }

    /// <summary>
    /// The port's ship catalogue (generated shipyards.json: the starter plus the ships of the wiki's rebuild ports); a port
    /// without one sells every ship up to its tier. Only the levels of FleetRules.SoldTiers are offered (0.70: the beginner
    /// ship alone).
    /// </summary>
    public IEnumerable<ShipDefinition> ShipsSoldHere()
    {
        ShipyardPort? yard = Gameplay.ShipyardOf(Scene);
        List<int> tiers = Yard.Rules.SoldTiers;
        IEnumerable<ShipDefinition> ships;
        if (yard is { Ships.Count: > 0 })
            ships = yard.Ships.Select(model => Yard.Find(model)).OfType<ShipDefinition>().Where(ship => ship.Sold);
        else
            ships = Yard.Ships.Where(ship => ship.Sold && ship.Tier <= (yard?.MaxTier ?? int.MaxValue));
        return tiers.Count == 0 ? ships : ships.Where(ship => tiers.Contains(ship.Tier));
    }

    public void BuyShip(int index, bool flagship, string name)
    {
        EnsureFleet();
        if (!_yard.ContainsKey(SeaPackets.YardShipView) || index < 1 || index > _market.Count)
        {
            SystemMessage("Ask a shipwright to show you the ships for sale first.");
            return;
        }
        ShipDefinition type = _market[index - 1];
        List<OwnedShip> fleet = Character.Fleet!;
        if (fleet.Count >= Yard.Rules.FleetMax)
        {
            SystemMessage($"The dock has no room: you already own {fleet.Count} ships.");
            return;
        }
        if (!MayCommand(type, out string refusal))
        {
            SystemMessage(refusal);
            return;
        }
        name = name.Replace('\u0003', ' ').Trim();
        if (name.Length == 0) name = UsualShipName(type);
        if (name.Length > ShipNameLimit || !name.All(letter => Commands.TypedText.InName(letter, spaces: true)))
        {
            SystemMessage($"A ship name must be 1 to {ShipNameLimit} letters long.");
            return;
        }
        if (!PayShipyard(type.Price)) return;
        SiegeDirectory.Of(Context).CollectTax(this, type.Price);

        // a yard set up to sell bigger hulls: only what a rebuild adds later counts when she is sold
        DockNewShip(type, name, type.Tier > 0 ? type.Tier : -1);
        PurchaseSound();
        Log.Info(Tag, $"{Name} buys a {type.Label} called {name} for {type.Price}");
        if (flagship && !AtSea && HoldTooHeavyFor(fleet[^1]) is { } heavy)
        {
            SystemMessage($"The {name} is yours. She is waiting in the dock: {heavy}");
        }
        else if (flagship && !AtSea)
        {
            SwitchShip(fleet.Count - 1);
            SystemMessage($"The {name} is yours and now your flagship. She carries no cannons yet.");
            TellIdleTelescope();
        }
        else
        {
            SystemMessage($"The {name} is yours. She is waiting in the dock.");
            Save();
        }
        if (_dockOpen) OpenDock();
    }

    internal static string UsualShipName(ShipDefinition type) => type.Label.Length > ShipNameLimit ? type.Label[..ShipNameLimit] : type.Label;

    /// <summary>A new ship at the end of the fleet, in this port's dock; the caller has checked that there is room.</summary>
    private void DockNewShip(ShipDefinition type, string name, int giftTier)
        => Character.Fleet!.Add(new OwnedShip
        {
            Model = type.Model,
            Name = name,
            Port = DockHere,
            Berth = BerthHere,
            SailCloth = Yard.Rules.SailClothOf(type),
            CannonName = Character.CannonName,
            GiftTier = giftTier,
        });

    /// <summary>
    /// GM /giveship: a ship as the shipyard sells one, without price, materials or skill, into the dock of this port. The
    /// flagship with her crew, cannons and hold stays as she is; the player takes the new one out of the dock himself.
    /// <paramref name="wanted"/>: a name or part of it, in English or his language, or a model number; "list" names them all.
    /// </summary>
    public void GiveShip(string wanted)
    {
        EnsureFleet();
        List<ShipDefinition> ships = Yard.Ships.OrderBy(ship => ship.Rank).ThenBy(ship => ship.Model).ToList();
        if (wanted.Equals("list", StringComparison.OrdinalIgnoreCase))
        {
            ListShips(ships);
            return;
        }
        List<ShipDefinition> found = ships.Where(ship => ship.Model.ToString(System.Globalization.CultureInfo.InvariantCulture) == wanted || ship.Name == wanted).ToList();
        if (found.Count == 0) found = ships.Where(ship => ArticleIs(ship.Name, wanted)).ToList();
        if (found.Count == 0) found = ships.Where(ship => ArticleMatches(ship.Name, wanted)).ToList();
        if (found.Count == 0)
        {
            SystemMessage($"No ship is called '{wanted}'. Type /giveship list to see them all.");
            return;
        }
        if (found.Count > 1)
        {
            SystemMessage($"Several ships fit '{wanted}'. Type more of the name, or the number:");
            ListShips(found);
            return;
        }
        if (AtSea)
        {
            SystemMessage("You can only be given a ship ashore. Go to a port first.");
            return;
        }
        if (Character.Fleet!.Count >= Yard.Rules.FleetMax)
        {
            SystemMessage($"The dock has no room: you already own {Character.Fleet.Count} ships.");
            return;
        }
        string name = UsualShipName(found[0]);
        DockNewShip(found[0], name, found[0].Tier);
        Save();
        Log.Info(Tag, $"{Name} is given a {found[0].Label} ({found[0].Model}) by /giveship");
        SystemMessage($"The {ArticleShown(found[0].Name)} is yours. She is waiting in the dock of {PortShown(HerePort)}: ask the Docker there for her.");
        if (_dockOpen) OpenDock();
    }

    /// <summary>One line a level: "Level 3: 2011028 Light Frigate Ship, ...".</summary>
    private void ListShips(IEnumerable<ShipDefinition> ships)
    {
        foreach (IGrouping<string, ShipDefinition> level in ships.GroupBy(ship => ship.LevelText))
            SystemMessage($"{Tr("Level")} {level.Key}: {string.Join(", ", level.Select(ship => $"{ship.Model} {ArticleShown(ship.Name)}"))}");
    }

    public void OpenDock()
    {
        EnsureFleet();
        CloseDock();
        if (_yard.TryGetValue(SeaPackets.DockView, out List<string>? spare) && spare.Count == 0)
        {
            _yard.Remove(SeaPackets.DockView);
            Send(ViewPackets.Delete(SeaPackets.DockView), "(drop empty shipyard shelf)");
        }
        List<OwnedShip> fleet = Character.Fleet!;
        _dockOpen = true;
        _dock.AddRange(FleetOrder());
        SendFleetList(FleetListDock);
        Send(ViewPackets.Create(SeaPackets.DockView, DockSlots), "(dock view)");
        for (int i = 0; i < _dock.Count; i++)
        {
            OwnedShip owned = fleet[_dock[i]];
            ShipDefinition type = ShipTypeOf(owned);
            bool active = _dock[i] == Character.ActiveShip;
            Send(ViewPackets.AddItem(SeaPackets.DockView, i + 1, SeaPackets.Known(new PropertyBag
            {
                ["Index"] = i + 1,
                ["Name"] = active ? ShipName : OwnedName(owned),
                ["Photo"] = type.Photo,
                ["Amount"] = 1,
                ["Pierage"] = active || LiesHere(owned) ? 0 : BringFee(owned),
                ["ShipType"] = type.Name,
                ["PortCity"] = PortShown(active ? HerePort : DockOf(owned)),
                ["Level"] = type.Tier,
            })), "(docked ship)");
        }
    }

    /// <summary>This scene, or the city outside the door of a room of ours.</summary>
    private int PortScene => RoomCatalog.Load(Context.Settings).Of(Scene)?.Way?.Scene ?? Scene;

    /// <summary>The port whose dock this scene's docker and shipyard keep (shipyard place, else market place, else the home port).</summary>
    private string HerePort
        => Gameplay.ShipyardOf(PortScene)?.Place is { Length: > 0 } yard ? yard
            : Gameplay.PortOf(PortScene)?.Place is { Length: > 0 } market ? market
            : Yard.Rules.Port;

    /// <summary>
    /// A port's name for the captain. The port tables and saves keep "Alexander", the stem of 0.70's scene names (Alexander City,
    /// Alexander Port); the place itself is Alexandria on 0.70's maps (IDName00000309).
    /// </summary>
    internal static string PortShown(string port) => port.Equals("Alexander", StringComparison.OrdinalIgnoreCase) ? "Alexandria" : port;

    /// <summary>The name the six New World ports share in a save (OwnedShip.Berth).</summary>
    private const string NewWorldDock = "Cruz";

    /// <summary>What a ship left here is saved with: OwnedShip.Port and OwnedShip.Berth.</summary>
    private string DockHere => Gameplay.SharesGroup(PortScene) ? NewWorldDock : HerePort;
    private string BerthHere => Gameplay.SharesGroup(PortScene) ? HerePort : "";

    /// <summary>A docked ship is taken out where she was left; ships of old saves without a port are anywhere, those of old saves
    /// in "Cruz" in any port of the New World.</summary>
    private bool DockedHere(OwnedShip owned) => LiesHere(owned) && !UnderWay(owned);

    /// <summary>Saved in this port, though she may still be under way to it (ClientSession.ShipVoyage).</summary>
    private bool LiesHere(OwnedShip owned)
        => owned.Port.Length == 0 || (owned.Port.Equals(DockHere, StringComparison.OrdinalIgnoreCase)
            && (BerthHere.Length == 0 || owned.Berth.Length == 0 || owned.Berth.Equals(BerthHere, StringComparison.OrdinalIgnoreCase)));

    /// <summary>The port a docked ship lies in: this one where she can be taken out here.</summary>
    private string DockOf(OwnedShip owned)
        => LiesHere(owned) ? HerePort : owned.Berth.Length > 0 && owned.Port == NewWorldDock ? owned.Berth : owned.Port;

    public void CloseDock()
    {
        _dock.Clear();
        if (!_dockOpen) return;
        _dockOpen = false;
        Send(ViewPackets.Delete(SeaPackets.DockView), "(close dock)");
    }

    public void ChangeShip(int index)
    {
        EnsureFleet();
        if (!_dockOpen || index < 1 || index > _dock.Count)
        {
            SystemMessage("Visit the dock at a shipyard to change ships.");
            return;
        }
        int chosen = _dock[index - 1];
        if (chosen == Character.ActiveShip)
        {
            SystemMessage("That ship is already your flagship.");
            return;
        }
        if (AtSea)
        {
            SystemMessage("You can only change ships in port.");
            return;
        }
        OwnedShip docked = Character.Fleet![chosen];
        if (UnderWay(docked))
        {
            SystemMessage(UnderWayWords(docked), SystemMessageKind.Prompt);
            return;
        }
        if (!DockedHere(docked))
        {
            // formatstring.ini [shipplace] "${0} is located at ${1:position}" (0.70)
            SystemMessage($"{OwnedName(docked)} is located at {PortShown(DockOf(docked))}. She can be taken out of the dock there.");
            return;
        }
        if (HoldTooHeavyFor(docked) is { } heavy)
        {
            SystemMessage(heavy, SystemMessageKind.Prompt);
            return;
        }
        SwitchShip(chosen);
        ShipDefinition type = ActiveShipType;
        SystemMessage($"The {ShipName} ({type.Label}) is now your flagship.");
        TellIdleTelescope();
        Log.Info(Tag, $"{Name} changes ship to {ShipName} ({type.Model})");
        OpenDock();
    }

    public void OpenRebuild(int npcId)
    {
        EnsureFleet();
        CloseRebuild();
        if (ActiveShip.Company.Length > 0)
        {
            FleetSay(npcId, CompanyShipNoRebuild);
            return;
        }
        // Everything this yard rebuilds, whatever the flagship is now, as BBO's shipyards show it (Soldier96); she still
        // goes one level at a time (RebuildShip). Tier 12 has profession flagships beside the plain ships: a captain sees
        // those his profession may command.
        _rebuildOffers.AddRange(Yard.Rebuilds.Where(YardRebuilds).OrderBy(level => level.Tier).ThenBy(level => level.Half)
            .SelectMany(level => ShipRebuildRules.Offers(Yard, level, Character.WorkRoute)));
        int tier = ActiveShipType.Tier, next = tier + 1;
        RebuildStep? step = Yard.Ships.Any(ship => ship.Tier == next && !ship.NpcOnly) ? Yard.FindRebuild(next) : null;
        _rebuildOpen = true;
        Send(ViewPackets.Create(SeaPackets.RebuildView, Math.Max(RebuildSlots, _rebuildOffers.Count)), "(rebuild view)");
        for (int i = 0; i < _rebuildOffers.Count; i++)
        {
            ShipDefinition target = _rebuildOffers[i];
            RebuildStep level = Yard.FindRebuild(target)!;
            string materials = string.Join(' ', level.Timber.Select(grade => $"ConsResWood,{grade},{level.Count}")
                .Concat(level.Metal.Select(grade => $"ConsResMetal,{grade},{level.Count}"))
                .Concat(level.Items.Concat(RebuildParts(target.Tier)).Select(pair => $"{pair.Key},0,{pair.Value}")));
            Send(ViewPackets.AddItem(SeaPackets.RebuildView, i + 1, SeaPackets.Known(new PropertyBag
            {
                ["Index"] = i + 1,
                ["Name"] = target.Name,
                ["Photo"] = target.Photo,
                ["Amount"] = 1,
                ["ShipKind"] = target.Kind,
                ["ShipType"] = target.Name,
                ["ShipModel"] = target.Model,
                ["Level"] = target.Tier,
                ["ShipRebuildCost"] = level.Silver,
                ["ShipRebuildRes"] = materials,
            })), "(rebuild choice)");
        }
        // "ShowRebuildShip level next here ports more minutes": her level, the one she can be rebuilt to (0 = none is left), whether this
        // yard does it, and if not the nearest yards that do, how many others there are and the minutes to sail to each
        List<(string City, int Minutes)> ports = step == null || YardRebuilds(step) ? [] : RebuildVoyages(step);
        Send(ChatPackets.Script(0, $"ShowRebuildShip {tier} {(step == null ? 0 : next)} {(step != null && YardRebuilds(step) ? 1 : 0)} "
            + $"{SeaPackets.OneWord(ports.Count == 0 ? "-" : string.Join(",", ports.Take(RebuildPortsNamed).Select(port => port.City)))} {Math.Max(0, ports.Count - RebuildPortsNamed)} "
            + (ports.Count == 0 ? "-" : string.Join(",", ports.Take(RebuildPortsNamed).Select(port => port.Minutes)))), "(rebuild dialog)");
    }

    public void CloseRebuild()
    {
        _rebuildOffers.Clear();
        if (!_rebuildOpen) return;
        _rebuildOpen = false;
        Send(ViewPackets.Delete(SeaPackets.RebuildView), "(close rebuild)");
    }

    public void QueryRebuildShip(int index)
    {
        if (!_rebuildOpen || index < 1 || index > _rebuildOffers.Count) return;
        ShipDefinition type = ActiveShipType;
        ShipDefinition target = _rebuildOffers[index - 1];
        Send(ChatPackets.Script(0, $"RebuildShipEffect Hull {target.Hull - type.Hull} Sail {target.Sail - type.Sail} "
            + $"Cannon {target.Cannons - type.Cannons} Load {target.Load - type.Load}"), "(rebuild effect)");
        List<string> needs = target.Rank <= type.Rank ? [] : RebuildNeeds(target);
        if (NotYet(target) is { } why) needs.Insert(0, "-" + why);
        Send(ChatPackets.Script(0, "RebuildShipNeed " + string.Join(' ', needs.Select(line => SeaPackets.OneWord(line)))), "(rebuild requirements)");
    }

    /// <summary>Why the flagship cannot become <paramref name="target"/> now, whatever the captain has: she is as good already, or
    /// a level between is missing. Null for a ship of her next level.</summary>
    private string? NotYet(ShipDefinition target)
    {
        ShipDefinition now = ActiveShipType;
        int tier = now.Tier;
        // a half level stands beside the way up: from 10 she goes to 10.5 or straight to 11
        return target.Rank <= now.Rank ? $"She is already level {now.LevelText}" : target.Tier > tier + (target.Half ? 0 : 1) ? $"First rebuild her to level {tier + 1}" : null;
    }

    /// <summary>
    /// The requirement lines of a rebuild into <paramref name="target"/> for the rebuild window (dlgShipRebuild "Requirement
    /// for reconstruction"): each line starts with "+" (met) or "-" (missing): skills, the ship attribute, silver, every
    /// material with the amount carried, and the port when this yard cannot do it.
    /// </summary>
    public List<string> RebuildNeeds(ShipDefinition target)
    {
        var lines = new List<string>();
        RebuildStep? step = Yard.FindRebuild(target);
        if (step == null) return lines;
        string Mark(bool ok) => ok ? "+" : "-";
        lines.Add($"{Mark(SkillLevel("SKILL_NAVIGATE") >= target.Voyage)}Voyage Level {target.Voyage}");
        if (target.SecondSkill > 0)
            lines.Add($"{Mark(SkillLevel(target.SecondSkillKey) >= target.SecondSkill)}{(target.Kind == 1 ? "Eloquence" : "Sea Battle")} Level {target.SecondSkill}");
        (int attribute, string attributeName) = RebuildAttribute(ActiveShip, target.Kind);
        lines.Add($"{Mark(attribute >= step.AttributeLevel)}Ship {attributeName} Level {step.AttributeLevel} (now {attribute})");
        if (ShipRebuildRules.SecondaryLevel(step) is > 0 and int secondary)
        {
            (int others, string otherNames) = ShipRebuildRules.OtherAttributes(ActiveShip, target.Kind);
            lines.Add($"{Mark(others >= secondary)}Ship {otherNames} Level {secondary} (now {others})");
        }
        lines.Add($"{Mark(Money >= step.Silver)}{step.Silver} silver coins");
        FleetRules rules = Yard.Rules;
        IEnumerable<KeyValuePair<string, int>> materials = ShipRebuildRules.Materials(rules, Context.Data, step, target.Tier);
        foreach ((string item, int count) in materials)
        {
            int have = BagCount(item);
            lines.Add($"{Mark(have >= count)}{count} x {Context.Data.NameOf(item)} ({have})");
        }
        if (!Discoveries.CanRefitRaider(target, Character.Discoveries)) lines.Add("-Requires 100 grade 10 sea discoveries");
        if (!YardRebuilds(step)) lines.Add($"-Only at {RebuildPortsText(step)}");
        return lines;
    }

    /// <summary>The rebuild ports of a step for a message, nearest first by sailing time from the port the captain is
    /// in (RebuildVoyages). With the Almanac's bands
    /// (SHIP-15) a level can have 30 ports, so six are named and the rest counted.</summary>
    private string RebuildPortsText(RebuildStep step)
    {
        List<string> cities = RebuildPorts(step);
        string nearest = SeaDistances.PlaceOf(Gameplay, Scene).Length > 0 ? " (nearest first)" : "";
        return cities.Count <= RebuildPortsNamed
            ? string.Join(", ", cities) + nearest
            : $"{string.Join(", ", cities.Take(RebuildPortsNamed))} and {cities.Count - RebuildPortsNamed} more ports{nearest}";
    }

    private const int RebuildPortsNamed = 6;

    private List<string> RebuildPorts(RebuildStep step) => RebuildVoyages(step).Select(port => port.City).ToList();

    /// <summary>The ports of a rebuild step by the time this ship sails there, round the land as Auto Navigate goes; ports without a
    /// known way (Minutes 0) after those.</summary>
    private List<(string City, int Minutes)> RebuildVoyages(RebuildStep step)
    {
        string here = SeaDistances.PlaceOf(Gameplay, Scene);
        SeaDistances ways = SeaDistances.For(Context.Settings);
        List<(string City, int Minutes)> ports = step.Cities.Where(city => !city.Equals(here, StringComparison.OrdinalIgnoreCase))
            .Select(city => (city, Seconds: ways.Between(here, city) is { } way ? SailingSeconds(way) : double.MaxValue)).OrderBy(port => port.Seconds)
            .Select(port => (port.city, port.Seconds == double.MaxValue ? 0 : (int)Math.Ceiling(port.Seconds / 60))).ToList();
        return ports.Count == 0 ? step.Cities.Select(city => (city, 0)).ToList() : ports;
    }

    public void RebuildShip(int index)
    {
        if (!_rebuildOpen || index < 1 || index > _rebuildOffers.Count)
        {
            SystemMessage("Ask a shipwright to look at your ship first.");
            return;
        }
        OwnedShip owned = ActiveShip;
        ShipDefinition target = _rebuildOffers[index - 1];
        FleetRules rules = Yard.Rules;
        RebuildStep? step = Yard.FindRebuild(target);
        if (AtSea)
        {
            RebuildResult(false, "The ship can only be rebuilt in port.");
            return;
        }
        if (owned.Company.Length > 0)
        {
            RebuildResult(true, CompanyShipNoRebuild);
            return;
        }
        if (NotYet(target) is { } why)
        {
            RebuildResult(false, why + ".");
            return;
        }
        if (step == null || !YardRebuilds(step))
        {
            RebuildResult(true, "This ship cannot be rebuilt any further here.");
            return;
        }
        if (!MayCommand(target, out string refusal))
        {
            RebuildResult(false, refusal);
            return;
        }
        if (!Discoveries.CanRefitRaider(target, Character.Discoveries))
        {
            RebuildResult(false, "Record 100 grade 10 sea discoveries before rebuilding this raider.");
            return;
        }
        (int attribute, string attributeName) = RebuildAttribute(owned, target.Kind);
        if (attribute < step.AttributeLevel)
        {
            RebuildResult(false, $"Your ship's {attributeName} level must reach {step.AttributeLevel} for the rebuild into this type: {target.Label}.");
            return;
        }
        if (ShipRebuildRules.SecondaryLevel(step) is > 0 and int secondaryLevel
            && ShipRebuildRules.OtherAttributes(owned, target.Kind) is var (otherLevel, otherNames) && otherLevel < secondaryLevel)
        {
            RebuildResult(false, $"Your ship's {otherNames} levels must reach {secondaryLevel} for the rebuild into this type: {target.Label}.");
            return;
        }
        if (Money < step.Silver)
        {
            RebuildResult(false, $"Not enough money: the rebuild costs {step.Silver:N0} silver coins.");
            return;
        }
        List<string> materials = ShipRebuildRules.TimberAndMetal(rules, step).Select(pair => pair.Key).ToList();
        foreach (string material in materials)
        {
            if (BagCount(material) >= step.Count) continue;
            string label = Yard.FindSupply(material)?.Label ?? material;
            RebuildResult(false, $"You need {step.Count} x {label} for the rebuild.");
            return;
        }
        List<KeyValuePair<string, int>> extras = step.Items.Concat(RebuildParts(target.Tier)).ToList();
        foreach ((string item, int count) in extras)
        {
            if (BagCount(item) >= count) continue;
            RebuildResult(false, $"You need {count} x {Context.Data.NameOf(item)} for the rebuild.");
            return;
        }

        foreach (string material in materials) TakeItems(material, step.Count, "(rebuild material)");
        foreach ((string item, int count) in extras) TakeItems(item, count, "(rebuild material)");
        SetMoney(Money - step.Silver);
        owned.Model = target.Model;
        ShipParts.Clear(owned);
        Character.SailCloth = rules.SailClothOf(target);
        owned.SailCloth = rules.SailClothOf(target);
        Properties["S/SailTex"] = rules.SailClothOf(target);
        Character.CannonsLeft = Math.Max(0, Character.CannonsLeft);
        Character.CannonsRight = Math.Max(0, Character.CannonsRight);
        StowCannonsOverPorts();
        SetShipHull(FleetHullMax);
        SetShipSail(FleetSailMax);
        SendFleetShip();
        Save();
        Deed("rebuild");
        Log.Info(Tag, $"{Name} rebuilds {ShipName} into a {target.Label} for {step.Silver}");
        RebuildResult(true, $"The rebuild of {ShipName} is done. Her new type: {target.Label}.");
        SystemMessage($"New type of {ShipName}: {target.Label}; hull {FleetHullMax}, sail {FleetSailMax}, {target.Cannons} gun ports, load {FleetLoadMax}.");
        OfferPartsAfterRebuild(TalkingTo);
    }

    /// <summary>The ship attribute a rebuild into a ship of <paramref name="kind"/> asks for (ShipRebuildRules.Attribute).</summary>
    public static (int Level, string Name) RebuildAttribute(OwnedShip owned, int kind) => ShipRebuildRules.Attribute(owned, kind);

    public bool MayCommand(ShipDefinition type, out string refusal)
    {
        refusal = ShipRebuildRules.Refusal(type, SkillLevel, Character.WorkRoute, Context.Data);
        return refusal.Length == 0;
    }

    /// <summary>A yard rebuilds to a step's tier when the rules allow that tier everywhere or the step names this port
    /// (ShipRebuildRules.YardRebuilds).</summary>
    private bool YardRebuilds(RebuildStep step) => ShipRebuildRules.YardRebuilds(Yard.Rules, step, Gameplay.ShipyardOf(Scene)?.Place);

    /// <summary>The ship parts a rebuild to <paramref name="tier"/> consumes (ShipRebuildRules.Parts: the level's mast and helm).</summary>
    public IEnumerable<KeyValuePair<string, int>> RebuildParts(int tier) => ShipRebuildRules.Parts(Yard.Rules, Context.Data, tier);

    /// <summary>
    /// The dye window (OpenVCO addition; 0.70's dlgShipDecorate is the figurehead window and the beta's ShowShipDye reached no
    /// client): both pages, the hull's paints and the sails' patterns, each with its price, the dye it takes and how many
    /// the captain has in the bag and the ship's hold together; the client previews the pattern on the ship and marks what is
    /// missing in red. Sent as scripts: "DyeShipList dyeable hull sails", one "DyeShipRow page key value price item need have
    /// photo label" a pattern (page 0 hull, 1 sails; item "-" for none), then "ShowDyeShip". A click sends ShipDye / SailDye.
    /// </summary>
    public void OpenDye(int npcId)
    {
        EnsureFleet();
        _dyeScene = Scene;
        TalkingTo = npcId;
        SendDyeWindow(show: true);
    }

    private void SendDyeWindow(bool show)
    {
        OwnedShip owned = ActiveShip;
        Send(ChatPackets.Script(0, $"DyeShipList {(ActiveShipType.Dyeable ? 1 : 0)} {owned.Color} {Character.SailCloth}"), "(dye list)");
        foreach (DyeDefinition dye in Yard.Dyes.Where(d => !d.Sail).Concat(Yard.Dyes.Where(d => d.Sail)))
        {
            List<(string Item, int Count)> needs = DyeNeeds(dye);
            string Group((string Item, int Count) need)
                => $"{need.Item} {need.Count} {DyeMaterialCount(need.Item)} {Yard.FindSupply(need.Item)?.Photo ?? Context.Data.PhotoOf(need.Item)}";
            string first = needs.Count > 0 ? Group(needs[0]) : "- 0 0 0";
            string label = dye.Label.Length > 0 ? dye.Label : dye.Key;
            // "DyeShipRow page key value price item need have photo label [item need have photo]...": the first material
            // where the one-dye window read it, every further one after the label
            Send(ChatPackets.Script(0, $"DyeShipRow {(dye.Sail ? 1 : 0)} {SeaPackets.OneWord(dye.Key)} {dye.Value} {dye.Price} {first} {SeaPackets.OneWord(label)}"
                + string.Concat(needs.Skip(1).Select(need => " " + Group(need)))), "(dye row)");
        }
        if (show) Send(ChatPackets.Script(0, "ShowDyeShip"), "(dye window)");
        else Send(ChatPackets.Script(0, "DyeShipDone"), "(dye window refresh)");
    }

    /// <summary>The ship's own pages (hold, articles) and the bag's: dyes and paint count from all of them.</summary>
    private static readonly int[] DyeTabs = [ViewId.BagArticle, ViewId.BagItems, ViewId.ShipArticle, ViewId.Cargo];

    /// <summary>What a pattern takes from this captain: its paint and dyes, and for sails its cloth of the ship's level.</summary>
    private List<(string Item, int Count)> DyeNeeds(DyeDefinition dye)
    {
        var needs = dye.Dyes.Where(m => m.Item.Length > 0 && m.Count > 0).Select(m => (m.Item, m.Count)).ToList();
        if (dye.Cloth > 0) needs.Add((ClothOfLevel(Math.Clamp(ShipTier, 1, 10)), dye.Cloth));
        return needs;
    }

    /// <summary>0.70 Level N Cloth (IDName00003835 + N - 1), the cloth pirates drop (ClientSession.ReceiveSeaSpoils).</summary>
    public static string ClothOfLevel(int level) => "IDName" + (3834 + Math.Clamp(level, 1, 10)).ToString("00000000");

    private int DyeMaterialCount(string item) => DyeTabs.Sum(view =>
        OwnSlots(view)?.Values.Where(stack => stack.Name == item).Sum(stack => stack.Amount) ?? 0);

    /// <summary>Takes the dye from the bag first, then from the ship.</summary>
    private void TakeDyeMaterials(string item, int count)
    {
        foreach (int view in DyeTabs)
        {
            if (count <= 0) return;
            if (OwnSlots(view) is not { } slots) continue;
            foreach ((int slot, ItemStack stack) in slots.Where(pair => pair.Value.Name == item).OrderBy(pair => pair.Key).ToList())
            {
                if (count <= 0) return;
                int take = Math.Min(count, stack.Amount);
                TakeFrom(view, slot, take, "(dye used)");
                count -= take;
            }
        }
    }

    public void FleetDye(bool sail, string key)
    {
        EnsureFleet();
        DyeDefinition? dye = Yard.FindDye(sail, key.Replace('\u0003', ' ').Trim());
        if (dye == null)
        {
            SystemMessage(sail ? "The shipwright has no such sail cloth." : "The shipwright has no such paint.");
            return;
        }
        if (_dyeScene != Scene || AtSea)
        {
            SystemMessage("Only a shipwright can do that for you.");
            return;
        }
        OwnedShip owned = ActiveShip;
        if (!sail && !ActiveShipType.Dyeable)
        {
            SystemMessage("Current ship colour cannot be changed.");
            return;
        }
        if (sail && owned.Company.Length > 0)
        {
            SystemMessage("A company ship always carries the company's sails. You can paint her hull.");
            return;
        }
        if (sail ? Character.SailCloth == dye.Value : owned.Color == dye.Value)
        {
            SystemMessage(sail ? "Your ship already carries those sails." : "Your ship already has that colour.");
            return;
        }
        List<(string Item, int Count)> needs = DyeNeeds(dye);
        foreach ((string item, int count) in needs)
        {
            if (DyeMaterialCount(item) >= count) continue;
            string label = Yard.FindSupply(item)?.Label ?? Context.Data.NameOf(item);
            SystemMessage($"You need {count} x {label} for that, in your bag or your ship's hold.");
            return;
        }
        if (!PayShipyard(dye.Price)) return;
        foreach ((string item, int count) in needs) TakeDyeMaterials(item, count);

        if (sail)
        {
            Character.SailCloth = dye.Value;
            owned.SailCloth = dye.Value;
            Properties["S/SailTex"] = dye.Value;
        }
        else
        {
            owned.Color = dye.Value;
        }
        SendFleetShip();
        string what = dye.Label.Length > 0 ? dye.Label : dye.Key;
        SystemMessage(sail ? $"New sails were bent on: {what}." : $"The hull was painted: {what}.");
        SendDyeWindow(show: false);
        Save();
        Log.Info(Tag, $"{Name} dyes the {(sail ? "sails" : "hull")} of {ShipName}: {dye.Value}");
    }

    public bool SelectAmmunitionSide(bool left, int index)
    {
        EnsureShipState();
        List<AmmunitionDefinition> kinds = Sea.Data.Ammunition;
        if (index < 1 || index > kinds.Count || !HasAmmunition(kinds[index - 1].Name)) return false;
        if (left) Character.AmmunitionLeft = kinds[index - 1].Name;
        else Character.AmmunitionRight = kinds[index - 1].Name;
        SendAmmunitionChoice();
        Save();
        return true;
    }

    private void SwitchShip(int index)
    {
        List<OwnedShip> fleet = Character.Fleet!;
        EnsureShipState();
        OwnedShip old = fleet[Character.ActiveShip];
        // the old flagship stays in this port's dock (NpcMenuStr NpcTxt00000009: "You can leave your other ships here")
        (old.Port, old.Berth) = (DockHere, BerthHere);
        old.Name = Character.ShipName;
        old.Hull = Character.ShipHull;
        old.Sail = Character.ShipSail;
        old.SailCloth = Character.SailCloth;
        old.CannonsLeft = Math.Max(0, Character.CannonsLeft);
        old.CannonsRight = Math.Max(0, Character.CannonsRight);
        old.CannonName = Character.CannonName;
        old.CannonNameRight = Character.CannonNameRight;
        ClearShipCells();
        old.Gear = ShipGear.TakeOff(Character);

        Character.ActiveShip = index;
        OwnedShip now = fleet[index];
        ShipGear.PutOn(Character, now); // first: a figurehead raises what follows
        (_armourWearHundredths, _armourBattleWear) = (0, 0);
        Character.ShipName = now.Name;
        Character.ShipHull = now.Hull < 0 ? FleetHullMax : Math.Min(now.Hull, FleetHullMax);
        Character.ShipSail = now.Sail < 0 ? FleetSailMax : Math.Min(now.Sail, FleetSailMax);
        Character.SailCloth = now.SailCloth;
        Character.CannonsLeft = Math.Max(0, now.CannonsLeft);
        Character.CannonsRight = Math.Max(0, now.CannonsRight);
        if (now.CannonName.Length > 0) Character.CannonName = now.CannonName;
        Character.CannonNameRight = now.CannonNameRight;
        Properties["S/SailTex"] = Character.SailCloth;
        if (Character.Sailors + Character.SailorsWounded > FleetSailorsMax)
        {
            SystemMessage($"{Character.Sailors + Character.SailorsWounded - FleetSailorsMax} of your sailors left: the {ShipName} has room for {FleetSailorsMax}.");
            Character.SailorsWounded = Math.Min(Character.SailorsWounded, FleetSailorsMax);
            Character.Sailors = FleetSailorsMax - Character.SailorsWounded;
            SetProperty("NumSailor", Character.Sailors);
            SetProperty("NumSailorBad", Character.SailorsWounded);
        }
        StowCannonsOverPorts();
        RecastCannonCell(0); // her guns may be of another type
        RecastCannonCell(1);
        SetShipCannons(Character.CannonsLeft, Character.CannonsRight);
        SendShipArms();
        ShipFittingChanged();
        Save();
    }

    private void RebuildResult(bool close, string text)
    {
        Send(ChatPackets.Script(0, $"RebuildShipResult {(close ? 1 : 0)} {SeaPackets.OneWord(text)}"), "(rebuild result)");
        if (close) CloseRebuild();
    }

    private void ShowSupplies(int npcId)
    {
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, $"Timber and metal for a rebuild, captain. Dyes and paint are sold by the alchemists and item sellers of some ports. You carry {Money:N0} silver.") };
        List<SupplyDefinition> supplies = SoldSupplies;
        for (int i = 0; i < supplies.Count && FleetOption.FirstSupply + i <= FleetOption.LastSupply; i++)
        {
            int owned = BagCount(supplies[i].Item);
            entries.Add((DialogueEntry.Option, FleetOption.FirstSupply + i,
                $"{supplies[i].Label} ({supplies[i].Price:N0} silver{(owned > 0 ? $", you have {owned}" : "")})"));
        }
        entries.Add((DialogueEntry.Option, FleetOption.Menu, "Back"));
        Send(NpcMenuPacket(npcId, entries), "(shipyard supplies)");
    }

    /// <summary>What the shipyard's supplies menu sells (timber and metal; dyes and paint are the Alchemists' and Item Sellers').</summary>
    private List<SupplyDefinition> SoldSupplies => Yard.Supplies.Where(supply => supply.Sold).ToList();

    private void BuySupply(int index)
    {
        List<SupplyDefinition> supplies = SoldSupplies;
        if (index < 0 || index >= supplies.Count) return;
        SupplyDefinition supply = supplies[index];
        if (!HasRoomFor(supply.Item))
        {
            SystemMessage("Your bag is full.");
            return;
        }
        if (!PayShipyard(supply.Price)) return;
        ReceiveIntoBag(supply.Item, supply.Photo, 1, "(shipyard supply)");
        Save();
        PurchaseSound();
        Log.Info(Tag, $"{Name} buys {supply.Label} for {supply.Price}");
    }

    private List<DyeDefinition> OfferedDyes()
        => Yard.Dyes.Where(dye => !dye.Sail).Concat(Yard.Dyes.Where(dye => dye.Sail))
            .Take(FleetOption.Last - FleetOption.FirstDye + 1).ToList();

    private void ShowDyeChoices(int npcId)
    {
        OwnedShip owned = ActiveShip;
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, "Which colours shall she wear, captain?") };
        List<DyeDefinition> dyes = OfferedDyes();
        for (int i = 0; i < dyes.Count; i++)
        {
            DyeDefinition dye = dyes[i];
            bool current = dye.Sail ? Character.SailCloth == dye.Value : owned.Color == dye.Value;
            string need = dye.Item.Length > 0 ? $" + {dye.ItemCount} {Yard.FindSupply(dye.Item)?.Label ?? dye.Item}" : "";
            entries.Add((DialogueEntry.Option, FleetOption.FirstDye + i,
                $"{(dye.Sail ? "Sails" : "Hull")}: {dye.Label}{(current ? " (current)" : $" ({dye.Price:N0} silver{need})")}"));
        }
        entries.Add((DialogueEntry.Option, FleetOption.Menu, "Back"));
        Send(NpcMenuPacket(npcId, entries), "(dye choices)");
    }

    private void FleetSay(int npcId, string text)
        => Send(NpcMenuPacket(npcId,
        [
            (DialogueEntry.Text, 0, text),
            (DialogueEntry.Option, FleetOption.Menu, "Back"),
            (DialogueEntry.Option, ShipyardOption.Leave, "Goodbye"),
        ]), "(fleet dialogue)");

    // Older inventories can still have materials in Item when Article was full at login.
    private static readonly int[] PersonalTabs = [ViewId.BagArticle, ViewId.BagItems];

    private int BagCount(string item) => PersonalTabs.Sum(view =>
        OwnSlots(view)!.Values.Where(stack => stack.Name == item).Sum(stack => stack.Amount));

    private void TakeItems(string item, int count, string note)
    {
        foreach (int view in PersonalTabs)
        foreach ((int slot, ItemStack stack) in OwnSlots(view)!.Where(pair => pair.Value.Name == item).OrderBy(pair => pair.Key).ToList())
        {
            if (count <= 0) break;
            int taken = Math.Min(count, stack.Amount);
            TakeFrom(view, slot, taken, note);
            count -= taken;
        }
    }

    private ShipDefinition ShipTypeOf(OwnedShip owned)
        => CompanyShips.Line(owned.Company) is { } line ? CompanyShips.TypeOf(Yard, line, owned.Grade) : ShipTypeOf(owned.Model);

    private ShipDefinition ShipTypeOf(int model)
    {
        if (Yard.Find(model) is { } known) return known;
        ShipRules rules = Sea.Data.Rules;
        return new ShipDefinition
        {
            Model = model,
            Label = "Ship",
            Photo = 200100 + model % 100,
            Hull = rules.HullMax,
            Sailors = rules.SailorsMax,
            Cannons = 2 * rules.CannonsPerSide,
            Dyeable = false,
        };
    }

    private string OwnedName(OwnedShip owned) => owned.Name.Length > 0 ? owned.Name : $"{Name}'s ship";
}
