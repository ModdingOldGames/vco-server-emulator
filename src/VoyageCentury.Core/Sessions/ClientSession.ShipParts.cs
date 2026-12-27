using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Sessions;

/// <summary>Masts and helms fitted by the shipwright (Data/ShipParts.cs), on the page "Rebuild and refit".</summary>
public sealed partial class ClientSession
{
    /// <summary>"mast level,percent,helm level,percent" of a ship for the client's ship windows; levels 0 = none fitted.</summary>
    private string ShipPartsText(OwnedShip ship) => $"{ship.Mast},{Yard.Rules.MastSailPercent},{ship.Helm},{Yard.Rules.HelmTurnPercent}";

    private static string PartGain(FleetRules rules, string part)
        => part == ShipParts.Mast ? $"+{rules.MastSailPercent} % sail health" : $"+{rules.HelmTurnPercent} % rate of turn";

    /// <summary>Why the flagship cannot take this part now ("" = she can). The parts are looked for where a rebuild takes its
    /// materials from: the bag.</summary>
    public string PartRefusal(string part)
    {
        if (AtSea) return "only in port";
        if (ShipParts.LevelFor(ShipTier) == 0) return "she must be of level 1 first";
        if (ShipParts.Fitted(ActiveShip, part) > 0) return "already fitted";
        if (ShipParts.KeyFor(Context.Data, part, ShipTier) is not { } item || BagCount(item) == 0) return "none in your bag";
        return "";
    }

    /// <summary>The two lines of the shipwright's page: plain words for every client, an answer greyed with its reason for ours.</summary>
    private void OfferParts(List<(DialogueEntry, int, string)> entries, List<TalkAnswer> answers)
    {
        foreach ((string part, int option) in new[] { (ShipParts.Mast, FleetOption.FitMast), (ShipParts.Helm, FleetOption.FitHelm) })
        {
            int level = Math.Max(1, ShipParts.LevelFor(ShipTier));
            string gain = PartGain(Yard.Rules, part), why = PartRefusal(part);
            string name = part == ShipParts.Mast ? $"Fit a Level {level} Mast" : $"Fit a Level {level} Helm";
            entries.Add((DialogueEntry.Option, option, why.Length == 0 ? $"{name} ({gain})" : $"{name}: {why}"));
            answers.Add(new(option, Text: name, Note: gain, Why: why));
        }
    }

    /// <summary>Fits the mast or helm of the flagship's level: free, used up, kept until her next rebuild.</summary>
    public bool FitShipPart(int npcId, string part)
    {
        EnsureShipState();
        if (TalkingTo != npcId || !Context.Data.Npcs.TryGetValue(npcId, out NpcDefinition? npc) || npc.Shop?.ContainsKey(ViewId.Shipyard) != true) return false;
        int level = ShipParts.LevelFor(ShipTier);
        if (PartRefusal(part) is { Length: > 0 } why)
        {
            SystemMessage(part == ShipParts.Mast ? $"The shipwright cannot fit a mast: {why}." : $"The shipwright cannot fit a helm: {why}.");
            return false;
        }
        TakeItems(ShipParts.KeyFor(Context.Data, part, ShipTier)!, 1, "(ship part)");
        int sail = Character.ShipSail, oldMax = FleetSailMax;
        ShipParts.Fit(ActiveShip, part, level);
        Character.ShipSail = ShipParts.SameShare(sail, oldMax, FleetSailMax);
        SendFleetShip();
        Save();
        Log.Info(Tag, $"{Name} has a level {level} {part} fitted to {ShipName}");
        SystemMessage(part == ShipParts.Mast
            ? $"Level {level} Mast fitted to {ShipName}: {PartGain(Yard.Rules, part)}, until her next rebuild."
            : $"Level {level} Helm fitted to {ShipName}: {PartGain(Yard.Rules, part)}, until her next rebuild.");
        return true;
    }

    /// <summary>After a rebuild: a captain who carries a part for the new ship is asked at once.</summary>
    private void OfferPartsAfterRebuild(int npcId)
    {
        if (npcId != 0 && TalkingTo == npcId && (PartRefusal(ShipParts.Mast).Length == 0 || PartRefusal(ShipParts.Helm).Length == 0)) OpenFleetMenu(npcId);
    }
}
