using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public static class ShipyardOption
{
    public const int First = 120;
    public const int Buy = 120;
    public const int Repair = 121;
    public const int HireSailors = 122;
    public const int DismissSailors = 123;
    public const int Rename = 124;
    public const int Sails = 125;
    public const int SailOff = 126;
    public const int Leave = 127;
    public const int HealSailors = 128;
    public const int Menu = 139;
    public const int FirstSail = 140;
    public const int Last = 179;
}

public sealed partial class ClientSession
{
    public const string RenameShipCommand = "RenameShip";
    private const int ShipNameLimit = 16;

    private readonly Dictionary<int, List<string>> _yard = [];

    public bool ShipyardOpen => _yard.Count > 0;

    public bool ShipServiceFree => ShipTier <= Sea.Data.Rules.FreeServiceTier;

    public int ShipDamage => Math.Max(0, ShipHullMax - ShipHull) + Math.Max(0, FleetSailMax - ShipSail);

    /// <summary>Hull and sails are mended for nothing on ships up to FreeRepairTier; crew, rams, hooks and armour still cost.</summary>
    public bool ShipRepairFree => ShipServiceFree || ShipTier <= Sea.Data.Rules.FreeRepairTier;

    public int ShipRepairCost => ShipServiceFree ? 0
        : (ShipRepairFree ? 0 : ShipDamage * Sea.Data.Rules.RepairPricePerPoint)
            + (ShipArmWear - ShipArmourWear) * Yard.Rules.RepairPricePerPoint + ShipArmourRepairCost;

    /// <summary>Hull, sail and the fitted ram / hook (their lost durability, ClientSession.SeaPvp.cs) the shipyard repairs.</summary>
    private bool ShipNeedsRepair => ShipDamage > 0 || ShipArmWear > 0;

    public int SailorCost => ShipServiceFree ? 0 : Sea.Data.Rules.SailorPrice;

    /// <summary>Provisions the ship needs aboard to leave port: MinProvisionMeals full-sail meals of the crew.</summary>
    public int ProvisionsToSail => Math.Max(0, Sea.Data.Rules.MinProvisionMeals) * SupplyCost;

    public bool ReadyToSail()
    {
        EnsureShipState();
        if (ShipHull > Sea.Data.Rules.SunkDurability)
        {
            int need = ProvisionsToSail;
            // server bots keep sailing their routes: the docker tops them up to BotProvisionDays of rations for the voyage
            if (IsBot)
            {
                int voyage = Math.Max(need, Math.Max(0, Sea.Data.Rules.BotProvisionDays) * SupplyCost * MealsPerDay);
                // ... in no more than half the hold: a full crew's two days (some 280 rations on a 300 hold) left no room for
                // goods, and a quest bot hunting 745's Wool (30 load each) had every one refused (BotProfessionChainTests)
                voyage = Math.Max(need, Math.Min(voyage, (int)(ShipLoadMax / 2 / Math.Max(0.01f, ItemCatalog.Weight(ProvisionItem)))));
                if (ProvisionsAboard < voyage) ReceiveIntoBag(ProvisionItem, Context.Data.PhotoOf(ProvisionItem), voyage - ProvisionsAboard, "(bot provisions)");
                return true;
            }
            if (ProvisionsAboard >= need) return true;
            SystemMessage($"Not enough provisions to set sail: your {Character.Sailors + Character.SailorsWounded} sailors need at least {need} provisions aboard, you have {ProvisionsAboard}. "
                + "A Docker sells provisions.", SystemMessageKind.Prompt);
            return false;
        }
        SystemMessage("Your ship is a wreck. You have to have it repaired at the shipyard before you can sail off.", SystemMessageKind.Prompt);
        return false;
    }

