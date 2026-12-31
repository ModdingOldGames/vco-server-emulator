using System.Text.RegularExpressions;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Buffs and debuffs (docs/buffs.md): the client's text table 10 ("ut 10\bkey\blevel\bseconds", "dt 10\bkey", "ct 10" on the
/// buffed object's id), articles that give buffs, monster/sea debuffs, ticks, expiry, cleansing, persistence and the
/// csBuffTable answer for a selected player.
/// </summary>
[Collection("server")]
public sealed class BuffTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<ScriptMessage>> _scripts = new();
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public BuffTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private World World => _fixture.Server!.Context.World;

    private GameData Data => _fixture.Server!.Context.Data;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var scripts = new List<ScriptMessage>();
        var notices = new List<string>();
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message); };
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _scripts[client] = scripts;
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => FindSession(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? FindSession(string account)
    {
        lock (World.Sync) return World.Sessions.FirstOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private ClientSession Session(GameClient client) => FindSession(client.Options.Account)!;

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Session(client));
    }

    private bool Got(GameClient client, Func<ScriptMessage, bool> match)
    {
        lock (_scripts[client]) return _scripts[client].Any(match);
    }

    private static bool BuffRow(ScriptMessage message, string key, int objectId = ProtocolConstants.SelfObjectId)
        => message.ObjectId == objectId && message.Text.StartsWith("ut 10\b" + key + "\b", StringComparison.Ordinal);

    private static bool BuffGone(ScriptMessage message, string key, int objectId = ProtocolConstants.SelfObjectId)
        => message.ObjectId == objectId && message.Text == "dt 10\b" + key;

    private void Forget(GameClient client)
    {
        lock (_scripts[client]) _scripts[client].Clear();
    }

    [ClientInstallFact]
    public void Buff_catalogue_comes_from_the_client_with_parsed_effects()
    {
        BuffCatalog buffs = Data.Buffs;
        bool v070 = OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath) == OpenVCO.Formats.ClientVersion.V070;
        // the client's own; the effects of the overland expeditions (data/game/overland/effects.json) stand beside them
        Assert.Equal(v070 ? 856 : 103, buffs.ByKey.Keys.Count(key => !key.StartsWith("ROAD_", StringComparison.Ordinal)));
        BuffDefinition poison = buffs.Find("ZhongDu1")!;
        Assert.True(poison.Debuff);
        Assert.Equal(60, poison.Seconds);
        Assert.Contains(poison.Ticks, t => t.Stat == "HP" && t.Amount == -20 && t.Every == 5);
        Assert.Equal(5, buffs.Find("AT1")!.Effect("AT"));
        Assert.Equal("AT1", buffs.ForItem("NEW_004")!.Key);
        if (!v070) return;
        Assert.Equal(60, buffs.Find("BF0511")!.Effect("AT"));
        Assert.Equal("BF0511", buffs.ForItem("DJ003159")!.Key);
        Assert.True(buffs.Find("BF0501")!.RealTime);
        Assert.True(buffs.Find("BF0501")!.Has("KeepItems"));
        Assert.Equal(100, buffs.Find("BF0534")!.Effect("ExpPercent"));
        Assert.Equal("SKILL_NAVIGATE", buffs.Find("BF0320")!.Practice);
        Assert.Contains(buffs.Find("JuLang2")!.Ticks, t => t.Stat == "Hull" && t.Amount == -500);
        Assert.Contains(buffs.Find("BaiXieZheng1")!.Ticks, t => t.Stat == "Sailors");
        Assert.Contains(Data.Npcs.Values, npc => npc.Id == GameData.ApothecaryId && npc.Shop![17].Contains("DJ003159"));
    }

    /// <summary>
    /// The parsed effects go the way the 0.70 text says: "Damage Reduction by 20" (Hidden Dragon, God Slaying, Evil Light, the
    /// stones) is less damage taken, not less dealt; a debuff that "reduces" lowers; damage over time, healing, cannon, sailor,
    /// sail and hull damage are not the land blow's damage modifier.
    /// </summary>
    [Client070InstallFact]
    public void Buff_texts_and_effect_signs_agree()
    {
        var faults = new List<string>();
        foreach (BuffDefinition b in Data.Buffs.ByKey.Values)
        {
            string text = b.Text;
            string verbs = Regex.Replace(text, "damage reduction", "", RegexOptions.IgnoreCase);
            bool lowers = Regex.IsMatch(verbs, @"reduc|decreas|lower", RegexOptions.IgnoreCase), raises = Regex.IsMatch(verbs, @"increas|\badds?\b|grants?|gives?", RegexOptions.IgnoreCase);
            string at = $"{b.Key} {b.Title} {string.Join(",", b.Effects.Select(e => e.Key + "=" + e.Value))} <- {text}";
            if (Regex.IsMatch(text, @"damage reduction by \d+", RegexOptions.IgnoreCase) && (b.Effect("DamageReducePercent") <= 0 || b.Effect("DamagePercent") < 0)) faults.Add("damage reduction: " + at);
            if (Regex.IsMatch(text, @"reduces? damage taken by", RegexOptions.IgnoreCase) && b.Effect("DamageTakenPercent") >= 0) faults.Add("damage taken: " + at);
            if (Regex.IsMatch(Regex.Replace(text, @"\b(?:cannon|sailor|sail|hull|mine|ramming) damage", "", RegexOptions.IgnoreCase), @"increases?[^.]*?\bdamage(?: bonus| upper limit)? (?:by|both) \d+", RegexOptions.IgnoreCase) && b.Effect("DamagePercent") <= 0) faults.Add("damage bonus: " + at);
            if (b.Effect("DamagePercent") != 0 && !Regex.IsMatch(Regex.Replace(text, @"suffers damage|damages the target|cannon damage|(?:sailor|sail|hull|mine|ramming) damage|damage control|damage reduction|takes \d+ damage", "", RegexOptions.IgnoreCase), @"\bdamage", RegexOptions.IgnoreCase))
                faults.Add("damage modifier from text without one: " + at);
            if (lowers && !raises)
                foreach ((string stat, int value) in b.Effects)
                    if (value > 0 && stat is not ("CritResistPercent" or "ShipDodgePercent" or "DamageReducePercent")) faults.Add($"{stat} raised by a text that only lowers: " + at);
            if (raises && !lowers)
                foreach ((string stat, int value) in b.Effects)
                    if (value < 0) faults.Add($"{stat} lowered by a text that only raises: " + at);
        }
        _output.WriteLine(string.Join("\n", faults));
        Assert.True(faults.Count == 0, faults.Count + " buffs disagree with their text:\n" + string.Join("\n", faults.Take(40)));
    }

    [ClientInstallFact]
    public async Task An_article_buff_raises_the_stat_and_shows_an_icon_row_with_seconds()
    {
        GameClient client = await JoinAsync("bufftester1");
        int before = OnServer(client, s => s.Properties.Int("AT"));
        int slot = OnServer(client, s =>
        {
            Assert.True(s.GiveItem("NEW_004", 1));
            return s.Items.First(pair => pair.Value.Name == "NEW_004").Key;
        });
        client.UseItem(ViewId.BagItems, slot);
        Assert.True(await client.PumpUntilAsync(() => Got(client, m => BuffRow(m, "AT1")), Wait), "no ut row for AT1");
        ScriptMessage row;
        lock (_scripts[client]) row = _scripts[client].Last(m => BuffRow(m, "AT1"));
        string[] cells = row.Text[3..].Split('\b');
        Assert.Equal(new[] { "10", "AT1", "1" }, cells[..3]);
        Assert.InRange(int.Parse(cells[3]), 110, 120);
        Assert.Equal(before + 5, OnServer(client, s => s.Properties.Int("AT")));
        Assert.False(OnServer(client, s => s.Items.Values.Any(i => i.Name == "NEW_004")));
        client.Dispose();
    }

    [ClientInstallFact]
    public async Task A_buff_wears_off_and_the_stat_returns()
    {
        GameClient client = await JoinAsync("bufftester2");
        int before = OnServer(client, s => s.Properties.Int("DF"));
        Assert.True(OnServer(client, s => s.ApplyBuff("DF1", 2, "test")));
        Assert.Equal(before + 10, OnServer(client, s => s.Properties.Int("DF")));
        Assert.True(await client.PumpUntilAsync(() => Got(client, m => BuffGone(m, "DF1")) && !OnServer(client, s => s.HasBuff("DF1")), Wait), "DF1 never wore off");
        Assert.Equal(before, OnServer(client, s => s.Properties.Int("DF")));
        // the notice comes in its own packet, possibly after the table line the loop above stopped on (flaky under load)
        Assert.True(await client.PumpUntilAsync(() => { lock (_notices[client]) return _notices[client].Any(n => n.Contains("has worn off")); }, Wait), "no 'has worn off' notice");
        client.Dispose();
    }

    [ClientInstallFact]
    public async Task Poison_ticks_hp_away_and_an_antidote_cures_it()
    {
        GameClient client = await JoinAsync("bufftester3");
        int hp = OnServer(client, s => { s.SetHp(s.MaxHp); return s.Hp; });
        // Every HP value the server sends: regeneration (every 6 s, possibly in the same world tick as the poison's 5 s
        // tick) tops a full character up again at once, so polling the session's HP can miss the dip; the packets cannot.
        int lowest = int.MaxValue;
        client.StatsChanged += values =>
        {
            if (values.TryGetValue("HP", out object? value)) lowest = Math.Min(lowest, Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture));
        };
        Assert.True(OnServer(client, s => s.ApplyBuff("ZhongDu1", 0, "test snake")));
        Assert.True(await client.PumpUntilAsync(() => lowest <= hp - 20, TimeSpan.FromSeconds(30)), $"poison did not tick (lowest HP seen {lowest}, full {hp})");
        int slot = OnServer(client, s =>
        {
            Assert.True(s.GiveItem("IDName00003655", 1));
            return s.Items.First(pair => pair.Value.Name == "IDName00003655").Key;
        });
        // Only what the antidote causes: applying the poison over one saved from an earlier run replaces its row (dt + ut).
        Forget(client);
        client.UseItem(ViewId.BagItems, slot);
        Assert.True(await client.PumpUntilAsync(() => Got(client, m => BuffGone(m, "ZhongDu1")) && !OnServer(client, s => s.HasBuff("ZhongDu1")), TimeSpan.FromSeconds(30)),
            "antidote did not cure");
        Assert.False(OnServer(client, s => s.HasBuff("ZhongDu1")));
        client.Dispose();
    }

    [ClientInstallFact]
    public async Task Stacks_refresh_and_cap_and_stun_blocks_stunts()
    {
        GameClient client = await JoinAsync("bufftester4");
        int before = OnServer(client, s => s.Properties.Int("AT"));
        OnServer(client, s => { for (int i = 0; i < 5; i++) s.ApplyBuff("AT1", 60, "test", stack: true); return 0; });
        Assert.Equal(ClientSession.MaxBuffStacks, OnServer(client, s => s.BuffStacks("AT1")));
        Assert.Equal(before + 5 * ClientSession.MaxBuffStacks, OnServer(client, s => s.Properties.Int("AT")));
        string? stun = Data.Buffs.ByKey.Values.FirstOrDefault(b => b.Has("Stun"))?.Key;
        if (stun == null) return; // beta 1.21 has no vertigo buff
        Assert.True(OnServer(client, s => s.ApplyBuff(stun, 5, "test")));
        Assert.True(OnServer(client, s => s.Stunned));
        client.Dispose();
    }

    [ClientInstallFact]
    public async Task Buffs_survive_a_relog_and_are_shown_again()
    {
        GameClient client = await JoinAsync("bufftester5");
        Assert.True(OnServer(client, s => s.ApplyBuff("MaxHP1", 600, "test")));
        OnServer(client, s => { s.Save(); return 0; });
        client.Dispose();
        Assert.True(await Task.Run(async () =>
        {
            for (int i = 0; i < 50 && FindSession("bufftester5") != null; i++) await Task.Delay(100);
            return FindSession("bufftester5") == null;
        }), "old session still there");
        GameClient again = await JoinAsync("bufftester5");
        Assert.True(OnServer(again, s => s.HasBuff("MaxHP1")));
        Assert.InRange(OnServer(again, s => s.BuffSecondsLeft("MaxHP1")), 500, 600);
        Assert.True(await again.PumpUntilAsync(() => Got(again, m => BuffRow(m, "MaxHP1")), Wait), "restored buff not shown");
        again.Dispose();
    }

    [ClientInstallFact]
    public async Task A_selected_player_buffs_answer_csBuffTable()
    {
        GameClient a = await JoinAsync("bufftester6");
        GameClient b = await JoinAsync("bufftester7");
        int aId = OnServer(a, s => s.ObjectId);
        OnServer(a, s => s.ApplyBuff("Dodge1", 60, "test"));
        lock (World.Sync) Session(b).SelectPlayer(Session(a));
        Forget(b);
        b.Command("csBuffTable");
        Assert.True(await b.PumpUntilAsync(() => Got(b, m => BuffRow(m, "Dodge1", aId)), Wait), "no target buff rows");
        OnServer(a, s => s.ApplyBuff("AT1", 60, "test"));
        Assert.True(await b.PumpUntilAsync(() => Got(b, m => BuffRow(m, "AT1", aId)), Wait), "watcher not told of a new buff");
        a.Dispose();
        b.Dispose();
    }

    [Client070InstallFact]
    public async Task Cleansing_removes_debuffs_and_immunity_refuses_new_ones()
    {
        GameClient client = await JoinAsync("bufftester8");
        OnServer(client, s => s.ApplyBuff("ZhongDu1", 0, "test"));
        Assert.True(OnServer(client, s => s.ApplyBuff("BF0947", 30, "test")));
        Assert.False(OnServer(client, s => s.HasBuff("ZhongDu1")));
        Assert.False(OnServer(client, s => s.ApplyBuff("HuanMan1", 0, "test")));
        client.Dispose();
    }

    [Client070InstallFact]
    public async Task Blessed_pellet_gives_no_extra_experience_and_guardian_spell_is_real_time()
    {
        GameClient client = await JoinAsync("bufftester9");
        long before = OnServer(client, s => (long)s.Character.SkillExperience.GetValueOrDefault("SKILL_HAND"));
        OnServer(client, s => { s.GainSkillExperience("SKILL_HAND", 10); return 0; });
        long plain = OnServer(client, s => (long)s.Character.SkillExperience.GetValueOrDefault("SKILL_HAND")) - before;
        OnServer(client, s => s.ApplyBuff("BF0537", 0, "test"));
        before = OnServer(client, s => (long)s.Character.SkillExperience.GetValueOrDefault("SKILL_HAND"));
        OnServer(client, s => { s.GainSkillExperience("SKILL_HAND", 10); return 0; });
        long doubled = OnServer(client, s => (long)s.Character.SkillExperience.GetValueOrDefault("SKILL_HAND")) - before;
        _output.WriteLine($"plain {plain}, blessed {doubled}");
        // an item-mall booster (no-cash-shop.json): even when a GM applies it, no extra experience (AGENTS.md)
        Assert.Equal(plain, doubled);
        OnServer(client, s => s.ApplyBuff("BF0501", 0, "test"));
        Assert.True(OnServer(client, s => s.KeepsItemsOnDeath));
        Assert.InRange(OnServer(client, s => s.BuffSecondsLeft("BF0501")), 3590, 3600);
        client.Dispose();
    }
}
