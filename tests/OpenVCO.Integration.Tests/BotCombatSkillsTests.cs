using OpenVCO.Bots;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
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
/// Bots' special skills (OpenVCO.Bots/Behaviours/BotCombatSkills.cs, docs/bots.md "Special skills"): a sword bot in a crab
/// group opens with the area stunt and keeps its SP for the rotation, two bots duel with stunts, Hammer and potions, a bot
/// ship picks its cannonballs, repairs under way and rams. Every stunt goes through UseUniqueSkill like a player's.
/// </summary>
[Collection("server")]
public sealed class BotCombatSkillsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string HpPotion = "IDName00003637";
    private const string Ram = "IDName00000922";
    private const string ArmourPiercing = "IDName00000334";
    private const int CrabScene = 1030002; // Beirut Port (Istanbul Port has no crabs since 2026-12-22)
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BotCombatSkillsTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private World World => _fixture.Server!.Context.World;

    private void Say(string line)
    {
        try { _output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    private async Task<(GameClient Client, List<string> Messages, List<string> Scripts)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var messages = new List<string>();
        var scripts = new List<string>();
        client.SystemMessageReceived += m => { lock (messages) messages.Add(m.Text); };
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return (client, messages, scripts);
    }

    private static bool Has(List<string> list, string fragment)
    {
        lock (list) return list.Any(t => t.Contains(fragment, StringComparison.Ordinal));
    }

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
    }

    private ClientSession Session(string name) => World.Sessions.Single(s => s.Name == name);

    /// <summary>Sword skill 10 and the starter cutlass (items.json StarterEquipment, a sword) in the weapon hand: a
    /// right-click from the bag, as a player wears it.</summary>
    private async Task ArmWithSwordAsync(GameClient client, string name)
    {
        const string Cutlass = "IDName00000342";
        client.Say("/skill SKILL_SWORD 10");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        lock (World.Sync)
        {
            ClientSession s = Session(name);
            if (s.FightingSkill() != "SKILL_SWORD") Assert.True(s.GiveItem(Cutlass, 1), "no cutlass");
        }
        DateTime deadline = GameClock.UtcNow + Wait;
        while (GameClock.UtcNow < deadline && client.World.Self.Int("ActionSet") != 4)
        {
            var slot = client.World.Views.Values.SelectMany(v => v.Items.Select(i => (View: v.Id, Index: i.Key, Item: i.Value)))
                .FirstOrDefault(x => x.View != ViewId.Equipped && Convert.ToString(x.Item.TryGetValue("Name", out object? n) ? n : "") == Cutlass);
            if (slot.Item != null) client.UseItem(slot.View, slot.Index);
            await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == 4, TimeSpan.FromSeconds(1.5));
        }
        lock (World.Sync) Assert.Equal("SKILL_SWORD", Session(name).FightingSkill());
    }

    private PlayerAutopilot Pilot(GameClient client) => new(client, Atlas, TestEnvironment.ClientPath, line => Say(line), seed: 11);

    /// <summary>Learns stunts on the server and sends the UniqueSkill table, as the tutor does.</summary>
    private void Learn(string name, params (string Key, int Level)[] stunts)
    {
        lock (World.Sync)
        {
            ClientSession s = Session(name);
            foreach ((string key, int level) in stunts) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = level });
            s.SendSkillState();
            s.RefreshStats();
            s.SetSp(s.MaxSp);
        }
    }

    /// <summary>Pumps the clients and ticks the pilots' clocks, then runs one step of each bot's behaviour.</summary>
    private static async Task<bool> DriveAsync(IReadOnlyList<(GameClient Client, PlayerAutopilot Pilot)> bots, Action step, Func<bool> until, TimeSpan timeout)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            foreach ((GameClient client, PlayerAutopilot pilot) in bots)
            {
                client.Pump();
                pilot.Tick();
            }
            step();
            if (until()) return true;
            await GameClock.Delay(100);
        }
        return until();
    }

    [Client070InstallFact] // Tornado Slash is a 0.70 work-route stunt (WorkStuntCatalog, its UniqueSkillReload cooldown)
    public async Task A_sword_bot_in_a_crab_group_opens_with_its_area_stunt_and_keeps_its_SP_for_the_rotation()
    {
        (GameClient client, List<string> messages, List<string> scripts) = await JoinAsync("itskcrab");
        using GameClient _ = client;
        await GoAsync(client, CrabScene);
        await ArmWithSwordAsync(client, "itskcrab");
        // Medicine 20: 300 SP, enough for the 200 SP stunts (ClientSession.ComputeStats: 100 + 10 a Medicine level)
        client.Say("/skill SKILL_LEECHCRAFT 20");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        Learn("itskcrab", ("US_SWORD1", 3), ("US_SWORD3", 3), ("US_SWORD4", 1), ("WORK_USKILL_XFZ", 1));
        lock (World.Sync)
        {
            ClientSession s = Session("itskcrab");
            Assert.Equal("SKILL_SWORD", s.FightingSkill());
            Assert.Equal(300, s.MaxSp);
            Assert.True(s.GiveItem(HpPotion, 3));
            s.SetHp(s.MaxHp * 40 / 100);
        }
        // the middle of the crab group on the quay
        List<AtlasMonster> crabs = Atlas.Monsters.Where(m => m.Scene == CrabScene && m.Name == "Crab").ToList();
        AtlasMonster centre = crabs.OrderByDescending(m => crabs.Count(o => Math.Abs(o.X - m.X) < 5 && Math.Abs(o.Z - m.Z) < 5)).First();
        await TeleportAsync(client, centre.X + 1f, centre.Z);
        using PlayerAutopilot pilot = Pilot(client);
        BotContext c = pilot.Context;
        Assert.True(await client.PumpUntilAsync(() => BotCombatSkills.Learned(c, "WORK_USKILL_XFZ") && c.Self.Int("MaxSP") == 300, Wait), "stunts not in the client's table");
        BotCombatSkills.State state = BotCombatSkills.Of(c);
        var grind = new GrindBehaviour { KillsPerSession = 99 };
        grind.Start(c);
        int kills0 = c.See.Kills;
        bool done = await DriveAsync([(client, pilot)], () => grind.Tick(c),
            () => state.AreaUses >= 1 && state.HpPotions >= 1 && c.See.Kills - kills0 >= 4, TimeSpan.FromSeconds(120));
        grind.Stop(c);
        Say($"crabs: kills {c.See.Kills - kills0}, {state}");
        Assert.True(done, $"crab group: kills {c.See.Kills - kills0}, {state}");
        // the area stunt went off with the group around, through the server (its own cooldown script came back)
        Assert.True(Has(scripts, "UniqueSkillReload WORK_USKILL_XFZ"), "no server cooldown for Tornado Slash");

        // a single monster at the top of the bot's range: the sword's rotation (opener, stance before the dance, the dance)
        client.Say("/skill SKILL_HAND 40"); // a seasoned brawler: monsters up to level 11 are its game
        Assert.True(await client.PumpUntilAsync(() => c.See.TotalLevel >= 66, Wait), "total level");
        int max = Math.Max(0, c.See.TotalLevel / 6); // Fighting.MaxMonsterLevel
        AtlasMonster tough = Atlas.Monsters.Where(m => !WorldAtlas.IsSeaKind(Atlas.KindOf(m.Scene)) && m.Level <= max && m.Level >= max - 4)
            .OrderBy(m => m.Aggressive).ThenByDescending(m => m.Hp).First();
        Say($"tough target: {tough.Name} level {tough.Level} (bot max {max}), {tough.Hp} HP in {tough.Scene}");
        lock (World.Sync)
        {
            ClientSession s = Session("itskcrab");
            s.SetHp(s.MaxHp);
            s.SetSp(s.MaxSp);
        }
        await GoAsync(client, tough.Scene);
        await TeleportAsync(client, tough.X + 2f, tough.Z);
        int swordBefore = state.Uses("US_SWORD1") + state.Uses("US_SWORD3") + state.Uses("US_SWORD4");
        grind.Start(c);
        done = await DriveAsync([(client, pilot)], () => grind.Tick(c),
            () => state.Uses("US_SWORD1") + state.Uses("US_SWORD3") + state.Uses("US_SWORD4") - swordBefore >= 2, TimeSpan.FromSeconds(90));
        grind.Stop(c);
        Say($"single target: {state}");
        Assert.True(done, "no sword rotation on a tough target: " + state);
        // the SP budget: never a stunt the SP could not pay for
        Assert.Equal(0, state.SpRefusals);
        Assert.False(Has(messages, "That special skill needs"), "a stunt was tried without the SP");
    }

    [ClientInstallFact]
    public async Task Two_bots_duel_with_stunts_Hammer_on_the_healer_and_potions()
    {
        (GameClient a, List<string> aMessages, List<string> aScripts) = await JoinAsync("itskduela");
        (GameClient b, List<string> bMessages, List<string> bScripts) = await JoinAsync("itskduelb");
        using GameClient _a = a, _b = b;
        await GoAsync(a, 1024001);
        await GoAsync(b, 1024001);
        await TeleportAsync(a, a.World.Self.X, a.World.Self.Z);
        await TeleportAsync(b, a.World.Self.X + 2f, a.World.Self.Z);
        await ArmWithSwordAsync(a, "itskduela");
        await ArmWithSwordAsync(b, "itskduelb");
        foreach (GameClient client in new[] { a, b }) client.Say("/skill SKILL_LEECHCRAFT 20");
        await a.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        Learn("itskduela", ("US_SWORD1", 3), ("US_SWORD3", 3), ("US_SWORD4", 1), ("US_FOUNDRY4", 10));
        Learn("itskduelb", ("US_SWORD1", 3), ("US_SWORD3", 3), ("US_HEAL", 1));
        lock (World.Sync)
        {
            foreach (string name in new[] { "itskduela", "itskduelb" })
            {
                ClientSession s = Session(name);
                Assert.True(s.GiveItem(HpPotion, 3));
                s.SetHp(s.MaxHp * 50 / 100);
            }
        }
        a.Command("Duel itskduelb");
        await b.PumpUntilAsync(() => Has(bMessages, "challenges you to a duel"), Wait);
        lock (World.Sync) Session("itskduelb").AnswerDuel(true);
        using PlayerAutopilot pa = Pilot(a), pb = Pilot(b);
        BotContext ca = pa.Context, cb = pb.Context;
        Assert.True(await a.PumpUntilAsync(() => Has(aMessages, "The duel between"), Wait), "the duel did not begin");
        await b.PumpUntilAsync(() => Has(bMessages, "The duel between"), Wait);
        BotCombatSkills.State sa = BotCombatSkills.Of(ca), sb = BotCombatSkills.Of(cb);
        var duelA = new DuelBehaviour();
        var duelB = new DuelBehaviour();
        pa.Tick();
        pb.Tick();
        duelA.Start(ca);
        duelB.Start(cb);
        bool done = await DriveAsync([(a, pa), (b, pb)], () =>
        {
            duelA.Tick(ca);
            duelB.Tick(cb);
            // the arena picture names the foe's healers; B holds Medicine: A's rotation treats it as one (Hammer first)
            if (ca.See.DuelOpponent is { } name && ca.See.FindPlayer(name) is { } foe) CombatStunts.Strike(ca, foe, pvp: true, heals: true);
        }, () => sa.Uses("US_FOUNDRY4") >= 1 && sa.Total >= 2 && sb.Total >= 1 && sa.HpPotions + sb.HpPotions >= 1, TimeSpan.FromSeconds(90));
        Say($"A: {sa}");
        Say($"B: {sb}");
        Assert.True(done, $"A: {sa} / B: {sb}");
        Assert.True(Has(aScripts, "UniqueSkillReload US_FOUNDRY4"), "Hammer did not go through the server");
        Assert.True(Has(aMessages, "The hammer blow stuns your target") || Has(aScripts, "UniqueSkillReload US_FOUNDRY4"));
        // B's opener reaches the server either way: it goes off (its cooldown script comes back), or A's Hammer, sent in the
        // same tick, stunned B first and the server refuses it ("You are stunned."); A's burst may then end the duel.
        Assert.True(Has(bScripts, "UniqueSkillReload US_SWORD") || sb.LastRefusal.StartsWith("US_SWORD", StringComparison.Ordinal) && sb.LastRefusal.Contains("You are stunned"),
            "B used no sword stunt on the server");
        Assert.Equal(0, sa.SpRefusals + sb.SpRefusals);
    }

    /// <summary>A hunting bot ship whose armour is down to a fifth heads home and has it mended with the hull before it breaks
    /// apart (ship armour is lost at 0, owner's decision 2026-12-25).</summary>
    [ClientInstallFact]
    public async Task A_bot_ship_has_its_worn_armour_mended_before_it_breaks()
    {
        (GameClient client, _, _) = await JoinAsync("itarmourbot");
        using GameClient owned = client;
        await GoAsync(client, 1024003, ship: true);
        lock (World.Sync)
        {
            ClientSession s = Session("itarmourbot");
            var armour = new ItemStack { Name = "IDName00004052", Amount = 1 };
            s.Character.ShipArmour = armour;
            s.Character.ShipArmourWearVersion = 1;
            int max = ClientSession.MaxDurability(armour);
            armour.Wear = max - max / 5;
            s.SetShipHull(s.ShipHullMax);
            // a blow of 5 hull (one point) sends cell 1 with its durability
            s.WearArmour(5);
        }
        using PlayerAutopilot pilot = Pilot(client);
        BotContext c = pilot.Context;
        Assert.True(await client.PumpUntilAsync(() => Gear.ShipArmourWorn(c), Wait), "the bot does not see the worn armour");
        var hunter = new PirateBehaviour();
        pilot.Tick();
        hunter.Start(c);
        bool mended = await DriveAsync([(client, pilot)], () => hunter.Tick(c), () =>
        {
            lock (World.Sync) return Session("itarmourbot").Character.ShipArmour is { Wear: 0 };
        }, TimeSpan.FromSeconds(150));
        Say($"armour mended: {mended}; scene {c.See.SceneId}, hull {c.See.ShipHullRatio:P0}");
        Assert.True(mended, "the bot never had its worn armour mended");
    }

    [ClientInstallFact]
    public async Task A_bot_ship_loads_armour_piercing_repairs_under_way_and_rams_the_pirate()
    {
        (GameClient client, List<string> messages, _) = await JoinAsync("itsksea");
        using GameClient owned = client;
        client.Say("/exp SKILL_HAND 6000000");
        client.Say("/skill SKILL_LEECHCRAFT 20");
        client.Say("/skill SKILL_SEABATTLE 20");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(800));
        SeaNpcDefinition pirate = SeaWorld.Of(_fixture.Server!.Context).Data.Ships.First(s => s.Scene == 1024003);
        lock (World.Sync)
        {
            ClientSession s = Session("itsksea");
            s.Character.ShipRam = Ram;
            s.AddAmmunition(ArmourPiercing, 100);
        }
        // level 10: 0.5 % of the hull a level every 2 s for 20 s mends 50 % (45 % -> 95 %, as level 5 did at 1 % a level)
        Learn("itsksea", ("US_BUMP", 1), ("US_SHIPBUILDING3", 10));
        await GoAsync(client, 1024003, ship: true);
        lock (World.Sync)
        {
            ClientSession s = Session("itsksea");
            s.SetShipHull(s.ShipHullMax * 45 / 100);
            s.SetSp(s.MaxSp);
        }
        (float X, float Z) Pirate()
        {
            lock (World.Sync) return SeaWorld.Of(_fixture.Server!.Context).Find(pirate.Id, pirate.Scene)!.Position;
        }
        (float px, float pz) = Pirate();
        await TeleportAsync(client, px + 25f, pz);
        using PlayerAutopilot pilot = Pilot(client);
        BotContext c = pilot.Context;
        Assert.True(await client.PumpUntilAsync(() => BotCombatSkills.Learned(c, "US_SHIPBUILDING3"), Wait), "stunts not in the client's table");
        BotCombatSkills.State state = BotCombatSkills.Of(c);
        var hunter = new PirateBehaviour();
        pilot.Tick();
        hunter.Start(c);
        double nextHop = 0;
        bool armourPiercing = false;
        bool done = await DriveAsync([(client, pilot)], () =>
        {
            hunter.Tick(c);
            // the hull shot is loaded on the server at some point (later the bot may switch to sail shot when the pirate,
            // hopped to below, looks like fleeing: that is the rotation's own choice)
            lock (World.Sync)
            {
                armourPiercing |= Session("itsksea").Character.AmmunitionLeft == ArmourPiercing;
                // the guns must not sink her before a ram has landed: the ram, not the kill, is what is tested here
                SeaNpcState ship = SeaWorld.Of(_fixture.Server!.Context).Find(pirate.Id, pirate.Scene)!;
                if (!ship.Dead) ship.Hull = Math.Max(ship.Hull, ship.Definition.Hull * 40 / 100);
                // once the hull is mended she lies still, and he has the SP for another ram: two misses in a row at a sailing
                // pirate used up his SP for the rest of the test
                if (Has(messages, "repair the hull under way"))
                {
                    ship.HeldUntil = GameClock.TickCount64 + 5000;
                    ClientSession captain = Session("itsksea");
                    if (captain.Sp < captain.MaxSp / 2) captain.SetSp(captain.MaxSp);
                }
            }
            // once the hull is mended and the pirate fired upon, bring the ship alongside (the pirate patrols) until a ram lands:
            // a ram the bot charged by itself before can miss ("slips away: your ram misses"), and it rams again after the
            // 20 s cool-down
            if (Has(messages, "repair the hull under way") && c.See.ShipHullRatio >= 0.6 && c.Time >= nextHop && !Has(messages, "You ram the"))
            {
                nextHop = c.Time + 4;
                (float x, float z) = Pirate();
                client.Say(FormattableString.Invariant($"/tp {x + 8f} {z}"));
            }
        }, () => Has(messages, "You ram the") && Has(messages, "repair the hull under way") && armourPiercing, TimeSpan.FromSeconds(150));
        Say($"sea: {state}; hull {c.See.ShipHullRatio:P0}");
        Assert.True(done, state.ToString());
        Assert.True(armourPiercing, "armour piercing was never loaded");
        Assert.Equal(0, state.SpRefusals);
    }

    /// <summary>A bot running from a pirate with Mechanical (contact) mines in its mine cell drops one across the chaser's
    /// path through the aimed placement ("csPutDownBomb x z"): within its throw, between the two ships, one charge spent.</summary>
    [Client070InstallFact]
    public async Task A_bot_ship_drops_a_contact_mine_across_a_pursuers_path()
    {
        const string Mechanical = "IDName00004817";
        (GameClient client, _, _) = await JoinAsync("itskmine");
        using GameClient owned = client;
        lock (World.Sync)
        {
            // in port: three mines from the bag into the mine cell (a right-click, ClientSession.FitShipMine)
            ClientSession s = Session("itskmine");
            Assert.True(s.GiveItem(Mechanical, 3));
            Assert.True(s.FitShipArm(ViewId.BagItems, s.Items.First(p => p.Value.Name == Mechanical).Key));
            Assert.Equal(3, s.Character.ShipMine?.Amount);
        }
        await GoAsync(client, 1024003, ship: true);
        SeaWorld sea = SeaWorld.Of(_fixture.Server!.Context);
        SeaNpcDefinition pirate = sea.Data.Ships.First(s => s.Scene == 1024003);
        (float X, float Z) Pirate()
        {
            lock (World.Sync) return sea.Find(pirate.Id, pirate.Scene)!.Position;
        }
        (float px, float pz) = Pirate();
        await TeleportAsync(client, px + 60f, pz);
        using PlayerAutopilot pilot = Pilot(client);
        BotContext c = pilot.Context;
        Assert.True(await client.PumpUntilAsync(() => c.See.Items(BotCombatSkills.ShipEquipmentView).Any(i => i.Index == BotCombatSkills.MineCell && i.Name == Mechanical), Wait),
            "the mine cell never reached the client");
        BotCombatSkills.State state = BotCombatSkills.Of(c);
        SeaMine? Laid()
        {
            lock (World.Sync) return sea.MinesIn(1024003).FirstOrDefault(m => m.Owner == Session("itskmine"));
        }
        bool done = await DriveAsync([(client, pilot)], () =>
        {
            Entity? chaser = c.World.Find(pirate.Id);
            if (chaser != null) BotCombatSkills.Sea(c, new SeaPicture { Retreating = true, Pursuer = chaser });
        }, () => Laid() != null, TimeSpan.FromSeconds(20));
        Assert.True(done, $"no mine laid ({state.MinesLaid} asked)");
        SeaMine mine = Laid()!;
        (float sx, float sz) = c.See.Position;
        (px, pz) = Pirate();
        float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
        Say($"mine at ({mine.X:F1}, {mine.Z:F1}), ship ({sx:F1}, {sz:F1}), pirate ({px:F1}, {pz:F1})");
        Assert.True(Distance(mine.X, mine.Z, sx, sz) <= BotCombatSkills.MineThrow + 5f, "the mine went beyond the bot's throw");
        Assert.True(Distance(mine.X, mine.Z, px, pz) < Distance(sx, sz, px, pz), "the mine is not between the bot and its chaser");
        lock (World.Sync) Assert.Equal(2, Session("itskmine").Character.ShipMine!.Amount);
        lock (World.Sync) sea.Explode(mine);
    }
}