    public bool OpenShipyardMenu(int npcId)
    {
        EnsureShipState();
        TalkingTo = npcId;
        ShipRules rules = Sea.Data.Rules;
        var entries = new List<(DialogueEntry, int, string)>
        {
            (DialogueEntry.Text, 0, $"Welcome to the shipyard. The {ShipName}: hull {ShipHull}/{ShipHullMax}, sail {ShipSail}/{FleetSailMax}, "
                + $"{Character.Sailors}/{FleetSailorsMax} sailors ({Character.SailorsWounded} wounded), {Character.CannonsLeft + Character.CannonsRight} cannons."),
            // 0.70 gnnpc002.ini (Shipyard Boss): Trading and Maintenance, Ship Rebuild, Figurehead Upgrade, Name the ship; the
            // sailors are the Docker's and the Tavern Keeper's (gnnpc001 / gnnpc009, ClientSession.TownServices.cs), the dock the
            // Docker's. The trade window holds the ships for sale on its ship tab.
            (DialogueEntry.Option, ShipyardOption.Buy, "Buy cannons, ammunition and ships"),
            (DialogueEntry.Option, ShipyardOption.Repair, ShipRepairCost > 0 ? $"Repair hull and sail ({ShipRepairCost:N0} silver)" : "Repair hull and sail"),
            (DialogueEntry.Option, ShipyardOption.Rename, rules.RenamePrice > 0 ? $"Rename the ship ({rules.RenamePrice} gold)" : "Rename the ship"),
            (DialogueEntry.Option, FleetOption.Menu, "Rebuild and refit"),
            (DialogueEntry.Option, FleetOption.Sell, "Sell a ship"),
            (DialogueEntry.Option, ShipyardOption.SailOff, "Sail off"),
            (DialogueEntry.Option, ShipyardOption.Leave, "Goodbye"),
        };
        SendTalk(new TalkPage
        {
            Npc = npcId, Kind = "services", Back = 0, Speech = "Welcome to the shipyard. What does she need?", FactsTitle = "Your ship",
            Facts =
            [
                new("Name", ShipName), new("Hull", $"{ShipHull} / {ShipHullMax}"), new("Sail", $"{ShipSail} / {FleetSailMax}"),
                new("Sailors", $"{Character.Sailors} / {FleetSailorsMax}"), new("Wounded", $"{Character.SailorsWounded}"),
                new("Cannons", $"{Character.CannonsLeft + Character.CannonsRight}"),
            ],
            Answers =
            [
                new(ShipyardOption.Buy, Note: "shop"),
                new(ShipyardOption.Repair, Text: "Repair hull and sail", Note: ShipRepairCost > 0 ? $"{Silver(ShipRepairCost)} silver" : "", Why: ShipNeedsRepair ? "" : "nothing to repair"),
                new(ShipyardOption.Rename, Text: "Rename the ship", Note: rules.RenamePrice > 0 ? $"{Silver(rules.RenamePrice)} silver" : ""),
            ],
        }, entries, "(shipyard menu)");
        return true;
    }

    public bool ChooseShipyardOption(int npcId, int option)
    {
        if (option is < ShipyardOption.First or > ShipyardOption.Last) return false;
        EnsureShipState();
        switch (option)
        {
            case ShipyardOption.Buy:
                OpenShipyard();
                if (TalkPages) break;
                ShipyardSay(npcId, "Cannons are on the first shelf, ammunition on the second. Click an item to buy it.");
                break;
            case ShipyardOption.Repair:
                AskShipRepair();
                break;
            case ShipyardOption.Rename:
                AskRenameShip();
                break;
            case ShipyardOption.Sails:
                // the old "Change the sails" (silver, no dye) is gone: sails are dyed in the dye window (ClientSession.OpenDye)
                OpenDye(npcId);
                break;
            case ShipyardOption.SailOff:
                CloseShipyard();
                SailOff();
                break;
            case ShipyardOption.Leave:
                CloseShipyard();
                if (TalkPages) { CloseMenu(); break; }
                Send(NpcMenuPacket(npcId, [(DialogueEntry.Text, 0, $"Fair winds, {Name}.")]), "(shipyard goodbye)");
                break;
            case ShipyardOption.Menu:
                OpenShipyardMenu(npcId);
                break;
            default:
                return false;
        }
        return true;
    }

