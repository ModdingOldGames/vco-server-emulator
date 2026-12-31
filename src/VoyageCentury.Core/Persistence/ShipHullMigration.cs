using System.Text.Json.Serialization;

namespace VoyageCentury.Core.Persistence;

/// <summary>
/// Owned ships are kept by hull model (OwnedShip.Model), so a ship type that gets another hull would otherwise turn into
/// whatever type now owns the old hull. Each step maps the hulls of one data change, all at once (a step may swap hulls);
/// a record carries the step it is at (CharacterRecord.ShipHullsVersion). Accounts are brought up to date when the store
/// is loaded (AccountRepository), bots included, since they are records in the same store.
/// </summary>
public static class ShipHullMigration
{
    /// <summary>The hull steps, oldest first. Step N is applied to records below version N.</summary>
    public static readonly IReadOnlyList<IReadOnlyDictionary<int, int>> Steps =
    [
        // 1, SHIP-12 (2026-12-25): every ship type onto the hull the BBO server sends for it (rebuild offers and fleet list,
        // research.sqlite; the level 7-9 types from its shipyard offers, sessions 812-819, export/shipyard-models); straight from
        // the rc12 hulls (the SHIP-12 step of 2026-12-24 was never released). One step for all, so the swaps between types
        // happen together.
        new Dictionary<int, int>
        {
            [2011006] = 2011032, // Light Armed Ship
            [2011008] = 2011004, // Light Raiding Ship
            [2011002] = 2011034, // Armed Patrol Ship
            [2011019] = 2011018, // Light Merchant Ship
            [2011004] = 2011006, // Multi Mast Raiding Ship
            [2011014] = 2011028, // Light Frigate Ship
            [2011032] = 2011002, // Light Armed Galleon
            [2011037] = 2011019, // Fast Raiding Ship
            [2011018] = 2011029, // Light Escort Ship
            [2011038] = 2011026, // Medium Freighter
            [2011026] = 2011020, // Lateen Raiding Ship
            [2011034] = 2011008, // Medium Trading Ship
            [2011020] = 2011035, // Medium Raiding Ship
            [2011035] = 2011005, // Heavy Escort Ship
            [2011028] = 2011014, // Medium Armed Merchant Ship
            [2011029] = 2011036, // Destroyer
            [2011039] = 2011021, // Heavy Freighter
            [2011042] = 2011010, // Cruiser
            [2011021] = 2011003, // Armed Fast Raiding Ship
            [2011005] = 2011030, // Heavy Trading Ship
            [2011003] = 2011009, // Zheng He Offical Ship
            [2011030] = 2011027, // Armed Trading Ship
            [2011036] = 2011023, // Colossal Mediterranean Oar Sailboat
            [2011010] = 2011016, // Armoured Battleship
            [2011045] = 2011031, // Zheng He Treasure Ship
            [2011009] = 2011024, // Colossal Korean Turtle Shaped Ship
        },
    ];

    public static int Current => Steps.Count;

    /// <summary>Brings the record's ships to the current hulls; true when something changed (version included).</summary>
    public static bool Apply(CharacterRecord record)
    {
        if (record.ShipHullsVersion >= Current) return false;
        for (int step = record.ShipHullsVersion; step < Current; step++)
            foreach (OwnedShip ship in record.Fleet ?? [])
                if (Steps[step].TryGetValue(ship.Model, out int hull))
                    ship.Model = hull;
        record.ShipHullsVersion = Current;
        return true;
    }

    /// <summary>Every character of every account; the number of characters whose ships were brought up to date.</summary>
    public static int Apply(IEnumerable<AccountRecord> accounts)
        => accounts.SelectMany(account => account.Characters ?? []).Count(Apply);
}

public sealed partial class CharacterRecord : IJsonOnDeserializing
{
    /// <summary>Hull step (ShipHullMigration) the fleet is at. A new record starts current; a saved one without the field
    /// is from before the first step.</summary>
    public int ShipHullsVersion { get; set; } = ShipHullMigration.Current;

    void IJsonOnDeserializing.OnDeserializing()
    {
        ShipHullsVersion = 0;
        FullPriceVersion = 0;
        MadePiecesVersion = 0;
        DrawingRefundVersion = 0;
        AchievementsVersion = 0;
        ShipsKeepGearTold = false;
    }
}
