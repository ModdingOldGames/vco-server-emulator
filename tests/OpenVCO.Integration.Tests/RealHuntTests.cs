using System.Text.Json.Nodes;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A lone captain hunts in real time against the real server, with an older version's monsters and with today's (coordinator 2026-12-31,
/// to check the simulated table "Levelling speed for the owner"). A measurement without a pass mark: it runs only when
/// OPENVCO_LEVELLING_BEFORE names the older version's folder with data/game in it. Both sides have today's rules, prices and spoils; only
/// the monsters of the two areas differ. OPENVCO_REAL_MINUTES: length of a run (15); OPENVCO_REAL_AT_ONCE: runs at a time (2).
/// By hand: he takes the nearest he dares over the whole area. Autopilot: the window's defaults from one spot. Both rest, flee and
/// pick up as the autopilot does, without potions. The fallen are back after a minute.
/// </summary>
[Collection("server")]
public sealed class RealHuntTests(ITestOutputHelper output)
{
    private static readonly (int Scene, string Name, int Level)[] Places = [(1032999, "Alexander Suburb", 26), (1508001, "Sicily Inland", 20)];

    private static double Setting(string name, double otherwise)
        => double.TryParse(Environment.GetEnvironmentVariable(name), System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : otherwise;

    private readonly object _log = new();

    private void Say(string line)
    {
        lock (_log)
        {
            output.WriteLine(line);
            if (Environment.GetEnvironmentVariable("OPENVCO_REAL_LOG") is { Length: > 0 } path) File.AppendAllText(path, line + Environment.NewLine);
        }
    }

    [Client070InstallFact]
    public async Task A_quarter_of_an_hour_by_hand_and_on_autopilot_before_and_now()
    {
        if (Environment.GetEnvironmentVariable("OPENVCO_LEVELLING_BEFORE") is not { Length: > 0 } old) return;
        string before = WithMonstersOf(old);
        using var room = new SemaphoreSlim((int)Setting("OPENVCO_REAL_AT_ONCE", 2));
        var runs = new List<Task>();
        foreach (bool byHand in new[] { true, false })
            foreach ((int Scene, string Name, int Level) place in Places)
                foreach (bool now in new[] { false, true })
                    runs.Add(Task.Run(async () =>
                    {
                        await room.WaitAsync();
                        try { await Hunt(now ? TestEnvironment.RepositoryRoot : before, now, place, byHand); }
                        finally { room.Release(); }
                    }));
        await Task.WhenAll(runs);
    }

    /// <summary>A copy of today's data in which the two areas have the older version's monsters.</summary>
    private static string WithMonstersOf(string old)
    {
        string root = TestFolders.New("before"), from = Path.Combine(TestEnvironment.RepositoryRoot, "data"), to = Path.Combine(root, "data");
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        Directory.CreateDirectory(Path.Combine(root, "config"));
        File.Copy(Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"), Path.Combine(root, "config", "emulator.json"));
        foreach (string name in new[] { "monsters.json", Path.Combine("generated", "monsters.json") })
        {
            string file = Path.Combine(to, "game", name);
            JsonNode present = JsonNode.Parse(File.ReadAllText(file))!, former = JsonNode.Parse(File.ReadAllText(Path.Combine(old, "data", "game", name)))!;
            JsonArray a = present as JsonArray ?? present["Spawns"]!.AsArray(), b = former as JsonArray ?? former["Spawns"]!.AsArray();
            static bool Here(JsonNode? m) => Places.Any(p => p.Scene == (int?)m!["Scene"]);
            for (int i = a.Count - 1; i >= 0; i--) if (Here(a[i])) a.RemoveAt(i);
            foreach (JsonNode? m in b.Where(Here)) a.Add(m!.DeepClone());
            File.WriteAllText(file, present.ToJsonString());
        }
        return root;
    }

    private async Task Hunt(string root, bool now, (int Scene, string Name, int Level) place, bool byHand)
    {
        string title = $"{place.Name} at {place.Level}, {(byHand ? "by hand" : "autopilot")}, {(now ? "today's monsters" : "0.3.2's monsters")}";
        string work = TestFolders.New("hunt");
        Directory.CreateDirectory(work);
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.BindAddress = settings.PublicAddress = "127.0.0.1";
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.Population.Enabled = false;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        World world = server.Context.World;
        GameData data = server.Context.Data;
        WorldAtlas atlas = WorldAtlas.Load(Path.Combine(root, "data", "game"), OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath)));

        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "realhunt", Password = "secret" });
        await client.JoinAsync("Realhunt");
        ClientSession? me = null;
        Assert.True(await client.PumpUntilAsync(() => { lock (world.Sync) return (me = world.FindPlayer("Realhunt")) is { InWorld: true }; }, TimeSpan.FromSeconds(20)), title + ": not in the world");
        ClientSession s = me!;
        List<MonsterDefinition> stand = data.Monsters.InScene(place.Scene).Where(m => m.SummonedBy.Length == 0).ToList();

        async Task Go()
        {
            lock (world.Sync)
            {
                if (s.Hp <= 0) typeof(ClientSession).GetMethod("StandUp", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(s, [s.MaxHp]);
                s.Travel(place.Scene);
            }
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == place.Scene && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(20)), title + ": not in the area");
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        }

        lock (world.Sync)
        {
            InstanceBalanceTests.EquipFighter(s, 1, "SKILL_SWORD", place.Level, place.Level);
            s.SetHp(s.MaxHp);
        }
        await Go();
        using var pilot = new PlayerAutopilot(client, atlas, TestEnvironment.ClientPath, _ => { }, seed: 7);
        // from one spot: the one nearest to where he arrives with four he may take inside 40 m
        (float X, float Z) door = pilot.Context.See.Position, spot = door;
        List<MonsterDefinition> prey = stand.Where(m => m.Level <= place.Level + pilot.Profile.Farm.LevelsAbove && !m.Guard && m.Boss.Length == 0).ToList();
        float Off(MonsterDefinition m, (float X, float Z) p) => MathF.Sqrt((m.X - p.X) * (m.X - p.X) + (m.Z - p.Z) * (m.Z - p.Z));
        if (byHand) pilot.Profile.Farm.Radius = 2000f;
        else if (prey.Where(m => prey.Count(o => Off(o, (m.X, m.Z)) <= 40f) >= 4).MinBy(m => Off(m, door)) is { } first) spot = (first.X, first.Z);

        long Learnt() => Enumerable.Range(1, Math.Max(0, s.SkillLevel("SKILL_SWORD") - 1)).Sum(l => (long)data.Rules.Skills.ExperienceToNext(l)) + s.Character.SkillExperience.GetValueOrDefault("SKILL_SWORD");
        long Worth() => (s.Character.Bags ?? []).Where(b => b.Key != ViewId.Equipped).SelectMany(b => b.Value.Values)
            .Sum(i => (long)i.Amount * (FoundGoods.Is(i.Name) ? FoundGoods.PriceOf(i.Name) : data.SellBackOf(i.Name)));
        int Deaths() => stand.Sum(m => world.Monster(m).Deaths);
        (long Xp, long Vocation, long Coins, long Spoils, int Kills) Count() { lock (world.Sync) return (Learnt(), s.Character.VocationExp, s.Money, Worth(), Deaths()); }

        double minutes = Setting("OPENVCO_REAL_MINUTES", 15);
        var start = Count();
        int fell = 0;
        var idle = new Dictionary<string, double>();
        DateTime begun = GameClock.UtcNow, last = begun;
        while ((GameClock.UtcNow - begun).TotalMinutes < minutes)
        {
            bool down;
            lock (world.Sync) down = s.Hp <= 0 || s.Scene != place.Scene;
            if (down || pilot.Mode == AutopilotMode.Off)
            {
                if (down)
                {
                    fell++;
                    pilot.Stop();
                    Say($"  {title}: fell after {(GameClock.UtcNow - begun).TotalMinutes:F1} min");
                    await client.PumpUntilAsync(() => false, TimeSpan.FromMinutes(1));
                    await Go();
                    lock (world.Sync) s.SetHp(s.MaxHp);
                }
                else if (last != begun) Say($"  {title}: stopped after {(GameClock.UtcNow - begun).TotalMinutes:F1} min: {pilot.LastEnd}");
                if (!byHand) lock (world.Sync) s.TeleportTo(spot.X, spot.Z);
                await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1.5));
                pilot.Tick();
                if (!pilot.StartFarm()) { Say($"  {title}: cannot start: {pilot.LastEnd}"); await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(5)); }
                last = GameClock.UtcNow;
            }
            client.Pump();
            pilot.Tick();
            DateTime at = GameClock.UtcNow;
            string doing = pilot.Status.Split(':', '(', '.')[0].Trim();
            if (doing.StartsWith("Fighting", StringComparison.Ordinal)) doing = "Fighting";
            idle[doing] = idle.GetValueOrDefault(doing) + (at - last).TotalSeconds;
            last = at;
            await Task.Delay(100);
        }
        var end = Count();
        double hours = (GameClock.UtcNow - begun).TotalHours;
        Say($"REAL {title}: {stand.Count} monsters, {end.Kills - start.Kills} killed in {hours * 60:F1} min, fell {fell}; an hour: {(end.Kills - start.Kills) / hours:F0} kills, {(end.Xp - start.Xp) / hours:F0} sword XP, "
            + $"{(end.Vocation - start.Vocation) / hours:F0} profession, {(end.Coins - start.Coins) / hours:F0} coins, {(end.Spoils - start.Spoils) / hours:F0} spoils; sword level at the end {s.SkillLevel("SKILL_SWORD")}; "
            + string.Join(", ", idle.OrderByDescending(i => i.Value).Take(6).Select(i => $"{i.Key} {i.Value:F0} s")));
    }
}
