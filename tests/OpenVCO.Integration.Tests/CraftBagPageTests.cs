using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Supremus rc10: "crafting clothes with the bag's Equipment page full puts the product on the Item page". Gear lives on
/// the Equipment page only (0.70 keeps each article on its own bag page; its auto-pickup counts the free slots "in its bag
/// tab", docs/autoplay-070.md): a compose whose product has no room on its page is refused with the 0.70 words "Your
/// package doesn't have enough space." before any material, SP or tool wear is spent, and gear from every other source
/// (shop, mail, loot, gifts: ReceiveGear) is refused the same way instead of spilling onto the Item page.
/// </summary>
[Collection("server")]
public sealed class CraftBagPageTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public CraftBagPageTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private World World => _fixture.Server!.Context.World;

    private RecipeBook Book => RecipeBook.For(_fixture.Server!.Settings);

    private static int Count(ClientSession s, string name)
        => s.Items.Values.Concat(s.Bags.Where(b => b.Key != ViewId.Equipped).SelectMany(b => b.Value.Values)).Where(i => i.Name == name).Sum(i => i.Amount);

    [ClientInstallFact]
    public async Task A_compose_of_gear_with_a_full_Equipment_page_is_refused_before_anything_is_spent()
    {
        const string account = "itcraftpage";
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        var scripts = new List<ScriptMessage>();
        client.SystemMessageReceived += m => { lock (notices) notices.Add(m.Text); };
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m); };
        using (client)
        {
            await client.JoinAsync(account);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
            ClientSession Session() => World.Sessions.First(s => s.Name == account);
            T OnServer<T>(Func<ClientSession, T> action) { lock (World.Sync) return action(Session()); }
            bool Heard(string text) { lock (notices) return notices.Any(n => n.Contains(text, StringComparison.OrdinalIgnoreCase)); }

            // a tailored outfit of the lowest level, its skill, drawing, tool (worn) and materials
            RecipeDefinition recipe = Book.ByName.Values
                .Where(r => ClientSession.Unstackable(r.Name) && ItemCatalog.Text(r.Name, "WearProp") == "BodyType" && r.Ingredients.Count > 0)
                .OrderBy(r => r.SkillLevel).ThenBy(r => r.Name, StringComparer.Ordinal).First();
            string? tool = Book.NeedsTool(recipe) ? RecipeBook.ToolsOf(recipe.Category).First(t => Book.ToolFits(t, recipe)) : null;
            _output.WriteLine($"recipe {recipe.Name} ({recipe.Category} {recipe.SkillLevel}), tool {tool ?? "-"}, {string.Join(", ", recipe.Ingredients.Select(i => i.Name + " x" + i.Amount))}");
            OnServer(s =>
            {
                s.GrantSkill(recipe.Category, Math.Max(1, recipe.SkillLevel) + 30);
                if (recipe.Drawing.Length > 0) s.Character.Drawings.Add(recipe.Drawing);
                if (tool != null)
                {
                    Assert.True(s.GiveItem(tool, 1), "tool not given");
                    s.MoveGear(ViewId.BagEquip, s.Bags[ViewId.BagEquip].First(p => p.Value.Name == tool).Key);
                }
                foreach (RecipeIngredient part in recipe.Ingredients)
                    for (int left = part.Amount * 4; left > 0; left -= Math.Min(left, 999))
                        Assert.True(s.GiveItem(part.Name, Math.Min(left, 999)), $"material {part.Name} not given");
                // the Equipment page full of junk gear, the Item page with room
                for (int slot = 1; slot <= ViewId.BagBaseSlots; slot++)
                    s.Bags[ViewId.BagEquip].TryAdd(slot, new ItemStack { Name = "IDName00000342", Amount = 1 });
                return 0;
            });
            if (tool != null) Assert.True(OnServer(s => s.Bags[ViewId.Equipped].Values.Any(i => i.Name == tool)), "tool not worn");
            var before = OnServer(s => (Sp: s.Sp, Items: s.Items.Count, Materials: recipe.Ingredients.Select(i => Count(s, i.Name)).ToList()));

            OnServer(s => { s.Craft(recipe.Name); return 0; });
            Assert.True(await client.PumpUntilAsync(() => Heard(ClientSession.PackageFull), Wait), "no full-package refusal: " + string.Join(" | ", notices));
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(recipe.Seconds + 1));
            lock (scripts) Assert.DoesNotContain(scripts, m => m.Text.StartsWith("MakingItemTimer", StringComparison.Ordinal) && m.Text != "MakingItemTimer 0");
            var after = OnServer(s => (Sp: s.Sp, Items: s.Items.Count, Materials: recipe.Ingredients.Select(i => Count(s, i.Name)).ToList()));
            Assert.Equal(before.Sp, after.Sp);
            Assert.Equal(before.Materials, after.Materials);
            Assert.Equal(before.Items, after.Items);
            Assert.Equal(0, OnServer(s => s.Items.Values.Count(i => i.Name == recipe.Name)));

            // gear from any other source is refused too, not put on the Item page
            Assert.False(OnServer(s => s.GiveItem("IDName00000342", 1)), "gear went in with a full Equipment page");
            Assert.Equal(before.Items, OnServer(s => s.Items.Count));

            // one slot free: the product lands on the Equipment page
            OnServer(s => s.Bags[ViewId.BagEquip].Remove(ViewId.BagBaseSlots));
            bool made = false;
            for (int attempt = 0; attempt < 6 && !made; attempt++)
            {
                lock (scripts) scripts.Clear();
                OnServer(s => { s.Craft(recipe.Name); return 0; });
                Assert.True(await client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(m => m.Text.StartsWith("MakingItemOK", StringComparison.Ordinal) || m.Text.StartsWith("MakingItemFailed", StringComparison.Ordinal)); },
                    TimeSpan.FromSeconds(recipe.Seconds + 5)), "no compose result");
                lock (scripts) made = scripts.Any(m => m.Text.StartsWith("MakingItemOK", StringComparison.Ordinal));
            }
            Assert.True(made, "six composes all failed");
            Assert.True(OnServer(s => s.Bags[ViewId.BagEquip].GetValueOrDefault(ViewId.BagBaseSlots)?.Name == recipe.Name), "the product is not on the Equipment page");
            Assert.Equal(0, OnServer(s => s.Items.Values.Count(i => i.Name == recipe.Name)));
        }
    }
}
