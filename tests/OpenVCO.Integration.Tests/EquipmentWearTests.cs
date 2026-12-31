using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Equipment wear as 0.70 keeps it (equip audit S4, S7, S8, S9): durability per copy (ItemStack.Wear) with old per-name
/// saves migrated, the weapon wearing on hits dealt and clothes and hats on hits taken, repairs and DFG for articles in the
/// item tab, and gathering tools worn in the weapon hand: the ActionSet follows the tool, gathering needs it worn, it wears a
/// point of DFG per attempt, cannot be repaired, and its tier caps the material level. Bots take the tool in hand to gather
/// and the weapon back to fight.
/// </summary>
[Collection("server")]
public sealed class EquipmentWearTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Sword = "IDName00000342";          // Old Cutlass
    private const string Clothes = "IDName00000643";
    private const string Hat = "IDName_XZB001091";

    /// <summary>A new copy's DFGMax (Generator.GearBboWiki070: 2009 wiki / BBO / class model; 100 before it).</summary>
    private static int Max(string item) => ItemCatalog.Number(item, "DFGMax");
    private const string InferiorPickaxe = "IDName00003397";
    private const string HighPickaxe = "IDName00003399";
    private const string InferiorAxe = "IDName00003400";

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public EquipmentWearTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private World World => _fixture.Server!.Context.World;

    private GameplayData Gameplay => GameplayData.For(_fixture.Server!.Settings);

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private async Task LeaveAsync(GameClient client)
    {
        string name = client.Options.Account;
        client.Dispose();
        var until = GameClock.UtcNow + Wait;
        while (GameClock.UtcNow < until)
        {
            lock (World.Sync)
                if (!World.Sessions.Any(s => s.Name == name)) return;
            await Task.Delay(100);
        }
        Assert.Fail($"{name} did not leave the world");
    }

    private ClientSession Session(GameClient client) => World.Sessions.First(s => s.Name == client.Options.Account);

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Session(client));
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static int ClientDfg(GameClient client, int view, int slot)
        => client.World.View(view) is { } v && v.Items.TryGetValue(slot, out var item) && item.TryGetValue("DFG", out object? dfg) ? Convert.ToInt32(dfg) : -1;

    /// <summary>A character whose saved record the action fills in before it enters the world.</summary>
    private async Task<GameClient> JoinWithAsync(string account, Action<CharacterRecord> prepare)
    {
        await LeaveAsync(await JoinAsync(account));
        CharacterRecord record = _fixture.Server!.Context.Accounts.FindCharacter(account)!;
        lock (World.Sync)
        {
            record.Items ??= [];
            record.Bags ??= [];
            foreach (int view in new[] { ViewId.BagEquip, ViewId.BagArticle, ViewId.Equipped, ViewId.Cargo }) record.Bags.TryAdd(view, []);
            record.Bags[ViewId.Equipped].Clear();
            prepare(record);
        }
        return await JoinAsync(account);
    }

    private static int FreeSlot(Dictionary<int, ItemStack> slots)
    {
        int slot = 1;
        while (slots.ContainsKey(slot)) slot++;
        return slot;
    }

    // S4 + S8: wear is kept per copy; the item tab shows and repairs it like the equipment tab.
    [ClientInstallFact]
    public async Task Each_copy_keeps_its_own_durability_and_a_repair_mends_only_that_copy()
    {
        int spare = 0, loose = 0;
        using GameClient client = await JoinWithAsync("itwearcopy", record =>
        {
            record.Bags![ViewId.Equipped][1] = new ItemStack { Name = Sword, Amount = 1, Wear = 30 };
            spare = FreeSlot(record.Bags[ViewId.BagEquip]);
            record.Bags[ViewId.BagEquip][spare] = new ItemStack { Name = Sword, Amount = 1 };
            loose = FreeSlot(record.Items!);
            record.Items![loose] = new ItemStack { Name = Sword, Amount = 1, Wear = 50 };
        });
        Assert.True(await client.PumpUntilAsync(() => ClientDfg(client, ViewId.Equipped, 1) == Max(Sword) - 30 && ClientDfg(client, ViewId.BagItems, loose) == Max(Sword) - 50, Wait),
            $"worn DFG not shown: worn {ClientDfg(client, ViewId.Equipped, 1)}, item tab {ClientDfg(client, ViewId.BagItems, loose)}");
        Assert.Equal(Max(Sword), ClientDfg(client, ViewId.BagEquip, spare));
        Assert.Equal((Max(Sword) - 30, Max(Sword), Max(Sword) - 50), OnServer(client, s => (ClientSession.Durability(s.Bags[ViewId.Equipped][1]),
            ClientSession.Durability(s.Bags[ViewId.BagEquip][spare]), ClientSession.Durability(s.Items[loose]))));

        // the weapon in hand wears; the spare copy does not
        ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
        double chance = yard.Rules.WearChance;
        try
        {
            yard.Rules.WearChance = 1;
            OnServer(client, s => { s.WearWeapon(); return 0; });
        }
        finally
        {
            yard.Rules.WearChance = chance;
        }
        Assert.Equal((31, 0), OnServer(client, s => (s.Bags[ViewId.Equipped][1].Wear, s.Bags[ViewId.BagEquip][spare].Wear)));

        // repairing the copy in the item tab mends that copy only
        OnServer(client, s =>
        {
            s.SetMoney(100000);
            s.OpenShop(new Dictionary<int, List<string>> { [ViewId.ShopEquip] = [Sword] });
            s.RepairItem(0, ViewId.BagItems, loose);
            return 0;
        });
        // an NPC repair takes RepairMaxLossPercent (5 %) of the 50 points mended off this copy's DFGMax for good: max -> max - 2
        Assert.True(await client.PumpUntilAsync(() => ClientDfg(client, ViewId.BagItems, loose) == Max(Sword) - 2, Wait), "the item-tab copy was not repaired");
        Assert.Equal((0, 2, 31, 0), OnServer(client, s => (s.Items[loose].Wear, s.Items[loose].MaxLoss, s.Bags[ViewId.Equipped][1].Wear, s.Bags[ViewId.Equipped][1].MaxLoss)));
        Assert.Equal(Max(Sword) - 2, OnServer(client, s => ClientSession.MaxDurability(s.Items[loose])));
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "repaired"), Wait), "no repair message"); // it follows the durability
    }

    // S4 migration (old per-name saves) and S9 (tools out of the ring cells).
    [ClientInstallFact]
    public async Task Old_per_name_wear_moves_onto_each_copy_and_tools_leave_the_ring_cells()
    {
        int loose = 0;
        using GameClient client = await JoinWithAsync("itwearlegacy", record =>
        {
            record.Wear = new Dictionary<string, int> { [Sword] = 40, [InferiorPickaxe] = 10 };
            loose = FreeSlot(record.Items!);
            record.Items![loose] = new ItemStack { Name = Sword, Amount = 1 };
            record.Bags![ViewId.Equipped][4] = new ItemStack { Name = InferiorPickaxe, Amount = 1 };
            record.Bags[ViewId.Equipped][5] = new ItemStack { Name = InferiorAxe, Amount = 1 };
        });
        var (swordWear, legacy, hand, ring, axeInBag, pickWear) = OnServer(client, s => (
            s.Items[loose].Wear,
            s.Character.Wear,
            s.Bags[ViewId.Equipped].GetValueOrDefault(1)?.Name,
            s.Bags[ViewId.Equipped].Keys.Where(k => k >= 4).ToList(),
            s.Bags[ViewId.BagEquip].Values.Concat(s.Items.Values).Any(i => i.Name == InferiorAxe),
            s.Bags[ViewId.Equipped].GetValueOrDefault(1)?.Wear ?? -1));
        Assert.Equal(40, swordWear);
        Assert.Null(legacy);
        Assert.Equal(InferiorPickaxe, hand);   // the free weapon hand takes the first tool
        Assert.Empty(ring);
        Assert.True(axeInBag, "the second tool did not go back to the bag");
        Assert.Equal(10, pickWear);            // the old use count is the tool's wear now
        Assert.True(await client.PumpUntilAsync(() => ClientDfg(client, ViewId.BagItems, loose) == Max(Sword) - 40, Wait), "migrated wear not shown");
    }

    private const string Badge = "EspRes000401";
    private const string OtherBadge = "EspRes000422";      // Thorned Amulet
    /// <summary>Another badge that asks for no skill.</summary>
    private static string PlainBadge => ItemCatalog.Names.First(n => n != Badge && ItemCatalog.Text(n, "GoodsType") == "Badge"
        && ItemCatalog.Text(n, "NeedSkill").Length == 0 && ItemCatalog.Text(n, "NeedAnySkill").Length == 0 && ItemCatalog.Number(n, "NeedRank") == 0 && ItemCatalog.NeedSex(n) == null);
    private const string Telescope = "IDName00004799";     // Pilot
    private const string InferiorVessel = "IDName00003685";
    private const string InferiorSewingKit = "IDName00003703";

    private static readonly string[] BadgeTools = [InferiorVessel, "IDName00003687", "IDName00003689", InferiorSewingKit, "IDName00003705", "IDName00003707"];

    // Up to rc12 vessels and sewing kits were worn in the weapon hand; an old save's copy moves with its wear.
    [ClientInstallFact]
    public async Task An_rc12_save_keeps_each_vessel_and_sewing_kit_when_they_leave_the_hand()
    {
        foreach (string where in new[] { "second badge slot", "bag", "warehouse" })
            foreach (string tool in BadgeTools)
            {
                using GameClient client = await JoinWithAsync($"itslot{where[..3].Trim()}{tool[^4..]}", record =>
                {
                    Dictionary<int, ItemStack> worn = record.Bags![ViewId.Equipped];
                    worn[1] = new ItemStack { Name = tool, Amount = 1, Wear = 17 };
                    worn[4] = new ItemStack { Name = Badge, Amount = 1 };
                    if (where == "second badge slot") return;
                    worn[9] = new ItemStack { Name = Telescope, Amount = 1 };
                    if (where != "warehouse") return;
                    for (int slot = 1; slot <= BagSpace.Capacity(record); slot++)
                    {
                        record.Items!.TryAdd(slot, new ItemStack { Name = Badge, Amount = 1 });
                        record.Bags[ViewId.BagEquip].TryAdd(slot, new ItemStack { Name = Badge, Amount = 1 });
                    }
                });
                var (hand, badge, second, bag, store) = OnServer(client, s => (
                    s.Bags[ViewId.Equipped].GetValueOrDefault(1)?.Name,
                    s.Bags[ViewId.Equipped].GetValueOrDefault(4),
                    s.Bags[ViewId.Equipped].GetValueOrDefault(9),
                    s.Bags[ViewId.BagEquip].Values.Concat(s.Items.Values).Where(i => i.Name == tool).ToList(),
                    s.Character.Warehouse.Values.Where(i => i.Name == tool).ToList()));
                Assert.Null(hand);
                Assert.Equal(Badge, badge?.Name);
                Assert.Equal(where == "second badge slot" ? tool : Telescope, second?.Name);
                List<ItemStack> copies = [.. bag, .. store];
                if (second?.Name == tool) copies.Add(second);
                Assert.Equal(17, Assert.Single(copies).Wear);
                Assert.Equal(where == "bag" ? 1 : 0, bag.Count);
                Assert.Equal(where == "warehouse" ? 1 : 0, store.Count);
                if (where == "warehouse") Assert.True(await client.PumpUntilAsync(() => Heard(client, "moved to your warehouse"), Wait), "the player was not told");
                await LeaveAsync(client);
            }
    }

    // The second badge cell (RoleEquip8): a vessel, sewing kit or telescope beside a badge, never two badges (owner 2026-12-25).
    [Fact]
    public void The_badge_cells_hold_one_badge_and_one_tool_or_telescope()
    {
        Assert.NotNull(_fixture.Server);
        ItemStack Of(string name) => new() { Name = name, Amount = 1 };
        Dictionary<int, ItemStack> worn = [];
        Assert.Equal(4, ClientSession.WearCell(worn, Badge));
        foreach (string aux in BadgeTools.Append(Telescope)) Assert.Equal(9, ClientSession.WearCell(worn, aux));
        worn[4] = Of(Badge);
        Assert.Equal(4, ClientSession.WearCell(worn, OtherBadge));
        Assert.Equal(9, ClientSession.WearCell(worn, Telescope));
        // both taken: a badge replaces the badge, a tool the telescope, never the badge
        worn[9] = Of(Telescope);
        Assert.Equal((4, 9), (ClientSession.WearCell(worn, OtherBadge), ClientSession.WearCell(worn, InferiorVessel)));
        // without a badge a tool and a telescope can be worn together, one of each kind
        worn[4] = Of(InferiorVessel);
        Assert.Equal((4, 9), (ClientSession.WearCell(worn, "IDName00003689"), ClientSession.WearCell(worn, "IDName00004800")));
        Assert.False(ClientSession.MovesAside(worn, Badge));
        worn.Remove(9);
        Assert.True(ClientSession.MovesAside(worn, Badge));
        // every article for the paperdoll has a cell of its own: nothing ends up in the outfit's cell 8
        foreach (string name in ItemCatalog.Names.Where(n => ItemCatalog.Text(n, "GoodsType") is "Badge" or "Telescope" or "Ring" or "Necklace"))
            Assert.DoesNotContain(ClientSession.WearCell(new Dictionary<int, ItemStack>(), name), new[] { 0, 8 });
    }

    // Before, a second badge and a telescope landed in the outfit's cell 8 and both badges counted.
    [ClientInstallFact]
    public async Task An_older_save_with_two_badges_or_a_telescope_in_cell_8_is_put_right()
    {
        using (GameClient client = await JoinWithAsync("ittwobadges", record =>
        {
            record.Bags![ViewId.Equipped][4] = new ItemStack { Name = Badge, Amount = 1 };
            record.Bags[ViewId.Equipped][8] = new ItemStack { Name = OtherBadge, Amount = 1 };
        }))
        {
            Assert.Equal([(4, Badge)], WornBy(client));
            Assert.Equal(1, OnServer(client, s => s.Bags[ViewId.BagEquip].Values.Concat(s.Items.Values).Count(i => i.Name == OtherBadge)));
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "Thorned Amulet was moved to your bag"), Wait), "the player was not told where the badge went");
            lock (_notices[client]) Assert.Single(_notices[client], n => n.Contains("only one badge at a time"));
            await LeaveAsync(client);
        }
        using (GameClient client = await JoinWithAsync("itscopecell", record =>
        {
            record.Bags![ViewId.Equipped][4] = new ItemStack { Name = InferiorVessel, Amount = 1 };
            record.Bags[ViewId.Equipped][8] = new ItemStack { Name = OtherBadge, Amount = 1 };
        }))
        {
            Assert.Equal([(4, OtherBadge), (9, InferiorVessel)], WornBy(client));
            Assert.False(Heard(client, "was moved to your"));
            await LeaveAsync(client);
        }
        using GameClient last = await JoinWithAsync("itscopecell2", record =>
        {
            record.Bags![ViewId.Equipped][4] = new ItemStack { Name = Badge, Amount = 1 };
            record.Bags[ViewId.Equipped][8] = new ItemStack { Name = Telescope, Amount = 1 };
        });
        Assert.Equal([(4, Badge), (9, Telescope)], WornBy(last));
    }

    private List<(int, string)> WornBy(GameClient client)
        => OnServer(client, s => s.Bags[ViewId.Equipped].Where(p => p.Key is 4 or 8 or 9).OrderBy(p => p.Key).Select(p => (p.Key, p.Value.Name)).ToList());

    // Vessel and sewing kit lie beside the badge and leave the weapon in the hand (BBO: vessels ArmType 6, hammers 1).
    [ClientInstallFact]
    public async Task A_vessel_or_sewing_kit_goes_beside_the_badge_and_the_weapon_stays_in_the_hand()
    {
        using GameClient client = await JoinWithAsync("itbadgetool", record =>
        {
            record.Bags![ViewId.Equipped][1] = new ItemStack { Name = Sword, Amount = 1 };
            record.Bags[ViewId.Equipped][4] = new ItemStack { Name = Badge, Amount = 1 };
            record.Items![FreeSlot(record.Items)] = new ItemStack { Name = PlainBadge, Amount = 1 };
            foreach (string tool in new[] { InferiorVessel, InferiorSewingKit })
                record.Items![FreeSlot(record.Items)] = new ItemStack { Name = tool, Amount = 1 };
        });
        client.Say("/skill sword 5");
        client.Say("/skill alchemy 3");
        client.Say("/skill sewing 3");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Sewing is now level"), Wait), "no /skill answer");
        List<(int, string)> Worn() => OnServer(client, s => s.Bags[ViewId.Equipped].OrderBy(p => p.Key).Select(p => (p.Key, p.Value.Name)).ToList());
        void Wear(string item) => OnServer(client, s =>
        {
            foreach (int view in new[] { ViewId.BagItems, ViewId.BagEquip })
            {
                int slot = (view == ViewId.BagItems ? s.Items : s.Bags[view]).FirstOrDefault(p => p.Value.Name == item).Key;
                if (slot != 0) return s.MoveGear(view, slot);
            }
            throw new InvalidOperationException(item + " is not in the bag");
        });
        int blade = OnServer(client, s => WornLook.Of(s.Character).RightHand);
        foreach (string tool in new[] { InferiorVessel, InferiorSewingKit, InferiorVessel })
        {
            Wear(tool);
            Assert.Equal([(1, Sword), (4, Badge), (9, tool)], Worn());
            Assert.Equal((0, blade), OnServer(client, s => (WornLook.Of(s.Character).LeftHand, WornLook.Of(s.Character).RightHand)));
        }
        // a second badge takes the first one's place
        Wear(PlainBadge);
        Assert.Equal([(1, Sword), (4, PlainBadge), (9, InferiorVessel)], Worn());
        // alone in the first cell (an older save), the tool makes room for a badge
        OnServer(client, s => { s.MoveGear(ViewId.Equipped, 4); Dictionary<int, ItemStack> w = s.Bags[ViewId.Equipped]; w[4] = w[9]; return w.Remove(9); });
        Wear(Badge);
        Assert.Equal([(1, Sword), (4, Badge), (9, InferiorVessel)], Worn());
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.Equipped)?.Items.GetValueOrDefault(9)?.GetValueOrDefault("Name") as string == InferiorVessel, Wait), "the client does not show the tool in the second cell");
        OnServer(client, s => s.MoveGear(ViewId.Equipped, 9));
        // a compose asks for the badge slot, then wears the vessel, not the sword
        RecipeDefinition potion = RecipeBook.For(_fixture.Server!.Settings).All.Where(r => r.Category == "SKILL_ALCHEMY").OrderBy(r => r.SkillLevel).First();
        OnServer(client, s =>
        {
            if (potion.Drawing.Length > 0) s.Character.Drawings.Add(potion.Drawing);
            foreach (RecipeIngredient need in potion.Ingredients) Assert.True(s.GiveItem(need.Name, need.Amount));
            s.SetSp(s.MaxSp);
            return 0;
        });
        client.Command("MakingItem " + potion.Name);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "in the badge slot"), Wait), "composed without the vessel worn");
        Wear(InferiorVessel);
        client.Command("MakingItem " + potion.Name);
        Assert.True(await client.PumpUntilAsync(() => OnServer(client, s => s.Bags[ViewId.Equipped][9].Wear) == 1, TimeSpan.FromSeconds(20)), "the vessel did not wear");
        Assert.Equal(0, OnServer(client, s => s.Bags[ViewId.Equipped][1].Wear));
    }

    // S7: the weapon wears on hits dealt, the clothes and the hat on hits taken.
    [ClientInstallFact]
    public async Task Weapon_wears_on_hits_dealt_and_clothes_and_hat_on_hits_taken()
    {
        using GameClient client = await JoinWithAsync("itwearhits", record =>
        {
            record.Bags![ViewId.Equipped][1] = new ItemStack { Name = Sword, Amount = 1 };
            record.Bags[ViewId.Equipped][2] = new ItemStack { Name = Clothes, Amount = 1 };
            record.Bags[ViewId.Equipped][3] = new ItemStack { Name = Hat, Amount = 1 };
        });
        ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
        double chance = yard.Rules.WearChance;
        try
        {
            yard.Rules.WearChance = 1;
            Assert.Equal((1, 0, 0), OnServer(client, s =>
            {
                s.WearWeapon();
                Dictionary<int, ItemStack> worn = s.Bags[ViewId.Equipped];
                return (worn[1].Wear, worn[2].Wear, worn[3].Wear);
            }));
            Assert.Equal((1, 1, 1), OnServer(client, s =>
            {
                s.WearArmour();
                Dictionary<int, ItemStack> worn = s.Bags[ViewId.Equipped];
                return (worn[1].Wear, worn[2].Wear, worn[3].Wear);
            }));
        }
        finally
        {
            yard.Rules.WearChance = chance;
        }
        Assert.True(await client.PumpUntilAsync(() => ClientDfg(client, ViewId.Equipped, 2) == Max(Clothes) - 1, Wait), "the clothes' DFG was not sent");
    }

    // S9: tools are worn in the weapon hand (swapping the weapon out), the ActionSet follows them, gathering needs one worn,
    // each attempt wears it, it cannot be repaired, and its tier caps the material level.
    [ClientInstallFact]
    public async Task Gathering_tools_are_worn_in_the_weapon_hand_wear_per_attempt_and_cap_the_material_level()
    {
        using GameClient client = await JoinWithAsync("itweartool", record =>
        {
            record.Bags![ViewId.Equipped][1] = new ItemStack { Name = Sword, Amount = 1 };
            record.Items![FreeSlot(record.Items)] = new ItemStack { Name = InferiorPickaxe, Amount = 1 };
        });
        client.Say("/skill mining 80");
        client.Say("/skill sword 5");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Mining is now level"), Wait), "no /skill answer");
        // A mining node with ores above level 3 (Athens's suburb yields levels 1-3 only since the world research).
        ResourceNode node = Gameplay.Nodes.Where(n => n.Skill == "SKILL_MINING" && n.Yields.Any(y => y.Level > 3)).OrderBy(n => n.Scene == 1024999 ? 0 : 1).First();
        HashSet<string> high = node.Yields.Where(y => y.Level > 3).Select(y => y.Item).ToHashSet();
        Assert.NotEmpty(high);
        GatheringRules rules = Gameplay.Gathering;
        (int cooldown, int sp) = (rules.CooldownMilliseconds, rules.SpCost);
        try
        {
            rules.CooldownMilliseconds = 0;
            rules.SpCost = 0;
            // carried, not worn: no gathering, no pick stance
            Assert.Equal(4, OnServer(client, s => s.Properties.Int("ActionSet", 0)));
            OnServer(client, s => { s.TryGatherAt(node); return 0; });
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "Equip your"), Wait), "gathering with the tool in the bag was not refused");

            // a right-click on the tool puts it in the weapon hand; the sword goes to the tool's bag slot
            int slot = OnServer(client, s => s.Items.First(p => p.Value.Name == InferiorPickaxe).Key);
            client.Command(TextCommands.Select(ViewId.BagItems, 2, slot));
            Assert.True(await client.PumpUntilAsync(() => OnServer(client, s => s.Bags[ViewId.Equipped].GetValueOrDefault(1)?.Name) == InferiorPickaxe, Wait), "the pickaxe was not worn");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == 3, Wait), "the pick stance did not follow the worn pickaxe");
            Assert.Equal((Sword, "SKILL_AXE"), OnServer(client, s => (s.Items.GetValueOrDefault(slot)?.Name, s.FightingSkill())));

            // 40 attempts: 40 points of wear, nothing above material level 3
            OnServer(client, s =>
            {
                for (int i = 0; i < 40; i++) s.TryGatherAt(node);
                return 0;
            });
            Assert.Equal(40, OnServer(client, s => s.Bags[ViewId.Equipped][1].Wear));
            Assert.False(OnServer(client, s => s.Items.Values.Concat(s.Bags[ViewId.BagArticle].Values).Any(i => high.Contains(i.Name))), "an Inferior Pickaxe reached a level above 3");
            Assert.True(await client.PumpUntilAsync(() => ClientDfg(client, ViewId.Equipped, 1) == 210, Wait), "the tool's DFG was not sent");   // DFGMax 250 (BBO live tooltip)

            // unrepairable
            OnServer(client, s =>
            {
                s.SetMoney(100000);
                s.OpenShop(new Dictionary<int, List<string>> { [ViewId.ShopEquip] = [Sword] });
                s.RepairItem(0, ViewId.Equipped, 1);
                s.CloseShop();
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "unrepairable"), Wait), "the tool was repaired");
            Assert.Equal(40, OnServer(client, s => s.Bags[ViewId.Equipped][1].Wear));

            // worn out: at 1 DFG it stops working (vc.woniu cjwt) and stays in the hand
            OnServer(client, s =>
            {
                ItemStack tool = s.Bags[ViewId.Equipped][1];
                tool.Wear = ClientSession.Durability(tool) > 0 ? s.DurabilityMax(tool.Name) - 1 : tool.Wear;
                s.TryGatherAt(node);
                return 0;
            });
            Assert.Equal(1, OnServer(client, s => ClientSession.Durability(s.Bags[ViewId.Equipped][1])));
            int carried = OnServer(client, s => s.Items.Values.Concat(s.Bags[ViewId.BagArticle].Values).Sum(i => i.Amount));
            OnServer(client, s => { s.TryGatherAt(node); return 0; });
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "buy a new one"), Wait), "no worn-out message");
            Assert.Equal(carried, OnServer(client, s => s.Items.Values.Concat(s.Bags[ViewId.BagArticle].Values).Sum(i => i.Amount)));

            // a High-level Pickaxe reaches the better ores (with Ore Study, which opens the ore levels: ProfessionStuntTests)
            OnServer(client, s =>
            {
                s.Character.UniqueSkills.RemoveAll(e => e.Key == "US_MINING2");
                s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_MINING2", Level = 10 });
                s.GiveItem(HighPickaxe, 1);
                int view = s.Items.Any(p => p.Value.Name == HighPickaxe) ? ViewId.BagItems : ViewId.BagEquip;
                Dictionary<int, ItemStack> bag = view == ViewId.BagItems ? s.Items : s.Bags[ViewId.BagEquip];
                s.MoveGear(view, bag.First(p => p.Value.Name == HighPickaxe).Key);
                for (int i = 0; i < 80; i++) s.TryGatherAt(node);
                return 0;
            });
            Assert.Equal(HighPickaxe, OnServer(client, s => s.Bags[ViewId.Equipped][1].Name));
            Assert.True(OnServer(client, s => s.Items.Values.Concat(s.Bags[ViewId.BagArticle].Values).Any(i => high.Contains(i.Name))), "a High-level Pickaxe at Mining 80 found nothing above level 3");

            // a felling axe gives the axe stance
            OnServer(client, s =>
            {
                s.GiveItem(InferiorAxe, 1);
                int view = s.Items.Any(p => p.Value.Name == InferiorAxe) ? ViewId.BagItems : ViewId.BagEquip;
                Dictionary<int, ItemStack> bag = view == ViewId.BagItems ? s.Items : s.Bags[ViewId.BagEquip];
                s.MoveGear(view, bag.First(p => p.Value.Name == InferiorAxe).Key);
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == 1, Wait), "the felling axe did not give the axe stance");
            Assert.Empty(OnServer(client, s => s.Bags[ViewId.Equipped].Keys.Where(k => k >= 4).ToList()));
        }
        finally
        {
            rules.CooldownMilliseconds = cooldown;
            rules.SpCost = sp;
        }
    }

    /// <summary>The Command window's Repair ("Repair view view index", Cod 2026-12-24 UI-07): a craftsman mends what he can make by
    /// his craft level, every SelfRepairSeconds, free, lost maximum last; others are told where to go and nothing changes.</summary>
    [ClientInstallFact]
    public async Task The_repair_function_mends_what_the_captain_can_make_himself()
    {
        using GameClient client = await JoinAsync("itselfrep");
        RecipeDefinition recipe = RecipeBook.For(_fixture.Server!.Settings).ByName.Values
            .Where(r => r.Category.Length > 0 && r.SkillLevel is > 1 and < 60 && Max(r.Name) > 100 && ItemCatalog.Number(r.Name, "Unrepairable") == 0)
            .OrderBy(r => r.SkillLevel).ThenBy(r => r.Name, StringComparer.Ordinal).First();
        const int cell = 5;
        ItemStack Piece(ClientSession s) => s.Bags[ViewId.BagEquip][cell];
        OnServer(client, s =>
        {
            s.Character.LearnedSkills.Remove(recipe.Category);
            s.Bags[ViewId.BagEquip][cell] = new ItemStack { Name = recipe.Name, Amount = 1, Wear = 70, MaxLoss = 4 };
            s.SetMoney(500);
            StandAlone(s);
            return 0;
        });
        string repair = $"Repair {ViewId.BagEquip} {ViewId.BagEquip} {cell}";
        client.Command(repair);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "what you can make yourself"), Wait), "no refusal without the craft");
        Assert.Equal((70, 4), OnServer(client, s => (Piece(s).Wear, Piece(s).MaxLoss)));

        OnServer(client, s => { s.Character.LearnedSkills[recipe.Category] = 60; return 0; });
        client.Command(repair);
        Assert.True(await client.PumpUntilAsync(() => OnServer(client, s => Piece(s).Wear) == 10, Wait), "not mended by the craft level");
        Assert.Equal((4, 500), OnServer(client, s => (Piece(s).MaxLoss, s.Money)));
        client.Command(repair);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "You can repair again in"), Wait), "no wait between two repairs");
        Assert.Equal(10, OnServer(client, s => Piece(s).Wear));

        ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
        int wait = yard.Rules.SelfRepairSeconds;
        Assert.Equal(10, wait);
        try
        {
            yard.Rules.SelfRepairSeconds = 0;
            OnServer(client, s => { typeof(ClientSession).GetField("_nextSelfRepair", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(s, DateTime.MinValue); return 0; });
            client.Command(repair);
            Assert.True(await client.PumpUntilAsync(() => OnServer(client, s => (Piece(s).Wear, Piece(s).MaxLoss)) == (0, 0), Wait), "the lost maximum did not come back");
        }
        finally
        {
            yard.Rules.SelfRepairSeconds = wait;
        }
        client.Command(repair);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "does not need repairing"), Wait), "a whole article was repaired");
    }

    /// <summary>Puts the captain on the nearest spot no NPC stands within 5 m of (the Repair function refuses beside one).</summary>
    private static void StandAlone(ClientSession s)
    {
        (float x, float z) = s.Mover!.Now();
        List<NpcDefinition> npcs = s.Context.Data.Npcs.Values.Where(n => n.Scene == s.Scene).ToList();
        for (float r = 0; r < 200; r += 2)
            for (int a = 0; a < 16; a++)
            {
                float px = x + r * MathF.Cos(a * MathF.PI / 8), pz = z + r * MathF.Sin(a * MathF.PI / 8);
                if (npcs.Any(n => (n.X - px) * (n.X - px) + (n.Z - pz) * (n.Z - pz) < 25)) continue;
                s.TeleportTo(px, pz);
                return;
            }
        Assert.Fail("no spot without an NPC");
    }

    /// <summary>IGG Repairing guide (tid 5869): no Repair function on the move, in a fight or beside an NPC. A refusal mends
    /// nothing and starts no wait; the same click works once the captain stands alone and still.</summary>
    [ClientInstallFact]
    public async Task The_repair_function_waits_for_a_quiet_spot()
    {
        using GameClient client = await JoinAsync("itquietrep");
        RecipeDefinition recipe = RecipeBook.For(_fixture.Server!.Settings).ByName.Values
            .Where(r => r.Category.Length > 0 && r.SkillLevel is > 1 and < 60 && Max(r.Name) > 100 && ItemCatalog.Number(r.Name, "Unrepairable") == 0)
            .OrderBy(r => r.SkillLevel).ThenBy(r => r.Name, StringComparer.Ordinal).First();
        const int cell = 5;
        int Wear(ClientSession s) => s.Bags[ViewId.BagEquip][cell].Wear;
        OnServer(client, s =>
        {
            s.Character.LearnedSkills[recipe.Category] = 60;
            s.Bags[ViewId.BagEquip][cell] = new ItemStack { Name = recipe.Name, Amount = 1, Wear = 70 };
            NpcDefinition npc = s.Context.Data.Npcs.Values.First(n => n.Scene == s.Scene);
            s.TeleportTo(npc.X + 1f, npc.Z);
            s.RepairMyself(ViewId.BagEquip, cell);
            Assert.Equal(70, Wear(s));

            StandAlone(s);
            (float x, float z) = s.Mover!.Now();
            s.Mover.MoveTo(x + 30f, z);
            s.RepairMyself(ViewId.BagEquip, cell);
            Assert.Equal(70, Wear(s));

            s.TeleportTo(x, z);
            s.MarkInCombat();
            s.RepairMyself(ViewId.BagEquip, cell);
            Assert.Equal(70, Wear(s));

            typeof(ClientSession).GetField("_combatUntil", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(s, 0L);
            s.RepairMyself(ViewId.BagEquip, cell);
            Assert.Equal(10, Wear(s));
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "beside a townsperson") && Heard(client, "Stand still") && Heard(client, "during a fight"), Wait), "a refusal without its reason");
    }

    /// <summary>The client calls the plain shop weapons and the tools unrepairable, never an article a craftsman makes: a High-level
    /// Cutlass copied from the shop's Cutlass once kept its mark and no one could mend it.</summary>
    [ClientInstallFact]
    public async Task What_a_craftsman_makes_can_be_repaired()
    {
        using GameClient client = await JoinAsync("itcraftrep");
        List<RecipeDefinition> recipes = RecipeBook.For(_fixture.Server!.Settings).ByName.Values.ToList();
        Assert.Empty(recipes.Where(r => ItemCatalog.Number(r.Name, "Unrepairable") != 0).Select(r => r.Name));
        Assert.True(recipes.Count(r => ItemCatalog.Text(r.Name, "GoodsType") is "Sword" or "Falchion" or "Axe" or "Gun") >= 100, "crafted weapons missing");
        const string shopCutlass = "IDName00000347", pickaxe = "IDName00003397";
        Assert.Equal((1, 1), (ItemCatalog.Number(shopCutlass, "Unrepairable"), ItemCatalog.Number(pickaxe, "Unrepairable")));

        RecipeDefinition weapon = recipes.Single(r => r.Name == "IDName00000344");   // a quality variant of the shop's Cutlass
        const int cell = 5;
        OnServer(client, s =>
        {
            s.Character.LearnedSkills[weapon.Category] = 60;
            StandAlone(s);
            s.Bags[ViewId.BagEquip][cell] = new ItemStack { Name = weapon.Name, Amount = 1, Wear = 70 };
            s.RepairMyself(ViewId.BagEquip, cell);
            Assert.Equal(10, s.Bags[ViewId.BagEquip][cell].Wear);

            s.Bags[ViewId.BagEquip][cell] = new ItemStack { Name = shopCutlass, Amount = 1, Wear = 70 };
            s.RepairMyself(ViewId.BagEquip, cell);
            Assert.Equal(70, s.Bags[ViewId.BagEquip][cell].Wear);
            return 0;
        });
    }

    // 0.70 item research (equipment_rules.csv): guns do not wear (pre-Atlantis), FleetRules.GunsWear turns it back on.
    [ClientInstallFact]
    public async Task A_gun_in_hand_does_not_wear_unless_the_rules_say_so()
    {
        const string gun = "IDName00003566";                // Harquebus
        using GameClient client = await JoinWithAsync("itweargun", record => record.Bags![ViewId.Equipped][1] = new ItemStack { Name = gun, Amount = 1 });
        Assert.Equal(8, OnServer(client, _ => ItemCatalog.Number(gun, "Kind")));
        ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
        (double chance, bool gunsWear) = (yard.Rules.WearChance, yard.Rules.GunsWear);
        try
        {
            yard.Rules.WearChance = 1;
            OnServer(client, s => { s.WearWeapon(); return 0; });
            Assert.Equal(0, OnServer(client, s => s.Bags[ViewId.Equipped][1].Wear));
            yard.Rules.GunsWear = true;
            OnServer(client, s => { s.WearWeapon(); return 0; });
            Assert.Equal(1, OnServer(client, s => s.Bags[ViewId.Equipped][1].Wear));
        }
        finally
        {
            yard.Rules.WearChance = chance;
            yard.Rules.GunsWear = gunsWear;
        }
    }

    // Combat.DamageFormula: Classic A^2/(A+D) by default; Woniu2012 0.9 A^2/(A+2D) with a 30 % floor (equipment_rules.csv);
    // the target's defence counts with Combat.DefenceOffset, the result times Combat.DamagePercent.
    /// <summary>
    /// The 0.70 work clips (302 gather1 / gather3, 303 plant3: animation/mainman.ani) close the second hand on the tool's
    /// handle only when the tool hangs on s_weapon2 ([LeftWeapon] of objects/3001001.ini): on s_weapon the handle points
    /// away from the other hand. Tools show through LeftHand (checked in BBO 1.9 against this server, real equip).
    /// </summary>
    [Fact]
    public void GatheringToolsShowInTheLeftHandSlot()
    {
        // fishing nets work from the bag, no hand model (ClientSession.WornTools)
        foreach (string tool in ItemCatalog.Names.Where(ClientSession.GatheringTool).Where(name => !ClientSession.FishingNet(name)))
        {
            Assert.Equal("LeftHand", ItemCatalog.Text(tool, "WearProp"));
            Assert.NotEqual(0, ItemCatalog.Number(tool, "WearModel"));
        }
        var character = new CharacterRecord { Bags = new() { [ViewId.Equipped] = new() { [1] = new ItemStack { Name = InferiorAxe, Amount = 1 } } } };
        WornLook look = WornLook.Of(character);
        Assert.Equal(4001070, look.LeftHand);
        Assert.Equal(0, look.RightHand);
    }

    [Fact]
    public void The_damage_formula_switch_picks_classic_or_the_2012_calculator()
    {
        // DefenceOffset 9 (the BBO 1.9 fit): a Short Gun at level 1 (A = 1 + 1 + 7) does 81 / 18 = 4.5 to a Crab (D 0); at
        // A 100 vs D 100 the offset costs 4 %.
        var rules = new CombatRuleSet();
        Assert.Equal(4.5, CombatRules.Raw(rules, 9, 0), 3);
        Assert.Equal(10000.0 / 209, CombatRules.Raw(rules, 100, 100), 3);
        rules.DamagePercent = 50;
        Assert.Equal(10000.0 / 209 / 2, CombatRules.Raw(rules, 100, 100), 3);
        rules.DamagePercent = 100;
        rules.DefenceOffset = 0;
        Assert.Equal(50.0, CombatRules.Raw(rules, 100, 100), 3);
        rules.DamageFormula = "Woniu2012";
        Assert.Equal(30.0, CombatRules.Raw(rules, 100, 100), 3);       // 0.9*10000/300 = 30, floor 27
        Assert.Equal(0.9 * 1000 * 0.3, CombatRules.Raw(rules, 1000, 5000), 3);
    }

    // Bots: the tool goes in hand to gather and the weapon comes back to fight (OpenVCO.Bots.Behaviours.Gear).
    [ClientInstallFact]
    public async Task A_bot_takes_its_tool_in_hand_to_gather_and_its_weapon_back_to_fight()
    {
        using GameClient client = await JoinWithAsync("itweargear", record =>
        {
            record.Bags![ViewId.Equipped][1] = new ItemStack { Name = Sword, Amount = 1 };
            record.Items![FreeSlot(record.Items)] = new ItemStack { Name = InferiorPickaxe, Amount = 1 };
        });
        client.Say("/skill sword 5");
        await Pump(client);
        var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 7);
        List<string> tools = Atlas.Nodes.First(n => n.Skill == "SKILL_MINING" && n.Tools.Count > 0).Tools;
        Assert.True(Gear.HasTool(pilot.Context, tools));
        Assert.True(await client.PumpUntilAsync(() => { pilot.Tick(); return Gear.WearTool(pilot.Context, tools); }, TimeSpan.FromSeconds(15)), "the bot did not take the pickaxe in hand");
        Assert.Equal(InferiorPickaxe, OnServer(client, s => s.Bags[ViewId.Equipped].GetValueOrDefault(1)?.Name));
        Assert.True(await client.PumpUntilAsync(() => { pilot.Tick(); return Gear.WearWeapon(pilot.Context); }, TimeSpan.FromSeconds(15)), "the bot did not take its sword back");
        Assert.Equal(Sword, OnServer(client, s => s.Bags[ViewId.Equipped].GetValueOrDefault(1)?.Name));
    }

    // A crafting bot keeps its weapon in hand and its badge on.
    [ClientInstallFact]
    public async Task A_bot_wears_its_vessel_beside_the_badge()
    {
        using GameClient client = await JoinWithAsync("itwearvessel", record =>
        {
            record.Bags![ViewId.Equipped][1] = new ItemStack { Name = Sword, Amount = 1 };
            record.Bags[ViewId.Equipped][4] = new ItemStack { Name = Badge, Amount = 1 };
            record.Items![FreeSlot(record.Items)] = new ItemStack { Name = InferiorVessel, Amount = 1 };
        });
        client.Say("/skill alchemy 3");
        client.Say("/skill sword 5");
        await Pump(client);
        var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 7);
        Assert.True(await client.PumpUntilAsync(() => { pilot.Tick(); return Gear.WearTool(pilot.Context, [InferiorVessel]); }, TimeSpan.FromSeconds(15)), "the bot did not wear the vessel");
        Assert.Equal((Sword, Badge, InferiorVessel), OnServer(client, s => (s.Bags[ViewId.Equipped][1].Name, s.Bags[ViewId.Equipped][4].Name, s.Bags[ViewId.Equipped][9].Name)));
        Assert.Equal(Sword, OnServer(client, s => s.Bags[ViewId.Equipped][1].Name));
    }
}
