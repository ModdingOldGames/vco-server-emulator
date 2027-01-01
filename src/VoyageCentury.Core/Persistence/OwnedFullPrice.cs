using System.Text.Json.Serialization;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Persistence;

/// <summary>
/// Clothes and arms owned before merchants paid home-made ones only their materials and a wage (ShopMadePrices, 2026-12-25):
/// nothing on an old piece tells whether it was made, bought or found, so every one of them is marked once as a full-price
/// piece (ItemStack.FullPrice), hoarded home-made ones too (the owner's decision). Done when the account store is loaded,
/// before anybody can log in; a record carries the step it is at (FullPriceVersion), written in the same file as the marks.
/// New characters start at the current step; bots' records only get the step.
/// </summary>
public static class OwnedFullPrice
{
    public const int Current = 1;

    /// <summary>Marks what the accounts' characters and shared storages hold; the number of pieces marked.</summary>
    public static int Apply(IEnumerable<KeyValuePair<string, AccountRecord>> accounts, Func<string, bool> isBot)
    {
        int marked = 0;
        foreach ((string key, AccountRecord account) in accounts)
        {
            bool bot = isBot(key);
            foreach (CharacterRecord character in account.Characters ?? [])
            {
                if (character.FullPriceVersion < Current && !bot) marked += Mark(StacksOf(character));
                character.FullPriceVersion = Current;
            }
            if (account.FullPriceVersion < Current && !bot) marked += Mark(account.SharedStorage?.Values);
            account.FullPriceVersion = Current;
        }
        return marked;
    }

    public static bool Due(AccountRecord account)
        => account.FullPriceVersion < Current || (account.Characters ?? []).Any(character => character.FullPriceVersion < Current);

    /// <summary>Lots put up before the change (an own file, so an own step), bots' lots left out.</summary>
    public static bool Apply(Systems070Store store, Func<string, bool> isBotCharacter)
    {
        if (store.FullPriceVersion >= Current) return false;
        foreach (AuctionLot lot in store.Lots)
        {
            if (isBotCharacter(lot.Seller)) continue;
            if (ClientSession.Unstackable(lot.Item)) lot.FullPrice = true;
            Mark(StacksOf(lot.Pet));
        }
        store.FullPriceVersion = Current;
        return true;
    }

    /// <summary>Everything a character keeps: worn, bag tabs, ship pages and hold (all in Bags), warehouse, parcels not fetched
    /// yet, the ship's fittings and the pets. A booth shows stacks of the bag and has none of its own.</summary>
    internal static IEnumerable<ItemStack?> StacksOf(CharacterRecord c)
        => (c.Items?.Values ?? Enumerable.Empty<ItemStack>())
            .Concat((c.Bags ?? []).Values.Where(bag => bag != null).SelectMany(bag => bag.Values))
            .Concat(c.Warehouse?.Values ?? Enumerable.Empty<ItemStack>())
            .Concat((c.Parcels ?? []).Select(parcel => parcel.Item))
            .Concat(c.PetRoster ?? [])
            .Concat(StacksOf(c.Pet))
            .Concat([c.ShipNet, c.ShipFigurehead, c.ShipArmour, c.ShipMine, c.ShipMermaid])
            .Concat((c.Fleet ?? []).SelectMany(ship => ship.Gear?.Stacks ?? []));

    internal static IEnumerable<ItemStack> StacksOf(PetRecord? pet)
        => pet == null ? [] : (pet.Equipment?.Values ?? Enumerable.Empty<ItemStack>()).Concat(pet.Bag?.Values ?? Enumerable.Empty<ItemStack>());

    private static int Mark(IEnumerable<ItemStack?>? stacks)
    {
        int marked = 0;
        foreach (ItemStack? stack in stacks ?? [])
        {
            if (stack == null) continue;
            if (!stack.FullPrice && ClientSession.Unstackable(stack.Name))
            {
                stack.FullPrice = true;
                marked++;
            }
            marked += Mark(StacksOf(stack.Pet)); // a pet lives inside its whistle
        }
        return marked;
    }
}

public sealed partial class CharacterRecord
{
    /// <summary>Step of <see cref="OwnedFullPrice"/>. A new record starts current; a saved one without the field is from before
    /// (OnDeserializing).</summary>
    public int FullPriceVersion { get; set; } = OwnedFullPrice.Current;
}

public sealed partial class AccountRecord : IJsonOnDeserializing
{
    /// <summary>Step of <see cref="OwnedFullPrice"/> the shared storage is at.</summary>
    public int FullPriceVersion { get; set; } = OwnedFullPrice.Current;

    /// <summary>Step of <see cref="OwnedMadePieces"/> the shared storage is at.</summary>
    public int MadePiecesVersion { get; set; } = OwnedMadePieces.Current;

    void IJsonOnDeserializing.OnDeserializing()
    {
        FullPriceVersion = 0;
        MadePiecesVersion = 0;
        DrawingRefundVersion = 0;
        SaveVersion = 0;
    }
}
