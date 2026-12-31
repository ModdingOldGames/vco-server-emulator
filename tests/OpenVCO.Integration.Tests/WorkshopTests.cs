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

    /// <summary>The window tells before the work how likely a better piece is and how good it can get, and the work keeps to it.</summary>
    [Client070InstallFact]
    public async Task The_window_tells_the_chance_of_a_better_piece_and_it_rises_with_the_skill()
    {
        const string gun = "IDName00003559"; // High-Level Musket: attack 105, recipe level 57
        Maker maker = await JoinAsync("itworkshopfine");
        using GameClient client = maker.Client;
        int level = Book.ByName[gun].SkillLevel;
        var told = new List<(int Chance, int Most)>();
        foreach (int lead in new[] { 0, 10, 40 })
        {
            On(maker, s => { s.GrantSkill("SKILL_FOUNDRY", level + lead); return true; });
            JsonElement answer = await AskAsync(maker, gun);
            told.Add((answer.GetProperty("Fine").GetInt32(), answer.GetProperty("FineMost").GetInt32()));
        }
        FineWorkRules rules = fixture.Server!.Context.Data.Rules.Economy.FineWork;
        Assert.Equal([(5, 2), (rules.Chance(level + 10, level), rules.Most(105, level + 10, level)), (rules.Chance(level + 40, level), rules.Most(105, level + 40, level))], told);
        Assert.True(told[0].Chance < told[1].Chance && told[1].Chance < told[2].Chance && told[1].Most < told[2].Most, string.Join(" ", told));
        JsonElement bar = await AskAsync(maker, "IDName00003823"); // Pig Iron has no such points
        Assert.Equal((0, 0), (bar.GetProperty("Fine").GetInt32(), bar.GetProperty("FineMost").GetInt32()));
    }

    /// <summary>The better kinds of the plain weapons ask for the skill of their recipe since 2026-12-29. Whoever wears one with less
    /// keeps wearing it, also after the next login; only putting it on again asks.</summary>
    [Client070InstallFact]
    public async Task A_worn_better_weapon_stays_worn_when_its_needed_skill_has_risen()
    {
        const string blade = "IDName00000415"; // High-Level Katana, 61 before, 67 now
        Assert.Equal((116, 67), (ItemCatalog.Number(blade, "AddAT"), ItemCatalog.Number(blade, "NeedSkillLevel")));
        int slot = 0;
        Maker maker = await JoinAsync("itworkshopblade");
        using (GameClient client = maker.Client)
        {
            On(maker, s =>
            {
                s.Character.AdvancedSkills.Add("SKILL_FALCHION"); // promoted: no cap at 31
                s.GrantSkill("SKILL_FALCHION", 67);
                Assert.True(s.GiveItem(blade, 1));
                s.MoveGear(ViewId.BagEquip, s.Bags[ViewId.BagEquip].First(p => p.Value.Name == blade).Key);
                slot = s.Bags[ViewId.Equipped].First(p => p.Value.Name == blade).Key;
                s.GrantSkill("SKILL_FALCHION", 61);
                s.Save();
                return true;
            });
        }
        ServerContext context = fixture.Server!.Context;
        for (int i = 0; i < 100; i++)
        {
            lock (context.World.Sync) if (context.World.FindPlayer(maker.Name) == null) break;
            await Task.Delay(50);
        }
        maker = await JoinAsync("itworkshopblade");
        using GameClient again = maker.Client;
        On(maker, s =>
        {
            Assert.Equal(61, s.SkillLevel("SKILL_FALCHION"));
            Assert.Equal(blade, s.Bags[ViewId.Equipped][slot].Name);
            s.MoveGear(ViewId.Equipped, slot);
            int bag = s.Bags[ViewId.BagEquip].First(p => p.Value.Name == blade).Key;
            s.MoveGear(ViewId.BagEquip, bag);
            Assert.Equal(blade, s.Bags[ViewId.BagEquip][bag].Name);
            return true;
        });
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

    /// <summary>CRAFT-01 (2026-12-28): no work while fighting, gathering or walking, and the other way round; what is broken off costs nothing.</summary>
    [Client070InstallFact]
    public async Task Beginning_something_else_breaks_the_work_off_without_loss()
    {
        Maker maker = await JoinAsync("itworkshopbreak");
        using GameClient client = maker.Client;
        RecipeDefinition recipe = Book.All.Where(r => !Book.NeedsTool(r) && r.Drawing.Length == 0 && Book.Chance(r, r.SkillLevel, 0) > 0).OrderBy(r => r.SkillLevel).First();
        On(maker, s =>
        {
            s.GrantSkill(recipe.Category, recipe.SkillLevel);
            foreach (RecipeIngredient i in recipe.Ingredients) Assert.True(s.GiveItem(i.Name, i.Amount * 5));
            return true;
        });
        await AskAsync(maker, recipe.Name);
        int[] Have() => On(maker, s => recipe.Ingredients.Select(m => Carried(s, m.Name)).ToArray());
        int[] before = Have();
        async Task BegunAsync()
        {
            Forget(maker);
            client.Command("MakingItem " + recipe.Name);
            await HearAsync(maker, "MakingItemTimer");
        }
        // walking off, by the player's own click
        await BegunAsync();
        (float x, float z) = On(maker, s => s.Mover!.Now());
        client.MoveTo(x + 3, z);
        Assert.Equal("scCraftEnd busy", await HearAsync(maker, "scCraftEnd"));
        Assert.True(await client.PumpUntilAsync(() => On(maker, s => s.Mover!.SecondsLeft <= 0f), Wait), "still walking");
        // a blow
        await BegunAsync();
        On(maker, s => { s.MarkInCombat(); return true; });
        Assert.Equal("scCraftEnd fight", await HearAsync(maker, "scCraftEnd"));
        // and in the fight nothing is begun
        Forget(maker);
        client.Command("MakingItem " + recipe.Name);
        Assert.Equal("scCraftEnd fight", await HearAsync(maker, "scCraftEnd"));
        lock (maker.Scripts) Assert.DoesNotContain(maker.Scripts, t => t.StartsWith("MakingItemTimer", StringComparison.Ordinal));
        Assert.Equal(before, Have());
        // when it is over he works again: one piece, once, whatever the timers of the broken ones still do
        Assert.True(await client.PumpUntilAsync(() => On(maker, s => !s.InCombat), TimeSpan.FromSeconds(20)), "the fight does not end");
        await BegunAsync();
        Assert.True(await client.PumpUntilAsync(() => { lock (maker.Scripts) return maker.Scripts.Any(t => t.StartsWith("scCraftExp", StringComparison.Ordinal)); }, TimeSpan.FromSeconds(20)), "the work did not end");
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2));
        lock (maker.Scripts) Assert.Single(maker.Scripts, t => t.StartsWith("scCraftExp", StringComparison.Ordinal));
    }

    /// <summary>Making something ends the gathering at once, at the vein and a step away from it, and what was left of the stroke waits
    /// behind the piece: the two never run side by side, and gathering alone is as quick as ever (2026-12-29).</summary>
    [Client070InstallFact]
    public async Task Making_something_ends_the_gathering_and_the_two_never_overlap()
    {
        const int suburb = 1024999;
        Maker maker = await JoinAsync("itworkshopvein");
        using GameClient client = maker.Client;
        RecipeDefinition recipe = Book.All.Where(r => !Book.NeedsTool(r) && r.Drawing.Length == 0 && Book.Chance(r, r.SkillLevel, 0) > 0).OrderBy(r => r.SkillLevel).First();
        client.Say("/go " + suburb);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == suburb && client.World.Self.MoveCount > 0, Wait), "not in the suburb");
        GatherSpot vein = On(maker, s =>
        {
            GatherSpot found = s.GatherSpots.First(p => p.Node.Scene == suburb && p.Node.Skill == "SKILL_MINING");
            s.GrantSkill("SKILL_MINING", 5);
            s.GrantSkill(recipe.Category, Math.Max(recipe.SkillLevel, 5));
            s.Bags[ViewId.Equipped][1] = new ItemStack { Name = found.Node.Tools[0], Amount = 1 };
            foreach (RecipeIngredient i in recipe.Ingredients) Assert.True(s.GiveItem(i.Name, i.Amount * 9));
            return found;
        });
        client.Say("/heal");
        client.Say(FormattableString.Invariant($"/tp {vein.X} {vein.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        await AskAsync(maker, recipe.Name);
        System.Reflection.FieldInfo next = typeof(ClientSession).GetField("_nextGatherAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        long Next() => On(maker, s => (long)next.GetValue(s)!);
        int interval = GameplayData.For(fixture.Server!.Settings).Gathering.Interval("SKILL_MINING");
        async Task StrokeAsync()
        {
            // he puts the pick down first: a click on the vein goes on by itself and takes the next stroke the moment it is due, so nobody
            // would ever see the last one ended; and its rest may be a whole stroke
            On(maker, s => { s.StopAutoGather(); return true; });
            Assert.True(await client.PumpUntilAsync(() => GameClock.TickCount64 >= Next() && On(maker, s => s.Mover!.SecondsLeft <= 0f), TimeSpan.FromMilliseconds(interval) + Wait), "the last stroke does not end");
            long before = Next(), clicked = GameClock.TickCount64;
            client.Interact(vein.Id);
            Assert.True(await client.PumpUntilAsync(() => Next() > before, Wait), "no stroke");
            Assert.True(On(maker, s => s.Gathering));
            Assert.InRange(Next(), clicked + interval, GameClock.TickCount64 + interval); // gathering is no slower
        }
        async Task<int> MakeAsync()
        {
            Forget(maker);
            client.Command("MakingItem " + recipe.Name);
            int ms = int.Parse((await HearAsync(maker, "MakingItemTimer")).Split(' ')[1]);
            lock (maker.Scripts) Assert.DoesNotContain(maker.Scripts, t => t.StartsWith("scCraftEnd", StringComparison.Ordinal));
            Assert.False(On(maker, s => s.Gathering), "he still gathers");
            return ms;
        }
        // at the vein, in the middle of a stroke
        await StrokeAsync();
        long stroke = Next(), begun = GameClock.TickCount64;
        int time = await MakeAsync();
        Assert.Equal(stroke + time, Next());
        // the vein again: the piece is put aside, and only the time spent on it was added
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.Interact(vein.Id);
        Assert.Equal("scCraftEnd busy", await HearAsync(maker, "scCraftEnd"));
        Assert.InRange(Next(), stroke + 400, stroke + Math.Min(time, GameClock.TickCount64 - begun));
        // a step away: he makes at once, though the stroke would have gone on
        await StrokeAsync();
        stroke = Next();
        (float x, float z) = On(maker, s => s.Mover!.Now());
        client.MoveTo(x + 1, z);
        Assert.True(await client.PumpUntilAsync(() => On(maker, s => !s.Gathering && s.Mover!.SecondsLeft <= 0f && s.RouteLegsLeft == 0), Wait), "still walking");
        Assert.True(GameClock.TickCount64 < stroke, "the walk took longer than the stroke: the test proves nothing");
        time = await MakeAsync();
        Assert.Equal(stroke + time, Next());
        // the district's own command pays nothing meanwhile, and the piece is finished
        int sp = On(maker, s => s.Sp);
        client.Command("Gather");
        Assert.True(await client.PumpUntilAsync(() => { lock (maker.Scripts) return maker.Scripts.Any(t => t.StartsWith("scCraftExp", StringComparison.Ordinal)); }, TimeSpan.FromSeconds(20)), "the work did not end");
        Assert.True(On(maker, s => s.Sp) >= sp - Book.Rules.SpCost, "a stroke was paid during the work");
        Assert.InRange(Next(), stroke + time - 200, stroke + time);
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