    public void OpenShipyard()
    {
        CloseShop();
        CloseShipyard();
        SeaData data = Sea.Data;

        var cannons = new List<string>();
        _yard[SeaPackets.YardEquipmentView] = cannons;
        Send(ViewPackets.Create(SeaPackets.YardEquipmentView, ViewId.ShopSlots), "(shipyard equipment)");
        // the grade-1 Cannon everywhere, higher grades where the period sources sell them (CannonDefinition.Ports, SHOP-02)
        string? place = Gameplay.ShipyardOf(Scene)?.Place;
        foreach (CannonDefinition cannon in data.Cannons.Where(entry => entry.SoldAt(place)).Take(ViewId.ShopSlots))
        {
            cannons.Add(cannon.Name);
            var item = new PropertyBag
            {
                ["Name"] = cannon.Name,
                ["Index"] = cannons.Count,
                ["Amount"] = 1,
                ["Photo"] = cannon.Photo,
                ["Kind"] = 0,
                ["ItemType"] = SeaPackets.ItemTypeShipEquipment,
                ["ShipArmType"] = SeaPackets.CannonArmType,
                ["AT"] = cannon.Attack,
                ["Level"] = cannon.Grade,
                ["ShotTime"] = (int)(cannon.ReloadSeconds * 1000),
                ["FireAngle"] = cannon.FireAngle,
                ["Flight"] = Sea.CannonReach(cannon),
            };
            ItemCatalog.Extend(item, cannon.Name);
            // SHOP-02: a grade-N gun needs a level-N ship and Cannon Fight N (the purchase check below); the client's shop cell
            // turns red and its tooltip names the need from NeedShipLevel (ItemUsability: ship level and US_CANNON for cannons).
            // itemprops.json carries it for every shop gun already; it is set from the grade so cell and check cannot differ.
            item["NeedShipLevel"] = cannon.Grade;
            item["Cost"] = cannon.Price;
            item["ShowPrice"] = cannon.Price;
            Send(ViewPackets.AddItem(SeaPackets.YardEquipmentView, cannons.Count, SeaPackets.Known(item)), "(shipyard cannon)");
        }
        foreach (string arm in ShipArmsSoldHere().Concat(ShipArmourSoldHere()).Take(Math.Max(0, ViewId.ShopSlots - cannons.Count)))
        {
            cannons.Add(arm);
            var item = new PropertyBag
            {
                ["Name"] = arm,
                ["Index"] = cannons.Count,
                ["Amount"] = 1,
                ["Photo"] = Context.Data.PhotoOf(arm),
                ["Kind"] = 0,
                ["ItemType"] = SeaPackets.ItemTypeShipEquipment,
                ["Cost"] = Context.Data.PriceOf(arm),
            };
            ItemCatalog.Extend(item, arm);
            // The tooltip's "Unit Price" line reads ShowPrice (cannons carry it; rams and hooks showed none in audit 3).
            item["ShowPrice"] = Context.Data.PriceOf(arm);
            Send(ViewPackets.AddItem(SeaPackets.YardEquipmentView, cannons.Count, SeaPackets.Known(item)), "(shipyard ram or hook)");
        }

        var shells = new List<string>();
        _yard[SeaPackets.YardAmmunitionView] = shells;
        Send(ViewPackets.Create(SeaPackets.YardAmmunitionView, ViewId.ShopSlots), "(shipyard ammunition)");
        // Only balls the client can name. The original's balls are the seven IDName00000333-339 (shelleffect.ini shell types 1-4,
        // 5-7 fire/smoke/tracer for throwers, 8 the hook); Shrapnel (IDName00013259, a later namelist run "Cannon / Mortar /
        // Shrapnel / High-explosive projectile") has no ball of its own, so it is not sold (stacks already owned still fire).
        foreach (AmmunitionDefinition ammunition in data.Ammunition.Where(entry => entry.Sold && Context.Data.Strings.ContainsKey(entry.Name)).Take(ViewId.ShopSlots))
        {
            shells.Add(ammunition.Name);
            int lot = Math.Max(1, ammunition.Lot);
            var item = new PropertyBag
            {
                ["Name"] = ammunition.Name,
                ["Index"] = shells.Count,
                ["Amount"] = lot,
                ["Photo"] = ammunition.Photo,
                ["Kind"] = 0,
                ["ItemType"] = SeaPackets.ItemTypeAmmunition,
            };
            ItemCatalog.Extend(item, ammunition.Name);
            item["Cost"] = ammunition.Price * lot;
            item["ShowPrice"] = ammunition.Price * lot;
            Send(ViewPackets.AddItem(SeaPackets.YardAmmunitionView, shells.Count, SeaPackets.Known(item)), "(shipyard ammunition)");
        }

        // The beta's shipyard window (DlgBuyShipGoods) binds its four tabs to views 18 (equipment, gridItems_Equip), 17 (item,
        // gridItems_Tools), 20 (ammunition) and 22 (gridItems_Ship) [RE]; a tab whose view is missing or empty cannot be
        // selected. 17 carries the mines and fishing nets (ShipPartsSoldHere), 22 the ships.
        var parts = new List<string>();
        _yard[YardPartsView] = parts;
        Send(ViewPackets.Create(YardPartsView, ViewId.ShopSlots), "(shipyard ship parts)");
        foreach (string part in ShipPartsSoldHere().Take(ViewId.ShopSlots))
        {
            parts.Add(part);
            int price = Context.Data.PriceOf(part);
            var item = new PropertyBag
            {
                ["Name"] = part,
                ["Index"] = parts.Count,
                ["Amount"] = 1,
                ["Photo"] = Context.Data.PhotoOf(part),
                ["Kind"] = 0,
                ["ItemType"] = SeaPackets.ItemTypeMaterial,
            };
            ItemCatalog.Extend(item, part);
            item["Cost"] = price;
            item["ShowPrice"] = price;
            Send(ViewPackets.AddItem(YardPartsView, parts.Count, SeaPackets.Known(item)), "(shipyard ship part)");
        }
        ShowShipMarket();
    }

