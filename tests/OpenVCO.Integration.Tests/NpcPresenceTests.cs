using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Who stands in the world and what the town NPCs offer (docs/npc-presence.md): the hidden list, NPCs whose quests are all
/// event quests only during their windows, no offered quest pointing at a hidden NPC, and the 0.70 menus (npc_menu/*.ini) of
/// the warehouse keeper, banker, Docker, Tavern Keeper, Priest, Skill Tutor and Shipyard Boss.
/// </summary>
[Collection("server")]
public sealed class NpcPresenceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public NpcPresenceTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    [ClientInstallFact]
    public void Listed_and_purposeless_npcs_stay_out_of_the_world_with_their_data_kept()
    {
        Dictionary<int, NpcDefinition> npcs = Context.Data.Npcs;
        var listed = NpcPresence.ReadHiddenList(Context.Settings);
        Assert.Contains(28053, listed.Keys); // Jute, Athens suburb
        Assert.Contains(28054, listed.Keys); // Linen
        EventDirectory events = EventDirectory.Of(Context);
        foreach (int id in listed.Keys.Where(npcs.ContainsKey))
        {
            Assert.NotEqual("", npcs[id].Hidden);
            Assert.False(events.Visible(npcs[id]), $"{npcs[id].Name} ({id}) is listed as hidden but visible");
        }
        // no quest that is offered names a hidden NPC as giver or turn-in
        QuestBook book = QuestBook.For(Context.Settings);
        foreach (QuestDefinition quest in book.Quests.Where(q => !book.IsHidden(q.Id)))
        {
            foreach (int npc in new[] { quest.Giver, quest.Kind is QuestKind.Talk or QuestKind.Deliver || quest.Kind == QuestKind.Bring ? quest.Target : 0 })
                if (npc != 0 && npcs.TryGetValue(npc, out NpcDefinition? who))
                    Assert.True(who.Hidden.Length == 0, $"quest {quest.Id} {quest.Name} is offered but names {who.Name} ({npc}), who is hidden: {who.Hidden}");
        }
    }

    [ClientInstallFact]
    public void Event_quest_givers_stand_in_town_only_during_their_window()
    {
        Dictionary<int, NpcDefinition> npcs = Context.Data.Npcs;
        PvpRules rules = Context.Data.Rules.Pvp;
        bool Open(NpcDefinition npc, DateTime day) => npc.QuestWindows.Any(w => ClientSession.EventWindowOpen(rules, w, day));
        // the Love Envoy (Valentine 2008), the Dumpling King (Dragon Boat Festival), the Friendship ambassador (May Day),
        // the Fishing contest judge and the Mid-Autumn Festival Envoy (0.70 namelist + Tasks.ini event NPCs)
        foreach ((int id, DateTime inside) in new[]
        {
            (28174, new DateTime(2027, 2, 10)), (28180, new DateTime(2027, 6, 1)), (28085, new DateTime(2027, 5, 3)),
            (28050, new DateTime(2027, 7, 5)), (28051, new DateTime(2027, 9, 15)),
        })
        {
            NpcDefinition npc = npcs[id];
            Assert.True(npc.QuestWindows.Count > 0, $"{npc.Name} has no event window");
            Assert.True(rules.EventsAlwaysOn || Open(npc, inside), $"{npc.Name} is not there on {inside:MM-dd}");
            Assert.True(rules.EventsAlwaysOn || !Open(npc, new DateTime(2027, 8, 20)), $"{npc.Name} stands in town outside its event");
        }
        // an NPC with a quest open all year stays (Drowning Young Man, main quest 1051)
        Assert.Empty(npcs[28187].QuestWindows);
        Assert.Equal("", npcs[28187].Hidden);
    }

    [ClientInstallFact]
    public void Town_menus_follow_the_070_npc_menu_files()
    {
        var npcs = Context.Data.Npcs.Values.Where(n => n.Event.Length == 0).ToList();
        Assert.DoesNotContain(npcs, n => n.Options.Any(o => o.Action is DialogueAction.Mail or DialogueAction.Collect));
        Assert.DoesNotContain(npcs, n => n.Extra.Any(e => e.Option == ClientSession.WorkRouteOption));
        Assert.All(npcs.Where(n => n.Options.Any(o => o.Action == DialogueAction.Bank)), n => Assert.Equal("Deposit", n.Options.First(o => o.Action == DialogueAction.Bank).Text));
        Assert.All(npcs.Where(TownServices070.IsDocker), n => Assert.Contains(n.Extra, e => e.Option == TownServiceOption.Sailors));
        Assert.All(npcs.Where(TownServices070.IsTavernKeeper), n => Assert.Contains(n.Extra, e => e.Option == TownServiceOption.Sailors));
        Assert.All(npcs.Where(TownServices070.IsPriest), n => Assert.Contains(n.Extra, e => e.Option == TownServiceOption.PriestHealing));
        Assert.Contains(npcs, TownServices070.IsTavernKeeper);
        Assert.Contains(npcs, TownServices070.IsPriest);
    }

    [ClientInstallFact]
    public async Task Priest_heals_the_tavern_hires_and_the_shipyard_keeps_no_sailor_options()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itnpcmenus", Password = "secret" });
        await client.JoinAsync("itnpcmenus");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        ClientSession session;
        lock (Context.World.Sync) session = Context.World.Sessions.First(s => s.Name.Equals("itnpcmenus", StringComparison.OrdinalIgnoreCase) && s.InWorld);
        Dictionary<int, NpcDefinition> npcs = Context.Data.Npcs;
        NpcDefinition priest = npcs.Values.First(n => TownServices070.IsPriest(n) && n.Scene == 1024006);
        NpcDefinition tavern = npcs.Values.First(n => TownServices070.IsTavernKeeper(n) && n.Scene == 1024004);
        NpcDefinition yard = npcs.Values.First(n => n.Name == "Shipyard Boss" && n.Scene == 1024002);
        NpcDialogueMessage? menu = null;
        client.DialogueOpened += m => menu = m;

        // the Shipyard Boss: no hire / dismiss / tend, no ships-for-sale or dock entry in the refit menu
        lock (Context.World.Sync) { session.Travel(yard.Scene); }
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == yard.Scene, Wait), "not at the port");
        lock (Context.World.Sync) session.Talk(yard);
        Assert.True(await client.PumpUntilAsync(() => menu?.ObjectId == yard.Id, Wait), "no shipyard menu");
        Assert.DoesNotContain(menu!.Entries, e => e.Number is ShipyardOption.HireSailors or ShipyardOption.DismissSailors or ShipyardOption.HealSailors);
        menu = null;
        lock (Context.World.Sync) session.ChooseOption(yard.Id, (DialogueAction)FleetOption.Menu);
        Assert.True(await client.PumpUntilAsync(() => menu?.ObjectId == yard.Id, Wait), "no refit menu");
        Assert.DoesNotContain(menu!.Entries, e => e.Number is FleetOption.Market or FleetOption.Dock);

        // the Tavern Keeper recruits a full crew
        lock (Context.World.Sync) { session.Travel(tavern.Scene); }
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == tavern.Scene, Wait), "not in the tavern");
        int before;
        lock (Context.World.Sync)
        {
            session.Character.Sailors = 1;
            session.Character.SailorsWounded = 0;
            session.SetMoney(100000);
            before = session.Money;
            menu = null;
            session.Talk(tavern);
        }
        Assert.True(await client.PumpUntilAsync(() => menu?.ObjectId == tavern.Id, Wait), "no tavern menu");
        Assert.Contains(menu!.Entries, e => e.Number == TownServiceOption.Sailors);
        lock (Context.World.Sync)
        {
            session.ChooseOption(tavern.Id, (DialogueAction)TownServiceOption.Sailors);
            session.ChooseOption(tavern.Id, (DialogueAction)TownServiceOption.HireFull);
            Assert.Equal(session.FleetSailorsMax, session.Character.Sailors);
            Assert.True(session.Money <= before, "recruiting is not free");
        }

        // the Priest heals HP and SP at once for a donation
        lock (Context.World.Sync) { session.Travel(priest.Scene); }
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == priest.Scene, Wait), "not in the church");
        lock (Context.World.Sync)
        {
            session.SetHp(1);
            session.SetSp(1);
            menu = null;
            session.Talk(priest);
        }
        Assert.True(await client.PumpUntilAsync(() => menu?.ObjectId == priest.Id, Wait), "no priest menu");
        Assert.Contains(menu!.Entries, e => e.Number == TownServiceOption.PriestHealing);
        lock (Context.World.Sync)
        {
            int money = session.Money;
            session.ChooseOption(priest.Id, (DialogueAction)TownServiceOption.PriestHealing);
            Assert.Equal(session.MaxHp, session.Hp);
            Assert.Equal(session.MaxSp, session.Sp);
            Assert.True(session.Money < money, "healing took no donation");
        }
    }
}
