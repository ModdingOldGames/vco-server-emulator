using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Active equipment item skills for players (ClientSession.ItemSkills, docs/buffs.md "Active item skills"): a worn piece's
/// skill with a cooldown is a row of the UniqueSkill table, goes to the land bar, is used by the player (SP, cooldown, buff),
/// leaves table and bar when the piece comes off, keeps its cooldown over a change of gear, and is never used for a player
/// by the server.
/// </summary>
[Collection("server")]
public sealed class ItemSkillTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Armour = "ZZB001038";
    private const string Skill = "BF2124";
    private const int Slot = 5;
    private readonly ServerFixture _fixture;

    public ItemSkillTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    private ClientSession? FindSession(string account)
    {
        lock (World.Sync) return World.Sessions.FirstOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(string account, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(FindSession(account)!);
    }

    private static int Row(GameClient c, string key)
    {
        ClientTable? t = c.World.Table("UniqueSkill");
        if (t == null) return -1;
        int name = t.ColumnIndex("Name");
        return t.Rows.FindIndex(row => Convert.ToString(row[name]) == key);
    }

    private static bool OnBar(GameClient c, string key)
    {
        ClientTable? t = c.World.Table("Shortcut");
        if (t == null) return false;
        int kind = t.ColumnIndex("Kind"), name = t.ColumnIndex("Name");
        return t.Rows.Any(row => Convert.ToInt32(row[kind]) == ClientSession.SkillShortcutKind && Convert.ToString(row[name]) == key);
    }

    private void Wear(string account) => OnServer(account, s =>
    {
        s.Character.Bags ??= [];
        if (!s.Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) s.Character.Bags[ViewId.Equipped] = worn = [];
        worn[Slot] = new ItemStack { Name = Armour, Amount = 1 };
        s.RefreshStats();
        return true;
    });

    [Client070InstallFact]
    public async Task A_worn_active_skill_is_on_the_bar_used_by_the_player_and_keeps_its_cooldown()
    {
        const string account = "itemskill1";
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var reloads = new List<string>();
        var notices = new List<string>();
        client.ScriptReceived += m => { lock (reloads) if (m.Text.StartsWith("UniqueSkillReload " + Skill, StringComparison.Ordinal)) reloads.Add(m.Text); };
        client.SystemMessageReceived += m => { lock (notices) notices.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => FindSession(account) != null && client.World.Table("Shortcut") != null, Wait), "not in the world");
        Assert.Equal(-1, Row(client, Skill));
        OnServer(account, s => { Research070Helpers.SetVocation(_fixture.Server!.Context, s, 120); s.RefreshStats(); return true; });

        Wear(account);
        Assert.True(await client.PumpUntilAsync(() => Row(client, Skill) >= 0 && OnBar(client, Skill), Wait), "the worn skill is not in the UniqueSkill table and on the bar");
        ClientTable table = client.World.Table("UniqueSkill")!;
        object[] row = table.Rows[Row(client, Skill)];
        Assert.Equal(Armour, Convert.ToString(row[table.ColumnIndex("Skill")]));
        Assert.Equal(ClientSession.GridOnLand, Convert.ToInt32(row[table.ColumnIndex("Value")]));
        // worn, not used: no stats yet
        int maxHp = OnServer(account, s => s.MaxHp);
        Assert.False(OnServer(account, s => s.HasBuff(Skill)));

        // the server never uses it for a player, even below the guard threshold
        OnServer(account, s => { s.SetHp(s.MaxHp / 3); s.ReduceTaken(10); return true; });
        Assert.False(OnServer(account, s => s.HasBuff(Skill)));

        OnServer(account, s => { s.SetSp(s.MaxSp); return true; });
        int sp = OnServer(account, s => s.Sp);
        client.UseSkill(Row(client, Skill));
        Assert.True(await client.PumpUntilAsync(() => OnServer(account, s => s.HasBuff(Skill)), Wait), "using the row gave no buff");
        Assert.Equal(sp - 100, OnServer(account, s => s.Sp));
        Assert.Equal(maxHp + 2000, OnServer(account, s => s.MaxHp));
        Assert.True(await client.PumpUntilAsync(() => { lock (reloads) return reloads.Any(r => r.EndsWith(" 120000", StringComparison.Ordinal)); }, Wait), "no cooldown for the icon");

        // taken off: row and bar cell go, the buff runs on
        client.Unequip(Slot);
        Assert.True(await client.PumpUntilAsync(() => Row(client, Skill) < 0 && !OnBar(client, Skill), Wait), "the skill stayed after the piece came off");

        // worn again: back on the bar, the cooldown still running
        OnServer(account, s => { s.RemoveBuff(Skill); foreach (Dictionary<int, ItemStack> bag in s.Character.Bags!.Values) foreach (int k in bag.Where(p => p.Value.Name == Armour).Select(p => p.Key).ToList()) bag.Remove(k); return true; });
        Wear(account);
        Assert.True(await client.PumpUntilAsync(() => Row(client, Skill) >= 0 && OnBar(client, Skill), Wait), "not offered again when worn again");
        Assert.InRange(OnServer(account, s => s.ItemSkillCooldownLeft(Skill)), 100, 120);
        client.UseSkill(Row(client, Skill));
        Assert.True(await client.PumpUntilAsync(() => { lock (notices) return notices.Any(n => n.Contains("ready again", StringComparison.Ordinal)); }, Wait), "the cooldown was reset by the change of gear");
        Assert.False(OnServer(account, s => s.HasBuff(Skill)));
    }

    private static int Cell(GameClient c, string key)
    {
        ClientTable? t = c.World.Table("Shortcut");
        if (t == null) return -1;
        int index = t.ColumnIndex("Index"), kind = t.ColumnIndex("Kind"), name = t.ColumnIndex("Name");
        object[]? row = t.Rows.FirstOrDefault(r => Convert.ToInt32(r[kind]) == ClientSession.SkillShortcutKind && Convert.ToString(r[name]) == key);
        return row == null ? -1 : Convert.ToInt32(row[index]);
    }

    private static int ShortcutRow(GameClient c, string key)
    {
        ClientTable t = c.World.Table("Shortcut")!;
        int kind = t.ColumnIndex("Kind"), name = t.ColumnIndex("Name");
        return t.Rows.FindIndex(r => Convert.ToInt32(r[kind]) == ClientSession.SkillShortcutKind && Convert.ToString(r[name]) == key);
    }

    private void TakeOff(string account) => OnServer(account, s =>
    {
        s.Character.Bags![ViewId.Equipped].Remove(Slot);
        s.RefreshStats();
        return true;
    });

    [Client070InstallFact]
    public async Task Wearing_the_piece_again_keeps_the_players_cell_or_his_removal()
    {
        const string account = "itemskill2";
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => FindSession(account) != null && client.World.Table("Shortcut") != null, Wait), "not in the world");
        Wear(account);
        Assert.True(await client.PumpUntilAsync(() => Cell(client, Skill) >= 0, Wait), "not on the bar");

        // moved by the player to cell 30: worn again, it comes back there
        client.RemoveShortcut(ShortcutRow(client, Skill));
        Assert.True(await client.PumpUntilAsync(() => Cell(client, Skill) < 0, Wait), "not removed");
        client.AddShortcut(30, ClientSession.SkillShortcutKind, Skill);
        Assert.True(await client.PumpUntilAsync(() => Cell(client, Skill) == 30, Wait), "not moved");
        TakeOff(account);
        Assert.True(await client.PumpUntilAsync(() => Cell(client, Skill) < 0, Wait), "still on the bar without the piece");
        Wear(account);
        Assert.True(await client.PumpUntilAsync(() => Cell(client, Skill) == 30, Wait), "not back in the player's cell");

        // removed by the player: worn again, it stays off
        client.RemoveShortcut(ShortcutRow(client, Skill));
        Assert.True(await client.PumpUntilAsync(() => Cell(client, Skill) < 0, Wait), "not removed");
        TakeOff(account);
        Wear(account);
        Assert.True(await client.PumpUntilAsync(() => Row(client, Skill) >= 0, Wait), "no row");
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        Assert.Equal(-1, Cell(client, Skill));
    }

    [Fact]
    public void Damage_reduction_from_several_sources_is_capped()
    {
        Assert.Equal(100, CombatRules.Taken(100, 0));
        Assert.Equal(60, CombatRules.Taken(100, -40));
        Assert.Equal(25, CombatRules.Taken(100, -75));
        Assert.Equal(25, CombatRules.Taken(100, -540));
        Assert.Equal(1, CombatRules.Taken(2, -75));
        Assert.Equal(150, CombatRules.Taken(100, 50));
    }
}
