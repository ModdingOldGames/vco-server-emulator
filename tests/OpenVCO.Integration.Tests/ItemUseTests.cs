using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The tip offers "Right-click: use" only for articles that do something (Soldier96 2026-12-26, ITEM-10: the Turkey Pie, an
/// article for the Christmas exchange, promised a use it never had).
/// </summary>
[Collection("server")]
public sealed class ItemUseTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const string Nothing = "This article cannot be used directly.";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(60);

    private static PropertyBag Tip(string item) => ClientSession.ItemProperties(new ItemStack { Name = item, Amount = 1 }, 1);

    [Theory]
    [InlineData("propDJ3226", false)] // Turkey Pie
    [InlineData("IDName00003643", false)] // a poison
    [InlineData("IDName00000333", false)] // shot: the ship loads it
    [InlineData("DJ006677", false)] // an upgrade stone
    [InlineData("IDName00004590", true)] // provisions
    [InlineData("IDName00003655", true)] // Low-level Antidote
    [InlineData("IDName00004697", true)] // treatment kit
    [InlineData("IDName00004379", true)] // discovery chart
    [InlineData("IDName00003657", true)] // Secondary Antidote, as Alchemy 44 makes it
    [InlineData("DJ007091", false)] // Medicine Cabinet: spent by the healing stunts, a right-click only says so
    public void Tip_marks_articles_without_a_use(string item, bool works)
    {
        Assert.Equal(works, ItemUse.Works(item));
        Assert.Equal(!works, Tip(item).Int("NoUse") == 1);
    }

    /// <summary>Work on a right-click, though not by UseItem in this test: letter paper opens the letter by a command of its own
    /// (ClientSession.Mail), meat feeds the meat-eating pet that is out.</summary>
    private static readonly string[] ByOtherWays = [LetterPaper.Name, ClientSession.MeatItem];

    /// <summary>A right-click on these explains what spends them and uses nothing, so the tip offers no use.</summary>
    private static readonly string[] OnlyExplained = ["DJ007091", "DJ007092", "DJ007093"];

    /// <summary>Every article is used once; the mark must agree with what UseItem answers.</summary>
    [Fact]
    public async Task The_mark_agrees_with_UseItem_for_every_article()
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "itemuse", Password = "secret" });
        var refused = new HashSet<string>();
        string current = "", last = "";
        client.SystemMessageReceived += message =>
        {
            if (message.Text.StartsWith("#use ", StringComparison.Ordinal)) last = current = message.Text[5..];
            else if (message.Text == Nothing) refused.Add(current);
        };
        await client.JoinAsync("Itemuse");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, Wait), "not in the world");
        var context = fixture.Server!.Context;
        List<string> names = context.Data.Items.Goods.Keys.Union(ItemCatalog.Names).Order(StringComparer.Ordinal).ToList();
        foreach (string[] batch in names.Chunk(200))
        {
            lock (context.World.Sync)
            {
                ClientSession s = context.World.FindPlayer("Itemuse")!;
                foreach (string name in batch)
                {
                    s.Items[1] = new ItemStack { Name = name, Amount = 1 };
                    s.SystemMessage("#use " + name);
                    s.UseItem(1);
                }
                s.Items.Remove(1);
            }
            Assert.True(await client.PumpUntilAsync(() => last == batch[^1], Wait), "no answer after " + last);
        }
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.True(names.Count > 4000, names.Count + " articles");
        Assert.Contains("propDJ3226", refused);
        // the articles whose tip used to promise a use: no gear, and none of the types 11, 13, 14, 15 (UiText.RightClickHint)
        List<string> promised = refused.Where(name => Tip(name).Int("ItemType") is not (10 or 11 or 13 or 14 or 15)
            && ItemCatalog.Text(name, "WearProp").Length == 0 && ItemCatalog.Text(name, "GoodsType") != "Tool").Order(StringComparer.Ordinal).ToList();
        output.WriteLine($"{names.Count} articles, {refused.Count} without a use, {promised.Count} of them promised one: "
            + string.Join("; ", promised.Select(name => $"{name}={context.Data.NameOf(name)}")));
        Assert.All(ByOtherWays, name => Assert.True(ItemUse.Works(name), name));
        Assert.All(OnlyExplained, name => Assert.False(ItemUse.Works(name), name));
        Assert.Empty(names.Except(ByOtherWays).Except(OnlyExplained).Where(name => refused.Contains(name) == ItemUse.Works(name)).Select(name => name + (ItemUse.Works(name) ? ": the tip offers a use it has not" : ": has a use, the tip hides it")));
        client.Disconnect();
    }
}
