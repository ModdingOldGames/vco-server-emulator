using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Persistence;

/// <summary>
/// Buys back, once, the drawings and recipes that teach nothing and left the shops on 2026-12-26 (the owner's decision): they
/// go from everywhere a player keeps things, and the full shop price of 0.2.0 is paid. Done when the store is loaded, before
/// anybody can log in; a record carries the step it is at, written in the same file as the silver. Bots are left alone.
/// </summary>
public static class DrawingRefund
{
    public const int Current = 1;

    /// <summary>What 0.2.0 asked for them: fixed, whatever they cost today.</summary>
    public static readonly IReadOnlyDictionary<string, int> Prices = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["IDName00003658"] = 37500, // High-level Antidote Recipe
        ["IDName00003664"] = 37500, // High-level Incitantia Recipe
        ["IDName00003758"] = 975, // Battle Uniform Drawing
        ["IDName00003761"] = 8287, // Warrior Uniform Drawing
    };

    public static bool Due(AccountRecord account)
        => account.DrawingRefundVersion < Current || (account.Characters ?? []).Any(character => character.DrawingRefundVersion < Current);

    /// <summary>Takes them from the accounts' characters and shared storages; how many went. The first character is paid for the
    /// shared storage; without a character it stays as it is. <paramref name="also"/> runs once for every character, bots too
    /// (ConnectedDrawings).</summary>
    public static int Apply(IEnumerable<KeyValuePair<string, AccountRecord>> accounts, Func<string, bool> isBot, int silverCap, Action<CharacterRecord>? also = null)
    {
        int taken = 0;
        foreach ((string key, AccountRecord account) in accounts)
        {
            bool bot = isBot(key);
            foreach (CharacterRecord character in account.Characters ?? [])
            {
                if (character.DrawingRefundVersion >= Current) continue;
                also?.Invoke(character);
                if (!bot) taken += Pay(character, TakeFrom(character), silverCap);
                character.DrawingRefundVersion = Current;
            }
            if (account.DrawingRefundVersion < Current && !bot && account.Characters?.FirstOrDefault() is { } first)
                taken += Pay(first, Take(account.SharedStorage), silverCap);
            account.DrawingRefundVersion = Current;
        }
        return taken;
    }

    /// <summary>Lots of the auction house, a file of their own: the seller's record keeps the numbers of the lots paid, so a start
    /// that breaks off between the two files pays nothing twice. Bots' lots of these articles are taken down unpaid: nobody shall
    /// buy one any more. True when the lots are to be saved.</summary>
    public static bool Apply(Systems070Store store, AccountRepository accounts, Func<string, bool> isBot, int silverCap)
    {
        if (store.DrawingRefundVersion >= Current) return false;
        bool paid = false;
        foreach (AuctionLot lot in store.Lots.Where(lot => Prices.ContainsKey(lot.Item)).ToList())
        {
            if (accounts.AccountOf(lot.Seller) is { } account && !isBot(account) && accounts.FindCharacter(lot.Seller) is { } seller
                && !(seller.RefundedLots ??= []).Contains(lot.Id))
            {
                Pay(seller, (lot.Amount, (long)Prices[lot.Item] * lot.Amount), silverCap);
                seller.RefundedLots.Add(lot.Id);
                paid = true;
            }
            store.Lots.Remove(lot);
        }
        store.DrawingRefundVersion = Current;
        if (!paid) return true;
        long writes = accounts.Captures;
        accounts.Flush();
        return accounts.Writes > writes; // the silver first
    }

    /// <summary>Into the purse, what it cannot hold into the bank; the player reads it at the next login.</summary>
    private static int Pay(CharacterRecord character, (int Pieces, long Silver) taken, int silverCap)
    {
        if (taken.Pieces == 0) return 0;
        // a character that never entered the world has no purse yet (Money -1)
        int purse = character.Money < 0 ? 0 : (int)Math.Clamp(silverCap - (long)character.Money, 0, taken.Silver);
        character.Money += purse;
        character.Bank = (int)Math.Min(silverCap, character.Bank + taken.Silver - purse);
        character.RefundedPieces += taken.Pieces;
        character.RefundedSilver += taken.Silver;
        Log.Info("Accounts", $"{character.Name}: {taken.Pieces} drawings and recipes without a use bought back for {taken.Silver} silver");
        return taken.Pieces;
    }

    private static (int Pieces, long Silver) TakeFrom(CharacterRecord c)
    {
        var taken = Sum((c.Bags ?? []).Values.Append(c.Items).Append(c.Warehouse).Append(c.Pet?.Equipment).Append(c.Pet?.Bag).Select(Take));
        taken = Sum([taken, .. (c.PetRoster ?? []).Select(whistle => TakeFrom(whistle?.Pet))]);
        foreach (ParcelEntry parcel in (c.Parcels ?? []).ToList())
        {
            if (Worth(parcel.Item) is { Pieces: > 0 } worth)
            {
                taken = Sum([taken, worth]);
                c.Parcels!.Remove(parcel);
            }
            else taken = Sum([taken, TakeFrom(parcel.Item?.Pet)]);
        }
        return taken;
    }

    private static (int Pieces, long Silver) TakeFrom(PetRecord? pet) => pet == null ? default : Sum([Take(pet.Equipment), Take(pet.Bag)]);

    private static (int Pieces, long Silver) Take(Dictionary<int, ItemStack>? cells)
    {
        (int Pieces, long Silver) taken = default;
        foreach ((int cell, ItemStack stack) in cells?.ToList() ?? [])
        {
            (int Pieces, long Silver) worth = Worth(stack);
            if (worth.Pieces > 0) cells!.Remove(cell);
            else worth = TakeFrom(stack?.Pet); // a pet lives inside its whistle
            taken = Sum([taken, worth]);
        }
        return taken;
    }

    private static (int Pieces, long Silver) Worth(ItemStack? stack)
        => stack != null && Prices.TryGetValue(stack.Name, out int price) ? (stack.Amount, (long)price * stack.Amount) : default;

    private static (int Pieces, long Silver) Sum(IEnumerable<(int Pieces, long Silver)> parts)
        => parts.Aggregate((Pieces: 0, Silver: 0L), (sum, part) => (sum.Pieces + part.Pieces, sum.Silver + part.Silver));
}

public sealed partial class CharacterRecord
{
    /// <summary>Step of <see cref="DrawingRefund"/>. A new record starts current; a saved one without the field is from before
    /// (OnDeserializing).</summary>
    public int DrawingRefundVersion { get; set; } = DrawingRefund.Current;

    /// <summary>What was bought back and paid, until the player has read it.</summary>
    public int RefundedPieces { get; set; }
    public long RefundedSilver { get; set; }

    /// <summary>Numbers of the auction lots paid for (DrawingRefund).</summary>
    public List<int>? RefundedLots { get; set; }
}

public sealed partial class AccountRecord
{
    /// <summary>Step of <see cref="DrawingRefund"/> the shared storage is at.</summary>
    public int DrawingRefundVersion { get; set; } = DrawingRefund.Current;
}
