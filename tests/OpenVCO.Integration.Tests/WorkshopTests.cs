using System.Text;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>What the Workshop window is told (ClientSession.Workshop.cs) is what the craft then does: chance, EXP, time, SP, the
/// share lost by a failure, the reason why something cannot be made, and the nearest place to get a material.</summary>
[Collection("server")]
public sealed class WorkshopTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);
    private const int Athens = 1024001;

    private sealed record Maker(GameClient Client, string Name, List<string> Scripts);

    private RecipeBook Book => RecipeBook.For(fixture.Server!.Settings);
    private GameData Data => fixture.Server!.Context.Data;

    private async Task<Maker> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var maker = new Maker(client, account[..1].ToUpperInvariant() + account[1..], []);
        client.ScriptReceived += m => { lock (maker.Scripts) maker.Scripts.Add(m.Text); };
        await client.JoinAsync(maker.Name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/go " + Athens);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Athens && client.World.Self.MoveCount > 0, Wait), "not in Athens");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        return maker;
    }

    private T On<T>(Maker maker, Func<ClientSession, T> action)
    {
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync) return action(context.World.FindPlayer(maker.Name)!);
    }

    private static async Task<string> HearAsync(Maker maker, string verb)
    {
        string? Found() { lock (maker.Scripts) return maker.Scripts.LastOrDefault(t => t.StartsWith(verb, StringComparison.Ordinal)); }
        Assert.True(await maker.Client.PumpUntilAsync(() => Found() != null, Wait), "not heard: " + verb);
        return Found()!;
    }

    private static void Forget(Maker maker) { lock (maker.Scripts) maker.Scripts.Clear(); }

    private static async Task<JsonElement> AskAsync(Maker maker, string recipe)
    {
        Forget(maker);
        maker.Client.Command(recipe.Length > 0 ? "Workshop " + recipe : "Workshop");
        string kind = recipe.Length > 0 ? "Recipe" : "List";
        string? Whole()
        {
            var text = new StringBuilder();
            lock (maker.Scripts)
                foreach (string[] words in maker.Scripts.Where(s => s.StartsWith("Workshop " + kind + " ", StringComparison.Ordinal)).Select(s => s.Split(' ')))
                {
                    Assert.Equal(text.Length, int.Parse(words[2]));
                    text.Append(words[4]);
                    if (text.Length == int.Parse(words[3])) return text.ToString();
                }
            return null;
        }
        Assert.True(await maker.Client.PumpUntilAsync(() => Whole() != null, Wait), "no answer for " + kind + " " + recipe);
        return JsonDocument.Parse(Convert.FromBase64String(Whole()!)).RootElement;
    }

    private static int Carried(ClientSession s, string item)
        => s.Items.Values.Concat(s.Bags[ViewId.BagArticle].Values).Concat(s.Bags[ViewId.BagEquip].Values).Where(stack => stack.Name == item).Sum(stack => stack.Amount);

    [Client070InstallFact]
    public async Task The_list_holds_every_recipe_with_its_materials_and_a_heading()
    {
        Maker maker = await JoinAsync("itworkshoplist");
        using GameClient client = maker.Client;
        JsonElement[] rows = (await AskAsync(maker, "")).GetProperty("Recipes").EnumerateArray().ToArray();
        Assert.Equal(Book.All.Count(), rows.Length);
        foreach (JsonElement row in rows)
        {
            RecipeDefinition recipe = Book.ByName[row.GetProperty("K").GetString()!];
            Assert.Equal(recipe.Category, row.GetProperty("S").GetString());
            Assert.Equal(recipe.SkillLevel, row.GetProperty("L").GetInt32());
            Assert.Equal(recipe.Ingredients.Select(i => i.Name), row.GetProperty("M").EnumerateArray().Select(m => m.GetString()!));
            Assert.Equal(recipe.Ingredients.Select(i => i.Amount), row.GetProperty("N").EnumerateArray().Select(n => n.GetInt32()));
            Assert.NotEqual("Other", row.GetProperty("G").GetString());
        }
    }

    [Client070InstallFact]
    public async Task What_the_window_shows_is_what_the_work_does()
    {
        Maker maker = await JoinAsync("itworkshopwork");
        using GameClient client = maker.Client;
        // no tool and no drawing, so nothing but the numbers matters; it can fail at its own level (smelting never does)
        RecipeDefinition recipe = Book.All.Where(r => !Book.NeedsTool(r) && r.Drawing.Length == 0 && Book.Chance(r, r.SkillLevel, 0) is > 0 and < 100).OrderBy(r => r.SkillLevel).First();
        On(maker, s =>
        {
            s.GrantSkill(recipe.Category, recipe.SkillLevel);
            foreach (RecipeIngredient i in recipe.Ingredients) Assert.True(s.GiveItem(i.Name, i.Amount * 8));
            s.Character.SkillExperience[recipe.Category] = 0;
            return true;
        });
        JsonElement told = await AskAsync(maker, recipe.Name);
        Assert.Equal("", told.GetProperty("Refusal").GetString());
        Assert.Equal(On(maker, s => s.CraftChance(recipe)), told.GetProperty("Chance").GetInt32());
        Assert.InRange(told.GetProperty("Chance").GetInt32(), 1, 99);
        long exp = told.GetProperty("Exp").GetInt64(), failExp = told.GetProperty("FailExp").GetInt64();
        Assert.True(exp > 0 && failExp > 0 && failExp < exp);
        for (int i = 0; i < 6; i++)
        {
            (long Exp, int Level, int Sp, int[] Have, int Made) before = On(maker, s =>
            {
                s.SetSp(s.MaxSp);
                s.Character.SkillExperience[recipe.Category] = 0;
                return (0L, s.SkillLevel(recipe.Category), s.Sp, recipe.Ingredients.Select(m => Carried(s, m.Name)).ToArray(), Carried(s, recipe.Name));
            });
            if (before.Level != recipe.SkillLevel) break; // learnt more by it: the numbers told are of the level before
            Forget(maker);
            client.Command("MakingItem " + recipe.Name);
            Assert.Equal("MakingItemTimer " + told.GetProperty("Ms").GetInt32(), await HearAsync(maker, "MakingItemTimer"));
            Assert.True(await client.PumpUntilAsync(() => { lock (maker.Scripts) return maker.Scripts.Any(t => t.StartsWith("MakingItemOK", StringComparison.Ordinal) || t.StartsWith("MakingItemFailed", StringComparison.Ordinal)); }, TimeSpan.FromSeconds(20)), "the work did not end");
            bool failed;
            lock (maker.Scripts) failed = maker.Scripts.Any(t => t.StartsWith("MakingItemFailed", StringComparison.Ordinal));
            Assert.Equal("scCraftExp " + (failed ? failExp : exp), await HearAsync(maker, "scCraftExp"));
            On(maker, s =>
            {
                if (s.SkillLevel(recipe.Category) == before.Level) Assert.Equal(failed ? failExp : exp, s.Character.SkillExperience[recipe.Category]);
                Assert.InRange(before.Sp - s.Sp, told.GetProperty("Sp").GetInt32() - 2, told.GetProperty("Sp").GetInt32()); // he recovers a little meanwhile
                int loss = failed ? told.GetProperty("Loss").GetInt32() : 100;
                for (int m = 0; m < before.Have.Length; m++)
                    Assert.Equal(recipe.Ingredients[m].Amount * loss / 100, before.Have[m] - Carried(s, recipe.Ingredients[m].Name));
                Assert.Equal(failed ? 0 : recipe.Amount, Carried(s, recipe.Name) - before.Made);
                return true;
            });
        }
    }

    [Client070InstallFact]
    public async Task The_reason_shown_is_the_reason_of_the_refusal()
    {
        Maker maker = await JoinAsync("itworkshopwhy");
        using GameClient client = maker.Client;
        RecipeDefinition recipe = Book.All.Where(r => r.Category == "SKILL_FOUNDRY" && r.Drawing.Length > 0 && r.SkillLevel > 1 && Book.NeedsTool(r)).OrderBy(r => r.SkillLevel).First();
        async Task Refused(string code)
        {
            Assert.Equal(code, (await AskAsync(maker, recipe.Name)).GetProperty("Refusal").GetString());
            client.Command("MakingItem " + recipe.Name);
            Assert.Equal("scCraftEnd " + code, await HearAsync(maker, "scCraftEnd"));
        }
        // a client that never opened the window (the original) is not sent its words
        client.Command("MakingItem " + recipe.Name);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        lock (maker.Scripts) Assert.DoesNotContain(maker.Scripts, t => t.StartsWith("scCraft", StringComparison.Ordinal));

        await Refused("skill");
        On(maker, s => { s.GrantSkill(recipe.Category, recipe.SkillLevel); s.Character.Drawings.Remove(recipe.Drawing); return true; });
        await Refused("drawing");
        JsonElement unknown = await AskAsync(maker, recipe.Name);
        Assert.False(unknown.GetProperty("Known").GetBoolean());
        Assert.Equal(recipe.Drawing, unknown.GetProperty("Drawing").GetString());
        On(maker, s => { s.Character.Drawings.Add(recipe.Drawing); return true; });
        await Refused("tool");
        Assert.Equal("none", (await AskAsync(maker, recipe.Name)).GetProperty("Tool").GetString());
    }

    [Client070InstallFact]
    public async Task A_material_in_the_storage_is_told_apart_and_does_not_count()
    {
        Maker maker = await JoinAsync("itworkshopstore");
        using GameClient client = maker.Client;
        RecipeDefinition recipe = Book.All.Where(r => r.Category == "SKILL_LUMBER" && r.Drawing.Length == 0).OrderBy(r => r.SkillLevel).First();
        RecipeIngredient wood = recipe.Ingredients[0];
        On(maker, s =>
        {
            s.GrantSkill(recipe.Category, Math.Max(1, recipe.SkillLevel));
            s.Character.Warehouse[1] = new ItemStack { Name = wood.Name, Amount = 8 };
            return true;
        });
        JsonElement told = await AskAsync(maker, recipe.Name);
        Assert.Equal(8, told.GetProperty("Materials").EnumerateArray().First().GetProperty("Store").GetInt32());
        Assert.Equal("material", told.GetProperty("Refusal").GetString());
    }

    [Client070InstallFact]
    public async Task The_merchant_named_is_the_nearest_one()
    {
        CodexBook? book = null;
        for (int i = 0; i < 600 && (book = CodexBook.Of(fixture.Server!.Context)) == null; i++) await Task.Delay(100);
        Assert.NotNull(book);
        int own = 0, sold = 0;
        foreach (string item in Book.All.SelectMany(r => r.Ingredients).Select(i => i.Name).Distinct())
        {
            WorkshopSource? shop = book!.WorkshopSources(item, Athens, 0, 0).Find(s => s.Kind == "sell");
            if (shop == null) continue;
            sold++;
            Assert.True(shop.Go!.Id > 0 && shop.Go.Scene > 0 && shop.Name.Length > 0 && shop.Place.Length > 0, item);
            bool here = Data.Npcs.Values.Any(n => n.Scene / 1000 == Athens / 1000 && n.Shop != null && n.Shop.Values.Any(shelf => shelf.Contains(item)));
            if (!here) continue;
            own++;
            Assert.True(shop.Go.Scene / 1000 == Athens / 1000, $"{Data.NameOf(item)}: sold in Athens, but {shop.Place} is named");
        }
        Assert.True(own > 0 && sold > own, $"{own} of {sold} in Athens");
        // Level 2 Cloth: nobody in Athens has it; from Athens a port of the eastern Mediterranean, not Oslo
        string cloth = Book.All.First(r => Data.NameOf(r.Name).Trim() == "Level 2 Cloth").Name;
        Assert.Equal("Alexandria", book!.WorkshopSources(cloth, Athens, 0, 0).Find(s => s.Kind == "sell")?.Place);
    }
}