    /// <summary>The shipyard window's item tab (gridItems_Tools): view 17, as the shop window's item shelf.</summary>
    public const int YardPartsView = ViewId.ShopItem;

    /// <summary>
    /// The item tab: sea mines of the yard's two top tiers first (Data/SeaWeapons.cs: five series; research sec2 sells level 1
    /// in Athens / Alexandria and the higher levels further out) [server], then the fishing nets (the shipyard boss sells them:
    /// 17173 FAQ "Fishing Net from Shipyard Boss" [high], the Athens Shipyard Boss's Inferior Fishing Net [medium]; the Fishing
    /// Net where the yard reaches tier 4, the High-level one from tier 8: mmorpg.com 2007 "L2 Venice/Genoa/Barcelona/Lisbon,
    /// L3 higher towns" [low], the tier step [estimate]). The masts and helms (generated GoodsType "Ship Part") are no longer
    /// sold here (rc10 player feedback "the mast and sail thing still in the shop although its not needed"): in 0.70 they are
    /// Ship Building products of makingitem.ini, no 0.70 shipyard list sells them, and rebuilds
    /// take silver, timber and metal only (FleetRules.RebuildShipParts 0, Soldier96 2026-12-18 SHIP-11). Captains have them
    /// fitted for a small bonus (Data/ShipParts.cs), so shipbuilders have buyers.
    /// </summary>
    private IEnumerable<string> ShipPartsSoldHere() => YardItemShelf(Context.Data, Gameplay.ShipyardOf(Scene)?.MaxTier ?? 10);

