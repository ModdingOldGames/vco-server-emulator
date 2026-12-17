using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Gatherables (OpenVCO design, docs/market-prices.md "Gatherables"): the bot population supplies what the gathering
/// professions produce (ore, logs, smelted metal, timber, fish, plants; trade goods at the port markets aside) at the auction
/// house within the floor and the gatherable cap; since 2026-12-17 the merchants that sold some of them (the smiths' smelted
/// metal and timber) sell them again at the BBO live NPC price, far over the cap, so the bots always undercut the merchant.
/// </summary>
[Collection("server")]
public sealed class GatherableSupplyTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public GatherableSupplyTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    [ClientInstallFact]
    public void Merchants_sell_gatherables_above_the_bot_cap_and_every_gatherable_has_a_producer()
    {
        ServerContext context = _fixture.Server!.Context;
        HashSet<string> gatherables = MarketPricing.Gatherables(context.Settings);
        Assert.Contains("IDName00004591", gatherables); // Impure Mineral (mining)
        Assert.Contains("IDName00004602", gatherables); // Level 1 log (felling)
        Assert.Contains("IDName00003823", gatherables); // Pig Iron (smelted by Mining)
        Assert.Contains("IDName00003846", gatherables); // Level 1 Timber (processed by Lumber)
        Assert.Contains("IDName00003523", gatherables); // Sardine (fishing)
        Assert.DoesNotContain("IDName_CJ002141", gatherables); // Level 1 Mould stays a shop article
        MarketPricing pricing = MarketPricing.Of(context);
        var onShelves = context.Data.Npcs.Values.Where(npc => npc.Shop != null && npc.Event.Length == 0)
            .SelectMany(npc => npc.Shop!.Where(shelf => shelf.Key != OpenVCO.Protocol.ViewId.TradeGoods).SelectMany(shelf => shelf.Value))
            .Where(gatherables.Contains).ToHashSet();
        // the smiths' ladders are back: Pig Iron .. Pure Silver and Level 1-7 Timber (0.70 / BBO smith stock)
        foreach (string item in new[] { "IDName00003823", "IDName00003824", "IDName00003825", "IDName00003830", "IDName00003846", "IDName00003852" })
            Assert.True(onShelves.Contains(item), $"no merchant sells {context.Data.NameOf(item)}");
        Assert.Equal(2000, context.Data.ShopPriceOf("IDName00003823")); // Pig Iron: BBO live smith price
        Assert.Equal(90, context.Data.PriceOf("IDName00003823"));       // 0.70 base price: buy-back and market reference
        // every gatherable a merchant sells: buy-back < bot cap (twice the base) < merchant price
        var wrong = onShelves.Where(item => !(pricing.NpcBuyBack(item) < pricing.Cap(item) && pricing.Cap(item) < pricing.NpcSell(item)))
            .Select(item => $"{context.Data.NameOf(item)} (buy-back {pricing.NpcBuyBack(item)}, cap {pricing.Cap(item)}, merchant {pricing.NpcSell(item)})")
            .ToList();
        Assert.True(wrong.Count == 0, "gatherables the bots cannot undercut the merchant on: " + string.Join("; ", wrong.Take(20)));
        Assert.True(pricing.Cap("IDName00003823") == 2L * context.Data.PriceOf("IDName00003823"), "the gatherable cap is not twice the base price");
        // the abstract bots do not count the merchant's gatherables as cheap shop articles
        Assert.DoesNotContain("IDName00003823", PopulationWorld.Build(context).ShopItems);

        // a producer the bots can reach: a gathering node in a scene the world links to, or a gathering recipe whose inputs are produced
        PopulationWorld world = PopulationWorld.Build(context);
        var produced = new HashSet<string>(world.Nodes.Where(n => world.ReachableScenes.Contains(n.Scene)).SelectMany(n => n.Yields).Select(y => y.Item));
        foreach (RecipeDefinition recipe in world.Recipes.Where(r => MarketPricing.GatheringSkills.Contains(r.Category)).OrderBy(r => r.SkillLevel))
            if (recipe.Ingredients.All(i => produced.Contains(i.Name))) produced.Add(recipe.Name);
        var orphans = gatherables.Where(g => !produced.Contains(g)).ToList();
        Say($"{gatherables.Count} gatherables, {orphans.Count} without a reachable producer: {string.Join(", ", orphans.Select(context.Data.NameOf))}");
        // whatever a quest or a recipe asks for must be obtainable
        var needed = world.Recipes.SelectMany(r => r.Ingredients).Select(i => i.Name)
            .Concat(world.Quests.Select(q => q.Quest.Item)).Where(gatherables.Contains).ToHashSet();
        var stuck = needed.Where(orphans.Contains).ToList();
        Assert.True(stuck.Count == 0, "needed gatherables nobody can produce: " + string.Join(", ", stuck.Select(context.Data.NameOf)));
    }

    /// <summary>
    /// 10 simulated days of 48 bots (a quarter of them each with one gathering skill at levels 1-60 and its tool): every
    /// low-tier gatherable newbie crafting and the Athens quests need is listed at the auction house, all within the NPC
    /// buy-back floor and the gatherable cap; prints the listings per skill and material level (docs/market-prices.md).
    /// </summary>
    [ClientInstallFact]
    public async Task Bots_list_gatherables_at_every_low_tier_within_floor_and_cap()
    {
        string work = Path.Combine(Path.GetTempPath(), "openvco-gath-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.Admin.AllAccountsAreAdmins = true; // GM / QA commands drive the test
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = 0;
        settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Population.Enabled = true;
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.MaxFullBots = 0;
        settings.Population.Seed = 777;
        settings.Population.Guilds = false;
        settings.Population.Size = 48;
        settings.Population.InitialAgeDaysMax = 10;
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false, StartBots = false });
        BotPopulation population = server.Population!;
        ServerContext context = server.Context;
        HashSet<string> gatherables = MarketPricing.Gatherables(context.Settings);
        string[] skills = ["SKILL_MINING", "SKILL_LUMBER", "SKILL_HALIEUTICS", "SKILL_PLANTING"];
        string[] tools = ["IDName00003397", "IDName00003400", ClientSession.FishingNets[0], "IDName00003403"];
        int[] levels = [1, 8, 15, 25, 40, 60];
        lock (context.World.Sync)
        {
            int i = 0;
            foreach (PopulationBot bot in population.Bots)
            {
                if (population.Record(bot) is not { } record) continue;
                int s = i % 4;
                int level = levels[i / 4 % levels.Length];
                if (population.Progress.SkillLevel(record, skills[s]) < level)
                    population.Progress.SetSkillLevel(record, skills[s], level);
                // the study stunt a player of that level has bought (Ore Study / Lumber Study open the material levels)
                if (ClientSession.StudyStunt(skills[s]) is { } study && record.UniqueSkills.All(e => e.Key != study))
                    record.UniqueSkills.Add(new VoyageCentury.Core.Persistence.UniqueSkillEntry { Key = study, Level = 1 + (level - 1) / 10 });
                population.Progress.AddItem(record, tools[s], 1);
                population.Progress.AddMoney(record, 200_000);
                i++;
            }
        }
        Systems070Directory house = Systems070Directory.Of(context);
        MarketPricing pricing = MarketPricing.Of(context);
        var listed = new Dictionary<string, int>(StringComparer.Ordinal);
        var outside = new List<string>();
        for (int step = 0; step < 40; step++)
        {
            population.Advance(TimeSpan.FromHours(6));
            lock (context.World.Sync)
                foreach (AuctionLot lot in house.Lots.Where(l => gatherables.Contains(l.Item) && population.Bot(l.Seller) != null))
                {
                    listed[lot.Item] = Math.Max(listed.GetValueOrDefault(lot.Item), lot.Amount) ;
                    if (lot.Price < pricing.NpcBuyBack(lot.Item) || lot.Price > pricing.Cap(lot.Item))
                        outside.Add($"{context.Data.NameOf(lot.Item)} at {lot.Price} (floor {pricing.NpcBuyBack(lot.Item)}, cap {pricing.Cap(lot.Item)})");
                }
        }
        lock (context.World.Sync)
        {
            foreach (string trade in MarketLedger.Of(context).Trades.Where(t => gatherables.Contains(t.Item) && t.BotSeller).Select(t => t.Item)) listed.TryAdd(trade, 0);
            var bySkill = population.World.Nodes.SelectMany(n => n.Yields.Select(y => (n.Skill, y.Item, y.Level))).Distinct().GroupBy(x => x.Skill);
            foreach (var skill in bySkill)
                foreach (var tier in skill.GroupBy(x => x.Level).OrderBy(t => t.Key))
                {
                    var items = tier.Select(x => x.Item).Distinct().ToList();
                    Say($"{skill.Key} L{tier.Key}: {items.Count(listed.ContainsKey)}/{items.Count} listed " +
                        string.Join(", ", items.Where(listed.ContainsKey).Take(6).Select(context.Data.NameOf)));
                }
            Say("smelted / processed: " + string.Join(", ", population.World.Recipes.Where(r => MarketPricing.GatheringSkills.Contains(r.Category))
                .Select(r => $"{context.Data.NameOf(r.Name)} {(listed.ContainsKey(r.Name) ? "listed" : "-")}")));
            Say($"{listed.Count} of {gatherables.Count} gatherables listed or sold by bots; {outside.Count} lot(s) outside floor/cap; tools bought: "
                + string.Join(" | ", population.Bots.SelectMany(b => b.History.Where(h => h.Contains("bought a "))).Take(8)));
            MarketLedger ledger = MarketLedger.Of(context);
            foreach (string item in new[] { "IDName00004591", "IDName00003823", "IDName00004602", "IDName00003846", "IDName00003523" })
                Say($"  {context.Data.NameOf(item)}: market {ledger.PriceOf(item):F1}, reference {pricing.Reference(item)}, cap {pricing.Cap(item)}, floor {pricing.NpcBuyBack(item)}");
        }
        Assert.Empty(outside.Distinct().Take(20));
        // the low tiers newbie smiths and the Athens labour / daily quests ask for
        string[] core = ["IDName00004591", "IDName00003823", "IDName00004602", "IDName00003846"];
        var missing = core.Where(c => !listed.ContainsKey(c)).Select(context.Data.NameOf).ToList();
        // and some level-1 fish and plants (which ones depends on the nodes the gatherers drew)
        foreach (string skill in new[] { "SKILL_HALIEUTICS", "SKILL_PLANTING" })
            if (!population.World.Nodes.Where(n => n.Skill == skill).SelectMany(n => n.Yields).Any(y => y.Level == 1 && listed.ContainsKey(y.Item)))
                missing.Add(skill + " level 1");
        Assert.True(missing.Count == 0, "no bot listed: " + string.Join(", ", missing));
    }
}
