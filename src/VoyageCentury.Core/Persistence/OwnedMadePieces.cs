using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;

namespace VoyageCentury.Core.Persistence;

/// <summary>
/// Every made weapon, outfit and hat has at least +1 since 2026-12-29 (FineWorkRules.Least). A piece made before that and without a
/// bonus gets it once, before anybody can log in. A made piece is known by what it lacks: whatever a merchant sold, a monster dropped
/// or a task gave carries a mark (ItemStack.FullPrice, Found, SellsFor) since that mark exists. In a save from before the mark nothing
/// tells a made piece from a bought one, so nothing is changed there: this step runs before OwnedFullPrice marks them all. Pieces that
/// have a bonus keep it as it is. Bots' records only get the step.
/// </summary>
public static class OwnedMadePieces
{
    public const int Current = 1;

    public static bool Due(AccountRecord account)
        => account.MadePiecesVersion < Current || (account.Characters ?? []).Any(character => character.MadePiecesVersion < Current);

    /// <summary>The number of pieces that got their point.</summary>
    public static int Apply(IEnumerable<KeyValuePair<string, AccountRecord>> accounts, Func<string, bool> isBot, RecipeBook book, int least)
    {
        int improved = 0;
        foreach ((string key, AccountRecord account) in accounts)
        {
            bool bot = isBot(key);
            foreach (CharacterRecord character in account.Characters ?? [])
            {
                if (character.MadePiecesVersion < Current && character.FullPriceVersion >= OwnedFullPrice.Current && !bot) improved += Improve(OwnedFullPrice.StacksOf(character), book, least);
                character.MadePiecesVersion = Current;
            }
            if (account.MadePiecesVersion < Current && account.FullPriceVersion >= OwnedFullPrice.Current && !bot) improved += Improve(account.SharedStorage?.Values, book, least);
            account.MadePiecesVersion = Current;
        }
        return improved;
    }

    /// <summary>Lots in the auction house (an own file, so an own step), bots' lots left out.</summary>
    public static bool Apply(Sessions.Systems070Store store, Func<string, bool> isBotCharacter, RecipeBook book, int least)
    {
        if (store.MadePiecesVersion >= Current) return false;
        if (store.FullPriceVersion >= OwnedFullPrice.Current)
            foreach (Sessions.AuctionLot lot in store.Lots)
            {
                if (isBotCharacter(lot.Seller)) continue;
                if (lot.Bonus is not { Count: > 0 } && !lot.FullPrice && !lot.Found && Point(lot.Item, book, least) is { } bonus) lot.Bonus = bonus;
                Improve(OwnedFullPrice.StacksOf(lot.Pet), book, least);
            }
        store.MadePiecesVersion = Current;
        return true;
    }

    private static Dictionary<string, int>? Point(string item, RecipeBook book, int least)
        => least > 0 && book.ByName.ContainsKey(item) && ItemQuality.BonusStat(item) is { Length: > 0 } stat ? new Dictionary<string, int> { [stat] = least } : null;

    private static int Improve(IEnumerable<ItemStack?>? stacks, RecipeBook book, int least)
    {
        int improved = 0;
        foreach (ItemStack? stack in stacks ?? [])
        {
            if (stack == null) continue;
            if (stack.Bonus is not { Count: > 0 } && !stack.FullPrice && !stack.Found && stack.SellsFor == 0 && Point(stack.Name, book, least) is { } bonus)
            {
                stack.Bonus = bonus;
                improved++;
            }
            improved += Improve(OwnedFullPrice.StacksOf(stack.Pet), book, least); // a pet lives inside its whistle
        }
        return improved;
    }
}

public sealed partial class CharacterRecord
{
    /// <summary>Step of <see cref="OwnedMadePieces"/>. A new record starts current; a saved one without the field is from before (OnDeserializing).</summary>
    public int MadePiecesVersion { get; set; } = OwnedMadePieces.Current;
}