    /// <summary>The shipyard item tab of a yard that rebuilds up to <paramref name="yardTier"/> (see ShipPartsSoldHere).</summary>
    public static IEnumerable<string> YardItemShelf(GameData data, int yardTier)
    {
        int maxTier = Math.Max(1, yardTier);
        IEnumerable<string> mines = SeaWeapons.Mines.Values.Where(mine => mine.Level <= maxTier && mine.Level >= maxTier - 1 && data.Items.Goods.ContainsKey(mine.Key))
            .OrderBy(mine => mine.Level).ThenBy(mine => mine.Key, StringComparer.Ordinal).Select(mine => mine.Key);
        int[] netTier = [1, 4, 8];
        IEnumerable<string> nets = FishingNets.Where((net, i) => maxTier >= netTier[i] && data.Items.Goods.ContainsKey(net));
        return mines.Concat(nets);
    }

    public void CloseShipyard()
    {
        foreach (int view in _yard.Keys) Send(ViewPackets.Delete(view), "(close shipyard shelf)");
        _yard.Clear();
    }

    public bool AskShipyard(int view, int index)
    {
        if (!_yard.TryGetValue(view, out List<string>? shelf)) return false;
        if (index < 1 || index > shelf.Count) return true;
        EnsureShipState();
        string name = shelf[index - 1];
        int price = 0;
        int most = 0;
        if (view == SeaPackets.YardAmmunitionView && Sea.Data.FindAmmunition(name) is { } ammunition)
        {
            price = ammunition.Price * Math.Max(1, ammunition.Lot);
            most = SuppliesAtOnce / Math.Max(1, ammunition.Lot);
        }
        else if (view == SeaPackets.YardEquipmentView && Sea.Data.FindCannon(name) is { } cannon
            && cannon.Grade <= Math.Max(1, UniqueSkillLevel("US_CANNON")) && cannon.Grade <= Math.Max(1, ShipTier))
        {
            price = cannon.Price;
            most = CannonRoomFor(cannon);
        }
        else if (view == SeaPackets.YardEquipmentView && (IsShipArm(name) || IsShipFitting(name)))
        {
            price = Context.Data.PriceOf(name);
            most = 1;
        }
        else if (view == YardPartsView)
        {
            // a mine this ship cannot lay: no question how many, the purchase itself gives the reason
            if (SeaWeapons.Mine(name) is { } mine && MineRefusal(mine) != null) return ShipyardBuy(view, index, 1);
            price = Context.Data.PriceOf(name);
            most = 99;
        }
        if (price > 0) most = Math.Min(most, Money / price);
        if (price <= 0 || most < 1) return ShipyardBuy(view, index, 1);
        Send(UiPackets.Custom($"BuyInfo {view} {index} {price} {most}"), "(buy offer)");
        return true;
    }

    /// <summary>The shipyard shelf a ship article is sold on (ShipyardBuy), or null for an article of the bag.</summary>
    private int? YardViewFor(string name)
    {
        if (Sea.Data.FindAmmunition(name) != null) return SeaPackets.YardAmmunitionView;
        if (IsShipArm(name) || IsShipFitting(name) || Sea.Data.FindCannon(name) != null) return SeaPackets.YardEquipmentView;
        if (SeaWeapons.Mine(name) != null || FishingNet(name)) return YardPartsView;
        return null;
    }

    /// <summary>Buys a ship article from an NPC's shop shelf by the shipyard's rules (onto the ship; ammunition by the lot).</summary>
    private bool BuyAsAtShipyard(int view, string name, int count)
    {
        if (view == SeaPackets.YardAmmunitionView && Sea.Data.FindAmmunition(name) is { } ammunition)
            count = (count + Math.Max(1, ammunition.Lot) - 1) / Math.Max(1, ammunition.Lot);
        bool had = _yard.TryGetValue(view, out List<string>? saved);
        _yard[view] = [name];
        try
        {
            return ShipyardBuy(view, 1, count);
        }
        finally
        {
            if (had) _yard[view] = saved!;
            else _yard.Remove(view);
        }
    }

