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
/// Every wearable article (weapons, tools, clothes, hats, rings...) can be put on with the right-click request the client
/// sends ("Select view 2 index"), once the character has the article's NeedSkill at exactly NeedSkillLevel (NeedAnySkill,
/// NeedRank and the male / female cut likewise). Granted with the GM command /skill, as QA does in play mode. Reported per
/// family (GoodsType, WearProp, NeedSkill, cut).
/// </summary>
[Collection("server")]
public sealed class WearableFamiliesTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int MaleFace = 3101001, FemaleFace = 3101002;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly List<string> _notices = [];

    public WearableFamiliesTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private World World => _fixture.Server!.Context.World;

    private sealed record Article(string Name, string Family, string Skill, int Level, string AnySkill, int AnyLevel, int Rank, int? Sex);

    private static Article Describe(string name)
    {
        IReadOnlyDictionary<string, object> properties = ItemCatalog.Find(name)!;
        string Text(string key) => properties.TryGetValue(key, out object? value) ? value as string ?? "" : "";
        int? sex = ItemCatalog.NeedSex(name);
        string skill = Text("NeedSkill"), any = Text("NeedAnySkill");
        string cut = sex == null ? "" : sex == ItemSex.Female ? " female" : " male";
        string family = $"{Text("GoodsType")}/{(Text("WearProp") is { Length: > 0 } wear ? wear : "-")}/{(skill.Length > 0 ? skill : any.Length > 0 ? "any:" + any : "-")}{cut}";
        return new Article(name, family, skill, Math.Max(1, ItemCatalog.Number(name, "NeedSkillLevel")), any,
            Math.Max(1, ItemCatalog.Number(name, "NeedAnySkillLevel")), ItemCatalog.Number(name, "NeedRank"), sex);
    }

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.First(s => s.Name == client.Options.Account));
    }

    private static bool ClientWears(GameClient client, string name)
        => client.World.Views.TryGetValue(ViewId.Equipped, out ItemView? view) && view.Items.Values.Any(item => item.TryGetValue("Name", out object? n) && n as string == name);

    private async Task SetSkill(GameClient client, string skill, int level)
    {
        if (skill.StartsWith("SKILL_", StringComparison.Ordinal) && OnServer(client, session => session.SkillLevel(skill)) == level) return;
        lock (_notices) _notices.Clear();
        client.Say($"/skill {skill} {level}");
        Assert.True(await client.PumpUntilAsync(() => { lock (_notices) return _notices.Any(text => text.Contains(" is now level", StringComparison.Ordinal) || text.StartsWith("no skill", StringComparison.Ordinal)); }, Wait), $"no /skill answer for {skill} {level}");
        lock (_notices) Assert.DoesNotContain(_notices, text => text.StartsWith("no skill", StringComparison.Ordinal));
    }

    // The report: "/skill gun", "/skill musket", "/skill rifle" (no such skills) and the Long-barrel Gun (IDName00003554,
    // model 4001350, NeedSkill SKILL_SHOT 31) would not go on. The words now reach SKILL_SHOT, and the refusal names the skill.
    [Client070InstallFact]
    public async Task Long_barrel_gun_names_its_skill_and_equips_at_shooting_31()
    {
        const string longBarrelGun = "IDName00003554";
        Assert.Equal("SKILL_SHOT", ItemCatalog.Text(longBarrelGun, "NeedSkill"));
        Assert.Equal(31, ItemCatalog.Number(longBarrelGun, "NeedSkillLevel"));
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itlonggun", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        client.SystemMessageReceived += message => { lock (_notices) _notices.Add(message.Text); };
        await client.JoinAsync("itlonggun");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        await SetSkill(client, "musket", 30);
        Assert.Equal(30, OnServer(client, session => session.SkillLevel("SKILL_SHOT")));
        int slot = OnServer(client, session =>
        {
            session.Bags[ViewId.BagEquip].Clear();
            Assert.True(session.GiveItem(longBarrelGun, 1));
            return session.Bags[ViewId.BagEquip].First(pair => pair.Value.Name == longBarrelGun).Key;
        });
        await client.PumpUntilAsync(() => client.World.Views.TryGetValue(ViewId.BagEquip, out ItemView? v) && v.Items.ContainsKey(slot), Wait);
        lock (_notices) _notices.Clear();
        client.UseItem(ViewId.BagEquip, slot);
        Assert.True(await client.PumpUntilAsync(() => { lock (_notices) return _notices.Any(text => text.Contains("Shooting Level 31", StringComparison.Ordinal)); }, Wait), "the refusal does not name Shooting 31");
        await SetSkill(client, "gun", 31);
        client.UseItem(ViewId.BagEquip, slot);
        Assert.True(await client.PumpUntilAsync(() => ClientWears(client, longBarrelGun), Wait), "the Long-barrel Gun did not go on at Shooting 31");
    }

    [Client070InstallFact]
    public async Task Every_wearable_family_equips_with_its_skill_by_right_click()
    {
        // Fishing nets and ship arms are fitted to the ship, never worn (c31b9d9, Soldier96 rc8 SHIP-06): ShipEquipmentTests.
        string[] wearables = ItemCatalog.Names.Where(ClientSession.Wearable).Where(name => !ClientSession.IsShipEquipment(name)).ToArray();
        Assert.NotEmpty(wearables);
        Article[] articles = wearables.Select(Describe).OrderBy(a => a.Skill).ThenBy(a => a.Level).ThenBy(a => a.AnySkill).ThenBy(a => a.AnyLevel).ThenBy(a => a.Name, StringComparer.Ordinal).ToArray();

        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itwearall", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        client.SystemMessageReceived += message => { lock (_notices) _notices.Add(message.Text); };
        await client.JoinAsync("itwearall");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        // Bare doll and empty bags: only the article under test is carried.
        OnServer(client, session =>
        {
            foreach (int slot in session.Bags[ViewId.Equipped].Keys.ToList()) session.MoveGear(ViewId.Equipped, slot);
            foreach (ItemStack stack in session.Bags[ViewId.BagEquip].Values.Concat(session.Items.Values).Concat(session.Bags[ViewId.BagArticle].Values).ToList())
                session.TakeOwned(stack.Name, stack.Amount, "(test: empty bags)");
            return 0;
        });

        var failures = new List<string>();
        var families = new SortedDictionary<string, (int Ok, int All, string Sample)>(StringComparer.Ordinal);
        foreach (Article article in articles)
        {
            if (article.Skill.Length > 0) await SetSkill(client, article.Skill, article.Level);
            if (article.AnySkill.Length > 0) await SetSkill(client, article.AnySkill.Split(',')[0], article.AnyLevel);
            (int view, int slot) = OnServer(client, session =>
            {
                session.Character.Face = article.Sex == ItemSex.Female ? FemaleFace : MaleFace;
                session.Character.Rank = Math.Max(session.Character.Rank, article.Rank);
                if (ProfessionOutfits.RouteOf(article.Name) is > 0 and var route) session.Character.WorkRoute = route; // a profession outfit is worn by its profession
                // Golden Compasses need ship Maneuverability 91 (33e5c08, ClientSession.MayWear)
                if (article.Name == ExpeditionRules.Compass) session.ActiveShip.LevelMove = Math.Max(session.ActiveShip.LevelMove, 91);
                // a telescope asks for a ship of its level (97d4c5f5)
                if (article.Family.StartsWith("Telescope", StringComparison.Ordinal))
                    session.ActiveShip.Model = ShipCatalog.Load(_fixture.Server!.Settings).Ships.OrderByDescending(ship => ship.Tier).First().Model;
                if (!session.GiveItem(article.Name, 1)) return (0, 0);
                foreach (int v in new[] { ViewId.BagEquip, ViewId.BagItems, ViewId.BagArticle })
                {
                    Dictionary<int, ItemStack> slots = v == ViewId.BagItems ? session.Items : session.Bags[v];
                    int s = slots.Where(pair => pair.Value.Name == article.Name).Select(pair => pair.Key).DefaultIfEmpty(0).Min();
                    if (s != 0) return (v, s);
                }
                return (0, 0);
            });
            string why = "";
            if (slot == 0) why = "could not be given";
            else
            {
                await client.PumpUntilAsync(() => client.World.Views.TryGetValue(view, out ItemView? v) && v.Items.ContainsKey(slot), Wait);
                lock (_notices) _notices.Clear();
                client.UseItem(view, slot);
                // Wait for the article on the doll: any notice does not end the wait, as a late notice of the skill set just
                // before (e.g. "no longer protected as a newcomer") can arrive here; a refusal still shows in the notices.
                bool worn = await client.PumpUntilAsync(
                    () => ClientWears(client, article.Name) && OnServer(client, session => session.Bags[ViewId.Equipped].Values.Any(stack => stack.Name == article.Name)),
                    TimeSpan.FromSeconds(3));
                worn = ClientWears(client, article.Name) && OnServer(client, session => session.Bags[ViewId.Equipped].Values.Any(stack => stack.Name == article.Name));
                if (!worn) lock (_notices) why = _notices.Count > 0 ? string.Join(" | ", _notices) : "no answer";
                // take it off again and drop it
                int wornSlot = OnServer(client, session => session.Bags[ViewId.Equipped].Where(pair => pair.Value.Name == article.Name).Select(pair => pair.Key).DefaultIfEmpty(0).First());
                if (wornSlot != 0)
                {
                    client.UseItem(ViewId.Equipped, wornSlot);
                    await client.PumpUntilAsync(() => !ClientWears(client, article.Name), Wait);
                }
                OnServer(client, session =>
                {
                    foreach (int s in session.Bags[ViewId.Equipped].Keys.ToList()) session.MoveGear(ViewId.Equipped, s);
                    foreach (ItemStack stack in session.Bags[ViewId.BagEquip].Values.Concat(session.Items.Values).Concat(session.Bags[ViewId.BagArticle].Values).ToList())
                        session.TakeOwned(stack.Name, stack.Amount, "(test: dropped)");
                    return 0;
                });
            }
            (int ok, int all, string sample) = families.GetValueOrDefault(article.Family, (0, 0, article.Name));
            families[article.Family] = (ok + (why.Length == 0 ? 1 : 0), all + 1, sample);
            if (why.Length > 0) failures.Add($"{article.Name} [{article.Family}] {article.Skill} {article.Level}: {why}");
        }
        foreach ((string family, (int ok, int all, string sample)) in families) _output.WriteLine($"{family}: {ok}/{all} equip (e.g. {sample})");
        foreach (string failure in failures) _output.WriteLine("FAIL " + failure);
        Assert.True(failures.Count == 0, $"{failures.Count} of {articles.Length} wearables did not equip:\n" + string.Join("\n", failures.Take(40)));
    }
}
