using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Bots.Perception;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The 0.70 auto play's options (dlgAutoPlay: Killing Monsters, Recovery, Pick Up) in the OpenVCO scripts
/// (OpenVCO.Bots.Autopilot): the Recovery rows (first aid, selected medicine, Special State / Other on an interval), the
/// Pick Up filters on the spoils window, the parts that run outside the scripts, and the farm's Active Attack off /
/// Auto-Attack lock. See docs/autoplay-070.md.
/// </summary>
[Collection("server")]
public sealed class AutoPlay070Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public AutoPlay070Tests(ServerFixture fixture, ITestOutputHelper output)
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

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        client.SystemMessageReceived += message => Say("[sys] " + message.Text);
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession Session(string name) => World.Sessions.Single(s => s.Name == name);

    private PlayerAutopilot Autopilot(GameClient client) => new(client, Atlas, TestEnvironment.ClientPath, line => Say(line), seed: 11);

    private static async Task<bool> DriveAsync(GameClient client, PlayerAutopilot pilot, Func<bool> until, TimeSpan timeout, Action? each = null)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            client.Pump();
            pilot.Tick();
            each?.Invoke();
            if (until()) return true;
            await Task.Delay(100);
        }
        return until();
    }

    private int Owned(string account, string item)
    {
        lock (World.Sync) return Session(account).Owned(item);
    }

    /// <summary>Two healing potions of the catalogue, weakest first.</summary>
    private (string Weak, string Strong) Potions()
    {
        var heals = _fixture.Server!.Context.Data.Items.Goods.Where(g => g.Value.Heal > 0).OrderBy(g => g.Value.Heal).Select(g => g.Key).ToList();
        Assert.True(heals.Count >= 2, "the catalogue needs two healing items");
        return (heals[0], heals[^1]);
    }

    [Fact]
    public void Auto_play_settings_round_trip_through_json()
    {
        var profile = new AutopilotProfile { AutoRecover = true, PassiveAttack = true };
        profile.Farm.ActiveAttack = false;
        profile.Farm.AttackLock = true;
        profile.Farm.GiveUpSeconds = 45;
        profile.PickUp.LoadCheck = true;
        profile.PickUp.LoadLine = 70;
        profile.PickUp.SkipWhite = true;
        profile.PickUp.SkipPurple = true;
        profile.PickUp.SkipHeavy = true;
        profile.PickUp.SafeMode = false;
        profile.PickUp.Always = true;
        profile.Rule(SupplyKind.HpFirstAid).On = true;
        profile.Rule(SupplyKind.HpFirstAid).Selected = "IDName_DJ002081";
        profile.Rule(SupplyKind.Special).CooldownSeconds = 1800;
        string json = SettingsJson.Write(profile);
        AutopilotProfile back = SettingsJson.Read<AutopilotProfile>(json);
        Assert.True(back.AutoRecover);
        Assert.True(back.PassiveAttack);
        Assert.False(back.Farm.ActiveAttack);
        Assert.True(back.Farm.AttackLock);
        Assert.Equal(45, back.Farm.GiveUpSeconds);
        Assert.True(back.PickUp.LoadCheck);
        Assert.Equal(70, back.PickUp.LoadLine);
        Assert.True(back.PickUp.SkipWhite);
        Assert.False(back.PickUp.SkipGreen);
        Assert.True(back.PickUp.SkipPurple);
        Assert.True(back.PickUp.SkipHeavy);
        Assert.False(back.PickUp.SafeMode);
        Assert.True(back.PickUp.Always);
        Assert.Equal(8, back.Supplies.Count);
        Assert.True(back.Rule(SupplyKind.HpFirstAid).On);
        Assert.Equal("IDName_DJ002081", back.Rule(SupplyKind.HpFirstAid).Selected);
        Assert.Equal(1800, back.Rule(SupplyKind.Special).CooldownSeconds);
    }

    [Fact]
    public void A_profile_saved_before_the_070_rows_gets_them_switched_off()
    {
        const string old = "{\"Supplies\": [{\"Kind\": \"Hp\", \"On\": true, \"BelowPercent\": 40, \"Items\": [\"IDName00003637\"], \"CooldownSeconds\": 3}]}";
        AutopilotProfile p = SettingsJson.Read<AutopilotProfile>(old);
        Assert.Single(p.Supplies);
        Assert.Equal(40, p.Rule(SupplyKind.Hp).BelowPercent);
        Assert.Equal("", p.Rule(SupplyKind.Hp).Selected);
        SupplyRule firstAid = p.Rule(SupplyKind.HpFirstAid), special = p.Rule(SupplyKind.Special);
        Assert.False(firstAid.On);
        Assert.Equal(0, firstAid.CooldownSeconds);
        Assert.False(special.On);
        Assert.Equal(600, special.CooldownSeconds);
        Assert.True(p.PickUp.SafeMode);
        Assert.False(p.PickUp.Always);
        Assert.True(p.Farm.ActiveAttack);
        Assert.Equal(60, p.Farm.GiveUpSeconds);
        Assert.Equal(1.2, Supplies.Interval(firstAid));
        Assert.Equal(600, Supplies.Interval(special));
    }

    [ClientInstallFact]
    public async Task Recovery_runs_outside_the_scripts_with_the_selected_medicine_first_aid_and_other()
    {
        const string account = "itap070rec";
        using GameClient client = await JoinAsync(account);
        (string weak, string strong) = Potions();
        lock (World.Sync)
        {
            ClientSession s = Session(account);
            Assert.True(s.GiveItem(weak, 6));
            Assert.True(s.GiveItem(strong, 6));
            s.SetHp(s.MaxHp * 20 / 100);
        }
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        using PlayerAutopilot pilot = Autopilot(client);
        AutopilotProfile p = pilot.Profile;
        foreach (SupplyRule r in p.Supplies) r.On = false;
        p.AutoRecover = true;
        // HP row: the list says weak first, the Medicine Selection says strong
        SupplyRule hp = p.Rule(SupplyKind.Hp);
        hp.On = true;
        hp.BelowPercent = 50;
        hp.Items.AddRange(new[] { weak, strong });
        hp.Selected = strong;
        Assert.True(await DriveAsync(client, pilot, () => Owned(account, strong) < 6, TimeSpan.FromSeconds(10)), "the selected medicine was not used");
        Assert.Equal(6, Owned(account, weak));
        Assert.Equal(AutopilotMode.Off, pilot.Mode);
        Say("HP row: " + pilot.Supplies.LastUsed);

        // HP FirstAid: no interval of its own; used on every check while HP stays under its cordon
        hp.On = false;
        SupplyRule aid = p.Rule(SupplyKind.HpFirstAid);
        aid.On = true;
        aid.BelowPercent = 50;
        aid.Items.Add(weak);
        aid.CooldownSeconds = 0;
        int before = pilot.Supplies.Used;
        Assert.True(await DriveAsync(client, pilot, () => pilot.Supplies.Used >= before + 2, TimeSpan.FromSeconds(12),
            () => { lock (World.Sync) { ClientSession s = Session(account); if (s.Hp > s.MaxHp * 30 / 100) s.SetHp(s.MaxHp * 20 / 100); } }), "first aid was not used twice");
        Assert.Contains("HpFirstAid", pilot.Supplies.LastUsed);
        // the pilot counts a use when it sends it: the server takes the second potion a moment later (rc8 flake)
        Assert.True(await client.PumpUntilAsync(() => Owned(account, weak) <= 4, TimeSpan.FromSeconds(3)), "first aid did not use the weak potion");

        // Other: no cordon, used once per interval even at full health
        aid.On = false;
        lock (World.Sync) { ClientSession s = Session(account); s.SetHp(s.MaxHp); }
        SupplyRule other = p.Rule(SupplyKind.Other);
        other.On = true;
        other.Items.Add(strong);
        other.CooldownSeconds = 2;
        before = pilot.Supplies.Used;
        DateTime start = GameClock.UtcNow;
        Assert.True(await DriveAsync(client, pilot, () => pilot.Supplies.Used >= before + 2, TimeSpan.FromSeconds(10)), "Other was not used on its interval");
        Assert.True(GameClock.UtcNow - start >= TimeSpan.FromSeconds(1.5), "Other did not wait for its interval");
        Assert.Contains("Other", pilot.Supplies.LastUsed);

        // the master switch off: nothing more
        p.AutoRecover = false;
        before = pilot.Supplies.Used;
        await DriveAsync(client, pilot, () => false, TimeSpan.FromSeconds(3));
        Assert.Equal(before, pilot.Supplies.Used);
    }

    [ClientInstallFact]
    public async Task Autoloot_outside_the_scripts_leaves_what_the_pick_up_filters_exclude()
    {
        const string account = "itap070loot";
        using GameClient client = await JoinAsync(account);
        (string potion, _) = Potions();
        string gear = ItemCatalog.Names.First(n => ItemCatalog.Number(n, "ItemType") == Looting.EquipmentType && ItemCatalog.Weight(n) >= 1f);
        Say($"spoils: {gear} (equipment) and {potion}");
        lock (World.Sync) Session(account).OfferSpoils(new[] { (gear, 1), (potion, 1) }, "(test spoils)");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(FarmBehaviour.SpoilsView)?.Items.Count == 2, Wait), "no spoils window");
        using PlayerAutopilot pilot = Autopilot(client);
        PickUpSettings pick = pilot.Profile.PickUp;
        pick.Always = true;
        pick.SkipWhite = true; // a catalogue item has no QualityLevel: white gear
        Assert.True(await DriveAsync(client, pilot, () => Owned(account, potion) == 1, TimeSpan.FromSeconds(8)), "the potion was not taken");
        await DriveAsync(client, pilot, () => false, TimeSpan.FromSeconds(2));
        Assert.Equal(0, Owned(account, gear));
        Assert.Equal("white gear left", pilot.Helpers.Looting.LastNote);

        // heavy: everything with a weight stays
        pick.SkipWhite = false;
        pick.SkipHeavy = true;
        await DriveAsync(client, pilot, () => false, TimeSpan.FromSeconds(2));
        Assert.Equal(0, Owned(account, gear));
        Assert.Equal("heavy item left", pilot.Helpers.Looting.LastNote);

        // Weight Warning Line: at the line nothing is taken, with the 0.70 warning
        pick.SkipHeavy = false;
        pick.LoadCheck = true;
        pick.LoadLine = 1;
        lock (World.Sync) Assert.True(Session(account).GiveItem(potion, 30));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        Say($"load {client.World.Self.Int("Load")} / {client.World.Self.Int("LoadMax")}");
        if (client.World.Self.Int("Load") * 100 >= client.World.Self.Int("LoadMax"))
        {
            await DriveAsync(client, pilot, () => false, TimeSpan.FromSeconds(2));
            Assert.Equal(0, Owned(account, gear));
            Assert.Equal(Looting.LoadWarning, pilot.Helpers.Looting.LastNote);
        }

        // no filter: taken; and with Open Autoloot off nothing runs outside the scripts
        pick.LoadCheck = false;
        Assert.True(await DriveAsync(client, pilot, () => Owned(account, gear) == 1, TimeSpan.FromSeconds(8)), "the gear was not taken without filters");
        Assert.True(pilot.Helpers.Looting.Taken >= 2);
    }

    private static void Slots(ItemView view, int capacity) => typeof(ItemView).GetProperty(nameof(ItemView.Capacity))!.SetValue(view, capacity);

    /// <summary>Owner 2026-12-29: neither weight setting holds back the four treasure map pieces. Everything else heavy is still left, and
    /// safe mode works as before.</summary>
    [ClientInstallTheory]
    [InlineData(true, false, "heavy item left")]
    [InlineData(false, true, Looting.LoadWarning)]
    [InlineData(true, true, Looting.LoadWarning)]
    public async Task Map_pieces_are_taken_whatever_the_weight_settings_say(bool skipHeavy, bool loadCheck, string why)
    {
        string account = "itappieces" + (skipHeavy ? "h" : "") + (loadCheck ? "l" : "");
        using GameClient client = await JoinAsync(account);
        string[] pieces = ["cbtsp1", "cbtsp2", "cbtsp3", "cbtsp4"];
        const string openSea = "cbtsp5";
        string heavy = ItemCatalog.Names.First(n => ItemCatalog.Number(n, "ItemType") == Looting.GoodsType && ItemCatalog.Weight(n) >= 1f);
        (string potion, _) = Potions();
        int had = Owned(account, heavy);
        lock (World.Sync)
        {
            ClientSession s = Session(account);
            if (loadCheck) Assert.True(s.GiveItem(potion, 30));
            s.OfferSpoils([.. pieces.Select(p => (p, 4)), (heavy, 1), (openSea, 1)], "(test spoils)");
        }
        Assert.True(await client.PumpUntilAsync(() => client.World.View(FarmBehaviour.SpoilsView)?.Items.Count == 6, Wait), "no spoils window");
        using PlayerAutopilot pilot = Autopilot(client);
        PickUpSettings pick = pilot.Profile.PickUp;
        (pick.SkipHeavy, pick.LoadCheck, pick.LoadLine, pick.Always) = (skipHeavy, loadCheck, 1, true);
        if (loadCheck) Assert.True(client.World.Self.Int("Load") * 100L >= client.World.Self.Int("LoadMax"), "the load is under the line");

        // safe mode as before: few free slots hold goods back; it never spoke of task articles, which the pieces are
        List<ItemSlot> spoils = pilot.Context.See.Items(FarmBehaviour.SpoilsView).ToList();
        ItemSlot piece = spoils.Single(i => i.Name == pieces[0]), goods = spoils.Single(i => i.Name == heavy);
        var tabs = new[] { ViewId.BagItems, ViewId.BagArticle, ViewId.BagEquip }.Select(v => client.World.View(v)).Where(v => v != null).Select(v => (View: v!, v!.Capacity)).ToList();
        foreach ((ItemView view, _) in tabs) Slots(view, view.Items.Count + 2);
        (string fewPiece, string fewGoods) = (Looting.Reason(pilot.Context, pick, piece), Looting.Reason(pilot.Context, pick, goods));
        foreach ((ItemView view, int capacity) in tabs) Slots(view, capacity);
        Assert.Equal(("", loadCheck ? Looting.BothWarning : Looting.SpaceWarning), (fewPiece, fewGoods));

        Assert.True(await DriveAsync(client, pilot, () => pieces.All(p => Owned(account, p) == 4), TimeSpan.FromSeconds(8)), "not every piece was taken");
        await DriveAsync(client, pilot, () => false, TimeSpan.FromSeconds(2));
        Assert.Equal((had, 0), (Owned(account, heavy), Owned(account, openSea)));
        Assert.Equal(why, pilot.Helpers.Looting.LastNote);
    }

    /// <summary>A land scene with weak monsters of at least two kinds within 60 m of each other (the lock has a choice).</summary>
    private (int Scene, AtlasMonster Spawn) FarmSpot()
    {
        foreach (var g in Atlas.Monsters.Where(m => !WorldAtlas.IsSeaKind(Atlas.KindOf(m.Scene)) && m.Level <= 8)
            .GroupBy(m => m.Scene).OrderBy(g => g.Min(m => m.Level)))
        {
            foreach (AtlasMonster a in g.OrderBy(m => m.Level))
                if (g.Any(b => b.Name != a.Name && Math.Abs(b.X - a.X) + Math.Abs(b.Z - a.Z) < 60f)) return (g.Key, a);
        }
        throw new InvalidOperationException("no land scene with two kinds of weak monsters together");
    }

    [ClientInstallFact]
    public async Task Farm_with_Active_Attack_off_only_waits_and_the_Auto_Attack_lock_keeps_to_one_kind()
    {
        const string account = "itap070farm";
        using GameClient client = await JoinAsync(account);
        (int scene, AtlasMonster spawn) = FarmSpot();
        Say($"farming in {Atlas.NameOf(scene)} ({scene}) near {spawn.Name} level {spawn.Level}");
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), "did not reach the scene");
        lock (World.Sync)
        {
            ClientSession s = Session(account);
            s.GainSkillExperience(s.FightingSkill(), 20000);
        }
        using PlayerAutopilot pilot = Autopilot(client);
        pilot.Profile.Farm.Radius = 80f;
        pilot.Profile.Farm.LevelsAbove = 99;
        pilot.Profile.Farm.Rest = false;
        pilot.Profile.Farm.Flee = false;
        pilot.Context.Nav.GoTo(spawn.X, spawn.Z, 4f);
        await DriveAsync(client, pilot, () => pilot.Context.Nav.Update() != OpenVCO.Bots.Navigation.NavStatus.Moving, TimeSpan.FromSeconds(60));

        // Passive Attack only: nothing is attacked while nothing attacks
        pilot.Profile.Farm.ActiveAttack = false;
        Assert.True(pilot.StartFarm(), pilot.LastEnd);
        int targeted = 0;
        await DriveAsync(client, pilot, () => false, TimeSpan.FromSeconds(6), () => { if (pilot.Farm.Target != 0 && client.World.Find(pilot.Farm.Target) is { } t && !pilot.Context.See.UnderAttack) targeted++; });
        Say("passive: " + pilot.Status);
        Assert.Equal(0, targeted);
        Assert.Equal(0, pilot.Farm.Kills);
        pilot.Stop();

        // Active Attack with the Auto-Attack lock: the kind of the first monster attacked, and no other
        pilot.Profile.Farm.ActiveAttack = true;
        pilot.Profile.Farm.AttackLock = true;
        Assert.True(pilot.StartFarm(), pilot.LastEnd);
        var models = new HashSet<int>();
        var around = new HashSet<string>();
        // UI-15: with open ground between them the server's walk alone brings the captain up to the monster. The farm steered him there as
        // well, each of its steps broke the server's attack off, and the two of them kept stepping about in front of each other.
        bool Open(OpenVCO.Client.World.Entity foe)
        {
            var (x, z) = pilot.Context.See.Position;
            var (fx, fz) = foe.PositionAt(GameClient.Now);
            return pilot.Context.Nav.Grid is not { } grid || grid.LineOfSight(x, z, fx, fz);
        }
        int steps = 0, issued = pilot.Context.Nav.MovesIssued;
        bool ok = await DriveAsync(client, pilot, () => pilot.Farm.Kills >= 2 || pilot.Mode == AutopilotMode.Off, TimeSpan.FromSeconds(150), () =>
        {
            if (pilot.Farm.Target != 0 && client.World.Find(pilot.Farm.Target) is { } t && !pilot.Context.See.UnderAttack) models.Add(t.Model);
            foreach (var m in pilot.Context.See.Monsters) if (pilot.Context.See.DistanceTo(m) < 80f) around.Add(m.Name);
            if (pilot.Context.Nav.MovesIssued != issued && pilot.Farm.Target != 0 && client.World.Find(pilot.Farm.Target) is { } foe && Open(foe)) steps++;
            issued = pilot.Context.Nav.MovesIssued;
        });
        Say($"steps of the farm's own on open ground: {steps}");
        Say($"lock: {pilot.Farm.Kills} kills of {pilot.Farm.LockedName} (model {pilot.Farm.LockedModel}), targets of models {string.Join(",", models)}; monsters around: {string.Join(", ", around)}; {pilot.Status} / {pilot.LastEnd}");
        Assert.True(ok && pilot.Farm.Kills >= 2, $"only {pilot.Farm.Kills} kills: {pilot.Status} / {pilot.LastEnd}");
        Assert.Equal(0, steps);
        Assert.NotEqual(0, pilot.Farm.LockedModel);
        Assert.All(models, m => Assert.Equal(pilot.Farm.LockedModel, m));
        pilot.Stop();

        // with none of the chosen kind about, the farm says what it waits for, whatever else stands around
        pilot.Farm.LockTo(1, "Bellwether");
        Assert.True(pilot.StartFarm(), pilot.LastEnd);
        Assert.True(await DriveAsync(client, pilot, () => pilot.Status.Contains("Waiting for more Bellwether (keeps to one kind of monster)", StringComparison.Ordinal), TimeSpan.FromSeconds(40)), pilot.Status);
        pilot.Stop();
    }
}