    public bool ShipyardBuy(int view, int index, int quantity)
    {
        if (!_yard.TryGetValue(view, out List<string>? shelf)) return false;
        if (index < 1 || index > shelf.Count) return true;
        EnsureShipState();
        string name = shelf[index - 1];
        if (view == SeaPackets.YardAmmunitionView && Sea.Data.FindAmmunition(name) is { } ammunition)
        {
            int lot = Math.Max(1, ammunition.Lot);
            quantity = Math.Clamp(quantity, 1, SuppliesAtOnce / lot);
            long cost = (long)ammunition.Price * lot * quantity;
            if (!PayShipyard(cost)) return true;
            AddAmmunition(name, lot * quantity);
            SystemMessage($"{lot * quantity} rounds were loaded into the magazine ({Character.Ammunition![name]} aboard).");
            Save();
            PurchaseSound();
            Log.Info(Tag, $"{Name} buys {lot * quantity} x {name} for {cost}");
            return true;
        }

        quantity = Math.Clamp(quantity, 1, 99);
        if (view == SeaPackets.YardEquipmentView && IsShipArm(name))
        {
            BuyShipArm(name);
            return true;
        }

        if (view == SeaPackets.YardEquipmentView && IsShipFitting(name))
        {
            BuyShipFitting(name);
            return true;
        }

        if (view == YardPartsView)
        {
            // Soldier96 2026-12-18 SHIP-09: what the shipyard sells goes to the ship, never into the character's bag. Mines
            // load into the mine cell (ClientSession.ShipMine), a net is fitted, the rest waits on the ship's pages.
            if (SeaWeapons.Mine(name) is { } wanted && MineRefusal(wanted) is { } unfit)
            {
                // a battle ship took 99 Time Mines it could never lay (Soldier96 2026-12-26)
                SystemMessage(unfit, SystemMessageKind.Prompt);
                return true;
            }
            bool net = FishingNet(name);
            if (net) quantity = 1;
            int cost = Context.Data.PriceOf(name) * quantity;
            bool intoMineCell = SeaWeapons.Mine(name) != null && (Character.ShipMine == null || Character.ShipMine.Name == name);
            if (intoMineCell)
            {
                if (!PayShipyard(cost)) return true;
                if (Character.ShipMine is { } loaded) loaded.Amount += quantity;
                else Character.ShipMine = new Persistence.ItemStack { Name = name, Photo = Context.Data.PhotoOf(name), Amount = quantity };
                ShowShipMine();
                SystemMessage($"{quantity} x {Context.Data.NameOf(name)} loaded into your ship's mine cell ({Character.ShipMine!.Amount} aboard).");
            }
            else
            {
                int page = ShipPageFor(name);
                if (HoldRefusal(name, quantity, always: true) is { } full)
                {
                    SystemMessage(full, SystemMessageKind.Prompt);
                    return true;
                }
                if (!OwnSlots(page)!.Values.Any(stack => stack.Name == name && !Unstackable(name)) && FreeSlot(OwnSlots(page)!, Capacity(page)) == 0)
                {
                    SystemMessage($"The ship's {(page == ViewId.ShipEquip ? "Equip" : "Article")} page is full.", SystemMessageKind.Prompt);
                    return true;
                }
                if (!PayShipyard(cost)) return true;
                var stack = new Persistence.ItemStack { Name = name, Photo = Context.Data.PhotoOf(name), Amount = quantity };
                StowOnShip(stack, "(bought for the ship)");
                int slot = ShipEquipSlotOf(stack);
                if (net && slot != 0 && !AtSea) FitShipNet(page, slot, stack);
                else SystemMessage($"{quantity} x {Context.Data.NameOf(name)} {(quantity == 1 ? "is" : "are")} on your ship's {(page == ViewId.ShipEquip ? "Equip" : "Article")} page.");
            }
            RefreshLoad();
            Save();
            PurchaseSound();
            Log.Info(Tag, $"{Name} buys {quantity} x {name} for {cost}");
            return true;
        }

        if (view == SeaPackets.YardEquipmentView && Sea.Data.FindCannon(name) is { } cannon)
        {
            if (cannon.Grade > Math.Max(1, UniqueSkillLevel("US_CANNON")))
            {
                SystemMessage($"That cannon needs Cannon Fight Level {cannon.Grade}.");
                return true;
            }
            if (cannon.Grade > Math.Max(1, ShipTier))
            {
                SystemMessage($"That cannon can only be installed on a ship of level {cannon.Grade}.");
                return true;
            }
            // guns of another type come off into the bag or the hold (they used to vanish)
            if (!ClearOtherCannonTypes(cannon)) return true;
            int most = FleetCannonsPerSide;
            int mounted = 0;
            for (int i = 0; i < quantity; i++)
            {
                bool left = Character.CannonsLeft <= Character.CannonsRight;
                if ((left ? Character.CannonsLeft : Character.CannonsRight) >= most)
                {
                    SystemMessage("Every gun port of your ship already holds a cannon.");
                    break;
                }
                if (!PayShipyard(cannon.Price)) break;
                if (left) Character.CannonsLeft++;
                else Character.CannonsRight++;
                mounted++;
            }
            if (mounted == 0) return true;
            SetCannonTypes(cannon.Name, cannon.Name);
            SetShipCannons(Character.CannonsLeft, Character.CannonsRight);
            SendShipDetails();
            SystemMessage($"{mounted} cannon(s) mounted: {Character.CannonsLeft} to port, {Character.CannonsRight} to starboard.");
            Save();
            PurchaseSound();
            Log.Info(Tag, $"{Name} mounts {mounted} x {name}");
        }
        return true;
    }

