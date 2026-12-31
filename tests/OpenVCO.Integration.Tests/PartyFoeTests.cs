using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

public sealed partial class PartySummonTests
{
    /// <summary>The first tiger of Madagascar wears a people's model (3205099); every other monster of the scene is out of the way, and nobody notices anybody.</summary>
    private static MonsterDefinition Tiger(EmbeddedServer server) => server.Context.Data.Monsters.InScene(1503001).Where(m => m.Name == "Striped Tiger" && m.Model / 100000 == 32).MinBy(m => m.Id)!;

    private static void Place(EmbeddedServer server, MonsterDefinition foe, ClientSession beside)
    {
        foreach (MonsterDefinition m in server.Context.Data.Monsters.InScene(foe.Scene)) server.Context.World.Monster(m, beside.Copy).Dead = m.Id != foe.Id;
        (float x, float z) = beside.Mover!.Now();
        MonsterState state = server.Context.World.Monster(foe, beside.Copy);
        (state.X, state.Z, state.Hp, state.Dead, state.Target) = (x + 1.5f, z, foe.Hp, false, null);
        state.HeldUntil = state.StunnedUntil = GameClock.TickCount64 + 600_000;
        foreach (ClientSession s in server.Context.World.InScene(foe.Scene, beside.Copy)) s.SendMonster(foe, "(test: where it stands)");
    }

    private static void StrikeOnce(EmbeddedServer server, MonsterDefinition foe, ClientSession victim)
    {
        MonsterState state = server.Context.World.Monster(foe, victim.Copy);
        state.StunnedUntil = 0;
        victim.TakeMonsterHit(foe, state);
        state.StunnedUntil = GameClock.TickCount64 + 600_000;
        victim.SetHp(victim.MaxHp);
    }

    /// <summary>A bot in a captain's party: leaves such a monster alone while nobody fights it, helps the captain against it, and defends itself.</summary>
    [ClientInstallFact]
    public async Task A_party_bot_fights_a_monster_that_looks_like_a_person()
    {
        var (server, client, leader, bots) = await InviteCrew(1, account: "peopleshaped");
        await using var lifetime = server;
        using var player = client;
        ClientSession bot = bots[0];
        MonsterDefinition foe = Tiger(server);
        Locked(server, () =>
        {
            leader.Travel(foe.Scene);
            foreach (ClientSession m in new[] { leader, bot }) InstanceBalanceTests.EquipFighter(m, 0, "SKILL_SWORD", 60);
            return 0;
        });
        Assert.True(await WaitAsync(() => player.World.SceneId == foe.Scene && Locked(server, () => bot.Scene == foe.Scene && bot.Copy == leader.Copy), PartyWait, player), "the bot did not come along");
        // the other monsters are out of the way before anybody stands among them, and both have the health of their new level
        Locked(server, () =>
        {
            foreach (MonsterDefinition m in server.Context.Data.Monsters.InScene(foe.Scene)) server.Context.World.Monster(m, leader.Copy).Dead = true;
            foreach (ClientSession m in new[] { leader, bot }) m.SetHp(m.MaxHp);
            return 0;
        });
        int hp = foe.Hp;
        // every second: health and target of both, and of the monster; the captain lives through the whole test
        async Task<bool> Until(Func<bool> condition, int seconds, string what)
        {
            DateTime end = GameClock.UtcNow + TimeSpan.FromSeconds(seconds);
            while (true)
            {
                Say(what + ": " + Locked(server, () =>
                {
                    MonsterState s = server.Context.World.Monster(foe, leader.Copy);
                    string line = $"captain {leader.Hp}/{leader.MaxHp} HP after {leader.AutoAttackTarget}; bot {bot.Hp}/{bot.MaxHp} HP after {bot.AutoAttackTarget}; tiger {foe.Id} {(s.Dead ? "away" : $"{s.Hp} HP after {s.Target?.Name ?? "nobody"}")}";
                    leader.SetHp(leader.MaxHp);
                    return line;
                }) + $"; the bot does {server.Population!.Host!.Handle(bot.Name)?.Context?.Stats.Behaviour}, told focus {server.Population.Host.Handle(bot.Name)?.Context?.See.PartyFocus}");
                if (await WaitAsync(() => Locked(server, condition), TimeSpan.FromSeconds(1), player)) return true;
                if (GameClock.UtcNow >= end) return false;
            }
        }
        foe.Hp = 5_000_000;
        try
        {
            await WaitAsync(() => false, TimeSpan.FromSeconds(4), player);
            Locked(server, () => { leader.TeleportTo(foe.X, foe.Z); bot.TeleportTo(foe.X, foe.Z); foreach (ClientSession m in new[] { leader, bot }) m.SetHp(m.MaxHp); return 0; });
            await WaitAsync(() => false, TimeSpan.FromSeconds(3), player);
            Locked(server, () => { Place(server, foe, bot); return 0; });
            Assert.False(await Until(() => bot.AutoAttackTarget != 0, 5, "nobody fights"), "it began a fight nobody asked for");
            Locked(server, () => { StrikeOnce(server, foe, bot); return 0; });
            Assert.True(await Until(() => bot.AutoAttackTarget == foe.Id, 10, "the bot was struck"), "it does not defend itself");
            // the fight is over; then the captain begins one
            Locked(server, () => { bot.StopAutoAttack(); server.Context.World.Monster(foe, leader.Copy).Dead = true; foreach (ClientSession s in new[] { leader, bot }) s.Send(ScenePackets.RemoveObject(foe.Id), "(test: gone)"); return 0; });
            Assert.True(await Until(() => bot.AutoAttackTarget == 0, 10, "the tiger is gone"), "it still fights what is gone");
            await Until(() => false, 9, "pause"); // it has forgotten who struck it
            Locked(server, () => { Place(server, foe, leader); leader.StartAutoAttack(foe); return 0; });
            Assert.True(Locked(server, () => leader.AutoAttackTarget == foe.Id), $"the captain himself did not begin the fight: {leader.Hp}/{leader.MaxHp} HP");
            Assert.True(await Until(() => bot.AutoAttackTarget == foe.Id, 15, "the captain fights"),
                $"it does not help its captain: bot {bot.Hp}/{bot.MaxHp} HP, captain {leader.Hp}/{leader.MaxHp} HP after {leader.AutoAttackTarget}, its client: focus {server.Population!.Host!.Handle(bot.Name)?.Context?.See.PartyFocus}, sees it {server.Population.Host.Handle(bot.Name)?.Context?.World.Find(foe.Id)?.IsFoe}");
        }
        finally { foe.Hp = hp; }
    }

