using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Server completeness: PvP rules (PK switch, protection, safe scenes, murder, guards and prison, duels, sea PvP,
/// ram and grapple), exploration, story and event quests, pets, ocean scenes and sinking recovery, generated content.</summary>
[Collection("server")]
public sealed class PvpAndContentTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Ram = "IDName00000922";
    private const string Hook = "IDName00003584";

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();
    private readonly Dictionary<GameClient, List<string>> _scripts = new();

    public PvpAndContentTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var messages = new List<string>();
        var scripts = new List<string>();
        client.SystemMessageReceived += message => { lock (messages) messages.Add(message.Text); };
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message.Text); };
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        _messages[client] = messages;
        _scripts[client] = scripts;
        return client;
    }

    private bool Heard(GameClient client, string fragment)
    {
        List<string> list = _messages[client];
        lock (list) return list.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> HearAsync(GameClient client, string fragment, TimeSpan? timeout = null)
        => await client.PumpUntilAsync(() => Heard(client, fragment), timeout ?? Wait);

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z}"));
        await Pump(client);
    }

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    private static async Task Veteran(GameClient client)
    {
        client.Say("/exp SKILL_HAND 6000000");
        await Pump(client, 600);
    }

    [ClientInstallFact]
    public async Task Pk_needs_the_switch_and_level_is_forbidden_in_ports_and_murder_ends_in_prison()
    {
        using GameClient killer = await JoinAsync("itpkiller");
        using GameClient victim = await JoinAsync("itpvictim");

        killer.Say("/pk on");
        Assert.True(await HearAsync(killer, "protected"), "a low-level captain could turn PK on");
        await Veteran(killer);
        await Veteran(victim);
        killer.Say("/pk on");
        Assert.True(await killer.PumpUntilAsync(() => killer.World.Self.Int("PKEnable") == 1, Wait), "PK switch property not set");

        // The Athens dock is a port: PK forbidden.
        await GoAsync(killer, 1024002);
        await GoAsync(victim, 1024002);
        Entity? target = killer.World.Players.FirstOrDefault(p => p.Name == "Itpvictim");
        Assert.NotNull(target);
        await TeleportAsync(killer, target!.X + 1f, target.Z);
        killer.Interact(target.Id);
        Assert.True(await HearAsync(killer, "PK is forbidden"), "attack in a port was not refused");

        // The suburb is open: fight to the death, out of sight of the guards at the gate (CityGuards).
        await GoAsync(killer, 1024999);
        await GoAsync(victim, 1024999);
        (float fx, float fz) = OnServer(context => context.Data.Monsters.Values.Where(m => m.Scene == 1024999 && !m.Guard && !m.Aggressive)
            .OrderBy(m => m.Id).Select(m => (m.X, m.Z))
            .FirstOrDefault(p => context.Data.Monsters.Values.Where(m => m.Guard && m.Scene == 1024999)
                .All(g => MathF.Sqrt((g.X - p.X) * (g.X - p.X) + (g.Z - p.Z) * (g.Z - p.Z)) > context.Data.Rules.Pvp.GuardSight + 10f)));
        await TeleportAsync(killer, fx + 1f, fz);
        await TeleportAsync(victim, fx + 2f, fz);
        DateTime deadline = GameClock.UtcNow.AddSeconds(90);
        while (GameClock.UtcNow < deadline && !Heard(victim, "You were killed by"))
        {
            Entity? prey = killer.World.Players.FirstOrDefault(p => p.Name == "Itpvictim");
            if (prey == null) { await Pump(killer, 300); continue; }
            // the prey's position as the killer saw it can still be the gate it arrived at (the /tp is not echoed at once):
            // closing in there would turn the killer pink in front of the guards
            await TeleportAsync(killer, fx + 1f, fz);
            for (int i = 0; i < 6; i++)
            {
                killer.Interact(prey.Id);
                await Pump(killer, 400);
                await Pump(victim, 50);
            }
        }
        await Pump(victim, 300);
        lock (_messages[killer]) _output.WriteLine($"fight at {fx:F0},{fz:F0}; killer in {killer.World.SceneId}: " + string.Join(" | ", _messages[killer].TakeLast(12)));
        Assert.True(Heard(victim, "You were killed by Itpkiller"), "the victim did not die");
        Assert.True(Heard(victim, "attacks you"), "the victim was not told who attacked");
        // a pardon (/release) stands a knocked-out captain up instead of leaving him in the corpse pose (Soldier96 2026-12-18)
        Assert.True(OnServer(_ => Session("Itpvictim").Hp <= 0));
        victim.Say("/release");
        Assert.True(await victim.PumpUntilAsync(() => OnServer(_ => Session("Itpvictim").Hp > 0) && victim.World.Self.Int("Dead") == 0, Wait), "still lying after /release");
        // Research 6.1: the first attack on a Blue player gives a Pink name (1), the kill a Red one (2).
        Assert.True(Heard(killer, "your name turns pink"), "no Pink name for attacking an innocent player");
        Assert.True(await killer.PumpUntilAsync(() => killer.World.Self.Int("Notoriety") == 2, Wait), "no Red name (notoriety 2) for the murder");
        Assert.True(Heard(killer, "murdered"));

        // Guards arrest the murderer in the city: prison, the door is locked, a pardon lets him out.
        await GoAsync(killer, 1024001);
        // beaten down by a guard on the spot he lies there until his button (Soldier96 2026-12-26)
        Assert.True(await killer.PumpUntilAsync(() => OnServer(_ => Session("Itpkiller").Imprisoned), Wait), "not arrested");
        killer.Command("GoHome Dead");
        Assert.True(await killer.PumpUntilAsync(() => killer.World.SceneId == 1024005, Wait), "not taken to prison");
        Assert.True(Heard(killer, "prison"));
        Assert.True(OnServer(_ => Session("Itpkiller").Imprisoned));
        long left = OnServer(_ => Session("Itpkiller").PrisonSecondsLeft);
        Assert.InRange(left, PvpRules.PrisonMinutes(PvpRules.Default, 1) * 60L - 30, PvpRules.PrisonMinutes(PvpRules.Default, 1) * 60L);
        killer.Command("GoHome");
        Assert.True(await HearAsync(killer, "iron door is locked"));
        Assert.Equal(1024005, killer.World.SceneId);
        killer.Say("/release");
        Assert.True(await killer.PumpUntilAsync(() => killer.World.SceneId == 1024001, Wait), "not released");
    }

    [ClientInstallFact]
    public async Task Duel_is_requested_accepted_and_fought_in_a_safe_city_without_deaths()
    {
        using GameClient a = await JoinAsync("itduela");
        using GameClient b = await JoinAsync("itduelb");
        await Veteran(a);
        await GoAsync(a, 1024001);
        await GoAsync(b, 1024001);
        await TeleportAsync(b, a.World.Self.X + 2f, a.World.Self.Z);
        a.Command("Duel Itduelb");
        Assert.True(await b.PumpUntilAsync(() => { lock (_scripts[b]) return _scripts[b].Any(s => s.StartsWith("ShowQBox") && s.Contains("DuelAnswer 1")); }, Wait), "no duel request box");
        b.Command("DuelAnswer 1");
        Assert.True(await HearAsync(a, "duel between"), "duel did not begin");
        DateTime deadline = GameClock.UtcNow.AddSeconds(90);
        while (GameClock.UtcNow < deadline && !Heard(a, "wins the duel"))
        {
            Entity? other = a.World.Players.FirstOrDefault(p => p.Name == "Itduelb");
            if (other != null)
            {
                await TeleportAsync(a, other.X + 1f, other.Z);
                a.Interact(other.Id);
            }
            await Pump(a, 500);
            await Pump(b, 50);
        }
        Assert.True(Heard(a, "Itduela wins the duel"), "no winner");
        await Pump(b, 300);
        Assert.False(Heard(b, "You were killed"), "a duel killed the loser");
        Assert.Equal(1024001, b.World.SceneId);
        Assert.Equal(0, a.World.Self.Int("Notoriety"));
    }

    [ClientInstallFact]
    public async Task High_seas_are_sailed_and_a_pk_captain_fires_at_a_player_ship()
    {
        using GameClient hunter = await JoinAsync("itseahunter");
        using GameClient prey = await JoinAsync("itseaprey");
        await Veteran(hunter);
        await Veteran(prey);
        hunter.Say("/pk on");
        await GoAsync(hunter, 1000001, ship: true);
        await GoAsync(prey, 1000001, ship: true);
        Assert.True(OnServer(_ => Session("Itseahunter").AtSea), "the open ocean is not sailed as sea");
        await TeleportAsync(hunter, 100f, 100f);
        await TeleportAsync(prey, 130f, 100f);
        // Soldier96 rc6 SEA-01: on the world map the attack sails after the other captain; the broadsides are fired offshore
        Entity? mark = null;
        Assert.True(await hunter.PumpUntilAsync(() => (mark = hunter.World.Entities.Values.FirstOrDefault(e => e.Kind is ObjectKind.SeaPlayer or ObjectKind.OceanPlayer)) != null, Wait), "no player ship on the map");
        hunter.Interact(mark!.Id);
        // SEA-05 (2026-12-18): the battle starts at contact (OceanContactRadius), so the chase runs longer than at the old sighting radius
        Assert.True(await hunter.PumpUntilAsync(() => hunter.World.SceneId / 1000 != 1000, TimeSpan.FromSeconds(60)), "the pursuit never caught the prey");
        Assert.True(await prey.PumpUntilAsync(() => prey.World.SceneId == hunter.World.SceneId, Wait), "the prey was not taken offshore");
        await Pump(hunter, 500);
        DateTime deadline = GameClock.UtcNow.AddSeconds(40);
        while (GameClock.UtcNow < deadline && !Heard(prey, "attacks your ship"))
        {
            (float x, float z) = (hunter.World.Self.X, hunter.World.Self.Z);
            hunter.MoveTo(x, z + 60f);
            await Pump(hunter, 800);
            Entity? ship = hunter.World.Entities.Values.FirstOrDefault(e => e.Kind is ObjectKind.SeaPlayer or ObjectKind.OceanPlayer);
            if (ship != null) hunter.Interact(ship.Id);
            await Pump(hunter, 600);
            await Pump(prey, 100);
            if (!Heard(prey, "attacks your ship")) await TeleportAsync(prey, hunter.World.Self.X + 30f, hunter.World.Self.Z);
        }
        lock (_messages[hunter]) _output.WriteLine("hunter: " + string.Join(" | ", _messages[hunter].TakeLast(8)));
        Assert.True(Heard(prey, "Itseahunter attacks your ship"), "no broadside at the player ship");
    }

    [ClientInstallFact]
    public async Task Ram_and_grappling_hook_damage_a_sea_npc()
    {
        using GameClient captain = await JoinAsync("itrammer");
        await Veteran(captain);
        SeaNpcDefinition pirate = OnServer(context => SeaWorld.Of(context).Data.Ships.First(s => s.Scene == 1024003));
        OnServer(_ =>
        {
            ClientSession session = Session("Itrammer");
            session.Character.ShipRam = Ram;
            session.Character.ShipHook = Hook;
            session.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_BUMP", Level = 1 });
            session.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 1 });
            return 0;
        });
        int bump = OnServer(_ => Session("Itrammer").Character.UniqueSkills.FindIndex(u => u.Key == "US_BUMP"));
        int hook = bump + 1;
        // The pirate sails (patrol AI), and in a full run other tests in the same server have chased and fought it, so where it
        // is depends on the run (8 units east of it can be on the far side of a coast): put it back at its spawn on open water
        // and hold it there (the boarding releases it). Since the BBO ladder (4a6e693) a Peg Leg's hull is light enough for
        // one ram to sink it: give this one a hull that outlasts the ram, so the hooks still have a ship to hold (the test is
        // about ram and hook, not the chase or the sinking).
        int hullBefore = OnServer(context =>
        {
            SeaNpcState live = SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)!;
            Assert.False(live.Dead || live.Gone, "the pirate is sunk");
            live.PlaceAt(pirate.X, pirate.Z, pirate.Heading);
            live.HeldUntil = long.MaxValue / 4;
            live.Hull = Math.Max(live.Hull, pirate.Hull * 3);
            return live.Hull;
        });
        await GoAsync(captain, pirate.Scene, ship: true);
        (float X, float Z) Now() => OnServer(context => SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)!.Position);
        (float px, float pz) = Now();
        await TeleportAsync(captain, px + 8f, pz);
        captain.Interact(pirate.Id);
        await Pump(captain, 500);
        captain.UseSkill(bump);
        bool rammed = await HearAsync(captain, "You ram the");
        lock (_messages[captain]) Assert.True(rammed, "no ramming: " + string.Join(" | ", _messages[captain].TakeLast(8)));
        Assert.True(OnServer(context => SeaWorld.Of(context).Find(pirate.Id, pirate.Scene)?.Hull ?? 0) < hullBefore, "the ram did no hull damage");
        (px, pz) = Now();
        await TeleportAsync(captain, px + 8f, pz);
        // Both stunts cost SP since the 0.70 SP costs (e605d4e): refill after the ram, as a captain who rests between them.
        OnServer(_ => { ClientSession s = Session("Itrammer"); s.SetSp(s.MaxSp); return s.MaxSp; });
        captain.UseSkill(hook);
        bool boarded = await HearAsync(captain, "Grappling hooks fly");
        lock (_messages[captain]) _output.WriteLine("captain: " + string.Join(" | ", _messages[captain].TakeLast(8)));
        Assert.True(boarded, "no boarding");
        // the hooks hold: the deck fight (BoardingDirectory) or, with it off, the calculated result
        Assert.True(await HearAsync(captain, "swarms over the rail") || await HearAsync(captain, "Boarding:"));
    }

    [ClientInstallFact]
    public async Task Explorer_makes_a_discovery_at_sea_and_has_it_authenticated()
    {
        using GameClient explorer = await JoinAsync("itexplorer");
        DiscoveryBook book = DiscoveryBook.For(_fixture.Server!.Settings);
        DiscoveryDefinition spot = book.ById[5000001];
        await GoAsync(explorer, spot.Scene, ship: true);
        await TeleportAsync(explorer, spot.X, spot.Z);
        DateTime deadline = GameClock.UtcNow.AddSeconds(60);
        // a city landmark can be sighted first on the approach (ce08b85: "Discovery! Parthenon. Go ashore ..."): explore on
        // until the spot itself is found
        while (GameClock.UtcNow < deadline && !OnServer(_ => Session("Itexplorer").Character.Discoveries.Contains(spot.Id)))
        {
            explorer.Command("Explore 20");
            await Pump(explorer, 6500);
        }
        Assert.True(Heard(explorer, "Discovery!"), "no discovery");
        Assert.True(OnServer(_ => Session("Itexplorer").Character.Discoveries.Contains(spot.Id)));
        int money = explorer.World.Self.Int("Money");

        NpcDefinition identifier = OnServer(context => context.Data.Npcs.Values.First(n => n.Scene == 1024001 && ClientSession.IsIdentifier(n)));
        await GoAsync(explorer, 1024001);
        await TeleportAsync(explorer, identifier.X + 1f, identifier.Z);
        explorer.Command("Authenticate");
        Assert.True(await HearAsync(explorer, "authenticated"), "logbook not authenticated");
        Assert.True(await explorer.PumpUntilAsync(() => explorer.World.Self.Int("Money") > money, Wait), "no silver for the discovery");
    }

    [ClientInstallFact]
    public async Task Story_quest_is_accepted_and_its_first_step_completes_into_the_next()
    {
        using GameClient hero = await JoinAsync("itstory");
        QuestDefinition first = QuestBook.For(_fixture.Server!.Settings).Find(503)!;
        Assert.Equal("Story", first.Category);
        // the story steps wait for the level their 2007 pay fits (Generator.RewardCeilings070, rc10)
        OnServer(context => { Research070Helpers.SetVocation(context, context.World.FindPlayer("Itstory")!, Math.Max(1, first.MinLevel)); return 0; });
        NpcDefinition giver = OnServer(context => context.Data.Npcs[first.Giver]);
        NpcDefinition target = OnServer(context => context.Data.Npcs[first.Target]);
        await GoAsync(hero, giver.Scene);
        await TeleportAsync(hero, giver.X + 1f, giver.Z);
        hero.Interact(giver.Id);
        await Pump(hero, 500);
        hero.ChooseOption(giver.Id, (int)DialogueAction.Quests);
        await Pump(hero, 500);
        int index = OnServer(_ => QuestBook.For(_fixture.Server.Settings).IndexOf(first));
        hero.ChooseOption(giver.Id, VoyageCentury.Core.Sessions.ClientSession.FirstQuestOption + index);   // the task's details
        await Pump(hero, 500);
        hero.ChooseOption(giver.Id, VoyageCentury.Core.Sessions.ClientSession.FirstAcceptOption + index);  // Accept
        Assert.True(await hero.PumpUntilAsync(() => hero.World.Table("Task_Accepted")?.Rows.Any(r => Convert.ToInt32(r[0]) == 503) == true, Wait), "story quest not accepted");
        await GoAsync(hero, target.Scene);
        await TeleportAsync(hero, target.X + 1f, target.Z);
        hero.Interact(target.Id);
        Assert.True(await hero.PumpUntilAsync(() => hero.World.Table("Task_Completed")?.Rows.Any(r => Convert.ToInt32(r[0]) == 503) == true
            && hero.World.Table("Task_Accepted")?.Rows.Any(r => Convert.ToInt32(r[0]) == first.Next) == true, Wait), "first step did not complete into the next");
    }

    [ClientInstallFact]
    public async Task May_day_tasks_are_offered_only_in_their_window_and_pets_eat()
    {
        using GameClient player = await JoinAsync("itevents");
        QuestDefinition mayDay = QuestBook.For(_fixture.Server!.Settings).Quests.First(q => q.Category == "Event");
        Assert.Equal("05-01..05-07", mayDay.Event);
        bool inMay = GameClock.Now.Month == 5 && GameClock.Now.Day <= 7;
        Assert.Equal(inMay, OnServer(_ => Session("Itevents").QuestAvailable(mayDay)));
        Assert.True(OnServer(_ => Session("Itevents").EventActive(FormattableString.Invariant($"{GameClock.Now.Month:00}-01..{GameClock.Now.Month:00}-28"))));
        Assert.NotEmpty(mayDay.Requires);

        // the pet food is the Meat drop IDName00004621 (ClientSession.MeatItem); other articles share the name "Meat"
        string meat = ClientSession.MeatItem;
        _output.WriteLine("articles named Meat: " + OnServer(context => string.Join(", ", context.Data.Strings.Where(pair => pair.Value == "Meat" && context.Data.Items.Goods.ContainsKey(pair.Key)).Select(pair => pair.Key))));
        Assert.Equal("Meat", OnServer(context => context.Data.NameOf(meat)));
        OnServer(_ =>
        {
            ClientSession session = Session("Itevents");
            PetRecord fox = session.GivePet("IDName_Pet0030")!;
            session.SummonPet(fox);
            fox.Gorge = 10;
            fox.Fealty = 40;
            return session.GiveItem(meat, 2);
        });
        player.Command("PetCmd Pet_Feed");
        await Pump(player, 800);
        // meat is food for the carnivores, +1 satiation a portion [IGG 2008]
        Assert.Equal(12, OnServer(_ => Session("Itevents").ActivePet!.Gorge));
        player.Command("PetSkill 1*Pet_A");
        Assert.True(await HearAsync(player, "has not learned"));
    }

    [ClientInstallFact]
    public async Task Sunk_wreck_keeps_its_cannons_and_a_broke_captain_gets_an_emergency_repair()
    {
        using GameClient captain = await JoinAsync("itwreck");
        await GoAsync(captain, 1024002);
        (int freeTier, int freeRepair) = OnServer(context => (SeaWorld.Of(context).Data.Rules.FreeServiceTier, SeaWorld.Of(context).Data.Rules.FreeRepairTier));
        OnServer(context =>
        {
            ClientSession session = Session("Itwreck");
            session.EnsureShipState();
            SeaWorld.Of(context).Data.Rules.FreeServiceTier = -1;
            SeaWorld.Of(context).Data.Rules.FreeRepairTier = -1;
            session.Character.ShipHull = 1;
            session.SetMoney(0);
            session.RepairShipHull();
            return 0;
        });
        await Pump(captain, 300);
        OnServer(context =>
        {
            SeaWorld.Of(context).Data.Rules.FreeServiceTier = freeTier;
            return SeaWorld.Of(context).Data.Rules.FreeRepairTier = freeRepair;
        });
        Assert.True(OnServer(_ => Session("Itwreck").ShipHull) > 1, "no emergency repair");
        lock (_messages[captain]) _output.WriteLine("wreck: " + string.Join(" | ", _messages[captain].TakeLast(6)));
        Assert.True(Heard(captain, "patched"));
        Assert.False(OnServer(context => SeaWorld.Of(context).Data.Rules.LoseCannonsOnSinking));
    }

    [ClientInstallFact]
    public async Task Gear_received_into_the_item_tab_is_equipped_by_right_click_and_others_see_it()
    {
        const string sword = "IDName00000342", clothes = "IDName_ZB003292";
        using GameClient wearer = await JoinAsync("itgearwear");
        using GameClient watcher = await JoinAsync("itgearwatch");
        wearer.Say("/money 100000");
        await GoAsync(wearer, 1024001);
        await GoAsync(watcher, 1024001);
        NpcDefinition tutor = OnServer(context => context.Data.Npcs[100]);
        await TeleportAsync(wearer, tutor.X + 2f, tutor.Z);
        wearer.Interact(tutor.Id);
        await Pump(wearer, 500);
        wearer.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await Pump(wearer, 400);
        wearer.Command("Skill 1 SKILL_SWORD");
        Assert.True(await wearer.PumpUntilAsync(() => OnServer(_ => Session("Itgearwear").SkillLevel("SKILL_SWORD")) > 0, Wait), "could not learn swordplay");

        // Loot, mail, trades and quest rewards (and /give) put gear into the equipment tab, one article per slot (EquipRulesTests).
        wearer.Say($"/give {sword} 1");
        wearer.Say($"/give {clothes} 1");
        int SlotOf(string item) => wearer.World.View(ViewId.BagEquip)?.Items.Where(p => Equals(p.Value.GetValueOrDefault("Name"), item)).Select(p => p.Key).FirstOrDefault() ?? 0;
        Assert.True(await wearer.PumpUntilAsync(() => SlotOf(sword) > 0 && SlotOf(clothes) > 0, Wait), "gear not in the bag");
        int bodyBefore = wearer.World.Self.Int("BodyType");
        wearer.Command($"Select {ViewId.BagEquip} 2 {SlotOf(sword)}");
        await Pump(wearer, 400);
        wearer.Command($"Select {ViewId.BagEquip} 2 {SlotOf(clothes)}");
        bool Worn(string item) => wearer.World.View(ViewId.Equipped)?.Items.Values.Any(i => Equals(i.GetValueOrDefault("Name"), item)) == true;
        Assert.True(await wearer.PumpUntilAsync(() => Worn(sword) && Worn(clothes), Wait), "gear not in the equipment slots");
        int hand = ItemCatalog.Number(sword, "WearModel");
        Assert.True(await wearer.PumpUntilAsync(() => wearer.World.Self.Int("RightHand") == hand && wearer.World.Self.Int("BodyType") != bodyBefore, Wait),
            "model properties not updated");
        Entity? seen = null;
        Assert.True(await watcher.PumpUntilAsync(() => (seen = watcher.World.Players.FirstOrDefault(p => p.Name == "Itgearwear")) != null && seen.Int("RightHand") == hand, Wait),
            "the change was not broadcast");

        // Taking the sword off puts it into the equipment tab.
        int worn = wearer.World.View(ViewId.Equipped)!.Items.First(p => Equals(p.Value.GetValueOrDefault("Name"), sword)).Key;
        wearer.Command($"Select {ViewId.Equipped} 2 {worn}");
        Assert.True(await wearer.PumpUntilAsync(() => !Worn(sword) && wearer.World.View(ViewId.BagEquip)?.Items.Values.Any(i => Equals(i.GetValueOrDefault("Name"), sword)) == true, Wait),
            "sword not taken off");
        Assert.True(await wearer.PumpUntilAsync(() => wearer.World.Self.Int("RightHand") == 0, Wait));
    }

    [ClientInstallFact]
    public void Generated_content_has_discoveries_story_events_ship_arms_and_more_recipes()
    {
        var settings = _fixture.Server!.Settings;
        DiscoveryBook discoveries = DiscoveryBook.For(settings);
        Assert.True(discoveries.Spots.Count >= 1000, $"{discoveries.Spots.Count} discoveries");
        // The finding_conch art treasures (sections 101+) have no sea spot since the 2008 treasure guide step: they are dug
        // up with a treasure map (treasures.json). Every other discovery lies at sea.
        TreasureBook treasures = TreasureBook.For(settings);
        bool DugUp(DiscoveryDefinition spot) => spot.Scene == 0 && treasures.ByKey.TryGetValue(spot.Key, out TreasureDefinition? t) && t.Discovery == spot.Id;
        // Land-route finds (Route "land", 33e5c08: e.g. the suburb plant sites 4000901-4000912) may lie ashore.
        Assert.All(discoveries.Spots.Where(spot => !DugUp(spot) && spot.AtSea), spot => Assert.True(_fixture.Server.Context.Data.Scenes.IsSea(spot.Scene), $"discovery {spot.Id} not at sea"));
        Assert.InRange(discoveries.Spots.Count(DugUp), 80, 120);
        QuestBook quests = QuestBook.For(settings);
        Assert.True(quests.Quests.Count(q => q.Category == "Story") >= 60);
        Assert.True(quests.Quests.Count(q => q.Category == "Event") >= 5);
        Assert.True(RecipeBook.For(settings).All.Count >= 400, $"{RecipeBook.For(settings).All.Count} recipes");
        NpcDefinition yard = _fixture.Server.Context.Data.Npcs[121];
        Assert.Contains(Ram, yard.Shop![18]);
        Assert.Equal("Ram", ItemCatalog.Text(Ram, "GoodsType"));
        Assert.True(ItemCatalog.Number(Ram, "S/BumpPower") > 0);
        Assert.True(_fixture.Server.Context.Data.Scenes.IsSea(1000001));
    }
}