    public void AskShipRepair()
    {
        EnsureShipState();
        int cost = ShipRepairCost;
        if (!ShipNeedsRepair)
        {
            SystemMessage("Your ship does not need any repairs.");
            return;
        }
        Send(SeaPackets.RepairShipInfo($"RepairFee:{cost}"), "(repair offer)");
    }

    public void RepairShipHull()
    {
        EnsureShipState();
        int cost = ShipRepairCost;
        if (!ShipNeedsRepair)
        {
            SystemMessage("Your ship does not need any repairs.");
            return;
        }
        if (AtSea)
        {
            SystemMessage("The ship can only be repaired at a shipyard.");
            return;
        }
        if (cost > Money && ShipHull <= Sea.Data.Rules.SunkDurability)
        {
            EmergencyRepair();
            return;
        }
        if (!PayShipyard(cost)) return;
        SetShipHull(ShipHullMax);
        SetShipSail(FleetSailMax);
        RepairShipArms();
        SystemMessage(cost > 0 ? $"Your ship has been repaired for {cost:N0} silver coins." : "Your ship has been repaired free of charge.");
        Save();
        Log.Info(Tag, $"{Name} repairs the ship for {cost}");
    }

    /// <summary>Patches a wreck for whatever silver the captain has (at least enough hull to sail home).</summary>
    private void EmergencyRepair()
    {
        ShipRules rules = Sea.Data.Rules;
        if (ShipRepairFree)
        {
            // only the worn ram, hook or armour is beyond his purse: hull and sails cost nothing
            SetShipHull(ShipHullMax);
            SetShipSail(FleetSailMax);
            SystemMessage("Your ship has been repaired free of charge.");
            Save();
            return;
        }
        int target = Math.Max(rules.SunkDurability + 1, ShipHullMax * Math.Clamp(rules.EmergencyRepairPercent, 1, 100) / 100);
        int paid = Math.Min(Money, Math.Max(0, target - ShipHull) * rules.RepairPricePerPoint);
        if (paid > 0) SetMoney(Money - paid);
        SetShipHull(Math.Max(ShipHull, target));
        if (ShipSail < FleetSailMax / 4) SetShipSail(FleetSailMax / 4);
        SystemMessage($"You cannot pay a full repair, so the shipyard patched the hull for {paid:N0} silver coins. Have her properly repaired when you can.");
        Save();
        Log.Info(Tag, $"{Name} gets an emergency repair for {paid}");
    }

