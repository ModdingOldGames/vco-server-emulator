using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

public sealed partial class PartySummonTests
{
    private static bool OnHold(ClientSession bot) => (bool)typeof(ClientSession).GetProperty("PartyHold", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(bot)!;

    /// <summary>
    /// The owner, 2026-12-30: a bot told to stay fights back when it is attacked. It holds its place, strikes back as far as it reaches from
    /// there, goes after nobody and starts no fight; hurt it stays too; pushed off it goes back; "attack" and "follow" end it.
    /// </summary>
    [ClientInstallTheory]
    [InlineData(1503001, "SKILL_SWORD")]
    [InlineData(1503001, "SKILL_SHOT")]
    [InlineData(1505005, "SKILL_SWORD")]
    [InlineData(1505005, "SKILL_SHOT")]
    public async Task A_bot_told_to_stay_strikes_back_from_its_place(int scene, string weapon)
    {
        var (server, client, leader, bots) = await InviteCrew(1, account: "stay" + scene + weapon[^1]);
        await using var lifetime = server;
        using var player = client;
        ClientSession bot = bots[0];
        World world = server.Context.World;
        bool gun = weapon == "SKILL_SHOT";
        List<MonsterDefinition> all = server.Context.Data.Monsters.InScene(scene).ToList();
        MonsterDefinition foe = all.Where(m => m.Aggressive && !m.Guard && m.Boss.Length == 0).MinBy(m => m.Level)!;
        Locked(server, () =>
        {
            leader.Travel(scene);
            foreach (ClientSession m in new[] { leader, bot }) InstanceBalanceTests.EquipFighter(m, 0, weapon, 60);
            return 0;
        });
        Assert.True(await WaitAsync(() => player.World.SceneId == scene && Locked(server, () => bot.Scene == scene && bot.Copy == leader.Copy), PartyWait, player), "the bot did not come along");
        MonsterState State() => world.Monster(foe, leader.Copy);
        int hp = foe.Hp;
        foe.Hp = 5_000_000; // it lives through the whole test; put back at the end
        try
        {
            (float X, float Z) post = default;
            Locked(server, () =>
            {
                foreach (MonsterDefinition m in all) world.Monster(m, leader.Copy).Dead = true;
                leader.TeleportTo(foe.X, foe.Z);
                bot.TeleportTo(foe.X, foe.Z);
                return 0;
            });
            await WaitAsync(() => false, TimeSpan.FromSeconds(3), player); // it takes its place behind him
            player.SayOn(ChatChannel.Team, "all stay");
            Assert.True(await WaitAsync(() => Locked(server, () => OnHold(bot)), PartyWait, player), "it did not hear the order");
            await WaitAsync(() => false, TimeSpan.FromSeconds(1.5), player);
            post = Locked(server, () => bot.Mover!.Now());
            double Off() => Locked(server, () => Dist(bot.Mover!.Now(), post));
            // the foe stands so many metres from the bot and never moves: each second it strikes, or stands there only
            void Foe(float metres, bool alive = true) => Locked(server, () =>
            {
                MonsterState s = State();
                (s.X, s.Z, s.Hp, s.Dead, s.HeldUntil, s.WalkingUntil) = (post.X + metres, post.Z, foe.Hp, !alive, GameClock.TickCount64 + 600_000, 0);
                s.Target = null;
                s.StunnedUntil = GameClock.TickCount64 + 600_000; // it strikes only when the test lets it
                return 0;
            });
            void Strikes() => Locked(server, () => { State().StunnedUntil = 0; bot.TakeMonsterHit(foe, State()); State().StunnedUntil = GameClock.TickCount64 + 600_000; bot.SetHp(Math.Max(bot.Hp, bot.MaxHp / 2)); return 0; });

            // the test moves and kills monsters on the server alone, which the players' own clients never hear of: before an order that the bot
            // carries out by what its client sees, both are shown the floor as it stands: the foe where it is, and none of the dead
            void Seen()
            {
                foreach (ClientSession who in new[] { leader, bot })
                {
                    foreach (MonsterDefinition m in all) who.Send(ScenePackets.RemoveObject(m.Id), "(test: gone)");
                    if (!State().Dead) who.SendMonster(foe, "(test: the foe where it stands)");
                }
            }

            // what the bot's own client sees and means to do
            string Sees()
            {
                if (server.Population?.Host?.Handle(bot.Name)?.Context is not { } mind) return "its client is not in the world";
                string One(int id)
                {
                    if (mind.World.Find(id) is not { } e) return id == 0 ? "none" : $"{id} unknown to it";
                    (float ex, float ez) = e.PositionAt(GameClient.Now);
                    return $"{e.Name} {id} {(e.Visible ? "visible" : "hidden")}, HP {e.Int("HP", -1)}, dead {e.Int("Dead")}, {mind.See.DistanceTo(e):F1} m from it at {ex:F1}/{ez:F1}";
                }
                try
                {
                    var near = mind.See.Monsters.ToList().OrderBy(mind.See.DistanceTo).FirstOrDefault();
                    return $"its client in scene {mind.See.SceneId} at {mind.See.Position.X:F1}/{mind.See.Position.Z:F1}; the foe: {One(foe.Id)}; the captain's target by the server: {One(mind.See.PartyFocus)}; its own order: {One(mind.Orders.PartyTarget)}; "
                        + $"nearest monster: {One(near?.Id ?? 0)}; really the foe stands at {State().X:F1}/{State().Z:F1}";
                }
                catch (InvalidOperationException) { return "its client was busy changing its picture"; }
            }

            // open ground so many metres away in a straight line: a fixed distance may end in a wall of the maze
            (float X, float Z) Free((float X, float Z) from, float metres) => Locked(server, () =>
            {
                if (bot.MovementGrid is not { } grid || !grid.IsWalkable(from.X, from.Z)) return (from.X + metres, from.Z);
                for (float far = metres; far >= metres * 0.7f; far -= 0.5f)
                    for (int turn = 0; turn < 36; turn++)
                    {
                        float x = from.X + far * MathF.Cos(turn * MathF.PI / 18), z = from.Z + far * MathF.Sin(turn * MathF.PI / 18);
                        if (grid.IsWalkable(x, z) && grid.LineOfSight(from.X, from.Z, x, z)) return (x, z);
                    }
                throw new InvalidOperationException($"no open ground {metres} m from {from}");
            });

            // nobody attacks it: it starts nothing, though its captain fights right beside it
            Foe(1.5f);
            Locked(server, () => { leader.StartAutoAttack(foe); return 0; });
            Assert.False(await WaitAsync(() => Locked(server, () => bot.AutoAttackTarget != 0), TimeSpan.FromSeconds(5), player), "it joined a fight of its captain's");
            Locked(server, () => { leader.StopAutoAttack(); leader.TeleportTo(post.X, post.Z - 12); return 0; });

            // struck from close by: it strikes back and stays
            Foe(1.5f);
            Strikes();
            Assert.Equal(foe.Id, Locked(server, () => bot.AutoAttackTarget));
            Assert.True(await WaitAsync(() => Locked(server, () => State().Hp < foe.Hp), TimeSpan.FromSeconds(12), player), "no blow landed");
            Assert.True(Off() < 0.6, $"{Off():F1} m off its place");

            // the attacker is off to 8 m: a gun goes on, a blade lets it go; neither takes a step
            Locked(server, () => { State().X = post.X + 8; State().Hp = foe.Hp; return 0; });
            bool hitFar = await WaitAsync(() => Locked(server, () => State().Hp < foe.Hp), TimeSpan.FromSeconds(8), player);
            Assert.Equal(gun, hitFar);
            Assert.Equal(gun, Locked(server, () => bot.AutoAttackTarget != 0));
            Assert.True(Off() < 0.6, $"{Off():F1} m off its place after the far one");
            // farther than any weapon reaches
            Locked(server, () => { State().X = post.X + 20; return 0; });
            Assert.True(await WaitAsync(() => Locked(server, () => bot.AutoAttackTarget == 0), TimeSpan.FromSeconds(5), player), "it did not let go");
            await WaitAsync(() => false, TimeSpan.FromSeconds(3), player);
            Assert.True(Off() < 0.6, $"{Off():F1} m off its place: it went after the attacker");

            // the attacker is dead: it stands there again with nothing to fight
            Foe(1.5f);
            Strikes();
            Locked(server, () => { State().Dead = true; return 0; });
            Assert.True(await WaitAsync(() => Locked(server, () => bot.AutoAttackTarget == 0), TimeSpan.FromSeconds(5), player));

            // badly hurt it stays where it is
            Locked(server, () => { bot.SetHp(bot.MaxHp / 5); return 0; });
            await WaitAsync(() => false, TimeSpan.FromSeconds(4), player);
            Assert.True(Off() < 0.6, $"{Off():F1} m off its place when hurt");

            // a player's attack changes nothing: outside a duel a bot does not strike back at players (EvadeBehaviour)
            Locked(server, () => { bot.SystemMessage("Rogue attacks you!"); return 0; });
            await WaitAsync(() => false, TimeSpan.FromSeconds(4), player);
            Assert.True(Locked(server, () => bot.AutoAttackPlayer == null) && Off() < 0.6, "it reacted to a player");

            // pushed off: back to its place
            Locked(server, () => { bot.TeleportTo(post.X, post.Z + 3); return 0; });
            Assert.True(await WaitAsync(() => Off() < 1.1, TimeSpan.FromSeconds(10), player), $"{Off():F1} m off its place, not back");

            // "attack" ends it: it goes at the target its captain fights, out of its reach until then
            Foe(6f);
            Locked(server, () => { bot.SetHp(bot.MaxHp); return 0; }); // still badly hurt from above it would fall back instead
            await WaitAsync(() => false, TimeSpan.FromSeconds(1.5), player);
            (float X, float Z) there = Free(post, 6f), beside = Free(there, 1.5f);
            Say("before the floor is shown to the clients: " + Locked(server, Sees));
            Locked(server, () => { (State().X, State().Z) = there; Seen(); leader.TeleportTo(beside.X, beside.Z); leader.StartAutoAttack(foe); return 0; });
            var said = new List<string>();
            player.ChatReceived += line => { if (line.Kind == ChatKind.Channel && line.Channel == (int)ChatChannel.Team && line.Speaker == bot.Name) lock (said) said.Add(line.Text); };
            player.SayOn(ChatChannel.Team, "all attack");
            Assert.True(await WaitAsync(() => Locked(server, () => !OnHold(bot) && bot.AutoAttackTarget == foe.Id), PartyWait, player), Locked(server, () => $"\"attack\" did not end it: on hold {OnHold(bot)}, its target {bot.AutoAttackTarget}, his {leader.AutoAttackTarget}, the foe {foe.Id}, HP {bot.Hp}/{bot.MaxHp}, {Off():F1} m off its place, said {string.Join(" / ", said)}; {Sees()}"));
            Say($"told to attack it said: {string.Join(" / ", said)}; {Locked(server, Sees)}");
            Locked(server, () => { State().Dead = true; Seen(); leader.StopAutoAttack(); return 0; });

            // "stay" and then "follow": it comes
            await WaitAsync(() => false, TimeSpan.FromSeconds(1.2), player); // one line a second
            player.SayOn(ChatChannel.Team, "all stay");
            await WaitAsync(() => false, TimeSpan.FromSeconds(1.2), player);
            (float X, float Z) off = Free(Locked(server, () => bot.Mover!.Now()), 12f); // from where it stands now, not from its first place
            Locked(server, () => { leader.TeleportTo(off.X, off.Z); return 0; });
            await WaitAsync(() => false, TimeSpan.FromSeconds(3), player);
            Assert.True(Apart(server, bot.Name, leader.Name) > 6, "it did not stay");
            player.SayOn(ChatChannel.Team, "all follow");
            Assert.True(await WaitAsync(() => Apart(server, bot.Name, leader.Name) < 5, PartyWait, player), "\"follow\" did not end it");
        }
        finally { foe.Hp = hp; }
    }
}