    /// <summary>A bot of the population on its own: it does not choose such a monster as prey (setting HuntPeopleShapedMonsters), but defends itself against it.</summary>
    [ClientInstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_bot_on_its_own_hunts_people_shaped_monsters_only_by_the_setting_and_always_defends_itself(bool hunts)
    {
        (EmbeddedServer server, _) = await StartAsync(p => { p.Size = 4; p.MaxFullBots = 4; p.InitialAgeDaysMax = 0; p.HuntPeopleShapedMonsters = hunts; });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        AllOffline(server);
        PopulationBot one = population.Bots[0];
        lock (server.Context.World.Sync) one.Persona = "grinder";
        MonsterDefinition foe = Tiger(server);
        int hp = foe.Hp, level = foe.Level;
        (foe.Hp, foe.Level) = (5_000_000, 1); // no prey is refused for its level
        try
        {
            using GameClient player = await JoinAsync(server, "watcher", "Watcher");
            Locked(server, () => { server.Context.World.FindPlayer("Watcher")!.Travel(foe.Scene); return 0; });
            Assert.True(await WaitAsync(() => player.World.SceneId == foe.Scene, PartyWait, player));
            Locked(server, () =>
            {
                foreach (MonsterDefinition m in server.Context.Data.Monsters.InScene(foe.Scene)) server.Context.World.Monster(m, 0).Dead = true;
                server.Context.World.FindPlayer("Watcher")!.TeleportTo(foe.X, foe.Z);
                return 0;
            });
            Pin(server, one, foe.Scene, foe.X + 3, foe.Z);
            Assert.True(await WaitAsync(() => population.Host!.Handle(one.Name)?.Context != null && Locked(server, () => server.Context.World.FindPlayer(one.Name) is { InWorld: true } b && b.Scene == foe.Scene), TimeSpan.FromSeconds(60), player), "the bot did not come");
            ClientSession bot = Locked(server, () => server.Context.World.FindPlayer(one.Name)!);
            var mind = population.Host!.Handle(one.Name)!.Context!;
            Locked(server, () => { InstanceBalanceTests.EquipFighter(bot, 0, "SKILL_SWORD", 60); bot.SetHp(bot.MaxHp); Place(server, foe, bot); return 0; });
            Assert.True(await WaitAsync(() => mind.World.Find(foe.Id) is { IsFoe: true }, TimeSpan.FromSeconds(10), player), "its client does not see the tiger");
            Assert.Equal(hunts, mind.Hunts(mind.World.Find(foe.Id)!));
            // the grinder's own choice, whatever else it has a mind to do just now: 0.65 with prey in sight, less without
            Assert.True(await WaitAsync(() => mind.See.HpRatio > 0.9, TimeSpan.FromSeconds(10), player), "its client does not know its health");
            double wish = 0;
            Assert.True(await WaitAsync(() =>
            {
                try { wish = new OpenVCO.Bots.Behaviours.GrindBehaviour().Score(mind); return true; }
                catch (InvalidOperationException) { return false; } // its client was busy changing its picture
            }, TimeSpan.FromSeconds(5), player));
            Say($"setting {hunts}: its wish to hunt here {wish}");
            Assert.Equal(hunts, wish > 0.6);
            bool began = await WaitAsync(() => Locked(server, () => bot.AutoAttackTarget == foe.Id), TimeSpan.FromSeconds(hunts ? 60 : 20), player);
            Say($"setting {hunts}: by itself it {(began ? "attacked" : "left the tiger alone")}; doing {mind.Stats.Behaviour}");
            if (!hunts) Assert.False(began, "it hunts what it should leave alone");
            Locked(server, () => { Place(server, foe, bot); StrikeOnce(server, foe, bot); return 0; });
            Assert.True(await WaitAsync(() => Locked(server, () => bot.AutoAttackTarget == foe.Id), TimeSpan.FromSeconds(15), player), $"it does not defend itself; doing {mind.Stats.Behaviour}");
        }
        finally { (foe.Hp, foe.Level) = (hp, level); }
    }
}