    public void AskHireSailors()
    {
        if (Character.Sailors + Character.SailorsWounded >= FleetSailorsMax)
        {
            SystemMessage("Your ship cannot carry more sailors.");
            return;
        }
        Send(SeaPackets.SailorPrice(SailorCost), "(sailor price)");
    }

    public void AskDismissSailors()
    {
        if (Character.Sailors <= 0)
        {
            SystemMessage("You have no sailors to dismiss.");
            return;
        }
        Send(SeaPackets.ShowFireSailor(Character.Sailors), "(dismiss sailors)");
    }

    public void HireShipSailors(int count)
    {
        count = Math.Min(count, FleetSailorsMax - Character.Sailors - Character.SailorsWounded);
        if (count <= 0)
        {
            SystemMessage("Your ship cannot carry more sailors.");
            return;
        }
        if (!PayShipyard(count * SailorCost)) return;
        Character.Sailors += count;
        ShipSailorsChanged($"hires {count} sailor(s)");
    }

    /// <summary>Treats the wounded sailors at a Docker or a Tavern Keeper (ClientSession.TownServices.cs) for the price each.</summary>
    public void HealShipSailors(int pricePerSailor)
    {
        int wounded = Character.SailorsWounded;
        if (wounded <= 0)
        {
            SystemMessage("None of your sailors is wounded.");
            return;
        }
        if (!PayShipyard(wounded * pricePerSailor)) return;
        SetSailors(Character.Sailors + wounded, 0);
        SystemMessage($"{wounded} wounded sailor(s) are fit for duty again.");
        Save();
        Log.Info(Tag, $"{Name} has {wounded} sailor(s) healed");
    }

    public void DismissShipSailors(int count)
    {
        count = Math.Min(count, Character.Sailors);
        if (count <= 0) return;
        Character.Sailors -= count;
        ShipSailorsChanged($"dismisses {count} sailor(s)");
    }

    public void AskRenameShip()
        => Send(SeaPackets.ShowRenameShip(RenameShipCommand, "Pleasenametheship:"), "(rename ship)");

    public bool RenameShip(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Length > ShipNameLimit || !name.All(letter => Commands.TypedText.InName(letter, spaces: true)))
        {
            SystemMessage($"A ship name must be 1 to {ShipNameLimit} letters long.");
            return true;
        }
        if (name == ShipName) return true;
        if (!PayShipyard(Sea.Data.Rules.RenamePrice)) return true;
        Character.ShipName = name;
        SendShipDetails();
        if (AtSea && PropertyTable.Has("S/Name")) SetProperty("S/Name", name, visibleToOthers: true);
        SystemMessage($"Your ship is now called {name}.");
        Save();
        Log.Info(Tag, $"{Name} renames the ship to {name}");
        return true;
    }

    private void ShipyardSay(int npcId, string text)
        => Send(NpcMenuPacket(npcId,
        [
            (DialogueEntry.Text, 0, text),
            (DialogueEntry.Option, ShipyardOption.Menu, "Back"),
            (DialogueEntry.Option, ShipyardOption.Leave, "Goodbye"),
        ]), "(shipyard dialogue)");

    private bool PayShipyard(long cost)
    {
        if (cost <= 0) return true;
        if (Money < cost)
        {
            SystemMessage($"Not enough money: that costs {cost} gold.");
            return false;
        }
        SetMoney(Money - cost);
        return true;
    }

    private void ShipSailorsChanged(string what)
    {
        SetSailors(Character.Sailors, Character.SailorsWounded);
        SystemMessage($"You now have {Character.Sailors} sailors.");
        Save();
        Log.Info(Tag, $"{Name} {what}");
    }
}
