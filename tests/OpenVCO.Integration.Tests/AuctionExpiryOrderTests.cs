using OpenVCO.Protocol;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Expiring auction lots in one pass (server speed, 2026-12-30, ExpireLots): the same lots leave the house as before, the
/// others keep their order, and each seller gets the same parcels in the same order as the lots stood in the house.
/// </summary>
[Collection("server")]
public sealed class AuctionExpiryOrderTests(ServerFixture fixture)
{
    [ClientInstallFact]
    public void The_same_lots_expire_and_come_back_as_parcels_in_the_order_they_stood()
    {
        ServerContext context = fixture.Server!.Context;
        Systems070Directory house = Systems070Directory.Of(context);
        string[] sellers = ["Lotordera", "Lotorderb"];
        lock (context.World.Sync)
        {
            foreach (string name in sellers)
            {
                List<CharacterRecord> list = context.Accounts.Characters(name.ToLowerInvariant());
                list.Clear();
                list.Add(new CharacterRecord { Name = name });
            }
            long now = GameClock.UnixSeconds;
            // amounts 1..8 mark the lots; even amounts are listed two hours ago for one hour, so they are due
            var mine = new List<AuctionLot>();
            for (int amount = 1; amount <= 8; amount++)
                mine.Add(house.List(sellers[amount % 3 == 0 ? 1 : 0], "NEW_004", 0, amount, 100, hours: 1, listedAt: amount % 2 == 0 ? now - 7200 : now, save: false));
            List<AuctionLot> before = [.. house.Lots];
            List<AuctionLot> due = before.Where(l => l.ExpiresAt > 0 && l.ExpiresAt <= now).ToList();
            List<AuctionLot> kept = before.Except(due).ToList();
            try
            {
                Assert.Equal(due.Count, house.ExpireLots());
                Assert.Equal(kept, house.Lots);
                foreach (string name in sellers)
                {
                    CharacterRecord seller = context.Accounts.FindCharacter(name)!;
                    int[] expected = due.Where(l => l.Seller == name).Select(l => l.Amount).ToArray();
                    int[] parcels = seller.Parcels.Where(p => p.Sender == "Auction House").Select(p => p.Item.Amount).ToArray();
                    Assert.Equal(expected, parcels);
                }
                Assert.Equal([2, 4, 8], context.Accounts.FindCharacter("Lotordera")!.Parcels.Select(p => p.Item.Amount));
                Assert.Equal([6], context.Accounts.FindCharacter("Lotorderb")!.Parcels.Select(p => p.Item.Amount));
                Assert.Equal(0, house.ExpireLots());
            }
            finally
            {
                foreach (AuctionLot lot in mine.Where(l => house.Lots.Contains(l)).ToList()) house.Remove(lot);
                context.Accounts.RemoveAccounts(account => account is "lotordera" or "lotorderb");
            }
        }
    }
}
