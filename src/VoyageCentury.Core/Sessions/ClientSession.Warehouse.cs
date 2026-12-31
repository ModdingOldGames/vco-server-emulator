using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// A larger warehouse for silver: load in lots, as in 0.70, and rows of slots (WarehouseSpace), which are ours. A row and the
/// larger lots of load are paid only after a question that names the price.
/// </summary>
public sealed partial class ClientSession
{
    private const int WarehouseRowOption = 640, WarehouseRowConfirm = 641, WarehouseLoadConfirm = 642, FirstLoadLotOption = 643, LoadLotOptions = 7;

    /// <summary>What was asked last: the row or the loads, and the price that was named. A yes to anything else buys nothing.</summary>
    private (bool Row, int Lot, long Price) _warehouseAsked;

    private List<(DialogueEntry, int, string)> WarehouseOffers()
    {
        _warehouseAsked = default;
        EconomyRules rules = Rule.Economy;
        var lines = new List<(DialogueEntry, int, string)>();
        if (WarehouseSpace.NextPrice(Character, rules) is > 0 and int price)
            lines.Add((DialogueEntry.Option, WarehouseRowOption, $"Add a row: {WarehouseSlots + rules.WarehouseRowSlots} slots in all ({Silver(price)} silver)"));
        for (int i = 0; i < Math.Min(LoadLotOptions, rules.WarehouseLoadLots.Length); i++)
            lines.Add((DialogueEntry.Option, i == 0 ? (int)DialogueAction.WarehouseExpand : FirstLoadLotOption + i - 1,
                $"Buy {rules.WarehouseLoadLots[i]} more loads ({Silver(LoadPrice(rules.WarehouseLoadLots[i]))} silver)"));
        return lines;
    }

    private long LoadPrice(int lot) => (long)Rule.Economy.WarehouseLoadPrice * lot;

    private bool HandleWarehouseOption(int target, int option)
    {
        if (option != (int)DialogueAction.WarehouseExpand && option is < WarehouseRowOption or >= FirstLoadLotOption + LoadLotOptions) return false;
        if (!_warehouseOpen || _sharedStore)
        {
            OpenWarehouse(target); // the offers belong to the character's own box
            return true;
        }
        EconomyRules rules = Rule.Economy;
        var asked = _warehouseAsked;
        _warehouseAsked = default;
        switch (option)
        {
            case (int)DialogueAction.WarehouseExpand:
                ExpandWarehouse(rules.WarehouseLoadLots.ElementAtOrDefault(0));
                break;
            case WarehouseRowOption:
                if (AskWarehouseRow(target)) return true;
                break;
            case WarehouseRowConfirm when asked.Row && asked.Price == WarehouseSpace.NextPrice(Character, rules):
                BuyWarehouseRow((int)asked.Price);
                break;
            case WarehouseLoadConfirm when asked.Lot > 0 && asked.Price == LoadPrice(asked.Lot):
                ExpandWarehouse(asked.Lot);
                break;
            case >= FirstLoadLotOption:
                if (AskWarehouseLoad(target, rules.WarehouseLoadLots.ElementAtOrDefault(option - FirstLoadLotOption + 1))) return true;
                break;
        }
        OpenWarehouse(target);
        return true;
    }

    /// <summary>Asks before the row is paid; false when there is none or the silver is short (said to the player).</summary>
    private bool AskWarehouseRow(int npc)
    {
        EconomyRules rules = Rule.Economy;
        int price = WarehouseSpace.NextPrice(Character, rules);
        if (price <= 0 || !CanPay(price)) return false;
        _warehouseAsked = (true, 0, price);
        Send(NpcMenuPacket(npc,
        [
            (DialogueEntry.Text, 0, $"One more row makes {WarehouseSlots + rules.WarehouseRowSlots} slots out of your {WarehouseSlots}, for good and in every town. It costs {Silver(price)} silver."),
            (DialogueEntry.Text, 0, $"No load comes with the row: your warehouse still holds {WarehouseLoadMax:F0} loads. More load costs {rules.WarehouseLoadPrice:N0} silver a load."),
            (DialogueEntry.Option, (int)DialogueAction.Warehouse, "No, leave my warehouse as it is"),
            (DialogueEntry.Option, WarehouseRowConfirm, $"Yes, add the row ({Silver(price)} silver)"),
        ]), "(warehouse: the next row)");
        return true;
    }

    private bool AskWarehouseLoad(int npc, int lot)
    {
        if (lot <= 0 || !CanPay(LoadPrice(lot))) return false;
        _warehouseAsked = (false, lot, LoadPrice(lot));
        Send(NpcMenuPacket(npc,
        [
            (DialogueEntry.Text, 0, $"Your warehouse then holds {WarehouseLoadMax + lot:F0} loads instead of {WarehouseLoadMax:F0}, for good and in every town. It costs {Silver(LoadPrice(lot))} silver."),
            (DialogueEntry.Option, (int)DialogueAction.Warehouse, "No, leave my warehouse as it is"),
            (DialogueEntry.Option, WarehouseLoadConfirm, $"Yes, buy {lot} loads ({Silver(LoadPrice(lot))} silver)"),
        ]), "(warehouse: more load)");
        return true;
    }

    private bool CanPay(long price)
    {
        if (Money >= price) return true;
        SystemMessage($"That costs {Silver(price)} silver. You carry {Silver(Money)}.", SystemMessageKind.Prompt);
        return false;
    }

    private void BuyWarehouseRow(int price)
    {
        if (!CanPay(price)) return;
        SetMoney(Money - price);
        WarehouseSpace.AddRow(Character);
        CloseWarehouse(); // the caller opens it again, with the new row
        Save();
        SystemMessage($"Your warehouse has {WarehouseSlots} slots now.", SystemMessageKind.Upgrade);
        CelebrateSlots();
        Log.Info(Tag, $"{Name} adds a row to the warehouse for {price} silver: {WarehouseSlots} slots");
    }

    private void ExpandWarehouse(int lot)
    {
        if (lot <= 0 || !CanPay(LoadPrice(lot))) return;
        SetMoney((int)(Money - LoadPrice(lot)));
        Character.WarehouseLoad += lot;
        SendWarehouseLoad();
        Save();
        SystemMessage($"Your warehouse now holds {WarehouseLoadMax:F0} loads.");
        Log.Info(Tag, $"{Name} enlarges the warehouse to {WarehouseLoadMax:F0} loads");
    }
}
