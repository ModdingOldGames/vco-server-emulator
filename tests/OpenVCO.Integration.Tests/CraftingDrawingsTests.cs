using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Crafting drawings (docs/audit-crafting.md section 7): a drawing is used up when it is learned (one from a stack, the bag
/// view told at once, the record saved so a relog agrees), a known drawing is refused and kept.
/// </summary>
[Collection("server")]
public sealed class CraftingDrawingsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public CraftingDrawingsTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameData Data => _fixture.Server!.Context.Data;

    private World World => _fixture.Server!.Context.World;

    private RecipeBook Book => RecipeBook.For(_fixture.Server!.Settings);

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession? Find(string account) => World.Sessions.FirstOrDefault(s => s.Name == Name(account));

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static int SlotOf(GameClient client, int view, string item)
        => client.World.View(view)?.Items.FirstOrDefault(p => p.Value.TryGetValue("Name", out object? n) && Equals(n, item)).Key ?? 0;

    private static long AmountIn(GameClient client, int view, int slot)
        => client.World.View(view)?.Items.TryGetValue(slot, out var props) == true && props.TryGetValue("Amount", out object? a) ? Convert.ToInt64(a) : 0;

    private static int ServerAmount(ClientSession s, string item) => s.Items.Values.Where(stack => stack.Name == item).Sum(stack => stack.Amount);

    [Client070InstallFact] // 0.70 drawings
    public async Task Learning_a_drawing_uses_one_up_survives_a_relog_and_a_known_drawing_is_refused_and_kept()
    {
        const string account = "itdrawlearn";
        // a gated Foundry recipe whose drawing is not the tutor's first one
        RecipeDefinition recipe = Book.All.Where(r => r.Category == "SKILL_FOUNDRY" && r.Drawing.Length > 0)
            .OrderBy(r => r.SkillLevel).ThenBy(r => r.Name, StringComparer.Ordinal).Skip(1).First(r => Book.TaughtBy(r.Drawing).All(t => t.SkillLevel > 1));
        string drawing = recipe.Drawing;
        _output.WriteLine($"drawing {drawing} ({Data.NameOf(drawing)}) teaches {string.Join(", ", Book.TaughtBy(drawing).Select(r => Data.NameOf(r.Name)))}");

        GameClient client = await JoinAsync(account);
        lock (World.Sync)
        {
            ClientSession s = Find(account)!;
            s.GrantSkill("SKILL_FOUNDRY", 40);
            s.Character.Drawings.Remove(drawing);
            Assert.True(s.GiveItem(drawing, 2));
            Assert.Equal(2, ServerAmount(s, drawing));
        }
        Assert.True(await client.PumpUntilAsync(() => SlotOf(client, ViewId.BagItems, drawing) != 0, Wait), "the drawings did not reach the bag");
        int slot = SlotOf(client, ViewId.BagItems, drawing);
        Assert.Equal(2, AmountIn(client, ViewId.BagItems, slot));

        // right-click: learned, one of the two used up, the bag view updated at once
        client.UseItem(ViewId.BagItems, slot);
        Assert.True(await client.PumpUntilAsync(() => AmountIn(client, ViewId.BagItems, slot) == 1, Wait), "the bag still shows two drawings");
        Assert.True(await client.PumpUntilAsync(() => client.World.Table("MakingItem")?.Rows.Any(row => Equals(row[0], recipe.Name)) == true, Wait), "the recipe did not join the Compose window");
        Assert.True(Heard(client, "You have learned"));
        lock (World.Sync)
        {
            ClientSession s = Find(account)!;
            Assert.Contains(drawing, s.Character.Drawings);
            Assert.Equal(1, ServerAmount(s, drawing));
        }

        // the same drawing again: refused, nothing taken
        client.UseItem(ViewId.BagItems, slot);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "You already know"), Wait), "a known drawing was not refused");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.Equal(1, AmountIn(client, ViewId.BagItems, slot));
        lock (World.Sync) Assert.Equal(1, ServerAmount(Find(account)!, drawing));

        // relog: the saved character agrees with what the server showed
        client.Dispose();
        for (int i = 0; i < 50 && Find(account) != null; i++) await Task.Delay(100);
        Assert.Null(Find(account));
        GameClient again = await JoinAsync(account);
        lock (World.Sync)
        {
            ClientSession s = Find(account)!;
            Assert.Contains(drawing, s.Character.Drawings);
            Assert.Equal(1, ServerAmount(s, drawing));
        }
        Assert.True(await again.PumpUntilAsync(() => SlotOf(again, ViewId.BagItems, drawing) is var at && at != 0 && AmountIn(again, ViewId.BagItems, at) == 1, Wait),
            "after the relog the bag does not show the one drawing left");
        Assert.True(await again.PumpUntilAsync(() => again.World.Table("MakingItem")?.Rows.Any(row => Equals(row[0], recipe.Name)) == true, Wait),
            "after the relog the learned recipe is missing from the Compose window");

        // the last copy is used up only by a character that does not know it yet: still refused here
        again.UseItem(ViewId.BagItems, SlotOf(again, ViewId.BagItems, drawing));
        Assert.True(await again.PumpUntilAsync(() => Heard(again, "You already know"), Wait));
        lock (World.Sync) Assert.Equal(1, ServerAmount(Find(account)!, drawing));
        again.Dispose();
    }
}
